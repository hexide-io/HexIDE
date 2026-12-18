using SkiaSharp;

namespace HexIDE.Pdf;

public sealed record PdfPath(IReadOnlyList<PdfPathSegment> Segments) : PdfPageItem
{
    public PdfStroke? Stroke { get; init; }
    public PdfFill? Fill { get; init; }
}

public abstract record PdfPathSegment;
public sealed record PdfMoveTo(float X, float Y) : PdfPathSegment;
public sealed record PdfLineTo(float X, float Y) : PdfPathSegment;
public sealed record PdfCurveTo(float X1, float Y1, float X2, float Y2, float X, float Y) : PdfPathSegment;
public sealed record PdfClose : PdfPathSegment;

public sealed record PdfStroke(float Width, SKColor Color, SKStrokeCap Cap, SKStrokeJoin Join)
{
    public IReadOnlyList<float> Dashes { get; init; } = [];
    public float MiterLimit { get; init; } = 10;
}

public sealed record PdfFill(SKColor Color, bool EvenOdd);
