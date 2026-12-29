using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HexIDE.Runtime.RichText;

/// <summary>A line's own formatting. What HexIDE doesn't draw is kept all the same, so that TextRTF gives it back.</summary>
internal sealed record RtfParagraphFormat(
    string Alignment = "ql", int LeftIndent = 0, int RightIndent = 0, int FirstLineIndent = 0)
{
    /// <summary>Each stop as it's written, with what stands before it: <c>\tqr\tx2000</c>.</summary>
    public string Tabs { get; init; } = "";
    /// <summary>Each side as it's written: <c>\box\brdrs\brdrw10 </c>.</summary>
    public string Borders { get; init; } = "";
    /// <summary>The colour behind the line.</summary>
    public int? Shade { get; init; }
    public RtfBullet? Bullet { get; init; }
    public bool RightToLeft { get; init; }
    /// <summary>The words for how lines stay together, in the order in which VB6 writes them.</summary>
    public string Keeping { get; init; } = "";
    public int Style { get; init; }
    public int Before { get; init; }
    public int After { get; init; }
    public int Line { get; init; }
    public bool LineIsMultiple { get; init; }
    /// <summary>Came with RTF. VB6 tells such a paragraph from one that Text made, also where both look the same (measured, #9004 and #9089).</summary>
    public bool FromRtf { get; init; }
    public static readonly RtfParagraphFormat Read = new() { FromRtf = true };
    /// <summary>A word that VB6 would write for this line and HexIDE can't yet.</summary>
    public string? Unwritten { get; init; }

    public IReadOnlyList<int> TabStops => [.. Regex.Matches(Tabs, @"\\t[xb](-?\d+)").Select(stop => int.Parse(stop.Groups[1].Value, CultureInfo.InvariantCulture))];

    private static readonly string[] KeepingWords = [@"\keep", @"\keepn", @"\pagebb", @"\noline", @"\nowidctlpar", @"\hyphpar0"];

    /// <summary>The line with a word of RTF, or as it is where the word changes nothing (values and orders measured, #9089).</summary>
    public RtfParagraphFormat WithControl(string word, int? number)
    {
        var value = number is > -1_000_000 and < 1_000_000 and var given ? given : 0;
        switch (word)
        {
            case "qc" or "qr" or "qj": return this with { Alignment = word };
            case "ql" or "qd" or "qk" or "qt": return this with { Alignment = "ql" };
            case "li": return this with { LeftIndent = value };
            case "ri": return this with { RightIndent = value };
            case "fi": return this with { FirstLineIndent = value };
            case "sb": return this with { Before = value };
            case "sa": return this with { After = value };
            case "sl": return this with { Line = value, LineIsMultiple = false };
            case "slmult": return this with { LineIsMultiple = value != 0 };
            case "rtlpar": return this with { RightToLeft = true };
            case "ltrpar": return this with { RightToLeft = false };
            case "keep" or "keepn" or "pagebb" or "noline" or "nowidctlpar": return Keep("\\" + word);
            case "hyphpar" when value == 0: return Keep(@"\hyphpar0");
            // Nobody has that many, and a damaged text would take time without end. It's named when it's to be written.
            case "tqr" or "tqc" or "tqdec" or "tldot" or "tlhyph" or "tlul" or "tlth" or "tleq" or "tx" or "tb" when Tabs.Length > 1000: return this with { Unwritten = "\\tx" };
            case "box" or "brdrt" or "brdrb" or "brdrl" or "brdrr" when Borders.Length > 400: return this with { Unwritten = "\\" + word };
            // How the stop is aligned is written before what fills the way to it.
            case "tqr" or "tqc" or "tqdec": return this with { Tabs = Regex.Replace(Tabs, @"((?:\\tl[a-z]+)*)$", "\\" + word + "$1", RegexOptions.RightToLeft) };
            case "tldot" or "tlhyph" or "tlul" or "tlth" or "tleq": return this with { Tabs = Tabs + "\\" + word };
            case "tx" or "tb": return this with { Tabs = Tabs + "\\" + word + value.ToString(CultureInfo.InvariantCulture) };
            case "box" or "brdrt" or "brdrb" or "brdrl" or "brdrr":
                // In which order VB6 writes other sides than these two wasn't asked.
                var known = Borders.Length == 0 || word == "brdrb" && Borders.StartsWith(@"\brdrt", StringComparison.Ordinal) && Borders.IndexOf(' ') == Borders.Length - 1;
                return this with { Borders = Borders + "\\" + word + @"\brdrdash\brdrw0 ", Unwritten = known ? Unwritten : "\\" + word };
            case "brdrs" or "brdrth" or "brdrdb" or "brdrdot" or "brdrdash" or "brdrhair" or "brdrdashsm" or "brdrtriple":
                return LastBorder(@"\\brdr[a-z]+(?=\\brdrw)", "\\" + word);
            case "brdrw":
                return LastBorder(@"\\brdrw\d+", @"\brdrw" + (value <= 0 ? 0 : Math.Max(10, (value + 5) / 10 * 10)).ToString(CultureInfo.InvariantCulture));
            case "brsp": return LastBorder(@"(?:\\brsp\d+)? $", @"\brsp" + value.ToString(CultureInfo.InvariantCulture) + " ");
            case "brdrcf" or "brdrsh" or "brdrbtw" or "shading" or "cfpat" or "bghoriz" or "bgvert" or "bgfdiag" or "bgbdiag" or "bgcross" or "bgdcross" or "bgdkhoriz" or "bgdkvert"
                or "bgdkfdiag" or "bgdkbdiag" or "bgdkcross" or "bgdkdcross" or "collapsed" or "sbys":
                return this with { Unwritten = "\\" + word };
            default: return this;
        }
    }

    private RtfParagraphFormat Keep(string word) =>
        this with { Keeping = string.Concat(KeepingWords.Where(known => known == word || (Keeping + "\\").Contains(known + "\\", StringComparison.Ordinal))) };

    private RtfParagraphFormat LastBorder(string part, string becomes)
    {
        var last = Regex.Match(Borders, @"[^ ]+ $");
        return last.Success ? this with { Borders = Borders[..last.Index] + new Regex(part).Replace(last.Value, becomes, 1) } : this;
    }

    /// <summary>What stands before the bullet.</summary>
    public string WrittenBefore(Func<int, int> color) => Borders + (Shade is { } shade ? @"\cbpat" + color(shade).ToString(CultureInfo.InvariantCulture) : "");

    /// <summary>What stands behind the bullet.</summary>
    public string WrittenBehind(bool directions)
    {
        var written = new StringBuilder();
        void Word(string name, int value)
        {
            if (value != 0) written.Append('\\').Append(name).Append(value.ToString(CultureInfo.InvariantCulture));
        }
        if (directions) written.Append(RightToLeft ? @"\rtlpar" : @"\ltrpar");
        written.Append(Keeping);
        Word("s", Style);
        Word("fi", FirstLineIndent);
        Word("li", LeftIndent);
        Word("ri", RightIndent);
        Word("sb", Before);
        Word("sa", After);
        if (Line != 0 || LineIsMultiple) written.Append(@"\sl").Append(Line.ToString(CultureInfo.InvariantCulture)).Append(LineIsMultiple ? @"\slmult1" : @"\slmult0");
        if (Alignment != "ql") written.Append('\\').Append(Alignment);
        return written.Append(Tabs).ToString();
    }
}

/// <summary>A list's dot, or its number: <paramref name="Kind"/> is the word that tells how it counts, and empty for a dot.</summary>
internal sealed record RtfBullet(string Kind, int Indent, int Start, string Before, string After)
{
    public string Counted(int number) => Before + Kind switch
    {
        "pnlcltr" => Letters(number).ToLowerInvariant(),
        "pnucltr" => Letters(number),
        "pnlcrm" => Roman(number).ToLowerInvariant(),
        "pnucrm" => Roman(number),
        _ => number.ToString(CultureInfo.InvariantCulture),
    } + After;

    // z is followed by aa (measured, #9089).
    private static string Letters(int number) => number <= 0 ? "" : Letters((number - 1) / 26) + (char)('A' + (number - 1) % 26);

    private static string Roman(int number)
    {
        var written = new StringBuilder();
        if (number > 3999) return number.ToString(CultureInfo.InvariantCulture);
        foreach (var (value, sign) in new[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
            for (; number >= value; number -= value) written.Append(sign);
        return written.ToString();
    }
}
