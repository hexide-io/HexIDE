using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Calls nested in each other's arguments parse in about linear time (#6207). In pure SLL each level multiplied the
/// time by about 15, and F5 waited about three minutes on a call five deep. With SLL's conflict-check merges cached, a
/// call twelve deep takes under a second, and the timeout fails the old behaviour in a minute rather than a day.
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

    // #6960: while argument lists were predicted in LL, each one needed a full-context prediction, which ANTLR never
    // caches, so 40 lines like these took 1 to 2.6 s to parse with the prediction cache warm. SLL makes none.
    [Fact]
    public void An_SLL_parse_of_calls_with_arguments_makes_no_full_context_prediction()
    {
        const string line = "    MsgBox \"Item \" & CStr(i) & \" of \" & Format$(Total(i, j), \"0.00\") & vbCrLf"
            + " & Trim$(Mid$(s, 1, Len(s) - 1)) & \" done\", vbOKOnly + vbInformation, \"T\"\n";
        var source = "Sub Main()\n" + string.Concat(Enumerable.Repeat(line, 40)) + "End Sub\n";
        var parser = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream(source))));
        parser.Profile = true;   // first: the cache keeps a profiling simulator profiling
        parser.CacheSllConflictMerges();
        parser.RemoveErrorListeners();
        parser.Interpreter.PredictionMode = PredictionMode.SLL;
        parser.ErrorHandler = new BailErrorStrategy();

        parser.startRule();

        parser.ParseInfo.getDecisionInfo().Sum(d => d.LL_Fallback).Should().Be(0);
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
