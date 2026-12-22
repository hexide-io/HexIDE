using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace HexIDE.Chrome;

/// <summary>The edges a <see cref="Bevel"/> draws: Windows 95's, as <c>DrawEdge</c> and <c>DrawFrameControl</c> describe them.</summary>
public enum BevelShape
{
    /// <summary>No edge.</summary>
    None,

    /// <summary>A push button at rest: highlight and light above, shadow and dark shadow below.</summary>
    Raised,

    /// <summary>The default push button: <see cref="Raised"/> inside a one-pixel frame.</summary>
    RaisedDefault,

    /// <summary>A push button held down: a frame, a flat shadow inside it, and the caption moved one pixel down and right.</summary>
    Pressed,

    /// <summary>A push button that stays down while it's on.</summary>
    Held,

    /// <summary>A window's or popup's edge, and a scroll bar's buttons: light outside the highlight.</summary>
    Window,

    /// <summary>A field: text boxes, lists, check boxes.</summary>
    Sunken,

    /// <summary>A group box's groove.</summary>
    Etched,

    /// <summary>One pixel, raised: a toolbar button under the pointer.</summary>
    ThinRaised,

    /// <summary>One pixel, sunken: a toolbar button held down, a status bar panel.</summary>
    ThinSunken,

    /// <summary>A two-pixel groove along the longer side: a separator, in a menu or on a toolbar.</summary>
    Line,

    /// <summary>A tab above its page, behind the selected one.</summary>
    Tab,

    /// <summary>The selected tab, open to its page below.</summary>
    TabSelected,
}

/// <summary>
/// A frame of one-pixel edges around one child, drawn in the colours its theme gives it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Its edges land on whole device pixels at every scale,</b> as <see cref="Border"/>'s do. Classic.Avalonia's
/// <c>ClassicBorderDecorator</c> draws them in device-independent units instead, and at 125% and 150% they blend with what's
/// beside them, unless antialiasing is off for the whole window, which is what its own window template does (measured
/// 2026-12-22, #7491).
/// </para>
/// <para>
/// <see cref="BorderThickness"/> is how far the child is inset, never how thick an edge is, which <see cref="Shape"/> says. With
/// no thickness there's no edge either, so a view that asks for a borderless control still gets one, but one side's thickness is
/// enough for all four edges. The edges can be thicker than the inset: they're drawn over the child's padding, so a control
/// keeps the size it has in the core look.
/// </para>
/// </remarks>
public sealed class Bevel : Decorator
{
    public static readonly StyledProperty<BevelShape> ShapeProperty = AvaloniaProperty.Register<Bevel, BevelShape>(nameof(Shape));
    public static readonly StyledProperty<IBrush?> BackgroundProperty = Border.BackgroundProperty.AddOwner<Bevel>();
    public static readonly StyledProperty<Thickness> BorderThicknessProperty = Border.BorderThicknessProperty.AddOwner<Bevel>();
    public static readonly StyledProperty<IBrush?> HighlightProperty = AvaloniaProperty.Register<Bevel, IBrush?>(nameof(Highlight));
    public static readonly StyledProperty<IBrush?> LightProperty = AvaloniaProperty.Register<Bevel, IBrush?>(nameof(Light));
    public static readonly StyledProperty<IBrush?> ShadowProperty = AvaloniaProperty.Register<Bevel, IBrush?>(nameof(Shadow));
    public static readonly StyledProperty<IBrush?> DarkShadowProperty = AvaloniaProperty.Register<Bevel, IBrush?>(nameof(DarkShadow));
    public static readonly StyledProperty<IBrush?> FrameProperty = AvaloniaProperty.Register<Bevel, IBrush?>(nameof(Frame));
    public static readonly StyledProperty<bool> FlatOnToolbarsProperty = AvaloniaProperty.Register<Bevel, bool>(nameof(FlatOnToolbars));
    public static readonly StyledProperty<bool> IsHotProperty = AvaloniaProperty.Register<Bevel, bool>(nameof(IsHot));

    private bool onToolbar;

    static Bevel()
    {
        AffectsRender<Bevel>(ShapeProperty, BackgroundProperty, BorderThicknessProperty, HighlightProperty, LightProperty, ShadowProperty,
            DarkShadowProperty, FrameProperty, FlatOnToolbarsProperty, IsHotProperty);
        // The edges' brushes too: with an edge to draw, the inset is rounded to whole pixels.
        AffectsMeasure<Bevel>(ShapeProperty, BorderThicknessProperty, HighlightProperty, LightProperty, ShadowProperty, DarkShadowProperty,
            FrameProperty);
        AffectsArrange<Bevel>(FlatOnToolbarsProperty);
    }

    /// <summary>The edges it draws.</summary>
    public BevelShape Shape { get => GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }

    /// <summary>What fills it, inside its edges.</summary>
    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }

    /// <summary>How far its child is inset. With none, it draws no edge.</summary>
    public Thickness BorderThickness { get => GetValue(BorderThicknessProperty); set => SetValue(BorderThicknessProperty, value); }

    /// <summary>The lightest edge.</summary>
    public IBrush? Highlight { get => GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }

    /// <summary>The edge between the highlight and the face.</summary>
    public IBrush? Light { get => GetValue(LightProperty); set => SetValue(LightProperty, value); }

    /// <summary>The edge between the face and the dark shadow.</summary>
    public IBrush? Shadow { get => GetValue(ShadowProperty); set => SetValue(ShadowProperty, value); }

    /// <summary>The darkest edge.</summary>
    public IBrush? DarkShadow { get => GetValue(DarkShadowProperty); set => SetValue(DarkShadowProperty, value); }

    /// <summary>The frame around a default or pressed button.</summary>
    public IBrush? Frame { get => GetValue(FrameProperty); set => SetValue(FrameProperty, value); }

    /// <summary>
    /// Whether it stays flat on a toolbar until the pointer is over it. A toolbar is any element with the style class
    /// <c>toolbar</c> that it's inside when it's attached, as the main window's four are.
    /// </summary>
    public bool FlatOnToolbars { get => GetValue(FlatOnToolbarsProperty); set => SetValue(FlatOnToolbarsProperty, value); }

    /// <summary>Whether the pointer is over the control it frames.</summary>
    public bool IsHot { get => GetValue(IsHotProperty); set => SetValue(IsHotProperty, value); }

    /// <summary>The shape it draws now.</summary>
    internal BevelShape Drawn => !(FlatOnToolbars && onToolbar) ? Shape : Shape switch
    {
        BevelShape.Pressed or BevelShape.Held => BevelShape.ThinSunken,
        BevelShape.Raised or BevelShape.RaisedDefault => IsHot ? BevelShape.ThinRaised : BevelShape.None,
        _ => Shape,
    };

    /// <summary>One edge's width: one unit, rounded to whole device pixels and never less than one.</summary>
    private double Line => Math.Max(1, Math.Round(Scale)) / Scale;

    /// <summary>
    /// The inner edge's width. The two together are two units, rounded once, as an inset of 2 is: at 150% that's three pixels, so
    /// the outer edge has two and the inner one, and the child starts where they end.
    /// </summary>
    private double Inner => Math.Max(1, Math.Round(2 * Scale) - Math.Round(Scale)) / Scale;

    private double Scale => LayoutHelper.GetLayoutScale(this);

    protected override void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        onToolbar = this.GetLogicalAncestors().OfType<StyledElement>().Any(each => each.Classes.Contains("toolbar"));
    }

    protected override Size MeasureOverride(Size availableSize) => Shape == BevelShape.Line
        ? new Size(2 * Line, 2 * Line)
        : MeasureChild(availableSize);

    private Size MeasureChild(Size availableSize)
    {
        var inset = Inset;
        Child?.Measure(availableSize.Deflate(inset));
        return (Child?.DesiredSize ?? default).Inflate(inset);
    }

    /// <summary>
    /// How far the child is inset. With edges to draw it's whole device pixels, as they are, so that a child with a background of
    /// its own never covers one. With none it isn't rounded: a view laid out with ClassicBorderDecorator had that, and one that
    /// changed to this control keeps its layout to the pixel at 125% and 150%.
    /// </summary>
    private Thickness Inset => (HasEdges ? LayoutHelper.RoundLayoutThickness(BorderThickness, Scale) : BorderThickness) + Padding;

    private bool HasEdges => Shape != BevelShape.None
        && (Highlight is not null || Light is not null || Shadow is not null || DarkShadow is not null || Frame is not null);

    protected override Size ArrangeOverride(Size finalSize)
    {
        var room = new Rect(finalSize).Deflate(Inset);
        if (Drawn is BevelShape.Pressed or BevelShape.Held)
            room = room.Translate(new Vector(Line, Line));
        Child?.Arrange(room);
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        var shape = BorderThickness == default && Shape != BevelShape.Line ? BevelShape.None : Drawn;
        switch (shape)
        {
            case BevelShape.Raised:
                Edge(context, ref rect, Highlight, DarkShadow);
                Edge(context, ref rect, Light, Shadow, Inner);
                break;
            case BevelShape.RaisedDefault:
                Edge(context, ref rect, Frame, Frame);
                Edge(context, ref rect, Highlight, DarkShadow);
                Edge(context, ref rect, Light, Shadow, Inner);
                break;
            case BevelShape.Pressed:
                Edge(context, ref rect, Frame, Frame);
                Edge(context, ref rect, Shadow, Shadow, Inner);
                break;
            case BevelShape.Held:
                Edge(context, ref rect, DarkShadow, Highlight);
                Edge(context, ref rect, Shadow, Light, Inner);
                break;
            case BevelShape.Window:
                Edge(context, ref rect, Light, DarkShadow);
                Edge(context, ref rect, Highlight, Shadow, Inner);
                break;
            case BevelShape.Sunken:
                Edge(context, ref rect, Shadow, Highlight);
                Edge(context, ref rect, DarkShadow, Light, Inner);
                break;
            case BevelShape.Etched:
                Edge(context, ref rect, Shadow, Highlight);
                Edge(context, ref rect, Highlight, Shadow);
                break;
            case BevelShape.ThinRaised:
                Edge(context, ref rect, Highlight, Shadow);
                break;
            case BevelShape.ThinSunken:
                Edge(context, ref rect, Shadow, Highlight);
                break;
            case BevelShape.Line:
                Groove(context, rect);
                return;
            case BevelShape.Tab:
            case BevelShape.TabSelected:
                Tab(context, rect, shape == BevelShape.TabSelected);
                return;
        }

        if (Background is { } background && rect.Width > 0 && rect.Height > 0)
            context.FillRectangle(background, rect);
    }

    // The lower right edge first and whole, so the corners it shares with the upper left are its own, as DrawEdge's are.
    private void Edge(DrawingContext context, ref Rect rect, IBrush? upperLeft, IBrush? lowerRight, double? width = null)
    {
        var line = width ?? Line;
        if (rect.Width < 2 * line || rect.Height < 2 * line)
            return;
        Fill(context, lowerRight, rect.Right - line, rect.Top, line, rect.Height);
        Fill(context, lowerRight, rect.Left, rect.Bottom - line, rect.Width - line, line);
        Fill(context, upperLeft, rect.Left, rect.Top, rect.Width - line, line);
        Fill(context, upperLeft, rect.Left, rect.Top + line, line, rect.Height - 2 * line);
        rect = rect.Deflate(line);
    }

    private void Groove(DrawingContext context, Rect rect)
    {
        var line = Line;
        if (rect.Width >= rect.Height)
        {
            var top = Snap((rect.Height - 2 * line) / 2);
            Fill(context, Shadow, rect.Left, top, rect.Width, line);
            Fill(context, Highlight, rect.Left, top + line, rect.Width, line);
        }
        else
        {
            var left = Snap((rect.Width - 2 * line) / 2);
            Fill(context, Shadow, left, rect.Top, line, rect.Height);
            Fill(context, Highlight, left + line, rect.Top, line, rect.Height);
        }
    }

    // One pixel of the corner is cut on each side of the top, which is how the common tab control rounds it.
    private void Tab(DrawingContext context, Rect rect, bool selected)
    {
        var line = Line;
        var overlap = Snap(2);
        // A tab behind the selected one is lower, and stops where the page's own edge starts.
        if (!selected)
            rect = new Rect(rect.Left, rect.Top + overlap, rect.Width, Math.Max(0, rect.Height - 2 * overlap));
        if (rect.Width < 6 * line || rect.Height < 4 * line)
            return;

        if (Background is { } background)
            context.FillRectangle(background, new Rect(rect.Left + line, rect.Top + line, rect.Width - 2 * line, rect.Height - line));
        Fill(context, Highlight, rect.Left + 2 * line, rect.Top, rect.Width - 4 * line, line);
        Fill(context, Highlight, rect.Left + line, rect.Top + line, line, line);
        Fill(context, Highlight, rect.Left, rect.Top + 2 * line, line, rect.Height - 2 * line);
        Fill(context, Light, rect.Left + 2 * line, rect.Top + line, rect.Width - 4 * line, line);
        Fill(context, Light, rect.Left + line, rect.Top + 2 * line, line, rect.Height - 2 * line);
        Fill(context, DarkShadow, rect.Right - 2 * line, rect.Top + line, line, line);
        Fill(context, DarkShadow, rect.Right - line, rect.Top + 2 * line, line, rect.Height - 2 * line);
        Fill(context, Shadow, rect.Right - 2 * line, rect.Top + 2 * line, line, rect.Height - 2 * line);
    }

    private double Snap(double value) => Math.Round(value * Scale) / Scale;

    private static void Fill(DrawingContext context, IBrush? brush, double x, double y, double width, double height)
    {
        if (brush is not null && width > 0 && height > 0)
            context.FillRectangle(brush, new Rect(x, y, width, height));
    }
}
