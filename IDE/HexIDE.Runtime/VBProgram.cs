using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using HexIDE.Runtime.Interpreter.ConditionalCompilation;
using System.Threading.Tasks;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime;

/// <summary>
/// A window a form runs in, as the program drives it (#822): its handle on the program, its content, and showing, hiding
/// and closing it. The host makes one for each form that gets an instance.
/// </summary>
public interface IFormView
{
    /// <summary>The form's handle on the program: its instance, its events and its unload.</summary>
    VBWindowContext Context { get; }

    /// <summary>Put the form's controls in the window.</summary>
    void SetContent(Avalonia.Controls.Control content);

    /// <summary>Show the window. Whether it is modal is the program's business, not the window's.</summary>
    void ShowForm();

    /// <summary>Whether the window is showing: false once it has been hidden, made invisible or closed.</summary>
    bool IsShown { get; }

    /// <summary>
    /// The window's client size in whole device pixels, and its state, whose change Resize reports (#994). Pixels, as VB6's
    /// sizes are: a form 4000 twips wide is 266.67 units, which the window lays out again at 267. A minimized window has no
    /// size: VB6 raises Resize once as it minimizes, whatever the backend does to the window then.
    /// </summary>
    (Avalonia.Size Size, Avalonia.Controls.WindowState State) Extent { get; }

    /// <summary>
    /// The modal form holding this one, or null (#822). A held form is drawn as it was and takes no input: no pointer, no
    /// key, and its close box is refused, as VB6's disabled window ignores a click on it. Its <c>Enabled</c> reads False
    /// (measured). It is not disabled, which would grey every control VB6 leaves as drawn.
    /// </summary>
    IFormView? HeldBy { get; set; }

    /// <summary>Bring the window to the front with the focus, as activating a form beneath a modal one brings the modal form.</summary>
    void ActivateForm();

    /// <summary>Hide the window. The form stays loaded.</summary>
    void HideForm();

    /// <summary>Close the window, as the program does: the form isn't asked.</summary>
    void CloseForm();
}

/// <summary>
/// A running program (#822): one interpreter built from every module, every form a template of it, one event pump that
/// every form's events go through, and the forms that have instances. It ends when no form is loaded, shown or hidden
/// (measured), and remaining instances terminate then, in project form order, newest first within each form (#2497).
/// </summary>
public sealed class VBProgram : IFormProgram
{
    private readonly BasicInterpreter interpreter;
    internal IBasicStandardLibrary StandardLibrary { get; }
    private readonly Func<FormDefinition, IFormView>? openForm;
    private readonly FormDefinition? startupChild;
    private readonly Dictionary<string, FormDefinition> definitions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<VbObject, VBWindowContext> contexts = new(ReferenceEqualityComparer.Instance);
    private readonly List<VbObject> created = [];
    private readonly Dictionary<string, int> formOrder = new(StringComparer.OrdinalIgnoreCase);
    // The loaded forms, in the order they loaded, as VB6's Forms holds them (measured, #2496).
    private readonly List<VbObject> loaded = [];
    // The modal forms displayed, innermost last.
    private readonly List<VBWindowContext> modals = [];
    // Most recently activated last, for choosing the next shown form when the active one hides (#3920).
    private readonly List<VBWindowContext> activationOrder = [];
    // The form Activate was last raised for, until another is activated or it unloads.
    private VBWindowContext? active;
    private readonly TaskCompletionSource ended = new();
    private bool finishing;
    internal bool ClosingForms { get; private set; }

    /// <summary>The program's state, every module's and form's slots in one.</summary>
    public ModuleExecutionContext ExecutionContext { get; }

    /// <summary>Runs every form's handlers one at a time, as VB6's single thread does (#766).</summary>
    public EventPump Events { get; } = new();

    /// <summary>The program's interpreter.</summary>
    public BasicInterpreter Interpreter => interpreter;

    /// <summary>Completes when the program has ended: its last form unloaded, and the Terminates run.</summary>
    public Task Ended => ended.Task;

    /// <summary>
    /// Build the program a run of <paramref name="startup"/> runs: parsed whole, so a syntax error in any module throws
    /// here, before anything is shown.
    /// </summary>
    /// <param name="startupContext">The startup form's handle, whose window was made before the program.</param>
    /// <param name="openForm">
    /// How the host makes a window for another form. Null in a host that runs one form only: another form's use is then
    /// refused, naming #822.
    /// </param>
    public VBProgram(FormDefinition startup, VBWindowContext startupContext, Debugging.IDebugGate? debugController,
        Func<FormDefinition, IFormView>? openForm)
        : this(startup, startupContext, debugController, openForm, false)
    {
    }

    public VBProgram(FormDefinition startup, VBWindowContext startupContext, Debugging.IDebugGate? debugController,
        Func<FormDefinition, IFormView>? openForm, bool win64OnlySetOnWindows, OSPlatform? host = null)
        : this(startup, startupContext, debugController, openForm, win64OnlySetOnWindows, host, compileOnDemand: false)
    {
    }

    internal VBProgram(FormDefinition startup, VBWindowContext startupContext, Debugging.IDebugGate? debugController,
        Func<FormDefinition, IFormView>? openForm, bool win64OnlySetOnWindows, OSPlatform? host, bool compileOnDemand)
        : this(startup.Owner, startup, startupContext, debugController, openForm, win64OnlySetOnWindows, host, compileOnDemand)
    {
    }

    /// <summary>
    /// Build the program a run that starts at <c>Sub Main</c> runs (#822): every standard module, the first of them primary,
    /// and every form a template whose default instance is made where its name is first used. Parsed whole, as a form's
    /// program is.
    /// </summary>
    /// <param name="rootContext">The library, state and root environment the program runs in. It is no form's handle.</param>
    /// <param name="openForm">How the host makes a window for a form, or null in a host that shows none.</param>
    public VBProgram(ProjectDefinition project, VBWindowContext rootContext, Debugging.IDebugGate? debugController,
        Func<FormDefinition, IFormView>? openForm)
        : this(project, rootContext, debugController, openForm, false)
    {
    }

    public VBProgram(ProjectDefinition project, VBWindowContext rootContext, Debugging.IDebugGate? debugController,
        Func<FormDefinition, IFormView>? openForm, bool win64OnlySetOnWindows, OSPlatform? host = null)
        : this(project, rootContext, debugController, openForm, win64OnlySetOnWindows, host, compileOnDemand: false)
    {
    }

    internal VBProgram(ProjectDefinition project, VBWindowContext rootContext, Debugging.IDebugGate? debugController,
        Func<FormDefinition, IFormView>? openForm, bool win64OnlySetOnWindows, OSPlatform? host, bool compileOnDemand)
        : this(project, startup: null, rootContext, debugController, openForm, win64OnlySetOnWindows, host, compileOnDemand)
    {
    }

    internal static VBProgram ForStartupChild(ProjectDefinition project, FormDefinition child, VBWindowContext rootContext,
        Debugging.IDebugGate? debugController, bool win64OnlySetOnWindows = false, OSPlatform? host = null,
        bool compileOnDemand = false)
    {
        if (!project.Forms.Any(form => MDIFormRootClass.IsRoot(form.RootVBTypeName)))
            throw Running.MDIFormRunRefusal.Child();
        return new VBProgram(project, child, rootContext, debugController, VBLoader.OpenWindow, win64OnlySetOnWindows, host,
            compileOnDemand, childStartup: true);
    }

    private VBProgram(ProjectDefinition? project, FormDefinition? startup, VBWindowContext rootContext,
        Debugging.IDebugGate? debugController, Func<FormDefinition, IFormView>? openForm, bool win64OnlySetOnWindows,
        OSPlatform? host, bool compileOnDemand, bool childStartup = false)
    {
        if (startup is not null && !childStartup)
            VBLoader.CheckFormCanRun(startup);
        startupChild = childStartup ? startup : null;
        this.openForm = openForm;
        if (project is not null)
            foreach (var form in project.Forms)
                formOrder.TryAdd(form.Name, formOrder.Count);
        StandardLibrary = rootContext.StandardLibrary;
        var (standardModules, classModules) = VBLoader.InterpreterModules(project);
        string primaryName, primaryCode;
        var primaryKind = InterpreterModuleKind.Form;
        IReadOnlyList<(string Name, string Code)> additional = standardModules;
        if (startup is not null)
        {
            primaryName = VBLoader.FormComponentOf(startup).GetPropertyOrDefault(VBProperties.NameProperty)?.ToString()
                          ?? "Module1";
            // Every form's whole file, header included, as the code window and the debugger count its lines (#273).
            primaryCode = FormCodeText.WholeFile(startup);
            definitions[primaryName] = startup;
        }
        else
        {
            // Sub Main may be in any standard module (measured); the first is primary only so the gate has a name for it.
            if (standardModules.Count == 0)
                throw new VBCompileErrorException(BasicInterpreter.NoStartupObject);
            (primaryName, primaryCode) = standardModules[0];
            primaryKind = InterpreterModuleKind.Standard;
            additional = standardModules.Skip(1).ToList();
        }
        var others = new List<(string Name, string Code)>();
        if (project is not null)
            foreach (var form in project.Forms)
                if (!ReferenceEquals(form, startup) && definitions.TryAdd(form.Name, form))
                    others.Add((form.Name, FormCodeText.WholeFile(form)));

        ExecutionContext = rootContext.ExecutionContext;
        // The project's Conditional Compilation Arguments, or vb6.exe's refusal of them before anything runs (#1112).
        var compilation = project is null ? null : CompilationConstants.ForProject(project, host, win64OnlySetOnWindows);
        var hostedControls = project?.Modules.Where(m => m.Kind == ModuleKind.UserControl && m.FormPart is not null)
            .Select(m => (m.Name, FormCodeText.WholeFile(m))).ToList();
        interpreter = new BasicInterpreter(rootContext.StandardLibrary, ExecutionContext, rootContext.RootEnv,
            primaryCode, primaryName, additional, classModules, primaryKind, others, compilation, hostedControls, compileOnDemand)
        {
            DebugController = debugController,
            Events = Events,
            Forms = this,
        };
        if (compileOnDemand)
            interpreter.ModuleText = CurrentModuleText;
        if (StandardLibrary is StandaloneStandardLib library)
            library.ActiveWindow = () => active?.Window is Avalonia.Visual form ? Avalonia.Controls.TopLevel.GetTopLevel(form) as Avalonia.Controls.Window : null;
        interpreter.BuiltIns.HoldFormsForMessageBox = () => new Dialogs.MessageBoxFormHold(loaded);
        interpreter.BuiltIns.InputTaken = InputTaken;
        interpreter.BuiltIns.Events = Events;
        if (project is not null)
            interpreter.SetAppInfo(AppInfo.FromProject(project));
        VBLoader.DescribeProject(interpreter, project);
        foreach (var (name, definition) in definitions)
            if (MDIFormRootClass.IsRoot(definition.RootVBTypeName) && interpreter.Modules.TryGet(name, out var form))
            {
                form.IsMdiForm = true;
                // The interpreter built this lookup before the form was marked MDI.
                form.ModuleEnv.ProjectNames = ProjectNames.For(form, interpreter.Modules.All);
            }
        interpreter.SeedFormNames();
        if (startup is null || childStartup)
            return;
        rootContext.Attach(this, interpreter.PrimaryModule, primaryCode);
        Register(rootContext);

        string? CurrentModuleText(string name)
        {
            if (definitions.TryGetValue(name, out var form))
                return FormCodeText.WholeFile(form);
            var module = project?.Modules.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                && (m.Kind is ModuleKind.StandardModule or ModuleKind.ClassModule
                    || m.Kind == ModuleKind.UserControl && m.FormPart is not null));
            return module is null ? null : FormCodeText.WholeFile(module);
        }
    }

    // Sub Main is running. The program doesn't end while it is, however many forms have unloaded (measured).
    private bool mainRunning;

    /// <summary>
    /// Run <c>Sub Main</c>, the program's first walk (#822): events that come meanwhile wait for it, as they wait for a
    /// form's Load. Then the program lasts until no form is loaded, and ends at once if none is (measured). An error in
    /// Main, a missing or ambiguous Main among them, is thrown to the caller.
    /// </summary>
    public async Task RunMainAsync()
    {
        mainRunning = true;
        try
        {
            await Events.Run(startupChild?.Name ?? "Sub Main", async () =>
            {
                var session = interpreter.DebugController?.Session;
                interpreter.DebugController?.NotifyDispatchStarted();
                try
                {
                    if (startupChild is null)
                        await interpreter.RunStartupSubMain();
                    else
                        await ShowStartupChild(startupChild);
                }
                finally
                {
                    if (interpreter.DebugController?.Session == session)
                        interpreter.DebugController?.NotifyMainDispatchIdle();
                }
                return true;
            });
        }
        finally
        {
            mainRunning = false;
        }
        if (loaded.Count == 0)
            await FinishAsync();
    }

    // Startup behaves like an explicit Show of the default child, even with AutoShowChildren off (oracle PR #7187).
    private async Task ShowStartupChild(FormDefinition child)
    {
        try
        {
            var (_, value) = await interpreter.ReadVariable(interpreter.PrimaryModule.ModuleEnv, child.Name);
            var form = (VbObject)value.Value!;
            await Load(form);
            if (!finishing && form.FormLoaded && FormRoot.View(contexts[form].Window) is { } view)
                Show(view);
        }
        catch (Debugging.StopExecutionSignal)
        {
            // End and debugger Stop unwind this entry walk just as they unwind Sub Main.
        }
    }

    // The system has asked the program to end, and its forms haven't all answered yet.
    private bool endAsked;

    /// <summary>
    /// The system wants the program to end, as Windows does when it shuts down or signs out, and Quit on a Mac: whether it may end
    /// now. If not, its forms are being asked, and the program ends itself once none has refused.
    /// </summary>
    /// <remarks>
    /// Measured on vb6.exe at real restarts of Windows 11 (#8606). VB6 asks every loaded form in the order they loaded, hidden
    /// ones and an MDI form's children too: QueryUnload with UnloadMode 2, before any of them unloads. One that refuses keeps them
    /// all. Then Unload runs for each, its Cancel ignored, and no Terminate. While a MsgBox waits, VB6 asks nothing and refuses.
    /// A program with no such code is never held: VB6 has nothing to run for it either.
    /// </remarks>
    /// <param name="holdForUnload">Whether a program is held for its forms' Unload code alone, which can't refuse.</param>
    internal bool MayEndNow(bool holdForUnload)
    {
        if (IsOver)
            return true;
        if (endAsked)
            return false;
        if (!loaded.Exists(form => contexts[form].HasSystemEndCode(holdForUnload)))
            return true;
        if (loaded.Exists(form => FormRoot.View(form.FormWindow) is Avalonia.Controls.Control root && Dialogs.MessageBoxFormHold.IsHeld(root)))
            return false;
        endAsked = true;
        Events.Raise("QueryUnload", AskToEnd);
        return false;
    }

    private bool IsOver => finishing || interpreter.Ending || interpreter.DebugController?.IsAborting == true;

    private async Task AskToEnd()
    {
        try
        {
            var asked = loaded.Select(form => contexts[form]).ToList();
            foreach (var form in asked)
                if (await form.RefusesSystemEnd() || IsOver)
                    return;
            foreach (var form in asked)
            {
                await form.RaiseUnloadAtSystemEnd();
                if (IsOver)
                    return;
            }
            interpreter.EndedBySystem();
            Abandon();
        }
        finally
        {
            endAsked = false;
        }
    }

    /// <summary>The run was ended from outside the program, by End, Stop or a fault: every window goes, and it is over.</summary>
    public void Abandon()
    {
        // Ended from outside, nothing more of the program runs: no Terminate, as End raises none.
        finishing = true;
        interpreter.DiscardPrinting();
        CloseAll();
        Events.Close();
        ended.TrySetResult();
    }

    private void Register(VBWindowContext context)
    {
        var instance = context.FormInstance!;
        contexts[instance] = context;
        if (!created.Contains(instance))
            created.Add(instance);
        if (context.Window is { } window)
            AvaloniaInterop.ScreenPointer.Apply(window, screenPointer);
    }

    /// <inheritdoc/>
    public VbObject? ActiveForm => active?.FormInstance;

    VbObject? IFormProgram.ScreenActiveForm => ScreenForm?.FormInstance;

    private VBWindowContext? ScreenForm => active?.MdiWorkspace?.FocusedChild?.Context ?? active;

    /// <summary>
    /// The control that has the focus in the active form's window: the first of the form's controls at or above the focused
    /// element, so a part of a control, a ComboBox's text box, is the ComboBox. Null when the focus is on none of them, as on a
    /// form with nothing that can take it (measured: Nothing, as the form's own ActiveControl is), and when no form is active.
    /// A hidden active form, which the last visible form hiding leaves, answers with the control it last had (#2437, #3920).
    /// </summary>
    /// <remarks>
    /// The live focus is read while the form is shown, as before #3920: a remembered control goes stale when the
    /// focused control unloads. Under an open menu it's the control the menu took it from. In an MDI window Screen follows focus into the active child (#7242).
    /// </remarks>
    public Avalonia.Controls.Control? ActiveControl
    {
        get
        {
            if (ScreenForm is { LettingGoOfFocus: true } unloading)
                // Its focus has gone to the form that comes next, but not yet from one MDI child to another (measured, #8063).
                return unloading.Window is MdiChildFrame ? null : (NextShown(unloading)?.Window as IRuntimeFormView)?.ActiveControl;
            if (ScreenForm?.Window is not { } window)
                return null;
            if (FormRoot.View(window) is { IsShown: false })
                return (window as IRuntimeFormView)?.ActiveControl;
            if (VBMenuBar.Underlying(Avalonia.Controls.TopLevel.GetTopLevel(window)?.FocusManager?.GetFocusedElement())
                    is Avalonia.LogicalTree.ILogical focused && VBFormRuntime.FindControl(window, focused) is { } live)
                return live;
            // The native focus comes back to a window later than its events do. VB6 reads the control all along (measured, #8063).
            return window is IRuntimeFormView { ActiveControl: { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } coming } view
                   && ReferenceEquals(view.FocusedControl, coming) && Avalonia.VisualTree.VisualExtensions.IsAttachedToVisualTree(coming) ? coming : null;
        }
    }

    // Screen.MousePointer, which every form shows while it is not 0 (#2431).
    private BuiltinTypes.VBCursorType screenPointer;

    /// <inheritdoc/>
    public void ScreenPointerChanged(BuiltinTypes.VBCursorType pointer)
    {
        screenPointer = pointer;
        foreach (var context in contexts.Values)
            if (context.Window is { } window)
                AvaloniaInterop.ScreenPointer.Apply(window, pointer);
    }

    /// <summary>
    /// Make <paramref name="form"/>'s default instance where its name is first read: its declarations and Initialize run
    /// inside the statement that read it, and an error in them is that statement's, for its own <c>On Error</c> to trap
    /// (measured, #822), as an error in a class's Initialize is the <c>New</c>'s.
    /// </summary>
    public async Task MakeDefaultInstance(ModuleInfo form)
    {
        var context = Open(form, existing: null);
        await context.InitializeAsync();
    }

    bool IFormProgram.IsMdiChild(ModuleInfo form) =>
        definitions.TryGetValue(form.Name, out var definition) && AvaloniaInterop.MenuMembers.IsMdiChild(definition);

    /// <inheritdoc/>
    public async Task<VbObject> MakeInstance(ModuleInfo form, Action<VbObject>? publish = null)
    {
        var context = Open(form, existing: null, defaultInstance: false);
        var instance = context.FormInstance!;
        publish?.Invoke(instance);
        // Initialize can call its own members. Hold the unfinished instance until New hands it to its statement.
        instance.RefCount++;
        try
        {
            await context.InitializeAsync();
        }
        finally
        {
            instance.RefCount--;
        }
        return instance;
    }

    /// <inheritdoc/>
    public void Terminated(VbObject form)
    {
        ExecutionContext.State.ClearPendingControls(form);
        if (contexts.Remove(form, out var context))
            context.CloseOnce();
        created.Remove(form);
    }

    /// <summary>
    /// Load <paramref name="form"/> if it isn't loaded, inside the statement that asked. Form_Load is an event, and its
    /// error is not the statement's: an <c>On Error</c> around <c>Load Form2</c>, <c>Form2.Show</c> or a use of one of its
    /// controls doesn't trap it (measured, #822), so it is reported as an error in any event is. A Load that unloads the
    /// form is the statement's error, though: 364, "Object was unloaded", whatever the use was (measured).
    /// </summary>
    public async Task Load(VbObject form)
    {
        if (form.FormLoaded)
            return;
        if (!contexts.TryGetValue(form, out var context))
            throw new NotImplementedException($"Load of {form.ClassName} is not implemented here (#822).");
        // An unloaded form's window is gone, as VB6 destroys it: it loads again in a new one, its controls as designed,
        // raising Load and not Initialize (measured).
        if (form.FormUnloaded)
            context = Open(form.ClassDef, existing: form);
        if (context.Window is MdiChildFrame child)
            await LoadMdiChild(child);
        else
            await context.LoadAsync();
        // End, Stop or a fault in Initialize or Load ended the run, and the event's boundary took that as a clean stop. The statement that wanted the form
        // goes no further, as after a procedure (BasicInterpreter.RunProcedure): its Show was "Cannot re-show a closed window", an error 51.
        if (IsOver)
            throw new Debugging.StopExecutionSignal();
        if (form.FormUnloaded)
            throw new VBRunTimeException(VBStandardError.ObjectWasUnloaded);
    }

    private async Task LoadMdiChild(MdiChildFrame child)
    {
        var definition = definitions.Values.First(form => Components.MDIFormRootClass.IsRoot(form.RootVBTypeName));
        var (_, value) = await interpreter.ReadVariable(interpreter.PrimaryModule.ModuleEnv, definition.Name);
        var parent = (VbObject)value.Value!;
        await Load(parent);
        if (child.Context.FormInstance is { FormLoaded: true })
            return;
        var context = contexts[parent];
        if (context.MdiWorkspace is not { } workspace)
            throw Running.MDIFormRunRefusal.For("MDI children in this form host");
        if (workspace.Unloading)
            throw Running.MDIFormRunRefusal.For("Loading a child while its MDI parent unloads");
        workspace.Add(child);
        await child.Context.LoadAsync();
        if (!finishing && child.Context.FormInstance is { FormLoaded: true } && context.AutoShowChildren)
            Show(child);
    }

    // A window for `form`, from the host, and its controls put into the instance: a new instance, or an unloaded one.
    private VBWindowContext Open(ModuleInfo form, VbObject? existing, bool defaultInstance = true)
    {
        if (!definitions.TryGetValue(form.Name, out var definition))
            throw new NotImplementedException($"{form.Name} has no form definition to run (#822).");
        var isMdiChild = AvaloniaInterop.MenuMembers.IsMdiChild(definition);
        if (!isMdiChild)
            VBLoader.CheckFormCanRun(definition);
        if (openForm is null)
            throw new NotImplementedException(existing is null
                ? $"{form.Name} is another form, and this host runs only the startup form so far (#822)."
                : $"{form.Name} is used after it has unloaded, and this host can't load it again yet (#822).");
        if (isMdiChild && !definitions.Values.Any(item => Components.MDIFormRootClass.IsRoot(item.RootVBTypeName)))
            throw Running.MDIFormRunRefusal.For("Form.MDIChild without an MDI form");
        var view = VBLoader.OpenWindow(definition, StandardLibrary, openForm);
        VBWindowContext context;
        try
        {
            context = view.Context;
            context.Attach(this, form, FormCodeText.WholeFile(definition), existing, defaultInstance);
            var instance = context.FormInstance!;
            view.SetContent(VBLoader.SpawnComponents(definition, ExecutionContext, instance.InstanceEnv, context.StandardLibrary, instance, this, context));
            context.HoldControlsUntilLoad();
        }
        catch
        {
            VBLoader.CloseRefusedWindow(view.CloseForm);
            throw;
        }
        context.CloseWindow = view.CloseForm;
        Register(context);
        return context;
    }

    /// <summary>
    /// Show a form modelessly. While a modal form is displayed that is 401, "Can't show non-modal form when modal form is
    /// displayed", for any form, one already shown and the modal form itself included (measured, #822).
    /// </summary>
    internal void Show(IFormView view)
    {
        if (modals.Count > 0)
            throw new VBRunTimeException(VBStandardError.CantShowNonModalFormWhenModalFormIsDisplayed);
        if (view is MdiChildFrame { Workspace.ParentForm: { IsShown: false } parent })
        {
            parent.Context.HiddenByCode = false;
            parent.ShowForMdiChild();
        }
        view.Context.HiddenByCode = false;
        view.ShowForm();
    }

    /// <summary>
    /// Hide a form. While a modal form is displayed, hiding any form other than the innermost raises 402, "Must close or
    /// hide topmost modal form first", without hiding or moving activation (console measurements, #4766). Visible = False
    /// hides a modeless form without that error (measured, #3936).
    /// </summary>
    /// <remarks>
    /// A modal form beneath the innermost one stays shown with 402 from Visible = False too. Its modal loop keeps
    /// waiting after the innermost form hides (measured in the IDE, native and p-code, #4766).
    /// </remarks>
    internal void Hide(IFormView view, bool reportModalError = true)
    {
        var underModal = modals.Count > 0 && !ReferenceEquals(modals[^1], view.Context);
        var modalBeneath = underModal && modals.Contains(view.Context);
        var modalError = underModal && (reportModalError || modalBeneath);
        if (modalError)
            throw new VBRunTimeException(VBStandardError.CodeMustCloseTopmostModalFormFirst);
        if (view is MdiChildFrame child)
        {
            child.Context.CheckMdiChildVisibility(reportModalError ? "Hide" : "Visible", showing: false);
            child.HideForm();
            return;
        }
        var next = ReferenceEquals(active, view.Context) ? NextShown(view.Context) : null;
        view.Context.HiddenByCode = true;
        view.HideForm();
        ActivateNext(next);
    }

    /// <summary>Shown, non-minimised windows, least recently activated first, for Continue to restack (#4667).</summary>
    public IReadOnlyList<object> ShownWindows()
    {
        var windows = new List<object>();
        foreach (var context in activationOrder)
            if (context.FormInstance is { FormLoaded: true }
                && context.Window is { } window
                && FormRoot.View(window) is { IsShown: true } view
                && view.Extent.State != Avalonia.Controls.WindowState.Minimized)
                windows.Add(window);
        return windows;
    }

    private VBWindowContext? NextShown(VBWindowContext leaving) =>
        activationOrder.LastOrDefault(context => !ReferenceEquals(context, leaving)
            && context.FormInstance is { FormLoaded: true } && FormRoot.View(context.Window) is { IsShown: true });

    private void ActivateNext(VBWindowContext? next)
    {
        if (next is null)
            return;
        // Own the transition even without a window manager; its activation notification is then harmless.
        Activated(next);
        if (FormRoot.View(next.Window) is { HeldBy: null } nextView)
            nextView.ActivateForm();
    }

    internal bool IsShowingModal(VBWindowContext context) => modals.Contains(context);

    /// <summary>An InputBox or a common dialog opens over the program's forms. Whatever the mouse holds there is let go, as with a MsgBox (#8932).</summary>
    internal void InputTaken()
    {
        foreach (var form in loaded.ToArray())
            if (FormRoot.View(form.FormWindow) is Avalonia.Controls.Control root)
                AvaloniaInterop.FocusMoves.InputTaken(root);
    }

    /// <summary>
    /// Show a form modally, as <c>Show vbModal</c> does (#822): every other form is held, taking no input, and the statement
    /// waits, running the program's events as they come, until the form is hidden, made invisible or unloaded. Then each
    /// form is held as it was before. All measured.
    /// </summary>
    /// <remarks>
    /// A displayed form raises 400 before any modal state changes, including a modal form showing itself (#4765,
    /// console measurements). A form shown then hidden can turn modal. A modal form that isn't displayed still raises
    /// 405; no console path to that error has been measured. Other forms' events go on: Form1's Timer ticks under Form2's
    /// modal form, in compiled code and in the IDE alike (measured).
    /// </remarks>
    internal async Task ShowModal(IFormView view, Avalonia.Controls.Window? owner)
    {
        if (view is MdiChildFrame)
            throw Running.MDIFormRunRefusal.For("Form.Show vbModal (MDI child)");
        if (view.IsShown)
            throw new VBRunTimeException(VBStandardError.FormAlreadyDisplayedCantShowModally);
        var context = view.Context;
        if (modals.Contains(context))
            throw new VBRunTimeException(VBStandardError.UnableToShowModalFormWithinThisContext);
        // Form1.Enabled reads False while Form2 is modal, and True again once it has gone (measured on the console). The
        // hold is apart from the form's own Enabled, so a form the program disabled stays so. A form an outer modal form
        // holds is freed while it is modal over it, and held again after. Modal forms nest, so putting back what each
        // form was held by undoes this one exactly.
        var held = new List<(IFormView View, IFormView? Before)>();
        foreach (var other in contexts.Values)
            if (FormRoot.View(other.Window) is { } otherView)
            {
                held.Add((otherView, otherView.HeldBy));
                otherView.HeldBy = ReferenceEquals(other, context) ? null : view;
                if (otherView is Avalonia.Controls.Control root)
                    AvaloniaInterop.FocusMoves.InputTaken(root);
            }
        modals.Add(context);
        var over = interpreter.BuiltIns.WatchRunEnd?.Invoke();
        var runtime = view as IRuntimeFormView;
        var window = runtime?.NativeWindow;
        var showInTaskbar = window?.ShowInTaskbar ?? false;
        var caller = interpreter.ActivationStack.LastOrDefault();
        var debug = caller is not null ? interpreter.DebugController : null;
        try
        {
            if (runtime is not null)
                runtime.ShowModalForm(owner);
            else
                view.ShowForm();
            var form = context.FormInstance!;
            await Events.WhileModal(() => form.FormLoaded && view.IsShown
                && over?.Invoke() != true, debug,
                caller is not null && debug is not null ? () => caller.PauseAtModalWait(debug) : null);
        }
        finally
        {
            if (window is not null)
            {
                runtime!.ClearModalOwner();
                window.ShowInTaskbar = showInTaskbar;
            }
            modals.Remove(context);
            foreach (var (otherView, before) in held)
                otherView.HeldBy = before;
            // Ownership can raise the owner above the previously active form. Return native focus to the form the
            // program already selected on hide/unload, after freeing it; its Activate event has already been queued.
            if (window is not null && active is { FormInstance.FormLoaded: true } next && !ReferenceEquals(next, context)
                && next.Window is IRuntimeFormView { IsShown: true, HeldBy: null, NativeWindow: not null } nextView)
                nextView.ActivateForm();
        }
        // The run ended under the modal form, by End, Stop or a fault: the statement after the Show never runs (measured
        // for End).
        if (Events.IsClosed || over?.Invoke() == true)
            throw new Debugging.StopExecutionSignal();
    }

    /// <summary>
    /// One of the program's windows has been activated (#994): Deactivate for the form Activate was last raised for, if it
    /// is still loaded, then Activate for this one. Measured on vb6.exe in the console, native and p-code:
    /// <list type="bullet">
    /// <item>both come after the statement that activated the form, a Show or a SetFocus, has returned, as messages Windows
    /// posts. So a Show raises its Resize first, inside the statement;</item>
    /// <item>a form hidden while it was active is given Deactivate, and one unloaded is not;</item>
    /// <item>leaving for another application raises nothing, and coming back raises nothing unless it is to another of the
    /// program's forms. So a window's deactivation is never reported, only which form is activated.</item>
    /// </list>
    /// A window a modal form holds is never activated, as Windows doesn't activate a disabled one, so its host doesn't
    /// report it.
    /// </summary>
    /// <param name="context">The form activated.</param>
    public void Activated(VBWindowContext context)
    {
        // A window whose form has unloaded can still report an activation, when that form is loaded again in another.
        if (ReferenceEquals(active, context) || context.Unloaded || context.FormInstance is not { FormLoaded: true })
            return;
        var previous = active;
        active = context;
        activationOrder.Remove(context);
        activationOrder.Add(context);
        // Posted: they wait for the handler that is running, the form's own Load included (measured, #8066), or for its DoEvents.
        // Win32 activates the window inside Show, and without this the pair ran there, before the statement after the Show;
        // headless, the activation comes after the handler anyway.
        using var posting = Events.Posting();
        // The focus is where it's going before the first of these events runs, and a handler that moves it on cuts none of them short (measured, #8063).
        using var together = Events.Together();
        // A UserControl the focus comes back to is entered before anything else (measured, #8063).
        if (context.Window is IRuntimeFormView returning)
            AvaloniaInterop.UserControlFocus.Entering(returning);
        // Own both ends of the control focus switch: native focus can arrive before or after activation (#3932).
        (previous?.Window as IRuntimeFormView)?.BlurControl();
        previous?.BlurForm();
        previous?.ExecuteFormEvent("Deactivate");
        context.ShowControls();
        context.EnterFirstControl();
        context.ExecuteFormEvent("Activate");
        context.FocusFirstControl();
        (context.Window as IRuntimeFormView)?.RestoreControlFocus();
        context.FocusFormWithoutControl();
    }

    /// <summary>A form has loaded: the program holds it until it unloads, as VB6's Forms does.</summary>
    internal void Loaded(VBWindowContext context)
    {
        var instance = context.FormInstance!;
        if (loaded.Exists(form => ReferenceEquals(form, instance)))
            return;
        loaded.Add(instance);
        interpreter.AddRef(Vb6Value.NewObject(instance));
    }

    /// <inheritdoc/>
    public IReadOnlyList<VbObject> LoadedForms => loaded;

    internal VBWindowContext[] LoadedMdiChildren(MdiWorkspace workspace) =>
        loaded.Select(form => contexts[form]).Where(context =>
            context.Window is MdiChildFrame child && ReferenceEquals(child.Workspace, workspace)).ToArray();

    /// <summary>
    /// A form has unloaded: the program lets go of it there, inside the statement that unloaded it, so a
    /// <c>Set Form2 = Nothing</c> after it raises Terminate before the next statement (measured, #822).
    /// </summary>
    internal async Task Unloaded(VBWindowContext context)
    {
        // The active form unloaded is given no Deactivate, and the form Windows activates next its Activate (measured, #994).
        if (ReferenceEquals(active, context))
        {
            active = null;
            ActivateNext(NextShown(context));
        }
        activationOrder.Remove(context);
        var instance = context.FormInstance!;
        var at = loaded.FindIndex(form => ReferenceEquals(form, instance));
        if (at < 0)
            return;
        loaded.RemoveAt(at);
        await interpreter.ReleaseRef(Vb6Value.NewObject(instance));
    }

    /// <summary>
    /// An unload is complete, the handler that unloaded the form having returned: the program ends there if no form is
    /// loaded (measured, #973). A form that loaded again meanwhile, in a new window, keeps it going.
    /// </summary>
    internal async Task Gone()
    {
        if (loaded.Count == 0 && !mainRunning)
            await FinishAsync();
    }

    // The program's end: the Terminates of the forms still held, in the order they were made (measured), then every
    // window closed.
    private async Task FinishAsync()
    {
        if (finishing)
            return;
        finishing = true;
        if (interpreter.StartupMainReturned && !interpreter.Ending)
            await interpreter.ReleaseProgramObjects();
        // #2496 measured project order between forms, reverse creation order within each form.
        var instances = created.ToList();
        if (formOrder.Count > 0)
            instances = instances.AsEnumerable().Reverse()
                .OrderBy(instance => formOrder.GetValueOrDefault(instance.ClassName, int.MaxValue)).ToList();
        foreach (var instance in instances)
            if (!instance.Terminated && contexts.TryGetValue(instance, out var context))
                await context.TerminateAsync();
        await interpreter.ReleasePredeclaredInstances();
        try
        {
            interpreter.FinishPrinting();
        }
        catch (Exception fault)
        {
            ended.TrySetException(fault);
        }
        finally
        {
            CloseAll();
            ended.TrySetResult();
        }
    }

    /// <summary>Close every form's window, as the program does when the run is ended from outside it.</summary>
    public void CloseAll()
    {
        ClosingForms = true;
        foreach (var context in contexts.Values.ToList())
            context.CloseOnce();
    }
}
