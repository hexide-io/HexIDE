using System;
using System.Collections.Concurrent;
using System.Text;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// How wide VB6 has a piece of text, in pixels at 96 DPI. A caption breaks by these widths and not by those of the font that's drawn, which
/// is often a substitute with wider letters: a caption that just fits in VB6 would be on two lines (#8893).
/// </summary>
internal static class CaptionWidths
{
    // The characters after ~ that Windows' code page 1252 has between 0x80 and 0x9F. The rest are Latin-1's own.
    private const string Special = "\u20AC\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\u017D\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\u017E\u0178";

    // MS Sans Serif, VB6's default font, as GDI has it: one digit a character, '0' and up, for the space to ~, then Special, then 0xA0 to
    // 0xFF. The words of 41, 66, 31 and 25 pixels measured in VB6 SP6 come out the same. In bold each character is one wider.
    private static readonly (double Size, string Widths)[] SansSerif =
    [
        (8.25, "33576862334633356666666666336666;7778768835769887887787;77735366366666366226286666353668555424763333333333333333333333333333666626394663864633366333468886777777:7777733338888888688888776666666:6666624446666666666666565"),
        (9.75, "33577<93445734347777777777337777>999:98::3787;::9::99:9=898444774887883873373;7888473779676535974444444444443344444444444433777737485774874744477344579997999999=9999933339::::::7:::::998888888=7888833338788888787777787"),
        (12, "44699>;3556945449999999999449999@;;;<;:=<58:9=;<:<<;9<;?;;:444795998995993383=999958597;7785559955555555555544555555555555449999595;6995;9595558845569<<<9;;;;;;@;;;;;5555<;<<<<<9<<<<<;::999999?8999933339999999999999797"),
        (13.5, "557::?=4667;5655::::::::::55;;;:C=<===<>>49<:@>?<?=<<==B><<5559:6:;:;;4;;4494@;;;;694;9>:99646;:6666666666665566666666666655::::4:6>7:;6>:6;5569:5657:???:======C=====4446=>?????;?====<=;::::::A:;;;;4444;;;;;;;;;;;;;9;9"),
        (18, "668==F@488:>6867==========66>>><H?@AA@?BA6<@=DBC@CA@@A?FA@>777;=8=><>>6>=66<6D=>>>8<6=;B;;;969>=8888888888886688888888888866====6=8D8=>8D=8>778=<6878=BBB<??????HA@@@@6666ABCCCCC>CAAAA@@?======E<>>>>6666>=>>>>>>>====;>;"),
        (24, "99;BBLF7;;<C9:99B@BBBBBBBB99CCCANFEGGEDIG8@EBJHIEIFEDGFOEFD999?B;BB@BA9BB77@7KBBBB;@9B?G??@;7;CB;;;;;;;;;;;;99;;;;;;;;;;;;99BBBB7B;H<BC:H@;C99;BA9;9<BGGGAFFFFFFPGEEEE8888GHIIIIICIGGGGFECBBBBBBM@AAAA7777BBBBBBBCBBBBB?B?"),
    ];

    /// <param name="forBreaks">Whether a line is to be broken by them. Where only the drawn font is known, that needs a little to spare.</param>
    internal static Func<string, double> Of(TemplatedControl owner, bool forBreaks = true)
    {
        var font = AttachedProperties.GetFont(owner) ?? VBFont.Default;
        var known = Known(font);
        return text => known?.Invoke(text) ?? (OperatingSystem.IsWindows()
            ? LabelCaptionMetrics.WidthOnWindows(text, font) : Drawn(owner, text) * (forBreaks ? 0.96 : 1));
    }

    /// <summary>The widths of a font that's listed here, which has none for a text with other letters. Null for any other font.</summary>
    internal static Func<string, double?>? Known(VBFont font)
    {
        var table = font.Italic || !font.FontFamilyName.EndsWith("Sans Serif", StringComparison.OrdinalIgnoreCase) ? null
            // Microsoft Sans Serif has the same widths, but not at 13.5 points.
            : Array.Find(SansSerif, row => Math.Abs(row.Size - font.Size) < 0.01
                && (row.Size != 13.5 || font.FontFamilyName.StartsWith("MS ", StringComparison.OrdinalIgnoreCase))).Widths;
        return table is null ? null : text => FromTable(table, text, font.Weight >= 700 ? 1 : 0);
    }

    private static double? FromTable(string table, string text, int bold)
    {
        var width = 0;
        foreach (var c in text)
        {
            var at = c is >= ' ' and <= '~' ? c - ' ' : c is >= (char)0xA0 and <= (char)0xFF ? 95 + Special.Length + c - 0xA0
                : Special.IndexOf(c) is >= 0 and var special ? 95 + special : -1;
            if (at < 0)
                return null;
            width += table[at] - '0' + bold;
        }
        return width;
    }

    // Only the drawn font is known here. To break lines it gets a twenty-fifth less, so that what just fits in VB6 stays on one line.
    private static double Drawn(TemplatedControl owner, string text)
    {
        var wanted = new Typeface(owner.FontFamily, owner.FontStyle, owner.FontWeight);
        if (!FontManager.Current.TryGetGlyphTypeface(wanted, out var face))
            return 0;
        double width = 0;
        foreach (var rune in text.EnumerateRunes())
            width += Advance(face, rune) is { } advance ? (double)advance / face.Metrics.DesignEmHeight : Elsewhere(wanted, rune);
        return width * owner.FontSize;
    }

    /// <summary>A letter's width in the font's own units, or null if the font hasn't got it.</summary>
    internal static int? Advance(GlyphTypeface face, Rune letter) =>
        face.CharacterToGlyphMap.TryGetGlyph(letter.Value, out var glyph) && glyph != 0 && face.TryGetHorizontalGlyphAdvance(glyph, out var advance) ? advance : null;

    private static readonly ConcurrentDictionary<(Typeface, int), double> elsewhere = [];

    /// <summary>The width of a letter that <paramref name="face"/> hasn't got, in the other font it's drawn in, as a part of the size.</summary>
    internal static double Elsewhere(Typeface face, Rune letter) => elsewhere.GetOrAdd((face, letter.Value), static wanted =>
    {
        const double large = 100;
        using var layout = new TextLayout(new Rune(wanted.Item2).ToString(), wanted.Item1, large, null);
        return layout.WidthIncludingTrailingWhitespace / large;
    });
}
