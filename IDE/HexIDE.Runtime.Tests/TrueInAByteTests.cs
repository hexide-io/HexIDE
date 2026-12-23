using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// True into a Byte, and a number past the Date range (#8238). Every row is VB6 SP6's, p-code, from
/// docs/vb6-fidelity-oracle/true-in-a-byte-and-a-number-past-the-date-range.md.
/// </summary>
public class TrueInAByteTests : BaseVBTestFixture
{
    private const string Declared = "Dim b As Byte, n As Integer, bo As Boolean, v As Variant, a(1) As Byte, r() As Byte, d As Date, x As Double, c As Currency, "
        + "l As Long, s As Single, da(1) As Date\nOn Error Resume Next\n";

    private const string Procedures = """

        Sub P(ByVal z As Byte)
            Debug.Print "in P " & z
        End Sub
        Sub PD(ByVal z As Date)
            Debug.Print "in PD"
        End Sub
        Function F(ByVal z As Variant) As Byte
            F = z
        End Function
        Function O(Optional ByVal z As Byte = True) As String
            O = CStr(z)
        End Function
        """;

    private void Said(params string[] lines) => AssertDebugLog([.. Array.ConvertAll(lines, line => new Vb6Value(line))]);

    [Theory]
    [InlineData("b = True", "b", "0 | 255")]
    [InlineData("b = 7: b = False", "b", "0 | 0")]
    [InlineData("bo = True: b = bo", "b", "0 | 255")]
    [InlineData("v = True: b = v", "b", "0 | 255")]
    [InlineData("n = 5: b = (n = 5)", "b", "0 | 255")]
    [InlineData("n = 5: b = n > 3 And n < 9", "b", "0 | 255")]
    [InlineData("b = Not False", "b", "0 | 255")]
    [InlineData("b = IIf(True, True, 0)", "b", "0 | 255")]
    [InlineData("Const T = True: b = T", "b", "0 | 255")]
    [InlineData("Const TB As Byte = True: b = TB", "b", "0 | 255")]
    [InlineData("a(1) = True", "a(1)", "0 | 255")]
    [InlineData("ReDim r(1): r(0) = True", "r(0)", "0 | 255")]
    [InlineData("P True", "\"\"", "in P 255", "0 | ")]
    [InlineData("b = F(True)", "b", "0 | 255")]
    [InlineData("", "O()", "0 | 255")]
    [InlineData("", "O(True)", "0 | 255")]
    [InlineData("", "CByte(True)", "0 | 255")]
    [InlineData("", "Hex(CByte(True))", "0 | FF")]
    // A -1 that's a number is past the range, and text isn't a Boolean.
    [InlineData("b = 3: b = CInt(True)", "b", "6 | 3")]
    [InlineData("v = -1: b = 3: b = v", "b", "6 | 3")]
    [InlineData("b = 3: b = \"-1\"", "b", "6 | 3")]
    [InlineData("b = 3: b = \"True\"", "b", "13 | 3")]
    // Arithmetic makes True -1 first.
    [InlineData("b = -True", "b", "0 | 1")]
    [InlineData("b = Abs(True)", "b", "0 | 1")]
    [InlineData("b = 3: b = b + True", "b", "0 | 2")]
    [InlineData("b = 7: b = b - True", "b", "0 | 8")]
    [InlineData("b = 3: b = b * True", "b", "6 | 3")]
    [InlineData("b = 3: b = b And True", "b", "0 | 3")]
    [InlineData("b = 3: b = b Or True", "b", "6 | 3")]
    // Every other number still takes it as -1.
    [InlineData("n = True", "n", "0 | -1")]
    [InlineData("c = True", "c", "0 | -1")]
    [InlineData("", "CInt(True) & CLng(True) & CSng(True) & CDbl(True) & CCur(True) & CDec(True)", "0 | -1-1-1-1-1-1")]
    // The loop's limit and its step are 255. A Next that fails under Resume Next never ends the loop, so ten passes do.
    [InlineData("For b = 250 To True: n = n + 1: If n > 9 Then Exit For\nNext", "n & \",\" & b", "6 | 6,255")]
    [InlineData("bo = True: For b = 0 To 255 Step bo: n = n + 1: If n > 9 Then Exit For\nNext", "n & \",\" & b", "6 | 2,255")]
    public async Task True_is_255_in_a_Byte(string statement, string read, params string[] expected)
    {
        await Run($"{Declared}{statement}\nDebug.Print Err.Number & \" | \" & {read}\n{Procedures}");

        Said(expected);
    }

    [Theory]
    [InlineData("True", "no no no")]
    [InlineData("(5 > 3)", "no no no")]
    [InlineData("bo", "no no no")]
    [InlineData("Is = True", "no no no")]
    [InlineData("Is <> True", "yes yes yes")]
    [InlineData("Is < True", "no yes yes")]
    [InlineData("Is > True", "no no no")]
    [InlineData("Is >= bo", "yes no no")]
    [InlineData("0 To True", "yes yes yes")]
    [InlineData("200 To True", "yes no no")]
    [InlineData("True To 255", "yes yes yes")]
    [InlineData("v", "yes no no")]
    [InlineData("CByte(True)", "yes no no")]
    [InlineData("False", "no no yes")]
    public async Task A_Byte_selector_beside_True(string test, string expected)
    {
        await Run($"{Declared}Dim t As String, i As Variant\nbo = True: v = True\nFor Each i In Array(255, 1, 0)\nb = i\nSelect Case b\nCase {test}: t = t & \" yes\"\n"
            + "Case Else: t = t & \" no\"\nEnd Select\nNext\nDebug.Print Err.Number & t\n");

        Said("0 " + expected);
    }

    [Theory]
    [InlineData("True", "b", "yes yes no")]
    [InlineData("bo", "b", "yes yes no")]
    [InlineData("v", "b", "yes no no")]
    [InlineData("CVar(b)", "True", "yes no no")]
    [InlineData("w", "bo", "yes no no")]
    public async Task True_beside_a_Byte_in_another_selector(string selector, string test, string expected)
    {
        await Run($"{Declared}Dim t As String, i As Variant, w As Variant\nbo = True: v = True\nFor Each i In Array(255, 1, 0)\nb = i: w = b\nSelect Case {selector}\n"
            + $"Case {test}: t = t & \" yes\"\nCase Else: t = t & \" no\"\nEnd Select\nNext\nDebug.Print Err.Number & t\n");

        Said("0 " + expected);
    }

    [Theory]
    [InlineData("v = 3000000#: d = v", 13)]
    [InlineData("v = CCur(3000000): d = v", 13)]
    [InlineData("v = 3000000: d = v", 13)]
    [InlineData("v = CSng(3000000): d = v", 13)]
    [InlineData("v = CDec(3000000): d = v", 13)]
    [InlineData("v = 3000000: da(1) = v", 13)]
    [InlineData("v = 3000000: PD v", 13)]
    [InlineData("v = 3000000: v = CDate(v)", 13)]
    [InlineData("v = 3000000#: v = CDate(v)", 13)]
    [InlineData("v = 3000000#: v = CDate((v))", 13)]
    [InlineData("v = 3000000#: v = CDate(v + 0)", 13)]
    [InlineData("x = 3000000#: d = x", 6)]
    [InlineData("c = 3000000: d = c", 6)]
    [InlineData("l = 3000000: d = l", 6)]
    [InlineData("s = 3000000: d = s", 6)]
    [InlineData("d = 3000000", 6)]
    [InlineData("x = 3000000#: v = CDate(x)", 6)]
    [InlineData("l = 3000000: v = CDate(l)", 6)]
    [InlineData("v = CDate(3000000)", 6)]
    [InlineData("v = 3000000#: d = CDbl(v)", 6)]
    [InlineData("v = 5: d = v", 0)]
    [InlineData("v = True: d = v", 0)]
    public async Task A_number_past_the_Date_range_is_13_from_a_Variant_and_6_from_a_typed_variable(string statement, int error)
    {
        await Run($"{Declared}{statement}\nDebug.Print CStr(Err.Number)\n{Procedures}");

        Said(error.ToString());
    }
}
