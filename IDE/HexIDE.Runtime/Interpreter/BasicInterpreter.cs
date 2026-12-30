using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using Antlr4.Runtime.Misc;
using Avalonia.Controls;
using HexIDE.IDE;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter.ConditionalCompilation;
using HexIDE.Runtime.Printing;
using HexIDE.Pdf;

namespace HexIDE.Runtime.Interpreter;

public interface IBasicStandardLibrary
{
    ITextClipboard Clipboard => throw new NotImplementedException("This host does not implement the clipboard (#1156)");

    /// <summary>Where SaveSetting and GetSetting keep a program's settings (#1562): see <see cref="VbSettingsStores"/>.</summary>
    IVbSettingsStore Settings => throw new NotImplementedException("This host does not keep a program's settings (#1562)");

    /// <summary>The screen the <c>Screen</c> object describes (#2431): see <see cref="IVbDisplay"/>.</summary>
    IVbDisplay Display => throw new NotImplementedException("This host has no screen for the Screen object to describe (#2431)");
    Task<MessageBoxResult> MsgBox(string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon);
    Task<MessageBoxResult> MsgBox(string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxLayout layout)
        => MsgBox(text, caption, buttons, icon);
    Task<string?> InputBox(string prompt, string? title, string defaultText);

    /// <summary>
    /// The typed channel for <c>Debug.Print</c>: each item it prints, in order, as its value, which the test suites assert
    /// on. A bare <c>Debug.Print</c> gives an empty String. A host that shows the output takes it from
    /// <see cref="DebugWrite"/> instead.
    /// </summary>
    void DebugPrint(Vb6Value value);

    /// <summary>
    /// What <c>Debug.Print</c> writes, as the Immediate window shows it, formatted as Print formats it: a line's end comes
    /// as CR LF, and none comes after a statement that ends in a semicolon or a comma, so its line stays open (#1380).
    /// </summary>
    void DebugWrite(string text) { }

    /// <summary>
    /// The column <see cref="DebugWrite"/>'s text has reached: the characters since its last line break, which Print's
    /// zones and <c>Tab</c> count from. VB6's Immediate window keeps it from one run to the next, as it keeps a line a run
    /// left open (measured, #1380). A host that keeps no text has no column, and gives 0.
    /// </summary>
    int DebugColumn => 0;

    /// <summary>A CommonDialog's <c>ShowOpen</c> or <c>ShowSave</c> (#1084): the file chosen, or null for Cancel.</summary>
    Task<VbFileDialogAnswer?> ShowFileDialog(VbFileDialogRequest request) =>
        throw new NotImplementedException("A CommonDialog's file dialogs are not implemented in this host (#4148)");

    Task<bool> ShowPrintDialog() =>
        throw new NotImplementedException("This host does not implement the print dialog (#4148)");

    Task<int?> ShowColorDialog(int initial) =>
        throw new NotImplementedException("This host does not implement the color dialog (#4148)");

    /// <summary>A CommonDialog's <c>ShowFont</c> (#1084): the font chosen, or null for Cancel.</summary>
    Task<VbFontChoice?> ShowFontDialog(VbFontChoice initial) =>
        throw new NotImplementedException("A CommonDialog's font dialog is not implemented in this host (#4148)");
}

public partial class BasicInterpreter : IAntlrErrorListener<IToken>, IAntlrErrorListener<int>
{
    public ModuleExecutionContext ExecutionContext { get; }
    public VB6BuiltIns BuiltIns { get; }
    private readonly IBasicStandardLibrary stdLib;
    private readonly ExecutionEnvironment rootEnv;
    private readonly string code;
    private PrePass prepass;
    internal bool StartupMainReturned { get; private set; }

    // Distinguishes a startup form from a form loaded by an executing statement (#4449).
    internal bool InStartupDispatch { get; set; }

    // Weak entries preserve creation order without retaining objects after their last VB reference.
    private readonly List<WeakReference<VbObject>> createdClasses = new();
    private int compactCreatedClassesAt = MinCompactCreatedClasses;
    private const int MinCompactCreatedClasses = 1024;

    /// <summary>How many created instances are still tracked for the end of a Sub Main program (#1490).</summary>
    internal int TrackedInstanceCount => createdClasses.Count;

    /// <summary>Classes whose <c>Implements</c> conformance has already been verified — the check is per class,
    /// not per instance.</summary>
    private readonly HashSet<string> verifiedImplementers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The primary/startup module's prepass. Per-executing-module data (Option Base, procedures) lives
    /// on <see cref="ModuleInfo.PrePass"/>; resolve against the executing module via <c>CurrentModule</c> at the
    /// call site, not this property.</summary>
    public PrePass PrePass => prepass;

    /// <summary>The project-wide module registry this interpreter resolves names against <em>at runtime</em>.
    /// Phase 1 scopes it to one execution context (the test harness, or one running form + its modules);
    /// cross-form shared standard-module state (limitation E1 in the interpreter-advanced spec) is deferred to a
    /// real-path project-scope hoist.</summary>
    public ModuleRegistry Modules { get; } = new();

    private Debugging.IDebugGate? debugController;
    private long walkSuspensions;

    // Count suspensions, including gates supplied by another host. Synchronous gates leave the count alone.
    internal ValueTask ObserveDebugGate(ValueTask gate)
    {
        if (!gate.IsCompleted)
            walkSuspensions++;
        return gate;
    }

    internal ValueTask<T> ObserveDebugGate<T>(ValueTask<T> gate)
    {
        if (!gate.IsCompleted)
            walkSuspensions++;
        return gate;
    }

    /// <summary>The debug session driving step-through, or null for a non-debugged / headless run (tests, the
    /// Standalone runner). Set by the IDE right after construction (the shared per-session controller); read by the
    /// StatementExecutor's pause-gate. Null ⇒ zero debug overhead (the gate is skipped entirely).</summary>
    public Debugging.IDebugGate? DebugController
    {
        get => debugController;
        set
        {
            debugController = value;
            if (value is not null)
                RunSession ??= (value, value.Session);
        }
    }

    // Origin survives a controller reset or detachment: static run events must still name the run that made us (#761).
    private (Debugging.IDebugGate Controller, int Session)? RunSession { get; set; }

    /// <summary>Whether this interpreter belongs to the named run, even after its debugger has detached.</summary>
    public bool IsInDebugSession(Debugging.IDebugGate controller, int session) => RunSession == (controller, session);

    /// <summary>
    /// The run's event pump, when the program runs in a window: what keeps its handlers one at a time (#766). Null for code
    /// run with no window, as a module test's is, where nothing can interleave.
    /// </summary>
    public EventPump? Events { get; set; }

    // Measured uses: docs/vb6-fidelity-oracle/an-object-used-as-a-value.md (#174).
    internal ValueTask<Vb6Value> ResolveDefaultMember(Vb6Value value, string? use = null,
        Stack<List<Vb6Value>>? callerFrames = null) =>
        value.Value is not VbObject obj ? new(value)
        : DefaultMemberOf(value, obj) is not null ? ResolveObjectDefaultMember(value, use, callerFrames)
        // Through an interface that has none, the object has no value, though its class may have a default member (measured, #7580).
        : obj.ClassDef.PrePass.DefaultMember is null || use is not null && VB6BuiltIns.ReadsADefaultMemberIfAny.Contains(use) ? new(value)
        : throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);

    internal ValueTask<Vb6Value> ReadDefaultMemberOnce(Vb6Value value, Stack<List<Vb6Value>> callerFrames) =>
        ResolveObjectDefaultMember(value, "Date/Time assignment", callerFrames, allowObjectResult: true);

    /// <summary>What an object in parentheses gives: its default member's value, an object too when that's what it is (#8106).</summary>
    internal ValueTask<Vb6Value> ReadDefaultMemberInParentheses(Vb6Value value, Stack<List<Vb6Value>> callerFrames) =>
        ResolveObjectDefaultMember(value, null, callerFrames, allowObjectResult: true);

    /// <summary>An operand's default member's value, an object too when that's what it is, for the operator to answer.</summary>
    internal ValueTask<Vb6Value> ReadDefaultMemberOfOperand(Vb6Value value, string? use, Stack<List<Vb6Value>> callerFrames) =>
        ResolveObjectDefaultMember(value, use, callerFrames, allowObjectResult: true);

    internal static NotImplementedException NestedDefaultMember() => new("Nested default members are unmeasured (#174)");

    internal static bool IsObjectResult(Vb6Value result) => result.Type == Vb6Value.ValueType.Object || result.Type == Vb6Value.ValueType.Control
        || result.Type == Vb6Value.ValueType.CSharpProxyObject || result.Type == Vb6Value.ValueType.Nothing;

    private async ValueTask<Vb6Value> ResolveObjectDefaultMember(Vb6Value value, string? use,
        Stack<List<Vb6Value>>? callerFrames, bool allowObjectResult = false)
    {
        if (value.Value is not VbObject obj || DefaultMemberOf(value, obj) is not { } member)
            return value;
        var assigningClock = use == "Date/Time assignment";
        if (member.Kind == PrePass.DefaultMemberKind.Sub && !assigningClock)
            throw new NotImplementedException("A Sub default member used as a value is unmeasured (#174)");
        if (member.Kind == PrePass.DefaultMemberKind.Function)
        {
            if (use is "Format" or "Abs")
            {
                if (!ObjectAsValue.IsInAVariant(value))
                    throw new NotImplementedException("Typed Format/Abs of a Function default member is unmeasured (#174)");
                throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
            }
            if (use == "Case" || use == "Not" && ObjectAsValue.IsInAVariant(value))
                throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        }
        Vb6Value result;
        if (member.Kind == PrePass.DefaultMemberKind.Variable)
        {
            NoteMemberAccess(obj, member.Name);
            var (found, field) = await ReadVariable(obj.InstanceEnv, member.Name);
            if (!found)
                throw new NotImplementedException("Default member storage is unavailable (#174)");
            result = field;
        }
        else
        {
            var proc = member.Kind is PrePass.DefaultMemberKind.Function or PrePass.DefaultMemberKind.Sub
                ? obj.ClassDef.PrePass.Procedures.GetValueOrDefault(member.Name)
                : obj.ClassDef.PrePass.Properties.GetValueOrDefault(member.Name)?.Get;
            if (proc is null || HasRequiredParameter(proc))
            {
                // #7696 / oracle PR #7837: the clock statements fail before running a member with a required argument.
                if (assigningClock && proc is not null)
                    throw new VBRunTimeException(VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
                // Through a Variant or As Object it's 449 wherever a value is wanted, but 450 for a Function in an operator, and for a
                // property without a Get (measured, #174). Declared as the class, VB6 doesn't compile it.
                if (!assigningClock && IsLateBound(value))
                    throw new VBRunTimeException(proc is null || use == Operand && ObjectAsValue.IsInAVariant(value) && member.Kind == PrePass.DefaultMemberKind.Function
                        ? VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment : VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
                throw new NotImplementedException(assigningClock
                    ? "Date/Time assignment from a default member requiring arguments is not implemented (#7696)"
                    : "A default member requiring arguments is not implemented (#174)");
            }
            var returned = await RunProcedure(obj.ClassDef, proc, [], obj.InstanceEnv, value, callerFrames);
            // #7696 / oracle PR #7837: a default Sub runs once before the clock statement raises 13.
            if (member.Kind == PrePass.DefaultMemberKind.Sub)
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            result = returned ?? throw new NotImplementedException("A default member without a value is not implemented (#174)");
        }
        if (!allowObjectResult && IsObjectResult(result))
            throw NestedDefaultMember();
        // A late-bound read gives a Variant; an early-bound read keeps the member's declared type (#174).
        return IsLateBound(value) ? result.AsVariant() : result;
    }

    /// <summary>What <see cref="ResolveDefaultMember(Vb6Value, string?, Stack{List{Vb6Value}}?)"/> is told by an arithmetic or logical operator or <c>&amp;</c>.</summary>
    internal const string Operand = "operand";

    internal static bool IsLateBound(Vb6Value value) => value.HeldAsVariant || DeclaredObject(value);

    private static bool DeclaredObject(Vb6Value value) => string.Equals(value.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a call through <paramref name="receiver"/> finds the project's member as it runs: through a Variant, <c>As Object</c>,
    /// or <c>As Form</c>, which knows only what every form has. VB6 then raises an error for the wrong arguments, where an
    /// early-bound call doesn't compile (measured, #8230).
    /// </summary>
    internal static bool CallsLateBound(Vb6Value receiver) =>
        IsLateBound(receiver) || string.Equals(receiver.DeclaredAs, "Form", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What a member that a class or a form doesn't have raises. Late-bound, VB6 finds that out as the statement runs, and
    /// raises 438, which On Error traps (#7910). Early-bound it's VB6's compile error, which is <paramref name="earlyBound"/>.
    /// </summary>
    internal static Exception NoSuchMember(Vb6Value receiver, ParserRuleContext ctx, Exception earlyBound) =>
        IsLateBound(receiver)
            ? new VBRunTimeException(ctx, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod)
            : earlyBound;

    /// <summary>
    /// The same for a store or a call. Early-bound, it's the compile error for a class, which HexIDE knows all the members of.
    /// It stays 461, which On Error traps, for a form or a reference whose declared type isn't known.
    /// </summary>
    internal static Exception NoSuchMember(Vb6Value receiver, VbObject instance, string name, ParserRuleContext ctx) =>
        NoSuchMember(receiver, ctx, instance.ClassDef is { Kind: InterpreterModuleKind.Class, HostedControl: false }
                && string.Equals(receiver.DeclaredAs, instance.ClassName, StringComparison.OrdinalIgnoreCase)
            ? new VBMethodOrDataMemberNotFoundException(name, receiver.Type)
            : new VBRunTimeException(ctx, VBStandardError.MethodOrDataMemberNotFound, name));

    /// <summary>A form's default member is its Controls: <c>Me("Text1")</c> is <c>Me.Controls("Text1")</c> (measured, #9027).</summary>
    internal async Task<Vb6Value> FormsControl(VbObject form, IReadOnlyList<CallArg> args) =>
        await Loading((Form: form, At: args.Select(arg => arg.Value).ToList()), static s => FormMembers.ReadControlsItem(s.Form, s.At));

    // Giving a class instance arguments calls its default member (#4606, #4747).
    internal async Task<Vb6Value> CallDefaultMember(Vb6Value value, List<CallArg> args,
        ParserRuleContext ctx, Stack<List<Vb6Value>>? frames, ExpressionExecutor indexer, bool fromVariable = false)
    {
        if (value.Value is null)
            throw new VBRunTimeException(ctx, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        if (args.Count > 0 && value.Value is VbObject { ClassDef: { Kind: InterpreterModuleKind.Form, PrePass.DefaultMember: null } } form)
            return await FormsControl(form, args);
        if (fromVariable && UsesBuiltInDefault(value))
            return BuiltInDefaultMember(value, args, ctx, let: false);
        if (value.Value is not VbObject obj)
            throw new NotImplementedException("Arguments on a class without a default member are unmeasured (#4906)");
        if (DefaultMemberOf(value, obj) is not { } member)
            throw new VBRunTimeException(ctx, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (member.Kind == PrePass.DefaultMemberKind.Sub)
        {
            if (!IsLateBound(value))
                throw new VBCompileErrorException("Expected Function or variable");
            await RunProcedure(obj.ClassDef, obj.ClassDef.PrePass.Procedures[member.Name], args, obj.InstanceEnv, value, frames);
            return Vb6Value.Variant;
        }
        if (member.Kind == PrePass.DefaultMemberKind.Variable)
            return await IndexDefaultVariable(obj, member, value, args, ctx, indexer, false);
        var proc = member.Kind == PrePass.DefaultMemberKind.Function
            ? obj.ClassDef.PrePass.Procedures.GetValueOrDefault(member.Name)
            : obj.ClassDef.PrePass.Properties.GetValueOrDefault(member.Name)?.Get;
        if (proc is null)
        {
            if (!IsLateBound(value))
                throw new VBCompileErrorException("Invalid use of property");
            throw new VBRunTimeException(ctx, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        }
        // Late-bound, one that takes no argument is read, and the index is for the object it gives (measured, as for any other member, #8230).
        var forItsResult = proc.Parameters.Count == 0 && args.Count > 0 && IsLateBound(value) && !NamedArguments.Any(args);
        var given = await RunProcedure(obj.ClassDef, proc, forItsResult ? [] : args, obj.InstanceEnv, value, frames)
            ?? throw new NotImplementedException("A default member without a value is unmeasured (#4906)");
        return forItsResult ? await indexer.IndexLateBound(given, CallArgumentValues.FromCallArgs(args), ctx) : given;
    }

    internal async Task LetDefaultMember(Vb6Value value, List<CallArg> args, Vb6Value assigned,
        ParserRuleContext ctx, Stack<List<Vb6Value>>? frames, ExpressionExecutor indexer, bool fromVariable = false)
    {
        if (value.Value is null)
            throw new VBRunTimeException(ctx, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        if (fromVariable && UsesBuiltInDefault(value))
        {
            BuiltInDefaultMember(value, args, ctx, let: true);
            return;
        }
        if (value.Value is not VbObject obj)
            throw new NotImplementedException("Arguments assigned to a class without a default Property Let are unmeasured (#4906)");
        if (DefaultMemberOf(value, obj) is not { } member)
            throw new VBRunTimeException(ctx, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (member.Kind == PrePass.DefaultMemberKind.Property
            && obj.ClassDef.PrePass.Properties.GetValueOrDefault(member.Name)?.Let is { } letter)
        {
            args.Add(new CallArg(assigned, null));
            await RunProcedure(obj.ClassDef, letter, args, obj.InstanceEnv, value, frames);
            return;
        }
        if (member.Kind == PrePass.DefaultMemberKind.Variable)
        {
            // VB6 indexes a copy: bounds are checked, but the stored array is unchanged (#4747).
            await IndexDefaultVariable(obj, member, value, args, ctx, indexer, true);
            return;
        }
        // Held in a Variant, a Let through a default Sub or Function is 450, and the member isn't called. Through As
        // Object it is called, then 451 below. The one place the two late-bound forms part (measured, oracle #4779).
        if (value.HeldAsVariant && member.Kind is PrePass.DefaultMemberKind.Sub or PrePass.DefaultMemberKind.Function)
            throw new VBRunTimeException(ctx, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        if (member.Kind == PrePass.DefaultMemberKind.Sub && !IsLateBound(value))
            throw new VBCompileErrorException("Expected Function or variable");
        var proc = member.Kind == PrePass.DefaultMemberKind.Property
            ? obj.ClassDef.PrePass.Properties.GetValueOrDefault(member.Name)?.Get
            : obj.ClassDef.PrePass.Procedures.GetValueOrDefault(member.Name);
        if (proc is null)
        {
            if (!IsLateBound(value))
                throw new VBCompileErrorException("Invalid use of property");
            throw new VBRunTimeException(ctx, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        }
        // VB6 rejects these typed results before Item runs (#4906, native and p-code).
        var declaredClass = ProjectClassFor(proc.ReturnUdtTypeName ?? "");
        if (!proc.ReturnType.IsArray && !IsLateBound(value)
            && declaredClass?.PrePass.DefaultMember is { Kind: PrePass.DefaultMemberKind.Property } declaredDefault
            && declaredClass.PrePass.Properties.GetValueOrDefault(declaredDefault.Name) is { } declaredProperty)
        {
            if (declaredProperty.Let is { Parameters.Count: > 1 })
                throw new VBCompileErrorException("Argument not optional");
            if (declaredProperty.Let is null && declaredProperty.Get is { Parameters.Count: 0 })
                throw new VBCompileErrorException("Invalid use of property");
        }
        var result = await RunProcedure(obj.ClassDef, proc, args, obj.InstanceEnv, value, frames);
        if (result is null && member.Kind != PrePass.DefaultMemberKind.Sub)
            throw new NotImplementedException("A default member without a value is unmeasured (#4906)");
        if (result is { } returned && (returned.Type == Vb6Value.ValueType.Object
            || returned.Type == Vb6Value.ValueType.Control || returned.Type == Vb6Value.ValueType.CSharpProxyObject
            || returned.Type == Vb6Value.ValueType.Nothing))
        {
            var returnedObject = returned.Value as VbObject;
            // Declared to return an interface, it's the interface's default member (measured, #7865).
            var returnedDefault = returnedObject is null ? null : DefaultMemberOf(returned, returnedObject);
            var property = returnedDefault is { Kind: PrePass.DefaultMemberKind.Property }
                ? returnedObject!.ClassDef.PrePass.Properties.GetValueOrDefault(returnedDefault.Name) : null;
            if (property?.Let is { Parameters.Count: 1 } resultLetter)
            {
                await RunProcedure(returnedObject!.ClassDef, resultLetter, [new CallArg(assigned, null)],
                    returnedObject.InstanceEnv, returned, frames);
                return;
            }
            if (!IsLateBound(value) && declaredClass is null
                && (returned.Value is null || returnedObject is not null && returnedDefault is null
                    || property?.Let is { Parameters.Count: > 1 }
                    || property is { Let: null, Get.Parameters.Count: 0 }))
                throw new NotImplementedException(proc.ReturnsVariant
                    ? "A Let through a default member's Object or Variant result is unmeasured (#4906)"
                    : "Let through an object-returning default member is unmeasured (#4906)");
            if (returned.Value is null || returnedObject is not null && returnedDefault is null)
            {
                // As Object alone calls Item twice on these failures (A6/A8, #4906).
                if (!value.HeldAsVariant && IsLateBound(value))
                    await RunProcedure(obj.ClassDef, proc, args, obj.InstanceEnv, value, frames);
                throw new VBRunTimeException(ctx, returned.Value is null && !IsLateBound(value)
                    ? VBStandardError.ObjectVariableOrWithBlockVariableNotSet
                    : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            }
            if (property?.Let is { Parameters.Count: > 1 })
                throw new VBRunTimeException(ctx, VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
            if (property is { Let: null, Get.Parameters.Count: 0 })
            {
                await RunProcedure(returnedObject!.ClassDef, property.Get, [], returnedObject.InstanceEnv, returned, frames);
                throw new VBRunTimeException(ctx, VBStandardError.ObjectNotACollection);
            }
            throw new NotImplementedException("Let through an object-returning default member is unmeasured (#4906)");
        }
        throw new VBRunTimeException(ctx, IsLateBound(value)
            ? VBStandardError.ObjectNotACollection : VBStandardError.ObjectRequired);
    }

    /// <summary>
    /// The default member that <paramref name="value"/> reaches: its class's own, or, through a reference to an interface, the
    /// interface's, by the name the class has for it. Null where there's none, though the class may have one of its own (measured, #7580).
    /// </summary>
    internal PrePass.DefaultMemberInfo? DefaultMemberOf(Vb6Value value, VbObject obj) => DefaultMemberOf(ViewOf(value), obj);

    /// <summary>
    /// The class or the interface that <paramref name="value"/> is a reference to: by its declaration, or in a Variant or an Object by what it was
    /// stored as (measured, #7865). Null where that's the object's own class.
    /// </summary>
    internal ModuleInfo? ViewOf(Vb6Value value) =>
        IsLateBound(value) ? value.KeptInterface is { } kept ? ProjectClassFor(kept) : null : ProjectClassFor(value.DeclaredAs ?? "");

    internal static PrePass.DefaultMemberInfo? DefaultMemberOf(ModuleInfo? view, VbObject obj)
    {
        if (view is null || ReferenceEquals(view, obj.ClassDef))
            return obj.ClassDef.PrePass.DefaultMember;
        // An interface's public variable is a property to the class that implements it.
        return view.PrePass.DefaultMember is not { } member ? null : new(VbInterface.MangledName(view.Name, member.Name),
            member.Kind == PrePass.DefaultMemberKind.Variable ? PrePass.DefaultMemberKind.Property : member.Kind);
    }

    private static bool UsesBuiltInDefault(Vb6Value value) =>
        value.Value is not VbObject
        || value.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form, ClassDef.PrePass.DefaultMember: null }
        && IsLateBound(value) && value.KeptInterface is null;

    // The indexed variable rows in #4906 were measured with one positional argument.
    private static Vb6Value BuiltInDefaultMember(Vb6Value value, List<CallArg> args, ParserRuleContext ctx, bool let)
    {
        if (args is [{ Name: null, Omitted: false, Value: var index }])
        {
            switch (value.Value)
            {
                case ControlFont font when !let:
                    return font.DefaultValue;
                case ControlFont:
                    throw new VBRunTimeException(ctx, value.HeldAsVariant
                        ? VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment
                        : VBStandardError.ObjectNotACollection);
                case VbObject { FormLoaded: true, Controls: { } controls } when index.Value is int or long or byte:
                    var position = Convert.ToInt64(index.Value);
                    if (position < 0 || position >= controls.Count)
                        throw new VBRunTimeException(ctx, VBStandardError.SubscriptOutOfRange);
                    break;
                case Control control when IsLateBound(value) && VBProps.GetIndex(control) is null:
                    VBProps.RefuseIfRemoved(control);
                    throw new VBRunTimeException(ctx, VBStandardError.MustSpecifyIndexForObjectArray);
                case VbApp or VbScreen or VbClipboard:
                    throw new VBRunTimeException(ctx, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
                case VbErr:
                    throw new VBRunTimeException(ctx, VBStandardError.ObjectNotACollection);
            }
        }

        var typeName = value.Value switch
        {
            VbObject form => form.ClassName,
            DebugProxy => "Debug",
            _ => VB6BuiltIns.DebugTypeName(value),
        };
        throw new NotImplementedException($"Arguments on {typeName} are unmeasured (#4906)");
    }

    private async Task<Vb6Value> IndexDefaultVariable(VbObject obj, PrePass.DefaultMemberInfo member,
        Vb6Value value, List<CallArg> args, ParserRuleContext ctx, ExpressionExecutor indexer, bool let)
    {
        if (IsLateBound(value))
            throw new VBRunTimeException(ctx, VBStandardError.ObjectNotACollection);
        NoteMemberAccess(obj, member.Name);
        var (found, field) = await ReadVariable(obj.InstanceEnv, member.Name);
        if (!found)
            throw new NotImplementedException("Default member storage is unavailable (#4906)");
        if (field.Value is not VBArray && field.HasFixedType)
            throw new VBCompileErrorException(let
                ? "Can't assign to read-only property"
                : "Wrong number of arguments or invalid property assignment");
        return await indexer.IndexResult(field, CallArgumentValues.FromCallArgs(args), ctx);
    }

    /// <summary>
    /// A built-in call. With a pump, a built-in that waits (MsgBox, InputBox) is a suspension the pump is told of, and
    /// <c>DoEvents</c> runs what is waiting, as VB6's does (#766). Without one, DoEvents does nothing, as before.
    /// </summary>
    internal async Task<Vb6Value?> CallBuiltIn(string name, List<Vb6Value> args, bool compareText)
    {
        if (name.Equals("CreateObject", StringComparison.OrdinalIgnoreCase) && args.Count is 1 or 2)
        {
            var classArg = args[0];
            if (args.Count == 1)
                classArg.RefuseOddBytes("CreateObject");
            if (classArg.Value is string progId && progId.IndexOf('.') is >= 0 and var dot)
            {
                var cls = LibraryClassFor(progId) ?? throw LibraryClassUnavailable(progId, progId[..dot]);
                if (args.Count == 1)
                    return NewLibraryObject(cls);
            }
        }
        if (Events is not { } events)
            return await BuiltIns.EvaluateBuiltInFunction(name, args, compareText);
        if (args.Count == 0 && string.Equals(name, "DoEvents", StringComparison.OrdinalIgnoreCase))
        {
            var pending = events.DoEvents();
            if (!pending.IsCompleted)
                walkSuspensions++;
            await pending;
            return new Vb6Value(0);
        }
        var window = events.WhileWaitingOnWindow(BuiltIns.EvaluateBuiltInFunction(name, args, compareText));
        if (!window.IsCompleted)
            walkSuspensions++;
        return await window;
    }

    internal async Task<Vb6Value?> CallProxy(ICSharpProxy proxy, string name, List<Vb6Value> args)
    {
        // A Collection keeps a String of an odd number of bytes as it is, and a key goes without its half character (measured, #8828, #8860).
        var raises = proxy is VbErr && name.Equals("Raise", StringComparison.OrdinalIgnoreCase);
        if (proxy is not VbCollection && !raises)
            foreach (var arg in args) arg.RefuseOddBytes(name);
        if (raises)
            for (var i = 0; i < args.Count; i++)
                args[i] = (i < 3 ? await ResolveDefaultMember(args[i]) : args[i]).AsNumberText();
        if (proxy is VbPropertyBag && VbPropertyBag.HasNameArgument(name, args.Count))
            args[0] = await ResolveDefaultMember(args[0]);
        if (proxy is not ICSharpAsyncProxy asyncProxy)
        {
            proxy.Call(name, args);
            return null;
        }
        var pending = asyncProxy.CallAsync(name, args);
        var suspended = Events is { } events ? events.WhileSuspended(pending) : pending;
        if (Events is not null && !suspended.IsCompleted)
            walkSuspensions++;
        return await suspended;
    }

    // Resolved after project names, rather than seeded over user variables or functions (#1156).
    private VbClipboard? clipboard;
    internal VbClipboard Clipboard => clipboard ??= new VbClipboard(stdLib);

    /// <summary>
    /// Set by <c>End</c>, and never cleared: the program is over. Every walk of this interpreter stops at its next
    /// statement, a procedure started later (a Timer tick or a click already queued) runs none of its own, and no
    /// <c>Class_Terminate</c> runs (#775).
    /// </summary>
    /// <remarks>
    /// Checked here as well as through the debugger's abort, because a host with no debugger (a test, the Standalone
    /// runner) has nothing else to stop the walks. Measured on vb6.exe: after <c>End</c> nothing else runs, no form
    /// raises QueryUnload, Unload or Terminate, and no Class_Terminate runs, whether it was reached from an event
    /// procedure, from Form_Load or from Sub Main.
    /// </remarks>
    public bool Ending { get; private set; }

    private bool unimplementedFault;

    // A filter runs before this try's cleanup, even across async boundaries. Never handle the fault here.
    internal bool MarkUnimplementedFault(Exception fault)
    {
        if (fault is NotImplementedException)
            unimplementedFault = true;
        return false;
    }

    /// <summary>
    /// Runs a control's own Paint handler. Something in it that HexIDE can't do yet ends that handler alone, and comes back as the answer:
    /// the program isn't over, so what it lets go of afterwards still terminates (#9245).
    /// </summary>
    internal async Task<NotImplementedException?> PaintAsFarAsItGoes(Func<Task> handler)
    {
        var (over, outside) = (unimplementedFault, painting);
        painting = true;
        try
        {
            await handler();
            return null;
        }
        catch (NotImplementedException missing)
        {
            unimplementedFault = over;
            return missing;
        }
        finally { painting = outside; }
    }

    // A control's own Paint is what runs, and not an event that came up inside it.
    private bool painting;

    /// <summary>Runs any other event's handler, which can come up while a Paint runs: at a DoEvents, or as the Paint gives a new size.</summary>
    internal async Task RunOutsidePaint(Func<Task> handler)
    {
        var outside = painting;
        painting = false;
        try { await handler(); }
        finally { painting = outside; }
    }

    /// <summary>
    /// Raised when a program reaches <c>End</c>, so whoever owns the run ends it: closes its forms, and stops the walks
    /// of any other interpreter in the run. Static, as <see cref="VBWindowContext.Faulted"/> is, because a run's
    /// interpreters are built in more than one place; an owner listens only while its run is live.
    /// </summary>
    public static event Action<BasicInterpreter>? EndReached;

    /// <summary>
    /// <c>End</c>: mark the program over, tell the host, and unwind this walk. The unwind is
    /// <see cref="Debugging.StopExecutionSignal"/>, which every entry point already swallows as a clean stop.
    /// </summary>
    internal Debugging.StopExecutionSignal End()
    {
        Ending = true;
        // End closes every file, as the end of the program does (#1145), and every connection.
        BuiltIns.CloseAtEnd();
        FinishPrinting();
        EndReached?.Invoke(this);
        return new Debugging.StopExecutionSignal();
    }

    /// <summary>
    /// The system ended the program and its forms have had their say: nothing more of it runs, as after <c>End</c>. A game's
    /// <c>DoEvents</c> loop in <c>Sub Main</c> would otherwise go on with no window, and keep the process alive (#8606).
    /// </summary>
    internal void EndedBySystem() => Ending = true;

    /// <summary>While set (AND the debugger is Paused), <see cref="RunProcedure"/> and <see cref="NewObject"/> refuse
    /// to run USER code (any Sub/Function/Property-Get body, or <c>New</c> construction) — used by Immediate-window
    /// evaluation, where running user statements would hit the paused gate on this (UI) thread (deadlock) and mutate
    /// program state. Intrinsic/builtin functions are unaffected (they never reach those sinks). The evaluator sets
    /// it around the eval and resets it in a <c>finally</c>; the extra <c>State==Paused</c> condition means it can
    /// never affect the RESUMED program walk even if it leaks across an async intrinsic's UI-thread yield.</summary>
    public bool SuppressUserProcedureCalls { get; set; }

    /// <summary>
    /// While set, an unresolvable name is an ERROR rather than an implicitly-declared Empty.
    ///
    /// Implicit declaration is a property of the running PROGRAM, not of anything looking at it. A watch or
    /// an Immediate expression naming something out of scope must report that it cannot be evaluated — if it
    /// reports Empty instead, the debugger has invented a variable, and a Break-When-Changed watch then takes
    /// a baseline from a name the program never had and trips on the real one appearing. Sibling of
    /// <see cref="SuppressUserProcedureCalls"/>, and the same principle: observing must not alter.
    /// </summary>
    public bool SuppressImplicitDeclaration { get; set; }

    private ModuleInfo primaryModule = null!;

    /// <summary>The startup module — where top-level statements (or a future <c>Sub Main</c>) run.</summary>
    public ModuleInfo PrimaryModule => primaryModule;

    // The live call stack of running procedure activations (bottom = outermost, top = deepest/current), maintained
    // by RunProcedure. Its Count is the current call DEPTH (used by Step Over/Out); the debugger reads it via
    // IDebugFrame.GetCallStack for the Call Stack window. Not a strict LIFO under overlapping async re-entrancy —
    // frames are removed by identity — but it mirrors the physical stack, matching VB6's Call Stack semantics.
    private readonly List<StatementExecutor> activationStack = new();

    /// <summary>
    /// How many procedure activations deep one interpreter's VB code may go before Error 28, whatever the stack probe
    /// in <see cref="RunProcedure"/> says (#3250).
    /// </summary>
    /// <remarks>
    /// <para>The probe sees native frames only. A debugger's time-slice yield, under F5 and in a made EXE, releases
    /// them and leaves the activations on the heap, so a runaway recursion there never raised 28. In a made EXE it
    /// ran past 687,000 levels and 4 GB in two minutes. In the IDE it starved the machine.</para>
    /// <para>The cap keeps the depth Jen chose on #3228, and bounds the rest. All figures are Windows x64:</para>
    /// <list type="bullet">
    /// <item><b>What 64 MiB of native stack holds with no yield,</b> where the probe decides: a recursive Function,
    /// <c>StackSpaceTests</c>' <c>Down(n)</c>, gets about 1,490 levels in a Debug build and 4,300 in Release. 5,000 is
    /// above both, so the cap doesn't change what that choice gave. A cheaper frame, a bare recursive Sub, is cut
    /// short by it in Release: 64 MiB would hold about 11,260 of those at 5,958 bytes each.</item>
    /// <item><b>What a runaway costs once it's held across yields.</b> In the IDE, commit grew by about 14 KB a level,
    /// linearly (#3250's live check), so 5,000 levels should be about 70 MB. The live recheck at the cap peaked about
    /// 170 MB above idle in the IDE and 140 MB in a made EXE, and reached Error 28 in about 2.5 seconds.</item>
    /// </list>
    /// <para>vb6.exe goes deeper, to 258,825 frames, so this is a divergence, recorded in interpreter-gaps.md.</para>
    /// </remarks>
    internal const int MaxCallDepth = 5_000;

    /// <summary>How many procedures an unwinding error, Stop or End passes between yields, under a debugger (#3250). Small
    /// enough to keep the inline nesting shallow; large enough that a shallow unwind, the usual one, never yields.</summary>
    internal const int UnwindYieldEvery = 32;

    /// <summary>The live procedure-activation call stack (outermost first). Read by the debugger only.</summary>
    public IReadOnlyList<StatementExecutor> ActivationStack => activationStack;

    /// <summary>
    /// The project's own name, which is a QUALIFIER level in VB6 — `Project1.Module1.MyEnum.Foo` and
    /// `Project1.MyPublicEnum` are both legal, and the project level is valid in type position even where
    /// the module level is not.
    ///
    /// <para>
    /// Defaulted to VB6's own default project name so the common case works without wiring; a host that
    /// knows better (the IDE, reading the .vbp) should set it. There is only one project in scope here, so
    /// naming it changes nothing about which declaration is found — the level exists to be ACCEPTED, since
    /// refusing it would refuse legal VB6 for no gain.
    /// </para>
    /// </summary>
    public string ProjectName { get; set; } = "Project1";

    /// <summary>
    /// The names of the project's forms, which a declaration may name as a type (<c>Private mOwner As Form2</c>) though
    /// only the running form is a module here. Set by the host that knows the project; empty otherwise.
    /// </summary>
    public IReadOnlySet<string> ProjectFormNames { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the project references a type library beyond the in-box four, whose types the interpreter can't read:
    /// an unqualified type name nothing here declares may then be that library's. Set by the host; false otherwise.
    /// </summary>
    public bool ReferencesOtherLibraries { get; set; }

    /// <summary>Whether OLE Automation is available. The host sets this when it knows the project's references.</summary>
    internal bool ReferencesStdole { get; set; } = true;

    internal ModuleInfo? ProjectClassFor(string typeName) =>
        Modules.TryGet(typeName, out var module) && module.Kind == InterpreterModuleKind.Class ? module : null;

    /// <summary>
    /// Whether a type name the interpreter has no class, UDT or enum for is still a type a declaration may name (#822
    /// review). It is when it is:
    /// <list type="bullet">
    /// <item>one of VB's own, read out of the in-box type libraries (<see cref="VB6InBoxTypes"/>);</item>
    /// <item>a form, this one or another of the project's, none of which is a class;</item>
    /// <item>a referenced control library's, such as <c>MSFlexGrid</c> or <c>Node</c>;</item>
    /// <item>qualified by a library the interpreter can't read, such as <c>ADODB.Connection</c>;</item>
    /// <item>or unqualified, in a project that references such a library, which may well declare it.</item>
    /// </list>
    /// The last two are a missing input, not a missing name: without the library there is no telling, and the slot is
    /// Nothing either way. A typo then runs on until the variable is used. With nothing referenced, a name nobody
    /// declares stays VB6's "User-defined type not defined".
    /// </summary>
    internal bool IsObjectTypeWithoutClass(string? qualifier, string typeName, out Vb6Value.ValueType? aliasScalar)
    {
        aliasScalar = null;
        if (LibraryClassFor(qualifier is null ? typeName : qualifier + "." + typeName) is not null)
            return true;
        if (VB6InBoxTypes.TryResolve(qualifier, typeName, out var inbox))
        {
            aliasScalar = inbox.Scalar;
            return true;
        }
        if (qualifier is null && (ProjectFormNames.Contains(typeName)
                                  || Modules.TryGet(typeName, out var m) && m.Kind == InterpreterModuleKind.Form
                                  || ControlClassFor(typeName) is not null))
            return true;
        return MayBeFromUnreadLibrary(qualifier);
    }

    internal static bool TryResolveInBoxEnum(string? qualifier, string typeName, out VB6InBoxLibraries.Container container) =>
        qualifier is null
            ? VB6InBoxLibraries.TryEnumType(typeName, out container)
            : VB6InBoxLibraries.TryEnumType(qualifier, typeName, out container);

    // #6864, oracle PR #7009: these names require OLE Automation in the measured variable declarations.
    private static readonly HashSet<string> StdoleVariableTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "OLE_COLOR", "OLE_HANDLE", "StdFont", "StdPicture", "Picture", "Font", "IPictureDisp", "IFontDisp",
    };

    internal bool MissingStdoleType(string typeText)
    {
        const string prefix = "stdole.";
        return !ReferencesStdole
            && StdoleVariableTypes.Contains(typeText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? typeText[prefix.Length..] : typeText);
    }

    /// <summary>
    /// Whether the project has a class or a form of this name, which comes before a library's type of the same name. The library's is
    /// still there when it's named too, as <c>VBA.VbMsgBoxResult</c> (measured, #7994 and #8198).
    /// </summary>
    private bool IsProjectObjectType(string typeName) => ProjectClassFor(typeName) is not null || ProjectFormNames.Contains(typeName);

    // Procedure signatures resolve the library scalar as Dim does (#7994).
    private Vb6Value.ValueType? ResolveProcedureLibraryScalar(string typeText, ModuleInfo owner)
    {
        var (qualifier, typeName) = SplitTypeName(typeText);
        if (TryResolveType(typeName, owner, qualifier, out _))
            return null;
        if (qualifier is null && TryResolveEnum(typeName, owner, out _))
            return Vb6Value.ValueType.Long;   // the project's own, written `Project1.Colours`
        if (qualifier is null && IsProjectObjectType(typeName))
            return null;
        if (TryResolveInBoxEnum(qualifier, typeName, out _))
            return Vb6Value.ValueType.Long;
        if (ControlClassFor(typeText) is not null)
            return null;
        // An object's name too, as a Dim of it is refused.
        if (MissingStdoleType(typeText))
            throw new VBCompileErrorException("User-defined type not defined: " + typeName);
        return IsObjectTypeWithoutClass(qualifier, typeName, out var aliasScalar) ? aliasScalar : null;
    }

    internal (string? Qualifier, string Name) SplitTypeName(string text)
    {
        var parts = text.Split('.');
        if (parts.Length == 1) return (null, parts[0]);

        // Drop a leading project name if that is what it is.
        var i = 0;
        if (parts.Length > 1 && string.Equals(parts[0], ProjectName, StringComparison.OrdinalIgnoreCase))
            i = 1;

        var name = parts[^1];
        return i < parts.Length - 1 ? (parts[^2], name) : (null, name);
    }

    /// <summary>Instantiate a UDT resolved from a specific module's point of view — so `Module2.Point`
    /// gets Module2's Point rather than whichever one loaded last into the program-wide table.
    /// Construct a zero-initialised instance of user-defined type <paramref name="typeName"/> — each
    /// scalar field to its type's default, each nested-UDT field recursively, each Enum-typed field to Long 0.</summary>
    public VbUdt NewUdt(string typeName, string? qualifier, ModuleInfo from)
    {
        if (!TryResolveType(typeName, from, qualifier, out var def))
            throw new VBCompileErrorException("User-defined type not defined: " + typeName);
        return NewUdt(def, 0);
    }

    /// <summary>
    /// A Type whose array bounds name constants takes them in its module's declaration walk (#4595). VB6 resolves them
    /// whatever order the modules run in, so allocating one before its standard module has run runs that module's
    /// declarations first, as reading another module's Const does (#893), and so for every Type nested in it.
    /// Awaited by the allocation's callers, which are async, so that <see cref="NewUdt(UdtTypeDef, int)"/> never waits
    /// on a walk: a caller that skips this gets NewUdt's refusal, not a blocked thread.
    /// </summary>
    internal async Task EnsureTypeBounds(UdtTypeDef def, int depth = 0)
    {
        if (depth > 64)
            return;   // NewUdt reports the recursive Type
        // A String * c takes its width from a Const in the same way (measured, #8021).
        if (def.Fields.Any(f => f.BoundSyntax != null && f.ResolvedBounds is null || f.FixedLength is { } width && width.INTEGERLITERAL() is null))
        {
            var owner = def.DeclaringModule;
            if (owner.Kind == InterpreterModuleKind.Standard && !owner.DeclarationsRun && !owner.DeclarationsRunning)
                await RunModuleDeclarations(owner);
        }
        foreach (var f in def.Fields)
            if (f.UdtTypeName is { } nested && TryResolveNamedUdt(nested, def.DeclaringModule, out var nestedDef))
                await EnsureTypeBounds(nestedDef, depth + 1);
    }

    internal Vb6Value NewUdtArray(UdtTypeDef def, IReadOnlyList<(int, int)>? bounds, bool dynamic = true)
        => NewUdtArray(def, bounds, dynamic, 0, new FieldTypes());

    // The fields' types are looked up once for the array, not once for each element: a name searches every module (#8021).
    private Vb6Value NewUdtArray(UdtTypeDef def, IReadOnlyList<(int, int)>? bounds, bool dynamic, int depth, FieldTypes known)
    {
        Vb6Value MakeElement() => Vb6Value.NewUdt(NewUdt(def, depth, known));
        var type = new Vb6Value.ValueType(Vb6Value.ValueType.UserDefinedType, true);
        var array = bounds is null ? VBArray.Unallocated(Vb6Value.ValueType.UserDefinedType, MakeElement)
            : new VBArray(Vb6Value.ValueType.UserDefinedType, bounds, MakeElement);
        array.ElementRecordType = def;
        array.IsDynamic = dynamic;
        return new Vb6Value(type).WithArray(array);
    }

    private sealed class FieldTypes()
        : Dictionary<UdtField, (UdtTypeDef? NestedType, bool IsEnum)>(ReferenceEqualityComparer.Instance);

    // Field names are resolved where the Type was declared, including when that Type is nested in a foreign record (#8021).
    internal (UdtTypeDef? NestedType, bool IsEnum) ResolveFieldType(UdtTypeDef def, UdtField field)
    {
        if (field.UdtTypeName is not { } name)
            return default;
        if (TryResolveNamedUdt(name, def.DeclaringModule, out var nested))
            return (nested, false);
        return (null, IsEnumType(name, def.DeclaringModule));
    }

    private VbUdt NewUdt(UdtTypeDef def, int depth, FieldTypes? known = null)
    {
        var typeName = def.Name;
        // EnsureTypeBounds runs the owner's declarations where possible; the allocation's executor resolves its own
        // Private Types (#4734) and Public Types in standard modules (#4907) ahead.
        // A private object module's Public Type is refused as the program loads (#5042). An exposed class's own Public
        // Type, allocated above its declaration, still reaches this refusal: VB6 is unmeasured there.
        if (def.Fields.Any(f => f.BoundSyntax != null && f.ResolvedBounds is null))
            throw new NotImplementedException($"Array bounds inside Type '{typeName}' before its declaration are not implemented (#4907)");
        if (depth > 64)
            throw new VBCompileErrorException("Recursive Type definition: " + typeName);
        var fields = new Dictionary<string, Vb6Value>(StringComparer.OrdinalIgnoreCase);
        var typedFields = new Dictionary<string, Vb6Value.ValueType>(StringComparer.OrdinalIgnoreCase);
        var variantFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var autoNewFields = new Dictionary<string, AutoNew>(StringComparer.OrdinalIgnoreCase);
        var objectFields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string>? builtinObjectFields = null;
        Dictionary<string, VB6InBoxTypes.InBoxType>? scalarAliasFields = null;
        var fixedStringWidths = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in def.Fields)
        {
            int? fixedWidth = null;
            if (f.FixedLength is { } length)
                fixedWidth = FixedLengthString.Width(length, def.DeclaringModule.ModuleEnv, ExecutionContext.State);
            if (known is null || !known.TryGetValue(f, out var fieldType))
            {
                fieldType = ResolveFieldType(def, f);
                known?.Add(f, fieldType);
            }
            var (nestedDef, isEnum) = fieldType;
            if (f.IsArray)
            {
                var bounds = f.ResolvedBounds ?? f.Bounds;
                if (nestedDef is not null)
                    fields[f.Name] = NewUdtArray(nestedDef, bounds, bounds is null, depth + 1, known ?? new FieldTypes());
                else if (f.UdtTypeName is { } objectType && !isEnum
                    && (ProjectClassFor(objectType) is not null
                        || objectType.Equals("Object", StringComparison.OrdinalIgnoreCase)
                        || ExpressionExecutor.IsCollectionType(objectType)
                        || IsUdtObjectArrayType(objectType)))
                {
                    var arrayType = new Vb6Value.ValueType(Vb6Value.ValueType.Object, true);
                    fields[f.Name] = bounds is null ? new Vb6Value(arrayType) : new Vb6Value(arrayType, bounds);
                    var array = (VBArray)fields[f.Name].Value!;
                    array.IsDynamic = bounds is null;
                    array.DeclaredClass = ProjectClassFor(objectType)?.Name
                        ?? (ExpressionExecutor.IsCollectionType(objectType) ? "Collection"
                            : objectType.Equals("Object", StringComparison.OrdinalIgnoreCase) ? null
                            : ControlClassFor(objectType) ?? UnqualifiedVbClass(objectType));
                    array.IsFormField = "Form".Equals(array.DeclaredClass, StringComparison.OrdinalIgnoreCase) && ProjectClassFor("Form") is null;
                    if (f.AutoNewClass is { } arrayNew)
                        array.AutoNew = new AutoNew(arrayNew, f.Name);
                }
                else
                {
                    var elementType = f.ScalarType;
                    if (f.UdtTypeName is { } alias && !isEnum)
                    {
                        var dot = alias.LastIndexOf('.');
                        var qualifier = dot < 0 ? null : alias[..dot];
                        var name = alias[(dot + 1)..];
                        if (IsObjectTypeWithoutClass(qualifier, name, out var aliasScalar) && aliasScalar is not null)
                        {
                            var measuredAlias = MeasuredUdtAlias(qualifier, name)
                                ?? throw new NotImplementedException($"Array field '{f.Name}' has an unsupported element type (#4925)");
                            (scalarAliasFields ??= new(StringComparer.OrdinalIgnoreCase)).Add(f.Name, measuredAlias);
                            elementType = aliasScalar;
                        }
                    }
                    elementType ??= isEnum
                        ? Vb6Value.ValueType.Long : throw new VBCompileErrorException("User-defined type not defined: " + f.UdtTypeName);
                    var arrayType = new Vb6Value.ValueType(elementType, true);
                    fields[f.Name] = bounds is null ? new Vb6Value(arrayType) : new Vb6Value(arrayType, bounds);
                    if (fixedWidth is { } width)
                        fields[f.Name] = fields[f.Name].WithArray(FixedLengthString.Array(width, bounds));
                    ((VBArray)fields[f.Name].Value!).IsDynamic = bounds is null;
                }
                continue;
            }
            if (f.AutoNewClass is { } made)
            {
                if (!ExpressionExecutor.IsCollectionType(made)
                    && (!Modules.TryGet(made, out var classModule) || classModule.Kind != InterpreterModuleKind.Class || classModule.HostedControl))
                    throw new NotImplementedException($"Field '{f.Name}' declared As New inside Type '{typeName}' is not implemented (#1488)");
                fields[f.Name] = Vb6Value.Nothing;
                autoNewFields[f.Name] = new AutoNew(made, f.Name);
                continue;
            }
            if (f.UdtTypeName is { } className && nestedDef is null && !isEnum
                && ProjectClassFor(className) is { } projectClass)
            {
                fields[f.Name] = Vb6Value.Nothing;
                objectFields[f.Name] = projectClass.Name;
                continue;
            }
            if (f.UdtTypeName is { } slotType
                && (slotType.Equals("Object", StringComparison.OrdinalIgnoreCase) || ExpressionExecutor.IsCollectionType(slotType)))
            {
                fields[f.Name] = Vb6Value.Nothing;
                objectFields[f.Name] = ExpressionExecutor.IsCollectionType(slotType) ? "Collection" : "Object";
                continue;
            }
            if (f.UdtTypeName is { } objectName && nestedDef is null && !isEnum)
            {
                var dot = objectName.LastIndexOf('.');
                var qualifier = dot < 0 ? null : objectName[..dot];
                var name = objectName[(dot + 1)..];
                if (IsObjectTypeWithoutClass(qualifier, name, out var aliasScalar) || ExpressionExecutor.IsCollectionType(objectName))
                {
                    if (aliasScalar is { } scalarAlias)
                    {
                        typedFields[f.Name] = scalarAlias;
                        fields[f.Name] = new Vb6Value(scalarAlias);
                        if (MeasuredUdtAlias(qualifier, name) is { } measuredAlias)
                            (scalarAliasFields ??= new(StringComparer.OrdinalIgnoreCase)).Add(f.Name, measuredAlias);
                        continue;
                    }
                    // A field declared as one of the project's forms binds as a project class's does (#7624).
                    if (qualifier is null && Modules.TryGet(name, out var formModule) && formModule.Kind == InterpreterModuleKind.Form)
                    {
                        fields[f.Name] = Vb6Value.Nothing;
                        objectFields[f.Name] = formModule.Name;
                        (builtinObjectFields ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(f.Name);
                        continue;
                    }
                    if (ControlClassFor(objectName) is { } libraryClass)
                    {
                        fields[f.Name] = Vb6Value.Nothing;
                        objectFields[f.Name] = libraryClass;
                        continue;
                    }
                    // The scalar object fields measured in #3924 and #7624 (native and p-code). OLE wasn't.
                    if ((qualifier is null || qualifier.Equals("VB", StringComparison.OrdinalIgnoreCase))
                            && (ControlObjectType.IsIntrinsic(name) && !name.Equals("OLE", StringComparison.OrdinalIgnoreCase)
                                || name.Equals("Control", StringComparison.OrdinalIgnoreCase)
                                || name.Equals("Form", StringComparison.OrdinalIgnoreCase))
                        || (qualifier is null || qualifier.Equals("stdole", StringComparison.OrdinalIgnoreCase))
                            && (name.Equals("StdFont", StringComparison.OrdinalIgnoreCase)
                                || name.Equals("StdPicture", StringComparison.OrdinalIgnoreCase)))
                    {
                        fields[f.Name] = Vb6Value.Nothing;
                        objectFields[f.Name] = name;
                        (builtinObjectFields ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(f.Name);
                        continue;
                    }
                    throw new NotImplementedException($"Object field '{f.Name}' inside Type '{typeName}' is not implemented (#3924): its VB6 behaviour is unmeasured");
                }
            }
            // An Enum field is a typed Long, as an Enum variable is (measured, #1005).
            if (f.ScalarType is { } declared && VbNumeric.IsDeclarableScalar(declared))
                typedFields[f.Name] = declared;
            else if (isEnum)
                typedFields[f.Name] = Vb6Value.ValueType.Long;
            else if (f.UdtTypeName is null && (f.ScalarType is null || f.ScalarType == Vb6Value.ValueType.EmptyVariant))
                variantFields.Add(f.Name);
            if (fixedWidth is { } stringWidth)
            {
                fields[f.Name] = FixedLengthString.Initial(stringWidth);
                fixedStringWidths[f.Name] = stringWidth;
            }
            else if (f.ScalarType is { } scalar)
                fields[f.Name] = new Vb6Value(scalar);
            else if (f.UdtTypeName is not null)
                fields[f.Name] = nestedDef is not null ? Vb6Value.NewUdt(NewUdt(nestedDef, depth + 1, known))
                    : isEnum ? new Vb6Value(0L)   // an Enum-typed field is a Long
                    : throw new VBCompileErrorException("User-defined type not defined");
            else
                fields[f.Name] = Vb6Value.Variant;
        }
        return new VbUdt(typeName, fields, typedFields, variantFields, autoNewFields, objectFields, fixedStringWidths)
        {
            Definition = def,
            BuiltinObjectFields = builtinObjectFields,
            ScalarAliasFields = scalarAliasFields,
            IsPrivate = def.IsPrivate,
        };
    }

    // #4925's 2026-12-14 rows measured arrays and lengths for these stdole scalar aliases.
    private static VB6InBoxTypes.InBoxType? MeasuredUdtAlias(string? qualifier, string name) =>
        VB6InBoxTypes.TryResolve(qualifier, name, out var alias) && alias.Library.Equals("stdole", StringComparison.OrdinalIgnoreCase)
            && alias.Name is "OLE_COLOR" or "OLE_HANDLE" or "OLE_XPOS_CONTAINER" or "OLE_OPTEXCLUSIVE" or "FONTNAME" or "FONTSIZE"
            ? alias : null;

    // `VB.Label` as the `Label` its elements are checked and read as, unless a project class has that name (#7624).
    private string UnqualifiedVbClass(string typeName) =>
        typeName.StartsWith("VB.", StringComparison.OrdinalIgnoreCase) && ProjectClassFor(typeName[3..]) is null
            ? typeName[3..] : typeName;

    private bool IsUdtObjectArrayType(string typeName)
    {
        var dot = typeName.LastIndexOf('.');
        return IsObjectTypeWithoutClass(dot < 0 ? null : typeName[..dot], typeName[(dot + 1)..], out var scalar)
            && scalar is null;
    }

    /// <summary>
    /// The value a store keeps, copied as VB6 copies it: a UDT deeply, an array level by level
    /// (<see cref="VBArray.CopyForLet"/>), a String buffer independently, everything else as it is. Applied wherever VB6 copies: a Let into a variable, a
    /// field or an element, a ByVal argument and a For Each variable, and so a Function's return. A <c>VbObject</c> is
    /// never copied: objects are references, so <c>Set b = a</c> shares, and a copied array shares its objects with the
    /// original (measured, #970: <c>b(0) Is a(0)</c>). Each is held once more, so the copy AddRefs it, and every array then
    /// has exactly one holder, which is what lets <see cref="ReleaseRef"/> descend into one. A ByRef argument never comes
    /// here: it shares the caller's slot.
    /// </summary>
    public Vb6Value CopyForStore(Vb6Value v) => CopyForStore(v, 0);

    // Whole fixed String arrays are only copyable into matching declared arrays (#179 / PR #4923).
    internal Vb6Value CopyDeclaredArrayForStore(Vb6Value v) => v.Value is VBArray array
        ? v.WithArray(array.CopyForLet(element => CopyElement(element, 1))) : CopyForStore(v);

    internal Vb6Value CopyObjectArrayForStore(VBArray source, VBArray destination)
    {
        var copy = source.CopyForLet(element => element.Value is null ? Vb6Value.Nothing : CopyElement(element, 1),
            destination.ElementType);
        copy.DeclaredClass = destination.DeclaredClass;
        copy.DeclaredControlView = destination.DeclaredControlView;
        return Vb6Value.NewArray(copy);
    }

    private Vb6Value CopyForStore(Vb6Value v, int depth) => v.Value switch
    {
        string => v.CopyString(),
        VbUdt udt => CopyUdt(udt),
        VBArray { FixedStringWidth: not null } => throw new NotImplementedException(
            "Copying a whole fixed-length String array is not implemented (#179): its assignment rules are unmeasured"),
        VBArray array => v.WithArray(array.CopyForLet(element => CopyElement(element, depth + 1))),
        _ => v,
    };

    private Vb6Value CopyUdt(VbUdt udt)
    {
        var copy = udt.DeepClone();
        HoldFields(copy);
        return Vb6Value.NewUdt(copy);

        void HoldFields(VbUdt bag)
        {
            foreach (var field in bag.EnumerateFields())
                if (field.Value.Value is VbUdt nested) HoldFields(nested);
                else if (field.Value.Value is VBArray array) HoldArray(array);
                else AddRef(field.Value);
        }

        void HoldArray(VBArray array)
        {
            foreach (var element in array.EnumerateElements())
                if (element.Value is VbUdt nested) HoldFields(nested);
                else if (element.Value is VBArray inner) HoldArray(inner);
                else AddRef(element);
        }
    }

    // Arrays nested in arrays are copied recursively. A store into an element copies too, so no array can come to hold
    // itself; the bound refuses where the alternative would be a stack overflow taking the host down.
    private const int MaxArrayNesting = 1000;

    private Vb6Value CopyElement(Vb6Value element, int depth)
    {
        if (depth > MaxArrayNesting)
            throw new NotImplementedException(
                $"An array nested more than {MaxArrayNesting} deep is not copied: HexIDE refuses rather than overflow its stack (#970).");
        AddRef(element);
        return CopyForStore(element, depth);
    }

    internal bool IsStandaloneFont(string name) =>
        name.Equals("stdole.StdFont", StringComparison.OrdinalIgnoreCase)
        || name.Equals("StdFont", StringComparison.OrdinalIgnoreCase) && !Modules.TryGet(name, out _);

    /// <summary>Instantiate a class or form (<c>New ClassName</c>). A form gets its own window context (#4598).
    /// For a class, build this instance's OWN field env by cloning the
    /// class template env (so the shared <c>Debug</c>/<c>Err</c>/global slots carry over) then re-running the
    /// class's top-level <c>Dim</c> declarations against it — each <c>Dim</c> allocates a FRESH slot, giving true
    /// per-instance field storage. Finally, if the class declares <c>Private Sub Class_Initialize()</c>, fire it
    /// on the new instance (after the field Dims, so it can set fields) — VB6's construction hook.</summary>
    public Task<VbObject> NewObject(string className) => NewObject(className, null);

    private async Task<VbObject> NewObject(string className, Action<VbObject>? publish)
    {
        // `New` in the Immediate window would run field-init + Class_Initialize (statements → the paused gate →
        // deadlock) and mutate state. Blocked here, before construction. Scoped to Paused (see RunProcedure).
        if (SuppressUserProcedureCalls && DebugController?.State == Debugging.DebugState.Paused)
            throw new Debugging.ImmediateEvalException("Creating objects is not available in the Immediate window.");
        if (!Modules.TryGet(className, out var classDef) || classDef.Kind is not (InterpreterModuleKind.Class or InterpreterModuleKind.Form) || classDef.HostedControl)
            throw new VBCompileErrorException("User-defined type not defined: " + className);
        // A class that claims an interface must supply all of it. VB6 refuses to BUILD such a program; with no
        // compile step to refuse at, the check runs here — once per class, before the first instance exists, so
        // no half-built object escapes. Recorded only on success, so a failing class raises on every attempt.
        if (classDef.PrePass.Implemented.Count > 0 && !verifiedImplementers.Contains(classDef.Name))
        {
            VbInterface.VerifyConformance(classDef, Modules);
            verifiedImplementers.Add(classDef.Name);
        }
        if (classDef.Kind == InterpreterModuleKind.Form)
        {
            if (Forms is null)
                throw new NotImplementedException($"New {className} requires a forms program (#4598).");
            return await Forms.MakeInstance(classDef, publish);
        }
        await ResolveObjectModuleEnums(classDef);
        var instanceEnv = classDef.ModuleEnv.Clone();
        await RunDeclarationItems(classDef, instanceEnv);
        var instance = new VbObject(classDef, instanceEnv) { Interpreter = this };
        createdClasses.Add(new WeakReference<VbObject>(instance));
        if (createdClasses.Count >= compactCreatedClassesAt)
        {
            // A long-running program makes and drops objects without end. Drop the entries whose object has terminated or
            // gone, keeping creation order, and let the list double before the next pass, so the cost stays amortised.
            createdClasses.RemoveAll(e => !e.TryGetTarget(out var o) || o.Terminated);
            compactCreatedClassesAt = Math.Max(MinCompactCreatedClasses, createdClasses.Count * 2);
        }
        publish?.Invoke(instance);
        if (classDef.PrePass.Procedures.TryGetValue("Class_Initialize", out var init))
        {
            // The object under construction is held while Class_Initialize runs, as the New expression holds it in
            // VB6. Without the hold it stood at 0, so a call from Class_Initialize to one of the object's own
            // methods, which counts Me, took it to 1 and back to 0 on return and fired Class_Terminate before
            // construction had finished (measured: VB6 runs Initialize, then both siblings, then nothing until the
            // last reference goes). The hold is dropped without the zero check, so the object is handed back at
            // whatever Initialize left it: 0 for the caller's Set to count, or more if Initialize stored Me.
            instance.RefCount++;
            try
            {
                await RunProcedure(classDef, init, [], instanceEnv, Vb6Value.NewObject(instance));
            }
            finally
            {
                instance.RefCount--;
            }
        }
        return instance;
    }

    // #1490: retain the live classes while releasing module and Static storage, then drop those holds in
    // reverse creation order. A shared object still terminates only when its last reference goes.
    internal async Task ReleaseProgramObjects()
    {
        var instances = new List<VbObject>();
        foreach (var entry in createdClasses)
            if (entry.TryGetTarget(out var instance) && !instance.Terminated && instance.RefCount > 0)
            {
                AddRef(Vb6Value.NewObject(instance));
                instances.Add(instance);
            }
        var slots = new HashSet<int>(ExecutionContext.State.ModuleStatics.InSourceOrder());
        foreach (var module in Modules.All)
            if (module.Kind == InterpreterModuleKind.Standard)
                foreach (var slot in module.ModuleEnv.variableToLocation.Values)
                    if (!predeclaredSlots.Contains(slot) && ExecutionContext.State.DefaultFormOf(slot) is null)
                        slots.Add(slot);
        foreach (var slot in slots)
        {
            var value = ExecutionContext.State[slot];
            if (value.Value is not (VbObject or VbCollection or VBArray or VbUdt or LibraryObject or ITagged))
                continue;
            ExecutionContext.State[slot] = Vb6Value.Nothing;
            await ReleaseRef(value);
        }
        for (var i = instances.Count - 1; i >= 0; i--)
            await ReleaseRef(Vb6Value.NewObject(instances[i]));
        createdClasses.Clear();
    }

    // ---- Class_Terminate reference counting (interpreter-advanced Phase 4.2) ----
    // Real slot-based refcounting: named-storage + transient holders are counted on the VbObject; Terminate fires
    // at zero. Runtime execution machinery (in-bounds), not a scan of ExecutionState (unsound under E2). A `New`
    // object is handed back at 0 and is AddRef'd by whatever first stores it (Set / ByVal param). While it is being
    // built, NewObject holds it, so a method Class_Initialize calls on it cannot take it to 0. Class_Initialize's
    // own Me is not counted either (a lifecycle hook — see RunProcedure).

    /// <summary>Increment the count for references the interpreter tracks. Callers do AddRef(new) BEFORE
    /// Release(old) at every store, so
    /// <c>Set x = x</c> and aliased assignment can't transiently hit zero and self-terminate.</summary>
    public void AddRef(Vb6Value v)
    {
        if (v.Value is LibraryObject host)
            host.References++;
        else if (v.Value is VbObject o && !o.Terminated)
            o.RefCount++;
        else if (v.Value is VbCollection c)
            c.RefCount++;
        else if (v.Value is ITagged item)
            item.Tag.Hold();
    }

    /// <summary>A new Collection (#1471), with no references yet: <c>New Collection</c> hands it back as <c>New</c> hands
    /// back a class instance, for whatever first stores it to count.</summary>
    public VbCollection NewCollection()
    {
        if (SuppressUserProcedureCalls && DebugController?.State == Debugging.DebugState.Paused)
            throw new Debugging.ImmediateEvalException("Creating objects is not available in the Immediate window.");
        return new VbCollection(this);
    }

    /// <summary>Decrement the reference count of a live class instance; fire <c>Class_Terminate</c> the instant it
    /// reaches zero. Async because the hook runs user code. An array releases each object it holds, nested arrays
    /// included: an array has one holder (<see cref="CopyForStore"/>), so releasing the holder releases its contents. That
    /// is what terminates a local object array's objects at <c>End Sub</c>, as VB6 does (measured, #970).</summary>
    public async Task ReleaseRef(Vb6Value v)
    {
        if (v.Value is LibraryObject host)
        {
            ReleaseLibraryObject(host);
            return;
        }
        if (v.Value is VbObject o && !o.Terminated)
        {
            o.RefCount--;
            if (o.RefCount <= 0)
                await FireTerminate(o);
        }
        else if (v.Value is VbUdt bag)
        {
            foreach (var field in bag.EnumerateFields())
                await ReleaseRef(field.Value);
        }
        // A ParamArray's elements are its caller's arguments, and the copies it made of the rest are released with the call
        // (#2462), so releasing the array itself, as `a = Array(7)` does, releases nothing.
        else if (v.Value is VBArray { IsParamArray: false } array)
        {
            // An array of numbers or text holds nothing to release, and walking a million of them took longer than the ReDim.
            if (array.ElementType is { } type && VbNumeric.IsDeclarableScalar(type))
                return;
            foreach (var element in array.EnumerateElements())
                if (element.Value is not (null or string or ValueType))
                    await ReleaseRef(element);
        }
        // A Collection whose last reference goes releases what it holds, first to last (measured, #1471).
        else if (v.Value is VbCollection c && --c.RefCount <= 0)
            await c.ReleaseItems();
        else if (v.Value is ITagged item && item.Tag.Drop() is { } held)
            await ReleaseRef(held);
    }

    /// <summary>Run the instance's <c>Private Sub Class_Terminate</c> (if any), one-shot. Sets <see
    /// cref="VbObject.Terminated"/> BEFORE dispatching so the hook's own <c>Me</c> AddRef/Release are no-ops and
    /// re-entry / double-terminate is impossible. Symmetric to the <c>Class_Initialize</c> dispatch in
    /// <see cref="NewObject"/>.</summary>
    public async Task FireTerminate(VbObject o)
    {
        // A debugger reset (Stop) unwinds the walk via StopExecutionSignal, which runs this refcount teardown in
        // RunProcedure's finally — but VB6 `End` fires NO Class_Terminate (oracle-verified), so suppress it while
        // the debugger is aborting, once the program itself has reached End, or while an unimplemented fault unwinds (#767).
        if (o.Terminated || Ending || unimplementedFault || DebugController?.IsAborting == true)
            return;
        o.Terminated = true;
        // A form's hook is its own Form_Terminate, raised once it has unloaded and is released (#973).
        var hook = o.ClassDef.Kind == InterpreterModuleKind.Form ? o.ClassDef.FormEventName("Terminate") : "Class_Terminate";
        if (o.ClassDef.PrePass.Procedures.TryGetValue(hook, out var term))
        {
            var previous = terminatingInstance.Value;
            var scope = new TerminatingInstance(o, previous);
            terminatingInstance.Value = scope;
            o.Terminating = true;
            try
            {
                await RunProcedure(o.ClassDef, term, [], o.InstanceEnv, Vb6Value.NewObject(o));
            }
            finally
            {
                o.Terminating = false;
                scope.Active = false;
                terminatingInstance.Value = previous;
            }
        }
        // Auto-unadvise (Phase 5): a terminating listener drops its `WithEvents` connections from their sources
        // (VB6 releases the connection point on Terminate), so no source retains a sink into a dead instance —
        // the dispatch-time Terminated skip is a safety net, this is the real cleanup.
        foreach (var name in o.ClassDef.PrePass.WithEventsNames)
            // Only looked at: read as the program reads it, a control of an unloaded form asks for the form to load again (#8378).
            if (ExecutionContext.TryInspectVariable(o.InstanceEnv, name, out var srcVal) && srcVal.Value is VbObject src)
                src.RemoveSink(o, name);
        // Cascade: after the hook runs (VB6 tears members down after Class_Terminate), release this instance's own
        // field references, so a sole-owned sub-object (composition) terminates too. ReleaseRef no-ops the
        // inherited Debug/Err proxies and value-typed fields, so walking every field slot is safe. A cyclic field
        // never reaches this path (its count never hit zero); a shared field just decrements. (Inter-field
        // teardown order is unpinned — Dictionary order — no oracle constraint yet.)
        foreach (var slot in o.InstanceEnv.variableToLocation.Values)
            if (!predeclaredSlots.Contains(slot) && ExecutionContext.State.DefaultFormOf(slot) is null)
                // Shared program names are not this instance's fields (#2555, #1490).
                await ReleaseRef(ExecutionContext.State[slot]);
        // Then its procedures' Statics, in the order the module declares them (measured, #1491).
        if (o.Statics is { } statics)
            foreach (var slot in statics.InSourceOrder())
                await ReleaseRef(ExecutionContext.State[slot]);
        if (o.ClassDef.Kind == InterpreterModuleKind.Form)
            Forms?.Terminated(o);
    }

    // Class_Initialize / Class_Terminate are lifecycle HOOKS, not ordinary methods: their `Me` is not a counted
    // reference (counting it would terminate a half-built instance at Initialize's scope-exit, and Terminate's Me
    // is already neutralised by the Terminated flag). Ordinary methods DO count Me (so a running method defers a
    // last-ref drop until it returns — oracle-verified).
    private static bool IsLifecycleHook(string name)
        => name.Equals("Class_Initialize", StringComparison.OrdinalIgnoreCase)
           || name.Equals("Class_Terminate", StringComparison.OrdinalIgnoreCase);

    // ---- statement-temporary frames (Phase 4.2b: function-return / temporary transfer) ----
    // Each statement runs inside a temporary frame — a list holding the object RESULT of every user Function/Get
    // call made during that statement, plus any `New` object the statement creates. A returned object carries the
    // return-name's un-released hold (RunProcedure never releases the return-name); adopting it into the CALLER's
    // frame and releasing at statement-end means a DISCARDED result terminates right after its statement, while an
    // ASSIGNED one is kept alive by the store's AddRef (the store out-lives the flush by exactly the one net
    // reference). The frame STACK is per-activation (owned by each StatementExecutor — like currentEnv/withTargets
    // — NOT an interpreter field), so overlapping awaits from re-entrant event dispatch can't pop each other's
    // frames. Push/pop are strictly LIFO around each statement (finally-bracketed in the StatementExecutor).

    /// <summary>End a statement's temporary frame: release each adopted call-result / <c>New</c> temp — a
    /// discarded object terminates here. The StatementExecutor pops the frame first, then hands it here, so a
    /// Terminate triggered by the flush can't re-enter the frame being drained.</summary>
    public async Task FlushFrame(List<Vb6Value> frame)
    {
        foreach (var t in frame)
            await ReleaseRef(t);
        await ReleaseLetGo();
    }

    /// <summary>Releases what the Tags of a control's items let go of in the statement that ended. Each statement of a single-line If does
    /// it too, where the line has one frame.</summary>
    internal async Task ReleaseLetGo()
    {
        while (letGo is { } gone)
        {
            letGo = null;
            foreach (var t in gone)
                await ReleaseRef(t);
        }
    }

    private List<Vb6Value>? letGo;

    /// <summary>Releases what a control's item held, once the statement that ended it is over. The control's own code
    /// can't await a Class_Terminate.</summary>
    internal void ReleaseAfterStatement(Vb6Value v) => (letGo ??= []).Add(v);

    // Adopt a call's object return into the CALLER's current statement frame — a transfer, no AddRef. Called by
    // RunProcedure with the caller's own frame stack (threaded from the calling executor), so it targets the
    // caller's activation, never a re-entrant one. No-op if the caller has no active frame (return then leaks —
    // the safe direction). An array return is adopted too: the return name holds its own copy (#970), so the objects in
    // it are released at the caller's statement end, after whatever stored the result has copied it.
    private static void AdoptReturn(Vb6Value? ret, Stack<List<Vb6Value>>? callerFrames)
    {
        if (ret is { Value: VbObject or VBArray or VbCollection or LibraryObject or ITagged } r && callerFrames is { Count: > 0 })
            callerFrames.Peek().Add(r);
    }

    /// <summary>Adopt a freshly-created <c>New</c> object into the current statement frame with a held reference,
    /// so a transient that is never stored (e.g. <c>Debug.Print (New Foo).Name</c>, or a <c>New</c> passed to a
    /// built-in) still terminates at statement-end. The <c>AddRef</c> here nets against the frame flush; any store
    /// (<c>Set</c>) or ByVal-param bind AddRefs again, leaving exactly the destination's hold after the flush. If
    /// there is no active frame the object simply isn't tracked (leaks — the safe direction).</summary>
    public Vb6Value AdoptNewTemp(Vb6Value v, Stack<List<Vb6Value>> frames)
    {
        if (v.Value is VbObject or VbCollection or LibraryObject && frames.Count > 0)
        {
            AddRef(v);
            frames.Peek().Add(v);
        }
        return v;
    }

    public BasicInterpreter(IBasicStandardLibrary stdLib,
        ModuleExecutionContext executionContext,
        ExecutionEnvironment rootEnv,
        string code,
        string primaryName = "Module1",
        IReadOnlyList<(string Name, string Code)>? additionalModules = null,
        IReadOnlyList<(string Name, string Code)>? classModules = null,
        InterpreterModuleKind primaryKind = InterpreterModuleKind.Standard,
        IReadOnlyList<(string Name, string Code)>? formModules = null,
        CompilationConstants? compilationConstants = null)
        : this(stdLib, executionContext, rootEnv, code, primaryName, additionalModules, classModules, primaryKind,
            formModules, compilationConstants, hostedControls: null)
    {
    }

    internal BasicInterpreter(IBasicStandardLibrary stdLib,
        ModuleExecutionContext executionContext,
        ExecutionEnvironment rootEnv,
        string code,
        string primaryName,
        IReadOnlyList<(string Name, string Code)>? additionalModules,
        IReadOnlyList<(string Name, string Code)>? classModules,
        InterpreterModuleKind primaryKind,
        IReadOnlyList<(string Name, string Code)>? formModules,
        CompilationConstants? compilationConstants,
        IReadOnlyList<(string Name, string Code)>? hostedControls, bool compileOnDemand = false)
    {
        Err = new VbErr(() => ProjectName);
        ExecutionContext = executionContext;
        this.compileOnDemand = compileOnDemand;
        this.compilationConstants = compilationConstants ?? CompilationConstants.Vb6;
        BuiltIns = new VB6BuiltIns(stdLib)
        {
            VbaBitness = VbaBitness,
            RDCoreAdditions = RDCoreAdditions,
            ResolveDefaultForUse = (value, use) => ResolveDefaultMember(value, use).AsTask(),
            AppTitle = () => App.TitleOrNull,
            ProjectResources = () => Resources,
            ErrObject = () => Err,
            WatchRunEnd = () =>
            {
                var session = DebugController?.Session;
                return () => Ending || DebugController is { } debug && (debug.IsAborting || debug.Session != session);
            },
        };
        this.stdLib = stdLib;
        this.rootEnv = rootEnv;
        this.code = code;
        // A relative path in a file statement is the project's folder's (#1145), read when the file is opened, since the
        // project's details arrive after the interpreter is built.
        BuiltIns.Files.ProjectFolder = () => App.Path;
        App = new VbApp(AppInfo.None, BuiltIns.Files);

        // Build the primary (startup) module over the caller-provided rootEnv, then any additional modules —
        // each with its own env, ALL sharing one ExecutionState so slots are program-global (this is why ByRef
        // aliasing across modules works, and why cross-form sharing needs a project-scope hoist — see E1).
        // A form's run has the form as its primary module, of kind Form: a template whose running form is an instance of
        // it (#822). Its env is the template's, which every instance is cloned from.
        primaryModule = BuildModule(primaryName, primaryKind, code, rootEnv);
        prepass = primaryModule.PrePass;
        Modules.Add(primaryModule);

        if (additionalModules != null)
            foreach (var (name, modCode) in additionalModules)
                Modules.Add(BuildModule(name, InterpreterModuleKind.Standard, modCode, new ExecutionEnvironment()));

        // Class modules are TEMPLATES, not singletons — registered so `New`/`Dim As`/`TypeOf` resolve the name,
        // but instantiated only on use (each instance gets its own field env), never run at program start.
        // Their deferred Enum values are resolved separately from instance declarations (#6510).
        if (classModules != null)
            foreach (var (name, modCode) in classModules)
                Modules.Add(BuildModule(name, InterpreterModuleKind.Class, modCode, new ExecutionEnvironment()));
        if (hostedControls != null)
            foreach (var (name, modCode) in hostedControls)
                Modules.Add(BuildModule(name, InterpreterModuleKind.Class, modCode, new ExecutionEnvironment(), hostedControl: true));

        // The project's other forms are templates too (#822): each running form is an instance of one, made where the
        // form's name is first used.
        if (formModules != null)
            foreach (var (name, modCode) in formModules)
                Modules.Add(BuildModule(name, InterpreterModuleKind.Form, modCode, new ExecutionEnvironment()));

        CheckKeywordProcedureCalls();

        // An Enum's identity is PROJECT-scoped, so two modules exporting the same Public Enum NAME is an
        // error in VB6 at the declaration — no use required. That one is raised here, at load, because
        // that is where VB6 raises it and there is nothing later to attach it to.
        var publicEnums = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in Modules.All)
            foreach (var en in m.PrePass.Enums.Keys)
                if (!m.PrePass.PrivateEnums.Contains(en) && !publicEnums.Add(en))
                    throw new VBCompileErrorException("Ambiguous name detected: " + en);

        // Library folds must not outrank project declarations collected by a later pre-pass (#4594).
        foreach (var module in Modules.All)
            foreach (var read in module.PrePass.EnumLibraryNames)
            {
                NotImplementedException Unsupported() => new(
                    $"Enum {read.Enum}, member '{read.Member}': project name '{read.Name}' is not implemented (#4914)");
                var standardReader = module.Kind == InterpreterModuleKind.Standard;
                if (read.Qualified)
                {
                    var parts = read.Name.Split('.');
                    var lead = parts[0];
                    var member = parts[1];
                    var inBoxContainer = parts.Length == 2 && VB6InBoxLibraries.IsContainer(lead);
                    var deferredToProject = false;
                    foreach (var owner in Modules.All)
                    {
                        var standard = owner.Kind == InterpreterModuleKind.Standard;
                        var namedModule = standard && owner.Name.Equals(lead, StringComparison.OrdinalIgnoreCase);
                        var namedEnum = owner.PrePass.Enums.ContainsKey(lead);
                        if (!namedModule && !namedEnum) continue;
                        var hasTypeName = owner.PrePass.Enums.ContainsKey(member) || owner.PrePass.Types.ContainsKey(member);
                        var missingModuleMember = namedModule && owner.PrePass.ModuleName(member) is null && !hasTypeName;
                        var publicConst = namedModule && owner.PrePass.ModuleConsts.TryGetValue(member, out var projectConst)
                            && projectConst.Public;
                        var publicEnumQualifier = !namedModule && standard && !owner.PrePass.PrivateEnums.Contains(lead)
                            && TryResolveQualifier(lead, module, out var qualifier)
                            && ReferenceEquals(qualifier.EnumMembers, owner.PrePass.Enums[lead]);
                        if (!standardReader)
                        {
                            if (module.Kind == InterpreterModuleKind.Class && inBoxContainer && missingModuleMember)
                                throw new VBCompileErrorException("Method or data member not found");
                            // #6510, Q2c/Q2f and Q7/FQ7: a standard module's Public Const or Public Enum member.
                            if (!inBoxContainer
                                || !(publicConst || publicEnumQualifier && owner.PrePass.Enums[lead].ContainsKey(member)))
                                throw Unsupported();
                            module.PrePass.DeferEnum(read.Enum, read.Member);
                            deferredToProject = true;
                            break;
                        }
                        // SP6 native/p-code measurements in #4762 (oracle PR #4818).
                        if (namedModule && lead.Equals("VBA", StringComparison.OrdinalIgnoreCase)
                            || namedEnum && lead.Equals("VBRUN", StringComparison.OrdinalIgnoreCase))
                            throw new VBCompileErrorException("Name conflicts with existing module, project, or object library");
                        // From here on, SP6 native/p-code measurements in #4914 (oracle PRs #6509 and #6514).
                        // A standard module named VBRUN is VBA's name conflict too (row Q5).
                        if (namedModule && lead.Equals("VBRUN", StringComparison.OrdinalIgnoreCase))
                            throw new VBCompileErrorException("Name conflicts with existing module, project, or object library");
                        if (missingModuleMember)
                            throw new VBCompileErrorException("Method or data member not found");

                        if (!inBoxContainer || ReferenceEquals(owner, module))
                            throw Unsupported();
                        var hasProjectValue = false;
                        if (namedModule)
                        {
                            hasProjectValue = publicConst;
                            if (owner.PrePass.Procedures.TryGetValue(member, out var procedure)
                                && !procedure.IsPrivate && procedure.Parameters.Count == 0)
                                throw new VBCompileErrorException(procedure.IsFunction
                                    ? "Constant expression required" : "Expected Function or variable");
                            if (!hasProjectValue && !hasTypeName && !owner.PrePass.PublicVariables.Contains(member)
                                && !owner.PrePass.HasOtherModuleName(member)
                                && !owner.PrePass.Enums.Keys.Any(name => !owner.PrePass.PrivateEnums.Contains(name)
                                    && owner.PrePass.EnumMemberNames(name).Contains(member, StringComparer.OrdinalIgnoreCase)))
                                throw new VBCompileErrorException("Method or data member not found");
                        }
                        else if (publicEnumQualifier)
                        {
                            hasProjectValue = owner.PrePass.Enums[lead].ContainsKey(member);
                            if (!hasProjectValue && !owner.PrePass.EnumMemberNames(lead).Contains(member, StringComparer.OrdinalIgnoreCase))
                                throw new VBCompileErrorException("Method or data member not found");
                        }
                        if (!hasProjectValue) throw Unsupported();
                        module.PrePass.DeferEnum(read.Enum, read.Member);
                        deferredToProject = true;
                        break;
                    }
                    if (!deferredToProject && read.Refusal is { } qualifiedRefusal) throw qualifiedRefusal;
                    continue;
                }
                foreach (var other in Modules.All)
                {
                    var own = ReferenceEquals(module, other);
                    var kind = other.PrePass.ModuleName(read.Name);
                    if (own && kind == PrePass.ModuleNameKind.Variable
                        || !own && other.Kind == InterpreterModuleKind.Standard && other.PrePass.PublicVariables.Contains(read.Name))
                        throw new VBCompileErrorException("Constant expression required");
                    if (other.PrePass.ModuleConsts.TryGetValue(read.Name, out var constant)
                        && (own || other.Kind == InterpreterModuleKind.Standard && constant.Public))
                    {
                        if (own && constant.Declaration.Start.TokenIndex >= module.PrePass.EnumDeclaredAt[read.Enum])
                            throw new VBCompileErrorException("Constant expression required");
                        module.PrePass.DeferEnum(read.Enum, read.Member);
                        continue;
                    }
                    if (own && kind is not null
                        || !own && other.Kind == InterpreterModuleKind.Standard && other.PrePass.HasOtherModuleName(read.Name))
                    {
                        if (standardReader && !own && other.PrePass.DeclareSubs.Contains(read.Name))
                            throw new VBCompileErrorException("Expected Function or variable");
                        if (other.PrePass.Procedures.TryGetValue(read.Name, out var procedure))
                        {
                            if (standardReader)
                            {
                                if (HasRequiredParameter(procedure))
                                    throw new VBCompileErrorException("Argument not optional");
                                if (!procedure.IsFunction)
                                    throw new VBCompileErrorException("Expected Function or variable");
                                if (procedure.Parameters.All(p => p.Optional))
                                    throw new VBCompileErrorException("Constant expression required");
                            }
                            else if (procedure.Parameters.Count == 0)
                            {
                                if (own)
                                    throw new VBCompileErrorException("Circular dependencies between modules");
                                if (module.Kind == InterpreterModuleKind.Class && !procedure.IsFunction)
                                    throw new VBCompileErrorException("Expected Function or variable");
                            }
                        }
                        if (own && other.PrePass.Declares.TryGetValue(read.Name, out var declare))
                        {
                            if (!declare.IsFunction && (standardReader || declare.Parameters.Count == 0))
                                throw new VBCompileErrorException(HasRequiredParameter(declare)
                                    ? "Argument not optional" : "Expected Function or variable");
                            if (standardReader && declare.IsFunction && declare.Parameters.All(p => p.Optional))
                                throw new VBCompileErrorException("Constant expression required");
                        }
                        if (standardReader)
                        {
                            if (!own && other.PrePass.Properties.TryGetValue(read.Name, out var property)
                                && property.Get is { IsPrivate: false } getter && getter.Parameters.All(p => p.Optional))
                                throw new VBCompileErrorException("Constant expression required");
                            if (own && other.PrePass.Enums.Keys.Any(name =>
                                other.PrePass.EnumDeclaredAt[name] > module.PrePass.EnumDeclaredAt[read.Enum]
                                && other.PrePass.EnumMemberNames(name).Contains(read.Name, StringComparer.OrdinalIgnoreCase)))
                                throw new VBCompileErrorException("Constant expression required");
                        }
                        throw Unsupported();
                    }
                    foreach (var (name, members) in other.PrePass.Enums)
                        if (members.ContainsKey(read.Name))
                        {
                            var isPrivate = other.PrePass.PrivateEnums.Contains(name);
                            if (own || other.Kind != InterpreterModuleKind.Standard || isPrivate && !standardReader)
                                throw Unsupported();
                            if (!isPrivate)
                                module.PrePass.DeferEnum(read.Enum, read.Member);
                        }
                }
                if (read.Refusal is { } refusal) throw refusal;
            }

        // Seed the program-global Debug and Err objects into EVERY module env, each at a SINGLE shared slot
        // (never a per-env alloc, which would mint N distinct objects). Sharing the slot also removes the old
        // Err field/slot divergence across a SetCode recompile.
        SeedProgramGlobal("Debug", () => new Vb6Value(new DebugProxy(stdLib)));
        SeedProgramGlobal("Err", () => new Vb6Value(Err));
        SeedProgramGlobal("App", () => new Vb6Value(App));

        // A predeclared class name is a shared As New slot (#2555), separate from every explicit New.
        foreach (var module in Modules.All)
            if (module.Kind == InterpreterModuleKind.Class && module.PrePass.PredeclaredId)
            {
                SeedProgramGlobal(module.Name, () => Vb6Value.Nothing, module.Name);
                if (rootEnv.TryGetVariableLocation(module.Name, out var slot))
                {
                    ExecutionContext.State.MarkAutoNew(slot, module.Name, module.Name);
                    predeclaredSlots.Add(slot);
                }
            }

        // Each module sees the other standard modules' Public variables and Consts unqualified, behind its own names
        // (#880). Set after every module's pre-pass, which is what lists them.
        foreach (var m in Modules.All)
            m.ModuleEnv.ProjectNames = ProjectNames.For(m, Modules.All);
        ProjectExports = ProjectNames.For(null, Modules.All);
    }

    /// <summary>What <c>Project1.G</c> can name: every module's exports, whoever is asking.</summary>
    internal ProjectNames? ProjectExports { get; private set; }

    private static bool HasRequiredParameter(ProcedureInfo procedure) =>
        procedure.Parameters.Any(p => !p.Optional && !p.ParamArray);

    /// <summary>The program-global <c>App</c> object, describing the project this program came from.</summary>
    public VbApp App { get; private set; } = new(AppInfo.None);

    internal Win32Resources Resources { get; private set; } = new();

    private VbScreen? screen;

    /// <summary>
    /// The program-global <c>Screen</c> object (#2431). Not a seeded variable, as <c>App</c> is: like <c>Clipboard</c>, the
    /// name is reached only where nothing the program declares claims it, so a user's <c>Function Screen</c> or
    /// <c>Dim Screen</c> still wins, and the Locals window does not list it.
    /// </summary>
    public VbScreen Screen => screen ??= new VbScreen(this, stdLib);

    private VbForms? formsCollection;

    /// <summary>The program-global <c>Forms</c> (#2496), reached as <see cref="Screen"/> is.</summary>
    public VbForms FormsCollection => formsCollection ??= new VbForms(this);

    private VbPrinters? printers;
    private VbPrinter? printer;
    internal RegionInfo? PrinterRegion { private get; init; }
    internal IPrinterTextMetrics PrinterMetrics { get; set; } = PrinterTextMetrics.Instance;
    // The host's printed-documents folder when the run engine set one (#7107, task 3.5), and the refusal otherwise.
    internal IPrinterOutput PrinterOutput { get; set; } = new HostPrinterOutput();
    internal Func<PrinterTextStyle, IPdfFontSource> PrinterFontSource { get; set; } = style => new PdfFontSource(style.SkiaStyle);
    private VbPrinters Printers => printers ??= new VbPrinters((PrinterRegion ?? RegionInfo.CurrentRegion).IsMetric);
    private VbPrinter Printer => printer ??= new VbPrinter((PrinterRegion ?? RegionInfo.CurrentRegion).IsMetric, this);

    internal void SelectPrinter(Vb6Value value)
    {
        if (value.Value is null)
            throw new VBRunTimeException(VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        if (value.Value is not VbPrinter selected)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        // Set Printer = Printer raised 13, as a program's first statement and through a variable holding Printer alike
        // (#7107's third sitting). Only a Printers(i) object can be selected.
        if (ReferenceEquals(selected, Printer))
        {
            if (Printer.HasDocument)
                throw VbPrinter.Refused("selection with a document open");
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        }
        // #7271: selection keeps the program's Printer object and its font and position. There is one device here.
        // With an open document, EndDoc resets the position before selection (#7107, oracle PR #7299).
        Printer.SelectDevice();
    }

    /// <summary>
    /// Saves what the program was still printing, as its end does. The program is over, so a failure isn't its own to trap: under
    /// <c>On Error Resume Next</c> it would run on past its own <c>End</c>. It ends the run and says why instead (#8551). It's
    /// said once: not for a document whose error the program has had from its own <c>EndDoc</c>.
    /// </summary>
    internal void FinishPrinting()
    {
        if (printer?.Finish() is { } failure)
            throw new NotImplementedException($"What the program printed isn't saved. {failure.Why}", failure);
    }

    internal void DiscardPrinting() => printer?.KillDoc();

    /// <summary>The library object a name nothing else claims stands for, or null: <c>Screen</c> (#2431) and <c>Forms</c>
    /// (#2496).</summary>
    internal Vb6Value? UnclaimedLibraryObject(string name) =>
        name.Equals("Screen", StringComparison.OrdinalIgnoreCase) ? new Vb6Value(Screen)
        : name.Equals("Forms", StringComparison.OrdinalIgnoreCase) ? new Vb6Value(FormsCollection)
        : name.Equals("Printer", StringComparison.OrdinalIgnoreCase) ? new Vb6Value(Printer)
        : name.Equals("Printers", StringComparison.OrdinalIgnoreCase) ? new Vb6Value(Printers)
        : (Vb6Value?)null;

    /// <summary>
    /// Tell the running program which project it is. Called by the host before <c>Execute</c>; a program
    /// with no project behind it (the test harness, the bare interpreter) keeps <see cref="AppInfo.None"/>
    /// and reports empty strings rather than inventing an identity.
    /// </summary>
    public void SetAppInfo(AppInfo info)
    {
        if (info.ProjectName is { } name)
            ProjectName = name;
        Resources = Win32Resources.Load(info.ResourceFilePath);
        App = new VbApp(info, BuiltIns.Files);
        SeedProgramGlobal("App", () => new Vb6Value(App));
        BuiltIns.ControlLibraries = info.ControlLibraries ?? [];
        BuiltIns.CommandLine = info.CommandLine;
    }

    /// <summary>The program-global <c>Err</c> object. Shared with the <c>Err</c> slot in every module env (see
    /// <see cref="SeedProgramGlobal"/>), so runtime error traps and user <c>Err.Number</c> reads see one state.</summary>
    public readonly VbErr Err;

    // What a module's #If can name besides its own #Consts: the project's arguments and the built-ins (#1112).
    private readonly CompilationConstants compilationConstants;
    private readonly bool compileOnDemand;
    private readonly List<HexIDE.IDE.DeferredProcedure> deferredProcedures = [];

    /// <summary>
    /// The procedures that don't parse and wait for their first call (#7204), module by module as the program was built. The
    /// constructor parses every module, so this is complete once it returns.
    /// </summary>
    internal IReadOnlyList<HexIDE.IDE.DeferredProcedure> DeferredProcedures => deferredProcedures;
    internal VbaBitness VbaBitness => compilationConstants.VbaBitness;
    internal bool IsVba64 => VbaBitness == VbaBitness.Bit64;

    /// <summary>
    /// Whether this run takes RDCore's additions to VB6, which is when its project targets RDCore (#4967): PNG in
    /// <c>LoadPicture</c>, and an Image's <c>Opacity</c>. A VB6 or VBA project has none of them. This is the one place a run
    /// decides it; the built-ins and the forms' controls are told from here.
    /// </summary>
    internal bool RDCoreAdditions => compilationConstants.Target == ProjectTarget.RDCore;

    // Each module's conditional compilation is applied before it is parsed, so an inactive branch is never parsed, as in
    // vb6.exe, and a directive's error stops the program as it loads (#1112). The text is the parser's alone: the code
    // window and every save keep the module as written.
    private ModuleInfo BuildModule(string name, InterpreterModuleKind kind, string moduleCode, ExecutionEnvironment env,
        bool hostedControl = false) => ParseStack.Run(() =>
    {
        var pp = new PrePass(env, ExecutionContext.State)
        {
            ObjectModule = kind != InterpreterModuleKind.Standard,
            HostedControl = hostedControl,
            VbaBitness = compilationConstants.VbaBitness
        };
        var source = ConditionalCompiler.Preprocess(moduleCode, compilationConstants, name).Text;
        pp.Visit(compileOnDemand ? ParseOnDemand(source, name, pp) : Parse(source, name));
        if (compileOnDemand)
        {
            foreach (var procedure in pp.Procedures.Values)
                Report(procedure);
            foreach (var property in pp.Properties.Values)
            {
                Report(property.Get);
                Report(property.Let);
                Report(property.Set);
            }

            void Report(ProcedureInfo? procedure)
            {
                if (procedure?.DeferredCompile?.Error is { } error)
                    ReportDeferred(name, procedure, error);
            }
        }
        var module = new ModuleInfo(name, kind, pp, env)
        {
            HostedControl = hostedControl,
            ParsedText = compileOnDemand ? moduleCode : null
        };
        foreach (var def in pp.Types.Values)
            def.DeclaringModule = module;
        return module;
    });

    private void ReportDeferred(string module, ProcedureInfo procedure, VBCompileErrorException error)
    {
        var declared = procedure.Declaration!.Start.Line;
        deferredProcedures.Add(new HexIDE.IDE.DeferredProcedure(procedure.ContextName, error.Message, new HexIDE.IDE.ErrorLocation(module, error.Line ?? declared)));
        ProcedureDeferred?.Invoke(module, procedure.ContextName, declared, error.Line, error.Message);
    }

    private void CheckKeywordProcedureCalls()
    {
        // These call forms were syntax errors without a declaration (#6602). Check names once every module's
        // declarations are available. The statement walker still resolves and executes the actual call.
        foreach (var module in Modules.All)
            CheckKeywordProcedureCalls(module, module.PrePass.KeywordProcedureCalls, mayDefer: compileOnDemand);
    }

    private void CheckKeywordProcedureCalls(ModuleInfo module, List<VB6Parser.ICS_B_ProcedureCallContext> calls, bool mayDefer = false)
    {
        foreach (var call in calls.OrderBy(call => call.Start.TokenIndex))
        {
            var keyword = call.keyword;
            var name = keyword.Text;
            if (HasProcedure(module, name, publicOnly: false)
                || Modules.All.Any(other => other.Kind == InterpreterModuleKind.Standard
                    && HasProcedure(other, name, publicOnly: true)))
                continue;

            var error = new VBCompileErrorException(StatementExecutor.WrongCount(name, call.argsCall()) ?? "Syntax error") { Line = keyword.Line };
            ErrorPlace.Note(error, module.Name, keyword.Line, procedure: null);
            // As a syntax error, it stops only its own procedure under Compile On Demand (#8845).
            if (!mayDefer || !Defer(call, error))
                throw error;
        }

        bool Defer(VB6Parser.ICS_B_ProcedureCallContext call, VBCompileErrorException error)
        {
            foreach (var (name, procedure) in module.PrePass.Procedures)
                if (Holds(procedure))
                {
                    module.PrePass.Procedures[name] = Deferred(procedure);
                    return true;
                }
            foreach (var property in module.PrePass.Properties.Values)
            {
                if (Holds(property.Get))
                    property.Get = Deferred(property.Get!);
                else if (Holds(property.Let))
                    property.Let = Deferred(property.Let!);
                else if (Holds(property.Set))
                    property.Set = Deferred(property.Set!);
                else
                    continue;
                return true;
            }
            return false;

            bool Holds(ProcedureInfo? procedure) => procedure?.Declaration is { } declaration
                && declaration.Start.TokenIndex <= call.Start.TokenIndex && call.Start.TokenIndex <= declaration.Stop.TokenIndex;

            // The first error of a procedure is the one it stops with.
            ProcedureInfo Deferred(ProcedureInfo procedure)
            {
                if (procedure.DeferredCompile is not null)
                    return procedure;
                ErrorPlace.NameProcedure(error, procedure.ContextName);
                ReportDeferred(module.Name, procedure, error);
                return procedure with { DeferredCompile = new DeferredCompile(error) };
            }
        }

        static bool HasProcedure(ModuleInfo module, string name, bool publicOnly) =>
            (module.PrePass.Procedures.TryGetValue(name, out var procedure)
                || module.PrePass.Declares.TryGetValue(name, out procedure))
            && (!publicOnly || !procedure.IsPrivate);
    }

    // The module being parsed, named in a syntax error's message so the person fixes the right file (#759).
    private string? parsingModule;

    internal PredictionMode? ModuleParsePredictionMode { get; private set; }

    private Antlr4.Runtime.Tree.IParseTree Parse(string source, string moduleName)
    {
        var lexer = new VB6Lexer(new AntlrInputStream(new StringReader(source))) { IsVba64 = IsVba64 };
        lexer.RemoveErrorListeners();
        lexer.AddErrorListener(this);
        parsingModule = moduleName;
        try
        {
            var tokens = NextCounterList.Tokens(lexer);
            OtherDialectRefusal.Check(tokens, source);
            var parser = new VB6Parser(tokens) { IsVba64 = IsVba64 };
            parser.RemoveErrorListeners();
            parser.AddErrorListener(this);
            try
            {
                var tree = ParseWithFallback(parser, p => p.startRule(), moduleName: moduleName);
                ModuleParsePredictionMode = parser.Interpreter.PredictionMode;
                return tree;
            }
            catch (VBCompileErrorException)
            {
                OtherDialectRefusal.Check(tokens, source, wordOperators: true);
                throw;
            }
        }
        catch (VBCompileErrorException e) when (e.Line is { } line && ErrorPlace.Note(e, moduleName, line, procedure: null))
        {
            throw;
        }
        finally
        {
            parsingModule = null;
        }
    }

    internal T ParseWithFallback<T>(VB6Parser parser, Func<VB6Parser, T> parse,
        bool bailOnError = false, bool requireEnd = false, string? moduleName = null) => ParseStack.Run(() =>
    {
        ParseDepthGuard.CheckNesting(parser, moduleName);
        parser.CacheSllConflictMerges();
        parser.RemoveErrorListeners();
        parser.AddParseListener(new ParseDepthGuard(moduleName: moduleName));
        parser.Interpreter.PredictionMode = PredictionMode.SLL;
        parser.ErrorHandler = new BailErrorStrategy();
        try
        {
            var tree = parse(parser);
            // Standalone rules can accept a prefix under SLL; let LL decide the whole entry.
            if (requireEnd && parser.CurrentToken.Type != TokenConstants.EOF)
                throw new ParseCanceledException();
            return tree;
        }
        catch (ParseCanceledException)
        {
            // SLL can mispredict call-versus-array syntax. Retry with LL and the original error policy.
            parser.Reset();
            parser.RemoveParseListeners();
            parser.AddParseListener(new ParseDepthGuard(moduleName: moduleName));
            parser.Interpreter.PredictionMode = PredictionMode.LL;
            parser.ErrorHandler = bailOnError ? new BailErrorStrategy() : new DefaultErrorStrategy();
            if (!bailOnError)
                parser.AddErrorListener(this);
            return parse(parser);
        }
    });

    private string SyntaxErrorAt(int line, int column) =>
        $"in {(parsingModule is null ? "" : parsingModule + ", ")}line {line}:{column}";

    /// <summary>Parse a standalone VB6 expression (an Immediate-window entry) into a value-statement tree. Uses the
    /// interpreter's throwing error listener, so a syntax error surfaces as <c>VBCompileErrorException</c>. Requires
    /// the WHOLE input to be one expression — trailing tokens (e.g. <c>count +</c>) are a syntax error, not ignored.</summary>
    public VB6Parser.ValueStmtContext ParseValueStmt(string expression)
    {
        var lexer = new VB6Lexer(new AntlrInputStream(new StringReader(expression)) { name = SourceLiteralText.TypedInput });
        var parser = new VB6Parser(new CommonTokenStream(lexer));
        lexer.RemoveErrorListeners();
        parser.RemoveErrorListeners();
        lexer.AddErrorListener(this);
        parser.AddErrorListener(this);
        var tree = ParseWithFallback(parser, p => p.valueStmt(), requireEnd: true);
        if (parser.CurrentToken.Type != Antlr4.Runtime.TokenConstants.EOF)
            throw new VBCompileErrorException($"Unexpected token '{parser.CurrentToken.Text}'");
        return tree;
    }

    /// <summary>Try to parse a single Immediate-window line as a STATEMENT (<c>blockStmt</c>) — for statement
    /// execution in break mode (P7c). Returns null when the input isn't a clean, whole statement, so the caller can
    /// fall back to evaluating it as an expression. NON-throwing (unlike <see cref="ParseValueStmt"/>): a bail error
    /// strategy plus a whole-input (EOF) check mean a bare expression, a partial line, or a non-statement simply
    /// yields null. NB a bare identifier parses as an <c>implicitCallStmt</c> (a no-arg call) — the caller only
    /// executes <c>letStmt</c>/<c>setStmt</c>, so `count` still falls back to being evaluated.</summary>
    public VB6Parser.BlockStmtContext? TryParseStatement(string input)
    {
        var lexer = new VB6Lexer(new AntlrInputStream(new StringReader(input)) { name = SourceLiteralText.TypedInput });
        var parser = new VB6Parser(new CommonTokenStream(lexer));
        lexer.RemoveErrorListeners();
        parser.RemoveErrorListeners();
        parser.ErrorHandler = new Antlr4.Runtime.BailErrorStrategy();   // any syntax error → bail; we return null
        try
        {
            var stmt = ParseWithFallback(parser, p => p.blockStmt(), bailOnError: true, requireEnd: true);
            // Require the WHOLE line to be one statement — trailing tokens (`count + `) mean it isn't a clean one.
            return parser.CurrentToken.Type == Antlr4.Runtime.TokenConstants.EOF ? stmt : null;
        }
        catch (Exception)   // ParseCanceledException (bail) / ParseDepthGuard / etc. — not a parseable statement
        {
            return null;
        }
    }

    // Allocate a shared slot for `name` exactly once (reusing an existing one if any module env already has it —
    // the recompile-reuse case), then point every module env's `name` at that one slot. Distinct from
    // AllocVariable, which always allocs and would produce a separate slot per env.
    private void SeedProgramGlobal(string name, Func<Vb6Value> factory, string? declaredClass = null)
    {
        int slot = -1;
        foreach (var m in Modules.All)
            if (m.ModuleEnv.TryGetVariableLocation(name, out var existing)) { slot = existing; break; }
        if (slot < 0)
            slot = ExecutionContext.State.Alloc(factory(), null, declaredClass);
        else
            // Recompile over a reused rootEnv (VBWindowContext.SetCode): refresh the reused slot to THIS
            // interpreter's object so the `Err` field the traps write IS the slot user code reads (a fresh run
            // also correctly resets Err). Without this, the field and slot would diverge post-recompile.
            ExecutionContext.State[slot] = factory();
        foreach (var m in Modules.All)
            if (!m.ModuleEnv.TryGetVariableLocation(name, out _))
                m.ModuleEnv.DefineVariable(name, slot);
        programGlobals[name] = slot;
    }

    // The names every module is given in one shared slot (Debug, Err, App, a predeclared class), for ProjectScope.
    private readonly Dictionary<string, int> programGlobals = new(StringComparer.OrdinalIgnoreCase);

    internal bool IsProgramGlobal(ExecutionEnvironment env, string name) =>
        programGlobals.TryGetValue(name, out var global) && env.TryGetVariableLocation(name, out var slot) && slot == global;

    /// <summary>
    /// An environment that sees only what the whole project sees: every module's Public variables and Consts and Public
    /// Enum members, through <see cref="ProjectNames"/>, and the program's globals. No module's own Private names, and no
    /// procedure's locals. A watch added with Module (All Modules) evaluates here: in VB6 a standard module's Public
    /// variable is found, and a module's Private variable or a local is not, even in its own scope (measured, #4452).
    /// </summary>
    internal ExecutionEnvironment ProjectScope()
    {
        var env = new ExecutionEnvironment { ProjectNames = ProjectNames.For(null, Modules.All) };
        foreach (var (name, slot) in programGlobals)
            env.DefineVariable(name, slot);
        return env;
    }

    private readonly List<int> predeclaredSlots = new();

    internal async Task ReleasePredeclaredInstances()
    {
        foreach (var slot in predeclaredSlots)
        {
            var value = ExecutionContext.State[slot];
            ExecutionContext.State[slot] = Vb6Value.Nothing;
            await ReleaseRef(value);
        }
    }

    public async Task Execute()
    {
        declarationsRun = true;
        try
        {
            foreach (var m in Modules.All)
                if (!ReferenceEquals(m, primaryModule) && m.Kind == InterpreterModuleKind.Standard)
                    await RunModuleDeclarations(m);
            if (primaryModule.Kind == InterpreterModuleKind.Standard)
                await RunModuleDeclarations(primaryModule);
            await ResolveObjectModuleEnums();
            if (primaryModule.Kind != InterpreterModuleKind.Standard)
                await RunModuleDeclarations(primaryModule);

            var statementExecutor = new StatementExecutor(this, rootEnv, primaryModule);
            topLevelExecutor = statementExecutor;
            foreach (var block in primaryModule.PrePass.topLevelBlocks)
                await statementExecutor.Execute(block, moduleDeclarations: false);
        }
        catch (Debugging.StopExecutionSignal)
        {
            // A debugger reset (Stop) unwound the walk cleanly (refcount teardown ran, suppressed) — swallow it.
        }
        finally
        {
            topLevelExecutor?.LetGoOfWiths();
            topLevelExecutor = null;
            if (Forms is null)
                await ReleasePredeclaredInstances();
        }
    }

    /// <summary>
    /// Sub Main is about to run, after module declarations. Only the corpus smoke run listens, to start its window (#4863).
    /// </summary>
    internal static event Action? StartupSubMainStarted;

    /// <summary>
    /// A module's pre-pass finished with a deferred procedure. Only the corpus smoke worker listens.
    /// The event is static because each worker process runs one project.
    /// </summary>
    internal static event Action<string, string, int, int?, string>? ProcedureDeferred;

    /// <summary>
    /// Run the project's <c>Sub Main</c> — the startup object a code-only Standard EXE begins at, which is
    /// what <c>Startup="Sub Main"</c> in the .vbp selects.
    /// </summary>
    ///
    /// <remarks>
    /// <para>
    /// The startup lookup is NOT ordinary procedure resolution, and reusing <see cref="CallProcedure"/>
    /// would have been wrong. Every rule here is measured
    /// (<c>corpus/conformance/sub-main-startup.json</c>):
    /// </para>
    /// <list type="bullet">
    /// <item><b>Project-wide.</b> A <c>Sub Main</c> in any standard module is found, not only the startup
    ///   module's own — measured with Main in Module2 and nothing in Module1.</item>
    /// <item><b>Visibility is ignored.</b> A <c>Private Sub Main</c> is a valid startup, including one in
    ///   a module other than the primary. That is the rule that makes this different from ordinary
    ///   resolution, which sees a foreign module's <c>Public</c> only — so a <c>Private</c> Main
    ///   elsewhere would have been invisible and the project wrongly refused.</item>
    /// <item><b>Exactly one.</b> Two modules declaring <c>Main</c> is "Ambiguous name detected: Main",
    ///   even when one is <c>Private</c> and the other <c>Public</c> — which ordinary resolution would
    ///   not treat as a clash at all.</item>
    /// <item><b>A parameterless Sub, not a Function.</b> A <c>Function Main</c> does not qualify, and
    ///   neither does a <c>Sub Main</c> with any parameter list — <i>including</i> one whose only
    ///   parameter is <c>Optional</c>. Both give "Must have startup form or Sub Main()".</item>
    /// </list>
    /// <para>
    /// Both errors are VB6 compile errors. <see cref="FindStartupSubMain"/> raises them from the pre-pass tables, so
    /// the IDE asks it before the run begins and reports either as a start that never became a run (#759). Class
    /// modules are excluded: a class member is not a project startup, and searching every module indiscriminately
    /// would find one.
    /// </para>
    /// </remarks>
    public async Task RunStartupSubMain()
    {
        StartupMainReturned = false;
        var startup = FindStartupSubMain();

        try
        {
            // Hoist EVERY standard module's module-level declarations first, the primary's included.
            // Execute() does this for the non-primary modules and then runs the primary's top-level
            // blocks, which doubles as its own hoist; entering through Main skips that, so without this
            // the startup module's own `Const`/`Dim` are never initialised. Measured symptom: a module
            // with `Private Const vbCancel = 7` printed Empty instead of 7 — a wrong value introduced by
            // the new entry point rather than found by it.
            //
            // These are declarations, not statements: VB6 refuses an executable statement outside a
            // procedure ("Invalid outside procedure", measured), so nothing here can have an effect
            // beyond seeding values.
            await RunModuleDeclarations();

            StartupSubMainStarted?.Invoke();
            await RunProcedure(startup.Module, startup.Proc, Array.Empty<CallArg>(), isEntry: true);
            StartupMainReturned = true;
        }
        catch (Debugging.StopExecutionSignal)
        {
            // A debugger reset (Stop) unwound the walk cleanly — swallowed exactly as Execute() does.
        }
        finally
        {
            if (Forms is null)
                await ReleasePredeclaredInstances();
            ReleaseLibraryGlobals();
        }
    }

    // Set once the modules' declarations have run, by Execute, RunStartupSubMain or RunModuleDeclarations.
    private bool declarationsRun;

    /// <summary>
    /// Run every standard module's module-level declarations, once, in list order: the primary's too when it is a
    /// standard module. Sub Main's run does this before Main, and a form's run before the form is created (#256): a
    /// module's Consts are then filled and its arrays sized, so a form reads a module's Public Const as VB6 does, not as
    /// Empty. A form module's declarations are its instance's, and run when the instance is made
    /// (<see cref="RunFormDeclarations"/>); a class's run per instance at New.
    /// Deferred class and form Enum values belong to the project and are resolved here too (#6510).
    /// </summary>
    public async Task RunModuleDeclarations()
    {
        if (declarationsRun)
            return;
        declarationsRun = true;
        RunningDeclarations = true;
        try
        {
            foreach (var m in Modules.All)
                if (m.Kind == InterpreterModuleKind.Standard)
                    await RunModuleDeclarations(m);
            await ResolveObjectModuleEnums();
        }
        finally
        {
            RunningDeclarations = false;
        }
    }

    private async Task RunDeclarationItems(ModuleInfo module, ExecutionEnvironment env, bool? moduleDeclarations = null)
    {
        var constantsEvaluatedAhead = new HashSet<VB6Parser.ConstStmtContext>();
        var executor = new StatementExecutor(this, env, module) { ConstantsEvaluatedAhead = constantsEvaluatedAhead };
        foreach (var item in module.PrePass.DeclarationItems)
        {
            if (moduleDeclarations is null)
                executor = new StatementExecutor(this, env, module) { ConstantsEvaluatedAhead = constantsEvaluatedAhead };
            if (item is VB6Parser.BlockContext block)
                await executor.Execute(block, moduleDeclarations);
            else if (item is VB6Parser.TypeStmtContext type)
                await executor.ResolveTypeBounds(type);
            else if (item is VB6Parser.EnumerationStmtContext enumeration)
                await executor.ResolveEnumValues(enumeration);
        }
    }

    internal static bool IsModuleDeclaration(VB6Parser.BlockStmtContext statement) =>
        statement.constStmt() != null || statement.variableStmt() != null;

    // Resolve dependencies only while executing declarations, never by relating the pre-pass tables up front.
    internal async Task RunModuleDeclarations(ModuleInfo module)
    {
        if (module.DeclarationsRunning)
            throw new VBCompileErrorException("Circular dependencies between modules");
        if (module.DeclarationsRun)
            return;
        module.DeclarationsRunning = true;
        var wasRunning = RunningDeclarations;
        RunningDeclarations = true;
        try
        {
            await RunDeclarationItems(module, module.ModuleEnv, moduleDeclarations: true);
            module.DeclarationsRun = true;
        }
        finally
        {
            module.DeclarationsRunning = false;
            RunningDeclarations = wasRunning;
        }
    }

    private async Task ResolveObjectModuleEnums()
    {
        foreach (var module in Modules.All)
            if (module.Kind != InterpreterModuleKind.Standard)
                await ResolveObjectModuleEnums(module);
    }

    // A class's or form's Enum belongs to the project before any instance exists (#6510).
    internal async Task ResolveObjectModuleEnums(ModuleInfo module)
    {
        if (module.PrePass.DeferredEnums.Count == 0)
            return;
        if (module.DeclarationsRunning)
            throw new VBCompileErrorException("Circular dependencies between modules");
        module.DeclarationsRunning = true;
        var wasRunning = RunningDeclarations;
        RunningDeclarations = true;
        try
        {
            var executor = new StatementExecutor(this, module.ModuleEnv, module);
            foreach (var item in module.PrePass.DeclarationItems)
            {
                if (item is VB6Parser.BlockContext block)
                {
                    foreach (var statement in block.blockStmt())
                        if (statement.constStmt() is { } constant)
                            await executor.VisitConstStmt(constant);
                }
                else if (item is VB6Parser.EnumerationStmtContext enumeration)
                {
                    await executor.ResolveEnumValues(enumeration);
                    if (module.PrePass.DeferredEnums.Count == 0)
                        break;
                }
            }
        }
        finally
        {
            module.DeclarationsRunning = false;
            RunningDeclarations = wasRunning;
        }
    }

    /// <summary>
    /// True while module-level declarations run (#1010 review). The debugger's gate is skipped then; procedure
    /// declaration stops are handled separately (#4449). A breakpoint can't be hit on a field declaration. A class's field initialisers, run at New, still pass the gate (D13).
    /// </summary>
    internal bool RunningDeclarations { get; private set; }

    /// <summary>
    /// Make the running instance of a form module (#822): its own env, cloned from the module's template env as a
    /// class's is at New, and the program-wide name the form is reached by, so <c>Form1.Caption</c> works from any
    /// module (measured). The program holds the instance through that name, so it is not terminated by the Me holds its
    /// own events take. Its declarations run separately (<see cref="RunFormDeclarations"/>), because the window's controls
    /// go into the instance env first.
    /// </summary>
    /// <remarks>
    /// In VB6 a form's name is a predeclared variable that creates its instance on first use, and a new one after
    /// <c>Set Form1 = Nothing</c> (measured, #822). Here the name is bound to the one instance the run starts with; that
    /// rule belongs to the slices that add Load, Show and a second form.
    /// </remarks>
    /// <summary>The run's forms, which make default instances and load them (#822). Null in a run with none.</summary>
    public IFormProgram? Forms { get; set; }

    /// <summary>
    /// Give every form module's name its program-wide slot, holding Nothing until its first read makes the form's default
    /// instance (#822). The program calls this once its forms can be made.
    /// </summary>
    public void SeedFormNames()
    {
        foreach (var form in Modules.All)
            if (form.Kind == InterpreterModuleKind.Form)
            {
                if (!rootEnv.TryGetVariableLocation(form.Name, out _))
                    SeedProgramGlobal(form.Name, () => Vb6Value.Nothing, form.Name);
                if (primaryModule.ModuleEnv.TryGetVariableLocation(form.Name, out var slot)
                    || form.ModuleEnv.TryGetVariableLocation(form.Name, out slot))
                    ExecutionContext.State.MarkDefaultForm(slot, form);
            }
    }

    /// <summary>
    /// A variable read, the walk's hottest path, with a form's requests answered (#822): a form's name that holds no
    /// instance makes one, and a control of a form that isn't loaded loads it, then the read is made again.
    /// </summary>
    internal ValueTask<(bool Found, Vb6Value Value)> ReadVariable(ExecutionEnvironment env, string name) =>
        TryReadNow(env, name, out var found, out var value, out var need)
            ? new ValueTask<(bool, Vb6Value)>((found, value))
            : LoadingSlowly((Context: ExecutionContext, Env: env, Name: name),
                static s => (s.Context.TryGetVariable(s.Env, s.Name, out var v), v), need!);

    /// <summary>
    /// The variable read without awaiting anything: true with the read's answer, or false with the form request that
    /// <see cref="ReadVariable"/> must answer first (#822). The walk's hottest sites call this, and await
    /// <see cref="ReadVariable"/> only when it returns false, so an ordinary read costs what it did before forms could
    /// be made on use.
    /// </summary>
    internal bool TryReadNow(ExecutionEnvironment env, string name, out bool found, out Vb6Value value, out Exception? need, bool trackMemberAccess = true)
    {
        try
        {
            if (SuppressImplicitDeclaration && env.TryGetVariableLocation(name, out var location)
                && !ExecutionContext.State.TryRead(location, out _))
                throw new Debugging.ImmediateEvalException($"Execution slot {location} is out of scope.");
            found = ExecutionContext.TryGetVariable(env, name, out value, trackMemberAccess);
            need = null;
            return true;
        }
        catch (Exception request) when (IsReadRequest(request))
        {
            found = false;
            value = default;
            need = request;
            return false;
        }
    }

    /// <summary>The rest of a read <see cref="TryReadNow"/> could not finish: the form made or loaded, then read again.</summary>
    internal ValueTask<(bool Found, Vb6Value Value)> ReadVariableAfter(ExecutionEnvironment env, string name, Exception need) =>
        LoadingSlowly((Context: ExecutionContext, Env: env, Name: name),
            static s => (s.Context.TryGetVariable(s.Env, s.Name, out var v), v), need);

    /// <summary>
    /// A read that may meet a form not yet made or not loaded (#822): <paramref name="read"/> of
    /// <paramref name="state"/>, and when it asks for a form's default instance or its load, that is done and the read
    /// made again. A read has no side effect before the point it asks, so making it again is the same read. With no forms
    /// to reach, the request stays the refusal it is.
    /// </summary>
    /// <remarks>
    /// Synchronous until a form is asked for: the read is tried in place and its value returned as a completed
    /// <see cref="ValueTask{T}"/>, so an ordinary read costs no allocation and no state machine. Only the catch goes
    /// async. Pass a static lambda with its inputs in <paramref name="state"/>, which keeps the closure off that path too.
    /// </remarks>
    internal ValueTask<T> Loading<TState, T>(TState state, Func<TState, T> read)
    {
        try
        {
            return new ValueTask<T>(read(state));
        }
        catch (Exception need) when (IsReadRequest(need))
        {
            return LoadingSlowly(state, read, need);
        }
    }

    /// <summary>
    /// Whether a read asked for something the walk makes and then reads again: the object of a variable declared As New
    /// (#435), or a form's default instance or its load (#822), which only a run with forms can answer.
    /// </summary>
    private bool IsReadRequest(Exception request) =>
        request is AutoInstanceNeeded || (Forms is not null && request is FormInstanceNeeded or FormLoadNeeded);

    /// <summary>
    /// Make the object a variable declared As New is read without, as <c>Set v = New X</c> would, and store it there
    /// (#435). An Initialize that raises leaves the variable Nothing, so the next use tries again, as VB6's does
    /// (measured: three uses, three Initializes, three errors).
    /// </summary>
    internal async Task MakeAutoInstance(AutoInstanceNeeded need)
    {
        void Store(Vb6Value value)
        {
            if (need.Element is { } element) element.Write(value);
            else if (need.Field is { } field) field.Write(value);
            else ExecutionContext.State[need.Location] = value;
        }

        if (ExpressionExecutor.IsCollectionType(need.AutoNew.ClassName))
        {
            var collection = new Vb6Value(NewCollection());
            AddRef(collection);
            Store(collection);
            return;
        }

        if (IsStandaloneFont(need.AutoNew.ClassName))
        {
            Store(new Vb6Value(ControlFont.CreateStandalone()));
            return;
        }

        // #4680: a standalone PropertyBag, unless the project declares a class of that name.
        if (need.AutoNew.ClassName.Equals("PropertyBag", StringComparison.OrdinalIgnoreCase) && !Modules.TryGet(need.AutoNew.ClassName, out _))
        {
            var bag = new Vb6Value(new VbPropertyBag());
            AddRef(bag);
            Store(bag);
            return;
        }

        var className = need.AutoNew.ClassName;
        if (!Modules.TryGet(className, out var module) || module.Kind is not (InterpreterModuleKind.Class or InterpreterModuleKind.Form))
        {
            if (LibraryClassFor(className) is { } cls)
            {
                var value = NewLibraryObject(cls);
                AddRef(value);
                Store(value);
                return;
            }

            var dot = className.IndexOf('.');
            if (dot >= 0 || ReferencesOtherLibraries)
                throw LibraryClassUnavailable(className, dot < 0 ? null : className[..dot]);
        }

        VbObject? published = null;
        try
        {
            await NewObject(className, instance =>
            {
                var value = Vb6Value.NewObject(instance);
                AddRef(value);
                Store(value); // #4605: Initialize must find this object in its own slot.
                published = instance;
            });
        }
        catch
        {
            if (published is not null)
            {
                var current = need.Element is { } element ? element.Read()
                    : need.Field is { } field ? (field.Bag.TryInspect(field.Name, out var value) ? value : Vb6Value.Nothing)
                    : ExecutionContext.State[need.Location];
                if (ReferenceEquals(current.Value, published))
                {
                    Store(Vb6Value.Nothing);
                    // A failed Initialize drops the slot's reference without Class_Terminate (#4605).
                    published.RefCount--;
                }
            }
            throw;
        }
    }

    private async ValueTask<T> LoadingSlowly<TState, T>(TState state, Func<TState, T> read, Exception need)
    {
        for (var attempt = 0; ; attempt++)
        {
            if (need is AutoInstanceNeeded autoInstance)
                await MakeAutoInstance(autoInstance);
            else if (need is FormInstanceNeeded instance)
                await Forms!.MakeDefaultInstance(instance.Form);
            else if (need is FormLoadNeeded load)
                await Forms!.Load(load.Form);
            try
            {
                return read(state);
            }
            catch (Exception again) when (attempt < 16 && IsReadRequest(again))
            {
                need = again;
            }
        }
    }

    /// <inheritdoc cref="Loading{TState, T}"/>
    internal ValueTask<bool> Loading<TState>(TState state, Action<TState> write) =>
        Loading((State: state, Write: write), static s =>
        {
            s.Write(s.State);
            return true;
        });

    /// <inheritdoc cref="Loading{TState, T}"/>
    internal ValueTask<T> Loading<T>(Func<T> read) => Loading(read, static r => r());

    /// <inheritdoc cref="Loading{TState, T}"/>
    internal ValueTask<bool> Loading(Action read) => Loading(read, static r =>
    {
        r();
        return true;
    });

    public VbObject NewFormInstance(ModuleInfo form)
    {
        if (form.Kind != InterpreterModuleKind.Form)
            throw new ArgumentException($"{form.Name} is not a form module", nameof(form));
        var instance = NewUnboundFormInstance(form);
        var reference = Vb6Value.NewObject(instance);
        SeedProgramGlobal(form.Name, () => reference, form.Name);
        if (form.ModuleEnv.TryGetVariableLocation(form.Name, out var slot))
            instance.InstanceEnv.DefineVariable(form.Name, slot);
        AddRef(reference);
        return instance;
    }

    internal VbObject NewUnboundFormInstance(ModuleInfo form) =>
        new(form, form.ModuleEnv.Clone()) { Interpreter = this };

    /// <summary>
    /// Run a form instance's module-level declarations into its own env, as <see cref="NewObject"/> does for a class.
    /// VB6 has them in place, sized and zeroed, before <c>Form_Initialize</c> (measured, #822: an array bounded by the
    /// form's own Const is <c>1 To 5</c> there).
    /// </summary>
    public async Task RunFormDeclarations(VbObject instance)
    {
        RunningDeclarations = true;
        try
        {
            await ResolveObjectModuleEnums(instance.ClassDef);
            await RunDeclarationItems(instance.ClassDef, instance.InstanceEnv);
            instance.ClassDef.DeclarationsRun = true;
        }
        finally
        {
            RunningDeclarations = false;
        }
    }

    /// <summary>
    /// Raise one of a form's events on its instance: run the form module's own procedure of that name with <c>Me</c>
    /// bound to the instance, as a class's method runs (#822). A form with no handler for the event does nothing. Only
    /// the form's own procedures are looked at: an event is the form's, never another module's Sub of the same name.
    /// The form's own events then go to whatever listens to it through <c>WithEvents</c> (#8368).
    /// </summary>
    public async Task RaiseFormEvent(VbObject instance, string name, IReadOnlyList<Vb6Value>? args = null)
    {
        var callArgs = new List<CallArg>();
        if (args != null)
            foreach (var value in args)
                callArgs.Add(new CallArg(value, null));
        await RaiseFormEvent(instance, name, callArgs);
    }

    /// <summary>
    /// Raise a form's event with arguments that may be passed by reference, as QueryUnload's and Unload's Cancel are: an
    /// argument with a location is that slot, so what the handler stores there is read back (#973).
    /// </summary>
    public async Task RaiseFormEvent(VbObject instance, string name, IReadOnlyList<CallArg> callArgs)
    {
        var own = instance.FindEventHandler(name);
        // Listed before the form's own handler runs, so one that starts listening inside it hears the next event (measured, #8368).
        var listeners = instance.FormListeners(name);
        try
        {
            if (own is not null)
                await RunProcedure(instance.ClassDef, own, callArgs, instance.InstanceEnv, Vb6Value.NewObject(instance), isEntry: true);
            if (listeners is not null)
                await RaiseToFormListeners(instance, listeners, callArgs);
        }
        catch (Debugging.StopExecutionSignal)
        {
            // A debugger reset (Stop) during this event handler — swallowed, as ExecuteSub does.
        }
    }

    private async Task RaiseToFormListeners(VbObject form, List<(EventSink Sink, ProcedureInfo Handler)> listeners, IReadOnlyList<CallArg> callArgs)
    {
        // The event stays the form's while a listener handles it, as an object's does in RaiseEvent.
        var walk = Events?.Current;
        var previous = walk?.EventInstance;
        if (walk is not null)
            walk.EventInstance ??= form;
        try
        {
            foreach (var (sink, handler) in listeners)
                // One that has let go by its turn hears nothing, even if it has started listening again (measured).
                if (form.IsAttached(sink) && sink.Listener.Value is VbObject { CanHear: true } listener)
                    await RunProcedure(listener.ClassDef, handler, callArgs, listener.InstanceEnv, sink.Listener, isEntry: true);
        }
        finally
        {
            if (walk is not null)
                walk.EventInstance = previous;
        }
    }

    /// <summary>VB6's compile error for a project with no startup form and no usable <c>Sub Main</c>.</summary>
    public const string NoStartupObject = "Must have startup form or Sub Main()";

    /// <summary>
    /// The project's <c>Sub Main</c>, or the compile error VB6 gives for its absence: "Ambiguous name detected:
    /// Main" for two, and "Must have startup form or Sub Main()" for none or for one that is not a parameterless
    /// Sub. Read from the tables the pre-pass already collected, so it can be asked before the run begins.
    /// </summary>
    public (ModuleInfo Module, ProcedureInfo Proc) FindStartupSubMain()
    {
        var declared = new List<(ModuleInfo Module, ProcedureInfo Proc)>();
        foreach (var m in Modules.All)
        {
            if (m.Kind != InterpreterModuleKind.Standard) continue;
            if (m.PrePass.Procedures.TryGetValue("Main", out var proc))
                declared.Add((m, proc));
        }

        // Ambiguity is checked before suitability: VB6 reports two Mains as ambiguous rather than looking
        // past an unsuitable one to find a usable partner.
        if (declared.Count > 1)
            throw new VBCompileErrorException("Ambiguous name detected: Main");

        var startup = declared.Count == 1 && !declared[0].Proc.IsFunction
                      && declared[0].Proc.Parameters.Count == 0
            ? declared[0]
            : default;

        if (startup.Proc is null)
            throw new VBCompileErrorException(NoStartupObject);
        return startup;
    }

    /// <summary>True if this project has a usable <c>Sub Main</c> startup object — the same rules as
    /// <see cref="RunStartupSubMain"/>, without running or throwing. For the IDE, which must offer
    /// <c>Sub Main</c> in the Startup Object list only when one is actually available.</summary>
    public bool HasStartupSubMain()
    {
        ProcedureInfo? only = null;
        foreach (var m in Modules.All)
        {
            if (m.Kind != InterpreterModuleKind.Standard) continue;
            if (!m.PrePass.Procedures.TryGetValue("Main", out var proc)) continue;
            if (only is not null) return false;   // ambiguous is not usable
            only = proc;
        }
        return only is { IsFunction: false } && only.Parameters.Count == 0;
    }

    // Preserved entry point for event handlers / VBTimer / VBWindowContext (they pass positional by-value
    // args or none). Enters at the primary (form) module's scope. Delegates to CallProcedure; return discarded.
    public async Task ExecuteSub(string name, List<Vb6Value>? args = null, bool ignoreMissing = false)
    {
        var callArgs = new List<CallArg>();
        if (args != null)
            foreach (var value in args)
                callArgs.Add(new CallArg(value, null));
        try
        {
            // Entered without Execute, as a test's event does, the modules' declarations have not run yet (#256).
            await RunModuleDeclarations();
            await CallProcedure(name, callArgs, primaryModule, ignoreMissing);
        }
        catch (Debugging.StopExecutionSignal)
        {
            // A debugger reset (Stop) during this event handler / Sub — swallow the unwind signal (see Execute).
        }
    }

    /// <summary>
    /// Invoke a user Sub/Function by name from <paramref name="currentModule"/> (or fall through to a builtin).
    /// Resolution: the current module's own procedures, then other standard modules' Public procedures (ambiguous
    /// if 2+), then builtins. Returns the Function's value (null for a Sub, or when the name is not found and
    /// <paramref name="ignoreMissing"/> is set).
    /// </summary>
    public async Task<Vb6Value?> CallProcedure(string name, IReadOnlyList<CallArg> args, ModuleInfo currentModule, bool ignoreMissing = false,
        ExecutionEnvironment? callerEnv = null, Stack<List<Vb6Value>>? callerFrames = null)
    {
        if (TryResolveProcedure(name, currentModule, out var owner, out var proc))
            return await RunNamed(owner, proc, args, callerEnv, callerFrames);

        if (GlobalMember(name) is { } global)
        {
            var values = new List<Vb6Value>();
            foreach (var arg in args) values.Add(arg.Value);
            return await CallLibraryMember(global, name, values);
        }
        if (name.Equals("CallByName", StringComparison.OrdinalIgnoreCase))
            return await CallByName(args, callerFrames);

        var flat = await VB6BuiltIns.ArrangeIntrinsicArguments(name, args);
        if (await CallBuiltIn(name, flat, currentModule.PrePass.OptionCompareText) is { } result)
            return result.Value is LibraryObject && callerFrames is not null ? AdoptNewTemp(result, callerFrames) : result;
        if (!ignoreMissing)
            throw UnqualifiedProcedureNotFound(name);
        return null;
    }

    internal Exception UnqualifiedProcedureNotFound(string name) =>
        ReferencesOtherLibraries && !VbIntrinsicNames.IsIntrinsic(name)
            ? new NotImplementedException($"{name} isn't defined in the project; it may come from a referenced library HexIDE can't read (#7120)")
            : new VBSubOrFunctionNotDefinedException(name);

    /// <summary>Run a procedure a bare name resolved to. One that a class or form owns, a sibling named from inside it, is
    /// implicit Me, so it runs on the CURRENT instance, the caller's <c>Me</c>, not on a clone of the class template.</summary>
    internal async Task<Vb6Value?> RunNamed(ModuleInfo owner, ProcedureInfo proc, IReadOnlyList<CallArg> args,
        ExecutionEnvironment? callerEnv, Stack<List<Vb6Value>>? callerFrames)
    {
        if (owner.Kind is InterpreterModuleKind.Class or InterpreterModuleKind.Form)
        {
            if (callerEnv != null && ExecutionContext.TryGetVariable(callerEnv, "Me", out var me) && me.Value is VbObject self)
                return await RunProcedure(owner, proc, args, self.InstanceEnv, me, callerFrames);
            throw new VBRunTimeException((Antlr4.Runtime.ParserRuleContext?)null, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        }
        return await RunProcedure(owner, proc, args, callerFrames: callerFrames);
    }

    /// <summary>Run an already-resolved procedure in its owning module. Clones a base scope at call time
    /// (recursion-safe), binds parameters (ByRef aliases the caller slot across the shared ExecutionState;
    /// ByVal/rvalue copies), and executes the body with CurrentModule = owner. Shared by name-resolved calls,
    /// qualified <c>Module.Foo</c> calls, and instance methods.
    ///
    /// For an INSTANCE METHOD, pass <paramref name="baseEnv"/> = the object's field env and <paramref name="me"/>
    /// = the object value: the callee then clones the instance env (so field writes persist through the shared
    /// slots while params/locals stay per-call) with <c>Me</c> bound. Defaults reproduce the module-procedure
    /// behaviour exactly (base = owner's ModuleEnv, no Me).</summary>
    /// <param name="isEntry">Whether the program is entered here: an event's procedure, a <c>RaiseEvent</c> sink or
    /// <c>Sub Main</c>. A handler below an entry never sees an error raised above it (#1011).</param>
    public async Task<Vb6Value?> RunProcedure(ModuleInfo owner, ProcedureInfo proc, IReadOnlyList<CallArg> args,
        ExecutionEnvironment? baseEnv = null, Vb6Value? me = null, Stack<List<Vb6Value>>? callerFrames = null,
        bool isEntry = false)
    {
        if (proc.DeclareLibrary is { } library)
        {
            // An Alias names the entry point, which a missing library never reaches: vb6.exe raises the same 53 with one
            // (measured, native and p-code, #4820). Named arguments are placed and evaluated before error 53 (#4869).
            if (NamedArguments.Any(args))
                await ArrangeProcedureArguments(proc, args);
            // ResolveCallArgs has already evaluated positional arguments, retaining their ByRef targets (#4820).
            // Off Windows it's error 53, for the program to handle. In a control's own Paint one that nothing handles is the same as on
            // Windows: said here, before the debugger halts at it, it leaves the control unpainted and the program running (#9245).
            if (!proc.HasMissingDeclareLibrary || painting && !StatementExecutor.AnyTraps(activationStack))
            {
                var name = proc.DeclareAlias is { } alias ? $"{proc.Name} (Alias {alias})" : proc.Name;
                throw new NotImplementedException($"Calling {name} in {library} isn't implemented yet: HexIDE doesn't call native code (#6383)");
            }
            throw new VBRunTimeException(new VBStandardError(VBStandardError.FileNotFound.ErrNo,
                "File not found: " + library));
        }

        if (me?.Value is VbObject accessedInstance)
            NoteMemberAccess(accessedInstance, proc.Name);
        // Immediate-window evaluation forbids running USER code — its statements would hit the paused pause-gate on
        // this (UI) thread and deadlock, and mutate program state. RunProcedure is the single sink every user
        // proc/method/Property-Get body flows through, so guarding here covers bare calls, instance methods,
        // Property Get, and Module-qualified calls (intrinsics never reach here). Scoped to State==Paused so the
        // flag can never affect the RESUMED program walk if it leaks across an async intrinsic's UI-thread yield.
        if (SuppressUserProcedureCalls && DebugController?.State == Debugging.DebugState.Paused)
            throw new Debugging.ImmediateEvalException("Sub or Function calls are not available in the Immediate window.");

        // VB6's Error 28, raised while there is still stack left to raise it with.
        //
        // A StackOverflowException on .NET cannot be caught — the runtime tears the process down where it
        // stands — so `Sub A(): Call A(): End Sub` used to take the whole IDE with it, and every unsaved form
        // in it, for a mistake a beginner makes in their first hour (#80).
        //
        // This is a REAL stack probe, deliberately, not a depth counter. VB6's stack limit is a physically
        // real constraint and reproducing the error is fidelity, where a fixed recursion ceiling would be
        // reintroducing an artificial limit this project does not impose. The measurement settles it more
        // firmly than the principle does: real vb6.exe reaches 258,825 frames before raising 28, so any
        // number a person would have picked is two orders of magnitude low — and low in the direction that
        // breaks working programs rather than the one that catches broken ones.
        //
        // TryEnsureSufficientExecutionStack reserves enough headroom for the unwind that follows, which is
        // what makes the error trappable and the program survivable afterwards, exactly as VB6 leaves it.
        //
        // RunProcedure is the single sink every user proc, instance method, Property accessor and lifecycle
        // hook flows through, so one guard here covers call depth from all of them. It is NOT the guard for
        // pathological NESTING — that is ParseDepthGuard, at parse time, on a different axis.
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new VBRunTimeException(VBStandardError.OutOfStackSpace);
        // The same error by count, for the depth the probe cannot see: see MaxCallDepth (#3250).
        if (activationStack.Count >= MaxCallDepth)
            throw new VBRunTimeException(VBStandardError.OutOfStackSpace);

        // Named arguments go to their parameters, and are evaluated in parameter order (#1465), before anything of the call is
        // set up, so one that raises leaves nothing to undo.
        var lateBound = me is { } receiver && CallsLateBound(receiver);
        if (NamedArguments.Any(args))
            args = await ArrangeProcedureArguments(proc, args, lateBound);

        var justFixed = false;
        if (proc.DeferredCompile is { } deferred)
        {
            if (deferred.Fixed is { } fixedProcedure)
                proc = fixedProcedure;
            else
            {
                proc = await HaltInDeferredProcedure(owner, proc, baseEnv ?? owner.ModuleEnv, isEntry, deferred);
                justFixed = true;
            }
        }

        // Surplus arguments are VB6's compile error, raised at execution here (#741). Optional slots count;
        // ParamArray has no maximum. #1476 callers already index parameterless Variant/object results. Late-bound it's 450.
        if (proc.Parameters.Count > 0 && args.Count > proc.Parameters.Count && !proc.Parameters.Any(p => p.ParamArray)
            || proc.Parameters.Count == 0 && args.Count > 0 && !proc.ReturnsVariant && !proc.ReturnsObject)
            throw lateBound ? new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment)
                : new VBCompileErrorException("Wrong number of arguments or invalid property assignment");

        var callee = (baseEnv ?? owner.ModuleEnv).CreateProcedureScope();
        callee.AllocatedSlots = new List<int>();
        // Object-holding slots this activation OWNS and must Release at scope-exit: ByVal object params (added by
        // BindParameters) then the body's own Dim locals (appended by the StatementExecutor in declaration order).
        // NOT the return-name (its hold transfers to the caller) and NOT ByRef params (they alias the caller slot).
        var ownedSlots = new List<int>();
        callee.OwnedSlots = ownedSlots;
        callee.ReturnName = proc.IsFunction ? proc.Name : null;
        callee.ReturnsVariant = proc.ReturnsVariant;
        callee.Runs(this, proc, owner);
        bool countMe = me is not null && !IsLifecycleHook(proc.Name);
        var refSlots = new List<int>();
        var fixedStringCopies = new List<(int Slot, IByRefTarget Target)>();
        List<ConvertedCopy>? objectCopies = null;
        List<(Vb6Value Value, ConvertedCopy Copy)>? givenBack = null;
        Vb6Value? ret = null;
        bool completed = false;
        var suspensionsAtEntry = walkSuspensions;
        bool holdsMe = false;
        bool hasReturnSlot = false;
        var walk = Events?.Current;
        var previousEventInstance = walk?.EventInstance;
        if (walk is not null && previousEventInstance is null && isEntry && me?.Value is VbObject eventInstance)
            walk.EventInstance = eventInstance;
        try
        {
            if (me is { } m)
            {
                ExecutionContext.AllocVariable(callee, "Me", m, declaredClass: owner.Name);
                if (callee.TryGetOwnVariableLocation("Me", out var meSlot))
                    ExecutionContext.State.MarkValue(meSlot);
                if (countMe)
                {
                    AddRef(m);
                    holdsMe = true;
                }
            }
            objectCopies = await BindParameters(proc, args, callee, owner, ownedSlots, refSlots, fixedStringCopies, isEntry, lateBound,
                throughObject: me is { } through && IsLateBound(through));
            // The return slot is typed as the declaration says, so a failed store is raised inside the Function,
            // where its own handler traps it (measured, #1444).
            var checkedArrayReturn = proc.CheckedArrayReturn;
            UdtTypeDef? returnedDef = null;
            var returnsEnum = false;
            // The scalar a library's name for one stands for: a stdole alias, such as OLE_COLOR (#7994).
            Vb6Value.ValueType? aliasReturn = null;
            if (proc.IsFunction && proc.ReturnUdtTypeName is { } returnedType)
            {
                if (TryResolveNamedUdt(returnedType, owner, out returnedDef))
                    await EnsureTypeBounds(returnedDef);
                else if (!(returnsEnum = IsEnumType(returnedType, owner)) && !proc.ReturnType.IsArray)
                    aliasReturn = ResolveProcedureLibraryScalar(returnedType, owner);
            }
            var scalarReturn = proc.ReturnType.IsArray ? null
                : returnsEnum ? Vb6Value.ValueType.Long
                : aliasReturn ?? (proc.ReturnUdtTypeName is null && VbNumeric.IsDeclarableScalar(proc.ReturnType) ? proc.ReturnType : null);
            if (proc.IsFunction)
            {
                // An array of an Enum is a Long(), checked as one is (measured, #8021).
                if (returnsEnum && proc.ReturnType.IsArray)
                    checkedArrayReturn = LongArray;
                var seed = SeedDeclaredReturnValue(proc, returnedDef, returnsEnum, aliasReturn);
                if (proc.ReturnType.IsArray && seed.Value is VBArray { ElementType: var element } && element == Vb6Value.ValueType.Object)
                    checkedArrayReturn = seed.Type;
                ExecutionContext.AllocVariable(callee, proc.Name, seed, scalarReturn);
                // A Variant's own name is one to whatever it's handed on to, as a local declared As Variant is (measured, #9006).
                if (proc is { ReturnsVariant: true, ReturnsObject: false, ReturnType.IsArray: false } && callee.TryGetVariableLocation(proc.Name, out var own))
                    ExecutionContext.State.MarkVariant(own);
                if (proc.ReturnsObject && callee.TryGetOwnVariableLocation(proc.Name, out var result))
                    ExecutionContext.State.MarkObject(result, proc.ReturnsVariant ? "Object" : "Collection");
                if (!proc.ReturnType.IsArray && returnedDef is null)
                    ExecutionContext.SetReceiverReadView(callee, proc.Name, DeclaredReceiverView(proc.ReturnUdtTypeName));
                hasReturnSlot = true;
            }
            if (proc.Body != null || proc.Declaration != null)
            {
                // The callee runs with its OWN per-activation statement-frame stack (re-entrancy isolation).
                // A class's or a form's Statics are its instance's, and a standard module's are the run's (#1491).
                var executor = new StatementExecutor(this, callee, owner, ownedSlots, new Stack<List<Vb6Value>>(), proc.Name,
                    checkedArrayReturn)
                {
                    IsEntry = isEntry,
                    Accessor = proc.Accessor,
                    VariantReturn = proc.IsFunction && proc.ReturnsVariant && !proc.ReturnsObject,
                    ArrayReturn = proc.IsFunction && proc.ReturnType.IsArray,
                    Statics = me?.Value is VbObject instance ? instance.Statics ??= new StaticLocals() : ExecutionContext.State.ModuleStatics,
                };
                // Debugger call stack + depth: push before running, remove THIS executor after (by identity, not
                // RemoveAt(Count-1), so overlapping async re-entrancy pops the right frame). Reflects the physical
                // call stack — matching VB6's Call Stack, which shows a re-entrant handler's frames above the
                // suspended chain.
                activationStack.Add(executor);
                executor.SetFrameDepth(activationStack.Count);   // captured per-frame depth (1 = outermost proc)
                if (executor.Statics is { } kept && proc.Declaration is { } procedure && StaticLocals.IsStaticProcedure(procedure) == true)
                {
                    callee.KeptBy = (kept, procedure);
                    kept.BindUndeclared(procedure, callee);
                }
                // Every Dim in the body, allocated BEFORE the body runs: in VB6 a Dim is a declaration, not
                // an executable statement, so the local exists for the whole invocation. Reading one before
                // its Dim line is legal and yields the declared type's zero — where previously the name
                // resolved to a module-level procedure of the same name, and a watch on it saw a change the
                // program never made. Inside the try, so a fault while allocating still unwinds normally.
                try
                {
                    await executor.HoistDeclaredLocals(proc);
                    // Step Into stops at the declaration of whatever a statement calls: a Sub, a Function or a Property, in a
                    // module or a class, Class_Initialize and Class_Terminate included. So does a breakpoint there (measured,
                    // #5295 and #8254). An event handler's entry has #4449's rule.
                    if (!justFixed && proc.Declaration is { } declaration)
                        await executor.ProcedureBoundary(declaration.Start.Line, breakpointOnly: true, entry: true,
                            stepEntry: !isEntry || me is null ||
                                !(InStartupDispatch && owner.Kind != InterpreterModuleKind.Form) &&
                                (proc.Name.Equals(owner.FormEventName("Load"), StringComparison.OrdinalIgnoreCase) ||
                                 proc.Name.Equals(owner.FormEventName("Initialize"), StringComparison.OrdinalIgnoreCase)));
                    if (proc.Body is { } procedureBody)
                        await executor.Execute(procedureBody);
                    // A handler the last statement raised finishes inside the call, as it does in VB6, before the caller
                    // goes on with what the call returned (#766).
                    if (Events is { } events)
                        await events.WaitForRaised();
                    // Startup procedures stop on End as event handlers do (#4449, #4619).
                    if ((proc.Body == null || executor.ReachedProcedureEnd) && proc.Declaration is { } ending)
                        await executor.ProcedureBoundary(ending.Stop.Line);
                }
                // Searched from the top, where the frame almost always is: Remove searched from the bottom, which made a
                // return N calls deep cost N (#3250).
                finally
                {
                    executor.LetGoOfWiths();
                    var at = activationStack.LastIndexOf(executor);
                    if (at >= 0)
                        activationStack.RemoveAt(at);
                }
            }
            if (proc.IsFunction)
                ret = ExecutionContext.TryGetVariable(callee, proc.Name, out var rv)
                    // Coerce the function's value to its declared return type (banker's round + range-check).
                    ? (proc.Body is { } body && VbNumeric.IsCoreNumeric(proc.ReturnType) ? VbNumeric.Narrow(rv, proc.ReturnType, body) : rv)
                    : SeedDeclaredReturnValue(proc, returnedDef, returnsEnum, aliasReturn);
            // A Function or Property Get declared as a scalar or an Enum returns a typed value, an untyped or Variant one a Variant's, and
            // an Object one is late-bound (measured: #987, `F() * 7000` with `F` As Integer returning 5 is 6, and `FV() * 7000`
            // is 35000; #1005, `GetColor()` As an Enum is a typed Long, and `GetObj().P` As Object is late-bound). A class,
            // UDT, array or Collection return keeps its value; a project class return reads through its declared view (#4601).
            if (ret is { } returned)
                ret = returnedDef is not null ? returned
                    : scalarReturn is not null
                    ? returned.AsFixedType()
                    : proc.ReturnUdtTypeName is { } className && ProjectClassFor(className) is { } declaredClass
                        ? returned.ViewedAs(declaredClass.Name)
                    // Object is told from a Variant, by parentheses (measured, #8155) and by an operator, where its Nothing is 91 and a
                    // Variant's 13 (measured, #8795).
                    : proc.ReturnsVariant ? proc.ReturnsObject && returned.IsObject ? returned.AsVariant().ViewedAs("Object") : returned.AsVariant()
                    // The generic Control return view binds list members late, as an Object result does (#5135).
                    : returned.Type == Vb6Value.ValueType.Control && GenericReceiverView(proc.ReturnUdtTypeName) == "Control"
                        ? returned.ViewedFromSlot("Control")
                    : returned.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form }
                      && GenericReceiverView(proc.ReturnUdtTypeName) == "Form" ? returned.ViewedAs("Form")
                    : proc.ReturnUdtTypeName is { } returnClass && DeclaredReceiverView(returnClass) is { } returnView
                        ? returned.AsVariantSubtype().ViewedAs(returnView)
                    : returned.ReadFromControlSlot ? returned.ViewedAs(null)
                    : returned;
            foreach (var (slot, target) in fixedStringCopies)
                target.Write(ExecutionContext.State[slot]);
            // Each copy's hold on its object goes over to the caller's variable, once the procedure's own variables have let go of theirs (measured, #7865).
            if (objectCopies is not null)
            {
                givenBack = [.. objectCopies.Select(copy => (ExecutionContext.State[copy.Slot], copy))];
                ownedSlots.RemoveAll(slot => objectCopies.Exists(copy => copy.Slot == slot));
            }
            completed = true;
            // A suspended walk's waiting callers otherwise resume inline inside one another on normal return (#5152).
            // A synchronous call must not pay a dispatcher round trip merely because it sits at this depth.
            if (walkSuspensions != suspensionsAtEntry && DebugController is not null
                && SynchronizationContext.Current is not null
                && activationStack.Count is > 0 and var below && below % UnwindYieldEvery == 0)
                await Task.Yield();
        }
        catch (Exception signal) when (signal is VBRunTimeException or VBCompileErrorException or Debugging.StopExecutionSignal)
        {
            // A late-bound call gives an Object back what the procedure set after an error too (measured, #7865).
            if (lateBound && signal is VBRunTimeException)
                foreach (var copy in objectCopies ?? [])
                    if (copy.Declared == "Object")
                    {
                        AddRef(ExecutionContext.State[copy.Slot]);
                        await GiveBack(ExecutionContext.State[copy.Slot], copy);
                    }
            // Every UnwindYieldEvery procedures, give the thread back once on the way down (#3250). A debugger's time
            // slice leaves the frames it yielded across waiting on their callees, so each one's continuation runs inline
            // inside the catch below it as the signal unwinds. Each throw then costs more the deeper that nesting goes,
            // and a 64 MiB stack lets it go thousands deep: on it, Error 28 at 5,000 calls took 138 s to reach a
            // handler, against 0.8 s on a 1.5 MiB thread, where .NET stops inlining early. A yield starts the nesting
            // again from the dispatcher. It's the same yield the time slice makes, so it can only come where one could.
            if (DebugController is not null && SynchronizationContext.Current is not null
                && activationStack.Count is > 0 and var below && below % UnwindYieldEvery == 0)
                await Task.Yield();
            // A fresh throw, not a rethrow, so what the program's walk throws through its frames leaves each procedure
            // carrying only this procedure's .NET stack trace: a run-time error (#3247), a compile error found as it
            // runs, and the signal that Stop and End unwind with (#3250). Every await between here and whoever catches
            // it rethrows it, and a rethrow appends to the trace it carries, so with the whole trace kept, one thrown
            // N calls deep cost N² to surface: minutes on #3228's 64 MiB stack, and a Stop 113,000 calls deep grew
            // memory by 5 GB in 29 seconds. The object is the same, so Err and Erl are untouched. Anything else is a fault in HexIDE, and
            // keeps its whole trace for diagnosis.
#pragma warning disable CA2200 // Rethrow to preserve stack details: resetting it is the point.
            throw signal;
#pragma warning restore CA2200
        }
        catch (Exception ex) when (MarkUnimplementedFault(ex)) { throw; }
        finally
        {
            try
            {
                foreach (var slot in refSlots)
                    ExecutionContext.State.ReleaseRef(slot);
                // Scope-exit release: this activation's owned holds (ByVal params, Dim locals and undeclared ones), then
                // Me. In a `finally` so an unhandled-error unwind still
                // terminates locals (faithful stack teardown). The return object is deliberately NOT released here on
                // the NORMAL path — its hold transfers to the caller. But on an ERROR exit (the body threw, so no
                // caller adopts it), release the return-name slot too, or a `Set F = New T` before a fault leaks.
                List<int>? holding = null;
                foreach (var slot in ownedSlots)
                    if (ExecutionContext.State[slot].Value is not (null or string or ValueType))
                        (holding ??= []).Add(slot);
                if (holding is { Count: > 1 })
                    holding = LocalReleaseOrder.Of(holding, callee.variableToLocation, proc.Declaration as Antlr4.Runtime.ParserRuleContext);
                foreach (var slot in holding ?? [])
                    await ReleaseRef(ExecutionContext.State[slot]);
                if (holdsMe && me is { } m2)
                    await ReleaseRef(m2);
                if (!completed && hasReturnSlot && ExecutionContext.TryGetVariable(callee, proc.Name, out var orphan))
                    await ReleaseRef(orphan);
            }
            finally
            {
                if (walk is not null)
                    walk.EventInstance = previousEventInstance;
                foreach (var slot in callee.AllocatedSlots)
                    ExecutionContext.State.Free(slot);
            }
        }
        // A procedure whose last statement raised an event that reached End, or faulted, has no statement left for
        // a gate to stop: the event's boundary took the unwind as a clean stop, so the statement simply returned.
        // Without this the caller went on with the result: `Debug.Print "got " & Fn()` printed after End (#775),
        // and after a fault that had ended the run (#762).
        if (Ending || DebugController?.IsAborting == true)
            throw new Debugging.StopExecutionSignal();
        if (givenBack is not null)
            await GiveBack(givenBack, ret);
        // Transfer the return object's hold to the CALLER's current statement frame (flushed at the caller's
        // statement end): a discarded result terminates then, an assigned one is out-lived by the store's AddRef.
        AdoptReturn(ret, callerFrames);
        return ret;
    }

    private static Task<IReadOnlyList<CallArg>> ArrangeProcedureArguments(ProcedureInfo proc, IReadOnlyList<CallArg> args, bool lateBound = false)
    {
        var names = new List<string>(proc.Parameters.Count);
        foreach (var parameter in proc.Parameters)
            names.Add(parameter.Name);
        return NamedArguments.Arrange(args, names, i => proc.Parameters[i] is { Optional: false, ParamArray: false },
            i => proc.Parameters[i].ParamArray, lateBound: lateBound);
    }

    /// <summary>The zero-value a Function's return slot starts at, honouring its declared return type. A
    /// UDT-returning Function needs a real zero-initialised instance so <c>F.Field = x</c> works inside the body;
    /// an Enum return is a Long (default 0); a <b>class</b>-typed return starts at <c>Nothing</c> — an
    /// object-returning Function that never <c>Set</c>s its name yields <c>Nothing</c> in VB6 (matching a
    /// <c>Dim … As Class</c>), not a UDT-typed null, so <c>Set x = obj.Fn()</c> assigns Nothing rather than
    /// raising 424. Other named objects and scalar aliases start as Dim does (#4622); everything else uses
    /// the primitive default.</summary>
    private Vb6Value SeedDeclaredReturnValue(ProcedureInfo proc, UdtTypeDef? returnedDef, bool returnsEnum, Vb6Value.ValueType? aliasReturn)
        // An array result starts with no elements, whatever it's of (measured, #8021).
        => returnedDef is not null
                ? proc.ReturnType.IsArray ? NewUdtArray(returnedDef, null) : Vb6Value.NewUdt(NewUdt(returnedDef, 0))
            : returnsEnum ? proc.ReturnType.IsArray ? new Vb6Value(LongArray) : new Vb6Value(0L)
            : aliasReturn is { } alias ? new Vb6Value(alias)
            : SeedReturnValue(proc);

    private static readonly Vb6Value.ValueType LongArray = new(Vb6Value.ValueType.Long, true);

    private Vb6Value SeedReturnValue(ProcedureInfo proc)
        => proc.ReturnUdtTypeName is { } rn
            ? (Modules.TryGet(rn, out var rc) && rc.Kind == InterpreterModuleKind.Class
                    ? proc.ReturnType.IsArray ? ObjectArrayReturn(rn) : Vb6Value.Nothing
                : NamedReturnDefault(rn, proc.ReturnType))
            // An `As Object` return, DefObj's included, and an `As Collection` one start at Nothing too, so a Let into the
            // first before a Set is 91 (measured, #169). They started Empty, which took the value.
            : proc.ReturnType.IsArray && proc.CheckedArrayReturn == new Vb6Value.ValueType(Vb6Value.ValueType.Object, true)
                ? ObjectArrayReturn(proc.Declaration switch
                {
                    VB6Parser.FunctionStmtContext f when f.asTypeClause()?.type()?.baseType()?.COLLECTION() != null => "Collection",
                    VB6Parser.PropertyGetStmtContext p when p.asTypeClause()?.type()?.baseType()?.COLLECTION() != null => "Collection",
                    _ => null,
                })
            : proc.ReturnsObject ? Vb6Value.Nothing
            : new Vb6Value(proc.ReturnType);

    private Vb6Value NamedReturnDefault(string name, Vb6Value.ValueType returnType)
    {
        // Match Dim for in-box objects, project forms and stdole scalar aliases (#4622). Array returns keep their path.
        if (!returnType.IsArray)
        {
            var dot = name.LastIndexOf('.');
            var qualifier = dot < 0 ? null : name[..dot];
            var typeName = dot < 0 ? name : name[(dot + 1)..];
            if (IsObjectTypeWithoutClass(qualifier, typeName, out var aliasScalar))
                return aliasScalar is { } scalar ? new Vb6Value(scalar) : Vb6Value.Nothing;
            if (qualifier is null && Modules.All.Any(m => m.PrePass.Types.ContainsKey(typeName)))
                throw new VBCompileErrorException("User-defined type not defined: " + typeName);
        }
        return new Vb6Value(returnType);
    }

    // A module's procedure by name, or the Get of its property. A module's own properties are its names whatever its kind,
    // so a class's or form's own wins over a standard module's Public one; another module's are reached only in a standard
    // module (measured, #977).
    internal static bool TryGetModuleProcedure(ModuleInfo module, string name, out ProcedureInfo procedure, bool own)
    {
        if (module.PrePass.Procedures.TryGetValue(name, out procedure!))
            return true;
        // A parameterless Declare Function claims its name in an expression, with or without () (#6601).
        // RunProcedure still decides whether the call can run.
        if (module.PrePass.Declares.TryGetValue(name, out procedure!))
            return true;
        if ((own || module.Kind == InterpreterModuleKind.Standard)
            && module.PrePass.Properties.TryGetValue(name, out var property) && property.Get is { } getter)
        {
            procedure = getter;
            return true;
        }
        procedure = null!;
        return false;
    }

    private static Vb6Value ObjectArrayReturn(string? declaredClass)
    {
        var value = new Vb6Value(new Vb6Value.ValueType(Vb6Value.ValueType.Object, true));
        ((VBArray)value.Value!).DeclaredClass = declaredClass;
        return value;
    }

    internal bool MayShadowLibraryConstant(string name, ModuleInfo currentModule) =>
        TryGetModuleProcedure(currentModule, name, out var own, own: true)
            ? own.CanShadowLibraryConstant
            : Modules.HasPublicBareFunction(name);

    /// <summary>Resolve a procedure name as seen from <paramref name="currentModule"/>: the current module's own
    /// procedures (any visibility) win first, then other standard modules' <c>Public</c> procedures — 2+ matches
    /// raise "Ambiguous name detected" (VB6 catches this at compile time; being CST-only we surface it at the
    /// call). Returns false when no user procedure matches, so the caller falls through to builtins.</summary>
    public bool TryResolveProcedure(string name, ModuleInfo currentModule, out ModuleInfo owner, out ProcedureInfo proc)
    {
        if (TryGetModuleProcedure(currentModule, name, out proc!, own: true))
        {
            owner = currentModule;
            return true;
        }

        owner = null!;
        proc = null!;
        ModuleInfo? found = null;
        ProcedureInfo? foundProc = null;
        foreach (var m in Modules.All)
        {
            if (ReferenceEquals(m, currentModule) || m.Kind != InterpreterModuleKind.Standard)
                continue;
            if (TryGetModuleProcedure(m, name, out var p, own: false) && !p.IsPrivate)
            {
                if (found != null)
                    throw new VBCompileErrorException("Ambiguous name detected: " + name);
                found = m;
                foundProc = p;
            }
        }
        if (found != null) { owner = found; proc = foundProc!; return true; }
        return false;
    }

    /// <summary>A property by name, as an assignment to it resolves it: the current module's own, whatever its kind, then
    /// another standard module's with an accessor that is not Private, two of them being "Ambiguous name detected", as
    /// <see cref="TryResolveProcedure"/> resolves a procedure. A property needs no Get: a Let alone is assigned to
    /// (measured, #977).</summary>
    internal bool TryResolveProperty(string name, ModuleInfo currentModule, out ModuleInfo owner, out PropertyInfo property)
    {
        owner = currentModule;
        if (currentModule.PrePass.Properties.TryGetValue(name, out property!))
            return true;
        ModuleInfo? found = null;
        PropertyInfo? foundProperty = null;
        if (!currentModule.PrePass.Procedures.ContainsKey(name))
        {
            foreach (var m in Modules.All)
            {
                if (ReferenceEquals(m, currentModule) || m.Kind != InterpreterModuleKind.Standard
                    || !m.PrePass.Properties.TryGetValue(name, out var p) || !IsVisibleOutside(p))
                    continue;
                if (found != null)
                    throw new VBCompileErrorException("Ambiguous name detected: " + name);
                found = m;
                foundProperty = p;
            }
        }
        if (found != null) { owner = found; property = foundProperty!; return true; }
        property = null!;
        return false;
    }

    // Whether another module can name the property: one of its accessors is not Private.
    internal static bool IsVisibleOutside(PropertyInfo property) =>
        property.Get is { IsPrivate: false } || property.Let is { IsPrivate: false } || property.Set is { IsPrivate: false };

    internal bool TryResolveNamedUdt(string name, ModuleInfo from, out UdtTypeDef def)
    {
        var dot = name.IndexOf('.');
        return dot < 0 ? TryResolveType(name, from, null, out def)
            : TryResolveType(name[(dot + 1)..], from, name[..dot], out def);
    }

    /// <summary>
    /// Resolve a UDT name as seen from <paramref name="from"/>, honouring module scope.
    ///
    /// <para>
    /// The rule is the one <see cref="TryResolveProcedure"/> already implements, and it is measured: the
    /// declaring module's own types win at any visibility, then other modules' Public ones, and two foreign
    /// Publics are "Ambiguous name detected". Two modules may each declare a Private Type of one name —
    /// they are unrelated, which is why a clash cannot be reported without reading visibility first.
    /// </para>
    ///
    /// <para><paramref name="qualifier"/> names a module explicitly (<c>Module2.Point</c>) and OVERRIDES the
    /// local declaration — measured — but never defeats Private.</para>
    /// </summary>
    public bool TryResolveType(string name, ModuleInfo from, string? qualifier, out UdtTypeDef def)
    {
        def = null!;
        if (qualifier is not null)
        {
            // Named its module. Private stays invisible unless that module IS the asking one.
            if (!Modules.TryGet(qualifier, out var owner) || !owner.PrePass.Types.TryGetValue(name, out var q))
                return false;
            if (q.IsPrivate && !ReferenceEquals(owner, from)) return false;
            def = q;
            return true;
        }

        if (from.PrePass.Types.TryGetValue(name, out var mine)) { def = mine; return true; }
        // The module's own Enum of the name hides another's Public Type (measured, #8021).
        if (from.PrePass.Enums.ContainsKey(name)) return false;

        UdtTypeDef? found = null;
        foreach (var m in Modules.All)
        {
            if (ReferenceEquals(m, from)) continue;
            if (m.PrePass.Types.TryGetValue(name, out var t) && !t.IsPrivate)
            {
                if (found != null) throw new VBCompileErrorException("Ambiguous name detected: " + name);
                found = t;
            }
        }
        if (found != null) { def = found; return true; }

        return false;
    }

    /// <summary>Resolve an Enum name as seen from <paramref name="from"/>. Same rule as
    /// <see cref="TryResolveType"/> minus the ambiguity arm — two modules cannot both export a Public Enum
    /// of one name, so that is refused at load and there is never a pair to choose between here.</summary>
    public bool TryResolveEnum(string name, ModuleInfo from, out Dictionary<string, long> members)
    {
        members = null!;
        if (from.PrePass.Enums.TryGetValue(name, out members!)) return true;
        foreach (var m in Modules.All)
        {
            if (ReferenceEquals(m, from)) continue;
            if (m.PrePass.Enums.TryGetValue(name, out members!) && !m.PrePass.PrivateEnums.Contains(name))
                return true;
        }
        return false;
    }

    /// <summary>Whether a declaration in <paramref name="from"/> <c>As</c> <paramref name="name"/> declares a Long, as an Enum's
    /// does: the project's Enums as that module sees them, then an in-box library's, which may be qualified (measured, #8021).
    /// Asked once the name is known to be no Type.</summary>
    private bool IsEnumType(string name, ModuleInfo from)
    {
        (var qualifier, name) = SplitTypeName(name);
        if (qualifier is not null)
            return VB6InBoxLibraries.TryEnumType(qualifier, name, out _);
        return TryResolveEnum(name, from, out _)
            || !Modules.TryGet(name, out _) && !IsProjectObjectType(name) && VB6InBoxLibraries.TryEnumType(name, out _);
    }

    /// <summary>Whether a declaration in <paramref name="from"/> <c>As</c> <paramref name="name"/> declares an object: a class, a form, a control or a
    /// library's object, and no Type, Enum or name for a number.</summary>
    internal bool IsObjectType(string name, ModuleInfo from) =>
        !TryResolveNamedUdt(name, from, out _) && !IsEnumType(name, from) && ResolveProcedureLibraryScalar(name, from) is null;

    // ---- namespace qualifiers: Module.Member, VBA.X, VBA.Math.X ----

    // #1637: an Enum wins over its hoisted member of the same name. A real variable
    // still shadows a qualifier. Ask the environment first so project ambiguity is raised
    // at the use, before selecting an Enum; no expression is bound ahead of execution.
    internal bool EnumIsQualifier(string name, ExecutionEnvironment env, ModuleInfo from)
    {
        var hasSlot = env.TryGetVariableLocation(name, out var slot);
        return (!hasSlot || ExecutionContext.State.IsReadOnly(slot))
            && TryResolveEnum(name, from, out _);
    }

    public enum QualifierKind { Module, Library, Enum, Project, InBoxContainer, RuntimeLibrary, ControlLibraryContainer }

    /// <param name="Name">For <see cref="QualifierKind.InBoxLibrary"/> and
    /// <see cref="QualifierKind.InBoxContainer"/>, the library or enum/module name as VB6 declares it —
    /// these levels SELECT rather than being stepped over, so the name has to survive classification.</param>
    /// <param name="RuntimeLibrary">For <see cref="QualifierKind.RuntimeLibrary"/> and
    /// <see cref="QualifierKind.ControlLibraryContainer"/>, the referenced control library (#1082).</param>
    public readonly record struct QualifierTarget(QualifierKind Kind, ModuleInfo? Module,
        Dictionary<string, long>? EnumMembers, string? Name = null, Components.InBox.RuntimeLibrary? RuntimeLibrary = null);

    /// <summary>
    /// The module whose name <c>Project1.G</c> is: one that every module can see, so neither a local of the caller's nor its module's own Private
    /// (measured, #9007). Null for a name that none exports, and two of them are ambiguous, the caller's own module's among them.
    /// </summary>
    internal ModuleInfo? ExporterOf(string name)
    {
        if (ProjectExports?.TryGetOwner(name, out var exporter) == true)
            return exporter;
        ModuleInfo? found = null;
        foreach (var module in Modules.All)
            if (module.Kind == InterpreterModuleKind.Standard
                && (TryGetModuleProcedure(module, name, out var procedure, own: false) && !procedure.IsPrivate
                    || module.PrePass.Properties.TryGetValue(name, out var property) && IsVisibleOutside(property)))
                found = found is null ? module : throw new VBCompileErrorException("Ambiguous name detected: " + name);
        return found;
    }

    /// <summary>Resolve a leading identifier as a namespace qualifier — a user module, an <c>Enum</c> type, or
    /// the <c>VBA</c>/<c>VB</c> libraries. The caller MUST check for a same-named variable first (it shadows the
    /// qualifier).</summary>
    public bool TryResolveQualifier(string name, ModuleInfo from, out QualifierTarget target)
    {
        // Only Standard modules are namespace qualifiers — a class name is not usable as a static call qualifier
        // (`ClassName.Method` needs an instance), so class modules are excluded here.
        if (Modules.TryGet(name, out var m) && m.Kind == InterpreterModuleKind.Standard) { target = new QualifierTarget(QualifierKind.Module, m, null); return true; }
        if (TryResolveEnum(name, from, out var members)) { target = new QualifierTarget(QualifierKind.Enum, null, members); return true; }
        // The project's own declarations are checked FIRST, above: measured, a user Enum or Const named
        // after an in-box one wins (a `Private Enum VbMsgBoxResult` with `vbCancel = 42` makes a bare
        // `vbCancel` answer 42). So the in-box levels come after the user's, never before.
        //
        // The library level now carries its NAME, because it selects: VBRUN.vbCancel is 0 and
        // VBA.vbCancel is 2. It used to be nameless, which is exactly why it could only be transparent.
        if (IsLibraryName(name)) { target = new QualifierTarget(QualifierKind.Library, null, null, name); return true; }
        // An in-box enum or constant module used as the leading qualifier: `DragConstants.vbCancel`.
        // Measured: the container selects on its own, and `DragConstants.vbYes` is refused.
        if (VB6InBoxLibraries.IsContainer(name) && !IsProgramsOwn(name, from))
        { target = new QualifierTarget(QualifierKind.InBoxContainer, null, null, name); return true; }
        // A control library the project references, and its enums (#1082): `MSComctlLib.ccOrientationVertical` and
        // `ScrollingConstants.ccScrollingStandard`, measured. After the four in-box libraries, as an Object= reference comes
        // after them in VB6's order, so an enum both declare, BorderStyleConstants among them, is the in-box library's.
        if (ControlLibraryQualifier(name) is { } controlLibrary) { target = controlLibrary; return true; }
        // The PROJECT name is an outermost qualifier level — `Project1.Module1.MyEnum.Foo`, and a bare
        // `Project1.Foo`. Measured legal, to four segments. It is checked LAST so a module or enum of the
        // same name still wins, and it resolves to nothing in particular: there is one project in scope,
        // so the level exists to be accepted and stepped over.
        if (name.Equals(ProjectName, StringComparison.OrdinalIgnoreCase))
        { target = new QualifierTarget(QualifierKind.Project, null, null); return true; }
        target = default;
        return false;
    }

    /// <summary>Whether the program has something of that name where <paramref name="from"/> can see it: it goes before what the library calls so, as with <c>Function FileSystem() As Disk</c>
    /// and <c>FileSystem.Kill f</c>, also where it can't be asked for a member. Only the name of a class or a Type doesn't (measured, #8845). Variables are the caller's to look for.</summary>
    internal bool IsProgramsOwn(string name, ModuleInfo from) =>
        Modules.TryGet(name, out var module) && module.Kind != InterpreterModuleKind.Class || TryResolveProcedure(name, from, out _, out _) || TryResolveProperty(name, from, out _, out _);

    private QualifierTarget? ControlLibraryQualifier(string name)
    {
        foreach (var library in BuiltIns.ControlLibraries)
            if (library.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return new QualifierTarget(QualifierKind.RuntimeLibrary, null, null, library.Name, library);
        foreach (var library in BuiltIns.ControlLibraries)
            if (library.ContainerName(name) is { } container)
                return new QualifierTarget(QualifierKind.ControlLibraryContainer, null, null, container, library);
        return null;
    }

    /// <summary>The four libraries a Standard EXE references by default, from the measured inventory.
    /// This used to be a hand-written pair — VBA and VB — which recognised the one library that declares
    /// NO constants at all and missed VBRUN, which declares 590 of the 728. So `VBRUN.vbAlignBottom`
    /// raised "variable not defined" rather than answering 2.</summary>
    private static bool IsLibraryName(string n) => VB6InBoxLibraries.IsLibrary(n);

    // The intrinsic "modules" (Math/Strings/…) inside the VBA library are transparent scoping — members promote
    // to the library level, so `VBA.Math.Abs` ≡ `VBA.Abs`. We recognise them only to skip past them; membership
    // is NEVER validated (that would be pre-execution analysis — see the spec's scope boundary).
    public static bool IsIntrinsicModuleSegment(string n) => n.ToLowerInvariant() switch
    {
        "math" or "strings" or "conversion" or "datetime" or "information"
            or "interaction" or "filesystem" or "financial" => true,
        _ => false,
    };

    // The declared type a parameter's own slot records, as a Dim's does, so that a store into it converts and a For over
    // it is a typed counter (measured, #839: `Function P(ByVal i As Long)` counts as a Long; #874: `x = 5` in a String
    // parameter is "5", and `x = "abc"` in a Boolean one 13). Every type a variable can be declared as.
    private static Vb6Value.ValueType? DeclaredSlotType(ParamInfo p) =>
        p.DeclaredType is { } dt && VbNumeric.IsDeclarableScalar(dt) ? dt : null;

    // A parameter that shares its caller's variable finds its members as it's declared itself: `Render(s As IShape)`, given a variable
    // As Square, calls IShape's (measured).
    private void ReadAsDeclared(ParamInfo p, ExecutionEnvironment callee, int slot)
    {
        if (!p.IsArray && p.TypeName is { } type && ProjectClass(type) is { } declared
            && !string.Equals(ExecutionContext.State.DeclaredViewOf(slot), declared, StringComparison.OrdinalIgnoreCase))
            callee.SetByRefReceiverView(p.Name, declared);
    }

    // The object type a ByRef parameter is, where the caller's variable is declared as another. A Variant's is shared. An untyped parameter shares an Object's too, and is an
    // Object of its own for any other's (measured, #7865).
    internal string? ConvertsTo(ParamInfo p, string? caller) =>
        !p.IsArray && caller is not null && (p.DeclaredObject || p.ReadsAsVariant ? "Object" : ParameterView(p)) is { } declared
            && !string.Equals(caller, declared, StringComparison.OrdinalIgnoreCase) ? declared : null;

    // The generic receiver's declaration decides member reads on parameters and Function results (#7539).
    private static string? GenericReceiverView(string? name) => name?.ToUpperInvariant() switch
    {
        "CONTROL" or "VB.CONTROL" => "Control",
        "FORM" or "VB.FORM" => "Form",
        _ => null,
    };

    // The project's class or form that a type's name stands for, with or without the project's own before it.
    internal string? ProjectClass(string name)
    {
        var dot = name.IndexOf('.');
        var projectType = dot >= 0 && name.AsSpan(0, dot).Equals(ProjectName, StringComparison.OrdinalIgnoreCase)
            ? name[(dot + 1)..] : name;
        return Modules.TryGet(projectType, out var module) && module.Kind is InterpreterModuleKind.Class or InterpreterModuleKind.Form
            ? module.Name : null;
    }

    internal string? DeclaredReceiverView(string? name)
    {
        if (name is null)
            return null;
        if (ProjectClass(name) is { } own)
            return own;
        var intrinsicName = name.StartsWith("VB.", StringComparison.OrdinalIgnoreCase) ? name[3..] : name;
        return GenericReceiverView(name) ?? (ControlObjectType.IsIntrinsic(intrinsicName) ? intrinsicName : ControlClassFor(name));
    }

    // A Collection reads and stores by the same declaration as a Dim's (measured, #7955).
    private string? ParameterView(ParamInfo p) =>
        !p.IsArray && (p.DeclaredCollection || p.TypeName is { } name && ExpressionExecutor.IsCollectionType(name))
            ? "Collection" : DeclaredReceiverView(p.TypeName);

    /// <summary>A ByRef parameter's own copy of the caller's reference, the variable it goes back to, and what that is declared as.</summary>
    internal readonly record struct ConvertedCopy(int Slot, IByRefTarget Caller, string Declared);

    /// <summary>
    /// Puts what a copy holds back into the caller's variable, as a Set stores there, along with the hold on it: 13 where that can't hold such an object, and then it keeps
    /// what it held (measured, #7865).
    /// </summary>
    internal async Task GiveBack(Vb6Value given, ConvertedCopy copy)
    {
        try
        {
            if (copy.Declared == "Control" && !new ObjectType("Control").Takes(given))
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            ModuleExecutionContext.CheckObjectStore(given, copy.Declared is "Object" or "Control" ? null : copy.Declared);
        }
        catch
        {
            await ReleaseRef(given);
            throw;
        }
        var held = copy.Caller.Read();
        copy.Caller.Write(given.KeptAs(copy.Declared));
        await ReleaseRef(held);
    }

    // After one that can't go back, neither do those after it, and a Function's result has nobody left to take it.
    private async Task GiveBack(List<(Vb6Value Value, ConvertedCopy Copy)> values, Vb6Value? result)
    {
        for (var i = 0; i < values.Count; i++)
            try { await GiveBack(values[i].Value, values[i].Copy); }
            catch
            {
                foreach (var (value, _) in values.Skip(i + 1))
                    await ReleaseRef(value);
                if (result is { } returned)
                    await ReleaseRef(returned);
                throw;
            }
    }

    /// <summary>
    /// A copy for a ByRef parameter whose type isn't what the argument's variable is declared as, in a slot of <paramref name="env"/> with a hold of its own, or null where
    /// the two are the same or either isn't an object's.
    /// </summary>
    internal ConvertedCopy? CopyConverted(ParamInfo p, IByRefTarget caller, string? callers, ExecutionEnvironment env)
    {
        if (ConvertsTo(p, callers) is not { } declared)
            return null;
        // An object's variable like one that Dim makes, not a Variant's: a Let into it, from a procedure that it's handed on to as well, is the object's own (measured, #7865).
        ExecutionContext.AllocVariable(env, p.Name, CopyForStore(caller.Read()), null, declaredClass: declared);
        env.TryGetOwnVariableLocation(p.Name, out var slot);
        AddRef(ExecutionContext.State[slot]);
        return new ConvertedCopy(slot, caller, callers!);
    }

    /// <returns>The parameters that have a converted copy of the caller's reference, each with the slot it goes back to, or null.</returns>
    private async Task<List<ConvertedCopy>?> BindParameters(ProcedureInfo proc, IReadOnlyList<CallArg> args, ExecutionEnvironment callee, ModuleInfo owner,
        List<int> ownedSlots, List<int> refSlots, List<(int Slot, IByRefTarget Target)> fixedStringCopies, bool isEntry, bool lateBound,
        bool throughObject)
    {
        // The value given to a Property Let or Set is its last parameter's, and an Optional index left out before it takes its default
        // (measured in a class, a form and a module, #177).
        if (proc.Accessor is "Let" or "Set" && args.Count > 0 && args.Count < proc.Parameters.Count && !NamedArguments.Any(args)
            && proc.Parameters.Skip(args.Count - 1).SkipLast(1).All(p => p is { Optional: true, ParamArray: false }))
            args = [.. args.SkipLast(1), .. Enumerable.Repeat(new CallArg(Vb6Value.Missing, null, Omitted: true), proc.Parameters.Count - args.Count), args[^1]];
        // A ParamArray before that value takes every index the parameters before it leave (measured, #7580).
        IReadOnlyList<CallArg> indexes = args;
        if (proc.Accessor is "Let" or "Set" && proc.Parameters is [.., { ParamArray: true }, _] && args.Count >= proc.Parameters.Count - 1)
        {
            indexes = [.. args.SkipLast(1)];
            args = [.. indexes.Take(proc.Parameters.Count - 2), new CallArg(Vb6Value.Missing, null, Omitted: true), args[^1]];
        }
        List<ConvertedCopy>? objectCopies = null;

        // A String or a Variant parameter takes such a String whole, and so does a ParamArray (measured, #8828). One of another scalar
        // type reads it as a number (#8860).
        for (var i = 0; i < args.Count; i++)
            if (!(i < proc.Parameters.Count ? proc.Parameters[i].TakesHalfCharacters : proc.Parameters is [.., { ParamArray: true }]))
                args[i].Value.RefuseOddBytes("Argument to " + proc.Name);
        // VB6 refuses a call with too few arguments before it runs, so this comes before any error from converting one (#8112).
        for (var left = args.Count; left < proc.Parameters.Count; left++)
            if (proc.Parameters[left] is { Optional: false, ParamArray: false } required)
                throw lateBound ? new VBRunTimeException(VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment)
                    : ArgumentLeftOut(required, proc);
        for (int i = 0; i < proc.Parameters.Count; i++)
        {
            var p = proc.Parameters[i];
            // A UDT parameter declared ByVal is VB6's compile error "User-defined type may not be passed ByVal" (measured,
            // #4673). VB6 refuses the build, even when the procedure is never called; here it is refused as a call binds
            // the parameter, so a procedure that is never called is not caught. Telling that `As T` names a Type relates a
            // reference to a declaration, which CLAUDE.md's pre-pass rule keeps out of the load: interpreter-core's
            // "An error VB6 reports before running" is the translation. A Declare's parameters are not bound here and
            // build in VB6; Optional and Event parameters have their own compile errors, outside this check.
            if (!p.ByRef && !p.Optional && p.TypeName is { } udtName
                && TryResolveType(udtName, owner, null, out _))
                throw new VBCompileErrorException("User-defined type may not be passed ByVal");
            // A ParamArray takes every argument left (#2462). It's the last parameter but for a Property Let's or Set's value.
            if (p.ParamArray)
            {
                BindParamArray(p, indexes, i, callee, ownedSlots, refSlots);
                continue;
            }
            // An Enum parameter is a Long: converted into one, and typed (measured, #1005: `c * m` with `c As MyEnum`
            // given 5 and `m As Long` 500000000 overflows, and `Select Case c` converts `Case 4.6` into 5). Resolved here,
            // since the pre-pass that read the declaration had not yet seen every module's Enums.
            if (p is { DeclaredType: null, IsArray: false, TypeName: { } typeName } && !typeName.Contains('.')
                && TryResolveEnum(typeName, owner, out _))
                p = p with { DeclaredType = Vb6Value.ValueType.Long };
            // Preserve the ByRef alias rules for variables of another type (#7994).
            var byRefType = p.DeclaredType;
            if (p is { DeclaredType: null, IsArray: false, TypeName: { } libraryType }
                && ResolveProcedureLibraryScalar(libraryType, owner) is { } libraryScalar)
                p = p with { DeclaredType = libraryScalar };
            callee.Parameters.Add(p.Name);
            if (!p.ByRef)
                callee.ByValParameters.Add(p.Name);
            if (p.ReadsAsVariant)
                callee.VariantParameters.Add(p.Name);
            if (p.DeclaredObject)
                callee.ObjectParameters.Add(p.Name);
            // A shared ByRef slot keeps the caller's storage rules. A Control or Form parameter reads
            // through its own declaration (#7539, D38 and D39).
            if (p.ByRef && !p.IsArray && GenericReceiverView(p.TypeName) is { } receiverView)
                callee.SetByRefReceiverView(p.Name, receiverView);

            var supplied = i < args.Count && !args[i].Omitted;
            // A blank slot at this position (`Foo 1, , 3`) occupies it only so the arguments after it bind
            // correctly. It is NOT a value: fall through to the Optional branch so the parameter takes its
            // declared default, exactly as if the caller had stopped short.
            if (supplied)
            {
                var arg = args[i];
                if (p.ByRef && arg.Shared?.Slot is { } sharedSlot)
                    arg = arg with { Value = ExecutionContext.State[sharedSlot], Location = sharedSlot };
                // An expression's String goes into a Byte array parameter as its bytes: `Checksum StrConv(s, vbFromUnicode)`. A variable's
                // doesn't compile in VB6 (measured, #8828).
                if (p.IsByteArray && arg is { Location: null, Ref: null } && (arg.Value.IsOddByteString || arg.Value.Type == Vb6Value.ValueType.String))
                    arg = arg with { Value = VB6BuiltIns.StringBytes(arg.Value) };
                IByRefTarget? fixedTarget = arg.Location is { } fixedSlot
                    && ExecutionContext.State.FixedStringWidthOf(fixedSlot) is not null
                    ? new SlotRef(ExecutionContext.State, fixedSlot) : arg.Ref;
                var parameterWidth = p.FixedStringLength is { } length
                    ? FixedLengthString.Width(length, owner.ModuleEnv, ExecutionContext.State) : (int?)null;
                if (arg.Value.Value is VBArray { FixedStringWidth: not null } fixedArray)
                {
                    if (p.ReadsAsVariant && !p.DeclaredObject)
                        throw new VBCompileErrorException("Can't assign or coerce array of fixed-length string or user-defined type to Variant");
                    if (p.IsArray && p.DeclaredType == new Vb6Value.ValueType(Vb6Value.ValueType.String, true))
                    {
                        if (parameterWidth is null)
                            throw new VBCompileErrorException("Type mismatch: array or user-defined type expected");
                        if (parameterWidth != fixedArray.FixedStringWidth)
                            throw new NotImplementedException("Passing an array of another fixed-length String width is not implemented (#179)");
                    }
                    else
                        throw new NotImplementedException("Fixed-length String array to this parameter type is not implemented (#179)");
                }
                // Any other array, or a Variant holding one, is VB6's compile error (measured for String(), Long(), Variant()
                // and a Variant holding a String(), #179 review).
                else if (parameterWidth is not null && arg.Value.Value is VBArray)
                    throw new VBCompileErrorException("Type mismatch: array or user-defined type expected");
                if (p.ByRef && fixedTarget?.FixedStringWidth is not null)
                {
                    if (p.IsArray)
                    {
                        if (p.DeclaredType == new Vb6Value.ValueType(Vb6Value.ValueType.String, true)
                            || p.DeclaredType == new Vb6Value.ValueType(Vb6Value.ValueType.EmptyVariant, true))
                            throw new VBCompileErrorException("Type mismatch: array or user-defined type expected");
                        throw new NotImplementedException("ByRef fixed-length String to this parameter type is not implemented (#179)");
                    }
                    var stringOrVariant = !p.DeclaredObject && p.TypeName is null
                        && (p.DeclaredType == Vb6Value.ValueType.String || p.ReadsAsVariant);
                    if (!stringOrVariant)
                    {
                        if (p.DeclaredObject || p.TypeName is null && p.DeclaredType is { } scalar
                            && scalar != Vb6Value.ValueType.LongLong && VbNumeric.IsDeclarableScalar(scalar))
                            throw new VBCompileErrorException("ByRef argument type mismatch");
                        throw new NotImplementedException("ByRef fixed-length String to this parameter type is not implemented (#179)");
                    }
                    // #179 / PR #4923: an ordinary String slot until copy-out, even for As Variant.
                    // Its stores convert to String and Null raises 94; only the caller has a width.
                    ExecutionContext.AllocVariable(callee, p.Name, arg.Value.CopyString(), Vb6Value.ValueType.String);
                    callee.TryGetOwnVariableLocation(p.Name, out var slot);
                    fixedStringCopies.Add((slot, fixedTarget));
                    continue;
                }
                // A ParamArray passed whole to a ByRef parameter is VB6's compile error "Invalid ParamArray use" (measured, to
                // `x() As Variant` and to `v As Variant`), raised here as the call runs. A ByVal parameter takes a copy.
                if (p.ByRef && arg.Location is { } argSlot && ExecutionContext.State.IsParamArray(argSlot))
                    throw new VBCompileErrorException("Invalid ParamArray use");
                // Late-bound, an Empty given by value is Nothing to an object parameter, and one in a variable is 13 (measured, #8155).
                if (lateBound && arg is { Location: null, Ref: null } && arg.Value.Type == Vb6Value.ValueType.EmptyVariant && ObjectTypeOf(p, owner) is not null)
                    arg = arg with { Value = Vb6Value.Nothing };
                CheckObjectArgument(p, arg.Value, owner, lateBound);
                // A `v As Variant` shares its argument as an untyped `v` does, whatever the argument holds (measured:
                // #970 for an array, which is what lets a Variant sort routine sort its caller's array and a ReDim reach
                // the caller's; #1001 for a scalar, so `v = 5` reaches a caller's Variant, and a caller's `Integer`, which
                // the store converts into and which stays an Integer). It got a copy of a scalar, so the caller kept 1.
                // A control and Me aren't variables, so there is nothing to share (#8106).
                bool aliasable = p.ByRef && arg.Location is { } shared && !ExecutionContext.State.IsValue(shared)
                    && (byRefType is null || byRefType == Vb6Value.ValueType.EmptyVariant
                        || byRefType == arg.Value.Type
                        || byRefType == Vb6Value.ValueType.String && arg.Value.IsOddByteString);
                // A UDT field (#1451) or an array element (#1455) is shared the same way, by a slot that reads and writes it
                // for the whole call: given to a ByRef parameter of its type, or an untyped or Variant one. One of another type
                // is VB6's compile error "ByRef argument type mismatch" (measured), and is copied here, as a variable is.
                var target = arg.Ref;
                // A Type's array field matches by its whole array type, just as an array variable does (#8045). To a Variant parameter it's a declared
                // array too, with bounds of its own or without (measured, #9014).
                var arrayField = target is UdtFieldRef { IsVariant: false } ? arg.Value.Value as VBArray : null;
                bool refAliasable = !aliasable && p.ByRef && target is not null
                    && (byRefType is null || byRefType == Vb6Value.ValueType.EmptyVariant
                        || byRefType == (arrayField is not null ? arg.Value.Type : target.DeclaredType));
                if (aliasable || refAliasable)
                {
                    var state = ExecutionContext.State;
                    var slot = aliasable ? arg.Location!.Value : state.AllocRef(target!, callee);
                    if (!aliasable)
                        refSlots.Add(slot);
                    // A reference declared as another class, as an interface or As Object is converted, so the procedure has a copy of its own, and the caller's
                    // variable gets it back as the call ends, whether the procedure set it or not. After an error it keeps what it held (measured, #8422, #7865).
                    if (CopyConverted(p, aliasable ? new SlotRef(state, slot) : target!, state.ObjectTypeOf(slot), callee) is { } copy)
                    {
                        ownedSlots.Add(copy.Slot);
                        (objectCopies ??= []).Add(copy);
                        continue;
                    }
                    // ByRef: share the caller's slot (NOT counted — it already holds the ref)
                    callee.DefineVariable(p.Name, slot);
                    ReadAsDeclared(p, callee, slot);
                    if (!aliasable)
                        MarkSharedArray(slot, target!);
                }
                else
                {
                    // ByVal / rvalue: copy, coerced to the parameter's declared type (banker's round + range-check).
                    // A UDT arg is deep-copied so the callee's mutations don't touch the caller's value. An object
                    // passed to a declared scalar parameter stands for its default member (ObjectAsValue); a Variant
                    // or object parameter takes the object itself (measured).
                    var passed = p.DeclaredType is { } declared && VbNumeric.IsDeclarableScalar(declared)
                        ? ObjectAsValue.Scalar(await ResolveDefaultMember(arg.Value), proc.Body as Antlr4.Runtime.ParserRuleContext)
                        : arg.Value;
                    if (!p.TakesHalfCharacters) passed.RefuseOddBytes("Argument to " + proc.Name);
                    // Converted as a store into a variable of the type converts, before the procedure runs, so a value
                    // that will not convert raises in the caller (measured, #874: `B "abc"` with `ByVal x As Boolean` is
                    // 13 at the call, `S 5` with `ByVal x As String` is "5", `D "1/2/2000"` As Date is that date, and
                    // `NI "12"` As Integer is 12, which Narrow read as 0).
                    // Through an object, COM converts it, which differs for Null and for a Date (#8211).
                    var stored = DeclaredSlotType(p) is { } dt
                        ? (throughObject ? VbNumeric.CoerceThroughObject(passed, dt, proc.Body as Antlr4.Runtime.ParserRuleContext)
                            : VbNumeric.CoerceOnDeclaredStore(passed, dt, proc.Body as Antlr4.Runtime.ParserRuleContext)).CopyString()
                        : CopyForStore(passed);
                    var parameterView = ParameterView(p);
                    ExecutionContext.AllocVariable(callee, p.Name, stored, DeclaredSlotType(p),
                        declaredClass: parameterView);
                    // Left out further up, and still of a type that HexIDE can't read.
                    if (stored.IsNothingOrZero && parameterView is null)
                        ExecutionContext.SetReceiverReadView(callee, p.Name, Vb6Value.UnreadType);
                    MarkParameterSlot(p, callee);
                    // A copied ByRef argument uses its parameter's read type and the existing concrete-member dispatch (#186).
                    if (p.ByRef && parameterView is not (null or "Form" or "Control")
                        && callee.TryGetOwnVariableLocation(p.Name, out var copiedSlot))
                        ExecutionContext.State.MarkSpecificReadView(copiedSlot);
                    // A ByVal object param is a counted hold for the call's duration (so a `New T` passed straight
                    // into a call terminates right after the call, per the oracle); release it at scope-exit. A ByVal
                    // array is the callee's own copy, whose objects the copy holds, so it is released there too. So is whatever the
                    // procedure sets the parameter to, wherever it can hold an object and whatever it held first (measured, #8106).
                    if (stored.Value is not (VBArray or VbUdt))
                        AddRef(stored);
                    var owned = DeclaredSlotType(p) is null;
                    callee.TryGetVariableLocation(p.Name, out var ploc);
                    // An event's handlers share it, so it outlives this one (#8018).
                    if (p.ByRef && arg.Shared is { Slot: null } forAll)
                    {
                        callee.AllocatedSlots?.Remove(ploc);
                        (forAll.Slot, forAll.Owned) = (ploc, owned);
                    }
                    else if (owned)
                        ownedSlots.Add(ploc);
                }
            }
            else if (p.Optional)
            {
                // Optional defaults evaluate in the OWNER module's context (a default may name an owner-module
                // helper); an empty With scope (a leading `.X` in a default is Error 91).
                // Four cases, and VB6 distinguishes them all (measured — see the IsMissing section of
                // docs/vb6-fidelity-oracle/ismissing-and-the-shape-of-an-omitted-argument.md):
                //   a default    → that value, and IsMissing is False
                //   a non-Variant declared type → that type's zero, and IsMissing is False
                //   As Object, or As any object type → Nothing, and IsMissing is False (#8198). A type of a library that HexIDE can't
                //   read may be a class or an Enum: by its name, or else as Vb6Value.UnreadType says
                //   an untyped or As Variant parameter → left out, an Error value (#866, #7995)
                var unread = p is { IsArray: false, Default: null, TypeName: not null, DeclaredType: null } && ObjectTypeOf(p, owner) is null;
                var view = unread ? Vb6Value.UnreadType : ParameterView(p);
                // ADODB.CursorTypeEnum, ListArrangeConstants: that's how the libraries name their Enums.
                if (unread && (p.TypeName!.EndsWith("Enum", StringComparison.OrdinalIgnoreCase) || p.TypeName.EndsWith("Constants", StringComparison.OrdinalIgnoreCase)))
                    p = p with { DeclaredType = Vb6Value.ValueType.Long };
                var value = p.Default != null
                    ? await new ExpressionExecutor(this, callee, owner, new WithTargets()).EvaluateValue(p.Default.valueStmt())
                    : p.DeclaredType is { } declared && declared != Vb6Value.ValueType.EmptyVariant ? new Vb6Value(declared)
                    : p.IsArray || p.ReadsAsVariant && !p.DeclaredObject ? Vb6Value.LeftOut
                    : Vb6Value.Nothing;
                // A default converts into the parameter's type too (measured, #874: `Optional x As String = 5` is "5",
                // `As Date = "1/2/2003"` that date, `As Boolean = 1` True, and `As Integer = 2.5` 2).
                if (DeclaredSlotType(p) is { } declaredSlot)
                    value = VbNumeric.CoerceOnStore(value, declaredSlot, proc.Body as Antlr4.Runtime.ParserRuleContext);
                ExecutionContext.AllocVariable(callee, p.Name, value, DeclaredSlotType(p));
                if (!p.IsArray)
                    ExecutionContext.SetReceiverReadView(callee, p.Name, view);
                MarkParameterSlot(p, callee);
                // Left out, it's the procedure's own, ByRef or not (measured, #8014).
                if (callee.TryGetOwnVariableLocation(p.Name, out var own))
                    ownedSlots.Add(own);
            }
            else
            {
                // A blank one, as in `o.M , 2`.
                throw lateBound ? new VBRunTimeException(VBStandardError.TypeMismatch) : ArgumentLeftOut(p, proc);
            }
        }
        return objectCopies;
    }

    /// <summary>
    /// Whether a parameter is declared as an object, for a caller that doesn't know which module declares it. It takes a Private Type or
    /// Enum with a class's name for the class.
    /// </summary>
    internal bool TakesObject(ParamInfo p) => p.DeclaredObject || p.DeclaredCollection
        || p is { IsArray: false, TypeName: { } name } && (p.DeclaredType is null || p.DeclaredType == Vb6Value.ValueType.EmptyVariant)
            && NamedObjectType(name, null) is not null;

    // By the ParamInfo or ProcedureInfo that declares it, since a call asks each time.
    private readonly Dictionary<object, ObjectType?> objectTypes = new(ReferenceEqualityComparer.Instance);

    /// <summary>The object type a parameter is declared as, or null when it isn't an object's or isn't known.</summary>
    internal ObjectType? ObjectTypeOf(ParamInfo p, ModuleInfo owner)
    {
        // One with a scalar type is an Enum or an alias, which BindParameters resolves into a record of the call's own.
        if (p.IsArray || p.TypeName is null && !p.DeclaredObject && !p.DeclaredCollection
            || p.DeclaredType is { } scalar && scalar != Vb6Value.ValueType.EmptyVariant)
            return null;
        if (!objectTypes.TryGetValue(p, out var type))
            objectTypes[p] = type = p.DeclaredObject ? ObjectType.AnyObject : p.DeclaredCollection ? ObjectType.AnyCollection
                : NamedObjectType(p.TypeName!, owner);
        return type;
    }

    /// <summary>
    /// The object type a store into <paramref name="name"/> is held to inside <paramref name="proc"/>: a parameter's, or the result's
    /// under the procedure's own name. A Set of another class is 13 there and leaves what it held (measured, #8229).
    /// </summary>
    internal ObjectType? ObjectTypeOf(string name, ProcedureInfo proc, ModuleInfo owner)
    {
        foreach (var p in proc.Parameters)
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return ObjectTypeOf(p, owner);
        if (!proc.IsFunction || proc.ReturnType.IsArray || !proc.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            return null;
        if (!objectTypes.TryGetValue(proc, out var type))
            objectTypes[proc] = type = proc.ReturnsObject ? proc.ReturnsVariant ? ObjectType.AnyObject : ObjectType.AnyCollection
                : proc.ReturnUdtTypeName is { } resultType ? NamedObjectType(resultType, owner) : null;
        return type;
    }

    private ObjectType? NamedObjectType(string typeName, ModuleInfo? owner)
    {
        var (qualifier, name) = SplitTypeName(typeName);
        if (owner is not null && (TryResolveType(name, owner, qualifier, out _) || qualifier is null && TryResolveEnum(name, owner, out _)))
            return null;
        if (qualifier is null && Modules.TryGet(name, out var module) && module.Kind is InterpreterModuleKind.Class or InterpreterModuleKind.Form)
            return new ObjectType(module.Name, module);
        if (qualifier is null && ProjectFormNames.Contains(name))
            return ObjectType.AnyForm;
        if (TryResolveInBoxEnum(qualifier, name, out _))
            return null;
        if (DeclaredReceiverView(typeName) is { } view)
            return new ObjectType(view);
        return LibraryClassFor(typeName) is not null ? ObjectType.LibraryClass
            : VB6InBoxTypes.TryResolve(qualifier, name, out var inbox) && inbox.Scalar is null ? ObjectType.InBox(name) : null;
    }

    /// <summary>
    /// Refuses an argument that an object parameter can't take, before the procedure runs (measured, #8229). An object of another
    /// class is 13. What isn't an object, Empty and Null included, is 424, or 13 through an object variable. Nothing is taken.
    /// </summary>
    private void CheckObjectArgument(ParamInfo p, Vb6Value value, ModuleInfo owner, bool lateBound)
    {
        if (ObjectTypeOf(p, owner) is not { } type || value.Type == Vb6Value.ValueType.Nothing)
            return;
        if (IsNoObject(value))
            throw new VBRunTimeException(lateBound ? VBStandardError.TypeMismatch : VBStandardError.ObjectRequired);
        if (!type.Takes(value))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
    }

    /// <summary>Whether a value is anything but an object or Nothing: a number, text, an array, a record, Empty, Null or an Error.</summary>
    internal static bool IsNoObject(Vb6Value value) =>
        value.Type.IsArray || VbNumeric.IsDeclarableScalar(value.Type) || value.IsNull || value.Type == Vb6Value.ValueType.EmptyVariant
        || value.Type == Vb6Value.ValueType.Error || value.Type == Vb6Value.ValueType.Decimal || value.Type == Vb6Value.ValueType.LongLong
        || value.Type == Vb6Value.ValueType.UserDefinedType;

    private static VBCompileErrorException ArgumentLeftOut(ParamInfo parameter, ProcedureInfo proc) =>
        new($"Argument not optional: '{parameter.Name}' in '{proc.Name}'");

    // A ParamArray (#2462): the arguments from `first` on, as a Variant array from 0, empty when there are none. Measured, native
    // and p-code: `IsMissing` of it is True only when it is empty, Option Base 1 leaves it from 0, and each element is its
    // argument, ByRef, so `a(i) = a(i) + 1` on `Bump i, n` leaves i 2 and n 11.
    private void BindParamArray(ParamInfo p, IReadOnlyList<CallArg> args, int first, ExecutionEnvironment callee,
        List<int> ownedSlots, List<int> refSlots)
    {
        var elements = new IByRefTarget[Math.Max(0, args.Count - first)];
        for (int e = 0; e < elements.Length; e++)
            elements[e] = ParamArrayElement(args[first + e], callee, ownedSlots, refSlots);
        var value = new Vb6Value(new Vb6Value.ValueType(Vb6Value.ValueType.EmptyVariant, true), [(0, elements.Length - 1)])
            .WithArray(VBArray.ParamArray(elements));
        callee.Parameters.Add(p.Name);
        ExecutionContext.AllocVariable(callee, p.Name, value, null);
        if (callee.TryGetVariableLocation(p.Name, out var location))
        {
            ExecutionContext.State.MarkDeclaredArray(location);
            ExecutionContext.State.MarkParamArray(location);
        }
    }

    // One argument of a ParamArray (#2462), as a ByRef argument binds (measured): a variable is shared, and a store through the
    // element converts to its type, so 5.7 into an Integer is 6 and "abc" 13; a field or an array element is reached through a
    // slot that stands for it, so `Bump arr(2)` leaves 21. Anything else is the call's own copy: an expression, a variable in
    // parentheses (`Bump (i)` leaves i), a constant, a control (#8106), a blank, which is left out (`Show 1, , 3`), and a ParamArray passed on,
    // which arrives as one element holding a copy of the array.
    private IByRefTarget ParamArrayElement(CallArg arg, ExecutionEnvironment callee, List<int> ownedSlots, List<int> refSlots)
    {
        var state = ExecutionContext.State;
        if (arg.Location is { } location && !state.IsConstant(location) && !state.IsReadOnly(location) && !state.IsParamArray(location)
            && !state.IsValue(location))
            return new SlotRef(state, location);
        if (arg.Ref is { } target)
        {
            var refSlot = state.AllocRef(target, callee);
            refSlots.Add(refSlot);
            MarkSharedArray(refSlot, target);
            return new SlotRef(state, refSlot);
        }
        var copy = arg.Omitted ? Vb6Value.LeftOut : CopyForStore(arg.Value);
        var own = state.Alloc(copy);
        state.MarkVariant(own);
        callee.AllocatedSlots?.Add(own);
        // Held for the call, as a ByVal argument is, and released when it returns.
        if (copy.Value is not (VBArray or VbUdt))
            AddRef(copy);
        ownedSlots.Add(own);
        return new SlotRef(state, own);
    }

    // A slot that stands for a caller's declared array takes what that takes, and keeps its bounds if they're fixed: a Type's field, and an
    // element of a ParamArray that shares an array (measured, #9014). An array that a Variant holds isn't one.
    private void MarkSharedArray(int slot, IByRefTarget target)
    {
        var state = ExecutionContext.State;
        bool isFixed;
        if (target is UdtFieldRef { IsVariant: false } && target.Read().Value is VBArray field)
            isFixed = !field.IsDynamic;
        else if (target is ArrayElementRef { Array: { IsParamArray: true } passed } element && passed.Alias(element.Index) is SlotRef caller
                 && state.IsDeclaredArray(caller.Location))
            isFixed = state.IsFixedArray(caller.Location);
        else
            return;
        state.MarkDeclaredArray(slot);
        if (isFixed)
            state.MarkFixedArray(slot);
    }

    // A parameter's own slot says what it was declared as, for ReDim: `b()` an array, `v` or `v As Variant` a Variant.
    // A ByRef parameter that shares its caller's slot keeps the caller's marks. That is right for fixedness (a fixed
    // array is 10 through it, measured), but not for the inverted-range rule: an untyped `v` sharing a declared `Long()`
    // takes the Variant rule (measured, #970), which ReDim reads from ExecutionEnvironment.VariantParameters.
    private void MarkParameterSlot(ParamInfo p, ExecutionEnvironment callee)
    {
        if (!callee.TryGetVariableLocation(p.Name, out var location))
            return;
        if (p.IsArray)
            ExecutionContext.State.MarkDeclaredArray(location);
        else if (p.DeclaredObject)
            ExecutionContext.State.MarkObject(location);
        else if (p.ReadsAsVariant)
            ExecutionContext.State.MarkVariant(location);
    }

    public void SyntaxError(TextWriter output, IRecognizer recognizer, IToken offendingSymbol, int line, int charPositionInLine,
        string msg, RecognitionException e)
    {
        var diagnostic = ParseFailureMessage.Classify(recognizer, line, preprocessed: parsingModule is not null);
        throw new VBCompileErrorException(diagnostic.Message)
        {
            Line = diagnostic.Line,
            ParserLine = line,
            ParserDetail = $"Parser: {SyntaxErrorText.Of(msg)} {SyntaxErrorAt(line, charPositionInLine)}\nOffending symbol: {offendingSymbol.Text}"
        };
    }

    public void SyntaxError(TextWriter output, IRecognizer recognizer, int offendingSymbol, int line, int charPositionInLine,
        string msg, RecognitionException e)
    {
        var diagnostic = ParseFailureMessage.Classify(recognizer, line, preprocessed: parsingModule is not null);
        throw new VBCompileErrorException(diagnostic.Message)
        {
            Line = diagnostic.Line,
            ParserLine = line,
            ParserDetail = $"Parser: {SyntaxErrorText.Of(msg)} {SyntaxErrorAt(line, charPositionInLine)}"
        };
    }
}
