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
            .Where(x => x.Expected != x.Here).Select(x => $"{x.Text}: VB6 {x.Expected}, here {x.Here}")).Should().BeEmpty();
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
