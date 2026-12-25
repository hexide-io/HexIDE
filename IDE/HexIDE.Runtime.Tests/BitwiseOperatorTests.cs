using System.Globalization;
using System.Threading.Tasks;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// VB6's bitwise operators — And, Or, Xor, Eqv, Imp, Not.
///
/// Every expectation here is a row measured against vb6.exe, recorded under "Bitwise And / Or / Xor / Not —
/// the result-type ladder" in docs/vb6-fidelity-oracle/bitwise-and--or--xor--not--the-result-type-ladder.md. None of it is inferred, because most of it is
/// not guessable: two Bytes stay a Byte, a Byte beside a Boolean becomes an Integer, and `Not CByte(5)` is
/// 250 rather than -6.
///
/// The defect these pin (#166): the operators unpacked to `int` or to `bool` and rejected everything else,
/// so a Long or floating operand — which is to say any `&amp;H…&amp;` mask, and therefore most real code
/// that touches the Windows API — raised a spurious Err 13.
/// </summary>
public class BitwiseOperatorTests : BaseVBTestFixture
{
    // ── the operand types that used to be rejected outright ──────────────────

    [Fact]
    public async Task ALongOperandIsNotATypeMismatch()
    {
        // The bug, in one line. `flags And &HFF00&` is ordinary VB6.
        await Run("Debug.Print CStr(&HFF00& And &H0FF0&)");
        AssertDebugLog(["3840"]);
    }

    [Fact]
    public async Task AFloatingOperandRoundsToLong()
    {
        await Run("Debug.Print CStr(CDbl(2.4) And 3)");
        AssertDebugLog(["2"]);
    }

    [Theory]
    // Half-to-even, and 3.5 is the row that proves it: rounding up to 4 gives 0, truncating to 3 gives 3.
    [InlineData("CDbl(2.5) And 3", "2")]
    [InlineData("CDbl(3.5) And 3", "0")]
    [InlineData("CDbl(-2.5) And 3", "2")]
    [InlineData("CSng(2.5) And 3", "2")]
    public async Task AFloatingOperandRoundsHalfToEven(string expression, string expected)
    {
        await Run($"Debug.Print CStr({expression})");
        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task ANumericStringIsAccepted()
    {
        await Run("Debug.Print CStr(\"12\" And 10)");
        AssertDebugLog(["8"]);
    }

    // ── the result-type ladder ───────────────────────────────────────────────

    [Theory]
    [InlineData("CInt(5) And CInt(3)", "Integer")]
    [InlineData("CLng(5) And CInt(3)", "Long")]
    [InlineData("CLng(5) And CLng(3)", "Long")]
    [InlineData("CDbl(5) And CLng(3)", "Long")]
    [InlineData("&HFF00& And &H0FF0&", "Long")]
    // A numeric string reports Long, not Integer.
    [InlineData("\"12\" And 10", "Long")]
    // Two Bytes STAY a Byte — arithmetic would promote them to Integer, bitwise does not.
    [InlineData("CByte(5) And CByte(3)", "Byte")]
    // ...but a Byte beside anything else does promote, including beside a Boolean.
    [InlineData("CByte(5) And CInt(3)", "Integer")]
    [InlineData("CByte(5) And CLng(3)", "Long")]
    [InlineData("CByte(5) And True", "Integer")]
    // Two Booleans stay Boolean; a Boolean beside a number does not.
    [InlineData("True And True", "Boolean")]
    [InlineData("CInt(5) And True", "Integer")]
    [InlineData("CLng(5) And True", "Long")]
    public async Task TheResultTypeFollowsTheLadder(string expression, string expectedType)
    {
        await Run($"Debug.Print TypeName({expression})");
        AssertDebugLog([expectedType]);
    }

    // ── Boolean operands stay bitwise ────────────────────────────────────────

    [Fact]
    public async Task ABooleanBesideANumberIsStillABitOperation()
    {
        // True is -1, so this is `-1 And 2` = 2. These operators never become logical short-circuits.
        await Run("Debug.Print CStr(True And 2)");
        AssertDebugLog(["2"]);
    }

    [Theory]
    [InlineData("True And True", "True")]
    [InlineData("True Or False", "True")]
    [InlineData("Not True", "False")]
    public async Task TwoBooleansStillReadAsBooleans(string expression, string expected)
    {
        await Run($"Debug.Print CStr({expression})");
        AssertDebugLog([expected]);
    }

    // ── Not keeps its operand's width ────────────────────────────────────────

    [Theory]
    // The one nobody guesses: Byte complements at EIGHT bits, so 255 - 5.
    [InlineData("Not CByte(5)", "250")]
    [InlineData("Not 5", "-6")]
    [InlineData("Not CLng(5)", "-6")]
    [InlineData("Not CDbl(5)", "-6")]
    [InlineData("Not \"12\"", "-13")]
    public async Task NotComplementsAtItsOperandsWidth(string expression, string expected)
    {
        await Run($"Debug.Print CStr({expression})");
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("Not CByte(5)", "Byte")]
    [InlineData("Not 5", "Integer")]
    [InlineData("Not CLng(5)", "Long")]
    [InlineData("Not True", "Boolean")]
    [InlineData("Not CDbl(5)", "Long")]
    public async Task NotReportsItsOperandsType(string expression, string expectedType)
    {
        await Run($"Debug.Print TypeName({expression})");
        AssertDebugLog([expectedType]);
    }

    // ── the other operators share the ladder ─────────────────────────────────

    [Theory]
    [InlineData("5 Or 3", "7")]
    [InlineData("5 Xor 3", "6")]
    [InlineData("&HFF00& Or &H00FF&", "65535")]
    [InlineData("CLng(5) Xor CLng(3)", "6")]
    public async Task OrAndXorTakeTheSameOperands(string expression, string expected)
    {
        await Run($"Debug.Print CStr({expression})");
        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task EqvAndImpTakeALongOperand()
    {
        await Run("Debug.Print CStr(CLng(5) Eqv CLng(3))\r\nDebug.Print CStr(CLng(5) Imp CLng(3))");
        AssertDebugLog(["-7", "-5"]);
    }

    // #5876, oracle PR #5886: vb6.exe SP6, native and p-code, assigned to a Variant before reading its VarType.
    [Theory]
    [InlineData("0 And Null", "0", 2)]
    [InlineData("Null And 0", "0", 2)]
    [InlineData("False And Null", "False", 11)]
    [InlineData("Null And False", "False", 11)]
    [InlineData("CByte(0) And Null", "0", 17)]
    [InlineData("0& And Null", "0", 3)]
    [InlineData("0.4 And Null", "0", 3)]
    [InlineData("CCur(0) And Null", "0", 3)]
    [InlineData("CDec(0) And Null", "0", 3)]
    [InlineData("CDate(0) And Null", "0", 3)]
    [InlineData("\"0\" And Null", "0", 3)]
    [InlineData("CDate(2) And Null", "Null", 1)]
    [InlineData("Empty And Null", "0", 2)]
    [InlineData("3 And Null", "Null", 1)]
    [InlineData("-1 And Null", "Null", 1)]
    [InlineData("True And Null", "Null", 1)]
    [InlineData("0.6 And Null", "Null", 1)]
    [InlineData("2.5 And Null", "Null", 1)]
    [InlineData("\"3\" And Null", "Null", 1)]
    [InlineData("Null And Null", "Null", 1)]
    [InlineData("CDate(2) Or Null", "2", 3)]
    [InlineData("3 Or Null", "3", 2)]
    [InlineData("-1& Or Null", "-1", 3)]
    [InlineData("True Or Null", "True", 11)]
    [InlineData("Null Or True", "True", 11)]
    [InlineData("CByte(255) Or Null", "255", 17)]
    [InlineData("2.5 Or Null", "2", 3)]
    [InlineData("\"3\" Or Null", "3", 3)]
    [InlineData("CCur(3) Or Null", "3", 3)]
    [InlineData("0 Or Null", "Null", 1)]
    [InlineData("False Or Null", "Null", 1)]
    [InlineData("0.4 Or Null", "Null", 1)]
    [InlineData("Empty Or Null", "Null", 1)]
    [InlineData("Null Or Null", "Null", 1)]
    [InlineData("True Xor Null", "Null", 1)]
    [InlineData("0 Xor Null", "Null", 1)]
    [InlineData("2.5 Xor Null", "Null", 1)]
    [InlineData("Null Xor Null", "Null", 1)]
    [InlineData("Null Imp 3", "3", 2)]
    [InlineData("0 Imp Null", "-1", 2)]
    [InlineData("3 Imp Null", "-4", 2)]
    [InlineData("Null Imp True", "True", 11)]
    [InlineData("False Imp Null", "True", 11)]
    [InlineData("Null Imp 0", "Null", 1)]
    [InlineData("Null Imp False", "Null", 1)]
    [InlineData("-1 Imp Null", "Null", 1)]
    [InlineData("True Imp Null", "Null", 1)]
    [InlineData("Null Imp Null", "Null", 1)]
    [InlineData("Null And 0 Or 3", "3", 2)]
    public async Task ABinaryOperatorWithNullReturnsTheMeasuredValueAndType(string expression, string expected, int varType)
    {
        await Run($"""
            Dim result As Variant
            result = {expression}
            If IsNull(result) Then
                Debug.Print "Null"
            Else
                Debug.Print CStr(result)
            End If
            Debug.Print CStr(VarType(result))
            """);
        AssertDebugLog([expected, varType.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
    }

    // #5914: vb6.exe SP6, native and p-code, with each result assigned to a Variant.
    [Theory]
    [InlineData("CDate(2) And 3", "2", 3)]
    [InlineData("CDate(2) Or 1", "3", 3)]
    [InlineData("CDate(2) Xor 1", "3", 3)]
    [InlineData("Not CDate(2)", "-3", 3)]
    [InlineData("CDate(2.5) And 3", "2", 3)]
    [InlineData("CDate(3.5) Or 0", "4", 3)]
    [InlineData("CDate(0.75) And 1", "1", 3)]
    [InlineData("#1/1/1900# And 1", "0", 3)]
    [InlineData("CDate(-1) And 1", "1", 3)]
    [InlineData("""CDate("12/31/9999 23:59:59") And 1""", "0", 3)]
    [InlineData("CByte(3) And CDate(2)", "2", 3)]
    [InlineData("\"2.5\" And 3", "2", 3)]
    [InlineData("\"3.5\" Or 0", "4", 3)]
    [InlineData("Not \"2.5\"", "-3", 3)]
    [InlineData("\"1e1\" And 15", "10", 3)]
    [InlineData("\" 4 \" And 7", "4", 3)]
    [InlineData("\"&H10\" Or 1", "17", 3)]
    [InlineData("\"-2.5\" And -1", "-2", 3)]
    [InlineData("\"2147483647.4\" And 1", "1", 3)]
    [InlineData("CInt(3) Or \"4\"", "7", 3)]
    [InlineData("CDate(2.5) Eqv 3", "-2", 3)]
    [InlineData("CDate(2) Imp 1", "-3", 3)]
    [InlineData("CDate(3.5) Imp 0", "-5", 3)]
    [InlineData("\"2.5\" Eqv 3", "-2", 3)]
    [InlineData("\"1e1\" Imp 0", "-11", 3)]
    [InlineData("\"&H10\" Eqv 16", "-1", 3)]
    [InlineData("\"1,5\" And 7", "7", 3)]
    [InlineData("CDate(0.75) And Null", "Null", 1)]
    [InlineData("CDate(0.4) And Null", "0", 3)]
    [InlineData("CDate(1.5) Or Null", "2", 3)]
    [InlineData("CDate(0.25) Or Null", "Null", 1)]
    [InlineData("\"2.5\" And Null", "Null", 1)]
    [InlineData("\"0.4\" And Null", "0", 3)]
    [InlineData("\"1.5\" Or Null", "2", 3)]
    [InlineData("\"1e1\" Or Null", "10", 3)]
    [InlineData("\"0.4\" Or Null", "Null", 1)]
    [InlineData("\"2.5\" Xor Null", "Null", 1)]
    [InlineData("CDate(2.5) Imp Null", "-3", 3)]
    [InlineData("Null Imp \"2.5\"", "2", 3)]
    public async Task DateAndNumericStringOperandsRoundToLong(string expression, string expected, int varType)
    {
        // The measurements use point decimals, comma grouping and month-first date text.
        using var locale = VbLocale.Use(new CultureInfo("en-US", false));
        await Run($"""
            Dim result As Variant
            On Error Resume Next
            result = {expression}
            If Err.Number <> 0 Then
                Debug.Print "Err " & CStr(Err.Number)
            ElseIf IsNull(result) Then
                Debug.Print "Null"
            Else
                Debug.Print CStr(result)
            End If
            Debug.Print CStr(VarType(result))
            """);
        AssertDebugLog([expected, varType.ToString(CultureInfo.InvariantCulture)]);
    }

    // #5914: overflow is reported separately from text that cannot be parsed as a number.
    [Theory]
    [InlineData("\"3000000000\" And 1", "6")]
    [InlineData("\"$3\" And 7", "13", "en-GB")]   // the settings' own symbol makes a number (#8231)
    [InlineData("\"True\" And 7", "13")]
    [InlineData("\"12/31/1999\" And 7", "13")]
    [InlineData("\"\" And Null", "13")]
    public async Task InvalidNumericTextReportsTheMeasuredError(string expression, string expected, string culture = "en-US")
    {
        using var locale = VbLocale.Use(new CultureInfo(culture, false));
        await Run($"""
            Dim result As Variant
            On Error Resume Next
            result = {expression}
            Debug.Print CStr(Err.Number)
            """);
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("And")]
    [InlineData("Or")]
    [InlineData("Xor")]
    public async Task NullDoesNotHideAnUnconvertibleString(string op)
    {
        await Run($"""
            Dim result As Variant
            On Error Resume Next
            result = "abc" {op} Null
            Debug.Print CStr(Err.Number)
            """);
        AssertDebugLog(["13"]);
    }
}
