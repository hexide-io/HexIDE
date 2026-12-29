using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>What the arrows' buttons of a scroll bar and the button of a combo box are drawn with, as VB6 SP6 does at 96 DPI (#8906, #8908).</summary>
internal abstract class ButtonFace : Control
{
    internal static readonly StyledProperty<IBrush?> FaceProperty = AvaloniaProperty.Register<ButtonFace, IBrush?>("Face");
    internal static readonly StyledProperty<IBrush?> HighlightProperty = AvaloniaProperty.Register<ButtonFace, IBrush?>("Highlight");
    internal static readonly StyledProperty<IBrush?> LightProperty = AvaloniaProperty.Register<ButtonFace, IBrush?>("Light");
    internal static readonly StyledProperty<IBrush?> ShadowProperty = AvaloniaProperty.Register<ButtonFace, IBrush?>("Shadow");
    internal static readonly StyledProperty<IBrush?> DarkShadowProperty = AvaloniaProperty.Register<ButtonFace, IBrush?>("DarkShadow");
    internal static readonly StyledProperty<IBrush?> ArrowProperty = AvaloniaProperty.Register<ButtonFace, IBrush?>("Arrow");
    internal IBrush? Face { get => GetValue(FaceProperty); set => SetValue(FaceProperty, value); }
    internal IBrush? Highlight { get => GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }
    internal IBrush? Light { get => GetValue(LightProperty); set => SetValue(LightProperty, value); }
    internal IBrush? Shadow { get => GetValue(ShadowProperty); set => SetValue(ShadowProperty, value); }
    internal IBrush? DarkShadow { get => GetValue(DarkShadowProperty); set => SetValue(DarkShadowProperty, value); }
    internal IBrush? Arrow { get => GetValue(ArrowProperty); set => SetValue(ArrowProperty, value); }

    static ButtonFace() => AffectsRender<ButtonFace>(FaceProperty, HighlightProperty, LightProperty, ShadowProperty, DarkShadowProperty, ArrowProperty);

    private protected ButtonFace() => RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);

    // The arrows are a small font's, whose shapes and places follow no rule. So this is what VB6 draws in a square of 5 to 17 pixels, for
    // the left, the right, the upper and the lower arrow: where it begins, along the bar. Then its length, and where its middle is.
    private static readonly byte[][] Begins =
    [
        [3, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5], [2, 2, 3, 4, 3, 4, 5, 5, 5, 6, 7, 6, 7],
        [3, 3, 3, 3, 4, 4, 4, 4, 5, 4, 5, 6, 6], [2, 2, 3, 3, 3, 4, 5, 4, 5, 7, 7, 6, 7],
    ];
    private static readonly byte[][] Lengths = [[1, 1, 1, 1, 2, 2, 2, 3, 3, 3, 3, 4, 4], [1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4]];
    private static readonly byte[][] Middles = [[2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8], [2, 2, 3, 4, 4, 4, 5, 5, 6, 6, 7, 7, 8]];

    /// <summary>A raised box, or a held one, which has one line round it.</summary>
    private protected void DrawBox(DrawingContext context, Rect box, bool held)
    {
        if (Face is { } face)
            context.FillRectangle(face, box);
        FrameEdge.Ring(context, box, held ? Shadow : Light, held ? Shadow : DarkShadow);
        if (!held)
            FrameEdge.Ring(context, box.Deflate(1), Highlight, Shadow);
    }

    /// <param name="arrow">0 for one that points to the left, 1 to the right, 2 up and 3 down.</param>
    private protected void DrawButton(DrawingContext context, Rect box, int arrow, bool held, bool enabled)
    {
        DrawBox(context, box, held);
        var square = (int)Math.Min(ScrollBarLayout.ButtonLength, Math.Min(box.Width, box.Height));
        if (square < 5)
            return;
        var origin = new Point(box.X + Math.Floor((box.Width - square) / 2), box.Y + Math.Floor((box.Height - square) / 2));
        if (held)
            origin += new Vector(1, 1);
        if (!enabled)
            DrawArrow(Highlight, origin + new Vector(1, 1));
        DrawArrow(enabled ? Arrow : Shadow, origin);

        void DrawArrow(IBrush? brush, Point at)
        {
            if (brush is null)
                return;
            var (kind, size) = (arrow / 2, square - 5);
            for (var i = 0; i < Lengths[kind][size]; i++)
            {
                // The point is at the end that it points to.
                var along = Begins[arrow][size] + (arrow % 2 == 0 ? i : Lengths[kind][size] - 1 - i);
                var side = Middles[kind][size] - i;
                context.FillRectangle(brush, kind == 1
                    ? new Rect(at.X + side, at.Y + along, 2 * i + 1, 1) : new Rect(at.X + along, at.Y + side, 1, 2 * i + 1));
            }
        }
    }
}

/// <summary>The button at the right of a combo box. What takes the mouse lies over it.</summary>
internal sealed class ComboButtonFace : ButtonFace
{
    internal static readonly StyledProperty<bool> IsHeldProperty = AvaloniaProperty.Register<ComboButtonFace, bool>("IsHeld");
    internal bool IsHeld { get => GetValue(IsHeldProperty); set => SetValue(IsHeldProperty, value); }

    static ComboButtonFace() => AffectsRender<ComboButtonFace>(IsHeldProperty);

    // Its combo box's own Enabled counts, and not a container's (measured, #7788).
    public override void Render(DrawingContext context) =>
        DrawButton(context, new Rect(Bounds.Size), 3, IsHeld, (TemplatedParent as Control)?.IsEnabled ?? true);
}
