using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Text with the settings' currency symbol is a number wherever VB6 reads one (#8231). Measured on vb6.exe SP6, native and p-code
/// alike, on 2026-12-23, with British settings.
/// </summary>
public class CurrencySymbolTests : BaseVBTestFixture
{
    private async Task<string> Log(string code, string culture = "en-GB")
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo(culture));
        await Run(code);
        return string.Join(";", debug.Select(line => line.Value));
    }

    // Every conversion, operator and function given "£5.25": the error, the type and the value.
    [Theory]
    [InlineData("CByte(t)", "0|Byte|5")]
    [InlineData("CInt(t)", "0|Integer|5")]
    [InlineData("CLng(t)", "0|Long|5")]
    [InlineData("CSng(t)", "0|Single|5.25")]
    [InlineData("CDbl(t)", "0|Double|5.25")]
    [InlineData("CCur(t)", "0|Currency|5.25")]
    [InlineData("CDec(t)", "0|Decimal|5.25")]
    [InlineData("CBool(t)", "0|Boolean|True")]
    [InlineData("CDate(t)", "0|Date|04/01/1900 06:00:00")]
    [InlineData("Val(t)", "0|Double|0")]
    [InlineData("IsNumeric(t)", "0|Boolean|True")]
    [InlineData("t * 2", "0|Double|10.5")]
    [InlineData("t + 1", "0|Double|6.25")]
    [InlineData("t - 1", "0|Double|4.25")]
    [InlineData("t / 2", "0|Double|2.625")]
    [InlineData("t \\ 2", "0|Long|2")]
    [InlineData("t Mod 3", "0|Long|2")]
    [InlineData("t ^ 2", "0|Double|27.5625")]
    [InlineData("-t", "0|Double|-5.25")]
    [InlineData("Not t", "0|Long|-6")]
    [InlineData("t And 7", "0|Long|5")]
    [InlineData("t > 3", "0|Boolean|True")]
    [InlineData("t = 5.25", "0|Boolean|True")]
    [InlineData("v = 5.25", "0|Boolean|True")]
    [InlineData("v > 3", "0|Boolean|True")]
    [InlineData("Abs(t)", "0|Double|5.25")]
    [InlineData("Int(t)", "0|Double|5")]
    [InlineData("Fix(t)", "0|Double|5")]
    [InlineData("Sgn(t)", "0|Integer|1")]
    [InlineData("Round(t, 1)", "0|Double|5.2")]
    [InlineData("Sqr(t)", "0|Double|2.29128784747792")]
    [InlineData("Hex$(t)", "0|String|5")]
    [InlineData("String$(t, \"x\")", "0|String|xxxxx")]
    [InlineData("Left$(\"abcdefgh\", t)", "0|String|abcde")]
    [InlineData("Space$(t) & \"|\"", "0|String|     |")]
    [InlineData("Format$(t, \"0.0\")", "0|String|5.3")]
    [InlineData("Choose(t, 1, 2, 3, 4, 5)", "0|Integer|5")]
    [InlineData("DateSerial(2000, t, 1)", "0|Date|01/05/2000")]
    [InlineData("FormatNumber(t)", "0|String|5.25")]
    [InlineData("arr(t)", "0|Long|500")]
    [InlineData("c(t)", "5|String|unset")]
    public async Task An_expression_that_reads_it(string expression, string expected) =>
        (await Log($"""
            Dim t As String, v As Variant, r As Variant, arr(9) As Long, c As New Collection
            arr(5) = 500: c.Add 1
            t = "£5.25": v = t: r = "unset"
            On Error Resume Next
            r = {expression}
            Debug.Print Err.Number & "|" & TypeName(r) & "|" & r
            """)).Should().Be(expected);

    [Theory]
    [InlineData("Byte", "0|5")]
    [InlineData("Integer", "0|5")]
    [InlineData("Long", "0|5")]
    [InlineData("Single", "0|5.25")]
    [InlineData("Double", "0|5.25")]
    [InlineData("Currency", "0|5.25")]
    [InlineData("Boolean", "0|True")]
    [InlineData("Date", "0|04/01/1900 06:00:00")]
    public async Task A_variable_it_is_stored_in(string type, string expected) =>
        (await Log($"""
            Dim x As {type}
            On Error Resume Next
            x = "£5.25"
            Debug.Print Err.Number & "|" & x
            """)).Should().Be(expected);

    // Where the symbol may stand, and what isn't a number. Each as CCur, a store in a Double, and IsNumeric give it.
    [Theory]
    [InlineData("£12.50", "0 12.5|0 12.5|True")]
    [InlineData("12.50£", "0 12.5|0 12.5|True")]
    [InlineData("-£12.50", "0 -12.5|0 -12.5|True")]
    [InlineData("£-12.50", "0 -12.5|0 -12.5|True")]
    [InlineData("£ 12.50", "0 12.5|0 12.5|True")]
    [InlineData("£1,234.5678", "0 1234.5678|0 1234.5678|True")]
    [InlineData("(£5)", "0 -5|0 -5|True")]
    [InlineData("£(5)", "0 -5|0 -5|True")]
    [InlineData("£", "13 0|13 0|False")]
    [InlineData("$5", "13 0|13 0|False")]
    [InlineData("£5E2", "0 500|0 500|True")]
    [InlineData("£&HFF", "13 0|13 0|False")]
    [InlineData(" £7 ", "0 7|0 7|True")]
    [InlineData("?5", "13 0|13 0|False")]
    public async Task Where_the_symbol_stands(string text, string expected) =>
        (await Log($"""
            Dim c As Currency, d As Double, r As String
            On Error Resume Next
            c = CCur("{text}"): r = Err.Number & " " & c: Err.Clear
            d = "{text}": r = r & "|" & Err.Number & " " & d
            Debug.Print r & "|" & IsNumeric("{text}")
            """)).Should().Be(expected);

    // S stands for the symbol. Every arrangement of up to five of S, a sign, a bracket, a space and one 5 that VB6 reads as 5, and
    // as -5. It refuses all the others.
    private const string Five =
        "5| 5|+5|5 |5+|5S|S5|  5| +5| 5 | 5+| 5S| S5|+ 5|+5 |+5S|+S5|5  |5 +|5 S|5+ |5+S|5S |5S+|5SS|S 5|S+5|S5 |S5+|S5S|   5|" +
        "  +5|  5 |  5+|  5S|  S5| + 5| +5 | +5S| +S5| 5  | 5 +| 5 S| 5+ | 5+S| 5S | 5S+| 5SS| S 5| S+5| S5 | S5+| S5S|+  5|" +
        "+ 5 |+ 5S|+ S5|+5  |+5 S|+5S |+5SS|+S 5|+S5 |+S5S|5   |5  +|5  S|5 + |5 +S|5 S |5 S+|5 SS|5+  |5+ S|5+S |5+SS|5S  |" +
        "5S +|5S S|5S+ |5S+S|5SS |5SS+|5SSS|S  5|S +5|S 5 |S 5+|S 5S|S+ 5|S+5 |S+5S|S5  |S5 +|S5 S|S5+ |S5+S|S5S |S5S+|S5SS|" +
        "    5|   +5|   5 |   5+|   5S|   S5|  + 5|  +5 |  +5S|  +S5|  5  |  5 +|  5 S|  5+ |  5+S|  5S |  5S+|  5SS|  S 5|" +
        "  S+5|  S5 |  S5+|  S5S| +  5| + 5 | + 5S| + S5| +5  | +5 S| +5S | +5SS| +S 5| +S5 | +S5S| 5   | 5  +| 5  S| 5 + |" +
        " 5 +S| 5 S | 5 S+| 5 SS| 5+  | 5+ S| 5+S | 5+SS| 5S  | 5S +| 5S S| 5S+ | 5S+S| 5SS | 5SS+| 5SSS| S  5| S +5| S 5 |" +
        " S 5+| S 5S| S+ 5| S+5 | S+5S| S5  | S5 +| S5 S| S5+ | S5+S| S5S | S5S+| S5SS|+   5|+  5 |+  5S|+  S5|+ 5  |+ 5 S|" +
        "+ 5S |+ 5SS|+ S 5|+ S5 |+ S5S|+5   |+5  S|+5 S |+5 SS|+5S  |+5S S|+5SS |+5SSS|+S  5|+S 5 |+S 5S|+S5  |+S5 S|+S5S |" +
        "+S5SS|5    |5   +|5   S|5  + |5  +S|5  S |5  S+|5  SS|5 +  |5 + S|5 +S |5 +SS|5 S  |5 S +|5 S S|5 S+ |5 S+S|5 SS |" +
        "5 SS+|5 SSS|5+   |5+  S|5+ S |5+ SS|5+S  |5+S S|5+SS |5+SSS|5S   |5S  +|5S  S|5S + |5S +S|5S S |5S S+|5S SS|5S+  |" +
        "5S+ S|5S+S |5S+SS|5SS  |5SS +|5SS S|5SS+ |5SS+S|5SSS |5SSS+|5SSSS|S   5|S  +5|S  5 |S  5+|S  5S|S + 5|S +5 |S +5S|" +
        "S 5  |S 5 +|S 5 S|S 5+ |S 5+S|S 5S |S 5S+|S 5SS|S+  5|S+ 5 |S+ 5S|S+5  |S+5 S|S+5S |S+5SS|S5   |S5  +|S5  S|S5 + |" +
        "S5 +S|S5 S |S5 S+|S5 SS|S5+  |S5+ S|S5+S |S5+SS|S5S  |S5S +|S5S S|S5S+ |S5S+S|S5SS |S5SS+|S5SSS";

    private const string MinusFive =
        "-5|5-| -5| 5-|(5)|- 5|-5 |-5S|-S5|5 -|5- |5-S|5S-|S-5|S5-|  -5|  5-| (5)| - 5| -5 | -5S| -S5| 5 -| 5- | 5-S| 5S-| S-5|" +
        " S5-|( 5)|(5 )|(5) |(5)S|(5S)|(S5)|-  5|- 5 |- 5S|- S5|-5  |-5 S|-5S |-5SS|-S 5|-S5 |-S5S|5  -|5 - |5 -S|5 S-|5-  |" +
        "5- S|5-S |5-SS|5S -|5S- |5S-S|5SS-|S -5|S 5-|S(5)|S- 5|S-5 |S-5S|S5 -|S5- |S5-S|S5S-|   -5|   5-|  (5)|  - 5|  -5 |" +
        "  -5S|  -S5|  5 -|  5- |  5-S|  5S-|  S-5|  S5-| ( 5)| (5 )| (5) | (5)S| (5S)| (S5)| -  5| - 5 | - 5S| - S5| -5  |" +
        " -5 S| -5S | -5SS| -S 5| -S5 | -S5S| 5  -| 5 - | 5 -S| 5 S-| 5-  | 5- S| 5-S | 5-SS| 5S -| 5S- | 5S-S| 5SS-| S -5|" +
        " S 5-| S(5)| S- 5| S-5 | S-5S| S5 -| S5- | S5-S| S5S-|(  5)|( 5 )|( 5) |( 5)S|( 5S)|( S5)|(5  )|(5 ) |(5 )S|(5 S)|" +
        "(5)  |(5) S|(5)S |(5)SS|(5S )|(5S) |(5S)S|(5SS)|(S 5)|(S5 )|(S5) |(S5)S|(S5S)|-   5|-  5 |-  5S|-  S5|- 5  |- 5 S|" +
        "- 5S |- 5SS|- S 5|- S5 |- S5S|-5   |-5  S|-5 S |-5 SS|-5S  |-5S S|-5SS |-5SSS|-S  5|-S 5 |-S 5S|-S5  |-S5 S|-S5S |" +
        "-S5SS|5   -|5  - |5  -S|5  S-|5 -  |5 - S|5 -S |5 -SS|5 S -|5 S- |5 S-S|5 SS-|5-   |5-  S|5- S |5- SS|5-S  |5-S S|" +
        "5-SS |5-SSS|5S  -|5S - |5S -S|5S S-|5S-  |5S- S|5S-S |5S-SS|5SS -|5SS- |5SS-S|5SSS-|S  -5|S  5-|S (5)|S - 5|S -5 |" +
        "S -5S|S 5 -|S 5- |S 5-S|S 5S-|S( 5)|S(5 )|S(5) |S(5)S|S(5S)|S-  5|S- 5 |S- 5S|S-5  |S-5 S|S-5S |S-5SS|S5  -|S5 - |" +
        "S5 -S|S5 S-|S5-  |S5- S|S5-S |S5-SS|S5S -|S5S- |S5S-S|S5SS-";

    [Fact]
    public void Every_arrangement_of_up_to_five_characters()
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        var expected = Five.Split('|').ToDictionary(text => text, _ => 5m);
        foreach (var text in MinusFive.Split('|'))
            expected.Add(text, -5m);
        var wrong = new List<string>();
        var count = 0;
        foreach (var text in Arrangements(5).Where(text => text.Count(c => c == '5') == 1))
        {
            count++;
            var value = new Vb6Value(text.Replace("S", "£"));
            decimal? want = expected.TryGetValue(text, out var number) ? number : null;
            if (Read(value, Vb6Value.ValueType.Currency) != want || Read(value, Vb6Value.ValueType.Double) != want
                || VB6BuiltIns.IsNumericValue(value) != want.HasValue)
                wrong.Add(text);
        }
        count.Should().Be(7465);
        wrong.Should().BeEmpty();
    }

    private static IEnumerable<string> Arrangements(int length)
    {
        IEnumerable<string> last = [""];
        for (var i = 0; i < length; i++)
        {
            last = [.. last.SelectMany(start => "S-+() 5".Select(c => start + c))];
            foreach (var text in last)
                yield return text;
        }
    }

    private static decimal? Read(Vb6Value value, Vb6Value.ValueType type)
    {
        try
        {
            // A Double as VB6 writes it, to 15 digits.
            var number = VB6BuiltIns.NarrowNum(value, type).Value;
            return number is double d ? decimal.Parse(d.ToString("G15", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
                : Convert.ToDecimal(number, CultureInfo.InvariantCulture);
        }
        catch (VBRunTimeException error) when (error.Error.ErrNo == 13) { return null; }
    }

    // Round a longer number: an exponent, separators, and what isn't a number.
    [Theory]
    [InlineData("S1,234.5", "0 1234.5|0 1234.5|True")]
    [InlineData("1,234.5S", "0 1234.5|0 1234.5|True")]
    [InlineData("S1,2,3", "0 123|0 123|True")]
    [InlineData("S1.5", "0 1.5|0 1.5|True")]
    [InlineData("S1.55555", "0 1.5556|0 1.55555|True")]
    [InlineData("S.5", "0 0.5|0 0.5|True")]
    [InlineData("S5.", "0 5|0 5|True")]
    [InlineData("S,5", "13 0|13 0|False")]
    [InlineData("S5,", "0 5|0 5|True")]
    [InlineData("S5E2", "0 500|0 500|True")]
    [InlineData("S5D2", "0 500|0 500|True")]
    [InlineData("5E2S", "0 500|0 500|True")]
    [InlineData("5D2S", "0 500|0 500|True")]
    [InlineData("5SE2", "13 0|13 0|False")]
    [InlineData("S5E+2", "0 500|0 500|True")]
    [InlineData("S5-E2", "13 0|13 0|False")]
    [InlineData("1S5", "13 0|13 0|False")]
    [InlineData("1S,234", "13 0|13 0|False")]
    [InlineData("S1.S5", "13 0|13 0|False")]
    [InlineData("SS", "13 0|13 0|False")]
    [InlineData("S", "13 0|13 0|False")]
    [InlineData("S&HFF", "13 0|13 0|False")]
    [InlineData("&HFFS", "13 0|13 0|False")]
    [InlineData("S1 000", "13 0|13 0|False")]
    [InlineData("S5%", "13 0|13 0|False")]
    [InlineData("S1.2.3", "13 0|13 0|False")]
    [InlineData("S1/2/2000", "13 0|13 0|False")]
    [InlineData("S9:30", "13 0|13 0|False")]
    [InlineData("STrue", "13 0|13 0|False")]
    [InlineData("D5", "13 0|13 0|False")]
    [InlineData("E5", "13 0|13 0|False")]
    [InlineData("S1E400", "6 0|6 0|False")]
    [InlineData("s5", "13 0|13 0|False")]
    public async Task Round_a_longer_number(string text, string expected) =>
        (await Log($"""
            Dim t As String, c As Currency, d As Double, r As String
            t = "{text.Replace("S", "£")}"
            On Error Resume Next
            c = CCur(t): r = Err.Number & " " & c: Err.Clear
            d = CDbl(t): Debug.Print r & "|" & Err.Number & " " & d & "|" & IsNumeric(t)
            """)).Should().Be(expected);

    // The settings' own symbol and no other, and both pairs of separators: under fr-CH money has a point where numbers have a comma,
    // and under de-AT money has a point for thousands. What CDbl gives on Windows 10 with its settings for en-US, de-DE, fr-CH and
    // de-AT, or 13. IsNumeric is True where there is a number.
    private const string OtherSettings = """
        [S12.50] => 12.5 | 1250 | 12,5 | 1250
        [S12,50] => 1250 | 12,5 | 12,5 | 12,5
        [12.50S] => 12.5 | 1250 | 12,5 | 1250
        [12,50S] => 1250 | 12,5 | 12,5 | 12,5
        [12,50 S] => 1250 | 12,5 | 12,5 | 12,5
        [12.50 S] => 12.5 | 1250 | 12,5 | 1250
        [-S12.50] => -12.5 | -1250 | -12,5 | -1250
        [-S12,50] => -1250 | -12,5 | -12,5 | -12,5
        [S1.5] => 1.5 | 15 | 1,5 | 15
        [S1,5] => 15 | 1,5 | 1,5 | 1,5
        [1,5S] => 15 | 1,5 | 1,5 | 1,5
        [1.5S] => 1.5 | 15 | 1,5 | 15
        [S1,234.50] => 1234.5 | 1,2345 | 13 | 1,2345
        [S1.234,50] => 1.2345 | 1234,5 | 13 | 1234,5
        [1.234,50 S] => 1.2345 | 1234,5 | 13 | 1234,5
        [1,234.50 S] => 1234.5 | 1,2345 | 13 | 1,2345
        [S1'234.50] => 13 | 13 | 13 | 13
        [S1'234,50] => 13 | 13 | 13 | 13
        [S1 234,50] => 13 | 13 | 1234,5 | 1234,5
        [1.5] => 1.5 | 15 | 1,5 | 15
        [1,5] => 15 | 1,5 | 1,5 | 1,5
        [1.234,5] => 1.2345 | 1234,5 | 13 | 1234,5
        [1,234.5] => 1234.5 | 1,2345 | 13 | 1,2345
        [1'234.5] => 13 | 13 | 13 | 13
        [S5] => 5 | 5 | 5 | 5
        [5S] => 5 | 5 | 5 | 5
        [5 S] => 5 | 5 | 5 | 5
        [(S5)] => -5 | -5 | -5 | -5
        [S5SS] => 5 | 5 | 5 | 5
        [SS5] => 13 | 13 | 13 | 13
        [$5] => 5 | 13 | 13 | 13
        [$12.50] => 12.5 | 13 | 13 | 13
        [12.50$] => 12.5 | 13 | 13 | 13
        [E5] => 13 | 13 | 13 | 13
        [5 E] => 13 | 13 | 13 | 13
        [D5] => 13 | 13 | 13 | 13
        [CHF5] => 13 | 13 | 5 | 13
        [CHF 12.50] => 13 | 13 | 12,5 | 13
        [EUR 5] => 13 | 13 | 13 | 13
        [5 EUR] => 13 | 13 | 13 | 13
        """;

    [Theory]
    [InlineData(0, "$", ".", ",", ".", ",")]
    [InlineData(1, "€", ",", ".", ",", ".")]
    [InlineData(2, "CHF", ",", "\u00A0", ".", "\u00A0")]
    [InlineData(3, "€", ",", "\u00A0", ",", ".")]
    public void Under_other_regional_settings(int column, string symbol, string point, string thousands, string moneyPoint, string moneyThousands) =>
        ReadsEachRow(OtherSettings, column, symbol, point, thousands, moneyPoint, moneyThousands);

    // Settings changed one by one on the same Windows, whose money contradicts its numbers or whose symbol has an exponent's letter in
    // it. S is the symbol, ~ a no-break space, ^ a tab and ` a line break. The columns: British settings; numbers 1.234,5 and money
    // 1,234.5; the other way round; numbers 1 234,5 with a no-break space and money 1,234.5; both 1 234,5; and the symbols E and AED.
    private const string ChangedSettings = """
        [1.5] => 1.5 | 15 | 1.5 | 1,5 | 13 | 1.5 | 1.5
        [1,5] => 15 | 1,5 | 15 | 1,5 | 1,5 | 15 | 15
        [1.50] => 1.5 | 150 | 1.5 | 1,5 | 13 | 1.5 | 1.5
        [1,50] => 150 | 1,5 | 150 | 1,5 | 1,5 | 150 | 150
        [1,234] => 1234 | 1,234 | 1234 | 1,234 | 1,234 | 1234 | 1234
        [1.234] => 1.234 | 1234 | 1.234 | 1,234 | 13 | 1.234 | 1.234
        [1,234.50] => 1234.5 | 1,2345 | 1234.5 | 13 | 13 | 1234.5 | 1234.5
        [1.234,50] => 1.2345 | 1234,5 | 1.2345 | 13 | 13 | 1.2345 | 1.2345
        [1,234,567] => 1234567 | 13 | 1234567 | 13 | 13 | 1234567 | 1234567
        [1.234.567] => 13 | 1234567 | 13 | 13 | 13 | 13 | 13
        [1,234,567.5] => 1234567.5 | 13 | 1234567.5 | 13 | 13 | 1234567.5 | 1234567.5
        [1.234.567,5] => 13 | 1234567,5 | 13 | 13 | 13 | 13 | 13
        [1.5.5] => 13 | 155 | 13 | 13 | 13 | 13 | 13
        [1,5,5] => 155 | 13 | 155 | 13 | 13 | 155 | 155
        [1,5.5] => 15.5 | 1,55 | 15.5 | 13 | 13 | 15.5 | 15.5
        [1.5,5] => 1.55 | 15,5 | 1.55 | 13 | 13 | 1.55 | 1.55
        [12,34.5] => 1234.5 | 12,345 | 1234.5 | 13 | 13 | 1234.5 | 1234.5
        [.5] => 0.5 | 13 | 0.5 | 0,5 | 13 | 0.5 | 0.5
        [,5] => 13 | 0,5 | 13 | 0,5 | 0,5 | 13 | 13
        [5.] => 5 | 5 | 5 | 5 | 13 | 5 | 5
        [5,] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [1.5E1] => 15 | 150 | 15 | 15 | 13 | 15 | 15
        [1,5E1] => 150 | 15 | 150 | 15 | 15 | 150 | 150
        [S1.5] => 1.5 | 15 | 1.5 | 1,5 | 13 | 1.5 | 1.5
        [S1,5] => 15 | 1,5 | 15 | 1,5 | 1,5 | 15 | 15
        [S1.50] => 1.5 | 150 | 1.5 | 1,5 | 13 | 1.5 | 1.5
        [S1,50] => 150 | 1,5 | 150 | 1,5 | 1,5 | 150 | 150
        [S1,234] => 1234 | 1,234 | 1234 | 1,234 | 1,234 | 1234 | 1234
        [S1.234] => 1.234 | 1234 | 1.234 | 1,234 | 13 | 1.234 | 1.234
        [S1,234.50] => 1234.5 | 1,2345 | 1234.5 | 13 | 13 | 1234.5 | 1234.5
        [S1.234,50] => 1.2345 | 1234,5 | 1.2345 | 13 | 13 | 1.2345 | 1.2345
        [S1,234,567] => 1234567 | 13 | 1234567 | 13 | 13 | 1234567 | 1234567
        [S1.234.567] => 13 | 1234567 | 13 | 13 | 13 | 13 | 13
        [S1,234,567.5] => 1234567.5 | 13 | 1234567.5 | 13 | 13 | 1234567.5 | 1234567.5
        [S1.234.567,5] => 13 | 1234567,5 | 13 | 13 | 13 | 13 | 13
        [S1.5.5] => 13 | 155 | 13 | 13 | 13 | 13 | 13
        [S1,5,5] => 155 | 13 | 155 | 13 | 13 | 155 | 155
        [S1,5.5] => 15.5 | 1,55 | 15.5 | 13 | 13 | 15.5 | 15.5
        [S1.5,5] => 1.55 | 15,5 | 1.55 | 13 | 13 | 1.55 | 1.55
        [S12,34.5] => 1234.5 | 12,345 | 1234.5 | 13 | 13 | 1234.5 | 1234.5
        [S.5] => 0.5 | 13 | 0.5 | 0,5 | 13 | 0.5 | 0.5
        [S,5] => 13 | 0,5 | 13 | 0,5 | 0,5 | 13 | 13
        [S5.] => 5 | 5 | 5 | 5 | 13 | 5 | 5
        [S5,] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [S1.5E1] => 15 | 150 | 15 | 15 | 13 | 15 | 15
        [S1,5E1] => 150 | 15 | 150 | 15 | 15 | 150 | 150
        [1.5S] => 1.5 | 15 | 1.5 | 1,5 | 13 | 1.5 | 1.5
        [1,5S] => 15 | 1,5 | 15 | 1,5 | 1,5 | 15 | 15
        [1,234.50S] => 1234.5 | 1,2345 | 1234.5 | 13 | 13 | 1234.5 | 1234.5
        [1.234,50S] => 1.2345 | 1234,5 | 1.2345 | 13 | 13 | 1.2345 | 1.2345
        [1,234S] => 1234 | 1,234 | 1234 | 1,234 | 1,234 | 1234 | 1234
        [1 234] => 13 | 13 | 13 | 1234 | 1234 | 13 | 13
        [1~234] => 13 | 13 | 13 | 1234 | 1234 | 13 | 13
        [1^234] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [1`234] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [1  234] => 13 | 13 | 13 | 1234 | 1234 | 13 | 13
        [1 2 3] => 13 | 13 | 13 | 123 | 123 | 13 | 13
        [S1 234] => 13 | 13 | 13 | 1234 | 1234 | 13 | 13
        [1 234,5] => 13 | 13 | 13 | 1234,5 | 1234,5 | 13 | 13
        [1 234.5] => 13 | 13 | 13 | 1234,5 | 13 | 13 | 13
        [1'234] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [1~~2] => 13 | 13 | 13 | 12 | 12 | 13 | 13
        [5 5] => 13 | 13 | 13 | 55 | 55 | 13 | 13
        [5^] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [^5] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [5`] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [`5] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [5~] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [~5] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [(5^)] => -5 | -5 | -5 | -5 | -5 | -5 | -5
        [5^-] => -5 | -5 | -5 | -5 | -5 | -5 | -5
        [S^5] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [S~5] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [5~S] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [- ~5] => -5 | -5 | -5 | -5 | -5 | -5 | -5
        [1.5 ,] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [5-,] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [(5),] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [5,-] => -5 | -5 | -5 | -5 | -5 | -5 | -5
        [5, ] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [5 ,] => 13 | 13 | 13 | 5 | 5 | 13 | 13
        [5,S] => 5 | 5 | 5 | 5 | 5 | 5 | 5
        [5S,] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [5 ,-] => 13 | 13 | 13 | -5 | -5 | 13 | 13
        [(5,)] => -5 | -5 | -5 | -5 | -5 | -5 | -5
        [(5 ,)] => 13 | 13 | 13 | -5 | -5 | 13 | 13
        [1,,2] => 12 | 13 | 12 | 13 | 13 | 12 | 12
        [1,2,] => 12 | 13 | 12 | 13 | 13 | 12 | 12
        [5,,] => 5 | 13 | 5 | 13 | 13 | 5 | 5
        [5, ,] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [5,-,] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [,,5] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [-,5] => 13 | -0,5 | 13 | -0,5 | -0,5 | 13 | 13
        [, 5] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [5.,] => 5 | 5 | 5 | 13 | 13 | 5 | 5
        [5,.] => 5 | 5 | 5 | 13 | 13 | 5 | 5
        [5E1,] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [5E,1] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [1.,5] => 1.5 | 1,5 | 1.5 | 13 | 13 | 1.5 | 1.5
        [5 , S] => 13 | 13 | 13 | 5 | 5 | 13 | 13
        [5,S,] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [E5] => 13 | 13 | 13 | 13 | 13 | 5 | 13
        [5E] => 13 | 13 | 13 | 13 | 13 | 5 | 13
        [D5] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [5D] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [E5E1] => 13 | 13 | 13 | 13 | 13 | 50 | 13
        [E5E] => 13 | 13 | 13 | 13 | 13 | 5 | 13
        [5E1E] => 13 | 13 | 13 | 13 | 13 | 50 | 13
        [E5D1] => 13 | 13 | 13 | 13 | 13 | 50 | 13
        [D5E] => 13 | 13 | 13 | 13 | 13 | 13 | 13
        [AED5] => 13 | 13 | 13 | 13 | 13 | 13 | 5
        [AED 5] => 13 | 13 | 13 | 13 | 13 | 13 | 5
        [5AED] => 13 | 13 | 13 | 13 | 13 | 13 | 5
        [aed5] => 13 | 13 | 13 | 13 | 13 | 13 | 5
        [AED5D1] => 13 | 13 | 13 | 13 | 13 | 13 | 50
        [AED5E1] => 13 | 13 | 13 | 13 | 13 | 13 | 50
        """;

    [Theory]
    [InlineData(0, "£", ".", ",", ".", ",")]
    [InlineData(1, "£", ",", ".", ".", ",")]
    [InlineData(2, "£", ".", ",", ",", ".")]
    [InlineData(3, "£", ",", "\u00A0", ".", ",")]
    [InlineData(4, "£", ",", "\u00A0", ",", "\u00A0")]
    [InlineData(5, "E", ".", ",", ".", ",")]
    [InlineData(6, "AED", ".", ",", ".", ",")]
    public void Under_settings_that_could_be_read_two_ways(int column, string symbol, string point, string thousands, string moneyPoint, string moneyThousands) =>
        ReadsEachRow(ChangedSettings, column, symbol, point, thousands, moneyPoint, moneyThousands);

    private static void ReadsEachRow(string rows, int column, string symbol, string point, string thousands, string moneyPoint, string moneyThousands)
    {
        // Spelled out, since .NET's own data for a culture moves with the ICU version.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.CurrencySymbol = symbol;
        (culture.NumberFormat.NumberDecimalSeparator, culture.NumberFormat.NumberGroupSeparator) = (point, thousands);
        (culture.NumberFormat.CurrencyDecimalSeparator, culture.NumberFormat.CurrencyGroupSeparator) = (moneyPoint, moneyThousands);
        using var locale = VbLocale.Use(culture);
        foreach (var row in rows.Split('\n', StringSplitOptions.TrimEntries))
        {
            var split = row.LastIndexOf("] => ", StringComparison.Ordinal);
            var (text, result) = (row[1..split], row[(split + 5)..].Split(" | ")[column]);
            var value = new Vb6Value(text.Replace("S", symbol).Replace('~', '\u00A0').Replace('^', '\t').Replace("`", "\r\n"));
            decimal? expected = result == "13" ? null : decimal.Parse(result.Replace(',', '.'), CultureInfo.InvariantCulture);
            Read(value, Vb6Value.ValueType.Double).Should().Be(expected, "of [{0}]", text);
            Read(value, Vb6Value.ValueType.Currency).Should().Be(expected, "of [{0}]", text);
            Read(value, Vb6Value.ValueType.Long).Should().Be(expected is { } number ? decimal.Round(number, 0, MidpointRounding.ToEven) : null, "of [{0}]", text);
            VB6BuiltIns.IsNumericValue(value).Should().Be(expected.HasValue, "of [{0}]", text);
        }
    }

    // VB6 reads text up to its first NUL, here @. What each expression gives, "0" and the value or the error alone. Format's is left out
    // where it gives the text back.
    private static readonly string[] Expressions = ["CDbl(t)", "CCur(t)", "CLng(t)", "IsNumeric(t)", "t * 2", "Format$(t, \"0.00\")", "IsDate(t)", "CDbl(CDate(t))", "CBool(t)"];

    private const string WithNul = """
        [5@] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [1.5@] => 0 1.5 | 0 1.5 | 0 2 | 0 True | 0 3 | 0 1.50 | 0 True | 0 4.51388888888889E-02 | 0 True
        [1.5 @] => 0 1.5 | 0 1.5 | 0 2 | 0 True | 0 3 | 0 1.50 | 0 True | 0 4.51388888888889E-02 | 0 True
        [5@-] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [5@abc] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [5@6] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [@5] => 13 | 13 | 13 | 0 False | 13 |  | 0 False | 13 | 13
        [@] => 13 | 13 | 13 | 0 False | 13 |  | 0 False | 13 | 13
        [ 5 @ ] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [-5@] => 0 -5 | 0 -5 | 0 -5 | 0 True | 0 -10 | 0 -5.00 | 0 False | 0 -5 | 0 True
        [5-@] => 0 -5 | 0 -5 | 0 -5 | 0 True | 0 -10 | 0 -5.00 | 0 False | 0 -5 | 0 True
        [(5)@] => 0 -5 | 0 -5 | 0 -5 | 0 True | 0 -10 | 0 -5.00 | 0 False | 0 -5 | 0 True
        [(5@)] => 13 | 13 | 13 | 0 False | 13 |  | 0 False | 13 | 13
        [S5@] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [5S@] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [5@S] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [1,234@] => 0 1234 | 0 1234 | 0 1234 | 0 True | 0 2468 | 0 1234.00 | 0 True | 0 -608492 | 0 True
        [1E2@] => 0 100 | 0 100 | 0 100 | 0 True | 0 200 | 0 100.00 | 0 False | 0 100 | 0 True
        [1E@2] => 13 | 13 | 13 | 0 False | 13 |  | 0 False | 13 | 13
        [&HFF@] => 0 255 | 0 255 | 0 255 | 0 True | 0 510 | 0 255.00 | 0 False | 0 255 | 0 True
        [&H@FF] => 13 | 13 | 13 | 0 False | 13 |  | 0 False | 13 | 13
        [5@@@] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [5 @ @] => 0 5 | 0 5 | 0 5 | 0 True | 0 10 | 0 5.00 | 0 False | 0 5 | 0 True
        [abc@] => 13 | 13 | 13 | 0 False | 13 |  | 0 False | 13 | 13
        [1.5@.5] => 0 1.5 | 0 1.5 | 0 2 | 0 True | 0 3 | 0 1.50 | 0 True | 0 4.51388888888889E-02 | 0 True
        [True@] => 13 | 13 | 13 | 0 False | 13 | 0 -1.00 | 0 False | 13 | 0 True
        [1/2/2003@] => 13 | 13 | 13 | 0 False | 13 | 0 37653.00 | 0 True | 0 37653 | 13
        [9:30@] => 13 | 13 | 13 | 0 False | 13 | 0 0.40 | 0 True | 0 0.395833333333333 | 13
        """;

    public static TheoryData<string, string> NulRows => new(WithNul.Split('\n', StringSplitOptions.TrimEntries).Select(row =>
        (row[1..row.IndexOf("] => ", StringComparison.Ordinal)], row[(row.IndexOf("] => ", StringComparison.Ordinal) + 5)..])));

    [Theory]
    [MemberData(nameof(NulRows))]
    public async Task Text_with_a_NUL(string text, string expected)
    {
        var results = expected.Split(" | ");
        for (var i = 0; i < Expressions.Length; i++)
        {
            if (results[i].Length == 0) continue;
            debug.Clear();
            (await Log($"""
                Dim t As String, v As Variant
                t = Replace(Replace("{text}", "@", Chr$(0)), "S", Chr$(163))
                On Error Resume Next
                v = {Expressions[i]}
                Debug.Print Err.Number & " " & v
                """)).Trim().Should().Be(results[i], "of {0}", Expressions[i]);
        }
    }

    // Format reads text to a Decimal's 28 places, and beyond them as a Double. L is the pound sign.
    [Theory]
    [InlineData("0.499999999999999999999999999", "0", "0.4999999999999999999999999990", "5.00E-01", "0")]
    [InlineData("L0.499999999999999999999999999", "0", "0.4999999999999999999999999990", "5.00E-01", "0")]
    [InlineData("0.4999999999999999999999999999", "0", "0.4999999999999999999999999999", "5.00E-01", "0")]
    [InlineData("L0.4999999999999999999999999999", "0", "0.4999999999999999999999999999", "5.00E-01", "0")]
    [InlineData("0.49999999999999999999999999999", "1", "0.5000000000000000000000000000", "5.00E-01", "1")]
    [InlineData("L0.49999999999999999999999999999", "1", "0.5000000000000000000000000000", "5.00E-01", "1")]
    [InlineData("0.4999999999999999999999999999999", "1", "0.5000000000000000000000000000", "5.00E-01", "1")]
    [InlineData("L0.4999999999999999999999999999999", "1", "0.5000000000000000000000000000", "5.00E-01", "1")]
    [InlineData("1.0000000000000000000000000001", "1", "1.0000000000000000000000000001", "1.00E+00", "1")]
    [InlineData("1.00000000000000000000000000001", "1", "1.0000000000000000000000000000", "1.00E+00", "1")]
    [InlineData("0.0000000000000000000000000001", "0", "0.0000000000000000000000000001", "1.00E-28", "0")]
    [InlineData("0.00000000000000000000000000001", "0", "0.0000000000000000000000000000", "1.00E-29", "0")]
    [InlineData("0.0000000000000000000000000005", "0", "0.0000000000000000000000000005", "5.00E-28", "0")]
    [InlineData("123456789012345678.5", "123456789012345679", "123456789012345678.5000000000000000000000000000", "1.23E+17", "123,456,789,012,345,679")]
    [InlineData("1234567890123456.4999", "1234567890123456", "1234567890123456.4999000000000000000000000000", "1.23E+15", "1,234,567,890,123,456")]
    [InlineData("-0.4999999999999999999999999999", "0", "-0.4999999999999999999999999999", "-5.00E-01", "0")]
    public async Task Format_of_many_places(string text, string whole, string places, string exponent, string number) =>
        (await Log($"""
            Dim t As String
            t = Replace("{text}", "L", Chr$(163))
            Debug.Print Format$(t, "0") & " " & Format$(t, "0." & String$(28, "0")) & " " & Format$(t, "0.00E+00") & " " & FormatNumber(t, 0)
            """)).Should().Be($"{whole} {places} {exponent} {number}");

    [Fact]
    public async Task A_fixed_length_String_part_filled() =>
        (await Log("""
            Dim f As String * 5
            Mid$(f, 1, 4) = "1.5 "
            Debug.Print Asc(Right$(f, 1)) & " " & CDbl(f) & " " & IsNumeric(f) & " " & Format$(f, "0.00")
            """)).Should().Be("0 1.5 True 1.50");

    // Format reads a String by the same rule, and to a Decimal's digits.
    [Fact]
    public async Task Format_of_text_with_the_symbol() =>
        (await Log("""Debug.Print Format$("£123456789012345.6789£", "0.0000")""")).Should().Be("123456789012345.6789");

    // A Variant that holds the text is compared as a number is.
    [Theory]
    [InlineData("£5", "True True True")]
    [InlineData("£1.5", "False False False")]
    [InlineData("£1/2/2003", "False True False")]
    public async Task A_Variant_compared_with_a_number(string text, string expected) =>
        (await Log($"""
            Dim v As Variant
            v = "{text}"
            Debug.Print (v = 5) & " " & (v > 4) & " " & (5 = v)
            """)).Should().Be(expected);
}
