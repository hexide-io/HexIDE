using System.Globalization;
using System.Text;

namespace HexIDE.Shared;

/// <summary>
/// Which characters show nothing (#7800), for every place that strips, refuses or escapes them in text someone else wrote.
/// Compiled into each project that needs it and internal there, so it's nobody's API.
/// </summary>
/// <remarks>
/// <para>
/// <b>Always a whole character, never a <see cref="char"/>.</b> A character outside the basic plane is two chars, and each half
/// has the category Surrogate, so a check on a char never sees the tag characters (U+E0020 to U+E007F). A person sees nothing
/// where they are, and a language model reads them as text.
/// </para>
/// <para>
/// <b>Which ones is Unicode's answer</b> (#7835): the format characters, and the rest of the characters it says a program may show as
/// nothing, its <c>Default_Ignorable_Code_Point</c> property. The joiners U+200C and U+200D are among them: a place that allows
/// them says so itself.
/// </para>
/// <para>
/// <b>Two kinds are hidden only where they do nothing,</b> so a text is read whole, by <see cref="Read"/>, and not a character at a time:
/// </para>
/// <list type="bullet">
/// <item>
/// <b>A variation selector</b> picks the form of the character before it, as emoji, some Japanese names and Mongolian need. One with
/// no character to vary, a second one in a row included, is hidden: a run of them can carry any data at all.
/// </item>
/// <item>
/// <b>A Hangul filler</b> stands for the part that a syllable spelled out in letters doesn't have, as older Korean needs. One that
/// isn't beside such a letter is hidden. Beside a whole syllable, as modern Korean is written, it only makes one name look like another.
/// </item>
/// </list>
/// </remarks>
internal static class HiddenText
{
    /// <summary>Each character of <paramref name="text"/>, and whether it shows nothing where it is.</summary>
    public static IEnumerable<(Rune Rune, bool Hidden)> Read(string text)
    {
        var index = 0;
        var canVary = false;
        foreach (var rune in text.EnumerateRunes())
        {
            var hidden = IsVariationSelector(rune) ? !canVary
                : FillerKind(rune.Value) != Letters.None ? !FillsASyllable(text, index)
                : IsAlwaysHidden(rune);
            yield return (rune, hidden);
            canVary = !hidden && !IsVariationSelector(rune) && !Rune.IsControl(rune) && !Rune.IsWhiteSpace(rune);
            index += rune.Utf16SequenceLength;
        }
    }

    // The format characters, such as a bidirectional override, and those of Default_Ignorable_Code_Point that are in no kind below.
    // The ranges on planes 0 and 14 hold characters not assigned yet, which Unicode sets aside for more of them.
    private static bool IsAlwaysHidden(Rune rune) =>
        Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format
        || rune.Value is 0x034F or 0x17B4 or 0x17B5 or 0x2065 or (>= 0xFFF0 and <= 0xFFF8) or (>= 0xE0000 and <= 0xE0FFF);

    private static bool IsVariationSelector(Rune rune) =>
        rune.Value is (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0100 and <= 0xE01EF) or (>= 0x180B and <= 0x180D) or 0x180F;

    // The three sets of Hangul letters that spell a syllable out, each with fillers of its own.
    private enum Letters { None, Conjoining, Compatibility, Halfwidth }

    private static Letters FillerKind(int value) => value switch
    {
        0x115F or 0x1160 => Letters.Conjoining,
        0x3164 => Letters.Compatibility,
        0xFFA0 => Letters.Halfwidth,
        _ => Letters.None,
    };

    // Never asked about a filler, which is inside its set's range.
    private static Letters LetterKind(char letter) => letter switch
    {
        (>= '\u1100' and <= '\u11FF') or (>= '\uA960' and <= '\uA97C') or (>= '\uD7B0' and <= '\uD7FB') => Letters.Conjoining,
        >= '\u3131' and <= '\u318E' => Letters.Compatibility,
        >= '\uFFA1' and <= '\uFFDC' => Letters.Halfwidth,
        _ => Letters.None,
    };

    // Whether a letter of the filler's own set is beside it, or past one more filler: a syllable can lack two of its three parts.
    private static bool FillsASyllable(string text, int index)
    {
        var kind = FillerKind(text[index]);
        foreach (var step in (ReadOnlySpan<int>)[-1, 1])
        {
            var at = index + step;
            if (at >= 0 && at < text.Length && FillerKind(text[at]) == kind) at += step;
            if (at >= 0 && at < text.Length && FillerKind(text[at]) == Letters.None && LetterKind(text[at]) == kind) return true;
        }
        return false;
    }

    /// <summary>At most the first <paramref name="most"/> chars of <paramref name="text"/>, never splitting a surrogate pair.</summary>
    public static string Cut(string text, int most) =>
        text.Length <= most ? text
        : most > 0 && char.IsSurrogatePair(text, most - 1) ? text[..(most - 1)]
        : text[..most];
}
