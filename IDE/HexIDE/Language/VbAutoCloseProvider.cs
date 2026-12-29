// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors
// This file is part of HexIDE.

using System.Text.RegularExpressions;

namespace HexIDE.Language;

/// <summary>
/// Provides auto-close logic for VB6 block statements.
/// Given a committed logical line, determines the matching closing statement.
/// Also provides helpers for VB6 logical-line handling (continuations, indentation).
/// </summary>
/// <remarks>
/// Regex patterns are clean-room derived from the VB6 language specification.
/// This class is clean-room and self-contained — it does not reference or copy
/// from the LSP server's own VbFoldingProvider/VbFormatter (a separate copy).
/// </remarks>
internal static class VbAutoCloseProvider
{
    // ── Block opener patterns ────────────────────────────────────────────────

    private static readonly (Regex Pattern, string Closer)[] BlockRules =
    [
        // Declare Sub/Function must be checked FIRST — it's not a block opener.
        // The negative match is handled by excluding "declare" from Sub/Function patterns.

        // Sub (but not "Declare Sub")
        (new Regex(
            @"^\s*(private\s+|public\s+|friend\s+)?(static\s+)?sub\s+\w",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "End Sub"),

        // Function (but not "Declare Function")
        (new Regex(
            @"^\s*(private\s+|public\s+|friend\s+)?(static\s+)?function\s+\w",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "End Function"),

        // Property Get/Let/Set
        (new Regex(
            @"^\s*(private\s+|public\s+|friend\s+)?property\s+(get|let|set)\s+\w",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "End Property"),

        // If...Then (multi-line only — nothing after "Then" except optional comment)
        // ElseIf is excluded — it's mid-block, not a new block.
        (new Regex(
            @"^\s*if\b.+\bthen\s*('.*)?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "End If"),

        // Select Case
        (new Regex(
            @"^\s*select\s+case\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "End Select"),

        // For / For Each
        (new Regex(
            @"^\s*for\s+(each\s+)?\w",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "Next"),

        // Do [While|Until]
        (new Regex(
            @"^\s*do(\s+(while|until)\b.*)?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "Loop"),

        // While (standalone, not Do While)
        (new Regex(
            @"^\s*while\s+\S",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "Wend"),

        // With
        (new Regex(
            @"^\s*with\s+\S",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "End With"),

        // Type (UDT)
        (new Regex(
            @"^\s*(private\s+|public\s+)?type\s+\w",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "End Type"),

        // Enum
        (new Regex(
            @"^\s*(private\s+|public\s+)?enum\s+\w",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "End Enum"),

        // #If preprocessor
        (new Regex(
            @"^\s*#if\b.+\bthen\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
         "#End If"),
    ];

    // Declare Sub/Function — explicit exclusion pattern
    private static readonly Regex RxDeclare = new(
        @"^\s*(private\s+|public\s+)?declare\s+(sub|function)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // ── Public API ───────────────────────────────────────────────────────────

    /// <summary>
    /// Given a committed logical line (all continuations joined, trimmed of
    /// trailing whitespace), returns the closing statement that should be
    /// inserted, or <c>null</c> if the line leaves no block open. One that closes its own,
    /// <c>For i = 1 To 3: n = n + i: Next</c>, leaves none.
    /// </summary>
    public static string? GetClosingStatement(string logicalLine) =>
        OpenedBy(logicalLine) is { } closer && !(logicalLine.Contains(':')
            && BlockStatements(logicalLine).Where(statement => statement.Closer == closer).Sum(statement => statement.Blocks) <= 0)
            ? closer : null;

    // The closing statement of the block that a line's first statement opens.
    private static string? OpenedBy(string logicalLine)
    {
        if (string.IsNullOrWhiteSpace(logicalLine))
            return null;

        // Strip inline comment for matching (but keep the original for Declare check)
        var stripped = StripTrailingComment(logicalLine);
        if (string.IsNullOrWhiteSpace(stripped))
            return null;

        // Declare Sub/Function is NOT a block — it's an API declaration
        if (RxDeclare.IsMatch(stripped))
            return null;

        // ElseIf is mid-block — don't auto-close
        if (Regex.IsMatch(stripped, @"^\s*elseif\b", RegexOptions.IgnoreCase))
            return null;

        foreach (var (pattern, closer) in BlockRules)
        {
            if (pattern.IsMatch(stripped))
                return closer;
        }

        return null;
    }

    // What closes a block, with whatever may follow it: Next's variables, which can carry their type characters, and Loop's condition.
    // It's given the line without the blanks at its end. Two parts that both take blanks would try every way to share them out (#9221).
    private static readonly Regex RxClosingLine = new(
        @"^\s*(?<closer>end\s+(sub|function|property|if|select|with|type|enum)|#end\s+if|wend|next(\s+(?<vars>\w[\w%&!#@,\s]*))?|loop(\s+(while|until)\b.*)?)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The closing statement a logical line is, as <see cref="GetClosingStatement"/> gives it, and how many blocks it closes:
    /// <c>Next j, i</c> closes two. Null for any other line.
    /// </summary>
    private static (string Closer, int Blocks)? ClosingLine(string logicalLine)
    {
        if (RxClosingLine.Match(StripTrailingComment(logicalLine).TrimEnd()) is not { Success: true } match)
            return null;
        var words = match.Groups["closer"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var closer = words[0].Equals("end", StringComparison.OrdinalIgnoreCase) || words[0][0] == '#' ? $"{words[0]} {words[1]}" : words[0];
        return (BlockRules.First(rule => rule.Closer.Equals(closer, StringComparison.OrdinalIgnoreCase)).Closer,
            1 + match.Groups["vars"].Value.Count(c => c == ','));
    }

    /// <summary>
    /// The lines that open the blocks which the closing line at <paramref name="lineIndex"/> closes, innermost first, and the closing
    /// statement of each. <c>Next j, i</c> closes two. A line that's continued counts by its last physical line. Null for any other line.
    /// </summary>
    public static (string Closer, IReadOnlyList<int> Openers)? OpenersClosedBy(Func<int, string> getLine, int lineIndex)
    {
        if (ClosingLine(AssembleLogicalLine(getLine, lineIndex)) is not { } typed)
            return null;
        var openers = new List<int>();
        var closed = 0;
        for (var i = FirstOf(lineIndex) - 1; i >= 0; i--)
        {
            var last = i;
            var statements = BlockStatements(AssembleLogicalLine(getLine, i));
            i = FirstOf(i);
            for (var at = statements.Count - 1; at >= 0; at--)
            {
                var (closer, blocks) = statements[at];
                if (closer == typed.Closer)
                {
                    if (blocks < 0) closed -= blocks;
                    else if (closed > 0) closed--;
                    else
                    {
                        openers.Add(last);
                        if (openers.Count == typed.Blocks) return (typed.Closer, openers);
                    }
                }
                else if (closer is "End Sub" or "End Function" or "End Property")
                    return (typed.Closer, openers);   // the procedure's own first line, or the end of the one before it
            }
        }
        return (typed.Closer, openers);

        int FirstOf(int line)
        {
            while (line > 0 && IsContinuationLine(getLine(line - 1)))
                line--;
            return line;
        }
    }

    // A line number has nothing after it to split at, as a label has.
    private static readonly Regex RxLineNumber = new(@"^\s*\d+\s+", RegexOptions.Compiled);
    private static readonly Regex RxIf = new(@"^\s*if\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The statements on a logical line that open or close a block, from left to right, each by its closing statement: 1 for one that
    /// opens it, and minus the number of blocks for one that closes them. <c>n = 0: For j = 1 To 3</c> has one.
    /// </summary>
    private static List<(string Closer, int Blocks)> BlockStatements(string logicalLine)
    {
        var found = new List<(string, int)>();
        // A part of the line, and no copy: a line of nothing but colons would be copied once for each (#9221).
        ReadOnlySpan<char> rest = RxLineNumber.Replace(StripTrailingComment(logicalLine), "");
        while (true)
        {
            // An If is a block only where Then ends the line. Any other keeps what follows on the line to itself, loops included.
            if (RxIf.IsMatch(rest))
            {
                if (OpenedBy(rest.ToString()) is { } block) found.Add((block, 1));
                return found;
            }
            var colon = -1;
            var quoted = false;
            for (var i = 0; i < rest.Length && colon < 0; i++)
            {
                if (rest[i] == '"') quoted = !quoted;
                else if (rest[i] == ':' && !quoted) colon = i;
            }
            var statement = (colon < 0 ? rest : rest[..colon]).ToString();
            if (ClosingLine(statement) is { } closing) found.Add((closing.Closer, -closing.Blocks));
            else if (OpenedBy(statement) is { } opened) found.Add((opened, 1));
            if (colon < 0) return found;
            rest = rest[(colon + 1)..];
        }
    }

    /// <summary>How many blocks that <paramref name="closer"/> closes are still open after a line, in its procedure.</summary>
    private static int OpenBlocks(string closer, Func<int, string> getLine, int lineIndex)
    {
        var open = 0;
        for (var i = lineIndex; i >= 0; i--)
        {
            var line = AssembleLogicalLine(getLine, i);
            while (i > 0 && IsContinuationLine(getLine(i - 1)))
                i--;
            if (ClosingLine(line) is { } closing)
            {
                if (closing.Closer == closer)
                    open -= closing.Blocks;
                else if (closing.Closer is "End Sub" or "End Function" or "End Property")
                    break;   // the procedure before this one
            }
            else if (GetClosingStatement(line) is { } opened)
            {
                if (opened == closer)
                    open++;
                if (opened is "End Sub" or "End Function" or "End Property")
                    break;
            }
        }
        return open;
    }

    /// <summary>
    /// Whether the closing line at <paramref name="closerIndex"/>, the first one left over below the opener at
    /// <paramref name="openerIndex"/>, is for a block around that opener: it's indented less, and the blocks around it need all the
    /// closing lines there are. An <c>If</c> just typed inside another has only the outer one's <c>End If</c> below it.
    /// </summary>
    public static bool ClosesABlockAround(string closer, Func<int, string> getLine, int lineCount, int openerIndex, int closerIndex)
    {
        if (GetIndentation(getLine(closerIndex)).Length >= GetIndentation(getLine(openerIndex)).Length
            || OpenBlocks(closer, getLine, openerIndex - 1) is not (> 0 and var around))
            return false;
        return ClosersLeft(closer, getLine, lineCount, closerIndex) <= around;
    }

    /// <summary>How many blocks the closing lines from here on close, in the same procedure, that aren't opened from here on.</summary>
    private static int ClosersLeft(string closer, Func<int, string> getLine, int lineCount, int from)
    {
        int left = 0, nested = 0;
        for (var i = from; i < lineCount; i++)
        {
            while (i + 1 < lineCount && IsContinuationLine(getLine(i)))
                i++;
            var line = AssembleLogicalLine(getLine, i);
            if (ClosingLine(line) is { } closing)
            {
                if (closing.Closer == closer)
                {
                    left += Math.Max(0, closing.Blocks - nested);
                    nested = Math.Max(0, nested - closing.Blocks);
                }
                else if (closing.Closer is "End Sub" or "End Function" or "End Property")
                    break;
            }
            else if (GetClosingStatement(line) is { } opened)
            {
                if (opened == closer)
                    nested++;
                if (opened is "End Sub" or "End Function" or "End Property")
                    break;
            }
        }
        return left;
    }

    // ── Logical line helpers ─────────────────────────────────────────────────

    /// <summary>
    /// Returns true if the line ends with a VB6 continuation character (<c>_</c>),
    /// meaning the logical line continues on the next physical line.
    /// </summary>
    public static bool IsContinuationLine(string line)
    {
        var trimmed = line.TrimEnd();
        return trimmed.Length > 0 && trimmed[^1] == '_';
    }

    /// <summary>
    /// Assembles a complete logical line by walking backward from
    /// <paramref name="lineIndex"/> through any preceding continuation lines.
    /// Returns the joined logical line with continuations stripped.
    /// </summary>
    /// <param name="getLine">Function that returns the text of a given line index.</param>
    /// <param name="lineIndex">The index of the current (final) line.</param>
    /// <returns>The assembled logical line.</returns>
    public static string AssembleLogicalLine(Func<int, string> getLine, int lineIndex)
    {
        // Walk backward to find the start of the logical line
        var startLine = lineIndex;
        while (startLine > 0 && IsContinuationLine(getLine(startLine - 1)))
            startLine--;

        if (startLine == lineIndex)
            return getLine(lineIndex);

        // Join all physical lines, stripping the continuation character
        var parts = new List<string>();
        for (var i = startLine; i <= lineIndex; i++)
        {
            var text = getLine(i);
            if (i < lineIndex && IsContinuationLine(text))
            {
                // Strip trailing _ and whitespace before it;
                // also strip leading whitespace on continuation lines (not the first)
                var trimmed = text.TrimEnd();
                var stripped = trimmed[..^1].TrimEnd();
                parts.Add(i == startLine ? stripped : stripped.TrimStart());
            }
            else
            {
                // Final line: trim leading whitespace (continuation indent)
                parts.Add(i == startLine ? text.TrimEnd() : text.Trim());
            }
        }

        return string.Join(" ", parts);
    }

    /// <summary>
    /// Returns the leading whitespace of the given line.
    /// </summary>
    public static string GetIndentation(string line)
    {
        var i = 0;
        while (i < line.Length && (line[i] == ' ' || line[i] == '\t'))
            i++;
        return line[..i];
    }

    /// <summary>
    /// Creates the indented body indent string (current indent + the configured number of spaces).
    /// </summary>
    public static string GetBodyIndent(string currentIndent, int indentSize)
    {
        return currentIndent + new string(' ', indentSize);
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    /// <summary>
    /// Strips a trailing VB6 comment (starting with <c>'</c>) from the line,
    /// taking care not to strip inside string literals.
    /// </summary>
    private static string StripTrailingComment(string line)
    {
        var inString = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                inString = !inString;
            }
            else if (ch == '\'' && !inString)
            {
                return line[..i].TrimEnd();
            }
        }
        return line;
    }
}
