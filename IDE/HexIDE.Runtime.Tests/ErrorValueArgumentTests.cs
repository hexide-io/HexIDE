using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An Error value given where a library function takes a number (#7992): 13, Type mismatch, where <c>CInt</c> takes the
/// number out of it. Measured on vb6.exe SP6, native, p-code and the IDE agreeing.
/// </summary>
public class ErrorValueArgumentTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("UBound(b, CVErr(1))")]
    [InlineData("UBound(b, CVErr(2))")]
    [InlineData("LBound(b, CVErr(1))")]
    [InlineData("RGB(CVErr(5), 0, 0)")]
    [InlineData("RGB(0, CVErr(5), 0)")]
    [InlineData("QBColor(CVErr(5))")]
    [InlineData("Partition(CVErr(5), 0, 10, 2)")]
    [InlineData("Partition(5, CVErr(0), 10, 2)")]
    [InlineData("FormatNumber(1, CVErr(2))")]
    [InlineData("FormatPercent(1, 0, CVErr(1))")]
    [InlineData("FormatDateTime(#1/2/2003#, CVErr(1))")]
    [InlineData("StrComp(\"a\", \"A\", CVErr(1))")]
    [InlineData("InStr(1, \"aA\", \"A\", CVErr(1))")]
    [InlineData("Filter(Array(\"a\"), \"A\", True, CVErr(1))")]
    [InlineData("Error(CVErr(5))")]
    [InlineData("Error$(CVErr(5))")]
    [InlineData("Format(CVErr(5))")]
    [InlineData("Format(1, CVErr(5))")]
    [InlineData("Chr$(CVErr(65))")]
    [InlineData("String$(2, CVErr(65))")]
    public async Task It_is_a_type_mismatch(string expression)
    {
        await Run($"Dim b(1 To 3) As Long\nDim v\nv = \"kept\"\nOn Error Resume Next\nv = {expression}\nDebug.Print Err.Number\nDebug.Print v\n");
        AssertDebugLog([new Vb6Value(13L), "kept"]);
    }

    [Fact]
    public async Task An_explicit_conversion_still_takes_the_number()
    {
        await Run("Debug.Print CInt(CVErr(5))\nDebug.Print CLng(CVErr(5))\n");
        AssertDebugLog([5, new Vb6Value(5L)]);
    }
}
