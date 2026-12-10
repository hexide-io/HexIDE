using Antlr4.Runtime;

namespace HexIDE.Runtime.Tests;

internal sealed class LexerPredicateProbe
{
    private const int Repetitions = 64;
    private const string Literal = """
        "A string with ""doubled quotes"", numbers 123 and punctuation."
        """;

    internal static readonly string Source = "Sub Main()\n"
        + string.Concat(Enumerable.Repeat(
            $"    message = {Literal} & _\n        12345 ' a comment with text and digits 678\n", Repetitions))
        + "    Debug.Print [_]\nEnd Sub\n";

    private readonly HashSet<(int TokenStart, int Position)> predicateMisses = [];

    internal void Record(Lexer lexer)
    {
        // In ANTLR 4.13.1's C# runtime ComputeTargetState is non-virtual. While computing an edge,
        // ANTLR speculatively consumes its character before calling Sempred and leaves the edge uncached,
        // regardless of what other tests have already lexed. Several predicates can be reached on the same edge.
        // The left-edge scan covers token-start predicates.
        var position = lexer.InputStream.Index;
        if (position > lexer.TokenStartCharIndex)
            predicateMisses.Add((lexer.TokenStartCharIndex, position));
    }

    internal void CheckWarmPass(Lexer lexer, int stringLiteralType)
    {
        lexer.GetAllTokens();
        lexer.Reset();
        predicateMisses.Clear();

        var tokens = lexer.GetAllTokens();
        tokens.Count(token => token.Type == stringLiteralType && token.Text == Literal).Should().Be(Repetitions);
        // The single bracketed underscore reaches BRACKETED_UNDERSCORE's predicate once.
        // The repeated lines contain only ASCII, so their ordinary character edges can all be cached.
        predicateMisses.Count.Should().Be(1, "only the bracketed underscore should need a predicate on the warm pass");
    }
}
