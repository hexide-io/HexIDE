using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>The keys that move the caret, alone and with Shift and Ctrl (measured from every place of short and of wrapped texts, #9077).</summary>
public sealed partial class VBRichTextBox
{
    // Where a selection made with Shift or the mouse began, and its end that moves.
    private int? selectionAnchor;
    private int selectionEnd;
    // The line that the caret or the moving end belongs to where that isn't the next letter's: at the end of a wrapped line, or behind a line's end that's selected.
    private int? navigationLine;
    // How far to the right Up and Down keep to, past lines that are shorter.
    private double? navigationX;

    private static KeyModifiers Command => Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;

    private bool Navigate(Key key, KeyModifiers modifiers)
    {
        if (key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return false;
        if ((modifiers & ~(Command | KeyModifiers.Shift)) != 0) return false;
        var far = modifiers.HasFlag(Command);
        var length = Document.Text.Length;
        if (modifiers.HasFlag(KeyModifiers.Shift)) Extend(key, far);
        else if (far) Select(FarPlace(key, key is Key.Left or Key.Up ? Start : Math.Min(Start + Length, length), Length > 0, length), 0);
        else MoveCaret(key);
        return true;
    }

    /// <summary>
    /// The arrows, Home and End by themselves. They never go past the last letter. Up and Down stay on the first and the last line. With text selected, Left and Up
    /// leave from where it starts, Right and Down from where it ends, and Home and End go to the start of its first line and the end of its last. A line's end that's
    /// selected belongs to its line.
    /// </summary>
    private void MoveCaret(Key key)
    {
        var length = Document.Text.Length;
        var from = Start;
        var to = Math.Min(Start + Length, length);
        if (key is Key.Left or Key.Right)
        {
            Select(Length > 0 ? key == Key.Left ? from : to : Step(from, key == Key.Right, length), 0);
            return;
        }
        using var layout = CreateLayout();
        var lines = layout.TextLines;
        var caretLine = Length == 0 ? LineKept(lines, from) : null;
        var firstLine = caretLine ?? LineOf(lines, from);
        var lastLine = caretLine ?? LineOf(lines, to);
        var across = navigationX ?? CaretX(lines[lastLine], to);
        if (caretLine is null && to > from && lastLine > 0 && lines[lastLine].FirstTextSourceIndex == to) lastLine--;
        var line = key switch { Key.Up => firstLine - 1, Key.Down => lastLine + 1, Key.Home => firstLine, _ => lastLine };
        var next = line < 0 ? from : line == lines.Count ? to
            : key == Key.Home ? lines[line].FirstTextSourceIndex
            : key == Key.End ? EndOf(lines[line])
            : PositionAt(lines[line], across);
        // End raises SelChange each time, also where the caret is before the line's end already, but not at the text's (measured, #9047).
        Select(next, 0, forceEvent: key == Key.End && next < Document.Text.Length && IsBreak(Document.Text[next]));
        // A SelChange handler can have put it somewhere else, which counts then.
        if ((Start, Length) != (Math.Min(next, Document.Text.Length), 0)) return;
        navigationLine = Math.Clamp(line, 0, lines.Count - 1);
        navigationX = key is Key.Up or Key.Down ? across : null;
        KeepCaretVisible();
    }

    /// <summary>
    /// With Shift the selection's end moves, and takes a line's end with it, in the last line the hidden one. It goes on from the line whose end it has taken. Up on the
    /// first line and Down on the last take the rest of the text.
    /// </summary>
    private void Extend(Key key, bool far)
    {
        var length = Document.Text.Length;
        var anchor = selectionAnchor ?? Start;
        var end = selectionAnchor.HasValue ? selectionEnd : Start + Length;
        using var layout = CreateLayout();
        var lines = layout.TextLines;
        var line = LineKept(lines, Math.Min(end, length)) ?? LineOf(lines, Math.Min(end, length));
        int Behind(int index) => index == lines.Count - 1 ? length + 2 : lines[index].FirstTextSourceIndex + lines[index].Length;
        int next;
        int? nextLine = null;
        if (far) next = FarPlace(key, end, false, length + 2);
        else if (key is Key.Left or Key.Right) next = Step(end, key == Key.Right, length + 2);
        else if (key is Key.Home or Key.End) (next, nextLine) = (key == Key.Home ? lines[line].FirstTextSourceIndex : Behind(line), line);
        else
        {
            var to = line + (key == Key.Down ? 1 : -1);
            nextLine = Math.Clamp(to, 0, lines.Count - 1);
            if (to < 0) next = 0;
            else if (to == lines.Count) next = length + 2;
            else
            {
                next = PositionAt(lines[to], CaretX(lines[line], Math.Min(end, EndOf(lines[line]))));
                if (next == EndOf(lines[to])) next = Behind(to);
                if (next == end) next = key == Key.Up ? EndOf(lines[to]) : Behind(to);
            }
        }
        if (key == Key.Right && next <= length) nextLine = LineOf(lines, next - 1);
        var (start, count) = SelectionOf(anchor, next);
        Select(start, count);
        if ((Start, Length) != (start, count)) return;
        (selectionAnchor, selectionEnd, navigationLine) = (anchor, next, nextLine);
        KeepCaretVisible();
    }

    // A letter on, or a line's end, which is one step. Behind the text there's only its hidden end.
    private int Step(int position, bool right, int last)
    {
        var text = Document.Text;
        if (right) return position >= text.Length ? last : position + (text.AsSpan(position).StartsWith("\r\n") ? 2 : 1);
        return position > text.Length ? text.Length : position - (position >= 2 && text.AsSpan(position - 2, 2).SequenceEqual("\r\n") ? 2 : Math.Min(position, 1));
    }

    /// <summary>
    /// Where Ctrl goes: with Left and Right to the next word, with Up and Down to the next paragraph, and with Home and End to the text's ends. With something
    /// selected and no Shift, first to the selection's own edge if a word or paragraph starts there.
    /// VB6 stops one letter late where a word starts with a letter like ä, and that isn't copied.
    /// </summary>
    private int FarPlace(Key key, int from, bool selected, int last)
    {
        var text = Document.Text;
        switch (key)
        {
            case Key.Home: return 0;
            case Key.End: return last;
            case Key.Right: return from >= text.Length ? last : WordAt(from) is var word && selected && word.From == from ? from : word.To;
            case Key.Left:
                if (from == 0 || from > text.Length || selected && (from == text.Length || WordAt(from).From == from)) return Math.Min(from, text.Length);
                var at = from - 1;
                while (at > 0 && IsSpace(text[at])) at--;
                return WordAt(at).From;
        }
        var paragraphs = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
            if (IsBreak(text[i])) paragraphs.Add(1 + (i = WordAt(i).To - 1));
        return key == Key.Up ? paragraphs.LastOrDefault(start => start < from || selected && start == from)
            : paragraphs.FirstOrDefault(start => start > from || selected && start == from, last);
    }

    // The line kept from the last key, as long as the place is still in it. In a box of another width it's in another line.
    private int? LineKept(IReadOnlyList<TextLine> lines, int position) =>
        navigationLine is { } kept && kept < lines.Count && position >= lines[kept].FirstTextSourceIndex && position <= lines[kept].FirstTextSourceIndex + lines[kept].Length ? kept : null;

    private static int LineOf(IReadOnlyList<TextLine> lines, int position)
    {
        var line = lines.Count - 1;
        while (line > 0 && lines[line].FirstTextSourceIndex > position) line--;
        return line;
    }

    private static int EndOf(TextLine line) => line.FirstTextSourceIndex + line.Length - line.NewLineLength;

    private static double CaretX(TextLine line, int position) => line.GetDistanceFromCharacterHit(new CharacterHit(position));

    private static int PositionAt(TextLine line, double across)
    {
        var hit = line.GetCharacterHitFromDistance(across);
        return Math.Clamp(hit.FirstCharacterIndex + hit.TrailingLength, line.FirstTextSourceIndex, EndOf(line));
    }

    /// <summary>Where the caret is drawn: at the end of a wrapped line where a key has put it there.</summary>
    private Rect CaretBounds(TextLayout layout, int position)
    {
        var caret = layout.HitTestTextPosition(position);
        var lines = layout.TextLines;
        if (navigationLine is not { } kept || kept >= lines.Count - 1 || EndOf(lines[kept]) != position || lines[kept + 1].FirstTextSourceIndex != position) return caret;
        return new Rect(CaretX(lines[kept], position), lines.Take(kept).Sum(line => line.Height), caret.Width, lines[kept].Height);
    }
}
