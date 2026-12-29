using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// The edge round a list or a combo box, one pixel a line, as VB6 SP6 draws it at 96 DPI (#8908). Its <see cref="Decorator.Padding"/> is as
/// wide as the edge and says which one it is: 1 is a single line in the window frame's colour, for <c>Appearance</c> 0. 2 is sunken.
/// 3 is the single line with the sunken edge inside it, as a FileListBox has.
/// </summary>
internal sealed class ListEdge : Decorator
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty = AvaloniaProperty.Register<ListEdge, IBrush?>(nameof(Background));
    public static readonly StyledProperty<IBrush?> FrameProperty = AvaloniaProperty.Register<ListEdge, IBrush?>(nameof(Frame));
    public static readonly StyledProperty<IBrush?> ShadowProperty = AvaloniaProperty.Register<ListEdge, IBrush?>(nameof(Shadow));
    public static readonly StyledProperty<IBrush?> DarkShadowProperty = AvaloniaProperty.Register<ListEdge, IBrush?>(nameof(DarkShadow));
    public static readonly StyledProperty<IBrush?> LightProperty = AvaloniaProperty.Register<ListEdge, IBrush?>(nameof(Light));
    public static readonly StyledProperty<IBrush?> HighlightProperty = AvaloniaProperty.Register<ListEdge, IBrush?>(nameof(Highlight));

    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? Frame { get => GetValue(FrameProperty); set => SetValue(FrameProperty, value); }
    public IBrush? Shadow { get => GetValue(ShadowProperty); set => SetValue(ShadowProperty, value); }
    public IBrush? DarkShadow { get => GetValue(DarkShadowProperty); set => SetValue(DarkShadowProperty, value); }
    public IBrush? Light { get => GetValue(LightProperty); set => SetValue(LightProperty, value); }
    public IBrush? Highlight { get => GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }

    private readonly Lines lines;

    static ListEdge() => AffectsRender<ListEdge>(BackgroundProperty);

    public ListEdge()
    {
        lines = new Lines(this);
        VisualChildren.Add(lines);
        // Its lines have the system's colours wherever it's used.
        Bind(FrameProperty, this.GetResourceObservable("VBSystemColor.Windowframe"));
        Bind(ShadowProperty, this.GetResourceObservable("VBSystemColor.Btnshadow"));
        Bind(DarkShadowProperty, this.GetResourceObservable("VBSystemColor._3DDKSHADOW"));
        Bind(LightProperty, this.GetResourceObservable("VBSystemColor._3DLIGHT"));
        Bind(HighlightProperty, this.GetResourceObservable("VBSystemColor.Btnhighlight"));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        lines?.InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        lines.Measure(availableSize);
        return base.MeasureOverride(availableSize);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        lines.Arrange(new Rect(finalSize));
        return base.ArrangeOverride(finalSize);
    }

    // Drawn even without a colour, so that the mouse finds it.
    public override void Render(DrawingContext context) => context.FillRectangle(Background ?? Brushes.Transparent, new Rect(Bounds.Size));

    // Drawn without smoothing, which would pass to the letters inside the edge if it drew the lines itself.
    private sealed class Lines : Control
    {
        private readonly ListEdge edge;

        internal Lines(ListEdge edge)
        {
            this.edge = edge;
            IsHitTestVisible = false;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        }

        public override void Render(DrawingContext context)
        {
            var box = new Rect(Bounds.Size);
            var width = (int)Math.Round(edge.Padding.Left);
            if (width != 2)
            {
                FrameEdge.Ring(context, box, edge.Frame, edge.Frame);
                box = box.Deflate(1);
            }
            if (width < 2)
                return;
            FrameEdge.Ring(context, box, edge.Shadow, edge.Highlight);
            FrameEdge.Ring(context, box.Deflate(1), edge.DarkShadow, edge.Light);
        }
    }
}
