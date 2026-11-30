using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class BracketedMemberTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("record![_Field]")]
    [InlineData("record![Field]")]
    public void BracketedBangMemberParsesAsDictionaryAccess(string expression)
    {
        var interpreter = new BasicInterpreter(new MockStdLib(debug, written, dialogs), context, rootEnv, "");
        var call = interpreter.ParseValueStmt(expression).Should().BeOfType<VB6Parser.VsICSContext>().Subject;
        call.implicitCallStmt_InStmt().iCS_S_VariableOrProcedureCall().dictionaryCallStmt()
            .ambiguousIdentifier().GetText().Should().Be(expression.Split('!')[1]);
    }

    [Theory]
    [InlineData("Foo", 1L)]
    [InlineData("[_Sentinel]", 2L)]
    [InlineData("E1.[_Sentinel]", 2L)]
    public async Task BracketedEnumMemberCanBeDeclaredAndRead(string read, long expected)
    {
        // Declaration and rows B1/B3 in https://github.com/hexide-io/HexIDE/issues/5831.
        // See docs/vb6-fidelity-oracle/enums.md for the Enum value rule.
        await Run($"""
            Attribute VB_Name = "Module1"
            Option Explicit

            Public Enum E1
                Foo = 1
                [_Sentinel] = 2
            End Enum

            Sub Main()
                Dim v As E1
                v = {read}
                Debug.Print v
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Fact]
    public async Task BracketedEnumMembersCanBoundAForLoop()
    {
        // #5831, row B2.
        await Run("""
            Option Explicit

            Public Enum E1
                [_First] = 0
                [_Last] = 2
            End Enum

            Sub Main()
                Dim i As Long
                For i = [_First] To [_Last]
                    Debug.Print i
                Next
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(0L), new Vb6Value(1L), new Vb6Value(2L)]);
    }

    [Fact]
    public async Task OrdinaryEnumMemberStillResolvesBareAndQualified()
    {
        // docs/vb6-fidelity-oracle/enums.md, Enum G control.
        await Run("""
            Public Enum G
                E = 7
            End Enum

            Sub Main()
                Debug.Print E
                Debug.Print G.E
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(7L), new Vb6Value(7L)]);
    }

    [Theory]
    [InlineData("Dim [_x] As Long", "_x")]
    [InlineData("Dim x As Project.[_x]", "_x")]
    // #5831, rows D1–D5.
    [InlineData("Sub Main()\n    Dim [_x] As Long\nEnd Sub", "_x")]
    [InlineData("Private [_x] As Long", "_x")]
    [InlineData("Private Const [_C] As Long = 1", "_C")]
    [InlineData("Private Sub [_S]()\nEnd Sub", "_S")]
    [InlineData("Private Type T\n    [_f] As Long\nEnd Type", "_f")]
    public async Task UnderscoreLedBracketedDeclarationStillFailsToParse(string declaration, string offendingSymbol)
    {
        Func<Task> run = () => Run(declaration);
        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*Offending symbol: " + offendingSymbol);
    }
}
