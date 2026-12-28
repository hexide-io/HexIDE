using System;
using System.Collections.Generic;
using Antlr4.Runtime;
using HexIDE.Language;
using static VB6Lexer;

namespace HexIDE.Runtime.Running;

internal static class BreakpointLines
{
    // A blank line, or one with only a comment, which no program ever reaches: VB6 refuses both (measured, #8494,
    // docs/vb6-fidelity-oracle/the-vb6-ide-while-a-program-is-stopped.md).
    internal static bool HoldsNoCode(string text, int line)
    {
        if (line < 1) return false;
        var rest = text.AsSpan();
        while (--line > 0)
        {
            var end = rest.IndexOf('\n');
            if (end < 0) return false;
            rest = rest[(end + 1)..];
        }
        var stop = rest.IndexOf('\n');
        var code = (stop < 0 ? rest : rest[..stop]).Trim();
        return code.IsEmpty || code[0] == '\''
            || code.StartsWith("Rem", StringComparison.OrdinalIgnoreCase) && (code.Length == 3 || !char.IsLetterOrDigit(code[3]) && code[3] != '_');
    }

    // VB6 SP6 (#5296), docs/vb6-fidelity-oracle/a-breakpoint-on-a-procedures-end-line-or-its-header.md.
    // Read the editor's text without compiling it. The lexer's NEWLINE token ends a logical line, so a continued
    // declaration is considered at its first line and a colon in a string or comment is never a separator.
    internal static bool StartsLocalDim(string text, int line)
    {
        var codeStart = ReadOnlyRegions.HeaderEnd(text, 0);
        line -= text.AsSpan(0, codeStart).Count('\n');
        if (line < 1) return false;

        var lexer = new VB6Lexer(new AntlrInputStream(text[codeStart..]));
        lexer.RemoveErrorListeners();
        var tokens = new List<IToken>();
        var firstLine = 0;
        var inProcedure = false;
        while (true)
        {
            var token = lexer.NextToken();
            if (token.Type is NEWLINE or TokenConstants.EOF)
            {
                if (firstLine == line)
                    return inProcedure && IsDim(tokens);
                if (token.Type == TokenConstants.EOF) return false;
                inProcedure = InProcedureAfter(tokens, inProcedure);
                tokens.Clear();
                continue;
            }
            if (token.Channel != TokenConstants.DefaultChannel || token.Type == WS) continue;
            if (tokens.Count == 0)
            {
                firstLine = token.Line;
                if (firstLine > line) return false;
            }
            tokens.Add(token);
        }
    }

    private static bool IsDim(List<IToken> tokens)
    {
        // Empty statements beside a colon add no code to the line.
        var start = 0;
        var end = tokens.Count;
        while (start < end && tokens[start].Type == COLON) start++;
        while (end > start && tokens[end - 1].Type == COLON) end--;
        return end - start >= 2 && tokens[start].Type == DIM && HasName(tokens[start], tokens[start + 1])
            && tokens.FindIndex(start, end - start, static token => token.Type == COLON) < 0;
    }

    private static bool InProcedureAfter(List<IToken> tokens, bool inProcedure)
    {
        // A line number can precede a procedure's End (#2529).
        var start = tokens.Count > 0 && tokens[0].Type == INTEGERLITERAL ? 1 : 0;
        while (start < tokens.Count)
        {
            var end = tokens.FindIndex(start, static token => token.Type == COLON);
            if (end < 0) end = tokens.Count;
            if (start < end && tokens[start].Type is PRIVATE or PUBLIC or FRIEND or GLOBAL) start++;
            if (start < end && tokens[start].Type == STATIC) start++;
            if (start < end)
            {
                var head = tokens[start].Type;
                if (head is SUB or FUNCTION or PROPERTY_GET or PROPERTY_LET or PROPERTY_SET
                    && start + 1 < end && HasName(tokens[start], tokens[start + 1]))
                    inProcedure = true;
                else if (head is END_SUB or END_FUNCTION or END_PROPERTY)
                    inProcedure = false;
            }
            start = end + 1;
        }
        return inProcedure;
    }

    private static bool HasName(IToken keyword, IToken next) =>
        next.StartIndex > keyword.StopIndex + 1 && (next.Type == L_SQUARE_BRACKET || char.IsLetter(next.Text[0]));
}
