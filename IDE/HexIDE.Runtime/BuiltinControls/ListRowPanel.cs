using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// What a row of a list, or a combo box's field, has in it: one line of text on VB6's baseline, <see cref="Start"/> pixels from the left,
/// and a dotted line round it (#8908). Text that's too long is cut off, as in VB6.
/// </summary>
internal sealed class ListRowPanel : Panel
{
    private readonly TemplatedControl list;
    private readonly Dots dots;

    internal ListRowPanel(TemplatedControl list)
    {
        this.list = list;
        dots = new Dots();
        // Seen by the mouse everywhere, and not only where something is drawn.
        Background = Brushes.Transparent;
        ClipToBounds = true;
        Children.Add(Text);
        Children.Add(dots);
    }

    internal TextBlock Text { get; } = new() { IsHitTestVisible = false };

    // What follows each tab of a text.
    private readonly List<TextBlock> afterTabs = [];

    /// <summary>Shows a text whose tabs go to the next stop, as a ListBox does (measured, #8788).</summary>
    internal void TextAtStops(string? text)
    {
        var parts = text?.Split('\t') ?? [];
        Text.Text = parts.FirstOrDefault();
        Children.RemoveAll(afterTabs);
        afterTabs.Clear();
        afterTabs.AddRange(parts.Skip(1).Select(part => new TextBlock { Text = part, IsHitTestVisible = false }));
        Children.InsertRange(Children.IndexOf(Text) + 1, afterTabs);
    }

    /// <summary>Where the text begins.</summary>
    internal double Start
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateMeasure();
        }
    }

    /// <summary>How far down VB6's line of text begins.</summary>
    internal double Top { get; set; }

    /// <summary>Draws something behind the text.</summary>
    internal Action<DrawingContext>? Picture
    {
        init
        {
            if (value is not null)
                Children.Insert(0, new Drawing(value));
        }
    }

    internal bool IsMarked => dots.Under is not null;

    /// <summary>
    /// Puts a dotted line round everything right of <paramref name="left"/>, in the colour that's <paramref name="under"/> it turned round.
    /// None without one. What's between the dots can have a colour too.
    /// </summary>
    internal void Mark(IBrush? under, double left = 0, IBrush? between = null)
    {
        dots.Under = (under as ISolidColorBrush)?.Color;
        dots.Between = between;
        dots.Left = left;
        dots.InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
            child.Measure(child is TextBlock ? Size.Infinity : availableSize);
        var width = afterTabs.Count == 0 ? Text.DesiredSize.Width : TabStops.After(Text, afterTabs).Last() + afterTabs[^1].DesiredSize.Width;
        return new Size(Start + width, Top + CaptionLine.Height(list));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // A font that stands in for VB6's can have longer tails, as on a Mac. Then every row's line is as much higher as g, p and y need.
        var top = Top + CaptionLine.Top(list, Text);
        // Counted in the screen's pixels, of which there are more to one of these at 150%.
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        top -= Math.Max(0, Math.Ceiling((CaptionLine.Tails(Text, top, scale) - finalSize.Height) * scale - 0.5)) / scale;
        Text.Arrange(new Rect(new Point(Start, top), Text.DesiredSize));
        foreach (var (part, left) in afterTabs.Zip(TabStops.After(Text, afterTabs)))
            part.Arrange(new Rect(new Point(Start + left, top), part.DesiredSize));
        foreach (var child in Children)
            if (child is not TextBlock)
                child.Arrange(new Rect(0, 0, child is Dots or Drawing ? finalSize.Width : child.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }

    private sealed class Drawing : Control
    {
        private readonly Action<DrawingContext> draw;

        internal Drawing(Action<DrawingContext> draw)
        {
            this.draw = draw;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => draw(context);
    }

    private sealed class Dots : Control
    {
        internal Color? Under;
        internal IBrush? Between;
        internal double Left;

        internal Dots()
        {
            IsHitTestVisible = false;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        }

        public override void Render(DrawingContext context)
        {
            if (Under is not { } colour)
                return;
            var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            var left = (int)Math.Round(Left * scale);
            var right = (int)Math.Round(Bounds.Width * scale) - 1;
            var bottom = (int)Math.Round(Bounds.Height * scale) - 1;
            var inverse = new SolidColorBrush(Color.FromRgb((byte)(colour.R ^ 255), (byte)(colour.G ^ 255), (byte)(colour.B ^ 255)));
            if (Between is not null)
                FrameEdge.Ring(context, new Rect(Left, 0, Math.Max(0, Bounds.Width - Left), Bounds.Height), Between, Between);
            void Dot(int x, int y) => context.FillRectangle(inverse, new Rect(x / scale, y / scale, 1 / scale, 1 / scale));
            for (var x = left; x <= right; x++)
            {
                if ((x - left) % 2 == 0) Dot(x, 0);
                if ((x - left + bottom) % 2 == 0) Dot(x, bottom);
            }
            for (var y = 1; y < bottom; y++)
            {
                if (y % 2 == 0) Dot(left, y);
                if ((right - left + y) % 2 == 0) Dot(right, y);
            }
        }
    }
}
