using System;
using System.Text;
using Antlr4.Runtime;
using Antlr4.Runtime.Misc;
using HexIDE.IDE;

namespace HexIDE.Runtime.Interpreter;

internal static class SourceLiteralText
{
    // The stream name of a line typed in the Immediate window or a watch, which has no place in a source file.
    internal const string TypedInput = "typed input";

    // A directive's parser reads only its expression. Retain the physical source prefix for each fragment offset.
    internal sealed class DirectiveInput(string text, Func<int, ReadOnlyMemory<char>> prefixAt) : AntlrInputStream(text)
    {
        internal ReadOnlyMemory<char> PrefixAt(int index) => prefixAt(index);
    }

    // VB6 expands source tabs at 8-column stops (SP6 native and p-code, oracle PR #7716).
    // Keep the original text and offsets for the debugger and diagnostics.
    internal static string ExpandTabs(IToken token)
    {
        var text = token.Text;
        var lastTab = text.LastIndexOf('\t');
        if (lastTab < 0)
            return text;

        // VB6 wasn't measured on a tab typed there, and the text parsed isn't the line as typed.
        if (token.InputStream.SourceName == TypedInput)
            throw new NotImplementedException("A tab inside a literal in the Immediate window or a watch is not implemented (#7687)");

        var prefix = LinePrefix(token).Span;
        var beforeLastTab = text.AsSpan(0, lastTab);
        if (!Ascii.IsValid(prefix) || !Ascii.IsValid(beforeLastTab))
        {
            var codePage = Vb6TextEncoding.Ansi.CodePage;
            var encoding = CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);
            if (!encoding.IsSingleByte && (HasMultibyteCharacter(prefix, encoding) || HasMultibyteCharacter(beforeLastTab, encoding)))
                throw new NotImplementedException("A source tab after a multibyte character on the same line is not implemented (#7687)");
        }

        var column = 0;
        foreach (var character in prefix)
            column += character == '\t' ? SpacesAt(column) : 1;

        var expanded = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character == '\t')
            {
                var spaces = SpacesAt(column);
                expanded.Append(' ', spaces);
                column += spaces;
            }
            else
            {
                expanded.Append(character);
                column++;
            }
        }
        return expanded.ToString();
    }

    private static int SpacesAt(int column) => 8 - column % 8;

    private static ReadOnlyMemory<char> LinePrefix(IToken token)
    {
        var input = token.InputStream;
        if (input is DirectiveInput directive)
            return directive.PrefixAt(token.StartIndex);

        var start = token.StartIndex;
        while (start > 0)
        {
            var offset = start - 1 - input.Index;
            if (input.LA(offset < 0 ? offset : offset + 1) is '\r' or '\n')
                break;
            start--;
        }
        return start == token.StartIndex ? ReadOnlyMemory<char>.Empty
            : input.GetText(Interval.Of(start, token.StartIndex - 1)).AsMemory();
    }

    private static bool HasMultibyteCharacter(ReadOnlySpan<char> text, Encoding encoding)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsAscii(text[i]))
                continue;
            var length = i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1]) ? 2 : 1;
            if (encoding.GetByteCount(text.Slice(i, length)) > 1)
                return true;
            i += length - 1;
        }
        return false;
    }
}
