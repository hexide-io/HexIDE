using HexIDE.Runtime.RichText;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>Find, Span, UpTo and GetLineFromChar (measured, #9004: a-richtextboxs-text-from-code.md).</summary>
public sealed partial class VBRichTextBox
{
    private const int WholeWord = 2, MatchCase = 4, NoHighlight = 8;

    /// <summary>Where the text is, or -1, and selects it there. Without a start it looks within what's selected, or everywhere with nothing selected.</summary>
    internal int Find(string wanted, long? start, long? end, long options)
    {
        var text = Document.Text;
        var within = start is null && end is null && Length > 0;
        var from = start ?? (within ? Start : 0);
        var until = Math.Min(end is null or -1 ? within ? Start + TextLength : text.Length : end.Value, text.Length);
        if (wanted.Length == 0 || from < 0) return -1;
        var comparison = (options & MatchCase) != 0 ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        for (var at = (int)Math.Min(from, text.Length); at + wanted.Length <= until; at++)
        {
            at = text.IndexOf(wanted, at, (int)until - at, comparison);
            if (at < 0) return -1;
            if ((options & WholeWord) != 0 && (Joins(at) || Joins(at + wanted.Length))) continue;
            if ((options & NoHighlight) == 0) SelectRange(at, at + wanted.Length);
            return at;
        }
        return -1;

        // An underscore ends a word, and an apostrophe doesn't.
        bool Joins(int place) => place > 0 && place < text.Length && InWord(text[place - 1]) && InWord(text[place]);
        static bool InWord(char letter) => char.IsLetterOrDigit(letter) || letter == '\'';
    }

    /// <summary>Selects from the caret on, or up to it, while the letters are in the set, or while they aren't. With none the selection stays.</summary>
    internal void Span(string set, bool forward, bool negate)
    {
        var text = Document.Text;
        var at = Start;
        if (set.Length > 0)
            while (forward ? at < text.Length && set.Contains(text[at]) != negate : at > 0 && set.Contains(text[at - 1]) != negate)
                at += forward ? 1 : -1;
        if (at != Start) SelectRange(Math.Min(at, Start), Math.Max(at, Start));
    }

    /// <summary>Puts the caret at the first letter of the set, or at the first that isn't in it, and at the end of the text where there's none.</summary>
    internal void UpTo(string set, bool forward, bool negate)
    {
        var text = Document.Text;
        var at = Start;
        if (set.Length > 0)
            while (forward ? at < text.Length && set.Contains(text[at]) == negate : at > 0 && set.Contains(text[at - 1]) == negate)
                at += forward ? 1 : -1;
        if (at != Start) SelectRange(at, at);
    }

    /// <summary>The line of a letter, counting the lines on the screen where the text is wrapped.</summary>
    internal int LineOf(long position)
    {
        var at = (int)Math.Min(position, Document.Text.Length);
        if (Bounds.Width <= 4) return Document.Text.AsSpan(0, at).Count('\n');
        using var layout = CreateLayout();
        var line = 0;
        while (line + 1 < layout.TextLines.Count && layout.TextLines[line + 1].FirstTextSourceIndex <= at) line++;
        return line;
    }
}
