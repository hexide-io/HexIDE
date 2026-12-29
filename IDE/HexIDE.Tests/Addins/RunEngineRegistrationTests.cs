using System.Reflection;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Infrastructure;
using NSubstitute.ClearExtensions;

namespace HexIDE.Tests.Addins;

/// <summary>
/// Who may register the engine that runs projects, what the IDE holds while none is registered, and how a registration is
/// withdrawn (#5616). The engine runs the developer's code in the IDE's process, so this is deny by default, and a
/// withdrawal must never wait on the UI thread, which may itself be waiting on the thread that disposes the handle.
/// Each test reads what the IDE then holds, not only what the call returned.
/// </summary>
public sealed class RunEngineRegistrationTests : IDisposable
{
    private readonly IRunningProgram programBefore = RunningProgram.Current;
    private readonly string root = Path.Combine(TestRunDirectory.Root, "hexide-run-engine-" + Guid.NewGuid().ToString("N"));
    private WeakReference? probeContext;

    public void Dispose()
    {
        RunningProgram.Current = programBefore;
        DuplicateAddinTests.WaitForProbeUnload(probeContext);
        try { Directory.Delete(root, true); } catch { /* best effort: Windows may still hold the loaded probe */ }
    }

    private static AddinOrigin Owner(string id) => new(id, "Owner " + id) { IsComposed = true };

    private static RegistrationGrant Grant(string id, bool engine = true) => new(id, Composed: true) { RunEngine = engine };

    private static AddinRunEngineService Service(params RegistrationGrant[] grants) =>
        new(() => new RunEngineServices(Substitute.For<IProgramHost>(), Substitute.For<IProgramDialogWindows>(), () => false, () => false))
        {
            Grants = grants,
        };

    private static HexIdeHost Ide(AddinRunEngineService? engines, IAddinRegistry? addins = null) =>
        new(null!, null!, null!, addins!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService(), engines);

    internal static IRunEngine Engine()
    {
        var engine = Substitute.For<IRunEngine>();
        engine.Debugger.Returns(Substitute.For<IDebugController>());
        engine.Program.Returns(Substitute.For<IRunningProgram>());
        engine.Runs(default!).ReturnsForAnyArgs(true);
        engine.RefusesToStart(default!).ReturnsForAnyArgs((string?)null);
        return engine;
    }

    private static ProjectDefinition Project()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        project.AddModule(new ModuleDefinition(project, "Module1", ModuleKind.StandardModule));
        return project;
    }

    private static ProjectRunnerService Runner(IRunEngine engine, IDebugController debugger) =>
        TestRunners.WithEngine(engine, Substitute.For<IEventBus>(), Substitute.For<IProjectManager>(),
            Substitute.For<ILocalizationService>(), debugger, Substitute.For<IBreakpointService>(), new WatchService(), new RunScope());

    // A run that goes on until it's ended.
    private sealed class HeldRun(List<string> calls) : IEngineRun
    {
        private readonly TaskCompletionSource<RunFailure?> ended = new();

        public Task<RunFailure?> RunToEndAsync() => ended.Task;

        public void End()
        {
            calls.Add("End");
            ended.TrySetResult(null);
        }
    }

    [AvaloniaFact]
    public void An_owner_with_no_grant_is_refused_through_its_own_host()
    {
        var engines = Service(Grant("granted"), Grant("themes-only", engine: false));
        var made = 0;
        Func<RunEngineServices, IRunEngine> factory = _ => { made++; return Engine(); };

        // The member is on every add-in's host, so the grant is what refuses it.
        var stranger = new AddinOwnedHost(Ide(engines), null!, Owner("stranger"));
        FluentActions.Invoking(() => stranger.RegisterRunEngine(factory))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner stranger isn't one HexIDE lets run projects.");
        FluentActions.Invoking(() => engines.Register(factory, Owner("themes-only")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner themes-only isn't one HexIDE lets run projects.");
        // A package naming itself as the composed provider holds no composed grant.
        FluentActions.Invoking(() => engines.Register(factory, new AddinOrigin("granted", "Impostor")))
            .Should().Throw<InvalidOperationException>().WithMessage("Impostor isn't one HexIDE lets run projects.");

        made.Should().Be(0, "a refused owner's code never runs");
        engines.Current.Should().BeNull();
    }

    // One engine serves every project, so a second owner's would be refused while the Basic provider's is registered, and
    // the IDE asks an engine's questions on the UI thread, from command predicates, with no time budget (#5619). Both change
    // before another owner's grant names RunEngine: engines keyed by project type, as makers are, and budgeted questions
    // (#6206). A run itself can't have a budget, since a program runs as long as it runs.
    [Fact]
    public void Only_the_Basic_provider_is_granted_a_run_engine_while_one_engine_serves_every_project()
    {
        RegistrationGrants.All.Where(grant => grant.RunEngine).Select(grant => grant.OwnerId)
            .Should().NotBeEmpty().And.OnlyContain(id => id == RegistrationGrants.BasicProvider,
                "one engine slot serves every project, and the engine's questions run on the UI thread unbudgeted (#5619); "
                + "both change before another owner's grant names RunEngine (#6206)");
    }

    [AvaloniaFact]
    public void The_IDEs_own_host_refuses_it_with_no_owner_to_check()
    {
        var engines = Service(Grant("granted"));

        FluentActions.Invoking(() => Ide(engines).RegisterRunEngine(_ => Engine()))
            .Should().Throw<InvalidOperationException>().WithMessage("*only through the host an add-in is given.");
        engines.Current.Should().BeNull();
    }

    // The IDE and its automation read a running program's windows, controls, lock keys and output from RunningProgram.Current.
    // Only a granted engine's registration sets it, so an add-in can't install its own with no grant, past the withdrawal that
    // turning it off brings (#6206).
    [Fact]
    public void Only_HexIDE_sets_the_running_program_the_IDE_reads()
    {
        var current = typeof(RunningProgram).GetProperty(nameof(RunningProgram.Current))!;

        current.GetMethod!.IsPublic.Should().BeTrue();
        current.SetMethod.Should().NotBeNull();
        current.SetMethod!.IsPublic.Should().BeFalse("an add-in setting it would bypass the RunEngine grant");
        current.SetMethod.IsAssembly.Should().BeTrue("the IDE's own registration sets it, through Core's InternalsVisibleTo");

        var writtenHandlers = typeof(RunningProgram).GetProperty(nameof(RunningProgram.WrittenHandlers),
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        writtenHandlers.SetMethod.Should().NotBeNull();
        writtenHandlers.SetMethod!.IsPublic.Should().BeFalse("an add-in must not be able to remove the IDE's output handlers");
        writtenHandlers.SetMethod.IsAssembly.Should().BeTrue("only tests restore the handlers, through Core's InternalsVisibleTo");
    }

    [AvaloniaFact]
    public void A_granted_owner_runs_projects_and_its_program_is_the_IDEs()
    {
        var engines = Service(Grant("granted"));
        var engine = Engine();
        var forwarder = new RunEngineForwarder(engines, new DebuggerForwarder(engines));
        forwarder.Runs(Project()).Should().BeFalse("with no engine, nothing runs");

        using var registration = new AddinOwnedHost(Ide(engines), null!, Owner("granted"))
            .RegisterRunEngine(_ => engine);

        engines.Current!.Engine.Should().BeSameAs(engine);
        forwarder.Runs(Project()).Should().BeTrue();
        RunningProgram.Current.Should().BeSameAs(engine.Program);
    }

    [AvaloniaFact]
    public void A_second_engine_is_refused_naming_both_owners_and_the_first_stands()
    {
        var engines = Service(Grant("a"), Grant("b"));
        var first = Engine();
        var made = 0;
        using var held = engines.Register(_ => first, Owner("a"));

        FluentActions.Invoking(() => engines.Register(_ => { made++; return Engine(); }, Owner("b")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner b can't run projects: Owner a (a) runs them already.");
        made.Should().Be(0);
        engines.Current!.Engine.Should().BeSameAs(first);
    }

    [AvaloniaFact]
    public void A_factory_that_throws_or_makes_nothing_registers_nothing()
    {
        var engines = Service(Grant("a"));

        FluentActions.Invoking(() => engines.Register(_ => throw new FormatException("the provider's own fault"), Owner("a")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner a couldn't make its run engine.")
            .WithInnerException<FormatException>();
        FluentActions.Invoking(() => engines.Register(_ => null!, Owner("a")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner a couldn't make its run engine.");
        engines.Current.Should().BeNull();
    }

    [AvaloniaFact]
    public void The_IDE_hears_that_values_changed_from_the_engine_that_is_registered_only()
    {
        var engines = Service(Grant("a"));
        var engine = Engine();
        var debugger = new DebuggerForwarder(engines);
        var heard = 0;
        debugger.ValuesChanged += () => heard++;

        var registration = engines.Register(_ => engine, Owner("a"));
        engine.Debugger.ValuesChanged += Raise.Event<Action>();
        heard.Should().Be(1);

        registration.Dispose();
        Dispatcher.UIThread.RunJobs();
        engines.Current.Should().BeNull("the premise: it was let go");
        engine.Debugger.ValuesChanged += Raise.Event<Action>();
        heard.Should().Be(1);
    }

    [AvaloniaFact]
    public void A_throwing_engine_answers_that_call_as_no_engine_and_stays_registered()
    {
        var engines = Service(Grant("a"));
        var engine = Engine();
        engine.Runs(default!).ReturnsForAnyArgs(_ => throw new FormatException("Runs"));
        engine.Debugger.State.Returns(_ => throw new FormatException("State"));
        engine.Debugger.EvaluateAsync(default!).ReturnsForAnyArgs(Task.FromException<string?>(new FormatException("Evaluate")));
        var debugger = new DebuggerForwarder(engines);
        var forwarder = new RunEngineForwarder(engines, debugger);
        using var registration = engines.Register(_ => engine, Owner("a"));

        forwarder.Runs(Project()).Should().BeFalse();
        debugger.State.Should().Be(DebugState.Running, "what a debugger that has never run answers");
        FluentActions.Awaiting(() => debugger.EvaluateAsync("1")).Should().NotThrowAsync();
        engines.Current.Should().BeSameAs(registration);
    }

    [AvaloniaFact]
    public void Breakpoint_refusal_reaches_the_engine_that_runs_the_project()
    {
        var engines = Service(Grant("a"));
        var forwarder = new RunEngineForwarder(engines, new DebuggerForwarder(engines));
        var project = Project();
        const string text = "the editor's current text";
        forwarder.RefusesBreakpoint(project, text, 2).Should().BeFalse("no engine is registered");

        var engine = Engine();
        using var registration = engines.Register(_ => engine, Owner("a"));
        engine.Runs(project).Returns(false);
        engine.RefusesBreakpoint(project, text, 2).Returns(true);
        forwarder.RefusesBreakpoint(project, text, 2).Should().BeFalse("the engine doesn't run this project");
        engine.DidNotReceiveWithAnyArgs().RefusesBreakpoint(default!, default!, default);

        engine.Runs(project).Returns(true);
        forwarder.RefusesBreakpoint(project, text, 2).Should().BeTrue();
        engine.Received(1).RefusesBreakpoint(project, text, 2);
        engine.RefusesBreakpoint(project, text, 2).Returns(_ => throw new FormatException("RefusesBreakpoint"));
        forwarder.RefusesBreakpoint(project, text, 2).Should().BeFalse("a provider's throw is contained");
        engines.Current.Should().BeSameAs(registration);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_start_the_engine_throws_on_leaves_the_IDE_out_of_Run_mode(bool atPrepare)
    {
        var engines = Service(Grant("a"));
        var engine = Engine();
        if (atPrepare)
            engine.PrepareAsync(default!, default).ReturnsForAnyArgs((Func<NSubstitute.Core.CallInfo, Task<RunStart>>)(_ => throw new FormatException("Prepare")));
        else
        {
            var run = Substitute.For<IEngineRun>();
            run.RunToEndAsync().Returns(Task.FromException<RunFailure?>(new FormatException("RunToEndAsync")));
            engine.PrepareAsync(default!, default).ReturnsForAnyArgs(RunStart.Started(run));
        }
        var debugger = new DebuggerForwarder(engines);
        var runner = Runner(new RunEngineForwarder(engines, debugger), debugger);
        var failures = new List<string>();
        runner.StartFailed += failures.Add;
        using var registration = engines.Register(_ => engine, Owner("a"));

        runner.RunProject(Project());
        await Task.Yield();

        runner.IsRunning.Should().BeFalse();
        runner.RunningProject.Should().BeNull();
        failures.Should().BeEmpty("a throw is logged, as before engines registered, not shown");
        engines.Current.Should().BeSameAs(registration);
    }

    // #7311: Start With Full Compile's request goes through the forwarder to the registered engine.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Start_With_Full_Compile_reaches_the_registered_engine(bool fullCompile)
    {
        var engines = Service(Grant("a"));
        var engine = Engine();
        var run = new HeldRun([]);
        engine.PrepareAsync(default!, default).ReturnsForAnyArgs(RunStart.Started(run));
        var debugger = new DebuggerForwarder(engines);
        var runner = Runner(new RunEngineForwarder(engines, debugger), debugger);
        using var registration = engines.Register(_ => engine, Owner("a"));

        runner.RunProject(Project(), fullCompile: fullCompile);

        runner.IsRunning.Should().BeTrue();
        engine.ReceivedWithAnyArgs(1).PrepareAsync(default!, default);
        engine.Received(1).PrepareAsync(Arg.Is<RunRequest>(request => request.CompileEverythingFirst == fullCompile), Arg.Any<CancellationToken>());
        runner.EndProject();
        Dispatcher.UIThread.RunJobs();
    }

    // #7297: what a registered engine left for its first call reaches the runner, which holds it while that program runs.
    [AvaloniaFact]
    public void What_an_engine_left_for_its_first_call_reaches_the_runner_while_the_program_runs()
    {
        var engines = Service(Grant("a"));
        var engine = Engine();
        var left = new List<DeferredProcedure> { new("Bad", "Syntax error", new ErrorLocation("Module1", 4)) };
        engine.PrepareAsync(default!, default).ReturnsForAnyArgs(RunStart.Started(new HeldRun([]), left));
        left.Clear();
        var debugger = new DebuggerForwarder(engines);
        var runner = Runner(new RunEngineForwarder(engines, debugger), debugger);
        using var registration = engines.Register(_ => engine, Owner("a"));
        IProjectRunnerService service = runner;
        service.DeferredUntilFirstCall.Should().BeEmpty();

        runner.RunProject(Project());

        service.DeferredUntilFirstCall.Should().Equal(new DeferredProcedure("Bad", "Syntax error", new ErrorLocation("Module1", 4)));
        runner.EndProject();
        Dispatcher.UIThread.RunJobs();
        service.DeferredUntilFirstCall.Should().BeEmpty("no program is running");
    }

    // #7311's fail direction: an engine with no separate compile step takes no notice of the request, and Start With Full
    // Compile then starts the program as F5 would.
    [AvaloniaFact]
    public void An_engine_without_a_full_compile_starts_as_F5_does()
    {
        var engines = Service(Grant("a"));
        var engine = new StandInRunEngine { RunsIt = true };
        var debugger = new DebuggerForwarder(engines);
        var runner = Runner(new RunEngineForwarder(engines, debugger), debugger);
        using var registration = engines.Register(_ => engine, Owner("a"));

        runner.RunProject(Project(), fullCompile: true);

        engine.Prepared.Should().Be(1);
        runner.IsRunning.Should().BeTrue();
        runner.EndProject();
        Dispatcher.UIThread.RunJobs();
        engine.Run.Ends.Should().Be(1);
    }

    [AvaloniaFact]
    public void How_the_IDE_is_wired_reaches_an_engine_that_registers_later()
    {
        var engines = Service(Grant("a"));
        var forwarder = new RunEngineForwarder(engines, new DebuggerForwarder(engines));
        Func<RunFailure, Task<bool>> halt = _ => Task.FromResult(true);
        var met = new List<RunFailure>();
        forwarder.HaltHost = halt;
        forwarder.ErrorTrapping = ErrorTrapping.BreakOnAllErrors;
        forwarder.ErrorMet += met.Add;
        var engine = Engine();

        using var registration = engines.Register(_ => engine, Owner("a"));
        var failure = new RunFailure("Run-time error '5'", null);
        engine.ErrorMet += Raise.Event<Action<RunFailure>>(failure);

        engine.HaltHost.Should().BeSameAs(halt);
        engine.ErrorTrapping.Should().Be(ErrorTrapping.BreakOnAllErrors);
        met.Should().Equal(failure);
    }

    [AvaloniaFact]
    public void Breakpoints_set_and_removed_with_no_engine_never_reach_one()
    {
        var engines = Service(Grant("a"));
        var debugger = new DebuggerForwarder(engines);
        debugger.SetBreakpoints("Module1", [3]);
        debugger.SetBreakpointConditions("Module1", new Dictionary<int, string> { [3] = "i > 1" });
        debugger.SetBreakpoints("Module1", []);
        var engine = Engine();

        using var registration = engines.Register(_ => engine, Owner("a"));

        engine.Debugger.DidNotReceiveWithAnyArgs().SetBreakpoints(default!, default!);
        engine.Debugger.DidNotReceiveWithAnyArgs().SetBreakpointConditions(default!, default!);
        debugger.SetBreakpoints("Module1", [4]);
        engine.Debugger.Received(1).SetBreakpoints("Module1", Arg.Is<IReadOnlyCollection<int>>(lines => lines.SequenceEqual(new[] { 4 })));
    }

    [AvaloniaFact]
    public async Task Disposing_from_another_thread_never_waits_and_ends_the_running_program_first()
    {
        var engines = Service(Grant("a"));
        var engine = Engine();
        var calls = new List<string>();
        engine.Debugger.When(d => d.Stop()).Do(_ => calls.Add("Stop"));
        var run = new HeldRun(calls);
        engine.PrepareAsync(default!, default).ReturnsForAnyArgs(RunStart.Started(run));
        var debugger = new DebuggerForwarder(engines);
        var forwarder = new RunEngineForwarder(engines, debugger);
        var runner = Runner(forwarder, debugger);
        var registration = engines.Register(_ => engine, Owner("a"));
        runner.RunProject(Project());
        runner.IsRunning.Should().BeTrue();
        calls.Clear();

        // The UI thread is held in Wait here, so a dispose that waited on it would never return.
        Task.Run(registration.Dispose).Wait(TimeSpan.FromSeconds(10)).Should().BeTrue("a dispose that waited on the UI thread would hang");

        forwarder.Runs(Project()).Should().BeFalse("a withdrawn engine starts nothing more");
        runner.IsRunning.Should().BeTrue("the end is posted, not run under the caller's lock");
        Dispatcher.UIThread.RunJobs();
        await Task.Yield();

        calls.Take(2).Should().Equal("Stop", "End");
        runner.IsRunning.Should().BeFalse();
        engines.Current.Should().BeNull();
        RunningProgram.Current.Should().BeOfType<EmptyRunningProgram>();
        debugger.State.Should().Be(DebugState.Running, "with no engine, what a debugger that has never run answers");
    }

    [AvaloniaFact]
    public void Withdrawing_an_engine_that_is_still_starting_cancels_the_start_and_ends_what_it_brings()
    {
        var engines = Service(Grant("a"));
        var engine = new StandInRunEngine { RunsIt = true, TakesTime = true };
        var debugger = new DebuggerForwarder(engines);
        var runner = Runner(new RunEngineForwarder(engines, debugger), debugger);
        var failures = new List<string>();
        runner.StartFailed += failures.Add;
        runner.RunFailed += failures.Add;
        var registration = engines.Register(_ => engine, Owner("a"));
        runner.RunProject(Project());
        var start = engine.Starts.Single();
        start.Cancellation.IsCancellationRequested.Should().BeFalse();

        registration.Dispose();
        Dispatcher.UIThread.RunJobs();

        start.Cancellation.IsCancellationRequested.Should().BeTrue();
        engines.Current.Should().BeNull();
        runner.IsRunning.Should().BeFalse("nobody waits for an engine that's gone");
        start.Answer.SetResult(RunStart.Started(engine.Run));
        Dispatcher.UIThread.RunJobs();
        engine.Run.Ends.Should().Be(1, "nobody else is left to end it");
        engine.Run.Runs.Should().Be(0);
        runner.IsRunning.Should().BeFalse();
        runner.RunningProject.Should().BeNull();
        failures.Should().BeEmpty();
    }

    // The answer is there, on a thread of the engine's own, but the withdrawal stands before it in the UI thread's queue. The cancellation comes too late for the start then.
    [AvaloniaFact]
    public void An_engine_withdrawn_just_as_it_answers_gets_no_program_to_run()
    {
        var engines = Service(Grant("a"));
        var engine = new StandInRunEngine { RunsIt = true, TakesTime = true };
        var debugger = new DebuggerForwarder(engines);
        var runner = Runner(new RunEngineForwarder(engines, debugger), debugger);
        var registration = engines.Register(_ => engine, Owner("a"));
        // As F5 does it: at input's priority, so what follows the start waits behind the withdrawal.
        Dispatcher.UIThread.Post(() => runner.RunProject(Project()), DispatcherPriority.Input);
        Dispatcher.UIThread.RunJobs();
        runner.IsRunning.Should().BeTrue();

        registration.Dispose();
        Task.Run(() => engine.Starts.Single().Answer.SetResult(RunStart.Started(engine.Run))).Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
        engines.Current.Should().NotBeNull("the withdrawal is only queued");
        Dispatcher.UIThread.RunJobs();

        engines.Current.Should().BeNull();
        registration.Should().BeOfType<AddinRunEngineService.Registration>().Which.ActiveRun.Should().BeNull();
        engine.Run.Runs.Should().Be(0);
        engine.Run.Ends.Should().Be(1);
        runner.IsRunning.Should().BeFalse();
        runner.RunningProject.Should().BeNull();
    }

    // What an engine hangs onto its token runs inside End, or inside the withdrawal.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_engine_that_throws_as_its_start_is_cancelled_keeps_nothing_running(bool withdrawn)
    {
        var engines = Service(Grant("a"));
        var engine = new StandInRunEngine { RunsIt = true, TakesTime = true };
        var debugger = new DebuggerForwarder(engines);
        var runner = Runner(new RunEngineForwarder(engines, debugger), debugger);
        using var registration = engines.Register(_ => engine, Owner("a"));
        runner.RunProject(Project());
        var start = engine.Starts.Single();
        start.Cancellation.Register(() => throw new InvalidOperationException("the engine's own"));

        if (withdrawn)
        {
            registration.Dispose();
            Dispatcher.UIThread.RunJobs();
        }
        else
            runner.EndProject();

        start.Cancellation.IsCancellationRequested.Should().BeTrue();
        runner.IsRunning.Should().BeFalse();
        runner.RunningProject.Should().BeNull();
        runner.Starting.IsCompleted.Should().BeTrue();
        start.Answer.SetResult(RunStart.Started(engine.Run));
        Dispatcher.UIThread.RunJobs();
        engine.Run.Runs.Should().Be(0);
        engine.Run.Ends.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task A_program_that_was_ended_before_it_ran_is_never_run()
    {
        var engines = Service(Grant("a"));
        using var registration = engines.Register(_ => Engine(), Owner("a"));
        var program = new StandInRun();
        var tracked = new AddinRunEngineService.TrackedRun(engines.Current!, program);

        tracked.EndInner();

        (await tracked.RunToEndAsync()).Should().BeNull();
        program.Runs.Should().Be(0);
        program.Ends.Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_start_that_throws_after_it_took_time_is_torn_down_and_not_shown(bool asCancelled)
    {
        var engines = Service(Grant("a"));
        var engine = new StandInRunEngine { RunsIt = true, TakesTime = true };
        var debugger = new DebuggerForwarder(engines);
        var runner = Runner(new RunEngineForwarder(engines, debugger), debugger);
        var failures = new List<string>();
        runner.StartFailed += failures.Add;
        using var registration = engines.Register(_ => engine, Owner("a"));
        runner.RunProject(Project());
        runner.IsRunning.Should().BeTrue();

        // Nobody cancelled it, so an engine that says so is one that threw.
        engine.Starts.Single().Answer.SetException(asCancelled ? new OperationCanceledException() : new FormatException("Prepare"));
        Dispatcher.UIThread.RunJobs();

        runner.IsRunning.Should().BeFalse();
        runner.RunningProject.Should().BeNull();
        runner.Starting.IsCompleted.Should().BeTrue();
        failures.Should().BeEmpty("a throw is logged, as before engines registered, not shown");
        engines.Current.Should().BeSameAs(registration);
    }

    [AvaloniaFact]
    public async Task Disabling_its_package_withdraws_it_through_the_registrys_lock_from_another_thread()
    {
        var (addins, package) = await LoadedProbe();
        using var _ = addins;
        var owner = new AddinOrigin(ProbeId, "Probe own", IsFirstParty: true);
        var engines = Service(new RegistrationGrant(ProbeId, Composed: false) { RunEngine = true });
        var registration = Ide(engines, addins).RegisterRunEngine(_ => Engine(), owner);
        engines.Current.Should().BeSameAs(registration);

        Task.Run(() => addins.SetEnabled(package, false)).Wait(TimeSpan.FromSeconds(10))
            .Should().BeTrue("the UI thread is waiting here, and the withdrawal only posts");
        engines.Current!.Withdrawing.Should().BeTrue();
        Dispatcher.UIThread.RunJobs();

        engines.Current.Should().BeNull();
    }

    [AvaloniaFact]
    public void A_window_is_the_programs_only_when_the_IDE_made_it_for_the_engine()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.FlowDirection.Returns(FlowDirection.RightToLeft);
        IProgramDialogWindows windows = new WindowManager(localization);
        var message = new TextBlock();
        var input = new TextBlock();

        ProgramBoxes.IsProgramBox(message).Should().BeFalse("nothing made a window for it");
        var window = (Window)windows.MakeWindow("Program", message, ProgramBox.Message);
        windows.MakeWindow("Program", input, ProgramBox.Input);

        ProgramBoxes.IsProgramBox(message).Should().BeTrue();
        ProgramBoxes.IsMessageBox(message).Should().BeTrue();
        ProgramBoxes.IsProgramBox(input).Should().BeTrue();
        ProgramBoxes.IsMessageBox(input).Should().BeFalse();
        window.FlowDirection.Should().Be(FlowDirection.LeftToRight, "a program's box is laid out as VB6 lays it out");
        window.Title.Should().Be("Program");
    }

    private const string ProbeId = "com.example.probe";

    // A loaded third-party package, consented to, as ComponentWithdrawalTests loads one.
    private async Task<(AddinRegistry Addins, string Package)> LoadedProbe()
    {
        var packages = Path.Combine(root, "addins");
        var package = Path.Combine(packages, "own");
        Directory.CreateDirectory(package);
        DuplicateAddinTests.WriteProbe(Path.Combine(package, "DuplicateProbe.dll"), "own");
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(package).Returns(new PackageVerificationResult(PackageVerdict.Verified,
            new AddinManifest { Id = ProbeId, Title = "Probe own", Entry = "DuplicateProbe.dll" }, null, null, null)
            { ManifestHash = "hash-own" });
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(Task.FromResult(true));
        var localization = new LocalizationService();
        var loader = DuplicateAddinTests.ProbeHost();
        loader.ToolWindows.Returns(new AddinToolWindowService(localization));
        loader.Menus.Returns(new AddinMenuService(localization));
        var addins = new AddinRegistry(verifier, Substitute.For<ISettingsService>(), Substitute.For<IDeveloperModeService>(), windows,
            localization, new ConsentStore(Path.Combine(root, "consent.json")),
            new RevocationStore(null, Path.Combine(root, "revocations")), Path.Combine(root, "state.json"), packages);
        addins.LoadAll(loader);
        await addins.PromptPendingConsentAsync();
        addins.GetStatus(package).Should().Be(AddinStatus.Loaded);
        probeContext = DuplicateAddinTests.ProbeLoadContext(root);
        loader.ClearSubstitute();
        return (addins, package);
    }
}

/// <summary>
/// The engine registered through the IDE's composed host is the one its runner and debugger reach (#5616): the host and the
/// forwarders share one registration, which the host's factory binding gives it. The engine is a stand-in, since what this
/// checks is the IDE's whatever engine registers (#3663).
/// </summary>
public sealed class RunEngineCompositionTests : IdeCompositionTestBase
{
    private readonly StandInRunEngine _engine = new();
    private IDisposable? _registration;

    public override async ValueTask DisposeAsync()
    {
        _registration?.Dispose();
        await base.DisposeAsync();
    }

    [AvaloniaFact]
    public void The_composed_host_registers_the_engine_the_IDEs_debugger_forwards_to()
    {
        // Through an owned host under the grant the Basic provider's interpreter holds, as CompositionTestBase registers it
        // and HexIDE.Desktop does.
        var owner = new AddinOrigin(RegistrationGrants.BasicProvider, "Stand-in engine") { IsComposed = true };
        _registration = new AddinOwnedHost(Composition.HexIdeHost, null!, owner).RegisterRunEngine(_ => _engine);
        RunningProgram.Current.Should().BeSameAs(_engine.Program);
        // The stand-in's debugger reports Paused once paused, so the forwarder's own answer with no engine, Running, can't
        // pass for it.
        var paused = false;
        _engine.Debugger.When(debugger => debugger.Pause()).Do(_ => paused = true);
        _engine.Debugger.State.Returns(_ => paused ? DebugState.Paused : DebugState.Running);
        _engine.Debugger.Pause();
        Composition.DebugController.State.Should().Be(DebugState.Paused);

        var provider = new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true };
        FluentActions.Invoking(() => new AddinOwnedHost(Composition.HexIdeHost, null!, provider)
                .RegisterRunEngine(_ => RunEngineRegistrationTests.Engine()))
            .Should().Throw<InvalidOperationException>().WithMessage("*Stand-in engine (hexide.basic) runs them already.");
    }
}
