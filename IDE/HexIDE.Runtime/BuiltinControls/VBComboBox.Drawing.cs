using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.BuiltinControls;

// How a combo box is drawn, as VB6 SP6 does at 96 DPI (#8908): docs/vb6-fidelity-oracle/the-edge-the-rows-and-the-heights-of-list-and-combo-boxes.md.
public partial class VBComboBox
{
    private const int RowsShown = 8;

    // A Dropdown List's chosen item, and the text of an edit box that's disabled, which Avalonia's would fade.
    private Decorator? fieldPlace;
    private ListRowPanel? field;
    private ComboButtonFace? button;
    private Popup? popup;
    // The item the bar is on in the list: the chosen one, until the mouse moves over another.
    private int highlighted = -1;

    /// <summary>How high its edit box is, which for a drop-down is all of it, whatever Height the file has.</summary>
    internal double EditHeight => CaptionLine.Height(this) + 8;

    private protected virtual double RowPixels(double line) => line;

    /// <summary>How far from the left an item's text begins, in the list and in the box, whose field is a pixel further in.</summary>
    private protected virtual double TextStart(bool inField) => inField ? 1 : 2;

    /// <summary>Draws what an item has before its text.</summary>
    private protected virtual Action<DrawingContext>? Picture => null;

    private void FindDrawnParts(INameScope scope)
    {
        fieldPlace = scope.Find<Decorator>("PART_Field");
        field = fieldPlace is null ? null : new ListRowPanel(this) { Picture = Picture };
        if (fieldPlace is not null)
            fieldPlace.Child = field;
        button = scope.Find<ComboButtonFace>("PART_Button");
        if (popup is not null)
            popup.Opened -= ShowTheChosenFirst;
        popup = scope.Find<Popup>("PART_Popup");
        if (popup is not null)
            popup.Opened += ShowTheChosenFirst;
        FitToFont();
        UpdateField();
    }

    // With most fonts Windows gives the text of a box that can be typed in a margin. It goes by the font and the width in the form's file.
    // Another width doesn't change it, and any other font takes it away (measured, #8908).
    private (int Left, int Right) textMargins;

    private void TakeTextMargins(double oldWidth)
    {
        if (!double.IsNaN(oldWidth) || IsDropdownList)
            return;
        // The edge takes 6 pixels of the box, and the button 17.
        textMargins = FontLines.EditMargins(this, Width - (IsSimpleCombo ? 6 : 23));
        FitToFont();
    }

    // Each part goes by the font, as VB6 makes them again for a new one.
    private void FitToFont()
    {
        if (!IsSimpleCombo)
            MinHeight = MaxHeight = EditHeight;
        FitListToRows();
        if (editBox is { } box)
        {
            // The first letter begins 3 pixels from the left and its line 3 from the top, 2 of which are the edge.
            box.Padding = new Thickness(1 + textMargins.Left, 1 + CaptionLine.Top(this), 1 + textMargins.Right, 0);
            box.VerticalContentAlignment = VerticalAlignment.Top;
        }
        foreach (var container in GetRealizedContainers())
            container.Height = RowPixels(CaptionLine.Height(this));
        Highlight(highlighted);
        UpdateSimpleLayout();
        UpdateField();
    }

    // The rows and the line round them, which at 150% is two of the screen's pixels thick.
    private void FitListToRows() =>
        MaxDropDownHeight = RowsShown * RowPixels(CaptionLine.Height(this)) + 2 * LayoutHelper.RoundLayoutValue(1, LayoutHelper.GetLayoutScale(this));

    private void UpdateField()
    {
        if (field is null || fieldPlace is null)
            return;
        // In a disabled Frame, too, whose controls VB6 draws as before (measured, #7788).
        fieldPlace.IsVisible = IsDropdownList || !IsEffectivelyEnabled;
        if (editBox is not null)
            editBox.IsVisible = !fieldPlace.IsVisible;
        button?.InvalidateVisual();
        if (!fieldPlace.IsVisible)
            return;
        // While it has the focus, but not while the list is open.
        var isMarked = IsDropdownList && IsEnabled && IsKeyboardFocusWithin && !IsDropDownOpen;
        var bar = isMarked ? SystemBrush(VbSystemColor.Highlight) : null;
        field.Background = bar ?? Brushes.Transparent;
        // VB6 has black between the dots here, and not in a list.
        field.Mark(bar, between: Brushes.Black);
        field.Text.Text = IsDropdownList ? SelectionBoxItem?.ToString() ?? PlaceholderText : Text;
        field.Text.Foreground = !IsEnabled ? SystemBrush(VbSystemColor.Graytext) : isMarked ? SystemBrush(VbSystemColor.Highlighttext) : Foreground;
        Inline.SetTextDecorations(field.Text, FontDecorationDrawing.For(AttachedProperties.GetFont(this)));
        field.Start = IsDropdownList ? TextStart(inField: true) : textMargins.Left;
        field.Top = IsDropdownList ? 1 : 0;
        field.InvalidateMeasure();
        field.InvalidateArrange();
    }

    private static IBrush SystemBrush(VbSystemColor colour) => VBColor.FromSystemColor(colour).ToBrush();

    private void OnDrawnPropertyChanged(AvaloniaProperty property)
    {
        if (property == SelectedIndexProperty)
            chosenByKey = null;
        if (property == IsDropDownOpenProperty && !IsDropDownOpen && chosenByKey is { } index)
            SelectedIndex = index;
        if (property == SelectedIndexProperty || property == IsDropDownOpenProperty || property == ForegroundProperty || property == IsEnabledProperty)
            Highlight(SelectedIndex);
        if (property == IsDropDownOpenProperty && IsDropDownOpen)
            FitListToRows();
        if (property == IsEffectivelyEnabledProperty || property == IsEnabledProperty || property == IsKeyboardFocusWithinProperty || property == IsDropDownOpenProperty
            || property == SelectionBoxItemProperty || property == PlaceholderTextProperty || property == TextProperty || property == ForegroundProperty)
            UpdateField();
    }

    private void Highlight(int index)
    {
        highlighted = index;
        foreach (var container in GetRealizedContainers())
            if (container is Row row)
                row.Refresh(row.Index);
    }

    // VB6's list opens with the chosen item as its first row, or with its last page. Code that sets a Simple Combo's ListIndex does the same.
    private void ShowTheChosenFirst(object? sender, EventArgs e) => ShowTheChosenFirst();

    private void ShowTheChosenFirst()
    {
        if ((Presenter as Visual)?.FindAncestorOfType<ScrollViewer>() is not { } scroll)
            return;
        scroll.UpdateLayout();
        var height = RowPixels(CaptionLine.Height(this));
        var shown = (int)Math.Floor((scroll.Viewport.Height + 0.5) / height);
        scroll.Offset = new Vector(0, Math.Clamp(SelectedIndex, 0, Math.Max(0, ItemCount - shown)) * height);
    }

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new Row(this);

    protected override void PrepareContainerForItemOverride(Control container, object? item, int index)
    {
        base.PrepareContainerForItemOverride(container, item, index);
        container.Height = RowPixels(CaptionLine.Height(this));
        (container as Row)?.Refresh(index);
    }

    protected override void ContainerIndexChangedOverride(Control container, int oldIndex, int newIndex)
    {
        base.ContainerIndexChangedOverride(container, oldIndex, newIndex);
        (container as Row)?.Refresh(newIndex);
    }

    private sealed class Row : ComboBoxItem
    {
        // The combo box draws its rows itself, so no theme's look for one has a part in it.
        protected override Type StyleKeyOverride => typeof(Row);
        private readonly VBComboBox combo;
        private readonly ListRowPanel panel;

        internal Row(VBComboBox combo)
        {
            this.combo = combo;
            FocusAdorner = null;
            UseLayoutRounding = false;
            panel = new ListRowPanel(combo) { Picture = combo.Picture };
            Template = new FuncControlTemplate<Row>((_, _) => panel);
        }

        // Kept here, as the list can't say it while it's making the row.
        internal int Index { get; private set; } = -1;

        internal void Refresh(int index)
        {
            Index = index;
            panel.Start = combo.TextStart(inField: false);
            var isOn = index >= 0 && combo.highlighted == index;
            var bar = isOn ? SystemBrush(VbSystemColor.Highlight) : null;
            panel.Background = bar ?? Brushes.Transparent;
            panel.Text.Foreground = !combo.IsEnabled ? SystemBrush(VbSystemColor.Graytext)
                : isOn ? SystemBrush(VbSystemColor.Highlighttext) : combo.Foreground;
            Inline.SetTextDecorations(panel.Text, FontDecorationDrawing.For(AttachedProperties.GetFont(combo)));
            // Only a Dropdown List's own list has the focus.
            panel.Mark(combo.IsDropdownList ? bar : null);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == ContentProperty && panel is not null)
                panel.Text.Text = Content?.ToString()?.Replace("\t", "");   // A tab takes no room in the list (measured, #8788).
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!combo.IsSimpleCombo && Index != combo.highlighted)
                combo.Highlight(Index);
        }
    }
}
