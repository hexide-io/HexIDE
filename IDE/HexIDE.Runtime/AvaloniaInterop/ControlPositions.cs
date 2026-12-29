using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// A control's Left, Top, Width and Height as a running program sees them (#933): in its container's ScaleMode, as a
/// Single, held as a whole number of twips. HexIDE lays controls out in pixels, at 15 twips a pixel, so the conversion
/// happens here, at the property, which is the only place a program observes the unit.
/// </summary>
/// <remarks>
/// What VB6 does, measured with <c>vb6.exe /make</c>, native and p-code agreeing (the oracle's "A control's position at
/// run time"):
/// <list type="bullet">
/// <item>A .frm holds every position in twips, whatever the form's ScaleMode: a pixel form's <c>Left = 8</c> reads
/// 0.5333334. So the reader's divide-by-15 is right, and only the run time converts.</item>
/// <item>A program reads and writes them in the container's ScaleMode: the form's for a control on the form, a
/// PictureBox's for one inside it, and twips inside a Frame, which has no ScaleMode, even on a pixel form. A form's own
/// Width and Height are twips whatever its ScaleMode.</item>
/// <item>The value is a whole number of twips: <c>Left = 1.5</c> and <c>2.5</c> read 2 (half to even), and 10.5 pixels
/// is 158 twips. There is no snapping to whole pixels: a TextBox's <c>Left = 1201</c> reads 1201. A value past a Long's
/// range, in twips, is 6.</item>
/// <item>A Label is at least one pixel wide and high: <c>Width = 7</c> and <c>Width = 0</c> read 15.</item>
/// </list>
/// </remarks>
internal static class ControlPositions
{
    public static bool IsPosition(PropertyClass property) =>
        ReferenceEquals(property, VBProperties.LeftProperty) || ReferenceEquals(property, VBProperties.TopProperty)
        || IsSize(property);

    private static bool IsSize(PropertyClass property) =>
        ReferenceEquals(property, VBProperties.WidthProperty) || ReferenceEquals(property, VBProperties.HeightProperty);

    private static bool IsVertical(PropertyClass property) =>
        ReferenceEquals(property, VBProperties.TopProperty) || ReferenceEquals(property, VBProperties.HeightProperty);

    /// <summary>The value a program reads, from the control's position in pixels.</summary>
    public static Vb6Value Read(Control control, PropertyClass property, double pixels)
    {
        // A Timer's Left and Top belong only to its designer icon (measured, #2069).
        if (control is VBTimer && (ReferenceEquals(property, VBProperties.LeftProperty)
                                  || ReferenceEquals(property, VBProperties.TopProperty)))
            throw new VBRunTimeException(new VBStandardError(VBStandardError.PropertyGetCantBeExecutedAtRunTime.ErrNo,
                $"'{property.Name}' property cannot be read at run time"));
        // #8008: the minimized size is only what a program reads. The window keeps the size its layout uses. Left and Top need
        // nothing, since the window itself moves off the desktop.
        if (IsSize(property) && control is Window minimized && ReadsMinimizedSize(minimized))
            return new Vb6Value(IsVertical(property) ? 420f : 2400f);
        // A form's own Width and Height are its outer size, its frame included (#1072).
        if (control is Window form && IsSize(property))
            return new Vb6Value((float)FormFrame.Read(form, IsVertical(property)));
        // A whole number of twips, which is what VB6 holds; the pixels came from twips, so this only drops the noise of
        // the division.
        var twips = Math.Round(pixels * VBScaleModeExtensions.PixelToTwips);
        return new Vb6Value((float)(Origin(control, property) + twips / TwipsPerUnit(control, property)));
    }

    /// <summary>The position in pixels for a value a program assigns, after VB6's rounding to whole twips.</summary>
    public static double ToPixels(Control control, PropertyClass property, double value) =>
        ToPixels(control, property, value, fromMove: false);

    internal static double ToPixels(Control control, PropertyClass property, double value, bool fromMove)
    {
        // As Move is (#4793), and before the value is judged: a negative size is 384 too, where a text that isn't a number has been 13
        // already. A form that was never shown takes it (measured, #8008).
        if (control is Window { IsVisible: true, WindowState: not WindowState.Normal } && IsPosition(property))
            throw new VBRunTimeException(VBStandardError.FormCantBeMovedOrSized);
        if (IsSize(property) && value < 0 && RefusesNegativeSize(control, property, value))
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        var twips = (value - Origin(control, property)) * TwipsPerUnit(control, property);
        // #4988 / oracle PR #5161: assignment in a twips container rounds after conversion to Single.
        if (control is not Window && (control.Parent is not Control host || VBProps.GetScaleMode(host) == VBScaleMode.Twip))
            twips = (float)twips;
        twips = RoundTwips(twips);
        // A form's outer size: the window takes the client area that is left inside the frame, and keeps a menu bar above
        // it (#1072, #1127).
        if (control is Window form && IsSize(property))
            return FormFrame.RememberWindowSize(form, IsVertical(property),
                FormFrame.ClientFor(form, IsVertical(property), twips)
                + (IsVertical(property) && FormRoot.View(form)?.Context.MdiLayout is null ? MenuBarHeight(form) : 0));
        if (IsSize(property))
        {
            if (control is VBDriveListBox && IsVertical(property))
                throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
            if (control is VBComboBox combo && IsVertical(property))
            {
                if (combo.IsSimpleCombo && SimpleComboHeights.Find(AttachedProperties.GetFont(combo) ?? VBFont.Default) is { } metrics)
                {
                    var pixels = twips / VBScaleModeExtensions.PixelToTwips;
                    if (pixels < metrics.Edit)
                        return combo.Height;
                    if (pixels >= metrics.Edit + 4 + metrics.Row)
                        return SimpleComboHeights.Snap(pixels, metrics);
                }
                // The interval from the edit box to one row, and other fonts/styles, remain unmeasured (#1655).
                throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
            }
            twips = ApplyMinimum(control, IsVertical(property), twips, fromMove);
        }
        return twips / VBScaleModeExtensions.PixelToTwips;
    }

    // A size under 0 is 380, and leaves the control as it was. It counts once it's a whole number of twips, so -0.5, which
    // rounds to 0, is taken as 0 (measured on each of these, #4071 and a-controls-minimum-size.md; on a UserControl only -5, #9104). A form's fractions
    // weren't measured, and a drop-down's Height can't be set at all.
    private static bool RefusesNegativeSize(Control control, PropertyClass property, double value) => control switch
    {
        Window => true,
        VBComboBox or VBDriveListBox when IsVertical(property) => false,
        // Any size given to these is refused as unmeasured, further on (#7495).
        VBPictureBox when MdiFormLayout.Of(control) is { HasRightPictureBox: true } layout && layout.Contains(control) => false,
        VBCommandButton or VBLabel or VBTextBox or VBPictureBox or VBFrame or VBCheckBox or VBOptionButton or VBComboBox
            or VBListBox or VBScrollBar or VBDriveListBox or VBDirListBox or VBFileListBox or VBShape or VBImage or VBUserControl =>
            Math.Abs(Math.Round(value * TwipsPerUnit(control, property), MidpointRounding.ToEven)) >= 1,
        _ when ExtenderMembers.IsFromLibrary(control) =>
            Math.Abs(Math.Round(value * TwipsPerUnit(control, property), MidpointRounding.ToEven)) >= 1,
        _ => false,
    };

    internal static double RoundTwips(double twips)
    {
        if (double.IsNaN(twips) || twips < int.MinValue - 0.5 || twips >= int.MaxValue + 0.5)
            throw new VBRunTimeException(VBStandardError.Overflow);
        return Math.Round(twips, MidpointRounding.ToEven);
    }

    // #4071, oracle PRs #4069/#4095: compare pixels rounded half up, but retain accepted whole twips.
    // Only CommandButton, TextBox, Label, the scroll bars and the libraries' controls (#9011) were measured for this rule; other controls
    // keep their prior comparison.
    private static double ApplyMinimum(Control control, bool vertical, double twips, bool fromMove = false)
    {
        if (vertical && WholeRows(control, twips) is { } whole)
            return whole;
        var minimum = MinimumSize(control, vertical);
        // #6665, oracle PR #7663 measured only direct Width assignments to a form-level 3-D Simple Combo.
        var simpleComboWidth = !fromMove && !vertical && control is VBComboBox { IsSimpleCombo: true, LoadedAppearance: VBAppearance._3D } combo
            && (AttachedProperties.GetFont(combo) ?? VBFont.Default).IsPlainDefault()
            && combo.Parent is Control host && VBProps.GetScaleMode(host) == VBScaleMode.Twip
            && ContainerMembers.TryGet(combo, "Container", out var container)
            && container.Type == Vb6Value.ValueType.Object
            && container.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form };
        if (control is VBCommandButton or VBTextBox or VBLabel or VBScrollBar || simpleComboWidth || ExtenderMembers.IsFromLibrary(control))
            return Math.Floor(twips / VBScaleModeExtensions.PixelToTwips + 0.5)
                < minimum / VBScaleModeExtensions.PixelToTwips ? minimum : twips;
        return Math.Max(twips, minimum);
    }

    /// <summary>
    /// A ListBox's height in twips, so that it ends after a whole row: the height itself where it holds whole rows already, and otherwise the rows that
    /// fit, at least one, or none in a list with check boxes (measured, #8897). Null with IntegralHeight False, and in a font whose rows nobody has measured.
    /// </summary>
    private static double? WholeRows(Control control, double twips)
    {
        if (control is not VBListBox { FitsWholeRows: true } list || ListBoxRowHeights.Find(AttachedProperties.GetFont(list)) is not { } row)
            return null;
        var pixels = twips / VBScaleModeExtensions.PixelToTwips;
        var fitted = ListBoxRowHeights.SnapHeight(pixels, row, list.HasChecks, list.IsFlat);
        return fitted == pixels ? twips : fitted * VBScaleModeExtensions.PixelToTwips;
    }

    /// <summary>A ListBox given another font fits its height to the new rows at once (measured, #8897).</summary>
    internal static void FitToRows(Control control)
    {
        if (control is not VBListBox || double.IsNaN(control.Height))
            return;
        var twips = Math.Round(control.Height * VBScaleModeExtensions.PixelToTwips);
        if (WholeRows(control, twips) is { } whole && whole != twips)
            control.Height = whole / VBScaleModeExtensions.PixelToTwips;
    }

    public static void EnforceOtherDimension(Control control, PropertyClass assigned)
    {
        if (!IsSize(assigned) || control is not (VBCommandButton or VBTextBox or VBLabel))
            return;
        EnforceMinimum(control, vertical: !IsVertical(assigned));
    }

    // #7911: moving these controls applies their minimums, even when Left is assigned its own value.
    // ListBox fitting on load belongs to #6665. Label, PictureBox and Frame kept their loaded size in the probe.
    // OptionButton, VScrollBar, DriveListBox, DirListBox, FileListBox, Line, Shape, UserControl and ActiveX controls
    // keep their existing behaviour.
    public static void EnforceMinimumAfterMove(Control control)
    {
        if (control is VBComboBox { ComboStyle: VBComboStyle.DropdownCombo })
        {
            EnforceMinimum(control, vertical: false);
            return;
        }
        if (control is not (VBCommandButton or VBTextBox or VBCheckBox or VBScrollBar { Orientation: Orientation.Horizontal }))
            return;
        EnforceMinimum(control, vertical: false);
        EnforceMinimum(control, vertical: true);
    }

    private static void EnforceMinimum(Control control, bool vertical)
    {
        var pixels = vertical ? control.Height : control.Width;
        if (double.IsNaN(pixels))
            return;
        var twips = pixels * VBScaleModeExtensions.PixelToTwips;
        var adjusted = ApplyMinimum(control, vertical, twips);
        if (adjusted == twips)
            return;
        var size = adjusted / VBScaleModeExtensions.PixelToTwips;
        if (vertical) control.Height = size;
        else control.Width = size;
    }

    // #1029: measured floors in twips, not host font metrics. Other font/border combinations stay as they were.
    private static double MinimumSize(Control control, bool vertical)
    {
        var font = AttachedProperties.GetFont(control) ?? VBFont.Default;
        var plain = font.Weight == VBFont.NormalWeight && !font.Italic && !font.Underline && !font.Strikethrough
            && font.Charset == 0;
        var standard = plain && string.Equals(font.FontFamilyName, "MS Sans Serif", StringComparison.OrdinalIgnoreCase)
            && font.Size == 8.25;
        // #4071 / PR #4095: measured at 96 dpi only; font derivation and other dpi remain unmeasured.
        var large = plain && string.Equals(font.FontFamilyName, "MS Sans Serif", StringComparison.OrdinalIgnoreCase)
            && font.Size == 24;
        var arial = plain && string.Equals(font.FontFamilyName, "Arial", StringComparison.OrdinalIgnoreCase)
            && font.Size == 14.25;
        switch (control)
        {
            case VBTextBox box when standard && box.VbBorderStyle == 0:
                return vertical ? 195 : 75;
            case VBTextBox box when standard && box.VbBorderStyle == 1:
                return vertical ? 285 : 150;
            case VBTextBox box when arial && box.VbBorderStyle == 1:
                return vertical ? 450 : 240;
            case VBCommandButton when standard:
                return vertical ? 195 : 75;
            case VBCommandButton when large:
                return (vertical ? 37 : 16) * VBScaleModeExtensions.PixelToTwips;
            case VBCommandButton when arial:
                return vertical ? 330 : 120;
            case VBCheckBox or VBOptionButton:
                return vertical ? 195 : 75;
            case VBDriveListBox:
                return 270;
            case VBDirListBox:
                return vertical ? 315 : 135;
            case VBFileListBox:
                return vertical ? 90 : 105;
            case VBComboBox:
                return 390;
            case VBListBox:
                return vertical ? 255 : 135;
            case VBScrollBar:
                return 30;
            // A Toolbar's height is its buttons', and an SSTab's least size its tabs'. Neither rule is known (#9011).
            case VBToolbar when vertical:
            case VBSSTab:
                return double.NegativeInfinity;
            case not null when ExtenderMembers.IsFromLibrary(control):
                return 30;
            case VBFrame or VBPictureBox or VBImage or VBShape or VBLabel:
                return 15;
            default:
                return double.NegativeInfinity;
        }
    }

    /// <summary>
    /// A mouse event's X or Y (#974): the whole pixel under the pointer, counted from the object's client origin, in
    /// twips, or in the object's own ScaleMode where it has one. Measured: a control's are twips even on a pixel form
    /// (a CommandButton at client (10, 5) is 150, 75 there), and a form's follow its ScaleMode (300, 10).
    /// </summary>
    public static float MouseCoordinate(double pixels, VBScaleMode mode, bool vertical, Control? origin = null)
    {
        var scale = origin is null ? null : RuntimeScale.Of(origin);
        return (float)((scale?.Origin(vertical) ?? 0) + Math.Floor(pixels) * VBScaleModeExtensions.PixelToTwips
            / (scale?.TwipsPerUnit(vertical) ?? TwipsPerUnit(mode, vertical, vertical ? "Y" : "X")));
    }

    /// <summary>
    /// A form's ScaleWidth or ScaleHeight (#1071): its client area in whole pixels, in the form's ScaleMode, as a Single.
    /// Measured: a 2520-twip client reads 2520 and, in pixels, 168. After a resize to 2000 twips of client height it reads
    /// 1995, since the client is whole pixels. On a form with a menu bar it is the area below the bar, which VB6 leaves
    /// out of the client area (#1127): a 3420-twip client under a bar reads 3420.
    /// </summary>
    public static Vb6Value ScaleSize(Window form, bool vertical)
    {
        if (ReadsMinimizedSize(form))
            return new Vb6Value(0f);
        if (RuntimeScale.Of(form) is { } scale)
            return new Vb6Value((float)scale.Size(vertical));
        var what = vertical ? "ScaleHeight" : "ScaleWidth";
        var canvas = form.GetLogicalDescendants().OfType<Canvas>().FirstOrDefault();
        var mode = canvas is null ? VBScaleMode.Twip : VBProps.GetScaleMode(canvas);
        return new Vb6Value((float)(ClientPixels(form, vertical) * VBScaleModeExtensions.PixelToTwips / TwipsPerUnit(mode, vertical, what)));
    }

    private static bool ReadsMinimizedSize(Window form) =>
        form is VBFormRuntime { IsVisible: true, WindowState: WindowState.Minimized, Context.IsMdiForm: false }
        && RuntimeScale.Of(form)?.CurrentMode is >= VBScaleMode.Twip and <= VBScaleMode.Centimiter;

    /// <summary>A form's client area across or down, in whole pixels: the window less the menu bar it holds.</summary>
    public static double ClientPixels(Window form, bool vertical) => ClientPixels(form, vertical, null);

    internal static double ClientPixels(Window form, bool vertical, Menu? menu)
    {
        var pixels = WindowPixels(form, vertical);
        // The window holds the bar here, above the canvas, so the client area is what is left below it. The bar is
        // initially visible when VBLoader.HasMenuBar made the window taller; posted menu changes update it (#1140).
        if (vertical)
            pixels -= menu is null ? MenuBarHeight(form) : menu.IsVisible ? menu.Height : 0;
        return Math.Floor(Math.Max(0, pixels) + 1e-9);
    }

    // A form that can't be resized yet reads the size it was shown at, whatever size the window system gives it (#7495).
    internal static double WindowPixels(Window form, bool vertical) =>
        FormRoot.View(form)?.Context.MdiLayout?.KeptSize is { } kept
            ? vertical ? kept.Height : kept.Width
            : ActualWindowPixels(form, vertical);

    internal static double ActualWindowPixels(Window form, bool vertical)
    {
        var pixels = FormFrame.WindowSize(form, vertical);
        return double.IsNaN(pixels) ? vertical ? form.ClientSize.Height : form.ClientSize.Width : pixels;
    }

    private static double MenuBarHeight(Window form) =>
        form.GetLogicalDescendants().OfType<Menu>().FirstOrDefault(menu => menu.IsVisible) is { } bar ? bar.Height : 0;

    private static double Origin(Control control, PropertyClass property) =>
        control is not Window && !IsSize(property) && control.Parent is Control host && RuntimeScale.Of(host) is { } scale
            ? scale.Origin(IsVertical(property)) : 0;

    /// <summary>Whether the control's container measures sizes in twips.</summary>
    internal static bool SizesAreTwips(Control control) =>
        TwipsPerUnit(control, VBProperties.WidthProperty) == 1 && TwipsPerUnit(control, VBProperties.HeightProperty) == 1;

    // How many twips one of the program's units is, for this property of this control.
    private static double TwipsPerUnit(Control control, PropertyClass property)
    {
        if (control is Window)
            return 1;
        var host = control.Parent as Control;
        if (host is not null && RuntimeScale.Of(host) is { } scale)
        {
            // #990 round 2: sizes are magnitudes even in a flipped user scale; positions keep its sign.
            var unit = scale.TwipsPerUnit(IsVertical(property));
            return IsSize(property) ? Math.Abs(unit) : unit;
        }
        return TwipsPerUnit(host is null ? VBScaleMode.Twip : VBProps.GetScaleMode(host), IsVertical(property), property.Name);
    }

    private static double TwipsPerUnit(VBScaleMode mode, bool vertical, string what)
    {
        switch (mode)
        {
            case VBScaleMode.Twip or VBScaleMode.Point or VBScaleMode.Pixel or VBScaleMode.Character or VBScaleMode.Inch
                or VBScaleMode.Centimiter or VBScaleMode.Millimiter:
                return RuntimeScale.Unit(mode, vertical);
            default:
                // A User scale outside the running form/PictureBox mapping still has no measured unit (#7556).
                throw new NotImplementedException($"{what} in a container whose ScaleMode is {mode} is not implemented (#7556)");
        }
    }
}
