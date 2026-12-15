using System.Text;
using SkiaSharp;

namespace HexIDE.Pdf;

public sealed record PdfGlyphRun(PdfFont Font, float Size, float X, float Baseline, string Text, ushort[] Glyphs,
    SKPoint[] Positions, uint[] Clusters);
public sealed record PdfPage(float Width, float Height, IEnumerable<PdfGlyphRun> Runs);

public static class PdfPageWriter
{
    public static int Write(Stream output, IEnumerable<PdfPage> source)
    {
        using var pages = source.GetEnumerator();
        if (!pages.MoveNext())
            return 0;

        using var pdf = SKDocument.CreatePdf(output);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        var pageCount = 0;
        try
        {
            do
            {
                var page = pages.Current;
                var canvas = pdf.BeginPage(page.Width, page.Height);
                canvas.Clear(SKColors.White);
                foreach (var run in page.Runs)
                    Draw(canvas, run, paint);
                pdf.EndPage();
                pageCount++;
            } while (pages.MoveNext());

            pdf.Close();
            return pageCount;
        }
        catch
        {
            pdf.Abort();
            throw;
        }
    }

    private static void Draw(SKCanvas canvas, PdfGlyphRun run, SKPaint paint)
    {
        using var font = new SKFont(run.Font.Typeface, run.Size);
        using var builder = new SKTextBlobBuilder();
        var utf8 = Encoding.UTF8.GetBytes(run.Text);
        var glyphs = builder.AllocatePositionedTextRun(font, run.Glyphs.Length, utf8.Length);
        run.Glyphs.AsSpan().CopyTo(glyphs.Glyphs);
        run.Positions.AsSpan().CopyTo(glyphs.Positions);
        utf8.AsSpan().CopyTo(glyphs.Text);
        for (var index = 0; index < run.Clusters.Length; index++)
            glyphs.Clusters[index] = (uint)Encoding.UTF8.GetByteCount(run.Text.AsSpan(0, (int)run.Clusters[index]));
        using var blob = builder.Build();
        canvas.DrawText(blob, run.X, run.Baseline, paint);
    }
}
