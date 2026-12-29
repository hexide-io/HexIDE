using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// Draws letters a little closer where the font that's drawn has them wider than VB6's, so that a line that fits in VB6 isn't cut off.
/// </summary>
internal static class LetterFit
{
    // How much of its width a line can lose. With more its letters run into each other, and the end is cut off instead.
    internal const double Most = 0.22;

    /// <summary>
    /// What Windows adds to each letter when it has to make a bold one from a plain one, as it does for MS Sans Serif: a pixel. The drawn font
    /// is made bold without it, and its letters would touch.
    /// </summary>
    internal static double ForMadeBold(TemplatedControl control) =>
        control.FontWeight >= FontWeight.SemiBold
        && FontManager.Current.TryGetGlyphTypeface(new Typeface(control.FontFamily, control.FontStyle, control.FontWeight), out var face)
        && (face.Weight < FontWeight.SemiBold || face.FontSimulations.HasFlag(FontSimulations.Bold)) ? 1 : 0;

    /// <summary>Fits every line of <paramref name="text"/>, which has been measured, in the room it has.</summary>
    /// <param name="room">How wide each line may be, by its number.</param>
    /// <param name="measure">Measures the text again.</param>
    internal static void Apply(TextBlock text, Func<int, double> room, Action measure)
    {
        // Again, because a font can draw fi as one letter, and then there's a gap less than was reckoned with.
        if (Step(text, room, measure))
            Step(text, room, measure);
    }

    private static bool Step(TextBlock text, Func<int, double> room, Action measure)
    {
        var usual = text.Parent is AvaloniaObject around ? TextElement.GetLetterSpacing((Control)around) : 0;
        var (now, wanted) = (text.LetterSpacing, usual);
        var lines = text.TextLayout.TextLines;
        if (!Joins(text.Text))
            for (var i = 0; i < lines.Count; i++)
                if (Letters(lines[i]) is > 0 and var letters && lines[i].Width - now * letters is var width)
                    wanted = Math.Min(wanted, Math.Max(room(i), width * (1 - Most)) / letters - width / letters);
        if (Math.Abs(wanted - now) < 0.001)
            return false;
        text.LetterSpacing = wanted;
        text.InvalidateMeasure();
        measure();
        return true;
    }

    // Without the line's end, which counts as one even in the last line, and without the spaces before it.
    internal static int Letters(TextLine line) => line.Length - Math.Max(1, line.NewLineLength) - (line.TrailingWhitespaceLength - line.NewLineLength);

    // Arabic, Syriac, Mandaic, N'Ko and Mongolian, whose letters hang together.
    private static bool Joins(string? text) => text?.Any(c => c is >= '\u0600' and <= '\u08FF' or >= '\u1800' and <= '\u18AF'
        or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFE') == true;
}
