using System.Collections.Generic;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using HexIDE.Language;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Controls;

/// <summary>
/// The folds a code window shows: a language server's, converted from <see cref="FoldingRange"/>, and the ones
/// the editor makes itself, merged into one list a <see cref="FoldingManager"/> accepts.
/// </summary>
/// <remarks>
/// The header's label is its first line's trimmed text. Server folds and member attribute runs have no title.
/// </remarks>
public static class Vb6FoldingAdapter
{
    /// <summary>Applies a server's folds and nothing else: for a document with no header of its own.</summary>
    public static void Apply(FoldingManager manager, TextDocument document, FoldingRange[] ranges) =>
        Update(manager, Merge([], FromServer(document, ranges)));

    /// <summary>Updates folds while keeping each surviving range's state, even when starts coincide.</summary>
    public static void Update(FoldingManager manager, IList<NewFolding> folds)
    {
        var states = new Dictionary<(int Start, int End), bool>();
        foreach (var section in manager.AllFoldings)
            states[(section.StartOffset, section.EndOffset)] = section.IsFolded;
        var defaults = new Dictionary<(int Start, int End), bool>();
        foreach (var fold in folds)
            defaults[(fold.StartOffset, fold.EndOffset)] = fold.DefaultClosed;

        manager.UpdateFoldings(folds, -1);

        foreach (var section in manager.AllFoldings)
        {
            var range = (section.StartOffset, section.EndOffset);
            section.IsFolded = states.TryGetValue(range, out var folded) ? folded : defaults[range];
        }
    }

    /// <summary>A server's folds as the folding manager takes them, in the server's order.</summary>
    /// <remarks>
    /// A fold must span lines: one that starts and ends on the same line, or names a line the document does
    /// not have, is skipped.
    /// Characters default to the length of their line when absent.
    /// </remarks>
    public static List<NewFolding> FromServer(TextDocument document, FoldingRange[] ranges)
    {
        var folds = new List<NewFolding>(ranges.Length);
        foreach (var r in ranges)
        {
            var startLine = r.StartLine + 1; // LSP is 0-based; AvaloniaEdit is 1-based
            var endLine   = r.EndLine   + 1;

            if (startLine < 1 || endLine > document.LineCount || endLine <= startLine)
                continue;

            var first = document.GetLineByNumber(startLine);
            var last = document.GetLineByNumber(endLine);
            folds.Add(new NewFolding(first.Offset + (r.StartCharacter ?? first.Length),
                last.Offset + (r.EndCharacter ?? last.Length)));
        }
        return folds;
    }

    /// <summary>
    /// The header's fold: from the top of the file to the end of the header's last line, or null when the
    /// header is shorter than two lines.
    /// </summary>
    /// <param name="regions">The buffer's read-only regions, header first, as returned by the reader.</param>
    /// <remarks>
    /// <para>
    /// <b>The fold stops before the header's last line break</b>, so the line after the header, the first line
    /// of code, stays a line of its own and folded the header reads as one line above the code.
    /// </para>
    /// <para>
    /// <b>A one-line header is not folded.</b> A fold hides text inside the lines it spans and leaves the first
    /// line's label in their place; on one line that label is the line itself, so folding it changes nothing a
    /// developer can see. A <c>.bas</c> whose header is its <c>Attribute VB_Name</c> line is that case.
    /// </para>
    /// </remarks>
    public static NewFolding? Header(TextDocument document, IReadOnlyList<TextRegion> regions)
    {
        // The header is the region nothing anchors, and is always first; a member's run is anchored to the line above.
        if (regions.Count == 0 || regions[0].Anchor is not null)
            return null;

        var header = regions[0];
        // Another format's reader may go by the length the header had, and text cut out of the header leaves that past the end.
        var end = Math.Min(header.End, document.TextLength);
        var last = document.GetLineByOffset(end > header.Start ? end - 1 : Math.Min(header.Start, end));
        if (last.LineNumber < 2)
            return null;
        return Spanning(document, 1, last.Offset + last.Length);
    }

    /// <summary>
    /// The fold of each region in <paramref name="runs"/>, in order: from the end of the line it hangs from to the end
    /// of its last line (hexide-io/HexIDE#273 task 4.3). For a VB6 file these are its members' attribute runs, and an
    /// orphaned run, which hangs from nothing, is not among them.
    /// </summary>
    /// <param name="runs">A buffer's regions that hang from a line; see <see cref="IReadOnlyRegionReader.HangingRegions"/>.</param>
    /// <remarks>
    /// <para>
    /// <b>The fold starts at the run's anchor, part-way along a line</b>, because folded, the run is hidden the way
    /// VB6 hid it: in a marker at the end of the declaration it belongs to. A line-start fold, as the
    /// header's is, would fold the run under its first attribute line instead, which is the text being hidden.
    /// </para>
    /// <para>
    /// <b>It ends at the end of the run's last line, before its line break</b>, as the header's does, so the line
    /// after the run stays a line of its own and the described line folded reads as one line above it.
    /// </para>
    /// <para>
    /// <b>It has no title</b>, so the folding manager draws its own <c>...</c> box, which needs no translating.
    /// A run's first line in the label would be the attribute text the fold is there to
    /// hide.
    /// </para>
    /// <para>
    /// <b>A server's fold of the procedure contains it</b>, from the end of the declaration's text to the end of
    /// <c>End Sub</c>, so <see cref="Merge"/> keeps both and the run's nests inside the procedure's. Two runs' folds
    /// never meet: the line above a run is never an attribute line, or the two would be one run.
    /// </para>
    /// </remarks>
    public static List<NewFolding> HangingRegions(IReadOnlyList<HangingRegion> runs)
    {
        var folds = new List<NewFolding>();
        foreach (var run in runs)
        {
            // The length is defensive (#273 task 4.3 review): a run that describes a member ends on a line that holds
            // `Attribute`, so its fold is never empty, and Merge drops an empty fold anyway.
            if (run.LastContentEnd > run.Anchor)
                folds.Add(new NewFolding(run.Anchor, run.LastContentEnd));
        }
        return folds;
    }

    /// <summary>
    /// The editor's own folds and a server's, as one list the folding manager accepts.
    /// </summary>
    /// <param name="own">
    /// The folds the editor makes itself, which a server's answer never displaces: the header's, and each
    /// member's attribute run (hexide-io/HexIDE#273 task 4.3).
    /// </param>
    /// <param name="server">A server's folds, possibly none.</param>
    /// <remarks>
    /// <para>
    /// <b>Merged into every application, an empty or absent server answer included.</b> Applying a server's
    /// answer replaces every fold the manager holds, so a header fold applied once would vanish the next time
    /// a server answered, or answered nothing.
    /// </para>
    /// <para>
    /// <b>A server fold that partly overlaps one of the editor's own is dropped</b>, because two folds that
    /// cross cannot both be collapsed. One that sits wholly inside it or wholly contains it is kept, as any
    /// nested fold is.
    /// </para>
    /// <para>
    /// <b>Sorted by start, the longer first where two start together</b>: the manager throws on a list that is
    /// not sorted by start, and the outer of two nested folds has to precede the inner. A zero-length fold is
    /// dropped, which the manager does silently anyway.
    /// </para>
    /// </remarks>
    public static List<NewFolding> Merge(IReadOnlyList<NewFolding> own, IEnumerable<NewFolding> server)
    {
        var merged = new List<NewFolding>();
        foreach (var fold in own)
        {
            if (fold.EndOffset > fold.StartOffset)
                merged.Add(fold);
        }
        foreach (var fold in server)
        {
            if (fold.EndOffset <= fold.StartOffset)
                continue;
            var crosses = false;
            foreach (var mine in own)
            {
                if (Crosses(fold, mine))
                {
                    crosses = true;
                    break;
                }
            }
            if (!crosses)
                merged.Add(fold);
        }
        merged.Sort((a, b) => a.StartOffset != b.StartOffset
            ? a.StartOffset.CompareTo(b.StartOffset)
            : b.EndOffset.CompareTo(a.EndOffset));
        return merged;
    }

    /// <summary>True when the two folds overlap without one containing the other.</summary>
    private static bool Crosses(NewFolding a, NewFolding b) =>
        a.StartOffset < b.EndOffset && b.StartOffset < a.EndOffset
        && !(a.StartOffset <= b.StartOffset && a.EndOffset >= b.EndOffset)
        && !(b.StartOffset <= a.StartOffset && b.EndOffset >= a.EndOffset);

    private static NewFolding Spanning(TextDocument document, int startLine, int endOffset)
    {
        var firstLine = document.GetLineByNumber(startLine);
        var label = document.GetText(firstLine.Offset, firstLine.Length).Trim();
        if (string.IsNullOrEmpty(label))
            label = "...";
        return new NewFolding(firstLine.Offset, endOffset) { Name = label };
    }
}
