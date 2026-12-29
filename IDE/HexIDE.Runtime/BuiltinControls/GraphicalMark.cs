using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>The name of the theme that a CheckBox with <c>Style</c> 1 has. The IDE takes a theme from here under a type of ours.</summary>
internal static class GraphicalCheckBox;

/// <summary>The name of the theme that an OptionButton with <c>Style</c> 1 has.</summary>
internal static class GraphicalOptionButton;

/// <summary>
/// The button that a CheckBox or an OptionButton with <c>Style</c> 1 (Graphical) is, around its caption, as VB6 SP6 draws it (#8902):
/// docs/vb6-fidelity-oracle/a-checkbox-and-an-optionbutton-drawn-as-buttons.md. It's down while it's on or held, and while it's on every
/// second pixel of its face is white.
/// </summary>
internal sealed class GraphicalMark : Decorator
{
    internal static readonly StyledProperty<bool> IsOnProperty = AvaloniaProperty.Register<GraphicalMark, bool>("IsOn");
    internal static readonly StyledProperty<bool> IsHeldProperty = AvaloniaProperty.Register<GraphicalMark, bool>("IsHeld");
    internal static readonly StyledProperty<IBrush?> FaceProperty = AvaloniaProperty.Register<GraphicalMark, IBrush?>("Face");
    internal static readonly StyledProperty<IBrush?> HighlightProperty = AvaloniaProperty.Register<GraphicalMark, IBrush?>("Highlight");
    internal static readonly StyledProperty<IBrush?> LightProperty = AvaloniaProperty.Register<GraphicalMark, IBrush?>("Light");
    internal static readonly StyledProperty<IBrush?> ShadowProperty = AvaloniaProperty.Register<GraphicalMark, IBrush?>("Shadow");
    internal static readonly StyledProperty<IBrush?> DarkShadowProperty = AvaloniaProperty.Register<GraphicalMark, IBrush?>("DarkShadow");

    internal bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    internal bool IsHeld { get => GetValue(IsHeldProperty); set => SetValue(IsHeldProperty, value); }
    internal IBrush? Face { get => GetValue(FaceProperty); set => SetValue(FaceProperty, value); }
    internal IBrush? Highlight { get => GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }
    internal IBrush? Light { get => GetValue(LightProperty); set => SetValue(LightProperty, value); }
    internal IBrush? Shadow { get => GetValue(ShadowProperty); set => SetValue(ShadowProperty, value); }
    internal IBrush? DarkShadow { get => GetValue(DarkShadowProperty); set => SetValue(DarkShadowProperty, value); }

    static GraphicalMark()
    {
        AffectsRender<GraphicalMark>(IsOnProperty, IsHeldProperty, FaceProperty, HighlightProperty, LightProperty, ShadowProperty, DarkShadowProperty);
        AffectsArrange<GraphicalMark>(IsOnProperty, IsHeldProperty);
    }

    public GraphicalMark() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);

    private bool IsDown => IsOn || IsHeld;

    private Bitmap? Picture => ButtonPictures.Of(TemplatedParent)?.Shown((TemplatedParent as Control)?.IsEnabled != false, IsDown);

    /// <summary>After a change that isn't one of its own, such as another picture.</summary>
    internal void Update()
    {
        InvalidateArrange();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // The words have the control's width less 8 pixels, as a CommandButton's (measured, #8893).
        Child?.Measure(new Size(Math.Max(0, availableSize.Width - 8), double.PositiveInfinity));
        return Child?.DesiredSize ?? default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is null)
            return finalSize;
        var (text, height, down) = (Child.DesiredSize, CaptionLine.WholeHeight(Child), IsDown ? 1 : 0);
        var top = Picture is null ? Math.Truncate((finalSize.Height - height) / 2) : ButtonPictures.CaptionTop(finalSize, height);
        var place = new Point(Math.Truncate((finalSize.Width - text.Width) / 2) + down, top + down);
        Child.Arrange(new Rect(place, text));
        // Lines that are too high are cut at the edge, and a word that's too long 4 pixels from the sides.
        var side = Child is CaptionLine { IsTooWide: true } ? 4 : 2;
        var room = new Rect(side, 2, Math.Max(0, finalSize.Width - 2 * side), Math.Max(0, finalSize.Height - 4));
        Child.Clip = new RectangleGeometry(room.Translate(-(Vector)place));
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        var box = new Rect(Bounds.Size);
        var face = new Rect(2, 2, Math.Max(0, box.Width - 4), Math.Max(0, box.Height - 4));
        if (Face is { } fill)
            context.FillRectangle(fill, box);
        if (IsOn && Highlight is ISolidColorBrush { Color: var white })
            context.FillRectangle(Dots(white, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1), face);
        if (Picture is { } picture)
            ButtonPictures.Draw(context, picture, Bounds.Size, CaptionLine.WholeHeight(Child), border: 2, IsDown);
        var (outerLight, outerDark, innerLight, innerDark) = (Highlight, DarkShadow, Light, Shadow);
        FrameEdge.Ring(context, box, IsDown ? outerDark : outerLight, IsDown ? outerLight : outerDark);
        FrameEdge.Ring(context, box.Deflate(1), IsDown ? innerDark : innerLight, IsDown ? innerLight : innerDark);
        FocusDots.DrawInside(context, this, IsOn);
    }

    // One dot is one pixel of the screen, so it's as fine at 150% as at 100%.
    internal static ImageBrush Dots(Color colour, double scaling)
    {
        var tile = new WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96), PixelFormats.Bgra8888, AlphaFormat.Unpremul);
        using (var pixels = tile.Lock())
        {
            var bgra = BitConverter.GetBytes(colour.ToUInt32());
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, pixels.Address, 4);
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, pixels.Address + pixels.RowBytes + 4, 4);
        }
        return new ImageBrush(tile)
        {
            TileMode = TileMode.Tile, Stretch = Stretch.Fill,
            DestinationRect = new RelativeRect(0, 0, 2 / scaling, 2 / scaling, RelativeUnit.Absolute),
        };
    }
}
