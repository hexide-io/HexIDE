using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>What VB6 takes for a date and what it doesn't: texts with a day of the week, a time zone, a year first, an hour past 12 with AM, and any separator.</summary>
public class DateTextShapesTests : BaseVBTestFixture
{
    [Fact]
    public void Each_text_is_the_date_it_is_in_VB6()
    {
        var rows = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "StringToDate", "shapes.txt"))
            .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray();
        rows.Should().HaveCount(2707);

        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            string.Join("\n", rows.Select(row => (Text: row[0].Replace('·', ' '), Expected: row[1].Replace("year", DateTime.Now.Year.ToString("0000", CultureInfo.InvariantCulture))))
                .Select(row => (row.Text, row.Expected, Here: Read(row.Text))).Where(row => row.Expected != row.Here)
                .Select(row => $"{row.Text}: VB6 {row.Expected}, here {row.Here}")).Should().BeEmpty();
    }

    private static readonly string[] RegionFile = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "StringToDate", "regions.txt"));

    public static TheoryData<string> Regions => new(RegionFile.Where(line => line[0] == '@').SelectMany(line => line[2..].Split(' ')).Distinct());

    [Theory]
    [MemberData(nameof(Regions))]
    public void Each_region_reads_the_dates_VB6_reads_there(string region)
    {
        var (asked, inSection, wrong) = (0, false, new List<string>());
        var now = DateTime.Now.Year.ToString("0000", CultureInfo.InvariantCulture);
        using var _ = VbLocale.Use(CultureInfo.GetCultureInfo(region));
        foreach (var line in RegionFile)
        {
            if (line[0] == '@')
                inSection = line[2..].Split(' ').Contains(region);
            if (line[0] is '@' or '#' || !inSection)
                continue;
            var row = line.Split('\t');
            var (answer, marked) = (row[1] == "=" ? null : row[1], false);
            foreach (var other in row.Skip(2).Select(cell => cell.Split('=')))
                if (other[1].Split(',') is var named && (named.Contains(region) || named.Contains("!" + region)))
                    (answer, marked) = (other[0], named.Contains("!" + region));
            if (answer is null)
                continue;
            asked++;
            var here = VB6BuiltIns.TryReadDate(row[0].Replace('·', ' ').Trim(), out var date) ? Written(date) : "-";
            if (here == answer.Replace("year", now) == marked)
                wrong.Add($"{row[0]}: VB6 {answer}, here {here}{(marked ? ", so its ! can go" : "")}");
        }

        asked.Should().BeGreaterThan(70);
        string.Join("\n", wrong).Should().BeEmpty();
    }

    // Somebody can have the day of the week beside the clock: "ddd M/d/yyyy". That says nothing of the order, and no sign in the short date makes a date of a text that's none.
    [Fact]
    public void Another_short_date_in_Windows_settings_changes_what_it_changes_in_VB6()
    {
        var (asked, wrong, region) = (0, new List<string>(), CultureInfo.InvariantCulture);
        foreach (var line in File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "StringToDate", "settings.txt")))
        {
            if (line[0] == '#')
                continue;
            if (line[0] == '@')
            {
                region = Set(line[2..].Split(" | "));
                continue;
            }
            asked++;
            var (text, cells) = (line.Split('\t')[0], line.Split('\t')[1..].Select(cell => cell.Replace("year", DateTime.Now.Year.ToString("0000", CultureInfo.InvariantCulture))).ToArray());
            var here = VB6BuiltIns.TryReadDate(text.Replace('·', ' '), region, out var date) ? Written(date) : "-";
            if (here != cells[^1] || cells is [var vb6, var own] && vb6 == own)
                wrong.Add($"{region.Name} {region.DateTimeFormat.ShortDatePattern}: {text}: VB6 {cells[0]}, here {here}");
        }

        asked.Should().Be(536);
        string.Join("\n", wrong).Should().BeEmpty();
    }

    private static CultureInfo Set(string[] settings)
    {
        var region = (CultureInfo)VbLocale.ForProgram(CultureInfo.GetCultureInfo(settings[0])).Clone();
        region.DateTimeFormat.ShortDatePattern = settings[1];
        if (settings[2] != "-")
            region.DateTimeFormat.LongTimePattern = settings[2];
        return region;
    }

    // A line that was read with its end still on it, and a text of a fixed length.
    [Fact]
    public async Task IsDate_minds_no_blank_beside_a_date_with_a_word_in_it() => await InBulgaria("""
        Dim s As String * 20
        s = CStr(DateSerial(2026, 1, 5))
        Debug.Print IsDate(s); Day(CDate(s)); IsDate(CStr(DateSerial(2026, 1, 5)) & vbCrLf); IsDate(vbTab & CStr(DateSerial(2026, 1, 5))); IsDate(CStr(DateSerial(2026, 1, 5)) & " " & Chr$(0) & "x")
        Debug.Print CDbl(CDate(CStr(DateSerial(2026, 1, 5)) & " 10:30")) - CDbl(DateSerial(2026, 1, 5)); CDbl(CDate(Format$(DateSerial(2026, 1, 5) + 0.4375, "Short Date") & " " & Format$(0.4375, "Short Time"))) - CDbl(DateSerial(2026, 1, 5))
        """, ["True", "5", "True", "True", "True", "0.4375", "0.4375"]);

    private async Task InBulgaria(string code, string[] expected)
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("bg-BG")))
            await Run(code);
        debug.Select(line => line.Value!.ToString()!.Replace("0,", "0.")).Should().Equal(expected);
    }

    // A whole file, say. In Finnish each blank was looked behind, and in Arabic each ص, the word for AM.
    [Theory]
    [InlineData("fi-FI", "5 ")]
    [InlineData("ar-SA", "\u0635 ")]
    [InlineData("en-US", "5 Jan 2026 ")]
    [InlineData("th-TH", "ม.ค. ")]
    public void A_long_text_is_no_date_and_takes_no_time_to_say_so(string region, string piece)
    {
        var text = string.Concat(Enumerable.Repeat(piece, 1_000_000 / piece.Length));
        var culture = VbLocale.ForProgram(CultureInfo.GetCultureInfo(region));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        VB6BuiltIns.TryReadDate(text, culture, out _).Should().BeFalse();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    // Measured with 300 and 3000 of them.
    [Theory]
    [InlineData("1/5/2026{0}10:30")]
    [InlineData("{0}1/5/2026 10:30")]
    [InlineData("1/5/2026 10:30{0}")]
    public void Blanks_dont_make_a_text_long(string text)
    {
        foreach (var count in (int[])[50, 300, 3000])
        {
            VB6BuiltIns.TryReadDate(string.Format(CultureInfo.InvariantCulture, text, new string(' ', count)), VbLocale.ForProgram(CultureInfo.GetCultureInfo("en-US")), out var date).Should().BeTrue();
            Written(date).Should().Be("2026-01-05 10:30:00");
        }
    }

    // Where _ stands there's a blank. With a NUL there, the text ends at it.
    [Theory]
    [InlineData("5/1/2026_10:30", "2026-01-05 10:30:00", "2026-01-05 00:00:00")]
    [InlineData("5_Jan 2026", "2026-01-05 00:00:00", "1900-01-04 00:00:00 no")]
    [InlineData("5_1_2026", "2026-01-05 00:00:00", "1900-01-04 00:00:00 no")]
    [InlineData("_5/1/2026", "2026-01-05 00:00:00", "e13")]
    [InlineData("5/1/2026_", "2026-01-05 00:00:00", "2026-01-05 00:00:00")]
    [InlineData("10:30_PM", "1899-12-30 22:30:00", "1899-12-30 10:30:00")]
    [InlineData("5/1/2026_x", "e13", "2026-01-05 00:00:00")]
    [InlineData("5_/1/2026", "2026-01-05 00:00:00", "1900-01-04 00:00:00 no")]
    [InlineData("_10:30_", "1899-12-30 10:30:00", "e13")]
    public void A_tab_a_lines_end_and_a_hard_space_are_blanks(string text, string expected, string withNul)
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
        {
            string[] blanks = [" ", "\t", "\n", "\r", "\r\n", "\u00A0", "\u202F", "\u2009", "\u3000", "\v", "\f", "\t\t", " \t"];
            blanks.Select(blank => Read(text.Replace("_", blank))).Should().AllBe(expected);
            Read(text.Replace("_", "\0")).Should().Be(withNul);
        }
    }

    [Fact]
    public void Wide_and_Arabic_digits_and_other_dashes_are_no_date()
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            new[] { "\uFF15/1/2026", "5\uFF0F1/2026", "10\uFF1A30", "\u0665/1/2026", "5\u20131\u20132026", "5\u22121-2026", "\u200E5/1/2026", "\uFEFF5/1/2026" }.Select(Read).Should().AllBe("e13");
    }

    // A time alone is one on 30 December 1899, which is the value 0.
    private static string Written(DateTime date) => VB6BuiltIns.OnZeroDateIfTimeOnly(date).Date == new DateTime(1899, 12, 30) ? date.ToString("'T'HH:mm:ss", CultureInfo.InvariantCulture)
        : date.ToString(date.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Read(string text)
    {
        try
        {
            var date = ((VbDate)VB6BuiltIns.StringToDate(text, null).Value!).Instant.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            return VB6BuiltIns.TryReadDate(text.Trim(), out _) ? date : date + " no";
        }
        catch (VBRunTimeException e)
        {
            return $"e{e.Error.ErrNo}" + (VB6BuiltIns.TryReadDate(text.Trim(), out _) ? " IsDate" : "");
        }
    }
}
