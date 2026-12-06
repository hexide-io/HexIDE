using Antlr4.Runtime;
using Antlr4.Runtime.Atn;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// Predicts the decisions that look ahead across a whole argument list with LL, while the parse's first stage runs in
/// SLL (#6207). Every other decision keeps SLL. The language server's grammar has the same class.
/// </summary>
/// <remarks>
/// <para>In pure SLL mode, ANTLR's conflict check copies a decision's configurations without their predicates and
/// merges the copies with no merge cache (4.13.1's <c>PredictionMode.HasSLLConflictTerminatingPrediction</c>). Two
/// #3248 predicates, <c>StandaloneCallAhead</c> and <c>OutputBareNameAhead</c>, reach these decisions, so at each
/// lookahead token the prediction-context graphs of a nested call are merged again from scratch. Each level of
/// nesting multiplied the time by about 15: a call nested five deep held F5 for about three minutes.</para>
/// <para>LL mode makes no such copy. These decisions look ahead to the end of the outermost call, so they are the ones
/// that pay. The decisions #2038 needs in SLL, <c>implicitCallStmt_InStmt</c> and the operator loop of
/// <c>valueStmt</c>, are not among them.</para>
/// <para>The predicates stay as they are: made context-dependent, they no longer reach the outer decisions of an
/// output list, and #3248's adjacent-item cases split (#6207).</para>
/// </remarks>
internal sealed class ArgumentListPrediction : ParserATNSimulator
{
    private readonly bool[] inLl;

    private ArgumentListPrediction(Parser parser, ParserATNSimulator current, bool[] inLl)
        : base(parser, parser.Atn, current.decisionToDFA, current.getSharedContextCache()) => this.inLl = inLl;

    /// <summary>
    /// The simulator to install in place of <paramref name="current"/>. A profiling parser gets a profiling one, so
    /// <c>Parser.ParseInfo</c> still reads what the parse did.
    /// </summary>
    internal static ParserATNSimulator For(Parser parser, ParserATNSimulator current, bool[] inLl) =>
        current is ProfilingATNSimulator ? new Profiled(parser, inLl) : new ArgumentListPrediction(parser, current, inLl);

    public override int AdaptivePredict(ITokenStream input, int decision, ParserRuleContext outerContext)
    {
        if (!inLl[decision] || PredictionMode != PredictionMode.SLL)
            return base.AdaptivePredict(input, decision, outerContext);
        PredictionMode = PredictionMode.LL;
        try
        {
            return base.AdaptivePredict(input, decision, outerContext);
        }
        finally
        {
            PredictionMode = PredictionMode.SLL;
        }
    }

    private sealed class Profiled(Parser parser, bool[] inLl) : ProfilingATNSimulator(parser)
    {
        public override int AdaptivePredict(ITokenStream input, int decision, ParserRuleContext outerContext)
        {
            if (!inLl[decision] || PredictionMode != PredictionMode.SLL)
                return base.AdaptivePredict(input, decision, outerContext);
            PredictionMode = PredictionMode.LL;
            try
            {
                return base.AdaptivePredict(input, decision, outerContext);
            }
            finally
            {
                PredictionMode = PredictionMode.SLL;
            }
        }
    }

    /// <summary>
    /// The start decision of <paramref name="expressionRule"/>, and every decision in <paramref name="argumentRules"/>,
    /// as a flag per decision of <paramref name="atn"/>.
    /// </summary>
    internal static bool[] Decisions(ATN atn, int expressionRule, params int[] argumentRules)
    {
        var inLl = new bool[atn.NumberOfDecisions];
        if (atn.ruleToStartState[expressionRule].Transition(0).target is not DecisionState start)
            throw new InvalidOperationException("The expression rule no longer starts with a decision (#6207).");
        inLl[start.decision] = true;
        for (var decision = 0; decision < inLl.Length; decision++)
            if (Array.IndexOf(argumentRules, atn.decisionToState[decision].ruleIndex) >= 0)
                inLl[decision] = true;
        return inLl;
    }
}
