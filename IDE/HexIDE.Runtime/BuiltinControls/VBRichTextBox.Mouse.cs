using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>Selecting with the mouse: by letters, and after a double or a triple click by words and paragraphs (measured, #9047).</summary>
public sealed partial class VBRichTextBox
{
    private enum MouseSelection { None, Letters, Words, Paragraphs, Held }

    // How far the pointer goes before a press is a drag.
    private const double DragStart = 4;

    private MouseSelection selecting;
    private Point pressedAt;
    private bool dragged;
    private bool extending;
    // What the press took. A drag never takes less.
    private (int From, int To) pressed;

    private void Press(PointerPressedEventArgs e)
    {
        selecting = MouseSelection.None;
        if (e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed) return;
        Focus();
        (pressedAt, dragged) = (e.GetPosition(this), false);
        extending = e.KeyModifiers.HasFlag(KeyModifiers.Shift) && e.ClickCount < 2;
        var (caret, past) = HitPosition(pressedAt);
        e.Pointer.Capture(this);
        if (e.ClickCount >= 2)
        {
            // With Ctrl held a double click takes no word.
            if (Document.Text.Length == 0 || e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            selecting = e.ClickCount % 2 == 0 ? MouseSelection.Words : MouseSelection.Paragraphs;
            pressed = selecting == MouseSelection.Words ? WordAt(caret) : ParagraphAt(caret);
            SelectTo(pressed.From, pressed.To, raise: true);
        }
        else if (extending)
        {
            var anchor = selectionAnchor ?? Start;
            pressed = (anchor, anchor);
            selecting = MouseSelection.Letters;
            SelectTo(anchor, past ?? caret, raise: SelectionOf(anchor, past ?? caret) != (Start, Length));
        }
        // On what's selected the press keeps it, since that could be dragged away. HexIDE doesn't drag text.
        else if (Length > 0 && caret >= Start && caret < Start + Length) selecting = MouseSelection.Held;
        else
        {
            pressed = (caret, caret);
            selecting = MouseSelection.Letters;
            SelectTo(caret, caret, raise: false);
        }
    }

    private void Drag(PointerEventArgs e)
    {
        // A MsgBox out of a handler can take the button's release away.
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) selecting = MouseSelection.None;
        if (selecting == MouseSelection.None) return;
        var at = e.GetPosition(this);
        dragged |= Math.Abs(at.X - pressedAt.X) > DragStart || Math.Abs(at.Y - pressedAt.Y) > DragStart;
        if (selecting == MouseSelection.Held || selecting == MouseSelection.Letters && !dragged) return;
        var (caret, past) = HitPosition(at);
        if (selecting == MouseSelection.Letters)
        {
            // Close to where it began the line's end isn't taken before half a letter behind it.
            if (past is { } && caret >= pressed.From && caret - pressed.From <= 2 && HitPosition(at - new Point(DragStart, 0)).Past is null) past = null;
            var (anchor, end) = (pressed.From, past ?? caret);
            var changes = SelectionOf(anchor, end) != (Start, Length);
            if (changes) SelectTo(anchor, end, raise: extending);
            return;
        }
        // A word is taken from its first letter on, whichever way the pointer comes. A paragraph is the one the caret would be in.
        var words = selecting == MouseSelection.Words;
        var position = words ? Math.Min(past ?? caret, Document.Text.Length) : caret;
        if (position > pressed.To || !words && position == pressed.To) SelectTo(pressed.From, (words ? WordAt(position) : ParagraphAt(position)).To, raise: true);
        else if (position < pressed.From) SelectTo(pressed.To, words ? position == 0 ? 0 : WordAt(position - 1).From : ParagraphAt(position).From, raise: true);
        else SelectTo(pressed.From, pressed.To, raise: true);
    }

    private void Release(PointerReleasedEventArgs e)
    {
        var ended = selecting;
        selecting = MouseSelection.None;
        if (ended == MouseSelection.None || e.InitialPressMouseButton != MouseButton.Left) return;
        e.Pointer.Capture(null);
        if (ended == MouseSelection.Held)
        {
            if (dragged) return;
            var caret = HitPosition(pressedAt).Caret;
            SelectTo(caret, caret, raise: false);
        }
        // After MouseUp and Click, once and also where nothing has changed. With Shift each step has raised its own.
        if (ended == MouseSelection.Held || ended == MouseSelection.Letters && !extending) this.ExecuteSub(RichTextBoxComponentClass.SelChangeEvent);
    }

    // A place that was kept can be behind the text by now, since a program may shorten it during a drag. The hidden end is two letters behind the last one, and no selection
    // starts there.
    private (int Start, int Length) SelectionOf(int anchor, int end)
    {
        var (from, to) = (Within(Math.Min(anchor, end)), Within(Math.Max(anchor, end)));
        return from > Document.Text.Length ? (Document.Text.Length, 0) : (from, to - from);
    }

    private int Within(int place) => place > Document.Text.Length ? Document.Text.Length + 2 : Math.Max(place, 0);

    // The anchor stays for a Shift key afterwards.
    private void SelectTo(int anchor, int end, bool raise)
    {
        var (start, length) = SelectionOf(anchor, end);
        Select(start, length, forceEvent: false, quiet: true);
        (selectionAnchor, selectionEnd) = (anchor, end);
        KeepCaretVisible();
        if (raise) this.ExecuteSub(RichTextBoxComponentClass.SelChangeEvent);
    }

    /// <summary>
    /// Where a click puts the caret, never behind a line's end, and for a selection the place after that end where the point is behind it: the last line has a
    /// hidden one of two letters.
    /// </summary>
    private (int Caret, int? Past) HitPosition(Point point)
    {
        using var layout = CreateLayout();
        var at = point - new Point(2, 2) + scrollOffset;
        // Above the text it's the very beginning, wherever along the line.
        if (at.Y < 0) return (0, null);
        var lines = layout.TextLines;
        var top = 0.0;
        TextLine? line = null;
        foreach (var next in lines)
        {
            line = next;
            top += next.Height;
            if (at.Y < top) break;
        }
        if (line is null) return (0, null);
        var length = Document.Text.Length;
        var end = Math.Min(line.FirstTextSourceIndex + line.Length - line.NewLineLength, length);
        var hit = line.GetCharacterHitFromDistance(at.X);
        var caret = Math.Clamp(hit.FirstCharacterIndex + hit.TrailingLength, Math.Min(line.FirstTextSourceIndex, end), end);
        var last = ReferenceEquals(line, lines[^1]);
        if (caret < end || length == 0 || !last && line.NewLineLength == 0 || at.X <= line.GetDistanceFromCharacterHit(new CharacterHit(end))) return (caret, null);
        return (caret, last ? length + 2 : line.FirstTextSourceIndex + line.Length);
    }

    private static bool IsBreak(char c) => c is '\r' or '\n';
    private static bool IsSpace(char c) => c is ' ' or '\t';
    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '\'';

    // A word with the spaces behind it, punctuation likewise, or a line's end. An apostrophe is part of its word, and clicked itself it's a word of its own.
    private (int From, int To) WordAt(int position)
    {
        var text = Document.Text;
        if (position >= text.Length)
        {
            if (text.Length == 0 || IsBreak(text[^1])) return (text.Length, text.Length);
            position = text.Length - 1;
        }
        if (IsBreak(text[position]))
        {
            var from = position > 0 && text[position] == '\n' && text[position - 1] == '\r' ? position - 1 : position;
            return (from, text[from] == '\r' && from + 1 < text.Length && text[from + 1] == '\n' ? from + 2 : from + 1);
        }
        var start = position;
        while (start > 0 && IsSpace(text[start]) && !IsBreak(text[start - 1])) start--;
        var end = start;
        if (text[position] == '\'') end++;
        else if (!IsSpace(text[start]))
        {
            var word = IsWord(text[start]);
            bool Same(char c) => !IsSpace(c) && !IsBreak(c) && IsWord(c) == word;
            while (start > 0 && Same(text[start - 1])) start--;
            while (end < text.Length && Same(text[end])) end++;
        }
        while (end < text.Length && IsSpace(text[end])) end++;
        return (start, end);
    }

    private (int From, int To) ParagraphAt(int position)
    {
        var text = Document.Text;
        var from = Math.Min(position, text.Length);
        while (from > 0 && !IsBreak(text[from - 1])) from--;
        var to = from;
        while (to < text.Length && !IsBreak(text[to])) to++;
        return (from, to >= text.Length ? text.Length + 2 : WordAt(to).To);
    }
}
