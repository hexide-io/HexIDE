using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Calls nested in each other's arguments parse in about linear time (#6207). In pure SLL each level multiplied the
/// time by about 15, and F5 waited about three minutes on a call five deep. With the argument-list decisions predicted
/// in LL a call twelve deep takes under a second, and the timeout fails the old behaviour in a minute rather than a day.
/// The tests clear the DFA every parser shares, so they run in the parser-cost collection, with no other class parsing.
/// </summary>
/// <remarks>
/// <para>Timed on purpose. ANTLR's lookahead counts (<c>DecisionInfo.SLL_TotalLook</c>, <c>SLL_ATNTransitions</c>) grew only
/// linearly with depth while the time exploded: on main, depth 3 to 4 took them from 51 to 78 and 26 to 33 while the
/// parse went from about 1 s to 12 s. The cost was in merging prediction contexts, which no count reports, so a
/// count-based guard passes on the broken code.</para>
/// <para>Keep the margin wide. The fixed parse takes under a second on Windows, slower CI runners take a few times
/// that, and the broken one would take hours.</para>
/// </remarks>
[Collection(typeof(ParserPredictionCollection))]
public class NestedCallPredictionTests : BaseVBTestFixture
{
    [Theory(Timeout = 60_000)]
    [InlineData("Pair({0}, 1)")]
    [InlineData("Wrap({0})")]
    [InlineData("UCase({0})")]
    public async Task F5_starts_a_call_nested_twelve_deep_on_the_SLL_path(string level)
    {
        var source = Module(Nest(level, 12)) + "\nSub Main()\n    Debug.Print Chain(\"7\")\nEnd Sub\n";
        ClearDfa();

        var vb = await Task.Run(() => new BasicInterpreter(new MockStdLib(debug, written, dialogs, SettingsStore), context,
            rootEnv, source, "Module1"), TestContext.Current.CancellationToken);
        await vb.RunStartupSubMain();

        vb.ModuleParsePredictionMode.Should().Be(PredictionMode.SLL, "the SLL stage succeeds and its tree is kept");
        AssertDebugLog([new Vb6Value("7")]);
    }

    [Fact(Timeout = 60_000)]
    public async Task The_syntax_check_passes_a_call_nested_twelve_deep()
    {
        var source = Module(Nest("Pair({0}, 1)", 12));
        ClearDfa();

        var check = () => Task.Run(() => new SyntaxChecker().Run(source), TestContext.Current.CancellationToken);

        await check.Should().NotThrowAsync();
    }

    // Only the decisions that look ahead across an argument list are predicted in LL. #2038's decisions,
    // implicitCallStmt_InStmt and valueStmt's operator loop, cost seconds in LL and must stay SLL.
    [Fact]
    public void Only_the_argument_list_decisions_are_predicted_in_LL()
    {
        var atn = VB6Parser._ATN;
        var inLl = ArgumentListPrediction.Decisions(atn, VB6Parser.RULE_valueStmt, VB6Parser.RULE_argsCall,
            VB6Parser.RULE_iCS_S_ProcedureOrArrayCall);

        var rules = Enumerable.Range(0, inLl.Length).Where(d => inLl[d])
            .Select(d => VB6Parser.ruleNames[atn.decisionToState[d].ruleIndex]).ToList();
        rules.Distinct().Should().BeEquivalentTo(["valueStmt", "argsCall", "iCS_S_ProcedureOrArrayCall"]);
        rules.Count(r => r == "valueStmt").Should().Be(1, "only valueStmt's start decision, not its operator loop");
    }

    private static string Module(string expression) =>
        "Option Explicit\n\nPrivate Function Pair(ByVal a As Variant, ByVal b As Variant) As Variant\n    Pair = a\nEnd Function\n\n"
        + "Private Function Wrap(ByVal a As Variant) As Variant\n    Wrap = a\nEnd Function\n\n"
        + "Public Function Chain(ByVal x As Variant) As Variant\n    Chain = " + expression + "\nEnd Function\n";

    private static string Nest(string level, int depth)
    {
        var expression = "x";
        for (var i = 0; i < depth; i++)
            expression = string.Format(level, expression);
        return expression;
    }

    private static void ClearDfa() =>
        new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream("")))).Interpreter.ClearDFA();
}
