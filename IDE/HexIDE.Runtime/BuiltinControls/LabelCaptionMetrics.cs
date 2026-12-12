using System;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.BuiltinControls;

internal static partial class LabelCaptionMetrics
{
    internal static Size Measure(VBLabel label)
    {
        var caption = label.Text ?? "";
        if (label.RecognizesAccessKey) caption = VBCaption.Parse(caption).Drawn(false);
        if (caption.Length > 0 && caption.All(c => c is '\r' or '\n'))
        {
            if (!label.WordWrap)
                caption = new string('\n', CountLineBreaks(caption));
            else if (caption != "\r\n")
                throw new NotImplementedException("AutoSize for a Label caption containing only these line breaks is not measured (#922)");
        }
        var border = label.BorderStyle == VBBorder.None ? 0 : label.Appearance == VBAppearance.Flat ? 2 : 4;
        var font = AttachedProperties.GetFont(label) ?? VBFont.Default;
        if (OperatingSystem.IsWindows()) return Windows(caption, font, label.WordWrap, Math.Round(label.Width), border);
        var face = new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch);
        var glyphs = face.GlyphTypeface;
        var scale = label.FontSize / glyphs.Metrics.DesignEmHeight;
        double Width(string text)
        {
            double width = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                glyphs.TryGetHorizontalGlyphAdvance(glyphs.CharacterToGlyphMap.GetGlyph(rune.Value), out var advance);
                width += Math.Round(advance * scale);
            }
            return width;
        }
        var height = Math.Ceiling((glyphs.Metrics.Descent - glyphs.Metrics.Ascent + glyphs.Metrics.LineGap) * scale);
        return Layout(caption, Width, height, 0, label.WordWrap, Math.Round(label.Width), border);
    }

    // #6136: a break-only caption pairs unlike neighbours from the left.
    private static int CountLineBreaks(string caption)
    {
        var count = 0;
        for (var i = 0; i < caption.Length; i++)
        {
            count++;
            if (i + 1 < caption.Length && caption[i] != caption[i + 1])
                i++;
        }
        return count;
    }

    private static Size Layout(string caption, Func<string, double> width, double lineHeight, int overhang,
        bool wrap, double oldWidth, int border)
    {
        var lines = caption.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var natural = caption.Length == 0 ? width(" ") : Math.Max(1, lines.Max(width));
        var content = natural + overhang + border;
        var count = lines.Length;
        if (wrap)
        {
            var widestWord = lines.SelectMany(line => line.Split(' ')).Max(width);
            content = Math.Max(oldWidth, widestWord + overhang + border);
            count = 0;
            foreach (var line in lines)
            {
                double used = 0;
                count++;
                foreach (var word in line.Split(' '))
                {
                    var extent = width(word);
                    var gap = used == 0 ? 0 : width(" ");
                    if (used > 0 && used + gap + extent > oldWidth - border)
                    {
                        count++;
                        used = extent;
                    }
                    else used += gap + extent;
                }
            }
        }
        return new Size(content, count * lineHeight + border);
    }

    private static Size Windows(string caption, VBFont font, bool wrap, double oldWidth, int border)
    {
        var dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) throw new Win32Exception();
        IntPtr handle = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            handle = CreateFontW(-(int)Math.Round(font.ToFontSize()), 0, 0, 0, font.Weight,
                font.Italic ? 1u : 0u, font.Underline ? 1u : 0u, font.Strikethrough ? 1u : 0u,
                (uint)font.Charset, 0, 0, 0, 0, font.FontFamilyName);
            if (handle == IntPtr.Zero) throw new Win32Exception();
            previous = SelectObject(dc, handle);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1)) throw new Win32Exception();
            if (!GetTextMetricsW(dc, out var metrics)) throw new Win32Exception();
            int? tab = null;
            double Width(string text)
            {
                if (text.Length == 0) return 0;
                // VB6 measures a tab as one more character of the font, the width of the glyph it maps to (oracle page
                // autosize-on-a-label-and-a-picturebox.md). Neither the extent nor GetCharWidth32W can be trusted for it:
                // in a 32-bit process each gives a tab another width in some processes than in others, the extent none
                // at all (#6886). The width of the glyph GetGlyphIndicesW maps it to is the same in every process, and
                // without kerning the rest of the text measures the same alone.
                var tabs = text.Count(c => c == '\t');
                var rest = tabs == 0 ? text : text.Replace("\t", "", StringComparison.Ordinal);
                var width = 0;
                if (rest.Length > 0)
                {
                    if (!GetTextExtentPoint32W(dc, rest, rest.Length, out var extent)) throw new Win32Exception();
                    width = extent.Width;
                }
                if (tabs > 0)
                {
                    if (tab is null)
                    {
                        if (GetGlyphIndicesW(dc, "\t", 1, out var glyph, 0) == GdiError
                            || !GetTextExtentPointI(dc, in glyph, 1, out var glyphExtent))
                            throw new Win32Exception();
                        tab = glyphExtent.Width;
                    }
                    width += tabs * tab.Value;
                }
                // The extent leaves out tmOverhang. Synthetic bold widens each character instead, so MS Sans
                // Serif 8.25 bold measures Hello at 29 px with an overhang of 1, and italic at 24 px with 6.
                // VB6 sized both to 30 px, so Layout adds the overhang once, to the widest line or word.
                return width;
            }
            return Layout(caption, Width, metrics.Height, metrics.Overhang, wrap, oldWidth, border);
        }
        finally
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(dc, previous);
            if (handle != IntPtr.Zero) DeleteObject(handle);
            DeleteDC(dc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Extent { public int Width; public int Height; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Metrics
    {
        public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AverageWidth, MaximumWidth, Weight, Overhang, AspectX, AspectY;
        public ushort First, Last, Default, Break;
        public byte Italic, Underlined, StruckOut, PitchAndFamily, Charset;
    }
    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial IntPtr CreateCompatibleDC(IntPtr dc);
    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeOut, uint charset, uint outputPrecision, uint clipPrecision,
        uint quality, uint pitchAndFamily, string face);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial IntPtr SelectObject(IntPtr dc, IntPtr value);
    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextExtentPoint32W(IntPtr dc, string text, int count, out Extent extent);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextMetricsW(IntPtr dc, out Metrics metrics);
    private const uint GdiError = 0xFFFFFFFF;
    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial uint GetGlyphIndicesW(IntPtr dc, string text, int count, out ushort glyph, uint flags);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextExtentPointI(IntPtr dc, in ushort glyph, int count, out Extent extent);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr value);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(IntPtr dc);
}
