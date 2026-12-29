using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// Where the parts of an HScrollBar or a VScrollBar are, along it, as in VB6 SP6 (#8906):
/// docs/vb6-fidelity-oracle/hscrollbar-and-vscrollbar-the-arrows-the-track-and-the-thumb.md.
/// </summary>
/// <param name="Button">The length of each arrow's button, half the bar's when that's too short for two of 17 pixels.</param>
/// <param name="Track">What's left between them.</param>
/// <param name="Thumb">The thumb's length, or 0 when there's no room for one.</param>
/// <param name="Position">Where the thumb begins on the track.</param>
internal readonly record struct ScrollBarLayout(double Button, double Track, double Thumb, double Position)
{
    internal const double ButtonLength = 17;

    internal static ScrollBarLayout Of(double length, double range, double page, double value)
    {
        var button = Math.Min(ButtonLength, Math.Floor(length / 2));
        var track = Math.Max(0, length - 2 * button);
        var thumb = Math.Max(ShortestThumb(range, page), range + page > 0 ? Rounded(track * page / (range + page)) : track);
        return thumb > track ? new(button, track, 0, 0)
            : new(button, track, thumb, range > 0 ? Rounded((track - thumb) * value / range) : 0);
    }

    // With the LargeChange of 1 and the range that a new bar has, the thumb is as long as a button (measured).
    internal static double ShortestThumb(double range, double page) => page <= 1 && range >= short.MaxValue ? ButtonLength : 8;

    // A half goes down (measured).
    private static double Rounded(double value) => Math.Ceiling(value - 0.5);
}

/// <summary>Puts the parts that take the mouse where <see cref="ScrollBarFace"/> draws them: one button, the track, the other button.</summary>
internal sealed class ScrollBarParts : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        base.MeasureOverride(availableSize);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var upright = TemplatedParent is VBScrollBar { Orientation: Orientation.Vertical };
        var length = upright ? finalSize.Height : finalSize.Width;
        var button = ScrollBarLayout.Of(length, 0, 1, 0).Button;
        Place(0, 0, button);
        Place(1, button, length - 2 * button);
        Place(2, length - button, button);
        return finalSize;

        void Place(int child, double start, double size) => Children[child].Arrange(
            upright ? new Rect(0, start, finalSize.Width, size) : new Rect(start, 0, size, finalSize.Height));
    }
}

/// <summary>
/// Draws an HScrollBar or a VScrollBar, pixel for pixel as VB6 SP6 does at 96 DPI (#8906). Avalonia's own parts lie over it and take the
/// mouse. They draw nothing, as their places can be a fraction of a pixel off.
/// </summary>
internal sealed class ScrollBarFace : ButtonFace
{
    internal static readonly StyledProperty<bool> IsUpHeldProperty = AvaloniaProperty.Register<ScrollBarFace, bool>("IsUpHeld");
    internal static readonly StyledProperty<bool> IsDownHeldProperty = AvaloniaProperty.Register<ScrollBarFace, bool>("IsDownHeld");
    internal static readonly StyledProperty<bool> IsPageUpHeldProperty = AvaloniaProperty.Register<ScrollBarFace, bool>("IsPageUpHeld");
    internal static readonly StyledProperty<bool> IsPageDownHeldProperty = AvaloniaProperty.Register<ScrollBarFace, bool>("IsPageDownHeld");

    internal bool IsUpHeld { get => GetValue(IsUpHeldProperty); set => SetValue(IsUpHeldProperty, value); }
    internal bool IsDownHeld { get => GetValue(IsDownHeldProperty); set => SetValue(IsDownHeldProperty, value); }
    internal bool IsPageUpHeld { get => GetValue(IsPageUpHeldProperty); set => SetValue(IsPageUpHeldProperty, value); }
    internal bool IsPageDownHeld { get => GetValue(IsPageDownHeldProperty); set => SetValue(IsPageDownHeldProperty, value); }

    static ScrollBarFace() => AffectsRender<ScrollBarFace>(IsUpHeldProperty, IsDownHeldProperty, IsPageUpHeldProperty, IsPageDownHeldProperty);

    // Windows blinks a caret on the thumb of the bar that has the focus.
    private readonly DispatcherTimer blink = new() { Interval = TimeSpan.FromMilliseconds(530) };
    private bool isMarked;

    private VBScrollBar? Bar => TemplatedParent as VBScrollBar;

    public ScrollBarFace()
    {
        blink.Tick += (_, _) =>
        {
            isMarked = !isMarked;
            InvalidateVisual();
        };
    }

    /// <summary>After a change of the bar's value, range or state.</summary>
    internal void Update()
    {
        var blinks = Bar is { IsFocused: true, IsEffectivelyEnabled: true } && TopLevel.GetTopLevel(this) is not null;
        if (blinks != blink.IsEnabled)
        {
            blink.IsEnabled = blinks;
            isMarked = blinks;
        }
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        blink.IsEnabled = isMarked = false;
    }

    public override void Render(DrawingContext context)
    {
        if (Bar is not { } bar || Face is not { } face || Highlight is not { } highlight || Shadow is not { } shadow)
            return;
        var upright = bar.Orientation == Orientation.Vertical;
        var (length, across) = upright ? (Bounds.Height, Bounds.Width) : (Bounds.Width, Bounds.Height);
        var layout = ScrollBarLayout.Of(length, bar.Maximum - bar.Minimum, bar.LargeChange, bar.Value - bar.Minimum);
        // VB6 draws a disabled Frame's controls as before (measured, #7788).
        var enabled = bar.IsEnabled;
        var thumb = enabled ? layout.Thumb : 0;

        DrawTrack(layout.Button, layout.Track, inverted: false);
        if (IsPageUpHeld && thumb > 0)
            DrawTrack(layout.Button, layout.Position, inverted: true);
        if (IsPageDownHeld && thumb > 0)
            DrawTrack(layout.Button + layout.Position + thumb, layout.Track - layout.Position - thumb, inverted: true);
        if (thumb > 0)
        {
            var box = At(layout.Button + layout.Position, thumb);
            DrawBox(context, box, held: false);
            if (isMarked && face is ISolidColorBrush { Color: var colour })
                context.FillRectangle(GraphicalMark.Dots(Inverse(colour), TopLevel.GetTopLevel(this)?.RenderScaling ?? 1), box.Deflate(2));
        }
        DrawButton(context, At(0, layout.Button), upright ? 2 : 0, IsUpHeld, enabled);
        DrawButton(context, At(length - layout.Button, layout.Button), upright ? 3 : 1, IsDownHeld, enabled);

        Rect At(double start, double size, double side = 0, double? width = null) => upright
            ? new Rect(side, start, Math.Max(0, width ?? across), Math.Max(0, size)) : new Rect(start, side, Math.Max(0, size), Math.Max(0, width ?? across));

        void DrawTrack(double start, double size, bool inverted)
        {
            context.FillRectangle(Of(shadow), At(start, size));
            context.FillRectangle(Of(face), At(start, size, 1, across - 2));
            context.FillRectangle(Of(highlight), At(start, size, 2, across - 4));

            IBrush Of(IBrush brush) => inverted && brush is ISolidColorBrush { Color: var colour } ? new SolidColorBrush(Inverse(colour)) : brush;
        }
    }

    private static Color Inverse(Color colour) => Color.FromRgb((byte)~colour.R, (byte)~colour.G, (byte)~colour.B);
}
