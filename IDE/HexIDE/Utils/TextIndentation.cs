using AvaloniaEdit.Document;

namespace HexIDE.Utils;

/// <summary>What a text file indents with: tabs, or a number of spaces.</summary>
internal readonly record struct TextIndentation(bool Spaces, int Size)
{
    private const int LinesRead = 10_000;

    /// <summary>
    /// How <paramref name="document"/> indents, or null when nothing in it says. More lines that start with a tab than with
    /// spaces means tabs. Otherwise it's spaces, by the step most often seen from one line's indent to the next's.
    /// </summary>
    public static TextIndentation? Of(ITextSource document, int tabWidth)
    {
        int tabs = 0, spaced = 0, previous = 0;
        var steps = new int[9];
        using var reader = document.CreateReader();
        for (var read = 0; read < LinesRead && reader.ReadLine() is { } line; read++)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line[0] == '\t')
            {
                tabs++;
                continue;
            }
            var indent = 0;
            while (line[indent] == ' ') indent++;
            // One space is alignment, as in a block comment's " *".
            if (indent == 1) continue;
            if (indent > 0) spaced++;
            var step = Math.Abs(indent - previous);
            if (step is > 1 and <= 8) steps[step]++;
            previous = indent;
        }
        if (tabs == 0 && spaced == 0) return null;
        if (tabs > spaced) return new(false, tabWidth);
        var size = 0;
        for (var step = 2; step <= 8; step++)
            if (steps[step] > steps[size]) size = step;
        return new(true, size == 0 ? tabWidth : size);
    }

    /// <summary>Whether <paramref name="document"/> holds a tab anywhere, in its indents or its text.</summary>
    public static bool HoldsTab(ITextSource document) => document.IndexOf('\t', 0, document.TextLength) >= 0;
}
