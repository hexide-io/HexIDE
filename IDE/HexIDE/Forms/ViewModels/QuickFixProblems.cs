using System.Collections.Generic;
using System.Linq;
using HexIDE.Lsp.Messages;

namespace HexIDE.Forms.ViewModels;

/// <summary>Which problems the quick fixes at a place are for.</summary>
internal static class QuickFixProblems
{
    /// <summary>
    /// Those under <paramref name="caret"/>. Where there are none, the one on its line that is nearest, and those that share a place
    /// with that one: the caret needn't be inside a problem to have it fixed.
    /// </summary>
    internal static Diagnostic[] At(IReadOnlyList<Diagnostic> problems, Position caret)
    {
        var under = problems.Where(p => Compare(p.Range.Start, caret) <= 0
            && (Compare(caret, p.Range.End) < 0 || p.Range.Start == p.Range.End && caret == p.Range.Start)).ToArray();
        if (under.Length > 0) return under;
        var line = problems.Where(OnLine).OrderBy(Distance).ToArray();
        return [.. line.Where(p => Compare(p.Range.Start, line[0].Range.End) <= 0 && Compare(line[0].Range.Start, p.Range.End) <= 0)];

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

    private static int Compare(Position a, Position b) =>
        a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Character.CompareTo(b.Character);
}
