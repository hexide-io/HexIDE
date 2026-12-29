using System.Text;
using HexIDE.IDE;

namespace HexIDE.Runtime.RichText;

/// <summary>A RichTextBox's text with its looks. It holds what VB6 keeps, whether HexIDE draws it or not.</summary>
internal sealed partial class RtfDocument
{
    private static readonly Encoding Ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
    private readonly RtfHeader header;
    private readonly RtfParagraphFormat emptyLine;
    // The names of the RTF's own styles, of which VB6 writes those in use.
    private readonly IReadOnlyDictionary<int, string> styles;

    internal RtfDocument(IEnumerable<RtfRun> runs, RtfHeader header, RtfCharacterFormat? end = null, RtfParagraphFormat? endParagraph = null, IReadOnlyDictionary<int, string>? styles = null)
    {
        var joined = new List<RtfRun>();
        // Equal neighbours become one. Their texts are put together at the end: a long text comes in thousands of lines.
        var parts = new List<string>();
        void Join()
        {
            if (parts.Count > 1) joined[^1] = joined[^1] with { Text = string.Concat(parts) };
            parts.Clear();
        }
        foreach (var run in runs)
        {
            if (joined.Count == 0 || joined[^1].Format != run.Format || joined[^1].Paragraph != run.Paragraph)
            {
                Join();
                joined.Add(run);
            }
            parts.Add(run.Text);
        }
        Join();
        Runs = joined;
        Text = string.Concat(joined.Select(run => run.Text));
        this.header = header;
        End = end ?? joined.LastOrDefault()?.Format ?? new();
        this.styles = styles ?? new Dictionary<int, string>();
        emptyLine = endParagraph ?? joined.LastOrDefault()?.Paragraph ?? new();
    }

    public string Text { get; }
    public IReadOnlyList<RtfRun> Runs { get; }

    /// <summary>A line has gone from right to left, after which VB6 names every line's direction, for as long as the box is there (measured, #9089).</summary>
    internal bool HasDirections => header.Bidi;

    internal RtfDocument WithDirections()
    {
        // A font without a character set gets 0 in such a box (measured, #9089).
        static RtfCharacterFormat Named(RtfCharacterFormat format) => format.Charset is null ? format with { Charset = 0 } : format;
        return new([.. Runs.Select(run => run with { Format = Named(run.Format) })], header with { Bidi = true }, Named(End), EndParagraph, styles);
    }

    internal static byte[] AnsiBytes(string text) => Ansi.GetBytes(text);
    internal static string AnsiText(byte[] bytes) => Ansi.GetString(bytes);

    /// <summary>
    /// The text as this machine's ANSI code page has it: what isn't in that is the nearest letter there, or a question mark. A letter that's in it and not in Windows-1252 is
    /// refused, since the RTF here is that one's, and another letter in its place would be a wrong text without a word (#9072).
    /// </summary>
    internal static string InCodePage(string text)
    {
        if (System.Text.Ascii.IsValid(text)) return text;
        var kept = MachinePage() is { } machine ? machine.GetString(machine.GetBytes(text)) : text;
        return Ansi.GetString(Ansi.GetBytes(kept)) == kept ? kept : throw OtherLetters();
    }

    /// <summary>What a program sees of a text: a letter that this machine's code page hasn't got is a question mark to it, though the box shows it (measured, #9089).</summary>
    internal static string AsRead(string text)
    {
        if (System.Text.Ascii.IsValid(text)) return text;
        var page = MachinePage() ?? Ansi;
        return string.Concat(text.Select(letter => letter < 128 || page.GetString(page.GetBytes([letter])) is [var same] && same == letter ? letter : '?'));
    }

    /// <summary>A typed letter's number in the machine's code page, which KeyPress has (measured with 1252, #9047).</summary>
    internal static int CodeOf(char letter) =>
        letter < 128 ? letter : (MachinePage() ?? Ansi).GetBytes([letter]) is [var number] ? number : throw OtherLetters();

    private static Encoding? MachinePage() => CodePagesEncodingProvider.Instance.GetEncoding(Vb6TextEncoding.Ansi.CodePage);

    private static NotImplementedException OtherLetters() => new("RichTextBox letters that Windows-1252 hasn't got are not implemented (#9072)");

    /// <summary>The end of the text has a format of its own, which can be another than the last letter's (measured, #9004).</summary>
    public RtfCharacterFormat End { get; }

    /// <summary>The last line's paragraph format. An empty one has its own, though no letter shows it (measured, #9004).</summary>
    public RtfParagraphFormat EndParagraph => Text.Length > 0 && Text[^1] is not ('\r' or '\n') ? Runs.Last(run => run.Text.Length > 0).Paragraph : emptyLine;

    public static RtfDocument Empty => EmptyIn(new());

    /// <summary>What a box holds that hasn't been given a text, or lost it.</summary>
    public static RtfDocument EmptyIn(RtfCharacterFormat format) => new([], RtfHeader.OfANewBox, format);

    public static RtfDocument FromText(string text, RtfCharacterFormat? format = null) =>
        new([new RtfRun(InCodePage(text), format ?? new())], default);

    /// <summary>This document with another text, whose styles are from this one or from <paramref name="inserted"/>. An empty last line keeps this one's format, or has
    /// <paramref name="endParagraph"/>.</summary>
    internal RtfDocument WithRuns(IEnumerable<RtfRun> runs, RtfDocument? inserted = null, RtfParagraphFormat? endParagraph = null) =>
        new(runs, inserted is { header.Bidi: true } ? header with { Bidi = true } : header, End, endParagraph ?? EndParagraph, styles.Count > 0 || inserted is null ? styles : inserted.styles);

    /// <summary>It was given as RTF and isn't any, so it's a text as it stands.</summary>
    internal bool IsPlainText { get; init; }

    internal RtfDocument EndingIn(RtfCharacterFormat format) => new(Runs, header, format, EndParagraph, styles);

    /// <summary>Whether TextRTF can give back everything in it.</summary>
    internal bool CanBeWritten => NotWritten.Length == 0;

    /// <summary>The words in it that HexIDE can't write yet, and doesn't draw either.</summary>
    internal string[] NotWritten => [.. Runs.SelectMany(run => new[] { run.Format.Unwritten, run.Paragraph.Unwritten, run.Text.Any(FromRightToLeft) ? LettersFromRightToLeft : null }).OfType<string>().Distinct()];

    internal const string LettersFromRightToLeft = "letters that go from right to left";

    private static bool FromRightToLeft(char letter) => letter is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF';

    internal IEnumerable<RtfRun> Slice(int start, int length)
    {
        var offset = 0;
        foreach (var run in Runs)
        {
            var from = Math.Max(start - offset, 0);
            var to = Math.Min(start + length - offset, run.Text.Length);
            if (to > from) yield return run with { Text = run.Text[from..to] };
            offset += run.Text.Length;
        }
    }

    private static NotImplementedException Unsupported(string detail) => new($"RichTextBox RTF: {detail} is not implemented (#1100)");
}
