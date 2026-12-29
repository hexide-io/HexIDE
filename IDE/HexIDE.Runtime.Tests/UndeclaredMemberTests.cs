using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Measured native and p-code: docs/vb6-fidelity-oracle/an-undeclared-name-before-a-dot.md (#3780).
public class UndeclaredMemberTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("v = Nope.F()")]
    [InlineData("v = Nope.F(1)")]
    [InlineData("v = Nope.P")]
    [InlineData("Set o = Nope.P")]
    [InlineData("v = Nope.P.Q")]
    [InlineData("v = Nope!Key")]
    [InlineData("Nope.P = 5")]
    [InlineData("Nope.P.Q = 5")]
    [InlineData("Set Nope.P = Nothing")]
    [InlineData("Nope.F")]
    [InlineData("Call Nope.F")]
    [InlineData("With Nope\nv = .P\nEnd With")]
    public async Task UndeclaredReceiverRaisesTrappableObjectRequired(string statement)
    {
        await Run("On Error Resume Next\nv = \"unset\"\n" + statement + "\n" +
            "Debug.Print CStr(Err.Number)\nDebug.Print Err.Description\nDebug.Print v\n" +
            "Err.Clear\nDebug.Print TypeName(Nope)\nDebug.Print \"next\"");
        AssertDebugLog(["424", "Object required", "unset", "Empty", "next"]);
    }

    [Theory]
    [InlineData("v = Nope.F()")]
    [InlineData("Nope.F")]
    // On the left of an assignment (measured, #8527).
    [InlineData("Nope.P = 5")]
    [InlineData("Let Nope.P = 5")]
    [InlineData("Nope.P.Q = 5")]
    [InlineData("Nope!K = 5")]
    [InlineData("Set Nope.P = Nothing")]
    [InlineData("Set Nope.P = New Collection")]
    [InlineData("Set Nope.P.Q = Nothing")]
    [InlineData("Set Nope!K = Nothing")]
    [InlineData("Mid(Nope, 1) = \"a\"")]
    public async Task OptionExplicitStillRefusesUndeclaredReceiver(string statement)
    {
        var run = () => Run("Option Explicit\nDim v\nOn Error Resume Next\n" + statement);
        await run.Should().ThrowAsync<VBVariableNotDefinedException>().WithMessage("*Nope*");
    }

    // A name nothing declares, with an argument, is a call to VB6 (measured, #8527): a misspelt array is not a trappable 424.
    [Theory]
    [InlineData("Nope(1) = 5")]
    [InlineData("Set Nope(1) = Nothing")]
    [InlineData("Nope(1).P = 5")]
    [InlineData("Set Nope(1).P = Nothing")]
    public async Task AnUndeclaredArrayIsRefusedWithOrWithoutOptionExplicit(string statement)
    {
        foreach (var header in new[] { "", "Option Explicit\n" })
        {
            var run = () => Run(header + "On Error Resume Next\n" + statement);
            await run.Should().ThrowAsync<VBSubOrFunctionNotDefinedException>().WithMessage("*Nope*");
        }
    }

    // vb6.exe builds each, so what's wrong is found as the statement runs (#8527).
    [Theory]
    [InlineData("Now.P = 5", "424")]
    [InlineData("Dim Nope As Object\nNope.P = 5", "91")]
    [InlineData("Dim Nope As Object\nSet Nope.P = Nothing", "91")]
    [InlineData("Dim Nope\nNope.P = 5", "424")]
    public async Task OptionExplicitLeavesADeclaredReceiverToTheRun(string statements, string number)
    {
        await Run("Option Explicit\nOn Error Resume Next\n" + statements + "\nDebug.Print CStr(Err.Number)");
        AssertDebugLog([number]);
    }

    [Fact]
    public async Task RealModuleStillWins()
    {
        await RunModules("Debug.Print CStr(Real.F())", ("Real", "Public Function F() As Long\nF = 7\nEnd Function"));
        AssertDebugLog(["7"]);
    }

    [Theory]
    [InlineData("LoadResData.P", "LoadResData")]
    public async Task MissingIntrinsicStillRefuses(string expression, string name)
    {
        var run = () => Run("On Error Resume Next\nv = " + expression);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*" + name + "*implement*");
    }
}
