using System.Collections.Generic;
using System.Linq;
using HexIDE.Lsp.Messages;

namespace HexIDE.Forms.ViewModels;

/// <summary>Which problems the quick fixes at a place can be for.</summary>
internal static class QuickFixProblems
{
    /// <summary>
    /// Those on the line of <paramref name="caret"/>, the nearest first: the caret needn't be inside a problem to have it fixed.
    /// Whose they are isn't known here. Which of them a server is asked about, it is for each server by itself.
    /// </summary>
    internal static Diagnostic[] OnLineOf(Position caret, IReadOnlyList<Diagnostic> problems)
    {
        return [.. problems.Where(OnLine).OrderBy(Distance)];

        // One that ends before the line's first character isn't on it.
        bool OnLine(Diagnostic p) => p.Range.Start.Line == caret.Line
            || p.Range.Start.Line < caret.Line && (p.Range.End.Line > caret.Line || p.Range.End.Line == caret.Line && p.Range.End.Character > 0);

        int Distance(Diagnostic p)
        {
            var start = p.Range.Start.Line < caret.Line ? 0 : p.Range.Start.Character;
            var end = p.Range.End.Line > caret.Line ? int.MaxValue : p.Range.End.Character;
            return caret.Character < start ? start - caret.Character : caret.Character > end ? caret.Character - end : 0;
        }
    }
}
