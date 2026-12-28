using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class WindowsNumberLocaleTests : BaseVBTestFixture
{
    // VB6 SP6 native and p-code measurements: issue #7648, measuring PR #7659.
    public static TheoryData<string, string, object?> MeasuredNumbers
    {
        get
        {
            var rows = new TheoryData<string, string, object?>();
            void Add(string expression, object? arabic, object? persian, object? swedish)
            {
                rows.Add("ar-SA", expression, arabic);
                rows.Add("fa-IR", expression, persian);
                rows.Add("sv-SE", expression, swedish);
            }

            Add("CStr(1.5)", "1.5", "1/5", "1,5");
            Add("CStr(-1.5)", "-1.5", "-1/5", "-1,5");
            Add("""CLng(CDbl("1.5") * 10)""", 15L, null, null);
            Add("""CLng(CDbl("1,5") * 10)""", 150L, 150L, 15L);
            Add("""Format(1234.5, "0.00")""", "1234.50", "1234/50", "1234,50");
            Add("""Format(1234.5, "#,##0.00")""", "1,234.50", "1,234/50", "1\u00a0234,50");
            Add("\"v\" & 2.5", "v2.5", "v2/5", "v2,5");
            Add("CStr(CCur(1.5))", "1.5", "1/5", "1,5");
            Add("""IsNumeric("1.5")""", true, false, false);
            Add("CStr(-1)", "-1", "-1", "-1");
            Add("""CLng(CDbl("-1"))""", -1L, -1L, -1L);
            Add("""CInt("-1")""", (short)-1, (short)-1, (short)-1);
            Add("""CLng(Val("1.5") * 10)""", 15L, 15L, 15L);
            Add("Str(1.5)", " 1.5", " 1.5", " 1.5");
            return rows;
        }
    }

    [Theory]
    [MemberData(nameof(MeasuredNumbers))]
    public async Task Numbers_follow_the_measured_Windows_separators(string name, string expression, object? expected)
    {
        var culture = new CultureInfo(name, false);
        // Seed the ICU separators from #7648 so the fixture also exercises the mismatch on Windows.
        var (decimalSeparator, groupSeparator) = name switch
        {
            "ar-SA" => (".", ","),
            "fa-IR" => ("/", ","),
            _ => (",", "\u00a0"),
        };
        culture.NumberFormat.NumberDecimalSeparator = name == "sv-SE" ? "," : "\u066b";
        culture.NumberFormat.NumberGroupSeparator = name == "sv-SE" ? "\u00a0" : "\u066c";
        using var locale = VbLocale.Use(culture, "", (_, type) => type switch
        {
            0x8000000e => decimalSeparator,
            0x8000000f => groupSeparator,
            _ => null,   // the separators alone, without the settings for money and figures
        });

        await CheckExpression(expression, expected);
    }

    [Theory]
    [InlineData("ar-sa", true, ".", ",", true)]
    [InlineData("ar-SA", false, ".", "\u066c", false)]
    [InlineData("en-US", true, "\u066b", ",", false)]
    public void A_separator_difference_alone_adapts_the_culture_and_only_matching_overrides_apply(
        string userName, bool useUserOverride, string decimalSeparator, string groupSeparator, bool readsOverride)
    {
        var culture = new CultureInfo("ar-SA", useUserOverride)
        {
            DateTimeFormat = (DateTimeFormatInfo)CultureInfo.InvariantCulture.DateTimeFormat.Clone(),
        };
        culture.NumberFormat.NumberDecimalSeparator = "\u066b";
        culture.NumberFormat.NumberGroupSeparator = "\u066c";
        culture.NumberFormat.NegativeSign = "-";
        culture.NumberFormat.PositiveSign = "+";
        var flags = readsOverride ? 0u : 0x80000000u;
        using var locale = VbLocale.Use(culture, userName, (name, type) =>
        {
            name.Should().Be("ar-SA");
            return (type ^ flags) switch
            {
                0x0e => decimalSeparator,
                0x0f => groupSeparator,
                _ => null,   // the separators alone, without the settings for money and figures
            };
        });

        VbLocale.Current.NumberFormat.NumberDecimalSeparator.Should().Be(decimalSeparator);
        VbLocale.Current.NumberFormat.NumberGroupSeparator.Should().Be(groupSeparator);
        culture.NumberFormat.NumberDecimalSeparator.Should().Be("\u066b");
        culture.NumberFormat.NumberGroupSeparator.Should().Be("\u066c");
    }

    [WindowsOnlyFact]
    public async Task Arabic_numbers_use_live_Windows_locale_data()
    {
        using var locale = VbLocale.Use(new CultureInfo("ar-SA", useUserOverride: false));
        await CheckExpression("CStr(1.5)", "1.5");
        await CheckExpression("""CLng(CDbl("1.5") * 10)""", 15L);
        await CheckExpression("""Format(1234.5, "#,##0.00")""", "1,234.50");
    }

    [WindowsOnlyFact]
    public async Task Persian_numbers_use_live_Windows_locale_data()
    {
        using var locale = VbLocale.Use(new CultureInfo("fa-IR", useUserOverride: false));
        await CheckExpression("CStr(1.5)", "1/5");
        await CheckExpression("""CLng(CDbl("1.5") * 10)""", null);
        await CheckExpression("""Format(1234.5, "#,##0.00")""", "1,234/50");
    }

    private async Task CheckExpression(string expression, object? expected)
    {
        debug.Clear();
        await Run($"""
            On Error Resume Next
            Dim result
            result = {expression}
            Debug.Print Err.Number
            Debug.Print result
            """);

        // Typed, so a Long where VB6 gives an Integer fails too.
        AssertDebugLog([new Vb6Value(expected is null ? 13L : 0L), Typed(expected)]);
    }

    private static Vb6Value Typed(object? expected) => expected switch
    {
        null => Vb6Value.Variant,
        string text => new Vb6Value(text),
        long number => new Vb6Value(number),
        short number => new Vb6Value((int)number),
        bool flag => new Vb6Value(flag),
        _ => throw new ArgumentOutOfRangeException(nameof(expected), expected, "no VB6 type for this expectation"),
    };
}
