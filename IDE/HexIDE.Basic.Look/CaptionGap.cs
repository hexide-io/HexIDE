using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;

namespace HexIDE.Basic.Look;

/// <summary>
/// Leaves a gap in a group box's frame where its caption is. A fill behind the caption would hide the line too, and show as a patch
/// wherever the box isn't on that colour: a dialog is on the window's colour, and a tab page isn't.
/// </summary>
/// <remarks>The frame and its caption are in one panel, so their bounds are measured from the same corner.</remarks>
internal sealed class CaptionGap
{
    public static readonly AttachedProperty<ContentPresenter?> OfProperty = AvaloniaProperty.RegisterAttached<CaptionGap, Decorator, ContentPresenter?>("Of");

    static CaptionGap() => OfProperty.Changed.AddClassHandler<Decorator>((frame, change) =>
    {
        frame.PropertyChanged -= Moved;
        if (change.GetNewValue<ContentPresenter?>() is not { } caption)
            return;
        frame.PropertyChanged += Moved;
        // Both go with the template that made them.
        caption.PropertyChanged += (sender, e) => Moved(frame, e);
        Leave(frame);
    });

    public static ContentPresenter? GetOf(Decorator frame) => frame.GetValue(OfProperty);

    public static void SetOf(Decorator frame, ContentPresenter? caption) => frame.SetValue(OfProperty, caption);

    private static void Moved(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == Visual.BoundsProperty)
            Leave((Decorator)sender!);
    }

    private static void Leave(Decorator frame)
    {
        var frameArea = new Rect(frame.Bounds.Size);
        frame.Clip = GetOf(frame) is { } caption && caption.Bounds.Width > caption.Padding.Left + caption.Padding.Right
            ? new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(frameArea),
                new RectangleGeometry(caption.Bounds.Translate(-(Vector)frame.Bounds.Position)))
            : null;
    }
}
