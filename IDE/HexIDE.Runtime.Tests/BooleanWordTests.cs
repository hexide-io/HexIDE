using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The words a String can hold for CBool, and for a store into a Boolean (#8383). Each row is what VB6 SP6 gave on 2026-12-24, native and
/// p-code alike.
/// </summary>
public class BooleanWordTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("\"True\"", 0, true)]
    [InlineData("\"true\"", 0, true)]
    [InlineData("\"TRUE\"", 0, true)]
    [InlineData("\"False\"", 0, false)]
    [InlineData("\"#TRUE#\"", 0, true)]
    [InlineData("\"#FALSE#\"", 0, false)]
    [InlineData("\" 1 \"", 0, true)]
    [InlineData("\"0.4\"", 0, true)]
    [InlineData("\"&H1\"", 0, true)]
    [InlineData("\" True \"", 13, false)]
    [InlineData("\" True\"", 13, false)]
    [InlineData("\"True \"", 13, false)]
    [InlineData("\"#true#\"", 13, false)]
    [InlineData("\" #TRUE#\"", 13, false)]
    [InlineData("\"#True\"", 13, false)]
    [InlineData("\"#1#\"", 13, false)]
    [InlineData("\"Yes\"", 13, false)]
    [InlineData("\"T\"", 13, false)]
    [InlineData("\"\"", 13, false)]
    public async Task CBool_reads_the_words_exactly(string text, int error, bool expected)
    {
        await Run($"""
            Dim r As Variant, b As Boolean, s As String
            On Error Resume Next
            r = CBool({text})
            Debug.Print Err.Number
            Debug.Print TypeName(r) & " " & r
            Err.Clear
            s = {text}
            b = s
            Debug.Print Err.Number
            Debug.Print b
            """);
        var number = new Vb6Value((long)error);
        AssertDebugLog([number, new Vb6Value(error == 0 ? $"Boolean {expected}" : "Empty "), number, new Vb6Value(expected)]);
    }
}
