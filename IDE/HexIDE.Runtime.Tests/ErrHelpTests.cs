using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class ErrHelpTests : BaseVBTestFixture
{
    // #2527: vb6.exe SP6, native and p-code, en-GB oracle machine.
    [Theory]
    [InlineData("", "[]|0|Long|0|Long")]
    [InlineData("On Error Resume Next\nErr.Raise 5, \"src\", \"desc\", \"help.hlp\", 77", "[help.hlp]|77|Long|0|Long")]
    [InlineData("On Error Resume Next\nErr.Raise 5, , , \"help.hlp\", 77\nErr.Clear", "[]|0|Long|0|Long")]
    [InlineData("On Error Resume Next\nErr.Raise 5", "[]|1000005|Long|0|Long")]
    [InlineData("On Error Resume Next\nErr.Raise 1000", "[]|1000095|Long|0|Long")]
    [InlineData("On Error Resume Next\nDim x\nx = 1 / 0", "[]|1000011|Long|0|Long")]
    [InlineData("On Error Resume Next\nDim x As Integer\nx = 32767\nx = x + 1", "[]|1000006|Long|0|Long")]
    [InlineData("Err.HelpFile = \"mine.chm\"\nErr.HelpContext = 12", "[mine.chm]|12|Long|0|Long")]
    [InlineData("Err.HelpContext = \"13\"", "[]|13|Long|0|Long")]
    [InlineData("Err.HelpContext = 70000", "[]|70000|Long|0|Long")]
    [InlineData("On Error Resume Next\nErr.Raise 5, , , \"h.hlp\"", "[h.hlp]|1000005|Long|0|Long")]
    [InlineData("On Error Resume Next\nErr.Raise 5, , , , 9", "[]|9|Long|0|Long")]
    public async Task HelpProperties_MatchMeasuredRows(string setup, string expected)
    {
        await Run(setup + "\nDebug.Print \"[\" & Err.HelpFile & \"]|\" & Err.HelpContext & \"|\" & TypeName(Err.HelpContext) & \"|\" & Err.LastDllError & \"|\" & TypeName(Err.LastDllError)\n");
        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task LastDllError_IsReadOnly()
    {
        var action = async () => await Run("Err.LastDllError = 3\n");
        await action.Should().ThrowAsync<HexIDE.Runtime.Interpreter.VBCompileErrorException>()
            .WithMessage("*Can't assign to read-only property*");
    }
    [Theory]
    [InlineData("Err.HelpContext = 1.5")]
    [InlineData("Err.HelpContext = Null")]
    [InlineData("Err.HelpContext = \"abc\"")]
    [InlineData("Err.HelpFile = 12")]
    [InlineData("Err.Raise 5, , , 12")]
    [InlineData("Err.Raise 5, , , , 1.5")]
    public async Task UnmeasuredHelpConversions_AreExplicitlyRefused(string statement)
    {
        var action = async () => await Run(statement + "\n");
        await action.Should().ThrowAsync<NotImplementedException>().WithMessage("*not measured*#2527*");
    }

    // Every number from 1 to 65535 was asked in VB6 SP6's IDE: those that it has a text for have a topic of their own, and with a text of the program's own all have
    // (#8869, docs/vb6-fidelity-oracle/err-helpfile-err-helpcontext-and-err-lastdllerror.md).
    private static readonly int[] OwnTopics = [3, .. Range(5, 7), .. Range(9, 11), 13, 14, .. Range(16, 18), 20, 28, 35, .. Range(47, 49), .. Range(51, 55), .. Range(57, 59),
        .. Range(61, 63), 67, 68, 70, 71, .. Range(74, 76), .. Range(91, 98), 321, 322, 325, .. Range(380, 383), 385, 387, 393, 394, .. Range(422, 424), 429, 430, 432, 438, 440,
        442, 443, .. Range(445, 455), .. Range(457, 463), 481, 482, 735, 744, 746];

    private static IEnumerable<int> Range(int first, int last) => Enumerable.Range(first, last - first + 1);

    [Fact]
    public async Task HelpContext_of_every_number()
    {
        await Run("Dim n\nOn Error Resume Next\nFor n = 1 To 800\nErr.Clear\nErr.Raise n\nDebug.Print Err.HelpContext\nNext");

        AssertDebugLog([.. Range(1, 800).Select(n => new Vb6Value(1000000L + (OwnTopics.Contains(n) ? n : 95)))]);
    }

    [Theory]
    [InlineData("Err.Raise n, , \"own text\"")]
    [InlineData("Err.Raise n, , \"\"")]
    [InlineData("Err.Description = \"set before\": Err.Raise n")]
    public async Task HelpContext_with_a_text(string raise)
    {
        int[] numbers = [1, 3, 100, 500, 513, 746, 747, 999, 1000, 5000, 31999, 65535];
        await Run($"Dim n\nOn Error Resume Next\nFor Each n In Array({string.Join(", ", numbers)})\nErr.Clear\n{raise}\nDebug.Print Err.HelpContext\nNext");

        AssertDebugLog([.. numbers.Select(n => new Vb6Value(1000000L + n))]);
    }

    [Theory]
    [InlineData("Err.Raise 5, \"s\", \"x\", \"h.hlp\", 7", "5|s|x|7")]
    [InlineData("Err.Raise 65535, \"s\", \"x\", \"h.hlp\", 7", "65535|s|x|7")]
    [InlineData("Err.Raise 0, \"s\", \"x\", \"h.hlp\", 7", "5|Project1|Invalid procedure call or argument|1000005")]
    [InlineData("Err.Raise 65536, \"s\", \"x\", \"h.hlp\", 7", "5|Project1|Invalid procedure call or argument|1000005")]
    [InlineData("Err.Source = \"before\": Err.Description = \"set before\": Err.HelpContext = 9: Err.Raise 5", "5|before|set before|9")]
    [InlineData("Err.Source = \"before\": Err.Description = \"set before\": Err.HelpContext = 9: Err.Raise 0", "5|before|set before|9")]
    [InlineData("Err.HelpContext = 9: Err.Clear: Err.Raise 5", "5|Project1|Invalid procedure call or argument|1000005")]
    public async Task What_is_given_and_what_was_set_before(string raise, string expected)
    {
        await Run($"On Error Resume Next\n{raise}\nDebug.Print Err.Number & \"|\" & Err.Source & \"|\" & Err.Description & \"|\" & Err.HelpContext");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("Fail\nError 13", "13|Project1|Type mismatch")]
    [InlineData("Fail\nx = 1 / z", "11|Project1|Division by zero")]
    [InlineData("Fail\nErr.Raise 13", "13|f|from f")]
    [InlineData("Err.Raise 1000, , \"x\"\nError 13", "13|Project1|Type mismatch")]
    public async Task Its_source_and_text(string statements, string expected)
    {
        await Run($"Dim x, z\nz = 0\nOn Error Resume Next\n{statements}\nDebug.Print Err.Number & \"|\" & Err.Source & \"|\" & Err.Description\nSub Fail()\nErr.Raise 1001, \"f\", \"from f\"\nEnd Sub");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // A second error without an Err.Clear: `Err.Raise` keeps what the first one left, and VB6's own errors don't.
    [Theory]
    [InlineData("Err.Raise 5\nErr.Raise 1000", "1000|1000005|")]
    [InlineData("Err.Raise 5\nErr.Raise 1000, , \"x\"", "1000|1000005|")]
    [InlineData("Err.Raise 5\nErr.Raise vbObjectError + 5", "-2147221499|1000005|")]
    [InlineData("Err.Raise 5\nErr.Raise 1000, , \"x\", \"h.hlp\", 7", "1000|7|h.hlp")]
    [InlineData("Err.Raise 5, , , \"h.hlp\", 7\nErr.Raise 1000", "1000|7|h.hlp")]
    [InlineData("Err.Raise 5, , , \"h.hlp\", 7\nErr.Raise 1000, , \"x\", \"i.hlp\"", "1000|7|i.hlp")]
    [InlineData("Err.Raise 5, , , \"h.hlp\", 7\nx = 1 / z", "11|1000011|")]
    [InlineData("Err.Raise 5, , , \"h.hlp\", 7\nError 13", "13|1000013|")]
    [InlineData("x = 1 / z\nErr.Raise 5", "5|1000011|")]
    [InlineData("Error 13\nErr.Raise 1000", "1000|1000013|")]
    [InlineData("Err.Raise 5\nFail", "1001|1000005|")]
    [InlineData("Fail\nErr.Raise 5", "5|1001001|")]
    [InlineData("Err.Raise 100\nErr.Raise 5", "5|1000095|")]
    [InlineData("Err.Raise 5\nErr.Number = 6\nErr.Raise 1000", "1000|1000005|")]
    [InlineData("Err.Raise 5\nErr.HelpContext = 0\nErr.Raise 1000", "1000|1001000|")]
    [InlineData("Err.HelpFile = \"s.hlp\"\nErr.HelpContext = 9\nErr.Raise 0", "5|9|s.hlp")]
    [InlineData("Err.HelpFile = \"s.hlp\"\nx = 1 / z", "11|1000011|")]
    [InlineData("Err.Raise 5\nOn Error Resume Next\nErr.Raise 1000", "1000|1000095|")]
    public async Task What_the_last_error_left(string statements, string expected)
    {
        await Run($"Dim x, z\nz = 0\nOn Error Resume Next\n{statements}\nDebug.Print Err.Number & \"|\" & Err.HelpContext & \"|\" & Err.HelpFile\nSub Fail()\nErr.Raise 1001, \"f\", \"from f\"\nEnd Sub");

        AssertDebugLog([new Vb6Value(expected)]);
    }
}
