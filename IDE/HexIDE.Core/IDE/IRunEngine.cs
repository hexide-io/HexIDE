using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

/// <summary>
/// What runs a project inside the IDE when F5 starts it. The project runner claims the run, sets up and tears down the
/// debugger, and reports what happens; an engine builds the program and runs it. Add-ins' launches are the other way a
/// project runs: they go through the External Debug Session and never reach an engine.
/// </summary>
/// <remarks>
/// For each start the IDE calls <see cref="Runs"/>, <see cref="RefusesToStart"/> and <see cref="Prepare(ProjectDefinition)"/> in that order
/// on the UI thread. It asks <see cref="RefusesBreakpoint"/> on the UI thread even when there is no run.
/// </remarks>
public interface IRunEngine
{
    /// <summary>Whether this engine runs this project. When it does not, no start reaches the engine.</summary>
    bool Runs(ProjectDefinition project);

    /// <summary>
    /// Why this project cannot be started, in the words to show, or null when it can. Asked before the run is claimed, so
    /// a refusal leaves nothing to tear down: a project with no startup object is the case that needs this.
    /// </summary>
    string? RefusesToStart(ProjectDefinition project);

    /// <summary>
    /// Whether this engine refuses a new breakpoint on <paramref name="line"/> in the code window's whole
    /// <paramref name="text"/>. Line numbers are 1-based, including the file header. Defaults to allowing the breakpoint.
    /// </summary>
    bool RefusesBreakpoint(ProjectDefinition project, string text, int line) => false;

    /// <summary>
    /// Builds the program, after the run has been claimed and the debugger set up. A failure here is a start that never
    /// became a run, and comes back as <see cref="RunStart.Failed"/> rather than being thrown.
    /// </summary>
    /// <remarks>May begin the program, as a form's Load does, but must not wait for it to end.</remarks>
    RunStart Prepare(ProjectDefinition project);

    /// <summary>
    /// Builds the program as <see cref="Prepare(ProjectDefinition)"/> does, the way <paramref name="preparation"/> asks:
    /// Start With Full Compile asks for <see cref="RunPreparation.CompileEverythingFirst"/> (#7311).
    /// </summary>
    /// <remarks>
    /// An engine with no separate compile step needn't implement this. The default builds as F5 does, so Start With Full
    /// Compile starts the program as F5 would. The developer has already been asked about the project's code by then,
    /// whichever start it is.
    /// </remarks>
    RunStart Prepare(ProjectDefinition project, RunPreparation preparation) => Prepare(project);

    /// <summary>
    /// A running program met an error and carries on: an event procedure was abandoned and the form is still there. The
    /// host records it and shows it.
    /// </summary>
    event Action<RunFailure>? ErrorMet;

    /// <summary>
    /// Who answers an error nothing in the program handles, at the statement that raised it and before anything unwinds
    /// (#1011). It answers true for Debug, and false for End once it has ended the run. While it is null the program does
    /// not halt, and the error unwinds to be reported by <see cref="ErrorMet"/> or as what ended the run.
    /// </summary>
    Func<RunFailure, Task<bool>>? HaltHost { get; set; }

    /// <summary>
    /// The debugger of the programs this runs (#5616): the IDE's breakpoints, stepping, locals and Immediate window reach a
    /// program through it.
    /// </summary>
    HexIDE.Runtime.Debugging.IDebugController Debugger { get; }

    /// <summary>What the IDE's automation and tools read about the program this runs: its forms, menus and activity.</summary>
    IRunningProgram Program { get; }

    /// <summary>Which errors break into the debugger, from Tools → Options → General. Applied again at every start.</summary>
    HexIDE.Runtime.Debugging.ErrorTrapping ErrorTrapping { get; set; }
}

/// <summary>A program an engine has built.</summary>
public interface IEngineRun
{
    /// <summary>
    /// Runs the program until it has ended by any route, answering with the failure that ended it, or null for a clean
    /// end. Called once, after the run can be ended, so that <see cref="End"/> works from the program's first statement.
    /// </summary>
    Task<RunFailure?> RunToEndAsync();

    /// <summary>Ends the program, closing its windows, whatever state it is in. Harmless once it has ended.</summary>
    void End();
}

/// <summary>What ended a run or stopped it starting.</summary>
/// <param name="Text">The words to show.</param>
/// <param name="Location">Where the error was raised, or null when no statement raised it.</param>
public sealed record RunFailure(string Text, ErrorLocation? Location)
{
    /// <summary>
    /// The parser's own wording when the program failed to parse, or null. The IDE reads it as plain text: it decides
    /// whether the error dialog names the failing line, and <c>get_last_runtime_error</c> returns it as a string.
    /// </summary>
    public string? ParserDetail { get; init; }
}

/// <summary>What <see cref="IRunEngine.Prepare(ProjectDefinition)"/> answers: a program ready to run, or why there is none.</summary>
public sealed class RunStart
{
    private RunStart(IEngineRun? run, RunFailure? failure, IReadOnlyList<DeferredProcedure> deferred)
    {
        Run = run;
        Failure = failure;
        DeferredUntilFirstCall = deferred;
    }

    /// <summary>The program, or null when the start failed.</summary>
    public IEngineRun? Run { get; }

    /// <summary>Why the start failed, or null when it did not.</summary>
    public RunFailure? Failure { get; }

    /// <summary>
    /// The procedures that don't compile and that the engine left to raise their errors when they're first called (#7297).
    /// Empty when the engine left none, or doesn't say.
    /// </summary>
    public IReadOnlyList<DeferredProcedure> DeferredUntilFirstCall { get; }

    /// <summary>The start worked.</summary>
    public static RunStart Started(IEngineRun run) => new(run, null, []);

    /// <summary>
    /// The start worked, leaving <paramref name="deferredUntilFirstCall"/> to raise their errors when they're first called.
    /// </summary>
    /// <param name="run">The program.</param>
    /// <param name="deferredUntilFirstCall">The procedures left, in the order to list them. Copied.</param>
    public static RunStart Started(IEngineRun run, IEnumerable<DeferredProcedure> deferredUntilFirstCall) =>
        new(run, null, Array.AsReadOnly([.. deferredUntilFirstCall]));

    /// <summary>The start never became a run.</summary>
    public static RunStart Failed(RunFailure failure) => new(null, failure, []);
}

/// <summary>A procedure that doesn't compile, which a run started without (#7297). Its error is raised at its first call.</summary>
/// <param name="Member">
/// The procedure, as the call stack names it: its name, with the accessor for a property's, as in <c>Total(Get)</c>.
/// </param>
/// <param name="Text">The error's words.</param>
/// <param name="Location">Its module and the line the error is on, counted from the top of the file as the code window numbers it.</param>
public sealed record DeferredProcedure(string Member, string Text, ErrorLocation Location);

/// <summary>How a start asks an engine to build the program (#7311).</summary>
/// <param name="CompileEverythingFirst">
/// Compile all of the project's code before any of it runs, as VB6's Start With Full Compile does: code anywhere in the
/// project that doesn't compile fails the start, including code the run would never reach. F5 leaves this off, and an
/// engine may then report a procedure that doesn't compile only when it's first called.
/// </param>
public sealed record RunPreparation(bool CompileEverythingFirst);
