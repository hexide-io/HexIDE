using Antlr4.Runtime;
using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

// These tests clear the DFA every parser shares, so no other class may parse while they run. A cold DFA is the case
// that paid in #6207: warm, a shape already predicted costs nothing.
[CollectionDefinition(DisableParallelization = true)]
public sealed class NestedCallPredictionCollection;

/// <summary>
/// Calls nested in each other's arguments parse in about linear time (#6207). In pure SLL each level multiplied the
/// time by about 15, so a call twelve deep would have taken hours. With the argument-list decisions predicted in LL
/// it takes under a second, and the timeout fails the old behaviour in a minute rather than a day.
/// </summary>
/// <remarks>
/// <para>Timed on purpose. ANTLR's lookahead counts (<c>DecisionInfo.SLL_TotalLook</c>, <c>SLL_ATNTransitions</c>) grew only
/// linearly with depth while the time exploded: on main, depth 3 to 4 took them from 51 to 78 and 26 to 33 while the
/// parse went from about 1 s to 12 s. The cost was in merging prediction contexts, which no count reports, so a
/// count-based guard passes on the broken code.</para>
/// <para>Keep the margin wide. The fixed parse takes under a second on Windows, slower CI runners take a few times
/// that, and the broken one would take hours.</para>
/// </remarks>
[Collection(typeof(NestedCallPredictionCollection))]
public class NestedCallPredictionTests
{
    [Theory(Timeout = 60_000)]
    [InlineData("Pair({0}, 1)")]
    [InlineData("Wrap({0})")]
    [InlineData("UCase({0})")]
    public async Task A_call_nested_twelve_deep_stays_on_the_SLL_path(string level)
    {
        var source = "Option Explicit\n\nPublic Function Chain(ByVal x As Variant) As Variant\n    Chain = "
            + Nest(level, 12) + "\nEnd Function\n";
        ClearDfa();

        var (diagnostics, tree, report) = await Task.Run(() => VbDiagnosticsProvider.GetDiagnosticsAndTreeReported(source),
            TestContext.Current.CancellationToken);

        diagnostics.Should().BeEmpty();
        tree.Should().NotBeNull();
        report.Prediction.Should().Be(ParsePrediction.Sll, "the SLL stage succeeds and its tree is kept");
    }

    [Fact(Timeout = 60_000)]
    public async Task A_call_nested_twelve_deep_in_an_output_list_stays_on_the_SLL_path()
    {
        var source = "Sub Main()\n    Debug.Print " + Nest("Pair({0}, 1)", 12) + "\nEnd Sub\n";
        ClearDfa();

        var (diagnostics, _, report) = await Task.Run(() => VbDiagnosticsProvider.GetDiagnosticsAndTreeReported(source),
            TestContext.Current.CancellationToken);

        diagnostics.Should().BeEmpty();
        report.Prediction.Should().Be(ParsePrediction.Sll);
    }

    // Only the decisions that look ahead across an argument list are predicted in LL. #2038's decisions,
    // implicitCallStmt_InStmt and valueStmt's operator loop, cost seconds in LL and must stay SLL.
    [Fact]
    public void Only_the_argument_list_decisions_are_predicted_in_LL()
    {
        var atn = VisualBasic6Parser._ATN;
        var inLl = ArgumentListPrediction.Decisions(atn, VisualBasic6Parser.RULE_valueStmt, VisualBasic6Parser.RULE_argsCall,
            VisualBasic6Parser.RULE_iCS_S_ProcedureOrArrayCall);

        var rules = Enumerable.Range(0, inLl.Length).Where(d => inLl[d])
            .Select(d => VisualBasic6Parser.ruleNames[atn.decisionToState[d].ruleIndex]).ToList();
        rules.Distinct().Should().BeEquivalentTo(["valueStmt", "argsCall", "iCS_S_ProcedureOrArrayCall"]);
        rules.Count(r => r == "valueStmt").Should().Be(1, "only valueStmt's start decision, not its operator loop");
    }

    private static string Nest(string level, int depth)
    {
        var expression = "x";
        for (var i = 0; i < depth; i++)
            expression = string.Format(level, expression);
        return expression;
    }

    private static void ClearDfa() =>
        new VisualBasic6Parser(new CommonTokenStream(new VisualBasic6Lexer(new AntlrInputStream("")))).Interpreter.ClearDFA();
}
