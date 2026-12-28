using System;
using System.Globalization;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

// #8351, VB6 SP6 native and p-code: the shared bindings type the colours and enums. BorderWidth and DrawMode
// need Integer conversion before their own range checks, even though the control stores a double and an int.
internal static class ShapeMembers
{
    private const int MaxBorderWidth = 8192;

    internal static bool? TryGet(VBShape shape, PropertyClass property, out Vb6Value value)
    {
        value = default;
        if (property == VBProperties.DrawModeProperty)
        {
            if (shape.DrawMode is not { } mode)
                return false;
            value = new Vb6Value(mode);
            return true;
        }
        if (property == VBProperties.BackStyleProperty && !Enum.IsDefined(shape.BackStyle)
            || property == VBProperties.ShapeBorderStyleProperty && !Enum.IsDefined(shape.BorderStyle)
            || property == VBProperties.FillStyleProperty && !Enum.IsDefined(shape.FillStyle))
            return false;
        if (property != VBProperties.BorderWidthProperty)
            return null;
        // A .frm can carry an unmeasured width. Keep its read refusal rather than invent a conversion.
        var width = shape.BorderWidth;
        if (!(width is >= 1 and <= MaxBorderWidth) || width != Math.Truncate(width))
            return false;
        value = new Vb6Value((int)width);
        return true;
    }

    // The .frm line keeps its own spelling, and the last of several is the one that counts. Null, which refuses the read, for one
    // that isn't a whole number from 1 to 16: what VB6 does with it wasn't measured here (#5263).
    internal static int? SavedDrawMode(ComponentInstance instance)
    {
        int? mode = 13;
        foreach (var saved in instance.UnknownRawProperties)
        {
            if (!saved.Name.Equals("DrawMode", StringComparison.OrdinalIgnoreCase))
                continue;
            var text = saved.EditedValue ?? (saved.Lines is [var line] ? line[(line.IndexOf('=') + 1)..] : "");
            mode = int.TryParse(text.Split('\'')[0], NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= 16 ? number : null;
        }
        return mode;
    }

    internal static bool TrySet(VBShape shape, PropertyClass property, Vb6Value value)
    {
        if (property == VBProperties.BorderWidthProperty)
            shape.BorderWidth = Integer(property, value, 1, MaxBorderWidth);
        else if (property == VBProperties.DrawModeProperty)
            shape.DrawMode = Integer(property, value, 1, 16);
        else
            return false;
        return true;
    }

    private static int Integer(PropertyClass property, Vb6Value value, int least, int most)
    {
        if (value.Type != Vb6Value.ValueType.Error && value.Type != Vb6Value.ValueType.EmptyVariant
            && !value.IsNull && !VbNumeric.IsDeclarableScalar(value.Type))
            throw AvaloniaInteroperability.UnmeasuredAssignment(property, value);
        var number = Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value);
        return number >= least && number <= most ? number : throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }
}
