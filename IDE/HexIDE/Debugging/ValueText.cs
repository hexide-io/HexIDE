using System;

namespace HexIDE.Debugging;

/// <summary>
/// A variable's value as the debugger's windows show it: on one line, and no longer than a person can read there. VB6
/// gives every value in Locals and Watches one row, whatever is in it (measured, #8478). The Immediate window and the
/// automation tools give the whole value.
/// </summary>
internal static class ValueText
{
    internal const int LongestRow = 250;
    internal const int LongestTip = 120;

    internal static string OneLine(string value, int longest = LongestRow)
    {
        var shown = value.Length > longest ? value.AsSpan(0, longest) : value;
        // Never half of a character that takes two.
        if (shown.Length < value.Length && char.IsHighSurrogate(shown[^1]))
            shown = shown[..^1];
        if (shown.Length == value.Length && !HasBreak(shown))
            return value;
        var text = new char[shown.Length];
        for (var i = 0; i < text.Length; i++)
            text[i] = Breaks(shown[i]) ? ' ' : shown[i];
        return shown.Length < value.Length ? string.Concat(text, "…") : new string(text);
    }

    private static bool HasBreak(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
            if (Breaks(c))
                return true;
        return false;
    }

    private static bool Breaks(char c) => char.IsControl(c) || c is '\u2028' or '\u2029';
}
