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
/// <b>Variation selectors aren't among them</b> (U+FE00 to U+FE0F, U+E0100 to U+E01EF). They can carry hidden data too, but emoji
/// and some Japanese names need them. The joiners U+200C and U+200D are: a place that allows them says so itself.
/// </para>
/// </remarks>
internal static class HiddenText
{
    /// <summary>
    /// Whether <paramref name="rune"/> shows nothing: a format character, such as a bidirectional override, or one of the
    /// plane-14 characters Unicode sets aside for more of them.
    /// </summary>
    public static bool IsHidden(Rune rune) =>
        Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format
        || rune.Value is >= 0xE0000 and <= 0xE0FFF and not (>= 0xE0100 and <= 0xE01EF);

    /// <summary>At most the first <paramref name="most"/> chars of <paramref name="text"/>, never splitting a surrogate pair.</summary>
    public static string Cut(string text, int most) =>
        text.Length <= most ? text
        : most > 0 && char.IsSurrogatePair(text, most - 1) ? text[..(most - 1)]
        : text[..most];
}
