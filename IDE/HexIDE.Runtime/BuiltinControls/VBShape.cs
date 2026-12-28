using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

public class VBShape : Control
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
        AffectsRender<VBShape>(ShapeTypeProperty,
            BorderWidthProperty,
            FillColorProperty,
            BorderColorProperty,
            BorderStyleProperty,
            FillStyleProperty,
            BackColorProperty,
            BackStyleProperty);
    }

    /// <summary>
    /// The dash pattern for a border style, or null for the two that draw a continuous line.
    ///
    /// NOT oracle-verified: the patterns are GDI's documented pen styles, and matching VB6's exact dash
    /// lengths would need a pixel comparison against a running VB6 form rather than a `/make`. What IS
    /// verified is the value-to-name mapping, which comes from VB6's own comments in the corpus. VB6 also
    /// collapses styles 2-5 to solid when BorderWidth is greater than 1, a GDI limitation that is
    /// deliberately not reproduced here — it is a limitation rather than an intent.
    /// </summary>
    private static IDashStyle? DashStyleFor(BorderStyles style) => style switch
    {
        BorderStyles.Dash => new DashStyle([4, 2], 0),
        BorderStyles.Dot => new DashStyle([1, 2], 0),
        BorderStyles.DashDot => new DashStyle([4, 2, 1, 2], 0),
        BorderStyles.DashDotDot => new DashStyle([4, 2, 1, 2, 1, 2], 0),
        _ => null,
    };

    // VB6 uses a quarter-side ellipse diameter, truncated (#916, oracle PR #5220).
    // Use the full Shape size in DIPs, independently of the stroke inset.
    internal static double RoundedCornerRadius(Size size) => Math.Truncate(Math.Min(size.Width, size.Height) / 4) / 2;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        IBrush? fillBrush = FillStyle == FillStyles.Solid ? FillColor.ToBrush() : null;

        // Every style but Transparent draws a border. This used to test for Solid alone, so the five
        // patterned styles — which did not exist on the enum at all — drew nothing: a shape declaring
        // `BorderStyle = 6  'Inside Solid` came out with no outline. About Dialog.frm is the corpus case.
        var drawsABorder = BorderStyle != BorderStyles.Transparent;
        IPen? borderPen = drawsABorder
            ? new Pen(BorderColor.ToBrush(), BorderWidth, DashStyleFor(BorderStyle))
            : null;

        var width = Bounds.Width - (drawsABorder ? BorderWidth : 0);
        var height = Bounds.Height - (drawsABorder ? BorderWidth : 0);
        // Inside Solid draws the whole stroke within the shape's edge rather than centred on it, so it
        // is not inset by half the pen the way the centred styles are.
        var inset = BorderStyle is BorderStyles.Transparent or BorderStyles.InsideSolid ? 0 : BorderWidth / 2;
        var x = inset;
        var y = inset;
        var size = Math.Min(width, height);

        IReadOnlyList<Control>? visualBrush = null;
        if (FillStyle == FillStyles.HorizontalLine)
        {
            visualBrush =
            [
                new Line()
                {
                    StrokeThickness = 1,
                    Stroke = FillColor.ToBrush(),
                    StartPoint = new Point(0, 7),
                    EndPoint = new Point(8, 7)
                }
            ];
        }
        else if (FillStyle == FillStyles.VerticalLine)
        {
            visualBrush =
            [
                new Line()
                {
                    StrokeThickness = 1,
                    Stroke = FillColor.ToBrush(),
                    StartPoint = new Point(7, 0),
                    EndPoint = new Point(7, 8)
                }
            ];
        }
        else if (FillStyle == FillStyles.UpwardDiagonal)
        {
            visualBrush =
            [
                new Line()
                {
                    StrokeThickness = 1,
                    Stroke = FillColor.ToBrush(),
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(8, 8)
                }
            ];
        }
        else if (FillStyle == FillStyles.DownwardDiagonal)
        {
            visualBrush =
            [
                new Line()
                {
                    StrokeThickness = 1,
                    Stroke = FillColor.ToBrush(),
                    StartPoint = new Point(8, 0),
                    EndPoint = new Point(0, 8)
                }
            ];
        }
        else if (FillStyle == FillStyles.Cross)
        {
            visualBrush =
            [
                new Line()
                {
                    StrokeThickness = 1,
                    Stroke = FillColor.ToBrush(),
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(8, 0)
                },
                new Line()
                {
                    StrokeThickness = 1,
                    Stroke = FillColor.ToBrush(),
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(0, 8)
                }
            ];
        }
        else if (FillStyle == FillStyles.DiagonalCross)
        {
            visualBrush =
            [
                new Line()
                {
                    StrokeThickness = 1,
                    Stroke = FillColor.ToBrush(),
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(8, 8)
                },
                new Line()
                {
                    StrokeThickness = 1,
                    Stroke = FillColor.ToBrush(),
                    StartPoint = new Point(8, 0),
                    EndPoint = new Point(0, 8)
                }
            ];
        }

        if (visualBrush != null)
        {
            var panel = new Panel();
            RenderOptions.SetEdgeMode(panel, EdgeMode.Aliased);
            panel.Children.AddRange(visualBrush);
            fillBrush = new VisualBrush(panel)
            {
                SourceRect = new RelativeRect(0, 0, 8, 8, RelativeUnit.Absolute),
                DestinationRect = new RelativeRect(0, 0, 8, 8, RelativeUnit.Absolute),
                TileMode = TileMode.Tile,
                Stretch = Stretch.None,
            };
        }

        var rect = new Rect(x, y, width, height);

        if (ShapeType is ShapeTypes.Square or ShapeTypes.Circle or ShapeTypes.RoundedSquare)
        {
            rect = new Rect(Bounds.Width / 2 - size / 2, Bounds.Height / 2 - size / 2, size, size);
        }

        switch (ShapeType)
        {
            case ShapeTypes.Rectangle:
            case ShapeTypes.Square:
                if (BackStyle == BackStyles.Opaque)
                    context.FillRectangle(BackColor.ToBrush(), rect);
                context.DrawRectangle(fillBrush, borderPen, rect);
                break;
            case ShapeTypes.Oval:
            case ShapeTypes.Circle:
                if (BackStyle == BackStyles.Opaque)
                    context.DrawEllipse(BackColor.ToBrush(), null, rect);
                context.DrawEllipse(fillBrush, borderPen, rect);
                break;
            case ShapeTypes.RoundedRectangle:
            case ShapeTypes.RoundedSquare:
                var radius = RoundedCornerRadius(Bounds.Size);
                if (BackStyle == BackStyles.Opaque)
                    context.DrawRectangle(BackColor.ToBrush(), null, rect, radius, radius);
                context.DrawRectangle(fillBrush, borderPen, rect, radius, radius);
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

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
