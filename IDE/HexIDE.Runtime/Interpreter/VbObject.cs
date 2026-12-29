using System;
using System.Collections.Generic;

namespace HexIDE.Runtime.Interpreter;

/// <summary>One event connection (Phase 5): a listener class instance whose <c>WithEvents</c> variable
/// <see cref="VarName"/> is currently bound to a source object. The source dispatches <c>RaiseEvent Foo</c> to
/// the listener's <c>{VarName}_Foo</c> method (run on the listener instance). Not a counted reference — the
/// counted direction is the listener's <c>WithEvents</c> field holding the source; keeping the back-edge
/// uncounted stops events from manufacturing an uncollectable cycle.</summary>
public readonly record struct EventSink(Vb6Value Listener, string VarName)
{
    internal int? ControlIndex { get; init; }

    /// <summary>Which attachment this is, so that one let go and made again is told from the one before it (#8368).</summary>
    internal int Attachment { get; init; }
}

/// <summary>
/// A class-module <em>instance</em> — a REFERENCE type (the inverse of <see cref="VbUdt"/>). It carries the
/// class definition (<see cref="ModuleInfo"/> — its methods are <c>PrePass.Procedures</c>, its module-level
/// <c>Dim</c>s are the instance-field template) and this instance's OWN field storage
/// (<see cref="InstanceEnv"/>: a per-instance analogue of a Standard module's shared <c>ModuleEnv</c>, with
/// fresh slots allocated per <c>New</c>).
///
/// Reference semantics are deliberate and load-bearing: <c>VbObject</c> does NOT override
/// <c>Equals</c>/<c>GetHashCode</c>, so two <c>Vb6Value</c>s wrapping the same instance compare equal by
/// reference (that is how <c>a Is b</c> works), and <see cref="BasicInterpreter.CopyForStore"/> never clones
/// it (so <c>Set b = a</c> shares one instance). <c>Nothing</c> is a <c>Vb6Value</c> of the Object type with a
/// null <c>Value</c> — not a <c>VbObject</c> at all.
/// </summary>
public sealed class VbObject
{
    internal BasicInterpreter? Interpreter { get; init; }
    public ModuleInfo ClassDef { get; }
    public ExecutionEnvironment InstanceEnv { get; }

    /// <summary>What a <see cref="Vb6Value"/> last made to refer to this object through an interface.</summary>
    internal object? LastSeenAs { get; set; }

    /// <summary>
    /// For an instance of a form module, the window it runs in, whose built-in members (Caption, Width, Hide and the
    /// rest) the instance answers for once its own procedures, properties, fields and controls have been looked at.
    /// Null for a class instance, and for a form run with no window behind it, as a test's is (#822).
    /// </summary>
    public Avalonia.Controls.Control? FormWindow { get; set; }

    /// <summary>
    /// For an instance of a UserControl module, the placed control it runs in, which answers its own coordinate members
    /// (ScaleMode, Scale, ScaleX and the rest, #4693). Kept apart from <see cref="FormWindow"/>, which marks a form.
    /// </summary>
    internal BuiltinControls.VBUserControl? UserControlHost { get; set; }

    // Null until assigned by the program; reading the file/default picture remains unimplemented (#4603).
    internal PanelPicture? FormIconPicture { get; set; }

    internal PanelPicture? FormMouseIconPicture { get; set; }

    /// <summary>
    /// For a form instance, its <c>Controls</c> collection (#1060), made as its controls are put into it. Null for a class
    /// instance, and for a form whose controls no loader has placed.
    /// </summary>
    public FormControls? Controls { get; set; }

    internal IReadOnlySet<ProcedureInfo>? IgnoredControlHandlers { get; set; }

    internal ProcedureInfo? FindEventHandler(string name) =>
        ClassDef.PrePass.Procedures.TryGetValue(name, out var procedure)
        && IgnoredControlHandlers?.Contains(procedure) != true ? procedure : null;

    /// <summary>
    /// What hears a form's own event, such as <c>Form_Resize</c>, besides the form: the <c>WithEvents</c> variables holding it
    /// whose object handles the event, the one set last first (measured, #8368). Null for none. A control named Form would
    /// have handlers of the same names, so nothing listens to a form with one.
    /// </summary>
    internal List<(EventSink Sink, ProcedureInfo Handler)>? FormListeners(string name)
    {
        if (sinks is not { Count: > 0 } || ClassDef.Kind != InterpreterModuleKind.Form)
            return null;
        var prefix = ClassDef.FormEventName("");
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || Controls?.All.Any(c => prefix.AsSpan(0, prefix.Length - 1).Equals(BuiltinControls.VBProps.GetName(c), StringComparison.OrdinalIgnoreCase)) == true)
            return null;
        List<(EventSink, ProcedureInfo)>? found = null;
        for (var i = sinks.Count - 1; i >= 0; i--)
            if (sinks[i].Listener.Value is VbObject { CanHear: true } listener
                && listener.ClassDef.PrePass.FormWithEventsNames.Contains(sinks[i].VarName)
                && listener.ClassDef.PrePass.Procedures.TryGetValue($"{sinks[i].VarName}_{name[prefix.Length..]}", out var handler))
                (found ??= []).Add((sinks[i], handler));
        return found;
    }

    /// <summary>Whether the form, or something listening to it, handles the event.</summary>
    internal bool HandlesEvent(string name) => FindEventHandler(name) is not null || FormListeners(name) is not null;

    internal bool IsAttached(EventSink sink) => sinks?.Contains(sink) == true;

    /// <summary>
    /// The connection made next after the one numbered <paramref name="after"/>, or null. An event goes round by this rather than by a
    /// list taken as it starts: one connected during the event hears it, and one let go of by then doesn't (measured, #8018).
    /// </summary>
    internal EventSink? NextSink(int after)
    {
        // They stay in the order they were made, so the numbers only go up.
        var (low, high) = (0, sinks?.Count ?? 0);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (sinks![middle].Attachment > after)
                high = middle;
            else
                low = middle + 1;
        }
        return low < (sinks?.Count ?? 0) ? sinks![low] : null;
    }

    /// <summary>
    /// Whether a form instance has begun to load: set as <c>Form_Load</c> is raised. Before it, as during
    /// <c>Form_Initialize</c>, VB6 loads the form at the first use of a control or a built-in member, inside Initialize
    /// (measured, #822), and so does HexIDE, wherever the walk can load it (<see cref="FormLoadNeeded"/>).
    /// </summary>
    public bool FormLoaded { get; set; }

    /// <summary>
    /// Whether a form instance has been unloaded (#973). VB6 loads it again at the next use of a control or a built-in
    /// member, raising Load but not Initialize (measured); HexIDE refuses that use until the Load slice of #822.
    /// </summary>
    public bool FormUnloaded { get; set; }

    /// <summary>How many times this form has unloaded. A reload reuses the instance, so an event raised before the last
    /// unload is told from a new one by this (#7748).</summary>
    internal int FormUnloads { get; set; }

    /// <summary>
    /// The window whose built-in members answer for <paramref name="member"/>, or null when this is not a form instance
    /// with a window. Asks for the form to be loaded first while it isn't (see <see cref="FormLoaded"/>).
    /// </summary>
    public Avalonia.Controls.Control? BuiltInMembersFor(string member) =>
        FormWindow is null ? null
        : FormLoaded ? FormWindow
        : throw new FormLoadNeeded(this, $"{ClassName}.{member}");

    /// <summary>
    /// The refusal for a use of a form's control or built-in member before the form has loaded, where the walk can't load
    /// it: a run with no program of forms behind it, or a read HexIDE doesn't route through the load.
    /// </summary>
    public static string NotYetLoaded(string form, string what) =>
        $"{what} is used before {form} has loaded. VB6 loads the form there and then, and HexIDE can't load it at this " +
        "use yet (#822).";

    /// <summary>The refusal for a use of a form's control or built-in member after the form has unloaded, where the walk can't load it again.</summary>
    public static string UsedAfterUnload(string form, string what) =>
        $"{what} is used after {form} has unloaded. VB6 loads the form again there, raising Form_Load, and HexIDE " +
        "can't load it again at this use yet (#822).";

    public string ClassName => ClassDef.Name;

    /// <summary>
    /// The slots of this instance's procedures' <c>Static</c> locals, made at the first call that declares one, and
    /// released after its fields when it terminates (#1491). Null until then.
    /// </summary>
    internal StaticLocals? Statics { get; set; }

    /// <summary>Live reference count — how many named-storage holds (variable/field slots) + transient holders
    /// (<c>Me</c> during a method, <c>ByVal</c> object params, statement temporaries) currently reference this
    /// instance. Maintained incrementally by <see cref="BasicInterpreter.AddRef"/>/<c>ReleaseRef</c> as the
    /// program runs (never inferred by scanning slots — see spec E2). <c>Class_Terminate</c> fires the instant it
    /// reaches zero. Reference cycles never reach zero, so they leak — faithful to VB6.</summary>
    public int RefCount;

    /// <summary>One-shot guard: set true immediately BEFORE dispatching <c>Class_Terminate</c>, so the hook's own
    /// transient <c>Me</c> bind can't re-enter termination and the object is never terminated twice.</summary>
    public bool Terminated;

    /// <summary>Set while its <c>Class_Terminate</c>, or a form's <c>Form_Terminate</c>, runs.</summary>
    internal bool Terminating { get; set; }

    /// <summary>
    /// Whether its handlers run. They do until its Terminate has returned: it lets go of what it listens to only then, so it hears an
    /// event raised from there (measured, #8018).
    /// </summary>
    internal bool CanHear => !Terminated || Terminating;

    // Event connections currently bound to THIS object as their source (Phase 5), in attach order — VB6 events
    // are multicast (a per-source observer list). Lazily allocated (most objects are never event sources).
    private List<EventSink>? sinks;
    private int attachments;

    /// <summary>The sinks bound to this source, in attach order (empty if none). A handler may attach or detach during an event, so
    /// <c>RaiseEvent</c> goes round them with <see cref="NextSink"/>, and a form's own events with <see cref="FormListeners"/>.</summary>
    public IReadOnlyList<EventSink> Sinks => sinks ?? (IReadOnlyList<EventSink>)Array.Empty<EventSink>();

    /// <summary>Register a listener's <c>WithEvents</c> connection to this source (append = attach order).</summary>
    public void AddSink(EventSink sink) => (sinks ??= new List<EventSink>()).Add(sink with { Attachment = ++attachments });

    /// <summary>Remove a listener instance's connection for a given <c>WithEvents</c> var name (on unbind/rebind).</summary>
    public void RemoveSink(VbObject listener, string varName)
        => sinks?.RemoveAll(s => ReferenceEquals(s.Listener.Value, listener)
                                 && string.Equals(s.VarName, varName, StringComparison.OrdinalIgnoreCase));

    public VbObject(ModuleInfo classDef, ExecutionEnvironment instanceEnv)
    {
        ClassDef = classDef;
        InstanceEnv = instanceEnv;
        instanceEnv.SetInstance(this);
    }
}
