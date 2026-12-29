using System;
using System.Collections.Generic;

namespace HexIDE.Runtime.Interpreter;

public class ExecutionEnvironment
{
    // Case-insensitive, as VB6 names are: `abc` after `Dim Abc` is the same variable (#811). Every name a running
    // program reaches through an environment lives here (locals, parameters, a Function's return slot, module
    // variables and constants, class fields, controls, the form, Me, Debug, Err and App), so the comparer is set
    // once, where the table is made, rather than folded at each lookup. The first spelling declared stays the key,
    // which is the one the Locals window shows. VB6 refuses two names in one scope that differ only in case, and a
    // case-only name in an inner scope is a new variable there, so this changes no lookup VB6 would answer
    // differently. The copy constructor below runs this initializer too, so a clone keeps the comparer.
    public Dictionary<string, int> variableToLocation = new(StringComparer.OrdinalIgnoreCase);

    internal VbObject? Instance { get; private set; }

    internal void SetInstance(VbObject instance) => Instance = instance;

    private ExecutionEnvironment? moduleScope;

    internal ExecutionEnvironment ModuleScope => moduleScope ?? this;

    private ExecutionEnvironment(ExecutionEnvironment other)
    {
        foreach (var (name, loc) in other.variableToLocation)
            variableToLocation[name] = loc;
        ProjectNames = other.ProjectNames;
        moduleScope = other.moduleScope;
    }

    public ExecutionEnvironment()
    {

    }

    public void DefineVariable(string name, int location)
    {
        // The old module copy kept its first spelling when a local shadowed it. Keep that Locals label.
        if (moduleScope is not null && moduleScope.variableToLocation.GetAlternateLookup<ReadOnlySpan<char>>()
                .TryGetValue(name.AsSpan(), out var moduleName, out _))
            name = moduleName;
        variableToLocation[name] = location;
    }

    /// <summary>
    /// The slot a name reads here: its own binding, then its module or instance, then another module's Public variable or Const
    /// (#880). Throws VB6's "Ambiguous name detected" for a name two modules export.
    /// </summary>
    public bool TryGetVariableLocation(string name, out int location) =>
        variableToLocation.TryGetValue(name, out location) || moduleScope?.TryGetVariableLocation(name, out location) == true
        || ProjectNames?.TryGetLocation(name, out location) == true
        || KeptBy is not null && TryGetKept(name, out location);

    /// <summary>A name this environment holds itself: a local, a parameter, or the module's own declaration.</summary>
    public bool TryGetOwnVariableLocation(string name, out int location) =>
        variableToLocation.TryGetValue(name, out location);

    /// <summary>
    /// What the module this environment belongs to sees of other modules' Public names, set once every module is loaded.
    /// A procedure falls back to its module or instance; an instance's clone shares this table.
    /// </summary>
    internal ProjectNames? ProjectNames { get; set; }

    /// <summary>
    /// The parameters of the procedure this environment runs, by name. A ByRef one shares the caller's slot, so the slot
    /// cannot say it is a parameter; the name can. ReDim of a fixed array through one, an array parameter or an untyped
    /// one, is a run-time 10, and of a fixed array named directly VB6 does not compile (measured). Not copied by
    /// <see cref="Clone"/>: each call has its own.
    /// </summary>
    public HashSet<string> Parameters { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal HashSet<string> ByValParameters { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The parameters declared untyped or <c>As Variant</c>, which ReDim treats by the Variant rule even when they share a
    /// caller's slot marked as a declared array (measured, #970). Not copied by <see cref="Clone"/>.
    /// </summary>
    public HashSet<string> VariantParameters { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The parameters declared <c>As Object</c>, which are VariantParameters for reading but object variables for a Let,
    /// which assigns the held object's default member (measured, #1493). Not copied by <see cref="Clone"/>.
    /// </summary>
    public HashSet<string> ObjectParameters { get; } = new(StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, string>? byRefReceiverViews;

    internal void SetByRefReceiverView(string parameter, string view) =>
        (byRefReceiverViews ??= new(StringComparer.OrdinalIgnoreCase))[parameter] = view;

    internal string? ByRefReceiverView(string name) => byRefReceiverViews?.GetValueOrDefault(name);

    /// <summary>Whether <paramref name="name"/> is a parameter declared as a class of the project, whose caller's variable isn't.</summary>
    internal bool ReadsAsClass(string name) => ByRefReceiverView(name) is not (null or "Control" or "Form");

    // Per activation, never cloned: a Function's own name still resolves to a recursive call (#741).
    internal string? ReturnName { get; set; }
    internal bool ReturnsVariant { get; set; }

    // The call this is the environment of, for what its parameters and its result are declared as (#8229).
    private BasicInterpreter? interpreter;
    private ProcedureInfo? procedure;
    private ModuleInfo? procedureOwner;

    internal void Runs(BasicInterpreter by, ProcedureInfo proc, ModuleInfo owner) =>
        (interpreter, procedure, procedureOwner) = (by, proc, owner);

    internal ObjectType? ObjectTypeOf(string name) => procedure is null ? null : interpreter!.ObjectTypeOf(name, procedure, procedureOwner!);

    // Declared As Object, where ReturnsVariant is true as well.
    internal bool ReturnsObject => procedure?.ReturnsObject == true;

    /// <summary>The class a Function is declared to return.</summary>
    internal string? ReturnClass => procedure?.ReturnUdtTypeName;

    // Only RunProcedure enables ownership; a clone never inherits another activation's slots.
    internal List<int>? AllocatedSlots { get; set; }

    /// <summary>The slots whose objects the running call lets go of as it ends.</summary>
    internal List<int>? OwnedSlots { get; set; }

    /// <summary>In a procedure declared <c>Static</c>, where its variables are kept between calls.</summary>
    internal (StaticLocals Kept, object Procedure)? KeptBy { get; set; }

    /// <summary>
    /// A variable its procedure never declared, made on first use, goes with the call as a <c>Dim</c>'s does (#8014). In a
    /// procedure declared <c>Static</c> it stays for the next call, as a declared one does. Both measured.
    /// </summary>
    internal void OwnUndeclared(string name)
    {
        if (!TryGetOwnVariableLocation(name, out var slot))
            return;
        if (KeptBy is { } keeper)
        {
            keeper.Kept.AddUndeclared(keeper.Procedure, name, slot);
            AllocatedSlots?.Remove(slot);
        }
        else
            OwnedSlots?.Add(slot);
    }

    // A Static procedure's undeclared variable that another call of it, one it's waiting on, has made since it began (measured).
    private bool TryGetKept(string name, out int location)
    {
        location = 0;
        if (KeptBy is not { } keeper || !keeper.Kept.TryGetUndeclared(keeper.Procedure, name, out location))
            return false;
        DefineVariable(name, location);
        return true;
    }

    // Calls own only their parameters, locals, return name and Me; module/instance names stay in their scope.
    internal ExecutionEnvironment CreateProcedureScope() => new() { moduleScope = this, Instance = Instance };

    public ExecutionEnvironment Clone()
    {
        return new ExecutionEnvironment(this);
    }
}
