using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using HexIDE.IDE;
using HexIDE.Runtime.AvaloniaInterop;
using System.Threading.Tasks;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Utils;
using Serilog;

namespace HexIDE.Runtime;

/// <summary>
/// A running form's handle on its program: the interpreter built from the project's modules, and the instance of the
/// form module the window shows (#822). The form is an object: its declarations and controls are the instance's, and
/// <c>Me</c> in its code is that instance, as it is for a class.
/// </summary>
public class VBWindowContext : IModuleExecutionRoot
{
    private readonly IBasicStandardLibrary standardLibrary;
    private BasicInterpreter? interpreter;

    /// <summary>Closes every file (#1145) and connection (#6394) the program has open: its end, however it ends.</summary>
    internal void CloseAtEnd() => interpreter?.BuiltIns.CloseAtEnd();
    private VbObject? instance;
    private bool formDeclarationsRun;
    internal ProjectElements.FormDefinition? FormDefinition { get; set; }
    internal MdiWorkspace? MdiWorkspace { get; set; }
    internal bool AutoShowChildren { get; set; } = true;
    internal MdiFormLayout? MdiLayout { get; set; }
    internal FormPictureBoxLayout? PictureBoxLayout { get; set; }
    internal FormStatusBarLayout? StatusBarLayout { get; set; }
    internal FormToolbarArrayLayout? ToolbarArrayLayout { get; set; }
    internal bool IsMdiForm => template?.IsMdiForm == true;
    internal string FormEventName(string eventName) =>
        (template ?? interpreter?.PrimaryModule)?.FormEventName(eventName) ?? $"Form_{eventName}";
    internal void ExecuteFormEvent(string eventName) => ExecuteSub(FormEventName(eventName));
    private bool handlersChecked;

    // Set once StartAsync begins. A started form's declarations run there and nowhere else, so an event can never run
    // them late, after Load has used the variables they would re-create (#1010 review).
    private bool started;
    private bool controlsStarted;
    private bool controlsShown;
    private bool controlShowRaised;
    private bool stoppingControl;
    private bool controlStopped;

    public ModuleExecutionContext ExecutionContext { get; private set; } = new();

    /// <summary>
    /// Runs this program's handlers one at a time, as VB6's single thread does (#766). One per run: every form of a
    /// program shares its program's (#822).
    /// </summary>
    public EventPump Events { get; private set; } = new();

    /// <summary>The program this form is one of, or null for a context that built its own interpreter (<see cref="SetCode"/>).</summary>
    public VBProgram? Program { get; private set; }

    // The form module this context's instance is made from: the program's primary module unless attached to another.
    private ModuleInfo? template;
    private bool defaultInstance = true;

    /// <summary>The library the program's built-ins reach the host through, from the startup form's window.</summary>
    internal IBasicStandardLibrary StandardLibrary => standardLibrary;

    public string Code { get; private set; } = "";

    /// <summary>The form module's own env: the template its instance is cloned from.</summary>
    public ExecutionEnvironment RootEnv { get; } = new();

    /// <summary>
    /// The window the form runs in, whose built-in members (Caption, Width, Hide and the rest) the form instance answers
    /// for after its own. Null for a context with no window, as a test's is.
    /// </summary>
    public Avalonia.Controls.Control? Window { get; init; }

    public static event Action<VBWindowContext, VBRunTimeException>? RunTimeError;

    public static event Action<VBWindowContext, VBCompileErrorException>? CompileError;

    /// <summary>
    /// An event procedure stopped on an exception that is not a VB6 error: a construct HexIDE does not
    /// implement (<see cref="NotImplementedException"/>), or a fault in the engine itself. Neither is
    /// trappable, so <c>On Error</c> never sees it and the procedure stops at that statement.
    /// </summary>
    /// <remarks>
    /// This used to reach only the log. The handler stopped part way and the program carried on, so
    /// nothing told the user that a statement had not run (#754). Whoever owns the run decides what a fault
    /// means for it. With nobody listening, it is logged and nothing else.
    /// </remarks>
    public static event Action<VBWindowContext, Exception>? Faulted;

    /// <summary>
    /// A Timer event's handler has finished, its outcome reported, an error included. Raised at the dispatch boundary, not
    /// when the Timer raised the event, which can queue the handler or return part way through it. Only the corpus smoke
    /// run listens, to wait for a startup Timer's first event (#4774).
    /// </summary>
    internal static event Action<VBWindowContext>? TimerEventFinished;

    /// <summary>
    /// The startup form's start has finished or stopped, before the host shows it. Only the corpus smoke run listens,
    /// to tell a start still in progress from a form that has finished loading but has yet to show (#6803).
    /// </summary>
    internal static event Action<VBWindowContext>? StartupFormFinished;

    public VBWindowContext(IBasicStandardLibrary standardLibrary)
    {
        this.standardLibrary = standardLibrary;
    }

    /// <summary>
    /// Compile the form's code, and the project's other modules, into a fresh interpreter. The form is the primary
    /// module, of kind <see cref="InterpreterModuleKind.Form"/>: a template, whose running instance this context makes
    /// on first use (#822). <paramref name="moduleName"/> is the form's name: the name the debug pause-gate reports and
    /// breakpoints are keyed by, and the name the instance is reached by from any module.
    /// <paramref name="debugController"/> is the per-session controller (null ⇒ no debugging, zero gate overhead).
    /// </summary>
    /// <param name="additionalModules">
    /// The project's other standard modules. Omitting these is not a missing nicety: without them a form
    /// cannot call <c>Module1.DoThing</c>, cannot read a <c>Public Const</c> declared in a <c>.bas</c>, and
    /// cannot reach a <c>Public</c> variable there — which is most non-trivial VB6, the moment F5 is
    /// pressed (hexide-io/HexIDE#220).
    /// </param>
    /// <param name="classModules">
    /// The project's class modules, so <c>New SomeClass</c> resolves from a form.
    /// </param>
    public void SetCode(string code, string moduleName = "Module1", Debugging.IDebugGate? debugController = null,
        Interpreter.AppInfo? appInfo = null,
        IReadOnlyList<(string Name, string Code)>? additionalModules = null,
        IReadOnlyList<(string Name, string Code)>? classModules = null)
    {
        Code = code;
        interpreter = new BasicInterpreter(standardLibrary, ExecutionContext, RootEnv, code, moduleName,
            additionalModules, classModules, InterpreterModuleKind.Form)
        {
            DebugController = debugController,
            Events = Events,
        };
        instance = null;
        formDeclarationsRun = false;
        handlersChecked = false;
        // What `App` reports. Null means no project behind this run (a bare context), and App then reports
        // empty rather than inventing an identity.
        if (appInfo is not null)
            interpreter.SetAppInfo(appInfo);
    }

    /// <summary>
    /// The interpreter this context built, so a test can assert what it was handed. Internal on purpose:
    /// which modules reach the interpreter is exactly what #220 got wrong, and it was observable from no
    /// public member — the failure showed up only as a form unable to call its own project's code.
    /// </summary>
    internal BasicInterpreter? Interpreter => interpreter;

    /// <summary>Whether this context belongs to the named run, for hosts listening to static runtime events.</summary>
    public bool IsInDebugSession(Debugging.IDebugGate controller, int session)
        => interpreter?.IsInDebugSession(controller, session) == true;

    /// <summary>The running form, an instance of the form module (#822), or null before <see cref="SetCode"/>.</summary>
    public VbObject? FormInstance => interpreter is null ? null : EnsureInstance();

    /// <summary>Where the form's controls go: its instance's own env, as a class instance's fields are in its own.</summary>
    public ExecutionEnvironment InstanceEnv => EnsureInstance().InstanceEnv;

    private VbObject EnsureInstance()
    {
        if (interpreter is null)
            throw new InvalidOperationException("The form has no code yet: SetCode comes first.");
        if (instance is null)
        {
            instance = defaultInstance
                ? interpreter.NewFormInstance(template ?? interpreter.PrimaryModule)
                : interpreter.NewUnboundFormInstance(template ?? interpreter.PrimaryModule);
            instance.FormWindow = Window;
            // The context's own hold, apart from the one the form's name has: in VB6 a loaded form is kept alive by
            // Forms, so `Set Form1 = Nothing` from a module clears the name and leaves the running form be (#1010
            // review). Without it, that Set terminated the instance under its own window. In a program, the program
            // holds a form while it's loaded instead (#822).
            if (Program is null)
                interpreter.AddRef(Vb6Value.NewObject(instance));
        }
        return instance;
    }

    /// <summary>
    /// Join <paramref name="program"/> as one of its forms (#822): its interpreter, its state and its pump, with an
    /// instance of <paramref name="form"/> made on first use, or <paramref name="existing"/>, an unloaded instance
    /// loading again in this window. <paramref name="code"/> is the text the program parsed for the form, its whole
    /// file (#273), which <see cref="Code"/> then reports as <see cref="SetCode"/>'s path does.
    /// </summary>
    internal void Attach(VBProgram program, ModuleInfo form, string code, VbObject? existing = null, bool defaultInstance = true)
    {
        Program = program;
        Code = code;
        interpreter = program.Interpreter;
        ExecutionContext = program.ExecutionContext;
        Events = program.Events;
        template = form;
        this.defaultInstance = defaultInstance;
        instance = existing;
        // An instance loading again has had its declarations and its Initialize: VB6 raises Load alone (measured).
        formDeclarationsRun = existing is not null;
        started = existing is not null;
        if (existing is not null)
            existing.FormWindow = Window;
    }

    internal void AttachControl(VBProgram program, ModuleInfo module)
    {
        Attach(program, module, "", new VbObject(module, module.ModuleEnv.Clone()) { FormLoaded = true, Interpreter = program.Interpreter });
        formDeclarationsRun = false;
        started = false;
        program.Interpreter.AddRef(Vb6Value.NewObject(instance!));
    }

    /// <summary>
    /// Make the instance's start before its load (#822): the modules' declarations, the form's own, then
    /// <c>Form_Initialize</c>, inside the walk that first used the form's name, as VB6 runs it (measured). An error in
    /// Initialize is the walk's, for its <c>On Error</c> to trap (measured), so it isn't caught here.
    /// </summary>
    internal async Task InitializeAsync()
    {
        var form = EnsureInstance();
        started = true;
        await EnsureDeclarations();
        await interpreter!.RaiseFormEvent(form, FormEventName("Initialize"));
    }

    /// <summary>
    /// Load the form (#822): its controls usable, the program holding it, then <c>Form_Load</c>, inside the walk that asked,
    /// as <c>Load</c>, <c>Show</c> or the first use of a control does in VB6 (measured). The window stays hidden.
    /// </summary>
    internal async Task LoadAsync()
    {
        var form = EnsureInstance();
        if (form.FormLoaded)
            return;
        form.FormLoaded = true;
        form.FormUnloaded = false;
        ExecutionContext.State.ClearPendingControls(form);
        Program?.Loaded(this);
        FormLoadChanged();
        // A UserControl's Initialize, ReadProperties and Resize are reported as any event's fault is (#4266).
        if (await Report(StartControls) == Outcome.Over)
            return;
        await Report(() => RaiseLoad(form));
    }

    private void FormLoadChanged()
    {
        if (Window is { } window)
            VBTimer.FormLoadChanged(window);
    }

    internal bool Loading { get; private set; }

    internal void CheckMdiChildVisibility(string member, bool showing)
    {
        // Visible = True already worked in Load and while the child was shown. Guard the newly reachable re-show.
        if (showing && (!shownSinceLoad || Window is not MdiChildFrame { IsShown: false }))
            return;
        if (Loading)
            throw Running.MDIFormRunRefusal.For($"Form.{member} during Form_Load (MDI child)", 7744);
        for (var walk = Events.Current; walk is not null; walk = walk.ReturnsTo)
            if (ReferenceEquals(walk.EventInstance, instance) && walk.Name is "Form_Activate" or "Form_Deactivate" or "Form_Resize")
                throw Running.MDIFormRunRefusal.For($"Form.{member} during {walk.Name} (MDI child)", 7744);
    }

    private async Task RaiseLoad(VbObject form)
    {
        Loading = true;
        try
        {
            await interpreter!.RaiseFormEvent(form, FormEventName("Load"));
        }
        finally
        {
            Loading = false;
        }
    }

    private bool initiallyFocused;

    internal void FocusFirstControl()
    {
        if (initiallyFocused || Window is null)
            return;
        initiallyFocused = true;
        // A child has just been shown inside the MDI window. Its content presenter must attach the controls before Focus.
        if (Window is MdiChildFrame { Workspace.ParentForm: { } parent })
            parent.UpdateLayout();
        // The first eligible tab stop takes the focus after Activate (#2436).
        FirstFocusableControl()?.Focus();
    }

    // With a UserControl on the form, not one inside it: its TabIndex is its own (#8063).
    internal Control? FirstFocusableControl() =>
        Window is null ? null
        : EnsureInstance().Controls is { } own && own.All.Any(UserControlMembers.IsUserControl) ? UserControlFocus.Stops(own).FirstOrDefault()
        : Window.GetLogicalDescendants().OfType<Control>()
            .Where(c => TabOrder.HasTabStop(c) && TabOrder.GetTabStop(c)
                && c is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
            .OrderBy(TabOrder.Get).FirstOrDefault();

    /// <summary>The form is shown for the first time: a UserControl that is to have its focus is entered before Activate (measured, #8063).</summary>
    internal void EnterFirstControl()
    {
        // An MDI form finds its child's controls too, and the child enters its own.
        if (!initiallyFocused && Window is IRuntimeFormView view && FirstFocusableControl() is VBUserControl first
            && ReferenceEquals(first.GetLogicalAncestors().OfType<IRuntimeFormView>().FirstOrDefault(), view))
            UserControlFocus.Entering(view, first);
    }

    private bool formFocused;

    internal void FocusFormWithoutControl(bool raiseEvent = true)
    {
        if (IsMdiForm || Window is null || Window.GetLogicalDescendants().OfType<Control>().Any(c =>
                c is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true }
                && FormControls.TryOf(c, out _)))
            return;
        formFocused = true;
        if (raiseEvent)
            ExecuteSub("Form_GotFocus");
    }

    internal void BlurForm()
    {
        if (!formFocused)
            return;
        formFocused = false;
        ExecuteSub("Form_LostFocus");
    }

    internal async Task ControlEvent(string name, IReadOnlyList<Vb6Value>? args = null)
    {
        await EnsureDeclarations();
        await interpreter!.RaiseFormEvent(EnsureInstance(), name, args);
    }

    private IEnumerable<VBUserControl> UserControls => EnsureInstance().Controls?.All.OfType<VBUserControl>()
        .OrderBy(AvaloniaInterop.UserControlMembers.Windowless) ?? Enumerable.Empty<VBUserControl>();

    // Keep each array in index order, including elements loaded out of order, without reordering other controls.
    private IEnumerable<VBUserControl> OrderedUserControls => UserControls
        .GroupBy(c => ControlArrayGroup.TryGetArrayOf(c, out var group) ? (object)group : c)
        .SelectMany(group => group.OrderBy(VBProps.GetIndex));

    internal async Task StartControls()
    {
        if (controlsStarted)
            return;
        controlsStarted = true;
        foreach (var control in UserControls)
        {
            if (control.Context is not { } context)
                continue;
            context.controlStopped = false;
            await control.InitializeInstance(context);
            await context.StartControls();
            await control.ReadProperties(context, new UserControlPropertyBag(control.SavedProperties));
            if (!AvaloniaInterop.UserControlMembers.Invisible(control))
                await control.ResizeAtCreation(context);
            control.ConnectContainerEvents();
        }
    }

    internal void ShowControls()
    {
        if (controlsShown)
            return;
        controlsShown = true;
        foreach (var control in OrderedUserControls)
            if ((!control.LoadedAtRunTime || control.IsVisible) && !AvaloniaInterop.UserControlMembers.Invisible(control))
                // An earlier element's Show can unload this one before its own is raised. HexIDE's choice, not measured (#7760).
                control.ShowWithContainer(() => FormControls.TryOf(control, out _));
    }

    private void BeginControlTeardown()
    {
        foreach (var control in UserControls)
        {
            control.BeginTeardown();
            control.Context?.BeginControlTeardown();
        }
    }

    // Track Show at dispatch even if the program has no Show handler.
    internal void RaiseUserControlShow(Func<bool>? when = null) =>
        Raise("UserControl_Show", () => null, when: when, onDispatch: () => controlShowRaised = true);

    private async Task StopControls(bool nested = false, bool standaloneUnload = false)
    {
        foreach (var control in OrderedUserControls)
            // A Terminate handler can unload a later element after OrderedUserControls has grouped it.
            if (FormControls.TryOf(control, out _))
                await StopControl(control, nested, standaloneUnload);
        // An object that Set put into the Tag of a ListView's item and the like ends with the form's controls, before the
        // statement after Unload (measured, #8913).
        var tags = EnsureInstance().Controls?.All.OfType<IHoldsTags>().SelectMany(control => control.Tags).ToArray() ?? [];
        foreach (var tag in tags)
            tag.Leave();
        if (tags.Length != 0)
            await interpreter!.FlushFrame([]);
        controlsStarted = false;
        controlsShown = false;
    }

    internal static async Task<bool> StopControl(VBUserControl control, bool nested = false, bool standaloneUnload = false)
    {
        if (control.Context is not { } context)
            return true;
        // An event handler can try to unload this element while its teardown is still running.
        if (context.stoppingControl)
            return false;
        // One already torn down, which a later element's Terminate can still unload, only leaves its array.
        if (context.controlStopped)
            return true;
        context.stoppingControl = true;
        try
        {
            // An element unloaded on its own takes the controls inside it with it, and a form unloaded later can't reach them.
            context.BeginControlTeardown();
            // #6584 measured inner Terminate order. #6685 measured inner Hide and the disconnected Terminate raise.
            if (nested)
                control.DisconnectContainerEvents();
            // #7710: Visible can be set in Form_Load while Show is still pending.
            if ((!standaloneUnload || context.controlShowRaised && control.IsEffectivelyVisible)
                && !AvaloniaInterop.UserControlMembers.Invisible(control))
                await control.HideAtUnload(context);
            await context.ControlEvent("UserControl_Terminate");
            await context.StopControls(nested: true, standaloneUnload: standaloneUnload);
            context.controlStopped = true;
        }
        finally
        {
            context.stoppingControl = false;
        }
        return true;
    }

    // Whether the window has been shown since the form loaded, and its extent when Resize was last raised (#994).
    private bool shownSinceLoad;
    private bool startupShowPending;

    /// <summary>Whether code last hid the form rather than showing it. The startup form then stays hidden when its Load ends (measured, #8066).</summary>
    internal bool HiddenByCode { get; set; }
    private (Avalonia.Size Size, Avalonia.Controls.WindowState State) resizedAt;

    /// <summary>
    /// The window has become visible (#994). The first time since the form loaded, that is Resize, raised inside the
    /// statement that showed it, as VB6 raises it before Show returns. Measured on vb6.exe in the console, native and p-code:
    /// a startup form raises Initialize, Load, one Resize, then Activate; <c>Load</c> alone raises no Resize; and a form shown
    /// again after <c>Hide</c> raises none, while one loaded again after <c>Unload</c> does.
    /// </summary>
    public void Shown()
    {
        if (instance is not { FormLoaded: true } || FormRoot.View(Window) is not { } view)
            return;
        RuntimePaint.PostForm(this, includePictures: true);
        if (shownSinceLoad)
        {
            // MDI children raise Resize on re-show even at the same extent (qi and #7256).
            if (Window is MdiChildFrame)
            {
                resizedAt = view.Extent;
                ExecuteFormEvent("Resize");
            }
            return;
        }
        ShowControls();
        shownSinceLoad = true;
        resizedAt = view.Extent;
        var startupShow = startupShowPending;
        startupShowPending = false;
        MdiLayout?.KeepRightBoxFormSize();
        MdiLayout?.ResizeClient();
        RaiseFormResize(startupShow);
        MdiLayout?.RaiseInitialResize();
        PictureBoxLayout?.Shown();
    }

    /// <summary>
    /// The window's size or state may have changed (#994): Resize, once the window has been shown since the form loaded,
    /// when its client size or state is not what it was when Resize was last raised. The window system reports a size more
    /// often than it changes one: showing a window reported it two or three times, each a Resize, where VB6 raises one.
    /// A size setter also reports while hidden (#1570), inside the assignment; Show still raises its own Resize.
    /// And a Move to the size the form has raises none in VB6 (measured).
    /// </summary>
    public void WindowResized(bool sizeSet = false, bool paintGrowth = false)
    {
        if ((!shownSinceLoad && !sizeSet) || instance is not { FormLoaded: true } || FormRoot.View(Window) is not { } view)
            return;
        // #7495: code's size changes are refused before this. What a person or the window system did is undone, not raised.
        if (MdiLayout is { HasRightPictureBox: true } fixedSize)
        {
            fixedSize.PutWindowSizeBack(StandardLibrary);
            return;
        }
        var now = view.Extent;
        if (now == resizedAt)
            return;
        // Mixed growth and shrinkage was not measured; keep its existing lack of Paint (#2389).
        var grew = now.Size.Width >= resizedAt.Size.Width && now.Size.Height >= resizedAt.Size.Height
            && (now.Size.Width > resizedAt.Size.Width || now.Size.Height > resizedAt.Size.Height);
        var restored = resizedAt.State == WindowState.Minimized && now.State != WindowState.Minimized;
        resizedAt = now;
        ResizeFormClient(preserveMdiScrollBars: true);
        if (shownSinceLoad && (restored || grew && (paintGrowth || sizeSet)))
            RuntimePaint.PostForm(this, includePictures: restored);
    }

    internal void ResizeFormClient(bool preserveMdiScrollBars)
    {
        var alignedResized = MdiLayout?.ResizeClient(preserveScrollBars: preserveMdiScrollBars);
        RaiseFormResize();
        if (alignedResized is not null)
            MdiFormLayout.RaiseResize(alignedResized);
        PictureBoxLayout?.ResizeClient(raiseEvents: true);
    }

    // #7861: Form_Resize reads the previous bar bounds, even if the handler has to resume on a later turn.
    private void RaiseFormResize(bool startupShow = false) => Raise(FormEventName("Resize"), () => null,
        startupShowResize: startupShow, statusBarLayout: StatusBarLayout);

    /// <summary>Run the form's Terminate, as the program does at its end for a form whose instance it still holds.</summary>
    internal async Task TerminateAsync() => await Report(() => interpreter!.FireTerminate(EnsureInstance()));

    // Set once the window has been closed, so the program's end and an unload never close it twice.
    private bool windowClosed;

    /// <summary>Close the window once, however many times the program asks.</summary>
    internal void CloseOnce()
    {
        if (windowClosed)
            return;
        windowClosed = true;
        FormLoadChanged();
        CloseWindow?.Invoke();
    }

    /// <summary>The window has closed, however it was asked to, so its Timers stop.</summary>
    internal void WindowClosed()
    {
        if (windowClosed)
            return;
        windowClosed = true;
        FormLoadChanged();
    }

    // This window's own: a form loaded again has a new window and context, and its object's flags are that one's.
    internal bool Unloaded { get; private set; }

    /// <summary>Whether the window's Timers run: from its form's Load to its Unload, shown or not (measured, #8066), and not once the
    /// program's end has closed it.</summary>
    internal bool RunsTimers => !Unloaded && !windowClosed && instance is { FormLoaded: true };

    /// <summary>Whether the form unloaded itself during its start, as <c>Unload Me</c> in Form_Load does.</summary>
    internal bool UnloadedDuringStart => Unloaded || instance is { FormUnloaded: true };

    /// <summary>
    /// Hold the form's controls until it loads. VB6 loads a form at the first use of one of its controls, even inside
    /// <c>Form_Initialize</c> (measured, #822), and so does HexIDE: a read of a held control asks for the load
    /// (<see cref="FormLoadNeeded"/>). Called once the controls are in the instance's env.
    /// </summary>
    public void HoldControlsUntilLoad() => HoldControls(EnsureInstance());

    private void HoldControls(VbObject form)
    {
        foreach (var location in form.InstanceEnv.variableToLocation.Values)
            if (ExecutionContext.State[location].Value is Avalonia.Controls.Control or ControlArrayGroup)
                ExecutionContext.State.MarkPendingControl(location, form);
    }

    /// <summary>How the host closes the form's window. Set as the form is started.</summary>
    public Action? CloseWindow { get; set; }

    // Set while QueryUnload and Unload run. An Unload from inside them does nothing, as in VB6 (measured).
    private bool unloading;

    /// <summary>The form is unloading, and a UserControl in it is being told that it lost the focus: ActiveControl is Nothing by then (measured, #8063).</summary>
    internal bool LettingGoOfFocus { get; private set; }


    // Set once the form has unloaded and until its Terminate has run, which waits for the handler that unloaded it.
    private bool terminatePending;

    /// <summary>
    /// Unload the form, as VB6 does (#973): <c>Form_QueryUnload</c>, then <c>Form_Unload</c>, each with a ByRef Cancel
    /// that keeps the form loaded. They run inside the statement that unloads, as a call does, and the statements after
    /// <c>Unload Me</c> run once they have. The window goes at once. Terminate, and the run's end with its last form, come
    /// once the handler that unloaded it has returned (measured, native and p-code).
    /// </summary>
    /// <remarks>
    /// An Unload of a form already unloaded, or from inside its own QueryUnload or Unload, does nothing: no event, no
    /// error, and no reload (measured). Inside the handlers the outer unload goes on.
    /// </remarks>
    /// <param name="mode">VB6's UnloadMode: 1 (vbFormCode) from <c>Unload</c>, 0 (vbFormControlMenu) from the close box.</param>
    /// <returns>Whether the form is now unloaded: false when a handler cancelled, or while the unload is still deciding.</returns>
    public async Task<bool> UnloadAsync(int mode)
    {
        if (interpreter is null)
            return true;
        var form = EnsureInstance();
        if (unloading || form.FormUnloaded)
            return form.FormUnloaded;
        // A form that isn't loaded unloads as nothing: one whose name was only read, or one still in its own Initialize.
        // No event, no error, and its instance stays (measured, #822).
        if (!form.FormLoaded)
            return true;
        // Unload Me in the Validate of a control being left (measured, #7947).
        if (validating > 0)
            throw new VBRunTimeException(VBStandardError.UnableToUnloadWithinThisContext);
        if (Window is MdiChildFrame { Workspace: { } childWorkspace })
            childWorkspace.CheckChildUnload();
        unloading = true;
        try
        {
            if (await Cancelled(form, FormEventName("QueryUnload"), mode))
                return false;
            if (MdiWorkspace is { } workspace && Program is { } program)
                await UnloadMdiChildren(workspace, program);
            if (await Cancelled(form, FormEventName("Unload"), null))
                return false;
        }
        finally
        {
            unloading = false;
        }
        await CompleteUnload(form);
        return true;
    }

    /// <summary>Whether this form has the code VB6 runs when the system ends the program: QueryUnload, which may refuse, or Unload.</summary>
    internal bool HasSystemEndCode(bool unloadToo) =>
        Handles(FormEventName("QueryUnload")) || unloadToo && Handles(FormEventName("Unload"));

    /// <summary>
    /// The system is ending the program: raise QueryUnload with UnloadMode 2 (vbAppWindows), and say whether the form refuses.
    /// A form already deciding whether to unload keeps the program too.
    /// </summary>
    internal async Task<bool> RefusesSystemEnd()
    {
        if (instance is not { FormLoaded: true } form)
            return false;
        if (unloading)
            return true;
        var refused = false;
        unloading = true;
        try
        {
            await Dispatch(async () => refused = await Cancelled(form, FormEventName("QueryUnload"), 2));
        }
        finally
        {
            unloading = false;
        }
        return refused;
    }

    /// <summary>The system is ending the program and no form refused: raise Unload, whose Cancel VB6 ignores there (measured).</summary>
    internal async Task RaiseUnloadAtSystemEnd()
    {
        if (instance is not { FormLoaded: true } form || unloading)
            return;
        unloading = true;
        try
        {
            await Dispatch(async () => await Cancelled(form, FormEventName("Unload"), null));
        }
        finally
        {
            unloading = false;
        }
    }

    private async Task UnloadMdiChildren(MdiWorkspace workspace, VBProgram program)
    {
        workspace.CheckChildUnload();
        var children = program.LoadedMdiChildren(workspace);
        workspace.Unloading = true;
        try
        {
            // VB6 asks all children in Forms order before running the first child's Unload (oracle PR #7076).
            foreach (var child in children)
                child.unloading = true;
            foreach (var child in children)
                if (await child.Cancelled(child.EnsureInstance(), child.FormEventName("QueryUnload"), 4))
                    throw Running.MDIFormRunRefusal.For("Form.QueryUnload Cancel (MDI child)");
            foreach (var child in children)
                if (await child.Cancelled(child.EnsureInstance(), child.FormEventName("Unload"), null))
                    throw Running.MDIFormRunRefusal.For("Form.Unload Cancel (MDI child)");
            foreach (var child in children)
                await child.CompleteUnload(child.EnsureInstance());
        }
        finally
        {
            foreach (var child in children)
                child.unloading = false;
            workspace.Unloading = false;
        }
    }

    private async Task CompleteUnload(VbObject form)
    {
        if (Window is IRuntimeFormView leaving)
        {
            // An Unload of the form in one of these does nothing, as in its own Unload (measured, #8063).
            var before = unloading;
            unloading = LettingGoOfFocus = true;
            try
            {
                await UserControlFocus.Unloading(leaving);
            }
            finally
            {
                unloading = before;
                LettingGoOfFocus = false;
            }
        }
        form.FormLoaded = false;
        Unloaded = true;
        FormLoadChanged();
        if (Window is { } unloaded)
            VBWinsock.FormUnloaded(unloaded);
        // Any Hide or Terminate handler can pump events before the next control reaches its own unload.
        BeginControlTeardown();
        await StopControls();
        form.FormUnloaded = true;
        form.FormUnloads++;
        HoldControls(form);
        // A form's own hide clears ownership first: Avalonia hides a window's owned windows with it, and an unloaded owner
        // must not take the modal form it owns off the screen (#4618 review).
        if (Window is IRuntimeFormView runtime)
            runtime.HideForm();
        else if (Window is not null)
            Window.IsVisible = false;
        if (Window is not null)
            AvaloniaInterop.RuntimeDrawing.Release(Window);
        terminatePending = true;
        if (Program is { } program)
            await program.Unloaded(this);
        Events.WhenIdle(() => FinishUnloadAsync(CloseWindow));
    }

    /// <summary>
    /// The last of an unload, once the handler that unloaded the form has returned: <c>Form_Terminate</c>, the form's
    /// fields released, then <paramref name="close"/> for its window. Runs once, and does nothing when no unload waits.
    /// </summary>
    public async Task FinishUnloadAsync(Action? close)
    {
        if (!terminatePending)
            return;
        terminatePending = false;
        // In a program the form's Terminate waits for its instance's release, or for the program's end, not its unload
        // (measured, #822). The program ends first if this was its last form, running the Terminates and closing every
        // window: a host whose run ends with the window would otherwise end it before them. Else the window goes now.
        if (Program is { } program)
        {
            await program.Gone();
            if (close is not null && !windowClosed)
            {
                windowClosed = true;
                close();
            }
            return;
        }
        await Report(() => interpreter!.FireTerminate(EnsureInstance()));
        close?.Invoke();
    }

    // Raise QueryUnload or Unload with Cancel passed by reference, and say whether the handler set it.
    private async Task<bool> Cancelled(VbObject form, string name, int? mode)
    {
        var state = ExecutionContext.State;
        var cancel = state.Alloc(new Vb6Value(0), Vb6Value.ValueType.Integer);   // so True put into it is -1 (measured, #8990)
        var args = new List<CallArg> { new(state[cancel], cancel) };
        if (mode is { } unloadMode)
            args.Add(new CallArg(new Vb6Value(unloadMode), null));
        await interpreter!.RaiseFormEvent(form, name, args);
        return state[cancel].Value is { } set && Convert.ToDouble(set, System.Globalization.CultureInfo.InvariantCulture) != 0;
    }

    /// <summary>
    /// The window's close box, pressed: true when the program now decides, through QueryUnload with UnloadMode 0 and then
    /// Unload, raised as any event is, so the window must stay open until it has, or when a modal form holds this one and the
    /// press is refused. False when there is no program to ask.
    /// </summary>
    public bool UnloadFromCloseBox()
    {
        if (interpreter is null || RunIsOver() || instance is null)
            return false;
        // Held by a modal form, the close box is refused, as VB6's disabled window ignores a click on it: nothing is
        // raised, the window stays, and the modal form comes forward (#822).
        if (FormRoot.View(Window) is { HeldBy: { } modal })
        {
            modal.ActivateForm();
            return true;
        }
        // Unloading, or unloaded with Terminate still to come: the window stays until that has run, and goes then. Closed
        // now, the run would end before Terminate (#1046 review).
        if (unloading || instance.FormUnloaded)
            return true;
        if (!instance.FormLoaded)
            return false;
        var form = instance;
        var unloads = form.FormUnloads;
        Events.Raise(FormEventName("QueryUnload"), async () =>
        {
            // A second press, queued behind the first, finds the form gone or going, or loaded again since, and asks nothing.
            if (form.FormUnloads != unloads || form.FormUnloaded || unloading)
                return;
            await Dispatch(async () => await UnloadAsync(0));
        });
        return true;
    }

    /// <summary>
    /// Start the form as VB6 starts its startup form, before its window is shown (measured, #822): the modules'
    /// declarations, then the form's own, then <c>Form_Initialize</c>, then <c>Form_Load</c>. An error in each is
    /// reported as one in any event is. The whole start is one dispatch, as one event's handler chain is, so a step armed
    /// before it (F8 from design mode) breaks on the first statement it reaches, Initialize's or Load's, and a step off
    /// the end of Initialize goes on into Load (#1010 review).
    /// </summary>
    /// <returns>
    /// Whether the form started, and so is to be shown.
    /// <list type="bullet">
    /// <item>A failure in the declarations ends the start. Every event after it would run on variables that were never
    /// declared, and declarations never run later than this.</item>
    /// <item>A run-time error in Initialize or Load leaves the run going, as one does in any event procedure
    /// (debugger-vb6-divergences D23), so the start goes on.</item>
    /// <item>A fault, End, or the debugger's Stop ends the run, and the start stops there: Load is not raised after a
    /// fault in Initialize. The owner's reaction to a fault arrives later, posted, so the start can't wait for it.</item>
    /// <item>A form that unloaded itself during Load is not shown. Its Terminate is still to run
    /// (<see cref="FinishUnloadAsync"/>), and the run ends silently, as VB6's does (measured).</item>
    /// </list>
    /// </returns>
    public async Task<bool> StartAsync()
    {
        try
        {
            if (interpreter is null)
                return false;
            var form = EnsureInstance();
            started = true;
            // The start holds the gate as any handler does, so an event that comes during Load waits for it (#766).
            return await Events.Run(FormEventName("Load"), async () =>
            {
                var session = interpreter.DebugController?.Session;
                var wasStartupDispatch = interpreter.InStartupDispatch;
                interpreter.InStartupDispatch = true;
                interpreter.DebugController?.NotifyDispatchStarted();
                try
                {
                    if (await Report(EnsureDeclarations) != Outcome.Completed)
                        return false;
                    if (await Report(() => interpreter.RaiseFormEvent(form, FormEventName("Initialize"))) == Outcome.Over || RunIsOver())
                        return false;
                    // A control or built-in member used in Initialize loaded the form there, and Load isn't raised again
                    // (measured, #822).
                    if (!form.FormLoaded && !form.FormUnloaded)
                    {
                        form.FormLoaded = true;
                        ExecutionContext.State.ClearPendingControls(form);
                        Program?.Loaded(this);
                        FormLoadChanged();
                        // Unreported, a refusal in a UserControl's ReadProperties ended the run with nothing said (#4266).
                        if (await Report(StartControls) == Outcome.Over || RunIsOver())
                            return false;
                        if (await Report(() => RaiseLoad(form)) == Outcome.Over)
                            return false;
                    }
                    // A form that unloaded itself in Load, as `Unload Me` there does, is not shown (measured, #1046 review). Loaded again
                    // since, it has another window.
                    var show = !RunIsOver() && !form.FormUnloaded && !Unloaded;
                    startupShowPending = show && !shownSinceLoad && !HiddenByCode;
                    return show;
                }
                finally
                {
                    interpreter.InStartupDispatch = wasStartupDispatch;
                    if (interpreter.DebugController?.Session == session)
                        interpreter.DebugController?.NotifyDispatchIdle();
                }
            });
        }
        finally
        {
            StartupFormFinished?.Invoke(this);
        }
    }

    private bool RunIsOver() => interpreter!.Ending || interpreter.DebugController?.IsAborting == true;

    private async Task EnsureDeclarations()
    {
        CheckControlHandlers();
        await interpreter!.RunModuleDeclarations();
        if (formDeclarationsRun)
            return;
        formDeclarationsRun = true;
        await interpreter.RunFormDeclarations(EnsureInstance());
    }

    // Checked on entry to this form, before declarations or Initialize, on both startup paths (#4205).
    private void CheckControlHandlers()
    {
        if (handlersChecked || FormDefinition is null)
            return;
        var form = EnsureInstance();
        var module = form.ClassDef;
        HashSet<ProcedureInfo>? ignoredHandlers = null;
        // A control the running form leaves out has no events, so a procedure of that name is an ordinary one (#8003).
        var omitted = FormDefinition.Components.FirstOrDefault(c => c.BaseClass is Components.FormComponentClass) is { } root
            ? Serialization.RepeatedControlNames.ForRuntime(FormDefinition, root) : null;
        foreach (var component in FormDefinition.Components)
        {
            if (component.BaseClass is Components.FormComponentClass)
                continue;
            var name = component.GetPropertyOrDefault(Components.VBProperties.NameProperty);
            if (name is not null && omitted?.Contains(name) == true)
                continue;
            foreach (var ev in component.BaseClass.Events)
            {
                if (!module.PrePass.Procedures.TryGetValue($"{name}_{ev.Name}", out var procedure) || procedure.IsFunction)
                    continue;
                var element = component.IsControlArrayElement;
                var parameters = procedure.Parameters;
                var offset = element ? 1 : 0;
                var countMatches = parameters.Count == ev.Arguments.Length + offset;
                var indexMatches = !element
                    || parameters.Count > 0 && parameters[0].DeclaredType == Vb6Value.ValueType.Integer && parameters[0].ByRef;
                if (countMatches && indexMatches && !TakesByReferenceWhatIsPassedByValue(ev, parameters, offset))
                    continue;
                // A whitespace-only Sub with the wrong argument count (#6318), or with the right one but taking by
                // reference an argument the event passes ByVal (#6457), lets the form run and is skipped when the event
                // is raised. An element's mismatched Index isn't measured with an empty body, so it stays refused.
                if ((!countMatches || indexMatches) && IsEmptyHandler(procedure))
                {
                    (ignoredHandlers ??= new(ReferenceEqualityComparer.Instance)).Add(procedure);
                    continue;
                }
                var line = procedure.Declaration?.Start.Line ?? 1;
                var error = new VBCompileErrorException(
                    "Procedure declaration does not match description of event or procedure having the same name") { Line = line };
                ErrorPlace.Note(error, module.Name, line, procedure.ContextName);
                Log.Error("Event procedure {Procedure} in {Module}, line {Line}: {Message}", procedure.Name, module.Name, line, error.Message);
                throw error;
            }
        }
        form.IgnoredControlHandlers = ignoredHandlers;
        handlersChecked = true;
    }

    // VB6 refuses a parameter taken by reference where the event passes the argument ByVal (measured, #6457). The
    // reverse, ByVal where the event passes by reference, is measured only for an element's Index (#4205), so an event's
    // own arguments aren't checked for it.
    private static bool TakesByReferenceWhatIsPassedByValue(
        Components.EventClass ev, IReadOnlyList<ParamInfo> parameters, int offset)
    {
        for (var i = 0; i < ev.Arguments.Length; i++)
            if (ev.Arguments[i].PassedByValue && parameters[offset + i].ByRef)
                return true;
        return false;
    }

    private bool IsEmptyHandler(ProcedureInfo procedure)
    {
        if (procedure.Declaration is not VB6Parser.SubStmtContext sub)
            return false;

        var header = sub.argList()?.Stop ?? sub.ambiguousIdentifier().Stop;
        var terminator = sub.END_SUB().Symbol;
        var start = OriginalOffset(header) + (header.StopIndex - header.StartIndex + 1);
        var end = OriginalOffset(terminator);
        // Read the original text: comments are hidden from the CST, and conditional compilation can blank whole lines.
        return Code.AsSpan(start, end - start).IsWhiteSpace();

        int OriginalOffset(Antlr4.Runtime.IToken token)
        {
            if (token.InputStream.Size == Code.Length)
                return token.StartIndex;
            var lineStart = 0;
            for (var line = 1; line < token.Line; line++)
                lineStart = Code.IndexOf('\n', lineStart) + 1;
            return lineStart + token.Column;
        }
    }

    public void ExecuteKeyboardEvent(string name, IReadOnlyList<Vb6Value> args, int writable, Action<int> completed)
    {
        if (IsMdiForm && name.StartsWith("Form_", StringComparison.OrdinalIgnoreCase))
        {
            completed(Convert.ToInt32(args[writable].Value));
            return;
        }
        if (interpreter is null)
            return;
        var unloads = EnsureInstance().FormUnloads;
        Events.Raise(name, async () =>
        {
            // A key left from before an unload isn't the reloaded form's.
            if (RunIsOver() || EnsureInstance() is var form && (form.FormUnloads != unloads || form.FormUnloaded))
                return;
            await Dispatch(async () =>
            {
                if (!started)
                    await EnsureDeclarations();
                var state = ExecutionContext.State;
                var slot = state.Alloc(args[writable], Vb6Value.ValueType.Integer);
                var callArgs = new List<CallArg>();
                for (var i = 0; i < args.Count; i++)
                    callArgs.Add(new CallArg(args[i], i == writable ? slot : null));
                await interpreter.RaiseFormEvent(EnsureInstance(), name, callArgs);
                completed(Convert.ToInt32(state[slot].Value));
            });
        });
    }

    // Validates running now, inside which the form can't be unloaded.
    private int validating;

    /// <summary>
    /// Runs a Validate handler, whose last argument is Cancel, for a move of the focus (#7947). <paramref name="completed"/> has
    /// whether it cancelled, or null when the handler never finished, as after an error it doesn't handle.
    /// </summary>
    internal void ExecuteValidate(string name, IReadOnlyList<Vb6Value> args, Action<bool?> completed)
    {
        var unloads = instance?.FormUnloads;
        Events.Raise(name, async () =>
        {
            bool? cancelled = null;
            try
            {
                if (instance?.FormUnloads == unloads)
                    cancelled = await RunValidate(name, args);
            }
            finally
            {
                completed(cancelled);
            }
        });
    }

    /// <summary>Runs a Validate handler for the statement that asked for it, ValidateControls, and says whether it cancelled.</summary>
    internal async Task<bool> ExecuteValidateAsync(string name, IReadOnlyList<Vb6Value> args) =>
        interpreter is not null && await Events.Run(name, () => RunValidate(name, args)) == true;

    private async Task<bool?> RunValidate(string name, IReadOnlyList<Vb6Value> args)
    {
        bool? cancelled = null;
        if (interpreter is null || RunIsOver() || EnsureInstance().FormUnloaded)
            return null;
        await Dispatch(async () =>
        {
            if (!started)
                await EnsureDeclarations();
            // Cancel is a Boolean, so 0.25 or 5 assigned to it is True.
            var values = args.ToList();
            var callArgs = args.Select((arg, i) => new CallArg(arg, null, i == args.Count - 1 ? new EditArgument(values, i) : null)).ToList();
            validating++;
            try
            {
                await interpreter.RaiseFormEvent(EnsureInstance(), name, callArgs);
            }
            finally
            {
                validating--;
            }
            cancelled = Convert.ToDouble(values[^1].Value, System.Globalization.CultureInfo.InvariantCulture) != 0;
        });
        return cancelled;
    }

    public async Task ExecuteEditEventAsync(string name, IList<Vb6Value> args)
    {
        if (interpreter is null) return;
        await Events.Run(name, async () =>
        {
            var form = EnsureInstance();
            if (RunIsOver() || form.FormUnloaded) return false;
            return await Dispatch(async () =>
            {
                if (!started) await EnsureDeclarations();
                var callArgs = new List<CallArg>();
                for (var i = 0; i < args.Count; i++)
                    callArgs.Add(new CallArg(args[i], null, new EditArgument(args, i)));
                await interpreter.RaiseFormEvent(form, name, callArgs);
            });
        });
    }

    private sealed record EditArgument(IList<Vb6Value> Arguments, int Index) : IByRefTarget
    {
        public Vb6Value.ValueType? DeclaredType => Arguments[Index].Type;
        public bool IsVariant => false;
        public Vb6Value Read() => Arguments[Index];
        public void Write(Vb6Value value) => Arguments[Index] = value;
    }

    public void ExecuteSub(string name, IReadOnlyList<Vb6Value>? args = null)
    {
        var argList = args is null ? null : new List<Vb6Value>(args);
        Raise(name, () => argList);
    }

    public void ExecuteEventByRef(string name, IReadOnlyList<Vb6Value> args, int byRefIndex, Action<Vb6Value> completed) =>
        Raise(name, () => args, byRefIndex: byRefIndex, completed: completed);

    /// <inheritdoc/>
    public void ExecuteSubIf(string name, IReadOnlyList<Vb6Value>? args, Func<bool> when)
    {
        var argList = args is null ? null : new List<Vb6Value>(args);
        Raise(name, () => argList, when: when);
    }

    /// <inheritdoc/>
    public void ExecuteEvent(string name, Func<IReadOnlyList<Vb6Value>> args, EventCoalescing coalescing = EventCoalescing.None, Func<bool>? when = null) =>
        Raise(name, args, coalescing, when: when);

    public async Task<int> CompareRowsAsync(string name, int row1, int row2, int cmp, int? index = null)
    {
        if (!Handles(name)) return cmp;
        if (!started) await EnsureDeclarations();
        var state = ExecutionContext.State;
        var argument = new Vb6Value(cmp);
        var result = state.Alloc(argument, Vb6Value.ValueType.Integer);
        // A sort raises Compare n log n times, so the slot is freed after each one rather than left for the run.
        try
        {
            var args = new List<CallArg> { new(new Vb6Value(row1), null), new(new Vb6Value(row2), null), new(argument, result) };
            if (index is { } element) args.Insert(0, new(new Vb6Value(element), null));
            await interpreter!.RaiseFormEvent(EnsureInstance(), name, args);
            return state[result].Value switch
            {
                short n => n,
                int n => n,
                _ => throw new NotImplementedException("MSFlexGrid.Compare Cmp conversion is not implemented (#1099)"),
            };
        }
        finally { state.Free(result); }
    }

    public async Task ExecuteControlEventAsync(string name, IReadOnlyList<CallArg> args)
    {
        if (interpreter is null)
            return;
        await EnsureDeclarations();
        await interpreter.RaiseFormEvent(EnsureInstance(), name, args);
    }

    /// <inheritdoc/>
    public bool Handles(string name) => interpreter is not null && EnsureInstance().HandlesEvent(name);

    /// <inheritdoc/>
    public void ExecuteTimer(string name, IReadOnlyList<Vb6Value>? args = null, Func<bool>? when = null)
    {
        var argList = args is null ? null : new List<Vb6Value>(args);
        // Each form instance and each Timer array element has its own ticks (#4785).
        var key = argList is { Count: > 0 } ? $"{name}({argList[0].Value})" : name;
        Raise(name, () => argList, EventCoalescing.Timer, key, when);
    }

    internal void ExecuteControlInput(string name, Func<Task> work)
    {
        if (interpreter is null)
            return;
        var unloads = instance?.FormUnloads ?? 0;
        Events.Raise(name, async () =>
        {
            var form = EnsureInstance();
            if (RunIsOver() || form.FormUnloads != unloads || form.FormUnloaded || Program is not null && !form.FormLoaded)
                return;
            await Dispatch(async () =>
            {
                if (!started)
                    await EnsureDeclarations();
                await work();
            });
        });
    }

    private void Raise(string name, Func<IReadOnlyList<Vb6Value>?> args,
        EventCoalescing coalescing = EventCoalescing.None, string? key = null, Func<bool>? when = null,
        int? byRefIndex = null, Action<Vb6Value>? completed = null, bool startupShowResize = false, Action? onDispatch = null,
        FormStatusBarLayout? statusBarLayout = null)
    {
        // An event raised before SetCode has no code to run, as when a form's controls fail to build and the
        // run is abandoned half way. It used to reach here anyway and log a NullReferenceException after the
        // real error, which read as a second fault (#590).
        if (interpreter is null)
            return;
        var form = EnsureInstance();
        if (onDispatch is null && !form.HandlesEvent(name))
        {
            statusBarLayout?.PlaceOutsideResize();
            return;
        }
        var unloads = form.FormUnloads;
        // The event is the form's: its own procedure of that name, run on its instance (#822). A context that was never
        // started, as a test's is, runs the declarations first; a started one ran them in StartAsync. The arguments are
        // worked out inside the dispatch, so one HexIDE can't work out is refused as the run's error (#974).
        async Task Work()
        {
            // An event that waited while the run ended runs nothing, and neither does one for a form that has unloaded,
            // whose window and controls VB6 has destroyed, or, in a program, one not loaded yet, which has none (#822).
            // The reload case was measured in VB6 for Form_LostFocus and Form_Deactivate only (#7748).
            if (RunIsOver() || form.FormUnloads != unloads || form.FormUnloaded || Program is not null && !form.FormLoaded)
                return;
            // Asked at its turn, not when it was raised (#1344).
            if (when is not null && !when())
                return;
            if (startupShowResize)
                interpreter.DebugController?.NotifyStartupShowResize();
            async Task InvokeHandler()
            {
                if (!started)
                    await EnsureDeclarations();
                onDispatch?.Invoke();
                var values = args();
                if (byRefIndex is not { } index)
                    await interpreter.RaiseFormEvent(form, name, values);
                else
                {
                    var state = ExecutionContext.State;
                    var slot = state.Alloc(values![index]);
                    try
                    {
                        var callArgs = new List<CallArg>();
                        for (var i = 0; i < values.Count; i++)
                            callArgs.Add(new CallArg(values[i], i == index ? slot : null));
                        await interpreter.RaiseFormEvent(form, name, callArgs);
                        completed!(state[slot]);
                    }
                    finally { state.Free(slot); }
                }
            }
            // Many controls paint themselves with Windows' own calls. A picture HexIDE can't draw costs nobody a result, so it doesn't end
            // the program, as what any other handler can't do does (#9245). A run-time error goes the way of every other.
            async Task InvokePaint()
            {
                if (await interpreter.PaintAsFarAsItGoes(InvokeHandler) is { } missing)
                    SayUnpainted(form.ClassDef, missing);
            }
            if (statusBarLayout is not null)
                await statusBarLayout.Resize(async () => await Dispatch(() => interpreter.RunOutsidePaint(InvokeHandler)) && !form.FormUnloaded);
            else
                await Dispatch(name == RuntimePaint.OwnPaint ? InvokePaint : () => interpreter.RunOutsidePaint(InvokeHandler));
            if (coalescing == EventCoalescing.Timer)
                TimerEventFinished?.Invoke(this);
        }

        // Typed in the Immediate window while paused, `Text1.Text = "x"` raises Text1_Change, which is refused there (see
        // Report). The refusal belongs to the statement typed, so it runs now rather than waiting for the paused handler.
        if (interpreter.SuppressUserProcedureCalls)
        {
            Work().ListenErrors();
            return;
        }
        // A tick left from before an unload doesn't stand for the reloaded form's own (#7748).
        if (coalescing == EventCoalescing.Timer && unloads > 0)
            key = $"{key ?? name} #{unloads}";
        // One handler at a time: at once if nothing runs or the running handler's own code raised it, else in turn (#766).
        Events.Raise(key ?? name, Work, coalescing, coalescing == EventCoalescing.Timer ? form : null);
    }

    // The classes of control that have been said to stay unpainted. A run makes its modules anew, so each run says it again.
    private static readonly ConditionalWeakTable<ModuleInfo, object> Unpainted = new();

    // On a line of its own in the Immediate window, once for each class of control. A made program has none, and says nothing.
    private void SayUnpainted(ModuleInfo control, NotImplementedException missing)
    {
        if (!Unpainted.TryAdd(control, control))
            return;
        Log.Warning(missing, "{Control} stays unpainted", control.Name);
        var at = ErrorLocation.Of(missing) is { } place ? $"{place.Module}, line {place.Line}: " : "";
        standardLibrary.DebugWrite($"{(standardLibrary.DebugColumn > 0 ? "\r\n" : "")}HexIDE can't paint {control.Name} yet, so it stays unpainted. {at}{missing.Message}\r\n");
    }

    internal Task DispatchInput(Func<Task> work) => Dispatch(work);

    internal Action<NotImplementedException>? PreviewDrawingRefusal { get; set; }

    internal void ReportDrawingRefusal(NotImplementedException refusal)
    {
        if (Events.IsClosed)
            return;
        if (PreviewDrawingRefusal is { } report)
            report(refusal);
        else
            Report(() => Task.FromException(refusal)).ListenErrors();
    }

    // How a piece of a dispatch ended: it finished; it stopped on a run-time or compile error, which was reported and
    // leaves the run going (D22, D23); or the run is over, after a fault, a cancellation, or the debugger's Stop.
    private enum Outcome { Completed, Reported, Over }

    // The event-dispatch boundary: one handler chain, its outcome reported, then the dispatch is idle. True when the
    // run carries on afterwards.
    private async Task<bool> Dispatch(Func<Task> work)
    {
        var session = interpreter?.DebugController?.Session;
        interpreter?.DebugController?.NotifyDispatchStarted();
        try
        {
            return await Report(work) != Outcome.Over;
        }
        finally
        {
            if (interpreter?.DebugController?.Session == session)
                interpreter?.DebugController?.NotifyDispatchIdle();
        }
    }

    // Every way a piece of event code can stop, reported as what it is.
    private async Task<Outcome> Report(Func<Task> work)
    {
        try
        {
            await work();
            return Outcome.Completed;
        }
        catch (VBRunTimeException e)
        {
            RunTimeError?.Invoke(this, e);
            return Outcome.Reported;
        }
        catch (VBCompileErrorException e)
        {
            CompileError?.Invoke(this, e);
            return Outcome.Reported;
        }
        catch (Debugging.StopExecutionSignal)
        {
            // Debugger Stop (End) unwinds via this signal. The interpreter entry points already swallow it;
            // this is the belt-and-suspenders at the run-window boundary so it never logs as an error.
            return Outcome.Over;
        }
        catch (Exception e)
        {
            Log.Error(e, "Unhandled exception during form execution");
            // Neither of these is a fault in the run. A cancellation is how a run being torn down reaches a
            // statement still waiting on it, such as a MsgBox. An ImmediateEvalException is the Immediate
            // window refusing to run an event procedure while paused: `Text1.Text = "x"` typed there raises
            // Text1_Change, which cannot run in break mode. The refusal is the Immediate window's answer, and
            // the paused run carries on.
            if (e is not (OperationCanceledException or Debugging.ImmediateEvalException))
                Faulted?.Invoke(this, e);
            return e is Debugging.ImmediateEvalException ? Outcome.Reported : Outcome.Over;
        }
    }
}
