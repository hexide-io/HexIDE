using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>DateSerial and DateAdd round the edges: the years below 100, those below 0 and the last ones (#8744). Measured on VB6 SP6, native
/// and p-code alike, under en-GB: docs/vb6-fidelity-oracle/dateserial-below-the-year-100.md. An answer is a date, or an error's number.</summary>
public class DateEdgeTests : BaseVBTestFixture
{
    private static readonly (int Month, int Day)[] MonthsAndDays = [(1, 1), (12, 31), (13, 1), (13, 0), (0, 1), (1, 0), (12, 32), (25, 1), (-11, 1), (1, 400), (1, -400)];

    private static readonly (string Unit, int Count)[] Added =
        [("yyyy", -1), ("yyyy", 1), ("q", -1), ("q", 1), ("m", -1), ("m", 1), ("m", -12), ("ww", -1), ("ww", 1), ("d", -1), ("h", -1), ("s", -1), ("yyyy", -1800), ("yyyy", -1801), ("yyyy", -2000), ("yyyy", 8099), ("yyyy", 8100), ("yyyy", 100000), ("m", 2147483647)];

    [Theory]
    [InlineData(-32768, "5 5 5 5 5 5 5 5 5 5 5")]
    [InlineData(-9999, "5 5 5 5 5 5 5 5 5 5 5")]
    [InlineData(-2001, "5 5 5 5 5 5 5 5 5 5 5")]
    [InlineData(-2000, "5 5 5 5 5 5 5 5 5 5 5")]
    [InlineData(-1999, "5 5 5 5 5 5 5 5 5 5 5")]
    [InlineData(-1900, "100-1-1 100-12-31 101-1-1 100-12-31 5 5 101-1-1 102-1-1 5 101-2-4 5")]
    [InlineData(-1899, "101-1-1 101-12-31 102-1-1 101-12-31 100-12-1 100-12-31 102-1-1 103-1-1 100-1-1 102-2-4 5")]
    [InlineData(-1800, "200-1-1 200-12-31 201-1-1 200-12-31 199-12-1 199-12-31 201-1-1 202-1-1 199-1-1 201-2-4 198-11-26")]
    [InlineData(-200, "1800-1-1 1800-12-31 1801-1-1 1800-12-31 1799-12-1 1799-12-31 1801-1-1 1802-1-1 1799-1-1 1801-2-4 1798-11-26")]
    [InlineData(-101, "1899-1-1 1899-12-31 1900-1-1 1899-12-31 1898-12-1 1898-12-31 1900-1-1 1901-1-1 1898-1-1 1900-2-4 1897-11-26")]
    [InlineData(-100, "1900-1-1 1900-12-31 1901-1-1 1900-12-31 1899-12-1 1899-12-31 1901-1-1 1902-1-1 1899-1-1 1901-2-4 1898-11-26")]
    [InlineData(-99, "1901-1-1 1901-12-31 1902-1-1 1901-12-31 1900-12-1 1900-12-31 1902-1-1 1903-1-1 1900-1-1 1902-2-4 1899-11-26")]
    [InlineData(-50, "1950-1-1 1950-12-31 1951-1-1 1950-12-31 1949-12-1 1949-12-31 1951-1-1 1952-1-1 1949-1-1 1951-2-4 1948-11-26")]
    [InlineData(-2, "1998-1-1 1998-12-31 1999-1-1 1998-12-31 1997-12-1 1997-12-31 1999-1-1 2000-1-1 1997-1-1 1999-2-4 1996-11-26")]
    [InlineData(-1, "1999-1-1 1999-12-31 2000-1-1 1999-12-31 1998-12-1 1998-12-31 2000-1-1 2001-1-1 1998-1-1 2000-2-4 1997-11-26")]
    [InlineData(0, "2000-1-1 2000-12-31 2001-1-1 2000-12-31 1999-12-1 1999-12-31 2001-1-1 2002-1-1 1999-1-1 2001-2-3 1998-11-26")]
    [InlineData(1, "2001-1-1 2001-12-31 2002-1-1 2001-12-31 2000-12-1 2000-12-31 2002-1-1 2003-1-1 2000-1-1 2002-2-4 1999-11-27")]
    [InlineData(29, "2029-1-1 2029-12-31 2030-1-1 2029-12-31 2028-12-1 2028-12-31 2030-1-1 2031-1-1 2028-1-1 2030-2-4 2027-11-27")]
    [InlineData(30, "2030-1-1 2030-12-31 2031-1-1 2030-12-31 2029-12-1 2029-12-31 2031-1-1 2032-1-1 2029-1-1 2031-2-4 2028-11-26")]
    [InlineData(49, "2049-1-1 2049-12-31 1950-1-1 1949-12-31 2048-12-1 2048-12-31 2050-1-1 1951-1-1 2048-1-1 2050-2-4 2047-11-27")]
    [InlineData(50, "1950-1-1 1950-12-31 1951-1-1 1950-12-31 2049-12-1 1949-12-31 1951-1-1 1952-1-1 2049-1-1 1951-2-4 1948-11-26")]
    [InlineData(98, "1998-1-1 1998-12-31 1999-1-1 1998-12-31 1997-12-1 1997-12-31 1999-1-1 100-1-1 1997-1-1 1999-2-4 1996-11-26")]
    [InlineData(99, "1999-1-1 1999-12-31 100-1-1 5 1998-12-1 1998-12-31 2000-1-1 101-1-1 1998-1-1 2000-2-4 1997-11-26")]
    [InlineData(100, "100-1-1 100-12-31 101-1-1 100-12-31 1999-12-1 5 101-1-1 102-1-1 1999-1-1 101-2-4 5")]
    [InlineData(101, "101-1-1 101-12-31 102-1-1 101-12-31 100-12-1 100-12-31 102-1-1 103-1-1 2000-1-1 102-2-4 5")]
    [InlineData(200, "200-1-1 200-12-31 201-1-1 200-12-31 199-12-1 199-12-31 201-1-1 202-1-1 199-1-1 201-2-4 198-11-26")]
    [InlineData(9999, "9999-1-1 9999-12-31 5 5 9998-12-1 9998-12-31 5 5 9998-1-1 5 9997-11-26")]
    [InlineData(10000, "5 5 5 5 9999-12-1 5 5 5 9999-1-1 5 5")]
    public Task DateSerial_carries_the_months_before_it_reads_the_year(int year, string answers) =>
        Gives(MonthsAndDays.Select(on => $"DateSerial({year}, {on.Month}, {on.Day})"), answers);

    // Asked one by one, for the issue.
    [Theory]
    [InlineData("DateSerial(100, -1, 60)", "1999-12-30")]
    [InlineData("DateSerial(101, -12, 1)", "1999-12-1")]
    [InlineData("DateSerial(150, -600, 1)", "1999-12-1")]
    [InlineData("DateSerial(200, -1201, 1)", "1999-11-1")]
    public Task DateSerial_carries_many_years_too(string expression, string answer) => Gives([expression], answer);

    [Theory]
    [InlineData("-657434", "5 101-1-1 5 100-4-1 5 100-2-1 5 5 100-1-8 5 5 5 5 5 5 8199-1-1 8200-1-1 5 5")]
    [InlineData("-657403", "5 101-2-1 5 100-5-1 100-1-1 100-3-1 5 100-1-25 100-2-8 100-1-31 100-1-31 100-1-31 5 5 5 8199-2-1 8200-2-1 5 5")]
    [InlineData("-657070.5", "5 101-12-31 100-9-30 101-3-31 100-11-30 101-1-31 5 100-12-24 101-1-7 100-12-30 100-12-31 100-12-31 5 5 5 8199-12-31 8200-12-31 5 5")]
    [InlineData("0", "1898-12-30 1900-12-30 1899-9-30 1900-3-30 1899-11-30 1900-1-30 1898-12-30 1899-12-23 1900-1-6 1899-12-29 1899-12-29 1899-12-29 5 5 5 9998-12-30 9999-12-30 5 5")]
    [InlineData("2958465", "9998-12-31 5 9999-9-30 5 9999-11-30 5 9998-12-31 9999-12-24 5 9999-12-30 9999-12-30 9999-12-30 8199-12-31 8198-12-31 7999-12-31 5 5 5 5")]
    [InlineData("2958100", "9997-12-31 9999-12-31 9998-9-30 9999-3-31 9998-11-30 9999-1-31 9997-12-31 9998-12-24 9999-1-7 9998-12-30 9998-12-30 9998-12-30 8198-12-31 8197-12-31 7998-12-31 5 5 5 5")]
    public Task DateAdd_past_either_end_is_error_5(string date, string answers) =>
        Gives(Added.Select(a => $"DateAdd(\"{a.Unit}\", {a.Count}, CDate({date}))"), answers);

    private async Task Gives(IEnumerable<string> expressions, string answers)
    {
        var program = "";
        foreach (var expression in expressions)
            program += $"Err.Clear\nd = {expression}\nIf Err.Number <> 0 Then Debug.Print CStr(Err.Number) Else Debug.Print Year(d) & \"-\" & Month(d) & \"-\" & Day(d)\n";

        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            await Run($"Go\nSub Go()\nDim d As Date\nOn Error Resume Next\n{program}End Sub\n");

        debug.Select(line => line.Value).Should().Equal(answers.Split(' '));
    }
}
