using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace HexIDE.Runtime.Printing;

// GDI's text metrics and explicit kerning pairs match Microsoft Print to PDF's measured advances
// at the corresponding negative pixel height (oracle PR #7271, Font sizes).
internal sealed partial class GdiPrinterFontMetrics : IPrinterFontMetrics
{
    private readonly nint dc;
    private readonly nint font;
    private readonly nint previous;
    private readonly Dictionary<(char First, char Second), int> kerning = [];

    internal GdiPrinterFontMetrics(PrinterTextStyle style)
    {
        dc = CreateCompatibleDC(0);
        if (dc == 0)
            throw new Win32Exception();

        try
        {
            font = CreateFontW(-style.Pixels, 0, 0, 0, style.Bold ? 700 : 400, style.Italic ? 1u : 0u,
                0, 0, 0, 0, 0, 0, 0, style.Family);
            if (font == 0)
                throw new Win32Exception();
            previous = SelectObject(dc, font);
            if (previous is 0 or -1 || !GetTextMetricsW(dc, out var metrics))
                throw new Win32Exception();

            Height = metrics.Height;
            Ascent = metrics.Ascent;
            ColumnWidth = Math.Max(1, metrics.AverageWidth);

            var count = GetKerningPairsW(dc, 0, null);
            if (count != 0)
            {
                var pairs = new KerningPair[count];
                var read = GetKerningPairsW(dc, count, pairs);
                for (var index = 0; index < read; index++)
                {
                    var pair = pairs[index];
                    kerning[(unchecked((char)pair.First), unchecked((char)pair.Second))] = pair.Amount;
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public int Height { get; }
    public int Ascent { get; }
    public int ColumnWidth { get; }

    public int Measure(string text, int[]? offsets)
    {
        if (text.Length == 0)
            return 0;
        if (!GetTextExtentPoint32W(dc, text, text.Length, out var extent))
            throw new Win32Exception();

        int[]? cumulative = null;
        if (offsets is not null)
        {
            cumulative = new int[text.Length];
            if (!GetTextExtentExPointW(dc, text, text.Length, int.MaxValue, out _, cumulative, out _))
                throw new Win32Exception();
        }

        var adjustment = 0;
        var glyph = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (index > 0 && kerning.TryGetValue((text[index - 1], text[index]), out var amount))
                adjustment += amount;
            if (offsets is not null && !(index > 0 && char.IsSurrogatePair(text[index - 1], text[index])))
                offsets[glyph++] = (index == 0 ? 0 : cumulative![index - 1]) + adjustment;
        }
        return extent.Width + adjustment;
    }

    public void Dispose()
    {
        if (previous is not (0 or -1))
            SelectObject(dc, previous);
        if (font != 0)
            DeleteObject(font);
        DeleteDC(dc);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Extent { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Metrics
    {
        public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AverageWidth, MaximumWidth, Weight, Overhang, AspectX, AspectY;
        public ushort First, Last, Default, Break;
        public byte Italic, Underlined, StruckOut, PitchAndFamily, Charset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KerningPair { public ushort First, Second; public int Amount; }

    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateFontW(int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeOut, uint charset, uint outputPrecision, uint clipPrecision,
        uint quality, uint pitchAndFamily, string face);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial nint SelectObject(nint dc, nint value);
    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextExtentPoint32W(nint dc, string text, int count, out Extent extent);
    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextExtentExPointW(nint dc, string text, int count, int maxExtent, out int fit,
        [Out] int[] advances, out Extent extent);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextMetricsW(nint dc, out Metrics metrics);
    [LibraryImport("gdi32.dll")]
    private static partial uint GetKerningPairsW(nint dc, uint count, [Out] KerningPair[]? pairs);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint value);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);
}
