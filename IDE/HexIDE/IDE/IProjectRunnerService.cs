using System.ComponentModel;
using HexIDE.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Debugging;

namespace HexIDE.IDE;

public interface IProjectRunnerService : INotifyPropertyChanged
{
    /// <summary>A new run has been claimed, before interpreter code can execute; also raised when an external session starts.</summary>
    event Action? RunStarting;

    /// <summary>
    /// Runs a project in the IDE. With <paramref name="fullCompile"/>, the engine is asked to compile all of the project's
    /// code before any of it runs, as VB6's Start With Full Compile does (#7311).
    /// </summary>
    void RunProject(ProjectDefinition projectDefinition, bool stepInto = false, bool fullCompile = false);

    /// <summary>
    /// The files HexIDE is asking whether to run, while the question is up (#1121). A start that asked starts nothing
    /// until it is answered Yes, and then starts by itself.
    /// </summary>
    IReadOnlyList<UntrustedFile>? AskingToRun { get; }
    /// <summary>
    /// Runs the startup project in the IDE, as Run To Cursor, Restart, Start With Full Compile and F8 from idle do. Only
    /// Start With Full Compile passes <paramref name="fullCompile"/>: VB6's other starts weren't measured (#7311).
    /// </summary>
    void RunStartupProject(bool stepInto = false, bool fullCompile = false);

    /// <summary>
    /// What F5 and Run &gt; Start do from idle: the startup project with the add-in launch its user chose for it, or in
    /// the IDE when there is none. A chosen launch that is gone, or no longer runs the project, leaves it to the IDE, and
    /// the status bar says so.
    /// </summary>
    void StartDefaultProject();

    /// <summary>The startup project's runner names in chooser order and whether F5 would ask, or null when a start is blocked.</summary>
    (ProjectDefinition Project, IReadOnlyList<(string Name, ContributedDebugLaunch? Launch)> Runners, bool Asks)? GetStartupRunners();

    /// <summary>F5's launch without asking, null for the IDE, with the key of an unavailable choice if any.</summary>
    (ContributedDebugLaunch? Launch, string? UnavailableKey) GetDefaultRunner(ProjectDefinition project);

    /// <summary>
    /// The caption of F5's make-and-start choice, or null when there is no such choice. The menu header is returned
    /// only when the toolchain is installed and offered under Start Once With.
    /// </summary>
    internal (string Caption, string? InstalledHeader)? GetDefaultMakeAndStart(ProjectDefinition project) => null;

    /// <summary>Starts a project with the given launch or, with null, in the IDE, without saving a choice.</summary>
    void StartWithRunner(ProjectDefinition project, ContributedDebugLaunch? launch);

    /// <summary>
    /// Runs a project under the External Debug Session with a launch an add-in contributed, once, whatever F5 runs for
    /// the project. Does nothing while something is running.
    /// </summary>
    void StartContributedLaunch(HexIDE.Debugging.ContributedDebugLaunch launch, ProjectDefinition project);

    /// <summary>Makes and starts the project once with the given toolchain while the IDE is idle.</summary>
    void StartMakeAndStart(IProjectToolchain toolchain, ProjectDefinition project);

    void BreakCurrentProject();
    void ContinueProject();
    void StepIntoProject();

    /// <summary>
    /// What a step starts with nothing running (#8927): an add-in's launch, or the IDE's own engine when both are null. Refusal is
    /// why it starts nothing although it isn't disabled, in the words the status bar has then. Neither says anything where a step asks
    /// which runner to use first.
    /// </summary>
    (ContributedDebugLaunch? Launch, string? Refusal) StepFromIdle => default;
    void StepOverProject();
    void StepOutProject();
    void RunToCursorProject(DocumentIdentity document, int line);
    /// <summary>Move the execution point and report whether the engine refused to take edits.</summary>
    (bool Moved, bool EditRefused) SetNextStatementProject(DocumentIdentity document, int line);
    void EndProject();
    void RestartProject();
    /// <summary>
    /// Whether F5 can start the startup project: one HexIDE read itself, or one an add-in read whose user chose a launch
    /// for it that is registered and runs it.
    /// </summary>
    bool CanStartDefaultProject { get; }
    /// <summary>Whether the IDE's own interpreter can run the startup project (<see cref="RunStartupProject"/>): one HexIDE read itself.</summary>
    bool CanRunStartupProject { get; }
    bool CanStartDefaultProjectWithFullCompile { get; }
    bool CanBreakProject { get; }
    bool CanContinueProject { get; }
    bool CanStepIntoProject { get; }
    bool CanStepOverProject { get; }
    bool CanStepOutProject { get; }
    bool CanRunToCursor { get; }
    bool CanEndProject { get; }
    bool CanRestartProject { get; }
    bool IsRunning { get; }
    ErrorTrapping ErrorTrapping { get; set; }

    /// <summary>
    /// The startup project, when nothing is running and no run engine runs it, with the launches add-ins offer for it; null
    /// otherwise. It is what a tool that needs an engine has to explain (#3514). Each launch is asked whether it runs the
    /// project every time this is read, so read it on the UI thread.
    /// </summary>
    NoEngineStartup? StartupWithNoEngine { get; }

    /// <summary>The running snapshot and documents edited since start, for automation replies.</summary>
    string? CodeEditNote(bool edit = false);

    /// <summary>
    /// The start under way in the engine: it completes once the program runs, <see cref="StartFailed"/> has been raised, or
    /// End has ended the start. Already completed when nothing is starting, so whoever starts a run awaits this straight after
    /// the call. While it hasn't completed the project reads as running (<see cref="IsRunning"/>).
    /// </summary>
    Task Starting { get; }

    /// <summary>
    /// A start that never became a run: a module the run loads has a syntax error, the project has no startup
    /// form, a Sub Main project has no usable Main or two of them, the startup form could not
    /// be built, or a Sub Main project's code could not be loaded. Raised with the text to show, before
    /// <see cref="Starting"/> completes: before the start call returns when the engine answers at once, and later when it has
    /// to launch a process first. Nothing is running afterwards.
    /// </summary>
    event Action<string>? StartFailed;

    /// <summary>
    /// A run that did start and was then ended by an error, with the text to show. Either Sub Main stopped on
    /// a compile or run-time error it did not handle, or the program hit something that is not a VB6 error
    /// at all: a construct HexIDE does not implement, or a fault in the engine (#754). Raised after the run
    /// has been torn down, so nothing is running when it arrives. A form's ordinary VB6 run-time error is
    /// not reported here: it leaves the run going, as VB6's does, until End is pressed.
    /// </summary>
    event Action<string>? RunFailed;

    /// <summary>
    /// A running program met an error and carries on: an event procedure was abandoned and the form is still there, until
    /// End is pressed. The failure gives the text to show and where the error was raised.
    /// </summary>
    event Action<RunFailure>? ErrorMet;

    /// <summary>
    /// Who answers an error nothing in the program handles, while the program waits at the statement that raised it
    /// (#1011). It answers true for Debug, and false for End once it has ended the run.
    /// </summary>
    Func<RunFailure, Task<bool>>? HaltHost { get; set; }

    /// <summary>
    /// Where the error that <see cref="StartFailed"/> or <see cref="RunFailed"/> is reporting was raised, for a handler to
    /// read while it runs; null at any other time, or when the error has no location (#955, #3960).
    /// </summary>
    ErrorLocation? FailureLocation => null;

    // The runner has already released the project when it reports a failed start or an ended run.
    internal (ProjectDefinition Project, RunFailure Failure)? ReportedFailure => null;

    /// <summary>
    /// The procedures the program now running was started without, since they don't compile (#7297). Each raises its error
    /// when it's first called. Empty when nothing runs in the IDE. For automation: the IDE itself says nothing, as VB6 doesn't.
    /// </summary>
    internal IReadOnlyList<DeferredProcedure> DeferredUntilFirstCall => [];

    /// <summary>The project currently running, or null when nothing is.</summary>
    ProjectDefinition? RunningProject { get; }

    /// <summary>
    /// Whether the program that runs or is stopped is <paramref name="project"/>'s, in the IDE or in an add-in's debugger. It ends
    /// once that project is unloaded.
    /// </summary>
    bool Runs(ProjectDefinition project) => ReferenceEquals(RunningProject, project);
}

/// <summary>A startup project no run engine runs, and what can run it instead.</summary>
/// <param name="Project">The project.</param>
/// <param name="Launches">The launches add-ins offer for it, in the order the Run menu lists them. Empty when none does.</param>
public sealed record NoEngineStartup(ProjectDefinition Project, IReadOnlyList<HexIDE.Debugging.ContributedDebugLaunch> Launches)
{
    internal IReadOnlyList<string> MakeAndStartHeaders { get; init; } = [];

    /// <summary>What the launches are called in a language, or null for their plain names.</summary>
    internal Func<HexIDE.Localization.ILocalizationService, HexIDE.Debugging.RunnerNames>? NamesIn { get; init; }
}
