using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace HexIDE.Runtime.Printing;

// VB6 has every width from GetTabbedTextExtent: 27,018 of 27,018, on two versions of Windows (#989). It has no letter's own place, and starts
// again at 65,536 pixels, so a text is measured whole without its kerning, and what each letter and each pair of letters has more or less there
// is added. Microsoft Print to PDF's advances match at the corresponding negative pixel height (oracle PR #7271, Font sizes). A font's
// GetKerningPairs are no substitute: by them "Total:" in Tahoma is a pixel off.
internal sealed partial class GdiPrinterFontMetrics : IPrinterFontMetrics
{
    private readonly nint dc;
    private readonly nint font;
    private readonly nint previous;
    private readonly Dictionary<char, int> letters = [];
    private readonly Dictionary<(char First, char Second), int> pairs = [];

    internal GdiPrinterFontMetrics(PrinterTextStyle style)
    {
        dc = CreateCompatibleDC(0);
        if (dc == 0)
            throw new Win32Exception();

        try
        {
            font = CreateFontW(-style.Pixels, 0, 0, 0, style.Bold ? 700 : 400, style.Italic ? 1u : 0u,
                style.Underline ? 1u : 0u, style.StrikeOut ? 1u : 0u, style.Charset, 0, 0, AntialiasedQuality, 0, style.Family);
            if (font == 0)
                throw new Win32Exception();
            previous = SelectObject(dc, font);
            if (previous is 0 or -1 || !GetTextMetricsW(dc, out var metrics))
                throw new Win32Exception();

            Height = metrics.Height;
            Ascent = metrics.Ascent;
            ColumnWidth = Math.Max(1, metrics.AverageWidth);
            Overhang = metrics.Overhang;
            Scales = (metrics.PitchAndFamily & (VectorFont | TrueTypeFont)) != 0;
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
    public int Overhang { get; }
    public bool Scales { get; }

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
            if (index > 0)
                adjustment += Pair(text[index - 1], text[index]);
            if (offsets is not null && !(index > 0 && char.IsSurrogatePair(text[index - 1], text[index])))
                offsets[glyph++] = (index == 0 ? 0 : cumulative![index - 1]) + adjustment;
            adjustment += Letter(text[index]);
        }
        return extent.Width + adjustment;
    }

    // Japanese, Chinese and Korean letters begin here. None has another width there, alone or in a pair (measured in 12 fonts), and nearly
    // every pair of a text would be a new one. The halves of a pair of surrogates come after it too.
    private const char Asian = '\u2E80';
    private const int MostPairs = 20_000;

    // A control character's, and that of a letter the font hasn't got.
    private int Letter(char letter)
    {
        if (letter >= Asian)
            return 0;
        if (!letters.TryGetValue(letter, out var more))
            letters[letter] = more = More(letter.ToString());
        return more;
    }

    // The kerning.
    private int Pair(char first, char second)
    {
        if (first >= Asian || second >= Asian)
            return 0;
        if (pairs.TryGetValue((first, second), out var more))
            return more;
        if (pairs.Count >= MostPairs)
            pairs.Clear();
        return pairs[(first, second)] = More(string.Concat(first.ToString(), second.ToString())) - Letter(first) - Letter(second);
    }

    private int More(string text) => GetTextExtentPoint32W(dc, text, text.Length, out var extent)
        ? (int)(GetTabbedTextExtentW(dc, text, text.Length, 0, 0) & 0xFFFF) - extent.Width : throw new Win32Exception();

    public TextMask Render(string text, int[] starts, int width)
    {
        // GDI wants what each UTF-16 unit moves on by, and the second half of a pair moves nothing.
        var advances = new int[text.Length];
        var glyph = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (index > 0 && char.IsSurrogatePair(text[index - 1], text[index]))
                continue;
            advances[index] = (glyph + 1 < starts.Length ? starts[glyph + 1] : width) - starts[glyph];
            glyph++;
        }

        var left = Height;
        var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = width + 2 * left, Height = -Height, Planes = 1, BitCount = 32 };
        var bitmap = CreateDIBSection(dc, in header, 0, out var bits, 0, 0);
        if (bitmap == 0)
            throw new Win32Exception();
        var before = SelectObject(dc, bitmap);
        try
        {
            // White on the section's black, so a channel is how much of the pixel is covered.
            _ = SetBkMode(dc, Transparent);
            _ = SetTextColor(dc, 0xFFFFFF);
            if (!ExtTextOutW(dc, left, 0, 0, 0, text, (uint)text.Length, advances))
                throw new Win32Exception();
            GdiFlush();
            var pixels = new int[header.Width * Height];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return new TextMask(left, header.Width, Height, Array.ConvertAll(pixels, pixel => (byte)(pixel >> 8)));
        }
        finally
        {
            SelectObject(dc, before);
            DeleteObject(bitmap);
        }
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
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ColorsUsed, ColorsImportant;
    }

    private const int Transparent = 1;
    private const byte VectorFont = 2, TrueTypeFont = 4;
    private const uint AntialiasedQuality = 4;

    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial nint CreateDIBSection(nint dc, in BitmapHeader header, uint usage, out nint bits, nint section, uint offset);
    [LibraryImport("gdi32.dll")]
    private static partial int SetBkMode(nint dc, int mode);
    [LibraryImport("gdi32.dll")]
    private static partial uint SetTextColor(nint dc, uint color);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GdiFlush();
    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ExtTextOutW(nint dc, int x, int y, uint options, nint rectangle, string text, uint count, int[] advances);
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
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetTabbedTextExtentW(nint dc, string text, int count, int tabs, nint tabPositions);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextMetricsW(nint dc, out Metrics metrics);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint value);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);
}
