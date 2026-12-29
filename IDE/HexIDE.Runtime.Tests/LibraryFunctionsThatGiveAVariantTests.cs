using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A library function that gives a Variant is compared as one (#8987): beside a number, a text that is a number counts as that number in
/// <c>Select Case</c>, and one that isn't raises nothing. Measured on VB6 SP6, native and p-code, for all of the library's text functions.
/// </summary>
public class LibraryFunctionsThatGiveAVariantTests : BaseVBTestFixture
{
    // "16" is above 4 as a number and below it as text.
    [Theory]
    [InlineData("LeftB(\"16x\", 4)")]
    [InlineData("RightB(\"x16\", 4)")]
    [InlineData("Split(\"16,2\", \",\")(0)")]
    [InlineData("Filter(Array(\"16\"), \"1\")(0)")]
    [InlineData("MidB(\"x16\", 3)")]
    [InlineData("Left(\"16x\", 2)")]
    public async Task A_number_in_it_is_compared_as_a_number(string call)
    {
        await Run($"Select Case {call}\nCase Is > 4: Debug.Print \"above\"\nCase Else: Debug.Print \"else\"\nEnd Select\nDebug.Print {call} > 4\n");

        AssertDebugLog([new Vb6Value("above"), new Vb6Value(true)]);
    }

    // Each of these gives a String, so the Case is compared with it as text.
    [Theory]
    [InlineData("Replace(\"1x\", \"x\", \"6\")")]
    [InlineData("Join(Array(\"1\", \"6\"), \"\")")]
    [InlineData("StrReverse(\"61\")")]
    [InlineData("CStr(16)")]
    public async Task A_String_is_compared_as_text(string call)
    {
        await Run($"Select Case {call}\nCase Is > 4: Debug.Print \"above\"\nCase Else: Debug.Print \"else\"\nEnd Select\nDebug.Print {call} > 4\n");

        AssertDebugLog([new Vb6Value("else"), new Vb6Value(true)]);
    }

    [Theory]
    [InlineData("Environ(1)")]
    [InlineData("Error(5)")]
    [InlineData("Partition(16, 0, 100, 10)")]
    public async Task A_text_beside_a_number_raises_nothing(string call)
    {
        await Run($"Debug.Print {call} > 4\nDebug.Print 4 < {call}\n");

        AssertDebugLog([new Vb6Value(true), new Vb6Value(true)]);
    }
}
