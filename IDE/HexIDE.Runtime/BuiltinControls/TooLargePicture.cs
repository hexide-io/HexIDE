using Avalonia;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// What a PictureBox or an Image draws in place of a picture too large to decode under its limit (#5461): a small framed
/// cross at the picture's top left, so the picture is seen to be missing rather than taken to be blank. VB6 has no such
/// glyph: it draws the picture, up to its own limit.
/// </summary>
internal sealed class TooLargePicture : IImage
{
    public static TooLargePicture Instance { get; } = new();

    private const double Side = 16;

    public Size Size => new(Side, Side);

    public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) => Draw(context, destRect.TopLeft);

    /// <summary>Draws the glyph with its top left at <paramref name="origin"/>.</summary>
    public static void Draw(DrawingContext context, Point origin)
    {
        var frame = new Rect(origin, new Size(Side, Side)).Deflate(0.5);
        var face = VBColor.FromSystemColor(VbSystemColor.Window).ToBrush();
        var line = new Pen(VBColor.FromSystemColor(VbSystemColor.Btnshadow).ToBrush());
        var cross = new Pen(VBColor.FromSystemColor(VbSystemColor.Windowtext).ToBrush(), 1.5);
        context.DrawRectangle(face, line, frame);
        var inner = frame.Deflate(4);
        context.DrawLine(cross, inner.TopLeft, inner.BottomRight);
        context.DrawLine(cross, inner.TopRight, inner.BottomLeft);
    }
}
