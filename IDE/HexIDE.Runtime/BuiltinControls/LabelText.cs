using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// A Label's text. Its lines are broken where VB6 breaks them, each as high as VB6 has it, with its letters on VB6's baseline and the first
/// one at the very top (#5017). What doesn't fit in the Label is cut off at its edges.
/// </summary>
internal sealed class LabelText : Decorator
{
    private readonly VBLabel label;

    internal LabelText(VBLabel label) => this.label = label;

    /// <summary>How wide each line is in VB6.</summary>
    internal double[] Widths { get; set; } = [];

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is not TextBlock text)
            return default;
        // Every line, also one that shows only in part or not at all.
        var room = availableSize.WithHeight(double.PositiveInfinity);
        text.Measure(room);
        // A line that's too long in VB6 too is cut off after the same letter.
        LetterFit.Apply(text, line => Math.Max(availableSize.Width, line < Widths.Length ? Widths[line] : 0), () => text.Measure(room));
        return text.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is not TextBlock text)
            return finalSize;
        text.Arrange(new Rect(0, CaptionLine.Top(label, text), finalSize.Width, text.DesiredSize.Height));
        // The drawn font's tails can be a part of a pixel longer than VB6's. That much more shows, where the line itself has room.
        var line = CaptionLine.Height(label);
        var bottom = Widths.Length * line;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        // Where the layout has put it, on one of the screen's pixels.
        var tails = Math.Ceiling(CaptionLine.Tails(text, text.Bounds.Y + bottom - line, scale) * scale - 0.01) / scale;
        Clip = new RectangleGeometry(new Rect(0, 0, finalSize.Width, bottom > finalSize.Height + 0.01 ? finalSize.Height : Math.Max(finalSize.Height, tails)));
        return finalSize;
    }
}
