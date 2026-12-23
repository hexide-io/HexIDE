using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// SP6 native and p-code measurements in the final comment on hexide-io/HexIDE#7986.
public class DateLiteralTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("#10.30#", 10, 30, 0)]
    [InlineData("#10.30.15#", 10, 30, 15)]
    [InlineData("#10:30 A#", 10, 30, 0)]
    [InlineData("#10:30 P#", 22, 30, 0)]
    [InlineData("#10 PM#", 22, 0, 0)]
    [InlineData("#10.30 PM#", 22, 30, 0)]
    [InlineData("#10.30 P#", 22, 30, 0)]
    [InlineData("#10:30P#", 22, 30, 0)]
    [InlineData("#10 P#", 22, 0, 0)]
    [InlineData("#1.5#", 1, 5, 0)]
    public async Task TimeLiteralUsesTheZeroDate(string literal, int hour, int minute, int second)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await RunAssignment(literal);

        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(new DateTime(1899, 12, 30, hour, minute, second)))]);
    }

    [Theory]
    [InlineData("#2 Sept 2003#", 2003, 9, 2)]
    [InlineData("#Sept 2, 2003#", 2003, 9, 2)]
    [InlineData("#2 Jan. 2003#", 2003, 1, 2)]
    [InlineData("#1-2-2003#", 2003, 1, 2)]
    [InlineData("#2/29/2004#", 2004, 2, 29)]
    [InlineData("#1/2/29#", 2029, 1, 2)]
    [InlineData("#1/2/30#", 2030, 1, 2)]
    [InlineData("#1/1/0099#", 1999, 1, 1)]
    [InlineData("#13/2/3#", 2013, 2, 3)]
    [InlineData("#0/1#", 2000, 1, 1)]
    [InlineData("#Jan 45#", 2045, 1, 1)]
    public async Task DateLiteralUsesInvariantDateOrder(string literal, int year, int month, int day)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await RunAssignment(literal);

        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(new DateTime(year, month, day)))]);
    }

    public static TheoryData<string, int> MonthNames => new()
    {
        { "Jan", 1 }, { "Janu", 1 }, { "Janua", 1 }, { "Januar", 1 }, { "January", 1 },
        { "Feb", 2 }, { "Febr", 2 }, { "Febru", 2 }, { "Februa", 2 }, { "Februar", 2 }, { "February", 2 },
        { "Mar", 3 }, { "Marc", 3 }, { "March", 3 },
        { "Apr", 4 }, { "Apri", 4 }, { "April", 4 },
        { "May", 5 },
        { "Jun", 6 }, { "June", 6 },
        { "Jul", 7 }, { "July", 7 },
        { "Aug", 8 }, { "Augu", 8 }, { "Augus", 8 }, { "August", 8 },
        { "Sep", 9 }, { "Septe", 9 }, { "Septem", 9 }, { "Septemb", 9 }, { "Septembe", 9 }, { "September", 9 },
        { "Oct", 10 }, { "Octo", 10 }, { "Octob", 10 }, { "Octobe", 10 }, { "October", 10 },
        { "Nov", 11 }, { "Nove", 11 }, { "Novem", 11 }, { "Novemb", 11 }, { "Novembe", 11 }, { "November", 11 },
        { "Dec", 12 }, { "Dece", 12 }, { "Decem", 12 }, { "Decemb", 12 }, { "Decembe", 12 }, { "December", 12 }
    };

    [Theory]
    [MemberData(nameof(MonthNames))]
    public async Task NamedMonthLiteralReadsTheSecondOfThatMonth(string name, int month)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await RunAssignment($"#2 {name} 2003#");

        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(new DateTime(2003, month, 2)))]);
    }

    [Fact]
    public async Task ShortenedMonthLiteralCanIncludeATime()
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await RunAssignment("#2 Janu 2003 10:30#");

        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(new DateTime(2003, 1, 2, 10, 30, 0)))]);
    }

    [Theory]
    [InlineData("2 Jan.", 2026, 1, 2)]
    [InlineData("2 Octob", 2026, 10, 2)]
    [InlineData("1, 2", 2026, 1, 2)]
    [InlineData("1/2", 2026, 1, 2)]
    [InlineData("2/28", 2026, 2, 28)]
    [InlineData("13/1", 2026, 1, 13)]
    [InlineData("2/29", 2029, 2, 1)]
    [InlineData("29/2", 2029, 2, 1)]
    [InlineData("2/30", 2030, 2, 1)]
    [InlineData("2/32", 2032, 2, 1)]
    public void YearlessLiteralUsesTheSuppliedDate(string inner, int year, int month, int day)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        DateLiteralReader.Read(inner, new DateTime(2026, 12, 23)).Should().Be(new DateTime(year, month, day));
    }

    [Theory]
    [InlineData("#Tue, Jan 2, 2001#")]
    [InlineData("#Tuesday, Jan 2, 2001#")]
    [InlineData("#Tuesday, January 2, 2001#")]
    [InlineData("#Tue Jan 2 2001#")]
    [InlineData("#Jan 2, 2001 Tue#")]
    [InlineData("#Mon, Jan 1, 2001#")]
    [InlineData("#2/29/2003#")]
    [InlineData("#13/29#")]
    [InlineData("#1.2.2003#")]
    [InlineData("#24.00#")]
    [InlineData("#Tues, Jan 2, 2001#")]
    [InlineData("#Thurs, Jan 4, 2001#")]
    [InlineData("#Weds, Jan 3, 2001#")]
    [InlineData("#Mon, Jan 2, 2001#")]
    public async Task InvalidDateLiteralIsASyntaxError(string literal)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        var run = () => RunAssignment(literal);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Syntax error");
    }

    // VB6's reading of each, on SP6, native and p-code alike, with 2026 as the current year.
    private const string Measured = """
        2 Jan 10:30 = 2026-01-02 10:30:00
        Jan 2 10:30 = 2026-01-02 10:30:00
        10:30 2 Jan = 2026-01-02 10:30:00
        10:30 1/2/2003 = 2003-01-02 10:30:00
        Jan 45 = 2045-01-01 00:00:00
        45 Jan = 2045-01-01 00:00:00
        Feb 30 = 2030-02-01 00:00:00
        30 Feb = 2030-02-01 00:00:00
        Feb 29 = 2029-02-01 00:00:00
        29 Feb = 2029-02-01 00:00:00
        2 Jan 03 = 2003-01-02 00:00:00
        Jan 2 03 = 2003-01-02 00:00:00
        Jan 2, 03 = 2003-01-02 00:00:00
        2 Jan, 2003 = 2003-01-02 00:00:00
        2,Jan,2003 = 2003-01-02 00:00:00
        2 Jan.2003 = refused
        Jan.2,2003 = refused
        2Jan2003 = refused
        2Jan = refused
        Jan2 = refused
        2 Jan 2003 10:30 P = 2003-01-02 22:30:00
        2 Jan 10.30 = 2026-01-02 10:30:00
        10.30 1/2/2003 = 2003-01-02 10:30:00
        1/2 10:30 = 2026-01-02 10:30:00
        1/2 10.30 = 2026-01-02 10:30:00
        10:30A = 1899-12-30 10:30:00
        10a = 1899-12-30 10:00:00
        10p = 1899-12-30 22:00:00
        10 am = 1899-12-30 10:00:00
        10am = 1899-12-30 10:00:00
        1/2/2003 10 P = 2003-01-02 22:00:00
        1/2/2003 10P = 2003-01-02 22:00:00
        1/2/2003 10.30.15 PM = 2003-01-02 22:30:15
        1.5.7 = 1899-12-30 01:05:07
        10.5.7 = 1899-12-30 10:05:07
        1/2/03 = 2003-01-02 00:00:00
        1-2-03 = 2003-01-02 00:00:00
        1 2 03 = 2003-01-02 00:00:00
        1/2-03 = 2003-01-02 00:00:00
        1/2 03 = 2003-01-02 00:00:00
        2003 Jan 2 = 2003-01-02 00:00:00
        2003 2 Jan = 2003-01-02 00:00:00
        2003 1 2 = 2003-01-02 00:00:00
        2003/13/1 = refused
        2003 13 1 = refused
        Jan 2003 = 2003-01-01 00:00:00
        2003 Jan = 2003-01-01 00:00:00
        Jan, 2003 = 2003-01-01 00:00:00
        Jan 1999 10:30 = 1999-01-01 10:30:00
        1/2003 = 2003-01-01 00:00:00
        13/2003 = refused
        2003/1 = 2003-01-01 00:00:00
        2/29 = 2029-02-01 00:00:00
        29/2 = 2029-02-01 00:00:00
        2-29 = 2029-02-01 00:00:00
        29/2/2003 = refused
        2/29/2003 = refused
        29/2/2004 = 2004-02-29 00:00:00
        31.12.1999 = refused
        31.12 = refused
        12.31 = 1899-12-30 12:31:00
        25.12 = refused
        0.5 = 1899-12-30 00:05:00
        0.0 = 1899-12-30 00:00:00
        12 A = 1899-12-30 00:00:00
        12 P = 1899-12-30 12:00:00
        0 A = 1899-12-30 00:00:00
        13 P = 1899-12-30 13:00:00
        13:30 P = 1899-12-30 13:30:00
        13:30 PM = 1899-12-30 13:30:00
        0:30 PM = 1899-12-30 12:30:00
        23:59:59 = 1899-12-30 23:59:59
        24:00 = refused
        0/0 = refused
        0/13 = refused
        13/0 = refused
        0/12 = 2000-12-01 00:00:00
        1/100 = 0100-01-01 00:00:00
        1/1/100 = 0100-01-01 00:00:00
        1/1/99 = 1999-01-01 00:00:00
        1/1/29 = 2029-01-01 00:00:00
        1/1/30 = 2030-01-01 00:00:00
        1/1/0 = 2000-01-01 00:00:00
        Jan = refused
        Ma 2 = refused
        Janx 2 = refused
        JAN 2 = 2026-01-02 00:00:00
        ocT 2, 2003 = 2003-10-02 00:00:00
        1 / 2 / 2003 = 2003-01-02 00:00:00
        1/2/2003,10:30 = refused
        13/14/2003 = refused
        13/1/2003 = 2003-01-13 00:00:00
        14/13/2003 = refused
        2003/2/30 = refused
        2 Jan 100 = 0100-01-02 00:00:00
        Jan 2 1899 = 1899-01-02 00:00:00
        1/2/2003 10:30:15 = 2003-01-02 10:30:15
        1/2/2003 10:5 = 2003-01-02 10:05:00
        10:5 = 1899-12-30 10:05:00
        1:2:3 = 1899-12-30 01:02:03
        10:30.15 = 1899-12-30 10:30:15
        10.30:15 = 1899-12-30 10:30:15
        2/3/4 = 2004-02-03 00:00:00
        13/2/3 = 2013-02-03 00:00:00
        2/13/3 = 2003-02-13 00:00:00
        13/14/2 = refused
        32/1/2 = 2032-01-02 00:00:00
        1/32/2 = refused
        40/2/3 = 2040-02-03 00:00:00
        Feb 30 2003 = refused
        31 Apr 2003 = refused
        31 Apr = 2031-04-01 00:00:00
        1 Jan 2003 24:00 = refused
        13 A = 1899-12-30 13:00:00
        13:30 AM = 1899-12-30 13:30:00
        12:30 A = 1899-12-30 00:30:00
        24 P = refused
        1/2/3/4 = refused
        2 Jan 2003 4 = refused
        Jan Feb = refused
        2 Jan Feb = refused
        29 Feb 03 = 2029-02-03 00:00:00
        Feb 29 03 = 2029-02-03 00:00:00
        3 Feb 29 = 2029-02-03 00:00:00
        10:30 PM 1/2/2003 = 2003-01-02 22:30:00
        10 P 2 Jan = 2026-01-02 22:00:00
        1/2/2003 10 = refused
        10 = refused
        5 = refused
        2003 = refused
        1/1/10000 = refused
        1/1/030 = 2030-01-01 00:00:00
        001/2/2003 = 2003-01-02 00:00:00
        01/02/2003 = 2003-01-02 00:00:00
        100:30 = refused
        10:300 = refused
        1/2/2003 10:30 AM = 2003-01-02 10:30:00
        10:30  P = 1899-12-30 22:30:00
        10:30PM = 1899-12-30 22:30:00
        10:30 P.M. = refused
        10:30 pm = 1899-12-30 22:30:00
        1//2 = refused
        1/2/ = refused
        1,2,2003 = 2003-01-02 00:00:00
        Jan,2 = 2026-01-02 00:00:00
        1/Jan/2 = 2002-01-01 00:00:00
        1 -2- 2003 = 2003-01-02 00:00:00
        2 Sept. 2003 = 2003-09-02 00:00:00
        2 Septem 2003 = 2003-09-02 00:00:00
        10:30 1/2 = 2026-01-02 10:30:00
        10:30 Jan 2 = 2026-01-02 10:30:00
        10 P 1/2/03 = 2003-01-02 22:00:00
        2:30 P Jan 5, 1999 = 1999-01-05 14:30:00
        1/2/2003 1:2:3 P = 2003-01-02 13:02:03
        Feb/2/2003 = 2003-02-02 00:00:00
        12/Dec/12 = 2012-12-12 00:00:00
        5 May 5 = 2005-05-05 00:00:00
        May 5 5 = 2005-05-05 00:00:00
        31/11 = 2031-11-01 00:00:00
        11/31 = 2031-11-01 00:00:00
        31/11/30 = 2031-11-30 00:00:00
        31 Nov 30 = 2031-11-30 00:00:00
        30 Nov 31 = 2031-11-30 00:00:00
        0/1/2 = 2000-01-02 00:00:00
        1/0/2 = refused
        1/2/0 = 2000-01-02 00:00:00
        99/1/1 = 1999-01-01 00:00:00
        1/99/1 = refused
        12/25/99 = 1999-12-25 00:00:00
        25/12/99 = 1999-12-25 00:00:00
        99/12/25 = 1999-12-25 00:00:00
        99/25/12 = refused
        100/1/1 = 0100-01-01 00:00:00
        100 Jan 1 = 0100-01-01 00:00:00
        1/1/9999 = 9999-01-01 00:00:00
        9999/12/31 = 9999-12-31 00:00:00
        """;

    [Fact]
    public void EveryMeasuredShapeReadsAsInVB6()
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        var rows = Measured.ReplaceLineEndings("\n").Split('\n').Select(row => row.Split(" = ")).ToList();
        var ours = rows.Select(row => $"{row[0]} = {ReadOrRefuse(row[0])}");

        rows.Should().HaveCount(176);
        ours.Should().Equal(rows.Select(row => $"{row[0]} = {row[1]}"));
    }

    private static string ReadOrRefuse(string inner)
    {
        try
        {
            return DateLiteralReader.Read(inner, new DateTime(2026, 12, 23)).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }
        catch (VBInvalidDateLiteralException)
        {
            return "refused";
        }
    }

    [Theory]
    [MemberData(nameof(MonthNames))]
    public void AMonthAndADayAloneAreThisYears(string name, int month)
    {
        foreach (var inner in new[] { $"2 {name}", $"{name} 2", $"2 {name}.", $"{name}. 2", $"2-{name}", $"{name.ToUpperInvariant()} 2" })
            DateLiteralReader.Read(inner, new DateTime(2026, 12, 23)).Should().Be(new DateTime(2026, month, 2), inner);
    }

    private Task RunAssignment(string literal) => Run($"""
        Dim d As Date
        d = {literal}
        Debug.Print d
        """);
}
