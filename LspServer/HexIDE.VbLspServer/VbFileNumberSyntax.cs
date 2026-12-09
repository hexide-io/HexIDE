// SPDX-License-Identifier: MIT
using Antlr4.Runtime;
using Antlr4.Runtime.Tree;
using static VisualBasic6Parser;

namespace HexIDE.VbLspServer;

internal static class VbFileNumberSyntax
{
    // The lexer now takes the character into the token (#6606). Preserve the syntax error where the
    // suffix used to be unexpected, e.g. Debug.Print #January# (measured, #1146).
    internal static void Check(StartRuleContext tree, IList<IToken> tokens, List<LspDiagnostic> diagnostics,
        VbProtectedRegions? protectedRegions)
    {
        if (!tokens.Any(HasTypeCharacter))
            return;

        var pending = new Stack<IParseTree>();
        pending.Push(tree);
        while (pending.TryPop(out var node))
        {
            if (node is LiteralContext { Parent: VsLiteralContext value } literal
                && literal.FILENUMBER()?.Symbol is { } token && HasTypeCharacter(token)
                && protectedRegions?.IsProtected(token.Line - 1) != true && !IsFileNumberOperand(value))
            {
                var text = token.Text;
                var suffix = new LspPosition(token.Line - 1, token.Column + text.Length - 1);
                diagnostics.Add(new LspDiagnostic(new LspRange(suffix, suffix with { Character = suffix.Character + 1 }),
                    VbErrorMessages.Prettify("mismatched input", text[^1..]), 1));
            }
            for (var i = node.ChildCount - 1; i >= 0; i--)
                pending.Push(node.GetChild(i));
        }
    }

    private static bool HasTypeCharacter(IToken token) =>
        token.Type == FILENUMBER && token.Text is { Length: > 2 } text && text[^1] is '%' or '&' or '!' or '#' or '@' or '$';

    private static bool IsFileNumberOperand(VsLiteralContext value) => value.Parent switch
    {
        CloseStmtContext => true,
        OpenStmtContext open => open.valueStmt(1) == value,
        GetStmtContext or PutStmtContext or InputStmtContext or LineInputStmtContext or PrintStmtContext or
            WriteStmtContext or SeekStmtContext or LockStmtContext or UnlockStmtContext or WidthStmtContext =>
            ((ParserRuleContext)value.Parent).GetRuleContext<ValueStmtContext>(0) == value,
        ArgCallContext argument => IsInputFileArgument(argument),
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
}
