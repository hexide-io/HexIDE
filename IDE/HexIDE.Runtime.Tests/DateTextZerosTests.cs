using System.Globalization;
using System.Text;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Zeros in front of the numbers of a date or a time, and a month's name beside one number (#8749): 366 texts, with what IsDate, CDate, DateValue and TimeValue
/// gave for each in VB6 SP6, p-code, under en-GB on 2026-12-26.
/// </summary>
public class DateTextZerosTests : BaseVBTestFixture
{
    // VB6 reads a year first where it's no day, "99/5/02", minds no AM after an hour past 12, and takes a time after a month and a year. HexIDE raises 13.
    private static readonly HashSet<string> Refused =
        ["0000-01-02", "0099-01-02", "99/00005/02", "00050,005,012", "23.0030 AM", "00023.00005 AM", "23:05 AM", "0023.0000 AM", "0001/000 12:23 pm"];

    // .NET passes over the day of the week in front, but only where it's the right one for the year that's added: 5 January is a Monday in 2026 and not in 2027.
    private const string Taken = "Mon 5 Jan";
    private static bool IsTaken(string text) => text == Taken && new DateTime(DateTime.Today.Year, 1, 5).DayOfWeek == DayOfWeek.Monday;

    [Fact]
    public async Task Each_text_is_the_date_it_is_in_VB6()
    {
        var rows = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "StringToDate", "zeros.txt"))
            .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray();
        rows.Should().HaveCount(366);
        var program = new StringBuilder("""
            Private Function W(ByVal d As Date) As String
            W = IIf(Err.Number, "e" & Err.Number, Format$(CDbl(d), "0.000000"))
            End Function
            Private Sub T(ByVal s As String)
            Dim r As String, d As Date
            On Error Resume Next
            r = IsDate(s)
            Err.Clear: d = 0: d = CDate(s): r = r & " " & W(d)
            Err.Clear: d = 0: d = DateValue(s): r = r & " " & W(d)
            Err.Clear: d = 0: d = TimeValue(s): r = r & " " & W(d)
            Debug.Print r
            End Sub

            """);
        foreach (var row in rows)
            program.Append($"T \"{row[0].Replace('·', ' ')}\"\n");

        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            await Run(program.ToString());

        debug.Should().HaveCount(rows.Length);
        string.Join("\n", rows.Zip(debug, (row, line) => (Text: row[0], Expected: string.Join(" ", row[1..].Select(ThisYear)), Here: (string)line.Value!))
            .Where(x => (x.Expected == x.Here) == (Refused.Contains(x.Text) || IsTaken(x.Text))).Select(x => $"{x.Text}: VB6 {x.Expected}, here {x.Here}")).Should().BeEmpty();
    }

    // Not measured: VB6 was asked under en-GB alone. A name cut short that could be another is no date, as it was.
    [Theory]
    [InlineData("5 jui", null)]
    [InlineData("5 mer", null)]
    [InlineData("5 mar", 3)]   // .NET's own reading, though "mar." is Tuesday too
    [InlineData("5 juin", 6)]
    [InlineData("5 juil", 7)]
    [InlineData("5 septem", 9)]
    [InlineData("5 mars", 3)]
    public async Task A_French_month_cut_short_counts_only_where_it_fits_one(string text, int? month)
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("fr-FR")))
            await Run($"On Error Resume Next\nDim d As Date\nd = CDate(\"{text}\")\nDebug.Print IIf(Err.Number, Err.Number, Month(d) & \" \" & Day(d))");

        debug.Should().ContainSingle().Which.Value!.ToString()!.Trim().Should().Be(month is { } m ? $"{m} 5" : "13");
    }

    // "1-2 0.500000" is noon on 2 January of the year the test runs in.
    private static string ThisYear(string cell)
    {
        if (cell.Split(' ') is not [var day, var time])
            return cell;
        var parts = Array.ConvertAll(day.Split('-'), int.Parse);
        return (new DateTime(DateTime.Now.Year, parts[0], parts[1]).ToOADate() + double.Parse(time, CultureInfo.InvariantCulture)).ToString("0.000000", CultureInfo.InvariantCulture);
    }
}
