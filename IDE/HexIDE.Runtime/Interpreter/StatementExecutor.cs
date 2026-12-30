using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Antlr4.Runtime;
using Antlr4.Runtime.Tree;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.IDE;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Printing;

#pragma warning disable CS1998 // Async method lacks 'await' operators and will run synchronously

namespace HexIDE.Runtime.Interpreter;

// Per-procedure error-handling mode (a StatementExecutor is created per invocation).
public enum ErrorMode { None, ResumeNext, GoToLabel }

public partial class StatementExecutor : VB6Visitor<Task<ControlFlow>>, Debugging.IDebugFrame
{
    private readonly BasicInterpreter interpreter;
    private readonly ExecutionEnvironment currentEnv;

    // The module whose code this activation is executing — threaded PER-ACTIVATION (never an ambient interpreter
    // field), so name resolution stays correct under async re-entrancy (a Timer event firing during a MsgBox
    // await must not clobber the suspended activation's module). currentEnv and errorMode are already per-activation
    // for the same reason.
    private readonly ModuleInfo currentModule;

    // Active `With` targets for THIS activation (innermost on top). Per-instance — a new StatementExecutor is
    // created per procedure call, so a callee starts with an empty With scope (VB6: a `With` does not extend into
    // a called procedure; a leading `.X` in the callee is Error 91) and re-entrancy can't cross-contaminate.
    private readonly WithTargets withTargets = new();
    // The arrays that each With in this procedure holds, until its End With, until it's entered again, or until the procedure ends.
    // Jumping out of it, with GoTo, Exit For or an error, lets go of nothing (measured, #7944).
    private Dictionary<VB6Parser.WithStmtContext, IReadOnlyList<VBArray>>? heldByWith;

    // Each For statement's limit and step as this activation last evaluated them: VB6's loop state, kept per call and zero
    // at its start. Only a For whose header raised under Resume Next ever reads them (see RunUninitialisedFor).
    private Dictionary<VB6Parser.ForNextStmtContext, (double Limit, double Step, Vb6Value.ValueType? Type)>? loopState;
    private Dictionary<VB6Parser.ForNextStmtContext, (double Limit, double Step, Vb6Value.ValueType? Type)> forState => loopState ??= new();

    private VB6Parser.ForEachStmtContext? uninitialisedForEach;

    // Active On Error mode for this procedure body (and its nested blocks, which share this executor).
    private ErrorMode errorMode = ErrorMode.None;
    private string? handlerLabel;   // target when errorMode == GoToLabel
    // In an On Error GoTo handler, where a further fault propagates rather than being trapped again. A field, not a local
    // of the body's loop, because a halt asks every caller's activation whether it would trap (#1011).
    private bool inHandler;
    // Resume consumes the procedure's fault, including from a handler's nested GoSub pass (#4880).
    private int faultPc = -1;
    // The source line this activation is at, for Erl (#2528): the statement running, or the condition, Case or Next being
    // run on a line of its own. Erl is the line number at or above it in this body, from erlNumbers, kept by source line.
    private int erlLine;
    private (int Line, long Number)[] erlNumbers = [];

    /// <summary>Whether the program was entered at this activation: an event's procedure, a RaiseEvent sink or Sub Main.
    /// A handler further down the stack never sees an error raised above an entry (measured, #1011).</summary>
    internal bool IsEntry { get; init; }

    internal bool DeferredCompileFrame { get; init; }

    /// <summary>The Property accessor this activation runs, <c>Get</c>, <c>Let</c> or <c>Set</c>; null otherwise.</summary>
    internal string? Accessor { get; init; }

    // This activation's procedure as a watch context names it: `X` for a Sub or Function, `X(Get)` for an accessor,
    // as VB6's Add Watch and Context column write it (measured, #4401).
    private string? ContextProcedure => procName is not null && Accessor is not null ? $"{procName}({Accessor})" : procName;

    // The same for an error's place, which says that a module's own declarations are in none.
    private string PlaceProcedure => ContextProcedure ?? "";

    // Whether a run-time error raised in this activation now would be trapped by it. Nothing is while its handler runs,
    // whatever On Error the handler has said since: the error goes to the caller (measured, #877).
    private bool Traps => errorMode != ErrorMode.None && !inHandler;

    /// <summary>
    /// Whether a run-time error raised now would be handled: by the innermost activation of <paramref name="stack"/>, or by a caller of
    /// it as far down as the activation the program was entered at.
    /// </summary>
    internal static bool AnyTraps(IReadOnlyList<StatementExecutor> stack)
    {
        for (var i = stack.Count - 1; i >= 0; i--)
        {
            if (stack[i].Traps) return true;
            if (stack[i].IsEntry) return false;
        }
        return false;
    }

    // Whether an error raised now continues with the next statement: On Error Resume Next, and no handler running.
    private bool ResumesNext => errorMode == ErrorMode.ResumeNext && !inHandler && !OverriddenByAllErrors();

    // Object-holding slots this activation OWNS (its own `Dim` locals, appended in declaration order), released by
    // RunProcedure at scope-exit for reference counting (Phase 4.2). Non-null only for a PROCEDURE-body executor —
    // module-init and class-field-init executors pass null, so their `Dim`s (module globals / instance fields) are
    // never scope-exit-released. See BasicInterpreter.RunProcedure.
    private readonly List<int>? ownedSlots;

    // Per-activation statement-temporary frame stack (Phase 4.2b) — like currentEnv/withTargets, owned by this
    // activation (NOT the interpreter), so overlapping awaits from re-entrant event dispatch can't pop each
    // other's frames. Each statement pushes/pops (LIFO) a frame holding its call-result / `New` object temps.
    private readonly Stack<List<Vb6Value>> stmtFrames;

    // The procedure this activation is running, for the debugger's Locals header ("Module.Procedure"). Null for a
    // module-init / class-field-init executor (no enclosing proc) — those show just the module name.
    private readonly string? procName;
    private readonly Vb6Value.ValueType? checkedArrayReturn;

    /// <summary>
    /// Where this activation's <c>Static</c> locals keep their slots between calls: its instance's, or its module's for
    /// the run (#1491). Null for a module-init or class-field-init executor, where <c>Static</c> does not compile.
    /// </summary>
    internal StaticLocals? Statics { get; init; }

    /// <summary>
    /// Whether this activation is a Function or Property Get whose return is a Variant's, untyped or <c>As Variant</c>,
    /// so its name takes a Let as a Variant does (#1493).
    /// </summary>
    internal bool VariantReturn { get; init; }

    /// <summary>Whether this runs a Function or Property Get that returns an array, whose own name <c>ReDim</c> then sizes.</summary>
    internal bool ArrayReturn { get; init; }

    private ExpressionExecutor expressionExecutor => new ExpressionExecutor(interpreter, currentEnv, currentModule, withTargets, stmtFrames);

    public StatementExecutor(BasicInterpreter interpreter,
        ExecutionEnvironment currentEnv,
        ModuleInfo currentModule,
        List<int>? ownedSlots = null,
        Stack<List<Vb6Value>>? stmtFrames = null,
        string? procName = null,
        Vb6Value.ValueType? checkedArrayReturn = null)
    {
        this.interpreter = interpreter;
        this.currentEnv = currentEnv;
        this.currentModule = currentModule;
        this.ownedSlots = ownedSlots;
        this.stmtFrames = stmtFrames ?? new Stack<List<Vb6Value>>();
        this.procName = procName;
        this.checkedArrayReturn = checkedArrayReturn;
    }

    /// <summary>The debugger's view of THIS activation's Locals (see <see cref="Debugging.DebugInspector"/>) —
    /// called by the controller only while this frame is the one paused at a break.</summary>
    Debugging.DebugScope Debugging.IDebugFrame.GetLocals()
    {
        if (DeferredCompileFrame)
            return new Debugging.DebugScope($"{currentModule.Name}.{ContextProcedure}", []);
        var scope = Debugging.DebugInspector.Build(currentEnv, currentModule, interpreter, procName);
        return Accessor is null || procName is null ? scope : scope with { WatchContext = $"{currentModule.Name}.{ContextProcedure}" };
    }

    /// <summary>Handle an Immediate-window line against THIS paused frame. A leading <c>?</c>/<c>Print</c>/
    /// <c>Debug.Print</c> forces EXPRESSION evaluation (print the result). A BARE assignment or <c>Set</c> is
    /// EXECUTED against the frame (P7c) — `count = 5` assigns, mirroring VB6 (whereas `?count = 5` compares) — and
    /// mutates the paused state. Any other bare input falls back to being evaluated + printed. User Sub/Function
    /// calls are still rejected in break mode (they would deadlock the paused gate — D14–D15), so a bare user call,
    /// or a user call in an assignment's right-hand side, returns the rejection message and mutates nothing. Returns
    /// the formatted result / empty (for a statement) / a VB6-style error message.</summary>
    async Task<string> Debugging.IDebugFrame.EvaluateAsync(string input)
    {
        string raw = (input ?? string.Empty).TrimStart();
        // ?/Print/Debug.Print → EXPRESSION context; bare input → STATEMENT context (VB6 semantics).
        bool forcedExpression = raw.StartsWith("?", StringComparison.Ordinal)
            || raw.StartsWith("Print ", StringComparison.OrdinalIgnoreCase)
            || raw.StartsWith("Debug.Print ", StringComparison.OrdinalIgnoreCase);
        string expr = StripImmediatePrefix(input ?? string.Empty);
        if (string.IsNullOrWhiteSpace(expr))
            return string.Empty;

        interpreter.SuppressUserProcedureCalls = true;   // reject user Sub/Function calls in break mode (D14–D15)
        interpreter.SuppressImplicitDeclaration = true;  // an out-of-scope name is unevaluable, not Empty
        try
        {
            // Bare assignment / Set → EXECUTE against the paused frame (mutates currentEnv). A user call in the RHS
            // hits the wall and is rejected (nothing mutated). Everything else bare falls through to expression eval,
            // so `count` still prints its value and `Foo` (a user Sub) is rejected there.
            if (!forcedExpression && interpreter.TryParseStatement(expr) is { } stmt
                && ((Antlr4.Runtime.ParserRuleContext?)stmt.letStmt() ?? stmt.setStmt()) is { } assign)
            {
                // Bracket with its own statement-temp frame like the statement loop does (the pause-gate runs BEFORE
                // that push, so the paused statement has no temp frame open here to clobber).
                stmtFrames.Push(new List<Vb6Value>());
                try { await Visit(assign); }
                catch (Exception ex) when (interpreter.MarkUnimplementedFault(ex)) { throw; }
                finally { await interpreter.FlushFrame(stmtFrames.Pop()); }
                return string.Empty;
            }

            // Several items, `? a; b`, are Print's output list, which no expression parses as (#1386).
            if (forcedExpression && PrintListOf(expr) is { } printList)
                return await PrintToText(printList);

            VB6Parser.ValueStmtContext tree;
            try { tree = interpreter.ParseValueStmt(expr); }
            catch (VBCompileErrorException) { return "Syntax error"; }             // the line doesn't parse
            // A FRESH statement-temp frame (omit stmtFrames — it defaults to a new stack), so an eval temp is never
            // adopted into / terminated by the PAUSED statement's frame.
            var evaluator = new ExpressionExecutor(interpreter, currentEnv, currentModule, withTargets);
            var result = ImmediateValue(await evaluator.EvaluateValue(tree));
            if (forcedExpression)
                result = await ControlMembers.ReadDefaultValue(result, "?");
            return forcedExpression && IsPrintable(result) ? VbPrint.ItemText(result) : FormatEvalResult(result);
        }
        catch (Debugging.ImmediateEvalException ex) { return ex.Message; }        // user-call / New rejection
        catch (VBRunTimeException ex) { return FlattenError(ex.Message); }        // VB6 runtime error (e.g. Error 91)
        // A compile error raised while evaluating, "Method or data member not found" among them, says so: answered as a
        // syntax error, it sent #1386 to look at the parser.
        catch (VBCompileErrorException ex) { return FlattenError(ex.Message); }
        catch (Exception ex) { return FlattenError(ex.Message); }               // defensive (e.g. unsupported expr)
        finally
        {
            interpreter.SuppressUserProcedureCalls = false;
            interpreter.SuppressImplicitDeclaration = false;
        }
    }

    /// <summary>Typed Watch evaluation against THIS frame — same read-only rules as <see cref="EvaluateAsync"/>, but
    /// returns display / type / VB6 truthiness / an expandable node (for the Watches tree), or <c>Ok = false</c> with
    /// a VB6-style error message.</summary>
    async Task<Debugging.DebugEvalResult> Debugging.IDebugFrame.EvaluateTypedAsync(string expression)
    {
        string expr = StripImmediatePrefix(expression);
        if (string.IsNullOrWhiteSpace(expr))
            return EvalErr(expression, string.Empty);

        interpreter.SuppressUserProcedureCalls = true;
        interpreter.SuppressImplicitDeclaration = true;
        try
        {
            VB6Parser.ValueStmtContext tree;
            try { tree = interpreter.ParseValueStmt(expr); }
            catch (VBCompileErrorException) { return EvalErr(expr, "Syntax error") with { Malformed = true }; }
            var evaluator = new ExpressionExecutor(interpreter, currentEnv, currentModule, withTargets);
            var result = await evaluator.EvaluateValue(tree);
            var node = Debugging.DebugInspector.NodeFor(expr, result, interpreter.ExecutionContext);
            // Watches use the inspector's serial display when the program's formatter would raise error 5 (#5951).
            var display = result.Value is VbDate date && !VbDate.InRange(date.Serial) ? node.Value : FormatEvalResult(result);
            return new Debugging.DebugEvalResult(
                true, display, VB6BuiltIns.DebugTypeName(result), Debugging.DebugInspector.IsTruthy(result), node)
            {
                ChangeKey = ChangeKeyOf(result),
                BreaksWhenTrue = Debugging.DebugInspector.BreaksWhenTrue(result),
            };
        }
        catch (Debugging.ImmediateEvalException ex) { return EvalErr(expr, ex.Message); }
        catch (VBRunTimeException ex) { return EvalErr(expr, FlattenError(ex.Message)); }
        catch (VBVariableNotDefinedException) { return EvalErr(expr, "Syntax error") with { UndefinedName = true }; }
        catch (VBCompileErrorException ex) { return EvalErr(expr, FlattenError(ex.Message)); }
        catch (Exception ex) { return EvalErr(expr, FlattenError(ex.Message)); }
        finally
        {
            interpreter.SuppressUserProcedureCalls = false;
            interpreter.SuppressImplicitDeclaration = false;
        }

        // Error result: the message sits in the Value column, Ok=false so a condition tells this from a real False.
        static Debugging.DebugEvalResult EvalErr(string name, string message)
            => new(false, message, string.Empty, false, new Debugging.DebugNode(name, message, string.Empty));
    }

    async Task<Debugging.DebugEvalResult> Debugging.IDebugFrame.EvaluateScopedWatchAsync(string expression, string context)
    {
        // A watch added with Module (All Modules) reads the project's Public names only, wherever the program is paused. A
        // name it can't see misses as the expression is evaluated, and reads <Expression not defined in context> (#4452).
        if (context == "(All Modules)")
            return await new StatementExecutor(interpreter, interpreter.ProjectScope(), currentModule).EvaluateStoredWatch(expression);
        var dot = context.LastIndexOf('.');
        var module = dot < 0 ? context : context[..dot];
        var procedure = dot < 0 ? null : context[(dot + 1)..];
        var stack = interpreter.ActivationStack;
        var index = -1;
        for (var i = stack.Count - 1; i >= 0; i--)
            if (ReferenceEquals(stack[i], this)) { index = i; break; }
        StatementExecutor target = this;
        if (procedure is null)
        {
            if (module == "(All Procedures)" || string.Equals(module, currentModule.Name, StringComparison.OrdinalIgnoreCase))
                target = new StatementExecutor(interpreter, currentEnv.ModuleScope, currentModule);
            else
            {
                // Another module (measured, #4481). A class's watch reads the instance whose procedure is on the call stack
                // below the paused one, and reads <Out of context> with none there; a standard module's is live wherever the
                // program is paused. A form is a template as a class is, so it is taken the same way (unmeasured). Which of
                // several frames of one class is read is unmeasured too: the nearest is.
                StatementExecutor? frame = null;
                for (var i = index; i >= 0 && frame is null; i--)
                    if (string.Equals(stack[i].currentModule.Name, module, StringComparison.OrdinalIgnoreCase))
                        frame = stack[i];
                if (frame is not null)
                    target = new StatementExecutor(interpreter, frame.currentEnv.ModuleScope, frame.currentModule);
                else if (interpreter.Modules.TryGet(module, out var named) && named.Kind == InterpreterModuleKind.Standard)
                    target = new StatementExecutor(interpreter, named.ModuleEnv, named);
                else
                    return ContextError("<Out of context>");
            }
        }
        else
        {
            // A procedure's watch reads that procedure's frame below the paused one, in any module: measured one frame down
            // across modules (#4481) and as a caller within one (#2290). Deeper frames across modules are unmeasured.
            var matches = new List<StatementExecutor>();
            for (var i = index; i >= 0; i--)
                if (string.Equals(stack[i].currentModule.Name, module, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(stack[i].ContextProcedure, procedure, StringComparison.OrdinalIgnoreCase))
                    matches.Add(stack[i]);
            if (matches.Count == 0)
                return ContextError("<Out of context>");
            if (matches.Count > 1)
                return await ((Debugging.IDebugFrame)this).EvaluateTypedAsync(expression);
            target = matches[0];
        }
        return await target.EvaluateStoredWatch(expression);
    }

    private async Task<Debugging.DebugEvalResult> EvaluateStoredWatch(string expression)
    {
        var result = await ((Debugging.IDebugFrame)this).EvaluateTypedAsync(expression);
        return result.UndefinedName ? ContextError("<Expression not defined in context>") : result;
    }

    private static Debugging.DebugEvalResult ContextError(string message)
        => new(false, message, "Empty", false, new Debugging.DebugNode(string.Empty, message, "Empty"));

    // The 1-based source line this activation is currently at (set at each pause-gate) — its line in the Call Stack.
    private int currentLine;

    // Set Next Statement (P7b) — TOP-LEVEL-BODY granularity only. `_bodyStmts` is this frame's procedure body's
    // top-level statements (set by ExecuteProcedureBody); `_setNextTargetPc` is a pending pc repoint the loop applies
    // after its gate, or after a Stop or Debug.Assert that paused inside its own statement; `_suspendedAtTopLevel` is true only while paused AT the top-level gate (false at a nested
    // If/For/Do block gate), so a move is refused when paused inside a nested construct.
    private VB6Parser.BlockStmtContext[]? _bodyStmts;
    private Dictionary<string, int>? bodyLabels;
    private int gosubDepth;
    // How many GoSubs may be pending before Error 28 (#4726). A count, not the stack probe alone, for two reasons: the
    // procedure's own handler traps that 28 (measured) and runs where the GoSub stood, so it needs stack left; and under
    // a debugger's time slice the probe can't see async depth, as for MaxCallDepth. Measured on Windows x64, Debug: with
    // the probe alone a thread reaches 2,770 nested passes on 8 MiB and 290 on 1 MiB, and the handler then has no stack.
    // At 2,000 it ran on 8 MiB, the stack the interpreter has on macOS (its main thread: 8,372,224 bytes, measured on
    // macOS 27.2); Windows and Linux give it 64 MiB. VB6 p-code reached 252,154: a depth divergence, in interpreter-gaps.
    internal const int MaxGoSubDepth = 2_000;
    // Where a GoTo from outside a construct to a head on its closing line goes, by name (#2529), for this body.
    private Dictionary<string, (int Pc, ParserRuleContext? Construct)>? closingTargets;
    // A Do ... Loop While that a GoTo to its Loop line entered: it tests its condition before running its body (#2529).
    private ParserRuleContext? enterAtTest;
    private int? _setNextTargetPc;
    private bool _suspendedAtTopLevel;

    // Names Dim'd in THIS activation. VB6 allocates a local ONCE per proc call; re-executing its Dim (e.g. a Dim
    // inside a loop) is a no-op — the variable keeps its value, it is NOT reset (oracle: Dim total in a 1..3 loop
    // that does `total = total + i` → 1,3,6, not 1,2,3). Case-insensitive, like VB6 identifiers.
    private HashSet<string>? declaredLocalNames;
    private HashSet<string> declaredLocals => declaredLocalNames ??= new(StringComparer.OrdinalIgnoreCase);

    // The local names in declaredLocals that are Consts, which a typed-array return's check reads as typed (#986).
    private HashSet<string>? localConstantNames;
    private HashSet<string> localConsts => localConstantNames ??= new(StringComparer.OrdinalIgnoreCase);

    // This activation's call depth, CAPTURED when it was pushed onto the activation stack (1 = outermost procedure;
    // 0 = module top-level code, which never runs through RunProcedure). Captured — NOT the live ActivationStack.Count
    // — so an unrelated re-entrant event frame (one frozen while paused, or one that starts mid-step) can't inflate
    // this frame's depth and desync Step Over/Out. Set by RunProcedure at push time (SetFrameDepth).
    private int frameDepth;

    /// <summary>Records this activation's call depth at push time. Called by <c>BasicInterpreter.RunProcedure</c>
    /// immediately after adding this executor to the activation stack.</summary>
    internal void SetFrameDepth(int depth) => frameDepth = depth;

    /// <summary>This activation's captured call depth (1 = outermost procedure; 0 = module top-level). Read by the
    /// controller at the gate for Step Over/Out. Per-frame (not the live stack size), so it is immune to overlapping
    /// re-entrant event frames on the activation stack.</summary>
    int Debugging.IDebugFrame.Depth => frameDepth;

    /// <summary>The Call Stack — this (paused) activation first, then its callers. Anchored at THIS frame's position
    /// in the activation stack, NOT the global top: a newcomer event frozen while paused is pushed ABOVE us and must
    /// not masquerade as the current frame (nor push the real paused frame down the list). Falls back to just this
    /// frame for a break in module top-level code, which isn't on the activation stack.</summary>
    IReadOnlyList<Debugging.CallStackFrame> Debugging.IDebugFrame.GetCallStack()
    {
        var stack = interpreter.ActivationStack;
        int idx = -1;
        for (int i = stack.Count - 1; i >= 0; i--)
            if (ReferenceEquals(stack[i], this)) { idx = i; break; }
        if (idx < 0)
            return new[] { ToCallStackFrame() };   // module top-level break — not on the activation stack
        var frames = new List<Debugging.CallStackFrame>(idx + 1);
        for (int i = idx; i >= 0; i--)
            frames.Add(stack[i].ToCallStackFrame());
        return frames;
    }

    // This activation as a Call Stack row: a Sub/Function uses its own name; a proc-less frame (module top-level)
    // uses the module name. Called on peer StatementExecutors from GetCallStack.
    internal Debugging.CallStackFrame ToCallStackFrame()
        => new((DeferredCompileFrame ? ContextProcedure : procName) ?? currentModule.Name, currentModule.Name, currentLine);

    /// <summary>Set Next Statement (P7b) — repoint execution to <paramref name="line"/>, TOP-LEVEL-BODY granularity
    /// only. Returns false (refused) when this frame isn't paused at a top-level statement (e.g. inside a nested
    /// If/For/Do block), or the target line isn't a top-level statement of this procedure (nested, blank, End Sub, an
    /// Attribute line, or elsewhere). On success the pending repoint is applied by <c>ExecuteProcedureBody</c>'s loop when the walk
    /// resumes; the next Step/Continue executes from there.</summary>
    bool Debugging.IDebugFrame.SetNextStatement(int line)
    {
        if (!_suspendedAtTopLevel || _bodyStmts is null)
            return false;
        for (int i = 0; i < _bodyStmts.Length; i++)
            if (_bodyStmts[i].Start.Line == line && _bodyStmts[i].attributeStmt() == null)
            {
                _setNextTargetPc = i;
                currentLine = line;   // the Call Stack + the moved arrow reflect the new next-statement line
                return true;
            }
        return false;
    }

    // Format an Immediate result the VB6 way where it's cheap: strings verbatim, True/False, numbers; Nothing/Empty/
    // Null explicitly; objects/arrays/UDTs/controls by their type name (VB6 `?obj` without a default property is an
    // error, so a type name is a sane, non-crashing approximation rather than the raw CLR type).
    /// <summary>
    /// What <c>? x</c> prints for an object: its default member, as Print does everywhere. Reading a class's is a call
    /// into the program, refused here as D15 refuses <c>? obj.Prop</c>; one with none is 438, and Err is its Number
    /// (ObjectAsValue). The Print path reads control defaults separately.
    /// </summary>
    private static Vb6Value ImmediateValue(Vb6Value v) => v.Value switch
    {
        VbObject obj when obj.ClassDef.PrePass.DeclaresDefaultMember => throw new Debugging.ImmediateEvalException(
            "Reading an object's default member calls into the program, which is not available in the Immediate window."),
        VbObject or VbErr or VbApp or VbScreen or VbForms or ControlFont => ObjectAsValue.Scalar(v, null),
        _ => v,
    };

    /// <summary>
    /// The output list of a <c>?</c> line with more than one item, or separators, as <c>Debug.Print</c> would read it;
    /// null for a single expression, which <see cref="Debugging.IDebugFrame.EvaluateAsync"/> evaluates itself.
    /// <para>
    /// A <c>?</c> line is Print to the Immediate window: the VB6 IDE prints <c>? 5</c> as <c> 5 </c>, and <c>? 1; "a"; 2</c>
    /// as <c> 1 a 2 </c>, exactly as <c>Debug.Print</c> prints them (measured, #1386).
    /// </para>
    /// </summary>
    private IList<IParseTree>? PrintListOf(string expr)
    {
        if (interpreter.TryParseStatement("Debug.Print " + expr) is not { } statement
            || FirstOfType<VB6Parser.ICS_B_MemberProcedureCallContext>(statement) is not { } call)
            return null;
        var children = call.outputList() is { } output ? output.children : call.argsCall()?.children;
        var items = children?.Count(c => c is VB6Parser.ArgCallContext or VB6Parser.OutputList_ExpressionContext) ?? 0;
        var separated = children?.Any(c => c is ITerminalNode { Symbol.Type: VB6Parser.SEMICOLON or VB6Parser.COMMA }) ?? false;
        return items > 1 || separated ? children : null;
    }

    private static T? FirstOfType<T>(IParseTree tree) where T : class, IParseTree
    {
        if (tree is T found)
            return found;
        for (var i = 0; i < tree.ChildCount; i++)
            if (FirstOfType<T>(tree.GetChild(i)) is { } inChild)
                return inChild;
        return null;
    }

    /// <summary>Prints an output list as text, from column 1, without the line break it ends with.</summary>
    private async Task<string> PrintToText(IList<IParseTree> list)
    {
        var target = new TextTarget();
        stmtFrames.Push(new List<Vb6Value>());
        try { await PrintList(list, target, _ => { }); }
        catch (Exception ex) when (interpreter.MarkUnimplementedFault(ex)) { throw; }
        finally { await interpreter.FlushFrame(stmtFrames.Pop()); }
        var text = target.Text;
        return (text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2] : text).Replace("\r\n", "\n");
    }

    private sealed class TextTarget : VbPrint.ITarget
    {
        private readonly System.Text.StringBuilder text = new();
        public int Column { get; private set; }
        public string Text => text.ToString();

        public void Write(string written)
        {
            Column = VbPrint.ColumnAfter(Column, written);
            text.Append(written);
        }
    }

    // A value Print formats itself. An object, an array and a UDT keep the name FormatEvalResult gives them.
    private static bool IsPrintable(Vb6Value v) =>
        v.Type != Vb6Value.ValueType.Object && v.Value is not (VbUdt or Avalonia.Controls.Control or ICSharpProxy) && !v.Type.IsArray;

    private static string FormatEvalResult(Vb6Value v)
    {
        if (v.Type == Vb6Value.ValueType.Null) return "Null";
        if (v.Type == Vb6Value.ValueType.EmptyVariant) return "Empty";
        if (v.Type == Vb6Value.ValueType.Object) return v.Value is VbObject o ? o.ClassName : "Nothing";
        if (v.Value is VbUdt || v.Type.IsArray || v.Value is Avalonia.Controls.Control || v.Value is ICSharpProxy)
            return VB6BuiltIns.DebugTypeName(v);
        return VBDebugConsole.Format(v);
    }

    // The value in full, for "Break When Value Changes": its display rounds a Single or Double to VB6's 7 or 15
    // significant digits, so comparing displays would miss a change below them. Null where the display is already
    // the whole value.
    private static string? ChangeKeyOf(Vb6Value v)
    {
        var full = v.Value switch
        {
            double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            float f => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            decimal m => m.ToString(System.Globalization.CultureInfo.InvariantCulture),
            VbDate dt => dt.Serial.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            _ => null,
        };
        return full is null ? null : v.Type + ":" + full;
    }

    private static string FlattenError(string message) => message.Replace("\r", " ").Replace("\n", " ").Trim();

    // Strip an Immediate print prefix: "?" / "Print " / "Debug.Print " (case-insensitive). A bare expression is
    // evaluated as-is (so `count` and `?count` both print the value).
    private static string StripImmediatePrefix(string input)
    {
        string s = input.TrimStart();
        if (s.StartsWith("?", StringComparison.Ordinal))
            return s.Substring(1).TrimStart();
        if (s.StartsWith("Debug.Print ", StringComparison.OrdinalIgnoreCase))
            return s.Substring("Debug.Print ".Length);
        if (s.StartsWith("Print ", StringComparison.OrdinalIgnoreCase))
            return s.Substring("Print ".Length);
        return s;
    }

    // The debugger's gate. A pause or a time slice there gives up the thread, which the pump has to be told of, or it would
    // take the suspended handler for one still running and start the next event inside it (#766).
    // A breakpoint is on the first statement of its line, so what comes after a colon there doesn't pause for it. A step stops on
    // each (measured, #8254).
    private ValueTask DebugGate(Debugging.IDebugGate dbg, IToken? start = null)
    {
        var gate = interpreter.ObserveDebugGate(dbg.HasBreakpoint(currentLine, currentModule.Name) && start is not null && FollowsAStatement(start)
            ? dbg.OnFollowingStatementAsync(currentLine, currentModule.Name, this)
            : dbg.OnStatementAsync(currentLine, currentModule.Name, this));
        return interpreter.Events is { } events ? events.WhileSuspended(gate) : gate;
    }

    // Whether anything but a label or a line number comes before it on its line. A name and a colon are a label, unless the name is a
    // statement by itself.
    private static bool FollowsAStatement(IToken start)
    {
        if (start.Column <= 0)
            return false;
        var before = start.InputStream.GetText(Antlr4.Runtime.Misc.Interval.Of(start.StartIndex - start.Column, start.StartIndex - 1)).Trim();
        if (before.Length == 0 || before.TrimEnd(':').TrimEnd().All(char.IsAsciiDigit))
            return false;
        var name = before[..^1].TrimEnd();
        return before[^1] != ':' || !name.All(c => char.IsLetterOrDigit(c) || c == '_')
            || name.ToUpperInvariant() is "BEEP" or "CLOSE" or "DO" or "ELSE" or "END" or "LOOP" or "NEXT" or "RANDOMIZE" or "RESET"
                or "RESUME" or "RETURN" or "STOP" or "WEND";
    }

    // F8 skips Dim/Static/Const (#4326, where-step-into-stops-around-dim-static-const-and-redim oracle).
    // Over/Out were not measured; they use the same non-statement positions. Run To Cursor and existing
    // breakpoints retain today's unmeasured behaviour, as does Set Next Statement onto a declaration.
    private ValueTask DeclarationGate(Debugging.IDebugGate dbg)
    {
        var gate = interpreter.ObserveDebugGate(dbg.OnDeclarationAsync(currentLine, currentModule.Name, this));
        return interpreter.Events is { } events ? events.WhileSuspended(gate) : gate;
    }

    internal ValueTask PauseAtModalWait(Debugging.IDebugGate dbg)
    {
        // Show is already executing, so Set Next Statement cannot repoint its suspended call.
        _suspendedAtTopLevel = false;
        var gate = interpreter.ObserveDebugGate(dbg.OnModalPauseAsync(currentLine, currentModule.Name, this));
        return interpreter.Events is { } events ? events.WhileSuspended(gate) : gate;
    }

    // The gate at a line that closes a block or divides it, such as Next, Loop, Else and End If, and at a Do While that is asked
    // again. VB6 stops on each of them, for a step and for a breakpoint alike (measured, #8254). It's also where Ctrl+Break reaches a
    // loop with nothing in it, which has no statement of its own (#8263).
    private ValueTask LineGate(IToken start)
    {
        if (interpreter.DebugController is not { } dbg || interpreter.RunningDeclarations)
            return ValueTask.CompletedTask;
        currentLine = start.Line;
        _suspendedAtTopLevel = false;   // inside a construct, so Set Next Statement is refused
        return DebugGate(dbg, start);
    }

    private ValueTask LineGate(ITerminalNode keyword) => LineGate(keyword.Symbol);

    // The Loop or Wend that ends a turn. Where the whole loop is on one line it's no stop of its own, as a Next still is (measured).
    // With no body it's one all the same, or nothing could pause that loop.
    private ValueTask LoopGate(ParserRuleContext loop, VB6Parser.BlockContext? body, ITerminalNode closer) =>
        body is not null && loop.Start.Line == closer.Symbol.Line ? ValueTask.CompletedTask : LineGate(closer);

    public override async Task<ControlFlow> VisitBlock(VB6Parser.BlockContext context)
    {
        var stmts = context.blockStmt();
        var retry = false;
        for (var i = ResumeIndex(context); i < stmts.Length; i++)
        {
            var stmt = stmts[i];
            // Debugger pause-gate (before the temp-frame push, so a suspended break / reset never parks a
            // half-open frame). Null controller ⇒ skipped entirely (zero overhead headless/tests).
            currentLine = stmt.Start.Line;   // track for the Call Stack (this frame's current line)
            // A handler the last statement raised finishes before this one starts (#766).
            if (interpreter.Events is { } events)
                await events.WaitForRaised();
            // After End nothing more runs, with or without a debugger (#775). Ahead of the debugger's gate, so a
            // breakpoint on a statement that would run after End is never hit.
            if (interpreter.Ending)
                throw new Debugging.StopExecutionSignal();
            // An Attribute line is metadata, so the debugger never stops on one, nested or not (see VisitAttributeStmt).
            // Nor again on a statement a halt is retrying: its break has just been resumed, and a step armed there runs it.
            if (!retry && !ReentersStatement && interpreter.DebugController is { } dbg && stmt.attributeStmt() == null && !interpreter.RunningDeclarations)
            {
                _suspendedAtTopLevel = false;   // a pause here is inside a nested block — Set Next Statement is refused
                await (stmt.variableStmt() != null || stmt.constStmt() != null
                    ? DeclarationGate(dbg) : DebugGate(dbg, stmt.Start));
            }
            retry = false;
            erlLine = stmt.Start.Line;

            ControlFlow ret;
            try
            {
                // A statement-temporary frame brackets each statement (Phase 4.2b): function-call results and `New`
                // objects adopted during the statement are released here, so a discarded object terminates at
                // statement end. Pop before flush so a Terminate the flush triggers can't re-enter this frame. In a
                // finally so it drains on the error/Resume-Next path too.
                stmtFrames.Push(new List<Vb6Value>());
                try
                {
                    ret = await VisitResuming(stmt);
                }
                catch (Exception ex) when (interpreter.MarkUnimplementedFault(ex)) { throw; }
                finally
                {
                    await interpreter.FlushFrame(stmtFrames.Pop());
                }
            }
            catch (Exception ex) when (Locate(ex, stmt)) { throw; }
            catch (VBCompileErrorException ex) when (CompileHaltsHere())
            {
                _suspendedAtTopLevel = false;
                if (!await HaltOnCompileError(ex, stmt.Start.Line))
                    throw;
                retry = true;
                i--;
                continue;
            }
            catch (GoToSignal g) when (LabelsIn(context).ContainsKey(g.Label))
            {
                // A GoTo to a label of this block, from here or from a block inside it: on to that statement (#8047).
                i = LabelsIn(context)[g.Label] - 1;
                continue;
            }
            catch (GoToSignal g) when (ClosingLabelsOf(OwnerOf(context)).Contains(g.Label))
            {
                // A GoTo to a head on the line that closes this block's construct, or opens its next part: the block
                // ends here as if it had run to its end (#2529).
                break;
            }
            catch (VBRunTimeException ex) when (ResumesNext)
            {
                // On Error Resume Next: a runtime error unwinds the C# stack to the innermost enclosing block;
                // record it in the global Err and continue with the next statement. Only VBRunTimeException is
                // trapped — engine-limit NotImplementedExceptions propagate as real gaps. This per-block trap
                // gives correct nested-block and cross-procedure semantics for free.
                CaptureError(ex);
                continue;
            }
            catch (VBRunTimeException ex) when (HaltsHere(ex))
            {
                _suspendedAtTopLevel = false;
                if (!await Halt(ex, stmt.Start.Line))
                    throw;
                retry = true;
                i--;
                continue;
            }
            catch (VBRunTimeException ex) when (TrapsWithLabel)
            {
                await RecordResume(ex, new BlockResumeFrame(context, i));
                var owner = OwnerOf(context);
                if (!IsConstruct(owner!))
                    await RecordResume(ex, new UnsupportedResumeFrame(owner?.GetType().Name ?? "<none>"));
                throw;
            }

            if (ret != ControlFlow.Nothing)
                return ret;
        }

        // And at the end of the block, so a loop's condition, read next, sees what a handler its last statement raised
        // has set: `Do: Text1.Text = "x": Loop Until done`, with Text1_Change setting done (#766).
        if (interpreter.Events is { } raised)
            await raised.WaitForRaised();
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitAppActivateStmt(VB6Parser.AppActivateStmtContext context)
    {
        throw new NotImplementedException("AppActivate not implemented");
    }

    // An Attribute line inside a procedure (VB_UserMemId, VB_Description, VB_ProcData, VB_HelpID, VB_MemberFlags) is
    // metadata about the procedure, not a statement, and running it does nothing. It threw "Attribute not
    // implemented", so calling any procedure that carried one stopped the run (#832). Measured: a Function with
    // VB_UserMemId = 0 returns its value, a Property Get with VB_Description and VB_ProcData lines and its Let both
    // work, and so does a Function with VB_Description, VB_HelpID and VB_MemberFlags.
    //
    // The debugger treats the line as it treats a blank one. A step never stops on it: ExecuteProcedureBody, which also
    // runs a module's declarations where `Attribute Name.VB_VarDescription` follows a Public variable, and VisitBlock,
    // for one nested in a block, both skip it. Set Next Statement onto it is refused. A breakpoint or Run To Cursor on
    // it is accepted and never reached, as on a blank or comment line, because neither checks its line. VB6's code
    // window hides these lines, so none of that can be asked of it there. HexIDE's shows them, read-only and folded
    // into the line each run describes, and refuses a breakpoint on one (#273).
    public override Task<ControlFlow> VisitAttributeStmt(VB6Parser.AttributeStmtContext context) =>
        Task.FromResult(ControlFlow.Nothing);

    public override async Task<ControlFlow> VisitBeepStmt(VB6Parser.BeepStmtContext context)
    {
        // VB6 sounds the system bell. This used to be a flat no-op justified as a cross-platform limit, which
        // measurement did not support: `Console.Beep()` is attributed UnsupportedOSPlatform for android, browser,
        // ios and tvos only — every desktop platform HexIDE ships to is fine. (It is the frequency/duration
        // OVERLOAD that is Windows-only. VB6's Beep takes no arguments, so we never need it.)
        //
        // The platform guard is FORWARD-LOOKING, not currently required, and that is worth stating precisely
        // because the obvious guess is wrong. Measured both ways: CA1416 does NOT fire for this call in a plain
        // net10.0 library (HexIDE.Runtime's target when measured); it fires only when the project itself
        // targets browser, where it is an ERROR under TreatWarningsAsErrors. So the guard costs nothing now and
        // is what keeps this compiling if the Browser aspiration ever multi-targets the runtime. It also spares
        // WASM an exception per call. The analyzer recognises this guard form; the bare call it does not.
        //
        // Audible on Windows (Win32 Beep, 800 Hz for 200 ms). On Linux and macOS this resolves to the terminal
        // bell, so it sounds from a terminal launch and is silent from a desktop launcher. Silent is an acceptable
        // outcome here; it withholds a sound rather than misleading anyone, which is why this is safe to degrade
        // where a file-writing statement would not be.
        //
        // It BLOCKS for that 200 ms on the interpreter's thread, which is faithful — VB6 blocks too — but means
        // `For i = 1 To 100: Beep: Next` stops the world for twenty seconds. Recorded so that is recognised as
        // fidelity rather than filed as a hang.
        try
        {
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                Console.Beep();
        }
        catch (Exception)
        {
            // Fail-safe, deliberately broad: a missing audio device, a locked-down container or a redirected
            // console must not take a user's program down over a bell. Every failure here degrades to silence,
            // which is what a muted speaker gives anyway — and VB6 raises no error for an inaudible Beep either.
        }
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitChDirStmt(VB6Parser.ChDirStmtContext context)
    {
        // VB6 coerces the arg to a String path (a number → its text form), then changes directory; any failure
        // (bad/empty/nonexistent path, incl. a coerced number that isn't a real path) is Path Not Found (76) —
        // oracle-verified: valid→ok, bad→76, `ChDir 5`→76, `ChDir ""`→76. (VB6 changes the current dir without
        // changing the default drive; the folder on the current drive is shared with Open, measured in #6424.)
        var path = await ReadFileStatementPath(context.valueStmt());
        try { interpreter.BuiltIns.Files.ChangeDirectory(path); }
        catch (Exception ex) when (ex is System.IO.DirectoryNotFoundException or System.IO.FileNotFoundException or ArgumentException or System.IO.IOException)
        { throw new VBRunTimeException(context, VBStandardError.PathNotFound); }
        // The program's files resolve a relative path here when this is the current drive (#1145, #6424).

        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitChDriveStmt(VB6Parser.ChDriveStmtContext context)
    {
        // VB6 ChDrive uses the FIRST character of the (string-coerced) arg as the drive letter. Oracle-verified:
        // `ChDrive ""`→no-op, `ChDrive "C"`→ok, a non-drive-letter first char (e.g. `ChDrive 5`→'5')→Invalid
        // Procedure Call (5), a valid letter whose drive is unavailable (`ChDrive "Q"`)→Device Unavailable (68).
        // (The old code stored the bare arg as a relative path — always broke.)
        var s = await ReadFileStatementPath(context.valueStmt());
        if (s.Length == 0)
            return ControlFlow.Nothing;                         // no-op, not an error
        var c = char.ToUpperInvariant(s[0]);
        if (c < 'A' || c > 'Z')
            throw new VBRunTimeException(context, VBStandardError.InvalidProcedureCall);   // Error 5
        if (!interpreter.BuiltIns.Files.TryChangeDrive(c))
            throw new VBRunTimeException(context, VBStandardError.DeviceUnavailable);      // Error 68
        return ControlFlow.Nothing;
    }

    // `Close` with no number closes every open file, and `Close #f` one that isn't open is no error (measured, #1145).
    public override async Task<ControlFlow> VisitCloseStmt(VB6Parser.CloseStmtContext context)
    {
        var numbers = context.fileNumber();
        if (numbers.Length == 0)
            interpreter.BuiltIns.Files.CloseAll();
        foreach (var number in numbers)
            interpreter.BuiltIns.Files.Close(await FileNumber(number));
        return ControlFlow.Nothing;
    }

    /// <summary>A file number, <c>#f</c> or an expression, as <see cref="ExpressionExecutor.FileNumber"/> reads it.</summary>
    private Task<int> FileNumber(VB6Parser.FileNumberContext fileNumber) => expressionExecutor.FileNumber(fileNumber);

    /// <summary>
    /// Why <c>name(1) = x</c> can't be stored where no variable has the name. VB6 takes a name that nothing declares for a
    /// call, and refuses it with or without Option Explicit (measured, #8527).
    /// </summary>
    private Exception NoSuchArray(string name, Antlr4.Runtime.ParserRuleContext context) => ClaimedByAnother(name)
        ? new VBRunTimeException(context, VBStandardError.ObjectRequired, "Variable " + name + " is not declared")
        : new VBSubOrFunctionNotDefinedException(name);

    /// <summary>Whether <paramref name="name"/>, which is no variable, is something else the program or VB6 declares.</summary>
    private bool ClaimedByAnother(string name) =>
        interpreter.TryResolveProcedure(name, currentModule, out _, out _)
        || interpreter.TryResolveProperty(name, currentModule, out _, out _)
        || interpreter.TryResolveQualifier(name, currentModule, out _)
        || FormMembers.TryBare(interpreter.ExecutionContext, currentEnv, name, out _, out _)
        || interpreter.UnclaimedLibraryObject(name) is not null || interpreter.GlobalMember(name) is not null
        || VbIntrinsicNames.IsIntrinsic(name) || VbIntrinsicNames.IsBuiltInObject(name);

    /// <summary>A variable a statement stores into, as a Let stores into it: created where Option Explicit allows.</summary>
    private async Task StoreVariable(string name, Vb6Value value)
    {
        if (!interpreter.TryReadNow(currentEnv, name, out var found, out var old, out var need))
            (found, old) = await interpreter.ReadVariableAfter(currentEnv, name, need!);
        if (!found)
        {
            if (currentModule.PrePass.RequireVariableDefinitions)
                throw new VBVariableNotDefinedException(name);
            AllocImplicitVariant(name);
        }
        ModuleExecutionContext.RefuseLockedArrayStore(old, null);
        interpreter.ExecutionContext.TryUpdateVariable(currentEnv, name, interpreter.CopyForStore(value));
        await interpreter.ReleaseRef(old);
    }

    internal HashSet<VB6Parser.ConstStmtContext> ConstantsEvaluatedAhead { get; init; } = new();

    public override async Task<ControlFlow> VisitConstStmt(VB6Parser.ConstStmtContext context)
    {
        if (ownedSlots is null && ConstantsEvaluatedAhead.Contains(context))
            return ControlFlow.Nothing;
        // Module-level const names are hoisted by PrePass so a Sub declared after the Const can see them; here we evaluate
        // the initializer and fill the slot. The slot is marked a constant, so any other store into it is refused (#1003).
        foreach (var sub in context.constSubStmt())
        {
            // Inside a procedure the Const was declared at entry (HoistDeclaredLocals), so the statement has nothing
            // left to do when execution reaches it.
            if (ownedSlots != null)
            {
                await DeclareLocalConst(sub);
                continue;
            }

            var name = sub.ambiguousIdentifier().CachedText();
            // What the value reads is checked against VB6's rules for a constant expression first (measured).
            await ModuleLevelBounds.CheckConst(interpreter, currentModule, currentEnv, sub);
            var value = AsDeclared(sub, await expressionExecutor.EvaluateValueFast(sub.valueStmt()));
            // At module level the name was hoisted by the pre-pass, so this fills that slot.
            if (!interpreter.ExecutionContext.TryUpdateVariable(currentEnv, name, value, fillingConstant: true))
            {
                interpreter.ExecutionContext.AllocVariable(currentEnv, name, value);
                if (currentEnv.TryGetVariableLocation(name, out var constant))
                {
                    interpreter.ExecutionContext.State.MarkConstant(constant);
                    if (PrePass.IsVariantConst(sub))
                        interpreter.ExecutionContext.State.MarkVariant(constant);
                }
            }
        }
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitDateStmt(VB6Parser.DateStmtContext context)
    {
        return context.DOLLAR() is null ? await AssignClock(context.valueStmt()) : await AssignClockText(context.valueStmt(), ClockDate());
    }

    // What `Date$ =` takes: three numbers with one separator, which aren't checked before the right to set the clock is. And
    // `Time$ =`: an hour, with its minute and second or without, checked at once. Measured on SP6, native and p-code (#8790).
    [GeneratedRegex(@"^ *[0-9]{1,2}([-/])[0-9]{1,2}\1[0-9]{1,4} *\z", RegexOptions.CultureInvariant)]
    private static partial Regex ClockDate();

    [GeneratedRegex(@"^ *([01]?[0-9]|2[0-3])(:[0-5]?[0-9]){0,2} *\z", RegexOptions.CultureInvariant)]
    private static partial Regex ClockTime();

    /// <summary><c>Date$ = x</c> and <c>Time$ = x</c>: <paramref name="context"/>'s value is stored in a String, and text of any other form
    /// than theirs is 5, where <c>Date = x</c> raises 13 (#8790).</summary>
    private async Task<ControlFlow> AssignClockText(VB6Parser.ValueStmtContext context, Regex form)
    {
        if (context is VB6Parser.VsLiteralContext literal && literal.literal()?.NOTHING() != null)
            throw new VBCompileErrorException("Invalid use of object");
        var value = await expressionExecutor.EvaluateValueFast(context);
        if (value.Value is VbUdt)
            throw new VBCompileErrorException(VBCompileErrorException.UserDefinedTypeVariantCoercion);
        if (value.Value is VBArray && IsDeclaredArrayVariable(context))
            throw new VBCompileErrorException("Type mismatch");
        if (value.Type == Vb6Value.ValueType.Control && value.Value is Control control)
            VBProps.RefuseIfRemoved(control);
        if (value.Value is VbObject { ClassDef.PrePass.DeclaresDefaultMember: true })
            value = await interpreter.ReadDefaultMemberOnce(value, stmtFrames);
        value = ObjectAsValue.Scalar(value, context);
        value.RefuseOddBytes("Date$ and Time$ assignment");
        var text = (string)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, context).Value!;
        // As AssignClock, this never sets the clock (#4681).
        throw new VBRunTimeException(context, form.IsMatch(text) ? VBStandardError.PermissionDenied : VBStandardError.InvalidProcedureCall);
    }

    private async Task<ControlFlow> AssignClock(VB6Parser.ValueStmtContext context)
    {
        // SP6 native and p-code, #4681/#4733: conversion precedes the clock privilege check.
        var value = await expressionExecutor.EvaluateValueFast(context);
        // #7696: the whole-Type coercion error is a compile error, so On Error cannot trap it here.
        if (value.Value is VbUdt)
            throw new VBCompileErrorException(VBCompileErrorException.UserDefinedTypeVariantCoercion);
        // #7557 / oracle PR #7716: a Form and a Collection both raise 450.
        if (value.Value is VbCollection or VbObject { ClassDef: { Kind: InterpreterModuleKind.Form, PrePass.DeclaresDefaultMember: false } })
            throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        if (value.Type == Vb6Value.ValueType.Object)
        {
            if (value.Value is null)
                throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
            // #7557 / oracle PR #7682: a class with no default raises 438. An object returned by a default raises 13.
            if (value.Value is VbObject { ClassDef: { Kind: InterpreterModuleKind.Class, HostedControl: false, PrePass.DeclaresDefaultMember: false } })
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            if (value.Value is not VbObject { ClassDef.PrePass.DeclaresDefaultMember: true })
                throw new NotImplementedException("Date/Time assignment from this object is not implemented (#7696)");
            value = await interpreter.ReadDefaultMemberOnce(value, stmtFrames);
            if (value.Type != Vb6Value.ValueType.Date && value.Type != Vb6Value.ValueType.String && !value.IsOddByteString)
                throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        }
        // #7682 measured TextBox both ways. #7716 measured the others through Object, and five of them early-bound too.
        // #7696 measured more controls both ways. For controls outside those tables, applying the same rule is reasoned.
        else if (value.Type == Vb6Value.ValueType.Control && value.Value is Control control)
        {
            VBProps.RefuseIfRemoved(control);
            value = ObjectAsValue.Scalar(value, context);
            if (value.Type != Vb6Value.ValueType.Date && value.Type != Vb6Value.ValueType.String && !value.IsOddByteString)
                throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        }
        if (value.Type == Vb6Value.ValueType.Integer || value.Type == Vb6Value.ValueType.Long
            || value.Type == Vb6Value.ValueType.Byte || value.Type == Vb6Value.ValueType.Single
            || value.Type == Vb6Value.ValueType.Double || value.Type == Vb6Value.ValueType.Currency
            || value.Type == Vb6Value.ValueType.Decimal || value.Type == Vb6Value.ValueType.Boolean
            || value.Type == Vb6Value.ValueType.EmptyVariant || value.Type == Vb6Value.ValueType.Error
            || value.Type == Vb6Value.ValueType.Missing || value.Type == Vb6Value.ValueType.AutomationUnsignedLong
            || value.Type == Vb6Value.ValueType.LongLong
            || value.IsNull || value.Value is VBArray)
            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        // #7557 / oracle PR #7716: only complete UTF-16 code units take part in clock conversion.
        value = value.WholeCharacters();
        if (value.Type != Vb6Value.ValueType.Date && value.Type != Vb6Value.ValueType.String)
            throw new NotImplementedException("Date/Time assignment conversion from this type is not implemented (#7696)");
        _ = VB6BuiltIns.CDate(value);
        // Deliberate divergence (#4681): never change the host clock, even elevated, where VB6 would set it. The maintainer's
        // decision (2026-11-24): no opt-in without a serious use case; docs/interpreter-gaps.md has the reasons.
        throw new VBRunTimeException(context, VBStandardError.PermissionDenied);
    }

    public override async Task<ControlFlow> VisitDeleteSettingStmt(VB6Parser.DeleteSettingStmtContext context)
    {
        await RunSettingStatement("DeleteSetting", context.valueStmt());
        return ControlFlow.Nothing;
    }

    // SaveSetting and DeleteSetting are statements in the grammar and intrinsics in VB6, which runs `Call SaveSetting(...)` and
    // `VBA.SaveSetting ...` as well (measured, #1562), so each runs as the intrinsic. A named argument, `AppName:="x"`, is
    // placed by the intrinsic's parameter names, as a call's is.
    private async Task RunSettingStatement(string name, IReadOnlyList<VB6Parser.ValueStmtContext> arguments)
    {
        var args = new List<CallArg>(arguments.Count);
        foreach (var argument in arguments)
        {
            if (argument is VB6Parser.VsAssignContext assign)
            {
                var value = assign.valueStmt();
                args.Add(new CallArg(Vb6Value.Missing, null, Name: assign.implicitCallStmt_InStmt().GetText(),
                    Deferred: async () => new CallArg(await expressionExecutor.EvaluateValueFast(value), null)));
                continue;
            }
            if (args.Count > 0 && args[^1].Name is not null)
                throw new VBCompileErrorException("Syntax error");
            args.Add(new CallArg(await expressionExecutor.EvaluateValueFast(argument), null));
        }
        await interpreter.BuiltIns.EvaluateBuiltInFunction(name, await VB6BuiltIns.ArrangeIntrinsicArguments(name, args), currentModule.PrePass.OptionCompareText);
    }

    // The pre-pass collected the module's DefType statements (#169); running one does nothing. Inside a procedure it does not
    // compile (measured).
    public override Task<ControlFlow> VisitDeftypeStmt(VB6Parser.DeftypeStmtContext context) =>
        ownedSlots != null ? throw new VBCompileErrorException("Invalid inside procedure") : Task.FromResult(ControlFlow.Nothing);

    public override async Task<ControlFlow> VisitDoBlockLoop(VB6Parser.DoBlockLoopContext context)
    {
        var block = context.block();   // optional in the grammar — null for an empty body (VB6: Do/Loop with no body)
        while (true)
        {
            var result = block == null ? ControlFlow.Nothing : await Visit(block);
            if (result == ControlFlow.ExitDo)
                return ControlFlow.Nothing;
            if (result != ControlFlow.Nothing && result != ControlFlow.ContinueDo)
                return result;
            await LoopGate(context, block, context.LOOP());
        }
    }

    public override async Task<ControlFlow> VisitDoBlockWhileLoop(VB6Parser.DoBlockWhileLoopContext context)
    {
        var until = context.UNTIL() != null;
        var block = context.block();   // optional in the grammar — null for an empty body
        // Entered by a GoTo to its Loop line, it asks its condition first (#2529).
        var atTest = ReferenceEquals(enterAtTest, context);
        enterAtTest = null;
        while (true)
        {
            if (block != null && !atTest)
            {
                var result = await Visit(block);
                if (result == ControlFlow.ExitDo)
                    return ControlFlow.Nothing;
                if (result == ControlFlow.ContinueDo)
                    continue;
                if (result != ControlFlow.Nothing)
                    return result;
            }

            atTest = false;
            await LoopGate(context, block, context.LOOP());
            // A condition that raised under Resume Next ends the loop: the next statement is the one after Loop.
            if (await ConditionMet(context.valueStmt(), context) is not { } conditionMet)
                return ControlFlow.Nothing;

            if (until && conditionMet)
                return ControlFlow.Nothing;

            if (!until && !conditionMet)
                return ControlFlow.Nothing;
        }
    }

    public override Task<ControlFlow> VisitDoWhileBlockLoop(VB6Parser.DoWhileBlockLoopContext context) =>
        RunDoWhile(context, ResumedBlock(context) is not null);

    private async Task<ControlFlow> RunDoWhile(VB6Parser.DoWhileBlockLoopContext context, bool atBody)
    {
        var until = context.UNTIL() != null;
        Func<Task<ControlFlow>> enterBody = () => RunDoWhile(context, atBody: true);
        while (true)
        {
            // A condition that raised under Resume Next runs the body, and is asked again next time round.
            if (!atBody && await ConditionMet(context.valueStmt(), context, enterBody) is { } conditionMet)
            {
                if (until && conditionMet)
                    return ControlFlow.Nothing;

                if (!until && !conditionMet)
                    return ControlFlow.Nothing;
            }

            atBody = false;
            var block = context.block();   // optional in the grammar — null for an empty body
            var result = block == null ? ControlFlow.Nothing : await Visit(block);
            if (result == ControlFlow.ExitDo)
                return ControlFlow.Nothing;
            if (result != ControlFlow.Nothing && result != ControlFlow.ContinueDo)
                return result;
            await LoopGate(context, block, context.LOOP());
            await LineGate(context.Start);   // where it asks again
        }
    }

    public override Task<ControlFlow> VisitEndStmt(VB6Parser.EndStmtContext context)
        // The program is over: no further statement, no Class_Terminate, no form events (#775).
        => throw interpreter.End();

    private const string VariableRequired = "Variable required - can't assign to this expression";

    /// <summary>
    /// Refuse a statement whose target is a Const or an Enum member, with the message VB6 gives for that statement
    /// (measured, #1003, a Const and an Enum member alike): a For counter, a For Each variable or the target of a Mid
    /// statement is "Variable required - can't assign to this expression", and ReDim or Erase of one is "Expected array".
    /// LSet, Line Input and Input refuse one the same way as Mid. VB6 refuses at compile time; this
    /// raises it as the statement runs, before anything is evaluated. A Let or Set is refused by
    /// <see cref="ModuleExecutionContext.TryUpdateVariable"/>, with "Assignment to constant not permitted".
    /// </summary>
    private void RefuseConstantTarget(string name, string message, ExecutionEnvironment? inScope = null)
    {
        if ((inScope ?? currentEnv).TryGetVariableLocation(name, out var location)
            && (interpreter.ExecutionContext.State.IsConstant(location) || interpreter.ExecutionContext.State.IsReadOnly(location)))
            throw new VBCompileErrorException($"{message} ({name})");
    }

    // ReDim or Erase of a procedure's ParamArray is VB6's compile error "Invalid ParamArray use" (measured, #2462), raised here as
    // the statement runs.
    private void RefuseParamArray(string name, ExecutionEnvironment? inScope = null)
    {
        if ((inScope ?? currentEnv).TryGetVariableLocation(name, out var location) && interpreter.ExecutionContext.State.IsParamArray(location))
            throw new VBCompileErrorException($"Invalid ParamArray use ({name})");
    }

    // `q(2) = 5` and `Set q(2) = o` where q holds neither an array nor an object, once the index is worked out (#8052). A
    // name declared as a scalar type stays VB6's compile error "Expected array", and so do a constant and a Function's own name here.
    private void RefuseIndexOnNoObject(string name, ParserRuleContext context)
    {
        if (!string.Equals(currentEnv.ReturnName, name, StringComparison.OrdinalIgnoreCase)
            && currentEnv.TryGetVariableLocation(name, out var location)
            && !interpreter.ExecutionContext.State.IsConstant(location)
            && (currentEnv.VariantParameters.Contains(name)   // which can share a caller's scalar slot
                || !(interpreter.ExecutionContext.State.DeclaredTypeOf(location) is { } declared && VbNumeric.IsDeclarableScalar(declared)))
            && interpreter.ExecutionContext.TryGetVariable(currentEnv, name, out var held)
            && ExpressionExecutor.IndexError(held) is { } error)
            throw new VBRunTimeException(context, error);
    }

    // ReDim of a name declared a scalar or an object is VB6's compile error "Expected array". One reached through an untyped
    // parameter is 13 as the statement runs, and the caller keeps its value (both measured, #7913). Raised before anything is
    // stored: storing the new array gave the variable its type's zero.
    //
    // Only what's known to be one is refused. VB6 compiles no program with a ReDim of a scalar in it, so a name this can't tell about
    // is left as it was: refusing a ReDim that VB6 runs would be the worse mistake.
    private void RefuseScalar(ParserRuleContext context, string name, ExecutionEnvironment? inScope = null)
    {
        var scope = inScope ?? currentEnv;
        var state = interpreter.ExecutionContext.State;
        if (!interpreter.ExecutionContext.TryInspectVariable(scope, name, out var value) || value.Type.IsArray
            || !scope.TryGetVariableLocation(name, out var location))
            return;
        // A Function's own name sizes the array it returns. One of an Enum or a Type starts as one of them does.
        if (ArrayReturn && name.Equals(procName, StringComparison.OrdinalIgnoreCase))
            return;
        var untyped = scope.VariantParameters.Contains(name);
        // An As Object parameter is read as a Variant is, and isn't one.
        var known = scope.ObjectParameters.Contains(name)
            || !state.IsVariant(location) && !state.IsDeclaredArray(location)
                // A number's slot, a String's and an Enum's carry their type, and a class's the class.
                && (state.DeclaredTypeOf(location) is { IsArray: false }
                    || state.DeclaredViewOf(location) is not null
                    // A Type's is known by what it holds, and so is a class parameter's. An untyped one stands for a slot that may be anything's.
                    || !untyped && (value.Type == Vb6Value.ValueType.UserDefinedType
                        || value.Type == Vb6Value.ValueType.Object && scope.Parameters.Contains(name)));
        if (!known)
            return;
        if (untyped && !scope.ObjectParameters.Contains(name))
            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        throw new VBCompileErrorException($"Expected array ({name})");
    }

    // The same of a Type's field, `ReDim u.l(3)` with `l As Long` (measured, #7913). A Variant field is #7926.
    private static void RefuseScalarField(VB6Parser.ImplicitCallStmt_InStmtContext target, UdtFieldRef field)
    {
        if (field.Bag.TryInspect(field.Name, out var held) && !held.Type.IsArray && !field.IsVariant)
            throw new VBCompileErrorException($"Expected array ({target.GetText()})");
    }

    public override async Task<ControlFlow> VisitEraseStmt(VB6Parser.EraseStmtContext context)
    {
        // `Erase a[, b, ...]` — a DYNAMIC array is freed (undimensioned: later LBound/UBound/index → Err 9), a FIXED
        // array keeps its bounds with every element reset to default. Both mutate the array in place (oracle-verified).
        // They go from last to first, and each index is worked out when its turn comes (measured, #9018).
        var targets = context.valueStmt();
        for (var at = targets.Length - 1; at >= 0; at--)
        {
            var vs = targets[at];
            // `a`, `a%`, `a()` and `a%()` are all the array a, and so is `Module1.a` (measured, #8817, #8819).
            var whole = vs is VB6Parser.VsICSContext named ? WholeVariable(named.implicitCallStmt_InStmt()) : null;
            var name = whole?.Name ?? vs.GetText();
            var holder = whole?.Scope ?? currentEnv;
            var isInScope = ReferenceEquals(holder, currentEnv);
            if (isInScope)
            {
                RefuseConstantTarget(name, "Expected array");
                RefuseParamArray(name);
            }
            Vb6Value v;
            if (whole is null && vs is VB6Parser.VsICSContext field && await UdtArrayField(field.implicitCallStmt_InStmt()) is { } arrayField)
            {
                v = arrayField.Read();
                RefuseEmptyIndex(vs, arrayField.IsVariant, context);
            }
            else if (await IsArrayThroughObject(vs))
                continue;
            // `Erase w(1)` and `Erase p(0)`: the array that a Variant element holds (measured, #9018).
            else if (whole is null && HasAnIndexLast(vs))
            {
                var held = await expressionExecutor.ResolveByRef(vs);
                RefuseEmptyIndex(vs, true, context);
                v = held.Ref is ArrayElementRef element ? element.Read() : held.Value;
                if (!v.Type.IsArray && held.Ref is null or { IsVariant: true })
                    throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
                // What a call gives is a copy, `Erase Items(1)` with a Collection's too, and nothing is left of it (measured).
                if (held.Ref is null)
                    continue;
            }
            // Looked at, not read: a read would make the object of a name declared As New.
            else if (!interpreter.ExecutionContext.TryInspectVariable(holder, name, out v))
                throw new VBRunTimeException(context, VBStandardError.ObjectRequired, "Variable " + name + " is not declared");
            else
                RefuseEmptyIndex(vs, v.Type.IsArray && holder.TryGetVariableLocation(name, out var own) && !interpreter.ExecutionContext.State.IsDeclaredArray(own), context);
            if (whole?.Hint is { } hint && holder.TryGetVariableLocation(name, out var hinted))
                expressionExecutor.RefuseMismatchedVariableCharacter(hinted, v, hint);
            if (!v.Type.IsArray || v.Value is not VBArray arr)
            {
                // A Variant that holds no array is 13 (measured, #7913). An As Object parameter is read as one, and isn't one.
                if (!(isInScope && currentEnv.ObjectParameters.Contains(name)) && (isInScope && currentEnv.VariantParameters.Contains(name)
                    || holder.TryGetVariableLocation(name, out var location) && interpreter.ExecutionContext.State.IsVariant(location)))
                    throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
                throw new VBCompileErrorException($"Expected array ({name})");
            }
            // An array one of whose elements a running call or a With holds is locked (measured, #1455, #7944). A fixed one is only while
            // a For Each walks it: a call's parameter and a With see its elements cleared.
            if (arr.IsDynamic ? arr.IsLocked : arr.LockCount > arr.ByRefLockCount)
                throw new VBRunTimeException(context, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);
            // The objects go first to last while the array is still there, so a Class_Terminate can read its bounds and the
            // elements after its own. A Variant element is Empty by the time its object goes, and an object's own array is as it
            // was until all of them have (measured, #7929).
            try
            {
                if (arr.ElementType == Vb6Value.ValueType.EmptyVariant)
                {
                    var objects = new List<int[]>();
                    foreach (var (index, value) in arr.EnumerateIndexed())
                        if (value.Value is not (null or string or ValueType))
                            objects.Add(index);
                    foreach (var index in objects)
                    {
                        // A Class_Terminate may have changed a later element, or erased the array itself.
                        if (!arr.IsDefined)
                            break;
                        var held = arr.GetValue(index);
                        arr.SetValue(index, Vb6Value.Variant);
                        await interpreter.ReleaseRef(held);
                    }
                }
                else
                    await interpreter.ReleaseRef(v);
            }
            finally
            {
                // Also where a Class_Terminate raises: the array would keep the objects that have gone.
                if (arr.IsDynamic)
                    arr.Free();
                else
                    arr.ResetElements(null);
            }
        }
        return ControlFlow.Nothing;
    }

    // `v()` with an array that a Variant holds is an index with nothing in it (measured, #9018).
    private static void RefuseEmptyIndex(VB6Parser.ValueStmtContext target, bool heldByAVariant, ParserRuleContext context)
    {
        if (heldByAVariant && LastIndexes(target) is [.., null])
            throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
    }

    // `w(1)`, `t.w(1)` and `w(1)()`, but not `w()`.
    private static bool HasAnIndexLast(VB6Parser.ValueStmtContext value) => LastIndexes(value) is { } indexes && indexes.Any(index => index is not null);

    private static IReadOnlyList<VB6Parser.ArgsCallContext?>? LastIndexes(VB6Parser.ValueStmtContext value) =>
        value is VB6Parser.VsICSContext named && (named.implicitCallStmt_InStmt().iCS_S_ProcedureOrArrayCall()
            ?? named.implicitCallStmt_InStmt().iCS_S_MembersCall()?.iCS_S_MemberCall().LastOrDefault()?.iCS_S_ProcedureOrArrayCall()) is { } call
        ? ExpressionExecutor.ParenGroups(call) : null;

    public override async Task<ControlFlow> VisitErrorStmt(VB6Parser.ErrorStmtContext context)
    {
        // Legacy `Error n` statement: Err.Raise n, except that a negative number is 5 (measured, #8116), and that nothing is left of the error before it
        // (measured, #8869).
        var value = await expressionExecutor.EvaluateScalarFast(context.valueStmt());
        long number;
        try
        {
            number = Convert.ToInt64(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, context).Value, System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (VBRunTimeException e) when (e.Context is null)   // One that isn't a number names the statement.
        {
            throw new VBRunTimeException(context, e.Error);
        }
        interpreter.Err.Clear();
        interpreter.Err.Raise(Math.Max(0, number));
        return ControlFlow.Nothing;   // unreachable — Raise throws
    }

    public override Task<ControlFlow> VisitContinueStmt(VB6Parser.ContinueStmtContext context)
        => throw new VBCompileErrorException("Syntax error");

    public override async Task<ControlFlow> VisitExitStmt(VB6Parser.ExitStmtContext context)
    {
        if (context.EXIT_DO() != null)
            return ControlFlow.ExitDo;
        if (context.EXIT_FOR() != null)
        {
            if (uninitialisedForEach is { } failed)
                for (var owner = context.Parent; owner is not null; owner = owner.Parent)
                {
                    // #7006, p-code: the failed For Each has no loop to exit. An inner For owns its own Exit For.
                    if (ReferenceEquals(owner, failed))
                        throw new VBRunTimeException(context, VBStandardError.ForLoopNotInitialized);
                    if (owner is VB6Parser.ForEachStmtContext or VB6Parser.ForNextStmtContext)
                        break;
                }
            return ControlFlow.ExitFor;
        }
        if (context.EXIT_FUNCTION() != null)
            return ControlFlow.ExitFunction;
        if (context.EXIT_PROPERTY() != null)
            return ControlFlow.ExitProperty;
        if (context.EXIT_SUB() != null)
            return ControlFlow.ExitSub;
        throw new NotImplementedException("Unexpected " + context);
    }

    private void ThrowIfTypeHint(VB6Parser.TypeHintContext? typeHintContext)
    {
        if (typeHintContext != null)
            throw new NotImplementedException("Type hints not supported");
    }

    // A Property Get named as a statement, `PG`, `Call PG` or `PG 5`, in a standard module or a class's own, is VB6's compile
    // error, given here as the statement runs (measured, #977).
    private void RefuseModulePropertyStatement(string name)
    {
        if (interpreter.TryResolveProcedure(name, currentModule, out _, out var procedure)
            && procedure.Declaration is VB6Parser.PropertyGetStmtContext)
            throw new VBCompileErrorException("Invalid use of property");
    }

    // #4741: at run time, PropertyChanged with or without a name never raises WriteProperties.
    private async ValueTask<bool> TryUserControlPropertyChanged(string name, VB6Parser.ArgsCallContext? args)
    {
        if (!currentModule.HostedControl || !name.Equals("PropertyChanged", StringComparison.OrdinalIgnoreCase)
            || args is { ChildCount: not 1 } || args?.argCall(0).valueStmt() is VB6Parser.VsAssignContext
            || interpreter.TryResolveProcedure(name, currentModule, out _, out _))
            return false;

        await expressionExecutor.EvaluateCallArgs(args);
        return true;
    }

    private async ValueTask<Vb6Value> DrawingReceiver(VB6Parser.ImplicitCallStmt_InStmtContext? qualifier) =>
        qualifier is not null
            ? await expressionExecutor.EvaluateValueFast(qualifier)
            : interpreter.ExecutionContext.TryInspectVariable(currentEnv, "Me", out var me) ? me : Vb6Value.Nothing;

    private async Task<Control> DrawingTarget(VB6Parser.ImplicitCallStmt_InStmtContext? qualifier, string method) =>
        await DrawingTarget(await DrawingReceiver(qualifier), method);

    private async Task<Control> DrawingTarget(Vb6Value target, string method)
    {
        if (target.Value is VbPrinter)
            throw VbPrinter.Refused(method);
        RefuseMdiFormStatement(target, method);
        if (target.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form } form)
            return await interpreter.Loading(() => form.BuiltInMembersFor(method)!);
        if (target.Value is VbObject { ClassDef.HostedControl: true, UserControlHost: { } own })
            return own;
        if (target.Value is VBUserControl.RootObject root)
            return root.Owner;
        if (target.Value is VBUserControl)
            throw RuntimeDrawing.Refused(method + " on a UserControl from outside it");
        if (target.Value is Control control)
            return control;
        throw new VBCompileErrorException("Method not valid without suitable object");
    }

    // Through an Object, a Variant or a Control, VB6 reads the arguments first and then asks the object for the method (measured,
    // pens-dashes-hatches-and-arcs-pixel-by-pixel.md).
    private async Task<Control> LateDrawingTarget(Vb6Value target, string method)
    {
        if (target.Value is VbObject { ClassDef.IsMdiForm: false, ClassDef.Kind: InterpreterModuleKind.Form } or VBPictureBox)
            return await DrawingTarget(target, method);
        var isObject = target.Type == Vb6Value.ValueType.Object || target.Type == Vb6Value.ValueType.Control
            || target.Type == Vb6Value.ValueType.CSharpProxyObject;
        throw new VBRunTimeException(
            target.Type == Vb6Value.ValueType.Nothing || isObject && target.Value is null ? VBStandardError.ObjectVariableOrWithBlockVariableNotSet
            : isObject ? VBStandardError.ObjectDoesntSupportThisPropertyOrMethod
            : VBStandardError.ObjectRequired);
    }

    public override async Task<ControlFlow> VisitLineStmt(VB6Parser.LineStmtContext context)
    {
        var receiver = await DrawingReceiver(context.receiver);
        var printer = receiver.Value as VbPrinter;
        if (printer is not null && RuntimeScale.IsLateBound(receiver))
            throw VbPrinter.Refused("Line through an Object");
        var late = printer is null && ExpressionExecutor.IsLateBoundMemberRead(receiver);
        var target = printer is null && !late ? await DrawingTarget(receiver, "Line") : null;
        var args = new List<Vb6Value>();
        if (context.startPoint is { } start)
            foreach (var value in start.graphicsValue())
                args.Add(await expressionExecutor.EvaluateScalarFast(value.valueStmt()));
        foreach (var value in context.endPoint.graphicsValue())
            args.Add(await expressionExecutor.EvaluateScalarFast(value.valueStmt()));
        if (context.colour is { } colour)
            args.Add(await expressionExecutor.EvaluateScalarFast(colour.valueStmt()));
        var firstStep = context.startPoint?.STEP() is not null;
        var secondStep = context.endPoint.STEP() is not null;
        var shortLine = context.startPoint is null;
        var box = context.graphicsBox()?.GetText();
        if (late)
            target = await LateDrawingTarget(receiver, "Line");
        if (printer is not null)
            printer.Line(args, firstStep, secondStep, shortLine, box);
        else
            RuntimeDrawing.Statement(target!, "Line", args, firstStep, secondStep, shortLine, box);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitPsetStmt(VB6Parser.PsetStmtContext context)
    {
        var receiver = await DrawingReceiver(context.receiver);
        var printer = receiver.Value as VbPrinter;
        if (printer is not null && RuntimeScale.IsLateBound(receiver))
            throw VbPrinter.Refused("PSet through an Object");
        var late = printer is null && ExpressionExecutor.IsLateBoundMemberRead(receiver);
        var target = printer is null && !late ? await DrawingTarget(receiver, "PSet") : null;
        var args = new List<Vb6Value>();
        foreach (var value in context.graphicsPoint().graphicsValue())
            args.Add(await expressionExecutor.EvaluateScalarFast(value.valueStmt()));
        if (context.graphicsValue() is { } colour)
            args.Add(await expressionExecutor.EvaluateScalarFast(colour.valueStmt()));
        var step = context.graphicsPoint().STEP() is not null;
        if (late)
            target = await LateDrawingTarget(receiver, "PSet");
        if (printer is not null)
            printer.PSet(args, step);
        else
            RuntimeDrawing.Statement(target!, "PSet", args, step);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitCircleStmt(VB6Parser.CircleStmtContext context)
    {
        var receiver = await DrawingReceiver(context.receiver);
        var late = receiver.Value is not VbPrinter && ExpressionExecutor.IsLateBoundMemberRead(receiver);
        var target = late ? null : await DrawingTarget(receiver, "Circle");
        var args = new List<Vb6Value>();
        foreach (var value in context.graphicsPoint().graphicsValue())
            args.Add(await expressionExecutor.EvaluateScalarFast(value.valueStmt()));
        // Keep positional omissions: graphicsValue() alone loses the empty colour/angle slots.
        foreach (var child in context.children)
        {
            if (child is Antlr4.Runtime.Tree.ITerminalNode token && token.Symbol.Type == VB6Parser.COMMA)
                args.Add(Vb6Value.Missing);
            else if (child is VB6Parser.GraphicsValueContext value)
                args[^1] = await expressionExecutor.EvaluateScalarFast(value.valueStmt());
        }
        target ??= await LateDrawingTarget(receiver, "Circle");
        RuntimeDrawing.Statement(target, "Circle", args, context.graphicsPoint().STEP() is not null);
        return ControlFlow.Nothing;
    }

    // #6637 follows the measured CallByName result. #6734 measured the early-bound drawing, Scale and Set Font statements.
    private static void RefuseMdiFormStatement(Vb6Value target, string member)
    {
        if (target.Value is not VbObject { ClassDef.IsMdiForm: true } form || FormMembers.IsMember(form, member, out _))
            return;
        if (RuntimeScale.IsLateBound(target))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        throw new VBMethodOrDataMemberNotFoundException(member, target.Type);
    }

    public override async Task<ControlFlow> VisitScaleStmt(VB6Parser.ScaleStmtContext context)
    {
        var target = context.implicitCallStmt_InStmt() is { } qualifier
            ? await expressionExecutor.EvaluateValueFast(qualifier)
            : interpreter.ExecutionContext.TryInspectVariable(currentEnv, "Me", out var me) ? me : Vb6Value.Nothing;
        if (target.Value is VbPrinter && RuntimeScale.IsLateBound(target))
            throw VbPrinter.Refused("Scale through an Object");
        RefuseMdiFormStatement(target, "Scale");
        var points = new List<Vb6Value>();
        foreach (var point in context.valueStmt())
            points.Add(await expressionExecutor.EvaluateScalarFast(point));
        if (target.Value is VbPrinter printer)
        {
            printer.Scale(points);
            return ControlFlow.Nothing;
        }
        var late = RuntimeScale.IsLateBound(target);
        if (late && target.Value is (VBTextBox or VBUserControl or VbObject { ClassDef.HostedControl: true }))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (late && target.Value is not (VbObject { ClassDef.Kind: InterpreterModuleKind.Form } or VBPictureBox))
            throw new NotImplementedException("Late-bound Scale is not implemented (#4693)");
        if (target.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form } form)
            await interpreter.Loading(() => RuntimeScale.Statement(form.BuiltInMembersFor("Scale")!, points));
        else if (context.implicitCallStmt_InStmt() is null
            && target.Value is VbObject { ClassDef.HostedControl: true, UserControlHost: { } ownControl })
            RuntimeScale.Statement(ownControl, points);
        else if (target.Value is VBUserControl.RootObject root)
            RuntimeScale.Statement(root.Owner, points);
        else if (target.Value is Control control)
            RuntimeScale.Statement(control, points);
        else
            throw new VBCompileErrorException("Method not valid without suitable object");
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitECS_ProcedureCall(VB6Parser.ECS_ProcedureCallContext context)
    {
        var subName = context.ambiguousIdentifier().CachedText();
        RefuseModulePropertyStatement(subName);
        ThrowIfTypeHint(context.typeHint());
        if (await TryUserControlPropertyChanged(subName, context.argsCall()))
            return ControlFlow.Nothing;
        var parameters = interpreter.TryResolveProcedure(subName, currentModule, out _, out var procedure) ? procedure.Parameters : null;
        if (parameters is null && LibraryStatements.ContainsKey(subName))
        {
            RefuseAnotherMeaning(subName);
            if (await CallLibraryStatement(subName, context.argsCall(), context))
                return ControlFlow.Nothing;
        }
        var callArgs = await expressionExecutor.ResolveCallArgs(context.argsCall(), parameters: parameters);
        await interpreter.CallProcedure(subName, callArgs, currentModule, callerEnv: currentEnv, callerFrames: stmtFrames);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitECS_MemberProcedureCall(VB6Parser.ECS_MemberProcedureCallContext context)
    {
        // The `Call`-keyword form of a member call: `Call Module1.Foo(args)` / `Call obj.Method(args)`.
        if (await TryQualifiedStatementCall(context.implicitCallStmt_InStmt(), context.ambiguousIdentifier().CachedText(), context.argsCall(), context))
            return ControlFlow.Nothing;

        var value = context.implicitCallStmt_InStmt() is { } baseExpr
            ? await expressionExecutor.EvaluateValueFast(baseExpr)
            : WithTargetOrError(context);   // `Call .Method(args)` inside a With
        var identifier = context.ambiguousIdentifier().CachedText();
        await expressionExecutor.RequireObjectHeld(value, context.argsCall(), context);

        // A user class-instance method call (`Call obj.Method(args)`) — dispatch into the interpreter on the instance
        // (Me bound, args by-ref-capable), exactly as the bare-call path (VisitICS_B_MemberProcedureCall) does. Without
        // this, `Call obj.Method(args)` threw "Unknown method" while `obj.Method args` worked (bug-hunt MED).
        var reference = value;
        value = PlacedUserControlMembers.Resolve(value, identifier, PlacedUserControlMembers.Access.Call);
        if (value.Type == Vb6Value.ValueType.Object)
        {
            if (value.Value is not VbObject vobj)
                throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
            var callName = VbInterface.ResolveMember(value, vobj, identifier);
            PlacedUserControlMembers.RefuseUnexposedMember(value, vobj, currentModule, currentEnv.Instance,
                callName, PlacedUserControlMembers.Access.Call, context);
            if (callName is not null
                && vobj.ClassDef.PrePass.Procedures.TryGetValue(callName, out var method))
            {
                var objCallArgs = await expressionExecutor.ResolveCallArgs(context.argsCall(), parameters: method.Parameters, late: BasicInterpreter.CallsLateBound(value));
                await interpreter.RunProcedure(vobj.ClassDef, method, objCallArgs, vobj.InstanceEnv, value, stmtFrames);
                return ControlFlow.Nothing;
            }
            if (vobj.ClassDef.Kind == InterpreterModuleKind.Form
                && BasicInterpreter.CallsLateBound(value)
                && !FormMembers.IsMember(vobj, identifier, out _))
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            FormMembers.RefuseEarlyBoundFormOnlyMember(vobj, identifier, value);
            interpreter.NoteMemberAccess(vobj, identifier, currentModule.Name, context.Start.Line);
            // A form's built-in method is its window's: `Call Me.Move 0, 0` (#822).
            value = await interpreter.Loading((Form: vobj, Member: identifier), static s => s.Form.BuiltInMembersFor(s.Member)) is { } formWindow
                ? new Vb6Value(formWindow)
                : throw BasicInterpreter.NoSuchMember(value, vobj, identifier, context);
        }

        if (value.Value is VbCollection or VbPropertyBag or UserControlPropertyBag)
        {
            await ExpressionExecutor.AsBound(value, identifier, async () =>
                await interpreter.CallProxy((ICSharpProxy)value.Value!, identifier,
                    await expressionExecutor.EvaluateMemberArgs(value, identifier, context.argsCall())));
            return ControlFlow.Nothing;
        }
        var callArgs = await expressionExecutor.EvaluateMemberArgs(reference, identifier, context.argsCall());
        ExpressionExecutor.RequireMemberReceiver(value, context);

        if (value.Type == Vb6Value.ValueType.CSharpProxyObject)
            await interpreter.CallProxy((ICSharpProxy)value.Value!, identifier, callArgs);
        else if (value.Type == Vb6Value.ValueType.Control)
        {
            await CallControl(value, identifier, callArgs, RuntimeScale.IsLateBound(reference));
        }
        else
            throw new VBRunTimeException(context, $"Unknown method {identifier} on {value}");

        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitExplicitCallStmt(VB6Parser.ExplicitCallStmtContext context) => await base.VisitExplicitCallStmt(context);

    public override async Task<ControlFlow> VisitFilecopyStmt(VB6Parser.FilecopyStmtContext context)
    {
        var (source, destination) = await ReadFileStatementPaths(context.valueStmt(), context);
        interpreter.BuiltIns.Files.Copy(source, destination);
        return ControlFlow.Nothing;
    }

    // #8005: Null raises 94 in these statements. Only Kill raises 13 for the measured Empty path.
    private async ValueTask<string> ReadFileStatementPath(VB6Parser.ValueStmtContext context, bool rejectEmpty = false)
    {
        var path = await expressionExecutor.EvaluateScalarFast(context);
        if (path.IsNull)
            throw new VBRunTimeException(context, VBStandardError.InvalidUseOfNull);
        if (rejectEmpty && path.Type == Vb6Value.ValueType.EmptyVariant)
            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        return VbDisplay.ToText(path);
    }

    private async ValueTask<(string Source, string Destination)> ReadFileStatementPaths(
        VB6Parser.ValueStmtContext[] paths, ParserRuleContext context)
    {
        var source = await expressionExecutor.EvaluateScalarFast(paths[0]);
        var from = VbDisplay.ToText(source);
        var destination = await expressionExecutor.EvaluateScalarFast(paths[1]);
        var to = VbDisplay.ToText(destination);
        if (source.IsNull || destination.IsNull)
            throw new VBRunTimeException(context, VBStandardError.InvalidUseOfNull);
        return (from, to);
    }

    public override async Task<ControlFlow> VisitForEachStmt(VB6Parser.ForEachStmtContext context)
    {
        var variable = VariableOf(context);

        // #3213: VB6 checks this before running; the tree-walker checks existing declarations at execution.
        DeclaredOtherThanAnArray(context.implicitCallStmt_InStmt(), refuseScalar: true);

        Vb6Value collection;
        bool isCopy;
        try
        {
            (collection, isCopy) = WholeArrayInBrackets(context.implicitCallStmt_InStmt()) is { } whole
                ? (whole, false) : await expressionExecutor.EvaluateWalked(context.implicitCallStmt_InStmt());
            // #6404: a form passed as Object enumerates its Controls collection.
            if (collection.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form } form)
            {
                var formControls = await interpreter.Loading(form, static f =>
                {
                    f.BuiltInMembersFor("Controls");
                    return f.Controls;
                });
                if (formControls is not null)
                    collection = new Vb6Value(formControls);
            }
        }
        catch (VBRunTimeException ex) when (ResumesNext)
        {
            var empties = ForEachEmptiesElement(context);
            CaptureError(ex);
            return await RunUninitialisedForEach(context, variable, empties);
        }
        catch (VBRunTimeException ex) when (TrapsWithLabel)
        {
            await RecordResume(ex, new HeaderResumeFrame(() => RunUninitialisedForEach(context, variable, ForEachEmptiesElement(context))));
            throw;
        }

        collection.RefuseOddBytes("For Each");
        if (collection.Value is VBArray elements && (elements.ElementType == Vb6Value.ValueType.UserDefinedType || elements.FixedStringWidth is not null))
            throw new VBCompileErrorException("For Each may not be used on array of user-defined type or fixed-length strings");

        if (collection.Value is Components.InBox.TabStripTabs tabs)
        {
            var snapshot = tabs.Owner.Model.Tabs.ToArray();
            var at = 0;
            return await ForEachItem(context, variable, (out Vb6Value item) =>
            {
                if (!snapshot.SequenceEqual(tabs.Owner.Model.Tabs))
                    throw TabStripMembers.Refused("collection mutation during For Each");
                item = at < snapshot.Length ? new Vb6Value(tabs.Wrap(snapshot[at++])) : default;
                return at <= snapshot.Length && item.Value is not null;
            }, () => { });
        }
        if (collection.Value is VbObject { ClassDef: { Kind: InterpreterModuleKind.Class, HostedControl: false } } instance)
        {
            Vb6Value? result = null;
            var member = instance.ClassDef.PrePass.EnumerationMember;
            if (member is not null)
            {
                var procedure = member.Kind == PrePass.DefaultMemberKind.Function
                    ? instance.ClassDef.PrePass.Procedures.GetValueOrDefault(member.Name)
                    : instance.ClassDef.PrePass.Properties.GetValueOrDefault(member.Name)?.Get;
                if (procedure is not null)
                    result = await interpreter.RunProcedure(instance.ClassDef, procedure, [], instance.InstanceEnv, collection, stmtFrames);
            }
            if (result?.Value is VbCollectionEnumerator enumerator)
                collection = new Vb6Value(enumerator.Collection);
            else
            {
                // #5976 measured 451 for Nothing and the Collection itself. Other non-enumerator results also use
                // 451 here, without a VB6 measurement.
                var error = new VBRunTimeException(context, member is null
                    ? VBStandardError.ObjectDoesntSupportThisPropertyOrMethod
                    : VBStandardError.ObjectNotACollection);
                if (!ResumesNext)
                    throw error;
                CaptureError(error);
                return await RunUninitialisedForEach(context, variable, emptiesElement: true);
            }
        }
        if (collection.Value is VbCollection items)
        {
            VbCollection.Cursor? cursor = null;
            return await ForEachItem(context, variable, (out Vb6Value item) => items.TryNext(cursor!, out item),
                () => items.EndEnumeration(cursor), collection, start: () => cursor = items.StartEnumeration());
        }
        if (collection.Value is ImageListImages images)
        {
            var iterator = images.Values.GetEnumerator();
            return await ForEachItem(context, variable, (out Vb6Value item) =>
            {
                var next = iterator.MoveNext();
                item = next ? iterator.Current : default;
                return next;
            }, iterator.Dispose);
        }
        if (collection.Value is IIndexedControlCollection indexed)
        {
            var iterator = indexed.EnumerateByIndex().GetEnumerator();
            return await ForEachItem(context, variable, (out Vb6Value item) =>
            {
                var next = iterator.MoveNext();
                item = next ? iterator.Current : default;
                return next;
            }, iterator.Dispose);
        }
        // #4516 measures a CommonDialog array with its sole design-time element left after Unload.
        if (collection.Value is ControlArrayGroup dialogs && dialogs.Elements.Values.All(c => c is VBCommonDialog))
        {
            var snapshot = dialogs.Elements.ToArray();
            if (snapshot.Length != 1)
                throw new NotImplementedException("CommonDialog array enumeration with multiple elements is not measured (#4148)");
            var visited = false;
            return await ForEachItem(context, variable, (out Vb6Value item) =>
            {
                if (!snapshot.SequenceEqual(dialogs.Elements))
                    throw new NotImplementedException("CommonDialog array mutation during For Each is not measured (#4148)");
                item = visited ? default : new Vb6Value(snapshot[0].Value);
                visited = true;
                return item.Value is not null;
            }, () => { });
        }
        if (collection.Value is ControlArrayGroup group)
        {
            // #4716: snapshot sorted indices, but resolve each control only when its turn is reached.
            var indices = group.Elements.Keys.ToArray();
            var at = 0;
            return await ForEachItem(context, variable, (out Vb6Value item) =>
            {
                while (at < indices.Length)
                {
                    var index = indices[at++];
                    if (group.TryGetElement(index, out var element))
                    {
                        item = new Vb6Value(element);
                        return true;
                    }
                    var error = new VBRunTimeException(context, VBStandardError.ControlArrayElementIsMissing(index));
                    if (!ResumesNext)
                        throw error;
                    CaptureError(error);
                }
                item = default;
                return false;
            }, () => { });
        }
        if (collection.Value is FormControls controls)
        {
            var cursor = controls.StartEnumeration();
            return await ForEachItem(context, variable, (out Vb6Value item) => controls.TryNext(cursor, out item), () => { });
        }
        if (collection.Value is VbForms forms)
        {
            var cursor = forms.StartEnumeration();
            return await ForEachItem(context, variable, (out Vb6Value item) => VbForms.TryNext(cursor, out item), () => { });
        }
        if (collection.Value is VbPrinters printers)
        {
            var position = 0;
            return await ForEachItem(context, variable, (out Vb6Value item) => printers.TryNext(ref position, out item), () => { });
        }

        // An object can't take an array's elements. VB6 says so before it runs anything where the array is declared, and raises 424 for one in a
        // Variant (measured, #9024).
        var array = collection.Value as VBArray;
        VBRunTimeException? misplaced = null;
        try
        {
            await PrepareForEach(context, variable);
        }
        catch (VBRunTimeException ex)
        {
            misplaced = ex;
        }
        var needsVariant = array is not null && variable.Object != LoopObject.None;
        if (needsVariant && DeclaredOtherThanAnArray(context.implicitCallStmt_InStmt()) is false)
            throw new VBCompileErrorException("For Each control variable on arrays must be Variant") { Line = context.Start.Line };
        if (array is not { IsDefined: true } || needsVariant)
        {
            // Measured (#839): an unallocated array raises 92 here, Nothing raises 424, and any other value 13. Arrays are
            // all For Each walks so far, so an object is refused rather than raised: a trappable error let On Error Resume
            // Next step over the whole loop.
            var refusal = needsVariant ? new VBRunTimeException(context, VBStandardError.ObjectRequired) : collection.Value switch
            {
                VBArray => new VBRunTimeException(context, VBStandardError.ForLoopNotInitialized),
                VbCollectionEnumerator => new VBRunTimeException(context, VBStandardError.TypeMismatch),
                null when collection.Type == Vb6Value.ValueType.Object => new VBRunTimeException(context, VBStandardError.ObjectRequired),
                VbScreen or VbApp or ControlFont => new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
                Control control when ControlObjectType.IsBuiltInControl(control) =>
                    new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
                VbObject or Avalonia.Controls.Control or ICSharpProxy => throw new NotImplementedException(
                    "For Each over this object is not supported yet: it walks arrays, a Collection, a control array, a form or its Controls, Forms, TabStrip Tabs, ImageList Images, ListView ListItems, ColumnHeaders and ListSubItems, TreeView Nodes and a class's own enumerator."),
                _ => new VBRunTimeException(context, VBStandardError.TypeMismatch),
            };
            // P-code and the IDE skip Next with a failed For Each over Nothing when it directly follows
            // on the same line (#1486). The grammar gives this form no block; token lines distinguish
            // it from an empty multi-line loop. Returning consumes the loop, leaving any following
            // statement in the enclosing block to run, without touching the variable.
            // #7006 measures the same skip for a TextBox with error 438.
            var skip = (needsVariant || collection.Type == Vb6Value.ValueType.Object && collection.Value is null
                    || refusal.Error.ErrNo == VBStandardError.ObjectDoesntSupportThisPropertyOrMethod.ErrNo)
                && context.block() is null && context.FOR().Symbol.Line == context.NEXT().Symbol.Line;
            if (!ResumesNext)
            {
                if (!skip && TrapsWithLabel)
                    await RecordResume(refusal, new HeaderResumeFrame(() => RunUninitialisedForEach(context, variable, collection.Value is not VBArray)));
                throw refusal;
            }
            CaptureError(refusal);
            if (skip)
                return ControlFlow.Nothing;
            return await RunUninitialisedForEach(context, variable, emptiesElement: collection.Value is not VBArray);
        }

        if (misplaced is not null)
            return await FailAtForEachVariable(context, variable, misplaced, overArray: true);

        // Share the ByRef element lock (#1455): every exit, including a propagated jump or error, must release it.
        // An array reached through an object is copied, so nothing the body does to the object's own shows in the loop (measured,
        // #7998). The copy's objects are held to the end of the loop; VB6 holds them to the end of the procedure.
        if (isCopy && array.FixedStringWidth is null)
        {
            var copy = interpreter.CopyForStore(collection);
            stmtFrames.Peek().Add(copy);
            return await ForEachElement(context, variable, (VBArray)copy.Value!, locks: false);
        }
        return await ForEachElement(context, variable, array, locks: true);
    }

    private bool ForEachEmptiesElement(VB6Parser.ForEachStmtContext context) =>
        DeclaredOtherThanAnArray(context.implicitCallStmt_InStmt())
        ?? throw new NotImplementedException(
            "This For Each's collection raised under On Error Resume Next. VB6 then runs the body once and empties "
            + "the loop variable unless the collection is declared as an array, and this expression's "
            + "declaration is unavailable (#969): " + context.implicitCallStmt_InStmt().GetText() + ".");

    // VB6 binds each element as a copy: an element that is an array is copied, so a write through the loop variable does not reach the array walked
    // (measured, #970). A loop that runs out leaves its variable Empty, over an object array and a Long() alike, and even when there was nothing to walk.
    private Task<ControlFlow> ForEachElement(VB6Parser.ForEachStmtContext context, ForEachVariable variable, VBArray array, bool locks)
    {
        if (locks)
            interpreter.ExecutionContext.State.LockArrayForEach(array);
        var elements = array.EnumerateElements().GetEnumerator();
        return ContinueForEachItem(context, variable, (out Vb6Value item) =>
        {
            var next = elements.MoveNext();
            item = next ? elements.Current : default;
            return next;
        }, () =>
        {
            elements.Dispose();
            if (locks)
                interpreter.ExecutionContext.State.UnlockArrayForEach(array);
        }, default, atBody: false);
    }

    /// <summary>The next item of a For Each over an object, or false once there are no more.</summary>
    private delegate bool NextItem(out Vb6Value item);

    /// <summary>
    /// For Each over a Collection (#1471) or a form's Controls (#1060), measured. The loop reaches the items in order, as
    /// they are when it reaches them: from a Collection, an item removed before it is reached is not, and one added after
    /// the item it is on is (VbCollection.Cursor); from Controls, one unloaded before it is reached is not, and one loaded
    /// while it runs is not either (FormControls.Cursor). Each is bound as an array's element is. A loop that runs out
    /// leaves a Variant Empty and an object variable Nothing; Exit For leaves it holding the item it reached. The variable
    /// must be a Variant or an object: a Long or a String is VB6's compile error, and an item that is no object, given to
    /// an object variable, is 424. Under Resume Next, that 424 on the first item goes on into the body, and on a later one,
    /// raised by Next, ends the loop (measured).
    /// </summary>
    private async Task<ControlFlow> ForEachItem(VB6Parser.ForEachStmtContext context, ForEachVariable variable, NextItem next, Action end,
        Vb6Value collection = default, Action? start = null)
    {
        try
        {
            await PrepareForEach(context, variable);
            start?.Invoke();
        }
        catch (Exception ex)
        {
            end();
            if (ex is VBRunTimeException error)
                return await FailAtForEachVariable(context, variable, error, overArray: false);
            throw;
        }
        return await ContinueForEachItem(context, variable, next, end, collection, atBody: false);
    }

    // `atNext` tries a Next once more, and `again` only its store: the item, or the end.
    private async Task<ControlFlow> ContinueForEachItem(VB6Parser.ForEachStmtContext context, ForEachVariable variable, NextItem next,
        Action end, Vb6Value collection, bool atBody, (Vb6Value Item, bool More)? again = null, bool atNext = false)
    {
        var block = context.block();
        var suspended = false;
        ControlCollectionModifiedException? modified = null;
        try
        {
            var first = !atBody && again is null && !atNext;
            while (true)
            {
                if (!atBody)
                {
                    // The place first, then the item, so a Variant that is the array's own element is Empty by the time its turn comes (measured, #9024).
                    var (item, more) = again ?? default;
                    var (fetched, fetching) = (again is not null, false);
                    again = null;
                    try
                    {
                        var place = await variable.Next();
                        var previous = await HeldInForEach(variable, place);
                        if (!fetched)
                        {
                            if (variable is { Object: LoopObject.None, StandsForATypedOne: false })
                                previous = await EmptyForEachVariable(context, variable, place, previous);
                            fetching = true;
                            try
                            {
                                more = next(out item);
                            }
                            catch (ControlCollectionModifiedException ex)
                            {
                                modified = ex;
                                break;
                            }
                            (fetching, fetched) = (false, true);
                        }
                        await StoreForEachItem(context, variable, place, previous, more ? item : (Vb6Value?)null);
                    }
                    catch (VBRunTimeException ex) when (ResumesNext && !fetching)
                    {
                        CaptureError(ex);
                        // Next has ended the loop, where the header goes on into the body (measured).
                        if (!first)
                            return ControlFlow.Nothing;
                        more = true;   // into the body with no items at all, too (measured, #9006)
                    }
                    catch (VBRunTimeException ex) when (TrapsWithLabel && !fetching)
                    {
                        // Resume Next goes on as above. Resume runs a failed header again, and at Next the same store (measured, #9024).
                        var inHeader = first;
                        await SuspendConstruct(ex, () =>
                        {
                            if (replayingResume!.Next == inHeader)
                                return ContinueForEachItem(context, variable, next, end, collection, atBody: inHeader,
                                    again: inHeader || !fetched ? null : (item, more), atNext: !inHeader);
                            end();
                            return inHeader ? VisitForEachStmt(context) : Task.FromResult(ControlFlow.Nothing);
                        }, collection, end);
                        suspended = true;
                        throw;
                    }
                    if (!more)
                        return ControlFlow.Nothing;
                }
                atBody = first = false;

                var result = block == null ? ControlFlow.Nothing : await Visit(block);
                if (result == ControlFlow.ExitFor)
                    return ControlFlow.Nothing;
                if (result != ControlFlow.Nothing)
                    return result;
                await LineGate(context.NEXT());
                if (block != null)
                    erlLine = context.NEXT().Symbol.Line;
            }
        }
        catch (VBRunTimeException ex) when (!suspended && HasResumeFrames(ex))
        {
            await SuspendConstruct(ex, () => ContinueForEachItem(context, variable, next, end, collection, atBody: true), collection, end);
            suspended = true;
            throw;
        }
        finally
        {
            if (!suspended)
                end();
        }
        return await FailAtNext(context, modified);
    }

    // Measured (#8071): a Next that fails because the collection changed has ended the loop. The variable keeps its item,
    // Resume Next goes on after the loop, and Resume runs a Next with no loop, which is 92 however often it's tried.
    private async Task<ControlFlow> FailAtNext(VB6Parser.ForEachStmtContext context, VBRunTimeException error)
    {
        if (ResumesNext)
        {
            CaptureError(error);
            return ControlFlow.Nothing;
        }
        var token = context.NEXT().Symbol;
        var failure = error.At(new ParserRuleContext { Start = token, Stop = token });
        if (TrapsWithLabel)
            await RecordResume(failure, new ConstructResumeFrame(() => replayingResume!.Next
                ? Task.FromResult(ControlFlow.Nothing)
                : FailAtNext(context, new VBRunTimeException(VBStandardError.ForLoopNotInitialized))));
        throw failure;
    }

    // A Variant lets go of what it holds before the loop looks for the next item, and an object variable once it has it (measured, #9024).
    private async ValueTask<Vb6Value> EmptyForEachVariable(VB6Parser.ForEachStmtContext context, ForEachVariable variable, IByRefTarget? place, Vb6Value previous)
    {
        if (place is not null)
            ModuleExecutionContext.RefuseLockedArrayStore(previous, context);
        StoreForCounter(variable.Name, place, Vb6Value.Variant, context);
        await interpreter.ReleaseRef(previous);
        // Its Class_Terminate can have put another there.
        return IsObjectReference(previous) ? await HeldInForEach(variable, place) : Vb6Value.Variant;
    }

    // The next item, or null for the end, which leaves a Variant Empty and an object Nothing.
    private async ValueTask StoreForEachItem(VB6Parser.ForEachStmtContext context, ForEachVariable variable, IByRefTarget? place, Vb6Value previous, Vb6Value? next)
    {
        var item = next ?? (variable.Object == LoopObject.None ? Vb6Value.Variant : Vb6Value.Nothing);
        if (variable.Object != LoopObject.None && !IsObjectReference(item))
        {
            // One declared As Object has let go of what it held by then, and one of a class hasn't (measured, #9024).
            if (variable.Object == LoopObject.Any)
            {
                StoreForCounter(variable.Name, place, Vb6Value.Nothing, context);
                await interpreter.ReleaseRef(previous);
            }
            throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
        }
        if (variable.StandsForATypedOne)
            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        if (place is not null)
            ModuleExecutionContext.RefuseLockedArrayStore(previous, context);
        var bound = interpreter.CopyForStore(item);
        interpreter.AddRef(bound);
        try
        {
            StoreForCounter(variable.Name, place, bound, context);
        }
        catch (VBRunTimeException ex)
        {
            await interpreter.ReleaseRef(bound);
            // An object of another class: what was there is gone by then, and the variable is left Nothing (measured, #4878 and #9024).
            if (variable.Object != LoopObject.None && ex.Error.ErrNo == VBStandardError.TypeMismatch.ErrNo)
            {
                StoreForCounter(variable.Name, place, Vb6Value.Nothing, context);
                await interpreter.ReleaseRef(previous);
            }
            throw;
        }
        await interpreter.ReleaseRef(previous);
    }

    /// <summary>
    /// Whether a Let into this name is a Let into an object variable: one declared as a class, <c>As Object</c> or
    /// <c>As Collection</c>, or any other slot that holds an object and is not a Variant's. A Variant, an untyped or
    /// <c>As Variant</c> parameter, and a Variant Function's own name take the value instead (measured, #1493).
    /// </summary>
    private bool IsObjectVariable(ExecutionEnvironment env, string name, int slot) =>
        env.ObjectParameters.Contains(name)
        || !interpreter.ExecutionContext.State.IsVariant(slot) && !env.VariantParameters.Contains(name)
           && !(VariantReturn && IsProcedureName(env, name));

    // A Let into an object variable holding a class instance runs the default member (#4694). It's the declared type's
    // default member, `view` (null for Object): through an interface with none, the caller's refusal makes it 438
    // whatever class is held (measured, #4675). One whose first parameter is required is "Argument not optional"
    // early-bound and 449 late-bound (measured, #4675), before any of it runs.
    private async Task<bool> LetClassDefault(Vb6Value held, Vb6Value value, bool earlyBound, ParserRuleContext context,
        string? view = null)
    {
        if (held.Value is not VbObject obj)
            return false;
        var defaults = (view is null ? null : interpreter.ProjectClassFor(view)) ?? interpreter.ViewOf(held) ?? obj.ClassDef;
        if (defaults.PrePass.DefaultMember is not { } member)
            return false;
        if (DefaultNeedsArgument(defaults))
            throw earlyBound
                ? new VBCompileErrorException("Argument not optional")
                : new VBRunTimeException(context, VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
        // An interface with only a Get has no Let, whatever the class that implements it adds (measured, #7580).
        var hasLet = member.Kind != PrePass.DefaultMemberKind.Property || defaults.PrePass.Properties.GetValueOrDefault(member.Name)?.Let is not null;
        var isVariable = member.Kind == PrePass.DefaultMemberKind.Variable;
        member = BasicInterpreter.DefaultMemberOf(defaults, obj)!;
        // A public variable takes the object's value. To a class that implements it, it's a Property Let, whose parameter tells (measured, #7580).
        if (isVariable && IsObjectReference(value) && context is VB6Parser.LetStmtContext statement
            && !(member.Kind == PrePass.DefaultMemberKind.Property && obj.ClassDef.PrePass.Properties.GetValueOrDefault(member.Name)?.Let is { } taker
                && TakesAnObject(taker, obj.ClassDef)))
            value = await LetValue(statement, evaluated: value);
        switch (member.Kind)
        {
            case PrePass.DefaultMemberKind.Property:
                if (hasLet && obj.ClassDef.PrePass.Properties.GetValueOrDefault(member.Name)?.Let is { } letter)
                {
                    if (BasicInterpreter.IsLateBound(held))
                        value = GivenLate(letter, obj.ClassDef, value, context);
                    await interpreter.RunProcedure(obj.ClassDef, letter, [new CallArg(value, null)], obj.InstanceEnv, held, stmtFrames);
                    return true;
                }
                if (earlyBound)
                    throw new VBCompileErrorException("Invalid use of property");
                throw new VBRunTimeException(context, VBStandardError.ObjectNotACollection);
            case PrePass.DefaultMemberKind.Function:
                if (earlyBound)
                    throw new VBCompileErrorException("Type mismatch");
                throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
            case PrePass.DefaultMemberKind.Variable:
                if (obj.InstanceEnv.TryGetVariableLocation(member.Name, out var slot)
                    && interpreter.ExecutionContext.State.IsVariant(slot))
                {
                    interpreter.ExecutionContext.TryGetVariable(obj.InstanceEnv, member.Name, out var old);
                    ModuleExecutionContext.RefuseLockedArrayStore(old, context);
                    interpreter.ExecutionContext.TryUpdateVariable(obj.InstanceEnv, member.Name, interpreter.CopyForStore(value));
                    await interpreter.ReleaseRef(old);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>
    /// A Let into an object variable assigns the default member of the object it holds, and the object stays (measured,
    /// #1493): 438 for a class instance with none, as for a Collection held As Object, and 91 for Nothing. It released
    /// the object and stored the value. The default member is the declared type's, <paramref name="view"/> (null for
    /// Object), so a variable declared as an interface with none is 438 whatever class it holds; one whose first
    /// parameter is required is 449 (both measured, #4675). Unmeasured class defaults (#174) and control defaults (#790)
    /// are refused. Anything else the variable holds is left to the store.
    /// </summary>
    private void RefuseLetIntoObject(Vb6Value held, string target, ParserRuleContext context, string? view = null)
    {
        if (!IsObjectReference(held) || held.IsNothingOrZero)
            return;
        var defaults = held.Value is VbObject obj
            ? (view is null ? null : interpreter.ProjectClassFor(view)) ?? interpreter.ViewOf(held) ?? obj.ClassDef
            : null;
        throw held.Value switch
        {
            null => new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet),
            VbObject when DefaultNeedsArgument(defaults) => new VBRunTimeException(
                context, VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment),
            VbObject withDefault when defaults!.PrePass.DeclaresDefaultMember => new NotImplementedException(
                $"`{target} = …` assigns the default member of the {withDefault.ClassName} it holds, which is not implemented "
                + "for a class yet (#174). Name the member instead."),
            VbObject or VbCollection => new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
            PendingControl pending => pending.Refuse(null, pending.Class.DefaultMember),
            VBUserControl.Extender => VBUserControl.Extender.Refused("Assignment to Extender's default member"),
            _ => new NotImplementedException(
                $"`{target} = …` assigns the default member of the object it holds, which is not implemented (#790). "
                + "Name the property instead."),
        };
    }

    private static bool DefaultNeedsArgument(ModuleInfo? type)
    {
        if (type?.PrePass.DefaultMember is not { } member)
            return false;
        var procedure = member.Kind == PrePass.DefaultMemberKind.Property
            ? type.PrePass.Properties.GetValueOrDefault(member.Name)?.Get
            : type.PrePass.Procedures.GetValueOrDefault(member.Name);
        return procedure?.Parameters.FirstOrDefault() is { Optional: false, ParamArray: false };
    }

    // Execution-time check only (#4675): unlike VB6, a line never executed is not diagnosed.
    private void RefuseEarlyBoundLet(string? type)
    {
        if (type is not null && (ExpressionExecutor.IsCollectionType(type)
            || DefaultNeedsArgument(interpreter.ProjectClassFor(type))))
            throw new VBCompileErrorException("Argument not optional");
    }

    // An object reference, or Nothing: what an object variable can hold.
    private static bool IsObjectReference(Vb6Value v) =>
        v.Type == Vb6Value.ValueType.Object || v.Type == Vb6Value.ValueType.Control || v.Type == Vb6Value.ValueType.CSharpProxyObject;

    public override async Task<ControlFlow> VisitForNextStmt(VB6Parser.ForNextStmtContext context)
    {
        var counter = context.iCS_S_VariableOrProcedureCall();
        var variable = counter?.GetText() ?? "";
        if (context.counterWith is not null)
            CheckWithForSelectors(context.counterWith);
        CheckForCounter(context);
        Func<Task<IByRefTarget>>? resolveCounter = context.counterWith is { } withCounter ? () => WithForCounter(withCounter)
            : context.counterMember is { } memberCounter ? () => MemberForCounter(memberCounter)
            : null;
        // `For i% = …` and `Next i%` name the variable `i`, a local, a module's or another module's Public, checked against
        // its declared type; an undeclared one is declared with the character's type (measured for % & ! # @, #739).
        if (counter?.typeHint() is { } counterHint)
            variable = TypedCounter(counter.ambiguousIdentifier().CachedText(), counterHint, declare: true);
        if (resolveCounter is null)
            RefuseConstantTarget(variable, VariableRequired);
        foreach (var hint in context.typeHint())
        {
            if (context.NEXT().Symbol.TokenIndex > hint.Start.TokenIndex || context.ambiguousIdentifier() is not { } next)
                throw new NotImplementedException("TypeHints not implemented");
            TypedCounter(next.GetText(), hint, declare: false);
        }
        if (context.asTypeClause() != null)
            throw new NotImplementedException("asTypeClause not implemented");
        // Start, limit and step, in that order, each converted into the counter's type as soon as it is evaluated, so one
        // that raises, an overflow among them, stops the rest (measured: a Byte counter's `Step -1` is 6, and `1 To 2.5`
        // is `1 To 2` for an Integer one). The limit and step are kept as this activation's loop state (forState), both once the
        // whole header has been worked out, as p-code keeps them (#8420). With no Step clause the step is 1.
        var counterType = counter is not null && currentEnv.TryGetVariableLocation(variable, out var counterLoc)
            ? interpreter.ExecutionContext.State.DeclaredTypeOf(counterLoc)
            : null;
        var state = forState.GetValueOrDefault(context);
        IByRefTarget? field = null;
        Vb6Value from, to, step;
        try
        {
            if (resolveCounter is not null)
            {
                field = await resolveCounter();
                counterType = field.DeclaredType;
                if (IsAnArgument(context.counterMember) && CantCount(field))
                    throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
            }
            if (counterType == Vb6Value.ValueType.String || counterType == Vb6Value.ValueType.Boolean)
                throw new VBCompileErrorException("Type mismatch");
            if (counterType == Vb6Value.ValueType.LongLong)
                throw new NotImplementedException("A LongLong For counter is unmeasured (#1548)");
            if (counterType is null)
                (from, to, step, state.Type) = await VariantForHeader(context, variable, field);
            else
            {
                from = await ForBound(context.valueStmt(0), context, counterType);
                to = await ForBound(context.valueStmt(1), context, counterType);
                step = context.valueStmt(2) is { } stepStmt ? await ForBound(stepStmt, context, counterType) : new Vb6Value(1);
            }
            (state.Limit, state.Step) = (ForNumber(to), ForNumber(step));
            forState[context] = state;
        }
        catch (VBRunTimeException ex) when (ResumesNext)
        {
            CaptureError(ex);
            return await RunUninitialisedFor(context, variable, resolveCounter, counterType, state);
        }
        catch (VBRunTimeException ex) when (TrapsWithLabel)
        {
            await RecordResume(ex, new HeaderResumeFrame(() => RunUninitialisedFor(context, variable, resolveCounter, counterType, state)));
            throw;
        }

        if (counterType is null || SteppedInItsType(counterType))
        {
            var type = counterType ?? state.Type!;
            return await RunForInType(context, variable, field, resolveCounter, type, from, to, step, variant: counterType is null);
        }

        // A Byte, Integer or Long counter: its bounds were rounded into it as they were converted, so they are whole. A
        // Boolean or String counter keeps what its bounds were, and only whole numbers are taken for one (none was measured).
        double fromD = ForNumber(from), toD = ForNumber(to), stepD = ForNumber(step);
        if (fromD != Math.Truncate(fromD) || toD != Math.Truncate(toD) || stepD != Math.Truncate(stepD))
            throw FractionalForRefused();
        long fromL = (long)fromD, toL = (long)toD, stepL = (long)stepD;

        // VB6 runs the body while (step >= 0 ? counter <= limit : counter >= limit) — a `<=`/`>=` test, NOT `i == to`
        // (equality never terminates when the step doesn't land exactly on `to`, e.g. `0 To 10 Step 3` → 0,3,6,9,…
        // forever). The counter is left one step PAST the limit — the value that failed the test — matching the
        // oracle (0 To 10 Step 3 → 12; empty 1 To 3 → 4). An empty body still counts.
        StoreForCounter(variable, field, ForCounterValue(fromL));
        return await RunIntegralFor(context, variable, resolveCounter, fromL, toL, stepL, atBody: false);
    }

    /// <summary>
    /// The header of a loop whose counter is a Variant. VB6 works out the start, the limit and the step, and from them the loop's type.
    /// Then it stores the start, and only then takes the other two as numbers. So a limit or a step that is the counter itself is the
    /// start, <c>For v = 1 To v</c> runs once, and one that is no number raises 13 with the start already stored (measured, #8420).
    /// </summary>
    private async Task<(Vb6Value From, Vb6Value To, Vb6Value Step, Vb6Value.ValueType Type)> VariantForHeader(
        VB6Parser.ForNextStmtContext context, string variable, IByRefTarget? field)
    {
        if (field is null && !interpreter.ExecutionContext.TryInspectVariable(currentEnv, variable, out _))
            AllocImplicitVariant(variable);
        var from = await ForBound(context.valueStmt(0), context, counterType: null);
        var to = await ForOperand(context.valueStmt(1), context);
        var step = context.valueStmt(2) is { } given ? await ForOperand(given, context) : (Vb6Value?)null;
        var type = ForVariantType(from, to, step, context);
        var start = VbNumeric.Narrow(from, type, context).AsVariantSubtype();
        StoreForCounter(variable, field, start);
        to = IsForCounter(context.valueStmt(1), context, variable, field) ? start : ForOperandAsNumber(to, context);
        if (step is { } by)
            step = IsForCounter(context.valueStmt(2), context, variable, field) ? start : ForOperandAsNumber(by, context);
        return (from, to, step ?? new Vb6Value(1), type);
    }

    // Whether a limit or a step is the loop's own counter: by its name or another for the same variable, in brackets or not.
    private bool IsForCounter(VB6Parser.ValueStmtContext bound, VB6Parser.ForNextStmtContext context, string variable, IByRefTarget? field)
    {
        while (bound is VB6Parser.VsStructContext { } bracketed && bracketed.valueStmt() is [var inner])
            bound = inner;
        if (bound is not VB6Parser.VsICSContext)
            return false;
        var name = bound.GetText();
        if (field is null)
            return currentEnv.TryGetVariableLocation(name, out var slot) && currentEnv.TryGetVariableLocation(variable, out var own) && slot == own;
        var counter = context.counterWith?.GetText() ?? context.counterMember?.GetText();
        return name.Equals(counter, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<IByRefTarget> WithForCounter(VB6Parser.WithForCounterContext context)
    {
        var target = WithTargetOrError(context);
        var members = context.iCS_S_MemberCall();
        if (members.Length > 1 && target.Value is VbUdt)
            target = await expressionExecutor.ResolveMemberChain(target, members[..^1], 0, context);
        if (IsObjectReference(target) && target.Value is not null)
            throw new VBCompileErrorException(VariableRequired);
        if (target.Value is not VbUdt bag)
            throw UnmeasuredWithForCounter();

        var member = members[^1];
        var name = UdtFieldName(member);
        if (!bag.TryInspect(name, out var value))
            throw UnmeasuredWithForCounter();
        if (member.iCS_S_ProcedureOrArrayCall() is { } call)
        {
            if (bag.IsVariantField(name))
                throw new VBCompileErrorException(VariableRequired);
            if (ExpressionExecutor.ParenGroups(call) is not [{ } args] || value.Value is not VBArray array)
                throw UnmeasuredWithForCounter();
            if (array.FixedStringWidth is not null || array.ElementType == Vb6Value.ValueType.Object
                || array.ElementType == Vb6Value.ValueType.UserDefinedType)
                throw new VBCompileErrorException("Type mismatch");

            // P-code resolves the element once in the header and once at each Next (#6804, oracle PR #6902).
            return await ForArrayElement(array, args, context);
        }

        var field = new UdtFieldRef(bag, name);
        if (!field.IsVariant && (field.FixedStringWidth is not null || value.Type.IsArray
            || value.Value is VbUdt || bag.IsObjectField(name)))
            throw new VBCompileErrorException("Type mismatch");
        var type = field.DeclaredType;
        // Keep #6604's Long counter support inside a nested With. The new measurements use one With (#6679).
        if (type == Vb6Value.ValueType.Long)
            return field;
        // #6804 extends the same counter rules to fields inside nested With blocks.
        if (field.IsVariant || type is { } scalar
            && (scalar == Vb6Value.ValueType.Integer || scalar == Vb6Value.ValueType.Byte
                || scalar == Vb6Value.ValueType.Boolean || scalar == Vb6Value.ValueType.String || SteppedInItsType(scalar)))
            return field;
        throw UnmeasuredWithForCounter();
    }

    private static NotImplementedException UnmeasuredWithForCounter() =>
        new("This With-relative For counter is not implemented because its VB6 behaviour is unmeasured");

    private async Task<ArrayElementRef> ForArrayElement(VBArray array, VB6Parser.ArgsCallContext args, ParserRuleContext context)
    {
        var index = await expressionExecutor.ResolveSubscripts(await expressionExecutor.EvaluateCallArgs(args));
        if (index.Count != array.Rank)
            throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
        for (var i = 0; i < index.Count; i++)
            if (index[i] < array.LowerBound(i + 1) || index[i] > array.UpperBound(i + 1))
                throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
        return new ArrayElementRef(array, index, HeldAsVariant: false);
    }

    private void CheckWithForSelectors(VB6Parser.WithForCounterContext counter)
    {
        var members = counter.iCS_S_MemberCall();
        if (System.Array.Exists(members, member => ForMemberHint(member) is not null))
            ForMemberOf(WithRecordType(), members, checkCharacters: true);
        if (System.Array.Exists(members, HasForMemberBang))
            throw new VBCompileErrorException(VariableRequired);
    }

    private (UdtTypeDef? Owner, UdtField? Field) ForMemberOf(
        UdtTypeDef? owner, VB6Parser.ICS_S_MemberCallContext[] members, bool checkCharacters)
    {
        for (var i = 0; owner is not null && i < members.Length; i++)
        {
            var member = members[i];
            var name = ExpressionExecutor.MemberName(member);
            var field = owner.Fields.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (field is null)
                return (owner, null);
            var indexed = member.iCS_S_ProcedureOrArrayCall() is not null;
            if (checkCharacters && ForMemberHint(member) is { } hint)
            {
                if (hint.LONGLONGCHAR() is not null)
                    throw new NotImplementedException("A LongLong character on a With-relative For counter is unmeasured (#1548)");
                var scalar = field.ScalarType;
                if (scalar is null && interpreter.ResolveFieldType(owner, field).IsEnum)
                    scalar = Vb6Value.ValueType.Long;
                if (field.IsArray != indexed || scalar != BaseTypeMapper.Map(hint))
                    throw new VBCompileErrorException(ExpressionExecutor.TypeCharacterMismatch);
            }
            if (HasForMemberBang(member))
                return default;
            if (i == members.Length - 1)
                return (owner, field);
            if (interpreter.ResolveFieldType(owner, field).NestedType is not { } nestedType)
                return default;
            if (field.IsArray != indexed)
                return (owner, null);
            owner = nestedType;
        }
        return default;
    }

    private static VB6Parser.TypeHintContext? ForMemberHint(VB6Parser.ICS_S_MemberCallContext member) =>
        member.iCS_S_VariableOrProcedureCall()?.typeHint() ?? member.iCS_S_ProcedureOrArrayCall()?.typeHint();

    private static bool HasForMemberBang(VB6Parser.ICS_S_MemberCallContext member) =>
        member.iCS_S_VariableOrProcedureCall()?.dictionaryCallStmt() is not null
        || member.iCS_S_ProcedureOrArrayCall()?.dictionaryCallStmt() is not null;

    private async Task<ControlFlow> RunIntegralFor(VB6Parser.ForNextStmtContext context, string variable, Func<Task<IByRefTarget>>? resolveCounter,
        long i, long limit, long step, bool atBody, bool atNext = false)
    {
        var block = context.block();
        Func<Task<ControlFlow>> resumeLoop = () => RunIntegralFor(context, variable, resolveCounter, i, limit, step, atBody: true);
        while (atBody || (step >= 0 ? i <= limit : i >= limit))
        {
            atBody = false;
            if (atNext)
            {
                atNext = false;
                await LineGate(context.NEXT());
                erlLine = context.NEXT().Symbol.Line;
            }
            else if (await RunLoopBodyOnce(block, context.NEXT(), resumeLoop) is { } left)
                return left;
            try
            {
                var field = resolveCounter is null ? null : await resolveCounter();
                i = AdvanceForCounter(context, variable, step, i, field);
            }
            catch (VBRunTimeException ex) when (context.counterMember is not null && TrapsWithLabel)
            {
                // An indexed Next can fault while resolving the element. Resume retries that statement (#7884).
                await RecordResume(ex, new ConstructResumeFrame(() => replayingResume is { Next: true }
                    ? Task.FromResult(ControlFlow.Nothing)
                    : RunIntegralFor(context, variable, resolveCounter, i, limit, step, atBody: true, atNext: true)));
                throw;
            }
        }
        return default;
    }

    /// <summary>
    /// A For counter, or the name on its Next, written with a type character: the variable of the bare name, measured on
    /// vb6.exe for #739, native and p-code. A character its declared type does not match, a Variant's included, is VB6's
    /// compile error, as is a String counter's `$` ("Type mismatch"). An undeclared name is "Variable not defined" under
    /// Option Explicit, and otherwise the counter declares it with the character's type.
    /// </summary>
    private string TypedCounter(string name, VB6Parser.TypeHintContext hint, bool declare)
    {
        var type = BaseTypeMapper.Map(hint);
        if (currentEnv.TryGetVariableLocation(name, out var location))
        {
            if (interpreter.ExecutionContext.State.DeclaredTypeOf(location) != type)
                throw new VBCompileErrorException(ExpressionExecutor.TypeCharacterMismatch);
            if (type == Vb6Value.ValueType.String)
                throw new VBCompileErrorException("Type mismatch");
            return name;
        }
        if (currentModule.PrePass.RequireVariableDefinitions)
            throw new VBVariableNotDefinedException(name);
        // An undeclared `$` counter, and a Next naming an undeclared variable, were not measured.
        if (!declare || type == Vb6Value.ValueType.String)
            throw new NotImplementedException($"`{name}{hint.GetText()}` on a For or Next it does not declare is not implemented (#739)");
        interpreter.ExecutionContext.AllocUndeclared(currentEnv, name, new Vb6Value(type), type);
        return name;
    }

    // A Single, Double, Currency or Date counter steps in its own type, and so may take a fraction (#983).
    private static bool SteppedInItsType(Vb6Value.ValueType t) =>
        t == Vb6Value.ValueType.Single || t == Vb6Value.ValueType.Double || t == Vb6Value.ValueType.Currency || t == Vb6Value.ValueType.Date;

    /// <summary>
    /// A For whose counter is a Variant, or a Single, Double, Currency or Date, measured on vb6.exe for #983, native and p-code.
    /// <para>
    /// The counter starts at the start and the step is added to it each time round, in the loop's type, so a Double's
    /// tenths accumulate: <c>For x = 1 To 2 Step 0.1</c> runs 10 passes, its eleventh value being just over 2. The body runs
    /// while the counter is at or below the limit (at or above it for a negative step), and the counter is left at the
    /// value that failed. A Step of 0 runs for ever while the counter is within the limit.
    /// </para>
    /// <para>
    /// A Single adds in Double: the step and the limit are Singles, but the sum is tested against the limit before it is
    /// rounded into the counter. That is p-code's answer, and HexIDE's. Native code rounds the sum into a Single first, so
    /// <c>For x = 0.1 To 0.5 Step 0.1</c> runs 5 passes built native and 4 as p-code (and in the IDE).
    /// </para>
    /// </summary>
    private async Task<ControlFlow> RunForInType(VB6Parser.ForNextStmtContext context, string variable, IByRefTarget? field,
        Func<Task<IByRefTarget>>? resolveCounter,
        Vb6Value.ValueType type, Vb6Value from, Vb6Value to, Vb6Value step, bool variant)
    {
        // A Variant's counter widens when a step overflows its type, as Variant arithmetic does: a Byte counter goes on past
        // 255 as an Integer, and an Integer one past 32767 as a Long (measured, #983, p-code).
        Vb6Value InLoop(Vb6Value v) => variant ? VbNumeric.Narrow(v, type, context).AsVariantSubtype() : VbNumeric.Narrow(v, type, context);
        var counter = InLoop(from);
        var limit = InLoop(to);
        var by = InLoop(step);
        var up = VbNumeric.CompareNumbers(by, new Vb6Value(0), context) >= 0;
        StoreForCounter(variable, field, counter);
        return await ContinueForInType(context, variable, resolveCounter, counter, counter, limit, by, variant, up, atBody: false);
    }

    private async Task<ControlFlow> ContinueForInType(VB6Parser.ForNextStmtContext context, string variable, Func<Task<IByRefTarget>>? resolveCounter,
        Vb6Value counter, Vb6Value tested, Vb6Value limit, Vb6Value by, bool variant, bool up, bool atBody, bool atNext = false)
    {
        var block = context.block();
        Func<Task<ControlFlow>> resumeLoop = () => ContinueForInType(context, variable, resolveCounter, counter, tested, limit, by, variant, up, atBody: true);
        Func<Task<ControlFlow>> resumeNext = () => ContinueForInType(context, variable, resolveCounter, counter, tested, limit, by, variant, up, atBody: true, atNext: true);
        while (atBody || (up ? VbNumeric.CompareNumbers(tested, limit, context) <= 0 : VbNumeric.CompareNumbers(tested, limit, context) >= 0))
        {
            atBody = false;
            if (atNext)
            {
                atNext = false;
                await LineGate(context.NEXT());
            }
            else if (block == null)
            {
                // An empty body has no statement of its own at which an abort can reach a Step 0 loop.
                if (interpreter.Ending || interpreter.DebugController is { IsAborting: true })
                    throw new Debugging.StopExecutionSignal();
                await LineGate(context.NEXT());
            }
            else
            {
                if (await RunLoopBodyOnce(block, context.NEXT(), resumeLoop) is { } left)
                    return left;
            }
            erlLine = context.NEXT().Symbol.Line;
            try
            {
                var field = resolveCounter is null ? null : await resolveCounter();
                // Next reads the counter back as the body left it, whatever its type (measured, #841 and #7845).
                if (TryReadForCounter(variable, field, out var held))
                    counter = variant ? VariantForCounter(held, context) : held;
                (counter, tested) = ForNextValue(counter, by, context);
                StoreForCounter(variable, field, counter);
            }
            catch (VBRunTimeException ex) when (TrapsWithLabel)
            {
                // Next is the statement that raised, so Resume runs it again and not the whole loop, as a fault in the body
                // is resumed where it was raised (#5972). Resume Next leaves the loop.
                await RecordResume(ex, new ConstructResumeFrame(() =>
                    replayingResume is { Next: true } ? Task.FromResult(ControlFlow.Nothing) : resumeNext()));
                throw;
            }
        }
        return default;
    }

    /// <summary>What Next adds the step to when the body left a Variant counter holding <paramref name="held"/> (measured,
    /// #7845, native and p-code): a String is the Double it spells, True is -1 and Empty 0, both Integers, and a number or a
    /// Date is itself. Null is 94. An object, with a default member or not, Nothing, an array, an Error value and text that
    /// isn't a number are 13.</summary>
    private static Vb6Value VariantForCounter(Vb6Value held, ParserRuleContext context)
    {
        if (VbNumeric.IsCoreNumeric(held.Type) || held.Type == Vb6Value.ValueType.Decimal || held.Type == Vb6Value.ValueType.Date)
            return held;
        if (held.Type == Vb6Value.ValueType.Null)
            throw new VBRunTimeException(context, VBStandardError.InvalidUseOfNull);
        if (held.Type == Vb6Value.ValueType.EmptyVariant || held.Type == Vb6Value.ValueType.Boolean)
            return new Vb6Value((int)ForNumber(held)).AsVariantSubtype();
        if (held.Type != Vb6Value.ValueType.String)
            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        try
        {
            return new Vb6Value(VB6BuiltIns.ToNum(held)).AsVariantSubtype();
        }
        catch (VBRunTimeException e)
        {
            throw new VBRunTimeException(context, e.Error);
        }
    }

    /// <summary>The counter plus the step, in the counter's type, and the value the limit is tested against: the same,
    /// except for a Single, whose sum is tested in Double before it is rounded into the counter (p-code, measured, #983).</summary>
    private static (Vb6Value Counter, Vb6Value Tested) ForNextValue(Vb6Value counter, Vb6Value step, ParserRuleContext context)
    {
        if (counter.Type == Vb6Value.ValueType.Single && step.Type == Vb6Value.ValueType.Single)
        {
            var sum = (double)(float)counter.Value! + (float)step.Value!;
            return (new Vb6Value((float)sum), new Vb6Value(sum));
        }
        var next = VbNumeric.Add(counter, step, context);
        return (next, next);
    }

    /// <summary>
    /// The type a Variant counter takes, from the start, the limit and the step together, in the result table of <c>+</c>
    /// (measured, #983, native and p-code): <c>0 To 1 Step 0.1</c> is a Double from the first pass, <c>1 To 50000 Step 24999</c>
    /// a Long, <c>0@ To 1 Step 0.25</c> a Currency, <c>0& To 1 Step 0.25!</c> a Double, and a Date beside any number a Date.
    /// A String is read as a Double, and a Boolean or Empty as an Integer. With no Step clause, p-code takes the type from the
    /// start and the limit alone, so <c>CByte(1) To CByte(3)</c> counts in Bytes, where native code counts in Integers.
    /// <para>
    /// One p-code answer is not followed: a Decimal start with no Step clause gives p-code a counter that reads as a Date
    /// (<c>For x = CDec(0) To 2</c> counts 00:00:00, 31/12/1899, 01/01/1900). Native code counts Decimals, as it does with any
    /// Step clause, and so does HexIDE, as VB6 plainly meant (the Fidelity Principle).
    /// </para>
    /// </summary>
    private static Vb6Value.ValueType ForVariantType(Vb6Value from, Vb6Value to, Vb6Value? step, ParserRuleContext context)
    {
        var type = ForSumType(ForOperandType(from.Type), ForOperandType(to.Type), context);
        return step is { } s ? ForSumType(type, ForOperandType(s.Type), context) : type;
    }

    private static Vb6Value.ValueType ForOperandType(Vb6Value.ValueType t) =>
        t == Vb6Value.ValueType.Boolean || t == Vb6Value.ValueType.EmptyVariant ? Vb6Value.ValueType.Integer
        : t == Vb6Value.ValueType.String ? Vb6Value.ValueType.Double : t;

    // The result table of + for two numeric types (docs/vb6-fidelity-oracle/verified-findings.md, "+ and -"): the wider of the two, except that
    // a Long beside a Single is a Double. A Date beside any number is a Date. A Date beside a Decimal was not measured.
    private static Vb6Value.ValueType ForSumType(Vb6Value.ValueType a, Vb6Value.ValueType b, ParserRuleContext context)
    {
        if (a == b)
            return a;
        if (a == Vb6Value.ValueType.Date || b == Vb6Value.ValueType.Date)
            return a == Vb6Value.ValueType.Decimal || b == Vb6Value.ValueType.Decimal
                ? throw new NotImplementedException("A For loop that mixes a Date and a Decimal is not supported: what VB6 does "
                    + "with that pair was not measured.")
                : Vb6Value.ValueType.Date;
        if (a == Vb6Value.ValueType.Long && b == Vb6Value.ValueType.Single || a == Vb6Value.ValueType.Single && b == Vb6Value.ValueType.Long)
            return Vb6Value.ValueType.Double;
        return ForRank(a) >= ForRank(b) ? a : b;
    }

    private static int ForRank(Vb6Value.ValueType t) =>
        t == Vb6Value.ValueType.Byte ? 0
        : t == Vb6Value.ValueType.Integer ? 1
        : t == Vb6Value.ValueType.Long ? 2
        : t == Vb6Value.ValueType.Single ? 3
        : t == Vb6Value.ValueType.Double ? 4
        : t == Vb6Value.ValueType.Currency ? 5
        : 6;

    /// <summary>A For loop's start, limit or step. A numeric or Date counter's is converted into the counter's declared type
    /// as a store into it would convert (banker's rounding, 6 on overflow, 13 for text that is not a number). A Variant
    /// counter's keeps its own type, a String being read as the Double it spells (measured: <c>"1" To "2" Step "0.5"</c>
    /// counts 1, 1.5 and 2 as Doubles). Anything that is not a number is 13.</summary>
    private async Task<Vb6Value> ForBound(VB6Parser.ValueStmtContext bound, VB6Parser.ForNextStmtContext context, Vb6Value.ValueType? counterType)
    {
        if (counterType is not { } type || !VbNumeric.IsCoreNumeric(type) && type != Vb6Value.ValueType.Date)
            return ForOperandAsNumber(await ForOperand(bound, context), context);
        return VbNumeric.CoerceOnStore(await expressionExecutor.EvaluateScalarFast(bound), type, context);
    }

    // A bound that the loop's type can be told from: a number, or a String, which counts as a Double whatever it spells.
    private async Task<Vb6Value> ForOperand(VB6Parser.ValueStmtContext bound, VB6Parser.ForNextStmtContext context)
    {
        var value = await expressionExecutor.EvaluateScalarFast(bound);
        return value.Type == Vb6Value.ValueType.String || value.Type == Vb6Value.ValueType.Boolean || value.Type == Vb6Value.ValueType.EmptyVariant
            || Vb6Value.TryNumericToDouble(value, out _) ? value : throw new VBRunTimeException(context, value.IsNull ? VBStandardError.InvalidUseOfNull : VBStandardError.TypeMismatch);
    }

    private static Vb6Value ForOperandAsNumber(Vb6Value value, VB6Parser.ForNextStmtContext context)
    {
        if (value.Type != Vb6Value.ValueType.String)
            return value;
        try
        {
            return new Vb6Value(VB6BuiltIns.ToNum(value));
        }
        catch (VBRunTimeException e)
        {
            throw new VBRunTimeException(context, e.Error);
        }
    }

    // A bound as a number, for the loop state a header that raised steps by: a Boolean as -1 or 0, Empty as 0, a Date as
    // its serial.
    private static double ForNumber(Vb6Value v) =>
        v.Type == Vb6Value.ValueType.EmptyVariant ? 0
        : v.Value is bool b ? (b ? -1 : 0)
        : Vb6Value.TryNumericToDouble(v, out var d) ? d : 0;

    private static NotImplementedException FractionalForRefused() =>
        new("A For loop with a fractional start, limit or step is not supported for a Boolean or String counter: only "
            + "whole numbers are.");

    /// <summary>
    /// A For whose start, limit or step raised under Resume Next (measured, #839). VB6 goes on at the body's first
    /// statement, so the body runs once with the counter never assigned.
    /// <para>
    /// A Variant counter's Next then raises 92, "For loop not initialized", and the loop ends, in native code and p-code
    /// alike, leaving the counter as it was.
    /// </para>
    /// <para>
    /// A typed counter's Next carries on with loop state that was never set this time: the counter as the body left it,
    /// plus the step, tested against the limit. A limit or step not evaluated is the value this statement last had in
    /// this call, or 0 if it has not run before. Nor is a limit kept when the step after it raises (#8420). So a raised step is a
    /// <c>Step 0</c>, which loops for ever while the counter is within that limit, as at 0 on the first run; both compiled forms do
    /// that, and so does this. Without a Step clause the step is 1 for
    /// an Integer or Long counter. A Byte, Single, Double, Currency or Date counter takes the step this statement last
    /// evaluated, which is 1 after an earlier pass and 0 before one, so `For b = 1 To Boom()` with a Byte `b` at 0 loops
    /// for ever (measured, p-code). A counter of any other type is refused: none was measured.
    /// </para>
    /// <para>
    /// That is p-code's behaviour. HexIDE follows it because it evaluates the three in p-code's order, and because the
    /// VB6 IDE runs a program as p-code. Native code evaluates the limit and step before the start, and steps by 0 for any
    /// counter whose step was not evaluated, so it differs where the start or limit raised. Wherever the two compiled
    /// forms agree, this agrees with both.
    /// </para>
    /// </summary>
    private async Task<ControlFlow> RunUninitialisedFor(VB6Parser.ForNextStmtContext context, string counter,
        Func<Task<IByRefTarget>>? resolveCounter, Vb6Value.ValueType? counterType, (double Limit, double Step, Vb6Value.ValueType? Type) state,
        bool atNext = false)
    {
        var block = context.block();
        Func<Task<ControlFlow>> resumeLoop = () => RunUninitialisedFor(context, counter, resolveCounter, counterType, state);
        var (limit, lastStep, lastType) = state;
        while (true)
        {
            // The body may be empty, and a Step 0 loop then has no statement of its own at which an abort can reach it.
            if (interpreter.Ending || interpreter.DebugController is { IsAborting: true })
                throw new Debugging.StopExecutionSignal();
            if (atNext)
            {
                atNext = false;
                await LineGate(context.NEXT());
                erlLine = context.NEXT().Symbol.Line;
            }
            else if (await RunLoopBodyOnce(block, context.NEXT(), resumeLoop) is { } left)
                return left;

            try
            {
                var field = resolveCounter is null ? null : await resolveCounter();
                var declared = field is null ? counterType : field.DeclaredType;
                // A Variant counter goes on as the loop before left it, where there was one (measured, #8420).
                if ((declared ?? lastType) is not { } type || IsAnArgument(context.counterMember))
                    throw new VBRunTimeException(context, VBStandardError.ForLoopNotInitialized);

                // In p-code a header that raised still steps by 1 when there is no Step clause, but only for an Integer or
                // Long counter. Every other type steps by the step it last evaluated, 0 before it has (measured).
                var impliedStep = context.valueStmt(2) is null
                    && (type == Vb6Value.ValueType.Integer || type == Vb6Value.ValueType.Long);
                var step = impliedStep ? 1 : lastStep;
                if (declared is null || SteppedInItsType(type))
                {
                    // A Single, Double, Currency or Date counter steps in its own type, as an evaluated header's does (#983).
                    var limitValue = VbNumeric.Narrow(new Vb6Value(limit), type, context);
                    var stepValue = VbNumeric.Narrow(new Vb6Value(step), type, context);
                    TryReadForCounter(counter, field, out var held);
                    var (stored, tested) = declared is null
                        ? ForNextValue(VariantForCounter(held, context), stepValue.AsVariantSubtype(), context)
                        : ForNextValue(VbNumeric.Narrow(held, type, context), stepValue, context);
                    StoreForCounter(counter, field, stored, context);
                    var order = VbNumeric.CompareNumbers(tested, limitValue, context);
                    if (step >= 0 ? order > 0 : order < 0)
                        return ControlFlow.Nothing;
                    continue;
                }

                var next = AdvanceForCounter(context, counter, (long)step, field: field);
                if (!(step >= 0 ? next <= limit : next >= limit))
                    return ControlFlow.Nothing;
            }
            catch (VBRunTimeException ex) when (context.counterMember is not null && TrapsWithLabel)
            {
                // P-code retries Next with the loop state left by the failed header (#7884).
                await RecordResume(ex, new ConstructResumeFrame(() => replayingResume is { Next: true }
                    ? Task.FromResult(ControlFlow.Nothing)
                    : RunUninitialisedFor(context, counter, resolveCounter, counterType, state, atNext: true)));
                throw;
            }
        }
    }

    // Next reads the counter as the body left it (#841). Unmeasured non-integral/nonnumeric body stores
    // keep the normal loop's previous advancement; a raised-header loop keeps its existing refusal.
    private long AdvanceForCounter(VB6Parser.ForNextStmtContext context, string counter, long step, long? previous = null,
        IByRefTarget? field = null)
    {
        TryReadForCounter(counter, field, out var current);
        long value;
        if ((previous is null || VbNumeric.IsCoreNumeric(current.Type)) && expressionExecutor.TryUnpack(current, out double c)
            && c == Math.Truncate(c))
            value = (long)c;
        else if (previous is { } fallback)
            value = fallback;
        else
            throw FractionalForRefused();
        var next = value + step;
        StoreForCounter(counter, field, ForCounterValue(next), context);
        return next;
    }

    private bool TryReadForCounter(string variable, IByRefTarget? field, out Vb6Value value)
    {
        if (field is null)
            return interpreter.ExecutionContext.TryGetVariable(currentEnv, variable, out value);
        value = field.Read();
        return true;
    }

    private void StoreForCounter(string variable, IByRefTarget? field, Vb6Value value, ParserRuleContext? context = null)
    {
        if (field is UdtFieldRef udtField)
            udtField.Bag.TrySet(udtField.Name, value, context);
        else if (field is not null)
            field.Write(value);
        else
            interpreter.ExecutionContext.TryUpdateVariable(currentEnv, variable, value, context);
    }

    /// <summary>
    /// A For Each whose collection raised, or could not be walked, under Resume Next (measured, #839, native and p-code
    /// alike). The body runs once with the element as it was; then Next raises 92 and the loop ends. Next empties the
    /// element first unless the collection is declared as an array.
    /// </summary>
    private async Task<ControlFlow> RunUninitialisedForEach(VB6Parser.ForEachStmtContext context, ForEachVariable variable, bool emptiesElement)
    {
        var enclosing = uninitialisedForEach;
        uninitialisedForEach = context;
        try
        {
            if (await RunLoopBodyOnce(context.block(), context.NEXT(),
                    () => RunUninitialisedForEach(context, variable, emptiesElement)) is { } left)
                return left;
            await PrepareForEach(context, variable);
            if (emptiesElement && variable.Object == LoopObject.None)
                await EndForEachVariable(context, variable);
            throw new VBRunTimeException(context, VBStandardError.ForLoopNotInitialized);
        }
        finally
        {
            uninitialisedForEach = enclosing;
        }
    }

    /// <summary>Run a loop body once. Null when it reaches its <c>Next</c>; otherwise
    /// the flow that left it, with an <c>Exit For</c> spent here.</summary>
    private async Task<ControlFlow?> RunLoopBodyOnce(VB6Parser.BlockContext? block, ITerminalNode next,
        Func<Task<ControlFlow>> resume)
    {
        ControlFlow ret;
        try
        {
            ret = block == null ? ControlFlow.Nothing : await Visit(block);
        }
        catch (VBRunTimeException ex) when (HasResumeFrames(ex))
        {
            await RecordResume(ex, new ConstructResumeFrame(resume));
            throw;
        }
        if (ret == ControlFlow.ExitFor)
            return ControlFlow.Nothing;
        if (ret != ControlFlow.Nothing)
            return ret;
        await LineGate(next);
        erlLine = next.Symbol.Line;
        return null;
    }

    private static bool HasEmptyBrackets(VB6Parser.ICS_S_ProcedureOrArrayCallContext call) =>
        call.argsCall().Length == 0 && call.LPAREN().Length == 1 && call.dictionaryCallStmt() is null;

    /// <summary>
    /// The array in <c>For Each x In a()</c>, which VB6 SP6 takes for <c>a</c> itself when it's declared as one (#8914). In a Variant that
    /// holds an array it raises 9. Null for anything else, such as a function's call, which in the function itself is a call too: only its
    /// bare name is what it has for its value so far (measured).
    /// </summary>
    private Vb6Value? WholeArrayInBrackets(VB6Parser.ImplicitCallStmt_InStmtContext call)
    {
        if (call.iCS_S_ProcedureOrArrayCall() is not { } brackets || !HasEmptyBrackets(brackets)
            || brackets.ambiguousIdentifier()?.GetText() is not { } name
            || string.Equals(currentEnv.ReturnName, name, StringComparison.OrdinalIgnoreCase) || !currentEnv.TryGetVariableLocation(name, out var slot)
            || !interpreter.ExecutionContext.TryInspectVariable(currentEnv, name, out var value)
            || value.Value is not VBArray)
            return null;
        return interpreter.ExecutionContext.State.IsDeclaredArray(slot) && !currentEnv.VariantParameters.Contains(name)
            ? value : throw new VBRunTimeException(VBStandardError.SubscriptOutOfRange);
    }

    /// <summary>
    /// Whether a raised collection's declaration is not an array (#969). Read only existing slots and member
    /// tables: evaluating the expression again could repeat the error or its side effects. Null means unavailable.
    /// </summary>
    private bool? DeclaredOtherThanAnArray(VB6Parser.ImplicitCallStmt_InStmtContext call, bool refuseScalar = false)
    {
        var name = call?.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier()?.GetText()
                   ?? call?.iCS_S_ProcedureOrArrayCall()?.ambiguousIdentifier()?.GetText();
        if (name is not null)
        {
            if (currentEnv.TryGetVariableLocation(name, out var slot))
                return SlotIsNotArray(currentEnv, name, slot,
                    call?.iCS_S_ProcedureOrArrayCall() is { } brackets && !HasEmptyBrackets(brackets), refuseScalar);
            return interpreter.TryResolveProcedure(name, currentModule, out var home, out var proc)
                ? ProcedureIsNotArray(proc, home, refuseScalar) : null;
        }
        if (call?.iCS_S_MembersCall() is not { } members
            || members.dictionaryCallStmt() is not null
            || members.iCS_S_VariableOrProcedureCall() is not { } lead
            || lead.typeHint() is not null || lead.dictionaryCallStmt() is not null)
            return null;
        var chain = members.iCS_S_MemberCall();
        if (chain.Length != 1)
            return null;
        var member = chain[0];
        if (member.iCS_S_ProcedureOrArrayCall() is { } indexed
            && (indexed.argsCall().Length > 1 || indexed.dictionaryCallStmt() is not null)
            || member.iCS_S_VariableOrProcedureCall()?.dictionaryCallStmt() is not null)
            return null;
        var memberName = member.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier()?.GetText()
                         ?? member.iCS_S_ProcedureOrArrayCall()?.ambiguousIdentifier()?.GetText();
        if (memberName is null)
            return null;
        var leadName = lead.ambiguousIdentifier().CachedText();
        if (interpreter.ExecutionContext.TryInspectVariable(currentEnv, leadName, out var target))
        {
            var state = interpreter.ExecutionContext.State;
            var hasReceiver = currentEnv.TryGetVariableLocation(leadName, out var receiver);
            if (hasReceiver && (state.IsVariant(receiver) || currentEnv.VariantParameters.Contains(leadName)
                || state.DeclaredViewOf(receiver) == "Object" || state.ReceiverReadViewOf(receiver) == "Object"))
                return true; // #3213: a late-bound member has compile-time type Variant, whatever its implementation.
            var instance = target.Value as VbObject;
            ModuleInfo owner;
            if (instance is not null)
            {
                memberName = VbInterface.ResolveMember(target, instance, memberName);
                if (memberName is null)
                    return null;
                owner = instance.ClassDef;
            }
            else if (!hasReceiver || state.DeclaredClassOf(receiver) is not { } declaredClass
                || !interpreter.Modules.TryGet(declaredClass, out owner!))
                return null;
            var table = owner.PrePass;
            if (table.Procedures.TryGetValue(memberName, out var method))
                return ProcedureIsNotArray(method, owner, refuseScalar);
            if (table.Properties.TryGetValue(memberName, out var property) && property.Get is { } getter)
                return ProcedureIsNotArray(getter, owner, refuseScalar);
            var memberEnv = instance?.InstanceEnv ?? owner.ModuleEnv;
            if (memberEnv.TryGetVariableLocation(memberName, out var location))
                return SlotIsNotArray(memberEnv, memberName, location,
                    member.iCS_S_ProcedureOrArrayCall() is not null, refuseScalar, template: instance is null);
            return null;
        }
        if (interpreter.TryResolveQualifier(leadName, currentModule, out var qualifier) && qualifier.Module is { } module
            && module.PrePass.Procedures.TryGetValue(memberName, out var qualified)
            && (!qualified.IsPrivate || ReferenceEquals(module, currentModule)))
            return ProcedureIsNotArray(qualified, module, refuseScalar);
        return null;
    }

    private bool SlotIsNotArray(ExecutionEnvironment env, string name, int location, bool indexed, bool refuseScalar, bool template = false)
    {
        var state = interpreter.ExecutionContext.State;
        var array = state.IsDeclaredArray(location);
        var type = state.DeclaredTypeOf(location);
        // A class template's untouched field placeholders carry their declared base type before any instance exists.
        if (template && interpreter.ExecutionContext.TryInspectVariable(env, name, out var placeholder))
            type = placeholder.Type;
        if (indexed && array && interpreter.ExecutionContext.TryInspectVariable(env, name, out var value)
            && value.Value is VBArray elements)
            type = elements.ElementType;
        if (refuseScalar && (!array || indexed) && !env.VariantParameters.Contains(name)
            && type is { } declared && !CollectionType(declared))
            throw new VBCompileErrorException("For Each may only iterate over a collection object or an array");
        // What a Variant parameter stands for may be declared as an array, and the parameter isn't (measured, #9024).
        return indexed || !array || env.VariantParameters.Contains(name);
    }

    private static bool CollectionType(Vb6Value.ValueType type) => type.IsArray
        || type == Vb6Value.ValueType.EmptyVariant || type == Vb6Value.ValueType.Object;

    // A function declared as any object compiles, and whether that can be walked shows as the loop starts: a class with no enumerator raises 438
    // (measured).
    private bool? ProcedureIsNotArray(ProcedureInfo procedure, ModuleInfo owner, bool refuseScalar)
    {
        if (refuseScalar && !procedure.ReturnsObject && !CollectionType(procedure.ReturnType)
            && !(procedure.ReturnUdtTypeName is { } type && interpreter.IsObjectType(type, owner)))
            throw new VBCompileErrorException("For Each may only iterate over a collection object or an array");
        return procedure.Body?.Parent switch
        {
            VB6Parser.FunctionStmtContext function => function.asTypeClause()?.type().LPAREN() == null,
            VB6Parser.PropertyGetStmtContext getter => getter.asTypeClause()?.type().LPAREN() == null,
            _ => null
        };
    }

    // A For counter value with VB6-faithful typing: an integer magnitude picks Integer vs Long via Vb6Value's
    // magnitude rule (oracle: 12 → Integer, 50001 → Long); a value beyond Long range is a Double, matching VB6's
    // promotion of an out-of-Long-range loop to a Double counter.
    private static Vb6Value ForCounterValue(long v)
        => v is >= int.MinValue and <= int.MaxValue ? new Vb6Value((int)v) : new Vb6Value((double)v);

    public override async Task<ControlFlow> VisitGoSubStmt(VB6Parser.GoSubStmtContext context)
    {
        return await GoSub(context.valueStmt().GetText(), context);
    }

    private async Task<ControlFlow> GoSub(string label, ParserRuleContext context)
    {
        if (bodyLabels is null)
            throw new NotImplementedException("GoSub not implemented");
        var start = ResolveLabel(bodyLabels, label);
        if (gosubDepth >= MaxGoSubDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new VBRunTimeException(context, VBStandardError.OutOfStackSpace);
        gosubDepth++;
        try
        {
            return await RunPass(start, nested: true, null);
        }
        catch (Exception signal) when (signal is VBRunTimeException or VBCompileErrorException or Debugging.StopExecutionSignal)
        {
            // As RunProcedure does for a procedure (#3247, #3250), and for the same two reasons. Every await rethrows what
            // passes it, appending to the trace it carries, so a 28 leaving 8,000 nested passes took 149 s to reach the
            // caller's handler, and 2,000 took 4.5 s (Debug, measured). A fresh throw keeps only this pass's trace; the
            // object is the same, so Err and Erl are untouched. And under a debugger's time slice, the continuations of
            // passes it left waiting run inline inside one another as the error unwinds: a yield every few passes starts
            // that nesting again from the dispatcher.
            if (interpreter.DebugController is not null && SynchronizationContext.Current is not null
                && gosubDepth % BasicInterpreter.UnwindYieldEvery == 0)
                await Task.Yield();
#pragma warning disable CA2200 // Rethrow to preserve stack details: resetting it is the point.
            throw signal;
#pragma warning restore CA2200
        }
        finally
        {
            gosubDepth--;
        }
    }

    public override async Task<ControlFlow> VisitGoToStmt(VB6Parser.GoToStmtContext context) =>
        GoTo(context.valueStmt().GetText(), context);

    private static ControlFlow GoTo(string label, ParserRuleContext context)
    {
        // A control-signal exception so it unwinds arbitrary nesting up to the procedure-body pc-driver, which
        // repositions to the target label. (Labels are top-level statements of the body.)
        throw new GoToSignal(label, context);
    }

    /// <summary>
    /// Whether the condition of an <c>If</c>, <c>ElseIf</c>, <c>While</c> or <c>Do</c> holds. Null and Empty do not; any
    /// other value is read as <c>CBool</c> reads it, so a number holds when it is not 0, a string when it reads as True or
    /// as a number that is not 0, and any other string, or an Error value, raises 13. Measured for every form, native and
    /// in the IDE (#847): <c>If Len(s) Then</c>, <c>If InStr(s, "x") Then</c> and <c>If flags And 4 Then</c> are ordinary
    /// VB6, and HexIDE refused all of them. An object is read as an operand is (<see cref="ObjectAsValue"/>), so
    /// <c>If Err Then</c> is <c>If Err.Number Then</c> (measured: Then after an error, Else after <c>Err.Clear</c>).
    /// </summary>
    private async Task<bool> ConditionHolds(Antlr4.Runtime.Tree.IParseTree condition, Antlr4.Runtime.ParserRuleContext statement)
    {
        var operand = await expressionExecutor.EvaluateValueFast(condition);
        try
        {
            // An object is read here rather than by EvaluateScalar, so that its 438 names the statement as the 13 and
            // 91 below do, not the operand.
            var value = ObjectAsValue.Scalar(await interpreter.ResolveDefaultMember(operand, callerFrames: stmtFrames), null);
            // An object or a control whose default member is Null is 94, where a Null itself is False (measured).
            if (value.IsNull && !operand.IsNull)
                throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
            // Null is False, where CBool raises 94 (measured). Empty is False to CBool already; it is named here because
            // it is half of the measured rule.
            if (value.IsNull || value.Type == Vb6Value.ValueType.EmptyVariant)
                return false;
            if (value.Type == Vb6Value.ValueType.Error)
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            return VB6BuiltIns.CBool(value).Value is true;
        }
        catch (VBRunTimeException ex)
        {
            // CBool and Scalar have no statement to name; the condition's does, for the error dialog and
            // get_last_runtime_error.
            throw ex.At(statement);
        }
    }

    public override async Task<ControlFlow> VisitBlockIfThenElse(VB6Parser.BlockIfThenElseContext context)
    {
        // Whichever branch ran, or none, the statement ends on its End If (measured, #8254).
        Task<ControlFlow> VisitBranch(VB6Parser.BlockContext? block) => RunBranch(block, context.END_IF());
        if (ResumedBlock(context) is { } resumed)
            return await VisitBranch(resumed);
        // A condition that raised under Resume Next enters its own branch, the Then or the ElseIf it was testing (null; see
        // ConditionMet).
        var thenBlock = context.ifBlockStmt().ifBlockBody()?.block();
        if (await ConditionMet(context.ifBlockStmt().ifConditionStmt().valueStmt(), context, () => VisitBranch(thenBlock)) is not false)
            return await VisitBranch(thenBlock);

        foreach (var elseIf in context.ifElseIfBlockStmt())
        {
            var branch = elseIf.ifBlockBody()?.block();
            await LineGate(elseIf.Start);
            if (await ConditionMet(elseIf.ifConditionStmt().valueStmt(), elseIf, () => VisitBranch(branch)) is not false)
                return await VisitBranch(branch);
        }

        if (context.ifElseBlockStmt() is not { } elseBlock)
            return await VisitBranch(null);
        await LineGate(elseBlock.Start);
        return await VisitBranch(elseBlock.ifBlockBody()?.block());
    }

    // A branch may be empty, and the grammar then gives it no block. A condition that raised enters even an empty one, and
    // runs nothing (measured: `If Boom() > 0 Then` with an empty Then and an Else runs neither, #839).
    // One that ran to its end comes to the line that closes the construct. One that was left, by an Exit or a GoTo, doesn't.
    private async Task<ControlFlow> RunBranch(VB6Parser.BlockContext? block, ITerminalNode closer)
    {
        var left = block is null ? ControlFlow.Nothing : await Visit(block);
        if (left == ControlFlow.Nothing)
            await LineGate(closer);
        return left;
    }

    /// <summary>
    /// <see cref="ConditionHolds"/>, or null when the condition raised under <c>On Error Resume Next</c>. VB6 goes on at
    /// the next statement, and for a block statement that is the first one inside it: the branch the condition guarded,
    /// or a pre-tested loop's body, with the condition asked again next time round. A post-tested loop's next statement
    /// is the one after <c>Loop</c>. Measured in native code and p-code alike, which agree on all of it (#839). Under any
    /// other handling the error propagates as before, and so does a refusal, which is not a run-time error.
    /// </summary>
    private async Task<bool?> ConditionMet(Antlr4.Runtime.Tree.IParseTree condition, Antlr4.Runtime.ParserRuleContext statement,
        Func<Task<ControlFlow>>? resumeNext = null)
    {
        // A pre-tested loop's condition, asked again, is on the Do or While line; a Loop Until's and an ElseIf's on their own.
        erlLine = (condition as Antlr4.Runtime.ParserRuleContext ?? statement).Start.Line;
        while (true)
        {
            try
            {
                return await ConditionHolds(condition, statement);
            }
            // Located at the condition, where a halt stops (#955): the statement loop around it would say the statement's line.
            catch (Exception ex) when (ErrorPlace.Note(ex, currentModule.Name, (condition as Antlr4.Runtime.ParserRuleContext ?? statement).Start.Line, PlaceProcedure))
            {
                throw;
            }
            catch (VBRunTimeException ex) when (ResumesNext)
            {
                CaptureError(ex);
                return null;
            }
            catch (VBRunTimeException ex) when (HaltsHere(ex))
            {
                // The condition alone runs again: an ElseIf's without the conditions before it, a Loop Until's without
                // another pass through the body.
                _suspendedAtTopLevel = false;
                if (!await Halt(ex, (condition as Antlr4.Runtime.ParserRuleContext ?? statement).Start.Line))
                    throw;
            }
            catch (VBRunTimeException ex) when (resumeNext is not null && TrapsWithLabel)
            {
                await RecordResume(ex, new HeaderResumeFrame(resumeNext));
                throw;
            }
        }
    }

    public override async Task<ControlFlow> VisitInlineIfThenElse(VB6Parser.InlineIfThenElseContext context)
    {
        if (ResumeFrameAtEntry is BlockResumeFrame { Body: VB6Parser.InlineIfBodyContext resumed }
            && ReferenceEquals(resumed.Parent, context))
            return await RunInlineBranch(resumed);
        // A condition that raised under Resume Next runs the Then part (null; see ConditionMet).
        var conditionMet = await ConditionMet(context.ifConditionStmt(), context, () => RunInlinePart(context, then: true)) is not false;
        return await RunInlinePart(context, conditionMet);
    }

    private async Task<ControlFlow> RunInlinePart(VB6Parser.InlineIfThenElseContext context, bool then)
    {
        if ((then ? context.thenTarget : context.elseTarget) is { } target)
            return GoTo(target.GetText(), context);

        // A branch is a colon-joined RUN of statements, not one statement. Measured: `If False Then A : B`
        // runs neither — the whole tail belongs to the Then. Running only the first and letting the rest
        // fall through would silently execute code the program said not to.
        var branch = then ? context.thenBody : context.elseBody;
        return branch is null ? ControlFlow.Nothing : await RunInlineBranch(branch);
    }

    /// <summary>Run every statement of one single-line-If branch, stopping the moment control leaves it —
    /// an `Exit For` or a `GoTo` inside a joined tail must not let the statements after it run.</summary>
    private async Task<ControlFlow> RunInlineBranch(VB6Parser.InlineIfBodyContext body)
    {
        var stmts = body.blockStmt();
        var canMove = _suspendedAtTopLevel;   // as at the If itself
        for (var i = ResumeIndex(body); i < stmts.Length; i++)
        {
            var stmt = stmts[i];
            // Nor a wait for what the statement before raised, so it is here too: Text1_Change finishes before the rest
            // of the tail runs (#766), and its fault or End then stops the tail below.
            if (interpreter.Events is { } events)
                await events.WaitForRaised();
            // Without this, `If True Then Text1.Text = "x": Label1.Caption = "Saved"` set the caption after Text1_Change had
            // faulted and ended the run.
            if (interpreter.Ending || interpreter.DebugController is { IsAborting: true })
                throw new Debugging.StopExecutionSignal();
            // Each statement after Then or Else is a stop of its own (measured, #8254).
            await LineGate(stmt.Start);
            _suspendedAtTopLevel = canMove;   // a Stop here takes a Set Next Statement where the If does (measured, #8468)
            ControlFlow flow;
            while (true)
            {
                try
                {
                    // Its temporary objects end with it, as in a block, and so before its error is recorded: a Class_Terminate with an
                    // On Error of its own left Err at 0 (measured, #9036).
                    stmtFrames.Push(new List<Vb6Value>());
                    try
                    {
                        flow = await VisitResuming(stmt);
                    }
                    finally
                    {
                        await interpreter.FlushFrame(stmtFrames.Pop());
                    }
                    break;
                }
                catch (Exception ex) when (Locate(ex, stmt)) { throw; }
                catch (VBCompileErrorException ex) when (CompileHaltsHere())
                {
                    _suspendedAtTopLevel = false;
                    if (!await HaltOnCompileError(ex, stmt.Start.Line))
                        throw;
                }
                catch (VBRunTimeException ex) when (ResumesNext)
                {
                    // On to the next statement of the line, as a block goes on to its next one (measured, #9036).
                    CaptureError(ex);
                    flow = ControlFlow.Nothing;
                    break;
                }
                catch (VBRunTimeException ex) when (HaltsHere(ex))
                {
                    // The statement alone runs again, not the statements before it on the line (#1011).
                    _suspendedAtTopLevel = false;
                    if (!await Halt(ex, stmt.Start.Line))
                        throw;
                }
                catch (VBRunTimeException ex) when (TrapsWithLabel)
                {
                    await RecordResume(ex, new BlockResumeFrame(body, i));
                    throw;
                }
            }
            await interpreter.ReleaseLetGo();
            if (flow != ControlFlow.Nothing)
                return flow;
            // A Set Next Statement made at a Stop on this line leaves the rest of it (measured: `If n = 0 Then Stop: n = n + 10`).
            if (_setNextTargetPc is not null)
                break;
        }
        return ControlFlow.Nothing;
    }

    public override Task<ControlFlow> VisitImplementsStmt(VB6Parser.ImplementsStmtContext context)
        // A declaration, not an executable statement: the PrePass recorded the claim, and the conformance
        // check runs at first instantiation. Reaching it again while re-running a class's top-level blocks
        // per instance must therefore do nothing at all.
        => Task.FromResult(ControlFlow.Nothing);

    /// <summary>
    /// <c>Input #</c> (#1521): each variable in turn takes the next field, read and converted for its type as
    /// <see cref="VbInput"/> says. At the end of the file it is 62, and a Variant is emptied first, where a typed variable
    /// keeps what it had (measured). Where they all store is worked out before any field is read (measured, #7977): in
    /// <c>Input #1, i, a(i)</c> the subscript is what <c>i</c> held before, and one out of range leaves the file where it was.
    /// </summary>
    public override async Task<ControlFlow> VisitInputStmt(VB6Parser.InputStmtContext context)
    {
        RequireHash(context.fileNumber(), "Input");
        var number = await FileNumber(context.fileNumber());
        var files = interpreter.BuiltIns.Files;
        var targets = new List<InputTarget>();
        foreach (var target in context.valueStmt())
        {
            var into = await InputTargetOf(target);
            if (into.IsArray || !VbInput.Reads(into.Type))
                throw new NotImplementedException($"Input # into {target.GetText()}, {(into.IsArray ? "an array" : $"a {into.Type}")}, is not implemented");
            targets.Add(into);
        }
        foreach (var into in targets)
        {
            if (files.ReadField(number, VbInput.ReadingFor(into.Type)) is not { } field)
            {
                if (into.Type is null)
                    await StoreInput(into, Vb6Value.Variant);
                throw new VBRunTimeException(into.Context, VBStandardError.InputPastEndOfFile);
            }
            await StoreInput(into, into.Type is { } typed ? VbInput.ToTyped(field, typed, into.Context) : VbInput.ToVariant(field));
        }
        return ControlFlow.Nothing;
    }

    /// <summary>
    /// Where <c>Input #</c> or <c>Line Input #</c> stores (#7977): a variable by its <paramref name="Name"/>, or the element or
    /// field <paramref name="Arg"/> stands for. <paramref name="Type"/> is the scalar type it's declared as, and null for a
    /// Variant. <paramref name="ThroughVariant"/> is a Variant parameter given a variable of that type.
    /// </summary>
    private readonly record struct InputTarget(VB6Parser.ValueStmtContext Context, string? Name, CallArg Arg, Vb6Value.ValueType? Type,
        bool IsArray = false, bool ThroughVariant = false, bool IsUdt = false);

    /// <summary>
    /// Finds where a value read from a file goes: a variable, an array's element or a Type's field, its subscripts worked out
    /// once. Anything else, a property or a class's own Public variable among them, is VB6's compile error "Variable required",
    /// and an object variable or a whole Type is "Type mismatch" (measured, #7977). <c>Mid</c>, <c>LSet</c> and <c>RSet</c> write to the
    /// same places (measured, #8404): <paramref name="refusal"/> is the compile error they give instead of Type mismatch, and
    /// <paramref name="takesUdt"/> is for LSet, which copies a whole Type.
    /// </summary>
    private async Task<InputTarget> InputTargetOf(VB6Parser.ValueStmtContext context, string refusal = TypeMismatchCompiled,
        bool takesUdt = false)
    {
        var name = context.GetText();
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^[A-Za-z][A-Za-z0-9_]*$"))
        {
            var arg = await expressionExecutor.ResolveByRef(context);
            // `k.AV(1)`: VB6 reads into a copy of the array a property gives, which nothing keeps, and refuses a property that
            // takes the argument itself (measured, #7977). The two aren't told apart here.
            if (arg is { Location: null, Ref: null } && context is VB6Parser.VsICSContext ics
                && ics.implicitCallStmt_InStmt()?.iCS_S_MembersCall()?.iCS_S_MemberCall() is [.., var last]
                && last.iCS_S_ProcedureOrArrayCall() is not null)
                throw new NotImplementedException($"Writing into {name} is not implemented: it isn't a variable");
            (arg, var operand) = RecordOperandOf(context, arg, forGet: true, objectRefused: refusal);
            if (operand.Kind == RecordOperandKind.Udt)
                return takesUdt ? new InputTarget(context, null, arg, null, IsUdt: true) : throw new VBCompileErrorException(refusal);
            // An element of a typed array that a Variant holds is read for the array's type (measured, #7977).
            if (operand.Kind == RecordOperandKind.Variant && arg.Ref is ArrayElementRef { Array.ElementType: { } element }
                && VbNumeric.IsDeclarableScalar(element))
                return new InputTarget(context, null, arg, element, ThroughVariant: true);
            return new InputTarget(context, null, arg, operand.Type, IsArray: operand.Kind == RecordOperandKind.Array);
        }
        RefuseConstantTarget(name, VariableRequired);
        if (!interpreter.TryReadNow(currentEnv, name, out var found, out var current, out var need))
            (found, current) = await interpreter.ReadVariableAfter(currentEnv, name, need!);
        // An undeclared name is created here, as a store would create it, since a DefType may type it.
        if (!found)
        {
            if (interpreter.TryResolveProcedure(name, currentModule, out _, out _))
                throw new VBCompileErrorException(VariableRequired);
            if (currentModule.PrePass.RequireVariableDefinitions)
                throw new VBVariableNotDefinedException(name);
            AllocImplicitVariant(name);
            interpreter.ExecutionContext.TryGetVariable(currentEnv, name, out current);
        }
        var state = interpreter.ExecutionContext.State;
        var located = currentEnv.TryGetVariableLocation(name, out var location);
        var throughVariant = currentEnv.VariantParameters.Contains(name);
        var declared = located ? state.DeclaredTypeOf(location) : null;
        // A Variant takes what is read whatever it holds, an object or an array included (measured, #7977).
        if (declared is null && (throughVariant || located && state.IsVariant(location)))
            return new InputTarget(context, name, default, null);
        // A control's own name isn't a variable, for its default property either (measured, #8404). Written to, the text took the
        // control's place. A variable declared as a kind of control is refused here too, which wasn't measured.
        if (current.Value is Control)
            throw new VBCompileErrorException(VariableRequired);
        declared ??= current.HasFixedType ? current.Type : null;
        if (current.Value is VBArray)
            return new InputTarget(context, name, default, declared, IsArray: true, ThroughVariant: throughVariant);
        if (declared is null && takesUdt && current.Type == Vb6Value.ValueType.UserDefinedType)
            return new InputTarget(context, name, default, null, IsUdt: true);
        if (declared is null && VbInput.IsOneOf(current.Type, Vb6Value.ValueType.Object, Vb6Value.ValueType.UserDefinedType))
            throw new VBCompileErrorException(refusal);
        return new InputTarget(context, name, default, declared, ThroughVariant: throughVariant);
    }

    // VB6's compile error of that name, which isn't the run-time 13 and can't be trapped.
    private const string TypeMismatchCompiled = "Type mismatch";

    private async Task StoreInput(InputTarget into, Vb6Value value)
    {
        if (into.Name is { } name)
        {
            await StoreVariable(name, value);
            return;
        }
        var old = into.Arg.Location is { } location ? interpreter.ExecutionContext.State[location] : into.Arg.Ref!.Read();
        StoreRecordValue(into.Arg, value);
        await interpreter.ReleaseRef(old);
    }

    public override async Task<ControlFlow> VisitKillStmt(VB6Parser.KillStmtContext context)
    {
        interpreter.BuiltIns.Files.Kill(await ReadFileStatementPath(context.valueStmt(), rejectEmpty: true));
        return ControlFlow.Nothing;
    }

    /// <summary>
    /// The value a Let of a whole array stores: into a dynamic array variable, a ByRef array parameter, or the name of a
    /// Function or Property Get declared to return an array, `As Integer()` or `As Variant()`. Each takes only an array of
    /// exactly its element type, whose bounds it keeps (measured, #986, #998 and #1588, native and p-code, for every element
    /// type, named and through a Variant). For objects the class must match only for a named array; through a Variant any
    /// object array is accepted (#999). What VB6 can see is wrong while compiling is its compile error, raised here as the
    /// statement runs: "Can't assign to array" for an array variable declared with another element type or a scalar whose
    /// type the statement itself shows, and "Invalid use of object" for `Nothing`. Anything else is 13, and the target is
    /// left as it was: Empty, Null, a number, a String, Nothing or an array of another type held by a Variant, or a call
    /// that returns one, such as Array or Split.
    /// <para>
    /// The one conversion VB6 makes is a String into a Byte(), which takes the String's bytes, from a literal, a Const, a
    /// String variable or a Variant: "ab" is a Byte() 0 To 3 holding 97 0 98 0, and "" a Byte() 0 To -1 (measured).
    /// </para>
    /// </summary>
    private Vb6Value ArrayStore(Vb6Value.ValueType declared, Vb6Value value, VB6Parser.LetStmtContext context, string? declaredClass = null, int? fixedStringWidth = null)
    {
        // A String of an odd number of bytes is one byte each as well: `b = StrConv(s, vbFromUnicode)` (measured, #8828).
        if (declared == ByteArray && value.IsOddByteString)
            return VB6BuiltIns.StringBytes(value);
        value.RefuseOddBytes("Array assignment");
        if (value.Value is VBArray sourceStrings && sourceStrings.FixedStringWidth != fixedStringWidth)
        {
            if (IsDeclaredArrayVariable(context.valueStmt()))
                throw new VBCompileErrorException("Can't assign to array");
            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        }
        // Object is not a wildcard in a named array assignment; through a Variant only the array type counts (#999).
        if (value.Type == declared && value.Value is VBArray { ElementType: var element } source
            && element == Vb6Value.ValueType.Object && IsDeclaredArrayVariable(context.valueStmt())
            && !string.Equals(source.DeclaredClass, declaredClass, StringComparison.OrdinalIgnoreCase))
            throw new VBCompileErrorException("Can't assign to array");
        if (value.Type == declared)
            return value;
        if (declared == ByteArray && value.Type == Vb6Value.ValueType.String)
            return VB6BuiltIns.StringBytes(value);
        if (value.Type == Vb6Value.ValueType.Object && context.valueStmt() is VB6Parser.VsLiteralContext { } literal
            && literal.literal()?.NOTHING() != null)
            throw new VBCompileErrorException("Invalid use of object");
        var seenWhileCompiling = value.Type.IsArray ? IsDeclaredArrayVariable(context.valueStmt()) : IsTypedBySyntax(context.valueStmt());
        if (seenWhileCompiling)
            throw new VBCompileErrorException("Can't assign to array");
        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
    }

    // Whether a Let stores a whole array: into a variable declared as one, or into the name of a Function declared to
    // return one. Neither reads an object's default member: Nothing, or an object held by a Variant, is refused as the
    // wrong value rather than given 438 (measured, #1588).
    private bool IntoArray((ExecutionEnvironment Scope, string Name, VB6Parser.TypeHintContext? Hint)? whole) =>
        whole is var (scope, name, _)
        && (checkedArrayReturn is not null && IsProcedureName(scope, name)
            || scope.TryGetVariableLocation(name, out var location) && interpreter.ExecutionContext.State.IsDeclaredArray(location));

    // Whether a name is the running procedure's own, which another module's variable of that name isn't.
    private bool IsProcedureName(ExecutionEnvironment scope, string name) =>
        ReferenceEquals(scope, currentEnv) && string.Equals(name, procName, StringComparison.OrdinalIgnoreCase);

    // A target that's a whole variable, with the scope that has it: one that the code sees, or a module's, `Module1.v` and `Project1.v`, which
    // is stored in as the bare name is (measured, #9007).
    private (ExecutionEnvironment Scope, string Name, VB6Parser.TypeHintContext? Hint)? WholeVariable(VB6Parser.ImplicitCallStmt_InStmtContext target) =>
        WholeVariable(target, ModuleOf(target.iCS_S_MembersCall()));

    private (ExecutionEnvironment Scope, string Name, VB6Parser.TypeHintContext? Hint)? WholeVariable(VB6Parser.ImplicitCallStmt_InStmtContext target,
        (ModuleInfo Module, int First)? receiver)
    {
        if (WholeName(target) is var (name, hint))
            return (currentEnv, name, hint);
        if (receiver is not var (module, first) || target.iCS_S_MembersCall()!.iCS_S_MemberCall() is not { } members
            || members.Length != first + 1 || MemberHasArgs(members[first]) || ExpressionExecutor.BangOf(members[first]) is not null)
            return null;
        var own = UdtFieldName(members[first]);
        return SeesVariable(module, own)
            ? (module.ModuleEnv, own, members[first].iCS_S_VariableOrProcedureCall()?.typeHint() ?? members[first].iCS_S_ProcedureOrArrayCall()?.typeHint()) : null;
    }

    // `Set a = x` with a declared as an array doesn't compile (measured, #9007). Through a Variant parameter that shares one it's 13 (measured, #9014).
    private void RefuseSetOfArray(ExecutionEnvironment scope, string name)
    {
        if (!scope.TryGetVariableLocation(name, out var location) || !interpreter.ExecutionContext.State.IsDeclaredArray(location))
            return;
        if (scope.VariantParameters.Contains(name))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        throw new VBCompileErrorException("Can't assign to array");
    }

    // Whether the running code sees a module's variable or constant by the module's name: a Private one is seen in its own module (measured, #9007).
    private bool SeesVariable(ModuleInfo module, string name) =>
        module.ModuleEnv.TryGetOwnVariableLocation(name, out _)
        && (ReferenceEquals(module, currentModule) || module.PrePass.PublicVariables.Contains(name)
            || module.PrePass.ModuleConsts.TryGetValue(name, out var constant) && constant.Public);

    // A target that's written as a whole variable, with its type character if it has one. An array can have its empty parentheses as well.
    private static (string Name, VB6Parser.TypeHintContext? Hint)? WholeName(VB6Parser.ImplicitCallStmt_InStmtContext target)
    {
        if (target.iCS_S_VariableOrProcedureCall() is { } bare)
            return bare.dictionaryCallStmt() is null ? (bare.ambiguousIdentifier().CachedText(), bare.typeHint()) : null;
        return target.iCS_S_ProcedureOrArrayCall() is { } parenthesised && HasEmptyParentheses(parenthesised)
            ? (parenthesised.ambiguousIdentifier().CachedText(), parenthesised.typeHint()) : null;
    }

    private static bool HasEmptyParentheses(VB6Parser.ICS_S_ProcedureOrArrayCallContext call) =>
        call.ambiguousIdentifier() is not null && call.argsCall().Length == 0 && call.LPAREN().Length == 1 && call.dictionaryCallStmt() is null;

    private static readonly Vb6Value.ValueType ByteArray = new(Vb6Value.ValueType.Byte, true);

    private bool CanCopyObjectArrayFromVariant(VBArray destination, Vb6Value source, VB6Parser.LetStmtContext context) =>
        destination.ObjectElementView is not null && source.Value is VBArray { ObjectElementView: not null }
        && source.HeldAsVariant && !IsDeclaredArrayVariable(context.valueStmt());

    // Whether the statement shows a value's type, as VB6's compiler sees it: a literal other than Empty, Null or Nothing,
    // with or without a sign or parentheses, a bare name for a variable declared with a scalar type, or a Const. All
    // measured as "Can't assign to array" into a typed-array return. Read from the syntax rather than from the value's
    // fixed flag, which a Variant array element or a Variant field can carry from a literal stored into it (#987); there,
    // VB6 raises 13. Whatever this misses is 13, which can only be wrong on a program VB6 does not compile, such as
    // `F = G()` with G declared to return an Integer.
    private bool IsTypedBySyntax(VB6Parser.ValueStmtContext valueStmt) => valueStmt switch
    {
        VB6Parser.VsLiteralContext literal => literal.literal() is { } l && l.NULL() == null && l.EMPTY_() == null && l.NOTHING() == null,
        VB6Parser.VsNegationContext negation => IsTypedBySyntax(negation.valueStmt()),
        VB6Parser.VsPlusContext plus => IsTypedBySyntax(plus.valueStmt()),
        VB6Parser.VsStructContext parenthesised => parenthesised.valueStmt().Length == 1 && IsTypedBySyntax(parenthesised.valueStmt(0)),
        VB6Parser.VsICSContext ics => ics.implicitCallStmt_InStmt().iCS_S_VariableOrProcedureCall() is { } bare
            && bare.dictionaryCallStmt() == null && NamesATypedScalarOrConst(bare.ambiguousIdentifier().CachedText()),
        _ => false,
    };

    private bool NamesATypedScalarOrConst(string name)
    {
        if (!IsOwnDeclaration(name, out var location))
            return false;
        if (interpreter.ExecutionContext.State.DeclaredTypeOf(location) != null || localConsts.Contains(name))
            return true;
        // The module's own Const, unless a local of the same name hides it.
        return !declaredLocals.Contains(name) && currentModule.PrePass.ModuleConsts.ContainsKey(name);
    }

    // A bare name for an array variable declared as one (`Dim a(1) As Long`, `Dim a() As Long`), whose type VB6 knows
    // while compiling, as against a Variant that happens to hold an array.
    private bool IsDeclaredArrayVariable(VB6Parser.ValueStmtContext valueStmt) =>
        valueStmt is VB6Parser.VsICSContext ics
        && WholeName(ics.implicitCallStmt_InStmt()) is { Name: var name }
        && IsOwnDeclaration(name, out var location)
        && interpreter.ExecutionContext.State.IsDeclaredArray(location);

    // A name this procedure declared itself, or one the module declared, whose slot therefore says how it was declared. A
    // parameter is neither: a ByRef one reads its caller's slot, whose marks are the caller's declaration. So an untyped
    // `p` given a declared Integer, or a declared Long(), is 13 here, as in VB6 (measured, #997's review), and a typed
    // parameter is 13 too, where VB6 refuses to compile: wrong only on a program VB6 does not compile.
    private bool IsOwnDeclaration(string name, out int location)
    {
        if (!currentEnv.TryGetVariableLocation(name, out location) || currentEnv.Parameters.Contains(name))
            return false;
        return declaredLocals.Contains(name)
            || currentModule.ModuleEnv.TryGetVariableLocation(name, out var moduleLocation) && moduleLocation == location;
    }

    private ValueTask<Vb6Value> CallControl(Vb6Value reference, string member, IReadOnlyList<Vb6Value> args, bool lateBound)
    {
        foreach (var arg in args) arg.RefuseOddBytes(member);
        VBFlatScrollBar.RefuseEarlyBound(reference, member);
        UserControlMembers.Check(reference, member);
        if (reference.Value is (VBTextBox or VBUserControl) && RuntimeScale.IsConversion(member)
            && (reference.HeldAsVariant || string.Equals(reference.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase)))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (RuntimeScale.IsConversion(member) && reference.Value is Control control && RuntimeScale.Of(control) is not null)
            return new ValueTask<Vb6Value>(RuntimeScale.ConvertUnits(control, member, args, lateBound));
        // Through an object, Null is 13 as Move's Left, and 94 by the control's or the form's own name (measured, #8211).
        if (lateBound && args is [{ IsNull: true }, ..] && member.Equals("Move", StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        return reference.CallAsync(member, args, ModalOwner());
    }

    private VbObject? ModalOwner()
    {
        // The current walk is the innermost dispatch, even inside a modal wait (#4744, measured rows f-k).
        var root = interpreter.Events?.Current?.EventInstance;
        if (root is { ClassDef.Kind: InterpreterModuleKind.Form })
            return root;
        if (root is null)
            return interpreter.Forms?.ActiveForm;
        // Class and UserControl roots are unmeasured: retain the executing procedure's Me, as before #4744.
        return interpreter.ExecutionContext.TryInspectVariable(currentEnv, "Me", out var me)
            && me.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form } form ? form : null;
    }

    // Object-default assignment is off the scalar assignment's recursive frame (#2827).
    /// <param name="letView">The type <paramref name="oldLet"/> was declared as, or null.</param>
    private bool TryLetIntoObject(Vb6Value oldLet, Vb6Value value, string? letView, string identifier, ParserRuleContext context)
    {
        if (oldLet.Type == Vb6Value.ValueType.Object || oldLet.Type == Vb6Value.ValueType.Control
            || oldLet.Type == Vb6Value.ValueType.CSharpProxyObject)
            value.RefuseOddBytes("Object default assignment");
        RefuseEarlyBoundLet(letView);
        if (TrySetInBoxDefaultValue(oldLet, value))
            return true;
        if (oldLet.Value is VBRichTextBox richTextBox)
        {
            VBProps.RefuseIfRemoved(richTextBox);
            RichTextBoxMembers.TrySet(richTextBox, "TextRTF", value);
            return true;
        }
        if (oldLet.Value is ToolbarItem toolbarItem)
        {
            toolbarItem.SetDefault(value);
            return true;
        }
        if (oldLet.Value is StatusBarPanel panel)
        {
            panel.SetText(value);
            return true;
        }
        if (oldLet.Value is VBDTPicker picker)
        {
            picker.TrySetProperty("Value", value);
            return true;
        }
        if (oldLet.Value is VBUpDown upDown)
        {
            upDown.TrySetProperty("Value", value);
            return true;
        }
        if (ControlMembers.DefaultMember(oldLet) is { } defaultMember
            && ControlMembers.TryWrite(oldLet, defaultMember, null, value))
            return true;
        RefuseLetIntoObject(oldLet, identifier, context, letView);
        return false;
    }

    private static bool TrySetInBoxDefaultValue(Vb6Value target, Vb6Value value)
    {
        if (target.Value is VBMonthView monthView)
        {
            monthView.TrySetProperty("Value", value);
            return true;
        }
        if (target.Value is VBFlatScrollBar flat)
        {
            flat.TrySetProperty("Value", value);
            return true;
        }
        return false;
    }

    // ImageCombo's SelectedItem put takes the object even without Set (#1092).
    private bool IsImageComboSelectedItem(VB6Parser.LetStmtContext context) =>
        context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } comboTarget
        && comboTarget.iCS_S_VariableOrProcedureCall() is { } comboLead
        && comboTarget.iCS_S_MemberCall() is { Length: 1 } comboMembers
        && UdtFieldName(comboMembers[0]).Equals("SelectedItem", StringComparison.OrdinalIgnoreCase)
        && interpreter.ExecutionContext.TryInspectVariable(currentEnv, comboLead.GetText(), out var combo)
        && combo.Value is ImageComboModel or VBImageCombo;

    /// <summary>
    /// A picture given without Set to a PictureBox's or an Image's Picture, to one of the three pictures of a button (#8896), or to any control's
    /// DragIcon, which VB6 takes as it does with Set, on a control array's element too (measured, #5010, #7928, #9011). Any other Let of a picture reads
    /// its default member, the Handle, or is for a Property Let of the receiver's own (#8946). The receiver comes back where an index led to it, since working
    /// that out a second time would run the program's code twice (#8096).
    /// </summary>
    private async ValueTask<(bool Stored, LetReceiver? Receiver)> TryLetPicture(VB6Parser.LetStmtContext context, Vb6Value value)
    {
        if (!(value.Value is PanelPicture or VBPictureBox or VBImage || value.Type == Vb6Value.ValueType.Object && value.Value is null)
            || context.implicitCallStmt_InStmt().iCS_S_MembersCall() is not { } call || call.dictionaryCallStmt() is not null
            || MemberHasArgs(call.iCS_S_MemberCall()[^1]))
            return (false, null);
        var name = UdtFieldName(call.iCS_S_MemberCall()[^1]);
        var picture = ButtonPictures.PropertyNamed(name);
        if (picture is null && !name.Equals("DragIcon", StringComparison.OrdinalIgnoreCase))
            return (false, null);
        bool Takes(Control? candidate) => picture is null
            ? candidate is VBPictureBox or VBImage || candidate is not null && ExtenderMembers.HasShared(candidate, "DragIcon")
            : candidate is IPictureButton || candidate is VBPictureBox or VBImage && ReferenceEquals(picture, VBProperties.PictureProperty);
        var (held, indexed) = await ControlNamedBefore(call, Takes);
        if (held.Value is not Control control || !Takes(control))
            return (false, indexed ? new LetReceiver(held, [call.iCS_S_MemberCall()[^1]], "<indexed>", Chained: true) : null);
        // Given another control, it takes that one's picture, its default member (measured).
        if (value.Value is VBPictureBox or VBImage)
            AvaloniaInteroperability.TryGet((Control)value.Value, VBProperties.PictureProperty, out value);
        if (picture is null)
            return (ControlDragIcon.TrySet(control, value), null);
        VBProps.RefuseIfRemoved(control);
        AvaloniaInteroperability.TrySet(control, picture, value, byReference: true);
        return (true, null);
    }

    // The control that the names before the last one lead to: a variable's, a With's, or a form's own or its variable's. A class, a Type or a form may
    // have a Picture of its own, so nothing here is one of those, and a name that would run code to find out isn't followed. The last of them may be an
    // element of a control array or of Controls. Its index is worked out here, once, and only where the array's controls are of the kind asked for.
    private async ValueTask<(Vb6Value Held, bool Indexed)> ControlNamedBefore(VB6Parser.ICS_S_MembersCallContext call, Func<Control?, bool> takes)
    {
        bool Indexes(Vb6Value array) => array.Value is ControlArrayGroup group && group.Elements.Values.Any(takes);
        Vb6Value held;
        var members = call.iCS_S_MemberCall()[..^1];
        if (call.iCS_S_ProcedureOrArrayCall() is { } indexed)
        {
            var name = indexed.ambiguousIdentifier().CachedText();
            if (members.Length != 0 || indexed.typeHint() is not null || indexed.dictionaryCallStmt() is not null)
                return default;
            if (currentEnv.TryGetVariableLocation(name, out _) ? !Indexes((await interpreter.ReadVariable(currentEnv, name)).Item2)
                : !name.Equals("Controls", StringComparison.OrdinalIgnoreCase) || currentModule.Kind != InterpreterModuleKind.Form
                    || interpreter.TryResolveProcedure(name, currentModule, out _, out _))
                return default;
            return ((Vb6Value)(await expressionExecutor.EvaluateProcedureOrArrayCall(indexed))!, true);
        }
        if (call.iCS_S_VariableOrProcedureCall() is { } lead)
        {
            var name = lead.ambiguousIdentifier().CachedText();
            if (lead.typeHint() is not null || lead.dictionaryCallStmt() is not null || !currentEnv.TryGetVariableLocation(name, out _))
                return default;
            (_, held) = await interpreter.ReadVariable(currentEnv, name);
        }
        else if (!withTargets.TryPeek(out held))
            return default;
        for (var i = 0; i < members.Length; i++)
        {
            var name = UdtFieldName(members[i]);
            if (held.Value is not VbObject { ClassDef.Kind: InterpreterModuleKind.Form } form)
                return default;
            var own = form.InstanceEnv.TryGetVariableLocation(name, out _);
            if (MemberHasArgs(members[i]))
            {
                if (i != members.Length - 1 || (own ? !Indexes((await interpreter.ReadVariable(form.InstanceEnv, name)).Item2)
                    : !name.Equals("Controls", StringComparison.OrdinalIgnoreCase) || form.ClassDef.PrePass.Procedures.ContainsKey(name)
                        || form.ClassDef.PrePass.Properties.ContainsKey(name)))
                    return default;
                return (await expressionExecutor.ResolveMemberChain(held, members[i..], 0, call), true);
            }
            if (!own)
                return default;
            (_, held) = await interpreter.ReadVariable(form.InstanceEnv, name);   // loads the form, as any use of its control does
        }
        return (held, false);
    }

    private async Task<bool> IsFormIconLet(VB6Parser.ImplicitCallStmt_InStmtContext target)
    {
        if (target.iCS_S_VariableOrProcedureCall() is { } bare)
            return FormMembers.IsPictureProperty(bare.GetText())
                && !interpreter.ExecutionContext.TryInspectVariable(currentEnv, bare.GetText(), out _)
                && !currentModule.PrePass.Properties.ContainsKey(bare.GetText())
                && FormMembers.TryBare(interpreter.ExecutionContext, currentEnv, bare.GetText(), out _, out _);
        if (target.iCS_S_MembersCall() is { } call
            && call.iCS_S_VariableOrProcedureCall() is { } lead
            && call.iCS_S_MemberCall() is [var member]
            && !MemberHasArgs(member))
        {
            var name = UdtFieldName(member);
            if (!FormMembers.IsPictureProperty(name))
                return false;
            var (_, value) = await interpreter.ReadVariable(currentEnv, lead.GetText());
            return value.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form } form
                && !form.ClassDef.PrePass.Properties.ContainsKey(name)
                && !form.InstanceEnv.TryGetVariableLocation(name, out _);
        }
        return false;
    }

    // Fixed and Variant typing can propagate through expressions. #6489 measures literals and variable reads here.
    private bool IsDirectMouseIconOperand(string name, VB6Parser.ValueStmtContext expression)
    {
        if (!FormMembers.IsMouseIcon(name))
            return false;
        if (expression is VB6Parser.VsLiteralContext)
            return true;
        var state = interpreter.ExecutionContext.State;
        return expression is VB6Parser.VsICSContext call
            && call.implicitCallStmt_InStmt().iCS_S_VariableOrProcedureCall() is { } variable
            && variable.dictionaryCallStmt() is null
            && currentEnv.TryGetVariableLocation(variable.ambiguousIdentifier().CachedText(), out var slot)
            && !state.IsConstant(slot) && !state.IsReadOnly(slot);
    }

    // These panel puts have their own conversion rules, before the general Let-value coercion (#4882).
    private async Task<bool> TryStorePanelLet(VB6Parser.LetStmtContext context, Vb6Value value)
    {
        if (context.implicitCallStmt_InStmt().iCS_S_MembersCall() is not { } call)
            return false;
        var members = call.iCS_S_MemberCall();
        if (members.Length == 0 || MemberHasArgs(members[^1]))
            return false;
        var name = UdtFieldName(members[^1]).ToLowerInvariant();
        if (name is not ("picture" or "tag" or "style" or "alignment" or "bevel" or "autosize" or "width" or "minwidth"))
            return false;
        Vb6Value target;
        if (call.iCS_S_VariableOrProcedureCall() is { } lead)
        {
            if (!interpreter.ExecutionContext.TryInspectVariable(currentEnv, lead.GetText(), out target))
                return false;
        }
        else if (call.iCS_S_ProcedureOrArrayCall() is { } indexed)
        {
            if (!interpreter.ExecutionContext.TryInspectVariable(currentEnv, indexed.ambiguousIdentifier().CachedText(), out var holder)
                || holder.Value is not StatusBarPanels)
                return false;
            target = (Vb6Value)(await expressionExecutor.EvaluateProcedureOrArrayCall(indexed))!;
        }
        else if (withTargets.Count != 0)
            target = withTargets.Peek();
        else
            return false;
        if (target.Value is not (VBStatusBar or StatusBarPanels or StatusBarPanel))
            return false;
        if (members.Length > 1)
            target = await expressionExecutor.ResolveMemberChain(target, members[..^1], 0, context);
        if (target.Value is not StatusBarPanel panel)
            return false;
        if (name == "tag" && InBoxValues.HasNoValue(value.Value))
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (name == "tag" || name != "picture" && value.Value is not null
            && (value.Type == Vb6Value.ValueType.Object || value.Type == Vb6Value.ValueType.Control
                || value.Type == Vb6Value.ValueType.CSharpProxyObject))
            value = await LetValue(context, evaluated: value);
        value.RefuseOddBytes("Property assignment " + UdtFieldName(members[^1]));
        return InBoxTag.TryLet(interpreter, panel, name, value) || panel.TrySetProperty(name, value);
    }

    // The value a Let stores, with the refusals every Let makes of it.
    private async Task<Vb6Value> LetValue(VB6Parser.LetStmtContext context, bool intoArray = false, Vb6Value? evaluated = null)
    {
        var value = evaluated ?? await expressionExecutor.EvaluateValueFast(context.valueStmt());

        if (context.PLUS_EQ() != null || context.MINUS_EQ() != null)
            OtherDialectRefusal.Refuse((context.PLUS_EQ() ?? context.MINUS_EQ()).GetText(), context.Start);

        // A Variant parameter that shares an array reads the object first (measured, #8992).
        if (value.Type == Vb6Value.ValueType.Object && (intoArray && WholeVariable(context.implicitCallStmt_InStmt()) is var (scope, name, _) && !scope.VariantParameters.Contains(name)
                || IsBareUdtArrayField(context.implicitCallStmt_InStmt())))
            return value;   // ArrayStore refuses it

        // Form.Icon accepts a picture reference through Let too (#4603), without reading its native Handle.
        // Form.MouseIcon takes the same path (#6401).
        if (await IsFormIconLet(context.implicitCallStmt_InStmt()))
            return value;

        // A Let of Nothing to a form's own Font is 13, before the ordinary default-member read would raise 91 (#7585).
        if (value == Vb6Value.Nothing
            && context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } fontTarget
            && fontTarget.iCS_S_MemberCall() is [var fontMember] && !MemberHasArgs(fontMember)
            && UdtFieldName(fontMember).Equals("Font", StringComparison.OrdinalIgnoreCase)
            && (await expressionExecutor.HolderOfLastMember(fontTarget))?.Value is VbObject form
            && form.ClassDef.Kind == InterpreterModuleKind.Form && FormMembers.IsMember(form, "Font", out _)
            && !form.ClassDef.PrePass.Properties.ContainsKey("Font") && !form.InstanceEnv.TryGetVariableLocation("Font", out _))
            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);

        // SSTab picture puts accept the object through Let too (#3426 / #4297).
        if (context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } pictureCall
            && pictureCall.iCS_S_VariableOrProcedureCall() is { } pictureLead
            && pictureCall.iCS_S_MemberCall() is [var pictureMember]
            && UdtFieldName(pictureMember).ToLowerInvariant() is "picture" or "tabpicture"
            && interpreter.ExecutionContext.TryInspectVariable(currentEnv, pictureLead.GetText(), out var pictureTarget)
            && pictureTarget.Value is VBSSTab)
            return value;

        // BuddyControl is a Variant which accepts a control reference even through Let (#1093).
        if (value.Value is Control
            && context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } buddyCall
            && buddyCall.iCS_S_VariableOrProcedureCall() is { } buddyLead
            && buddyCall.iCS_S_MemberCall() is [var buddyMember]
            && UdtFieldName(buddyMember).Equals("BuddyControl", StringComparison.OrdinalIgnoreCase)
            && interpreter.ExecutionContext.TryGetVariable(currentEnv, buddyLead.GetText(), out var buddyTarget)
            && buddyTarget.Value is VBUpDown)
            return value;

        // #4407: Toolbar list properties accept the reference through Let as well as Set.
        if (value.Value is VBImageList
            && context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } toolbarCall
            && toolbarCall.iCS_S_VariableOrProcedureCall() is { } toolbarLead
            && toolbarCall.iCS_S_MemberCall() is [var toolbarMember]
            && !MemberHasArgs(toolbarMember)
            && VBToolbar.IsImageListMember(UdtFieldName(toolbarMember))
            && interpreter.ExecutionContext.TryGetVariable(currentEnv, toolbarLead.GetText(), out var toolbarTarget)
            && toolbarTarget.Value is VBToolbar)
            return value;

        // Icons accepts a reference through Let too (#1085, Icons probe).
        if (value.Value is VBImageList
            && context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } imageCall
            && imageCall.iCS_S_VariableOrProcedureCall() is { } imageLead
            && imageCall.iCS_S_MemberCall() is [var imageMember]
            && VBListView.IsImageListMember(UdtFieldName(imageMember))
            && interpreter.ExecutionContext.TryGetVariable(currentEnv, imageLead.GetText(), out var imageTarget)
            && imageTarget.Value is VBListView)
        {
            if (UdtFieldName(imageMember).Equals("Icons", StringComparison.OrdinalIgnoreCase))
                return value;
            throw new NotImplementedException("ListView Let binding of SmallIcons or ColumnHeaderIcons is unmeasured (#1085)");
        }

        if (context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } selectionTarget
            && selectionTarget.iCS_S_MemberCall().LastOrDefault() is { } lastSelection
            && UdtFieldName(lastSelection).Equals("SelectedItem", StringComparison.OrdinalIgnoreCase)
            && (value.Value is Components.InBox.TabStripTab || IsImageComboSelectedItem(context)))
            return value;
        if (InBoxValues.HasNoValue(value.Value) && context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } tagTarget
            && tagTarget.iCS_S_MemberCall().LastOrDefault() is { } tagMember && !MemberHasArgs(tagMember)
            && UdtFieldName(tagMember).Equals("Tag", StringComparison.OrdinalIgnoreCase)
            && (await expressionExecutor.HolderOfLastMember(tagTarget))?.Value is ITagged)
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        // A Variant is Empty after a failed read of what a call or an object's member gave, whatever the default member's own code raised
        // (#1485, #878, #4906, #8992). Keep the original exception, including its number and message.
        try
        {
            value = await interpreter.ResolveDefaultMember(value, callerFrames: stmtFrames);
            if (value.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form } formValue
                && !formValue.ClassDef.PrePass.DeclaresDefaultMember)
            {
                // Font.Size and Font.Bold reject a form as a value with 13 (#7585).
                if (context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } fontAssignment
                    && fontAssignment.iCS_S_MemberCall().LastOrDefault() is { } member && !MemberHasArgs(member)
                    && UdtFieldName(member).ToLowerInvariant() is "size" or "bold"
                    && (await expressionExecutor.HolderOfLastMember(fontAssignment))?.Value is ControlFont { IsIntrinsicFont: true })
                    throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
                throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
            }
            value = ObjectAsValue.Scalar(value, context);
            if (value.Type == Vb6Value.ValueType.Object)
                throw new VBRunTimeException(context, value.Value is null
                    ? VBStandardError.ObjectVariableOrWithBlockVariableNotSet
                    : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        catch (VBRunTimeException)
        {
            await EmptyLetTarget(context, GivesATemporary(context.valueStmt()));
            throw;
        }

        return value;
    }

    // A Private accessor isn't there for another module, though the property's other one may be Public (measured, #7580).
    private bool IsHiddenFromHere(ProcedureInfo? accessor, ModuleInfo owner) => accessor is { IsPrivate: true } && !ReferenceEquals(owner, currentModule);

    // The parameters that a Property Let's or Set's indexes go to: all but the last, which the value takes.
    private static IReadOnlyList<ParamInfo> IndexParameters(ProcedureInfo accessor) => [.. accessor.Parameters.SkipLast(1)];

    private async Task StoreModuleProperty(ModuleInfo owner, PropertyInfo property,
        VB6Parser.ArgsCallContext? indices, Vb6Value value, bool reference, ParserRuleContext context)
    {
        var accessor = reference ? property.Set : property.Let;
        if (IsHiddenFromHere(accessor, owner))
            throw new VBMethodOrDataMemberNotFoundException(property.Name, value.Type);
        if (accessor is null)
        {
            if (reference)
                throw new VBCompileErrorException("Invalid use of property");
            if (property.Get is not { } getter
                || !(getter.ReturnsObject || getter.ReturnsVariant
                    || interpreter.ProjectClassFor(getter.ReturnUdtTypeName ?? "") is not null))
                throw new VBCompileErrorException("Can't assign to read-only property");
            var declaredType = getter.ReturnUdtTypeName
                ?? (getter.Declaration is VB6Parser.PropertyGetStmtContext declaration
                    && declaration.asTypeClause()?.type()?.baseType()?.COLLECTION() is not null ? "Collection" : null);
            RefuseEarlyBoundLet(declaredType);
            var getterArgs = await expressionExecutor.ResolveCallArgs(indices, parameters: getter.Parameters);
            var held = await interpreter.RunNamed(owner, getter, getterArgs, currentEnv, stmtFrames);
            if (held is { } result)
            {
                if (getter.ReturnsVariant && !getter.ReturnsObject)
                {
                    if (!IsObjectReference(result))
                        throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
                    // #7567 measured a parameterless standard-module Get used without indexes, given a value that isn't an
                    // object. An object on the right, as in P = w, skipped LetValue's conversion and stored the object (#7692).
                    if (owner.Kind != InterpreterModuleKind.Standard || getter.Parameters.Count != 0 || indices is not null
                        || IsObjectReference(value))
                        throw new NotImplementedException("Let through this Variant getter's object result is not measured (#7692)");
                }
                // The value goes to the held object's default member, as into a variable of the Get's type (row a4, #4694).
                if (await LetClassDefault(result, value, interpreter.ProjectClassFor(declaredType ?? "") is not null, context,
                        declaredType))
                    return;
                RefuseLetIntoObject(result, property.Name, context, declaredType);
            }
            throw new NotImplementedException("Let into a module property without Let has no object result (#4675)");
        }
        var args = await expressionExecutor.ResolveCallArgs(indices, parameters: IndexParameters(accessor));
        args.Add(new CallArg(value, null));
        await interpreter.RunNamed(owner, accessor, args, currentEnv, stmtFrames);
    }

    private async Task<bool> TryStoreBareModuleProperty(VB6Parser.ImplicitCallStmt_InStmtContext target,
        Vb6Value value, bool reference, ParserRuleContext context)
    {
        var bare = target.iCS_S_VariableOrProcedureCall();
        var indexed = target.iCS_S_ProcedureOrArrayCall();
        var name = bare?.ambiguousIdentifier()?.GetText() ?? indexed?.ambiguousIdentifier()?.GetText();
        // A variable in scope comes first, and in a form's code the form's own members, as on a read (#822).
        if (name is null || bare?.dictionaryCallStmt() is not null || indexed?.dictionaryCallStmt() is not null
            || indexed?.argsCall().Length > 1 || currentEnv.TryGetVariableLocation(name, out _)
            || FormMembers.TryBare(interpreter.ExecutionContext, currentEnv, name, out _, out _)
            || !interpreter.TryResolveProperty(name, currentModule, out var owner, out var property))
            return false;
        // With an index, the Private one isn't there, and the Get isn't run instead (measured, #7580).
        if (IsHiddenFromHere(reference ? property.Set : property.Let, owner))
            return indexed is null ? false : throw new VBSubOrFunctionNotDefinedException(name);
        // A character on its name is checked, as on a variable's (measured, #8817).
        if ((bare?.typeHint() ?? indexed?.typeHint()) is { } hint)
            ExpressionExecutor.RefuseMismatchedStorageCharacter(property.Get is { } get ? get.ReturnsVariant ? (Vb6Value.ValueType?)null : get.ReturnType
                : (property.Let ?? property.Set)?.Parameters.LastOrDefault()?.DeclaredType, hint);
        await StoreModuleProperty(owner, property, indexed?.argsCall().FirstOrDefault(), value, reference, context);
        return true;
    }

    // Qualified Let chains share the object/UDT assignment path after reading their root once (#3941).
    private async Task<Vb6Value?> ReadModuleChainRoot(BasicInterpreter.QualifierTarget qualifier,
        VB6Parser.ICS_S_MemberCallContext member, VB6Parser.LetStmtContext context)
    {
        var module = qualifier.Module!;
        var name = UdtFieldName(member);
        if (module.PrePass.Properties.TryGetValue(name, out var property) && property.Get is not null
            && (ReferenceEquals(module, currentModule) || BasicInterpreter.IsVisibleOutside(property)))
            return (Vb6Value)(await expressionExecutor.ResolveQualifiedMemberValue(qualifier, [member], context))!;   // its `!` as well
        if (module.PrePass.Procedures.GetValueOrDefault(name) is { IsFunction: true } function
            && (ReferenceEquals(module, currentModule) || !function.IsPrivate))
            return (Vb6Value)(await expressionExecutor.ResolveQualifiedMemberValue(qualifier, [member], context))!;
        if (!(ReferenceEquals(module, currentModule) || module.PrePass.PublicVariables.Contains(name))
            || !module.ModuleEnv.TryGetOwnVariableLocation(name, out _))
            return null;
        var (found, root) = await interpreter.ReadVariable(module.ModuleEnv, name);
        if (!found) return null;
        if (MemberHasArgs(member))
        {
            if (root.Value is not VBArray array
                || member.iCS_S_ProcedureOrArrayCall() is not { } call || call.argsCall().Length != 1)
                return await expressionExecutor.ResolveQualifiedMemberValue(qualifier, [member], context) as Vb6Value?;
            var indices = await expressionExecutor.ResolveSubscripts(await expressionExecutor.EvaluateCallArgs(call.argsCall(0)));
            try { root = await expressionExecutor.ReadArrayElement(array, indices); }
            catch (IndexOutOfRangeException)
            {
                throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
            }
        }
        return await expressionExecutor.MemberBang(root, member);
    }

    private bool TryResolveStatementQualifier(string? name, out BasicInterpreter.QualifierTarget qualifier)
    {
        qualifier = default;
        // Only whether there is one: a form's name is a variable, and asking must not make its instance (#822).
        return name is not null
            && !interpreter.ExecutionContext.TryInspectVariable(currentEnv, name, out _)   // a same-named variable shadows the qualifier
            && interpreter.TryResolveQualifier(name, currentModule, out qualifier);
    }

    // The standard module that a chain starts from, and which of its members is the module's: none for `obj.X`, which most chains are.
    private (ModuleInfo Module, int First)? ModuleOf(VB6Parser.ICS_S_MembersCallContext? chain) =>
        chain?.iCS_S_VariableOrProcedureCall() is { } lead && lead.typeHint() is null && lead.dictionaryCallStmt() is null && chain.dictionaryCallStmt() is null
        && lead.ambiguousIdentifier().CachedText() is var name && !currentEnv.TryGetVariableLocation(name, out _)
        && TryResolveModuleReceiver(name, chain.iCS_S_MemberCall(), out var qualifier, out var first) ? (qualifier.Module!, first) : null;

    private bool TryResolveModuleReceiver(string? lead, VB6Parser.ICS_S_MemberCallContext[] members,
        out BasicInterpreter.QualifierTarget qualifier, out int firstMember)
    {
        firstMember = 0;
        if (!TryResolveStatementQualifier(lead, out qualifier))
            return false;
        if (qualifier.Kind == BasicInterpreter.QualifierKind.Module)
            return true;

        if (qualifier.Kind != BasicInterpreter.QualifierKind.Project || members is not [{ } first, ..])
            return false;
        // The project's name can precede a standard module (#6866). A variable on its own can have an Enum's name.
        if (first.iCS_S_VariableOrProcedureCall() is { } moduleName && interpreter.TryResolveQualifier(moduleName.GetText(), currentModule, out var inner)
            && (members.Length > 1 || inner.Kind == BasicInterpreter.QualifierKind.Module))
        {
            (qualifier, firstMember) = (inner, 1);
            return inner.Kind == BasicInterpreter.QualifierKind.Module;
        }
        // Or what one of them exports: `Project1.a(1) = x` is `Module1.a(1) = x` (measured, #6952 and #9007).
        if (interpreter.ExporterOf(UdtFieldName(first)) is not { Kind: InterpreterModuleKind.Standard } owner)
            return false;
        qualifier = new(BasicInterpreter.QualifierKind.Module, owner, null);
        return true;
    }

    // Resolve only the measured standard-module targets (#1006, #965, #173), at the statement's point of use.
    // Keep the existing variable-first precedence; other qualifiers and unmeasured targets use the old path.
    private async ValueTask<bool> TryStoreModuleMember(VB6Parser.ICS_S_MembersCallContext target, (ModuleInfo Module, int First)? receiver, Vb6Value value,
        bool reference, Antlr4.Runtime.ParserRuleContext context, bool propertiesOnly = false)
    {
        // An enclosing With changes nothing here: only a leading-dot member reads the With object (measured, #1006).
        if (receiver is not var (module, firstMember) || target.iCS_S_MemberCall() is not { } members || members.Length != firstMember + 1)
            return false;
        var member = members[firstMember];
        // `Module1.GF!Text1 = x` stores in what the name after `!` finds, not in GF.
        if (ExpressionExecutor.BangOf(member) is not null)
            return false;
        var name = UdtFieldName(member);
        if (module.PrePass.Properties.TryGetValue(name, out var property)
            && (ReferenceEquals(module, currentModule) || BasicInterpreter.IsVisibleOutside(property)))
        {
            if (member.iCS_S_ProcedureOrArrayCall() is { } indexed && indexed.argsCall().Length > 1)
                return false;
            await StoreModuleProperty(module, property, member.iCS_S_ProcedureOrArrayCall()?.argsCall().FirstOrDefault(), value, reference, context);
            return true;
        }
        if (propertiesOnly)
            return false;
        if (member.iCS_S_ProcedureOrArrayCall() is { } chained && await StorePastModuleIndexes(module, name, chained, value, context))
            return true;
        if (!reference && module.PrePass.Procedures.GetValueOrDefault(name) is { } called
            && (ReferenceEquals(module, currentModule) ? MemberHasArgs(member) || !IsOwnResult(currentEnv, name) : !called.IsPrivate)
            && await LetIntoFunction(module, called, member.iCS_S_ProcedureOrArrayCall()?.argsCall().FirstOrDefault(), value, member.GetText(), context))
            return true;
        if (!SeesVariable(module, name))
            return false;
        // `M.b("x") = 5` sets the default member of the object that b holds, as `b("x") = 5` does (measured, #8946).
        if (!reference && member.iCS_S_ProcedureOrArrayCall()?.argsCall() is [var onObject]
            && interpreter.ExecutionContext.TryInspectVariable(module.ModuleEnv, name, out var holding)
            && (holding.Value is VbObject || holding.Value is null && holding.Type == Vb6Value.ValueType.Object))
        {
            var at = await expressionExecutor.EvaluateDefaultMemberArgs(onObject);
            var (_, onto) = await interpreter.ReadVariable(module.ModuleEnv, name);
            if (onto.Value is VbCollection items)
                throw items.ItemAssigned(onto, at, VbCollection.ItemAssignment.Index);
            await interpreter.LetDefaultMember(onto, CallArgumentValues.ToIndexArgs(at), await ForIndexOf(onto, value, context), context,
                stmtFrames, expressionExecutor, fromVariable: true);
            return true;
        }
        Vb6Value old;
        if (reference && !MemberHasArgs(member))
        {
            if (!interpreter.ExecutionContext.TryInspectVariable(module.ModuleEnv, name, out old))
                return false;
        }
        else
        {
            var (found, previous) = await interpreter.ReadVariable(module.ModuleEnv, name);
            if (!found) return false;
            old = previous;
        }
        if ((member.iCS_S_VariableOrProcedureCall()?.typeHint() ?? member.iCS_S_ProcedureOrArrayCall()?.typeHint()) is { } hint
            && module.ModuleEnv.TryGetVariableLocation(name, out var hinted))
            expressionExecutor.RefuseMismatchedVariableCharacter(hinted, old, hint);
        if (MemberHasArgs(member))
        {
            // A Set, and a value onto what holds no object, which was stored above: an object takes the index itself, and Nothing and any
            // other value are 91 and 13, once the index is worked out (measured, #8206).
            if (old.Value is not VBArray && member.iCS_S_ProcedureOrArrayCall() is { } onHeld && onHeld.argsCall() is [{ } at] && onHeld.dictionaryCallStmt() is null
                && !old.Type.Equals(Vb6Value.ValueType.UserDefinedType) && expressionExecutor.TakesIndex(module.ModuleEnv, name))
            {
                await StoreAtIndex(old, await expressionExecutor.ResolveCallArgs(at), value, isSet: reference, copied: false, context);
                return true;
            }
            // Only the single index group of a Public array is measured here; leave other targets alone.
            if (old.Value is not VBArray array || member.iCS_S_ProcedureOrArrayCall() is not { } call || call.argsCall().Length != 1)
                return false;
            if (reference)
            {
                await StoreAtIndex(old, await expressionExecutor.ResolveCallArgs(call.argsCall(0)), value, isSet: true, copied: false, context);
                return true;
            }
            var indices = await expressionExecutor.ResolveSubscripts(await expressionExecutor.EvaluateCallArgs(call.argsCall(0)));
            Vb6Value previous;
            try
            {
                previous = array.GetValue(indices);
            }
            catch (IndexOutOfRangeException)
            {
                throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
            }
            if (await LetIntoElementObject(old, array, previous, value, call, context))
                return true;
            array.SetValue(indices, interpreter.CopyForStore(value));
            await interpreter.ReleaseRef(previous);
            return true;
        }
        // A Let of the whole variable has been stored by now, as the bare name's is.
        if (!reference)
            return false;
        // Publish before releasing: Class_Terminate observes the new slot, as for a bare Set.
        RefuseSetOfArray(module.ModuleEnv, name);
        interpreter.AddRef(value);
        try
        {
            interpreter.ExecutionContext.TryUpdateVariable(module.ModuleEnv, name, value);
        }
        catch
        {
            await interpreter.ReleaseRef(value);
            throw;
        }
        await interpreter.ReleaseRef(old);
        return true;
    }

    public override async Task<ControlFlow> VisitLetStmt(VB6Parser.LetStmtContext context)
    {
        // `a(1)(0) = 9` and `F()(1) = 7`, whose last index group VB6 evaluates before the value (#1476).
        if (context.implicitCallStmt_InStmt().iCS_S_ProcedureOrArrayCall() is { } chain
            && ExpressionExecutor.ParenGroups(chain) is { Count: > 1 } chainGroups
            && chain.ambiguousIdentifier() is not null && chain.typeHint() is null && chain.dictionaryCallStmt() is null)
            return await LetIntoIndexChain(context, chain, chainGroups);
        if (IsMidStatement(context, out var midCall, out var midBytes))
            return await MidStatement(context, midCall, midBytes);

        // A peek, not a read: an event result whose incoming value is unmeasured refuses a read until it's assigned (#1099).
        if (context.implicitCallStmt_InStmt().iCS_S_VariableOrProcedureCall() is { } earlyTarget
            && earlyTarget.dictionaryCallStmt() is null
            && currentEnv.TryGetVariableLocation(earlyTarget.ambiguousIdentifier().CachedText(), out var earlySlot)
            && interpreter.ExecutionContext.State.TryRead(earlySlot, out var earlyHeld) && !earlyHeld.Type.IsArray)
            RefuseEarlyBoundLet(interpreter.ExecutionContext.State.DeclaredViewOf(earlySlot));
        var value = await expressionExecutor.EvaluateValueFast(context.valueStmt());
        return await CompleteLet(context, value);
    }

    /// <summary>What a Let of a member stores in. <see cref="Members"/> is what's left to name in it: the last member alone, once those
    /// before it are read (<see cref="Chained"/>).</summary>
    private readonly record struct LetReceiver(Vb6Value Holder, VB6Parser.ICS_S_MemberCallContext[] Members, string Lead, bool Chained);

    private async ValueTask<LetReceiver> ReadLetReceiver(VB6Parser.ICS_S_MembersCallContext membersCall, VB6Parser.LetStmtContext context)
    {
        // A leading dot (`.Member = value`) has no leading part — resolve against the innermost With target.
        var members = membersCall.iCS_S_MemberCall();
        Vb6Value variable;
        string identifier;
        if (membersCall.iCS_S_VariableOrProcedureCall() is { } leadPart)
        {
            identifier = leadPart.GetText();
            bool leadFound;
            if (leadPart.dictionaryCallStmt() is { } bang && bang.argsCall() is null && leadPart.typeHint() is null
                && leadPart.ambiguousIdentifier().CachedText().Equals("Me", StringComparison.OrdinalIgnoreCase)
                && interpreter.ExecutionContext.TryInspectVariable(currentEnv, "Me", out var formReceiver)
                && formReceiver.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form })
            {
                variable = await expressionExecutor.Bang(formReceiver, bang);
                leadFound = true;
            }
            // `f!Command1.Caption = x` (measured, #8075).
            else if (leadPart.dictionaryCallStmt() is not null)
            {
                variable = await expressionExecutor.EvaluateValueFast(leadPart);
                leadFound = true;
            }
            else if (members.Length > 1
                && TryResolveModuleReceiver(identifier, members, out var qualifier, out var firstMember)
                && members.Length > firstMember + 1
                && await ReadModuleChainRoot(qualifier, members[firstMember], context) is { } root)
            {
                variable = root;
                members = members[(firstMember + 1)..];
                leadFound = true;
            }
            else if (!interpreter.TryReadNow(currentEnv, identifier, out leadFound, out variable, out var leadNeed))
                (leadFound, variable) = await interpreter.ReadVariableAfter(currentEnv, identifier, leadNeed!);
            if (!leadFound && interpreter.TryResolveProperty(identifier, currentModule, out _, out var leadProperty)
                && leadProperty.Get is not null)
                (leadFound, variable) = (true, await expressionExecutor.EvaluateValueFast(leadPart));
            if (!leadFound && interpreter.TryResolveProcedure(identifier, currentModule, out _, out var leadFunction)
                && leadFunction.IsFunction)
                (leadFound, variable) = (true, await expressionExecutor.EvaluateValueFast(leadPart));
            // `Screen.MousePointer = x`, where nothing the program declares is named Screen (#2431).
            if (!leadFound && interpreter.UnclaimedLibraryObject(identifier) is { } libraryObject)
                (leadFound, variable) = (true, libraryObject);
            // A bare Font in form code is Me.Font, including on the left of a member assignment (#6816). So is any object of a UserControl's
            // own, such as Parent (#7123).
            if (!leadFound
                && FormMembers.TryBare(interpreter.ExecutionContext, currentEnv, identifier, out var form, out var member)
                && (form.ClassDef.HostedControl || identifier.Equals("Font", StringComparison.OrdinalIgnoreCase))
                && member.CanGet && member.RequiredArgs == 0)
                (leadFound, variable) = (true, await interpreter.Loading((Form: form, Name: identifier),
                    static s => FormMembers.Read(s.Form, s.Name)));
            // A read of the name knows whatever else it can be. Of one that nothing declares it says "Variable not defined"
            // under Option Explicit, as VB6 does on this side too (measured, #8527).
            if (!leadFound && !VbIntrinsicNames.IsIntrinsic(identifier)
                && !interpreter.TryResolveQualifier(identifier, currentModule, out _))
                (leadFound, variable) = (true, await expressionExecutor.EvaluateValueFast(leadPart));
            if (!leadFound)
                throw new VBRunTimeException(context, VBStandardError.ObjectRequired, "Can't find variable " + identifier);
        }
        else if (membersCall.iCS_S_ProcedureOrArrayCall() is { } leadProcOrArray)
        {
            // `Command1(i).Caption = x` — the lead is an indexed call (a control-array element); resolve it to
            // the element control, then set the member on it below (Err 340 if the element doesn't exist).
            identifier = leadProcOrArray.ambiguousIdentifier()?.GetText() ?? "<indexed>";
            variable = (Vb6Value)(await expressionExecutor.EvaluateProcedureOrArrayCall(leadProcOrArray))!;
        }
        else if (membersCall.iCS_S_DictionaryCall() is { } withBang)
        {
            identifier = "<With>";
            variable = await expressionExecutor.ReadWithBang(withBang);
        }
        else
        {
            identifier = "<With>";
            variable = WithTargetOrError(context);
        }
        if (members.Length == 1)
            return new(variable, members, identifier, Chained: false);
        // A chain of objects, `Form2.Text1.Text = x` or `obj.Child.Name = x`: every member but the last is read as an
        // expression reads it, which loads Form2 as a read of its control does, and the last is the one assigned (#822).
        variable = await expressionExecutor.ResolveMemberChain(variable, members[..^1], 0, context);
        return new(variable, members[^1..], identifier, Chained: true);
    }

    private async ValueTask<ControlFlow> CompleteLet(VB6Parser.LetStmtContext context, Vb6Value value)
    {
        var target = context.implicitCallStmt_InStmt();
        var ofModule = ModuleOf(target.iCS_S_MembersCall());
        LetReceiver? worked = null;
        if (context.PLUS_EQ() is null && context.MINUS_EQ() is null)
        {
            if (await TryStorePanelLet(context, value))
                return default;
            if (await TryStoreBareModuleProperty(context.implicitCallStmt_InStmt(), value, false, context))
                return default;
            if (context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } propertyTarget
                && await TryStoreModuleMember(propertyTarget, ofModule, value, false, context, propertiesOnly: true))
                return default;
            (var stored, worked) = await TryLetPicture(context, value);
            if (stored)
                return default;
        }
        // A fresh object field is the Let target, before the right-hand object's default is read (E7, #3924).
        if (IsNothingObjectField(context.implicitCallStmt_InStmt()))
            throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        var whole = WholeVariable(target, ofModule);
        var intoArray = IntoArray(whole);
        // A Property Let may take the object itself (#8946). Which one runs, the receiver tells, so it's read first.
        var (handsOver, letReceiver) = IsObjectReference(value) && context.PLUS_EQ() is null && context.MINUS_EQ() is null
            ? await HandsOver(context, value, worked) : (false, null);
        letReceiver ??= worked;
        if (!handsOver)
            value = await LetValue(context, intoArray, value);

        // `c!key = x`: a Collection's item is read-only (measured, #1471, #1492).
        if (target.iCS_S_VariableOrProcedureCall() is { } named && named.dictionaryCallStmt() is { } itemKey && itemKey.argsCall() is null
            && await interpreter.ReadVariable(currentEnv, named.ambiguousIdentifier().CachedText()) is (true, { Value: VbCollection keyed } holder))
            throw keyed.ItemAssigned(holder, [new Vb6Value(ExpressionExecutor.BangKey(itemKey))], VbCollection.ItemAssignment.Member);
        if (EndsInBang(target))
            return await LetIntoBangElement(target, value);

        // `a() = b` is `a = b` where a is a declared array (measured, #8819). Into anything else, those parentheses aren't this.
        if (whole is var (scope, wholeName, wholeHint) && (target.iCS_S_ProcedureOrArrayCall() is null || intoArray))
        {
            var identifier = ReferenceEquals(scope, currentEnv) ? currentModule.PrePass.ResolveEnumMemberName(wholeName) : wholeName;
            // Filling an event result must not read its unmeasured incoming value (#1099).
            var state = interpreter.ExecutionContext.State;
            if (scope.TryGetVariableLocation(identifier, out var resultSlot) && state.IsUnmeasuredInput(resultSlot)
                && state.DeclaredTypeOf(resultSlot) is { } resultType)
            {
                state[resultSlot] = VbNumeric.CoerceOnStore(value, resultType, context);
                return ControlFlow.Nothing;
            }
            // A UDT is a value type: `b = a` stores an independent deep copy so mutating b never touches a.
            if (!interpreter.TryReadNow(scope, identifier, out var letFound, out var oldLet, out var letFoundNeed, trackMemberAccess: false))
                (letFound, oldLet) = await interpreter.ReadVariableAfter(scope, identifier, letFoundNeed!);
            if (!letFound)
            {
                // In a form's code, a property of the form: `Caption = "Ready"` sets the caption (#995, measured), with or
                // without Option Explicit. It used to make a new variable and leave the caption as it was.
                if (FormMembers.TryBare(interpreter.ExecutionContext, scope, identifier, out var form, out var formMember)
                    && !formMember.IsMethod)
                {
                    var direct = IsDirectMouseIconOperand(identifier, context.valueStmt());
                    await interpreter.Loading((Form: form, Name: identifier, Member: formMember, Value: value, Direct: direct),
                        static s => FormMembers.Write(s.Form, s.Name, s.Member, s.Value, s.Direct));
                    return default;
                }
                // A property found here has a Private Let in another module, so the name is a variable of the code's own (measured, #7580).
                if (interpreter.TryResolveProcedure(identifier, currentModule, out var owner, out var called) && called.Accessor is null
                    && await LetIntoFunction(owner, called, null, value, identifier, context))
                    return default;
                // VB6 creates an undeclared variable on first use — a procedure-local Variant, Empty, fresh
                // per call (all measured). "Require Variable Declaration" is OFF by default in VB6, so a
                // module without Option Explicit is the ordinary case rather than a legacy one, and this
                // used to raise Err 424 on it. (#171)
                if (currentModule.PrePass.RequireVariableDefinitions)
                    throw new VBVariableNotDefinedException(identifier);
                if (wholeHint is { } implicitHint)
                {
                    var type = BaseTypeMapper.Map(implicitHint);
                    interpreter.ExecutionContext.AllocUndeclared(scope, identifier, new Vb6Value(type), type);
                }
                else
                    AllocImplicitVariant(identifier);
                interpreter.ExecutionContext.TryGetVariable(scope, identifier, out oldLet);
            }
            if (wholeHint is { } hint && scope.TryGetVariableLocation(identifier, out var hintedSlot))
                expressionExecutor.RefuseMismatchedVariableCharacter(hintedSlot, oldLet, hint);
            if (oldLet.Value is VBSSTab)
                return default;

            if (oldLet.Value is VBSlider sliderTarget
                && scope.TryGetVariableLocation(identifier, out var sliderSlot)
                && IsObjectVariable(scope, identifier, sliderSlot))
            {
                SliderMembers.TrySet(sliderTarget, "Value", value);
                return default;
            }
            // A Let into a variable declared As Collection assigns its default member, which needs an index: VB6's "Argument
            // not optional" (measured, #1471). Into any other object variable it is the held object's default member, and a
            // Variant simply takes the value (#1493).
            if (scope.TryGetVariableLocation(identifier, out var letSlot))
            {
                var shares = SharesObjectVariable(scope, identifier, letSlot);
                var letView = shares || scope.ObjectParameters.Contains(identifier) ? "Object" : interpreter.ExecutionContext.State.DeclaredViewOf(letSlot);
                if ((shares || IsObjectVariable(scope, identifier, letSlot))
                    && (await LetClassDefault(shares ? oldLet.AsVariant() : oldLet, value, interpreter.ProjectClassFor(letView ?? "") is not null, context, letView)
                        || TryLetIntoObject(oldLet, value, letView, identifier, context)))
                    return default;
            }
            // Whatever takes a plain value from here on gets one: an object stored here wouldn't be counted.
            if (handsOver && IsObjectReference(value))
                value = await LetValue(context, intoArray, value);
            VBArray? objectArrayDestination = null;
            if (checkedArrayReturn is { } declaredReturn && IsProcedureName(scope, identifier))
                value = ArrayStore(declaredReturn, value, context, (oldLet.Value as VBArray)?.DeclaredClass);
            else if (scope.TryGetVariableLocation(identifier, out var letLocation)
                     && interpreter.ExecutionContext.State.IsDeclaredArray(letLocation) && oldLet.Type.IsArray)
            {
                // `x = 5` with x As Variant, given a caller's array: it takes another array of that type, and anything else is 458 and leaves
                // the array as it was (measured, #9014). VB6 clears a fixed one that's given an array of its type; it's 13 here, and keeps its values.
                if (scope.VariantParameters.Contains(identifier)
                    && !(value.Value is VBArray given && given.ElementType == (oldLet.Value as VBArray)?.ElementType))
                    throw new VBRunTimeException(context, VBStandardError.VariableUsesATypeNotSupportedInVisualBasic);
                // A fixed array cannot be assigned at all (measured, #970, #1588). Named directly it does not compile, whatever
                // the value, a Variant's included: "Can't assign to array", raised here as the statement runs. Through a ByRef
                // parameter sharing it, it is 13, and the array is left as it was. Fixedness is the declaring slot's
                // (ExecutionState.MarkFixedArray), as for ReDim.
                if (interpreter.ExecutionContext.State.IsFixedArray(letLocation))
                {
                    if (scope.Parameters.Contains(identifier))
                        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
                    throw new VBCompileErrorException("Can't assign to array");
                }
                // A dynamic one takes what a Function declared with its type takes. The slot's array carries the declared
                // type, since nothing else is ever stored there, and a ByRef parameter's is its caller's.
                // Through a Variant, the object-array declarations suffice, whatever classes the elements hold (#7539).
                if (oldLet.Value is VBArray destination && (CanCopyObjectArrayFromVariant(destination, value, context)
                    || destination.ObjectElementView is not null && scope.VariantParameters.Contains(identifier)))
                    objectArrayDestination = destination;
                else
                    value = ArrayStore(oldLet.Type, value, context, (oldLet.Value as VBArray)?.DeclaredClass,
                        (oldLet.Value as VBArray)?.FixedStringWidth);
            }
            if (value.Value is VBArray { FixedStringWidth: not null } && !intoArray)
            {
                // Into a variable declared with a scalar type it is VB6's "Type mismatch" (measured for String and Long, #179
                // review); into a Variant, or a Function As Variant, the coercion error (measured).
                if (scope.TryGetVariableLocation(identifier, out var scalarTarget)
                    && interpreter.ExecutionContext.State.DeclaredTypeOf(scalarTarget) is { } scalarType
                    && scalarType != Vb6Value.ValueType.EmptyVariant && !scalarType.IsArray)
                    throw new VBCompileErrorException("Type mismatch");
                throw new VBCompileErrorException("Can't assign or coerce array of fixed-length string or user-defined type to Variant");
            }
            // Check before copying, since the copy takes references to the objects it holds.
            ModuleExecutionContext.RefuseLockedArrayStore(oldLet, context);
            var stored = objectArrayDestination is not null ? interpreter.CopyObjectArrayForStore((VBArray)value.Value!, objectArrayDestination)
                : intoArray ? interpreter.CopyDeclaredArrayForStore(value) : interpreter.CopyForStore(value);
            if (objectArrayDestination is null && intoArray && stored.Value is VBArray storedArray)
            {
                var previousArray = oldLet.Value as VBArray;
                if (storedArray.ElementType == Vb6Value.ValueType.Object)
                    storedArray.DeclaredClass = previousArray?.DeclaredClass;
                storedArray.DeclaredControlView = previousArray?.DeclaredControlView;
                storedArray.DeclaredEnum = previousArray?.DeclaredEnum;
            }
            interpreter.ExecutionContext.TryUpdateVariable(scope, identifier, stored);
            // Refcount (Phase 4.2): a Variant slot that held an object and is now overwritten by a scalar drops
            // that reference — release it (no-op unless the old value was an object). The new value is non-object
            // (guarded above), so no AddRef is needed.
            await interpreter.ReleaseRef(oldLet);
            return ControlFlow.Nothing;
        }
        else if (context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } membersCall)
        {
            // Enum members are constants, including the shared-name E.E (#1637).
            if (membersCall.iCS_S_VariableOrProcedureCall() is { } enumLead
                && interpreter.EnumIsQualifier(enumLead.GetText(), currentEnv, currentModule)
                && interpreter.TryResolveEnum(enumLead.GetText(), currentModule, out var enumMembers)
                && membersCall.iCS_S_MemberCall() is { Length: 1 } enumTail
                && enumMembers.ContainsKey(PrePass.EnumMemberName(ExpressionExecutor.MemberName(enumTail[0]))))
                throw new VBCompileErrorException("Assignment to constant not permitted");

            if (await TryStoreModuleMember(membersCall, ofModule, value, false, context))
                return default;

            var (variable, members, identifier, chained) = letReceiver ?? await ReadLetReceiver(membersCall, context);

            // UDT field assignment (`e.City = x`, nested `e.Address.City = x`) — navigate to the innermost owned
            // bag and set the field in place (the slot holds the same VbUdt reference, so the write persists).
            // The owned bag is shared with its slot; a returned UDT instead owns a disposable copy.
            // A returned UDT is a copy: its field store is discarded (#173).
            if (variable.Value is VbUdt)
            {
                await SetUdtField(variable, members, value, context);
                return default;
            }

            // Me.mN = value cannot reach a Private class field (vb6.exe SP6, #2121).
            if (!chained && !MemberHasArgs(members[0])
                && identifier.Equals("Me", StringComparison.OrdinalIgnoreCase)
                && variable.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Class } me
                && me.ClassDef.PrePass.PrivateVariables.Contains(UdtFieldName(members[0])))
                throw new VBCompileErrorException("Method or data member not found");
            ExpressionExecutor.RequireMemberReceiver(variable, context);
            await expressionExecutor.RequireObjectHeld(variable, MemberHasArgs(members[0]) ? members[0].iCS_S_ProcedureOrArrayCall()!.argsCall(0) : null, context);

            if (await LetIntoItem(variable, members[0], value, context))
                return default;
            var assignedMember = UdtFieldName(members[0]);
            // `f!Text1.Text = x`, with Text1 a control array: the array has no Text (measured, #8075).
            if (variable.Value is ControlArrayGroup && ExpressionExecutor.IsLateBoundMemberRead(variable))
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            if (variable.Value is VBUserControl.Extender extender)
                variable = extender.ResolveOwnMember(assignedMember, PlacedUserControlMembers.Access.Let) ?? variable;
            variable = VBUserControl.RootObject.Holding(variable, assignedMember);
            variable = PlacedUserControlMembers.Resolve(variable, assignedMember, PlacedUserControlMembers.Access.Let);
            // A class instance member value-assign (`obj.Member = x`, no `Set`). A Property Let accessor wins
            // over a raw field write (the value coerces to the Let parameter's declared type inside the call);
            // otherwise write into the instance's own env slot (a UDT value is copied so the object owns it).
            // Nothing → Error 91.
            if (variable.Type == Vb6Value.ValueType.Object)
            {
                if (variable.Value is not VbObject vobj)
                    throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
                if (await StoreThroughMember(variable, vobj, members[0], value, isSet: false, context)
                    || await LetLateBoundMember(variable, vobj, members[0], value, context)
                    || await LetEarlyBoundMember(variable, vobj, members[0], value, context))
                    return default;
                if (MemberHasArgs(members[0]))
                {
                    var indexedName = UdtFieldName(members[0]);
                    var propertyName = VbInterface.ResolveMember(variable, vobj, indexedName);
                    if (propertyName is not null
                        && vobj.ClassDef.PrePass.Properties.TryGetValue(propertyName, out var indexedProperty))
                    {
                        if (indexedProperty.Let is null && indexedProperty.Get is { Parameters.Count: 0 } getter
                            && interpreter.ProjectClassFor(getter.ReturnUdtTypeName ?? "") is not null
                            && members[0].iCS_S_ProcedureOrArrayCall() is { } getCall && getCall.argsCall().Length == 1)
                        {
                            var result = await interpreter.RunProcedure(vobj.ClassDef, getter, [], vobj.InstanceEnv, variable, stmtFrames)
                                ?? throw new NotImplementedException("A parameterless Get without a value is unmeasured (#4906)");
                            await interpreter.LetDefaultMember(result, await expressionExecutor.ResolveDefaultIndex(getCall.argsCall(0), result, let: true), value, context, stmtFrames, expressionExecutor);
                            return default;
                        }
                        if (indexedProperty.Let is not { } indexedLetter
                            || members[0].iCS_S_ProcedureOrArrayCall() is not { } propertyCall
                            || propertyCall.argsCall().Length != 1)
                            throw new NotImplementedException("This indexed Property Let assignment is not implemented (#177)");
                        var args = await expressionExecutor.ResolveCallArgs(propertyCall.argsCall(0), parameters: IndexParameters(indexedLetter), late: BasicInterpreter.CallsLateBound(variable));
                        if (BasicInterpreter.CallsLateBound(variable))
                            value = GivenLate(indexedLetter, vobj.ClassDef, value, context);
                        args.Add(new CallArg(value, null));
                        await interpreter.RunProcedure(vobj.ClassDef, indexedLetter, args, vobj.InstanceEnv, variable, stmtFrames);
                        return default;
                    }
                    if (string.Equals(variable.DeclaredAs, vobj.ClassName, StringComparison.OrdinalIgnoreCase)
                        && members[0].iCS_S_ProcedureOrArrayCall() is { } indexed && indexed.argsCall().Length == 1
                        && await interpreter.ReadVariable(vobj.InstanceEnv, indexedName) is (true, var field)
                        && expressionExecutor.IsVariantArrayField(vobj, indexedName, field))
                    {
                        interpreter.NoteMemberAccess(vobj, indexedName, currentModule.Name, context.Start.Line);
                        var indices = await expressionExecutor.EvaluateCallArgs(indexed.argsCall(0));
                        // VB6 writes into a copy of the field's array, leaving the field unchanged (#1435).
                        // Only an in-bounds store is measured; keep other stores refused.
                        if (field.Value is VBArray array && indices.Count == array.Rank)
                        {
                            try
                            {
                                array.GetValue(await expressionExecutor.ResolveSubscripts(indices));
                                return default;
                            }
                            catch (IndexOutOfRangeException) { }
                            catch (VBRunTimeException) { }
                        }
                    }
                    if (await LetIntoIndexed(variable, vobj, members[0], value, context))
                        return default;
                    if (vobj.ClassDef.Kind == InterpreterModuleKind.Form && !BasicInterpreter.IsLateBound(variable)
                        && interpreter.ExecutionContext.TryInspectVariable(vobj.InstanceEnv, indexedName, out var controlField)
                        && ExpressionExecutor.IsEarlyBoundTextBoxField(variable, controlField))
                        throw new VBCompileErrorException("Can't assign to read-only property");
                    throw new NotImplementedException("Parameterized/indexed object member assignment is not supported");
                }
                var fieldName = VbInterface.ResolveMember(variable, vobj, UdtFieldName(members[0]))
                    ?? throw BasicInterpreter.NoSuchMember(variable, vobj, UdtFieldName(members[0]), context);
                if (vobj.ClassDef.PrePass.Properties.TryGetValue(fieldName, out var prop) && prop.Let is { } letter)
                {
                    if (BasicInterpreter.CallsLateBound(variable))
                        value = GivenLate(letter, vobj.ClassDef, value, context);
                    await interpreter.RunProcedure(vobj.ClassDef, letter, [new CallArg(value, null)], vobj.InstanceEnv, variable, stmtFrames);
                    return default;
                }
                if (PlacedUserControlMembers.LacksOwnVariable(vobj, fieldName))
                    throw new VBRunTimeException(context, VBStandardError.MethodOrDataMemberNotFound, fieldName);
                interpreter.NoteMemberAccess(vobj, fieldName, currentModule.Name, context.Start.Line);
                if (!interpreter.TryReadNow(vobj.InstanceEnv, fieldName, out var isField, out var oldFieldLet, out var isFieldNeed))
                    (isField, oldFieldLet) = await interpreter.ReadVariableAfter(vobj.InstanceEnv, fieldName, isFieldNeed!);
                if (isField)
                {
                    // An object field takes a Let as an object variable does (measured, #1493: `h.o = 8` is 438).
                    if (vobj.InstanceEnv.TryGetVariableLocation(fieldName, out var fieldSlot)
                        && !interpreter.ExecutionContext.State.IsVariant(fieldSlot))
                    {
                        var fieldView = interpreter.ExecutionContext.State.DeclaredViewOf(fieldSlot);
                        RefuseEarlyBoundLet(fieldView);
                        // VB6 finds its default member as the program runs, whatever the variable is declared as (measured, #8946).
                        if (await LetClassDefault(oldFieldLet.AsVariant(), value,
                                interpreter.ProjectClassFor(interpreter.ExecutionContext.State.DeclaredClassOf(fieldSlot) ?? "") is not null, context,
                                fieldView)
                            || LetIntoMember(variable, fieldSlot, oldFieldLet, value, context))
                            return default;
                    }
                    ModuleExecutionContext.RefuseLockedArrayStore(oldFieldLet, context);
                    if (BasicInterpreter.IsLateBound(variable)
                        && interpreter.ExecutionContext.State.DeclaredTypeOf(fieldSlot) is { } fieldType)
                        value = VbNumeric.CoerceThroughObject(value, fieldType, context);
                    interpreter.ExecutionContext.TryUpdateVariable(vobj.InstanceEnv, fieldName, interpreter.CopyForStore(value));
                    // A field that held an object, now overwritten by a scalar via Let, drops that reference.
                    await interpreter.ReleaseRef(oldFieldLet);
                    return default;
                }
                if (vobj.ClassDef.HostedControl && RuntimeScale.IsLateBound(variable) && FormMembers.IsCoordinateMember(fieldName))
                    throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
                // A form's built-in property is its window's: `Me.Caption = "x"` (#822). One VB6's Form has is set as the bare
                // name is, so a read-only one is VB6's compile error and one HexIDE lacks is not implemented (#995). Any
                // other is set below, as a control's is.
                if (vobj.ClassDef.Kind == InterpreterModuleKind.Form && FormMembers.IsMember(vobj, fieldName, out var formMember)
                    && !formMember.IsMethod)
                {
                    var direct = IsDirectMouseIconOperand(fieldName, context.valueStmt());
                    var lateBound = RuntimeScale.IsLateBound(variable);
                    await interpreter.Loading((Form: vobj, Name: fieldName, Member: formMember, Value: value, Direct: direct, LateBound: lateBound),
                        static s => FormMembers.Write(s.Form, s.Name, s.Member, s.Value, s.Direct, s.LateBound));
                    return default;
                }
                if (vobj.ClassDef.Kind == InterpreterModuleKind.Form
                    && string.Equals(variable.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase)
                    && !FormMembers.IsMember(vobj, fieldName, out _))
                    throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
                FormMembers.RefuseEarlyBoundFormOnlyMember(vobj, fieldName, variable);
                variable = await interpreter.Loading((Form: vobj, Member: fieldName), static s => s.Form.BuiltInMembersFor(s.Member)) is { } formWindow
                    ? new Vb6Value(formWindow)
                    : throw BasicInterpreter.NoSuchMember(variable, vobj, fieldName, context);
            }

            value.RefuseOddBytes("Property assignment " + UdtFieldName(members[0]));
            if (members[0].iCS_S_ProcedureOrArrayCall() is { } tabStripCall && tabStripCall.argsCall().Length == 1)
            {
                var tabName = UdtFieldName(members[0]);
                if (variable.Value is VBTabStrip tabStrip && tabName.Equals("Tabs", StringComparison.OrdinalIgnoreCase))
                {
                    var indexes = await expressionExecutor.EvaluateCallArgs(tabStripCall.argsCall(0));
                    if (indexes.Count != 1)
                        throw TabStripMembers.Refused("Tabs index arguments");
                    tabStrip.Model.Item(indexes[0]).Caption = InBoxValues.Shown(InBoxValues.Text(value));
                    return default;
                }
                if (variable.Value is Components.InBox.TabStripTabs tabCollection && tabName.Equals("Item", StringComparison.OrdinalIgnoreCase))
                {
                    var indexes = await expressionExecutor.EvaluateCallArgs(tabStripCall.argsCall(0));
                    if (indexes.Count != 1)
                        throw TabStripMembers.Refused("Tabs index arguments");
                    tabCollection.Owner.Model.Item(indexes[0]).Caption = InBoxValues.Shown(InBoxValues.Text(value));
                    return default;
                }
            }

            if (variable.Value is VBSSTab tab && SSTabMembers.IsIndexed(UdtFieldName(members[0]))
                && members[0].iCS_S_ProcedureOrArrayCall() is { } tabItem && tabItem.argsCall().Length == 1)
            {
                SSTabMembers.WriteIndexed(tab, UdtFieldName(members[0]),
                    await expressionExecutor.EvaluateCallArgs(tabItem.argsCall(0)), value);
                return default;
            }
            // A list's List(i) = text and a ListBox's Selected(i) = b, the control members here that take an index (#821,
            // #1395).
            if (variable.Value is Control listControl && ListMembers.IsList(listControl)
                && members[0].iCS_S_ProcedureOrArrayCall() is { } listItem && listItem.argsCall().Length == 1)
            {
                if (UdtFieldName(members[0]).Equals("List", StringComparison.OrdinalIgnoreCase)
                    || UdtFieldName(members[0]).Equals("ItemData", StringComparison.OrdinalIgnoreCase))
                {
                    ControlMembers.TryWrite(variable, UdtFieldName(members[0]), await expressionExecutor.EvaluateCallArgs(listItem.argsCall(0)), value);
                    return default;
                }
                if (listControl is VBListBox listBox && UdtFieldName(members[0]).Equals("Selected", StringComparison.OrdinalIgnoreCase))
                {
                    ControlMembers.TryWrite(variable, "Selected", await expressionExecutor.EvaluateCallArgs(listItem.argsCall(0)), value);
                    return default;
                }
            }

            var memberIdentifier = members[0].GetText().TrimStart('.') ?? throw new VBRunTimeException(context, VBStandardError.ObjectRequired, "Null member name");

            if (variable.Value is VBStatusBar statusBar && UdtFieldName(members[0]).Equals("Panels", StringComparison.OrdinalIgnoreCase)
                && members[0].iCS_S_ProcedureOrArrayCall() is { } panelCall && panelCall.argsCall().Length == 1)
            {
                statusBar.Panels.Item(await expressionExecutor.EvaluateCallArgs(panelCall.argsCall(0))).SetText(value);
                return default;
            }

            if (variable.Value is StatusBarPanels panelItems && UdtFieldName(members[0]).Equals("Item", StringComparison.OrdinalIgnoreCase)
                && members[0].iCS_S_ProcedureOrArrayCall() is { } panelItemCall && panelItemCall.argsCall().Length == 1)
            {
                panelItems.Item(await expressionExecutor.EvaluateCallArgs(panelItemCall.argsCall(0))).SetText(value);
                return default;
            }

            // A Collection's members can't be assigned (measured, #1471): `c.Item(1) = x` is 424 once its index is found
            // (#1492), and `c.Count = 5` is VB6's compile error. Any other is 438, as reading it is.
            if (variable.Value is VbCollection memberItems)
                throw UdtFieldName(members[0]).ToLowerInvariant() switch
                {
                    "item" => memberItems.ItemAssigned(variable,
                        members[0].iCS_S_ProcedureOrArrayCall() is { } itemCall && itemCall.argsCall().Length == 1
                            ? await expressionExecutor.EvaluateCallArgs(itemCall.argsCall(0))
                            : [], VbCollection.ItemAssignment.Member),
                    "count" => new VBCompileErrorException("Function call on left-hand side of assignment must return Variant or Object"),
                    _ => new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
                };

            if (variable.Value is ListViewItem viewItem && UdtFieldName(members[0]).Equals("SubItems", StringComparison.OrdinalIgnoreCase)
                && members[0].iCS_S_ProcedureOrArrayCall() is { } subCall && subCall.argsCall().Length == 1)
            {
                viewItem.SetSubItem(await expressionExecutor.EvaluateCallArgs(subCall.argsCall(0)), value);
                return default;
            }
            if (variable.Value is VBTabStrip)
                ControlMembers.RefuseErrorValue(variable, memberIdentifier, value);
            if (await TabStripMembers.Set(variable.Value, memberIdentifier, value, interpreter, currentModule, currentEnv))
                return default;
            if (members[0].iCS_S_ProcedureOrArrayCall() is { } toolbarCall && toolbarCall.argsCall().Length == 1)
            {
                ToolbarItems? collection = variable.Value switch
                {
                    VBToolbar bar when UdtFieldName(members[0]).Equals("Buttons", StringComparison.OrdinalIgnoreCase) => bar.Buttons,
                    ToolbarItems items when UdtFieldName(members[0]).Equals("Item", StringComparison.OrdinalIgnoreCase) => items,
                    ToolbarItem item when UdtFieldName(members[0]).Equals("ButtonMenus", StringComparison.OrdinalIgnoreCase)
                        && item.TryGetProperty("ButtonMenus", out var menus) => (ToolbarItems)menus.Value!,
                    _ => null,
                };
                if (collection is not null)
                {
                    ((ToolbarItem)collection.Item(await expressionExecutor.EvaluateCallArgs(toolbarCall.argsCall(0))).Value!).SetDefault(value);
                    return default;
                }
            }
            if (variable.Value is ICSharpAsyncPropertyBag asyncPropertyBag
                && await asyncPropertyBag.TrySetPropertyAsync(memberIdentifier, value))
                return default;

            var throughObject = variable.HeldAsVariant || string.Equals(variable.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase);
            if (throughObject && variable.Value is VBUserControl.RootObject && FormMembers.IsCoordinateMember(memberIdentifier))
                throw new NotImplementedException($"UserControl.{memberIdentifier} through an Object variable is not implemented (#4693)");
            if (throughObject && variable.Value is VbApp app && app.TrySetStandardExeProperty(memberIdentifier, value, lateBound: true))
                return default;

            if (InBoxTag.TryLet(interpreter, variable.Value, memberIdentifier, value))
                return default;
            // Non-control property bags keep their own path; control bags share ControlMembers.
            if (variable.Value is not Control && variable.Value is ICSharpPropertyBag propertyBag
                && propertyBag.TrySetProperty(memberIdentifier, value))
                return default;

            if (variable.Type != Vb6Value.ValueType.Control ||
                variable.Value is not Control control)
                throw new VBRunTimeException(context, VBStandardError.MethodOrDataMemberNotFound, $"Variable {identifier} doesn't have member {memberIdentifier}");
            // Every member of a control Controls.Remove took out is 735 (measured, #1556).
            VBProps.RefuseIfRemoved(control);

            if (control is VBToolbar && membersCall.iCS_S_VariableOrProcedureCall() is not null)
                VBToolbar.CheckListLet(variable, memberIdentifier, value);

            if (control is VBMSFlexGrid grid && !ExtenderMembers.HasProperty(grid, memberIdentifier) && !memberIdentifier.Equals("Enabled", StringComparison.OrdinalIgnoreCase))
            {
                if (!MemberHasArgs(members[0]))
                    ControlMembers.RefuseErrorValue(variable, memberIdentifier, value);
                var gridMember = members[0].iCS_S_ProcedureOrArrayCall();
                var gridArgs = gridMember is not null && gridMember.argsCall().Length == 1
                    ? await expressionExecutor.EvaluateCallArgs(gridMember.argsCall(0)) : [];
                if (string.Equals(UdtFieldName(members[0]), "Sort", StringComparison.OrdinalIgnoreCase))
                    await FlexGridMembers.SortAsync(grid, gridArgs, value);
                else
                    await FlexGridMembers.WriteAsync(grid, UdtFieldName(members[0]), gridArgs, value, throughObject);
                return default;
            }

            if (await ControlMembers.TryWriteAsync(variable, memberIdentifier, null, value))
                return default;
            VB6ControlMembers.RefuseUnresolved(variable, UdtFieldName(members[0]));
            throw new VBRunTimeException(context, VBStandardError.MethodOrDataMemberNotFound, $"Variable {identifier} doesn't have member {memberIdentifier}");
        }
        if (context.implicitCallStmt_InStmt().iCS_S_ProcedureOrArrayCall() is { } procedureOrArrayCall)
        {
            if (procedureOrArrayCall.baseType() != null||
                procedureOrArrayCall.iCS_S_NestedProcedureCall() != null)
                throw new NotImplementedException();

            // `v() = 5` with a parameter that's a Variant (measured, #8914).
            if (HasEmptyBrackets(procedureOrArrayCall) && procedureOrArrayCall.ambiguousIdentifier()?.GetText() is { } variant
                && currentEnv.VariantParameters.Contains(variant) && !currentEnv.ObjectParameters.Contains(variant))
                throw new VBRunTimeException(VBStandardError.SubscriptOutOfRange);
            if (procedureOrArrayCall.argsCall().Length == 0)
            {
                // Declared with a type of its own, it's no array (measured, #8819). What a Variant or a Function does here is another matter.
                if (HasEmptyParentheses(procedureOrArrayCall)
                    && procedureOrArrayCall.ambiguousIdentifier().CachedText() is { } scalar
                    && !string.Equals(currentEnv.ReturnName, scalar, StringComparison.OrdinalIgnoreCase)
                    && currentEnv.TryGetVariableLocation(scalar, out var scalarSlot)
                    && !interpreter.ExecutionContext.State.IsVariant(scalarSlot)
                    && interpreter.ExecutionContext.State.DeclaredTypeOf(scalarSlot) is { IsArray: false } declared
                    && declared != Vb6Value.ValueType.Object)
                    throw new VBCompileErrorException($"Expected array ({scalar})");
                if (HasEmptyParentheses(procedureOrArrayCall) && await LetIntoCalled(procedureOrArrayCall, null, value, context))
                    return default;
                throw new NotImplementedException($"storing into {procedureOrArrayCall.GetText()} is not implemented: it isn't an array");
            }
            if (procedureOrArrayCall.argsCall().Length > 1)
                throw new NotImplementedException($"storing into {procedureOrArrayCall.GetText()} is not implemented (#1476)");

            var identifier = procedureOrArrayCall.ambiguousIdentifier().CachedText() ?? throw new VBRunTimeException(context, VBStandardError.ObjectRequired, "Null variable name");

            if (procedureOrArrayCall.typeHint() is { } elementHint)
                RefuseMismatchedElementCharacter(identifier, elementHint);

            if (await LetIntoCalled(procedureOrArrayCall, procedureOrArrayCall.argsCall(0), value, context))
                return default;

            // Only looked at: a variable declared As New makes its object when it's read below.
            var indexes = interpreter.ExecutionContext.TryInspectVariable(currentEnv, identifier, out var indexedHolder)
                ? await expressionExecutor.EvaluateStoreIndexes(procedureOrArrayCall.argsCall(0), indexedHolder)
                : await expressionExecutor.EvaluateDefaultMemberArgs(procedureOrArrayCall.argsCall(0));
            // A Collection's item is read-only: `c(1) = x` is 424 once the index is found (measured, #1471, #1492).
            if (await interpreter.ReadVariable(currentEnv, identifier) is (true, { Value: VbCollection heldItems } held))
                throw heldItems.ItemAssigned(held, indexes, VbCollection.ItemAssignment.Index);
            if (await interpreter.ReadVariable(currentEnv, identifier) is (true, { Value: ToolbarItems toolbarItems }))
            {
                ((ToolbarItem)toolbarItems.Item(indexes).Value!).SetDefault(value);
                return default;
            }
            if (await interpreter.ReadVariable(currentEnv, identifier) is (true, { Value: StatusBarPanels panels }))
            {
                panels.Item(indexes).SetText(value);
                return default;
            }
            if (await interpreter.ReadVariable(currentEnv, identifier) is (true, { Value: ControlArrayGroup } controlArray))
            {
                LetIntoElement(controlArray, indexes, value, context);
                return default;
            }
            if (!string.Equals(currentEnv.ReturnName, identifier, StringComparison.OrdinalIgnoreCase)
                && await interpreter.ReadVariable(currentEnv, identifier) is (true, var receiver)
                && (receiver.Value is VbObject or Control or ICSharpProxy || receiver.Value is null
                    && interpreter.ProjectClassFor(receiver.DeclaredAs ?? "") is not null))
            {
                var given = CallArgumentValues.ToIndexArgs(indexes);
                if (await LetIntoFormsControl(receiver, given, value, identifier, context))
                    return default;
                await interpreter.LetDefaultMember(receiver, given, await ForIndexOf(receiver, value, context),
                    context, stmtFrames, expressionExecutor, fromVariable: true);
                return default;
            }
            RefuseIndexOnNoObject(identifier, context);
            var indexesAsInt = await expressionExecutor.ResolveSubscripts(indexes);

            if (!interpreter.ExecutionContext.TryGetVariable(currentEnv, identifier, out var array))
                throw NoSuchArray(identifier, context);

            if (!array.Type.IsArray || array.Value is not VBArray arr)
                throw new VBCompileErrorException("Expected array");

            // An element takes a copy, as a variable does (measured, #970: the row-buffer idiom, `rows(i) = row`, and
            // `outer(0) = inner`). That is also what keeps `v(1) = v` from storing an array into itself. What the element
            // held before is released.
            Vb6Value oldElement;
            try
            {
                oldElement = arr.GetValue(indexesAsInt);
            }
            catch (IndexOutOfRangeException)
            {
                throw new VBRunTimeException(procedureOrArrayCall, VBStandardError.SubscriptOutOfRange);
            }
            // An object element holding a class with a default member hands the value to it, and keeps the object (#4694).
            // Outside the try, so the Let's own code is not read as a subscript out of range.
            if (await LetIntoElementObject(array, arr, oldElement, value, procedureOrArrayCall, context))
                return default;
            arr.SetValue(indexesAsInt, interpreter.CopyForStore(value));
            await interpreter.ReleaseRef(oldElement);

            return ControlFlow.Nothing;
        }
        else
        {
            throw new NotImplementedException($"{context.implicitCallStmt_InStmt()} is not supported");
        }
    }

    private async Task<bool> LetIntoCalled(VB6Parser.ICS_S_ProcedureOrArrayCallContext call, VB6Parser.ArgsCallContext? index, Vb6Value value,
        ParserRuleContext context) => CalledFunction(call.ambiguousIdentifier().CachedText(), parentheses: true, out var owner) is { } function
        && await LetIntoFunction(owner, function, index, value, call.GetText(), context);

    // `a$(1) = "x"` stores as `a(1) = "x"` does, once the character is the array's own (measured, #8817). The other names that can stand
    // there are each VB6's compile error.
    private void RefuseMismatchedElementCharacter(string name, VB6Parser.TypeHintContext hint)
    {
        if (!string.Equals(currentEnv.ReturnName, name, StringComparison.OrdinalIgnoreCase)
            && currentEnv.TryGetVariableLocation(name, out var slot)
            && interpreter.ExecutionContext.TryInspectVariable(currentEnv, name, out var held))
        {
            expressionExecutor.RefuseMismatchedVariableCharacter(slot, held, hint);
            return;
        }
        if (interpreter.TryResolveProcedure(name, currentModule, out _, out var procedure))
        {
            if (!procedure.IsFunction)
                throw new VBCompileErrorException(ExpressionExecutor.TypeCharacterMismatch);
            ExpressionExecutor.RefuseMismatchedCharacter(procedure, hint);
            if (!procedure.ReturnsObject)
                throw new VBCompileErrorException("Function call on left-hand side of assignment must return Variant or Object");
        }
        else if (!VbIntrinsicNames.IsIntrinsic(name) && interpreter.GlobalMember(name) is null)
            throw new VBSubOrFunctionNotDefinedException(name);
        throw new NotImplementedException($"storing into {name}{hint.GetText()}(...) is not implemented: it isn't an array");
    }

    // `f!Text1 = x`, `k.F!Text1 = x` and `!Text1 = x` inside a With: the name after `!` is what's assigned to.
    private static bool EndsInBang(VB6Parser.ImplicitCallStmt_InStmtContext target) => target.iCS_S_DictionaryCall() is not null
        || target.iCS_S_VariableOrProcedureCall()?.dictionaryCallStmt() is not null
        || target.iCS_S_ProcedureOrArrayCall()?.dictionaryCallStmt() is not null
        || target.iCS_S_MembersCall() is { } members
            && (members.dictionaryCallStmt() is not null || ExpressionExecutor.BangOf(members.iCS_S_MemberCall()[^1]) is not null);

    private async Task<ControlFlow> LetIntoBangElement(VB6Parser.ImplicitCallStmt_InStmtContext target, Vb6Value value)
    {
        var element = await expressionExecutor.EvaluateValueFast(target);
        value.RefuseOddBytes("Object default assignment");
        if (ControlMembers.DefaultMember(element) is { } member
            && ControlMembers.TryWrite(element, member, null, value))
            return default;
        throw new NotImplementedException($"The default assignment to `{target.GetText()}` is not implemented (#6965)");
    }

    /// <summary>
    /// <c>a(1)(0) = 9</c>: the element of an array that another array's element holds, written through to it, so <c>a</c>
    /// changes, where <c>v = a(1): v(1) = 99</c> changes only <c>v</c>'s copy. <c>F()(1) = 7</c> stores into the result of
    /// the call, which nothing keeps: it compiles, F runs, and nothing else changes. VB6 evaluates the last index group, then
    /// the value, then the other groups, the last of them first, then the first: <c>a(w1)(w2)(w3) = rhs</c> is w3, rhs, w2,
    /// w1. All measured (#1476).
    /// </summary>
    private async Task<ControlFlow> LetIntoIndexChain(VB6Parser.LetStmtContext context,
        VB6Parser.ICS_S_ProcedureOrArrayCallContext call, IReadOnlyList<VB6Parser.ArgsCallContext?> groups)
    {
        async Task<List<Vb6Value>> Subscripted(VB6Parser.ArgsCallContext? group) => group is not null
            ? await expressionExecutor.EvaluateDefaultMemberArgs(group)
            : throw new NotImplementedException($"an empty index group, as in {call.GetText()}, is not implemented (#1476)");

        // The value comes first where the class is declared, and the last index where it isn't (measured, #1476 and #8946).
        var declared = ClassPast(currentEnv, call.ambiguousIdentifier().CachedText(), groups, currentModule);
        var last = declared is null ? await Subscripted(groups[^1]) : null;
        var given = await expressionExecutor.EvaluateValueFast(context.valueStmt());
        var value = IsGivenWhole(context, given) && HandsOverPast(declared, given) ? given : await LetValue(context, evaluated: given);
        last ??= await Subscripted(groups[^1]);
        var middle = new List<Vb6Value>[groups.Count - 2];
        for (var g = groups.Count - 2; g >= 1; g--)
            middle[g - 1] = await Subscripted(groups[g]);
        var holder = await expressionExecutor.EvaluateCallOrElement(call, groups[0]) as Vb6Value?
            ?? throw new NotImplementedException($"storing into {call.GetText()} is not implemented (#1476)");
        foreach (var subscripts in middle)
            holder = await expressionExecutor.IndexResult(holder, subscripts, call);
        await LetPastIndexes(holder, declared, last, value, call, context);
        return ControlFlow.Nothing;
    }

    // Stores at the last index group of `a(1)(0) = 9`, in what the groups before it gave.
    private async Task LetPastIndexes(Vb6Value holder, ModuleInfo? declared, List<Vb6Value> last, Vb6Value value,
        VB6Parser.ICS_S_ProcedureOrArrayCallContext call, VB6Parser.LetStmtContext context)
    {
        if (holder.Value is null && holder.Type == Vb6Value.ValueType.Object)
            throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        if (holder.Value is VbObject)
        {
            var seen = declared is null ? holder.AsVariant() : holder;
            var given = CallArgumentValues.ToIndexArgs(last);
            if (await LetIntoFormsControl(seen, given, value, call.GetText(), context))
                return;
            await interpreter.LetDefaultMember(holder, given, await ForIndexOf(seen, value, context), context,
                stmtFrames, expressionExecutor);
            return;
        }
        if (holder.Value is not VBArray inner)
        {
            // `a(0)(1) = 5` with `a` an Integer array does not compile: "Type mismatch" (measured). A Variant holding no array
            // is unmeasured, and raises 13 as a read of it does. A Collection's items are read-only here too: 438 in a Variant, 424 in one
            // declared As Collection and 451 As Object, and neither the item nor the value is read (measured, #7580).
            if (holder.Value is VbCollection items)
                throw items.ItemAssigned(holder, last, VbCollection.ItemAssignment.Index);
            if (holder.Type == Vb6Value.ValueType.Object)
                throw new NotImplementedException($"storing into {call.GetText()} is not implemented (#1476)");
            if (holder.HasFixedType)
                throw new VBCompileErrorException("Type mismatch");
            throw new VBRunTimeException(call, VBStandardError.TypeMismatch);
        }
        if (IsObjectReference(value))
            value = await LetValue(context, evaluated: value);
        var at = await expressionExecutor.ResolveSubscripts(last);
        Vb6Value oldElement;
        try
        {
            oldElement = inner.GetValue(at);
        }
        catch (IndexOutOfRangeException)
        {
            throw new VBRunTimeException(call, VBStandardError.SubscriptOutOfRange);
        }
        if (await LetIntoElementObject(holder, inner, oldElement, value, call, context))
            return;
        inner.SetValue(at, interpreter.CopyForStore(value));
        await interpreter.ReleaseRef(oldElement);
    }

    // `M.a(0)("x") = 5` and `M.F()("x") = 5`: a module's variable, or what its Function or Property Get returns (measured, #8946).
    private async Task<bool> StorePastModuleIndexes(ModuleInfo module, string name, VB6Parser.ICS_S_ProcedureOrArrayCallContext call, Vb6Value value,
        ParserRuleContext context)
    {
        var groups = ExpressionExecutor.ParenGroups(call);
        if (groups.Count < 2 || groups[^1] is not { } index || call.typeHint() is not null)
            return false;
        var reader = module.PrePass.Properties.GetValueOrDefault(name)?.Get ?? module.PrePass.Procedures.GetValueOrDefault(name);
        var isVariable = SeesVariable(module, name);
        if (!isVariable && (reader is not { IsFunction: true } || !ReferenceEquals(module, currentModule) && reader.IsPrivate))
            return false;
        // A Let's index keeps the variable it was written with, which the default member may take ByRef (measured, #8357).
        var statement = context as VB6Parser.LetStmtContext;
        var last = statement is not null ? await expressionExecutor.EvaluateDefaultMemberArgs(index) : [];
        var lastOfSet = statement is null ? await expressionExecutor.ResolveCallArgs(index) : [];
        var next = 0;
        Vb6Value holder;
        if (isVariable)
            (_, holder) = await interpreter.ReadVariable(module.ModuleEnv, name);
        else
        {
            next = reader!.Parameters.Count > 0 || groups[0] is null ? 1 : 0;
            holder = await interpreter.RunNamed(module, reader, next > 0 && groups[0] is { } args ? await expressionExecutor.ResolveCallArgs(args) : [], currentEnv, stmtFrames)
                ?? Vb6Value.Variant;
        }
        for (; next < groups.Count - 1; next++)
            holder = await expressionExecutor.IndexResult(holder, await expressionExecutor.EvaluateDefaultMemberArgs(groups[next]!), call);
        if (statement is not null)
            await LetPastIndexes(holder, ClassPast(module.ModuleEnv, name, groups, module), last, value, call, statement);
        else
            await StoreAtIndex(holder, lastOfSet, value, isSet: true, copied: false, context);
        return true;
    }

    // The next line of an Input file, without its ending (#1145). At the end of the file it is 62, and the variable keeps
    // what it had (measured), so the line is read before anything is stored. Only a String or a Variant takes a line (measured,
    // #7977): any other type is VB6's compile error "Type mismatch", or 13 through a Variant parameter, with no line read.
    public override async Task<ControlFlow> VisitLineInputStmt(VB6Parser.LineInputStmtContext context)
    {
        RequireHash(context.fileNumber(), "Line Input");
        var number = await FileNumber(context.fileNumber());
        var into = await InputTargetOf(context.valueStmt());
        if (into.IsArray || into.Type is { } type && type != Vb6Value.ValueType.String)
            throw into.ThroughVariant
                ? new VBRunTimeException(into.Context, VBStandardError.TypeMismatch)
                : new VBCompileErrorException(TypeMismatchCompiled);
        await StoreInput(into, new Vb6Value(interpreter.BuiltIns.Files.LineInput(number)));
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitLineLabel(VB6Parser.LineLabelContext context)
    {
        // A label is just a jump target; the pc-driver maps its position. Executing it is a no-op.
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitLoadStmt(VB6Parser.LoadStmtContext context)
    {
        // A form, by its name (#822): its instance is made if it has none, then it loads, hidden (measured).
        // An indexed operand can also give a form instance, as in Load Others(1) (#6403).
        var qualified = await QualifiedElement(context.valueStmt());
        if (qualified is { Array: { } named })
        {
            await named.Load(qualified.Value.Index);
            return ControlFlow.Nothing;
        }
        var indexedLoad = FindProcedureOrArrayCall(context.valueStmt()) is { } call && call.argsCall().Length != 0
            ? call : null;
        if (qualified is not null || indexedLoad == null || IndexesVariableArray(indexedLoad))
        {
            var target = qualified?.Value ?? await expressionExecutor.EvaluateValueFast(context.valueStmt());
            if (target.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form } form)
            {
                if (interpreter.Forms is not { } forms)
                    throw new NotImplementedException($"Load of {form.ClassName} is not implemented here (#822).");
                await forms.Load(form);
                return ControlFlow.Nothing;
            }
            // A menu that is not an element of a menu array can't be loaded: 361 (measured, #1126).
            if (indexedLoad == null && target.Value is BuiltinControls.VBMenu)
                throw new VBRunTimeException(context, VBStandardError.CantLoadOrUnloadThisObject);
        }
        // Otherwise a control-array element, Load Command1(i): the only other thing Load loads.
        if (qualified is not null)
            throw NotAControlArray("Load", context.valueStmt());
        var (group, index) = await ResolveControlArrayTarget(context.valueStmt(), "Load");
        await group.Load(index);   // Err 360 if the element already exists
        return ControlFlow.Nothing;
    }

    /// <summary>
    /// The operand of <c>Load Form2.Text1(1)</c>, <c>Unload Me.Text1(1)</c> or a With's <c>Load .Text1(1)</c>: the array the
    /// object before the last dot has, and the index. This code's own array of the same name is never the one meant (#7852).
    /// Where the last member isn't a control array, its value instead. Null when the operand isn't of that shape, or a
    /// module qualifies it, <c>Module1.Forms1(1)</c>.
    /// </summary>
    private async Task<(ControlArrayGroup? Array, int Index, Vb6Value Value)?> QualifiedElement(VB6Parser.ValueStmtContext operand)
    {
        if (operand is not VB6Parser.VsICSContext value
            || value.implicitCallStmt_InStmt().iCS_S_MembersCall() is not { } members || members.dictionaryCallStmt() is not null
            || members.iCS_S_MemberCall() is not { Length: > 0 } chain
            || chain[^1].iCS_S_ProcedureOrArrayCall() is not { } indexed
            || indexed.ambiguousIdentifier() is not { } name || indexed.dictionaryCallStmt() is not null
            || indexed.argsCall().Length != 1)
            return null;
        var evaluator = expressionExecutor;
        if (await evaluator.HolderOfLastMember(members) is not { } holder)
            return null;
        if (await evaluator.ControlArrayOf(holder, name.CachedText(), operand) is { } array)
            return (array, ControlArrayIndex((await evaluator.EvaluateCallArgs(indexed.argsCall(0)))[0]), default);
        return (null, 0, await evaluator.ResolveMemberChain(holder, chain, chain.Length - 1, operand));
    }

    private static NotImplementedException NotAControlArray(string verb, VB6Parser.ValueStmtContext operand) =>
        new($"{verb} is only supported for a form and an element of a control array; '{operand.GetText()}' is neither");

    // Resolve `Load/Unload Command1(i)` to its control-array group + index WITHOUT evaluating the element itself
    // (evaluating Command1(i) would throw Err 340 when the element doesn't exist yet — the normal Load case).
    private async Task<(ControlArrayGroup group, int index)> ResolveControlArrayTarget(
        VB6Parser.ValueStmtContext valueStmt, string verb)
    {
        var poac = FindProcedureOrArrayCall(valueStmt);
        if (poac?.ambiguousIdentifier() == null || poac.argsCall().Length != 1)
            throw new NotImplementedException($"{verb} is only supported for control array elements (e.g. {verb} Command1(i))");
        var name = poac.ambiguousIdentifier().CachedText();
        if (!interpreter.ExecutionContext.TryGetVariable(currentEnv, name, out var target) || target.Value is not ControlArrayGroup group)
            throw new NotImplementedException($"{verb} is only supported for control arrays; '{name}' is not one");
        var idxArgs = await expressionExecutor.EvaluateCallArgs(poac.argsCall(0));
        return (group, ControlArrayIndex(idxArgs[0]));
    }

    // First iCS_S_ProcedureOrArrayCall in pre-order (the outer Command1(i), not a nested call inside the index).
    private static VB6Parser.ICS_S_ProcedureOrArrayCallContext? FindProcedureOrArrayCall(IParseTree node)
    {
        if (node is VB6Parser.ICS_S_ProcedureOrArrayCallContext poac)
            return poac;
        for (int i = 0; i < node.ChildCount; i++)
            if (FindProcedureOrArrayCall(node.GetChild(i)) is { } found)
                return found;
        return null;
    }

    public override async Task<ControlFlow> VisitLockStmt(VB6Parser.LockStmtContext context)
    {
        await FileLock(context.number, context.start, context.end, unlock: false);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitLsetStmt(VB6Parser.LsetStmtContext context)
    {
        return await JustifyString(context.implicitCallStmt_InStmt(), context.valueStmt(), false);
    }

    // As in PrePass: every directive was applied before the parse (#1112), and a `#` line left is code to vb6.exe.
    public override Task<ControlFlow> VisitMacroIfThenElseStmt(VB6Parser.MacroIfThenElseStmtContext context) =>
        throw new VBCompileErrorException("Syntax error");

    public override async Task<ControlFlow> VisitMidStmt(VB6Parser.MidStmtContext context)
    {
        throw new NotImplementedException("Mid not implemented");
    }

    public override async Task<ControlFlow> VisitMkdirStmt(VB6Parser.MkdirStmtContext context)
    {
        interpreter.BuiltIns.Files.MakeDirectory(await ReadFileStatementPath(context.valueStmt()));
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitNameStmt(VB6Parser.NameStmtContext context)
    {
        var (source, destination) = await ReadFileStatementPaths(context.valueStmt(), context);
        interpreter.BuiltIns.Files.Rename(source, destination);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitOnErrorStmt(VB6Parser.OnErrorStmtContext context)
    {
        // Every form clears Err, so a helper's On Error Resume Next starts clean whatever its caller left (measured, #877).
        ClearError();
        if (context.RESUME() != null)
        {
            errorMode = ErrorMode.ResumeNext;   // On Error Resume Next
            handlerLabel = null;
        }
        else
        {
            // On Error GoTo <target>. `GoTo 0` disables handling; a real label installs a handler.
            // Either way of not going anywhere counts by its value: 0& is 0 too, and a line 0 that's there changes nothing (#8785).
            var target = context.valueStmt().GetText();
            var number = LineNames.NumberOf(target);
            if (number == -1)
            {
                // VB6 compiles it: it leaves the handler, so the handler traps the next error, and keeps the mode as it
                // was, so On Error Resume Next still traps after it (measured, #877).
                inHandler = false;
            }
            else if (number == 0)
            {
                errorMode = ErrorMode.None;
                handlerLabel = null;
            }
            else
            {
                errorMode = ErrorMode.GoToLabel;
                handlerLabel = target;
            }
        }
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitOnGoToStmt(VB6Parser.OnGoToStmtContext context)
    {
        return await OnBranch(context.valueStmt(), context, gosub: false);
    }

    public override async Task<ControlFlow> VisitOnGoSubStmt(VB6Parser.OnGoSubStmtContext context)
    {
        return await OnBranch(context.valueStmt(), context, gosub: true);
    }

    private async Task<ControlFlow> OnBranch(VB6Parser.ValueStmtContext[] values, ParserRuleContext context, bool gosub)
    {
        var selector = await expressionExecutor.EvaluateValueFast(values[0]);
        int n = Convert.ToInt32(VB6BuiltIns.NumericArgument(selector, Vb6Value.ValueType.Integer).Value);
        if (n is < 0 or > 255)
            throw new VBRunTimeException(context, VBStandardError.InvalidProcedureCall);
        if (n == 0 || n >= values.Length)
            return ControlFlow.Nothing;
        var label = values[n].GetText();
        if (gosub)
            return await GoSub(label, context);
        throw new GoToSignal(label, context);
    }

    // Open For Input, Output or Append (#1145), and For Random or Binary (#1646). Len sets the record length for
    // Random and is checked but ignored for Binary. Sequential modes have no Len buffer setting here.
    public override async Task<ControlFlow> VisitOpenStmt(VB6Parser.OpenStmtContext context)
    {
        var mode = context.INPUT() != null ? VbFileMode.Input
            : context.OUTPUT() != null ? VbFileMode.Output
            : context.APPEND() != null ? VbFileMode.Append
            : context.BINARY() != null ? VbFileMode.Binary
            : VbFileMode.Random;
        var path = (string)VbNumeric.CoerceOnStore(await expressionExecutor.EvaluateValueFast(context.path),
            Vb6Value.ValueType.String, context.path).WithoutOddBytes("Open path").Value!;
        var locked = context.LOCK_READ() != null || context.LOCK_WRITE() != null || context.LOCK_READ_WRITE() != null;
        var number = await expressionExecutor.FileNumber(context.fileNumber());
        var recordLength = 128;
        if (context.length is { } length && mode is VbFileMode.Binary or VbFileMode.Random)
            recordLength = RecordLength(await expressionExecutor.EvaluateValueFast(length), length);
        // The Access clause, and what a Lock clause lets another handle on the file do: Lock Read lets it write, Lock Write
        // lets it read, and none or Shared lets it do both (#1646).
        VbAccess? access = context.READ_WRITE() != null ? VbAccess.ReadWrite
            : context.READ() != null ? VbAccess.Read
            : context.WRITE() != null ? VbAccess.Write
            : null;
        var share = context.LOCK_READ_WRITE() != null ? VbAccess.None
            : context.LOCK_READ() != null ? VbAccess.Write
            : context.LOCK_WRITE() != null ? VbAccess.Read
            : VbAccess.ReadWrite;
        interpreter.BuiltIns.Files.Open(path, mode, locked, number, access, share, recordLength);
        return ControlFlow.Nothing;
    }

    // `Len =` on a Binary or Random file, an Integer: 32768 and more is 6, and below 1 is 5, except -1, which is the 128 a
    // Random file has with no Len (measured; 1.5 and 2.5 are both 2, and "8" is 8). A Binary file checks it and does nothing
    // with it (measured: 3 opens, 0 is 5 and 40000 is 6). On a sequential file it is not measured and is ignored, as before.
    private static int RecordLength(Vb6Value value, VB6Parser.ValueStmtContext context)
    {
        var length = Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, context).Value,
            System.Globalization.CultureInfo.InvariantCulture);
        if (length == -1)
            return 128;
        return length >= 1 ? length : throw new VBRunTimeException(context, VBStandardError.InvalidProcedureCall);
    }

    /// <summary>
    /// <c>Print #</c> (#1145), formatted as <see cref="VbPrint"/> says, which <c>Debug.Print</c> shares (#1380).
    /// A bare Print is the form's own (#993, #989).
    /// </summary>
    public override async Task<ControlFlow> VisitPrintStmt(VB6Parser.PrintStmtContext context)
    {
        // Bare Print belongs to this form, as Me.Print does (#993). Outside forms its VB6 behaviour is unmeasured.
        if (context.fileNumber() is not { } fileNumber || fileNumber.valueStmt() is not VB6Parser.VsFileNumberContext)
        {
            if (currentModule.Kind == InterpreterModuleKind.Form
                && interpreter.ExecutionContext.TryInspectVariable(currentEnv, "Me", out var me) && me.Value is VbObject form
                && await interpreter.Loading(form, static f => f.BuiltInMembersFor("Print")) is { } window
                && await PrintOnSurface(window, BarePrintList(context)))
                return ControlFlow.Nothing;
            // And in a UserControl's code it's the control's (measured, #9085).
            if (currentModule.HostedControl && interpreter.ExecutionContext.TryInspectVariable(currentEnv, "Me", out var self)
                && self.Value is VbObject { UserControlHost: { } control } && await PrintOnSurface(control, BarePrintList(context)))
                return ControlFlow.Nothing;
            if (currentModule.Kind == InterpreterModuleKind.Form)
                throw new NotImplementedException($"The Print method is not implemented for {currentModule.Name}");
            throw new NotImplementedException("Bare Print in a standard or class module is not implemented; VB6 behaviour is unmeasured (#993)");
        }
        var files = interpreter.BuiltIns.Files;
        var number = await FileNumber(fileNumber);
        files.Column(number);   // 52 or 54 before anything is evaluated
        await PrintList(context.outputList()?.children, new FileTarget(files, number), printed: null);
        return ControlFlow.Nothing;
    }

    // `Print "a", "b"` reads as `Print #1, "b"` does, so its first item stands where a file number would.
    private static IList<IParseTree>? BarePrintList(VB6Parser.PrintStmtContext context) => context.fileNumber() is { } first
        ? [first, context.COMMA(), .. context.outputList()?.children ?? []] : context.outputList()?.children;

    // `Print`, `Form1.Print` and `Picture1.Print` (#989). VB6 reads the whole list before it draws any of it (measured).
    private async ValueTask<bool> PrintOnSurface(Control surface, IList<IParseTree>? list)
    {
        if (RuntimeDrawing.Of(surface) is not { TakesPrint: true } drawing)
            return false;
        var whole = new PrintedTextLayout.Whole();
        await PrintList(list, whole, printed: null);
        drawing.Print(whole);
        return true;
    }

    private sealed class FileTarget(VbFiles files, int number) : VbPrint.ITarget
    {
        public int Column => files.Column(number);
        public int Width => files.PrintWidth(number);
        public void Write(string text) => files.Write(number, text);
    }

    /// <summary>
    /// Prints an output list to <paramref name="target"/>, evaluating each item as it comes, as VB6 does: <c>Print #</c>'s
    /// <c>outputList</c>, shared by <c>Print #</c> and <c>Debug.Print</c>.
    /// <paramref name="printed"/> sees each item's value, an object already its default member, for the typed channel.
    /// </summary>
    private async Task PrintList(IList<IParseTree>? children, VbPrint.ITarget target, Action<Vb6Value>? printed)
    {
        var joined = false;
        foreach (var child in children ?? [])
        {
            switch (child)
            {
                case VB6Parser.OutputList_ExpressionContext position when position.valueStmt() is null:
                    await PrintPosition(target, position.SPC() != null, position.argsCall()?.argCall().FirstOrDefault()?.valueStmt());
                    joined = false;
                    break;
                case VB6Parser.OutputList_ExpressionContext item:
                    await PrintItem(item.valueStmt());
                    joined = false;
                    break;
                case VB6Parser.ArgCallContext argument:
                    await PrintArgument(argument.valueStmt());
                    break;
                case VB6Parser.FileNumberContext first:
                    await PrintArgument(first.valueStmt());
                    break;
                case ITerminalNode { Symbol.Type: VB6Parser.SEMICOLON }:
                    joined = true;
                    break;
                case ITerminalNode { Symbol.Type: VB6Parser.COMMA }:
                    target.NextZone();
                    joined = true;
                    break;
            }
        }
        if (!joined)
            target.EndLine();

        async Task PrintArgument(VB6Parser.ValueStmtContext argument)
        {
            if (IsPrintPosition(argument, out var isSpc, out var count))
                await PrintPosition(target, isSpc, count);
            else
                await PrintItem(argument);
            joined = false;
        }

        async Task PrintItem(VB6Parser.ValueStmtContext expression)
        {
            var value = await expressionExecutor.EvaluateScalarFast(expression);
            // A file takes a Byte array as the String of its bytes, and of an odd number of them the whole characters (measured, #8828).
            if (target is FileTarget)
                value = Vb6Value.BytesAsText(value);
            if (target is FileTarget || printed is not null)
                value = value.WholeCharacters();
            var operation = target is PrintedTextLayout.Target ? "Printer.Print" : target is PrintedTextLayout.Whole ? "Print" : printed is not null ? "Debug.Print" : "Print #";
            value.RefuseOddBytes(operation);
            // An object prints its default member, and one with none is 438 (ObjectAsValue).
            if (printed is not null || target is PrintedTextLayout.Whole)
                value = ObjectAsValue.Scalar(value, expression);
            printed?.Invoke(value);
            VbPrint.Item(target, value);
        }
    }

    private async Task PrintPosition(VbPrint.ITarget target, bool isSpc, VB6Parser.ValueStmtContext? count)
    {
        if (count is null)
        {
            if (isSpc)
                throw new NotImplementedException("Spc with no count is not implemented");
            target.BareTab();   // a bare Tab
            return;
        }
        var n = Convert.ToInt32(VbNumeric.CoerceOnStore(await expressionExecutor.EvaluateValueFast(count), Vb6Value.ValueType.Integer, count).Value);
        if (isSpc)
            target.Spc(n);
        else
            target.Tab(n);
    }

    // Positioning clauses in an argument list can parse as calls of these keywords, rather than output-list items.
    private static bool IsPrintPosition(VB6Parser.ValueStmtContext value, out bool isSpc, out VB6Parser.ValueStmtContext? count)
    {
        isSpc = false;
        count = null;
        if (value is not VB6Parser.VsICSContext call || call.implicitCallStmt_InStmt() is not { } inStmt)
            return false;
        if (inStmt.iCS_S_VariableOrProcedureCall() is { } bare)
            return bare.typeHint() is null && bare.dictionaryCallStmt() is null
                   && bare.ambiguousIdentifier().CachedText().Equals("Tab", StringComparison.OrdinalIgnoreCase);
        if (inStmt.iCS_S_ProcedureOrArrayCall() is not { } procedure || procedure.ambiguousIdentifier() is not { } identifier
            || procedure.argsCall().Length != 1 || procedure.argsCall(0).argCall() is not { Length: 1 } arguments)
            return false;
        var name = identifier.GetText();
        isSpc = name.Equals("Spc", StringComparison.OrdinalIgnoreCase);
        if (!isSpc && !name.Equals("Tab", StringComparison.OrdinalIgnoreCase))
            return false;
        count = arguments[0].valueStmt();
        return true;
    }

    // Line Input needs the #, where Open and Close take a number without one.
    private static void RequireHash(VB6Parser.FileNumberContext number, string statement)
    {
        if (number.valueStmt() is not VB6Parser.VsFileNumberContext)
            throw new NotImplementedException($"{statement} without a # file number is not implemented");
    }

    public override async Task<ControlFlow> VisitRaiseEventStmt(VB6Parser.RaiseEventStmtContext context)
    {
        var eventName = context.ambiguousIdentifier().CachedText();
        // RaiseEvent is only valid inside the event source's own class, so Me is the source instance. No Me / not
        // an object → silent no-op.
        if (!interpreter.ExecutionContext.TryGetVariable(currentEnv, "Me", out var meVal)
            || meVal.Value is not VbObject source)
            return ControlFlow.Nothing;

        // Evaluate the args ONCE, with Locations, so a ByRef param aliases the raiser's local and the SAME args
        // flow to every sink — a later handler sees an earlier one's write-back (multicast shares ByRef args).
        // Evaluated even when no sink is bound: VB6 evaluates RaiseEvent arg expressions regardless (oracle-
        // verified — a side-effecting arg still runs), then the no-sink case is a dispatch no-op.
        var args = context.argsCall() is { } ac
            ? await expressionExecutor.ResolveCallArgs(ac, parameters: source.ClassDef.PrePass.EventParameters.GetValueOrDefault(eventName)) : new List<CallArg>();
        // An event's arguments cannot be named: `RaiseEvent E(b:=1, a:=2)` and `RaiseEvent E(1, b:=5)` are VB6's "Syntax
        // error" (measured, #1465).
        if (NamedArguments.Any(args))
            throw new VBCompileErrorException("Syntax error");
        if (source.Sinks.Count == 0)
            return ControlFlow.Nothing;

        // What isn't a variable gets a slot the handlers share, as a variable's own is (measured, #8018).
        for (var i = 0; i < args.Count; i++)
            if (args[i].Ref is null && (args[i].Location is not { } slot || interpreter.ExecutionContext.State.IsValue(slot)))
                args[i] = args[i] with { Location = null, Shared = new SharedArgument() };

        // Dispatch synchronously, in ATTACH order, to {varName}_{eventName} on each bound listener instance.
        // The list is read as the event goes round it: a handler may attach/detach mid-dispatch, and what it does counts from
        // that moment (measured, #8018). Skip a listener that has gone or a missing
        // handler (an event with no matching handler is a silent no-op).
        // A class event at the root stays on the unmeasured ownership path, even with a form as its listener (#4744).
        var walk = interpreter.Events?.Current;
        var previousEventInstance = walk?.EventInstance;
        if (walk is not null && previousEventInstance is null)
            walk.EventInstance = source;
        List<Vb6Value>? heldToTheEnd = null;
        // An object in a variable of another type than the event's parameter: all the handlers share one copy, which goes back after the last of them (measured, #7865).
        List<BasicInterpreter.ConvertedCopy>? copies = null;
        if (source.ClassDef.PrePass.EventParameters.GetValueOrDefault(eventName) is { } declared)
            for (var i = 0; i < args.Count && i < declared.Count; i++)
            {
                var state = interpreter.ExecutionContext.State;
                var type = args[i].Ref is { } place ? ExecutionState.ObjectTypeOf(place) : args[i].Location is { } own ? state.ObjectTypeOf(own) : null;
                if (!declared[i].ByRef || interpreter.ConvertsTo(declared[i], type) is null
                    || interpreter.CopyConverted(declared[i], args[i].Ref ?? new SlotRef(state, args[i].Location!.Value), type, new ExecutionEnvironment()) is not { } copy)
                    continue;
                // An element's array stays locked all the same, so that it has the element to put the object back into. VB6 lets go of it (measured), and finds the new one.
                copy.Caller.Lock();
                (copies ??= []).Add(copy);
                args[i] = args[i] with { Ref = null, Location = null, Shared = new SharedArgument { Slot = copy.Slot, Owned = true } };
            }
        try
        {
            for (var next = source.NextSink(0); next is { } sink; next = source.NextSink(sink.Attachment))
            {
                // A variable As Form hears the events every form has, and none the form declares (measured, #8368).
                if (sink.Listener.Value is not VbObject { CanHear: true } listener
                    || listener.ClassDef.PrePass.FormWithEventsNames.Contains(sink.VarName))
                    continue;
                if (listener.ClassDef.PrePass.Procedures.TryGetValue(sink.VarName + "_" + eventName, out var handler))
                {
                    // A fixed-length String goes in ByRef as a copy, which the last handler has stored back (measured, #8018).
                    var first = sink.ControlIndex is null ? 0 : 1;
                    for (var i = 0; i < args.Count && first + i < handler.Parameters.Count; i++)
                        if (handler.Parameters[first + i].ByRef && FixedStringNow(args[i]) is { } text)
                            args[i] = args[i] with { Value = text };
                    IReadOnlyList<CallArg> handlerArgs = sink.ControlIndex is { } index
                        ? [new CallArg(new Vb6Value(index), null), .. args]
                        : args;
                    var held = HoldArguments(handler, handlerArgs, ref heldToTheEnd);
                    try
                    {
                        await interpreter.RunProcedure(listener.ClassDef, handler, handlerArgs, listener.InstanceEnv, sink.Listener, stmtFrames,
                            isEntry: true);
                    }
                    finally
                    {
                        await ReleaseEach(held);
                    }
                }
            }
            foreach (var copy in copies ?? [])
            {
                interpreter.AddRef(interpreter.ExecutionContext.State[copy.Slot]);
                await interpreter.GiveBack(interpreter.ExecutionContext.State[copy.Slot], copy);
            }
        }
        finally
        {
            if (walk is not null)
                walk.EventInstance = previousEventInstance;
            foreach (var copy in copies ?? [])
                copy.Caller.Unlock();
            foreach (var arg in args)
                if (arg.Shared is { Slot: { } slot } shared)
                {
                    if (shared.Owned)
                        (heldToTheEnd ??= []).Add(interpreter.ExecutionContext.State[slot]);
                    interpreter.ExecutionContext.State.Free(slot);
                }
            await ReleaseEach(heldToTheEnd);
        }
        return ControlFlow.Nothing;
    }

    // An object a handler is given ByRef lasts until that handler returns, even where the handler lets go of it. A `New` one belongs to
    // the event from then on, not to the statement, so it can end before the next handler runs (both measured, #8018). One in a variable
    // of a class's own type, given to an As Object parameter, lasts until the event is over: VB6 stores the parameter back only then.
    private List<Vb6Value>? HoldArguments(ProcedureInfo handler, IReadOnlyList<CallArg> args, ref List<Vb6Value>? toTheEnd)
    {
        var state = interpreter.ExecutionContext.State;
        List<Vb6Value>? held = null;
        for (var i = 0; i < args.Count && i < handler.Parameters.Count; i++)
        {
            if (!handler.Parameters[i].ByRef)
                continue;
            var value = args[i].Ref is { } target ? target.Read()
                : (args[i].Shared?.Slot ?? args[i].Location) is { } slot && state.TryRead(slot, out var now) ? now : args[i].Value;
            if (value.Value is not (VbObject or VbCollection))
                continue;
            if (handler.Parameters[i].DeclaredObject && DeclaredClassOf(args[i]) is not (null or "Object"))
                (toTheEnd ??= []).Add(value);
            else
                (held ??= []).Add(value);
            if (args[i].Shared is not { Slot: null } || !TakeFromStatement(value))
                interpreter.AddRef(value);
        }
        return held;
    }

    // An error in one's Class_Terminate doesn't keep the rest. The first is raised once they've gone.
    private async Task ReleaseEach(List<Vb6Value>? values)
    {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? first = null;
        foreach (var value in values ?? [])
            try
            {
                await interpreter.ReleaseRef(value);
            }
            catch (Exception e)
            {
                first ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e);
            }
        first?.Throw();
    }

    // What a fixed-length String passed as an argument holds now: a variable, an array's element or a Type's field. Null for anything else.
    private Vb6Value? FixedStringNow(CallArg arg) =>
        arg.Ref is { FixedStringWidth: not null } target ? target.Read()
        : arg is { Ref: null, Location: { } slot } && interpreter.ExecutionContext.State.FixedStringWidthOf(slot) is not null
            ? interpreter.ExecutionContext.State[slot] : (Vb6Value?)null;

    private string? DeclaredClassOf(CallArg arg) => arg.Ref switch
    {
        ArrayElementRef element => element.Array.DeclaredClass,
        UdtFieldRef field => field.Bag.DeclaredObjectClassOf(field.Name),
        _ => arg.Location is { } slot ? interpreter.ExecutionContext.State.DeclaredClassOf(slot) : null,
    };

    // The statement's own hold on an object made in it, handed over rather than let go of at its end.
    private bool TakeFromStatement(Vb6Value value)
    {
        if (!stmtFrames.TryPeek(out var frame))
            return false;
        var index = frame.FindIndex(temporary => ReferenceEquals(temporary.Value, value.Value));
        if (index >= 0)
            frame.RemoveAt(index);
        return index >= 0;
    }

    public override async Task<ControlFlow> VisitRandomizeStmt(VB6Parser.RandomizeStmtContext context)
    {
        double? seed = null;
        if (context.valueStmt() is { } vs)
        {
            var v = await expressionExecutor.EvaluateScalarFast(vs);
            // A String is converted, so "42" is 42 (measured, #8020). Null and text with no number raise what CDbl does,
            // which isn't measured here. An argument left out further up is as none (measured, #7995).
            if (!v.IsLeftOut)
                seed = (double)VB6BuiltIns.NumericArgument(v, Vb6Value.ValueType.Double).Value!;
        }
        interpreter.BuiltIns.Reseed(seed);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitResetStmt(VB6Parser.ResetStmtContext context)
    {
        interpreter.BuiltIns.Files.CloseAll();
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitResumeStmt(VB6Parser.ResumeStmtContext context)
    {
        if (faultPc < 0)
            throw new VBRunTimeException(context, VBStandardError.ResumeWithoutError);
        // Resume / Resume Next / Resume <label> — a control signal the pc-driver turns into a pc reposition.
        if (context.NEXT() != null)
            throw new ResumeSignal(ResumeKind.Next, null, context);
        if (context.ambiguousIdentifier() is { } label)
            throw new ResumeSignal(ResumeKind.Label, label.GetText(), context);
        // A NUMERIC label target (`Resume 10`) is the same thing spelled differently. Without this the
        // statement still parses and falls through to ResumeKind.Same — silently retrying the faulting
        // statement instead of jumping, which is a wrong answer with no error, the failure mode #191 was
        // about. Bare `Resume` has no target at all, hence the token check rather than an else.
        // Resume 0 is bare Resume, though, and a line 0 that's there changes nothing (measured, #8785).
        if ((context.INTEGERLITERAL() ?? context.HEXLITERAL() ?? context.OCTALLITERAL())?.GetText() is { } line && LineNames.NumberOf(line) != 0)
            throw new ResumeSignal(ResumeKind.Label, line, context);
        throw new ResumeSignal(ResumeKind.Same, null, context);
    }

    public override async Task<ControlFlow> VisitReturnStmt(VB6Parser.ReturnStmtContext context)
    {
        if (gosubDepth == 0)
            throw new VBRunTimeException(context, VBStandardError.ReturnWithoutGoSub);
        throw new ReturnSignal();
    }

    public override async Task<ControlFlow> VisitRmdirStmt(VB6Parser.RmdirStmtContext context)
    {
        interpreter.BuiltIns.Files.RemoveDirectory(await ReadFileStatementPath(context.valueStmt()));
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitRsetStmt(VB6Parser.RsetStmtContext context)
    {
        return await JustifyString(context.implicitCallStmt_InStmt(), context.valueStmt(), true);
    }

    public override async Task<ControlFlow> VisitSavepictureStmt(VB6Parser.SavepictureStmtContext context)
    {
        var args = new List<CallArg>();
        foreach (var argument in context.valueStmt())
        {
            if (argument is VB6Parser.VsAssignContext assign)
                args.Add(new CallArg(Vb6Value.Missing, null, Name: assign.implicitCallStmt_InStmt().GetText(),
                    Deferred: async () => new CallArg(await expressionExecutor.EvaluateValueFast(assign.valueStmt()), null)));
            else
            {
                if (args.Count > 0 && args[^1].Name is not null) throw new VBCompileErrorException("Syntax error");
                args.Add(new CallArg(await expressionExecutor.EvaluateValueFast(argument), null));
            }
        }
        PictureWriter.Save(await VB6BuiltIns.ArrangeIntrinsicArguments("SavePicture", args), interpreter.BuiltIns.Files);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitSaveSettingStmt(VB6Parser.SaveSettingStmtContext context)
    {
        await RunSettingStatement("SaveSetting", context.valueStmt());
        return ControlFlow.Nothing;
    }

    // `Seek #n, position`, or with no #, on a sequential file (#1645): VbFiles.Seek says what it does.
    public override async Task<ControlFlow> VisitSeekStmt(VB6Parser.SeekStmtContext context)
    {
        var number = await FileNumber(context.fileNumber());
        var position = await expressionExecutor.EvaluateValueFast(context.valueStmt());
        interpreter.BuiltIns.Files.Seek(number, Convert.ToInt64(
            VbNumeric.CoerceOnStore(position, Vb6Value.ValueType.Long, context.valueStmt()).Value, System.Globalization.CultureInfo.InvariantCulture));
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitSelectCaseStmt(VB6Parser.SelectCaseStmtContext context)
    {
        Task<ControlFlow> RunCaseBody(VB6Parser.SC_CaseContext matching) => RunBranch(matching.block(), context.END_SELECT());
        if (ResumedBlock(context) is { } resumed)
            return await RunBranch(resumed, context.END_SELECT());
        // A selector that raises under Resume Next skips the whole statement, through the per-statement trap. That is
        // what p-code does every time, and what native code does for a numeric selector whose Cases are constants. Native
        // code otherwise goes on to test the Cases against a selector it never computed, or reaches Case Else for an
        // object selector (measured, #839), which is not something to reproduce.
        var value = await expressionExecutor.EvaluateScalarFast(context.valueStmt());
        // The literals are Variants too, as beside an operator: `Select Case Null` matches nothing, `Case Null` included, and Empty matches Empty (measured).
        if (value.IsNull || value.Type == Vb6Value.ValueType.EmptyVariant)
            value = value.AsVariant();
        // A control's text, a tree node's or a list item's, comes without the mark of a typed value. It's a String all the same, and VB6
        // compares each Case with it as text (measured, #8987).
        if (value.Type == Vb6Value.ValueType.String && !value.HeldAsVariant)
            value = value.AsFixedType();
        if (value.Type == Vb6Value.ValueType.LongLong)
            throw new NotImplementedException("Select Case with a LongLong selector is unmeasured (#1548)");
        foreach (var @case in context.sC_Case())
        {
            await LineGate(@case.Start);
            erlLine = @case.Start.Line;
            var cond = @case.sC_Cond();
            if (cond is VB6Parser.CaseCondElseContext)
                return await RunCaseBody(@case);
            if (cond is not VB6Parser.CaseCondExprContext condExpr)
                throw new NotImplementedException($"Unepexected Select-Case");

            foreach (var subCond in condExpr.sC_CondExpr())
            {
                // A test that raises under Resume Next runs its own Case's body, and nothing after it is tested: the next
                // statement is the first in that body (measured, #839, native and p-code alike).
                bool matched;
                while (true)
                {
                    try
                    {
                        matched = await CaseTestMatches(subCond, value);
                        break;
                    }
                    catch (Exception ex) when (condExpr.sC_CondExpr().Length == 1 && ErrorPlace.Note(ex, currentModule.Name, @case.Start.Line, PlaceProcedure))
                    {
                        throw;
                    }
                    catch (VBRunTimeException ex) when (ResumesNext)
                    {
                        CaptureError(ex);
                        matched = true;
                        break;
                    }
                    // Single-test Cases retry alone (#1079, measured). List granularity is unmeasured;
                    // retain its whole-statement retry until measured, rather than choosing a new rule.
                    catch (VBRunTimeException ex) when (condExpr.sC_CondExpr().Length == 1 && HaltsHere(ex))
                    {
                        _suspendedAtTopLevel = false;
                        if (!await Halt(ex, @case.Start.Line))
                            throw;
                    }
                    catch (VBRunTimeException ex) when (TrapsWithLabel)
                    {
                        await RecordResume(ex, new HeaderResumeFrame(() => RunCaseBody(@case)));
                        throw;
                    }
                }
                if (matched)
                    return await RunCaseBody(@case);
            }
        }

        await LineGate(context.END_SELECT());
        return ControlFlow.Nothing;
    }

    /// <summary>
    /// Whether one test on a <c>Case</c> line, <c>Is &lt; x</c>, <c>x</c> or <c>x To y</c>, matches the selector. Which rule
    /// applies is the selector's (#987, measured, native and p-code; the oracle's <i>A typed selector and a Variant one</i>):
    /// <list type="bullet">
    /// <item>A TYPED selector, a declared variable, a literal, a typed Function, element, field or intrinsic, converts each
    /// Case value into its own type, as a store would, and a value that will not convert raises: against a declared 5,
    /// <c>Case Is &lt; 5.4</c> does not match and <c>Case Is &gt; "a"</c> is 13.</item>
    /// <item>A VARIANT selector converts nothing, and compares as <see cref="CompareAsVariants"/> describes, against a Case
    /// value that is typed or a Variant's.</item>
    /// <item>Anything else, a source nobody has measured or a Case value of one, compares as it did before any of this was
    /// measured (<see cref="MainCaseMatches"/>), so it cannot change.</item>
    /// </list>
    /// </summary>
    private async Task<bool> CaseTestMatches(VB6Parser.SC_CondExprContext subCond, Vb6Value value)
    {
        // Strings compare as the module's Option Compare says, the Select's own module (measured, #1567).
        var text = currentModule.PrePass.OptionCompareText;
        if (subCond is VB6Parser.CaseCondExprIsContext caseIs)
        {
            var val = await expressionExecutor.EvaluateScalarFast(caseIs.valueStmt());
            RefuseErrorAgainstOther(value, val);
            var op = caseIs.comparisonOperator();
            if (op.IS() != null || op.LIKE() != null)
                throw new NotImplementedException("Operator " + op.GetText() + " not impleemented");
            var halves = CompareHalves(value, val, text);
            if (op.EQ() != null)
                return halves is { } same ? same == 0 : CaseMatches(value, val, caseIs, text);
            if (op.NEQ() != null)
                return halves is { } other ? other != 0 : CaseDiffers(value, val, caseIs, text);
            var order = halves is not null ? halves : Ruled(value, val)
                ? CompareCase(value, ForSelector(value, val, caseIs), text)
                : value.TryCompareTo(val, text);
            if (op.LT() != null)
                return order is < 0;
            if (op.LEQ() != null)
                return order is <= 0;
            if (op.GT() != null)
                return order is > 0;
            if (op.GEQ() != null)
                return order is >= 0;
            throw new NotImplementedException("Operator " + op.GetText() + " not impleemented");
        }
        if (subCond is VB6Parser.CaseCondExprValueContext caseCondExpr)
        {
            var raw = await expressionExecutor.EvaluateValueFast(caseCondExpr.valueStmt());
            var val = ObjectAsValue.Scalar(await interpreter.ResolveDefaultMember(raw,
                value.IsNull || value.Type == Vb6Value.ValueType.EmptyVariant ? "Case" : null, stmtFrames), caseCondExpr);
            RefuseErrorAgainstOther(value, val);
            return CompareHalves(value, val, text) is { } same ? same == 0 : CaseMatches(value, val, caseCondExpr, text);
        }
        if (subCond is VB6Parser.CaseCondExprToContext caseTo)
        {
            var from = await expressionExecutor.EvaluateScalarFast(caseTo.valueStmt(0));
            var to = await expressionExecutor.EvaluateScalarFast(caseTo.valueStmt(1));
            RefuseErrorAgainstOther(value, from);
            RefuseErrorAgainstOther(value, to);
            if (value.IsOddByteString || from.IsOddByteString || to.IsOddByteString)
                return CompareHalves(value, from, text, always: true) >= 0 && CompareHalves(value, to, text, always: true) <= 0;
            if (!Ruled(value, from) || !Ruled(value, to))
                return value.TryCompareTo(from, text) is >= 0 && value.TryCompareTo(to, text) is <= 0;
            // Both bounds are converted before either is compared, so a bound that cannot convert raises even when the
            // other has already ruled the selector out.
            var low = ForSelector(value, from, caseTo);
            var high = ForSelector(value, to, caseTo);
            // `Case True To 255` holds every Byte, though `Case Is >= True` doesn't. As a high bound a True is 255, unless the low one is a Boolean as well, and
            // then it's -1: `Case False To True` holds none (measured, p-code, #8383).
            if (IsByteBesideTrue(value, to) && from is { Value: bool, HeldAsVariant: false })
                return false;
            if (IsByteBesideTrue(value, from))
                return CompareCase(value, high, text) is <= 0;
            return CompareCase(value, low, text) is >= 0 && CompareCase(value, high, text) is <= 0;
        }
        throw new NotImplementedException($"Unepexected Select-Case");
    }

    /// <summary>An Error value against a value of any other type, a number, a string, Null or Empty, as the selector or as the
    /// Case value, in <c>Case x</c>, <c>Is &gt; x</c> or <c>x To y</c>, is 13, and under Resume Next the Case's body runs
    /// (measured both ways round, native and p-code, #2520). Two Error values compare by their numbers.</summary>
    private static void RefuseErrorAgainstOther(Vb6Value selector, Vb6Value caseValue)
    {
        // So is an array on either side, beside Null and Empty too (measured, #8751).
        if ((selector.Type == Vb6Value.ValueType.Error) != (caseValue.Type == Vb6Value.ValueType.Error)
            || selector.Value is VBArray || caseValue.Value is VBArray)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
    }

    /// <summary>Run a case arm's body, which the grammar makes OPTIONAL.
    ///
    /// <para>
    /// `Case 1` with nothing underneath is legal VB6: the arm matches, does nothing, and — measured — does
    /// NOT fall through to a later arm or to <c>Case Else</c>. So <c>block()</c> is null there and visiting
    /// it throws. This was unreachable while the comparison below never matched anything; widening the
    /// comparison is what exposes it, which is why the two changes belong in one commit.
    /// </para></summary>
    /// <summary>Does a case expression match the selector, by the rule from before #987 measured which selectors are typed?
    /// It still decides every test the measured rules do not (see <see cref="CaseTestMatches"/>), and is right for many of
    /// them, for the reasons below.
    ///
    /// <para>
    /// VB6 coerces the CASE VALUE to the SELECTOR's runtime type and then compares — it does not compare
    /// numerically, and it is not symmetric. Both halves are measured (see <i>Select Case matching</i> in
    /// docs/vb6-fidelity-oracle/select-case-matching--the-coercion-rule.md): a <c>String</c> selector holding <c>"1.0"</c> does NOT match
    /// <c>Case 1</c>, because <c>CStr(1)</c> is <c>"1"</c>; a <c>Long</c> selector holding 2 DOES match
    /// <c>Case 1.7</c>, because <c>CLng(1.7)</c> is 2. Comparing numerically would get both backwards.
    /// </para>
    ///
    /// <para>
    /// That rule is <see cref="VbNumeric.CoerceOnStore"/> exactly — VB6's coercion-on-store and its
    /// Select Case comparison are one rule — so this reuses it rather than restating it, and inherits its
    /// already-pinned edges: a failed coercion RAISES rather than failing to match (<c>Case 40000</c>
    /// against an <c>Integer</c> selector is Err 6, <c>Case "abc"</c> against a <c>Long</c> one is Err 13),
    /// while coercion toward a <c>String</c> selector cannot fail and so never raises.
    /// </para>
    ///
    /// <para>
    /// NB the <c>=</c> operator is a DIFFERENT rule: <c>"1.0" = 1</c> is True in VB6 while the
    /// corresponding Select Case is not. Sharing a comparison helper between the two would be wrong, and
    /// was the obvious thing to do.
    /// </para></summary>
    private static bool MainCaseMatches(Vb6Value selector, Vb6Value caseValue, ParserRuleContext ctx, bool text)
    {
        // Empty has not decided what it is yet, so it takes its partner's zero — the same rule
        // GetTwoValuesSameTypesOrNull applies for `=`. Measured: an unassigned Variant matches `Case 0`.
        if (selector.Type == Vb6Value.ValueType.EmptyVariant)
            return VbNumeric.IsDeclarableScalar(caseValue.Type)
                && new Vb6Value(caseValue.Type).Equals(caseValue);

        // Object, UDT, Null, arrays: nothing to coerce toward, so compare as before rather than invent a
        // rule for a case the oracle has not been asked about.
        if (!VbNumeric.IsDeclarableScalar(selector.Type))
            return selector.Equals(caseValue);

        var coerced = VbNumeric.CoerceOnStore(caseValue, selector.Type, ctx);
        return text && selector.Type == Vb6Value.ValueType.String
            ? VbTextCompare.AreEqual((string)selector.Value!, (string)coerced.Value!)
            : coerced.Equals(selector);
    }

    // A String of an odd number of bytes beside another String (measured), and null where neither is one. Beside a number it wasn't measured.
    private static int? CompareHalves(Vb6Value selector, Vb6Value caseValue, bool text, bool always = false) =>
        !always && !selector.IsOddByteString && !caseValue.IsOddByteString ? null
        : selector.IsText && caseValue.IsText ? Vb6Value.CompareHalves(selector, caseValue, text)
        : throw Vb6Value.OddBytesNotImplemented("Select Case");

    // Whether the measured rules decide this test: a typed selector, whatever the Case value, or a Variant one against a
    // Case value that is typed or a Variant's. Otherwise the test compares as it did before (MainCaseMatches).
    private static bool Ruled(Vb6Value selector, Vb6Value caseValue) =>
        HasFixedScalarType(selector) || selector.HeldAsVariant && (caseValue.HasFixedType || caseValue.HeldAsVariant);

    private static bool HasFixedScalarType(Vb6Value v) => v.HasFixedType && VbNumeric.IsDeclarableScalar(v.Type);

    /// <summary>The Case value as a typed selector's comparison takes it, converted into the selector's type as a store into
    /// a variable of that type converts it (<see cref="VbNumeric.CoerceOnStore"/>); a Variant selector takes it as it is.</summary>
    private static Vb6Value ForSelector(Vb6Value selector, Vb6Value caseValue, ParserRuleContext ctx) =>
        !HasFixedScalarType(selector) ? caseValue
        // A Double too large for a Single selector is compared as it is, and raises nothing (measured, #8784).
        : selector.Type == Vb6Value.ValueType.Single && caseValue.Value is double large && float.IsInfinity((float)large) && double.IsFinite(large)
            ? new Vb6Value(large > 0 ? float.PositiveInfinity : float.NegativeInfinity)
        : VbNumeric.CoerceOnStore(caseValue, selector.Type, ctx);

    /// <summary>How the selector compares with a Case value <see cref="ForSelector"/> has prepared: below zero, zero or above
    /// zero, or null where the two are not ordered, which matches no test.</summary>
    private static int? CompareCase(Vb6Value selector, Vb6Value prepared, bool text) =>
        HasFixedScalarType(selector) ? selector.TryCompareTo(prepared, text) : CompareAsVariants(selector, prepared, text);

    // A typed Byte against a Boolean True that isn't a Variant's. No Byte is equal to it, 255 included, though True is 255 to
    // `Case 0 To True` and `Case Is < True`, and a Variant's True is 255 to every test (measured, p-code).
    private static bool IsByteBesideTrue(Vb6Value selector, Vb6Value caseValue) =>
        selector.HasFixedType && selector.Type == Vb6Value.ValueType.Byte && caseValue is { Value: true, HeldAsVariant: false };

    /// <summary>Whether an equality Case, <c>Case x</c> or <c>Case Is = x</c>, matches the selector.</summary>
    private static bool CaseMatches(Vb6Value selector, Vb6Value caseValue, ParserRuleContext ctx, bool text) =>
        !IsByteBesideTrue(selector, caseValue) && (Ruled(selector, caseValue)
            ? CompareCase(selector, ForSelector(selector, caseValue, ctx), text) is 0
            : MainCaseMatches(selector, caseValue, ctx, text));

    /// <summary><c>Case Is &lt;&gt; x</c>. Null differs from nothing (measured: a Null selector is not <c>Is &lt;&gt; 1</c>).
    /// An object, array or UDT against a Variant selector is compared for identity, as it was before any of this was
    /// measured.</summary>
    private static bool CaseDiffers(Vb6Value selector, Vb6Value caseValue, ParserRuleContext ctx, bool text)
    {
        if (IsByteBesideTrue(selector, caseValue))
            return true;
        if (!Ruled(selector, caseValue))
            return !MainCaseMatches(selector, caseValue, ctx, text);
        if (!HasFixedScalarType(selector) && (KindOf(selector) == CaseKind.Other || KindOf(caseValue) == CaseKind.Other))
            return !selector.Equals(caseValue);
        return CompareCase(selector, ForSelector(selector, caseValue, ctx), text) is { } order && order != 0;
    }

    /// <summary>
    /// A Variant selector against a Case value, neither converted into the other's type. Measured, native and p-code
    /// (docs/vb6-fidelity-oracle/a-typed-selector-and-a-variant-one.md, <i>A typed selector and a Variant one</i>):
    /// <list type="bullet">
    /// <item>Against a TYPED Case value, a literal, a declared variable or a typed Function's result, the selector is read
    /// as that type. Against a String it is text, so 5 is not <c>Is &lt; "10"</c> and <c>Is = "5"</c> matches. Against a
    /// number it is a number, a string selector parsed as one without rounding, so "3" is <c>Is &lt; 9</c> and "2.5" is not
    /// <c>Case 2</c>. Against a Boolean it is read as CBool reads it, so "True" and "5" are <c>Case True</c>. A string that
    /// does not read as the Case value's type is above it, and raises nothing: "abc" is <c>Is &gt; 5</c>, and "True" is
    /// not <c>Case -1</c>. Against a Date it is read as CDate reads it.</item>
    /// <item>Against a VARIANT Case value, any number is below any string, whether or not the string reads as a number: 10
    /// is not <c>Is &gt; w</c> with w holding "9", and 5 is not <c>Case w</c> with w holding "5".</item>
    /// <item>Either way, Empty is 0 against a number and "" against a string, a Boolean is -1 or 0, so True is below 0, and
    /// Null is below, above and equal to nothing.</item>
    /// </list>
    /// </summary>
    private static int? CompareAsVariants(Vb6Value selector, Vb6Value caseValue, bool text)
    {
        if (selector.Type == Vb6Value.ValueType.Error && caseValue.Type == Vb6Value.ValueType.Error)
            return selector.TryCompareTo(caseValue);
        if (ExpressionExecutor.PrepareNumericComparison(selector, caseValue) is { } numbers)
            return numbers.Left.TryCompareTo(numbers.Right);
        var s = KindOf(selector);
        var c = KindOf(caseValue);
        if (s == CaseKind.Null || c == CaseKind.Null)
            return null;
        if (s == CaseKind.Other || c == CaseKind.Other)
            return selector.Equals(caseValue) ? 0 : null;
        if (caseValue.HasFixedType && c != CaseKind.Empty)
        {
            if (c == CaseKind.Text)
                return CompareText(TextOf(selector), (string)caseValue.Value!, text);
            // Beside a Byte, True is 255, its bits, as it is to the comparison operators (measured).
            if (s != CaseKind.Text)
                return (caseValue.Type == Vb6Value.ValueType.Byte && selector.Value is true ? byte.MaxValue : NumberOf(selector))
                    .CompareTo(selector.Type == Vb6Value.ValueType.Byte && caseValue.Value is true ? byte.MaxValue : NumberOf(caseValue));
            // Beside a Date the text is read as a date: " 8: 9", as Partition writes it, is nine minutes past eight (measured, #8838).
            var read = caseValue.Type == Vb6Value.ValueType.Boolean ? TryRead(() => VB6BuiltIns.CBool(selector))
                : caseValue.Type == Vb6Value.ValueType.Date ? TryRead(() => VB6BuiltIns.CDate(selector))
                : TryRead(() => new Vb6Value(VB6BuiltIns.ToNum(selector)));
            return read is { } number ? NumberOf(number).CompareTo(NumberOf(caseValue)) : 1;
        }
        if (s == CaseKind.Number && c == CaseKind.Text)
            return -1;
        if (s == CaseKind.Text && c == CaseKind.Number)
            return 1;
        if (s == CaseKind.Text || c == CaseKind.Text)
            return CompareText(TextOf(selector), TextOf(caseValue), text);
        return NumberOf(BesideVariant(selector, caseValue)).CompareTo(NumberOf(BesideVariant(caseValue, selector)));
    }

    // A Variant's Date beside another's Single or Currency compares as one, as the comparison operators have it (#7912, measured).
    private static Vb6Value BesideVariant(Vb6Value v, Vb6Value other) =>
        v.Type == Vb6Value.ValueType.Date && (other.Type == Vb6Value.ValueType.Single || other.Type == Vb6Value.ValueType.Currency)
            ? VbNumeric.CoerceOnStore(v, other.Type, null) : v;

    private enum CaseKind { Empty, Null, Number, Text, Other }

    private static CaseKind KindOf(Vb6Value v) =>
        v.IsMissing ? CaseKind.Other
        : v.Type == Vb6Value.ValueType.EmptyVariant ? CaseKind.Empty
        : v.IsNull ? CaseKind.Null
        : v.Type == Vb6Value.ValueType.String ? CaseKind.Text
        : v.Value is bool || Vb6Value.TryNumericToDouble(v, out _) ? CaseKind.Number
        : CaseKind.Other;

    // Empty is "", and a number or a Boolean is written as CStr writes it.
    private static int CompareText(string a, string b, bool text) =>
        text ? VbTextCompare.Compare(a, b) : Math.Sign(string.CompareOrdinal(a, b));

    private static string TextOf(Vb6Value v) =>
        v.Type == Vb6Value.ValueType.EmptyVariant ? "" : v.Value as string ?? VbDisplay.ToText(v);

    // Empty is 0, a Boolean -1 or 0, and a Date its serial.
    private static double NumberOf(Vb6Value v) =>
        v.Value is bool b ? (b ? -1 : 0) : Vb6Value.TryNumericToDouble(v, out var d) ? d : 0;

    // A string read as a number or a Boolean, or null where it does not read as one (13).
    private static Vb6Value? TryRead(Func<Vb6Value> read)
    {
        try
        {
            return read();
        }
        catch (VBRunTimeException e) when (e.Error.ErrNo == VBStandardError.TypeMismatch.ErrNo)
        {
            return null;
        }
    }

    public override async Task<ControlFlow> VisitSendkeysStmt(VB6Parser.SendkeysStmtContext context)
    {
        throw new NotImplementedException("Sendkeys not implemented");
    }

    public override async Task<ControlFlow> VisitSetattrStmt(VB6Parser.SetattrStmtContext context)
    {
        var value = await expressionExecutor.EvaluateScalarFast(context.valueStmt(0));
        var path = VbDisplay.ToText(value);
        var attributes = Convert.ToInt32(VbNumeric.CoerceOnStore(
            await expressionExecutor.EvaluateScalarFast(context.valueStmt(1)), Vb6Value.ValueType.Long, context).Value);
        if (value.IsNull)
            throw new VBRunTimeException(context, VBStandardError.InvalidUseOfNull);
        interpreter.BuiltIns.Files.SetAttributes(path, attributes);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitSetStmt(VB6Parser.SetStmtContext context)
    {
        var value = await expressionExecutor.EvaluateValueFast(context.valueStmt());
        var assignment = context.implicitCallStmt_InStmt();
        // Only Set of the bare base-class name is measured (#4693, oracle PR #5514).
        if (currentModule.HostedControl && value.Value is VBUserControl.RootObject
            && context.valueStmt().GetText().Equals("UserControl", StringComparison.OrdinalIgnoreCase))
            throw new VBCompileErrorException("Invalid use of base class name");
        // Set requires an object (a class instance, control, or proxy) or Nothing on the RHS. (Object type
        // covers both a live instance and Nothing, whose Value is null.)
        var objectValue = value.Type == Vb6Value.ValueType.Object || value.Type == Vb6Value.ValueType.Control
            || value.Type == Vb6Value.ValueType.CSharpProxyObject;
        // The DragIcon refusal also covers a Variant without an object. Resolve its receiver before refusing it.
        if (!objectValue && !((value.HeldAsVariant || value.Type == Vb6Value.ValueType.EmptyVariant || value.IsNull)
            && assignment.iCS_S_MembersCall()?.iCS_S_MemberCall() is { Length: 1 } dragMembers
            && IsDragIcon(dragMembers[0])))
            throw new VBRunTimeException(context, VBStandardError.ObjectRequired);

        if (await TryStoreBareModuleProperty(context.implicitCallStmt_InStmt(), value, true, context))
            return default;

        // Store the REFERENCE (never a copy — objects are reference types, so `Set b = a` shares).
        if (context.implicitCallStmt_InStmt().iCS_S_VariableOrProcedureCall() is { } varCall)
        {
            var id = varCall.GetText();
            // The value being replaced, read as it is: `Set Form2 = Nothing` must not make the instance it lets go of (#822).
            if (!interpreter.ExecutionContext.TryInspectVariable(currentEnv, id, out var oldVal))
            {
                // A form's built-in object property, bare: Font from a shared font (#4448) and Icon (#995).
                // Picture is #8883's. Other built-in object properties retain their refusal (#995).
                if (FormMembers.TryBare(interpreter.ExecutionContext, currentEnv, id, out var form, out _))
                {
                    if (form.UserControlHost is { } own && id.Equals("Font", StringComparison.OrdinalIgnoreCase))
                    {
                        ControlFont.Set(own, value);
                        return default;
                    }
                    if (id.Equals("Font", StringComparison.OrdinalIgnoreCase) && ControlFont.HandlesFormSet(value))
                    {
                        await interpreter.Loading((Form: form, Value: value),
                            static s => ControlFont.Set(s.Form.BuiltInMembersFor("Font")!, s.Value));
                        return default;
                    }
                    if (FormMembers.IsPictureProperty(id))
                    {
                        var direct = IsDirectMouseIconOperand(id, context.valueStmt());
                        await interpreter.Loading((Form: form, Name: id, Value: value, Direct: direct),
                            static s => FormMembers.WritePictureProperty(s.Form, s.Name, s.Value, s.Direct, byReference: true));
                        return default;
                    }
                    if (id.Equals("ActiveControl", StringComparison.OrdinalIgnoreCase))
                        throw new VBRunTimeException(context, new VBStandardError(383, "'ActiveControl' property is read-only"));
                    throw new NotImplementedException($"Set on {form.ClassName}'s own {id} is not implemented");
                }
                if (id.Equals("Printer", StringComparison.OrdinalIgnoreCase)
                    && !interpreter.TryResolveProcedure(id, currentModule, out _, out _)
                    && !interpreter.TryResolveQualifier(id, currentModule, out _))
                {
                    interpreter.SelectPrinter(value);
                    return default;
                }
                // An undeclared name is made on its first use, as a Let makes it (#171), a Variant or the DefType's type
                // (measured, #169: `Set o1 = New Collection` under DefObj, and with none). It was 424.
                if (currentModule.PrePass.RequireVariableDefinitions)
                    throw new VBVariableNotDefinedException(id);
                AllocImplicitVariant(id);
                interpreter.ExecutionContext.TryInspectVariable(currentEnv, id, out oldVal);
            }
            // Phase-5 event-sink bind detection: `id` is a `WithEvents` field of the current class AND resolves to
            // the actual instance field slot — NOT a procedure-local of the same name shadowing it (the shadowing
            // Dim re-allocs a distinct slot, so the locations differ). `Me` is the listener instance (WithEvents is
            // class-only). Precomputed so the unadvise can run before the release.
            Vb6Value evtMe = default;
            VbObject? evtListener = null;
            if (currentModule.PrePass.WithEventsNames.Contains(id)
                && interpreter.ExecutionContext.TryGetVariable(currentEnv, "Me", out evtMe)
                && evtMe.Value is VbObject lst
                && currentEnv.TryGetVariableLocation(id, out var curLoc)
                && lst.InstanceEnv.TryGetVariableLocation(id, out var fieldLoc)
                && curLoc == fieldLoc)
                evtListener = lst;
            // First, as from outside the class (StoreField): one of another kind is 13 whatever else is wrong with it.
            if (evtListener != null)
                interpreter.CheckListened(evtListener, id, value, context);
            // A control held in a form's WithEvents variable hears its events too (#1556), but a control array element can't
            // be held (459, measured), and a class module's variable holding one is not implemented.
            IModuleExecutionRoot? evtRoot = null;
            if (evtListener != null && value.Value is Control heldControl)
            {
                if (heldControl is VBTabStrip)
                    throw TabStripMembers.Refused("WithEvents");
                if (VBProps.GetIndex(heldControl) is not null)
                    throw new VBRunTimeException(context, VBStandardError.ThisComponentDoesntSupportTheSetOfEvents);
                evtRoot = FormRoot.Execution(evtListener.FormWindow)
                    ?? throw new NotImplementedException($"A class's WithEvents {id} holding a control is not implemented (#1556)");
            }

            // Refcount (Phase 4.2): AddRef the new referent BEFORE releasing the slot's old one — this ordering
            // protects `Set x = x` / aliased assignment, and (since a `New` RHS already ran its Initialize during
            // eval) makes the new object's Initialize precede the old object's Terminate.
            RefuseSetOfArray(currentEnv, id);
            interpreter.AddRef(value);
            // Assign the new reference to the slot BEFORE releasing the old one (oracle-verified): a Class_Terminate
            // fired by the release observes the NEW value — `g` points to the new object, not the dying old one — and
            // a reassignment of the slot inside that Terminate is not clobbered by a late slot-write.
            // A Set the slot refuses (13, a class instance into an As Collection, measured) lets go of the hold it took, so
            // a `New` given to it ends with the statement, as in VB6 (#1471).
            try
            {
                interpreter.ExecutionContext.TryUpdateVariable(currentEnv, id, value);
            }
            catch
            {
                await interpreter.ReleaseRef(value);
                throw;
            }
            // Unadvise the OLD source's event connection BEFORE releasing it (VB6 unadvise-then-release): a
            // Class_Terminate triggered by the release must not still see the sink this Set is removing (else a
            // RaiseEvent during the old source's teardown would reach the just-detached listener). A Set that is refused, above,
            // leaves the old connection as it was (measured, #8018).
            if (evtListener != null && oldVal.Value is VbObject oldSrc)
                oldSrc.RemoveSink(evtListener, id);
            if (evtListener != null && oldVal.Value is Control oldControl)
                ControlEvents.Unadvise(oldControl, evtListener, id);
            // Advise the new source (RaiseEvent on it now reaches this listener).
            if (evtListener != null && value.Value is VbObject newSrc)
                newSrc.AddSink(new EventSink(evtMe, id));
            if (evtListener != null && evtRoot != null && value.Value is Control newControl)
                ControlEvents.Advise(newControl, evtListener, evtRoot, id);
            await interpreter.ReleaseRef(oldVal);
            return ControlFlow.Nothing;
        }

        if (context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } indexedMembers
            && indexedMembers.iCS_S_ProcedureOrArrayCall() is { } indexedLead
            && interpreter.ExecutionContext.TryInspectVariable(currentEnv, indexedLead.ambiguousIdentifier().CachedText(), out var indexedValue)
            && indexedValue.Value is ControlArrayGroup indexedDialogs
            && indexedDialogs.Elements.Values.All(c => c is VBCommonDialog)
            && indexedMembers.iCS_S_MemberCall() is { Length: 1 } indexedMember
            && UdtFieldName(indexedMember[0]).Equals("Container", StringComparison.OrdinalIgnoreCase))
        {
            var receiver = (Vb6Value)(await expressionExecutor.EvaluateProcedureOrArrayCall(indexedLead))!;
            CommonDialogMembers.Check(receiver, "Container");
        }

        // `Set obj.Member = New Foo` — an object-assign to another instance's member. A Property Set accessor
        // wins over a raw object-field write; otherwise store the reference in the field's slot.
        // The receiver may be a name, an indexed read or the innermost With target (#4600, #4602, #4607).
        if (context.implicitCallStmt_InStmt().iCS_S_MembersCall() is { } membersCall)
        {
            var leadPart = membersCall.iCS_S_VariableOrProcedureCall();
            var setLead = true;
            Vb6Value target;
            if (leadPart is not null)
            {
                if (objectValue && await TryStoreModuleMember(membersCall, ModuleOf(membersCall), value, true, context))
                    return default;
                var identifier = leadPart.GetText();
                // `Set f!Image1.Picture = p` (measured, #8075).
                if (leadPart.dictionaryCallStmt() is not null)
                    (setLead, target) = (true, await expressionExecutor.EvaluateValueFast(leadPart));
                else if (!interpreter.TryReadNow(currentEnv, identifier, out setLead, out target, out var setLeadNeed))
                    (setLead, target) = await interpreter.ReadVariableAfter(currentEnv, identifier, setLeadNeed!);
                if (!setLead)
                {
                    if (interpreter.TryResolveProcedure(identifier, currentModule, out _, out var procedure))
                    {
                        if (procedure.IsFunction)
                        {
                            target = (Vb6Value)(await expressionExecutor.EvaluateValueFast(leadPart))!;
                            setLead = true;
                        }
                    }
                    else if (interpreter.UnclaimedLibraryObject(identifier) is { Value: VbPrinter } printer)
                    {
                        target = printer;
                        setLead = true;
                    }
                    // As a Let finds it: whatever a read of the name finds, or "Variable not defined" under Option Explicit
                    // (measured, #8527).
                    else if (FormMembers.TryBare(interpreter.ExecutionContext, currentEnv, identifier, out _, out _)
                        || currentModule.PrePass.RequireVariableDefinitions && !VbIntrinsicNames.IsIntrinsic(identifier)
                            && !interpreter.TryResolveQualifier(identifier, currentModule, out _))
                    {
                        (setLead, target) = (true, await expressionExecutor.EvaluateValueFast(leadPart));
                    }
                    else if (leadPart.typeHint() is null && leadPart.dictionaryCallStmt() is null
                        && !interpreter.SuppressImplicitDeclaration
                        && currentModule.PrePass.DefaultTypeOf(identifier) is null
                        && !interpreter.TryResolveQualifier(identifier, currentModule, out _)
                        && !VbIntrinsicNames.IsIntrinsic(identifier) && !VbIntrinsicNames.IsBuiltInObject(identifier)
                        && interpreter.UnclaimedLibraryObject(identifier) is null)
                    {
                        target = Vb6Value.Variant;
                    }
                }
                // An Empty receiver raises 424 (#5977, native and p-code).
                if (target.Type == Vb6Value.ValueType.EmptyVariant)
                    throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
            }
            else if (membersCall.iCS_S_ProcedureOrArrayCall() is { } indexedReceiver)
            {
                target = (Vb6Value)(await expressionExecutor.EvaluateProcedureOrArrayCall(indexedReceiver))!;
            }
            else
                target = WithTargetOrError(context);
            // Everything before the last member is read first. A control reached through its form, `Set Form1.Picture1.Picture = p`,
            // then takes a Set as it does by its own name (measured, #7858).
            var lead = target;
            var chainMembers = membersCall.iCS_S_MemberCall();
            if (objectValue && chainMembers.Length > 1)
            {
                if (setLead)
                    (target, chainMembers) = (await expressionExecutor.ResolveMemberChain(target, chainMembers[..^1], 0, context), chainMembers[^1..]);
                else if (leadPart is not null
                    && TryResolveModuleReceiver(leadPart.GetText(), chainMembers, out var qualifier, out var firstMember)
                    && chainMembers.Length > firstMember + 1)
                {
                    target = (Vb6Value)(await expressionExecutor.ResolveQualifiedMemberValue(qualifier, chainMembers[firstMember..^1], context))!;
                    (setLead, chainMembers) = (true, chainMembers[^1..]);
                }
            }
            var ownMember = setLead && chainMembers.Length == 1 && !MemberHasArgs(chainMembers[0]);
            if (ownMember && target.Value is VbApp)
                VbApp.RefuseWindowsMember(UdtFieldName(chainMembers[0]));
            // Every member of a removed control is 735, whatever it's given (measured, #1060).
            if (ownMember && target.Value is Control removable and not VBUserControl)
                VBProps.RefuseIfRemoved(removable);
            if (!objectValue)
                throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
            if (setLead && target.Value is Control iconTarget
                && chainMembers is { Length: 1 } iconMembers && IsDragIcon(iconMembers[0]) && ExtenderMembers.HasShared(iconTarget, "DragIcon")
                && ControlDragIcon.TrySet(iconTarget, value))
                return default;
            if (setLead && chainMembers.Length == 1 && target.Value is Control)
                VB6ControlMembers.RefuseUnlisted(target, UdtFieldName(chainMembers[0]), VB6ControlMembers.Access.Set);
            if (setLead)
                await expressionExecutor.RequireObjectHeld(target,
                    MemberHasArgs(chainMembers[0]) ? chainMembers[0].iCS_S_ProcedureOrArrayCall()!.argsCall(0) : null, context);
            if (setLead && target.Value is ITagged tagged
                && chainMembers.Length == 1
                && !MemberHasArgs(chainMembers[0])
                && UdtFieldName(chainMembers[0]).Equals("Tag", StringComparison.OrdinalIgnoreCase))
            {
                // A ButtonMenu's Tag takes no object. Through an Object variable VB6 says 438 to that (measured, #8913).
                if (tagged is ToolbarItem { IsMenu: true })
                    throw new VBRunTimeException(context, membersCall.iCS_S_MemberCall().Length == 1
                        && (lead.HeldAsVariant || string.Equals(lead.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase))
                        ? VBStandardError.ObjectDoesntSupportThisPropertyOrMethod : VBStandardError.ObjectRequired);
                tagged.RequireTagChange();
                tagged.Tag.Set(interpreter, tagged.TagOwner, value);
                return default;
            }
            if (setLead && target.Value is VBListView or ListViewItem or ListViewTextObject
                && chainMembers.Length == 1
                && !MemberHasArgs(chainMembers[0])
                && ((ICSharpPropertyBag)target.Value).TrySetProperty(UdtFieldName(chainMembers[0]), value))
                return default;
            if (setLead && (lead.Value is VBTabStrip or Components.InBox.TabStripTab || target.Value is VBTabStrip or Components.InBox.TabStripTab))
            {
                var tabName = UdtFieldName(chainMembers[0]);
                if (await TabStripMembers.Set(target.Value, tabName, value, interpreter, currentModule, currentEnv))
                    return default;
                if (target.Value is Components.InBox.TabStripTab tab && tab.TrySetProperty(tabName, value))
                    return default;
            }
            if (setLead && target.Value is Control fontControl && ControlFont.AppliesTo(fontControl)
                && chainMembers.Length == 1
                && UdtFieldName(chainMembers[0]).Equals("Font", StringComparison.OrdinalIgnoreCase))
            {
                ControlFont.Set(fontControl, value);
                return default;
            }
            if (setLead && target.Value is VBTreeView treeView
                && chainMembers.Length == 1
                && !MemberHasArgs(chainMembers[0]))
            {
                treeView.SetObjectProperty(UdtFieldName(chainMembers[0]), value);
                return default;
            }
            if (setLead && target.Value is Components.InBox.TreeNode treeNode
                && chainMembers.Length == 1
                && !MemberHasArgs(chainMembers[0]))
            {
                treeNode.SetObjectProperty(UdtFieldName(chainMembers[0]), value);
                return default;
            }
            if (setLead && target.Value is VBToolbar toolbar && chainMembers.Length == 1)
            {
                var name = UdtFieldName(chainMembers[0]);
                if (VBToolbar.IsImageListMember(name)
                    && toolbar.TrySetProperty(name, value)) return default;
                VBToolbar.RefusePending(name);
                if (name.Equals("Buttons", StringComparison.OrdinalIgnoreCase)) throw ToolbarItems.Error(383);
            }
            if (setLead && chainMembers is { Length: 1 } setMembers)
            {
                var member = UdtFieldName(setMembers[0]);
                target = PlacedUserControlMembers.Resolve(target, member, PlacedUserControlMembers.Access.Set);
                if (target.Value is Control setControl)
                {
                    UserControlMembers.Check(target, member);
                    if (setControl is VBPictureBox or VBImage && member.Equals("Picture", StringComparison.OrdinalIgnoreCase))
                    {
                        if (value.Value is ControlFont)
                            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
                        AvaloniaInteroperability.TrySet(setControl, VBProperties.PictureProperty, value, byReference: true);
                        return ControlFlow.Nothing;
                    }
                    if (setControl is IPictureButton && ButtonPictures.PropertyNamed(member) is { } buttonPicture)
                    {
                        if (value.Value is ControlFont)
                            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
                        AvaloniaInteroperability.TrySet(setControl, buttonPicture, value, byReference: true);
                        return ControlFlow.Nothing;
                    }
                    if (setControl is not VBTimer && UserControlContainers.TrySet(setControl, member, value))
                        return ControlFlow.Nothing;
                }
            }
            if (setLead && target.Value is VBSSTab setTab && chainMembers is { Length: 1 } sstabMembers)
            {
                var name = UdtFieldName(sstabMembers[0]);
                if (SSTabMembers.IsIndexed(name) && sstabMembers[0].iCS_S_ProcedureOrArrayCall() is { } indexed)
                {
                    SSTabMembers.WriteIndexed(setTab, name, await expressionExecutor.EvaluateCallArgs(indexed.argsCall(0)), value);
                    return default;
                }
                if (SSTabMembers.TrySet(setTab, name, value)) return default;
            }
            if (setLead && (lead.Value is VBStatusBar or StatusBarPanel or StatusBarPanels || target.Value is VBStatusBar or StatusBarPanel or StatusBarPanels))
            {
                var name = UdtFieldName(chainMembers[0]);
                if (target.Value is ICSharpPropertyBag bag && bag.TrySetProperty(name, value)) return default;
                if (target.Value is VBStatusBar bar && StatusBarMembers.TrySet(bar, name, value) == true) return default;
                throw new NotImplementedException($"Set on StatusBar member {name} is not implemented (#4882)");
            }
            if (setLead && (lead.Value is VBImageList or ImageListImages or ImageListImage or VBUpDown or ImageComboModel or VBImageCombo or ImageComboItems or ImageComboItem || target.Value is VBImageList or ImageListImages or ImageListImage or VBUpDown or ImageComboModel or VBImageCombo or ImageComboItems or ImageComboItem))
            {
                if (target.Value is ICSharpPropertyBag bag && bag.TrySetProperty(UdtFieldName(chainMembers[0]), value))
                    return default;
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            }
            // `Set s.ActiveForm = Nothing` is 382, naming the member, as a Let of it is (measured, #2431).
            if (setLead && target.Value is VbScreen screen && chainMembers.Length == 1)
            {
                screen.TrySetProperty(UdtFieldName(chainMembers[0]), value);
                return default;
            }
            if (setLead && target.Value is VBFlatScrollBar flat && !MemberHasArgs(chainMembers[^1])
                && FormMembers.IsMouseIcon(UdtFieldName(chainMembers[^1])))
            {
                flat.TrySetProperty("MouseIcon", value);
                return default;
            }
            if (setLead && target.Value is (VbPrinter or VbPrinter.PrinterFont) && target.Value is ICSharpPropertyBag printerBag
                && printerBag.TrySetProperty(UdtFieldName(chainMembers[^1]), value))
                return default;
            if (setLead)
                CommonDialogMembers.Check(target, UdtFieldName(chainMembers[^1]));
            if (setLead && target.Value is VBTimer timer)
            {
                VBProps.RefuseIfRemoved(timer);
                TimerMembers.RefuseSet(UdtFieldName(chainMembers[^1]), ExpressionExecutor.IsLateBoundMemberRead(target));
            }
            if (setLead && target.Value is VBScrollBar scrollBar
                && AvaloniaInteroperability.IsScrollBarColour(scrollBar, UdtFieldName(chainMembers[^1])))
            {
                VBProps.RefuseIfRemoved(scrollBar);
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            }
            if (setLead && target.Value is VbUdt udtBag)
            {
                var member = chainMembers[^1];
                var name = UdtFieldName(member);
                if (MemberHasArgs(member))
                {
                    if (!udtBag.TryInspect(name, out var field) || member.iCS_S_ProcedureOrArrayCall() is not { } call)
                        throw new NotImplementedException("Set through this Type field is not implemented (#3924)");
                    var groups = ExpressionExecutor.ParenGroups(call);
                    if (groups.Count > 1 || (udtBag.IsObjectField(name) || udtBag.IsVariantField(name)) && field.Value is not VBArray)
                    {
                        // Read, not looked at, so one declared As New is made.
                        udtBag.TryGet(name, out field);
                        await SetThroughField(field, groups, value, context);
                        return default;
                    }
                    if (field.Value is not VBArray array)
                        throw new NotImplementedException("Set through this Type field is not implemented (#3924)");
                    if (array.ElementType != Vb6Value.ValueType.Object && array.ElementType != Vb6Value.ValueType.EmptyVariant)
                    {
                        if (array.ElementType == Vb6Value.ValueType.Integer && !udtBag.IsVariantField(name))
                            throw new VBCompileErrorException("Object required");
                        throw new NotImplementedException("Set through this Type field is not implemented (#3924)");
                    }
                    var indices = await expressionExecutor.ResolveSubscripts(await expressionExecutor.EvaluateCallArgs(call.argsCall(0)));
                    try
                    {
                        var oldElement = array.GetValue(indices);
                        interpreter.AddRef(value);
                        try
                        {
                            array.SetValue(indices, value);
                        }
                        catch
                        {
                            await interpreter.ReleaseRef(value);
                            throw;
                        }
                        await interpreter.ReleaseRef(oldElement);
                    }
                    catch (IndexOutOfRangeException)
                    {
                        throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
                    }
                    return default;
                }
                if (!udtBag.IsObjectField(name) && !udtBag.IsVariantField(name))
                {
                    var declared = udtBag.DeclaredTypeOf(name);
                    if (declared == Vb6Value.ValueType.Integer
                        || declared == Vb6Value.ValueType.String && udtBag.FixedStringWidthOf(name) is null
                        || udtBag.TryInspect(name, out var nonObject) && nonObject.Value is VbUdt)
                        throw new VBCompileErrorException("Object required");
                    throw new NotImplementedException("Set on this Type field is not implemented (#3924)");
                }
                if (!udtBag.TryInspect(name, out var old))
                    throw new VBRunTimeException(context, VBStandardError.MethodOrDataMemberNotFound, name);
                interpreter.AddRef(value);
                try
                {
                    udtBag.TrySet(name, value, context);
                }
                catch
                {
                    await interpreter.ReleaseRef(value);
                    throw;
                }
                await interpreter.ReleaseRef(old);
                return default;
            }
            if (setLead && target.Value is VBUserControl.Extender)
                throw VBUserControl.Extender.Refused($"Assignment to Extender.{UdtFieldName(chainMembers[^1])}");
            if (setLead && target.Value is VBUserControl.RootObject && UdtFieldName(chainMembers[^1]).Equals("Extender", StringComparison.OrdinalIgnoreCase))
                throw VBUserControl.Extender.Refused("Assignment to Extender");
            if (setLead && target.Value is VBUserControl.RootObject userControl && value.Value is ControlFont
                && UdtFieldName(chainMembers[^1]).Equals("Font", StringComparison.OrdinalIgnoreCase))
            {
                ControlFont.Set(userControl.Owner, value);
                return default;
            }
            if (setLead && target.Value is VBUserControl.RootObject ownRoot
                && !UdtFieldName(chainMembers[^1]).Equals("Font", StringComparison.OrdinalIgnoreCase))
            {
                ownRoot.Owner.SetOwn(UdtFieldName(chainMembers[^1]), value);
                return default;
            }
            if (setLead && target.Value is Control containerTarget
                && UdtFieldName(chainMembers[^1]).Equals("Container", StringComparison.OrdinalIgnoreCase))
            {
                UserControlContainers.CheckRightBoxContainerChange(containerTarget, value);
                // VB6 moves the control. 91 would say there's no control to move.
                throw new NotImplementedException("Assigning a control's Container is not implemented (#7857)");
            }
            // 91 would say there's no control to give it to.
            if (ownMember && target.Value is Control && UdtFieldName(chainMembers[0]) is var pictureMember
                && (FormMembers.IsIconProperty(pictureMember) || pictureMember.Equals("Picture", StringComparison.OrdinalIgnoreCase)
                    || pictureMember.Equals("DragIcon", StringComparison.OrdinalIgnoreCase)))
                throw new NotImplementedException($"Assigning a picture to {pictureMember} here is not implemented (#7123)");
            if (!setLead || target.Value is not VbObject targetObj)
                throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
            var setMember = chainMembers[^1];
            if (await StoreThroughMember(target, targetObj, setMember, value, isSet: true, context))
                return default;
            await RefuseLateBoundSet(target, targetObj, setMember, context);
            await RefuseEarlyBoundSet(target, targetObj, setMember, context);
            if (MemberHasArgs(setMember))
            {
                var propertyName = VbInterface.ResolveMember(target, targetObj, UdtFieldName(setMember));
                if (propertyName is null
                    || !targetObj.ClassDef.PrePass.Properties.TryGetValue(propertyName, out var indexedProperty)
                    || indexedProperty.Set is not { } indexedSetter
                    || setMember.iCS_S_ProcedureOrArrayCall() is not { } propertyCall
                    || propertyCall.argsCall().Length != 1)
                    throw new NotImplementedException("This indexed Property Set assignment is not implemented (#177)");
                var args = await expressionExecutor.ResolveCallArgs(propertyCall.argsCall(0), parameters: IndexParameters(indexedSetter), late: BasicInterpreter.CallsLateBound(target));
                args.Add(new CallArg(value, null));
                await interpreter.RunProcedure(targetObj.ClassDef, indexedSetter, args, targetObj.InstanceEnv, target, stmtFrames);
                return ControlFlow.Nothing;
            }
            var fieldName = VbInterface.ResolveMember(target, targetObj, UdtFieldName(setMember))
                ?? throw BasicInterpreter.NoSuchMember(target, targetObj, UdtFieldName(setMember), context);
            if (targetObj.ClassDef.PrePass.Properties.TryGetValue(fieldName, out var prop) && prop.Set is { } setter)
            {
                // The reference flows through the setter's ByVal param (counted on bind, released at its scope-exit)
                // and its inner `Set mField = o` (counted there) — no direct AddRef/Release here would double-count.
                await interpreter.RunProcedure(targetObj.ClassDef, setter, [new CallArg(value, null)], targetObj.InstanceEnv, target, stmtFrames);
                return ControlFlow.Nothing;
            }
            if (PlacedUserControlMembers.LacksOwnVariable(targetObj, fieldName))
                throw new VBRunTimeException(context, VBStandardError.MethodOrDataMemberNotFound, fieldName);
            // Raw object-field write: refcount the field slot (AddRef new before Release old, as for a plain var).
            interpreter.NoteMemberAccess(targetObj, fieldName, currentModule.Name, context.Start.Line);
            if (!interpreter.TryReadNow(targetObj.InstanceEnv, fieldName, out var setField, out var oldField, out var setFieldNeed))
                (setField, oldField) = await interpreter.ReadVariableAfter(targetObj.InstanceEnv, fieldName, setFieldNeed!);
            if (!setField)
            {
                if (targetObj.ClassDef.Kind == InterpreterModuleKind.Form && FormMembers.IsPictureProperty(fieldName))
                {
                    var direct = IsDirectMouseIconOperand(fieldName, context.valueStmt());
                    await interpreter.Loading((Form: targetObj, Name: fieldName, Value: value, Direct: direct),
                        static s => FormMembers.WritePictureProperty(s.Form, s.Name, s.Value, s.Direct, byReference: true));
                    return default;
                }
                var isFont = fieldName.Equals("Font", StringComparison.OrdinalIgnoreCase);
                if (isFont)
                    RefuseMdiFormStatement(target, "Font");
                // #4448 supplies Set Me.Font from a shared font. Other built-in object properties
                // retain their refusal, rather than raising a trappable 438 VB6 would not (#822).
                if (await interpreter.Loading((Form: targetObj, Member: fieldName), static s => s.Form.BuiltInMembersFor(s.Member)) is { } formWindow)
                {
                    if (isFont && ControlFont.HandlesFormSet(value))
                    {
                        ControlFont.Set(formWindow, value);
                        return default;
                    }
                    throw new NotImplementedException($"Set on a form's own {fieldName} is not implemented");
                }
                throw BasicInterpreter.NoSuchMember(target, targetObj, fieldName, context);
            }
            await interpreter.StoreField(targetObj, fieldName, oldField, value, context);
            return ControlFlow.Nothing;
        }

        // `Set arr(i) = obj` — object-assign into an ARRAY ELEMENT (an object array, e.g. a fleet of Ship). Mirror
        // the Let-path array locate; AddRef the new referent and Release the element's old occupant — the AddRef is
        // load-bearing: a ship held ONLY by the array would otherwise drop to RefCount 0 (and Terminate) the moment
        // the local that created it goes out of scope. (Array elements are not scope-released, so their objects
        // leak at program end — a documented divergence, like module globals; VB6 would terminate them.)
        if (context.implicitCallStmt_InStmt().iCS_S_ProcedureOrArrayCall() is { } setThrough
            && await SetThroughIndex(setThrough, value, context))
            return ControlFlow.Nothing;
        if (context.implicitCallStmt_InStmt().iCS_S_ProcedureOrArrayCall() is { } arrCall
            && arrCall.baseType() == null && arrCall.iCS_S_NestedProcedureCall() == null
            && arrCall.typeHint() == null && arrCall.dictionaryCallStmt() == null
            && arrCall.argsCall().Length == 1)
        {
            var identifier = arrCall.ambiguousIdentifier().CachedText()
                ?? throw new VBRunTimeException(context, VBStandardError.ObjectRequired, "Null array name");
            var setIndexes = await expressionExecutor.EvaluateCallArgs(arrCall.argsCall(0));
            // `Set c(1) = x`, a Collection's item, is 424 once the index is found (measured, #1471, #1492).
            if (await interpreter.ReadVariable(currentEnv, identifier) is (true, { Value: VbCollection heldItems } held))
                throw heldItems.ItemAssigned(held, setIndexes, VbCollection.ItemAssignment.SetIndex);
            RefuseIndexOnNoObject(identifier, context);
            var indexes = await expressionExecutor.ResolveSubscripts(setIndexes);
            if (!interpreter.ExecutionContext.TryGetVariable(currentEnv, identifier, out var arrayVal))
                throw NoSuchArray(identifier, context);
            if (!arrayVal.Type.IsArray || arrayVal.Value is not VBArray arr)
                throw new VBCompileErrorException("Expected array");
            RefuseSetIntoValues(arrayVal, arr);
            try
            {
                var oldElem = arr.GetValue(indexes);   // release the element's previous occupant (refcount)
                interpreter.AddRef(value);
                try
                {
                    arr.SetValue(indexes, value);      // slot first, then release the old occupant (see above)
                }
                catch
                {
                    await interpreter.ReleaseRef(value);
                    throw;
                }
                await interpreter.ReleaseRef(oldElem);
            }
            catch (IndexOutOfRangeException)
            {
                throw new VBRunTimeException(arrCall, VBStandardError.SubscriptOutOfRange);
            }
            return ControlFlow.Nothing;
        }

        throw new NotImplementedException("Set to this target is not yet supported");
    }

    private static bool IsDragIcon(VB6Parser.ICS_S_MemberCallContext member) =>
        !MemberHasArgs(member) && UdtFieldName(member).Equals("DragIcon", StringComparison.OrdinalIgnoreCase);

    public override async Task<ControlFlow> VisitStopStmt(VB6Parser.StopStmtContext context)
    {
        // VB6 `Stop`: in the IDE debugger it enters Break mode (like a breakpoint on this line); in a compiled exe
        // (here: no debugging host) it ends the program. Either way, no longer a NotImplementedException.
        currentLine = context.Start.Line;
        if (interpreter.DebugController is { CanBreak: true } dbg)
            await interpreter.ObserveDebugGate(dbg.EnterBreakFromStopStatementAsync(currentLine, currentModule.Name, this));
        else
            throw new Debugging.StopExecutionSignal();
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitTimeStmt(VB6Parser.TimeStmtContext context)
    {
        return context.DOLLAR() is null ? await AssignClock(context.valueStmt()) : await AssignClockText(context.valueStmt(), ClockTime());
    }

    public override async Task<ControlFlow> VisitUnloadStmt(VB6Parser.UnloadStmtContext context)
    {
        // A form, as `Unload Me`, by its name (#973) or as `Unload Forms(i)` (#2496): QueryUnload and Unload run inside this
        // statement, and the ones after it run once they have. An operand indexing a control array is its element, as before.
        var qualified = await QualifiedElement(context.valueStmt());
        if (qualified is { Array: { } named })
        {
            await named.Unload(qualified.Value.Index);
            return ControlFlow.Nothing;
        }
        if (qualified is not null || FindProcedureOrArrayCall(context.valueStmt()) is not { } indexed
            || indexed.argsCall().Length == 0 || !IndexesControlArray(indexed))
        {
            var target = qualified?.Value ?? await expressionExecutor.EvaluateValueFast(context.valueStmt());
            if (target.Value is VbObject form && FormRoot.Execution(form.FormWindow) is { } root)
            {
                await root.UnloadAsync(1);
                return ControlFlow.Nothing;
            }
            // An element held by a variable, as `Unload c` in a loop over a form's Controls does (measured, #1060).
            if (target.Value is Avalonia.Controls.Control element && ControlArrayGroup.TryGetArrayOf(element, out var array)
                && BuiltinControls.VBProps.GetIndex(element) is { } elementIndex)
            {
                await array.Unload(elementIndex);
                return ControlFlow.Nothing;
            }
        }
        if (qualified is not null)
            throw NotAControlArray("Unload", context.valueStmt());
        var (group, index) = await ResolveControlArrayTarget(context.valueStmt(), "Unload");
        await group.Unload(index);   // Err 340 if missing, Err 362 if a design-time element
        return ControlFlow.Nothing;
    }

    // Whether `name(i)` names a control array, whose element Unload takes without reading it: reading a missing one is 340.
    private bool IndexesControlArray(VB6Parser.ICS_S_ProcedureOrArrayCallContext call) =>
        call.ambiguousIdentifier() is { } name
        && interpreter.ExecutionContext.TryGetVariable(currentEnv, name.GetText(), out var named)
        && named.Value is ControlArrayGroup;

    // Whether `name(i)` names a variable here that isn't a control array, such as a form array declared As New, whose
    // element Load evaluates (#6403). A name that isn't a variable here, such as another form's control array written
    // Form2.Text1(1), keeps the control-array path and its refusal: evaluating it would raise 340 for the element Load makes.
    private bool IndexesVariableArray(VB6Parser.ICS_S_ProcedureOrArrayCallContext call) =>
        call.ambiguousIdentifier() is { } name
        && interpreter.ExecutionContext.TryGetVariable(currentEnv, name.GetText(), out var named)
        && named.Value is not ControlArrayGroup;

    public override async Task<ControlFlow> VisitUnlockStmt(VB6Parser.UnlockStmtContext context)
    {
        await FileLock(context.number, context.start, context.end, unlock: true);
        return ControlFlow.Nothing;
    }

    private async Task FileLock(VB6Parser.FileNumberContext number, VB6Parser.ValueStmtContext? start,
        VB6Parser.ValueStmtContext? end, bool unlock)
    {
        var file = await FileNumber(number);
        async Task<long> Record(VB6Parser.ValueStmtContext value)
        {
            var record = await expressionExecutor.EvaluateValueFast(value);
            if (record.Type != Vb6Value.ValueType.Byte && record.Type != Vb6Value.ValueType.Integer
                && record.Type != Vb6Value.ValueType.Long)
                throw new NotImplementedException("Lock range conversion from this type is not implemented: unmeasured in VB6");
            return Convert.ToInt64(record.Value, System.Globalization.CultureInfo.InvariantCulture);
        }
        var first = start is null ? (long?)null : await Record(start);
        var last = end is null ? (long?)null : await Record(end);
        interpreter.BuiltIns.Files.Lock(file, first, last, unlock);
    }

    private void AllocImplicitVariant(string name) => AllocImplicitVariable(interpreter, currentEnv, currentModule, name);

    // A variable VB6 creates on first use is a Variant, and is marked one for ReDim (ExecutionState.MarkVariant), unless a
    // DefType covers its first letter, which types it as a Dim would (measured, #169). First use is a store, or an argument
    // (#1505).
    internal static void AllocImplicitVariable(BasicInterpreter interpreter, ExecutionEnvironment env, ModuleInfo module, string name)
    {
        if (module.PrePass.DefaultTypeOf(name) is { } defaultType)
        {
            interpreter.ExecutionContext.AllocUndeclared(env, name, new Vb6Value(defaultType),
                VbNumeric.IsDeclarableScalar(defaultType) ? defaultType : null);
            if (defaultType == Vb6Value.ValueType.Object)
                interpreter.ExecutionContext.SetReceiverReadView(env, name, "Object");
            return;
        }
        interpreter.ExecutionContext.AllocUndeclared(env, name, Vb6Value.Variant);
        if (env.TryGetVariableLocation(name, out var location))
            interpreter.ExecutionContext.State.MarkVariant(location);
    }

    private string? ObjectArrayClass(VB6Parser.AsTypeClauseContext clause)
    {
        if (clause.type().baseType()?.COLLECTION() != null
            || ExpressionExecutor.IsCollectionType(clause.type().GetText()))
            return "Collection";
        if (clause.type().complexType() is { } complex)
        {
            var (qualifier, name) = SplitTypeName(complex.GetText());
            if (interpreter.Modules.TryGet(name, out var module) && module.Kind == InterpreterModuleKind.Class)
                return module.Name;
            if (name.Equals("Control", StringComparison.OrdinalIgnoreCase)
                && (qualifier is null || qualifier.Equals("VB", StringComparison.OrdinalIgnoreCase)))
                return "Control";
        }
        return null;
    }

    private string? ControlArrayElementView(VB6Parser.AsTypeClauseContext? clause)
    {
        if (clause?.type()?.complexType() is not { } elementType)
            return null;
        var typeName = elementType.GetText();
        var (qualifier, name) = SplitTypeName(typeName);
        if ((qualifier is null || qualifier.Equals("VB", StringComparison.OrdinalIgnoreCase))
            && ControlObjectType.IsIntrinsic(name))
            return name;
        if ((qualifier is null || qualifier.Equals("VB", StringComparison.OrdinalIgnoreCase))
            && name.Equals("Form", StringComparison.OrdinalIgnoreCase))
            return "Form";
        if (qualifier is null && interpreter.Modules.TryGet(name, out var module) && module.Kind == InterpreterModuleKind.Form)
            return module.Name;
        return interpreter.ControlClassFor(typeName);
    }

    private Vb6Value.ValueType ExtractArrayType(VB6Parser.AsTypeClauseContext clause, out string? enumName)
    {
        enumName = ArrayEnumName(clause);
        if (enumName is not null)
            return new Vb6Value.ValueType(Vb6Value.ValueType.Long, true);
        return ObjectArrayClass(clause) is not null
            ? new Vb6Value.ValueType(Vb6Value.ValueType.Object, true)
            : ExtractType(clause, true, interpreter.VbaBitness);
    }

    public override async Task<ControlFlow> VisitRedimStmt(VB6Parser.RedimStmtContext context)
    {
        var preserve = context.PRESERVE() != null;

        foreach (var redim in context.redimSubStmt())
        {
            // Found once: the way to it may call a function.
            var varOrProcCall = redim.implicitCallStmt_InStmt().iCS_S_VariableOrProcedureCall();
            var named = varOrProcCall is null ? WholeVariable(redim.implicitCallStmt_InStmt()) : null;   // `ReDim Module1.a(3)` (measured, #9007)
            var scope = named?.Scope ?? currentEnv;
            var fieldNamed = named is null ? await UdtField(redim.implicitCallStmt_InStmt()) : null;
            // A Type's Variant is one like any other, whatever it holds (measured beside a variable in 24 ways, 2026-12-28).
            var fieldIsVariant = fieldNamed is { IsVariant: true };
            var fieldTarget = HoldsArray(fieldNamed) || fieldIsVariant ? fieldNamed : null;
            if (varOrProcCall is null && named is null && fieldTarget is null)
            {
                if (fieldNamed is not null)
                    RefuseScalarField(redim.implicitCallStmt_InStmt(), fieldNamed);
                throw new NotImplementedException();
            }

            if (varOrProcCall?.dictionaryCallStmt() != null)
                throw new NotImplementedException();
            // `ReDim b(1) As New C1`, each element made on its first use (measured, #435), is an array of objects.
            var asClause = redim.asTypeClause();
            var autoNewClass = asClause?.NEW() != null ? AutoNewClass(asClause) : null;

            var variableName = varOrProcCall?.ambiguousIdentifier().CachedText() ?? named?.Name ?? fieldTarget!.Name;
            RefuseConstantTarget(variableName, "Expected array", scope);
            if (fieldTarget is null)
            {
                RefuseParamArray(variableName, scope);
                RefuseScalar(context, variableName, scope);
            }

            string? enumName = null;
            Vb6Value value;
            if (fieldTarget is not null)
                value = fieldTarget.Read();
            else if (!interpreter.ExecutionContext.TryGetVariable(scope, variableName, out value))
            {
                if (ownedSlots is null)
                    throw new VBCompileErrorException("Unknown variable " + variableName);

                if (preserve)
                    throw new VBCompileErrorException("Variable not defined");

                // A plain ReDim declares a new procedure-local dynamic array, even under Option Explicit (#1495).
                var elementType = varOrProcCall?.typeHint() is { } hint ? BaseTypeMapper.Map(hint)
                    : currentModule.PrePass.DefaultTypeOf(variableName) ?? Vb6Value.ValueType.EmptyVariant;
                var arrayType = asClause is not null ? ExtractArrayType(asClause, out enumName)
                    : new Vb6Value.ValueType(elementType, true);
                value = asClause?.fieldLength() is { } initialLength
                    ? new Vb6Value(arrayType).WithArray(FixedLengthString.Array(
                        FixedLengthString.Width(initialLength, currentEnv, interpreter.ExecutionContext.State), null))
                    : new Vb6Value(arrayType);
                ((VBArray)value.Value!).DeclaredEnum = enumName;
                interpreter.ExecutionContext.AllocVariable(scope, variableName, value);
                if (scope.TryGetOwnVariableLocation(variableName, out var localLoc))
                {
                    interpreter.ExecutionContext.State.MarkDeclaredArray(localLoc);
                    ownedSlots?.Add(localLoc);
                }
            }

            // What the variable held goes first, an object or each object of an array, so a Class_Terminate that reads the variable
            // still finds it as it was (measured, #8106).
            async Task Store(Vb6Value next)
            {
                var held = fieldTarget is not null ? fieldTarget.Read()
                    : interpreter.ExecutionContext.TryGetVariable(scope, variableName, out var current) ? current : default;
                await interpreter.ReleaseRef(held);
                if (fieldTarget is not null) fieldTarget.Write(next);
                else interpreter.ExecutionContext.TryUpdateVariable(scope, variableName, next);
            }

            List<(int, int)>? dimensions = await ExtractDimensions(redim.subscripts());
            // A variable declared an array keeps its element type; a Variant becomes a Variant array, unless it already
            // holds a typed one. It was given its own type, which for an Empty Variant was not an array type at all.
            // Only a slot known to be a Variant is treated as one: a slot whose declared type HexIDE does not carry,
            // such as a `b() As Long` parameter, is the typed array it holds (measured: it keeps its type).
            var located = scope.TryGetVariableLocation(variableName, out var redimLoc) && fieldTarget is null;
            var declaredArray = fieldTarget is not null && !fieldIsVariant || located && interpreter.ExecutionContext.State.IsDeclaredArray(redimLoc);
            // An untyped or Variant parameter takes the Variant rule below although it shares a caller's declared array,
            // whose type and fixedness stay the slot's (measured, #970).
            var variant = fieldIsVariant || located && (scope.VariantParameters.Contains(variableName)
                || !declaredArray && interpreter.ExecutionContext.State.IsVariant(redimLoc));
            // `ReDim x%(3)` names the array `x`, whose elements must be the character's type: an Integer array's may be
            // redimensioned so, and a Long array's is VB6's compile error (measured, #742).
            if ((named?.Hint ?? varOrProcCall?.typeHint()) is { } redimHint && declaredArray
                && (value.Value as VBArray)?.ElementType != BaseTypeMapper.Map(redimHint))
                throw new VBCompileErrorException("Type-declaration character does not match declared data type");
            var type = asClause is not null ? ExtractArrayType(asClause, out enumName)
                : declaredArray || value.Type.IsArray ? value.Type
                : new Vb6Value.ValueType(Vb6Value.ValueType.EmptyVariant, true);
            var previousArray = value.Value as VBArray;
            // Enum arrays store Longs, but ReDim As checks the declared enum name too (measured, #6400).
            var changesElementType = asClause is not null && (type != value.Type
                || !string.Equals(enumName, previousArray?.DeclaredEnum, StringComparison.OrdinalIgnoreCase));

            // A declared Variant array cannot become a String array; a scalar Variant can (#2938, measured).
            if (!preserve && declaredArray && !variant && changesElementType)
                throw new VBCompileErrorException("Can't change data types of array elements");

            var requestedWidth = redim.asTypeClause()?.fieldLength() is { } redimLength
                ? FixedLengthString.Width(redimLength, currentEnv, interpreter.ExecutionContext.State) : (int?)null;
            if (variant && requestedWidth is not null)
                throw new VBCompileErrorException("Can't assign or coerce array of fixed-length string or user-defined type to Variant");
            if (redim.asTypeClause() is not null && declaredArray && !variant
                && requestedWidth != (value.Value as VBArray)?.FixedStringWidth)
                throw new VBCompileErrorException("Can't change data types of array elements");
            var objectClass = redim.asTypeClause() is { } objectClause
                ? ObjectArrayClass(objectClause) : (value.Value as VBArray)?.DeclaredClass;
            if (redim.asTypeClause()?.type()?.complexType() is { } redimType
                && SplitTypeName(redimType.GetText()) is var redimNamed
                && interpreter.TryResolveType(redimNamed.Name, currentModule, redimNamed.Qualifier, out var redimDef))
                await interpreter.EnsureTypeBounds(redimDef);
            Vb6Value NewArray(List<(int, int)>? bounds = null)
            {
                Vb6Value result;
                if (redim.asTypeClause()?.type()?.complexType() is { } ct
                    && SplitTypeName(ct.GetText()) is var typeNamed
                    && interpreter.TryResolveType(typeNamed.Name, currentModule, typeNamed.Qualifier, out var def))
                    result = interpreter.NewUdtArray(def, bounds);
                else if (requestedWidth is { } width)
                {
                    var strings = FixedLengthString.Array(width, bounds);
                    strings.IsDynamic = true;
                    result = new Vb6Value(type).WithArray(strings);
                }
                else if (value.Value is VBArray { ElementType: var et } previous
                    && (et == Vb6Value.ValueType.UserDefinedType || previous.FixedStringWidth is not null) && redim.asTypeClause() is null)
                    result = value.WithArray(previous.NewWithBounds(bounds));
                else
                    result = bounds is null ? new Vb6Value(type) : new Vb6Value(type, bounds);
                var array = (VBArray)result.Value!;
                array.DeclaredClass = objectClass;
                array.DeclaredControlView = asClause is null
                    ? previousArray?.DeclaredControlView : ControlArrayElementView(asClause);
                array.DeclaredEnum = asClause is null ? previousArray?.DeclaredEnum : enumName;
                array.AutoNew = autoNewClass is not null
                    ? new AutoNew(autoNewClass, variableName) : (value.Value as VBArray)?.AutoNew;
                return result;
            }

            if (dimensions == null)
                throw new VBCompileErrorException("Dimensions required");

            // A fixed array reached through a parameter is 10, "This array is fixed or temporarily locked", and is left
            // as it was: measured for a local and a module-level fixed array, a typed and an untyped array parameter, an
            // untyped `Sub G(v)`, `v As Variant`, ReDim Preserve (#1459: `GF f` is 10 inside and leaves (0 To 3)), and the same
            // bounds again. Its bounds are converted first (`ReDim b("x")` is 13), and the 10 comes before an inverted range's 9
            // (`ReDim b(5 To 2)` is 10). Named directly, a local or a module-level one, it does not compile: "Array already
            // dimensioned" (measured). It was silently replaced. Fixedness is the declaring slot's
            // (ExecutionState.MarkFixedArray), not the array's: a Let into another slot does not carry it (`d = f` then
            // `ReDim d(10)` works, measured), and a ByRef parameter that shares the caller's slot reaches the caller's
            // mark, a `v As Variant` given an array included (#970).
            if (located && interpreter.ExecutionContext.State.IsFixedArray(redimLoc)
                || fieldTarget is not null && value.Value is VBArray { IsDynamic: false })
            {
                if (scope.Parameters.Contains(variableName))
                    throw new VBRunTimeException(context, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);
                throw new VBCompileErrorException("Array already dimensioned");
            }
            // So is a dynamic array one of whose elements a running call holds ByRef, and a Variant holding one, until the
            // call returns (measured, #1455: `ReDim d(5)` inside `PRD d(1)` is 10 and leaves UBound 2, and ReDim after works).
            // ReDim Preserve too, in the same order: `ReDim Preserve d("x")` is 13, and `d(5 To 2)` 10.
            if (value.Value is VBArray { IsLocked: true })
                throw new VBRunTimeException(context, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);

            // Different object declarations share the Object ValueType, but must not silently lose their constraint.
            if (preserve && !changesElementType && redim.asTypeClause() is not null && value.Value is VBArray oldObjects
                && !string.Equals(objectClass, oldObjects.DeclaredClass, StringComparison.OrdinalIgnoreCase))
                throw new NotImplementedException("Changing an object array's declared class with ReDim Preserve is not implemented");
            if (preserve && await TryPreserve(context, value, dimensions, changesElementType, asVariant: variant))
                continue;

            // An upper bound below its lower raises 9, and an array is left erased, typed as it was. Measured: ReDim
            // b(-1), b(5 To 2) and b(0 To -1) each raise 9, and UBound(b) then raises 9 too, for a declared array and
            // for a `b() As Long` parameter alike. A Variant is different, measured too: if any dimension's upper bound
            // is exactly one below its lower (`ReDim v(-1)`, `v(5 To 4)`, `v(5 To 2, 5 To 4)`), it raises 9 and leaves
            // v as it was; otherwise one further below (`v(5 To 2)`, `v(0 To 1, 5 To 2)`) raises 7 and empties v. A
            // bound that fails to coerce ("x", Null, beyond a Long) raises before this and leaves the variable alone,
            // as ExtractDimensions does.
            if (dimensions.Exists(d => d.Item2 < d.Item1))
            {
                if (!variant)
                    await Store(NewArray());
                else if (!dimensions.Exists(d => d.Item2 == d.Item1 - 1))
                {
                    // Emptied: a Variant to Empty, and a caller's declared array, shared by the parameter, to unallocated.
                    await Store(declaredArray ? NewArray() : Vb6Value.Variant);
                    throw new VBRunTimeException(context, VBStandardError.OutOfMemory);
                }
                throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
            }

            // An array too big to hold is 7, and a declared array is left erased (measured: ReDim b(2) then
            // ReDim b(2147483647) raises 7, and UBound(b) then raises 9).
            Vb6Value redimmed;
            try
            {
                redimmed = NewArray(dimensions);
            }
            catch (VBRunTimeException e) when (e.Error.ErrNo == VBStandardError.OutOfMemory.ErrNo)
            {
                await Store(variant && !declaredArray ? Vb6Value.Variant : NewArray());
                throw new VBRunTimeException(context, VBStandardError.OutOfMemory);
            }
            await Store(redimmed);
        }

        return ControlFlow.Nothing;
    }

    /// <summary>
    /// ReDim Preserve of an array that is already dimensioned (#1459, measured native and p-code): only the last dimension's
    /// upper bound may change, and the array keeps its type and every element still in range. An undimensioned dynamic array
    /// is dimensioned as a plain ReDim does it, so this returns false for one and the caller goes on. Measured:
    /// <list type="bullet">
    /// <item>`ReDim a(2): a(2) = 7: ReDim Preserve a(4)` keeps 7, and a(4) is a Long 0; a String array's new element is "",
    /// a Variant array's Empty; an array of a Type keeps its elements' fields, and an object array its references.</item>
    /// <item>A shrink drops the elements past the new bound, and an object held only there terminates during the statement.
    /// One element is the least: `ReDim Preserve c(-1)` on (0 To 4) is 9, and so is an inverted range.</item>
    /// <item>Any other bound changing is 9, and leaves the array as it was: an earlier dimension's (`m(2, 2)` on m(1, 2)),
    /// the last one's lower (`bb(2 To 5)` and `bb(0 To 5)` on bb(1 To 3), and `m(1, 1 To 2)`), and the number of
    /// dimensions either way. That comes before the size: `a(1 To 2147483647)` on a(2) is 9.</item>
    /// <item>Too big to hold is 7, and leaves the array as it was, where a plain ReDim erases it: `a(2147483647)` on a(2).</item>
    /// <item>A Variant holding an array is preserved in place, keeping its type (`tv = a` then `tv(5)` is a Long); an Empty
    /// Variant, and one holding 5, is 13. Named as a Variant, the array may move the last dimension's lower bound as well: `ReDim Preserve v(3)` on
    /// (1 To 5) is (0 To 3) with the first four. It may through a parameter As Variant too, given a declared array (#8796).</item>
    /// <item>An `As` clause naming the array's own type is accepted; another is VB6's compile error "Can't change data types
    /// of array elements" on a declared array, and 13 on a Variant holding one (`Variant()` As Long, `Long()` As Integer).</item>
    /// </list>
    /// </summary>
    private async Task<bool> TryPreserve(VB6Parser.RedimStmtContext context, Vb6Value value, List<(int, int)> dimensions,
        bool changesElementType, bool asVariant)
    {
        if (value.Value is not VBArray kept)
            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        if (changesElementType)
        {
            if (asVariant)
                throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
            throw new VBCompileErrorException("Can't change data types of array elements");
        }
        if (!kept.IsDefined)
            return false;

        var rank = kept.Rank;
        if (dimensions.Count != rank)
            throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
        for (var d = 0; d < rank - 1; d++)
            if (dimensions[d] != (kept.LowerBound(d + 1), kept.UpperBound(d + 1)))
                throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
        var (lower, upper) = dimensions[^1];
        if (lower != kept.LowerBound(rank) && !asVariant || upper < lower)
            throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);

        List<Vb6Value> dropped;
        try
        {
            dropped = kept.Preserve(lower, upper);
        }
        catch (VBRunTimeException e) when (e.Error.ErrNo == VBStandardError.OutOfMemory.ErrNo)
        {
            throw new VBRunTimeException(context, VBStandardError.OutOfMemory);
        }
        foreach (var element in dropped)
            await interpreter.ReleaseRef(element);
        return true;
    }

    public override async Task<ControlFlow> VisitVariableStmt(VB6Parser.VariableStmtContext context)
    {
        // `Dim`, `Private`, and `Public` module/local declarations all allocate the same way (visibility isn't
        // tracked). Class fields are usually declared `Private`/`Public`. A procedure's `Static` was declared at entry
        // with the rest; outside a procedure it does not compile (measured, #1491).
        foreach (var subStmt in context.variableListStmt().variableSubStmt())
        {
            if (subStmt.WITHEVENTS() != null)
            {
                // Re-seed the field per instance; Set registers the sink recorded by PrePass.
                var name = subStmt.ambiguousIdentifier().CachedText();
                interpreter.ExecutionContext.AllocVariable(currentEnv, name, Vb6Value.Nothing);
                var view = interpreter.DeclaredReceiverView(subStmt.asTypeClause()?.type()?.GetText());
                interpreter.ExecutionContext.SetReceiverReadView(currentEnv, name, view);
                if (currentEnv.TryGetOwnVariableLocation(name, out var slot))
                {
                    // Only what it's declared as goes in, as into any variable: 13 for a class, a form or a control of another kind.
                    // And a procedure given it ByRef gets a copy, so it can't change what this one listens to (both measured, #8018).
                    if (view is not null)
                        interpreter.ExecutionContext.State.DeclareClass(slot, view);
                    interpreter.ExecutionContext.State.MarkValue(slot);
                }
            }
            else if (context.DIM() != null || context.visibility() != null || Statics is not null)
                await DeclareLocal(subStmt);
            else
                throw new VBCompileErrorException("Invalid outside procedure");
        }

        return default;
    }

    private string? ArrayEnumName(VB6Parser.AsTypeClauseContext? clause)
    {
        if (clause?.type()?.complexType() is not { } element || clause.NEW() != null || clause.fieldLength() != null)
            return null;
        var (qualifier, name) = SplitTypeName(element.GetText());
        var enumName = ResolveDeclaredEnumName(qualifier, name);
        // ReDim and Dim both resolve a Type before allocating enum elements.
        return enumName is not null && !interpreter.TryResolveType(name, currentModule, qualifier, out _) ? enumName : null;
    }

    private bool IsDeclaredEnumType(string? qualifier, string typeName) =>
        ResolveDeclaredEnumName(qualifier, typeName) is not null;

    private string? ResolveDeclaredEnumName(string? qualifier, string typeName)
    {
        if (qualifier is null && interpreter.TryResolveEnum(typeName, currentModule, out _))
            return typeName;
        // An IN-BOX enum is a type too: `Dim x As VbMsgBoxResult`, and — unlike a user enum,
        // where a module-qualified type name is illegal — the LIBRARY may qualify it:
        // `Dim x As VBA.VbMsgBoxResult` is measured legal. A constant MODULE is not a type,
        // which is why this asks for an enum specifically: `Dim x As Constants` is illegal in
        // VB6 ("Automation type not supported"), and falls through to the throw below.
        if (BasicInterpreter.TryResolveInBoxEnum(qualifier, typeName, out var container))
            return $"{container.Library}.{container.Name}";
        // A referenced control library's enum is a type as well (#1082): `Dim s As ScrollingConstants`, and
        // `As MSComctlLib.ScrollingConstants`. Without this the first was an object of a referenced library's
        // type, Nothing, where VB6's is a Long.
        foreach (var library in interpreter.BuiltIns.ControlLibraries)
            if ((qualifier is null || library.Name.Equals(qualifier, StringComparison.OrdinalIgnoreCase))
                && library.ContainerName(typeName) is { } name)
                return $"{library.Name}.{name}";
        return null;
    }

    /// <summary>
    /// Allocate one declared variable. Called from the Dim statement itself for module-level and
    /// field-initialiser executors, and from <see cref="HoistDeclaredLocals"/> at procedure entry for a
    /// procedure body — where VB6 says the local already exists.
    ///
    /// Idempotent per activation via <c>declaredLocals</c>, which is what lets a hoisted local make the Dim
    /// statement a no-op when execution reaches it, and what already made a Dim inside a loop allocate once.
    /// </summary>
    private async Task DeclareLocal(VB6Parser.VariableSubStmtContext subStmt)
    {
        {
            {
                // `Dim s$` is `Dim s As String`, below; with an As clause as well it is VB6's compile error (measured, #742).
                if (subStmt.typeHint() != null && subStmt.asTypeClause() != null)
                    throw new VBCompileErrorException("Expected: end of statement");
                // A Dim allocates its local exactly once per activation; a re-executed Dim (inside a loop) keeps the
                // existing value. The first Dim rebinds the name to a fresh slot, so it still shadows a module var.
                if (!declaredLocals.Add(subStmt.ambiguousIdentifier().CachedText()))
                    return;
                // A Static local is made at its procedure's first call, and every later call binds the name to that
                // same slot, which the call does not release (#1491).
                var keep = Statics is not null && StaticLocals.Declares(subStmt) ? Statics : null;
                if (keep is not null && keep.TryGet(subStmt, out var kept))
                {
                    currentEnv.DefineVariable(subStmt.ambiguousIdentifier().CachedText(), kept);
                    return;
                }
                bool isArray = false;
                List<(int, int)>? dimensions = null;
                if (subStmt.LPAREN() != null && subStmt.RPAREN() != null) // array
                {
                    isArray = true;
                    if (ownedSlots == null && subStmt.subscripts() is { } bounds)
                        await ModuleLevelBounds.Check(interpreter, currentModule, currentEnv, bounds, subStmt);
                    dimensions = await ExtractDimensions(subStmt.subscripts());
                    // A dimension whose upper bound is below its lower is "Range has no values", at module and procedure
                    // level, from a literal or a Const (measured: `Dim d(-1)`, `Dim d(1 To N)` with N 0, `Dim d(5, 2 To 1)`).
                    // It built an array with no elements, so UBound read -1 and loops ran no passes.
                    if (dimensions?.Exists(d => d.Item2 < d.Item1) == true)
                        throw new VBCompileErrorException("Range has no values");
                }

                var asType = subStmt.asTypeClause();
                Vb6Value value;
                // The class or interface name a class-typed Dim was declared with, kept because an object slot
                // has nothing to coerce and the NAME is the whole of its declared type (see ExecutionState).
                string? declaredClass = null;
                string? receiverView = null;
                // `Dim o As New C1`, `Dim c As New Collection`: Nothing until its first use makes the object (#435).
                string? autoNew = asType?.NEW() != null ? AutoNewClass(asType) : null;
                if (BaseTypeMapper.VbaType(asType?.type()?.GetText(), interpreter.VbaBitness) is { } wide)
                {
                    var wideType = isArray ? new Vb6Value.ValueType(wide, true) : wide;
                    value = dimensions is null ? new Vb6Value(wideType) : new Vb6Value(wideType, dimensions);
                }
                else if (isArray && asType?.type()?.complexType() is { } arrayElement

                    && SplitTypeName(arrayElement.GetText()) is var arrayName
                    && interpreter.TryResolveType(arrayName.Name, currentModule, arrayName.Qualifier, out var arrayDef))
                {
                    await interpreter.EnsureTypeBounds(arrayDef);
                    await ResolveOwnTypeBoundsAhead(arrayDef, subStmt);
                    value = interpreter.NewUdtArray(arrayDef, dimensions, dimensions is null);
                }
                else if (autoNew is not null)
                {
                    value = Vb6Value.Nothing;
                    declaredClass = autoNew;
                }
                else if (isArray && ArrayEnumName(asType) is { } enumName)
                {
                    // An enum array has Long elements, including after ReDim without an As clause (measured, #6400).
                    var arrayType = new Vb6Value.ValueType(Vb6Value.ValueType.Long, true);
                    value = dimensions != null ? new Vb6Value(arrayType, dimensions) : new Vb6Value(arrayType);
                    var array = (VBArray)value.Value!;
                    array.DeclaredEnum = enumName;
                    if (dimensions != null) array.IsDynamic = false;
                }
                else if (asType?.type()?.complexType() is { } ct && (!isArray || ObjectArrayClass(asType) is not null) && asType.NEW() == null && asType.fieldLength() == null)
                {
                    // `Dim e As Employee` — a fresh UDT instance; `Dim x As MyEnum` — a Long; `Dim c As Clock`
                    // (a class) — Nothing (a null object reference, so `c Is Nothing` is True until Set).
                    // A type name may be QUALIFIED, and the two kinds differ — measured. `Module2.Point`
                    // names a UDT in that module and overrides any local one; `Module2.MyEnum` is not a
                    // type name at all, because an Enum's identity is project-scoped rather than
                    // module-scoped. The project name qualifies both.
                    var typeText = ct.GetText();
                    var (qualifier, typeName) = SplitTypeName(typeText);
                    if (interpreter.TryResolveType(typeName, currentModule, qualifier, out _))
                    {
                        // The type is resolved while allocating instance storage, never by the pre-pass (#3350).
                        if (ownedSlots is null && currentModule.PrePass.ObjectModule
                            && subStmt.Parent?.Parent is VB6Parser.VariableStmtContext declaration
                            && declaration.visibility()?.PUBLIC() != null)
                            throw new VBCompileErrorException(PrePass.PublicMemberOfObjectModule);
                        if (interpreter.TryResolveType(typeName, currentModule, qualifier, out var udtDef))
                        {
                            await interpreter.EnsureTypeBounds(udtDef);
                            await ResolveOwnTypeBoundsAhead(udtDef, subStmt);
                        }
                        value = Vb6Value.NewUdt(interpreter.NewUdt(typeName, qualifier: qualifier, from: currentModule));
                    }
                    else if (IsDeclaredEnumType(qualifier, typeName))
                        value = new Vb6Value(0L);
                    else if (interpreter.ProjectClassFor(typeName) is { } classMod
                        && (qualifier is null || interpreter.ControlClassFor(typeText) is null))   // `MSComctlLib.Slider` is the library's
                    {
                        value = Vb6Value.Nothing;
                        declaredClass = classMod.Name;   // the module's own casing, not the Dim's
                    }
                    else if (ExpressionExecutor.IsCollectionType(typeText))
                    {
                        value = Vb6Value.Nothing;
                        declaredClass = "Collection";
                    }
                    else if (qualifier is null && typeName.Equals("ErrObject", StringComparison.OrdinalIgnoreCase))
                    {
                        value = Vb6Value.Nothing;
                        declaredClass = "ErrObject";
                    }
                    else if (!isArray && interpreter.ControlClassFor(typeText) is { } controlClass)
                    {
                        value = Vb6Value.Nothing;
                        declaredClass = controlClass;
                    }
                    else if (!isArray && MissingStdoleVariableType(subStmt, typeText))
                        throw new VBCompileErrorException("User-defined type not defined: " + typeName);
                    else if (interpreter.IsObjectTypeWithoutClass(qualifier, typeName, out var aliasScalar))
                    {
                        // An object of a type the interpreter has no class for: VB's own (`As Form`, `As Control`,
                        // `As TextBox`, `As StdFont`), a form of the project, or a referenced library's (#822). The
                        // slot holds Nothing until it is Set, whatever the type, so knowing it is a type is enough.
                        // A stdole alias for a scalar (`As OLE_COLOR`) is that scalar.
                        value = aliasScalar is { } scalar ? new Vb6Value(scalar) : Vb6Value.Nothing;
                        // Measured scalar Set constraints (#1563), bare or VB-qualified. A project's form name keeps its
                        // existing view; As Control records its late-binding view (#4737) and scalar store constraint (#4864).
                        if (!isArray && aliasScalar is null
                            && (qualifier is null || qualifier.Equals("VB", StringComparison.OrdinalIgnoreCase))
                            && (ControlObjectType.IsIntrinsic(typeName) || typeName.Equals("Form", StringComparison.OrdinalIgnoreCase)))
                            declaredClass = typeName;
                        else if (!isArray && qualifier is null && interpreter.Modules.TryGet(typeName, out var form)
                            && form.Kind == InterpreterModuleKind.Form)
                            declaredClass = form.Name;
                        else if (typeName.Equals("Control", StringComparison.OrdinalIgnoreCase)
                            && (qualifier is null || qualifier.Equals("VB", StringComparison.OrdinalIgnoreCase)))
                            declaredClass = "Control";
                    }
                    else
                        throw new VBCompileErrorException("User-defined type not defined: " + typeName);
                }
                else if (asType?.NEW() == null && asType?.type()?.baseType() is { } objectType
                         && (objectType.OBJECT() != null || objectType.COLLECTION() != null))
                {
                    // `Dim o As Object`, `Dim c As Collection`: an object slot, Nothing until Set (#822 review). A Collection's
                    // records its type, so it refuses a class instance (13, measured, #1471).
                    value = Vb6Value.Nothing;
                    declaredClass = objectType.COLLECTION() != null ? "Collection" : isArray ? null : "Object";
                }
                else
                {
                    // With no As clause the type is the type character's, `Dim n%` an Integer (measured, #742), or else the
                    // DefType's for the name's letter, if one covers it (measured, #169). DefObj's is an Object slot, Nothing
                    // until Set, as `As Object` makes.
                    var defaultType = subStmt.typeHint() is { } hint ? BaseTypeMapper.Map(hint)
                        : asType is null ? currentModule.PrePass.DefaultTypeOf(subStmt.ambiguousIdentifier().CachedText()) : null;
                    if (isArray && defaultType == Vb6Value.ValueType.Object)
                        throw new NotImplementedException("An array of objects is not implemented (#1482)");
                    if (defaultType == Vb6Value.ValueType.Object)
                        receiverView = "Object";
                    var type = defaultType is not null
                        ? (isArray ? new Vb6Value.ValueType(defaultType, true) : defaultType)
                        : ExtractType(asType, isArray, interpreter.VbaBitness);
                    value = dimensions != null ? new Vb6Value(type, dimensions) : new Vb6Value(type);
                    if (dimensions != null && value.Value is VBArray fixedArr) fixedArr.IsDynamic = false;   // `Dim a(N)` = fixed
                    if (value.Value is VBArray controls)
                        controls.DeclaredControlView = ControlArrayElementView(asType);
                }

                int? fixedWidth = null;
                if (asType?.fieldLength() is { } length)
                {
                    fixedWidth = FixedLengthString.Width(length, currentEnv, interpreter.ExecutionContext.State);
                    value = isArray ? value.WithArray(FixedLengthString.Array(fixedWidth.Value, dimensions))
                        : FixedLengthString.Initial(fixedWidth.Value);
                    if (value.Value is VBArray fixedStrings && ownedSlots is not null && keep is null && dimensions is not null)
                        fixedStrings.IsLocalFixedStringArray = true;
                }

                // Object elements start as Nothing and keep the scalar declaration's constraint (measured, #1482).
                if (isArray && value.Type == Vb6Value.ValueType.Object)
                {
                    var arrayType = new Vb6Value.ValueType(value.Type, true);
                    value = dimensions != null ? new Vb6Value(arrayType, dimensions) : new Vb6Value(arrayType);
                    ((VBArray)value.Value!).DeclaredClass = declaredClass;
                    ((VBArray)value.Value!).AutoNew = autoNew is null ? null : new AutoNew(autoNew, subStmt.ambiguousIdentifier().CachedText());
                    declaredClass = null;
                    if (dimensions != null) ((VBArray)value.Value!).IsDynamic = false;
                }

                var localName = subStmt.ambiguousIdentifier().CachedText();
                // Record the DECLARED type, so later assignments coerce to it instead of replacing it. Only
                // for a coercible scalar: an array, an object, a UDT and a Variant all take their value
                // wholesale, and `Dim v` / `Dim v As Variant` must stay exactly as untyped as they read.
                var declared = VbNumeric.IsDeclarableScalar(value.Type) ? value.Type : null;
                interpreter.ExecutionContext.AllocVariable(currentEnv, localName, value, declared, declaredClass);
                interpreter.ExecutionContext.SetReceiverReadView(currentEnv, localName, receiverView);
                if (!isArray && fixedWidth is { } widthToKeep && currentEnv.TryGetOwnVariableLocation(localName, out var stringLoc))
                    interpreter.ExecutionContext.State.MarkFixedString(stringLoc, widthToKeep);
                if (!isArray && autoNew is not null && currentEnv.TryGetOwnVariableLocation(localName, out var autoNewLoc))
                    interpreter.ExecutionContext.State.MarkAutoNew(autoNewLoc, autoNew, localName);
                if (isArray && currentEnv.TryGetVariableLocation(localName, out var arrayLoc))
                {
                    interpreter.ExecutionContext.State.MarkDeclaredArray(arrayLoc);
                    if (dimensions != null)
                        interpreter.ExecutionContext.State.MarkFixedArray(arrayLoc);
                }
                else if (!isArray && declaredClass is null && value.Type == Vb6Value.ValueType.EmptyVariant
                         && (asType is null || asType.type()?.complexType() is null)
                         && currentEnv.TryGetVariableLocation(localName, out var variantLoc))
                    interpreter.ExecutionContext.State.MarkVariant(variantLoc);
                // Track this local so RunProcedure releases its reference (fires Class_Terminate) at scope-exit,
                // in declaration order. Every Dim slot is tracked (a Variant can later hold an object via Set);
                // ReleaseRef no-ops non-objects. Only proc-body executors have ownedSlots (module/field-init = null).
                // A Static's slot is kept instead, for the next call.
                if (keep is not null && currentEnv.TryGetOwnVariableLocation(localName, out var staticLoc))
                {
                    keep.Add(subStmt, staticLoc);
                    currentEnv.AllocatedSlots?.Remove(staticLoc);
                }
                else if (ownedSlots != null && currentEnv.TryGetVariableLocation(localName, out var localLoc))
                    ownedSlots.Add(localLoc);
            }
        }
    }

    private bool MissingStdoleVariableType(VB6Parser.VariableSubStmtContext subStmt, string typeText) =>
        interpreter.MissingStdoleType(typeText)
            && subStmt.Parent?.Parent is VB6Parser.VariableStmtContext declaration
            && (declaration.DIM() != null || declaration.visibility()?.PRIVATE() != null || declaration.visibility()?.PUBLIC() != null);

    /// <summary>
    /// What a declaration <c>As New</c> makes: a class or form's name, or "Collection" (#435, #4640). VB6 refuses the rest before the program
    /// runs, as measured: a scalar, a Variant or Object is "Syntax error", and a UDT or an Enum "Invalid use of New
    /// keyword".
    /// </summary>
    private string AutoNewClass(VB6Parser.AsTypeClauseContext asType)
    {
        if (asType.type()?.baseType() is { } baseType)
            return baseType.COLLECTION() != null ? "Collection"
                : throw new VBCompileErrorException("Syntax error");
        var typeText = asType.type()?.complexType()?.GetText() ?? throw new VBCompileErrorException("Syntax error");
        var (qualifier, typeName) = SplitTypeName(typeText);
        string made;
        if (ExpressionExecutor.IsCollectionType(typeText))
            made = "Collection";
        else if (qualifier is not null && interpreter.LibraryClassFor(typeText) is not null)
            made = typeText;
        else if (interpreter.Modules.TryGet(typeName, out var classMod) && classMod.Kind is InterpreterModuleKind.Class or InterpreterModuleKind.Form)
            made = classMod.Name;
        else if (interpreter.IsStandaloneFont(typeText))
            made = typeText;
        else if (qualifier is null && typeName.Equals("PropertyBag", StringComparison.OrdinalIgnoreCase))
            made = "PropertyBag";
        else if (interpreter.TryResolveType(typeName, currentModule, qualifier, out _)
                 || (qualifier is null && interpreter.TryResolveEnum(typeName, currentModule, out _)))
            throw new VBCompileErrorException("Invalid use of New keyword");
        else if (qualifier is null && interpreter.LibraryClassFor(typeName) is not null)
            made = typeName;
        else if (VB6InBoxTypes.TryResolve(qualifier, typeName, out _)
                 || qualifier is null && interpreter.ProjectFormNames.Contains(typeName))
            throw new NotImplementedException($"As New {typeText} is not implemented: New makes a class's object or a Collection here (#7121)");
        else if (interpreter.MayBeFromUnreadLibrary(qualifier))
            made = qualifier is null ? typeName : qualifier + "." + typeName;
        else
            throw new VBCompileErrorException("User-defined type not defined: " + typeName);
        return made;
    }

    /// <summary>
    /// Allocate every local a procedure declares, before its body runs — because in VB6 a Dim is a
    /// declaration, not an executable statement. Declaration order, which is also the order scope-exit
    /// releases them in; previously that was EXECUTION order, so a Dim in an untaken branch was released
    /// never and one in a loop was ordered by when it first ran.
    /// </summary>
    internal async Task HoistDeclaredLocals(ProcedureInfo proc)
    {
        var line = 0;
        try
        {
            foreach (var constant in proc.DeclaredConsts)
            {
                line = constant.Start.Line;
                ModuleLevelBounds.CheckProcedure(currentModule, proc, constant.valueStmt(), constant.Start.TokenIndex, inConst: true);
            }
            foreach (var local in proc.DeclaredLocals)
            {
                line = local.Start.Line;
                if (local.subscripts() is { } bounds)
                    ModuleLevelBounds.CheckProcedure(currentModule, proc, bounds, local.Start.TokenIndex, inConst: false);
            }
            // Consts first, in declaration order, because a Dim's bounds may name one (measured: `Const P = 2.5` then
            // `Dim a(P)` is a(0 To 2)).
            foreach (var constSub in proc.DeclaredConsts)
            {
                line = constSub.Start.Line;
                await DeclareLocalConst(constSub);
            }
            foreach (var subStmt in proc.DeclaredLocals)
            {
                line = subStmt.Start.Line;
                await DeclareLocal(subStmt);
            }
        }
        catch (Exception ex) when (ErrorPlace.NoteDeclaration(ex, currentModule.Name, line, PlaceProcedure))
        {
            throw;
        }
    }

    /// <summary>
    /// A procedure's own Const, once per activation. It shadows a module variable or Const it shares a name with,
    /// in any case: measured, <c>Const LIMIT = 10</c> in a Sub reads 10 there and leaves the module's
    /// <c>Limit</c> at 1, and the same holds over a module Const. Updating whatever slot the name found wrote
    /// through the procedure's copy of the module scope into the module's slot, so the value outlived the call
    /// (#819).
    /// </summary>
    private async Task DeclareLocalConst(VB6Parser.ConstSubStmtContext sub)
    {
        var name = sub.ambiguousIdentifier().CachedText();
        if (!declaredLocals.Add(name))
            return;
        localConsts.Add(name);
        var value = AsDeclared(sub, await expressionExecutor.EvaluateValueFast(sub.valueStmt()));
        interpreter.ExecutionContext.AllocVariable(currentEnv, name, value);
        if (currentEnv.TryGetVariableLocation(name, out var slot))
        {
            interpreter.ExecutionContext.State.MarkConstant(slot);
            if (PrePass.IsVariantConst(sub))
                interpreter.ExecutionContext.State.MarkVariant(slot);
            ownedSlots?.Add(slot);
        }
    }

    /// <summary>
    /// A Const's value as its <c>As</c> type holds it, at module and procedure level alike: converted as a store into a
    /// variable of that type converts it (CoerceOnStore), and VB6's compile error where that conversion fails. Measured
    /// with <c>/make</c>: <c>As Integer = 2.5</c> is 2, <c>As Long = 3.5</c> 4, <c>As String = 5</c> "5", <c>As Date = 1</c>
    /// 31/12/1899, <c>As Currency = 1.23456</c> 1.2346, <c>As Integer = True</c> -1, <c>As Integer = "5"</c> 5; and
    /// <c>As Byte = 300</c>, <c>As Byte = -1</c>, <c>As Integer = 32768</c>, a Currency or a Date beyond its range are
    /// "Overflow", and <c>As Integer = "x"</c> "Type mismatch". <c>As Variant</c> keeps the value as it is (2.5, a Double).
    /// It stored the value as the initialiser gave it, whatever the As clause said.
    /// <para>
    /// A type character on the name is that As clause, with the same conversions and the same errors (measured, #1614):
    /// <c>Const K% = 2.5</c> is the Integer 2, <c>Const K$ = 5</c> the String "5", and <c>Const K% = 40000</c> "Overflow".
    /// Both together, <c>Const K% As Integer = 1</c>, does not compile: "Expected: =".
    /// </para>
    /// </summary>
    private Vb6Value AsDeclared(VB6Parser.ConstSubStmtContext sub, Vb6Value value)
    {
        Vb6Value.ValueType type;
        if (sub.typeHint() is { } hint)
        {
            if (sub.asTypeClause() != null)
                throw new VBCompileErrorException("Expected: =");
            type = BaseTypeMapper.Map(hint);
        }
        else if (sub.asTypeClause() is { } asType)
        {
            if ((BaseTypeMapper.VbaType(asType.type()?.GetText(), interpreter.VbaBitness)
                ?? BaseTypeMapper.Map(asType.type()?.baseType())) is not { } declared || asType.fieldLength() != null)
                throw new NotImplementedException(
                    $"Const {sub.ambiguousIdentifier().CachedText()} As {asType.type()?.GetText()} is not supported.");
            type = declared;
        }
        else
            return value;
        if (type == Vb6Value.ValueType.EmptyVariant)
            return value;
        try
        {
            return VbNumeric.CoerceOnStore(value, type, sub);
        }
        catch (VBRunTimeException ex) when (ex.Error.ErrNo == VBStandardError.Overflow.ErrNo)
        {
            throw new VBCompileErrorException("Overflow");
        }
        catch (VBRunTimeException ex) when (ex.Error.ErrNo == VBStandardError.TypeMismatch.ErrNo)
        {
            throw new VBCompileErrorException("Type mismatch");
        }
        // Measured: `Const C As Integer = Null`, `As String = Null` and a procedure's `Const P As Integer = Null` do not
        // compile; `As Variant = Null` and an untyped `Const C = Null` are Null.
        catch (VBRunTimeException ex) when (ex.Error.ErrNo == VBStandardError.InvalidUseOfNull.ErrNo)
        {
            throw new VBCompileErrorException("Invalid use of Null");
        }
    }

    private static int ArrayBound(Vb6Value value) => value.Type == Vb6Value.ValueType.LongLong
        ? throw new NotImplementedException("A LongLong array bound is unmeasured (#1548)") : Subscript(value);

    private async Task ResolveOwnTypeBoundsAhead(UdtTypeDef def, VB6Parser.VariableSubStmtContext variable, int depth = 0)
    {
        if (depth > 64 || (!def.IsPrivate && currentModule.Kind != InterpreterModuleKind.Standard)
            || !currentModule.PrePass.Types.Values.Contains(def))
            return;
        // A Type in one of its fields may be waiting too (measured, #8021).
        foreach (var field in def.Fields)
            if (interpreter.ResolveFieldType(def, field).NestedType is { } nested)
                await ResolveOwnTypeBoundsAhead(nested, variable, depth + 1);
        if (!def.Fields.Any(f => f.BoundSyntax != null && f.ResolvedBounds is null))
            return;
        var type = currentModule.PrePass.DeclarationItems.OfType<VB6Parser.TypeStmtContext>()
            .First(t => currentModule.PrePass.Types[t.ambiguousIdentifier().CachedText()] == def);
        // Only intervening Consts run ahead (#4734). Re-running an earlier one can re-enter another module's walk.
        foreach (var block in currentModule.PrePass.DeclarationItems.OfType<VB6Parser.BlockContext>())
            foreach (var statement in block.blockStmt())
                if (statement.constStmt() is { } constant
                    && constant.Start.TokenIndex > variable.Start.TokenIndex
                    && constant.Start.TokenIndex < type.Start.TokenIndex
                    && !ConstantsEvaluatedAhead.Contains(constant))
                {
                    await VisitConstStmt(constant);
                    ConstantsEvaluatedAhead.Add(constant);
                }
        await ResolveTypeBounds(type);
    }

    internal async Task ResolveEnumValues(VB6Parser.EnumerationStmtContext enumeration)
    {
        var name = enumeration.ambiguousIdentifier().CachedText();
        if (!currentModule.PrePass.DeferredEnums.TryGetValue(name, out var deferred)) return;
        var members = enumeration.enumerationStmt_Constant();
        var values = currentModule.PrePass.Enums[name];
        long next = deferred.First == 0 ? 0
            : values[PrePass.EnumMemberName(members[deferred.First - 1].ambiguousIdentifier().CachedText())] + 1;
        for (var i = deferred.First; i < members.Length; i++)
        {
            var member = members[i];
            var spelling = member.ambiguousIdentifier().CachedText();
            var memberName = PrePass.EnumMemberName(spelling);
            Vb6Value value;
            if (member.valueStmt() is { } expression)
            {
                try
                {
                    await ModuleLevelBounds.CheckEnumMember(interpreter, currentModule, currentEnv, member);
                }
                catch (VBCompileErrorException ex) when (ex.Message.Contains("Constant expression required"))
                {
                    throw new VBCompileErrorException($"Constant expression required (Enum {name}, member '{spelling}': '{expression.GetText().Trim()}')");
                }
                value = VB6BuiltIns.NarrowNum(await expressionExecutor.EvaluateValueFast(expression), Vb6Value.ValueType.Long);
            }
            else value = new Vb6Value(next);
            var number = Convert.ToInt64(value.Value);
            values[memberName] = number;
            interpreter.ExecutionContext.TryUpdateVariable(currentEnv, memberName, value, fillingConstant: true);
            next = number + 1;
        }
        currentModule.PrePass.DeferredEnums.Remove(name);
    }

    internal async Task ResolveTypeBounds(VB6Parser.TypeStmtContext type)
    {
        var def = currentModule.PrePass.Types[type.ambiguousIdentifier().CachedText()];
        foreach (var field in def.Fields)
        {
            if (field.BoundSyntax is not { } syntax || field.ResolvedBounds != null)
                continue;
            await ModuleLevelBounds.CheckTypeField(interpreter, currentModule, currentEnv, syntax, type, field.Name);
            var bounds = (await ExtractDimensions(syntax))!;
            if (bounds.Any(b => b.Item2 < b.Item1))
                throw new VBCompileErrorException("Range has no values");
            field.ResolvedBounds = bounds;
        }
    }

    private async Task<List<(int, int)>?> ExtractDimensions(VB6Parser.SubscriptsContext? subscripts)
    {
        List<(int, int)>? dimensions = null;
        if (subscripts != null)
        {
            dimensions = new List<(int, int)>();
            int arrayLowerBound;
            int arrayUpperBound;
            foreach (var dimension in subscripts.subscript())
            {
                var size = dimension.valueStmt();
                if (size.Length == 2)
                {
                    arrayLowerBound = ArrayBound(await expressionExecutor.EvaluateValueFast(size[0]));
                    arrayUpperBound = ArrayBound(await expressionExecutor.EvaluateValueFast(size[1]));
                }
                else if (size.Length == 1)
                {
                    arrayLowerBound = currentModule.PrePass.ArrayBase;   // Option Base is per-module
                    arrayUpperBound = ArrayBound(await expressionExecutor.EvaluateValueFast(size[0]));
                }
                else
                    throw new VBCompileErrorException("Either specify upper bound or lower and upper bound");
                dimensions.Add((arrayLowerBound, arrayUpperBound));
            }
        }

        return dimensions;
    }

    public override Task<ControlFlow> VisitWhileWendStmt(VB6Parser.WhileWendStmtContext context) =>
        RunWhile(context, ResumedBlock(context) is not null);

    private async Task<ControlFlow> RunWhile(VB6Parser.WhileWendStmtContext context, bool atBody)
    {
        // While…Wend is a pre-tested loop. VB6 has no `Exit While`/`Continue While`, so any non-Nothing
        // control flow (Exit Sub/Function/Property) propagates straight out. The body is one optional block, as a
        // Do loop's is; it was `block*`, which split `k.Bump` into a call of k and a With member call (#882).
        Func<Task<ControlFlow>> enterBody = () => RunWhile(context, atBody: true);
        while (true)
        {
            // A condition that raised under Resume Next runs the body, and is asked again next time round.
            if (!atBody && await ConditionMet(context.valueStmt(), context, enterBody) is false)
                return ControlFlow.Nothing;

            atBody = false;
            if (context.block() is { } block)
            {
                var result = await Visit(block);
                if (result != ControlFlow.Nothing)
                    return result;
            }
            await LoopGate(context, context.block(), context.WEND());
            await LineGate(context.Start);   // where it asks again
        }
    }

    public override async Task<ControlFlow> VisitWidthStmt(VB6Parser.WidthStmtContext context)
    {
        if (context.fileNumber().valueStmt() is not VB6Parser.VsFileNumberContext)
            throw new NotImplementedException("Width without a file number is not implemented");
        var number = await FileNumber(context.fileNumber());
        var value = await expressionExecutor.EvaluateValueFast(context.valueStmt());
        var width = Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, context).Value);
        interpreter.BuiltIns.Files.SetWidth(number, width);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitWithStmt(VB6Parser.WithStmtContext context)
    {
        if (context.NEW() == null)
            return await RunWith(context);
        // Its own frame: the object goes at End With (#4599, #7121), and the statements of a single-line If share one.
        stmtFrames.Push(new List<Vb6Value>());
        try
        {
            return await RunWith(context);
        }
        finally
        {
            await interpreter.FlushFrame(stmtFrames.Pop());
        }
    }

    private async Task<ControlFlow> RunWith(VB6Parser.WithStmtContext context)
    {
        // Push the target so leading-dot members resolve against it, pop in finally.
        Vb6Value target;
        IReadOnlyList<VBArray> held = [];
        Func<Vb6Value>? variant = null;
        try
        {
            // The With New lifetime of MDI forms and children is still unmeasured (#7121).
            if (context.NEW() != null
                && context.implicitCallStmt_InStmt().iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier()?.GetText() is { } newName
                && interpreter.Modules.TryGet(newName, out var newDef) && newDef.Kind == InterpreterModuleKind.Form
                && (newDef.IsMdiForm || interpreter.Forms?.IsMdiChild(newDef) == true))
                throw new NotImplementedException($"With New {newName} is not implemented: its MDI lifetime is unmeasured (#7121)");
            if (context.NEW() != null)
                target = await expressionExecutor.CreateNewObject(context.implicitCallStmt_InStmt(), context);
            else
                (target, held, variant) = await expressionExecutor.EvaluateWithTarget(context.implicitCallStmt_InStmt());
            target.RefuseOddBytes("With");
            if (target.Value is DebugProxy)
                throw new VBCompileErrorException("Syntax error");
        }
        catch (VBRunTimeException ex) when (ResumesNext)
        {
            // Resume Next goes on into the body with no object, so every leading-dot member raises 91 (measured, #839).
            CaptureError(ex);
            target = Vb6Value.Nothing;
            held = [];
        }
        // With holds its object to the end. An item's Tag goes by that once the item has left its control (#8913).
        if (target.Value is ITagged)
        {
            interpreter.AddRef(target);
            stmtFrames.Peek().Add(target);
        }
        return await RunWithBody(context, target, held, variant);
    }

    private void HoldForWith(VB6Parser.WithStmtContext context, IReadOnlyList<VBArray> arrays)
    {
        LetGoOfWith(context);
        if (arrays.Count == 0) return;
        ByRefArrayLocks.Change(arrays, 1);
        (heldByWith ??= [])[context] = arrays;
    }

    private void LetGoOfWith(VB6Parser.WithStmtContext context)
    {
        if (heldByWith is not null && heldByWith.Remove(context, out var arrays))
            ByRefArrayLocks.Change(arrays, -1);
    }

    /// <summary>The procedure has ended, and with it every With that was jumped out of.</summary>
    internal void LetGoOfWiths()
    {
        if (heldByWith is null) return;
        foreach (var arrays in heldByWith.Values)
            ByRefArrayLocks.Change(arrays, -1);
        heldByWith = null;
    }

    private async Task<ControlFlow> RunWithBody(VB6Parser.WithStmtContext context, Vb6Value target, IReadOnlyList<VBArray> held, Func<Vb6Value>? variant)
    {
        HoldForWith(context, held);
        withTargets.Push(target, variant);
        try
        {
            if (context.block() is { } block)
            {
                var result = await Visit(block);
                if (result != ControlFlow.Nothing)
                    return result;
            }
            await LineGate(context.END_WITH());
        }
        catch (VBRunTimeException ex) when (HasResumeFrames(ex))
        {
            await SuspendConstruct(ex, () => RunWithBody(context, target, held, variant), variant is null ? target : default);
            throw;
        }
        finally
        {
            withTargets.Pop();
        }
        LetGoOfWith(context);
        return ControlFlow.Nothing;
    }

    // The innermost With target for a leading-dot member reference, or Error 91 when there is no active With.
    // `withTargets` is this activation's own stack, so a leading dot in a callee (which never inherits the
    // caller's With) correctly raises Error 91.
    private Vb6Value WithTargetOrError(Antlr4.Runtime.ParserRuleContext context) =>
        withTargets.Count > 0
            ? withTargets.Peek()
            : throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);

    // Navigate a UDT field-write chain (`e.City`, `e.Address.City`), mutating the innermost owned bag in place.
    private async Task SetUdtField(Vb6Value root, VB6Parser.ICS_S_MemberCallContext[] members, Vb6Value value, VB6Parser.LetStmtContext ctx)
    {
        var current = root;
        for (int i = 0; i < members.Length; i++)
        {
            if (current.Value is not VbUdt bag)
                throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch, "Member access on a non-UDT value");
            var member = members[i];
            var fieldName = UdtFieldName(member);
            var found = i == members.Length - 1 && !MemberHasArgs(member)
                ? bag.TryInspect(fieldName, out var field) : bag.TryGet(fieldName, out field);
            if (!found)
                throw new VBRunTimeException(ctx, VBStandardError.MethodOrDataMemberNotFound, fieldName);
            if (MemberHasArgs(member))
            {
                var groups = member.iCS_S_ProcedureOrArrayCall().argsCall();
                if (groups.Length == 0)
                    throw new NotImplementedException("Only a single array index group on a UDT field is implemented (#4925)");
                var target = field;
                for (var group = 0; group < groups.Length; group++)
                {
                    var last = group == groups.Length - 1;
                    if (last && i == members.Length - 1 && bag.IsObjectField(fieldName) && target.Value is not VBArray)
                    {
                        var callArgs = await expressionExecutor.ResolveDefaultIndex(groups[group], target, let: true);
                        if (string.Equals(target.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase))
                        {
                            // The measured single-argument Let reads Item first (#5977).
                            if (target.Value is VbCollection items && callArgs is [{ Name: null, Omitted: false } index])
                                items.Default([index.Value]);
                            if (target.Value is VbCollection or ControlFont)
                                throw new VBRunTimeException(ctx, VBStandardError.ObjectNotACollection);
                            if (target.Value is Control)
                                throw new VBRunTimeException(ctx, VBStandardError.MustSpecifyIndexForObjectArray);
                        }
                        await interpreter.LetDefaultMember(target, callArgs, await ForIndexOf(target, value, ctx), ctx, stmtFrames, expressionExecutor);
                        return;
                    }
                    // `t.v(2)(3) = 6`, where the first index gives an object (#8369).
                    if (last && group > 0 && i == members.Length - 1 && target.Value is VbObject or VbCollection)
                    {
                        await StoreAtIndex(target, await expressionExecutor.ResolveCallArgs(groups[group]), value, isSet: false, copied: false, ctx);
                        return;
                    }
                    if (last && group == 0 && i == members.Length - 1 && bag.IsVariantField(fieldName)
                        && target.Value is VbObject obj
                        && (obj.ClassDef.PrePass.DefaultMember is not { } defaultMember
                            || defaultMember.Kind == PrePass.DefaultMemberKind.Property
                            && obj.ClassDef.PrePass.Properties.GetValueOrDefault(defaultMember.Name)?.Let is not null))
                    {
                        await interpreter.LetDefaultMember(target, await expressionExecutor.ResolveDefaultIndex(groups[group], target, let: true),
                            await ForIndexOf(target, value, ctx), ctx, stmtFrames, expressionExecutor);
                        return;
                    }
                    var args = await expressionExecutor.EvaluateIndexArgs(groups[group]);
                    if (!last || i != members.Length - 1)
                    {
                        target = await expressionExecutor.IndexUdtField(target, args, ctx);
                        continue;
                    }
                    if (target.Value is VBArray array)
                    {
                        var indices = await expressionExecutor.ResolveSubscripts(args);
                        Vb6Value previous;
                        try
                        {
                            previous = array.GetValue(indices);
                        }
                        catch (IndexOutOfRangeException)
                        {
                            throw new VBRunTimeException(ctx, VBStandardError.SubscriptOutOfRange);
                        }
                        if (await LetIntoElementObject(target, array, previous, value, member, ctx))
                            return;
                        if (IsObjectReference(value))
                            value = await LetValue(ctx, evaluated: value);
                        array.SetValue(indices, interpreter.CopyForStore(value));
                        await interpreter.ReleaseRef(previous);
                        return;
                    }
                    if (target.Value is VbCollection && target.HeldAsVariant)
                        throw new VBRunTimeException(ctx, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
                    if (target.HasFixedType)
                    {
                        if (target.Type == Vb6Value.ValueType.Integer || target.Type == Vb6Value.ValueType.String
                            || group == 0 && (target.Type == Vb6Value.ValueType.Long || target.Type == Vb6Value.ValueType.Double
                                || target.Type == Vb6Value.ValueType.Byte || target.Type == Vb6Value.ValueType.Boolean
                                || target.Type == Vb6Value.ValueType.Currency || target.Type == Vb6Value.ValueType.Date
                                || target.Type == Vb6Value.ValueType.Single))
                            throw new VBCompileErrorException("Expected array");
                        throw new NotImplementedException("Arguments on this scalar Type field are unmeasured (#4925)");
                    }
                    if (group == 0 && target.Value is VbUdt && !bag.IsVariantField(fieldName))
                        throw new VBCompileErrorException("Expected array");
                    if (target.Type == Vb6Value.ValueType.EmptyVariant || target.Type == Vb6Value.ValueType.String)
                        throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
                    if (group == 0 && bag.IsVariantField(fieldName))
                    {
                        if (target.Value is ControlFont)
                            throw new VBRunTimeException(ctx, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
                        if (target.Type == Vb6Value.ValueType.Object && target.Value is null)
                            throw new VBRunTimeException(ctx, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
                        if (target.Type == Vb6Value.ValueType.Long || target.Type == Vb6Value.ValueType.Double
                            || target.Type == Vb6Value.ValueType.Boolean || target.Type == Vb6Value.ValueType.Date
                            || target.Type == Vb6Value.ValueType.Null || target.Type == Vb6Value.ValueType.Error
                            || target.Type == Vb6Value.ValueType.Currency || target.Type == Vb6Value.ValueType.Decimal)
                            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
                    }
                    throw new NotImplementedException("Let with arguments on this Type field value is unmeasured (#4925)");
                }
                current = target;
            }
            else if (i == members.Length - 1)
            {
                if (member.iCS_S_ProcedureOrArrayCall() is { } call && ExpressionExecutor.ParenGroups(call) is [null])
                {
                    if (bag.DeclaredTypeOf(fieldName) == Vb6Value.ValueType.Integer)
                        throw new VBCompileErrorException("Expected array");
                    if (bag.IsVariantField(fieldName) && field.Value is VBArray)
                        throw new VBRunTimeException(ctx, VBStandardError.SubscriptOutOfRange);
                }
                // A Variant field takes any value whatever array it holds, as a variable does (measured, #8203).
                if (field.Value is VBArray array && !bag.IsVariantField(fieldName))
                {
                    if (!array.IsDynamic)
                        throw new VBCompileErrorException("Can't assign to array");
                    if (array.IsLocked)
                        throw new VBRunTimeException(ctx, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);
                    // A Type array field takes the same Variant object-array copy as a variable (#7539, D27).
                    if (CanCopyObjectArrayFromVariant(array, value, ctx))
                    {
                        bag.TrySet(fieldName, interpreter.CopyObjectArrayForStore((VBArray)value.Value!, array), ctx);
                        await interpreter.ReleaseRef(field);
                        return;
                    }
                    value = ArrayStore(field.Type, value, ctx, fixedStringWidth: array.FixedStringWidth);
                }
                if (bag.IsObjectField(fieldName))
                {
                    // #3924: Let writes the held control's or StdFont's default, preserving the reference.
                    if (field.Value is ControlFont font)
                    {
                        font.TrySetProperty("Name", value);
                        return;
                    }
                    var seen = field.ViewedAs(bag.DeclaredObjectClassOf(fieldName));
                    if (await LetClassDefault(seen, value, interpreter.ProjectClassFor(seen.DeclaredAs ?? "") is not null, ctx, seen.DeclaredAs)
                        || TryLetIntoObject(seen, value, seen.DeclaredAs, fieldName, ctx))
                        return;
                }
                if (IsObjectReference(value))
                    value = await LetValue(ctx, evaluated: value);
                bag.TrySet(fieldName, field.Value is VBArray && !bag.IsVariantField(fieldName)
                    ? interpreter.CopyDeclaredArrayForStore(value) : interpreter.CopyForStore(value), ctx);
                await interpreter.ReleaseRef(field);
                return;
            }
            else
                current = field;
        }
    }

    private bool IsNothingObjectField(VB6Parser.ImplicitCallStmt_InStmtContext target)
    {
        if (target.iCS_S_MembersCall() is not { } chain || chain.iCS_S_VariableOrProcedureCall() is not { } lead
            || !interpreter.ExecutionContext.TryInspectVariable(currentEnv, lead.GetText(), out var current))
            return false;
        var members = chain.iCS_S_MemberCall();
        for (var i = 0; i < members.Length; i++)
        {
            var name = UdtFieldName(members[i]);
            if (MemberHasArgs(members[i]) || current.Value is not VbUdt bag || !bag.TryInspect(name, out current))
                return false;
            if (i == members.Length - 1)
                return bag.IsObjectField(name) && current.Value is null;
        }
        return false;
    }

    // Inspect only: deciding whether a Let reads an object's default must not evaluate its target twice.
    private bool IsBareUdtArrayField(VB6Parser.ImplicitCallStmt_InStmtContext target)
    {
        if (target.iCS_S_MembersCall() is not { } chain || chain.iCS_S_VariableOrProcedureCall() is not { } lead
            || !interpreter.ExecutionContext.TryInspectVariable(currentEnv, lead.GetText(), out var current))
            return false;
        var variant = false;
        foreach (var member in chain.iCS_S_MemberCall())
        {
            var name = UdtFieldName(member);
            if (MemberHasArgs(member) || current.Value is not VbUdt bag || !bag.TryInspect(name, out current))
                return false;
            variant = bag.IsVariantField(name);
        }
        return current.Value is VBArray && !variant;
    }

    private async Task<UdtFieldRef?> UdtArrayField(VB6Parser.ImplicitCallStmt_InStmtContext target) =>
        await UdtField(target) is { } field && HoldsArray(field) ? field : null;

    // Looked at, not read: a read would make the object of a field declared As New.
    private static bool HoldsArray(UdtFieldRef? field) => field is not null && field.Bag.TryInspect(field.Name, out var value) && value.Value is VBArray;

    private async Task<UdtFieldRef?> UdtField(VB6Parser.ImplicitCallStmt_InStmtContext target)
    {
        if (target.iCS_S_MembersCall() is not { } chain || chain.dictionaryCallStmt() != null
            || chain.iCS_S_MemberCall() is not [.. var prefix, var last] || MemberHasArgs(last))
            return null;
        Vb6Value root;
        if (TryResolveModuleReceiver(chain.iCS_S_VariableOrProcedureCall()?.GetText(), chain.iCS_S_MemberCall(), out var qualifier, out var first))
        {
            // `ReDim Module1.r.D(3)`: the field of what the module's name leads to (#9007).
            if (prefix.Length <= first)
                return null;
            var holder = (Vb6Value)(await expressionExecutor.ResolveQualifiedMemberValue(qualifier, prefix[first..], target))!;
            return holder.Value is VbUdt record ? new UdtFieldRef(record, UdtFieldName(last)) : null;
        }
        if (chain.iCS_S_VariableOrProcedureCall() is { } lead)
            root = await expressionExecutor.EvaluateValueFast(lead);
        else if (chain.iCS_S_ProcedureOrArrayCall() is { } indexed)
            root = (Vb6Value)(await expressionExecutor.EvaluateProcedureOrArrayCall(indexed))!;
        else
            root = WithTargetOrError(target);
        root = await expressionExecutor.ResolveMemberChain(root, prefix, 0, target);
        return root.Value is VbUdt bag ? new UdtFieldRef(bag, UdtFieldName(last)) : null;
    }

    // The field name of a member-call segment (a UDT field access is a bare `.Field`).
    private static string UdtFieldName(VB6Parser.ICS_S_MemberCallContext m)
        => m.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier()?.GetText()
           ?? m.iCS_S_ProcedureOrArrayCall()?.ambiguousIdentifier()?.GetText()
           ?? m.graphicsKeywordName()?.GetText()
           ?? throw new VBCompileErrorException("Malformed UDT field access");

    // True when a member carries an argument list (`.P(i)`). `UdtFieldName` discards the index,
    // so callers must handle it separately. Empty parens `.P()` yield no argsCall (the
    // grammar makes argsCall optional), so this is false — a plain member access.
    private static bool MemberHasArgs(VB6Parser.ICS_S_MemberCallContext m)
        => m.iCS_S_ProcedureOrArrayCall()?.argsCall().Length > 0;

    /// <summary>
    /// <c>Write #</c> (#1521): each value as <see cref="VbWrite"/> writes it, and a comma for every <c>,</c> or <c>;</c>
    /// between them. A list ending in one ends there, with no line break, and the next <c>Write #</c> goes on from it
    /// without another comma. <c>Spc</c> and <c>Tab</c> move as in <c>Print #</c> (all measured).
    /// </summary>
    public override async Task<ControlFlow> VisitWriteStmt(VB6Parser.WriteStmtContext context)
    {
        var files = interpreter.BuiltIns.Files;
        RequireHash(context.fileNumber(), "Write");
        var number = await FileNumber(context.fileNumber());
        files.Column(number);   // 52 or 54 before anything is evaluated
        var target = new FileTarget(files, number);
        var afterSeparator = true;
        foreach (var child in context.outputList()?.children ?? [])
        {
            switch (child)
            {
                case VB6Parser.OutputList_ExpressionContext item:
                    if (!afterSeparator)
                        files.Write(number, ",");
                    if (item.valueStmt() is { } expression)
                    {
                        var value = await expressionExecutor.EvaluateValueFast(expression);
                        if (value.Type == Vb6Value.ValueType.Control && value.Value is not null)
                        {
                            // #5385: Write writes a control's default as String, except for Boolean defaults.
                            value = await ControlMembers.ReadDefaultValue(value, "Write #");
                            if (value.Type != Vb6Value.ValueType.Boolean && value.Type != Vb6Value.ValueType.Control)
                                value = VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, expression);
                        }
                        files.Write(number, VbWrite.ItemText(value));
                    }
                    else
                        await PrintPosition(target, item.SPC() != null, item.argsCall()?.argCall().FirstOrDefault()?.valueStmt());
                    afterSeparator = false;
                    break;
                case ITerminalNode { Symbol.Type: VB6Parser.SEMICOLON or VB6Parser.COMMA }:
                    files.Write(number, ",");
                    afterSeparator = true;
                    break;
            }
        }
        if (context.outputList() is null || !afterSeparator)
            VbPrint.EndLine(target);
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitICS_B_MemberProcedureCall(VB6Parser.ICS_B_MemberProcedureCallContext context)
    {
        // `x.Print` followed by separators alone has its own alternative, with no argument list (#1409).
        var identifier = context.ambiguousIdentifier()?.GetText() ?? context.PRINT().GetText();

        // A namespace-qualified statement call (`Module1.Foo args`, `VBA.MsgBox "x"`) — base is a module/library
        // qualifier, not a value. Object member calls fall through to the value path below.
        if (await TryQualifiedStatementCall(context.implicitCallStmt_InStmt(), identifier, context.argsCall(), context))
            return ControlFlow.Nothing;

        // A leading dot (`.Method args`) has no base — resolve it against the innermost With target.
        var value = context.implicitCallStmt_InStmt() is { } baseExpr
            ? await expressionExecutor.EvaluateValueFast(baseExpr)
            : WithTargetOrError(context);
        if (context.iCS_S_MemberCall() is { } withReceiver)
            value = await expressionExecutor.ResolveMemberChain(value, [withReceiver], 0, context);
        await expressionExecutor.RequireObjectHeld(value, context.argsCall(), context);
        if (value.Value is VbPrinter printer && identifier.Equals("Print", StringComparison.OrdinalIgnoreCase))
        {
            var target = printer.BeginPrint();
            await PrintList(context.argsCall()?.children ?? context.outputList()?.children, target, printed: null);
            printer.EndPrint();
            return ControlFlow.Nothing;
        }

        // `UserControl.Print`, and `Me.Print` in its code. `.Print` in a With UserControl doesn't compile, and `u1.Print` compiles and is 438
        // (measured, #9085).
        if (RuntimeDrawing.IsPrint(identifier) && value.Value is VBUserControl)
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (RuntimeDrawing.IsPrint(identifier) && context.implicitCallStmt_InStmt() is not null
            && (value.Value is VBUserControl.RootObject root ? root.Owner : (value.Value as VbObject)?.UserControlHost) is { } printedOn
            && await PrintOnSurface(printedOn, context.argsCall()?.children ?? context.outputList()?.children))
            return ControlFlow.Nothing;

        // A user class-instance method call (`obj.Method args`) — dispatch into the interpreter on the instance
        // (Me bound, args by-ref-capable). Nothing → Error 91.
        var reference = value;
        value = PlacedUserControlMembers.Resolve(value, identifier, PlacedUserControlMembers.Access.Call);
        if (value.Type == Vb6Value.ValueType.Object)
        {
            if (value.Value is not VbObject vobj)
                throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
            var callName = VbInterface.ResolveMember(value, vobj, identifier);
            PlacedUserControlMembers.RefuseUnexposedMember(value, vobj, currentModule, currentEnv.Instance,
                callName, PlacedUserControlMembers.Access.Call, context);
            if (callName is not null
                && vobj.ClassDef.PrePass.Procedures.TryGetValue(callName, out var method))
            {
                var objCallArgs = await expressionExecutor.ResolveCallArgs(context.argsCall(), parameters: method.Parameters, late: BasicInterpreter.CallsLateBound(value));
                await interpreter.RunProcedure(vobj.ClassDef, method, objCallArgs, vobj.InstanceEnv, value, stmtFrames);
                return ControlFlow.Nothing;
            }
            // Both form classes accept the Print statement through Object despite its absence from VB6.OLB (#6632).
            if (vobj.ClassDef.Kind == InterpreterModuleKind.Form
                && BasicInterpreter.CallsLateBound(value)
                && !identifier.Equals("Print", StringComparison.OrdinalIgnoreCase)
                && !FormMembers.IsMember(vobj, identifier, out _))
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            FormMembers.RefuseEarlyBoundFormOnlyMember(vobj, identifier, value);
            interpreter.NoteMemberAccess(vobj, identifier, currentModule.Name, context.Start.Line);
            // A form's built-in method is its window's: `Me.Hide`, `Form1.Move 0, 0` (#822).
            value = await interpreter.Loading((Form: vobj, Member: identifier), static s => s.Form.BuiltInMembersFor(s.Member)) is { } formWindow
                ? new Vb6Value(formWindow)
                : throw BasicInterpreter.NoSuchMember(value, vobj, identifier, context);
        }

        if (RuntimeDrawing.IsPrint(identifier) && value.Value is Control surface
            && await PrintOnSurface(surface, context.argsCall()?.children ?? context.outputList()?.children))
            return ControlFlow.Nothing;

        // Debug.Print reads its list as Print # does, items and separators in order (#1380).
        if (value.Value is DebugProxy debug && identifier.Equals("Print", StringComparison.OrdinalIgnoreCase))
        {
            // VB6 compiles a file number at the head of a longer list, and nowhere else in one (measured, #8787). Where it prints then
            // wasn't asked.
            if (context.argsCall()?.argCall() is [{ } first, _, ..] && first.valueStmt() is VB6Parser.VsFileNumberContext
                || context.outputList()?.outputList_Expression() is [{ } head, _, ..] && head.valueStmt() is VB6Parser.VsFileNumberContext)
                throw new NotImplementedException("Debug.Print to a file number is not implemented");
            if (context.argsCall() is { } list)
                await PrintList(list.children, debug, debug.Printed);
            else if (context.outputList() is { } output)
                await PrintList(output.children, debug, debug.Printed);
            else
                debug.PrintBlankLine();
            return default;
        }

        // Debug.Assert (#1467). In the IDE a condition that does not hold enters break mode at the statement, as Stop does,
        // and one that holds goes on. The condition is read as If reads it, so Null, Empty, 0 and "False" break, and "abc" is
        // 13, which On Error traps. On Error Resume Next does not skip the break. A compiled program has no Debug.Assert at
        // all, so headless, with no debugger, the statement is skipped and its argument is not evaluated: in an EXE,
        // `Debug.Assert G()` never calls G, and `Debug.Assert 1 / 0` raises nothing (all measured, the IDE with /runexit).
        if (value.Value is DebugProxy && identifier.Equals("Assert", StringComparison.OrdinalIgnoreCase))
        {
            // No condition, or two, does not compile (measured).
            if (context.argsCall()?.argCall() is not [{ } condition] || context.argsCall().ChildCount != 1)
                throw new VBCompileErrorException("Syntax error");
            if (interpreter.DebugController is not { CanBreak: true } dbg)
                return default;
            if (!await ConditionHolds(condition.valueStmt(), context))
            {
                currentLine = context.Start.Line;
                await interpreter.ObserveDebugGate(dbg.EnterBreakFromAssertionAsync(currentLine, currentModule.Name, this));
            }
            return default;
        }

        if (value.Value is VbCollection or VbPropertyBag or UserControlPropertyBag)
        {
            await ExpressionExecutor.AsBound(value, identifier, async () =>
                await interpreter.CallProxy((ICSharpProxy)value.Value!, identifier,
                    await expressionExecutor.EvaluateMemberArgs(value, identifier, context.argsCall())));
            return ControlFlow.Nothing;
        }
        var callArgs = await expressionExecutor.EvaluateMemberArgs(reference, identifier, context.argsCall());
        ExpressionExecutor.RequireMemberReceiver(value, context);

        if (value.Type == Vb6Value.ValueType.CSharpProxyObject)
        {
            await interpreter.CallProxy((ICSharpProxy)value.Value!, identifier, callArgs);
        }
        else if (value.Type == Vb6Value.ValueType.Control)
        {
            await CallControl(value, identifier, callArgs, RuntimeScale.IsLateBound(reference));
        }
        else
            throw new VBRunTimeException(context, $"Unknown method {identifier} on {value}");

        return default;
    }

    // Handle a namespace-qualified statement call whose base is a module/library qualifier (`Module1.Foo args`,
    // `Call Module1.Foo(args)`, `VBA.MsgBox "x"`). Returns false when the base is not a bare qualifier (a variable
    // shadows it, or it's an object member call) so the caller resolves the base as a value instead.
    private async Task<bool> TryQualifiedStatementCall(
        VB6Parser.ImplicitCallStmt_InStmtContext? baseCtx, string memberName, VB6Parser.ArgsCallContext? argsCall, ParserRuleContext call)
    {
        BasicInterpreter.QualifierTarget qualifier;
        if (baseCtx?.iCS_S_MembersCall() is { } receiver)
        {
            // `VBA.FileSystem.Kill f`: the library, and its module that has the statement (#8845).
            if (LibraryStatements.ContainsKey(memberName) && receiver.dictionaryCallStmt() is null && receiver.iCS_S_MemberCall() is [{ } libraryModule]
                && TryResolveStatementQualifier(receiver.iCS_S_VariableOrProcedureCall()?.GetText(), out qualifier)
                && qualifier.Kind == BasicInterpreter.QualifierKind.Library)
                RequireInLibrary(memberName, qualifier.Name, libraryModule.iCS_S_VariableOrProcedureCall()?.GetText());
            else if (receiver.dictionaryCallStmt() is not null || receiver.iCS_S_MemberCall() is not { Length: 1 } members
                || !TryResolveModuleReceiver(receiver.iCS_S_VariableOrProcedureCall()?.GetText(),
                    members, out qualifier, out var firstMember) || firstMember != 1)
                return false;
        }
        else if (baseCtx?.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier()?.GetText() is not { } lead)
            return false;
        else if (!TryResolveStatementQualifier(lead, out qualifier))
        {
            // `FileSystem.Kill f`: the module goes without its library as well, unless the program has something of that name (measured, #8845).
            if (!LibraryStatements.ContainsKey(memberName) || !BasicInterpreter.IsIntrinsicModuleSegment(lead)
                || interpreter.ExecutionContext.TryInspectVariable(currentEnv, lead, out _) || interpreter.IsProgramsOwn(lead, currentModule))
                return false;
            qualifier = new BasicInterpreter.QualifierTarget(BasicInterpreter.QualifierKind.Library, null, null, "VBA");
            RequireInLibrary(memberName, qualifier.Name, lead);
        }

        if (qualifier.Kind == BasicInterpreter.QualifierKind.Project)
        {
            if (interpreter.ExporterOf(memberName) is not { } owner || !BasicInterpreter.TryGetModuleProcedure(owner, memberName, out var procedure, own: false))
                throw new VBSubOrFunctionNotDefinedException(memberName);
            var args = await expressionExecutor.ResolveCallArgs(argsCall, parameters: procedure.Parameters);
            await interpreter.RunNamed(owner, procedure, args, currentEnv, stmtFrames);
            return true;
        }

        if (qualifier.Kind == BasicInterpreter.QualifierKind.Library)
        {
            // A library-qualified intrinsic invoked as a statement — evaluate and discard the result. An unknown
            // member stops the run even under Resume Next (#867); a known constant
            // used as a bare statement is a harmless no-op.
            if (memberName.Equals("CallByName", StringComparison.OrdinalIgnoreCase))
            {
                await interpreter.CallByName(await expressionExecutor.ResolveCallArgs(argsCall), stmtFrames);
                return true;
            }
            RequireInLibrary(memberName, qualifier.Name, libraryModule: null);
            if (await CallLibraryStatement(memberName, argsCall, call))
                return true;
            var args = await expressionExecutor.EvaluateIntrinsicArgs(memberName, argsCall, libraryQualified: true);
            if (await expressionExecutor.EvaluateFunction(memberName, args, libraryQualified: true) is null
                && !(args.Count == 0 && interpreter.BuiltIns.TryGetBuiltInConstant(memberName, out _)))
                throw new VBSubOrFunctionNotDefinedException(memberName);
            return true;
        }

        if (qualifier.Kind == BasicInterpreter.QualifierKind.RuntimeLibrary
            && interpreter.GlobalMember(memberName, qualifier.RuntimeLibrary) is { } global)
        {
            await interpreter.CallLibraryMember(global, memberName, await expressionExecutor.EvaluateCallArgs(argsCall));
            return true;
        }

        // An enum member (`MyEnum.Member`) is a value, not a callable statement — not handled here.
        if (qualifier.Kind == BasicInterpreter.QualifierKind.Enum)
            return false;

        var module = qualifier.Module!;
        if ((module.PrePass.Procedures.TryGetValue(memberName, out var proc)
                || module.PrePass.Declares.TryGetValue(memberName, out proc))
            && (!proc.IsPrivate || ReferenceEquals(module, currentModule)))
        {
            var callArgs = await expressionExecutor.ResolveCallArgs(argsCall, parameters: proc.Parameters);
            await interpreter.RunProcedure(module, proc, callArgs, callerFrames: stmtFrames);
            return true;
        }
        throw new VBRunTimeException((Antlr4.Runtime.ParserRuleContext?)null, VBStandardError.MethodOrDataMemberNotFound,
            $"{module.Name}.{memberName}");
    }

    public override async Task<ControlFlow> VisitICS_B_ProcedureCall(VB6Parser.ICS_B_ProcedureCallContext context)
    {
        var subName = context.keyword?.Text ?? context.suffixedKeyword?.Text ?? context.certainIdentifier().CachedText();
        if (context.typeHint() is { } hint)
        {
            // These statement forms were measured in oracle PR #7206. A program's procedure can shadow the intrinsic.
            await CallWithTypeCharacter(subName, hint, context.argsCall());
            return ControlFlow.Nothing;
        }
        return await CallByStatement(subName, context.argsCall());
    }

    // `Foo 1, 2` as a statement: the program's own procedure, then a member of a library, then a function of VB6's.
    private async Task<ControlFlow> CallByStatement(string subName, VB6Parser.ArgsCallContext? arguments)
    {
        RefuseModulePropertyStatement(subName);
        if (await TryUserControlPropertyChanged(subName, arguments))
            return ControlFlow.Nothing;
        // In a form's code, a method of the form: `Cls`, `Hide`, `Move 0, 0` (#995). Before another module's Public Sub of
        // the name, as the form's members come before the project's globals (measured, #822).
        if (FormMembers.TryBare(interpreter.ExecutionContext, currentEnv, subName, out var form, out var formMember)
            && formMember.IsMethod)
        {
            var callArgs = await expressionExecutor.EvaluateMemberArgs(Vb6Value.NewObject(form), subName, arguments);
            if (form.UserControlHost is { } own)
            {
                own.CallOwn(subName, callArgs);
                return ControlFlow.Nothing;
            }
            // Loaded first, then called, so a modal Show can wait (#822).
            var window = await interpreter.Loading((Form: form, Name: subName), static s => s.Form.BuiltInMembersFor(s.Name));
            await window!.CallAsync(subName, callArgs, ModalOwner());
            return ControlFlow.Nothing;
        }
        // A bare procedure statement (Foo a, b): a user Sub/Function (this module, or another module's Public)
        // takes precedence over a builtin.
        if (interpreter.TryResolveProcedure(subName, currentModule, out _, out var called))
        {
            var callArgs = await expressionExecutor.ResolveCallArgs(arguments, parameters: called.Parameters);
            await interpreter.CallProcedure(subName, callArgs, currentModule, callerEnv: currentEnv, callerFrames: stmtFrames);
        }
        else if (interpreter.GlobalMember(subName) is { } global)
            await interpreter.CallLibraryMember(global, subName, await expressionExecutor.EvaluateCallArgs(arguments));
        else if (subName.Equals("CallByName", StringComparison.OrdinalIgnoreCase))
            await interpreter.CallByName(await expressionExecutor.ResolveCallArgs(arguments), stmtFrames);
        else
        {
            List<Vb6Value> builtinArgs = await expressionExecutor.EvaluateIntrinsicArgs(subName, arguments);
            // EvaluateFunction answers null for a name the registry does not have. Discarding that made an
            // unimplemented statement-form intrinsic a silent no-op: `Shell "notepad.exe", vbNormalFocus`
            // ran, launched nothing, and continued as though it had. (#191)
            if (await expressionExecutor.EvaluateFunction(subName, builtinArgs) is null)
                throw VbIntrinsicNames.IsIntrinsic(subName)
                    ? new NotImplementedException(subName + " is a VB6 intrinsic that HexIDE does not implement yet")
                    : interpreter.UnqualifiedProcedureNotFound(subName);
        }
        return ControlFlow.Nothing;
    }

    private async Task CallWithTypeCharacter(string name, VB6Parser.TypeHintContext hint, VB6Parser.ArgsCallContext? args)
    {
        NotImplementedException Unmeasured() =>
            new($"Call statement `{name}{hint.GetText()}` is not implemented (#7209)");

        var groupedArguments = args?.children is [VB6Parser.ArgCallContext argument]
            && argument.valueStmt() is VB6Parser.VsStructContext { } group && group.COMMA().Length != 0;
        if (interpreter.TryResolveProcedure(name, currentModule, out var owner, out var procedure))
        {
            // Oracle PR #7224 measured statement calls even where the character disagrees with the Function's type.
            if (!owner.PrePass.Procedures.ContainsKey(name) || groupedArguments)
                throw Unmeasured();
            await interpreter.RunNamed(owner, procedure, await expressionExecutor.ResolveCallArgs(args, parameters: procedure.Parameters), currentEnv, stmtFrames);
            return;
        }

        if (name.Equals("Date", StringComparison.OrdinalIgnoreCase) || name.Equals("Time", StringComparison.OrdinalIgnoreCase)
            || interpreter.TryResolveProperty(name, currentModule, out _, out _)
            || interpreter.GlobalMember(name) is not null
            || !VB6BuiltIns.IsBuiltInFunction(name) && !name.Equals("CreateObject", StringComparison.OrdinalIgnoreCase)
            || interpreter.Modules.All.Any(module => module.PrePass.Declares.TryGetValue(name, out var declaration)
                && (ReferenceEquals(module, currentModule) || module.Kind == InterpreterModuleKind.Standard && !declaration.IsPrivate)))
            throw Unmeasured();

        if (name.Equals("Mid", StringComparison.OrdinalIgnoreCase) || name.Equals("Len", StringComparison.OrdinalIgnoreCase)
            || groupedArguments)
            throw new VBCompileErrorException("Syntax error");
        if (await expressionExecutor.EvaluateFunction(name, await expressionExecutor.EvaluateIntrinsicArgs(name, args)) is null)
            throw Unmeasured();
    }

    public override async Task<ControlFlow> VisitImplicitCallStmt_InBlock(VB6Parser.ImplicitCallStmt_InBlockContext context) => await base.VisitImplicitCallStmt_InBlock(context);

    internal bool ReachedProcedureEnd { get; private set; }

    internal async ValueTask ProcedureBoundary(int line, bool breakpointOnly = false, bool entry = false, bool stepEntry = false)
    {
        if (interpreter.Ending)
            throw new Debugging.StopExecutionSignal();
        if (interpreter.DebugController is not { } dbg || interpreter.RunningDeclarations)
            return;
        currentLine = line;
        _suspendedAtTopLevel = false;
        var gate = stepEntry ? dbg.OnStatementAsync(line, currentModule.Name, this)
            : entry ? dbg.OnProcedureEntryAsync(line, currentModule.Name, this)
            : breakpointOnly ? dbg.OnBreakpointPositionAsync(line, currentModule.Name, this)
            : DebugGate(dbg);
        if (stepEntry || entry || breakpointOnly)
            gate = interpreter.ObserveDebugGate(gate);
        if (breakpointOnly && interpreter.Events is { } events)
            await events.WhileSuspended(gate);
        else
            await gate;
    }

    public async Task Execute(VB6Parser.BlockContext block, bool? moduleDeclarations = null)
    {
        await ExecuteProcedureBody(block, moduleDeclarations);
    }

    // Runs a procedure body's TOP-LEVEL statements with an explicit program counter so On Error GoTo <label>,
    // GoTo, GoSub, Return, Resume, and labels work. GoSub runs a nested pass from its label. Only the
    // top-level list is linearised; nested blocks keep going through VisitBlock (which carries the Resume Next
    // trap). GoTo/Resume are control-signal exceptions that unwind nested constructs up to here.
    //   faultPc is the top-level statement. For a nested fault, #5972 records the blocks and construct state as
    //   they unwind, so the handler's Resume or Resume Next can re-enter them. The Resume Next *mode* (5a, via
    //   VisitBlock) remains per-statement precise.
    /// <summary>
    /// Add this body's LINE-HEAD jump targets to the label table — numeric line numbers (`10 x = 1`) and
    /// named labels that share their line with a statement (`Skip: x = 1`).
    ///
    /// Neither can be read off the statement list the way a label standing alone on its line can, because
    /// the grammar carries them as a prefix on the block rather than as statements of their own. So
    /// <c>block.lineHead()</c> and <c>block.blockStmt()</c> are two arrays that do NOT line up: only some
    /// statements have a head.
    ///
    /// Walking the children in source order is what pairs them. A head applies to the next statement that
    /// follows it, which is what a reader assumes and what VB6 does.
    /// </summary>
    /// <summary>
    /// Split a possibly-qualified type name into (module qualifier, bare name).
    ///
    /// <para>
    /// A type name may carry the PROJECT and/or the declaring MODULE — `Project1.Module1.Point`. The
    /// project level is stripped and discarded: there is one project here, so naming it changes nothing,
    /// and refusing it would refuse legal VB6 for no gain. Whatever remains in front of the last segment
    /// is the module.
    /// </para>
    /// </summary>
    private (string? Qualifier, string Name) SplitTypeName(string text) => interpreter.SplitTypeName(text);

    private static void CollectLineHeads(VB6Parser.BlockContext block, VB6Parser.BlockStmtContext[] stmts,
        Dictionary<string, int> labels)
    {
        // Names awaiting a statement to label. A list rather than a single slot for two reasons: a head may
        // stand alone on its line, so several queue up before the next executable statement —
        //
        //     10
        //     20 Rem still nothing here
        //     30 x = 1        <- 10, 20 and 30 all name this statement
        //
        // — and one head may carry BOTH a number and a name, which is legal in that order only
        // (`10 Skip: x = 1`; `Skip: 10 x = 1` is a syntax error in VB6). Every one of them is a live GoTo
        // target landing on the same place, measured.
        var pending = new List<string>();
        var index = 0;
        for (var c = 0; c < block.ChildCount; c++)
        {
            switch (block.GetChild(c))
            {
                case VB6Parser.LineHeadContext head:
                    if (head.lineNumber() is { } number)
                        pending.Add(number.GetText());
                    if (head.lineLabel() is { } named)
                        pending.Add(named.labelName().GetText());
                    break;
                case VB6Parser.EmptyLineNumberContext eln:
                    // A number whose line carried no statement. It keeps its claim on the next one.
                    pending.Add(eln.lineNumber().GetText());
                    break;
                case VB6Parser.BlockStmtContext stmt:
                    // Defensive: only map while the walk and the statement array agree on position. They
                    // should always agree, but a label pointing at the wrong statement would be a silent
                    // mis-jump, which is worse than no label at all.
                    if (pending.Count > 0 && index < stmts.Length && ReferenceEquals(stmts[index], stmt))
                        foreach (var name in pending)
                            labels[name] = index;
                    pending.Clear();
                    index++;
                    break;
            }
        }
    }

    private sealed record BodySyntax(VB6Parser.BlockStmtContext[] Statements, Dictionary<string, int> Labels,
        (int Line, long Number)[] LineNumbers,
        Dictionary<string, (int Pc, ParserRuleContext? Construct)> ClosingTargets);

    private static readonly ConditionalWeakTable<VB6Parser.BlockContext, BodySyntax> bodySyntax = new();

    private static BodySyntax ReadBody(VB6Parser.BlockContext block)
    {
        var stmts = block.blockStmt();
        return new(stmts, LabelsIn(block), LineNumbersOf(block), ClosingTargetsOf(block, stmts));
    }

    private static readonly ConditionalWeakTable<VB6Parser.BlockContext, Dictionary<string, int>> blockLabels = new();

    // The labels and line numbers on a block's own statements, not on those of a block inside it, each with its statement's index.
    private static Dictionary<string, int> LabelsIn(VB6Parser.BlockContext block) => blockLabels.GetValue(block, static each =>
    {
        var stmts = each.blockStmt();
        var labels = new Dictionary<string, int>(LineNames.Comparer);
        for (var i = 0; i < stmts.Length; i++)
            if (stmts[i].lineLabel() is { } label)
                labels[label.labelName().GetText()] = i;
        CollectLineHeads(each, stmts, labels);
        return labels;
    });

    // Whether the label is on a line inside a block of this body, which only a jump from inside that block can reach (#8047).
    private bool IsInANestedBlock(string label)
    {
        var pending = new Stack<IParseTree>(_bodyStmts!);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node is VB6Parser.BlockContext block && LabelsIn(block).ContainsKey(label))
                return true;
            for (var i = 0; i < node.ChildCount; i++)
                pending.Push(node.GetChild(i));
        }
        return false;
    }

    private async Task ExecuteProcedureBody(VB6Parser.BlockContext block, bool? moduleDeclarations = null)
    {
        // RunPass and the debugger only read these tables; all writes happen in ReadBody.
        var syntax = bodySyntax.GetValue(block, ReadBody);
        _bodyStmts = syntax.Statements;
        bodyLabels = syntax.Labels;
        erlNumbers = syntax.LineNumbers;
        closingTargets = syntax.ClosingTargets;
        inHandler = false;
        faultPc = -1;
        try
        {
            await RunPass(0, nested: false, moduleDeclarations);
        }
        finally
        {
            var unwinding = unwindingResume;
            var handled = handlerResume;
            unwindingResume = handlerResume = null;
            try
            {
                await ReleaseResume(unwinding);
            }
            finally
            {
                await ReleaseResume(handled);
            }
        }
    }

    private async Task<ControlFlow> RunPass(int start, bool nested, bool? moduleDeclarations)
    {
        var stmts = _bodyStmts!;
        var labels = bodyLabels!;
        int pc = start;
        var retry = false;      // the statement a halt retries, whose break has just been resumed (#1011)
        ResumePath? resume = null;

        while (pc < stmts.Length)
        {
            // Execute's harness body runs after its declarations, through the same statement/error/debugger loop.
            if (moduleDeclarations is { } declarations && BasicInterpreter.IsModuleDeclaration(stmts[pc]) != declarations)
            {
                pc++;
                continue;
            }
            // Debugger pause-gate (before the temp-frame push). Sees every top-level statement; a StopExecutionSignal
            // it raises falls through all four catches below (none match) and unwinds via RunProcedure's finally.
            currentLine = stmts[pc].Start.Line;   // track for the Call Stack
            // A handler the last statement raised finishes before this one starts (#766).
            if (interpreter.Events is { } events)
                await events.WaitForRaised();
            // After End nothing more runs, with or without a debugger (#775). Ahead of the debugger's gate, so a
            // breakpoint on a statement that would run after End is never hit.
            if (interpreter.Ending)
                throw new Debugging.StopExecutionSignal();
            // An Attribute line is metadata, so the debugger never stops on one (see VisitAttributeStmt).
            // Nor on a module's or form's declarations, as VB6 never does (BasicInterpreter.RunningDeclarations).
            if (!retry && !Reenters(resume) && interpreter.DebugController is { } dbg && stmts[pc].attributeStmt() == null && !interpreter.RunningDeclarations)
            {
                _suspendedAtTopLevel = true;   // a pause here is at a top-level statement — Set Next Statement is valid
                await (stmts[pc].variableStmt() != null || stmts[pc].constStmt() != null
                    ? DeclarationGate(dbg) : DebugGate(dbg, stmts[pc].Start));
            }
            retry = false;
            // Set Next Statement (P7b): apply a pc repoint requested while paused at this top-level gate, so the
            // resumed walk executes from the target instead of the paused statement.
            if (_setNextTargetPc is { } snt) { pc = snt; _setNextTargetPc = null; currentLine = stmts[pc].Start.Line; }
            erlLine = stmts[pc].Start.Line;

            try
            {
                // Per-statement temporary frame (Phase 4.2b) — finally-bracketed so it drains on the normal path,
                // on Exit, and when a GoTo/Resume/error signal unwinds out of the statement.
                stmtFrames.Push(new List<Vb6Value>());
                try
                {
                    if (resume is not null)
                        handlerResume = null;
                    var resumed = resume;
                    resume = null;
                    var flow = await ReplayStatement(stmts[pc], resumed);
                    if (flow != ControlFlow.Nothing)
                    {
                        LeaveHandler();
                        return flow;   // Exit Sub/Function/Property — leave the body
                    }
                    // Stop and Debug.Assert pause inside their own statement, so a Set Next Statement made there applies
                    // now, with no pause at the target: VB6 runs it on the next F8 or F5, a Stop on the last line
                    // included (measured, #8468).
                    retry = _setNextTargetPc is not null;
                    pc = _setNextTargetPc ?? pc + 1;
                    _setNextTargetPc = null;
                }
                catch (Exception ex) when (interpreter.MarkUnimplementedFault(ex)) { throw; }
                finally
                {
                    await interpreter.FlushFrame(stmtFrames.Pop());
                }
            }
            catch (Exception ex) when (Locate(ex, stmts[pc])) { throw; }
            catch (VBCompileErrorException ex) when (CompileHaltsHere())
            {
                _suspendedAtTopLevel = true;
                if (!await HaltOnCompileError(ex, stmts[pc].Start.Line))
                    throw;
                retry = true;
            }
            catch (GoToSignal g)
            {
                pc = ResolveLabel(labels, g.Label);
            }
            catch (ReturnSignal) when (nested)
            {
                return ControlFlow.Nothing;
            }
            catch (ResumeSignal r)
            {
                inHandler = false;
                ClearError();   // every Resume clears it (measured, #877)
                var path = handlerResume;
                handlerResume = null;
                if (r.Kind == ResumeKind.Label)
                {
                    // A label in a loop or another block the error was raised in: that block goes on from there (#8047).
                    if (path is not null && !labels.ContainsKey(r.Label!) && await ResumeAt(path, r.Label!))
                        handlerResume = resume = path;
                    else
                        await ReleaseResume(path);
                }
                else if (path is not null)
                {
                    path.Next = r.Kind == ResumeKind.Next;
                    handlerResume = resume = path;
                }
                pc = r.Kind switch
                {
                    ResumeKind.Same => faultPc,        // retry the faulting statement
                    ResumeKind.Next => resume is null ? faultPc + 1 : faultPc,
                    _ => resume is null ? ResolveLabel(labels, r.Label!) : faultPc,
                };
                faultPc = -1;
            }
            catch (VBRunTimeException ex) when (TrapsWithLabel)
            {
                CaptureError(ex);
                faultPc = pc;
                inHandler = true;
                await ReleaseResume(handlerResume);
                handlerResume = HasResumeFrames(ex) ? unwindingResume : null;
                if (handlerResume is null)
                    await ReleaseResume(unwindingResume);
                unwindingResume = null;
                resume = null;
                pc = ResolveLabel(labels, handlerLabel!);
            }
            catch (VBRunTimeException ex) when (ResumesNext)
            {
                // An error On Error Resume Next went past leaves nothing to Resume: a later Resume is 20, in the main
                // flow and after a routine's Return alike (measured, #4880).
                CaptureError(ex);
                pc++;
            }
            catch (VBRunTimeException ex) when (HaltsHere(ex))
            {
                // Set Next Statement is valid at this break, as at any top-level one, and applies as the loop goes round.
                _suspendedAtTopLevel = true;
                if (!await Halt(ex, stmts[pc].Start.Line))
                    throw;
                retry = true;
            }
        }
        ReachedProcedureEnd = true;
        LeaveHandler();
        return nested ? ControlFlow.ExitSub : ControlFlow.Nothing;
    }

    // A procedure left from its handler, by Exit or by its end, clears Err, as a Resume would, whatever On Error the
    // handler said; one left under On Error Resume Next keeps it, so its caller still sees the error (measured, #877).
    private void LeaveHandler()
    {
        if (inHandler)
            ClearError();
    }

    // A trapped error: into Err, and into Erl the line number at or above where it was raised, in this body in source order,
    // whether or not that line ran, wrapped at 65536 (line 70000 reads 4464), or 0 with none above it (measured, #2528).
    // After a Then part ran, an error past an unnumbered End If reads the Else part's number; a loop's second pass reads the
    // For line's, not the body's last.
    private void CaptureError(VBRunTimeException error)
    {
        interpreter.Err.Capture(error);
        interpreter.BuiltIns.Erl = LineNumberAtOrAbove(erlLine) % 65536;
    }

    private long LineNumberAtOrAbove(int line)
    {
        long number = 0;
        foreach (var (at, n) in erlNumbers)
        {
            if (at > line)
                break;
            number = n;
        }
        return number;
    }

    // Where VB6 clears Err itself, on an On Error statement, a Resume or leaving a handler, it clears Erl too. The program's
    // own Err.Clear clears Err alone (measured, #2528).
    private void ClearError()
    {
        interpreter.Err.Clear();
        interpreter.BuiltIns.Erl = 0;
    }

    // A body's line numbers and the source lines they stand on, in order, nested blocks included. Kept per body, since a
    // procedure runs many times.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<VB6Parser.BlockContext, (int Line, long Number)[]> LineNumbers = new();

    private static (int Line, long Number)[] LineNumbersOf(VB6Parser.BlockContext body) =>
        LineNumbers.GetValue(body, _ =>
        {
            var found = new List<(int Line, long Number)>();
            var pending = new Stack<IParseTree>();
            pending.Push(body);
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                if (node is VB6Parser.LineNumberContext number)
                {
                    if (long.TryParse(number.GetText(), out var n))
                        found.Add((number.Start.Line, n));
                    continue;
                }
                // Not into a procedure: module-level statements, which only a test runs, have only their own.
                if (node is VB6Parser.SubStmtContext or VB6Parser.FunctionStmtContext or VB6Parser.PropertyGetStmtContext
                    or VB6Parser.PropertyLetStmtContext or VB6Parser.PropertySetStmtContext)
                    continue;
                for (var c = 0; c < node.ChildCount; c++)
                    pending.Push(node.GetChild(c));
            }
            found.Sort((a, b) => a.Line.CompareTo(b.Line));
            return found.ToArray();
        });

    private bool OverriddenByAllErrors()
    {
        // Only standard-module handlers were measured under All Errors (#1070). A class's or form's own
        // handler keeps today's behaviour until measured. These exception filters leave the normal path alone.
        if (interpreter.DebugController is not { CanHalt: true, ErrorTrapping: ErrorTrapping.BreakOnAllErrors }
            || currentModule.Kind != InterpreterModuleKind.Standard)
            return false;
        foreach (var frame in interpreter.ActivationStack)
            if (ReferenceEquals(frame, this))
                return true;
        return false;
    }

    /// <summary>
    /// Whether a run-time error raised in this activation is one nothing handles, so the program halts at the statement
    /// that raised it (#1011). Asked where the error is caught, before anything has unwound. It is handled when this
    /// activation would trap it, or a caller below would, as far down as the activation the program was entered at:
    /// a handler in the code that raised an event never sees the event's error (measured, b1 to b3 in the oracle).
    /// Error Trapping can override the measured handled-error shapes (#1070); its default keeps #1011 / D27.
    /// </summary>
    private bool HaltsHere(VBRunTimeException error)
    {
        if (interpreter.DebugController is not { CanHalt: true })
            return false;
        var stack = interpreter.ActivationStack;
        // The frame this error already found trapping it, still in its place and still trapping: nothing between here and
        // there runs while the error unwinds, so the answer stands. Each frame used to scan down to the trap again, and
        // an error raised N calls above its handler cost N² to reach it: minutes in a made EXE at #3250's call depths.
        if (error.TrappedBy is { } trap && trap.Traps && trap.frameDepth - 1 is var t && t >= 0 && t < stack.Count
            && ReferenceEquals(stack[t], trap))
            return false;
        var at = -1;
        for (var i = stack.Count - 1; i >= 0; i--)
            if (ReferenceEquals(stack[i], this)) { at = i; break; }
        // A module's declarations, or code the host ran without entering the program, which halting has no frame for.
        if (at < 0)
            return false;
        // #1070: only a non-trapping class with a trapping direct standard-module/form caller is measured.
        // Forms/standard modules raising, class callers, longer chains and own handlers keep today's result.
        // The cached decision above must win as an error unwinds through a longer chain.
        if (interpreter.DebugController.ErrorTrapping == ErrorTrapping.BreakInClassModule
            && currentModule.Kind == InterpreterModuleKind.Class && !Traps && at > 0
            && stack[at - 1].Traps
            && stack[at - 1].currentModule.Kind is InterpreterModuleKind.Standard or InterpreterModuleKind.Form)
            return true;
        for (var i = at; i >= 0; i--)
        {
            if (stack[i].Traps)
            {
                if (interpreter.DebugController.ErrorTrapping == ErrorTrapping.BreakOnAllErrors
                    && stack[i].currentModule.Kind == InterpreterModuleKind.Standard)
                    return true;
                error.TrappedBy = stack[i];
                return false;
            }
            if (stack[i].IsEntry)
                return true;
        }
        return false;
    }

    // Compile errors bypass On Error. VB6 compiles at procedure entry; the walk raises the same error later,
    // at the statement it reaches (#833; vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md).
    private bool CompileHaltsHere()
    {
        if (interpreter.DebugController?.CompileHaltHost is null)
            return false;
        foreach (var frame in interpreter.ActivationStack)
            if (ReferenceEquals(frame, this))
                return true;
        return false;
    }

    private Func<(ResumeRefusal Refusal, EditableLineRange? EditableLines)?>? checkResume;

    (ResumeRefusal Refusal, EditableLineRange? EditableLines)? IDebugFrame.CheckResume() => checkResume?.Invoke();

    internal async Task<ProcedureInfo> HaltOnDeferredCompileError(DeferredCompile deferred, int declarationLine,
        Func<(ProcedureInfo? Fixed, string? RefusalReason)> rebuild, Func<EditableLineRange?> editableLines)
    {
        // Keep the same activation at the declaration so a retry cannot reevaluate the caller's arguments (#7204).
        ProcedureInfo? fixedProcedure = null;
        var checkedResume = false;
        checkResume = () =>
        {
            checkedResume = true;
            if (deferred.Fixed is { } alreadyFixed)
            {
                fixedProcedure = alreadyFixed;
                return null;
            }
            var attempt = rebuild();
            fixedProcedure = attempt.Fixed;
            return attempt.RefusalReason is { } reason
                ? (new ResumeRefusal(reason, currentModule.Name, declarationLine), editableLines())
                : null;
        };
        try
        {
            while (CompileHaltsHere())
            {
                checkedResume = false;
                if (!await HaltOnCompileError(deferred.Error, declarationLine, editableLines()))
                    break;
                // A host's own gate can resume without consulting the frame.
                if (!checkedResume)
                    fixedProcedure = deferred.Fixed ?? rebuild().Fixed;
                if (fixedProcedure is not null)
                    return fixedProcedure;
            }
        }
        finally
        {
            checkResume = null;
        }
        throw deferred.Error;
    }

    private async Task<bool> HaltOnCompileError(VBCompileErrorException error, int line, EditableLineRange? editable = null)
    {
        currentLine = line;
        ErrorPlace.Note(error, currentModule.Name, line, PlaceProcedure);
        var halt = interpreter.ObserveDebugGate(
            interpreter.DebugController!.HaltOnCompileErrorAsync(error, line, currentModule.Name, this, editable)).AsTask();
        return interpreter.Events is { } events ? await events.WhileWaitingOnWindow(halt) : await halt;
    }

    // Halt at the statement on line, and answer whether to run it again. The dialog, and a break after it, give up the
    // thread, which the pump is told of, so that an event that comes meanwhile waits (#766): nothing runs behind it.
    private async Task<bool> Halt(VBRunTimeException error, int line)
    {
        currentLine = line;
        ErrorPlace.Note(error, currentModule.Name, line, PlaceProcedure);
        var halt = interpreter.ObserveDebugGate(
            interpreter.DebugController!.HaltAsync(error, line, currentModule.Name, this)).AsTask();
        return interpreter.Events is { } events ? await events.WhileWaitingOnWindow(events.UnderWindow(halt)) : await halt;
    }

    // Notes where an error passing out of stmt was raised (#955), and never catches: the first catch of each statement
    // loop, so the innermost statement notes it before a handler or a halt sees it. At the statement's line, where a
    // halt stops; a condition notes its own first (ConditionMet).
    private bool Locate(Exception error, ParserRuleContext stmt)
    {
        if (error is VBRunTimeException runtimeError)
            runtimeError.VbSource ??= interpreter.ProjectName;
        var statement = error is NotImplementedException && stmt is { Start: { InputStream: { } input } start, Stop: { } stop }
            ? input.GetText(new Antlr4.Runtime.Misc.Interval(start.StartIndex, stop.StopIndex))
            : null;
        return ErrorPlace.Note(error, currentModule.Name, stmt.Start.Line, PlaceProcedure, statement);
    }

    // An error raised in a statement loop's own catch, which that loop's Locate cannot see: at the statement running.
    private T Raised<T>(T error) where T : Exception
    {
        ErrorPlace.Note(error, currentModule.Name, currentLine, PlaceProcedure);
        return error;
    }

    private int ResolveLabel(Dictionary<string, int> labels, string label)
    {
        if (labels.TryGetValue(label, out var idx))
            return idx;
        if (closingTargets is null || !closingTargets.TryGetValue(label, out var target))
            throw Raised<Exception>(IsInANestedBlock(label)
                ? new NotImplementedException("A jump to " + label + ", which is inside a loop, an If, a Case or a With, from outside it is not supported (#8062)")
                : new VBCompileErrorException("Label not defined: " + label));
        // A head on a closing line, reached from outside its construct, or from a handler (measured, #2529).
        switch (target.Construct)
        {
            case VB6Parser.BlockIfThenElseContext or VB6Parser.SelectCaseStmtContext or VB6Parser.WithStmtContext:
                return target.Pc + 1;   // past End If or End Select, from an Else, ElseIf or Case line too
            case VB6Parser.WhileWendStmtContext or VB6Parser.DoWhileBlockLoopContext or VB6Parser.DoBlockLoopContext:
                return target.Pc;   // Wend and Loop go back to the test at the top, as entering does
            case VB6Parser.DoBlockWhileLoopContext loop:
                enterAtTest = loop;   // Loop While tests its condition, then runs the body if it holds
                return target.Pc;
            case VB6Parser.ForNextStmtContext or VB6Parser.ForEachStmtContext:
                throw Raised(new NotImplementedException("GoTo " + label + " goes to the Next of a For loop from outside the loop. "
                    + "vb6.exe hangs on it in native code and runs on with a counter it never set as p-code (#2529)."));
            default:
                throw Raised(new NotImplementedException("GoTo " + label + " goes to a line that closes a block nested in "
                    + "another, from outside it, which is not supported (#2529)."));
        }
    }

    // ── A head on a closing line (#2529) ─────────────────────────────────────────────────────────────────────────────
    // A line number or label may stand on the line that closes a block or opens its next part: `30 Next`, `Skip: Next`,
    // `Done: End If`, `40 Case Else`. Measured, native and p-code alike: a GoTo to one from inside the
    // construct ends the block it is in as if it had run to its end, so a loop goes round, and an If, Select Case or With
    // is done (an Else part does not run, and a later Case is not tested). That is VisitBlock's catch. From outside, see
    // ResolveLabel.

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ParserRuleContext, HashSet<string>> ClosingHeads = new();

    // The names a closing line has: the number and the label at its head, and the numbers alone on the lines above it, which the parser
    // leaves at the end of the block. `17` above `Next` is Next's, as `17 Next` is (measured for every closing line, #8739).
    private static IEnumerable<string> NamesOf(IParseTree head)
    {
        if (head is VB6Parser.TrailingLineNumbersContext numbers)
        {
            foreach (var each in numbers.emptyLineNumber())
                yield return each.lineNumber().GetText();
            yield break;
        }
        var line = (VB6Parser.LineHeadContext)head;
        if (line.lineNumber() is { } number)
            yield return number.GetText();
        if (line.lineLabel() is { } label)
            yield return label.labelName().GetText();
    }

    // The names a construct's closing heads give, numbers and labels alike: every head in it outside its blocks.
    private static HashSet<string> ClosingLabelsOf(ParserRuleContext? construct)
    {
        if (construct is null)
            return NoNames;
        return ClosingHeads.GetValue(construct, c =>
        {
            var names = new HashSet<string>(LineNames.Comparer);
            foreach (var head in HeadsOutsideBlocks(c))
                names.UnionWith(NamesOf(head));
            return names;
        });
    }

    private static readonly HashSet<string> NoNames = new();

    private static IEnumerable<IParseTree> HeadsOutsideBlocks(IParseTree root)
    {
        var pending = new Stack<IParseTree>();
        for (var i = root.ChildCount - 1; i >= 0; i--)
            pending.Push(root.GetChild(i));
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node is VB6Parser.BlockContext block)
            {
                if (block.trailingLineNumbers() is { } numbers)
                    yield return numbers;
                continue;
            }
            if (node is VB6Parser.LineHeadContext)
            {
                yield return node;
                continue;
            }
            for (var i = node.ChildCount - 1; i >= 0; i--)
                pending.Push(node.GetChild(i));
        }
    }

    // The construct a block belongs to: an If for the block of any of its parts, a Select Case for a Case's.
    private static ParserRuleContext? OwnerOf(VB6Parser.BlockContext block) => block.Parent switch
    {
        VB6Parser.IfBlockBodyContext body => body.Parent?.Parent as ParserRuleContext,
        VB6Parser.SC_CaseContext @case => @case.Parent as ParserRuleContext,
        _ => block.Parent as ParserRuleContext,
    };

    // The constructs a head on a closing line can belong to.
    private static bool IsConstruct(IParseTree node) => node is VB6Parser.ForNextStmtContext or VB6Parser.ForEachStmtContext
        or VB6Parser.DoBlockLoopContext or VB6Parser.DoWhileBlockLoopContext or VB6Parser.DoBlockWhileLoopContext
        or VB6Parser.WhileWendStmtContext or VB6Parser.WithStmtContext or VB6Parser.BlockIfThenElseContext
        or VB6Parser.SelectCaseStmtContext;

    // For each closing head in a body, by name: a top-level construct's, at its index; and one nested deeper, with no index,
    // since a GoTo from outside into a nested block is refused. A procedure's End has a head of its own, as a statement
    // (ProcedureEndHeads, #2561).
    private static Dictionary<string, (int Pc, ParserRuleContext? Construct)> ClosingTargetsOf(
        VB6Parser.BlockContext body, VB6Parser.BlockStmtContext[] stmts)
    {
        var targets = new Dictionary<string, (int Pc, ParserRuleContext? Construct)>(LineNames.Comparer);
        for (var i = 0; i < stmts.Length; i++)
        {
            // The statement's own context: a labelled alternative, such as an If block or a Do loop, is its subclass.
            for (var c = 0; c < stmts[i].ChildCount; c++)
            {
                if (stmts[i].GetChild(c) is not ParserRuleContext construct || !IsConstruct(construct))
                    continue;
                foreach (var name in ClosingLabelsOf(construct))
                    targets.TryAdd(name, (i, construct));
                foreach (var nested in NestedClosingNames(construct))
                    targets.TryAdd(nested, (-1, null));
            }
        }
        return targets;
    }

    // The closing heads of every construct nested inside this one's blocks.
    private static IEnumerable<string> NestedClosingNames(ParserRuleContext construct)
    {
        var pending = new Stack<IParseTree>();
        pending.Push(construct);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if ((node is VB6Parser.LineHeadContext && node.Parent is not VB6Parser.BlockContext || node is VB6Parser.TrailingLineNumbersContext)
                && !ReferenceEquals(NearestConstruct(node), construct))
            {
                foreach (var name in NamesOf(node))
                    yield return name;
                continue;
            }
            for (var i = 0; i < node.ChildCount; i++)
                pending.Push(node.GetChild(i));
        }
    }

    private static IParseTree? NearestConstruct(IParseTree node)
    {
        for (var at = node.Parent; at is not null; at = at.Parent)
            if (IsConstruct(at))
                return at;
        return null;
    }

    // Internal control signals (not VB runtime errors — never trapped by On Error).
    private sealed class GoToSignal(string label, Antlr4.Runtime.ParserRuleContext context) : Exception
    {
        public string Label { get; } = label;
        public Antlr4.Runtime.ParserRuleContext Context { get; } = context;
    }

    private sealed class ReturnSignal : Exception;

    private enum ResumeKind { Same, Next, Label }

    private sealed class ResumeSignal(ResumeKind kind, string? label, Antlr4.Runtime.ParserRuleContext context) : Exception
    {
        public ResumeKind Kind { get; } = kind;
        public string? Label { get; } = label;
        public Antlr4.Runtime.ParserRuleContext Context { get; } = context;
    }

    public override async Task<ControlFlow> VisitChildren(IRuleNode node)
    {
        ControlFlow result = default;
        int childCount = node.ChildCount;
        for (int i = 0; i < childCount; ++i) // && this.ShouldVisitNextChild(node, result)
        {
            ControlFlow nextResult = await node.GetChild(i).Accept<Task<ControlFlow>>((IParseTreeVisitor<Task<ControlFlow>>) this);
            result = nextResult; //this.AggregateResult(result, Task.FromResult(nextResult));
        }
        return result;
    }
}
