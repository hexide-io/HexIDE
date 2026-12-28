using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Phase 3 — Date/Time intrinsics. Every non-clock value pinned against vb6.exe. Parts are extracted with
/// Year/Month/Day/... so the assertions stay culture- and format-independent; clock functions (Now/Date/Timer)
/// are checked structurally. DateDiff returns Long, so its expectations use the L suffix.
/// </summary>
public class DateFunctionsTests : BaseVBTestFixture
{
    [Fact]
    public async Task Parts_And_Weekday()
    {
        await Run(
            "Dim d As Date\n" +
            "d = #3/15/2020 2:30:45 PM#\n" +          // a Sunday
            "Debug.Print Year(d)\n" +
            "Debug.Print Month(d)\n" +
            "Debug.Print Day(d)\n" +
            "Debug.Print Hour(d)\n" +
            "Debug.Print Minute(d)\n" +
            "Debug.Print Second(d)\n" +
            "Debug.Print Weekday(d)\n" +              // vbSunday base -> Sunday = 1
            "Debug.Print Weekday(d, vbMonday)\n");    // Monday base -> Sunday = 7
        AssertDebugLog([2020, 3, 15, 14, 30, 45, 1, 7]);
    }

    [Fact]
    public async Task DateSerial_And_TimeSerial_RollOver()
    {
        await Run(
            "Debug.Print Year(DateSerial(2020, 13, 1))\n" +   // 2021
            "Debug.Print Month(DateSerial(2020, 13, 1))\n" +  // 1
            "Debug.Print Month(DateSerial(2020, 2, 30))\n" +  // 3 (Feb 30 -> Mar 1)
            "Debug.Print Day(DateSerial(2020, 2, 30))\n" +    // 1
            "Debug.Print Day(DateSerial(2020, 3, 0))\n" +     // 29 (day 0 -> last of prev month)
            "Debug.Print Hour(TimeSerial(25, 0, 0))\n");      // 1 (25h rolls over)
        AssertDebugLog([2021, 1, 3, 1, 29, 1]);
    }

    [Fact]
    public async Task DateAdd_MonthEndClamp_And_Intervals()
    {
        await Run(
            "Debug.Print Month(DateAdd(\"m\", 1, #1/31/2020#))\n" +    // 2
            "Debug.Print Day(DateAdd(\"m\", 1, #1/31/2020#))\n" +      // 29 (leap clamp)
            "Debug.Print Year(DateAdd(\"yyyy\", 1, #2/29/2020#))\n" +  // 2021
            "Debug.Print Day(DateAdd(\"yyyy\", 1, #2/29/2020#))\n" +   // 28
            "Debug.Print Day(DateAdd(\"d\", 40, #1/1/2020#))\n" +      // 10 (Feb 10)
            "Debug.Print Month(DateAdd(\"q\", 1, #1/15/2020#))\n");    // 4
        AssertDebugLog([2, 29, 2021, 28, 10, 4]);
    }

    [Fact]
    public async Task DateDiff_BoundaryCounting_ReturnsLong()
    {
        await Run(
            "Debug.Print DateDiff(\"d\", #1/1/2020#, #12/31/2020#)\n" +               // 365
            "Debug.Print DateDiff(\"m\", #1/15/2020#, #3/10/2020#)\n" +               // 2
            "Debug.Print DateDiff(\"yyyy\", #12/31/2020#, #1/1/2021#)\n" +            // 1
            "Debug.Print DateDiff(\"h\", #1/1/2020 8:30:00#, #1/1/2020 9:15:00#)\n" + // 1 (boundary)
            "Debug.Print DateDiff(\"n\", #1/1/2020 8:00:40#, #1/1/2020 8:01:20#)\n" + // 1 (boundary)
            "Debug.Print DateDiff(\"d\", #1/10/2020#, #1/1/2020#)\n");               // -9 (negative)
        AssertDebugLog([new Vb6Value(365L), new Vb6Value(2L), new Vb6Value(1L), new Vb6Value(1L), new Vb6Value(1L), new Vb6Value(-9L)]);
    }

    [Fact]
    public async Task DatePart_QuarterDayOfYearAndWeekOfYear()
    {
        await Run(
            "Debug.Print DatePart(\"q\", #3/15/2020#)\n" +   // 1
            "Debug.Print DatePart(\"y\", #2/1/2020#)\n" +    // 32 (day of year)
            "Debug.Print DatePart(\"ww\", #1/1/2020#)\n" +   // 1
            "Debug.Print DatePart(\"ww\", #12/31/2020#)\n"); // 53
        AssertDebugLog([1, 32, 1, 53]);
    }

    // #7846, measured on vb6.exe SP6, native and p-code: the arguments are Integers.
    // The Double's bits, and its hour, minute and second. Measured on SP6 (#8720): 43 of 600 calls, which all fit seconds / 86400.
    [Theory]
    [InlineData(0, 0, 0, "0000000000000000", "0:0:0")]
    [InlineData(0, 0, 1, "3EE845C8A0CE5129", "0:0:1")]
    [InlineData(0, 0, -1, "BEE845C8A0CE5129", "0:0:1")]
    [InlineData(0, 1, 0, "3F46C16C16C16C17", "0:1:0")]
    [InlineData(0, -1, 0, "BF46C16C16C16C17", "0:1:0")]
    [InlineData(1, 0, 0, "3FA5555555555555", "1:0:0")]
    [InlineData(-1, 0, 0, "BFA5555555555555", "1:0:0")]
    [InlineData(0, -30, 0, "BF95555555555555", "0:30:0")]
    [InlineData(-2, 0, 0, "BFB5555555555555", "2:0:0")]
    [InlineData(-25, 0, 0, "BFF0AAAAAAAAAAAB", "1:0:0")]
    [InlineData(-49, 0, 0, "C000555555555555", "1:0:0")]
    [InlineData(-24, 0, 0, "BFF0000000000000", "0:0:0")]
    [InlineData(-48, 0, 0, "C000000000000000", "0:0:0")]
    [InlineData(-1, 59, -1, "BF4722833944A55B", "0:1:1")]
    [InlineData(-1, 60, 0, "0000000000000000", "0:0:0")]
    [InlineData(1, -60, 0, "0000000000000000", "0:0:0")]
    [InlineData(23, 59, 59, "3FEFFFE7BA375F32", "23:59:59")]
    [InlineData(24, 0, 0, "3FF0000000000000", "0:0:0")]
    [InlineData(25, 61, 61, "3FF15B11D33F5618", "2:2:1")]
    [InlineData(32767, 0, 0, "4095552AAAAAAAAB", "7:0:0")]
    [InlineData(-32768, 0, 0, "C095555555555555", "8:0:0")]
    [InlineData(0, 32767, 0, "4036C13E93E93E94", "18:7:0")]
    [InlineData(0, -32768, 0, "C036C16C16C16C17", "18:8:0")]
    [InlineData(0, 0, 32767, "3FD84598153D0F8D", "9:6:7")]
    [InlineData(0, 0, -32768, "BFD845C8A0CE5129", "9:6:8")]
    [InlineData(32767, 32767, 32767, "4095B1B3FE7BA376", "10:13:7")]
    [InlineData(-32768, -32768, -32768, "C095B1DF623A67EB", "11:14:8")]
    [InlineData(-3, -58, -23, "BFC5308B91419CA2", "3:58:23")]
    [InlineData(-5, -23, -30, "BFCCC16C16C16C17", "5:23:30")]
    [InlineData(-22, -15, -31, "BFEDAD9B1DF623A6", "22:15:31")]
    [InlineData(-9, -46, -44, "BFDA13B8B302A7A2", "9:46:44")]
    [InlineData(-18, -50, -7, "BFE91D1BAF98D76B", "18:50:7")]
    [InlineData(-16, -22, -19, "BFE5D44A55B66C78", "16:22:19")]
    [InlineData(50, 1783, 4241, "400AF7042BFE7BA3", "8:53:41")]
    [InlineData(-35, -1850, 2118, "C005BF92C5F92C60", "17:14:42")]
    [InlineData(38, -815, -4472, "3FEEE635DAD524CA", "23:10:28")]
    [InlineData(-43, -257, -2773, "C000049327104EE3", "0:3:13")]
    [InlineData(-42, 1830, -3136, "BFE07EAC2F0734B8", "12:22:16")]
    [InlineData(4, -739, -2041, "BFD7B08B91419CA2", "8:53:1")]
    [InlineData(-52, -860, -1543, "C0064104EE2CC0AA", "18:45:43")]
    [InlineData(-39, -1520, -1461, "C0059468ACF1357A", "16:44:21")]
    [InlineData(52, 1832, -1108, "400B6894AB6CD8F0", "10:13:32")]
    [InlineData(4, -1498, -4998, "BFEDCE81B4E81B4F", "22:21:18")]
    public async Task TimeSerial_is_a_signed_part_of_a_day(int hour, int minute, int second, string bits, string shown)
    {
        await Run($"Dim d As Date\nd = TimeSerial({hour}, {minute}, {second})\nDebug.Print CDbl(d)\nDebug.Print Hour(d) & \":\" & Minute(d) & \":\" & Second(d)\n");

        AssertDebugLog([new Vb6Value(BitConverter.Int64BitsToDouble(Convert.ToInt64(bits, 16))), new Vb6Value(shown)]);
    }

    [Theory]
    [InlineData("#1/1/2000 10:00:00 AM# + TimeSerial(-2, 0, 0)", "2000-01-01 08:00:00")]
    [InlineData("#1/1/2000# + TimeSerial(0, -30, 0)", "1999-12-31 23:30:00")]
    [InlineData("#1/1/2000# + TimeSerial(-2, 0, 0)", "1999-12-31 22:00:00")]
    [InlineData("DateAdd(\"n\", -30, 0)", "1899-12-29 23:30:00")]   // a moment, not a length of time
    public async Task A_negative_TimeSerial_goes_back_by_that_much(string expression, string expected)
    {
        await Run($"Debug.Print Format$({expression}, \"yyyy-mm-dd hh:nn:ss\")\n");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("TimeSerial(32768, 0, 0)")]
    [InlineData("TimeSerial(0, 32768, 0)")]
    [InlineData("TimeSerial(0, 0, 32768)")]
    [InlineData("TimeSerial(-32769, 0, 0)")]
    [InlineData("TimeSerial(9999999, 0, 0)")]
    [InlineData("TimeSerial(32767.5, 0, 0)")]
    [InlineData("DateSerial(2000, 32768, 1)")]
    [InlineData("DateSerial(2000, 1, 32768)")]
    [InlineData("DateSerial(32768, 1, 1)")]
    public async Task A_date_or_time_part_past_an_Integer_is_Overflow(string expression)
    {
        await Run($"Dim d As Variant\nOn Error Resume Next\nd = {expression}\nDebug.Print Err.Number, TypeName(d)\n");
        AssertDebugLog([new Vb6Value(6L), new Vb6Value("Empty")]);
    }

    [Fact]
    public async Task TimeSerial_takes_the_largest_Integer()
    {
        await Run("Debug.Print TimeSerial(32767, 0, 0) = #9/26/1903 7:00:00 AM#\n");
        AssertDebugLog([new Vb6Value(true)]);
    }

    [Fact]
    public async Task MonthName_And_WeekdayName()
    {
        await Run(
            "Debug.Print MonthName(1)\n" +
            "Debug.Print MonthName(1, True)\n" +
            "Debug.Print MonthName(12)\n" +
            "Debug.Print WeekdayName(1, False, vbSunday)\n" +   // explicit fdow avoids the locale-default
            "Debug.Print WeekdayName(2, False, vbSunday)\n");
        AssertDebugLog(["January", "Jan", "December", "Sunday", "Monday"]);
    }

    [Fact]
    public async Task Clock_ReturnsRightTypes_AndIsCoherent()
    {
        await Run(
            "Debug.Print TypeName(Now)\n" +          // Date
            "Debug.Print TypeName(Timer)\n" +        // Single
            "Debug.Print (Year(Now) = Year(Date))\n");
        AssertDebugLog(["Date", "Single", true]);
    }

    // Measured with /make, native and p-code alike (#1633): Time is a Date with no date part, the day being 30/12/1899. The
    // inventory rated Time Dies after it ran. Time$, an 8-character String there, is #742's, as every $ form is.
    [Fact]
    public async Task Time_is_a_Date_with_no_date_part()
    {
        await Run("""
            Dim t As Variant
            t = Time
            Debug.Print TypeName(Time) & " " & VarType(t) & " " & TypeName(Time())
            Debug.Print (Int(CDbl(t)) = 0) & " " & (CDbl(t) < 1)
            Debug.Print Year(t) & " " & Month(t) & " " & Day(t)
            """);
        AssertDebugLog(["Date 7 Date", "True True", "1899 12 30"]);
    }
}
