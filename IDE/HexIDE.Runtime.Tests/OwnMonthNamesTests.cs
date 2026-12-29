using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A program reads back the dates it has written with the months' names of its region, in every script. VB6 was asked in these 38 regions (docs/vb6-fidelity-oracle/a-string-read-as-a-date.md).
/// It does so in the first line's. In the others it refuses some of its own names, those with a blank, a hyphen or signs for the vowels, and HexIDE reads them all the same.
/// </summary>
public class OwnMonthNamesTests : BaseVBTestFixture
{
    private const string Asked = """
        am-ET ar-EG he-IL hy-AM ka-GE kk-KZ th-TH ti-ET ur-PK
        ar-IQ ar-JO ar-SY fa-IR ug-CN vi-VN
        as-IN bn-BD bn-IN bo-CN dv-MV dz-BT gu-IN hi-IN km-KH kn-IN kok-IN lo-LA ml-IN mn-MN mr-IN my-MM ne-NP or-IN pa-IN sa-IN si-LK ta-IN te-IN
        """;

    public static TheoryData<string> Regions => new(Asked.Split((char[])[' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    [Theory]
    [MemberData(nameof(Regions))]
    public async Task Each_region_reads_the_names_of_months_that_it_writes(string region)
    {
        Regions.Should().HaveCount(38);
        using var _ = VbLocale.Use(CultureInfo.GetCultureInfo(region));
        await Run("""
            Dim m As Long, f, d As Date, s As String, wrong As String
            For Each f In Array("dd mmmm yyyy", "dd-mmm-yyyy", "mmmm d, yyyy", "mmm yyyy", "d mmmm yyyy hh:nn")
            For m = 1 To 12
            d = DateSerial(2026, m, IIf(f = "mmm yyyy", 1, 27)) + IIf(Right$(f, 2) = "nn", TimeSerial(10, 30, 0), 0)
            s = Format$(d, f)
            If Not IsDate(s) Then
            wrong = wrong & s & " is no date; "
            ElseIf CDate(s) <> d Then
            wrong = wrong & s & " is " & Format$(CDate(s), "yyyy-mm-dd hh:nn") & "; "
            End If
            Next
            Next
            Debug.Print "wrong: " & wrong
            """);

        debug.Select(line => (string)line.Value!).Should().Equal("wrong: ");
    }

    // Chakma's letters are two chars each.
    [Theory]
    [InlineData("27 {0} 2026", true)]
    [InlineData("27-{0}-2026", true)]
    [InlineData("27 {0}\U00011107 2026", false)]
    [InlineData("27 \U00011107{0} 2026", false)]
    [InlineData("27 {0}\U00011127 2026", false)]
    public void A_name_whose_letters_are_two_chars(string shape, bool isDate)
    {
        // A letter and a vowel's sign, twelve times with another letter, so that no system's own table is asked.
        var culture = (CultureInfo)CultureInfo.GetCultureInfo("bn-BD").Clone();
        culture.DateTimeFormat.MonthNames = culture.DateTimeFormat.MonthGenitiveNames = [.. Enumerable.Range(0, 12).Select(i => char.ConvertFromUtf32(0x11108 + i) + "\U00011128"), ""];

        // Asked directly: VbLocale would take the names from Windows again.
        DateText.For(culture).Read(string.Format(CultureInfo.InvariantCulture, shape, culture.DateTimeFormat.MonthNames[11])).Should().Be(isDate ? new DateTime(2026, 12, 27) : null);
    }

    // The longest name that fits is the one that's meant, and a name in a longer word is none.
    [Theory]
    [InlineData("27-Thg1-2026", true)]
    [InlineData("27-Thg12-2026", true)]
    [InlineData("27-thg12-2026", true)]
    [InlineData("27-Thg13-2026", false)]
    [InlineData("27-xThg1-2026", false)]
    [InlineData("27 Thg1x 2026", false)]
    public void A_name_with_a_number_in_it(string text, bool isDate)
    {
        // Windows' own names, which other systems spell in another way.
        var culture = (CultureInfo)CultureInfo.GetCultureInfo("vi-VN").Clone();
        culture.DateTimeFormat.AbbreviatedMonthNames = culture.DateTimeFormat.AbbreviatedMonthGenitiveNames = [.. Enumerable.Range(1, 12).Select(i => $"Thg{i}"), ""];

        DateText.For(culture).Read(text).Should().Be(isDate ? new DateTime(2026, text.Contains("12") ? 12 : 1, 27) : null);
    }
}
