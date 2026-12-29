using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Hexadecimal and octal text through <c>Val</c>, <c>CLng</c>, <c>CDbl</c> and <c>IsNumeric</c> (#8866): VB6 SP6, native and p-code alike, 2026-12-25.
/// docs/vb6-fidelity-oracle/val-of-hexadecimal-and-octal-text.md has the rows. One cell differs: CLng("&amp;HFFFFFFFFFFFF") is 13 in VB6, where
/// CLng("&amp;H100000000") is 6, and here both are 6.
/// </summary>
public class RadixTextTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("&HFFFF&", "65535", "e13", "e13", false)]
    [InlineData("&HFFFF", "-1", "65535", "65535", true)]
    [InlineData("&HFFFF%", "-1", "e13", "e13", false)]
    [InlineData("&HFFFF ", "-1", "65535", "65535", true)]
    [InlineData("&HFFFF &", "65535", "e13", "e13", false)]
    [InlineData("&HFFFF#", "65535", "e13", "e13", false)]
    [InlineData("&HFFFF!", "65535", "e13", "e13", false)]
    [InlineData("&HFFFF@", "65535", "e13", "e13", false)]
    [InlineData("&H8000&", "32768", "e13", "e13", false)]
    [InlineData("&H8000", "-32768", "32768", "32768", true)]
    [InlineData("&H7FFF&", "32767", "e13", "e13", false)]
    [InlineData("&H10000", "65536", "65536", "65536", true)]
    [InlineData("&H10000&", "65536", "e13", "e13", false)]
    [InlineData("&H10000%", "e6", "e13", "e13", false)]
    [InlineData("&HFFFFFFFF", "-1", "-1", "-1", true)]
    [InlineData("&HFFFFFFFF&", "-1", "e13", "e13", false)]
    [InlineData("&HFFFFFFFF%", "-1", "e13", "e13", false)]
    [InlineData("&H80000000", "-2147483648", "-2147483648", "-2147483648", true)]
    [InlineData("&H80000000&", "-2147483648", "e13", "e13", false)]
    [InlineData("&H7FFFFFFF", "2147483647", "2147483647", "2147483647", true)]
    [InlineData("&H100000000", "0", "e6", "4294967296", true)]
    [InlineData("&H100000000&", "0", "e13", "e13", false)]
    [InlineData("&HFFFFFFFFFFFF", "-1", "e6", "281474976710655", true)]
    [InlineData("&H", "0", "e13", "e13", false)]
    [InlineData("&H&", "0", "e13", "e13", false)]
    [InlineData("&HG", "0", "e13", "e13", false)]
    [InlineData("&HFG", "15", "e13", "e13", false)]
    [InlineData("&hff", "255", "255", "255", true)]
    [InlineData("&hff&", "255", "e13", "e13", false)]
    [InlineData("& HFF", "255", "e13", "e13", false)]
    [InlineData("&H FF", "255", "e13", "e13", false)]
    [InlineData("&HF F", "255", "e13", "e13", false)]
    [InlineData("&HFF.5", "255", "e13", "e13", false)]
    [InlineData("&H1E2", "482", "482", "482", true)]
    [InlineData("&H1D2", "466", "466", "466", true)]
    [InlineData("&H1E+2", "30", "e13", "e13", false)]
    [InlineData("-&HFF", "0", "e13", "e13", false)]
    [InlineData("-&HFFFF&", "0", "e13", "e13", false)]
    [InlineData("+&HFF", "0", "e13", "e13", false)]
    [InlineData(" &HFF", "255", "255", "255", true)]
    [InlineData("0&HFF", "0", "e13", "e13", false)]
    [InlineData("&O17", "15", "15", "15", true)]
    [InlineData("&O17&", "15", "e13", "e13", false)]
    [InlineData("&O177777", "-1", "65535", "65535", true)]
    [InlineData("&O177777&", "65535", "e13", "e13", false)]
    [InlineData("&O200000", "65536", "65536", "65536", true)]
    [InlineData("&O18", "1", "e13", "e13", false)]
    [InlineData("&O8", "0", "e13", "e13", false)]
    [InlineData("&O37777777777", "-1", "-1", "-1", true)]
    [InlineData("&O37777777777&", "-1", "e13", "e13", false)]
    [InlineData("&O40000000000", "0", "e6", "4294967296", true)]
    [InlineData("&17", "15", "15", "15", true)]
    [InlineData("&17&", "15", "e13", "e13", false)]
    [InlineData("&177777&", "65535", "e13", "e13", false)]
    [InlineData("&", "0", "e13", "e13", false)]
    [InlineData("&&", "0", "e13", "e13", false)]
    [InlineData("&B1", "0", "e13", "e13", false)]
    [InlineData("&HFFFF&1", "65535", "e13", "e13", false)]
    [InlineData("&HFF,5", "255", "e13", "e13", false)]
    [InlineData("&HFF\t", "255", "255", "255", true)]
    [InlineData("H1F", "0", "e13", "e13", false)]
    [InlineData("0x1F", "0", "e13", "e13", false)]
    [InlineData("1F&", "1", "e13", "e13", false)]
    [InlineData("5&", "5", "e13", "e13", false)]
    [InlineData("5%", "5", "e13", "e13", false)]
    [InlineData("5#", "5", "e13", "e13", false)]
    [InlineData("1E2&", "100", "e13", "e13", false)]
    [InlineData("1.5!", "1.5", "e13", "e13", false)]
    public async Task Reads_as_in_VB6(string text, string val, string clng, string cdbl, bool numeric)
    {
        await Run($"""
            Go
            Sub Go()
                Dim s As String, r As String
                s = "{text}"
                On Error Resume Next
                r = Val(s): Say r
                r = CLng(s): Say r
                r = CDbl(s): Say r
                Debug.Print CStr(IsNumeric(s))
            End Sub
            Sub Say(r As String)
                If Err.Number <> 0 Then r = "e" & Err.Number: Err.Clear
                Debug.Print r
            End Sub
            """);

        AssertDebugLog([new Vb6Value(val), new Vb6Value(clng), new Vb6Value(cdbl), new Vb6Value(numeric ? "True" : "False")]);
    }
}
