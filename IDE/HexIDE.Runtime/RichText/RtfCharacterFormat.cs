namespace HexIDE.Runtime.RichText;

/// <summary>What a letter looks like, and its language. A letter keeps its font's character set and family with the name (measured, #9004).</summary>
internal sealed record RtfCharacterFormat(
    string FontName = "MS Sans Serif", int HalfPoints = 17, int Color = 0,
    bool Bold = false, bool Italic = false, bool Underline = false,
    bool StrikeThrough = false, bool Protected = false, float PointSize = 8.25f)
{
    /// <summary>Null where the RTF names none, which isn't the same as 0.</summary>
    public int? Charset { get; init; } = 0;
    public string Family { get; init; } = @"\fnil";
    public int Language { get; init; } = 1033;

    /// <summary>Which line it is, as RTF has the word. SelUnderline takes it off and puts the same one back (measured, #9089).</summary>
    public string UnderlineKind { get; init; } = "ul";
    /// <summary>Black by name, which isn't the same as no colour of its own.</summary>
    public bool OwnBlack { get; init; }
    /// <summary>The colour behind the letter.</summary>
    public int? Highlight { get; init; }
    /// <summary>"super", "sub" or neither.</summary>
    public string Script { get; init; } = "";
    /// <summary>Half points above the line, or below it.</summary>
    public int Offset { get; init; }
    public int Spacing { get; init; }
    public int Kerning { get; init; }
    public int Animation { get; init; }
    /// <summary>The words that are on or off, each with a space before it, in the order in which VB6 writes them.</summary>
    public string Effects { get; init; } = "";
    /// <summary>A word that VB6 would write for this letter and HexIDE can't yet.</summary>
    public string? Unwritten { get; init; }

    /// <summary>In VB6's order (measured, #9089). It writes the offset behind them.</summary>
    internal static readonly string[] EffectWords = ["scaps", "caps", "v", "outl", "shad", "embo", "impr", "disabled", "revised", "deleted"];

    public bool Has(string effect) => Effects.Split(' ').Contains(effect);

    public RtfCharacterFormat WithEffect(string effect, bool on) =>
        this with { Effects = string.Concat(EffectWords.Where(word => word == effect ? on : Has(word)).Select(word => " " + word)) };

    public RtfFont Font => new(FontName, Charset, Family);

    /// <summary>In another font by its name, as SelFontName gives it: a symbol font has its own character set, any other 0.</summary>
    public RtfCharacterFormat InFont(string name) => this with
    {
        FontName = name,
        Charset = RtfDocument.CharsetByName(name) == 2 ? 2 : 0,
        Family = @"\fnil",
    };
}

internal readonly record struct RtfFont(string Name, int? Charset, string Family);

/// <summary>
/// The code page and the languages that a document's first line names (measured, #9004): a new box's has 1252 and 1033, a text given by Text
/// none, and a read one its own. <paramref name="TabWidth"/> is there where it isn't the usual half inch. <paramref name="Bidi"/> tells that a line has gone from right to left, after which every line names its direction (measured, #9089).
/// </summary>
internal readonly record struct RtfHeader(int? CodePage = null, int? Language = null, int? FarEastLanguage = null, int? TabWidth = null, bool Bidi = false)
{
    public static readonly RtfHeader OfANewBox = new(1252, 1033);
}

internal sealed record RtfRun(string Text, RtfCharacterFormat Format)
{
    public RtfParagraphFormat Paragraph { get; init; } = new();
}
