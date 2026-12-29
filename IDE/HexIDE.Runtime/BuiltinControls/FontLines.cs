using System;
using System.Collections.Concurrent;
using Avalonia.Controls.Primitives;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>What Windows, and so VB6, makes of a font, in pixels at 96 DPI. The font that's drawn can't say it, often being a substitute.</summary>
internal static class FontLines
{
    private static readonly double[] Sizes = [6.75, 8.25, 9, 9.75, 11.25, 12, 13.5, 14.25, 15.75, 18, 20.25, 24];

    // How high a line is and how much of it is below the letters' feet, at each of Sizes, and then in bold. Read from Windows 11, and the same
    // as every line measured in VB6 SP6.
    private static readonly (string Font, string Lines, string Bold)[] Known =
    [
        ("MS Sans Serif", "13/2 13/2 13/2 16/3 16/3 20/4 24/5 24/5 25/5 29/6 32/6 37/8",
            "13/2 13/2 13/2 16/3 16/3 20/4 24/5 24/5 25/5 29/6 32/6 37/8"),
        ("Microsoft Sans Serif", "12/2 13/2 15/2 16/3 18/3 20/4 22/4 24/5 25/5 29/6 31/5 37/8",
            "12/2 13/2 15/2 16/3 18/3 20/4 22/4 24/5 25/5 29/6 31/5 37/8"),
        ("Arial", "12/3 14/3 15/3 16/3 17/3 18/3 21/4 22/4 24/5 27/6 32/6 36/7",
            "11/2 14/3 15/3 16/3 18/4 19/4 21/4 22/4 24/5 29/6 32/7 37/7"),
        ("Tahoma", "11/2 13/2 14/2 16/3 18/3 19/3 22/4 23/4 25/4 29/5 33/6 39/7",
            "11/2 13/2 14/2 16/3 18/3 19/3 22/4 23/4 25/4 29/5 33/6 39/7"),
        ("Verdana", "12/2 13/2 14/2 16/3 18/3 18/3 22/4 23/4 25/4 29/5 32/5 38/6",
            "12/2 13/2 14/2 16/3 18/3 18/3 22/4 23/4 25/4 29/5 32/5 38/6"),
        ("Times New Roman", "12/2 14/3 15/3 15/3 17/4 19/4 20/4 21/5 23/5 27/6 31/7 36/8",
            "12/2 13/2 15/3 15/3 17/3 19/4 20/4 22/5 24/5 26/5 31/6 36/7"),
        ("Courier New", "12/3 14/3 15/3 16/4 17/4 18/4 20/5 21/5 23/6 27/7 30/7 36/9",
            "12/3 14/3 16/4 16/4 17/5 18/5 21/5 22/6 23/6 27/7 31/8 36/10"),
        ("Segoe UI", "12/2 13/2 15/3 17/3 20/4 21/4 25/5 25/5 30/6 32/6 37/7 45/9",
            "12/2 13/2 15/3 17/3 20/4 21/4 25/5 25/5 30/6 32/6 37/7 45/9"),
        ("Calibri", "11/2 13/3 14/3 15/3 18/4 19/4 22/5 23/5 26/6 29/6 33/7 39/9",
            "11/2 13/3 14/3 15/3 18/4 19/4 22/5 23/5 26/6 29/6 33/7 39/9"),
        ("Trebuchet MS", "15/4 16/4 18/5 18/4 20/4 22/5 23/5 24/5 27/6 29/6 35/7 40/8",
            "15/4 16/4 18/5 18/4 20/4 22/5 23/5 24/5 27/6 29/6 35/7 40/8"),
        ("Georgia", "12/3 14/3 15/3 16/3 18/3 18/3 21/4 23/4 25/5 29/6 31/6 38/7",
            "12/3 14/3 15/3 16/3 18/3 18/3 21/4 23/4 25/5 29/6 31/6 38/7"),
        ("Comic Sans MS", "13/3 15/3 17/4 18/4 20/4 23/5 24/5 26/6 29/6 33/7 38/8 45/9",
            "13/3 16/3 16/3 19/4 21/4 23/5 25/6 27/6 30/7 35/8 38/8 45/9"),
    ];

    private static readonly ConcurrentDictionary<(string, double, bool, bool), (int, int)?> found = [];

    /// <summary>A line's height, and how much of it is below the letters' feet. Null where only Windows would know, and this isn't Windows.</summary>
    internal static (int Height, int Descent)? Of(VBFont? wanted) => wanted is not { } font ? null
        : found.GetOrAdd((font.FontFamilyName, font.Size, font.Weight >= 700, font.Italic), static (_, font) =>
            Listed(font) ?? (OperatingSystem.IsWindows() ? LabelCaptionMetrics.LineOnWindows(font) : null), font);

    /// <summary>What Windows adds once to a line in a font whose bold letters it makes from the plain ones: a pixel.</summary>
    internal static int Overhang(TemplatedControl owner) => AttachedProperties.GetFont(owner) is not { } font ? 0
        : OperatingSystem.IsWindows() ? LabelCaptionMetrics.OverhangOnWindows(font) : font.Weight >= 700 && CaptionWidths.Known(font) is not null ? 1 : 0;

    private static (int, int)? Listed(VBFont font)
    {
        var size = Array.FindIndex(Sizes, each => Math.Abs(each - font.Size) < 0.01);
        var row = Array.Find(Known, each => string.Equals(each.Font, font.FontFamilyName, StringComparison.OrdinalIgnoreCase));
        if (size < 0 || row.Font is null)
            return null;
        var line = (font.Weight >= 700 ? row.Bold : row.Lines).Split(' ')[size].Split('/');
        return (int.Parse(line[0]), int.Parse(line[1]));
    }

    // The smallest side bearings a font's file gives its letters, as a part of its size, where they are less than half a letter.
    private static readonly (string Font, bool Bold, double Left, double Right)[] SmallBearings =
    [
        ("Courier New", false, 0.1216, 0.0811), ("Courier New", true, 0.1919, 0.1016), ("Georgia", false, 0.1733, 0.1724), ("Georgia", true, 0.1904, 0.1904),
        ("Trebuchet MS", false, 1, 0.2188), ("Trebuchet MS", true, 1, 0.2241), ("Lucida Console", false, 0, 0.0278), ("Lucida Console", true, 0, 0.0278),
        // These get none, and neither does a font made of pixels.
        ("Tahoma", true, 0, 0), ("Microsoft Sans Serif", false, 0, 0), ("Microsoft Sans Serif", true, 0, 0),
    ];
    private static readonly string[] Bitmaps = ["MS Sans Serif", "MS Serif", "Small Fonts", "Courier", "System", "Fixedsys", "Terminal"];
    private const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";

    /// <summary>
    /// The margins Windows gives the edit part of a combo box, <paramref name="width"/> pixels wide. Elsewhere it's half a mean letter, or the
    /// font's smallest side bearing, and none in a box too narrow for them and two letters, which is right in the fonts that are listed. In a
    /// Japanese, Chinese or Korean character set it's 0 to 3 pixels in every font and width that VB6 was asked for, and mostly 1.
    /// </summary>
    internal static (int Left, int Right) EditMargins(TemplatedControl owner, double width)
    {
        if (AttachedProperties.GetFont(owner) is not { } font)
            return default;
        if (WindowsEditBox.Margins(font, (int)Math.Round(width)) is { } asked)
            return asked;
        if (font.Charset is 128 or 129 or 134 or 136)
            return (1, 1);
        if (Array.Exists(Bitmaps, name => string.Equals(name, font.FontFamilyName, StringComparison.OrdinalIgnoreCase)))
            return default;
        var letter = ((int)CaptionWidths.Of(owner, forBreaks: false)(Letters) / (Letters.Length / 2) + 1) / 2;
        var small = Array.Find(SmallBearings, each => each.Bold == font.Weight >= 700 && string.Equals(each.Font, font.FontFamilyName, StringComparison.OrdinalIgnoreCase));
        var size = Math.Round(font.ToFontSize());
        var left = Math.Min(letter / 2, small.Font is null ? letter : (int)Math.Round(small.Left * size));
        var right = Math.Min(letter / 2, small.Font is null ? letter : (int)Math.Round(small.Right * size));
        return width <= left + right + 2 * letter ? default : (left, right);
    }
}
