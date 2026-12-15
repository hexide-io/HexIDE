using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using Antlr4.Runtime.Dfa;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// ANTLR's prediction with SLL's conflict check made affordable (#6960, #6207). Every decision is predicted in the
/// parse's own mode. The language server's grammar has the same class.
/// </summary>
/// <remarks>
/// <para>In pure SLL mode, ANTLR 4.13.1 checks a reach set for a conflict by copying its configurations without their
/// predicates whenever any configuration carries one (<c>PredictionMode.HasSLLConflictTerminatingPrediction</c>). It
/// merges the copies with no merge cache, so a nested call's prediction-context graphs were merged again from scratch at
/// every lookahead token, and each level of nesting multiplied the time by about 15 (#6207). This class makes the same
/// check with the copies merged through a cache kept for one prediction. Each merge is computed once, and the
/// predictions are the ones ANTLR makes.</para>
/// <para>The copy is a full-context set, so its merges keep the root that SLL's own sets treat as a wildcard. It has a
/// cache of its own: sharing the prediction's cache mixes the two kinds of merge and corrupts the contexts.</para>
/// <para>#6207 first avoided the copy by predicting argument lists in LL. ANTLR caches no full-context result, so
/// every argument list paid again on every parse: a module of 40 <c>MsgBox</c> calls took 1 to 2.6 s to parse with
/// the prediction cache warm, against 3 ms now (#6960).</para>
/// </remarks>
internal sealed class CachedSllPrediction : ParserATNSimulator
{
    private MergeCache? copyCache;

    private CachedSllPrediction(Parser parser, ParserATNSimulator current)
        : base(parser, parser.Atn, current.decisionToDFA, current.getSharedContextCache())
    {
    }

    /// <summary>
    /// The simulator to install in place of <paramref name="current"/>. A profiling parser gets a profiling one, so
    /// <c>Parser.ParseInfo</c> still reads what the parse did.
    /// </summary>
    internal static ParserATNSimulator For(Parser parser, ParserATNSimulator current) =>
        current is ProfilingATNSimulator ? new Profiled(parser) : new CachedSllPrediction(parser, current);

    public override int AdaptivePredict(ITokenStream input, int decision, ParserRuleContext outerContext)
    {
        copyCache = null;
        return base.AdaptivePredict(input, decision, outerContext);
    }

    // ParserATNSimulator.ComputeTargetState, with the conflict check below in place of ANTLR's.
    protected override DFAState ComputeTargetState(DFA dfa, DFAState previousD, int t)
    {
        var reach = ComputeReachSet(previousD.configSet, t, false);
        if (reach == null)
        {
            AddDFAEdge(dfa, previousD, t, ERROR);
            return ERROR;
        }
        var target = new DFAState(reach);
        var predictedAlt = GetUniqueAlt(reach);
        if (predictedAlt != ATN.INVALID_ALT_NUMBER)
        {
            target.isAcceptState = true;
            target.configSet.uniqueAlt = predictedAlt;
            target.prediction = predictedAlt;
        }
        else if (SllConflictTerminates(reach, PredictionMode, ref copyCache))
        {
            target.configSet.conflictingAlts = GetConflictingAlts(reach);
            target.requiresFullContext = true;
            target.isAcceptState = true;
            target.prediction = target.configSet.conflictingAlts.NextSetBit(0);
        }
        if (target.isAcceptState && target.configSet.hasSemanticContext)
        {
            PredicateDFAState(target, atn.GetDecisionState(dfa.decision));
            if (target.predicates != null)
                target.prediction = ATN.INVALID_ALT_NUMBER;
        }
        return AddDFAEdge(dfa, previousD, t, target);
    }

    /// <summary>
    /// <c>PredictionMode.HasSLLConflictTerminatingPrediction</c>, with the copy's merges cached in
    /// <paramref name="copyCache"/> for the rest of the prediction.
    /// </summary>
    internal static bool SllConflictTerminates(ATNConfigSet configSet, PredictionMode mode, ref MergeCache? copyCache)
    {
        if (PredictionMode.AllConfigsInRuleStopStates(configSet.configs))
            return true;
        if (mode == PredictionMode.SLL && configSet.hasSemanticContext)
        {
            copyCache ??= new MergeCache();
            var copy = new ATNConfigSet();
            foreach (var config in configSet.configs)
                copy.Add(new ATNConfig(config, SemanticContext.Empty.Instance), copyCache);
            configSet = copy;
        }
        var altSets = PredictionMode.GetConflictingAltSubsets(configSet.configs);
        return PredictionMode.HasConflictingAltSet(altSets)
            && !PredictionMode.HasStateAssociatedWithOneAlt(configSet.configs);
    }

    private sealed class Profiled(Parser parser) : ProfilingATNSimulator(parser)
    {
        private MergeCache? copyCache;

        public override int AdaptivePredict(ITokenStream input, int decision, ParserRuleContext outerContext)
        {
            copyCache = null;
            return base.AdaptivePredict(input, decision, outerContext);
        }

        // The same as the outer class's, recording the state as ProfilingATNSimulator's own override does.
        protected override DFAState ComputeTargetState(DFA dfa, DFAState previousD, int t)
        {
            var reach = ComputeReachSet(previousD.configSet, t, false);
            if (reach == null)
            {
                AddDFAEdge(dfa, previousD, t, ERROR);
                currentState = ERROR;
                return ERROR;
            }
            var target = new DFAState(reach);
            var predictedAlt = GetUniqueAlt(reach);
            if (predictedAlt != ATN.INVALID_ALT_NUMBER)
            {
                target.isAcceptState = true;
                target.configSet.uniqueAlt = predictedAlt;
                target.prediction = predictedAlt;
            }
            else if (SllConflictTerminates(reach, PredictionMode, ref copyCache))
            {
                target.configSet.conflictingAlts = GetConflictingAlts(reach);
                target.requiresFullContext = true;
                target.isAcceptState = true;
                target.prediction = target.configSet.conflictingAlts.NextSetBit(0);
            }
            if (target.isAcceptState && target.configSet.hasSemanticContext)
            {
                PredicateDFAState(target, atn.GetDecisionState(dfa.decision));
                if (target.predicates != null)
                    target.prediction = ATN.INVALID_ALT_NUMBER;
            }
            currentState = AddDFAEdge(dfa, previousD, t, target);
            return currentState;
        }
    }
}
