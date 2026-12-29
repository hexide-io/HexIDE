using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.RichText;

namespace HexIDE.Runtime.BuiltinControls;

public sealed partial class VBRichTextBox
{
    internal bool InputLocked { get; set; }
    internal int InputMaxLength { get; set; }

    internal int Appearance { get; init; } = 1;
    internal int BorderStyle { get; init; } = 1;
    internal VBColor SavedBackColor { get; init; } = VBColor.FromSystemColor(VbSystemColor.Window);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsEffectivelyEnabledProperty) InvalidateVisual();
    }

    public VBRichTextBox()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    // A refusal met while handling input reaches the program as its run-time error, through the form's event queue as
    // the TabStrip's do. Thrown out of an Avalonia input handler it would reach the UI thread and end the IDE (#643).
    private void Guarded(RoutedEventArgs e, Action input)
    {
        try { input(); }
        catch (NotImplementedException refusal)
        {
            e.Handled = true;
            Refuse(refusal);
        }
    }

    private void Refuse(NotImplementedException refusal)
    {
        if (this.FindLogicalAncestorOfType<IFormView>() is { } form)
            form.Context.ExecuteControlInput($"{VBProps.GetName(this)}_Input", () => Task.FromException(refusal));
    }

    private bool CanEdit => !InputLocked && !SelectedRuns.Any(r => r.Format.Protected);

    /// <summary>
    /// How much of the selection a key takes out. Some leave the end of a line that's selected with it, so the next line doesn't move up: a letter always, and Delete, a cut
    /// and a paste where the selection begins within a line and has more in it. Enter and Backspace take it (measured, #9004).
    /// </summary>
    private int TakenBy(bool letter)
    {
        var text = Document.Text;
        return Start + Length <= text.Length && text.AsSpan(Start, Length).EndsWith("\r\n") && (letter || BeginsWithinALine) ? Length - 2 : TextLength;
    }

    private bool BeginsWithinALine => Length > 2 && Start > 0 && !IsBreak(Document.Text[Start - 1]);

    private void InsertFromInput(string text, bool remember = true, int? taken = null)
    {
        if (!CanEdit) return;
        // A text can be longer than that, from its form's file. Then letters can still be taken out (measured, #9047).
        if (text.Length > 0 && InputMaxLength > 0 && Document.Text.Length - (taken ?? TextLength) + text.Length > InputMaxLength)
            return;
        if (remember) RememberEdit();
        ReplaceSelection(RtfDocument.FromText(text), true, fromInput: true, taken);
    }

    /// <summary>What Backspace and Delete take: the selection, or with nothing selected the next letter to one side, and with Ctrl the rest of a word from where the selection
    /// starts, whatever is selected. Of those it's they who may be protected, not the caret (measured, #9004 and #9047).</summary>
    private void TakeOut(bool right, bool far)
    {
        if (InputLocked) return;
        if (Length == 0 || far)
        {
            var last = right ? Document.Text.Length : 0;
            var place = far ? FarPlace(right ? Key.Right : Key.Left, Start, false, last) : Step(Start, right, last);
            var (from, to) = right ? (Start, place) : (place, Start);
            // Delete with nothing behind the caret does nothing and raises SelChange all the same (measured, #9047).
            if (from == to && right) Select(Start, 0, forceEvent: true, caret: insertionFormat);
            if (from == to || Document.Slice(from, to - from).Any(run => run.Format.Protected)) return;
            if (!far) RememberEdit();
            // The deletion has one final SelChange, not a preliminary selection event. After Ctrl an undo selects what comes back.
            (Start, Length) = (from, to - from);
            if (far) RememberEdit();
        }
        else if (CanEdit) RememberEdit();
        InsertFromInput("", false, right ? TakenBy(letter: false) : null);
    }

    private static SolidColorBrush BrushOf(int color) => new(Color.FromRgb((byte)color, (byte)(color >> 8), (byte)(color >> 16)));

    private TextLayout CreateLayout()
    {
        var spans = new List<ValueSpan<TextRunProperties>>();
        var offset = 0;
        foreach (var run in Document.Runs)
        {
            var format = run.Format;
            var decorations = new TextDecorationCollection();
            if (format.Underline) decorations.AddRange(TextDecorations.Underline);
            if (format.StrikeThrough) decorations.AddRange(TextDecorations.Strikethrough);
            var color = format.Color;
            TextRunProperties Properties(bool selected) => new GenericTextRunProperties(
                new Typeface(string.IsNullOrWhiteSpace(format.FontName) ? FontFamily.Default : new FontFamily(format.FontName), format.Italic ? FontStyle.Italic : FontStyle.Normal,
                    format.Bold ? FontWeight.Bold : FontWeight.Normal),
                Math.Max(format.PointSize, 0.5) * 96 / 72, decorations,
                !IsEffectivelyEnabled ? VBColor.FromSystemColor(VbSystemColor.Graytext).ToBrush()
                    : selected ? Brushes.White : BrushOf(color),
                selected && IsEffectivelyEnabled ? Brushes.Black : format.Highlight is { } behind ? BrushOf(behind) : null);
            var end = offset + run.Text.Length;
            var selectedFrom = Math.Clamp(Start, offset, end);
            var selectedTo = Math.Clamp(Start + Length, selectedFrom, end);
            if (!IsFocused) selectedTo = selectedFrom;
            if (selectedFrom > offset) spans.Add(new(offset, selectedFrom - offset, Properties(false)));
            if (selectedTo > selectedFrom) spans.Add(new(selectedFrom, selectedTo - selectedFrom, Properties(true)));
            if (end > selectedTo) spans.Add(new(selectedTo, end - selectedTo, Properties(false)));
            offset = end;
        }
        return new TextLayout(Document.Text, new Typeface("MS Sans Serif"), 11, Brushes.Black,
            textWrapping: MultiLine ? TextWrapping.Wrap : TextWrapping.NoWrap,
            maxWidth: Math.Max(1, Bounds.Width - 4), textStyleOverrides: spans, textRunCache: null);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle((IsEffectivelyEnabled ? SavedBackColor
            : VBColor.FromSystemColor(VbSystemColor.Btnface)).ToBrush(), new Rect(Bounds.Size));
        using var layout = CreateLayout();
        layout.Draw(context, new Point(2, 2) - scrollOffset);
        if (IsEffectivelyEnabled && IsFocused && Length == 0)
        {
            var caret = CaretBounds(layout, Start);
            context.DrawLine(new Pen(Brushes.Black), new Point(caret.X + 2, caret.Y + 2) - scrollOffset,
                new Point(caret.X + 2, caret.Bottom + 2) - scrollOffset);
        }
        DrawBorder(context);
    }

    private void DrawBorder(DrawingContext context)
    {
        if (BorderStyle == 0 || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        IBrush Brush(VbSystemColor color) => VBColor.FromSystemColor(color).ToBrush();
        if (Appearance == 0)
        {
            context.DrawRectangle(null, new Pen(Brush(VbSystemColor.Windowframe)),
                new Rect(0.5, 0.5, Math.Max(0, Bounds.Width - 1), Math.Max(0, Bounds.Height - 1)));
            return;
        }
        void Edge(double inset, IBrush top, IBrush bottom)
        {
            var width = Math.Max(0, Bounds.Width - 2 * inset);
            var height = Math.Max(0, Bounds.Height - 2 * inset);
            context.FillRectangle(top, new Rect(inset, inset, width, Math.Min(1, height)));
            context.FillRectangle(top, new Rect(inset, inset, Math.Min(1, width), height));
            context.FillRectangle(bottom, new Rect(inset, Bounds.Height - inset - 1, width, 1));
            context.FillRectangle(bottom, new Rect(Bounds.Width - inset - 1, inset, 1, height));
        }
        Edge(0, Brush(VbSystemColor.Btnshadow), Brush(VbSystemColor.Btnhighlight));
        if (Bounds.Width >= 4 && Bounds.Height >= 4)
            Edge(1, Brush(VbSystemColor._3DDKSHADOW), Brush(VbSystemColor._3DLIGHT));
    }
}
