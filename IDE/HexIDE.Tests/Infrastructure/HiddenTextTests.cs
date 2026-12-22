using System.Globalization;
using System.Text;
using HexIDE.AddinPacker;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// Which characters show nothing (#7835), asked through a publisher's display name, which may hold none of them. The rule is compiled
/// into four projects from one file, so asking it once asks it for all.
/// </summary>
public sealed class HiddenTextTests
{
    // Default_Ignorable_Code_Point, from Unicode 18.0.0's DerivedCoreProperties.txt.
    private const string UnicodesList =
        "00AD 034F 061C 115F-1160 17B4-17B5 180B-180D 180E 180F 200B-200F 202A-202E 2060-2064 2065 2066-206F 3164 FE00-FE0F FEFF FFA0 "
        + "FFF0-FFF8 1BCA0-1BCA3 1D173-1D17A E0000 E0001 E0002-E001F E0020-E007F E0080-E00FF E0100-E01EF E01F0-E0FFF";

    private static readonly IReadOnlySet<int> Ignorable = UnicodesList.Split(' ').SelectMany(range =>
    {
        var ends = range.Split('-').Select(end => int.Parse(end, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        return Enumerable.Range(ends[0], ends[^1] - ends[0] + 1);
    }).ToHashSet();

    private static bool Allowed(string name) => PackageSigner.IsValidDisplayName(name);

    [Fact]
    public void The_list_is_whole() => Ignorable.Should().HaveCount(4174, "Unicode's file gives the total");

    [Fact]
    public void Each_character_on_Unicodes_list_is_hidden_alone_and_nothing_else_is_but_a_format_character()
    {
        var wrong = new List<string>();
        for (var value = 0; value <= 0x10FFFF; value++)
        {
            if (!Rune.TryCreate(value, out var rune) || Rune.IsControl(rune) || Rune.IsWhiteSpace(rune)) continue;
            var hidden = Ignorable.Contains(value) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format;
            if (Allowed(rune.ToString()) == hidden) wrong.Add($"U+{value:X4}");
        }
        wrong.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\u2764\uFE0F Tools", "an emoji's form")]
    [InlineData("1\uFE0F\u20E3 Tools", "a keycap")]
    [InlineData("\u8FBB\U000E0100", "a Japanese name's form")]
    [InlineData("\u182D\u180B", "a Mongolian letter's form")]
    [InlineData("\u1112\u1160", "a first letter with no vowel")]
    [InlineData("\u115F\u1161", "a vowel with no first letter")]
    [InlineData("\u115F\u1160\u11AB", "a last letter alone")]
    [InlineData("\u3164\u3131\u314F\u3164", "the older standard's spelling, a filler first")]
    [InlineData("\u3164\u3131\u3164\u3164", "the same with one letter")]
    [InlineData("\uFFA0\uFFA1", "halfwidth letters")]
    public void A_character_that_does_something_where_it_is_is_allowed(string name, string because) =>
        Allowed(name).Should().BeTrue(because);

    [Theory]
    [InlineData("Acme\u3164", "a filler after Latin")]
    [InlineData("\uD55C\uAE00\u3164", "a filler after whole syllables, which looks like the name without it")]
    [InlineData("\uD55C\u115F\uAE00", "one between them")]
    [InlineData("\u3131\uFFA0", "a filler beside another set's letter")]
    [InlineData("\u3131\u3164\u3164\u3164", "a third filler in a row")]
    [InlineData("\u3164\u3164", "nothing but fillers")]
    [InlineData("\uFE0FAcme", "a selector with nothing before it")]
    [InlineData("Acme \uFE0F", "one after a space")]
    [InlineData("\u2764\uFE0F\uFE0F", "a second one in a row")]
    [InlineData("\u8FBB\U000E0100\U000E0101", "a second one on plane 14")]
    [InlineData("Ac\u034Fme", "a grapheme joiner")]
    public void A_character_that_does_nothing_where_it_is_is_refused(string name, string because) =>
        Allowed(name).Should().BeFalse(because);
}
