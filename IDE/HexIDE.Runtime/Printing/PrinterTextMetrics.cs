using System;
using System.Linq;
using SkiaSharp;

namespace HexIDE.Runtime.Printing;

internal readonly record struct PrinterTextStyle(string Family, int Pixels, bool Bold, bool Italic)
{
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
}

internal sealed class PrinterTextMetrics : IPrinterTextMetrics
{
    internal static PrinterTextMetrics Instance { get; } = new();

    public string? Family(string family) =>
        SKFontManager.Default.FontFamilies.FirstOrDefault(installed => installed.Equals(family, StringComparison.OrdinalIgnoreCase));

    public IPrinterFontMetrics Open(PrinterTextStyle style) => OperatingSystem.IsWindows()
        ? new GdiPrinterFontMetrics(style)
        : new MappedPrinterFontMetrics(style, Family(style.Family) is not null);

    private sealed class MappedPrinterFontMetrics : IPrinterFontMetrics
    {
        private readonly SKTypeface typeface;
        private readonly SKFont font;

        internal MappedPrinterFontMetrics(PrinterTextStyle style, bool installed)
        {
            // Match the runtime's family mapping for screen text (VBFontExtensions.ToFontFamily). The page is drawn in the same
            // family, from the PDF's own checked source.
            var family = installed ? style.Family : "Liberation Sans";
            typeface = SKFontManager.Default.MatchFamily(family, style.SkiaStyle) ?? SKTypeface.CreateDefault();
            Substitute = installed ? null : typeface.FamilyName;
            font = new SKFont(typeface, style.Pixels);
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
            var widths = font.GetGlyphWidths(text);
            var width = 0;
            for (var index = 0; index < widths.Length; index++)
            {
                if (offsets is not null)
                    offsets[index] = width;
                width += (int)Math.Round(widths[index]);
            }

            return width;
        }

        public void Dispose()
        {
            font.Dispose();
            typeface.Dispose();
        }
    }
}
