using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Timing-based parser cost tests must not compete with the corpus lanes.
[CollectionDefinition(DisableParallelization = true)]
public sealed class ParserPredictionCollection;

public class ParserPredictionTests : BaseVBTestFixture
{
    [Fact]
    public void LongConcatenations_ModuleStartupCompletesInSll()
    {
        // #2038's measured workload: forty lines with twenty concatenation terms each.
        var line = "Debug.Print \"a\"" + string.Concat(Enumerable.Range(0, 10)
            .Select(i => $" & Hour(d) & \":{i}\""));
        var code = "Dim d As Date\n" + string.Join("\n", Enumerable.Repeat(line, 40)) + "\n";
        var vb = new BasicInterpreter(new MockStdLib(debug, written, dialogs), context,
            new ExecutionEnvironment(), code);

        // #3259: guard the startup path directly; a runner pause must not decide the result.
        var predictionMode = vb.ModuleParsePredictionMode == PredictionMode.SLL ? "SLL"
            : vb.ModuleParsePredictionMode == PredictionMode.LL ? "LL" : "unknown";
        predictionMode.Should().Be("SLL");
        vb.PrePass.topLevelBlocks.Should().NotBeEmpty();
    }

    // #7988: a colon that ends a block's last line belongs to whatever closes the block. Shared between the two, it sent the whole
    // module to the LL pass, and a module of 3,600 lines took 7 seconds to load.
    [Theory]
    [InlineData("x = 1:")]
    [InlineData("x = 1: ")]
    [InlineData("x = 1::")]
    [InlineData("x = 1: ' a remark")]
    [InlineData("Foo:\nx = 1: Foo:")]
    [InlineData("If x = 1 Then\nx = 2:\nElseIf x = 2 Then\nx = 3:\nElse\nx = 4:\nEnd If")]
    [InlineData("Select Case x\nCase 1\nx = 2:\nCase 2: x = 3:\nCase Else\nx = 4:\nEnd Select")]
    [InlineData("Do\nx = 1:\nLoop Until x = 1")]
    [InlineData("Do While x = 1\nx = 2:\nLoop")]
    [InlineData("While x = 1\nx = 2:\nWend")]
    [InlineData("For x = 1 To 2\ny = x:\nNext")]
    [InlineData("For Each x In Array(1)\ny = x:\nNext")]
    [InlineData("With Err\nx = 1:\nEnd With")]
    [InlineData("x = 1:\n10")]
    [InlineData("x = 1:\n10::")]
    [InlineData("x = 1:\nSkip: If x = 1 Then\nx = 2:\nDone: End If")]
    public async Task AColonAtABlocksEnd_ParsesInOnePass(string body)
    {
        foreach (var (header, end) in new[] { ("Sub P()", "End Sub"), ("Function P()", "End Function"), ("Property Get P()", "End Property") })
        {
            var code = $"Sub Foo()\nEnd Sub\n{header}\nDim x, y\n{body}\n{end}\nDebug.Print \"done\":\n";
            var vb = new BasicInterpreter(new MockStdLib(debug, written, dialogs), context, new ExecutionEnvironment(), code);

            vb.ModuleParsePredictionMode.Should().BeSameAs(PredictionMode.SLL, header);
        }

        await Run($"Sub Foo()\nEnd Sub\nSub P()\nDim x, y\n{body}\nEnd Sub\nP\nDebug.Print \"done\"");
        AssertDebugLog([new("done")]);
    }

    [Fact]
    public async Task CallAndArrayAmbiguity_StillRuns()
    {
        await Run("Dim a(2) As Integer\na(1) = 7\nDebug.Print a(1)\nDebug.Print Hour(#12:00:00#)\n");
        debug.Count.Should().Be(2);
    }
    [Theory]
    [InlineData("Foo(1)")]
    [InlineData("obj.Items(5)")]
    [InlineData("Foo(a:=1, b:=2)")]
    public void ImmediateEntries_PreserveLlTrees(string expression)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug, written, dialogs), context, rootEnv, "");
        var expressionParser = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream(expression))));
        vb.ParseValueStmt(expression).ToStringTree(expressionParser).Should().Be(expressionParser.valueStmt().ToStringTree(expressionParser));
        var statement = "x = " + expression;
        var statementParser = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream(statement))));
        vb.TryParseStatement(statement)!.ToStringTree(statementParser).Should().Be(statementParser.blockStmt().ToStringTree(statementParser));
    }

    [Fact]
    public void ImmediateEntries_PreserveErrorPolicies()
    {
        var vb = new BasicInterpreter(new MockStdLib(debug, written, dialogs), context, rootEnv, "");
        var parse = () => vb.ParseValueStmt("1 +");
        parse.Should().Throw<VBCompileErrorException>();
        vb.TryParseStatement("x = 1 +").Should().BeNull();
        var trailing = () => vb.ParseValueStmt("1 2");
        trailing.Should().Throw<VBCompileErrorException>();
        vb.TryParseStatement("x = 1 Then").Should().BeNull();
    }
}
