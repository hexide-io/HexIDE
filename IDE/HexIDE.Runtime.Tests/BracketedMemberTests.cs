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

    [Fact]
    public void OrdinaryBracketedNameKeepsFollowingOperatorOutsideName()
    {
        var interpreter = new BasicInterpreter(new MockStdLib(debug, written, dialogs), context, rootEnv, "");
        var sum = interpreter.ParseValueStmt("[Print] + 1").Should().BeOfType<VB6Parser.VsAddContext>().Subject;
        sum.valueStmt(0).GetText().Should().Be("[Print]");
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
    [InlineData("Bar = 1\n    [_] = 5", "[_]", 5L, "E.[_]", 5L)]
    [InlineData("[_]\n    Baz", "[_]", 0L, "Baz", 1L)]
    [InlineData("[Ver1.5] = 15\n    Ver2 = 20", "[Ver1.5]", 15L, "E.[Ver1.5]", 15L)]
    [InlineData("[Ver1.5] = 15", "[Ver1.5] + 1", 16L)]
    [InlineData("[a!b] = 4", "[a!b]", 4L, "E.[a!b]", 4L)]
    [InlineData("[a b] = 3", "[a b]", 3L)]
    [InlineData("[] = 7")]
    public async Task EnumMemberWithBracketedTextCanBeDeclaredAndRead(
        string members, string? read = null, long expected = 0, string? otherRead = null, long otherExpected = 0)
    {
        // Native and p-code builds and reads measured in https://github.com/hexide-io/HexIDE/issues/5833.
        var reads = read is null ? "" : $"v = {read}\n    Debug.Print v";
        if (otherRead is not null)
            reads += $"\n    v = {otherRead}\n    Debug.Print v";

        await Run($"""
            Option Explicit

            Private Enum E
                {members}
            End Enum

            Sub Main()
                Dim v As E
                {reads}
            End Sub
            Main
            """);

        List<Vb6Value> expectedLog = read is null ? [] :
            otherRead is null ? [new Vb6Value(expected)] : [new Vb6Value(expected), new Vb6Value(otherExpected)];
        AssertDebugLog(expectedLog);
    }

    [Theory]
    [InlineData("Dim [Ver1.5] As Long")]
    // #5833 leaves reads of an empty bracketed name refused pending measurement.
    [InlineData("v = []")]
    [InlineData("v = E.[]")]
    public async Task UnsupportedBracketedNameStillFailsToParse(string statement)
    {
        Func<Task> run = () => Run($"""
            Private Enum E
                X = 1
            End Enum

            Sub Main()
                Dim v As E
                {statement}
            End Sub
            Main
            """);
        await run.Should().ThrowAsync<VBCompileErrorException>();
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
        var error = (await run.Should().ThrowAsync<VBCompileErrorException>()).Which;
        error.ParserDetail.Should().EndWith("Offending symbol: " + offendingSymbol);
    }
}
