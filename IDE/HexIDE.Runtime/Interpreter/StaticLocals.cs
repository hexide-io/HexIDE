using System.Collections.Generic;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// The slots of <c>Static</c> locals, which outlive the call that declared them (#1491). One slot per declaration,
/// made the first time its procedure runs and found again by every later call, a recursive one included, which is why
/// a recursive Sub's Static counts across its own frames (measured). A standard module's procedures keep one set per
/// run (<see cref="ExecutionState.ModuleStatics"/>); a class's or a form's keep one set per instance
/// (<see cref="VbObject.Statics"/>), so a second instance starts again from zero, and so does a form's default
/// instance after <c>Set Form1 = Nothing</c>, though not after <c>Unload</c> (measured).
///
/// Collection, not analysis: a slot is found by the declaration's own parse node, and nothing relates one declaration
/// to another.
/// </summary>
internal sealed class StaticLocals
{
    private readonly Dictionary<VB6Parser.VariableSubStmtContext, int> slots = new();

    // A Static procedure's undeclared variables have no declaration to be found by, so they go by its node and their name.
    private readonly List<(object Procedure, string Name, int Slot)> undeclared = [];

    internal void AddUndeclared(object procedure, string name, int slot) => undeclared.Add((procedure, name, slot));

    internal bool TryGetUndeclared(object procedure, string name, out int slot)
    {
        var at = undeclared.FindIndex(kept => ReferenceEquals(kept.Procedure, procedure)
            && kept.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        slot = at < 0 ? 0 : undeclared[at].Slot;
        return at >= 0;
    }

    /// <summary>Gives a new call of a Static procedure the undeclared variables its earlier calls made.</summary>
    internal void BindUndeclared(object procedure, ExecutionEnvironment call)
    {
        foreach (var kept in undeclared)
            if (ReferenceEquals(kept.Procedure, procedure))
                call.DefineVariable(kept.Name, kept.Slot);
    }

    public bool TryGet(VB6Parser.VariableSubStmtContext declaration, out int slot) => slots.TryGetValue(declaration, out slot);

    public void Add(VB6Parser.VariableSubStmtContext declaration, int slot) => slots[declaration] = slot;

    /// <summary>
    /// The slots in the order the module declares them, which is the order an instance's Statics are released in, after
    /// its fields (measured: three methods' Statics made in the order Hold, B, A terminate in the source's order, Hold,
    /// A, B).
    /// </summary>
    public List<int> InSourceOrder()
    {
        var declarations = new List<VB6Parser.VariableSubStmtContext>(slots.Keys);
        declarations.Sort((a, b) => a.Start.TokenIndex.CompareTo(b.Start.TokenIndex));
        var ordered = new List<int>(declarations.Count);
        foreach (var declaration in declarations)
            ordered.Add(slots[declaration]);
        // The order of the undeclared ones isn't measured. They follow, in the order they were made.
        foreach (var kept in undeclared)
            ordered.Add(kept.Slot);
        return ordered;
    }

    /// <summary>
    /// Whether a local is Static: declared with <c>Static</c>, or with <c>Dim</c> in a procedure declared
    /// <c>Static</c>, whose locals all are, though its parameters and a Function's own return value are not (measured).
    /// </summary>
    public static bool Declares(VB6Parser.VariableSubStmtContext local)
    {
        if (local.Parent?.Parent is VB6Parser.VariableStmtContext { } statement && statement.STATIC() != null)
            return true;
        for (var node = local.Parent; node != null; node = node.Parent)
            if (IsStaticProcedure(node) is { } isStatic)
                return isStatic;
        return false;
    }

    /// <summary>Whether a procedure is declared <c>Static</c>, or null for a node that isn't a procedure.</summary>
    internal static bool? IsStaticProcedure(object? node) => node switch
    {
        VB6Parser.SubStmtContext sub => sub.STATIC() != null,
        VB6Parser.FunctionStmtContext function => function.STATIC() != null,
        VB6Parser.PropertyGetStmtContext get => get.STATIC() != null,
        VB6Parser.PropertyLetStmtContext let => let.STATIC() != null,
        VB6Parser.PropertySetStmtContext set => set.STATIC() != null,
        _ => null,
    };
}
