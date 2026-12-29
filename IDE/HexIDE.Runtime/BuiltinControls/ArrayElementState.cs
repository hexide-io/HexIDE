using Avalonia.Controls;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// What <c>Load</c> gives a library control's new array element beside what its form's file says: what code has set on the first one, and the items it
/// has added. VB6 writes the first one down and reads it back, so whatever a form's file has no place for is as in a new control: a cell's text,
/// a mask's text, the selection (measured control by control, the-members-every-control-has.md, #9011).
/// </summary>
internal static class ArrayElementState
{
    internal static void Copy(Control from, Control element)
    {
        switch (from, element)
        {
            case (VBSlider a, VBSlider b): Copy(a, b); break;
            case (VBProgressBar a, VBProgressBar b): Copy(a, b); break;
            case (VBTabStrip a, VBTabStrip b): Copy(a, b); break;
            case (VBStatusBar a, VBStatusBar b): Copy(a, b); break;
            case (VBImageList a, VBImageList b): Copy(a, b); break;
            case (VBMSFlexGrid a, VBMSFlexGrid b):
                a.Model.CopyTo(b.Model);
                AttachedProperties.SetFont(b, AttachedProperties.GetFont(a));
                break;
            case (VBMaskEdBox a, VBMaskEdBox b): a.Model.CopyTo(b.Model); break;
            case (VBListView a, VBListView b): a.CopyTo(b); break;
            case (VBTreeView a, VBTreeView b): a.CopyTo(b); break;
            case (VBRichTextBox a, VBRichTextBox b): a.CopyTo(b); break;
            case (VBSSTab a, VBSSTab b): a.CopyTo(b); break;
            case (VBCommonDialog a, VBCommonDialog b): a.CopyTo(b); break;
        }
    }

    /// <summary>A Tag as the text a form's file can hold. An object and an array have none, and the new one's Tag is empty.</summary>
    internal static string SavedTag(Vb6Value tag) =>
        InBoxValues.IsObject(tag) || tag.Value is VBArray || InBoxValues.HasNoValue(tag.Value) ? "" : InBoxValues.Text(tag);

    private static void Copy(VBSlider from, VBSlider to)
    {
        (to.Min, to.Max, to.Value, to.SmallChange, to.LargeChange, to.TickFrequency) =
            (from.Min, from.Max, from.Value, from.SmallChange, from.LargeChange, from.TickFrequency);
        (to.TickStyle, to.Orientation, to.TextPosition, to.BorderStyle, to.OLEDropMode, to.SelectRange) =
            (from.TickStyle, from.Orientation, from.TextPosition, from.BorderStyle, from.OLEDropMode, from.SelectRange);
        if (from.SelectRange)
            (to.SelectionStart, to.SelectionLength) = (from.SelectionStart, from.SelectionLength);
    }

    // Not its Value.
    private static void Copy(VBProgressBar from, VBProgressBar to)
    {
        (to.VbMin, to.VbMax, to.VbValue) = (from.VbMin, from.VbMax, from.VbMin);
        (to.Orientation, to.Scrolling, to.Appearance, to.BorderStyle, to.OLEDropMode) =
            (from.Orientation, from.Scrolling, from.Appearance, from.BorderStyle, from.OLEDropMode);
    }

    // The first tab is the selected one, whichever was.
    private static void Copy(VBTabStrip from, VBTabStrip to)
    {
        foreach (var (name, value) in from.Values)
            to.Values[name] = value;
        to.Model.Clear();
        foreach (var tab in from.Model.Tabs)
            from.Tabs.Wrap(tab).CopyTo(to.Tabs.Wrap(to.Model.Add(null, tab.Key, tab.Caption)));
    }

    private static void Copy(VBStatusBar from, VBStatusBar to)
    {
        (to.Style, to.SimpleText, to.ShowTips, to.OLEDropMode, to.MousePointer) =
            (from.Style, from.SimpleText, from.ShowTips, from.OLEDropMode, from.MousePointer);
        to.Panels.Items.Clear();
        foreach (var panel in from.Panels.Items)
            to.Panels.Items.Add(panel.CopyFor(to.Panels));
    }

    private static void Copy(VBImageList from, VBImageList to)
    {
        (to.ImageWidth, to.ImageHeight, to.maskColor, to.backColor, to.useMaskColor) =
            (from.ImageWidth, from.ImageHeight, from.maskColor, from.backColor, from.useMaskColor);
        from.Images.CopyTo(to.Images);
    }
}
