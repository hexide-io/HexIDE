using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A number given to Err.Raise, Error, Error$ and String(1, x) as something else (#8116). Each row is what VB6 SP6 wrote on 2026-12-23,
/// native and p-code alike, for a Variant holding the value.
/// </summary>
public class ErrorNumberConversionTests : BaseVBTestFixture
{
    public static TheoryData<string, string> Rows => new()
    {
        { "\"3\"", "raise 3 [Return without GoSub] | error 3 [Return without GoSub] | error$ 0 [Return without GoSub] | string 0 String 51" },
        { "\"3.7\"", "raise 4 [Application-defined or object-defined error] | error 4 [Application-defined or object-defined error] | error$ 0 [Application-defined or object-defined error] | string 0 String 51" },
        { "\"2.5\"", "raise 2 [Application-defined or object-defined error] | error 2 [Application-defined or object-defined error] | error$ 0 [Application-defined or object-defined error] | string 0 String 50" },
        { "\" 13 \"", "raise 13 [Type mismatch] | error 13 [Type mismatch] | error$ 0 [Type mismatch] | string 0 String 32" },
        { "\"&H5\"", "raise 5 [Invalid procedure call or argument] | error 5 [Invalid procedure call or argument] | error$ 0 [Invalid procedure call or argument] | string 0 String 38" },
        { "\"abc\"", "raise 13 [Type mismatch] | error 13 [Type mismatch] | error$ 13 [none] | string 0 String 97" },
        { "\"\"", "raise 13 [Type mismatch] | error 13 [Type mismatch] | error$ 13 [none] | string 5 String" },
        { "\"70000\"", "raise 5 [Invalid procedure call or argument] | error 5 [Invalid procedure call or argument] | error$ 6 [none] | string 0 String 55" },
        { "\"-5\"", "raise -5 [Automation error] | error 5 [Invalid procedure call or argument] | error$ 0 [Application-defined or object-defined error] | string 0 String 45" },
        { "\"1e1\"", "raise 10 [This array is fixed or temporarily locked] | error 10 [This array is fixed or temporarily locked] | error$ 0 [This array is fixed or temporarily locked] | string 0 String 49" },
        { "True", "raise -1 [Automation error] | error 5 [Invalid procedure call or argument] | error$ 0 [Application-defined or object-defined error] | string 0 String 255" },
        { "False", "raise 5 [Invalid procedure call or argument] | error 5 [Invalid procedure call or argument] | error$ 0 [] | string 0 String 0" },
        { "Null", "raise 94 [Invalid use of Null] | error 94 [Invalid use of Null] | error$ 94 [none] | string 0 Null" },
        { "Empty", "raise 5 [Invalid procedure call or argument] | error 5 [Invalid procedure call or argument] | error$ 0 [] | string 0 String 0" },
        { "2.5", "raise 2 [Application-defined or object-defined error] | error 2 [Application-defined or object-defined error] | error$ 0 [Application-defined or object-defined error] | string 0 String 2" },
        { "3.5", "raise 4 [Application-defined or object-defined error] | error 4 [Application-defined or object-defined error] | error$ 0 [Application-defined or object-defined error] | string 0 String 4" },
        { "CCur(6.5)", "raise 6 [Overflow] | error 6 [Overflow] | error$ 0 [Overflow] | string 0 String 6" },
        { "CDec(5)", "raise 5 [Invalid procedure call or argument] | error 5 [Invalid procedure call or argument] | error$ 0 [Invalid procedure call or argument] | string 0 String 5" },
        { "#1/5/1900#", "raise 6 [Overflow] | error 6 [Overflow] | error$ 0 [Overflow] | string 0 String 6" },
        { "CSng(9.4)", "raise 9 [Subscript out of range] | error 9 [Subscript out of range] | error$ 0 [Subscript out of range] | string 0 String 9" },
        { "CByte(7)", "raise 7 [Out of memory] | error 7 [Out of memory] | error$ 0 [Out of memory] | string 0 String 7" },
        { "70000", "raise 5 [Invalid procedure call or argument] | error 5 [Invalid procedure call or argument] | error$ 6 [none] | string 6 String" },
        { "-5", "raise -5 [Automation error] | error 5 [Invalid procedure call or argument] | error$ 0 [Application-defined or object-defined error] | string 0 String 251" },
        { "0", "raise 5 [Invalid procedure call or argument] | error 5 [Invalid procedure call or argument] | error$ 0 [] | string 0 String 0" },
        { "3000000000#", "raise 6 [Overflow] | error 6 [Overflow] | error$ 6 [none] | string 6 String" },
        { "\"0\"", "raise 5 [Invalid procedure call or argument] | error 5 [Invalid procedure call or argument] | error$ 0 [] | string 0 String 48" },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task A_number_converts_as_VB6_converts_it(string value, string expected)
    {
        await Run($"""
            Dim v As Variant, s As String, t As Variant
            v = {value}
            On Error Resume Next
            Err.Clear
            Err.Raise v
            s = "raise " & Err.Number & " [" & Err.Description & "]"
            Err.Clear
            Error v
            s = s & " | error " & Err.Number & " [" & Err.Description & "]"
            Err.Clear
            t = "none"
            t = Error$(v)
            s = s & " | error$ " & Err.Number & " [" & t & "]"
            Err.Clear
            t = "none"
            t = String(1, v)
            s = s & " | string " & Err.Number & " " & TypeName(t)
            If Len(t) > 0 And Err.Number = 0 Then s = s & " " & Asc(t)
            Debug.Print Trim$(s)
            """);
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("32768", 32768, 32768)]
    [InlineData("65535", 65535, 65535)]
    [InlineData("65536", 5, 5)]
    [InlineData("65537", 5, 5)]
    [InlineData("2147483647", 5, 5)]
    [InlineData("-2147221504", -2147221504, 5)]
    [InlineData("-1", -1, 5)]
    public async Task The_largest_error_number_is_65535(string value, int raised, int error)
    {
        await Run($$"""
            On Error Resume Next
            Err.Raise {{value}}
            Debug.Print Err.Number
            Err.Clear
            Error {{value}}
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value((long)raised), new Vb6Value((long)error)]);
    }
}
