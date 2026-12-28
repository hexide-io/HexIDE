using System;
using System.Linq;
using SkiaSharp;

namespace HexIDE.Runtime.Printing;

internal readonly record struct PrinterTextStyle(string Family, int Pixels, bool Bold, bool Italic)
{
    // The three below are for a form and a PictureBox (#989). The Printer's page draws its text itself.
    internal bool Underline { get; init; }
    internal bool StrikeOut { get; init; }
    internal byte Charset { get; init; }

    internal static PrinterTextStyle Default => new("Arial", 69, false, false);

    internal SKFontStyle SkiaStyle => new(Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
        SKFontStyleWidth.Normal, Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
}

internal interface IPrinterTextMetrics
{
    /// <summary>The installed face's own name for <paramref name="family"/>, matched in any case, or null.</summary>
    string? Family(string family);
    IPrinterFontMetrics Open(PrinterTextStyle style);
}

internal interface IPrinterFontMetrics : IDisposable
{
    int Height { get; }
    int Ascent { get; }
    int ColumnWidth { get; }

    /// <summary>The family the text is measured in where the style's own isn't installed, and null where it is.</summary>
    string? Substitute => null;

    // One offset per Unicode scalar, relative to the start of the text.
    int Measure(string text, int[]? offsets = null);

    /// <summary>How far a slanted or thickened glyph reaches past its own width, in a font Windows makes bold or italic by itself.</summary>
    int Overhang => 0;

    /// <summary>Whether the font comes in every size, and not in a few drawn ones.</summary>
    bool Scales => true;

    /// <summary>The text as pixels, each Unicode scalar at its own start, and <paramref name="width"/> pixels to the text's end.</summary>
    TextMask Render(string text, int[] starts, int width) => throw new NotSupportedException();
}

/// <summary>How much of each pixel a text covers, 0 to 255, row by row. <paramref name="Left"/> columns come before the text's start, for a
/// glyph that leans out of its cell.</summary>
internal sealed record TextMask(int Left, int Width, int Height, byte[] Coverage);

internal sealed class PrinterTextMetrics : IPrinterTextMetrics
{
    internal static PrinterTextMetrics Instance { get; } = new();

    public string? Family(string family) =>
        SKFontManager.Default.FontFamilies.FirstOrDefault(installed => installed.Equals(family, StringComparison.OrdinalIgnoreCase));

    /// <summary>The text with U+FFFD for each half of a character on its own, such as an emoji cut by Left$. Skia gives no glyphs at all
    /// for a text with one in it, and Windows gives each half a glyph.</summary>
    internal static string WholeCharacters(string text) => text.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF') < 0
        ? text : string.Concat(text.EnumerateRunes());

    public IPrinterFontMetrics Open(PrinterTextStyle style) => OperatingSystem.IsWindows()
        ? new GdiPrinterFontMetrics(style)
        : new MappedPrinterFontMetrics(style, Family(style.Family) is not null);

    private sealed class MappedPrinterFontMetrics : IPrinterFontMetrics
    {
        private readonly SKTypeface typeface;
        private readonly SKFont font;
        private readonly bool underline, strikeOut;

        internal MappedPrinterFontMetrics(PrinterTextStyle style, bool installed)
        {
            // Match the runtime's family mapping for screen text (VBFontExtensions.ToFontFamily). The page is drawn in the same
            // family, from the PDF's own checked source.
            var family = installed ? style.Family : "Liberation Sans";
            typeface = SKFontManager.Default.MatchFamily(family, style.SkiaStyle) ?? SKTypeface.CreateDefault();
            Substitute = installed ? null : typeface.FamilyName;
            font = new SKFont(typeface, style.Pixels);
            (underline, strikeOut) = (style.Underline, style.StrikeOut);
            var metrics = font.Metrics;
            Height = Math.Max(1, (int)Math.Round(metrics.Descent - metrics.Ascent));
            Ascent = (int)Math.Round(-metrics.Ascent);
            ColumnWidth = Math.Max(1, (int)Math.Round(metrics.AverageCharacterWidth));
        }

        public int Height { get; }
        public int Ascent { get; }
        public int ColumnWidth { get; }
        public string? Substitute { get; }

        public int Measure(string text, int[]? offsets)
        {
            var widths = font.GetGlyphWidths(WholeCharacters(text));
            var width = 0;
            for (var index = 0; index < widths.Length; index++)
            {
                if (offsets is not null)
                    offsets[index] = width;
                width += (int)Math.Round(widths[index]);
            }

            return width;
        }

        public TextMask Render(string text, int[] starts, int width)
        {
            var left = Height;
            using var bitmap = new SKBitmap(new SKImageInfo(width + 2 * left, Height, SKColorType.Alpha8, SKAlphaType.Premul));
            bitmap.Erase(SKColors.Transparent);
            using (var canvas = new SKCanvas(bitmap))
            using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = true })
            {
                var glyphs = font.GetGlyphs(WholeCharacters(text));
                using var run = new SKTextBlobBuilder();
                run.AddPositionedRun(glyphs, font, Array.ConvertAll(starts, x => new SKPoint(left + x, Ascent)));
                using var blob = run.Build();
                if (blob is not null)
                    canvas.DrawText(blob, 0, 0, paint);
                var thickness = Math.Max(1, (int)Math.Round(font.Metrics.UnderlineThickness ?? 1));
                if (underline)
                    canvas.DrawRect(left, Math.Min(Height - thickness, Ascent + 1), width, thickness, paint);
                if (strikeOut)
                    canvas.DrawRect(left, Ascent - (int)Math.Round(font.Metrics.XHeight / 2), width, thickness, paint);
            }
            var coverage = new byte[bitmap.Width * bitmap.Height];
            for (var y = 0; y < bitmap.Height; y++)
                bitmap.GetPixelSpan().Slice(y * bitmap.RowBytes, bitmap.Width).CopyTo(coverage.AsSpan(y * bitmap.Width));
            return new TextMask(left, bitmap.Width, bitmap.Height, coverage);
        }

        public void Dispose()
        {
            font.Dispose();
            typeface.Dispose();
        }
    }
}
