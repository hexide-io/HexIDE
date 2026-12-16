using System.Collections.Immutable;
using HexIDE.Language;

namespace HexIDE.Printing;

internal sealed record PrintSourceLine(string Text, int OriginalLine, int OriginalOffset, string BeforeSelection = "");
internal sealed record PrintModuleSnapshot(string Name, ImmutableArray<PrintSourceLine> Lines);
internal sealed record PrintSnapshot(ImmutableArray<PrintModuleSnapshot> Modules);
internal readonly record struct PrintSelection(int Start, int Length, bool IsRectangular = false);
internal enum PrintSnapshotFailure { MissingContext, EmptySelection, RectangularSelection, InvalidSelection }

internal sealed class PrintSnapshotException(PrintSnapshotFailure failure) : Exception
{
    public PrintSnapshotFailure Failure { get; } = failure;
}

internal sealed class PrintSnapshotCapture(IEditorService editors)
{
    public PrintSnapshot Module(DocumentIdentity? document) =>
        new([Capture(document ?? throw new PrintSnapshotException(PrintSnapshotFailure.MissingContext), null)]);

    public PrintSnapshot Project(ProjectDefinition? project)
    {
        if (project is null)
            throw new PrintSnapshotException(PrintSnapshotFailure.MissingContext);

        var modules = DocumentLookup.DocumentsOf(project).Select(document => Capture(document, null)).ToImmutableArray();
        if (modules.IsEmpty)
            throw new PrintSnapshotException(PrintSnapshotFailure.MissingContext);
        return new PrintSnapshot(modules);
    }

    public PrintSnapshot Selection(DocumentIdentity? document, PrintSelection selection)
    {
        if (document is null)
            throw new PrintSnapshotException(PrintSnapshotFailure.MissingContext);
        if (selection.IsRectangular)
            throw new PrintSnapshotException(PrintSnapshotFailure.RectangularSelection);
        var module = Capture(document, selection);
        if (module.Lines.IsEmpty)
            throw new PrintSnapshotException(PrintSnapshotFailure.EmptySelection);
        return new PrintSnapshot([module]);
    }

    // Capture on the editor thread. The provider's read-only regions describe the serialization
    // header and hidden attributes, in the same coordinates as the code window.
    private PrintModuleSnapshot Capture(DocumentIdentity document, PrintSelection? selection)
    {
        var source = DocumentContent.TextOf(document, editors.FindOpenCode(document));
        var start = selection?.Start ?? 0;
        var length = selection?.Length ?? source.Text.Length;
        if (start < 0 || length < 0 || start > source.Text.Length || length > source.Text.Length - start)
            throw new PrintSnapshotException(PrintSnapshotFailure.InvalidSelection);
        if (selection.HasValue && length == 0)
            throw new PrintSnapshotException(PrintSnapshotFailure.EmptySelection);

        var end = start + length;
        var lines = ImmutableArray.CreateBuilder<PrintSourceLine>();
        var regionIndex = 0;
        foreach (var line in LinesOf(source.Text))
        {
            while (regionIndex < source.Regions.Count && source.Regions[regionIndex].End <= line.Offset
                   && !source.Regions[regionIndex].OpenEnded)
                regionIndex++;
            if (regionIndex < source.Regions.Count && source.Regions[regionIndex].Touches(line.Offset, line.Length))
                continue;
            if (selection.HasValue && (line.Offset >= end || line.Offset + line.TotalLength <= start))
                continue;

            var from = Math.Clamp(start, line.Offset, line.Offset + line.Length);
            var to = Math.Clamp(end, from, line.Offset + line.Length);
            lines.Add(new PrintSourceLine(source.Text[from..to], line.LineNumber, from, source.Text[line.Offset..from]));
        }

        return new PrintModuleSnapshot(document.Name, lines.ToImmutable());
    }

    /// <summary>
    /// The text's lines as the code window counts them: split at CR LF, CR or LF, with a last line after the final
    /// break even when it is empty. Read without AvaloniaEdit's <c>TextDocument</c>, which checks the dispatcher's
    /// thread, so a snapshot can be taken on any thread (#7163, #7152).
    /// </summary>
    private const char CarriageReturn = (char)13;
    private const char LineFeed = (char)10;

    private static IEnumerable<(int Offset, int Length, int TotalLength, int LineNumber)> LinesOf(string text)
    {
        var offset = 0;
        var number = 1;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] is not (CarriageReturn or LineFeed))
                continue;
            var delimiter = text[index] == CarriageReturn && index + 1 < text.Length && text[index + 1] == LineFeed ? 2 : 1;
            yield return (offset, index - offset, index - offset + delimiter, number++);
            index += delimiter - 1;
            offset = index + 1;
        }
        yield return (offset, text.Length - offset, text.Length - offset, number);
    }
}
