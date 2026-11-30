using System;
using System.Globalization;
using System.Threading.Tasks;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Phase 2.5 — Date / Currency / Variant runtime semantics. Every expectation was verified against vb6.exe:
/// Date literals + arithmetic (Date+n -> Date, Date-Date -> Double); Currency dominates Double for + and -
/// (10@ + 1.5 -> Currency) with 4-dp banker's rounding and Overflow (Err 6); Empty/Null concatenate as "".
/// </summary>
public class DateCurrencyVariantTests : BaseVBTestFixture
{
    // ----- Date -----

    [Fact]
    public async Task DateLiteral_ParsesInvariantUsFormat()
    {
        await Run("Debug.Print #1/1/2000#\n");
        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(new DateTime(2000, 1, 1)))]);
    }

    // #5877, oracle PR #5878: vb6.exe treats #31-12-1999# as equal to #12/31/1999#.
    [Fact]
    public async Task DateLiteral_ParsesDayFirstWhenMonthIsImpossible()
    {
        await Run("""
            x = #31-12-1999#
            Debug.Print Month(#31-12-1999#), Day(#31-12-1999#)
            """);

        AssertDebugLog([12, 31]);
    }

    // #5877 keeps HexIDE's existing reading of the 1/2 and 1-2 forms. VB6's reading of those forms is unmeasured.
    // Oracle PR #5882 measured both 05/06 and 05-06 as 6 May under en-GB.
    [Theory]
    [InlineData("#1/2/1999#", 1, 2)]
    [InlineData("#1-2-1999#", 1, 2)]
    [InlineData("#05-06-1999#", 5, 6)]
    [InlineData("#05/06/1999#", 5, 6)]
    public async Task DateLiteral_KeepsMonthFirstWhenBothOrdersArePossible(string literal, int month, int day)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($"Debug.Print {literal}\n");

        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(new DateTime(1999, month, day)))]);
    }

    // #5877, oracle PR #5882: vb6.exe reads 0099 as 1999 in a date assignment.
    [Fact]
    public async Task DateLiteral_YearBelow100UsesTheTwoDigitWindow()
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run("""
            Dim d As Date
            d = #1/1/0099#
            Debug.Print d
            """);

        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(new DateTime(1999, 1, 1)))]);
    }

    // #5877, oracle PR #5882: vb6.exe reports "Syntax error" for #31/2/1999# in code.
    [Theory]
    [InlineData("#31-2-1999#")]
    [InlineData("#31/2/1999#")]
    public async Task DateLiteral_InvalidDateReportsACompileError(string literal)
    {
        var run = () => Run($"Debug.Print {literal}\n");

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Syntax error");
    }

    [Fact]
    public async Task DatePlusNumber_IsDate()
    {
        await Run("Debug.Print #1/1/2000# + 31\n");
        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(new DateTime(2000, 2, 1)))]);
    }

    [Fact]
    public async Task DateMinusNumber_IsDate()
    {
        await Run("Debug.Print #1/1/2000# - 1\n");
        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(new DateTime(1999, 12, 31)))]);
    }

    [Fact]
    public async Task DateMinusDate_IsDoubleDayDifference()
    {
        await Run("Debug.Print #1/10/2000# - #1/1/2000#\n");
        AssertDebugLog([new Vb6Value(9.0)]);
    }

    // #5969, a-date-outside-the-date-range.md, "Date arithmetic across the edges" (oracle PR #5970).
    [Theory]
    [InlineData("#12/31/9999#", "x = v + 1", 5L, 2958466.0)]
    [InlineData("#12/31/9999#", "x = 1 + v", 5L, 2958466.0)]
    [InlineData("#12/31/9999#", "v = v + 1: x = v", 5L, 2958466.0)]
    [InlineData("#1/1/100#", "x = v - 1", 5L, -657435.0)]
    [InlineData("#12/31/9999#", "x = v + v", 5L, 5916930.0)]
    [InlineData("#12/31/9999#", "x = v + 0.5", 7L, 2958465.5)]
    public async Task VariantDateArithmetic_WidensOnlyPastTheDateRange(string date, string statement, long type, double serial)
    {
        await Run($"""
            Dim v As Variant, x As Variant
            v = {date}
            {statement}
            Debug.Print VarType(x), CDbl(x)
            """);

        AssertDebugLog([new Vb6Value(type), new Vb6Value(serial)]);
    }

    // #5969, a-date-outside-the-date-range.md (oracle PR #5970). Also isolate the store from the addition.
    [Theory]
    [InlineData("v + 1")]
    [InlineData("2958466#")]
    public async Task OutOfRangeVariantDoubleStoredInDate_RaisesTypeMismatch(string expression)
    {
        await Run($"""
            Dim v As Variant, x As Variant, d As Date
            v = #12/31/9999#
            x = {expression}
            On Error Resume Next
            d = x
            Debug.Print Err.Number
            """);

        AssertDebugLog([new Vb6Value(13L)]);
    }

    // #5969, a-date-outside-the-date-range.md (oracle PR #5970). The two number-first additions deliberately
    // keep HexIDE's Overflow instead of producing a Date whose serial is out of range.
    [Theory]
    [InlineData("#12/31/9999# + 1")]
    [InlineData("#12/31/9999# + 1#")]
    [InlineData("#1/1/100# - 1")]
    [InlineData("d + 1")]
    [InlineData("d + n")]
    [InlineData("lo - 1")]
    [InlineData("#12/31/9999# + #12/31/9999#")]
    [InlineData("1 + #12/31/9999#")]
    [InlineData("1 + d")]
    public async Task TypedDateArithmeticPastTheDateRange_RaisesOverflow(string expression)
    {
        await Run($"""
            Dim d As Date, lo As Date, n As Integer, x As Variant
            d = #12/31/9999#
            lo = #1/1/100#
            n = 1
            On Error Resume Next
            x = {expression}
            Debug.Print Err.Number
            """);

        AssertDebugLog([new Vb6Value(6L)]);
    }

    [Fact]
    public async Task DateComparison_IsBoolean()
    {
        await Run("Debug.Print #1/1/2001# > #1/1/2000#\n");
        AssertDebugLog([new Vb6Value(true)]);
    }

    // ----- Currency -----

    [Fact]
    public async Task CurrencyPlusLong_IsCurrency()
    {
        await Run("Debug.Print 10@ + 5\n");
        AssertDebugLog([Vb6Value.NewCurrency(15m)]);
    }

    [Fact]
    public async Task CurrencyPlusDouble_IsCurrency_NotDouble()
    {
        // The surprise verified against vb6.exe: Currency dominates Double in + and - (the multiplication table differs, #230).
        await Run("Debug.Print 10@ + 1.5\n");
        AssertDebugLog([Vb6Value.NewCurrency(11.5m)]);
    }

    [Fact]
    public async Task CurrencyTimesInteger_IsCurrency()
    {
        await Run("Debug.Print 10@ * 3\n");
        AssertDebugLog([Vb6Value.NewCurrency(30m)]);
    }

    [Fact]
    public async Task CurrencyDivided_IsDouble()
    {
        await Run("Debug.Print 10@ / 4\n");
        AssertDebugLog([new Vb6Value(2.5)]);
    }

    [Fact]
    public async Task CurrencyLiteral_RoundsToFourDp_BankersEven()
    {
        await Run("Debug.Print 1.23455@\nDebug.Print 1.23445@\n");
        AssertDebugLog([Vb6Value.NewCurrency(1.2346m), Vb6Value.NewCurrency(1.2344m)]);
    }

    [Fact]
    public async Task CurrencyOverflow_RaisesErr6()
    {
        Func<Task> act = () => Run("Debug.Print 900000000000000@ + 100000000000000@\n");
        (await act.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(6);
    }

    // ----- Variant: Empty / Null -----

    [Fact]
    public async Task EmptyConcatenatesAsEmptyString()
    {
        await Run("Dim v\nDebug.Print v & \"x\"\n");   // Empty & "x" -> "x" (previously NPE'd)
        AssertDebugLog([new Vb6Value("x")]);
    }

    [Fact]
    public async Task EmptyActsAsZeroInArithmetic()
    {
        await Run("Dim v\nDebug.Print v + 5\n");
        AssertDebugLog([new Vb6Value(5)]);            // Integer 5
    }

    [Fact]
    public async Task NullPropagatesThroughArithmetic()
    {
        await Run("Debug.Print Null + 1\n");
        AssertDebugLog([Vb6Value.Null]);
    }

    [Fact]
    public async Task NullConcatenatesAsEmptyString()
    {
        await Run("Debug.Print Null & \"x\"\n");
        AssertDebugLog([new Vb6Value("x")]);
    }
}
