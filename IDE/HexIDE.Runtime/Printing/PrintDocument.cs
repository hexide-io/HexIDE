using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HexIDE.Pdf;
using SkiaSharp;

namespace HexIDE.Runtime.Printing;

/// <summary>A completed job is borrowed by the output for the duration of the call, including its checked fonts.</summary>
internal interface IPrinterOutput
{
    /// <param name="copies">The program's <c>Copies</c> at <c>EndDoc</c>, reported with the document. The PDF holds one.</param>
    void Deliver(string title, IReadOnlyList<PdfPage> pages, int copies = 1);
}

internal sealed class UnimplementedPrinterOutput : IPrinterOutput
{
    internal static UnimplementedPrinterOutput Instance { get; } = new();

    public void Deliver(string title, IReadOnlyList<PdfPage> pages, int copies = 1) =>
        throw VbPrinter.Failed("A program made with HexIDE can't save a printed document yet (#7107).");
}

internal sealed class PrintDocument(Func<PrinterTextStyle, IPdfFontSource> fontSource) : IDisposable
{
    internal const int Dpi = 600;
    internal static float Points(int pixels) => pixels * 72f / Dpi;

    private readonly Dictionary<(string Family, bool Bold, bool Italic), PdfFont> fonts = [];
    private readonly List<PdfPage> pages = [];
    private List<PdfPageItem>? items;
    private (int Width, int Height) pageSize;

    internal int Page => pages.Count + 1;
    internal bool HasPage => items is not null;
    internal int PixelHeight => pageSize.Height;

    /// <summary>Whether the program has had the error for all of this document: it couldn't be saved, and nothing has been
    /// printed in it since (#8551).</summary>
    internal bool FailureReported { get; set; }

    internal void BeginPage((int Width, int Height) size)
    {
        FailureReported = false;
        if (HasPage)
            return;
        pageSize = size;
        items = [];
    }

    internal void EndPage()
    {
        if (items is null)
            return;
        pages.Add(OpenPage(items));
        items = null;
    }

    private PdfPage OpenPage(List<PdfPageItem> drawn) => new(Points(pageSize.Width), Points(pageSize.Height), drawn);

    /// <summary>The pages as they'd be saved now, the open one included. It stays open: a document that can't be saved goes on
    /// as it was (#8551).</summary>
    internal IReadOnlyList<PdfPage> AllPages() => items is null ? [.. pages] : [.. pages, OpenPage(items)];

    /// <summary>Raises the printer error <see cref="Draw(string,int,int,PrinterTextStyle,SKColor,IPrinterFontMetrics)"/> would,
    /// with nothing drawn and no page opened.</summary>
    internal void Check(string text, PrinterTextStyle style, IPrinterFontMetrics metrics) => Glyphs(text, style, metrics);

    private (PdfFont Font, ushort[] Glyphs) Glyphs(string text, PrinterTextStyle style, IPrinterFontMetrics metrics)
    {
        var font = Resolve(style, metrics.Substitute);
        using var skiaFont = new SKFont(font.Typeface, style.Pixels);
        var glyphs = skiaFont.GetGlyphs(PrinterTextMetrics.WholeCharacters(text));
        if (glyphs.Contains((ushort)0))
            throw VbPrinter.Failed($"The font '{font.Typeface.FamilyName}' has no character for part of this text.");
        return (font, glyphs);
    }

    internal int Draw(string text, int x, int baseline, PrinterTextStyle style, SKColor color, IPrinterFontMetrics metrics)
    {
        text = PrinterTextMetrics.WholeCharacters(text);
        var (font, glyphs) = Glyphs(text, style, metrics);
        var offsets = new int[glyphs.Length];
        var advance = metrics.Measure(text, offsets);
        var positions = new SKPoint[glyphs.Length];
        var clusters = new uint[glyphs.Length];
        var cluster = 0;
        var glyph = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            positions[glyph] = new SKPoint(Points(offsets[glyph]), 0);
            clusters[glyph++] = (uint)cluster;
            cluster += rune.Utf16SequenceLength;
        }
        // Row 2's Letter PDF drew Arial at 10.061 points where A4's drew 10.08, with the same advances and place. No rule
        // fits one size on one sheet, so every page draws the face at its device size.
        items!.Add(new PdfGlyphRun(font, Points(style.Pixels), Points(x), Points(baseline), text, glyphs, positions, clusters)
        {
            Color = color,
        });
        return advance;
    }

    internal void Draw(PdfPath path)
    {
        if (items is null)
            throw new InvalidOperationException();
        items.Add(path);
    }

    private PdfFont Resolve(PrinterTextStyle style, string? substitute)
    {
        var key = (style.Family, style.Bold, style.Italic);
        if (fonts.TryGetValue(key, out var font))
            return font;
        try
        {
            // The one fallback is the face the text was measured in. There is no longer list until #7107 task 3.4. Only the
            // shared resolver may admit a PDF face.
            var resolver = new PdfFontResolver(style.Family, substitute is null ? [] : [substitute], fontSource(style));
            (font, _) = resolver.Resolve();
        }
        catch (PdfFontException exception)
        {
            throw VbPrinter.Failed("No font here can print this text: "
                + string.Join(", ", exception.Rejections.Select(rejected => $"{rejected.Family} ({rejected.Reason})")) + ".");
        }
        fonts.Add(key, font);
        return font;
    }

    public void Dispose()
    {
        foreach (var font in fonts.Values)
            font.Dispose();
    }
}
