using System;
using System.Linq;
using Antlr4.Runtime;
using HexIDE.Language;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// Finds, with the interpreter's lexer, whether a word stands where VB declares a name: after <c>Dim</c>, <c>Sub</c> or <c>Const</c>, after a comma among
/// variables, for a parameter, and at the start of a line inside a <c>Type</c> or an <c>Enum</c>. VB6's list never opens by itself there (measured, #8707).
/// </summary>
internal sealed class VbNewNames : INewNameReader
{
    private static readonly string[] AfterAnAccessWord =
        ["Sub", "Function", "Property", "Const", "Type", "Enum", "Event", "Declare", "WithEvents", "Static"];
    private static readonly string[] BeforeAParameter = ["ByVal", "ByRef", "Optional", "ParamArray"];
    private static readonly string[] NoMember = ["End", "Sub", "Function", "Property", "Static", "Friend", "Global", "Dim", "Const", "Declare", "Event", "Option", "Implements", "Attribute"];

    private enum Declares { Nothing, Variables, Parameters }

    public bool IsNewName(string source, int offset)
    {
        offset = Math.Clamp(offset, 0, source.Length);
        var lexer = new VB6Lexer(new AntlrInputStream(source[StatementStart(source, offset)..offset]));
        lexer.RemoveErrorListeners();
        var declares = Declares.Nothing;
        var depth = 0;
        var last = TokenConstants.EOF;
        for (var token = lexer.NextToken(); token.Type != TokenConstants.EOF; token = lexer.NextToken())
        {
            if (token.Channel != TokenConstants.DefaultChannel || token.Type is VB6Lexer.WS or VB6Lexer.NEWLINE)
                continue;
            // A member may be called Type or Event.
            var type = last == VB6Lexer.DOT ? VB6Lexer.IDENTIFIER : token.Type;
            switch (type)
            {
                case VB6Lexer.COLON: (declares, depth) = (Declares.Nothing, 0); break;
                case VB6Lexer.LPAREN: depth++; break;
                case VB6Lexer.RPAREN: depth--; break;
                case VB6Lexer.DIM or VB6Lexer.STATIC or VB6Lexer.CONST or VB6Lexer.PRIVATE or VB6Lexer.PUBLIC or VB6Lexer.GLOBAL:
                    declares = Declares.Variables;
                    break;
                case VB6Lexer.SUB or VB6Lexer.FUNCTION or VB6Lexer.PROPERTY_GET or VB6Lexer.PROPERTY_LET or VB6Lexer.PROPERTY_SET or VB6Lexer.EVENT:
                    declares = Declares.Parameters;
                    break;
            }
            last = type;
        }

        return last switch
        {
            VB6Lexer.DIM or VB6Lexer.CONST or VB6Lexer.GLOBAL or VB6Lexer.WITHEVENTS or VB6Lexer.TYPE or VB6Lexer.ENUM or VB6Lexer.EVENT or VB6Lexer.SUB
                or VB6Lexer.FUNCTION or VB6Lexer.PROPERTY_GET or VB6Lexer.PROPERTY_LET or VB6Lexer.PROPERTY_SET
                or VB6Lexer.BYVAL or VB6Lexer.BYREF or VB6Lexer.PARAMARRAY => true,
            VB6Lexer.PRIVATE or VB6Lexer.PUBLIC or VB6Lexer.FRIEND or VB6Lexer.STATIC => !Begins(AfterAnAccessWord),
            VB6Lexer.OPTIONAL => !Begins(BeforeAParameter),
            VB6Lexer.COMMA when declares == Declares.Variables => depth == 0,
            VB6Lexer.LPAREN or VB6Lexer.COMMA when declares == Declares.Parameters => depth == 1 && !Begins(BeforeAParameter),
            TokenConstants.EOF => IsAMembersLine(source, StatementStart(source, offset)) && !Begins(["End"]),
            _ => false,
        };

        bool Begins(string[] keywords)
        {
            var end = offset;
            while (end < source.Length && (char.IsLetterOrDigit(source[end]) || source[end] == '_')) end++;
            var word = source[offset..end];
            return keywords.Any(keyword => keyword.StartsWith(word, StringComparison.OrdinalIgnoreCase));
        }
    }

    // Whether the line at start stands between a Type or an Enum and its End, by the lines before it. Those of its members begin with a name.
    private static bool IsAMembersLine(string source, int start)
    {
        while (start > 0)
        {
            var end = start - 1;
            if (source[end] == '\n' && end > 0 && source[end - 1] == '\r') end--;
            start = end;
            while (start > 0 && source[start - 1] is not ('\r' or '\n')) start--;
            var line = source.AsSpan(start, end - start);
            var word = Word(ref line);
            var access = Is(word, "Private") || Is(word, "Public");
            if (access)
                word = Word(ref line);
            if ((Is(word, "Type") || Is(word, "Enum")) && Word(ref line).Length > 0)
                return true;
            if (access)
                return false;
            foreach (var keyword in NoMember)
                if (Is(word, keyword))
                    return false;
        }
        return false;

        static bool Is(ReadOnlySpan<char> word, string keyword) => word.Equals(keyword, StringComparison.OrdinalIgnoreCase);

        static ReadOnlySpan<char> Word(ref ReadOnlySpan<char> line)
        {
            line = line.TrimStart(" \t");
            var length = 0;
            while (length < line.Length && (char.IsLetterOrDigit(line[length]) || line[length] == '_')) length++;
            var word = line[..length];
            line = line[length..];
            return word;
        }
    }

    // The start of the line, or of the first of the lines that " _" joins to it.
    private static int StatementStart(string source, int offset)
    {
        var start = LineStart(offset);
        while (start > 0)
        {
            var end = start - 1;
            if (source[end] == '\n' && end > 0 && source[end - 1] == '\r') end--;
            var previous = LineStart(end);
            var line = source.AsSpan(previous, end - previous).TrimEnd(" \t");
            if (line.Length < 2 || line[^1] != '_' || line[^2] is not (' ' or '\t')) break;
            start = previous;
        }
        return start;

        int LineStart(int at)
        {
            while (at > 0 && source[at - 1] is not ('\r' or '\n')) at--;
            return at;
        }
    }
}
