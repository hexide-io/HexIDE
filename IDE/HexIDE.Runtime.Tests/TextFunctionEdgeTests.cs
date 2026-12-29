using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>String$</c>, <c>Val</c>, <c>Format$</c> and hexadecimal texts at their edges, as VB6 SP6 answered in p-code on 2026-12-28 (docs/vb6-fidelity-oracle/string-val-and-format-at-the-edges.md).
/// </summary>
public class TextFunctionEdgeTests : BaseVBTestFixture
{
    private async Task<string> Answer(string expression)
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            await Run($"Dim r As Variant\nOn Error Resume Next\nr = {expression}\nDebug.Print IIf(Err.Number = 0, CStr(r), \"E\" & Err.Number)");
        var answer = debug.Single().Value!.ToString()!;
        debug.Clear();
        return answer;
    }

    // The code is one of Chr's: 149 is a bullet, and not a control character.
    [Fact]
    public async Task String_repeats_the_character_that_Chr_gives()
    {
        await Run("Dim c As Long\nFor c = 0 To 255\nIf String$(3, c) <> Chr$(c) & Chr$(c) & Chr$(c) Then Debug.Print c\nNext\nDebug.Print AscW(String$(3, 149)), Len(String$(3, 149))\n"
            + "Debug.Print AscW(String$(2, -1)), AscW(String$(2, 257)), AscW(String$(2, 405))");
        debug.Select(line => line.Value!.ToString()).Should().Equal("8226", "3", "255", "1", "8226");
    }

    [Theory]
    [InlineData("Val(\"12\" & ChrW$(&HFF13))", "12")]
    [InlineData("Val(\"12\" & ChrW$(&H663))", "12")]
    [InlineData("Val(\"12\" & ChrW$(&H969))", "12")]
    [InlineData("Val(ChrW$(&HFF13))", "0")]
    [InlineData("Val(\"1.\" & ChrW$(&HFF13))", "1")]
    [InlineData("Val(\"1E\" & ChrW$(&HFF13))", "1")]
    [InlineData("Val(\"1E1\" & ChrW$(&HFF13))", "10")]
    [InlineData("Val(\"&H1\" & ChrW$(&HFF13))", "1")]
    [InlineData("Val(\"1\" & ChrW$(&HFF12) & \"3\")", "1")]
    [InlineData("CDbl(\"12\" & ChrW$(&HFF13))", "E13")]
    [InlineData("IsNumeric(\"12\" & ChrW$(&HFF13))", "False")]
    public async Task Another_scripts_digit_is_none(string expression, string expected) => (await Answer(expression)).Should().Be(expected);

    [Theory]
    [InlineData("CLng(\"&H0x10\")", "E13")]
    [InlineData("CLng(\"&H 10\")", "E13")]
    [InlineData("CLng(\"&H+1\")", "E13")]
    [InlineData("IsNumeric(\"&H0x10\")", "False")]
    [InlineData("Val(\"&H0x10\")", "0")]
    [InlineData("CLng(\"&H10\")", "16")]
    public async Task Only_digits_stand_behind_an_H(string expression, string expected) => (await Answer(expression)).Should().Be(expected);

    [Theory]
    [InlineData(0xB5, 0xB5)]
    [InlineData(0xFF, 0x178)]
    [InlineData(0xDF, 0xDF)]
    public async Task Format_makes_capitals_as_UCase_does(int letter, int capital)
    {
        (await Answer($"AscW(Format$(ChrW$({letter}), \">\"))")).Should().Be(capital.ToString(CultureInfo.InvariantCulture));
        (await Answer($"AscW(UCase$(ChrW$({letter})))")).Should().Be(capital.ToString(CultureInfo.InvariantCulture));
    }

    // They only matter to a date, and are read whatever is formatted.
    [Theory]
    [InlineData("\"x\"", "E13")]
    [InlineData("Null", "E94")]
    [InlineData("9", "E5")]
    [InlineData("-1", "E5")]
    [InlineData("Empty", "")]
    [InlineData("\"2\"", "")]
    public async Task Formats_first_day_and_first_week_are_checked_for_a_number_and_a_text_too(string argument, string expected)
    {
        (await Answer($"Format$(5, \"0\", {argument})")).Should().Be(expected.Length > 0 ? expected : "5");
        (await Answer($"Format$(5, \"0\", 1, {argument})")).Should().Be(expected.Length > 0 ? expected : "5");
        (await Answer($"Format$(\"ab\", \"@\", {argument})")).Should().Be(expected.Length > 0 ? expected : "ab");
    }
}
