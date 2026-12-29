using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>What 36,200 small random programs found in functions and operators, issue by issue. Each row is VB6 SP6's own answer, native and p-code alike but where the issue
/// says otherwise, measured on 2026-12-25 under en-GB. A result is its type and its text, a Date its number, and <c>e13</c> error 13.</summary>
public class RandomProgramRowsTests : BaseVBTestFixture
{

    [Theory]
    [InlineData("DateDiff(\"s\", #1/1/1900#, #1/1/2000#)", "Double 3155673600")]
    [InlineData("CLng(DateDiff(\"s\", #1/1/1900#, #1/1/2000#))", "e6")]
    [InlineData("DateDiff(\"s\", #1/19/2038 3:14:08 AM#, #1/1/1970#)", "Long -2147483648")]
    [InlineData("DateDiff(\"s\", #1/1/1970#, #1/19/2038 3:14:08 AM#)", "Double 2147483648")]
    [InlineData("DateDiff(\"n\", #1/1/100#, #1/1/9999#)", "Double 5206370400")]
    public Task DateDiff_past_a_Long_is_a_Double_8761(string expression, string expected) => Gives(expression, expected);

    [Theory]
    [InlineData("Asc(String$(1, 32768))", "e6")]
    [InlineData("Asc(String$(1, 65535))", "e6")]
    [InlineData("Asc(String$(1, 70000))", "e6")]
    [InlineData("Asc(String$(1, -32769))", "e6")]
    [InlineData("Asc(String$(1, True))", "Integer 255")]
    [InlineData("Asc(String$(1, False))", "Integer 0")]
    [InlineData("Asc(String$(1, 32767))", "Integer 255")]
    [InlineData("Asc(String$(1, -1))", "Integer 255")]
    [InlineData("Asc(String$(1, -32768))", "Integer 0")]
    [InlineData("Asc(String$(1, 256))", "Integer 0")]
    [InlineData("String$(1, 65.5)", "String B")]
    [InlineData("String$(1, 66.5)", "String B")]
    [InlineData("String$(1, \"66\")", "String 6")]
    public Task Strings_character_is_an_Integer_8767(string expression, string expected) => Gives(expression, expected);

    [Theory]
    [InlineData("TimeValue(0.5)", "Date 3.47222222222222E-03")]
    [InlineData("TimeValue(12.3)", "Date 0.502083333333333")]
    [InlineData("TimeValue(\"12.3\")", "Date 0.502083333333333")]
    [InlineData("TimeValue(5)", "e13")]
    [InlineData("DateValue(5)", "e13")]
    [InlineData("DateValue(5.5)", "Date 0")]
    [InlineData("DateValue(1.25)", "Date 0")]
    [InlineData("DateValue(True)", "e13")]
    [InlineData("DateValue(CDate(5))", "Date 5")]
    [InlineData("TimeValue(CDate(0.5))", "Date 0.5")]
    public Task DateValue_and_TimeValue_read_a_numbers_text_8749(string expression, string expected) => Gives(expression, expected);

    [Theory]
    [InlineData("Len(i)", "Integer 2")]
    [InlineData("Len(l)", "Integer 4")]
    [InlineData("Len(b)", "Integer 2")]
    [InlineData("Len(y)", "Integer 1")]
    [InlineData("Len(f)", "Integer 4")]
    [InlineData("Len(g)", "Integer 8")]
    [InlineData("Len(c)", "Integer 8")]
    [InlineData("Len(d)", "Integer 8")]
    [InlineData("LenB(i)", "Integer 2")]
    [InlineData("LenB(z)", "Integer 12")]
    [InlineData("Len(a(1))", "Integer 2")]
    [InlineData("Len(i) * i", "e6")]
    [InlineData("Len(z)", "Long 6")]
    [InlineData("Len(\"abc\")", "Long 3")]
    [InlineData("Len(CVar(i))", "Long 5")]
    [InlineData("Len(z) * i", "Long 120000")]
    public Task Len_of_a_number_variable_is_an_Integer_8740(string expression, string expected)
        => Gives(expression, expected, "Dim i As Integer, l As Long, b As Boolean, y As Byte, f As Single, g As Double, c As Currency, d As Date, z As String * 6, a(2) As Integer\ni = 20000");

    [Theory]
    [InlineData("Round(#1/1/2000 5:00:00 PM#)", "Date 36527")]
    [InlineData("Round(i)", "Integer 7")]
    [InlineData("Round(l, 1)", "Long 7")]
    [InlineData("Round(y)", "Byte 7")]
    [InlineData("Round(b)", "Integer -1")]
    [InlineData("Int(b)", "Integer -1")]
    [InlineData("Fix(b)", "Integer -1")]
    [InlineData("Int(y)", "Byte 7")]
    [InlineData("Round(CSng(2.5))", "Single 2")]
    public Task Round_Int_and_Fix_keep_the_type_8738(string expression, string expected)
        => Gives(expression, expected, "Dim i As Integer, l As Long, b As Boolean, y As Byte\ni = 7: l = 7: y = 7: b = True");

    [Theory]
    [InlineData("Hex(-1.5)", "String FFFFFFFE")]
    [InlineData("Hex(CCur(-1))", "String FFFFFFFF")]
    [InlineData("Hex(CDec(-1))", "String FFFFFFFF")]
    [InlineData("Hex(CSng(-1))", "String FFFFFFFF")]
    [InlineData("Hex(\"-1\")", "String FFFFFFFF")]
    [InlineData("Hex(#1/1/1899#)", "String FFFFFE95")]
    [InlineData("Oct(-1.5)", "String 37777777776")]
    [InlineData("Hex(2147483647.5)", "e6")]
    [InlineData("Oct(4294967295#)", "e6")]
    [InlineData("Hex(\"4294967295\")", "e6")]
    [InlineData("Hex(-2147483649.5)", "e6")]
    [InlineData("Hex(-1)", "String FFFF")]
    [InlineData("Hex(True)", "String FFFF")]
    [InlineData("Hex(-1&)", "String FFFFFFFF")]
    [InlineData("Hex(2147483647.4)", "String 7FFFFFFF")]
    [InlineData("Hex(-2147483648.5)", "String 80000000")]
    public Task Hex_and_Oct_take_all_but_the_small_whole_numbers_as_a_Long_8736(string expression, string expected) => Gives(expression, expected);

    [Theory]
    [InlineData("Null * s", "e13")]
    [InlineData("s * Null", "e13")]
    [InlineData("Null - s", "e13")]
    [InlineData("Null / s", "e13")]
    [InlineData("s / Null", "e13")]
    [InlineData("Null \\ s", "e13")]
    [InlineData("Null Mod s", "e13")]
    [InlineData("Null ^ s", "e13")]
    [InlineData("s ^ Null", "e13")]
    [InlineData("Null Eqv s", "e13")]
    [InlineData("Null * \"\"", "e13")]
    [InlineData("Null * v", "e13")]
    [InlineData("v / Null", "e13")]
    [InlineData("Null \\ v", "e13")]
    [InlineData("Null \\ 1E+20", "e6")]
    [InlineData("1E+20 \\ Null", "e6")]
    [InlineData("Null Mod 1E+20", "e6")]
    [InlineData("Null + s", "Null")]
    [InlineData("s + Null", "Null")]
    [InlineData("Null = s", "Null")]
    [InlineData("Null & s", "String abc")]
    [InlineData("Null And s", "e13")]
    [InlineData("Null Or s", "e13")]
    [InlineData("Null * \"12\"", "Null")]
    [InlineData("Null \\ 0", "Null")]
    [InlineData("Null / 0", "Null")]
    [InlineData("Null * 1E+300", "Null")]
    public Task What_stands_beside_Null_is_read_8731(string expression, string expected) => Gives(expression, expected, "Dim s As String, v\ns = \"abc\": v = s");

    [Theory]
    [InlineData("Fix(CDec(\"12345678901234567890.5\"))", "Decimal 12345678901234567890")]
    [InlineData("Fix(-CDec(\"12345678901234567890\"))", "Decimal -12345678901234567890")]
    [InlineData("Int(CDec(\"-12345678901234567890.5\"))", "Decimal -12345678901234567891")]
    [InlineData("Fix(-CDec(\"79228162514264337593543950335\"))", "Decimal -79228162514264337593543950335")]
    [InlineData("Abs(CDec(\"-12345678901234567890.5\"))", "Decimal 12345678901234567890.5")]
    [InlineData("Int(CCur(-922337203685477.58))", "e6")]
    [InlineData("Round(CCur(922337203685477.58), 1)", "e6")]
    public Task Fix_and_Int_keep_a_Decimals_digits_8729(string expression, string expected) => Gives(expression, expected);

    // `v` and `w` are Variants holding the text "True" and "False", `s` a String at "True", and `l` a Long at 5.
    [Theory]
    [InlineData("v Or l", "Long -1")]
    [InlineData("v And l", "Long 5")]
    [InlineData("v Xor l", "Long -6")]
    [InlineData("v Eqv l", "Long 5")]
    [InlineData("v Imp l", "Long 5")]
    [InlineData("l Or v", "Long -1")]
    [InlineData("v Or w", "Boolean True")]
    [InlineData("v And w", "Boolean False")]
    [InlineData("Not v", "Boolean False")]
    [InlineData("Not w", "Boolean True")]
    [InlineData("v \\ l", "Long 0")]
    [InlineData("v Mod l", "Long -1")]
    [InlineData("l \\ v", "Long -5")]
    [InlineData("s Or w", "Boolean True")]
    [InlineData("v Or s", "Boolean True")]
    [InlineData("CVar(\"true\") Or 0", "Integer -1")]
    [InlineData("CVar(\"#TRUE#\") Or 0", "Integer -1")]
    [InlineData("s Or l", "e13")]
    [InlineData("v * l", "e13")]
    [InlineData("v + l", "e13")]
    [InlineData("-v", "e13")]
    [InlineData("CVar(\" True \") Or 0", "e13")]
    [InlineData("CVar(\"yes\") Or 0", "e13")]
    public Task True_as_text_in_a_Variant_is_a_Boolean_to_whole_number_operators_8742(string expression, string expected)
        => Gives(expression, expected, "Dim v, w, s As String, l As Long\nv = \"True\": w = \"False\": s = \"True\": l = 5");

    [Theory]
    [InlineData("1E+10 And 1", "e6")]
    [InlineData("1E+10 Or 1", "e6")]
    [InlineData("1E+10 Xor 1", "e6")]
    [InlineData("1E+10 Eqv 1", "e6")]
    [InlineData("1E+10 Imp 1", "e6")]
    [InlineData("Not 1E+10", "e6")]
    [InlineData("CCur(3000000000#) And 1", "e6")]
    [InlineData("Null And 1E+20", "e6")]
    [InlineData("3000000000# And \"abc\"", "e6")]
    [InlineData("3000000000# Mod \"abc\"", "e6")]
    [InlineData("\"3000000000\" And 1", "e6")]
    [InlineData("3000000000# Mod 7", "e6")]
    public Task A_number_past_a_Long_overflows_in_a_bitwise_operator_8760(string expression, string expected) => Gives(expression, expected);

    [Theory]
    [InlineData("b + e", "Byte 5")]
    [InlineData("e + b", "Byte 5")]
    [InlineData("b - e", "Byte 5")]
    [InlineData("b * e", "Byte 0")]
    [InlineData("e - b", "Integer -5")]
    [InlineData("e + e", "Integer 0")]
    [InlineData("e + True", "Integer -1")]
    [InlineData("-CVar(CByte(0))", "Byte 0")]
    public Task A_Byte_beside_an_Empty_stays_a_Byte_8778(string expression, string expected) => Gives(expression, expected, "Dim b, e\nb = CByte(5)");

    [Theory]
    [InlineData("1E+10 - v", "Double 9999963474")]
    [InlineData("v + 1E+10", "Double 10000036526")]
    [InlineData("v + v * 1000", "Double 36562526")]
    [InlineData("d + 1E+10", "e6")]
    [InlineData("d - 1E+300", "e6")]
    [InlineData("d + 3000000", "e6")]
    [InlineData("CVar(CByte(200)) - #12/31/9999#", "Double -2958265")]
    public Task A_number_less_a_Date_in_a_Variant_can_be_a_Double_8776(string expression, string expected)
        => Gives(expression, expected, "Dim d As Date, v\nd = #1/1/2000#: v = d");

    [Theory]
    [InlineData("Sin(9223372036854775807#)", "e5")]
    [InlineData("Cos(-9223372036854775808#)", "e5")]
    [InlineData("Tan(1E+19)", "e5")]
    [InlineData("Sin(9223372036854774784#)", "e5")]
    [InlineData("Sin(9.2E+18)", "Double 0.457433938875249")]
    [InlineData("Atn(1E+300)", "Double 1.5707963267949")]
    public Task An_angle_past_all_reason_is_error_5_8781(string expression, string expected) => Gives(expression, expected);

    [Theory]
    [InlineData("Hour(True)", "Integer 0")]
    [InlineData("Year(True)", "Integer 1899")]
    [InlineData("Month(True)", "Integer 12")]
    [InlineData("Day(True)", "Integer 29")]
    [InlineData("Weekday(False)", "Integer 7")]
    [InlineData("DateAdd(\"d\", 1, True)", "Date 0")]
    [InlineData("DatePart(\"yyyy\", True)", "Integer 1899")]
    [InlineData("CDate(True)", "Date -1")]
    [InlineData("Hour(CByte(5))", "Integer 0")]
    [InlineData("DateValue(True)", "e13")]
    public Task A_Boolean_is_a_date_to_the_date_functions_8769(string expression, string expected) => Gives(expression, expected);

    [Theory]
    [InlineData("Year(3000000)", "e13")]
    [InlineData("Year(-700000)", "e13")]
    [InlineData("Month(3000000)", "e13")]
    [InlineData("Day(3000000)", "e13")]
    [InlineData("Hour(1E+10)", "e13")]
    [InlineData("Minute(1E+10)", "e13")]
    [InlineData("Weekday(-700000)", "e13")]
    [InlineData("DateAdd(\"d\", 1, 3000000)", "e13")]
    [InlineData("DateDiff(\"d\", 1, 3000000)", "e13")]
    [InlineData("DatePart(\"d\", 3000000)", "e13")]
    [InlineData("Format$(3000000, \"yyyy\")", "e6")]
    [InlineData("FormatDateTime(3000000)", "e6")]
    [InlineData("CDate(3000000)", "e6")]
    [InlineData("Format$(1E+10, \"0\")", "String 10000000000")]
    public Task A_number_past_the_dates_is_error_13_or_6_8759(string expression, string expected) => Gives(expression, expected);

    [Theory]
    [InlineData("Val(\"1d2\")", "Double 100")]
    [InlineData("Val(\"1D-2\")", "Double 0.01")]
    [InlineData("Val(\"1d+2\")", "Double 100")]
    [InlineData("Val(\"1 d 2\")", "Double 100")]
    [InlineData("Val(\"1.5d-1x\")", "Double 0.15")]
    [InlineData("Val(\"1D\")", "Double 1")]
    [InlineData("Val(\"1e 2\")", "Double 100")]
    [InlineData("CDbl(\"1D2\")", "Double 100")]
    public Task Val_reads_D_as_an_exponent_8766(string expression, string expected) => Gives(expression, expected);

    // `d` is a Date at 1 January 2000, `t` a String at "12:30", and `v` a Variant holding the date.
    [Theory]
    [InlineData("d + \"12:30\"", "Date 36526.5208333333")]
    [InlineData("\"12:30\" + d", "Date 36526.5208333333")]
    [InlineData("d + t", "Date 36526.5208333333")]
    [InlineData("t + d", "Date 36526.5208333333")]
    [InlineData("d + \"1.5\"", "Date 36526.0451388889")]
    [InlineData("\"1.5\" + d", "Date 36526.0451388889")]
    [InlineData("\"1/2/2003\" + d", "Date 74179")]
    [InlineData("\"5\" + d", "Date 36531")]
    [InlineData("\"25.5\" + d", "Date 36551.5")]
    [InlineData("\".5\" + d", "Date 36526.5")]
    [InlineData("\"5.0\" + d", "Date 36526.2083333333")]
    [InlineData("\"0.5\" + d", "Date 36526.0034722222")]
    [InlineData("\"2.13\" + d", "Date 36526.0923611111")]
    [InlineData("\"abc\" + d", "e13")]
    [InlineData("\"\" + d", "e13")]
    [InlineData("\"12:30\" - d", "e13")]
    [InlineData("\"12:30\" + v", "e13")]
    [InlineData("v + \"1.5\"", "Date 36527.5")]
    [InlineData("CVar(\"1.5\") + d", "Date 36527.5")]
    public async Task Text_plus_a_Date_is_read_as_a_date_8750(string expression, string expected)
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            await Gives(expression, expected, "Dim d As Date, t As String, v\nd = #1/1/2000#: t = \"12:30\": v = d");
    }

    // The answer is the line that ran. Under Resume Next an error in a Case runs that Case's body.
    [Theory]
    [InlineData("Case 3", "e13")]
    [InlineData("Case 0 To 3", "e13")]
    [InlineData("Case Is > 3", "e13")]
    public async Task Select_Case_on_an_array_is_error_13_8751(string line, string expected)
    {
        await Run($"Go\nSub Go()\nDim v, a(2) As Long, r As String\nv = a\nOn Error GoTo Bad\nSelect Case v\n{line}\nr = \"body\"\nCase Else\nr = \"else\"\nEnd Select\n"
            + "Debug.Print r\nExit Sub\nBad: Debug.Print \"e\" & Err.Number\nEnd Sub\n");
        AssertDebugLog([new Vb6Value(expected)]);

        debug.Clear();
        await Run($"Go2\nSub Go2()\nDim v, a(2) As Long, r As String\nv = a\nOn Error Resume Next\nSelect Case v\n{line}\nr = \"body\"\nCase Else\nr = \"else\"\nEnd Select\n"
            + "Debug.Print r & Err.Number\nEnd Sub\n");
        AssertDebugLog([new Vb6Value("body13")]);
    }

    [Fact]
    public async Task Select_Case_on_a_Single_compares_a_larger_number_as_it_is_8784()
    {
        await Run("Go\nSub Go()\nDim a As Single, r As String\na = 1.5\nSelect Case a\nCase 1E+308\nr = \"first\"\nCase Is < 1E+308\nr = \"second\"\nEnd Select\nDebug.Print r\nEnd Sub\n");

        AssertDebugLog([new Vb6Value("second")]);
    }

    private async Task Gives(string expression, string expected, string setup = "")
    {
        await Run($"""
            Go
            Sub Go()
                Dim r As Variant
            {setup}
                On Error Resume Next
                r = {expression}
                If Err.Number <> 0 Then
                    Debug.Print "e" & Err.Number
                ElseIf IsNull(r) Then
                    Debug.Print "Null"
                ElseIf VarType(r) = vbDate Then
                    Debug.Print "Date " & CDbl(r)
                Else
                    Debug.Print TypeName(r) & " " & r
                End If
            End Sub
            """);

        AssertDebugLog([new Vb6Value(expected)]);
    }
}
