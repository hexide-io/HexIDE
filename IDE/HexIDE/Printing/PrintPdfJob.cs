using System.Collections.Immutable;
using HexIDE.Pdf;

namespace HexIDE.Printing;

internal sealed class PrintPdfJob : IDisposable
{
    private readonly PrintSnapshot snapshot;
    private readonly PrintLayoutSettings settings;
    private readonly PrintText text;

    public PrintPdfJob(PrintSnapshot snapshot, PrintLayoutSettings settings, string requestedFamily, string editorFamily,
        IPdfFontSource? source = null, IReadOnlyList<string>? platformFamilies = null)
    {
        PrintLayout.Body(settings);
        this.snapshot = snapshot;
        this.settings = settings;
        text = new PrintText(snapshot, settings, requestedFamily, editorFamily, source ?? new PdfFontSource(), platformFamilies);
    }

    // Available to the caller before it opens an output stream.
    public ImmutableArray<PdfFontSubstitution> Substitutions => text.Substitutions;

    public int Write(Stream output) => PdfPageWriter.Write(output, PrintLayout.Pages(snapshot, settings, text)
        .Select(page => new PdfPage((float)settings.PaperWidth, (float)settings.PaperHeight, Runs(page))));

    private IEnumerable<PdfGlyphRun> Runs(PrintPage page)
    {
        foreach (var row in page.Rows)
        {
            foreach (var run in Shape(row.Text, row.X, row.Baseline))
                yield return run;
            if (row.OriginalLine is { } number)
                foreach (var run in Shape(PrintLayout.NumberText(number), page.Body.X, row.Baseline))
                    yield return run;
        }
    }

    private IEnumerable<PdfGlyphRun> Shape(string value, double x, double y)
    {
        foreach (var run in text.Shape(value, settings.FontSize))
        {
            if (run.Glyphs.Length == 0)
                continue;
            yield return new PdfGlyphRun(run.Font, (float)settings.FontSize, (float)x, (float)y, run.Text,
                run.Glyphs, run.Positions, run.Clusters);
            x += run.Width;
        }
    }

    public void Dispose() => text.Dispose();
}
