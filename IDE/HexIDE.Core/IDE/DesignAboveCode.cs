using HexIDE.Language;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

/// <summary>
/// The read-only text of an add-in's form: its design, to the last character in front of the code, and below that whatever the format
/// of the project's code guards.
/// </summary>
/// <remarks>
/// <b>Only the design's length tells where it ends.</b> The format of the code knows its own headers, counts them in whole lines, and
/// finds them again in a text that comes in. It can do none of that for an add-in's design, so its last line could be typed in, and a
/// whole file could go in as code (#8929). A design the format does recognise, as a <c>.frm</c>'s in an add-in's project, is left to it.
/// </remarks>
internal sealed class DesignAboveCode(ProjectDefinition project, ModuleDefinition? module) : IReadOnlyRegionReader, IReadOnlyRegionRules
{
    private readonly IReadOnlyRegionReader reader = ProjectFormats.CodeReaderOf(project, module);
    private readonly IReadOnlyRegionRules? rules = ProjectFormats.CodeRulesOf(project, module);

    private bool IsRecognised(string text, int prefixLength) =>
        prefixLength <= 0 || prefixLength > text.Length
        || HeaderOf(reader.Regions(text[..prefixLength], 0)) is { } alone && alone.End == prefixLength
           && HeaderOf(reader.Regions(text, prefixLength)) is { } header && header.End >= prefixLength;

    private static TextRegion? HeaderOf(IReadOnlyList<TextRegion> regions) =>
        regions.Count > 0 && regions[0] is { Start: 0, Anchor: null } ? regions[0] : null;

    public IReadOnlyList<TextRegion> Regions(string text, int prefixLength) =>
        WithDesign(text, prefixLength, reader.Regions(text, prefixLength));

    public IReadOnlyList<TextRegion> Regions(string text, int prefixLength, bool prefixIsEntireHeader) =>
        WithDesign(text, prefixLength, reader.Regions(text, prefixLength, prefixIsEntireHeader));

    private IReadOnlyList<TextRegion> WithDesign(string text, int prefixLength, IReadOnlyList<TextRegion> found)
    {
        if (IsRecognised(text, prefixLength))
            return found;
        // Lines at the top of the code that are the format's own header stay guarded with it. Text goes in right behind the design
        // otherwise, where the code begins, also where that's within a line.
        var design = HeaderOf(found) is { } header && header.End > prefixLength ? header : new TextRegion(0, prefixLength);
        return [design, .. found.Where(region => region.Start >= design.End)];
    }

    public IReadOnlyList<HangingRegion> HangingRegions(string text, int prefixLength) => reader.HangingRegions(text, prefixLength);

    public int CommentStart(string text, HangingRegion region) => reader.CommentStart(text, region);

    public bool StartsHangingRegion(ReadOnlySpan<char> line) => reader.StartsHangingRegion(line);

    public int? LineToHangFrom(string text, HangingRegion region, string inserted) => reader.LineToHangFrom(text, region, inserted);

    public ContentReplacement? Replace(string current, int prefixLength, string incoming)
    {
        if (IsRecognised(current, prefixLength))
            return rules?.Replace(current, prefixLength, incoming);
        // The code alone can't be told from a changed design, so anything but the document's own design is refused.
        var (design, code) = (current[..prefixLength], current[prefixLength..]);
        if (EndOfDesign(design, incoming) is not { } end)
            return new ContentReplacement(null, "The content doesn't begin with the document's header as the document has it, and "
                + "only the IDE changes that. Send the whole file as it was read, with only the code changed.", HeaderKept: false);
        // The two can meet within a line end, its \r the design's and its \n the code's. The incoming one has been passed as a whole.
        var half = design[^1] == '\r' && code.StartsWith('\n') ? "\n" : "";
        var replaced = ContentReplacementRules.Replace(code, "", half + WithLineEndsOf(code[half.Length..], incoming[end..]), reader, rules);
        return replaced.NewText is { } text ? replaced with { NewText = design + text } : replaced;
    }

    // Where the code begins in a text that opens with this design, whatever its line ends are: what comes in has one kind throughout.
    private static int? EndOfDesign(string design, string incoming)
    {
        var (at, end) = (0, 0);
        while (at < design.Length)
        {
            if (end == incoming.Length || SourceLines.IsLineEnd(design[at]) != SourceLines.IsLineEnd(incoming[end]))
                return null;
            if (SourceLines.IsLineEnd(design[at]))
                (at, end) = (PastLineEnd(design, at), PastLineEnd(incoming, end));
            else if (design[at++] != incoming[end++])
                return null;
        }
        return end;
    }

    private static int PastLineEnd(string text, int at) => text[at] == '\r' && at + 1 < text.Length && text[at + 1] == '\n' ? at + 2 : at + 1;

    private static string WithLineEndsOf(string code, string incoming) =>
        code.Contains("\r\n", StringComparison.Ordinal) ? string.Join("\r\n", SourceLines.Split(incoming))
        : code.Contains('\n') ? string.Join('\n', SourceLines.Split(incoming))
        : code.Contains('\r') ? string.Join('\r', SourceLines.Split(incoming))
        : incoming;

    public string? RangeEditRefusal(string before, string after, int prefixLength) => rules?.RangeEditRefusal(before, after, prefixLength);

    public string? DescribeRegions(string text, int prefixLength, IReadOnlyList<TextRegion> regions) =>
        rules?.DescribeRegions(text, prefixLength, regions);

    public bool RenameMayWrite(string text, int prefixLength, IReadOnlyList<TextChange> changes, TextChange edit) =>
        rules?.RenameMayWrite(text, prefixLength, changes, edit) == true;

    public bool HeaderDeclares(string text, int prefixLength, string name) => rules?.HeaderDeclares(text, prefixLength, name) == true;
}
