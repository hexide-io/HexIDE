using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// The dotted line VB6 SP6 draws in the button, check box or option button that has the focus (#9009):
/// docs/vb6-fidelity-oracle/the-dotted-line-of-the-control-with-the-focus.md.
/// </summary>
internal static class FocusDots
{
    /// <summary>Whether a part of a control's template shows that the control has the focus.</summary>
    public static readonly AttachedProperty<bool> IsShownProperty = AvaloniaProperty.RegisterAttached<Control, bool>("IsShown", typeof(FocusDots));

    public static bool GetIsShown(Control part) => part.GetValue(IsShownProperty);
    public static void SetIsShown(Control part, bool value) => part.SetValue(IsShownProperty, value);

    static FocusDots() => IsShownProperty.Changed.AddClassHandler<Control>((part, _) => part.InvalidateVisual());

    /// <summary>In a button, 4 pixels from each side.</summary>
    /// <param name="isOn">Whether every second pixel of its face is white. The line is solid there.</param>
    internal static void DrawInside(DrawingContext context, Control part, bool isOn = false)
    {
        if (GetIsShown(part))
            Draw(context, part, new Rect(part.Bounds.Size).Deflate(4), isOn);
    }

    /// <summary>Round the words of a CheckBox or an OptionButton, whose <paramref name="caption"/> stands in <paramref name="part"/>.</summary>
    internal static void DrawRound(DrawingContext context, Control part, CaptionLine caption)
    {
        // One that would reach out of the control is drawn at its edge.
        if (GetIsShown(part) && Around(caption) is { } box)
            Draw(context, part, box.Intersect(new Rect(part.Bounds.Size)), false);
    }

    /// <summary>A pixel to the left, above and to the right of the words, and two below. None without words.</summary>
    internal static Rect? Around(CaptionLine caption) => caption.TextWidth is > 0 and var width
        ? new Rect(caption.Bounds.X - 1, caption.Bounds.Y - 1, width + 2, CaptionLine.WholeHeight(caption) + 3) : null;

    private static void Draw(DrawingContext context, Control part, Rect box, bool isSolid)
    {
        if (box.Width <= 0 || box.Height <= 0)
            return;
        // One dot is one pixel of the screen, as in a list.
        var scale = TopLevel.GetTopLevel(part)?.RenderScaling ?? 1;
        int left = (int)Math.Round(box.X * scale), top = (int)Math.Round(box.Y * scale);
        int right = (int)Math.Round(box.Right * scale) - 1, bottom = (int)Math.Round(box.Bottom * scale) - 1;
        var between = isSolid ? Brushes.Black : Between(part);
        using var _ = context.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased });

        void Dot(int x, int y)
        {
            if ((((x + y) & 1) != 0 ? Brushes.Black : between) is { } brush)
                context.FillRectangle(brush, new Rect(x / scale, y / scale, 1 / scale, 1 / scale));
        }
        for (var x = left; x <= right; x++)
        {
            Dot(x, top);
            if (bottom > top) Dot(x, bottom);
        }
        for (var y = top + 1; y < bottom; y++)
        {
            Dot(left, y);
            if (right > left) Dot(right, y);
        }
    }

    // What's under it, turned round where the ForeColor has a bit, which is nothing for a black one.
    private static IBrush? Between(Control part) =>
        part.TemplatedParent is TemplatedControl { Foreground: ISolidColorBrush { Color: var fore }, Background: ISolidColorBrush { Color: var back } }
        && part.TemplatedParent is not VBCommandButton && (fore.R | fore.G | fore.B) != 0
            ? new SolidColorBrush(Color.FromRgb((byte)(fore.R ^ back.R), (byte)(fore.G ^ back.G), (byte)(fore.B ^ back.B))) : null;
}

/// <summary>The dotted line round the words of a CheckBox or an OptionButton, in its template beside them.</summary>
internal sealed class FocusLine : Control
{
    public FocusLine() => IsHitTestVisible = false;

    public override void Render(DrawingContext context)
    {
        if (Parent is Panel { Children: [_, CaptionLine caption, ..] })
            FocusDots.DrawRound(context, this, caption);
    }
}
