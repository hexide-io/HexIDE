using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Printing;

namespace HexIDE.Runtime.AvaloniaInterop;

// Print, TextWidth and TextHeight (#989): docs/vb6-fidelity-oracle/print-on-a-form-zones-columns-currentx-and-textwidth.md.
internal sealed partial class RuntimeDrawing : IPrintedTextDevice
{
    private PrinterTextStyle fontStyle;
    private IPrinterFontMetrics? font;
    // The same font for the sharp picture, at the screen's scale, or null where it comes in a few sizes only.
    private IPrinterFontMetrics? sharpFont;
    private double sharpFontScale;

    internal static bool IsMeasure(string name) => name.Equals("TextWidth", StringComparison.OrdinalIgnoreCase)
        || name.Equals("TextHeight", StringComparison.OrdinalIgnoreCase);

    internal static bool IsPrint(string name) => name.Equals("Print", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a Print on this object is measured. What one on an MDI form does isn't.</summary>
    internal bool TakesPrint => owner is not Window || isForm;

    /// <summary>Prints a list that has been read to its end.</summary>
    internal void Print(PrintedTextLayout.Whole list)
    {
        EnsureSurface();
        list.PrintOn(new PrintedTextLayout.Target(this));
        Changed();
    }

    private Vb6Value MeasureText(string name, IReadOnlyList<Vb6Value> args)
    {
        if (args.Count != 1)
            throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        if (args[0].IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        var lines = PrintedTextLayout.Lines(VbDisplay.ToText(ObjectAsValue.Scalar(args[0], null)));
        var vertical = name.Equals("TextHeight", StringComparison.OrdinalIgnoreCase);
        var metrics = Font();
        var pixels = vertical ? lines.Length * metrics.Height : PrintedTextLayout.Width(lines, metrics);
        // A width past an Integer's is error 6. From 65,536 pixels on VB6 starts again at 0, which isn't copied: it's a wrong number (measured).
        if (!vertical && pixels > short.MaxValue)
            throw new VBRunTimeException(VBStandardError.Overflow);
        return new Vb6Value((float)(pixels * VBScaleModeExtensions.PixelToTwips / Scale.TwipsPerUnit(vertical)));
    }

    // Opened again only when the program has changed it, since a list can print thousands of items.
    private IPrinterFontMetrics Font()
    {
        var wanted = ControlFont.TryDescriptor(owner, out var shared) ? shared : AttachedProperties.GetFont(owner) ?? VBFont.Default;
        var style = new PrinterTextStyle(wanted.FontFamilyName, Math.Max(1, (int)Math.Round(wanted.ToFontSize())), wanted.Bold, wanted.Italic)
        {
            Underline = wanted.Underline, StrikeOut = wanted.Strikethrough, Charset = (byte)wanted.Charset,
        };
        if (font is null || style != fontStyle)
        {
            CloseFont();
            font = PrinterTextMetrics.Instance.Open(style);
            fontStyle = style;
        }
        return font;
    }

    private void CloseFont()
    {
        font?.Dispose();
        font = null;
        CloseSharpFont();
    }

    private void CloseSharpFont()
    {
        sharpFont?.Dispose();
        sharpFont = null;
        sharpFontScale = 0;
    }

    private IPrinterFontMetrics? SharpFont(double scale)
    {
        if (sharpFontScale == scale) return sharpFont;
        CloseSharpFont();
        sharpFontScale = scale;
        var style = fontStyle with { Pixels = Math.Max(1, (int)Math.Round(fontStyle.Pixels * scale)), Family = EverySize(fontStyle.Family) };
        sharpFont = PrinterTextMetrics.Instance.Open(style);
        if (!sharpFont.Scales)
        {
            sharpFont.Dispose();
            sharpFont = null;
        }
        return sharpFont;
    }

    // Windows has these two drawn in a few sizes, and beside each a font that looks the same in every size.
    private static string EverySize(string family) => family.Equals("MS Sans Serif", StringComparison.OrdinalIgnoreCase) ? "Microsoft Sans Serif"
        : family.Equals("MS Serif", StringComparison.OrdinalIgnoreCase) ? "Times New Roman" : family;

    // In Form_Load nothing is in the window yet, but it knows its display.
    private double ScreenScale() => (TopLevel.GetTopLevel(host) ?? owner as TopLevel ?? owner.FindLogicalAncestorOfType<TopLevel>())?.RenderScaling ?? 1;

    int IPrintedTextDevice.X
    {
        get => ToPixel(state.CurrentX);
        // Only a text moves CurrentY to a whole pixel, and Tab, Spc and a comma leave it as it is (measured).
        set => state.CurrentX = ToTwips(value);
    }

    // CurrentX is 0 after a new line in the program's own units, wherever ScaleLeft puts that (measured).
    int IPrintedTextDevice.Start => DrawingState.WholeOrLeast(-Scale.Origin(false) * Scale.TwipsPerUnit(false) / VBScaleModeExtensions.PixelToTwips);

    IPrinterFontMetrics IPrintedTextDevice.OpenFont() => new KeptFont(Font());

    void IPrintedTextDevice.EndLine(IPrinterFontMetrics metrics) =>
        MoveTo(((IPrintedTextDevice)this).Start, ToPixel(state.CurrentY) + metrics.Height);

    void IPrintedTextDevice.Check(string[] parts, IPrinterFontMetrics metrics) { }

    void IPrintedTextDevice.Draw(string text, IPrinterFontMetrics metrics) => DrawText(text, metrics.Measure(text), metrics);

    // The gap is part of the text: an underline runs through it, and BackColor fills it without FontTransparent (measured).
    void IPrintedTextDevice.Skip(int x, IPrinterFontMetrics metrics)
    {
        var from = ToPixel(state.CurrentX);
        if (x > from && (fontStyle.Underline || fontStyle.StrikeOut || !state.FontTransparent))
            DrawText(" ", x - from, metrics);
        else
            MoveTo(x, ToPixel(state.CurrentY));
    }

    private static int ToPixel(int twips) => DrawingState.Whole((double)twips / VBScaleModeExtensions.PixelToTwips);

    // A place too far for a Long starts again at the other end, as in VB6 (measured, #9016).
    private static int ToTwips(int pixel) => unchecked(pixel * (int)VBScaleModeExtensions.PixelToTwips);

    private void MoveTo(int x, int y) => (state.CurrentX, state.CurrentY) = (ToTwips(x), ToTwips(y));

    // DrawMode, DrawWidth and DrawStyle have no part in it (measured).
    private void DrawText(string text, int advance, IPrinterFontMetrics metrics)
    {
        var (x, y) = (ToPixel(state.CurrentX), ToPixel(state.CurrentY));
        if (x < width && y < height && x + advance + metrics.Height > 0 && y + metrics.Height > 0)
        {
            if (!state.FontTransparent)
                Fill(x, y, advance + metrics.Overhang, metrics.Height, Background());
            var (start, shown, starts, across) = Showing(text, x, advance, metrics);
            var scale = ScreenScale();
            var sharp = scale == 1 && pixels.Sharp is null && keptPixels.Sharp is null ? null : Sharpened(scale);
            var mask = metrics.Render(shown, starts, across);
            var left = start - mask.Left;
            var colour = Foreground();
            for (var row = Math.Max(0, -y); row < mask.Height && y + row < height; row++)
            for (var column = Math.Max(0, -left); column < mask.Width && left + column < width; column++)
                Blend(left + column, y + row, colour, mask.Coverage[row * mask.Width + column], alone: sharp is not null);
            if (sharp is not null)
            {
                scale = sharpFontScale;
                mask = sharp.Render(shown, Array.ConvertAll(starts, offset => (int)Math.Round(offset * scale)), (int)Math.Round(across * scale));
                left = (int)Math.Round(start * scale) - mask.Left;
                var top = (int)Math.Round((y + metrics.Ascent) * scale) - sharp.Ascent;
                pixels.BlendSharp(mask, left, top, colour);
                if (autoRedraw) keptPixels.BlendSharp(mask, left, top, colour);
            }
        }
        MoveTo(x + advance, y);
    }

    // Both pictures go on at the scale they began with, until they're cleared.
    private IPrinterFontMetrics? Sharpened(double scale)
    {
        if (pixels.Sharp is not null) scale = pixels.SharpScale;
        else if (keptPixels.Sharp is not null) scale = keptPixels.SharpScale;
        pixels.Sharpen(scale);
        if (autoRedraw) keptPixels.Sharpen(scale);
        return SharpFont(scale);
    }

    // The part of a long text that can reach the surface, since VB6 draws one of any length (measured), and where each letter of it starts.
    private (int X, string Text, int[] Starts, int Advance) Showing(string text, int x, int advance, IPrinterFontMetrics metrics)
    {
        var offsets = new int[text.EnumerateRunes().Count()];
        _ = metrics.Measure(text, offsets);
        if (advance <= 2 * width || offsets.Length == 1)
            return (x, text, offsets, advance);
        // One letter leans at most its height out of its cell.
        var first = Math.Max(0, Array.FindLastIndex(offsets, offset => x + offset <= -metrics.Height));
        var after = Array.FindIndex(offsets, first + 1, offset => x + offset >= width + metrics.Height);
        var end = after < 0 ? advance : offsets[after];
        var count = (after < 0 ? offsets.Length : after) - first;
        return (x + offsets[first], string.Concat(text.EnumerateRunes().Skip(first).Take(count)),
            Array.ConvertAll(offsets[first..(first + count)], offset => offset - offsets[first]), end - offsets[first]);
    }

    private void Fill(int left, int top, int across, int down, int colour)
    {
        for (var y = Math.Max(0, top); y < Math.Min(height, top + down); y++)
        for (var x = Math.Max(0, left); x < Math.Min(width, left + across); x++)
            Put(x, y, colour);
    }

    private void Blend(int x, int y, int colour, int coverage, bool alone)
    {
        if (coverage == 0) return;
        drawnOn = true;
        if (x < pixels.Width && y < pixels.Height) pixels.Blend(x, y, colour, coverage, alone);
        if (!autoRedraw) return;
        GrowKept(x, y);
        keptPixels.Blend(x, y, colour, coverage, alone);
    }

    // The buffer is premultiplied, so a pixel nothing was drawn on yet keeps showing the background, or a Picture, behind the glyph's edge.
    private static int Over(int under, int colour, int coverage)
    {
        int Channel(int shift) => ((colour >>> shift & 255) * coverage + (under >>> shift & 255) * (255 - coverage) + 127) / 255 << shift;
        return Channel(24) | Channel(16) | Channel(8) | Channel(0);
    }

    private static int Beneath(int colour, int ground)
    {
        var rest = 255 - (colour >>> 24);
        int Channel(int shift) => Math.Min(255, (colour >>> shift & 255) + ((ground >>> shift & 255) * rest + 127) / 255) << shift;
        return 255 << 24 | Channel(16) | Channel(8) | Channel(0);
    }

    /// <summary>The surface's font, lent to a list's layout, which closes what it opens.</summary>
    private sealed class KeptFont(IPrinterFontMetrics kept) : IPrinterFontMetrics
    {
        public int Height => kept.Height;
        public int Ascent => kept.Ascent;
        public int ColumnWidth => kept.ColumnWidth;
        public int Overhang => kept.Overhang;
        public bool Scales => kept.Scales;
        public string? Substitute => kept.Substitute;
        public int Measure(string text, int[]? offsets) => kept.Measure(text, offsets);
        public TextMask Render(string text, int[] starts, int width) => kept.Render(text, starts, width);
        public void Dispose() { }
    }
}
