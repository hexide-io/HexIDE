using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.VisualTree;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

public class VBShape : Control, ICustomHitTest
{
    public static readonly StyledProperty<ShapeTypes> ShapeTypeProperty = AvaloniaProperty.Register<VBShape, ShapeTypes>("ShapeType");

    public static readonly StyledProperty<double> BorderWidthProperty = AvaloniaProperty.Register<VBShape, double>("BorderWidth");

    public static readonly StyledProperty<VBColor> FillColorProperty = AvaloniaProperty.Register<VBShape, VBColor>("FillColor");

    public static readonly StyledProperty<VBColor> BorderColorProperty = AvaloniaProperty.Register<VBShape, VBColor>("BorderColor");

    public static readonly StyledProperty<BorderStyles> BorderStyleProperty = AvaloniaProperty.Register<VBShape, BorderStyles>("BorderStyle");

    public static readonly StyledProperty<FillStyles> FillStyleProperty = AvaloniaProperty.Register<VBShape, FillStyles>("FillStyle");

    public static readonly StyledProperty<VBColor> BackColorProperty = AvaloniaProperty.Register<VBShape, VBColor>("BackColor");

    public static readonly StyledProperty<BackStyles> BackStyleProperty = AvaloniaProperty.Register<VBShape, BackStyles>("BackStyle");

    public ShapeTypes ShapeType
    {
        get => GetValue(ShapeTypeProperty);
        set => SetValue(ShapeTypeProperty, value);
    }

    public double BorderWidth
    {
        get => GetValue(BorderWidthProperty);
        set => SetValue(BorderWidthProperty, value);
    }

    public VBColor FillColor
    {
        get => GetValue(FillColorProperty);
        set => SetValue(FillColorProperty, value);
    }

    public VBColor BorderColor
    {
        get => GetValue(BorderColorProperty);
        set => SetValue(BorderColorProperty, value);
    }

    public BorderStyles BorderStyle
    {
        get => GetValue(BorderStyleProperty);
        set => SetValue(BorderStyleProperty, value);
    }

    public FillStyles FillStyle
    {
        get => GetValue(FillStyleProperty);
        set => SetValue(FillStyleProperty, value);
    }

    public VBColor BackColor
    {
        get => GetValue(BackColorProperty);
        set => SetValue(BackColorProperty, value);
    }

    public BackStyles BackStyle
    {
        get => GetValue(BackStyleProperty);
        set => SetValue(BackStyleProperty, value);
    }

    // Like Line, keep the program's mode for readback and paint with Copy Pen (#8351).
    internal int? DrawMode { get; set; } = 13;

    static VBShape()
    {
        AffectsRender<VBShape>(Looks);
    }

    private static readonly AvaloniaProperty[] Looks =
    [
        ShapeTypeProperty, BorderWidthProperty, FillColorProperty, BorderColorProperty, BorderStyleProperty, FillStyleProperty, BackColorProperty, BackStyleProperty,
    ];

    // VB6 uses a quarter-side ellipse diameter, truncated (#916, oracle PR #5220).
    internal static int RoundedCorner(int width, int height) => Math.Min(width, height) / 4;

    // What's drawn: the part of the shape and its border that's inside its container, from there on the shape. Null until it's wanted, and
    // again after a change. Filled is the inside of a pattern, whose gaps are the shape's too.
    private Drawing? picture;
    private sealed record Drawing(PixelSize Size, PixelRect Part, PixelPoint Grid, WriteableBitmap Bitmap, IReadOnlyList<PenShapes.Row> Filled);
    private Control? container;
    private Rect? viewport;
    private const int Large = 1 << 22;

    public VBShape() => EffectiveViewportChanged += (_, e) =>
    {
        viewport = e.EffectiveViewport;
        if (Bounds.Width * Bounds.Height > Large) InvalidateVisual();
    };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        container = this.GetVisualParent() as Control;
        if (container is not null) container.SizeChanged += ContainerSized;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (container is not null) container.SizeChanged -= ContainerSized;
        container = null;
        LetGo();
    }

    private void LetGo()
    {
        picture?.Bitmap.Dispose();
        picture = null;
    }

    private void ContainerSized(object? sender, SizeChangedEventArgs e) => InvalidateVisual();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (Array.IndexOf(Looks, change.Property) >= 0) LetGo();
        else if (change.Property == BoundsProperty) InvalidateVisual(); // Another part may show, and a pattern's lines stay where they are on the form.
    }

    // Half of a wide border is outside the shape, unless it's an inside one.
    internal int Around => BorderStyle is BorderStyles.Transparent or BorderStyles.InsideSolid ? 0 : Math.Max(1, (int)BorderWidth) / 2;

    /// <summary>What it's drawn as now, for a test to see whether it's drawn again.</summary>
    internal WriteableBitmap? Drawn => picture?.Bitmap;

    private Drawing? Picture()
    {
        if (Bounds.Width < 1 || Bounds.Height < 1)
            return null;
        var size = new PixelSize((int)Math.Round(Bounds.Width), (int)Math.Round(Bounds.Height));
        var at = new PixelPoint((int)Math.Round(Bounds.X), (int)Math.Round(Bounds.Y));
        var part = new PixelRect(-Around, -Around, size.Width + 2 * Around, size.Height + 2 * Around);
        if (container is { Bounds.Size: var inside })
            part = part.Intersect(new(-at.X, -at.Y, (int)Math.Ceiling(inside.Width), (int)Math.Ceiling(inside.Height)));
        // Of a large one only what's to be seen, as on a drawing board that's scrolled in its frame.
        if ((long)part.Width * part.Height > Large && viewport is { } seen)
            part = part.Intersect(PixelRect.FromRect(seen, 1));
        if (part.Width < 1 || part.Height < 1)
            return null;
        var grid = FillStyle > FillStyles.Transparent ? at : default;
        if (picture is null || picture.Size != size || picture.Part != part || picture.Grid != grid)
        {
            LetGo();
            picture = Draw(size, part, grid);
        }
        return picture;
    }

    public override void Render(DrawingContext context)
    {
        if (Picture() is not { } drawn)
            return;
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            context.DrawImage(drawn.Bitmap, new Rect(new Point(drawn.Part.X, drawn.Part.Y), drawn.Bitmap.Size));
    }

    /// <summary>The mouse meets what's drawn, and not the empty middle or the corners beside a circle.</summary>
    public bool HitTest(Point point)
    {
        if (Picture() is not { } drawn)
            return false;
        var (x, y) = ((int)Math.Floor(point.X) - drawn.Part.X, (int)Math.Floor(point.Y) - drawn.Part.Y);
        if (x < 0 || y < 0 || x >= drawn.Part.Width || y >= drawn.Part.Height)
            return false;
        using var buffer = drawn.Bitmap.Lock();
        return Marshal.ReadInt32(buffer.Address, y * buffer.RowBytes + x * 4) != 0 || drawn.Filled.Any(row => row.Y == y && x >= row.Left && x < row.Right);
    }

    // The pixels Windows lights for VB6 at 96 DPI, larger ones at a greater scaling, as Circle and the Line control have them:
    // docs/vb6-fidelity-oracle/a-shapes-border-and-fill-and-an-images-border.md.
    private Drawing Draw(PixelSize size, PixelRect part, PixelPoint grid)
    {
        var (width, height) = (size.Width, size.Height);
        const int invisible = 5, inside = 6;
        var wide = Math.Max(1, (int)BorderWidth);
        // Its DrawStyle. Only a pen one pixel wide is dashed.
        var style = BorderStyle switch
        {
            BorderStyles.Transparent => invisible,
            BorderStyles.InsideSolid => inside,
            _ => wide > 1 ? 0 : (int)BorderStyle - 1,
        };
        // Everything from here on is counted from the corner of the part that shows.
        var (across, down) = (part.Width, part.Height);
        var pixels = new int[checked(across * down)];
        var filled = new List<PenShapes.Row>();

        int left = -part.X, top = -part.Y;
        if (ShapeType is ShapeTypes.Square or ShapeTypes.Circle or ShapeTypes.RoundedSquare)
        {
            var side = Math.Min(width, height);
            (left, top) = (left + (width - side) / 2, top + (height - side) / 2);
            width = height = side;
        }

        var (edge, fill, back) = (Argb(BorderColor), Argb(FillColor), BackStyle == BackStyles.Opaque ? Argb(BackColor) : 0);
        // The lines of a pattern stand on the form's own grid, and not on the shape's.
        var (columns, rows) = (grid.X + part.X, grid.Y + part.Y);
        var fills = FillStyle != FillStyles.Transparent || back != 0;

        if (ShapeType is ShapeTypes.Rectangle or ShapeTypes.Square)
            Box();
        else
            Curve();

        var bitmap = new WriteableBitmap(new PixelSize(across, down), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var buffer = bitmap.Lock())
            for (var y = 0; y < down; y++)
                Marshal.Copy(pixels, y * across, IntPtr.Add(buffer.Address, y * buffer.RowBytes), across);
        return new(size, part, grid, bitmap, filled);

        void Box()
        {
            if (style == invisible)
            {
                // Without an edge it's a pixel smaller.
                Brush(Rows(left, top, left + width - 1, top + height - 1));
                return;
            }
            if (wide == 1)
            {
                Brush(Rows(left + 1, top + 1, left + width - 1, top + height - 1));
                var (first, last) = (PenShapes.Place.Pixel(left, top), PenShapes.Place.Pixel(left + width - 1, top + height - 1));
                Stroke([new(last.X, first.Y), first, new(first.X, last.Y), last, new(last.X, first.Y)]);
                return;
            }
            // A wide edge has square corners, and reaches out half its width unless it's an inside one.
            var out1 = style == inside ? 0 : wide / 2;
            var out2 = style == inside ? 0 : (wide - 1) / 2;
            Pen(Rows(left - out1, top - out1, left + width + out2, top + height + out2));
            var inner = Rows(left - out1 + wide, top - out1 + wide, left + width + out2 - wide, top + height + out2 - wide);
            foreach (var row in inner)
                Array.Clear(pixels, row.Y * across + row.Left, row.Right - row.Left);
            Brush(inner);
        }

        void Curve()
        {
            var first = PenShapes.Place.Pixel(left, top);
            var last = PenShapes.Place.Pixel(left + width - 1, top + height - 1);
            if (style == inside && wide > 1)
            {
                if (wide > Math.Min(width, height))
                {
                    // A pen wider than the shape fills it.
                    Pen(PenShapes.Fill([Outline(first, last + new PenShapes.Place(16, 16)).Points], across, down));
                    return;
                }
                var half = wide * 8L;
                (first, last) = (first + new PenShapes.Place(half, half), last + new PenShapes.Place(16 - half, 16 - half));
            }
            else if (style == invisible)
                (first, last) = (first - new PenShapes.Place(4, 4), last - new PenShapes.Place(12, 12));
            var run = Outline(first, last);
            // Windows widens the straight pieces of a shape it fills, and the curve itself of one it doesn't.
            var band = style == invisible || wide == 1 ? null
                : PenShapes.Fill(PenShapes.Thick(fills ? run with { Ways = null } : run, wide, closed: true), across, down);
            if (fills)
                Brush(PenShapes.Fill([run.Points], across, down));
            if (band is not null)
                Pen(band);
            else if (style != invisible)
                Stroke(run.Points);
        }

        PenShapes.Run Outline(PenShapes.Place first, PenShapes.Place last)
        {
            if (ShapeType is ShapeTypes.Oval or ShapeTypes.Circle)
                return PenShapes.Ellipse(first, last);
            // The corner shrinks with the outline, by as much as that's smaller than the shape. Rounded so, a single pixel differs from VB6
            // in all the rounded shapes measured.
            long Corner(long outline, int size) => (RoundedCorner(width, height) * outline + (style == 0 ? size - 1 : 0)) / size;
            return PenShapes.Rounded(first, last, new(Corner(last.X - first.X, width), Corner(last.Y - first.Y, height)));
        }

        IReadOnlyList<PenShapes.Row> Rows(int from, int above, int to, int below)
        {
            var some = new List<PenShapes.Row>();
            (from, to) = (Math.Max(from, 0), Math.Min(to, across));
            for (var y = Math.Max(above, 0); y < Math.Min(below, down) && from < to; y++)
                some.Add(new(y, from, to));
            return some;
        }

        void Pen(IEnumerable<PenShapes.Row> some)
        {
            foreach (var row in some)
                pixels.AsSpan(row.Y * across + row.Left, row.Right - row.Left).Fill(edge);
        }

        void Stroke(IReadOnlyList<PenShapes.Place> points)
        {
            foreach (var (x, y, index) in PenShapes.Thin(points, across, down))
                pixels[y * across + x] = PenShapes.IsDash(style, index) ? edge : back;
        }

        void Brush(IEnumerable<PenShapes.Row> some)
        {
            if (!fills)
                return;
            foreach (var row in some)
            {
                if (FillStyle > FillStyles.Transparent && back == 0) filled.Add(row);
                for (var x = row.Left; x < row.Right; x++)
                    pixels[row.Y * across + x] = FillStyle switch
                    {
                        FillStyles.Solid => fill,
                        FillStyles.Transparent => back,
                        _ => PenShapes.IsHatch((int)FillStyle, x + columns, row.Y + rows) ? fill : back,
                    };
            }
        }
    }

    private static int Argb(VBColor colour) =>
        colour.ToBrush() is ISolidColorBrush { Color: var c } ? unchecked((int)(0xFF000000 | (uint)c.R << 16 | (uint)c.G << 8 | c.B)) : 0;

    public IReadOnlyList<PropertyClass> AccessibleProperties { get; } =
    [
        VBProperties.LeftProperty,
        VBProperties.TopProperty,
        VBProperties.WidthProperty,
        VBProperties.HeightProperty
    ];

    public Vb6Value? GetPropertyValue(PropertyClass property)
    {
        if (property == VBProperties.LeftProperty)
            return (int)Canvas.GetLeft(this);
        if (property == VBProperties.TopProperty)
            return (int)Canvas.GetTop(this);
        if (property == VBProperties.WidthProperty)
            return (int)this.Width;
        if (property == VBProperties.HeightProperty)
            return (int)this.Height;
        return null;
    }

    public void SetPropertyValue(PropertyClass property, Vb6Value value)
    {
        if (property == VBProperties.LeftProperty)
            Canvas.SetLeft(this, value.Value as int? ?? value.Value as float? ?? value.Value as double? ?? 0);
        if (property == VBProperties.TopProperty)
            Canvas.SetTop(this, value.Value as int? ?? value.Value as float? ?? value.Value as double? ?? 0);
        if (property == VBProperties.WidthProperty)
            this.Width = value.Value as int? ?? value.Value as float? ?? value.Value as double? ?? 0;
        if (property == VBProperties.HeightProperty)
            this.Height = value.Value as int? ?? value.Value as float? ?? value.Value as double? ?? 0;
    }
}
