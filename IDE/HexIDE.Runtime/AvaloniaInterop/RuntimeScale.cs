using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.AvaloniaInterop;

// #990: docs/vb6-fidelity-oracle/the-coordinate-system-scalemode-scale-scalex-and-scaley.md.
// The mapping is shared with DesignPositions; a running user scale keeps its unit when the client resizes.
internal sealed class RuntimeScale
{
    private static readonly ConditionalWeakTable<object, RuntimeScale> scales = new();
    private readonly object owner;
    private readonly Canvas? host;
    private readonly Func<bool, double> clientTwips;
    private readonly double twipsPerPixel;
    private readonly bool singleUnits;
    private readonly MdiWorkspace? workspace;
    private VBScaleMode mode;
    private DesignPositions.Scale mapping;
    private bool missingMapping;
    private bool savedMapping = true;

    // Issue #990's measured factor and maintainer decision, 2026-11-18. Compute in double, return Single.
    // Known accepted miss: ScaleX(1, vbInches, vbCentimeters) prints 2.540002, where VB6 prints 2.540003.
    // #4693: a centimetre PictureBox Line's X1 and Y1 read 0.49918103218078613 instead of VB6's
    // 0.499181061983109 (one Single step), also accepted by Desk card q-990-centimetres.
    internal const double TwipsPerCentimetre = 566.928588867188;

    private RuntimeScale(object owner, Canvas? host, int mode, double left, double top, double? width, double? height,
        double clientWidth, double clientHeight, Func<bool, double> clientTwips, double twipsPerPixel,
        MdiWorkspace? workspace = null, bool singleUnits = false)
    {
        this.owner = owner;
        this.host = host;
        this.clientTwips = clientTwips;
        this.twipsPerPixel = twipsPerPixel;
        this.singleUnits = singleUnits;
        this.workspace = workspace;
        this.mode = (VBScaleMode)mode;
        missingMapping = mode == 0 && (width is null or 0 || height is null or 0)
            && !(owner is (Window or VBPictureBox or VBUserControl) && width is null && height is null && left == 0 && top == 0);
        mapping = DesignPositions.Scale.Of(mode, left, top, width, height, clientWidth, clientHeight);
        if (host is not null) VBProps.SetScaleMode(host, this.mode);
        scales.Add(owner, this);
        if (host is not null) scales.Add(host, this);
    }

    internal static RuntimeScale Create(object owner, Func<bool, double> clientTwips, double twipsPerPixel, bool singleUnits = false) =>
        new(owner, null, (int)VBScaleMode.Twip, 0, 0, null, null, 0, 0, clientTwips, twipsPerPixel, singleUnits: singleUnits);

    internal static void Initialize(Control window, Canvas host, FormDefinition form, MdiWorkspace? workspace)
    {
        var root = VBLoader.FormComponentOf(form);
        // #5313, oracle PR #6569: the MDI workspace is 60 twips smaller on each axis than the saved client rectangle.
        // With menus and aligned controls, that inset belongs to the space left for child windows (#7090).
        _ = new RuntimeScale(window, host, form.Scale?.Mode ?? 1,
            VBLoader.RawDouble(root, "ScaleLeft") ?? 0, VBLoader.RawDouble(root, "ScaleTop") ?? 0,
            form.Scale?.Width, form.Scale?.Height,
            root.GetPropertyOrDefault(VBProperties.WidthProperty) * VBScaleModeExtensions.PixelToTwips,
            root.GetPropertyOrDefault(VBProperties.HeightProperty) * VBScaleModeExtensions.PixelToTwips,
            vertical => ClientTwips(window, vertical), VBScaleModeExtensions.PixelToTwips, workspace);
    }

    public static void Initialize(VBPictureBox box, ComponentInstance component)
    {
        if (box.ChildHost is not { } host) return;
        _ = new RuntimeScale(box, host, VBLoader.SavedScaleMode(component) ?? 1,
            VBLoader.RawDouble(component, "ScaleLeft") ?? 0, VBLoader.RawDouble(component, "ScaleTop") ?? 0,
            VBLoader.RawDouble(component, "ScaleWidth"), VBLoader.RawDouble(component, "ScaleHeight"),
            ClientTwips(box, false), ClientTwips(box, true),
            vertical => ClientTwips(box, vertical), VBScaleModeExtensions.PixelToTwips);
    }

    public static void Initialize(VBUserControl control, Canvas host, FormDefinition definition)
    {
        var root = VBLoader.FormComponentOf(definition);
        _ = new RuntimeScale(control, host, definition.Scale?.Mode ?? 1,
            VBLoader.RawDouble(root, "ScaleLeft") ?? 0, VBLoader.RawDouble(root, "ScaleTop") ?? 0,
            definition.Scale?.Width, definition.Scale?.Height,
            control.OwnSize.Width * VBScaleModeExtensions.PixelToTwips, control.OwnSize.Height * VBScaleModeExtensions.PixelToTwips,
            vertical => ClientTwips(control, vertical), VBScaleModeExtensions.PixelToTwips);
    }

    /// <summary>Fits the saved units of a UserControl made by Load to the size it has now: it was made with none.</summary>
    internal static void Refit(VBUserControl control, FormDefinition definition)
    {
        if (Of(control) is not { savedMapping: true, missingMapping: false, mode: VBScaleMode.User } scale)
            return;
        var root = VBLoader.FormComponentOf(definition);
        scale.mapping = DesignPositions.Scale.Of(0, VBLoader.RawDouble(root, "ScaleLeft") ?? 0, VBLoader.RawDouble(root, "ScaleTop") ?? 0,
            definition.Scale?.Width, definition.Scale?.Height, scale.clientTwips(false), scale.clientTwips(true));
    }

    public static RuntimeScale? Of(object owner) => scales.TryGetValue(owner, out var scale) ? scale : null;

    internal static RuntimeScale? OfLineContainer(Control host) =>
        Of(host) is { owner: Window or MdiChildFrame or VBPictureBox } scale ? scale : null;

    internal VBScaleMode CurrentMode => mode;

    internal bool UsesSavedUserScale => savedMapping && mode == VBScaleMode.User;

    internal bool UsesSavedFormUserScale => UsesSavedUserScale && owner is (Window or MdiChildFrame);

    private static double ClientTwips(Control control, bool vertical) => (control switch
    {
        Window window => ControlPositions.ClientPixels(window, vertical),
        MdiChildFrame child => vertical ? child.ClientSize.Height : child.ClientSize.Width,
        VBPictureBox box => PictureClientPixels(box, vertical),
        VBUserControl userControl => Math.Max(0, (vertical ? userControl.OwnSize.Height : userControl.OwnSize.Width) - 2 * userControl.ClientInset),
        _ => 0,
    }) * VBScaleModeExtensions.PixelToTwips;

    // #5162: whole twips (half to even), then whole pixels, then the measured border.
    internal static double PictureClientPixels(VBPictureBox box, bool vertical)
    {
        var (width, height) = PictureInside(box.Width, box.Height, box.ClientInset);
        return vertical ? height : width;
    }

    // Never below 0, and a box that's under 4 pixels either way has no 3-D border inside, on any side (measured in 1,694 rows, #9117).
    internal static (double Width, double Height) PictureInside(double width, double height, Avalonia.Thickness inset)
    {
        var (wide, high) = (PictureClientPixels(width, 0), PictureClientPixels(height, 0));
        var border = inset.Left + inset.Right;
        if (border == 4 && Math.Min(wide, high) < 4)
            border = 0;
        return (Math.Max(0, wide - border), Math.Max(0, high - border));
    }

    internal static double PictureClientPixels(double pixels, double inset) =>
        Math.Round(Math.Round(pixels * VBScaleModeExtensions.PixelToTwips, MidpointRounding.ToEven)
            / VBScaleModeExtensions.PixelToTwips) - inset;

    /// <summary>False for a user scale that was saved without its extents, which isn't implemented (#4693).</summary>
    internal bool IsKnown => mode != VBScaleMode.User || !missingMapping;

    public double Origin(bool vertical)
    {
        if (mode != VBScaleMode.User) return 0;
        if (missingMapping && owner is VBUserControl)
            throw new NotImplementedException("A saved User scale without extents is not implemented (#4693)");
        return mapping.Origin(vertical);
    }

    public double TwipsPerUnit(bool vertical) => mode == VBScaleMode.User
        ? missingMapping ? throw new NotImplementedException("A saved User scale without extents is not implemented (#4693)")
            : mapping.TwipsPerUnit(vertical)
        : mode == VBScaleMode.Pixel ? twipsPerPixel : Unit(mode, vertical);

    internal double Size(bool vertical) => (workspace is { } mdi
        ? (vertical ? mdi.ClientSize.Height : mdi.ClientSize.Width) * VBScaleModeExtensions.PixelToTwips
        : clientTwips(vertical)) / TwipsPerUnit(vertical);

    internal static double Unit(VBScaleMode mode, bool vertical) => mode switch
    {
        VBScaleMode.Centimiter => TwipsPerCentimetre,
        VBScaleMode.Millimiter => TwipsPerCentimetre / 10,
        _ => vertical ? mode.TwipsPerUnit().Vertical : mode.TwipsPerUnit().Horizontal,
    };

    public static bool TryGet(object owner, string name, out Vb6Value value)
    {
        value = default;
        if (Of(owner) is not { } scale) return false;
        var member = name.ToUpperInvariant();
        switch (member)
        {
            case "SCALEMODE": value = new Vb6Value((int)scale.mode); return true;
            case "SCALELEFT": value = new Vb6Value((float)scale.Origin(false)); return true;
            case "SCALETOP": value = new Vb6Value((float)scale.Origin(true)); return true;
            case "SCALEWIDTH":
            case "SCALEHEIGHT":
                var vertical = member == "SCALEHEIGHT";
                value = owner is Window form ? ControlPositions.ScaleSize(form, vertical) : new Vb6Value((float)scale.Size(vertical));
                return true;
            default: return false;
        }
    }

    public static bool TrySet(object owner, string name, Vb6Value value)
    {
        if (Of(owner) is not { } scale) return false;
        var member = name.ToUpperInvariant();
        if (member == "SCALEMODE")
        {
            var requested = Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value);
            if (requested is < 0 or > 7)
                throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
            scale.SetMode((VBScaleMode)requested);
            return true;
        }
        if (member is not ("SCALELEFT" or "SCALETOP" or "SCALEWIDTH" or "SCALEHEIGHT")) return false;
        var number = Single(value);
        if (member is "SCALEWIDTH" or "SCALEHEIGHT" && number == 0)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        var left = member == "SCALELEFT" ? number : scale.Origin(false);
        var top = member == "SCALETOP" ? number : scale.Origin(true);
        var width = member == "SCALEWIDTH" ? number : scale.Size(false);
        var height = member == "SCALEHEIGHT" ? number : scale.Size(true);
        scale.SetUser(left, top, width, height);
        return true;
    }

    private void SetMode(VBScaleMode requested)
    {
        if (requested == VBScaleMode.User && mode != VBScaleMode.User)
        {
            mapping = new DesignPositions.Scale("user units", TwipsPerUnit(false), TwipsPerUnit(true), Origin(false), Origin(true));
            savedMapping = false;
        }
        if (requested != VBScaleMode.User || mode != VBScaleMode.User)
            missingMapping = false;
        mode = requested;
        if (host is not null) VBProps.SetScaleMode(host, mode);
    }

    private void SetUser(double left, double top, double width, double height)
    {
        SetMode(VBScaleMode.User);
        missingMapping = false;
        mapping = DesignPositions.Scale.Of(0, left, top, width, height, clientTwips(false), clientTwips(true));
        if (singleUnits)
            mapping = mapping with { AcrossTwips = (float)mapping.AcrossTwips, DownTwips = (float)mapping.DownTwips };
        savedMapping = false;
    }

    public static void Statement(object owner, IReadOnlyList<Vb6Value> points)
    {
        var scale = Of(owner) ?? throw new NotImplementedException("Scale on this object is not implemented (#4693)");
        if (points.Count == 0)
        {
            scale.SetMode(VBScaleMode.Twip);
            return;
        }
        var left = Single(points[0]);
        var top = Single(points[1]);
        var width = (float)(Single(points[2]) - left);
        var height = (float)(Single(points[3]) - top);
        if (width == 0 || height == 0)
            throw new VBRunTimeException(VBStandardError.DivisionByZero);
        scale.SetUser(left, top, width, height);
    }

    public static bool IsConversion(string name) => name.Equals("ScaleX", StringComparison.OrdinalIgnoreCase)
        || name.Equals("ScaleY", StringComparison.OrdinalIgnoreCase);

    internal static bool IsLateBound(Vb6Value reference) => reference.HeldAsVariant
        || string.Equals(reference.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase);

    public static Vb6Value ConvertUnits(object owner, string name, IReadOnlyList<Vb6Value> args, bool lateBound = false)
    {
        var scale = Of(owner) ?? throw new NotImplementedException($"{name} on this object is not implemented (#4693)");
        // SP6 native/p-code and IDE, issue #4693 (oracle PR #5514).
        if (args.Count == 0 || args.Count > 3)
        {
            if (lateBound)
                throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
            throw new VBCompileErrorException(args.Count == 0 ? "Argument not optional"
                : "Wrong number of arguments or invalid property assignment");
        }
        // #1474: ScaleX on a PictureBox refuses an optional gap, including a positional blank.
        // #7584 extends the rule to ScaleX and ScaleY on a form or PictureBox.
        if ((owner is VBPictureBox || ControlMethodParameters.IsForm(owner))
            && args.Count == 3)
        {
            // Late-bound, an argument left out further up is an error value like any other (measured).
            if (lateBound && args.Skip(1).Any(arg => arg.IsMissing && !arg.IsBlank) && !args[1].IsBlank)
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            if (args[1].IsMissing && (lateBound || !args[2].IsMissing))
                throw new VBRunTimeException(VBStandardError.NamedArgumentNotFound);
        }
        var vertical = name.Equals("ScaleY", StringComparison.OrdinalIgnoreCase);
        var from = args.Count > 1 && !args[1].IsMissing ? Mode(args[1]) : 8;
        var to = args.Count > 2 && !args[2].IsMissing ? Mode(args[2]) : (int)scale.mode;
        double Factor(int unit) => unit switch
        {
            0 when scale.mode == VBScaleMode.User => scale.TwipsPerUnit(vertical),
            0 => throw new VBRunTimeException(VBStandardError.InvalidProcedureCall),
            // The oracle's measured HiMetric factor is Single 0.566929161548615 (#990);
            // using the double ratio instead misses #4693's ScaleX(1440) = 816.378 row.
            8 => (float)(1440d / 2540),
            _ => Unit((VBScaleMode)unit, vertical),
        };
        return new Vb6Value((float)(Single(args[0]) * Factor(from) / Factor(to)));
    }

    private static int Mode(Vb6Value value)
    {
        var mode = Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value);
        if (mode is < 0 or > 8)
            throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
        return mode;
    }

    private static float Single(Vb6Value value) =>
        Convert.ToSingle(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Single, null).Value);
}
