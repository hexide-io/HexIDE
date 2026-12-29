using Antlr4.Runtime;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// <c>Next j, i</c> closes two loops at once, and vb6.exe runs it as <c>Next j: Next i</c>, for For and For Each alike
/// (measured, #2393). No grammar rule can say that: the outer loop has no Next of its own, and how many loops one Next
/// closes depends on how many names it lists. So before the parse each comma in such a list becomes a statement
/// separator followed by a Next of its own, at the comma's position, and every other token keeps the position it had.
/// </summary>
/// <remarks>
/// Only a list VB6 compiles is expanded: a Next that starts a statement, then counters separated by commas.
/// <c>Next j,</c> and <c>Next , i</c> are left as they are, and stay the syntax errors vb6.exe reports. The LSP server's grammar has the same expansion, in <c>VbNextCounterList</c>.
/// A counter can be an array's element, a Type's field and a module's variable as well (measured, #7884 and #8943).
/// </remarks>
internal static class NextCounterList
{
    /// <summary>The lexer's tokens, with each comma of a Next's counter list expanded, and a head on a procedure's End
    /// given a statement (<see cref="ProcedureEndHeads"/>). Lexing happens here, so the lexer's error listeners must be
    /// attached first.</summary>
    public static CommonTokenStream Tokens(VB6Lexer lexer)
    {
        var tokens = ProcedureEndHeads.Expand(lexer.GetAllTokens());
        var commas = Commas(tokens);
        if (commas.Count == 0)
            return new CommonTokenStream(new ListTokenSource(tokens));
        var expanded = new List<IToken>(tokens.Count + 3 * commas.Count);
        for (var i = 0; i < tokens.Count; i++)
        {
            if (!commas.Contains(i))
            {
                expanded.Add(tokens[i]);
                continue;
            }
            expanded.Add(Synthetic(tokens[i], VB6Lexer.COLON, null));
            expanded.Add(Synthetic(tokens[i], VB6Lexer.NEXT, "Next"));
            // The grammar wants one space between Next and its name: the comma's own, past a line continuation.
            var after = i + 1;
            while (after < tokens.Count && tokens[after].Channel != TokenConstants.DefaultChannel)
                after++;
            if (after < tokens.Count && tokens[after].Type != VB6Lexer.WS)
                expanded.Add(Synthetic(tokens[i], VB6Lexer.WS, " "));
        }
        return new CommonTokenStream(new ListTokenSource(expanded));
    }

    // The indexes of the commas to expand.
    private static HashSet<int> Commas(IList<IToken> tokens)
    {
        var commas = new HashSet<int>();
        for (var k = 0; k < tokens.Count; k++)
        {
            if (tokens[k].Type != VB6Lexer.NEXT || !StartsStatement(tokens, k) || Skip(tokens, k + 1) == k + 1)
                continue;
            ReadList(tokens, Skip(tokens, k + 1), commas);
        }
        return commas;
    }

    // The names up to the first thing that isn't one, which the parser then reports.
    private static void ReadList(IList<IToken> tokens, int p, HashSet<int> commas)
    {
        var comma = -1;
        for (var end = SkipCounter(tokens, p); end != p; end = SkipCounter(tokens, p))
        {
            if (comma >= 0)
                commas.Add(comma);
            if (end >= tokens.Count || tokens[end].Type != VB6Lexer.COMMA)
                return;
            comma = end;
            p = Skip(tokens, end + 1);
        }
    }

    // Past one counter: `i`, `i%`, `a(1)`, `t.N`, `u(1).I.K`, `Module1.i`, and `.N` inside a With (measured, #7884 and #8943).
    private static int SkipCounter(IList<IToken> tokens, int p)
    {
        var start = p;
        if (p < tokens.Count && tokens[p].Type == VB6Lexer.DOT)
            p++;
        if (!IsName(tokens, p))
            return start;
        while (true)
        {
            p = Skip(tokens, IsTypeHint(tokens, p + 1) ? p + 2 : p + 1);
            if (p < tokens.Count && tokens[p].Type == VB6Lexer.LPAREN)
                p = SkipIndex(tokens, p);
            if (p >= tokens.Count || tokens[p].Type != VB6Lexer.DOT || !IsName(tokens, p + 1))
                return p;
            p++;
        }
    }

    // Commas inside the index belong to the counter, including those in a nested call.
    private static int SkipIndex(IList<IToken> tokens, int open)
    {
        var depth = 1;
        for (var p = open + 1; p < tokens.Count; p++)
        {
            var at = tokens[p];
            if (at.Channel != TokenConstants.DefaultChannel)
                continue;
            if (at.Type is VB6Lexer.NEWLINE or VB6Lexer.COLON)
                break;
            if (at.Type == VB6Lexer.LPAREN)
                depth++;
            else if (at.Type == VB6Lexer.RPAREN && --depth == 0)
                return Skip(tokens, p + 1);
        }
        return open;
    }

    // Past white space and the hidden channel: a line continuation, a comment.
    private static int Skip(IList<IToken> tokens, int p)
    {
        while (p < tokens.Count && (tokens[p].Type == VB6Lexer.WS || tokens[p].Channel != TokenConstants.DefaultChannel))
            p++;
        return p;
    }

    private static int SkipBack(IList<IToken> tokens, int p)
    {
        while (p >= 0 && (tokens[p].Type == VB6Lexer.WS || tokens[p].Channel != TokenConstants.DefaultChannel))
            p--;
        return p;
    }

    // At the start of the module, after a line break or a colon, or after a line number that starts its line.
    private static bool StartsStatement(IList<IToken> tokens, int k)
    {
        var p = SkipBack(tokens, k - 1);
        if (p >= 0 && tokens[p].Type == VB6Lexer.INTEGERLITERAL)
            p = SkipBack(tokens, p - 1);
        return p < 0 || tokens[p].Type is VB6Lexer.NEWLINE or VB6Lexer.COLON;
    }

    private static bool IsName(IList<IToken> tokens, int p) =>
        p < tokens.Count && tokens[p].Type is not (VB6Lexer.NEWLINE or VB6Lexer.COLON or VB6Lexer.COMMA or VB6Lexer.WS
            or VB6Lexer.LPAREN or TokenConstants.EOF) && !IsTypeHint(tokens, p);

    private static bool IsTypeHint(IList<IToken> tokens, int p) =>
        p < tokens.Count && tokens[p].Type is VB6Lexer.AMPERSAND or VB6Lexer.AT or VB6Lexer.DOLLAR or VB6Lexer.EXCLAMATIONMARK
            or VB6Lexer.HASH or VB6Lexer.PERCENT;

    private static CommonToken Synthetic(IToken comma, int type, string? text)
    {
        var token = new CommonToken(comma) { Type = type };
        if (text is not null)
            token.Text = text;
        return token;
    }
}
