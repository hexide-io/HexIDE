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

    // The first characters of the sequences in Unicode 18.0.0's StandardizedVariants.txt and emoji-variation-sequences.txt: with U+FE00
    // to U+FE0F, but for the 902 ideographs, and with the Mongolian selectors.
    private const string HaveForms =
        "0023 002A 0030-0039 00A9 00AE 1000 1002 1004 1010-1011 1015 1019-101A 101C-101D 1022 1031 1075 1078 107A 1080 "
        + "2018-2019 201C-201D 203C 2049 210B 2110 2112 211B 2122 212C 2130-2131 2133 2139 2194-2199 21A9-21AA 2205 2229-222A "
        + "223D 2242-2243 2248 2268-2269 2272-2273 228A-228B 2293-2295 2297 229C 22CD 22DA-22DD 231A-231B 2328 23CF 23E9-23F3 "
        + "23F8-23FA 24C2 25AA-25AB 25B6 25C0 25FB-25FE 2600-2604 260E 2611 2614-2615 2618 261D 2620 2622-2623 2626 262A "
        + "262E-262F 2638-263A 2640 2642 2648-2653 265F-2660 2663 2665-2666 2668 267B 267E-267F 2692-2697 2699 269B-269C "
        + "26A0-26A1 26A7 26AA-26AB 26B0-26B1 26BD-26BE 26C4-26C5 26C8 26CE-26CF 26D1 26D3-26D4 26E9-26EA 26F0-26F5 26F7-26FA "
        + "26FD 2702 2705 2708-270D 270F 2712 2714 2716 271D 2721 2728 2733-2734 2744 2747 274C 274E 2753-2755 2757 2763-2764 "
        + "2795-2797 27A1 27B0 27BF 2934-2935 29B7 2A3C-2A3D 2A6C 2A9D-2A9E 2AAC-2AAD 2ACB-2ACC 2B05-2B07 2B1B-2B1C 2B50 2B55 "
        + "3001-3002 3030 303D 31C0 31C6 31C9 31CF-31D2 31D4-31D5 31D7 31DB-31DD 31E5 3297 3299 A856 A85C A85E-A860 A868 "
        + "AA60-AA66 AA6B-AA6C AA6F AA7A FF01 FF0C FF0E FF10 FF1A-FF1B FF1F 10AC5-10AC6 10AD6-10AD7 10AE1 13012 13091 13093 130B8 "
        + "130BA 1310F 13117 1311C 13121 13127 1312F 13132 13139 13183-13184 13187 1319C-1319D 1319F-131A0 131B1 131B8-131BA "
        + "131CB 131DB 131E0 131EE 131F8-131FA 13205 13216 13257 1327B 1327F 13285 1328B-1328C 13296 132A4 132AA 132CB 132DC "
        + "132E7 132E9 132F8 132FD 13302-13303 13307-13308 13310-13314 1331B-1331C 13321-13322 1332B 13331 13338 1333C 1334A "
        + "13361 13370-13371 13373 13377-13378 1337D 13385 13399-1339A 133AF-133B0 133BF 133D3 133DB 133DD 133E4-133E5 "
        + "133E7-133E8 133EE 133F2 133F5-133F6 1340D 13416 13419-1341A 13423 1342C 1342E 13443-13446 13BE8-13BEA 13F1F 13F72 "
        + "14274 1D49C 1D49E-1D49F 1D4A2 1D4A5-1D4A6 1D4A9-1D4AC 1D4AE-1D4B5 1D4CF 1DB10 1F004 1F170-1F171 1F17E-1F17F 1F202 "
        + "1F21A 1F22F 1F237 1F30D-1F30F 1F315 1F31C 1F321 1F324-1F32C 1F336 1F378 1F37D 1F393 1F396-1F397 1F399-1F39B "
        + "1F39E-1F39F 1F3A7 1F3AC-1F3AE 1F3C2 1F3C4 1F3C6 1F3CA-1F3CE 1F3D4-1F3E0 1F3ED 1F3F3 1F3F5 1F3F7 1F408 1F415 1F41F "
        + "1F426 1F43F 1F441-1F442 1F446-1F449 1F44D-1F44E 1F453 1F46A 1F47D 1F4A3 1F4B0 1F4B3 1F4BB 1F4BF 1F4CB 1F4DA 1F4DF "
        + "1F4E4-1F4E6 1F4EA-1F4ED 1F4F7 1F4F9-1F4FB 1F4FD 1F508 1F50D 1F512-1F513 1F549-1F54A 1F550-1F567 1F56F-1F570 "
        + "1F573-1F579 1F587 1F58A-1F58D 1F590 1F5A5 1F5A8 1F5B1-1F5B2 1F5BC 1F5C2-1F5C4 1F5D1-1F5D3 1F5DC-1F5DE 1F5E1 1F5E3 "
        + "1F5E8 1F5EF 1F5F3 1F5FA 1F610 1F687 1F68D 1F691 1F694 1F698 1F6AD 1F6B2 1F6B9-1F6BA 1F6BC 1F6CB 1F6CD-1F6CF "
        + "1F6E0-1F6E5 1F6E9 1F6F0 1F6F3";
    private const string MongolianWithForms =
        "1820-1826 1828 182A 182C-182D 182F-1833 1835-1836 1838 1844-1849 184C-184E 185C-185E 1860 1863-1865 1868-1869 186F "
        + "1873-1876 1880-1881 1887-1888 188A 1892 189A 18A0-18A1 18A4 18A7-18A8";

    // Where every ideograph those files and the ideographic registry of 2026-08-03 list is.
    private const string Ideographs = "3400-4DBF 4E00-9FFF F900-FAFF 20000-2FFFD 30000-3FFFD";

    private static readonly IReadOnlySet<int> Ignorable = Values(UnicodesList).ToHashSet();

    private static IEnumerable<int> Values(string list) => list.Split(' ').SelectMany(range =>
    {
        var ends = range.Split('-').Select(end => int.Parse(end, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        return Enumerable.Range(ends[0], ends[^1] - ends[0] + 1);
    });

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
    [InlineData(HaveForms, 0xFE00, 0xFE0F)]
    [InlineData(MongolianWithForms, 0x180B, 0x180F)]
    [InlineData(Ideographs, 0xFE00, 0xE0100)]
    public void Each_character_Unicode_gives_forms_keeps_its_selector(string list, int first, int last)
    {
        var refused = Values(list).Where(value => new[] { first, last }.Any(selector => !Allowed($"{new Rune(value)}{new Rune(selector)}")));
        refused.Select(value => $"U+{value:X4}").Should().BeEmpty();
    }

    // Letters are what names are made of. The blocks that hold some letters with forms are let through whole.
    [Theory]
    [InlineData(HaveForms + " " + Ideographs + " 1000-109F 2100-214F A840-A877 AA60-AA7F 10AC0-10AFF 13000-143FF 1D400-1D7FF", 0xFE00)]
    [InlineData("1820-18AA", 0x180B)]
    [InlineData(Ideographs, 0xE0100)]
    public void No_other_letter_or_digit_hides_a_selector(string list, int selector)
    {
        var known = Values(list).ToHashSet();
        var wrong = new List<string>();
        for (var value = 0; value <= 0x10FFFF; value++)
            if (Rune.TryCreate(value, out var rune) && Rune.IsLetterOrDigit(rune) && !known.Contains(value) && Allowed($"{rune}{new Rune(selector)}"))
                wrong.Add($"U+{value:X4}");
        wrong.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\u2764\uFE0F Tools", "an emoji's form")]
    [InlineData("1\uFE0F\u20E3 Tools", "a keycap")]
    [InlineData("\u2139\uFE0F Tools", "a sign that Unicode counts as a small letter")]
    [InlineData("\U0001D49C\uFE00", "a script capital's form")]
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
    [InlineData("A\uFE00cme", "a selector after a Latin letter, which looks like the name without it")]
    [InlineData("A\U000E0100cme", "one of plane 14's")]
    [InlineData("A\u180Bcme", "a Mongolian one")]
    [InlineData("\u0410\uFE00", "after a Cyrillic letter")]
    [InlineData("\u05D0\uFE00", "after a Hebrew one")]
    [InlineData("\uD55C\uFE00", "after a Hangul syllable")]
    [InlineData("\u30A2\uFE00", "after a kana")]
    [InlineData("\uFF21\uFE00", "after a full-width letter")]
    [InlineData("\u8FBB\u180B", "a Mongolian one after an ideograph")]
    [InlineData("\u2764\U000E0100", "one of plane 14's after an emoji")]
    [InlineData("\uFE0FAcme", "a selector with nothing before it")]
    [InlineData("Acme \uFE0F", "one after a space")]
    [InlineData("\u2764\uFE0F\uFE0F", "a second one in a row")]
    [InlineData("\u8FBB\U000E0100\U000E0101", "a second one on plane 14")]
    [InlineData("Ac\u034Fme", "a grapheme joiner")]
    public void A_character_that_does_nothing_where_it_is_is_refused(string name, string because) =>
        Allowed(name).Should().BeFalse(because);
}
