using System;
using System.Globalization;
using System.Threading.Tasks;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class NumericFormatFunctionsTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("FormatNumber(1234.5678)", "1,234.57", 0)]
    [InlineData("FormatNumber(-1234.5678)", "-1,234.57", 0)]
    [InlineData("FormatNumber(0.5)", "0.50", 0)]
    [InlineData("FormatNumber(-0.5)", "-0.50", 0)]
    [InlineData("FormatNumber(0)", "0.00", 0)]
    [InlineData("FormatNumber(1E+20)", "100,000,000,000,000,000,000.00", 0)]
    [InlineData("FormatNumber(\"123.4\")", "123.40", 0)]
    [InlineData("FormatNumber(Null)", "", 0)]
    [InlineData("FormatNumber(Empty)", "", 0)]
    [InlineData("FormatNumber(True)", "-1.00", 0)]
    [InlineData("FormatNumber(CDec(\"1234.5\"))", "1,234.50", 0)]
    [InlineData("FormatNumber(0.005)", "0.01", 0)]
    [InlineData("FormatNumber(0.015)", "0.02", 0)]
    [InlineData("FormatNumber(0.025)", "0.03", 0)]
    [InlineData("FormatNumber(2.5, 0)", "3", 0)]
    [InlineData("FormatNumber(3.5, 0)", "4", 0)]
    [InlineData("FormatNumber(1234567.891)", "1,234,567.89", 0)]
    [InlineData("FormatNumber(\"abc\")", "", 13)]
    [InlineData("FormatNumber(CCur(12.345))", "12.35", 0)]
    [InlineData("FormatNumber(#2026-10-28#)", "46,323.00", 0)]
    [InlineData("FormatNumber(1234.5678, 0)", "1,235", 0)]
    [InlineData("FormatNumber(1234.5678, 3)", "1,234.568", 0)]
    [InlineData("FormatNumber(1234.5678, -1)", "1,234.57", 0)]
    [InlineData("FormatNumber(1234.5678, 2.6)", "1,234.568", 0)]
    [InlineData("FormatNumber(1234.5678, 99)", "1,234.567800000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000", 0)]
    [InlineData("FormatNumber(1234.5678, -2)", "", 5)]
    [InlineData("FormatNumber(1234.5678, 256)", "1,235.", 0)]
    [InlineData("FormatNumber(1234.5678, Null)", "", 94)]
    [InlineData("FormatNumber(0.5, , vbTrue)", "0.50", 0)]
    [InlineData("FormatNumber(0.5, , vbFalse)", ".50", 0)]
    [InlineData("FormatNumber(0.5, , vbUseDefault)", "0.50", 0)]
    [InlineData("FormatNumber(0.5, , 5)", "", 5)]
    [InlineData("FormatNumber(-1234.5, , , vbTrue)", "(1,234.50)", 0)]
    [InlineData("FormatNumber(-1234.5, , , vbFalse)", "-1,234.50", 0)]
    [InlineData("FormatNumber(1234.5, , , , vbFalse)", "1234.50", 0)]
    [InlineData("FormatNumber(1234.5, , , , vbTrue)", "1,234.50", 0)]
    [InlineData("FormatNumber(-0.5, 2, vbFalse, vbTrue, vbFalse)", "(.50)", 0)]
    [InlineData("FormatCurrency(1234.5678)", "£1,234.57", 0)]
    [InlineData("FormatCurrency(-1234.5678)", "-£1,234.57", 0)]
    [InlineData("FormatCurrency(0.5)", "£0.50", 0)]
    [InlineData("FormatCurrency(-0.5)", "-£0.50", 0)]
    [InlineData("FormatCurrency(0)", "£0.00", 0)]
    [InlineData("FormatCurrency(1E+20)", "£100,000,000,000,000,000,000.00", 0)]
    [InlineData("FormatCurrency(\"123.4\")", "£123.40", 0)]
    [InlineData("FormatCurrency(Null)", "", 0)]
    [InlineData("FormatCurrency(Empty)", "", 0)]
    [InlineData("FormatCurrency(True)", "-£1.00", 0)]
    [InlineData("FormatCurrency(CDec(\"1234.5\"))", "£1,234.50", 0)]
    [InlineData("FormatCurrency(0.005)", "£0.01", 0)]
    [InlineData("FormatCurrency(0.015)", "£0.02", 0)]
    [InlineData("FormatCurrency(0.025)", "£0.03", 0)]
    [InlineData("FormatCurrency(2.5, 0)", "£3", 0)]
    [InlineData("FormatCurrency(3.5, 0)", "£4", 0)]
    [InlineData("FormatCurrency(1234567.891)", "£1,234,567.89", 0)]
    [InlineData("FormatCurrency(\"abc\")", "", 13)]
    [InlineData("FormatCurrency(CCur(12.345))", "£12.35", 0)]
    [InlineData("FormatCurrency(#2026-10-28#)", "£46,323.00", 0)]
    [InlineData("FormatCurrency(1234.5678, 0)", "£1,235", 0)]
    [InlineData("FormatCurrency(1234.5678, 3)", "£1,234.568", 0)]
    [InlineData("FormatCurrency(1234.5678, -1)", "£1,234.57", 0)]
    [InlineData("FormatCurrency(1234.5678, 2.6)", "£1,234.568", 0)]
    [InlineData("FormatCurrency(1234.5678, 99)", "£1,234.567800000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000", 0)]
    [InlineData("FormatCurrency(1234.5678, -2)", "", 5)]
    [InlineData("FormatCurrency(1234.5678, 256)", "", 5)]
    [InlineData("FormatCurrency(1234.5678, Null)", "", 94)]
    [InlineData("FormatCurrency(0.5, , vbTrue)", "£0.50", 0)]
    [InlineData("FormatCurrency(0.5, , vbFalse)", "£.50", 0)]
    [InlineData("FormatCurrency(0.5, , vbUseDefault)", "£0.50", 0)]
    [InlineData("FormatCurrency(0.5, , 5)", "", 5)]
    [InlineData("FormatCurrency(-1234.5, , , vbTrue)", "(£1,234.50)", 0)]
    [InlineData("FormatCurrency(-1234.5, , , vbFalse)", "-£1,234.50", 0)]
    [InlineData("FormatCurrency(1234.5, , , , vbFalse)", "£1234.50", 0)]
    [InlineData("FormatCurrency(1234.5, , , , vbTrue)", "£1,234.50", 0)]
    [InlineData("FormatCurrency(-0.5, 2, vbFalse, vbTrue, vbFalse)", "(£.50)", 0)]
    [InlineData("FormatPercent(1234.5678)", "123,456.78%", 0)]
    [InlineData("FormatPercent(-1234.5678)", "-123,456.78%", 0)]
    [InlineData("FormatPercent(0.5)", "50.00%", 0)]
    [InlineData("FormatPercent(-0.5)", "-50.00%", 0)]
    [InlineData("FormatPercent(0)", "0.00%", 0)]
    [InlineData("FormatPercent(1E+20)", "10,000,000,000,000,000,000,000.00%", 0)]
    [InlineData("FormatPercent(\"123.4\")", "12,340.00%", 0)]
    [InlineData("FormatPercent(Null)", "", 0)]
    [InlineData("FormatPercent(Empty)", "", 0)]
    [InlineData("FormatPercent(True)", "-100.00%", 0)]
    [InlineData("FormatPercent(CDec(\"1234.5\"))", "123,450.00%", 0)]
    [InlineData("FormatPercent(0.005)", "0.50%", 0)]
    [InlineData("FormatPercent(0.015)", "1.50%", 0)]
    [InlineData("FormatPercent(0.025)", "2.50%", 0)]
    [InlineData("FormatPercent(2.5, 0)", "250%", 0)]
    [InlineData("FormatPercent(3.5, 0)", "350%", 0)]
    [InlineData("FormatPercent(1234567.891)", "123,456,789.10%", 0)]
    [InlineData("FormatPercent(\"abc\")", "", 13)]
    [InlineData("FormatPercent(CCur(12.345))", "1,234.50%", 0)]
    [InlineData("FormatPercent(#2026-10-28#)", "4,632,300.00%", 0)]
    [InlineData("FormatPercent(1234.5678, 0)", "123,457%", 0)]
    [InlineData("FormatPercent(1234.5678, 3)", "123,456.780%", 0)]
    [InlineData("FormatPercent(1234.5678, -1)", "123,456.78%", 0)]
    [InlineData("FormatPercent(1234.5678, 2.6)", "123,456.780%", 0)]
    [InlineData("FormatPercent(1234.5678, 99)", "123,456.780000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000%", 0)]
    [InlineData("FormatPercent(1234.5678, -2)", "", 5)]
    [InlineData("FormatPercent(1234.5678, 256)", "123,457.%", 0)]
    [InlineData("FormatPercent(1234.5678, Null)", "", 94)]
    [InlineData("FormatPercent(0.5, , vbTrue)", "50.00%", 0)]
    [InlineData("FormatPercent(0.5, , vbFalse)", "50.00%", 0)]
    [InlineData("FormatPercent(0.5, , vbUseDefault)", "50.00%", 0)]
    [InlineData("FormatPercent(0.5, , 5)", "", 5)]
    [InlineData("FormatPercent(-1234.5, , , vbTrue)", "(123,450.00%)", 0)]
    [InlineData("FormatPercent(-1234.5, , , vbFalse)", "-123,450.00%", 0)]
    [InlineData("FormatPercent(1234.5, , , , vbFalse)", "123450.00%", 0)]
    [InlineData("FormatPercent(1234.5, , , , vbTrue)", "123,450.00%", 0)]
    [InlineData("FormatPercent(-0.5, 2, vbFalse, vbTrue, vbFalse)", "(50.00%)", 0)]
    public async Task MeasuredRow(string expression, string expected, int error)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($"On Error Resume Next\nDim result As Variant\nresult = {expression}\nDebug.Print Err.Number\nIf Err.Number = 0 Then\nDebug.Print result\nDebug.Print TypeName(result)\nEnd If\n");
        if (error == 0)
            AssertDebugLog([new Vb6Value(0L), new Vb6Value(expected), new Vb6Value("String")]);
        else
            AssertDebugLog([new Vb6Value((long)error)]);
    }

    [Theory]
    [InlineData("FormatNumber")]
    [InlineData("FormatCurrency")]
    [InlineData("FormatPercent")]
    // Named and positional twins agree, measured in #4145.
    public async Task NamedExpressionWithOptionalsOmittedEqualsPositional(string function)
    {
        await Run($"Debug.Print {function}(Expression:=1)\nDebug.Print {function}(1)\n");
        debug.Should().HaveCount(2);
        debug[0].Should().Be(debug[1]);
    }

    // VB6 SP6, native and p-code, 2026-12-23 (#8138): up to 255 digits, though a value has only so many of its own.
    [Theory]
    [InlineData("FormatNumber", "1.0000", 102, 257)]
    [InlineData("FormatCurrency", "£1.000", 103, 258)]
    [InlineData("FormatPercent", "100.00", 105, 260)]
    public async Task Digits_go_up_to_255(string function, string start, int with100, int with255)
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            await Run($"Debug.Print Left({function}(1, 100), 6)\nDebug.Print Len({function}(1, 100))\nDebug.Print Len({function}(1, 255))\n");
        AssertDebugLog([new Vb6Value(start), new Vb6Value((long)with100), new Vb6Value((long)with255)]);
    }

    [Theory]
    [InlineData("FormatNumber()")]
    [InlineData("FormatCurrency()")]
    [InlineData("FormatPercent()")]
    [InlineData("FormatNumber(, 2)")]
    [InlineData("FormatCurrency(, 2)")]
    [InlineData("FormatPercent(, 2)")]
    [InlineData("FormatNumber(1, 2, 0, 0, 0, 0)")]
    [InlineData("FormatCurrency(1, 2, 0, 0, 0, 0)")]
    [InlineData("FormatPercent(1, 2, 0, 0, 0, 0)")]
    public async Task UnmeasuredArgumentListsRefuse(string expression)
    {
        Func<Task> run = () => Run($"Debug.Print {expression}\n");
        await run.Should().ThrowAsync<NotImplementedException>();
    }


    // The same runs: fewer digits than -1, and a tristate that isn't 0, -1 or -2.
    [Theory]
    [InlineData("FormatNumber(1, -2)")]
    [InlineData("FormatNumber(1, -3)")]
    [InlineData("FormatNumber(1, , 1)")]
    [InlineData("FormatNumber(1, , 2)")]
    [InlineData("FormatNumber(1, , -3)")]
    [InlineData("FormatNumber(1, , , 2)")]
    [InlineData("FormatNumber(1, , , -3)")]
    [InlineData("FormatNumber(1, , , , 2)")]
    [InlineData("FormatNumber(1, , , , -3)")]
    [InlineData("FormatCurrency(1, -2)")]
    [InlineData("FormatCurrency(1, -3)")]
    [InlineData("FormatCurrency(1, , 1)")]
    [InlineData("FormatCurrency(1, , 2)")]
    [InlineData("FormatCurrency(1, , -3)")]
    [InlineData("FormatCurrency(1, , , 2)")]
    [InlineData("FormatCurrency(1, , , -3)")]
    [InlineData("FormatCurrency(1, , , , 2)")]
    [InlineData("FormatCurrency(1, , , , -3)")]
    [InlineData("FormatPercent(1, -2)")]
    [InlineData("FormatPercent(1, -3)")]
    [InlineData("FormatPercent(1, , 1)")]
    [InlineData("FormatPercent(1, , 2)")]
    [InlineData("FormatPercent(1, , -3)")]
    [InlineData("FormatPercent(1, , , 2)")]
    [InlineData("FormatPercent(1, , , -3)")]
    [InlineData("FormatPercent(1, , , , 2)")]
    [InlineData("FormatPercent(1, , , , -3)")]
    public async Task An_option_out_of_range_is_5(string expression)
    {
        await Run($"Dim r\nOn Error Resume Next\nr = {expression}\nDebug.Print Err.Number\n");
        AssertDebugLog([new Vb6Value(5L)]);
    }

}
