// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

using System.Text.RegularExpressions;
using Antlr4.Runtime;
using Antlr4.Runtime.Misc;
using Antlr4.Runtime.Tree;

namespace HexIDE.VbLspServer;

/// <summary>Names closed blocks from the cached CST, without binding names or inferring types.</summary>
internal static class VbInlayHintProvider
{
    public static List<LspInlayHint> GetHints(VisualBasic6Parser.StartRuleContext? tree, string source)
    {
        var hints = new List<LspInlayHint>();
        if (tree is null) return hints;
        var lines = source.ReplaceLineEndings("\n").Split('\n');
        var pending = new Stack<IParseTree>();
        pending.Push(tree);
        while (pending.TryPop(out var node))
        {
            if (node is ParserRuleContext context)
            {
                var (end, block, header) = context switch
                {
                    VisualBasic6Parser.SubStmtContext c => (c.END_SUB(), "Sub", Text(c.ambiguousIdentifier())),
                    VisualBasic6Parser.FunctionStmtContext c => (c.END_FUNCTION(), "Function", Text(c.ambiguousIdentifier())),
                    VisualBasic6Parser.PropertyGetStmtContext c => (c.END_PROPERTY(), "Property Get", Text(c.ambiguousIdentifier())),
                    VisualBasic6Parser.PropertyLetStmtContext c => (c.END_PROPERTY(), "Property Let", Text(c.ambiguousIdentifier())),
                    VisualBasic6Parser.PropertySetStmtContext c => (c.END_PROPERTY(), "Property Set", Text(c.ambiguousIdentifier())),
                    VisualBasic6Parser.BlockIfThenElseContext c => (c.END_IF(), "If", Text(c.ifBlockStmt()?.ifConditionStmt())),
                    VisualBasic6Parser.DoLoopStmtContext c => (c.LOOP(), "Do", Header(c)),
                    VisualBasic6Parser.ForNextStmtContext c => (c.NEXT(), "For", Text(
                        (ParserRuleContext?)c.counterMember ?? (ParserRuleContext?)c.counterWith ?? c.iCS_S_VariableOrProcedureCall())),
                    VisualBasic6Parser.ForEachStmtContext c => (c.NEXT(), "For Each", Text(
                        (ParserRuleContext?)c.counterMember ?? (ParserRuleContext?)c.counterWith ?? c.element)),
                    VisualBasic6Parser.WhileWendStmtContext c => (c.WEND(), "While", Text(c.valueStmt())),
                    VisualBasic6Parser.SelectCaseStmtContext c => (c.END_SELECT(), "Select Case", Text(c.valueStmt())),
                    VisualBasic6Parser.WithStmtContext c => (c.END_WITH(), "With", Text(c.implicitCallStmt_InStmt())),
                    _ => ((ITerminalNode?)null, "", null),
                };
                // Recovery can synthesize a closer. Do not annotate a block that has not actually closed, or whose header isn't written yet.
                if (end is not null && end.Symbol.TokenIndex >= 0 && header is not null)
                {
                    var line = end.Symbol.Line - 1;
                    if (line >= 0 && line < lines.Length)
                        hints.Add(new LspInlayHint(new LspPosition(line, lines[line].Length), "' " + $"{block} {header}".TrimEnd()));
                }
            }
            for (var i = node.ChildCount - 1; i >= 0; i--)
                pending.Push(node.GetChild(i));
        }
        return hints.OrderBy(h => h.Position.Line).ThenBy(h => h.Position.Character).ToList();

        // While a line is being written, any piece of its context can be missing or empty.
        static string? Text(ParserRuleContext? c) => c is { Start: { } first, Stop: { } last } ? Between(first, first.StartIndex, last.StopIndex) : null;

        // From the text that was read, whose places aren't the document's behind a protected line that was blanked for the reading.
        static string? Between(IToken token, int from, int to) => from < 0 || to < from ? null
            : Regex.Replace(token.InputStream.GetText(new Interval(from, to)), @"[ \t]+_\r?\n[ \t]*", " ").ReplaceLineEndings(" ").Trim();

        // What follows Do on its line, which can be nothing.
        static string? Header(VisualBasic6Parser.DoLoopStmtContext c) =>
            c.blockSep() is not [{ Start: { } separator }, ..] || (c.WHILE() ?? c.UNTIL()) is not null && c.valueStmt() is null ? null
                : Between(separator, c.DO().Symbol.StopIndex + 1, separator.StartIndex - 1) ?? "";
    }
}

internal sealed record LspInlayHint(LspPosition Position, string Label);
