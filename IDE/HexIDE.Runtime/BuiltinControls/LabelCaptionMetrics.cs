using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.BuiltinControls;

internal static partial class LabelCaptionMetrics
{
    /// <summary>What a Label shows, with a line feed at each break.</summary>
    /// <param name="Widths">How wide VB6 has each line, in pixels.</param>
    internal readonly record struct CaptionLayout(Size Size, VBCaption.Parsed Lines, double[] Widths);

    /// <summary>A Label's caption on the lines that VB6 has it on (#5017).</summary>
    internal static CaptionLayout Lines(VBLabel label, VBCaption.Parsed caption, bool wrap) =>
        caption.Shown.Length == 0 ? new CaptionLayout(default, caption, []) : Layout(label, caption, wrap, label.Alignment == VBTextAlignment.RightJustify);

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
        return Layout(label, new VBCaption.Parsed(caption, null), label.WordWrap).Size;
    }

    private static CaptionLayout Layout(VBLabel label, VBCaption.Parsed caption, bool wrap, bool keepSpaces = false)
    {
        var border = label.BorderStyle == VBBorder.None ? 0 : label.Appearance == VBAppearance.Flat ? 2 : 4;
        var font = AttachedProperties.GetFont(label) ?? VBFont.Default;
        var width = Math.Round(label.Width);
        if (OperatingSystem.IsWindows())
        {
            var gdi = GdiFont.Of(font);
            return Layout(caption, gdi.Width, gdi.Line.Height, gdi.Line.Overhang, wrap, width, border, keepSpaces);
        }
        var known = FontLines.Of(font)?.Height;
        // Windows makes MS Sans Serif's bold letters from the plain ones, and the last one is a pixel wider.
        if (known is { } line && CaptionWidths.Known(font) is { } widths && caption.Shown.All(c => c is '\r' or '\n' || widths(c.ToString()) is not null))
            return Layout(caption, text => widths(text)!.Value, line, font.Weight >= 700 ? 1 : 0, wrap, width, border, keepSpaces);
        var face = new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch);
        var glyphs = face.GlyphTypeface;
        var scale = label.FontSize / glyphs.Metrics.DesignEmHeight;
        double Width(string text)
        {
            double total = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                total += Math.Round(CaptionWidths.Advance(glyphs, rune) is { } advance ? advance * scale : CaptionWidths.Elsewhere(face, rune) * label.FontSize);
            }
            return total;
        }
        var height = known ?? Math.Ceiling((glyphs.Metrics.Descent - glyphs.Metrics.Ascent + glyphs.Metrics.LineGap) * scale);
        return Layout(caption, Width, height, 0, wrap, width, border, keepSpaces);
    }

    /// <summary>One line's width in the font Windows has for it.</summary>
    internal static double WidthOnWindows(string text, VBFont font) => GdiFont.Of(font).Width(text);

    /// <summary>The font of Windows', to be used at once: another one can take its place.</summary>
    internal static IntPtr HandleOnWindows(VBFont font) => GdiFont.Of(font).Handle;

    internal static int OverhangOnWindows(VBFont font) => GdiFont.Of(font).Line.Overhang;

    /// <summary>The height of a line in the font Windows has for it, and how much of that is below the letters' feet.</summary>
    internal static (int Height, int Descent)? LineOnWindows(VBFont font) => (GdiFont.Of(font).Line.Height, GdiFont.Of(font).Line.Descent);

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

    private static string NormalizeBreaks(string caption) => caption.Replace("\r\n", "\n").Replace('\r', '\n');

    private static CaptionLayout Layout(VBCaption.Parsed parsed, Func<string, double> width, double lineHeight, int overhang,
        bool wrap, double oldWidth, int border, bool keepSpaces)
    {
        var caption = NormalizeBreaks(parsed.Shown);
        var key = parsed.AccessKey is { } index ? NormalizeBreaks(parsed.Shown[..index]).Length : (int?)null;
        var lines = caption.Split('\n');
        if (!wrap)
        {
            var each = Array.ConvertAll(lines, line => width(line));
            var natural = caption.Length == 0 ? width(" ") : Math.Max(1, each.Max());
            return new CaptionLayout(new Size(natural + overhang + border, lines.Length * lineHeight + border), new VBCaption.Parsed(caption, key), each);
        }

        var shown = new StringBuilder();
        var widths = new List<double>();
        var space = width(" ");
        double widest = 0, used = 0;
        // Where in the caption the next piece is, to find the access key again after a break that isn't in a space's place.
        var at = 0;
        var added = 0;
        foreach (var line in lines)
        {
            if (at > 0)
                shown.Append('\n');
            // Not used == 0: spaces at the beginning count, and the words between them are empty.
            var isFirst = true;
            used = 0;
            foreach (var word in line.Split(' '))
            {
                foreach (var whole in UnspacedText.Pieces(word, fullWidthOnly: true))
                    widest = Math.Max(widest, width(whole));
                var gap = isFirst ? 0 : space;
                var separator = isFirst ? "" : " ";
                foreach (var piece in UnspacedText.Pieces(word))
                {
                    var extent = width(piece);
                    if (used > 0 && used + gap + extent > oldWidth - border)
                    {
                        widths.Add(used);
                        // VB6 leaves the space at the line's end where it fits, and counts it when it centres the line or puts it at the right. Avalonia
                        // counts it only for the latter (measured, #5017).
                        var isKept = keepSpaces && separator.Length > 0 && used + space <= oldWidth - border;
                        shown.Append(isKept ? " \n" : "\n");
                        if ((separator.Length == 0 || isKept) && key >= at)
                            added++;
                        used = extent;
                    }
                    else
                    {
                        shown.Append(separator);
                        used += gap + extent;
                    }
                    shown.Append(piece);
                    at += separator.Length + piece.Length;
                    (gap, separator) = (0, "");
                }
                isFirst = false;
            }
            widths.Add(used);
            at++;
        }
        var content = Math.Max(oldWidth, widest + overhang + border);
        return new CaptionLayout(new Size(content, widths.Count * lineHeight + border), new VBCaption.Parsed(shown.ToString(), key + added), [.. widths]);
    }

    // The last few fonts asked for stay, because a program that counts in a Label or two asks for the same ones each time.
    private sealed class GdiFont
    {
        private const int Most = 8;
        [ThreadStatic] private static List<GdiFont>? kept;
        private readonly VBFont font;
        private readonly IntPtr dc, handle, previous;
        // Asking for one costs as much as for a long line, and a Japanese line breaks at every letter.
        private readonly Dictionary<string, int> letters = [];
        private int? tab;

        internal Metrics Line { get; }
        internal IntPtr Handle => handle;

        internal static GdiFont Of(VBFont font)
        {
            var fonts = kept ??= [];
            var at = fonts.FindIndex(each => each.font == font);
            var found = at < 0 ? new GdiFont(font) : fonts[at];
            if (at == fonts.Count - 1 && at >= 0)
                return found;
            if (at >= 0)
                fonts.RemoveAt(at);
            else if (fonts.Count == Most)
            {
                // At once: a process has 10,000 handles, and .NET doesn't know that they're scarce.
                fonts[0].Release();
                GC.SuppressFinalize(fonts[0]);
                fonts.RemoveAt(0);
            }
            fonts.Add(found);
            return found;
        }

        private GdiFont(VBFont font)
        {
            this.font = font;
            dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) throw new Win32Exception();
            handle = CreateFontW(-(int)Math.Round(font.ToFontSize()), 0, 0, 0, font.Weight,
                font.Italic ? 1u : 0u, font.Underline ? 1u : 0u, font.Strikethrough ? 1u : 0u,
                (uint)font.Charset, 0, 0, 0, 0, font.FontFamilyName);
            if (handle == IntPtr.Zero) throw new Win32Exception();
            previous = SelectObject(dc, handle);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1)) throw new Win32Exception();
            if (!GetTextMetricsW(dc, out var metrics)) throw new Win32Exception();
            Line = metrics;
        }

        // When the thread is gone.
        ~GdiFont() => Release();

        private void Release()
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(dc, previous);
            if (handle != IntPtr.Zero) DeleteObject(handle);
            if (dc != IntPtr.Zero) DeleteDC(dc);
        }

        internal double Width(string text)
        {
            if (text.Length == 0) return 0;
            var isLetter = text.Length == 1 || text.Length == 2 && char.IsSurrogatePair(text, 0);
            if (isLetter && letters.TryGetValue(text, out var known)) return known;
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
                tab ??= GdiCaptionMetrics.TabWidth(dc);
                width += tabs * tab.Value;
            }
            // The extent leaves out tmOverhang. Synthetic bold widens each character instead, so MS Sans
            // Serif 8.25 bold measures Hello at 29 px with an overhang of 1, and italic at 24 px with 6.
            // VB6 sized both to 30 px, so Layout adds the overhang once, to the widest line or word.
            if (isLetter)
            {
                if (letters.Count == 5000) letters.Clear();
                letters[text] = width;
            }
            return width;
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
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr value);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(IntPtr dc);
}
