using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;
using SkiaSharp;

namespace HexIDE.Pdf;

public abstract record PdfPageItem;

public sealed record PdfGlyphRun(PdfFont Font, float Size, float X, float Baseline, string Text, ushort[] Glyphs,
    SKPoint[] Positions, uint[] Clusters) : PdfPageItem
{
    public SKColor Color { get; init; } = SKColors.Black;
}
public sealed record PdfPage(float Width, float Height, IEnumerable<PdfPageItem> Items)
{
    public IEnumerable<PdfGlyphRun> Runs => Items.OfType<PdfGlyphRun>();
}

public static class PdfPageWriter
{
    public static int Write(Stream output, IEnumerable<PdfPage> source) =>
        Write(output, source, PdfFontSubset.Create);

    internal static int Write(Stream output, IEnumerable<PdfPage> source,
        Func<PdfFont, IReadOnlySet<ushort>, byte[]?> subset)
    {
        var drawn = new Dictionary<PdfFont, HashSet<ushort>>();
        using var original = new MemoryStream();
        var count = WriteSkia(original, source, run =>
        {
            if (!drawn.TryGetValue(run.Font, out var glyphs))
                drawn.Add(run.Font, glyphs = [0]);
            glyphs.UnionWith(run.Glyphs);
        });
        if (count == 0)
            return 0;

        MemoryStream? optimized = null;
        try
        {
            if (drawn.Count != 0)
                optimized = PdfFontStreams.Rewrite(original, drawn, subset);
        }
        catch (Exception e)
        {
            // The post-pass is optional. A failed edit must never reach the caller's output.
            var reason = e is InvalidDataException ? e.Message : e.GetType().Name;
            Trace.WriteLine($"PDF font subsetting skipped. {reason}");
        }
        using (optimized)
            (optimized ?? original).WriteTo(output);
        output.Flush();
        return count;
    }

    internal static int WriteSkia(Stream output, IEnumerable<PdfPage> source, Action<PdfGlyphRun>? record = null)
    {
        using var pages = source.GetEnumerator();
        if (!pages.MoveNext())
            return 0;

        using var sink = new PdfOutputStream(output);
        using var pdf = SKDocument.CreatePdf(sink);
        sink.ThrowIfFailed();
        if (pdf is null)
            throw new IOException();
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        var pageCount = 0;
        try
        {
            do
            {
                var page = pages.Current;
                var canvas = pdf.BeginPage(page.Width, page.Height);
                canvas.Clear(SKColors.White);
                foreach (var item in page.Items)
                {
                    switch (item)
                    {
                        case PdfGlyphRun run:
                            Draw(canvas, run, paint);
                            record?.Invoke(run);
                            break;
                        case PdfPath path:
                            Draw(canvas, path, page.Width, page.Height);
                            break;
                    }
                }
                pdf.EndPage();
                sink.ThrowIfFailed();
                pageCount++;
            } while (pages.MoveNext());

            pdf.Close();
            sink.ThrowIfFailed();
            return pageCount;
        }
        catch
        {
            pdf.Abort();
            throw;
        }
    }

    // SkiaSharp calls Write and Flush from unmanaged code. Return the failure to Skia and
    // rethrow on the managed side so the caller can discard the temporary PDF.
    private sealed class PdfOutputStream(Stream output) : SKManagedWStream(output)
    {
        private ExceptionDispatchInfo? failure;

        internal void ThrowIfFailed() => failure?.Throw();

        protected override bool OnWrite(IntPtr buffer, IntPtr size)
        {
            if (failure is not null)
                return false;
            try
            {
                return base.OnWrite(buffer, size);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                failure = ExceptionDispatchInfo.Capture(e);
                return false;
            }
        }

        protected override void OnFlush()
        {
            if (failure is not null)
                return;
            try
            {
                base.OnFlush();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                failure = ExceptionDispatchInfo.Capture(e);
            }
        }
    }

    private static void Draw(SKCanvas canvas, PdfGlyphRun run, SKPaint paint)
    {
        paint.Color = run.Color;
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

    private static void Draw(SKCanvas canvas, PdfPath path, float width, float height)
    {
        using var shape = new SKPath
        {
            FillType = path.Fill?.EvenOdd == true ? SKPathFillType.EvenOdd : SKPathFillType.Winding,
        };
        foreach (var segment in path.Segments)
        {
            switch (segment)
            {
                case PdfMoveTo move:
                    shape.MoveTo(move.X, move.Y);
                    break;
                case PdfLineTo line:
                    shape.LineTo(line.X, line.Y);
                    break;
                case PdfCurveTo curve:
                    shape.CubicTo(curve.X1, curve.Y1, curve.X2, curve.Y2, curve.X, curve.Y);
                    break;
                case PdfClose:
                    shape.Close();
                    break;
            }
        }

        canvas.Save();
        try
        {
            canvas.ClipRect(new SKRect(0, 0, width, height));
            if (path.Fill is { } fill)
            {
                using var paint = new SKPaint
                {
                    Style = SKPaintStyle.Fill,
                    Color = fill.Color,
                    IsAntialias = true,
                };
                canvas.DrawPath(shape, paint);
            }
            if (path.Stroke is { } stroke)
            {
                using var effect = stroke.Dashes.Count == 0 ? null : SKPathEffect.CreateDash(stroke.Dashes.ToArray(), 0);
                using var paint = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = stroke.Width,
                    StrokeCap = stroke.Cap,
                    StrokeJoin = stroke.Join,
                    StrokeMiter = stroke.MiterLimit,
                    Color = stroke.Color,
                    IsAntialias = true,
                    PathEffect = effect,
                };
                canvas.DrawPath(shape, paint);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }
}
