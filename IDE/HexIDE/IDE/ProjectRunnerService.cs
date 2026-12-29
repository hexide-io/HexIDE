using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Labs.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using HexIDE.Controls;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Utils;
using HexIDE.VisualDesigner;
using PropertyChanged.SourceGenerator;

namespace HexIDE.IDE;

public partial class ProjectRunnerService : IProjectRunnerService
{
    // The program window that was active when a Pause stop brought the IDE forward, for Continue to restore (#4262).
    private Window? _pauseWindow;
    internal IWindowRaiser WindowRaiser { get; set; } = new WindowRaiser();
    // Every open window. The desktop lifetime lists them too, but a headless session has no desktop lifetime.
    private static readonly HashSet<Window> opened = TrackWindows();

    private static HashSet<Window> TrackWindows()
    {
        var windows = new HashSet<Window>();
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
        Window.WindowClosedEvent.AddClassHandler<Window>((window, _) => windows.Remove(window));
        return windows;
    }

    private readonly IEventBus eventBus;
    private readonly IProjectManager projectManager;
    private readonly ILocalizationService localization;
    private readonly IDebugController debugController;
    private readonly IRunEngine runEngine;
    private readonly IBreakpointService breakpointService;
    private readonly WatchService watchService;
    private readonly RunScope runScope;
    private readonly ExternalDebugService? externalDebugger;
    private readonly DebugLaunchService? debugLaunches;
    private readonly IRunChoiceStore? runChoices;
    private readonly ChosenLaunchAnswer? chosenLaunch;
    private readonly IStatusBarService? statusBar;
    private readonly CodeTrust? trust;
    private readonly RunnerQuestion? runnerQuestion;
    private static readonly TimeSpan RunNoticeDuration = TimeSpan.FromSeconds(10);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ProjectDefinition, object> defaultNotices = new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ProjectDefinition, object> profileRunnerNotices = new();

    // A Run-To-Cursor target requested while IDLE — applied AFTER the run-start Reset (which clears the controller's
    // target), so the fresh run breaks at it. Consumed once in RunProject.
    private (DocumentIdentity Document, int Line)? _pendingRunTo;
    private int resumeRefusals;

    [Notify]
    [AlsoNotify(nameof(IsRunning), nameof(CanStartDefaultProject), nameof(CanStartDefaultProjectWithFullCompile), nameof(CanBreakProject), nameof(CanContinueProject), nameof(CanStepIntoProject), nameof(CanStepOverProject), nameof(CanStepOutProject), nameof(CanRunToCursor), nameof(CanEndProject), nameof(CanRestartProject))]
    private System.IDisposable? runHandle;

    public bool IsRunning => runHandle != null || externalDebugger?.IsActive == true;

    /// <summary>F5's kept answer of the chosen launch, for tests to see what it holds; null without add-in launches.</summary>
    internal ChosenLaunchAnswer? ChosenLaunch => chosenLaunch;

    /// <summary>Whether the first F5 in a project two runners can run asks which to use (#5917); false only in a test.</summary>
    internal bool AsksWhichRunner => runnerQuestion is not null;

    /// <inheritdoc />
    public event Action? RunStarting;

    /// <inheritdoc />
    public event Action<string>? StartFailed;

    /// <inheritdoc />
    public event Action<string>? RunFailed;

    /// <inheritdoc />
    public event Action<RunFailure>? ErrorMet
    {
        add => runEngine.ErrorMet += value;
        remove => runEngine.ErrorMet -= value;
    }

    /// <inheritdoc />
    public Func<RunFailure, Task<bool>>? HaltHost
    {
        get => runEngine.HaltHost;
        set => runEngine.HaltHost = value;
    }

    /// <inheritdoc />
    public ErrorLocation? FailureLocation => reportedFailure?.Failure.Location;

    private IReadOnlyList<DeferredProcedure> deferredUntilFirstCall = [];
    IReadOnlyList<DeferredProcedure> IProjectRunnerService.DeferredUntilFirstCall => runHandle is null ? [] : deferredUntilFirstCall;

    private (ProjectDefinition Project, RunFailure Failure)? reportedFailure;
    (ProjectDefinition Project, RunFailure Failure)? IProjectRunnerService.ReportedFailure => reportedFailure;

    private ErrorTrapping errorTrapping = SettingsDefaults.ErrorTrapping;
    public ErrorTrapping ErrorTrapping
    {
        get => errorTrapping;
        set
        {
            errorTrapping = value;
            ApplyErrorTrapping();
        }
    }

    // The engine sets its own debugger's trapping (#5616): the IDE's controller is a forwarder. A debugger from outside gets the
    // filters its launch names (#8925).
    private void ApplyErrorTrapping()
    {
        runEngine.ErrorTrapping = errorTrapping;
        if (externalDebugger is not null) externalDebugger.ErrorTrapping = errorTrapping;
    }

    // Raises a failure event, with where its error was raised readable while the handlers run (#955).
    private void Report(Action<string>? failed, RunFailure failure, ProjectDefinition project)
    {
        var previous = reportedFailure;
        reportedFailure = (project, failure);
        try { failed?.Invoke(failure.Text); }
        finally { reportedFailure = previous; }
    }

    /// <summary>
    /// The project currently running, or null when nothing is.
    /// </summary>
    /// <remarks>
    /// Separate from <c>RunHandle</c>, which is how a run is torn down. This is which project it is, and it
    /// is what scopes anything pushed into the run by name: the debug controller takes a bare module name,
    /// and a group's other project may hold a module called the same thing. Held in
    /// <see cref="RunScope"/> rather than here, because a code editor needs to read it and cannot depend on
    /// this service.
    /// </remarks>
    public ProjectDefinition? RunningProject
    {
        get => runScope.RunningProject;
        private set
        {
            _pauseWindow = null;
            if (ReferenceEquals(runScope.RunningProject, value)) return;
            runScope.RunningProject = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RunningProject)));
            if (value is null) runScope.End();
            else
            {
                runScope.Begin(projectManager.LoadedProjects.Contains(value) ? projectManager.LoadedProjects : [value]);
                RunStarting?.Invoke();
            }
        }
    }

    private readonly HexIDE.Projects.ArchiveProjectService? archives;

    private readonly ProjectToolchains? toolchains;
    private readonly IVb6ToolchainService? toolchainBuilder;

    public ProjectRunnerService(IEventBus eventBus,
        IProjectManager projectManager,
        ILocalizationService localization,
        IDebugController debugController,
        IBreakpointService breakpointService,
        WatchService watchService,
        RunScope runScope,
        IRunEngine runEngine,
        ContributedProjects? contributed,
        IVb6ToolchainService? toolchainBuilder,
        ExternalDebugService? externalDebugger = null,
        HexIDE.Projects.ArchiveProjectService? archives = null,
        DebugLaunchService? debugLaunches = null,
        IRunChoiceStore? runChoices = null,
        IStatusBarService? statusBar = null,
        CodeTrust? trust = null,
        RunnerQuestion? runnerQuestion = null,
        Func<HexIDE.Projects.IProjectService>? projects = null)
    {
        this.projects = projects;
        _ = opened;   // registers the tracker's handlers before a program opens its first window
        this.trust = trust;
        this.runnerQuestion = runnerQuestion;
        this.debugLaunches = debugLaunches;
        this.runChoices = runChoices;
        this.toolchainBuilder = toolchainBuilder;
        toolchains = contributed?.Toolchains;
        if (debugLaunches is not null && runChoices is not null)
        {
            chosenLaunch = new ChosenLaunchAnswer(debugLaunches, runChoices, projectManager);
            chosenLaunch.Forgotten += RequeryStart;
        }
        this.statusBar = statusBar;
        this.eventBus = eventBus;
        this.projectManager = projectManager;
        this.localization = localization;
        this.debugController = debugController;
        this.breakpointService = breakpointService;
        this.watchService = watchService;
        this.runScope = runScope;
        this.runEngine = runEngine;
        this.externalDebugger = externalDebugger;
        this.archives = archives;
        if (archives != null) archives.FocusChanged += RequeryStart;
        // What F5 starts for a project an add-in read is the launch its user chose, while that launch is registered.
        if (runChoices != null) runChoices.ChoiceChanged += _ => RequeryStart();
        if (debugLaunches != null) debugLaunches.LaunchesChanged += RequeryStart;
        if (toolchains != null) toolchains.Changed += RequeryStart;
        if (toolchainBuilder != null) toolchainBuilder.IsBuildingChanged += RequeryStart;
        if (externalDebugger is not null)
        {
            externalDebugger.ResumeGate = SaveEditsBeforeResumeAsync;
            externalDebugger.Changed += () =>
            {
                var running = externalDebugger.IsActive && externalDebugger.State is
                    HexIDE.Dap.DapSessionState.Starting or HexIDE.Dap.DapSessionState.Running or HexIDE.Dap.DapSessionState.Stopped;
                if (running && !externalRunTracked)
                {
                    runScope.Begin(projectManager.LoadedProjects);
                    externalRunTracked = true;
                    rememberedExternalStop = null;
                    RunStarting?.Invoke();
                }
                else if (!running && externalRunTracked)
                {
                    runScope.End();
                    externalRunTracked = false;
                    externalProject = null;
                }
                RememberExternalStop();
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsRunning)));
                // The toolbar's End is bound to its command, which asks again on this alone (#8330).
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CanEndProject)));
                CommandManager.InvalidateRequerySuggested();
            };
        }
        // Break/Continue toggle the debug state without touching `runningProject`, so re-query the run commands
        // when the controller pauses/resumes (otherwise the Break/Continue buttons stay stale).
        // This subscription precedes the view model's Pause notification, which raises the IDE (#4262).
        debugController.Stopped += info =>
        {
            runScope.FinishResume(applied: true);
            runScope.RememberStop(info);
            if (info.Reason == StopReason.Pause && externalDebugger?.IsActive != true)
            {
                var windows = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows ?? [];
                var active = windows.Concat(opened).FirstOrDefault(window => window.IsActive);
                _pauseWindow = active is not null && RunningProgram.Current.Form(active) is { IsRunning: true }
                    ? active : null;
            }
            else if (info.Reason != StopReason.Step) _pauseWindow = null;
            CommandManager.InvalidateRequerySuggested();
        };
        debugController.Continued += () =>
        {
            runScope.FinishResume(applied: debugController.State != DebugState.Stopped);
            CommandManager.InvalidateRequerySuggested();
        };
        debugController.ResumeRefused += _ =>
        {
            resumeRefusals++;
            runScope.FinishResume(applied: false);
        };
        debugController.EditsApplied += _ => runScope.FinishResume(applied: true);

        // A breakpoint toggled (in the gutter or via MCP) while a run is live takes effect immediately, matching
        // VB6 — push just that document's set to the controller. Launch-time application is ApplyBreakpoints().
        // (Persistence/load is UserSidecarService's job, on project open/save.)
        breakpointService.BreakpointsChanged += document =>
        {
            // Scoped to the project that is actually running. The controller is told a bare module name,
            // because a run is one project; so a toggle in a group's OTHER project, which may hold a module
            // of the same name, would otherwise move the running project's breakpoints.
            if (RunningProject is { } running && document.IsIn(running))
            {
                PushBreakpoints(document);
            }
        };

        // A break-type watch added / edited / removed while running takes effect immediately (VB6 evaluates watches
        // live). CollectionChanged also fires on an in-place Edit (the dialog re-inserts the row), so a type change
        // (Expression <-> Break-When-True/Changed) is picked up too.
        watchService.Watches.CollectionChanged += (_, _) =>
        {
            if (IsRunning)
                ApplyWatchBreaks();
        };

        // The code editor raises this when the user confirms VB6's "reset your project?" prompt after editing while
        // running (routed via the bus so the editor doesn't take a cyclic dependency on this service).
        eventBus.Subscribe<EndProjectRequestedEvent>(_ => EndProject());

        // A program can't outlive its project: New, Open and Remove Project, and a reload from the file, end the run once the
        // project goes. They have asked first (ProjectService.AskToEndProgram), and about saving after that, so Cancel at either
        // leaves the program as it was (#8483).
        projectManager.ProjectUnloaded += project =>
        {
            if (Runs(project))
                EndProject();
        };
    }

    /// <inheritdoc/>
    public bool Runs(ProjectDefinition project) => ReferenceEquals(RunningProject, project)
        || externalDebugger?.IsActive == true && ReferenceEquals(externalProject, project);

    private void OnIsRunningChanged() => CommandManager.InvalidateRequerySuggested();

    private void RequeryStart()
    {
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CanStartDefaultProject)));
        CommandManager.InvalidateRequerySuggested();
    }

    private bool externalRunTracked;

    // The project an add-in's debugger runs. A session from a launch file has none.
    private ProjectDefinition? externalProject;

    public string? CodeEditNote(bool edit = false) =>
        externalDebugger?.IsActive == true
            ? runScope.Note(externalDebugger.State == HexIDE.Dap.DapSessionState.Stopped, edit,
                savesOnResume: externalDebugger.AppliesSavedEditsOnResume)
            : runScope.Note(debugController.State == DebugState.Paused, edit, debugController.CurrentStop);

    private void PushBreakpoints(DocumentIdentity document)
    {
        var lines = breakpointService.GetBreakpoints(document);
        debugController.SetBreakpoints(document.Name, lines);
        var conditions = new Dictionary<int, string>();
        foreach (var line in lines)
            if (breakpointService.GetCondition(document, line) is { } condition)
                conditions[line] = condition;
        debugController.SetBreakpointConditions(document.Name, conditions);
    }

    private void PrepareResume()
    {
        if (RunningProject is not { } project || debugController.State != DebugState.Paused ||
            debugController.CurrentStop is not { } stop)
            return;

        foreach (var document in runScope.OfferEdits(project, stop))
            if (stop.TakesEditsOnResume)
                PushBreakpoints(document);
    }

    private void ResumeInBox(Action resume)
    {
        PrepareResume();
        resume();
        if (debugController.State != DebugState.Paused)
            runScope.FinishResume(applied: true);
    }

    private void ApplyBreakpoints(ProjectDefinition project)
    {
        // Full resync from the store (a document cleared since the last run must not keep a stale controller set —
        // Reset() preserves breakpoints), scoped to THIS project's own documents so a different loaded project
        // (a project group with a colliding module name) can't push its breakpoints onto this run.
        debugController.ClearBreakpoints();
        foreach (var form in project.Forms)
            PushBreakpoints(DocumentIdentity.For(form));
        foreach (var module in project.Modules)
            PushBreakpoints(DocumentIdentity.For(module));
    }

    // Push the current break-type watches to the gate. Watch-Expression (display) watches don't affect execution, so
    // only Break-When-True / Break-When-Changed are sent; every statement re-evaluates them against the executing
    // frame (inherently slow — that's true of VB6 break-watches too), so no break-types = full-speed run.
    private void ApplyWatchBreaks()
    {
        var specs = watchService.Watches
            .Where(w => w.Type is WatchType.BreakWhenTrue or WatchType.BreakWhenChanged)
            .Select(w => new WatchBreakSpec(w.Expression, w.Type == WatchType.BreakWhenChanged))
            .ToList();
        debugController.SetWatchBreaks(specs);
    }

    public void RunProject(ProjectDefinition projectDefinition, bool stepInto = false, bool fullCompile = false)
    {
        // The buttons are off by then, but a question answered late still comes here.
        if (IsRunning) return;
        if (!runEngine.Runs(projectDefinition))
        {
            Serilog.Log.Warning("{Project} was not run: {Contributor} read it, and the run engine does not run it",
                projectDefinition.Name, projectDefinition.ContributedBy);
            return;
        }
        // Code from outside this computer runs only once the developer says so, asked before anything is claimed or
        // built (#1121). The start resumes from here on a Yes.
        // The one engine registered today is the interpreter, which runs what HexIDE loaded and never reads the project's file. An
        // engine that does read it mustn't pass hexIdeRuns: the question has to name what the file's kept lines name too (#7964).
        if (AskFirst(projectDefinition, () => RunProject(projectDefinition, stepInto, fullCompile), hexIdeRuns: true))
            return;
        externalDebugger?.ClearSessionResult();
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());

        // An idle Run To Cursor's target belongs to this start alone. Taken here, so a start that fails leaves
        // nothing armed: it used to stay set when a syntax error stopped the start, and the next plain run paused at
        // that line as though at a breakpoint.
        var runTo = _pendingRunTo;
        _pendingRunTo = null;

        // A start that never became a run, reported as one, in VB6's words. It was a message box nothing recorded (#759).
        if (runEngine.RefusesToStart(projectDefinition) is { } refusal)
        {
            Report(StartFailed, new RunFailure(refusal, null), projectDefinition);
            return;
        }

        RunInEngine(projectDefinition, stepInto, runTo, fullCompile).ListenErrors();
    }

    private async Task RunInEngine(ProjectDefinition project, bool stepInto, (DocumentIdentity Document, int Line)? runTo,
        bool fullCompile)
    {
        // Claimed before anything can execute, not once the task is in hand: a breakpoint on the first statement of
        // Form_Load breaks while the form is still being loaded, and an editor asked to show the current-statement bar
        // needs to know which project is running by then.
        RunningProject = project;

        // Fresh debug session: clear any prior break/abort state, then apply the current breakpoints so the very first
        // statement can already be a break.
        debugController.Reset();
        ApplyBreakpoints(project);
        ApplyErrorTrapping();
        ApplyWatchBreaks();   // push Break-When-True/Changed watches so the run can break on them from line 1
        if (runTo is { } rt)   // an idle Run-To-Cursor: arm the target now that Reset has cleared it
            debugController.RunToCursor(rt.Document.Name, rt.Line);
        // F8-from-idle: arm step BEFORE the first statement runs, so the run breaks at line 1 (VB6 start-and-step).
        // Arming while Running (fresh Reset) simply sets the flag; the first gate breaks.
        if (stepInto)
            debugController.StepInto();

        // What stopped the start or ended the run, if anything did. Reported only once the run is torn down, so nothing reads as
        // running while the dialog is up.
        RunFailure? notStarted = null, failure = null;
        deferredUntilFirstCall = [];
        var mine = new EngineRun();
        current = mine;
        try
        {
            try
            {
                var starting = runEngine.PrepareAsync(
                    new RunRequest(project) { CompileEverythingFirst = fullCompile, Region = UserRegion.Culture }, mine.Start);
                // A start that takes time, as one that launches a process does. The project reads as running from here on, as
                // VB6 says [run] while it still compiles: End ends the start, and nothing else starts meanwhile. A start that
                // answers at once and fails never reads as running (#590).
                if (!starting.IsCompleted && !mine.Ended)
                    RunHandle = mine;
                var start = await starting;
                if (mine.Ended)
                {
                    // End came first, and something else may be running by now. The program this brings all the same never runs.
                    start.Run?.End();
                    return;
                }

                notStarted = start.Failure;
                if (start.Run is { } run)
                {
                    deferredUntilFirstCall = start.DeferredUntilFirstCall;
                    mine.Program = run;
                    if (RunHandle is null)
                        RunHandle = mine;
                    var running = run.RunToEndAsync();
                    mine.Settle();
                    failure = await running;
                }
            }
            catch (OperationCanceledException) when (mine.Ended)
            {
                // The start did what End asked of it.
            }
            finally
            {
                // The run ended by ANY route: it never started, it ran to completion, the user closed the running form or a
                // fault ended it. Tear the debug session down so a walk paused at a breakpoint is unwound and the controller
                // (and the editor's current-statement bar) return to a clean state. After End there's nothing left to do, and a
                // start that End cancelled may answer when the next run is under way, whose session this isn't.
                if (ReferenceEquals(current, mine))
                {
                    current = null;
                    debugController.Stop();
                    RunHandle = null;
                    RunningProject = null;
                }
            }

            if (notStarted is not null)
                Report(StartFailed, notStarted, project);
            else if (failure is not null)
                Report(RunFailed, failure, project);
        }
        finally
        {
            mine.Settle();
        }
    }

    // The start or the program that's under way in the engine, until it ends or End ends it.
    private EngineRun? current;

    /// <inheritdoc />
    public Task Starting => current?.Settled ?? Task.CompletedTask;

    /// <summary>One start in the engine and the program it brings, which End ends whichever of the two it finds.</summary>
    private sealed class EngineRun : IDisposable
    {
        private readonly CancellationTokenSource start = new();
        private readonly TaskCompletionSource settled = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal CancellationToken Start => start.Token;

        /// <summary>The program, once the start has brought it.</summary>
        internal IEngineRun? Program { get; set; }

        /// <summary>Whether End has ended it.</summary>
        internal bool Ended { get; private set; }

        /// <summary>Completes once the program runs, the start has failed and that's been reported, or End has ended it.</summary>
        internal Task Settled => settled.Task;

        internal void Settle() => settled.TrySetResult();

        public void Dispose()
        {
            if (Ended)
                return;
            Ended = true;
            if (Program is { } program)
                program.End();
            else
                start.Cancel();
            Settle();
        }
    }

    /// <summary>The files HexIDE is asking whether to run, while it asks; null otherwise. For automation to report.</summary>
    public IReadOnlyList<UntrustedFile>? AskingToRun => trust?.Asking;

    /// <summary>
    /// Whether <paramref name="project"/>'s start waits on the question <see cref="CodeTrust"/> asks: true when its code
    /// came from outside this computer and hasn't been allowed. <paramref name="start"/> runs again on a Yes. A No, or a
    /// start while the question is already up, starts nothing, and leaves no idle Run To Cursor armed.
    /// </summary>
    private bool AskFirst(ProjectDefinition project, Action start, bool hexIdeRuns = false)
    {
        if (trust?.Unapproved(project, hexIdeRuns) is not { Count: > 0 } files)
            return false;
        if (trust.Asking is null)
            Ask().ListenErrors();
        return true;

        async Task Ask()
        {
            if (await trust.AskAsync(project.Name, files) && !IsRunning)
                start();
            else
                _pendingRunTo = null;
        }
    }

    /// <summary>Whether an idle Run To Cursor is still waiting for a start. For tests.</summary>
    internal bool HasPendingRunToCursor => _pendingRunTo is not null;

    public void RunStartupProject(bool stepInto = false, bool fullCompile = false)
    {
        if (archives?.IsActive == true) return;
        if (projectManager.StartupProject is {} startupProject)
        {
            RunProject(startupProject, stepInto, fullCompile);
        }
    }

    /// <inheritdoc />
    public void StartDefaultProject()
    {
        if (archives?.IsActive == true) return;
        if (projectManager.StartupProject is not { } startupProject) return;
        var engineRuns = runEngine.Runs(startupProject);
        // One set of answers for this F5: whether to ask, and which launch is the default, both go by it.
        var claims = debugLaunches?.AskOnce(startupProject);
        if (AsksForRunner(startupProject, engineRuns, claims, StartDefaultProject)) return;
        if (runChoices?.GetMakeAndStart(startupProject) is { } choice)
        {
            var wasBuilding = toolchainBuilder?.IsBuilding == true;
            if (!TryFindInstalledToolchain(startupProject, choice, out var toolchain))
                FallBackFromToolchain(startupProject, toolchain, choice.Toolchain);
            else if (wasBuilding)
                NoticeBuildInProgress();
            else
                StartChosenToolchainAsync(toolchain, startupProject).ListenErrors();
            return;
        }
        if (LaunchChosenFor(startupProject, engineRuns, claims, out var unavailableProfileRunner, out _) is { } launch)
            StartContributedLaunch(launch, startupProject, noticeDefault: true, unavailableProfileRunner);
        else
        {
            RunProject(startupProject);

            // Entering Run mode updates the status bar. Show the profile's fallback notice after that update.
            NoticeProfileRunnerUnavailable(startupProject, unavailableProfileRunner);
        }
    }

    /// <inheritdoc />
    public (ProjectDefinition Project, IReadOnlyList<(string Name, ContributedDebugLaunch? Launch)> Runners, bool Asks)? GetStartupRunners()
    {
        if (archives?.IsActive == true || IsRunning || projectManager.StartupProject is not { } project) return null;
        var engineRuns = runEngine.Runs(project);
        var launches = debugLaunches?.For(project) ?? [];
        var question = runnerQuestion is not null && runChoices is not null
            ? debugLaunches?.RunnersToAsk(project, runChoices, engineRuns, out _, launches) : null;
        var names = NamesFor(project);
        var runners = new List<(string, ContributedDebugLaunch?)>();
        if (engineRuns)
            runners.Add((RunnerQuestion.NameOf(null, localization), null));
        foreach (var launch in question ?? launches)
            runners.Add((names[launch], launch));
        return (project, runners, runnerQuestion?.IsAsking == true || question is not null);
    }

    private RunnerNames NamesFor(ProjectDefinition project, ILocalizationService? strings = null) =>
        new(debugLaunches?.Launches ?? [], toolchains?.For(project) ?? [], strings ?? localization);

    /// <inheritdoc />
    public (ContributedDebugLaunch? Launch, string? UnavailableKey) GetDefaultRunner(ProjectDefinition project)
    {
        var launch = LaunchChosenFor(project, runEngine.Runs(project), debugLaunches?.AskOnce(project),
            out var unavailableProfileRunner, out var unavailableChoice);
        if (launch is not null) NoticeDefault(project, launch);
        return (launch, unavailableProfileRunner ?? unavailableChoice);
    }

    (string Caption, string? InstalledHeader)? IProjectRunnerService.GetDefaultMakeAndStart(ProjectDefinition project)
    {
        if (runChoices?.GetMakeAndStart(project) is not { } choice) return null;
        var registered = toolchains?.For(project) ?? [];
        var toolchain = toolchains is null ? null : MakeAndStartToolchains.Find(toolchains, registered, choice);
        var header = toolchain is null ? null : MakeAndStartToolchains.MenuEntries(registered, localization, debugLaunches?.Launches ?? [])
            .FirstOrDefault(entry => ReferenceEquals(entry.Toolchain, toolchain)).Header;
        var installedHeader = header is not null && toolchain?.Availability == ToolchainAvailability.Installed ? header : null;
        return (MakeAndStartToolchains.Caption(localization, toolchain, choice.Toolchain), installedHeader);
    }

    /// <inheritdoc />
    public void StartWithRunner(ProjectDefinition project, ContributedDebugLaunch? launch)
    {
        if (archives?.IsActive == true || IsRunning) return;
        if (launch is null)
            RunProject(project);
        else
            StartContributedLaunch(launch, project);
    }

    // The first F5 in a project two runners can run asks which to use, and keeps the answer as Run > F5 Runs does
    // (#5917, #6238). Cancel keeps nothing, so the next F5 asks again. The start that follows is F5's with a
    // stored choice, so the project, the launch's answer and the code's trust are checked again then.
    private bool AsksForRunner(ProjectDefinition project, bool engineRuns, Predicate<ContributedDebugLaunch>? claims, Action start)
    {
        if (runnerQuestion is null || debugLaunches is null || claims is null || runChoices is null) return false;
        if (runnerQuestion.IsAsking) return true;
        // Before any launch is asked: a project with a stored choice asks nothing here.
        if (runChoices.HasChoice(project)) return false;
        var offered = debugLaunches.Launches.Where(launch => claims(launch)).ToArray();
        if (debugLaunches.RunnersToAsk(project, runChoices, engineRuns, out var unavailableProfileRunner, offered) is not { } launches)
            return false;
        Ask().ListenErrors();
        return true;

        async Task Ask()
        {
            if (await runnerQuestion.AskAsync(project.Name, launches, engineRuns, NamesFor(project)) is not { } answer) return;
            runChoices.Set(project, answer.Launch?.Key);
            if (!ReferenceEquals(projectManager.StartupProject, project) || IsRunning) return;
            start();
            NoticeProfileRunnerUnavailable(project, unavailableProfileRunner);
        }
    }

    private void NoticeProfileRunnerUnavailable(ProjectDefinition project, string? key)
    {
        if (TakeProfileRunnerNotice(project, key) is { } message)
            statusBar?.SetTemporaryMessage(message, RunNoticeDuration);
    }

    private string? TakeProfileRunnerNotice(ProjectDefinition project, string? key) =>
        key is not null && profileRunnerNotices.TryAdd(project, new object())
            ? string.Format(localization.GetString("Str.Debug.RunWith.ProfileRunnerUnavailable"), key)
            : null;

    /// <inheritdoc />
    public void StartContributedLaunch(ContributedDebugLaunch launch, ProjectDefinition project) =>
        StartContributedLaunch(launch, project, noticeDefault: false);

    private void StartContributedLaunch(ContributedDebugLaunch launch, ProjectDefinition project, bool noticeDefault,
        string? unavailableProfileRunner = null, bool stopAtStart = false)
    {
        if (debugLaunches is null || archives?.IsActive == true || IsRunning) return;
        if (AskFirst(project, () => StartContributedLaunch(launch, project, noticeDefault, unavailableProfileRunner, stopAtStart)))
            return;
        externalDebugger?.ClearSessionResult();
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        externalProject = project;
        debugLaunches.StartAsync(launch, project, stopAtStart).ListenErrors();
        // Entering the external run state updates the status bar before the start asks for its configuration.
        if (noticeDefault) NoticeDefault(project, launch, unavailableProfileRunner);
    }

    /// <inheritdoc />
    public void StartMakeAndStart(IProjectToolchain toolchain, ProjectDefinition project)
    {
        if (archives?.IsActive == true || IsRunning) return;
        if (toolchainBuilder?.IsBuilding == true)
            NoticeBuildInProgress();
        else if (MakeAndStartToolchains.IsInstalled(toolchain))
            StartOnceAsync(toolchain, project).ListenErrors();
    }

    // One run, so a toolchain gone by the time the build reaches it is only reported: nothing else starts in its place.
    private async Task StartOnceAsync(IProjectToolchain toolchain, ProjectDefinition project)
    {
        if (StartAvailableToolchainAsync(toolchain, project) is { } start && await start == MakeAndStartOutcome.Unavailable)
            NoticeUnavailable(toolchain, toolchain.Id);
    }

    private Task<MakeAndStartOutcome>? StartAvailableToolchainAsync(IProjectToolchain toolchain, ProjectDefinition project) =>
        archives?.IsActive != true && !IsRunning && toolchainBuilder is { } builder
            ? builder.MakeAndStartAsync(project, toolchain) : null;

    private async Task StartChosenToolchainAsync(IProjectToolchain toolchain, ProjectDefinition project)
    {
        if (StartAvailableToolchainAsync(toolchain, project) is { } start &&
            await start == MakeAndStartOutcome.Unavailable && ReferenceEquals(projectManager.StartupProject, project))
            FallBackFromToolchain(project, toolchain, toolchain.Id);
    }

    private void FallBackFromToolchain(ProjectDefinition project, IProjectToolchain? toolchain, string id)
    {
        if (archives?.IsActive != true && !IsRunning)
            RunProject(project);
        NoticeUnavailable(toolchain, id);
    }

    private void NoticeUnavailable(IProjectToolchain? toolchain, string id) =>
        statusBar?.SetTemporaryMessage(
            string.Format(localization.GetString("Str.Debug.RunWith.Unavailable"),
                MakeAndStartToolchains.Caption(localization, toolchain, id)), TimeSpan.FromSeconds(10));

    private void NoticeBuildInProgress() =>
        eventBus.Publish(new StatusMessageEvent(localization.GetString("Str.StatusBar.BuildInProgress")));

    private bool TryFindInstalledToolchain(ProjectDefinition project, (string Owner, string Toolchain) choice,
        [NotNullWhen(true)] out IProjectToolchain? toolchain)
    {
        toolchain = toolchains is null ? null : MakeAndStartToolchains.Find(toolchains, toolchains.For(project), choice);
        return toolchain is not null && MakeAndStartToolchains.IsInstalled(toolchain);
    }

    // The effective F5 launch, from the user's choice or the project's add-in default. A choice whose launch is gone,
    // or no longer runs this project, falls back to the interpreter and says so; it stays chosen, for when the add-in
    // is back. The launch is asked now, whatever F5's state kept of its last answer.
    private ContributedDebugLaunch? LaunchChosenFor(ProjectDefinition project, bool engineRuns,
        Predicate<ContributedDebugLaunch>? claims, out string? unavailableProfileRunner, out string? unavailableChoice)
    {
        unavailableProfileRunner = null;
        unavailableChoice = null;
        if (chosenLaunch is null || claims is null) return null;
        if (chosenLaunch.Ask(project, engineRuns, claims, out var key, out unavailableProfileRunner) is { } launch)
            return launch;
        if (key is not null)
        {
            unavailableChoice = key;
            statusBar?.SetTemporaryMessage(
                string.Format(localization.GetString("Str.Debug.RunWith.Unavailable"), ContributedDebugLaunch.TitleOf(key)),
                TimeSpan.FromSeconds(10));
        }
        return null;
    }

    public void BreakCurrentProject()
    {
        if (externalDebugger?.IsActive == true) { _ = externalDebugger.CommandAsync("pause"); return; }
        // Break immediately while idle, otherwise at the next statement gate.
        debugController.Pause();
    }

    // A step with nothing running starts what F5 would, stopped where its code begins, after the questions F5 asks (#8927).
    private void StartStepping()
    {
        if (archives?.IsActive == true || projectManager.StartupProject is not { } project) return;
        var engineRuns = runEngine.Runs(project);
        var claims = debugLaunches?.AskOnce(project);
        if (AsksForRunner(project, engineRuns, claims, StartStepping)) return;
        var (launch, notice) = StepStart(project, engineRuns, claims, out var unavailableProfileRunner);
        if (launch is not null)
        {
            StartContributedLaunch(launch, project, noticeDefault: true, unavailableProfileRunner, stopAtStart: true);
            return;
        }
        if (engineRuns) RunProject(project, stepInto: true);
        // After the run, as entering it updates the status bar.
        if (notice is not null) statusBar?.SetTemporaryMessage(notice, RunNoticeDuration);
        else NoticeProfileRunnerUnavailable(project, unavailableProfileRunner);
    }

    /// <summary>The launch a step starts, or null for the IDE's own engine if that runs the project, with what the status bar is
    /// to say when it isn't what F5 would start.</summary>
    private (ContributedDebugLaunch? Launch, string? Notice) StepStart(ProjectDefinition project, bool engineRuns,
        Predicate<ContributedDebugLaunch>? claims, out string? unavailableProfileRunner)
    {
        unavailableProfileRunner = null;
        string runner;
        if (runChoices?.GetMakeAndStart(project) is { } choice)
        {
            // What a compiler made isn't followed by any debugger, so stepping has always been the engine's.
            if (engineRuns) return default;
            TryFindInstalledToolchain(project, choice, out var toolchain);
            runner = MakeAndStartToolchains.Caption(localization, toolchain, choice.Toolchain);
        }
        else if (LaunchChosenFor(project, engineRuns, claims, out unavailableProfileRunner, out _) is { } launch)
        {
            if (launch.Launch.StopAtStartArguments is not null) return (launch, null);
            runner = NamesFor(project)[launch];
        }
        else return default;
        return (null, string.Format(localization.GetString(engineRuns ? "Str.Debug.StepIn.InTheIde" : "Str.Debug.StepIn.Cannot"), runner));
    }

    /// <inheritdoc />
    public (ContributedDebugLaunch? Launch, string? Refusal) StepFromIdle
    {
        get
        {
            if (archives?.IsActive == true || IsRunning || projectManager.StartupProject is not { } project) return default;
            // Which one it is comes from the answer.
            if (GetStartupRunners() is { Asks: true }) return default;
            var engineRuns = runEngine.Runs(project);
            var (launch, notice) = StepStart(project, engineRuns, debugLaunches?.AskOnce(project), out _);
            return (launch, engineRuns ? null : notice);
        }
    }

    public void StepIntoProject()
    {
        if (externalDebugger?.IsActive == true) { _ = externalDebugger.CommandAsync("stepIn"); return; }
        // F8 (Step Into), VB6-faithful: from idle it starts the project and breaks at the first executed
        // statement; while paused it steps one statement; while running-not-paused it breaks at the next.
        if (!IsRunning)
            StartStepping();
        else if (debugController.State == DebugState.Paused)
            ResumeInBox(debugController.StepInto);
        else
            debugController.Pause();
    }

    public void StepOverProject()
    {
        if (externalDebugger?.IsActive == true) { _ = externalDebugger.CommandAsync("next"); return; }
        // Shift+F8 (Step Over): while paused, run any called procedure to completion and break at the next
        // statement in the current frame. From idle/running it behaves like Step Into (start-and-step / break next).
        if (!IsRunning)
            StartStepping();
        else if (debugController.State == DebugState.Paused)
            ResumeInBox(debugController.StepOver);
        else
            debugController.Pause();
    }

    public void StepOutProject()
    {
        if (externalDebugger?.IsActive == true) { _ = externalDebugger.CommandAsync("stepOut"); return; }
        // Ctrl+Shift+F8 (Step Out): while paused, run until the current procedure returns and break in its caller.
        // From idle/running it behaves like Step Into (start-and-step / break next).
        if (!IsRunning)
            StartStepping();
        else if (debugController.State == DebugState.Paused)
            ResumeInBox(debugController.StepOut);
        else
            debugController.Pause();
    }

    public void RunToCursorProject(DocumentIdentity document, int line)
    {
        if (externalDebugger?.IsActive == true)
        {
            if (document.AbsolutePath is { } path)
                // By its text, with short names expanded only where the walk keeps it on this computer: the document's folder
                // can have become a link to another computer since its project loaded, and GetFullPath reads through it (#6908).
                _ = externalDebugger.RunToCursorAsync(
                    new Uri(HexIDE.IO.LocalPath.ExpandedIfLocal(HexIDE.IO.LocalPath.FullPath(path))).AbsoluteUri, line);
            return;
        }
        // Run To Cursor (Ctrl+F8): a one-shot break at (module, line). Paused → arm + Continue; running → arm (breaks
        // when reached); idle → start the project and arm the target after the run-start sequence (a plain run, NOT
        // start-and-step — it runs freely to the cursor line).
        //
        // Deliberately NOT scoped to the running project, unlike the live breakpoint push and Set Next
        // Statement. Those act on a run that is already going; this one may START it, and from idle the
        // run that starts is the startup project's whatever document was pointed at. Refusing a document
        // in a sibling project would be the defensible rule, but this method has no channel to say so —
        // it returns void and is bound to a keystroke. Left as it was, and stated rather than hidden.
        if (!IsRunning)
        {
            _pendingRunTo = (document, line);
            RunStartupProject();
        }
        else if (debugController.State == DebugState.Paused)
        {
            ResumeInBox(() =>
            {
                debugController.RunToCursor(document.Name, line);
                debugController.Continue();
            });
        }
        else
        {
            debugController.RunToCursor(document.Name, line);
        }
    }

    public void ContinueProject()
    {
        if (externalDebugger?.IsActive == true) { _ = externalDebugger.CommandAsync("continue"); return; }
        // Steps retain the Pause window; only F5 restores it, once, before releasing the interpreter gate.
        var window = _pauseWindow;
        _pauseWindow = null;
        if (window is { IsVisible: true } && debugController.State == DebugState.Paused)
        {
            foreach (var other in RunningProgram.Current.ShownWindows(window))
                if (other is Window form && !ReferenceEquals(form, window))
                    WindowRaiser.Raise(form);
            window.Activate();
        }
        PrepareResume();
        debugController.Continue();
    }

    public (bool Moved, bool EditRefused) SetNextStatementProject(DocumentIdentity document, int line)
    {
        if (RunningProject is not { } project || !document.IsIn(project))
            return (false, false);

        var previousRefusals = resumeRefusals;
        PrepareResume();
        var moved = debugController.SetNextStatement(document.Name, line);
        runScope.FinishResume(applied: moved);
        return (moved, resumeRefusals != previousRefusals);
    }

    public void EndProject()
    {
        if (externalDebugger?.IsActive == true) { _ = externalDebugger.StopAsync(); return; }
        _pauseWindow = null;
        // Abort first so a paused interpreter unwinds via StopExecutionSignal, then cancel the token (closes the
        // window). Order matters: Stop() releases the break gate that Dispose()'s cancel alone cannot. Let go of the run before
        // either, since both can end it right here, and what follows its end is done below.
        var ending = current;
        current = null;
        debugController.Stop();
        RunHandle?.Dispose();
        // A start that hasn't answered yet, or a program that's still being built, has no handle.
        ending?.Dispose();
        RunHandle = null;
        RunningProject = null;
    }

    public void RestartProject()
    {
        if (externalDebugger?.IsActive == true) return;
        EndProject();
        RunStartupProject();
    }

    private void NoticeDefault(ProjectDefinition project, ContributedDebugLaunch launch, string? unavailableProfileRunner = null)
    {
        if (statusBar is null) return;
        if (runChoices?.HasChoice(project) != false || defaultNotices.TryGetValue(project, out _))
        {
            NoticeProfileRunnerUnavailable(project, unavailableProfileRunner);
            return;
        }

        if (TakeProfileRunnerNotice(project, unavailableProfileRunner) is { } profileNotice)
            statusBar.SetTemporaryMessage(profileNotice, RunNoticeDuration, () =>
                ReferenceEquals(projectManager.StartupProject, project) &&
                projectManager.LoadedProjects.Contains(project) && !runChoices.HasChoice(project) &&
                // Its add-in can have taken it out meanwhile, and F5 runs something else then.
                ReferenceEquals(debugLaunches?.Find(launch.Key), launch)
                    ? TakeDefaultNotice() : null);
        else if (TakeDefaultNotice() is { } message)
            statusBar.SetTemporaryMessage(message, RunNoticeDuration);

        string? TakeDefaultNotice() => defaultNotices.TryAdd(project, new object())
            ? string.Format(localization.GetString("Str.Debug.RunWith.Default"), launch.Title)
            : null;
    }

    // A launch's kept answer avoids calling add-in code at every edit; a start asks again.
    public bool CanStartDefaultProject
    {
        get
        {
            if (archives?.IsActive == true || IsRunning || projectManager.StartupProject is not { } project) return false;
            if (runChoices?.GetMakeAndStart(project) is { } choice && toolchainBuilder is { } builder &&
                TryFindInstalledToolchain(project, choice, out _))
                return !builder.IsBuilding;
            if (runEngine.Runs(project)) return true;
            return chosenLaunch?.CanStart(project, canAsk: runnerQuestion is not null) == true;
        }
    }
    public bool CanRunStartupProject => archives?.IsActive != true && !IsRunning && projectManager.StartupProject is { } project && runEngine.Runs(project);
    public bool CanStartDefaultProjectWithFullCompile => CanRunStartupProject;
    public bool CanBreakProject => externalDebugger?.IsActive == true
        ? !externalDebugger.IsBusy && externalDebugger.State == Dap.DapSessionState.Running && externalDebugger.ThreadId is not null
        : IsRunning && debugController.State == DebugState.Running;
    public bool CanContinueProject => externalDebugger?.IsActive == true
        ? !externalDebugger.IsBusy && externalDebugger.State == Dap.DapSessionState.Stopped && externalDebugger.ThreadId is not null
        : IsRunning && debugController.State == DebugState.Paused;
    // F8 works from idle (start-and-step, needs a startup project) or any running/paused state. From idle it's also enabled where
    // only a debugger that can't stop at the start runs the project, and then says so (#8927).
    public bool CanStepIntoProject => externalDebugger?.IsActive == true ? CanContinueProject
        : CanRunStartupProject || CanStartDefaultProject || IsRunning;
    public bool CanStepOverProject => CanStepIntoProject;
    public bool CanStepOutProject => CanStepIntoProject
        && (externalDebugger?.IsActive == true || debugController.CurrentStop is not { HasStatement: false });
    public bool CanRunToCursor => externalDebugger?.IsActive == true
        ? externalDebugger.CanRunToCursor
        : (CanRunStartupProject || IsRunning) && debugController.CurrentStop is not { HasStatement: false };
    public bool CanEndProject => IsRunning;
    public bool CanRestartProject => IsRunning && externalDebugger?.IsActive != true;

    /// <inheritdoc />
    public NoEngineStartup? StartupWithNoEngine =>
        !IsRunning && projectManager.StartupProject is { } project && !runEngine.Runs(project)
            ? DescribeNoEngineStartup(project)
            : null;

    private NoEngineStartup DescribeNoEngineStartup(ProjectDefinition project)
    {
        return new NoEngineStartup(project, debugLaunches?.For(project) ?? [])
        {
            NamesIn = strings => NamesFor(project, strings),
            MakeAndStartHeaders = MakeAndStartToolchains.MenuEntries(toolchains?.For(project) ?? [], localization, debugLaunches?.Launches ?? [])
                .Where(entry => entry.Toolchain.Availability == ToolchainAvailability.Installed)
                .Select(entry => entry.Header).ToArray(),
        };
    }
}
