using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// Places a CommandButton's caption, and with <c>Style</c> 1 draws its picture above it, as VB6 SP6 does: #4551 and #4586 (oracle PR
/// #5031), #8893 and #8896, in docs/vb6-fidelity-oracle/pictures-and-long-captions-on-buttons.md.
/// </summary>
internal sealed class CommandButtonCaptionPanel : Decorator
{
    private VBCommandButton? Button => TemplatedParent as VBCommandButton;

    protected override Size MeasureOverride(Size availableSize)
    {
        // The words have the button's width less 8 pixels (measured, #8893).
        Child?.Measure(new Size(Math.Max(0, availableSize.Width - 8), double.PositiveInfinity));
        return Child?.DesiredSize ?? default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // The full lines are measured even when the face is too short; the edge clips them, rather than squeezing them.
        Clip = new RectangleGeometry(new Rect(2, 2, Math.Max(0, finalSize.Width - 4), Math.Max(0, finalSize.Height - 4)));
        if (Child is null)
            return finalSize;
        var size = Child.DesiredSize;
        var height = CaptionLine.WholeHeight(Child);
        var down = Button is { IsPressed: true } ? 1 : 0;
        var top = Button?.ShownPicture is not null ? ButtonPictures.CaptionTop(finalSize, height)
            : Math.Truncate((finalSize.Height - (Button is { Style: VBButtonStyle.Graphical } ? 0 : 1) - height) / 2);
        var place = new Point(Math.Truncate((finalSize.Width - size.Width) / 2) + down, top + down);
        Child.Arrange(new Rect(place, size));
        // A word that's too long is cut 4 pixels from the sides (measured, #8893).
        Child.Clip = Child is CaptionLine { IsTooWide: true }
            ? new RectangleGeometry(new Rect(4 - place.X, -place.Y, Math.Max(0, finalSize.Width - 8), finalSize.Height)) : null;
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        if (Button is { ShownPicture: { } picture } button)
            ButtonPictures.Draw(context, picture, Bounds.Size, CaptionLine.WholeHeight(Child), button.IsDisplayedAsDefault ? 3 : 2,
                button.IsPressed);
        // Without a caption only a graphical one has it (measured, #9009).
        if (Button is { Style: VBButtonStyle.Graphical } || Child is CaptionLine { TextWidth: > 0 })
            FocusDots.DrawInside(context, this);
    }
}
