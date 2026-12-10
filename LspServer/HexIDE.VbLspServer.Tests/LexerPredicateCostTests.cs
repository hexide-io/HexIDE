using Antlr4.Runtime;
using HexIDE.Runtime.Tests;

namespace HexIDE.VbLspServer.Tests;

public class LexerPredicateCostTests
{
    [Fact]
    public void Warm_lexer_avoids_predicate_DFA_misses_in_common_tokens()
    {
        var probe = new LexerPredicateProbe();
        var lexer = new CountingLexer(new AntlrInputStream(LexerPredicateProbe.Source), probe);

        probe.CheckWarmPass(lexer, VisualBasic6Lexer.STRINGLITERAL);
    }

    private sealed class CountingLexer(ICharStream input, LexerPredicateProbe probe) : VisualBasic6Lexer(input)
    {
        public override bool Sempred(RuleContext context, int ruleIndex, int predIndex)
        {
            probe.Record(this);
            return base.Sempred(context, ruleIndex, predIndex);
        }
    }
}
