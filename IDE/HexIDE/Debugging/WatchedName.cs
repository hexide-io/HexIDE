using System;
using HexIDE.Language;

namespace HexIDE.Debugging;

/// <summary>
/// The name Quick Watch looks at when nothing is selected: the one the caret is in or beside, with whatever it is a member
/// of. In <c>mItems(i).Price</c> that is <c>mItems</c>, <c>i</c>, or the whole of it for <c>Price</c>. VB6 takes the word
/// alone (measured, #8481), so its box can only say that <c>Price</c> isn't defined.
/// </summary>
internal static class WatchedName
{
    internal static string? At(string text, int offset)
    {
        if (offset < 0 || offset > text.Length)
            return null;
        var start = WordStart(text, offset);
        var end = offset;
        while (end < text.Length && IsWord(text[end])) end++;
        if (start == end)
            return null;
        while (start > 0 && text[start - 1] is '.' or '!')
        {
            var owner = start - 1;
            while (owner > 0 && text[owner - 1] == ')')
            {
                if (OpeningOf(text, owner - 1) is not { } open)
                    return text[start..end];
                owner = open;
            }
            owner = WordStart(text, owner);
            if (owner == start - 1)
            {
                // A With block's member, whose owner is written elsewhere.
                start = owner;
                break;
            }
            start = owner;
        }
        return text[start..end];
    }

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static int WordStart(string text, int offset)
    {
        while (offset > 0 && IsWord(text[offset - 1])) offset--;
        return offset;
    }

    // The bracket a closing one on the same line matches, passing over any in a string.
    private static int? OpeningOf(string text, int close)
    {
        var depth = 0;
        var inString = false;
        for (var i = close; i >= 0 && text[i] is not ('\r' or '\n'); i--)
        {
            if (text[i] == '"') inString = !inString;
            else if (inString) continue;
            else if (text[i] == ')') depth++;
            else if (text[i] == '(' && --depth == 0) return i;
        }
        return null;
    }
}
