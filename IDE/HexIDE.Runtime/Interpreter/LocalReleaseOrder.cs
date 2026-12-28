using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Antlr4.Runtime;
using Antlr4.Runtime.Tree;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// The order a procedure's variables let go of their objects in as it ends (#8014). VB6 takes them from a table of names with
/// sixteen places, by the hash Windows documents as <c>LHashValOfNameSys</c>, and the last name put in a place comes first.
/// A name is put there at its first mention in the procedure's text, whether or not that line runs.
/// Declared or not, an array or a parameter, makes no difference. Measured, native and p-code:
/// docs/vb6-fidelity-oracle/the-order-a-procedures-locals-let-go-of-their-objects.md.
/// </summary>
internal static class LocalReleaseOrder
{
    private const int Places = 16;

    private static readonly ConditionalWeakTable<ParserRuleContext, Dictionary<string, int>> Mentions = new();

    /// <summary><paramref name="slots"/> in VB6's order. One with no name, as a ParamArray's copy of a value has none, comes
    /// first.</summary>
    public static List<int> Of(List<int> slots, Dictionary<string, int> names, ParserRuleContext? procedure)
    {
        var named = new Dictionary<int, (int Place, string Name)>();
        foreach (var (name, slot) in names)
            named[slot] = (Place(name), name);
        // The text is read only for two names in one place.
        var shared = slots.Where(named.ContainsKey).GroupBy(slot => named[slot].Place).Any(place => place.Count() > 1);
        var mentioned = shared && procedure is not null ? Mentions.GetValue(procedure, FirstMentions) : null;
        return slots.Select((slot, at) => named.TryGetValue(slot, out var entry)
                ? (slot, entry.Place, Turn: -(mentioned?.GetValueOrDefault(entry.Name) ?? at)) : (slot, Place: -1, Turn: at))
            .OrderBy(entry => entry.Place).ThenBy(entry => entry.Turn)
            .Select(entry => entry.slot).ToList();
    }

    // Where each name first stands for something of its own: not a member's name, `q.m`, nor a named argument's, `m:=1` (measured).
    private static Dictionary<string, int> FirstMentions(ParserRuleContext procedure)
    {
        var first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var left = new Stack<IParseTree>([procedure]);
        while (left.TryPop(out var node))
        {
            if (node is VB6Parser.AmbiguousIdentifierContext name)
            {
                if (name.Parent is VB6Parser.VariableSubStmtContext or VB6Parser.ArgContext or VB6Parser.ForEachStmtContext
                    or VB6Parser.ICS_S_VariableOrProcedureCallContext or VB6Parser.ICS_S_ProcedureOrArrayCallContext
                        or VB6Parser.ICS_S_NestedProcedureCallContext
                    && !NamesMember(name.Parent))
                    first.TryAdd(name.CachedText(), name.Start.TokenIndex);
                continue;
            }
            for (var child = node.ChildCount - 1; child >= 0; child--)
                left.Push(node.GetChild(child));
        }
        return first;

        static bool NamesMember(RuleContext call)
        {
            if (call is VB6Parser.ICS_S_NestedProcedureCallContext)
                call = call.Parent;
            return call.Parent is VB6Parser.ICS_S_MemberCallContext
                || call.Parent is VB6Parser.ImplicitCallStmt_InStmtContext { Parent: VB6Parser.VsAssignContext assign } written
                    && ReferenceEquals(assign.implicitCallStmt_InStmt(), written);
        }
    }

    // Checked against oleaut32's own answers for 300,000 names of letters, digits and underscores. An accented letter counts as
    // its base letter there. Which order VB6 gives a name with one isn't measured.
    internal static int Place(string name)
    {
        var hash = 0x0DEADBEEu;
        foreach (var letter in name)
            hash = unchecked(hash * 37 + Weight(letter));
        return (int)(hash % 65599 % Places);
    }

    private static uint Weight(char letter)
    {
        if (letter > 127)
            letter = letter.ToString().Normalize(NormalizationForm.FormD)[0];
        return char.ToUpper(letter, CultureInfo.InvariantCulture) switch { 'W' => 'V', 'Y' => 'U', var other => other };
    }
}
