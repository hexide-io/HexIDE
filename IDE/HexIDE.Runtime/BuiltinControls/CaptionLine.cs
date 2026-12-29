using System;
using System.Collections.Concurrent;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// Holds a caption in lines as high as VB6's font has them, with its letters on VB6's baseline. The font that's drawn is often a
/// substitute, whose line is higher or lower and is divided otherwise, so placing it by its own height put the letters two or three
/// pixels off (#8892). With <see cref="Caption"/> it also breaks one that's wider than the room it's given (#8893).
/// </summary>
internal sealed class CaptionLine : Decorator
{
    public static readonly StyledProperty<object?> CaptionProperty = AvaloniaProperty.Register<CaptionLine, object?>(nameof(Caption));

    /// <summary>The caption to break and show. Without it the presenter inside has its own, on one line.</summary>
    public object? Caption
    {
        get => GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    /// <summary>Whether several lines are centred, each by itself, as a CommandButton's are.</summary>
    public bool IsCentred { get; set; }

    /// <summary>Whether a word that's too long stays whole, as with <c>Style</c> 1.</summary>
    public bool WholeWords { get; set; }

    /// <summary>How wide VB6 has the widest line, or 0 without a caption.</summary>
    internal double TextWidth { get; private set; }

    /// <summary>Whether a line is wider in VB6 than the room it has, which only a whole word can be.</summary>
    internal bool IsTooWide { get; private set; }

    static CaptionLine() => AffectsMeasure<CaptionLine>(CaptionProperty);

    private int lines = 1;
    private double room = double.PositiveInfinity;

    // A program that sets the caption finds it shown at once, and not only after the next layout.
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CaptionProperty && Child is ContentPresenter presenter)
            Show(presenter, TemplatedParent as TemplatedControl);
    }

    private TextBlock? Text => (Child as ContentPresenter)?.Child as TextBlock;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is null)
            return default;
        var owner = TemplatedParent as TemplatedControl;
        if (Child is ContentPresenter presenter && IsSet(CaptionProperty))
        {
            room = availableSize.Width;
            Show(presenter, owner);
        }
        Child.Measure(Size.Infinity);
        FitToRoom();
        return new Size(Child.DesiredSize.Width, owner is null ? Child.DesiredSize.Height : Height(owner) * lines);
    }

    // The font that's drawn can have wider letters than VB6's. A caption that fits there stands a little closer then, and isn't cut off.
    private void FitToRoom()
    {
        if (Text is not { } text || double.IsInfinity(room) || !IsSet(CaptionProperty))
            return;
        // One that's too wide for VB6 as well isn't, any more.
        LetterFit.Apply(text, _ => IsTooWide ? double.PositiveInfinity : room, () =>
        {
            // The presenter isn't told, and would keep the old width.
            Child!.InvalidateMeasure();
            Child.Measure(Size.Infinity);
        });
    }

    private void Show(ContentPresenter presenter, TemplatedControl? owner)
    {
        var caption = Caption;
        if (caption is string { Length: > 0 } text && owner is not null && !double.IsInfinity(room))
        {
            var width = CaptionWidths.Of(owner);
            var whole = WholeWords || owner is VBCommandButton { Style: VBButtonStyle.Graphical };
            // Where Windows makes the bold letters from the plain ones, a line is a pixel wider (measured, #9009).
            var bold = FontLines.Overhang(owner);
            text = CaptionBreaks.Apply(text, room - bold, width, whole, out var widest);
            TextWidth = widest + bold;
            IsTooWide = whole && TextWidth > room;
            caption = text;
        }
        else
            (IsTooWide, TextWidth) = (false, 0);
        if (!Equals(presenter.Content, caption))
        {
            presenter.Content = caption;
            presenter.UpdateChild();
        }
        // Without a caption a button's picture has all the room.
        lines = caption is "" ? 0 : (caption as string)?.AsSpan().Count('\n') + 1 ?? 1;
        if (Text is not { } shown || owner is null)
            return;
        if (lines > 1)
        {
            shown.LineHeight = Height(owner);
            shown.TextAlignment = IsCentred ? TextAlignment.Center : TextAlignment.Left;
        }
        else
        {
            shown.ClearValue(TextBlock.LineHeightProperty);
            shown.ClearValue(TextBlock.TextAlignmentProperty);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is null)
            return finalSize;
        var top = TemplatedParent is TemplatedControl owner && Text is { } text
            ? Top(owner, text) : 0;
        Child.Arrange(new Rect(new Point(0, top), Child.DesiredSize));
        return finalSize;
    }

    /// <summary>Where the drawn line has to begin, from the top of VB6's, for its letters to stand on VB6's baseline.</summary>
    internal static double Top(TemplatedControl owner, TextBlock text) =>
        Math.Round(Height(owner) - Descent(owner) - text.TextLayout.Baseline);

    /// <summary>The same for text that isn't laid out yet, from the drawn font.</summary>
    internal static double Top(TemplatedControl owner)
    {
        using var layout = new TextLayout("H", new Typeface(owner.FontFamily, owner.FontStyle, owner.FontWeight), owner.FontSize, null);
        return Math.Round(Height(owner) - Descent(owner) - layout.Baseline);
    }

    private static readonly ConcurrentDictionary<Typeface, double> tails = [];

    /// <summary>How far down the longest tail in the drawn font goes, where the text begins at <paramref name="top"/>.</summary>
    /// <param name="scale">The screen's pixels to one here. The letters are drawn on a whole one.</param>
    internal static double Tails(TextBlock text, double top, double scale = 1) => Math.Round((top + text.TextLayout.Baseline) * scale) / scale + text.FontSize * tails.GetOrAdd(
        new Typeface(text.FontFamily, text.FontStyle, text.FontWeight), static face =>
        {
            // What's drawn has its bounds rounded outwards to whole pixels, which is little at this size and too much at the real one.
            const double large = 1000;
            using var layout = new TextLayout("gjpqy", face, large, null);
            return layout.TextLines[0].TextRuns.OfType<ShapedTextRun>().Max(run => run.GlyphRun.InkBounds.Bottom - layout.Baseline) / large;
        });

    /// <summary>How high a caption is in VB6's whole pixels. Where Windows enlarges the screen, layout has made it a part of one higher, and a
    /// caption centred by that stands a pixel too high (#8893).</summary>
    internal static double WholeHeight(Control? caption) => Math.Floor((caption?.DesiredSize.Height ?? 0) + 0.001);

    /// <summary>The height of a line in VB6, in pixels: measured for the usual fonts, and otherwise the drawn font's own.</summary>
    internal static new double Height(TemplatedControl owner) =>
        FontLines.Of(AttachedProperties.GetFont(owner))?.Height ?? ListBoxRowHeights.Find(AttachedProperties.GetFont(owner))
        ?? SimpleComboHeights.Find(AttachedProperties.GetFont(owner))?.Row ?? Math.Round(Metric(owner, metrics => metrics.LineSpacing));

    // How much of the line is below the letters' feet.
    private static double Descent(TemplatedControl owner) =>
        FontLines.Of(AttachedProperties.GetFont(owner))?.Descent ?? Math.Round(Metric(owner, metrics => metrics.Descent));

    private static double Metric(TemplatedControl owner, Func<FontMetrics, double> part) =>
        FontManager.Current.TryGetGlyphTypeface(new Typeface(owner.FontFamily, owner.FontStyle, owner.FontWeight), out var typeface)
            ? part(typeface.Metrics) * owner.FontSize / typeface.Metrics.DesignEmHeight : owner.FontSize;
}
