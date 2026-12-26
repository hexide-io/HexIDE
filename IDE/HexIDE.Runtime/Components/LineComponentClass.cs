using System;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.ProjectElements;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

/// <summary>
/// VB6's Line (#163): two endpoints, X1, Y1, X2 and Y2, in the container's scale, and no Left, Top, Width or Height. It
/// raises no events. Measured on vb6.exe: the oracle's "The Line control".
/// </summary>
public class LineComponentClass : ComponentBaseClass
{
    static LineComponentClass()
    {
        // Window Text, &H80000008 (measured: a Line with no BorderColor in its .frm reads it).
        BorderColorProperty.OverrideDefault<LineComponentClass>(VBColor.FromSystemColor(VbSystemColor.Windowtext));
    }

    public LineComponentClass() : base([BorderColorProperty, ShapeBorderStyleProperty, BorderWidthProperty, DrawModeProperty,
        X1Property, X2Property, Y1Property, Y2Property], events: [], hasBounds: false)
    {
    }

    public override string? DesignerDoubleClickEvent => null;

    public override ComponentRole Role => ComponentRole.Line;

    public override string Name => "Line";
    public override string VBTypeName => "VB.Line";
    public override bool IsWindowless => true;

    protected override Control InstantiateInternal(ComponentInstance instance) =>
        new VBLine(instance.GetPropertyOrDefault(X1Property), instance.GetPropertyOrDefault(Y1Property),
            instance.GetPropertyOrDefault(X2Property), instance.GetPropertyOrDefault(Y2Property))
        {
            BorderColor = instance.GetPropertyOrDefault(BorderColorProperty),
            BorderStyle = instance.GetPropertyOrDefault(ShapeBorderStyleProperty),
            BorderWidth = (int)instance.GetPropertyOrDefault(BorderWidthProperty),
            DrawMode = instance.GetPropertyOrDefault(DrawModeProperty),
        };

    public static ComponentBaseClass Instance { get; } = new LineComponentClass();

    /// <summary>
    /// How many twips one unit of a line's container is, across and down: the scale its X1, Y1, X2 and Y2 are in.
    /// </summary>
    /// <remarks>
    /// The form's ScaleMode on the form, a PictureBox's on one, and twips in a Frame, which has none, as a control's Left
    /// is read (#933). A user scale is the container's client size over its ScaleWidth and ScaleHeight, in Single
    /// precision, as VB6 holds a scale: the About Dialog's 5730-twip client over a ScaleWidth of 5380.766 makes its X1
    /// of 84.515 90 twips, and 90 twips reads back 84.51466 and 2445 reads 1687.583 (measured). Worked in Double, the
    /// same quotients read 84.51465 and 1687.582. Centimetre PictureBoxes use #4693's measured factor; other metric
    /// Line containers remain refused pending measurement.
    /// </remarks>
    public static (double X, double Y) TwipsPerUnit(ComponentInstance line, FormDefinition form) =>
        SavedScale(line, form, forDesigner: true).Units;

    // #7556: the saved origin and both axes belong to the Line's load conversion. The designer's contract has units only.
    internal static ((double X, double Y) Units, (double X, double Y)? Origin) SavedScale(
        ComponentInstance line, FormDefinition form, bool forDesigner = false)
    {
        var container = line.Container;
        if (container is null || container.BaseClass is FormComponentClass)
        {
            var mode = (VBScaleMode)(form.Scale?.Mode ?? (int)VBScaleMode.Twip);
            var root = VBLoader.FormComponentOf(form);
            var origin = ReadOrigin(root);
            var unitsOnly = forDesigner || form.RootVBTypeName != "VB.Form";
            // A scale whose origin is not the client's corner, such as a graph's y-up `ScaleTop = 100`, would put every
            // endpoint in the wrong place if the caller applies only the units.
            if ((unitsOnly || mode != VBScaleMode.User) && origin != (0, 0))
                throw new NotImplementedException("A Line on a form whose ScaleLeft or ScaleTop is not 0 is not implemented (#163)");
            if (mode != VBScaleMode.User)
                return (Known(mode), null);
            var width = form.Scale?.Width;
            var height = form.Scale?.Height;
            if (unitsOnly && (width is null or 0 || height is null or 0))
                throw new NotImplementedException("A Line on a form with a user scale but no ScaleWidth or ScaleHeight is not implemented (#163)");
            var units = UserUnits(root.GetPropertyOrDefault(WidthProperty), root.GetPropertyOrDefault(HeightProperty), width, height);
            return (units, origin);
        }
        if (container.BaseClass is PictureBoxComponentClass picture)
        {
            var mode = VBLoader.DeclaredScaleMode(container) ?? VBScaleMode.Twip;
            if (mode == VBScaleMode.User)
            {
                var origin = ReadOrigin(container);
                if (forDesigner && origin != (0, 0))
                    throw new NotImplementedException("A Line in a designer PictureBox whose ScaleLeft or ScaleTop is not 0 is not implemented (#7556)");
                var inset = picture.ClientInset(container);
                var clientWidth = RuntimeScale.PictureClientPixels(container.GetPropertyOrDefault(WidthProperty), inset.Left + inset.Right);
                var clientHeight = RuntimeScale.PictureClientPixels(container.GetPropertyOrDefault(HeightProperty), inset.Top + inset.Bottom);
                var units = UserUnits(clientWidth, clientHeight,
                    VBLoader.RawDouble(container, "ScaleWidth"), VBLoader.RawDouble(container, "ScaleHeight"));
                return (units, origin);
            }
            if (mode == VBScaleMode.Centimiter)
                return ((RuntimeScale.TwipsPerCentimetre, RuntimeScale.TwipsPerCentimetre), null);
            return (Known(mode), null);
        }
        return ((1, 1), null);

        static (double X, double Y) ReadOrigin(ComponentInstance component) =>
            (VBLoader.RawDouble(component, "ScaleLeft") ?? 0, VBLoader.RawDouble(component, "ScaleTop") ?? 0);

        static (double X, double Y) UserUnits(double clientWidth, double clientHeight, double? width, double? height)
        {
            if (width is 0 || height is 0)
                throw new NotImplementedException("A Line in a saved User scale with a zero ScaleWidth or ScaleHeight is not implemented (#7556)");
            // A border can leave no client area, which would be no twips to a unit.
            if (width is not null && clientWidth <= 0 || height is not null && clientHeight <= 0)
                throw new NotImplementedException("A Line in a saved User scale with no client area is not implemented (#7556)");
            return (Unit(clientWidth, width), Unit(clientHeight, height));
        }

        static double Unit(double pixels, double? extent) => extent is { } value
            ? (float)(pixels * VBScaleModeExtensions.PixelToTwips) / (float)value
            : 1;

        static (double X, double Y) Known(VBScaleMode mode) => mode switch
        {
            VBScaleMode.Twip or VBScaleMode.Point or VBScaleMode.Pixel or VBScaleMode.Character or VBScaleMode.Inch =>
                mode.TwipsPerUnit(),
            _ => throw new NotImplementedException($"A Line in a container whose ScaleMode is {mode} is not implemented (#4693)"),
        };
    }
}
