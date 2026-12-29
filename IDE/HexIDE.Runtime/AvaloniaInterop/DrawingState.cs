using System;
using System.Runtime.CompilerServices;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

internal sealed class DrawingState
{
    private static readonly ConditionalWeakTable<object, DrawingState> states = new();
    private readonly object owner;

    internal int CurrentX { get; set; }
    internal int CurrentY { get; set; }
    internal int DrawWidth { get; private set; }
    internal int DrawStyle { get; private set; }
    internal int DrawMode { get; private set; }
    internal int FillStyle { get; private set; }
    internal VBColor FillColor { get; private set; }
    internal bool FontTransparent { get; private set; }

    internal DrawingState(object owner, int drawWidth, int drawStyle, int drawMode, int fillStyle, VBColor fillColor,
        bool fontTransparent)
    {
        this.owner = owner;
        DrawWidth = drawWidth;
        DrawStyle = drawStyle;
        DrawMode = drawMode;
        FillStyle = fillStyle;
        FillColor = fillColor;
        FontTransparent = fontTransparent;
        states.Add(owner, this);
    }

    internal static DrawingState? Of(object owner) => states.TryGetValue(owner, out var state) ? state : null;

    private RuntimeScale Scale => RuntimeScale.Of(owner)!;

    /// <summary>Puts the pen at 0, 0 in the program's own units, wherever its scale has that. Cls does so, and a form or a box that was saved
    /// with a scale begins there (measured, #9016).</summary>
    internal void GoToStart() => (CurrentX, CurrentY) = RuntimeScale.Of(owner) is { IsKnown: true } ? (Start(false), Start(true)) : (0, 0);

    private int Start(bool vertical) => WholeOrLeast((float)(-Scale.Origin(vertical) * Scale.TwipsPerUnit(vertical)));

    internal float ReadPosition(int twips, bool vertical) => (float)(Scale.Origin(vertical) + twips / Scale.TwipsPerUnit(vertical));

    // Draw coordinates are whole twips first, and VB6 has them as Single before it rounds: 30.7 pixels are 460.5 twips there, so 460.
    // All 2,554 places in Pens/shapes.txt go by that. Point deliberately skips that quantisation.
    internal int Twips(Vb6Value value, bool vertical, bool step = false, int from = 0)
    {
        var units = Convert.ToSingle(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Single, null).Value);
        return Whole((double)(float)((units - (step ? 0 : Scale.Origin(vertical))) * Scale.TwipsPerUnit(vertical)) + (step ? from : 0));
    }

    /// <summary>For a place that VB6 reckons by itself, as 0 is after Cls in a scale that begins far away, such as a time of day in days. What's
    /// too far for a Long is the least one there, and no error (measured, #9016).</summary>
    internal static int WholeOrLeast(double number) =>
        Math.Round(number, MidpointRounding.ToEven) is >= int.MinValue and <= int.MaxValue and var whole ? (int)whole : int.MinValue;

    internal static int Whole(double number)
    {
        var rounded = Math.Round(number, MidpointRounding.ToEven);
        if (!double.IsFinite(rounded) || rounded < int.MinValue || rounded > int.MaxValue)
            throw new VBRunTimeException(VBStandardError.Overflow);
        return (int)rounded;
    }

    internal bool TryGet(string name, out Vb6Value value)
    {
        value = default;
        switch (name.ToUpperInvariant())
        {
            case "CURRENTX": value = new Vb6Value(ReadPosition(CurrentX, false)); return true;
            case "CURRENTY": value = new Vb6Value(ReadPosition(CurrentY, true)); return true;
            case "DRAWWIDTH": value = new Vb6Value(DrawWidth); return true;
            case "DRAWSTYLE": value = new Vb6Value(DrawStyle); return true;
            case "DRAWMODE": value = new Vb6Value(DrawMode); return true;
            case "FILLSTYLE": value = new Vb6Value(FillStyle); return true;
            case "FILLCOLOR": value = new Vb6Value((long)FillColor.ToOle()); return true;
            case "FONTTRANSPARENT": value = new Vb6Value(FontTransparent); return true;
            default: return false;
        }
    }

    internal bool TrySet(string name, Vb6Value value)
    {
        var member = name.ToUpperInvariant();
        switch (member)
        {
            case "CURRENTX": CurrentX = Twips(value, false); return true;
            case "CURRENTY": CurrentY = Twips(value, true); return true;
            case "FILLCOLOR": FillColor = VBColor.FromOle(AvaloniaInteroperability.OleColor(value)); return true;
            case "FONTTRANSPARENT":
                FontTransparent = (bool)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Boolean, null).Value!;
                return true;
            case "DRAWWIDTH": case "DRAWSTYLE": case "DRAWMODE": case "FILLSTYLE":
                var number = Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value);
                var valid = member switch
                {
                    "DRAWWIDTH" => number >= 1,
                    "DRAWSTYLE" => number is >= 0 and <= 6,
                    "DRAWMODE" => number is >= 1 and <= 16,
                    _ => number is >= 0 and <= 7,
                };
                if (!valid) throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                switch (member)
                {
                    case "DRAWWIDTH": DrawWidth = number; break;
                    case "DRAWSTYLE": DrawStyle = number; break;
                    case "DRAWMODE": DrawMode = number; break;
                    default: FillStyle = number; break;
                }
                return true;
            default: return false;
        }
    }
}
