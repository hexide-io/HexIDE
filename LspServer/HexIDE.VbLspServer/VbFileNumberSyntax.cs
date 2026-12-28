// SPDX-License-Identifier: MIT
using Antlr4.Runtime;
using Antlr4.Runtime.Tree;
using static VisualBasic6Parser;

namespace HexIDE.VbLspServer;

/// <summary>
/// Where a file number may be written with its <c>#</c>. The grammar takes one wherever a value goes, and VB6 has it in a file statement,
/// in the second argument of <c>Input</c> and <c>InputB</c>, and first in a <c>Debug.Print</c> with more after it. Anywhere else it's
/// "Syntax error": <c>i = #i</c>, <c>EOF(#1)</c>, <c>Debug.Print #i</c> (measured, #1146, #1645, #8787).
/// </summary>
internal static class VbFileNumberSyntax
{
    internal static void Check(StartRuleContext tree, IList<IToken> tokens, List<LspDiagnostic> diagnostics,
        VbProtectedRegions? protectedRegions)
    {
        if (!MayStandElsewhere(tokens))
            return;

        var pending = new Stack<IParseTree>();
        pending.Push(tree);
        while (pending.TryPop(out var node))
        {
            if (node is VsFileNumberContext number && !IsFileNumber(number)
                && number.HASH().Symbol is var hash && protectedRegions?.IsProtected(hash.Line - 1) != true)
            {
                var at = new LspPosition(hash.Line - 1, hash.Column);
                diagnostics.Add(new LspDiagnostic(new LspRange(at, at with { Character = at.Character + 1 }),
                    VbErrorMessages.Prettify("mismatched input", "#"), 1));
            }
            for (var i = node.ChildCount - 1; i >= 0; i--)
                pending.Push(node.GetChild(i));
        }
    }

    // The tokens alone clear nearly every module: a # right after the word that begins a file statement, or after As, needs no look at
    // the tree, and one that touches the name or number before it is a type character. The Print of Debug.Print begins none.
    private static bool MayStandElsewhere(IList<IToken> tokens)
    {
        IToken? before = null;
        var afterADot = false;
        foreach (var token in tokens)
        {
            if (token.Type == HASH && before is not null
                && !(before.StopIndex + 1 == token.StartIndex && before.Type is not (LPAREN or COMMA or SEMICOLON or EQ or HASH))
                && (afterADot
                    || before.Type is not (PRINT or CLOSE or WRITE or GET or PUT or SEEK or LOCK or UNLOCK or INPUT or LINE_INPUT or WIDTH or AS)))
                return true;
            if (token.Type is WS)
                continue;
            afterADot = before?.Type == DOT;
            before = token;
        }
        return false;
    }

    private static bool IsFileNumber(VsFileNumberContext number) => number.Parent switch
    {
        FileNumberContext => true,
        ArgCallContext argument => IsInputFileArgument(argument),
        OutputList_ExpressionContext item => IsDebugPrintsFirstOfMore(item),
        _ => false,
    };

    // Input and InputB also take a file number as the second argument (#1645, #4895).
    private static bool IsInputFileArgument(ArgCallContext argument)
    {
        if (argument.Parent is not ArgsCallContext args || args.argCall(1) != argument)
            return false;

        var name = args.Parent switch
        {
            ICS_S_ProcedureOrArrayCallContext call => call.ambiguousIdentifier()?.GetText(),
            ICS_S_NestedProcedureCallContext call => call.ambiguousIdentifier()?.GetText(),
            _ => null,
        };
        return "Input".Equals(name, StringComparison.OrdinalIgnoreCase)
            || "InputB".Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDebugPrintsFirstOfMore(OutputList_ExpressionContext item) =>
        item.Parent is OutputListContext { Parent: ICS_B_MemberProcedureCallContext call } list
        && list.outputList_Expression(0) == item && list.outputList_Expression().Length > 1
        && "Debug".Equals(call.implicitCallStmt_InStmt()?.GetText(), StringComparison.OrdinalIgnoreCase);
}
