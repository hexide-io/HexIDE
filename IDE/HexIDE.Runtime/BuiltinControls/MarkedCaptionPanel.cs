using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// Places a CheckBox's box or an OptionButton's circle, its first child, and the caption's line beside it, its second, as VB6 SP6 does at
/// 96 DPI (#8892): docs/vb6-fidelity-oracle/pictures-and-long-captions-on-buttons.md. Both are centred from top to bottom, whatever
/// the control's height. The third is the <see cref="FocusLine"/>, over all of it.
/// </summary>
internal sealed class MarkedCaptionPanel : Panel
{
    // Two pixels and half a 0 beside the mark: 18 in the default font, and more in a larger one or in bold (measured, #9009).
    private double CaptionLeft => 15 + (TemplatedParent is TemplatedControl owner
        ? Math.Floor((Math.Round(CaptionWidths.Of(owner, forBreaks: false)("0")) + FontLines.Overhang(owner)) / 2) : 3);

    /// <summary>How far in the mark begins: an OptionButton's circle has a pixel to its left, and a CheckBox's box has none.</summary>
    public double MarkLeft { get; set; }

    /// <summary>With <c>Alignment</c> 1 the caption begins 2 pixels in and the mark stands at the control's right edge (#8902).</summary>
    public bool MarkOnRight
    {
        get;
        set
        {
            field = value;
            InvalidateArrange();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Children[0].Measure(Size.Infinity);
        // The words have the rest of the control's width less 2 pixels (measured, #8893, #9009).
        Children[1].Measure(new Size(Math.Max(0, availableSize.Width - CaptionLeft - 2), double.PositiveInfinity));
        var (mark, caption) = (Children[0].DesiredSize, Children[1].DesiredSize);
        return new Size(CaptionLeft + caption.Width, Math.Max(mark.Height, caption.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (mark, caption) = (Children[0], Children[1]);
        var (markX, captionX) = MarkOnRight ? (finalSize.Width - mark.DesiredSize.Width + MarkLeft, 2) : (MarkLeft, CaptionLeft);
        mark.Arrange(new Rect(new Point(markX, Math.Truncate((finalSize.Height - mark.DesiredSize.Height) / 2)), mark.DesiredSize));
        var line = new Point(captionX, Math.Truncate((finalSize.Height - 1 - CaptionLine.WholeHeight(caption)) / 2));
        caption.Arrange(new Rect(line, caption.DesiredSize));
        // Drawn in a font that's a little wider, they still never run under the mark.
        caption.Clip = new RectangleGeometry(new Rect(0, -line.Y, Math.Max(0, finalSize.Width - CaptionLeft - 2), finalSize.Height));
        ClipToBounds = true;
        Children[2].Arrange(new Rect(finalSize));
        Children[2].InvalidateVisual();
        return finalSize;
    }
}
