using System;
using HexIDE.Runtime.Debugging;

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

    /// <summary>A watched expression's value. A string has its quotes, as in Locals and as in VB6 (measured, #8481), which
    /// tell <c>"5"</c> from <c>5</c> and show an empty one. What opens to its members, an object, an array or a Type, has no value
    /// of its own there, and none here (measured, #8481).</summary>
    internal static string Of(DebugEvalResult result)
        => OneLine(result.Ok && (result.TypeName is "String" or "Variant/String" || result.Node.Value.Length == 0) ? result.Node.Value : result.Display);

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
