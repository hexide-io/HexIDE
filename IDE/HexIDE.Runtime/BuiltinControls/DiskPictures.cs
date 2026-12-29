using System;
using Avalonia;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// The folder before a DirListBox's rows and the drive in a DriveListBox (#8908). They have the size and the place of VB6's, and are drawings
/// of our own.
/// </summary>
internal static class DiskPictures
{
    private static readonly IBrush Paper = new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x82));
    private static readonly IBrush Inside = new SolidColorBrush(Color.FromRgb(0xF2, 0xC2, 0x4E));
    private static readonly IBrush Line = new SolidColorBrush(Color.FromRgb(0x8A, 0x6A, 0x1C));
    private static readonly IBrush Metal = new SolidColorBrush(Color.FromRgb(0xD6, 0xD9, 0xDD));
    private static readonly IBrush MetalSide = new SolidColorBrush(Color.FromRgb(0xA9, 0xAE, 0xB5));
    private static readonly IBrush MetalLine = new SolidColorBrush(Color.FromRgb(0x5B, 0x61, 0x69));
    private static readonly IBrush Lamp = new SolidColorBrush(Color.FromRgb(0x1E, 0x9E, 0x4A));

    /// <summary>How wide each is beside a line of 13 pixels, and how high.</summary>
    internal const double Width = 16, FolderHeight = 13, DriveHeight = 9;

    internal static void Folder(DrawingContext context, Point at, double scale, bool isOpen)
    {
        using var place = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(at.X, at.Y));
        var pen = new Pen(Line);
        context.DrawGeometry(isOpen ? Inside : Paper, pen, Shape((1.5, 11.5), (1.5, 2.5), (2.5, 1.5), (6.5, 1.5), (7.5, 3.5), (13.5, 3.5), (13.5, 11.5)));
        if (isOpen)
            context.DrawGeometry(Paper, pen, Shape((1.5, 11.5), (4, 6.5), (15.5, 6.5), (13.5, 11.5)));
        else
            context.DrawLine(pen, new Point(2, 5.5), new Point(13, 5.5));
    }

    internal static void Drive(DrawingContext context, Point at, double scale)
    {
        using var place = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(at.X, at.Y));
        var pen = new Pen(MetalLine);
        context.DrawGeometry(MetalSide, pen, Shape((0.5, 3.5), (2.5, 0.5), (15.5, 0.5), (13.5, 3.5)));
        context.DrawRectangle(Metal, pen, new Rect(0.5, 3.5, 13, 5));
        context.FillRectangle(MetalLine, new Rect(2, 6, 6, 1));
        context.FillRectangle(Lamp, new Rect(10, 5, 2, 2));
    }

    private static StreamGeometry Shape(params ReadOnlySpan<(double X, double Y)> points)
    {
        var shape = new StreamGeometry();
        using var path = shape.Open();
        path.BeginFigure(new Point(points[0].X, points[0].Y), isFilled: true);
        foreach (var (x, y) in points[1..])
            path.LineTo(new Point(x, y));
        path.EndFigure(isClosed: true);
        return shape;
    }
}
