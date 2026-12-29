using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

/// <summary>
/// A run engine that runs nothing, for a test about what the IDE decides around a run rather than what a program does
/// (#3663). Each answer is set by the test, and it counts what it was asked, so a test can say the engine was or wasn't
/// reached. A test that needs a program to run uses <see cref="TestRunners.WithInterpreter"/> instead.
/// </summary>
internal sealed class StandInRunEngine : IRunEngine
{
    public event Action<RunFailure>? ErrorMet;

    public Func<RunFailure, Task<bool>>? HaltHost { get; set; }

    public HexIDE.Runtime.Debugging.IDebugController Debugger { get; } = Substitute.For<HexIDE.Runtime.Debugging.IDebugController>();

    public IRunningProgram Program { get; } = new EmptyRunningProgram();

    /// <summary>What the runner last set, as it does at every start.</summary>
    public HexIDE.Runtime.Debugging.ErrorTrapping ErrorTrapping { get; set; }

    /// <summary>Raises <see cref="ErrorMet"/>, as an engine does when a running program meets an error.</summary>
    public void Meets(RunFailure failure) => ErrorMet?.Invoke(failure);

    /// <summary>
    /// What <see cref="Runs"/> answers. Null by default, and then it runs what the project's type offers to run, as an
    /// engine does: an add-in's read-only project goes to a launch rather than to the engine.
    /// </summary>
    public bool? RunsIt { get; set; }

    /// <summary>What <see cref="RefusesToStart"/> answers. Null by default, which starts.</summary>
    public string? Refusal { get; set; }

    /// <summary>The failure <see cref="PrepareAsync"/> reports, or null for a start that becomes <see cref="Run"/>.</summary>
    public RunFailure? StartFailure { get; set; }

    public Action? OnPrepare { get; set; }

    /// <summary>What a start that works says it left for its first call (#7297).</summary>
    public IReadOnlyList<DeferredProcedure> Deferred { get; set; } = [];

    /// <summary>The run every successful <see cref="PrepareAsync"/> returns.</summary>
    public StandInRun Run { get; } = new();

    /// <summary>How many times the engine was asked to prepare a run.</summary>
    public int Prepared { get; private set; }

    public bool Runs(ProjectDefinition project) => RunsIt ?? project.Offers.Runs;

    public string? RefusesToStart(ProjectDefinition project) => Refusal;

    public bool RefusesBreakpoint(ProjectDefinition project, string text, int line) => false;

    /// <summary>Whether a start waits for the test to answer it, as one does that has to launch a process first.</summary>
    public bool TakesTime { get; set; }

    /// <summary>The starts that waited, in their order.</summary>
    public List<StandInStart> Starts { get; } = [];

    public Task<RunStart> PrepareAsync(RunRequest request, CancellationToken cancellation)
    {
        Prepared++;
        OnPrepare?.Invoke();
        if (TakesTime)
        {
            Starts.Add(new StandInStart(request, cancellation));
            return Starts[^1].Answer.Task;
        }
        return Task.FromResult(StartFailure is { } failure ? RunStart.Failed(failure) : RunStart.Started(Run, Deferred));
    }
}

/// <summary>A start that takes time (<see cref="StandInRunEngine.TakesTime"/>): the test answers it.</summary>
internal sealed record StandInStart(RunRequest Request, CancellationToken Cancellation)
{
    public TaskCompletionSource<RunStart> Answer { get; } = new();
}

/// <summary>The run a <see cref="StandInRunEngine"/> starts: it ends when the test says so.</summary>
internal sealed class StandInRun : IEngineRun
{
    public TaskCompletionSource<RunFailure?> Ended { get; } = new();
    public Action? OnRun { get; set; }
    public Action? OnEnd { get; set; }
    public int Ends { get; private set; }

    /// <summary>How many times it was run.</summary>
    public int Runs { get; private set; }

    public Task<RunFailure?> RunToEndAsync()
    {
        Runs++;
        OnRun?.Invoke();
        return Ended.Task;
    }

    public void End()
    {
        Ends++;
        OnEnd?.Invoke();
    }
}
