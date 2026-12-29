using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Bookmarks;
using HexIDE.Conversations;
using HexIDE.Debugging;
using HexIDE.Desktop.Server;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;
using HexIDE.Tests.Localization;
using HexIDE.Tests.Projects;

namespace HexIDE.Tests.DebugAdapter;

/// <summary>
/// What F5 runs: the interpreter or the project's own add-in's default launch, overridden by the user's choice,
/// and the interpreter again, said so, when a chosen launch is gone.
/// </summary>
public class RunWithTests : IdeCompositionTestBase
{
    private const string Key = "com.rdcore.hexide/RDCore";
    internal const string ProfileRunner = "rdcore/RDCore";
    private const string ProfileNotice = $"The profile's runner {ProfileRunner} isn't available for this project.";
    private const string DefaultNotice = "F5 runs RDCore. Change it under Run > F5 Runs.";

    private readonly ConversationLog _log = new();
    private readonly ProjectDefinition _project = TestHelpers.CreateProject("Invoices");
    private readonly IProjectManager _projects = Substitute.For<IProjectManager>();
    private readonly RunChoiceStore _choices = new();
    private readonly IStatusBarService _status = Substitute.For<IStatusBarService>();
    private readonly DebugLaunchService _launches;
    private readonly ProjectRunnerService _runner;
    private readonly List<string> _interpreterStarts = [];
    private readonly StandInRunEngine _engine = new() { StartFailure = new RunFailure("No startup form", null) };
    private readonly TaskCompletionSource<AddinProjectInfo> _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public RunWithTests()
    {
        var debugger = new ExternalDebugService(_log);
        _launches = new DebugLaunchService(debugger);
        _projects.StartupProject.Returns(_project);
        _runner = CreateRunner(debugger, _launches);
    }

    private ProjectRunnerService CreateRunner(ExternalDebugService debugger, DebugLaunchService launches)
    {
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString("Str.Debug.RunWith.Default").Returns("F5 runs {0}. Change it under Run > F5 Runs.");
        strings.GetString("Str.Debug.RunWith.Unavailable").Returns("{0} isn't available");
        strings.GetString("Str.Debug.RunWith.ProfileRunnerUnavailable").Returns("The profile's runner {0} isn't available for this project.");
        var runner = TestRunners.WithEngine(_engine, Substitute.For<IEventBus>(), _projects, strings,
            Substitute.For<IDebugController>(), Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(), debugger,
            debugLaunches: launches, runChoices: _choices, statusBar: _status);
        // The stand-in engine fails its start at once and says so: that is how a test sees that F5 went to the engine.
        runner.StartFailed += _interpreterStarts.Add;
        return runner;
    }

    private ProjectRunnerService CreateProfileRunner(out DebugLaunchService launches)
    {
        var debugger = new ExternalDebugService(_log);
        launches = new DebugLaunchService(debugger, ProfileRunner, null);
        return CreateRunner(debugger, launches);
    }

    public override async ValueTask DisposeAsync()
    {
        await _log.DisposeAsync();
        await base.DisposeAsync();
    }

    private IDisposable _registrations = new HexIDE.Utils.ActionDisposable(() => { });

    private void Contribute(Func<AddinProjectInfo, bool>? claims = null) =>
        _registrations = _launches.Register(new AddinDebugLaunch("RDCore")
        {
            Claims = claims ?? (_ => true),
            CreateConfigurationAsync = (project, _) =>
            {
                _asked.TrySetResult(project);
                throw new InvalidOperationException("this test stops at the configuration");
            },
        }, "com.rdcore.hexide", "RDCore for HexIDE");

    // An add-in's launch runs the project's code too, so downloaded code is asked about first, as F5 is (#1121).
    // The add-in reads the project's file itself, so a designer HexIDE never opens counts here (#7964).
    [AvaloniaTheory]
    [InlineData(MessageBoxResult.No, false, "Invoices.vbp")]
    [InlineData(MessageBoxResult.Yes, true, "Invoices.vbp")]
    [InlineData(MessageBoxResult.No, false, "Report.dsr")]
    public async Task An_add_in_s_launch_of_downloaded_code_asks_first_and_starts_only_on_a_Yes(MessageBoxResult answer, bool starts, string marked)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Invoices") { AbsolutePath = Path.Combine(Path.GetTempPath(), "Invoices.vbp") };
        var windows = Substitute.For<IWindowManager>();
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(answer);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        project.UnknownPreSectionLines.Add((0, "Designer=Report.dsr"));
        var trust = new CodeTrust(windows, strings, path => Path.GetFileName(path) == marked);
        _projects.StartupProject.Returns(project);
        var runner = TestRunners.WithEngine(_engine, Substitute.For<IEventBus>(), _projects, strings,
            Substitute.For<IDebugController>(), Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(),
            new ExternalDebugService(_log), debugLaunches: _launches, runChoices: _choices, statusBar: _status, trust: trust);
        Contribute();
        _choices.Set(project, Key);

        runner.StartDefaultProject();

        await windows.Received(1).MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
        if (starts)
            (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Invoices");
        else
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
            _asked.Task.IsCompleted.Should().BeFalse("a No starts nothing");
        }
    }

    // A runner whose F5 can ask which runner to use (#5917), as the IDE's composed one can.
    private ProjectRunnerService AskingRunner(IWindowManager windows, DebugLaunchService? launches = null, CodeTrust? trust = null,
        ExternalDebugService? debugger = null)
    {
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        strings.GetString("Str.Menu.Run.RunWith.Interpreter").Returns("In the IDE");
        strings.GetString("Str.Menu.Run.RunWith.Launch").Returns("{0} (from {1})");
        strings.GetString("Str.Menu.Run.RunWith.LaunchFromId").Returns("{0} (from {1}, {2})");
        strings.GetString("Str.Debug.RunWith.Default").Returns("F5 runs {0}. Change it under Run > F5 Runs.");
        strings.GetString("Str.Debug.RunWith.Unavailable").Returns("{0} isn't available");
        var runner = TestRunners.WithEngine(_engine, Substitute.For<IEventBus>(), _projects, strings,
            Substitute.For<IDebugController>(), Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(),
            debugger ?? new ExternalDebugService(_log), debugLaunches: launches ?? _launches, runChoices: _choices, statusBar: _status,
            trust: trust, runnerQuestion: new RunnerQuestion(windows, strings));
        runner.StartFailed += _interpreterStarts.Add;
        return runner;
    }

    // Answers each question F5 asks by choosing the runner at pick, or by cancelling for -1, and keeps what it was asked:
    // the runners offered and the one chosen to begin with.
    private static IWindowManager Answering(int pick, List<(string[] Runners, string Chosen)> asked)
    {
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            var question = (ChooseRunnerViewModel)call.Arg<IDialog>();
            asked.Add(([.. question.Runners.Select(runner => runner.Header)], question.SelectedRunner.Header));
            if (pick < 0) return Task.FromResult(false);
            question.SelectedRunner = question.Runners[pick];
            return Task.FromResult(true);
        });
        return windows;
    }

    [Fact]
    public void The_IDE_s_F5_can_ask_which_runner_to_use() =>
        Composition.ProjectRunnerService.Should().BeOfType<ProjectRunnerService>().Which.AsksWhichRunner.Should().BeTrue("a runner composed without the question never asks");

    // The two-runner setup measured in https://github.com/hexide-io/HexIDE/issues/7492, using a stand-in launch.
    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData(" \t ")]
    [InlineData("Other runner")]
    public async Task Run_project_refuses_to_pick_a_runner_and_lists_the_F5_chooser_names(string? name)
    {
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(-1, asked));
        Contribute();
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken, name);

        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("Pass one as 'runner'.").And.Contain("Nothing was started.")
            .And.Contain(string.IsNullOrWhiteSpace(name) ? "F5 would ask" : "'Other runner'");
        asked.Should().BeEmpty();
        runner.IsRunning.Should().BeFalse();
        _engine.Prepared.Should().Be(0);
        _asked.Task.IsCompleted.Should().BeFalse();
        _choices.HasChoice(_project).Should().BeFalse();

        runner.StartDefaultProject();
        reply.Error.Should().Contain(string.Join("; ", asked.Should().ContainSingle().Which.Runners));
    }

    // The refusal and the no-engine guidance each listed the runners, in two orders, and each said to pass one (#7705). Other
    // is registered first here, and the chooser puts the project's own add-in's launch before it.
    [AvaloniaFact]
    public async Task Run_project_names_the_runners_once_in_the_choosers_order_when_no_engine_runs_the_project()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _project.Offers = ProjectOffers.Nothing;
        using var other = _launches.Register(new AddinDebugLaunch("Other")
        {
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("nothing should start"),
        }, "com.other", "Other add-in");
        Contribute();
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(-1, asked));

        var error = (await NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects)
            .RunProjectAsync(TestContext.Current.CancellationToken)).Error!;

        runner.StartDefaultProject();
        var names = asked.Should().ContainSingle().Which.Runners;
        names.Should().HaveCount(2);
        names[1].Should().StartWith("Other", "the project's own launch comes first, though Other was registered before it");
        error.Should().Contain($"Available runners: {string.Join("; ", names)}. Pass one as 'runner'.").And.Contain("No run engine in this IDE runs");
        error.Split("'runner'").Should().HaveCount(2, "one invitation to pass a runner");
        var paths = names.Select(name => error.IndexOf($"/{name}'", StringComparison.Ordinal)).ToArray();
        paths.Should().NotContain(-1, "each launch's menu path is given").And.BeInAscendingOrder("they follow the chooser's order too");
    }

    [AvaloniaFact]
    public async Task Run_project_lists_only_the_add_in_launches_when_F5_asks()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _project.Offers = ProjectOffers.Nothing;
        var answer = new TaskCompletionSource<bool>();
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(answer.Task);
        var runner = AskingRunner(windows);
        using var other = _launches.Register(new AddinDebugLaunch("Other")
        {
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("nothing should start"),
        }, "com.other", "Other add-in");
        Contribute();
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects);
        runner.StartDefaultProject();
        try
        {
            var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken);

            reply.Success.Should().BeFalse();
            reply.Error.Should().Contain("F5 would ask").And.Contain("Nothing was started.")
                .And.Contain("RDCore (from RDCore for HexIDE); Other (from Other add-in)")
                .And.NotContain("In the IDE");
            _asked.Task.IsCompleted.Should().BeFalse();
            _engine.Prepared.Should().Be(0);
            _choices.HasChoice(_project).Should().BeFalse();
        }
        finally
        {
            answer.SetResult(false);
        }
    }

    [AvaloniaFact]
    public async Task Run_project_lists_distinct_runner_names_and_paths_when_no_engine_runs_the_project()
    {
        _project.Offers = ProjectOffers.Nothing;
        using var first = _launches.Register(new AddinDebugLaunch("Debug")
        {
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("nothing should start"),
        }, "acme.first", "Acme");
        using var second = _launches.Register(new AddinDebugLaunch("Debug")
        {
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("nothing should start"),
        }, "acme.second", "Acme");
        var runner = AskingRunner(Answering(-1, []));
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("Available runners: Debug (from Acme, acme.first); Debug (from Acme, acme.second)")
            .And.Contain("'Run/Start Once With/Debug (from Acme, acme.first)'")
            .And.Contain("'Run/Start Once With/Debug (from Acme, acme.second)'");
    }

    [AvaloniaFact]
    public async Task Run_project_takes_a_full_name_or_an_id_and_refuses_the_shared_short_name()
    {
        var debugger = Composition.ExternalDebugger;
        var launches = new DebugLaunchService(debugger);
        var started = new List<string>();
        IDisposable Register(string id) => launches.Register(new AddinDebugLaunch("Debug")
        {
            CreateConfigurationAsync = (_, _) =>
            {
                started.Add(id);
                // Pause so the startup threads request cannot race an immediate termination.
                return Task.FromResult(ExternalDebugServiceTests.Contributed("session"));
            },
        }, id, "Acme");
        using var first = Register("acme.first");
        using var second = Register("acme.second");
        var runner = AskingRunner(Answering(-1, []), launches, debugger: debugger);
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects);
        var ct = TestContext.Current.CancellationToken;

        var refused = await tools.RunProjectAsync(ct, "Debug (from Acme)");

        refused.Success.Should().BeFalse();
        refused.Error.Should().Contain("Debug (from Acme, acme.first)").And.Contain("Debug (from Acme, acme.second)");
        started.Should().BeEmpty();
        foreach (var (id, passed) in new[] { ("acme.first", "Debug (from Acme, acme.first)"), ("acme.second", "acme.second/Debug") })
        {
            try
            {
                var name = $"Debug (from Acme, {id})";
                var reply = await tools.RunProjectAsync(ct, passed);

                reply.Success.Should().BeTrue(reply.Error);
                reply.Note.Should().StartWith($"'{name}' ");
                started.Last().Should().Be(id);
                await ExternalDebugServiceTests.WaitFor(debugger, () => debugger.Stop is not null);
            }
            finally
            {
                await debugger.StopAsync();
                await ExternalDebugServiceTests.WaitFor(debugger, () => !debugger.IsActive);
            }
        }
        started.Should().Equal("acme.first", "acme.second");
        _choices.HasChoice(_project).Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("a_b", "ab", false)]
    [InlineData("a_b", "ab", true)]
    [InlineData("ab", "a_b", true)]
    [InlineData("a__b", "ab", true)]
    [InlineData("a/b", "ab", true)]
    public Task Run_project_uses_add_in_ids_as_written(string id, string otherId, bool offered) =>
        CheckNamedLaunch(("Debug", id), ("Debug", otherId), $"Debug (from Acme, {id})", offered);

    private async Task CheckNamedLaunch((string Title, string Id) requested, (string Title, string Id) other, string name, bool offered)
    {
        var debugger = Composition.ExternalDebugger;
        var launches = new DebugLaunchService(debugger);
        var started = new List<string>();
        IDisposable Register((string Title, string Id) entry, bool claims) => launches.Register(new AddinDebugLaunch(entry.Title)
        {
            Claims = _ => claims,
            CreateConfigurationAsync = (_, _) =>
            {
                started.Add(entry.Id);
                return Task.FromResult(ExternalDebugServiceTests.Contributed("session"));
            },
        }, entry.Id, "Acme");
        using var first = Register(requested, offered);
        using var second = Register(other, true);
        var runner = AskingRunner(Answering(-1, []), launches, debugger: debugger);
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects);

        try
        {
            var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken, name);

            if (offered)
            {
                started.Should().Equal(requested.Id);
                reply.Success.Should().BeTrue(reply.Error);
                reply.Note.Should().StartWith($"'{name}' ");
                await ExternalDebugServiceTests.WaitFor(debugger, () => debugger.Stop is not null);
            }
            else
            {
                started.Should().BeEmpty();
                reply.Success.Should().BeFalse();
                reply.Error.Should().Contain($"'{name}' is not an offered runner");
            }
        }
        finally
        {
            await debugger.StopAsync();
            await ExternalDebugServiceTests.WaitFor(debugger, () => !debugger.IsActive);
        }
    }

    [AvaloniaFact]
    public async Task Run_project_can_start_in_the_IDE_by_name_without_choosing_for_F5()
    {
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(-1, asked));
        Contribute();
        _engine.StartFailure = null;
        _engine.Run.Ended.SetResult(null);
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken, "in the ide");

        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().Contain("The program ran and ended.").And.Contain("Ran in the IDE.");
        _engine.Prepared.Should().Be(1);
        _asked.Task.IsCompleted.Should().BeFalse();
        _choices.HasChoice(_project).Should().BeFalse();
        asked.Should().BeEmpty();
        runner.StartDefaultProject();
        asked.Should().ContainSingle();
    }

    [AvaloniaTheory]
    [InlineData("named", "session", "paused", "Paused")]
    [InlineData("stored", "start-ended", "ended", "Ended")]
    [InlineData("stored", "start-ended-at-once", "ended", "Ended")]
    [InlineData("stored", "start-ended-gone", "ended", "Ended")]
    [InlineData("add-in default", "start-running", "started and is running", "Running")]
    [InlineData("profile default", "session", "paused", "Paused")]
    [InlineData("stored", "exit", "failed to run", "Faulted")]
    public async Task Run_project_starts_the_launch_and_reports_its_state(string choice, string mode, string observed, string state)
    {
        var debugger = Composition.ExternalDebugger;
        var launches = new DebugLaunchService(debugger, choice == "profile default" ? Key : null, null);
        using var registration = launches.Register(new AddinDebugLaunch("RDCore")
        {
            CreateConfigurationAsync = (project, _) =>
            {
                Dispatcher.UIThread.CheckAccess().Should().BeTrue();
                _asked.TrySetResult(project);
                return Task.FromResult(ExternalDebugServiceTests.Contributed(mode));
            },
        }, "com.rdcore.hexide", "RDCore for HexIDE");
        var project = choice == "add-in default"
            ? new ProjectDefinition(VBProjectType.EXE, "Ledger") { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing }
            : _project;
        _projects.StartupProject.Returns(project);
        if (choice == "stored") _choices.Set(project, Key);
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(-1, asked), launches, debugger: debugger);
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects);
        // This one ends once HexIDE has its threads. The two others end while it's still asking for them, which was reported as a
        // failed run (#8355).
        if (mode == "start-ended") debugger.Changed += EndOnceStarted;
        void EndOnceStarted()
        {
            if (debugger.ThreadId is null || debugger.IsBusy) return;
            debugger.Changed -= EndOnceStarted;
            _ = debugger.CommandAsync("pause");
        }
        // Pauses and terminal states wake the reply as soon as they arrive. Running uses the whole wait.
        if (mode != "start-running") tools.LaunchReplyWait = TimeSpan.FromSeconds(60);
        var ct = TestContext.Current.CancellationToken;
        try
        {
            var name = choice == "named" ? "rdcore (from rdcore for hexide)" : null;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var reply = await Task.Run(() => tools.RunProjectAsync(ct, name), ct);
            TestContext.Current.TestOutputHelper?.WriteLine($"run_project reply in {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} ms");

            var succeeded = state != "Faulted";
            reply.Success.Should().Be(succeeded, reply.Error);
            (succeeded ? reply.Note : reply.Error).Should().Contain($"'RDCore (from RDCore for HexIDE)' {observed}.")
                .And.Contain("get_debug_state");
            (await tools.GetDebugStateAsync(ct)).State.Should().Be(state);
            _asked.Task.IsCompletedSuccessfully.Should().BeTrue();
            (await _asked.Task).ProjectName.Should().Be(project.Name);
            _engine.Prepared.Should().Be(0);
            asked.Should().BeEmpty();
            _choices.Get(project).Should().Be(choice == "stored" ? Key : null);
            _choices.HasChoice(project).Should().Be(choice == "stored");
        }
        finally
        {
            await debugger.StopAsync();
            await ExternalDebugServiceTests.WaitFor(debugger, () => !debugger.IsActive);
        }
        if (choice == "named")
        {
            runner.StartDefaultProject();
            asked.Should().ContainSingle();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Run_project_names_the_unavailable_F5_runner_when_it_falls_back(bool profile)
    {
        var windows = Substitute.For<IWindowManager>();
        if (!profile) _choices.Set(_project, Key);
        var launches = new DebugLaunchService(Composition.ExternalDebugger, profile ? Key : null, null);
        var runner = AskingRunner(windows, launches);
        _engine.StartFailure = null;
        _engine.Run.Ended.SetResult(null);
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().Contain("Ran in the IDE.").And.Contain("'RDCore' was unavailable");
        _choices.Get(_project).Should().Be(profile ? null : Key);
    }

    // The list can come from any registered engine, and by the time it's read the program is running, so nothing in it may
    // turn that start into an error, or put an unbounded or many-line string in the reply (#7297).
    public static TheoryData<string, string> SentByAnEngine => new()
    {
        { "null entry", "1 procedure doesn't compile, and stops the program when it's first called: Module1.Fine, line 3 (Syntax error)." },
        { "null member", "2 procedures don't compile" },
        { "null text", "2 procedures don't compile" },
        { "null module", "2 procedures don't compile" },
        { "long member", new string('m', 120) + "…, line 7" },
        { "long module", new string('m', 120) + "….Bad, line 7" },
        { "long text", $"({new string('m', 120)}…)" },
        { "many-line member", "Module1.a b, line 7" },
        { "many-line module", "a b.Bad, line 7" },
        { "only null", "no pause within" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(SentByAnEngine))]
    public async Task Run_project_says_Running_whatever_an_engine_sends_in_its_list(string sent, string expected)
    {
        var runner = AskingRunner(Substitute.For<IWindowManager>());
        _choices.Set(_project, null);
        _engine.StartFailure = null;
        var bad = new string('m', 5000);
        var here = new ErrorLocation("Module1", 7);
        DeferredProcedure? entry = sent switch
        {
            "null entry" or "only null" => null,
            "null member" => new(null!, "Syntax error", here),
            "null text" => new("Bad", null!, here),
            "null module" => new("Bad", "Syntax error", new ErrorLocation(null!, 7)),
            "long member" => new(bad, "Syntax error", here),
            "long module" => new("Bad", "Syntax error", new ErrorLocation(bad, 7)),
            "long text" => new("Bad", bad, here),
            "many-line member" => new("a\r\n\r\nb", "Syntax error", here),
            "many-line module" => new("Bad", "Syntax error", new ErrorLocation("a\n\nb", 7)),
            _ => throw new ArgumentException(sent),
        };
        _engine.Deferred = sent == "only null" ? [entry!] : [entry!, new("Fine", "Syntax error", new ErrorLocation("Module1", 3))];

        var reply = await NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects).RunProjectAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().StartWith("Running; ").And.Contain(expected);
        if (sent == "only null") reply.Note.Should().NotContain("compile");
        reply.Note!.Length.Should().BeLessThan(700);
        reply.Note.Should().NotContain("\n");
        runner.EndProject();
    }

    private const string CompilerId = "compiler";

    private IDisposable ChooseMakeAndStart(ToolchainAvailability availability = ToolchainAvailability.Installed)
    {
        _choices.SetMakeAndStart(_project, TestMakers.BasicProvider.Id, CompilerId);
        return RegisterMakeAndStart(CompilerId, availability);
    }

    private IDisposable RegisterMakeAndStart(string id, ToolchainAvailability availability = ToolchainAvailability.Installed)
    {
        var provider = TestMakers.BasicProvider;
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns(id);
        toolchain.CaptionKey.Returns("Str.Vb6Toolchain.ToolchainCaption");
        toolchain.CanStartWhatItMade.Returns(true);
        toolchain.Availability.Returns(availability);
        return Composition.ContributedProjects.Toolchains.Register(toolchain, Vb6ProjectType.Id, provider, provider.Id);
    }

    [AvaloniaFact]
    public async Task Run_project_names_the_second_toolchains_path_when_F5_chooses_it()
    {
        using var first = RegisterMakeAndStart("first");
        using var second = RegisterMakeAndStart("second");
        _choices.SetMakeAndStart(_project, TestMakers.BasicProvider.Id, "second");
        var builder = Substitute.For<IVb6ToolchainService>();
        var tools = MakeAndStartTools(builder);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("'Run/Start Once With/Make and start with VB6 compiler (second)'");
        await builder.DidNotReceiveWithAnyArgs().MakeAndStartAsync(default!, default!);
    }

    private HexIdeTools MakeAndStartTools(IVb6ToolchainService builder)
    {
        var strings = InTreeLanguagePacks.Service();
        var runner = new ProjectRunnerService(Substitute.For<IEventBus>(), _projects, strings,
            Substitute.For<IDebugController>(), Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(),
            _engine, Composition.ContributedProjects, builder, debugLaunches: _launches, runChoices: _choices,
            runnerQuestion: new RunnerQuestion(Substitute.For<IWindowManager>(), strings));
        _engine.StartFailure = null;
        _engine.Run.Ended.SetResult(null);
        return NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects, strings);
    }

    [AvaloniaFact]
    public async Task Run_project_refuses_an_installed_F5_make_and_start_choice()
    {
        using var registration = ChooseMakeAndStart();
        var builder = Substitute.For<IVb6ToolchainService>();
        var tools = MakeAndStartTools(builder);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken);

        _engine.Prepared.Should().Be(0, "the refusal must leave the IDE's engine idle");
        await builder.DidNotReceiveWithAnyArgs().MakeAndStartAsync(default!, default!);
        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("'Invoices'").And.Contain("'VB6 compiler'").And.Contain("F5 makes and starts")
            .And.Contain("step tools").And.Contain("get_debug_state")
            .And.Contain("invoke_menu_item").And.Contain("'Run/Start Once With/Make and start with VB6 compiler'")
            .And.Contain("Available runners: In the IDE. Pass one as 'runner'.").And.Contain("Nothing was started.");
    }

    // While a build runs, F5 is held back and the menu path is disabled, so the reply says to wait (#7614).
    [AvaloniaFact]
    public async Task Run_project_says_to_wait_while_a_build_holds_F5s_make_and_start_choice()
    {
        using var registration = ChooseMakeAndStart();
        var builder = Substitute.For<IVb6ToolchainService>();
        builder.IsBuilding.Returns(true);
        var tools = MakeAndStartTools(builder);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken);

        _engine.Prepared.Should().Be(0);
        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("a build is already running").And.Contain("Wait for the build to finish")
            .And.NotContain("invoke_menu_item");
    }

    [AvaloniaTheory]
    [InlineData(ToolchainAvailability.NotInstalled, "VB6 compiler")]
    [InlineData(null, CompilerId)]
    public async Task Run_project_names_the_unavailable_F5_make_and_start_choice_when_it_falls_back(
        ToolchainAvailability? availability, string caption)
    {
        using var registration = ChooseMakeAndStart(availability ?? ToolchainAvailability.Installed);
        if (availability is null) registration.Dispose();
        var builder = Substitute.For<IVb6ToolchainService>();
        var tools = MakeAndStartTools(builder);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().Contain("Ran in the IDE.")
            .And.Contain($"F5's chosen runner '{caption}' was unavailable for this project.");
        _engine.Prepared.Should().Be(1);
        await builder.DidNotReceiveWithAnyArgs().MakeAndStartAsync(default!, default!);
        _choices.GetMakeAndStart(_project).Should().Be((TestMakers.BasicProvider.Id, CompilerId));
    }

    [AvaloniaFact]
    public async Task Run_project_can_run_in_the_IDE_by_name_and_keep_the_F5_make_and_start_choice()
    {
        using var registration = ChooseMakeAndStart();
        var builder = Substitute.For<IVb6ToolchainService>();
        var tools = MakeAndStartTools(builder);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken, "In the IDE");

        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().Contain("Ran in the IDE.");
        _engine.Prepared.Should().Be(1);
        await builder.DidNotReceiveWithAnyArgs().MakeAndStartAsync(default!, default!);
        _choices.GetMakeAndStart(_project).Should().Be((TestMakers.BasicProvider.Id, CompilerId));
    }

    [AvaloniaFact]
    public async Task Run_project_reports_a_launch_waiting_on_the_person_s_security_decision()
    {
        _project.AbsolutePath = Path.Combine(Path.GetTempPath(), "Invoices.vbp");
        var windows = Substitute.For<IWindowManager>();
        var answer = new TaskCompletionSource<MessageBoxResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(answer.Task);
        var trust = new CodeTrust(windows, Composition.LocalizationService, path => path == _project.AbsolutePath);
        var runner = AskingRunner(windows, trust: trust);
        Contribute();
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, _projects);
        var ct = TestContext.Current.CancellationToken;
        try
        {
            var reply = await tools.RunProjectAsync(ct, "RDCore (from RDCore for HexIDE)");

            reply.Success.Should().BeFalse();
            reply.Error.Should().StartWith("Not started: a security prompt is open").And.Contain("their security decision");
            _engine.Prepared.Should().Be(0);
            _asked.Task.IsCompleted.Should().BeFalse();
            _choices.HasChoice(_project).Should().BeFalse();

            answer.SetResult(MessageBoxResult.Yes);
            (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), ct)).ProjectName.Should().Be(_project.Name);
            _engine.Prepared.Should().Be(0);
        }
        finally { answer.TrySetResult(MessageBoxResult.No); }
    }

    // #696's decision: the first F5 in a project two runners can run asks which to use, and keeps the answer as Run > F5
    // Runs keeps a choice, outside the project's files (#5917). Built where the interpreter would run it otherwise.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(0)]
    public async Task The_first_F5_in_a_project_a_launch_runs_too_asks_which_to_use_and_keeps_the_answer(int pick)
    {
        var folder = Path.Combine(Path.GetTempPath(), "hexide-first-f5-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            _project.AbsolutePath = Path.Combine(folder, "Invoices.vbp");
            byte[] bytes = [.. "Type=Exe\r\nName=\"Invoices\"\r\n[HexIDE]\r\nTargets=RDCore\r\n"u8];
            File.WriteAllBytes(_project.AbsolutePath, bytes);
            List<(string[] Runners, string Chosen)> asked = [];
            var runner = AskingRunner(Answering(pick, asked));
            Contribute();

            runner.StartDefaultProject();

            asked.Should().ContainSingle();
            asked[0].Runners.Should().Equal("In the IDE", "RDCore (from RDCore for HexIDE)");
            asked[0].Chosen.Should().Be("In the IDE", "F5 ran the interpreter until it asked");
            _choices.HasChoice(_project).Should().BeTrue();
            if (pick == 1)
            {
                (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Invoices");
                _choices.Get(_project).Should().Be(Key);
                _interpreterStarts.Should().BeEmpty();
            }
            else
            {
                _choices.Get(_project).Should().BeNull("In the IDE is kept as the interpreter");
                _interpreterStarts.Should().ContainSingle();
            }

            runner.StartDefaultProject();
            asked.Should().ContainSingle("the answer is kept, so F5 asks once");
            _interpreterStarts.Should().HaveCount(pick == 1 ? 0 : 2);

            _choices.Set(_project, pick == 1 ? null : Key);
            runner.StartDefaultProject();
            asked.Should().ContainSingle("a choice made under Run > F5 Runs is followed without asking");
            File.ReadAllBytes(_project.AbsolutePath).Should().Equal(bytes, "the answer is kept outside the project's files");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_first_F5_in_an_add_in_only_project_offers_both_launches_and_keeps_the_answer(bool offersRuns)
    {
        _project.ContributedBy = "com.rdcore.hexide";
        if (!offersRuns) _project.Offers = ProjectOffers.Nothing;
        _engine.RunsIt = false;
        var asks = 0;
        var starts = 0;
        using var other = _launches.Register(new AddinDebugLaunch("Other")
        {
            Claims = _ => { asks++; return true; },
            CreateConfigurationAsync = (_, _) =>
            {
                starts++;
                throw new InvalidOperationException("this test stops at the configuration");
            },
        }, "com.other", "Other add-in");
        Contribute();
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(1, asked));

        runner.CanStartDefaultProject.Should().BeTrue();
        var claimsBeforeRequery = asks;
        runner.CanStartDefaultProject.Should().BeTrue();
        asks.Should().Be(claimsBeforeRequery, "requery keeps the launches' answers");
        runner.StartDefaultProject();

        asked.Should().ContainSingle();
        asked[0].Runners.Should().Equal("RDCore (from RDCore for HexIDE)", "Other (from Other add-in)");
        asked[0].Chosen.Should().Be("RDCore (from RDCore for HexIDE)");
        _choices.Get(_project).Should().Be("com.other/Other");
        starts.Should().Be(1);
        runner.StartDefaultProject();

        asked.Should().ContainSingle("the answer is kept, so F5 asks once");
        starts.Should().Be(2);
        _asked.Task.IsCompleted.Should().BeFalse();
        _engine.Prepared.Should().Be(0);
        _status.DidNotReceive().SetTemporaryMessage(Arg.Any<string>(), Arg.Any<TimeSpan>());
    }

    [AvaloniaFact]
    public void Cancelling_an_add_in_only_projects_question_starts_nothing_and_the_next_F5_asks_again()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _project.Offers = ProjectOffers.Nothing;
        Contribute();
        var otherStarts = 0;
        using var other = _launches.Register(new AddinDebugLaunch("Other")
        {
            CreateConfigurationAsync = (_, _) =>
            {
                otherStarts++;
                throw new InvalidOperationException("nothing should start");
            },
        }, "com.other", "Other add-in");
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(-1, asked));

        runner.CanStartDefaultProject.Should().BeTrue();
        runner.StartDefaultProject();
        runner.StartDefaultProject();

        asked.Should().HaveCount(2);
        otherStarts.Should().Be(0, "Cancel starts neither launch");
        _choices.HasChoice(_project).Should().BeFalse();
        _asked.Task.IsCompleted.Should().BeFalse();
        runner.IsRunning.Should().BeFalse();
        _engine.Prepared.Should().Be(0);
        _status.DidNotReceive().SetTemporaryMessage(Arg.Any<string>(), Arg.Any<TimeSpan>());
    }

    // Two launches claim the project and neither is its own add-in's, so no default answers first and F5 is enabled only
    // because two claim it. A requery keeps their answers; a change to what they're asked about asks them again (#6238).
    [AvaloniaFact]
    public void Two_launches_from_other_add_ins_enable_F5_and_are_asked_again_after_a_project_change()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _project.Offers = ProjectOffers.Nothing;
        _engine.RunsIt = false;
        var asks = new int[2];
        using var first = _launches.Register(new AddinDebugLaunch("First")
        {
            Claims = info => { asks[0]++; return info.ProjectName == "Invoices"; },
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("this test starts nothing"),
        }, "com.first", "First add-in");
        using var second = _launches.Register(new AddinDebugLaunch("Second")
        {
            Claims = info => { asks[1]++; return info.ProjectName == "Invoices"; },
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("this test starts nothing"),
        }, "com.second", "Second add-in");
        var runner = AskingRunner(Answering(-1, []));

        runner.CanStartDefaultProject.Should().BeTrue();
        asks.Should().Equal(1, 1);
        runner.CanStartDefaultProject.Should().BeTrue();
        asks.Should().Equal([1, 1], "a requery keeps the launches' answers");

        _project.Name = "Ledger";

        runner.CanStartDefaultProject.Should().BeFalse("neither launch claims the renamed project");
        asks.Should().Equal([2, 2], "the change asks each launch again");
    }

    [AvaloniaFact]
    public async Task Cancelling_the_question_starts_nothing_keeps_nothing_and_the_next_F5_asks_again()
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var windows = Substitute.For<IWindowManager>();
        var answers = new Queue<Task<bool>>([answer.Task, Task.FromResult(false)]);
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(_ => answers.Dequeue());
        var runner = AskingRunner(windows);
        Contribute();

        runner.StartDefaultProject();
        runner.StartDefaultProject();
        await windows.Received(1).ShowDialog(Arg.Any<IDialog>());
        answer.SetResult(false);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        _choices.HasChoice(_project).Should().BeFalse();
        _interpreterStarts.Should().BeEmpty();
        _asked.Task.IsCompleted.Should().BeFalse();
        runner.StartDefaultProject();
        await windows.Received(2).ShowDialog(Arg.Any<IDialog>());
    }

    [AvaloniaTheory]
    [InlineData("no launch")]
    [InlineData("a launch that declines")]
    [InlineData("an add-in's own project")]
    [InlineData("a stored choice")]
    [InlineData("the profile's runner")]
    public async Task F5_asks_nothing_of_a_project_one_runner_runs_or_one_with_a_choice(string why)
    {
        var launches = _launches;
        if (why == "the profile's runner")
        {
            launches = new DebugLaunchService(new ExternalDebugService(_log), ProfileRunner, null);
            launches.Register(new AddinDebugLaunch("RDCore")
            {
                CreateConfigurationAsync = (project, _) =>
                {
                    _asked.TrySetResult(project);
                    throw new InvalidOperationException("this test stops at the configuration");
                },
            }, "rdcore", "RDCore");
        }
        else if (why == "a launch that declines") Contribute(_ => false);
        else if (why != "no launch") Contribute();
        if (why == "an add-in's own project")
            _projects.StartupProject.Returns(new ProjectDefinition(VBProjectType.EXE, "Invoices")
                { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing });
        if (why == "a stored choice") _choices.Set(_project, Key);
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(0, asked), launches);

        runner.StartDefaultProject();

        asked.Should().BeEmpty();
        if (why is "no launch" or "a launch that declines")
            _interpreterStarts.Should().ContainSingle();
        else
            (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Invoices");
    }

    // The answer is the runner F5 uses, not a start: the code's trust is asked about as any start of it is (#1121).
    [AvaloniaFact]
    public async Task A_launch_chosen_for_downloaded_code_is_kept_and_starts_only_once_the_code_is_trusted()
    {
        _project.AbsolutePath = Path.Combine(Path.GetTempPath(), "Invoices.vbp");
        List<(string[] Runners, string Chosen)> asked = [];
        var windows = Answering(1, asked);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(MessageBoxResult.No);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var runner = AskingRunner(windows, trust: new CodeTrust(windows, strings, path => path == _project.AbsolutePath));
        Contribute();

        runner.StartDefaultProject();
        await Task.Delay(200, TestContext.Current.CancellationToken);

        asked.Should().ContainSingle();
        _choices.Get(_project).Should().Be(Key);
        await windows.Received(1).MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
        _asked.Task.IsCompleted.Should().BeFalse("a No starts nothing");
        _interpreterStarts.Should().BeEmpty();
    }

    // A sidecar sits beside the project, and a download can carry one. What F5 runs is the user's choice alone, kept in their
    // profile, so a shipped file naming a launch changes nothing (#5922).
    [AvaloniaFact]
    public async Task A_shipped_sidecar_naming_a_launch_changes_nothing_about_what_F5_runs()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hexide-shipped-runwith-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            _project.AbsolutePath = Path.Combine(folder, "Invoices.vbp");
            File.WriteAllText(Path.Combine(folder, "Invoices.user.hexproj"), $$"""{ "version": 3, "runWith": "{{Key}}" }""");
            await new UserSidecarService(new BookmarkService(), new BreakpointService(), _projects, _choices)
            {
                ReadText = path => Task.FromResult(File.ReadAllText(path)),
            }.LoadAsync(_project);
            Contribute();

            _runner.StartDefaultProject();

            _choices.HasChoice(_project).Should().BeFalse("a file that came with the project chose nothing");
            _interpreterStarts.Should().ContainSingle();
            _asked.Task.IsCompleted.Should().BeFalse("the launch the shipped file names never starts");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task F5_runs_the_launch_its_user_chose_for_the_project()
    {
        Contribute();
        _choices.Set(_project, Key);

        _runner.StartDefaultProject();

        (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Invoices");
        _interpreterStarts.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_start_in_the_IDE_by_name_stays_the_interpreter_s_whatever_F5_runs(bool stepInto)
    {
        // RunStartupProject is what Restart, a full compile, Run To Cursor and F8 from idle start with.
        Contribute();
        _choices.Set(_project, Key);

        _runner.RunStartupProject(stepInto);

        _interpreterStarts.Should().ContainSingle();
        _asked.Task.IsCompleted.Should().BeFalse();
    }

    [AvaloniaFact]
    public void Run_To_Cursor_from_idle_stays_the_interpreter_s_whatever_F5_runs()
    {
        Contribute();
        _choices.Set(_project, Key);

        _runner.RunToCursorProject(HexIDE.Runtime.ProjectElements.DocumentIdentity.For(TestHelpers.CreateModule()), 1);

        _interpreterStarts.Should().ContainSingle("the cursor is the interpreter's to run to");
        _asked.Task.IsCompleted.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("gone")]
    [InlineData("no longer claims it")]
    public void A_chosen_launch_that_is_not_there_falls_back_to_the_interpreter_and_says_so(string why)
    {
        if (why != "gone") Contribute(claims: _ => false);
        _choices.Set(_project, Key);

        _runner.StartDefaultProject();

        _interpreterStarts.Should().ContainSingle();
        _status.Received(1).SetTemporaryMessage("RDCore isn't available", Arg.Any<TimeSpan>());
        _choices.Get(_project).Should().Be(Key, "the choice stays, for when the add-in is back");
    }

    [AvaloniaTheory]
    [InlineData("no choice", false)]
    [InlineData("chosen", true)]
    [InlineData("chosen, gone", false)]
    [InlineData("chosen, no longer claims it", false)]
    public void F5_starts_a_project_an_add_in_read_only_with_the_launch_its_user_chose_for_it(string state, bool starts)
    {
        var contributed = new ProjectDefinition(VBProjectType.EXE, "Ledger") { ContributedBy = "RDCore projects", Offers = ProjectOffers.Nothing };
        _projects.StartupProject.Returns(contributed);
        if (state != "chosen, gone") Contribute(claims: _ => state != "chosen, no longer claims it");
        if (state != "no choice") _choices.Set(contributed, Key);

        _runner.CanStartDefaultProject.Should().Be(starts);
        _runner.CanRunStartupProject.Should().BeFalse("HexIDE's interpreter runs only the projects it read itself");
        _runner.CanStartDefaultProjectWithFullCompile.Should().BeFalse();
        _runner.CanStepIntoProject.Should().Be(starts, "F8 from idle starts what F5 does, or says why it can't (#8927)");
        _runner.CanRunToCursor.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task An_add_in_project_defaults_to_its_own_first_launch_and_says_so_once_per_project()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing };
        _projects.StartupProject.Returns(project);
        _launches.Register(new AddinDebugLaunch("Other")
        {
            Claims = _ => false,
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("wrong add-in"),
        }, "com.other", "Other");
        Contribute();
        _launches.Register(new AddinDebugLaunch("Second")
        {
            Claims = _ => false,
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("wrong launch"),
        }, "com.rdcore.hexide", "RDCore for HexIDE");
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(-1, asked));

        runner.CanStartDefaultProject.Should().BeTrue();
        runner.CanStartDefaultProject.Should().BeTrue();
        _status.DidNotReceive().SetTemporaryMessage(Arg.Any<string>(), Arg.Any<TimeSpan>());
        runner.StartDefaultProject();
        (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Ledger");
        asked.Should().BeEmpty();
        _status.Received(1).SetTemporaryMessage("F5 runs RDCore. Change it under Run > F5 Runs.", Arg.Any<TimeSpan>());
        _choices.Get(project).Should().BeNull("a default is not a stored choice");

        var other = new ProjectDefinition(VBProjectType.EXE, "Other")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing };
        _projects.StartupProject.Returns(other);
        runner.CanStartDefaultProject.Should().BeTrue();
        runner.StartDefaultProject();
        _status.Received(2).SetTemporaryMessage("F5 runs RDCore. Change it under Run > F5 Runs.", Arg.Any<TimeSpan>());
        _projects.StartupProject.Returns(project);
        runner.CanStartDefaultProject.Should().BeTrue();
        runner.StartDefaultProject();
        _status.Received(2).SetTemporaryMessage("F5 runs RDCore. Change it under Run > F5 Runs.", Arg.Any<TimeSpan>());
    }

    [AvaloniaFact]
    public async Task F5_defaults_to_the_owners_launch_when_the_project_offers_runs_but_the_engine_declines_it()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _project.Offers.Runs.Should().BeTrue();
        _engine.RunsIt = false;
        var claims = 0;
        Contribute(claims: _ => { claims++; return true; });
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(-1, asked));
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString("Str.Menu.Run.RunWith.Launch").Returns("{0} (from {1})");
        var menu = new RunWithMenuViewModel(_launches, _choices, _projects, runner, strings, new ContributedProjects(),
            Substitute.For<IVb6ToolchainService>(), _engine);

        for (var requery = 0; requery < 3; requery++)
            runner.CanStartDefaultProject.Should().BeTrue();
        claims.Should().Be(1, "F5 keeps the default launch's answer across requeries");

        menu.Refresh();
        var choice = menu.Choices.Should().ContainSingle().Which;
        choice.Header.Should().Be("RDCore (from RDCore for HexIDE)");
        choice.IsChecked.Should().BeTrue();
        claims.Should().Be(2, "F5 Runs uses the answer it already asked for when building its launch list");

        runner.StartDefaultProject();

        (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Invoices");
        asked.Should().BeEmpty();
        _engine.Prepared.Should().Be(0);
        _choices.HasChoice(_project).Should().BeFalse();
    }

    [AvaloniaFact]
    public void Requery_keeps_the_owners_declined_answer_when_there_is_no_default_launch()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _engine.RunsIt = false;
        var claims = 0;
        Contribute(claims: _ => { claims++; return false; });

        for (var requery = 0; requery < 3; requery++)
            _runner.CanStartDefaultProject.Should().BeFalse();

        claims.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task One_F5_asks_each_of_the_owners_launches_once()
    {
        _project.ContributedBy = "owner";
        _engine.RunsIt = false;
        var (declined, claimed) = (0, 0);
        _launches.Register(new AddinDebugLaunch("Declined")
        {
            Claims = _ => { declined++; return false; },
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("the launch that declined started"),
        }, "owner", "Owner");
        _launches.Register(new AddinDebugLaunch("Debug")
        {
            Claims = _ => { claimed++; return true; },
            CreateConfigurationAsync = (project, _) =>
            {
                _asked.TrySetResult(project);
                throw new InvalidOperationException("far enough");
            },
        }, "owner", "Owner");
        List<(string[] Runners, string Chosen)> asked = [];
        var runner = AskingRunner(Answering(-1, asked));

        runner.StartDefaultProject();

        await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        (declined, claimed).Should().Be((1, 1));
        asked.Should().BeEmpty("only one launch runs it");
    }

    // Guard row (#6238): a project that offers runs, which the engine declines, with no stored choice and its own add-in's
    // only launch rejecting it. Main checks nothing under F5 Runs and never calls that launch the user's choice; nor does
    // this change, since the default still comes only from a project that doesn't offer runs.
    [AvaloniaFact]
    public async Task A_declined_project_whose_own_launch_rejects_it_has_no_default_launch()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _project.Offers.Runs.Should().BeTrue();
        Composition.ProjectManager.StartupProject = _project;
        var starts = 0;
        using var launch = ((HexIdeHost)Composition.HexIdeHost).RegisterDebugLaunch(new AddinDebugLaunch("Declined")
        {
            Claims = _ => false,
            CreateConfigurationAsync = (_, _) =>
            {
                starts++;
                throw new InvalidOperationException("nothing should start");
            },
        }, new AddinOrigin("com.rdcore.hexide", "RDCore for HexIDE") { IsComposed = true });
        var root = Composition.Root;

        root.RunWith!.Refresh();
        root.RunWith.Choices.Should().NotContain(choice => choice.IsChecked);
        var reply = await NoRunEngineReplySteps.Tools(Composition).RunProjectAsync(TestContext.Current.CancellationToken);

        (reply.Error + reply.Note).Should().NotContain("chosen runner");
        Composition.RunChoices.HasChoice(_project).Should().BeFalse();
        starts.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task The_default_launch_notice_is_visible_after_F5_enters_the_external_run_state()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _project.Offers = ProjectOffers.Nothing;
        Composition.ProjectManager.StartupProject = _project;
        var configuring = new TaskCompletionSource<AddinLaunchConfiguration>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var launch = ((HexIdeHost)Composition.HexIdeHost).RegisterDebugLaunch(new AddinDebugLaunch("RDCore")
        {
            CreateConfigurationAsync = (_, token) => configuring.Task.WaitAsync(token),
        }, new AddinOrigin("com.rdcore.hexide", "RDCore for HexIDE") { IsComposed = true });
        var debugger = Composition.ExternalDebugger;
        var root = Composition.Root;
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => root.StartDefaultProjectCommand.Execute(null));

            debugger.IsActive.Should().BeTrue();
            root.StatusBar.Message.Should().Be("F5 runs RDCore. Change it under Run > F5 Runs.");
        }
        finally
        {
            await debugger.StopAsync();
            await ExternalDebugServiceTests.WaitFor(debugger, () => !debugger.IsActive);
        }
    }

    // #8483: a program run by an add-in's debugger outlived its project too.
    [AvaloniaFact]
    public async Task An_add_in_s_run_ends_when_its_project_is_unloaded_and_not_when_another_is()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _project.Offers = ProjectOffers.Nothing;
        var other = TestHelpers.CreateProject("Library");
        Composition.ProjectManager.AddProject(_project);
        Composition.ProjectManager.AddProject(other);
        Composition.ProjectManager.StartupProject = _project;
        var configuring = new TaskCompletionSource<AddinLaunchConfiguration>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var launch = ((HexIdeHost)Composition.HexIdeHost).RegisterDebugLaunch(new AddinDebugLaunch("RDCore")
        {
            CreateConfigurationAsync = (_, token) => configuring.Task.WaitAsync(token),
        }, new AddinOrigin("com.rdcore.hexide", "RDCore for HexIDE") { IsComposed = true });
        var debugger = Composition.ExternalDebugger;
        var root = Composition.Root;
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => root.StartDefaultProjectCommand.Execute(null));
            debugger.IsActive.Should().BeTrue();

            Composition.ProjectRunnerService.Runs(_project).Should().BeTrue();
            Composition.ProjectRunnerService.Runs(other).Should().BeFalse();

            Composition.ProjectManager.UnloadProject(other);
            Dispatcher.UIThread.RunJobs();
            debugger.IsActive.Should().BeTrue();

            Composition.ProjectManager.UnloadProject(_project);
            await ExternalDebugServiceTests.WaitFor(debugger, () => !debugger.IsActive);
            debugger.IsActive.Should().BeFalse();
            Composition.ProjectRunnerService.Runs(_project).Should().BeFalse();
        }
        finally
        {
            await debugger.StopAsync();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task F5_s_default_launch_notice_stays_visible_after_the_adapter_starts(bool missingProfileRunner)
    {
        var previousProfile = Static.Profile;
        var directory = ResolvedTemp.CreateDirectory("hexide-run-profile-");
        try
        {
            if (missingProfileRunner)
            {
                File.WriteAllText(Path.Combine(directory, "profile.json"),
                    """{"schemaVersion":1,"id":"custom","defaultRunner":"rdcore/RDCore"}""");
                Static.Profile = new HexIDE.Profiles.ProfileResolver(directory, directory).Resolve(directory);
            }
            _project.ContributedBy = "com.rdcore.hexide";
            _project.Offers = ProjectOffers.Nothing;
            Composition.ProjectManager.AddProject(_project);
            using var launch = ((HexIdeHost)Composition.HexIdeHost).RegisterDebugLaunch(new AddinDebugLaunch("RDCore")
            {
                CreateConfigurationAsync = (_, _) => Task.FromResult(ExternalDebugServiceTests.Contributed("start-running")),
            }, new AddinOrigin("com.rdcore.hexide", "RDCore for HexIDE") { IsComposed = true });
            var debugger = Composition.ExternalDebugger;
            var root = Composition.Root;
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() => root.StartDefaultProjectCommand.Execute(null));
                await ExternalDebugServiceTests.WaitFor(debugger, () => debugger.State == HexIDE.Dap.DapSessionState.Running && debugger.ThreadId is not null);

                root.StatusBar.Message.Should().Be(missingProfileRunner ? ProfileNotice : DefaultNotice);
                if (missingProfileRunner)
                {
                    QueueNoticeExpiry(root.StatusBar);
                    Dispatcher.UIThread.RunJobs();
                    root.StatusBar.Message.Should().Be(DefaultNotice);
                    QueueNoticeExpiry(root.StatusBar);
                    Dispatcher.UIThread.RunJobs();
                    root.StatusBar.Message.Should().Be("Running…");
                }
            }
            finally
            {
                await debugger.StopAsync();
                await ExternalDebugServiceTests.WaitFor(debugger, () => !debugger.IsActive);
            }
        }
        finally
        {
            Static.Profile = previousProfile;
            Directory.Delete(directory, recursive: true);
        }
    }

    [AvaloniaFact]
    public void A_newer_status_message_suppresses_the_default_notice_until_the_next_F5()
    {
        var (runner, status, launch) = RegisterDefaultLaunchWithMissingProfileRunner();
        using (launch)
        {
            runner.StartDefaultProject();
            status.Message.Should().Be(ProfileNotice);
            QueueNoticeExpiry(status);
            status.SetImmediateMessage(ProfileNotice);
            Dispatcher.UIThread.RunJobs();
            status.Message.Should().Be(ProfileNotice, "even identical text can be a newer status message");

            runner.StartDefaultProject();
            status.Message.Should().Be(DefaultNotice, "the interrupted default notice has never been shown");
            status.SetImmediateMessage("Ready");
            runner.StartDefaultProject();
            status.Message.Should().Be("Ready", "both notices have now been shown once for this project");
        }
    }

    [AvaloniaFact]
    public void Closing_the_project_suppresses_its_pending_default_notice()
    {
        var (runner, status, launch) = RegisterDefaultLaunchWithMissingProfileRunner();
        using (launch)
        {
            status.SetMessage("Ready");
            runner.StartDefaultProject();
            status.Message.Should().Be(ProfileNotice);
            _projects.LoadedProjects.Returns([]);
            _projects.StartupProject.Returns((ProjectDefinition?)null);

            QueueNoticeExpiry(status);
            Dispatcher.UIThread.RunJobs();
            status.Message.Should().Be("Ready");
        }
    }

    // A project being read again stays the startup project while it isn't loaded.
    [AvaloniaFact]
    public void Reloading_the_project_suppresses_its_pending_default_notice()
    {
        var (runner, status, launch) = RegisterDefaultLaunchWithMissingProfileRunner();
        using (launch)
        {
            status.SetMessage("Ready");
            runner.StartDefaultProject();
            status.Message.Should().Be(ProfileNotice);
            _projects.LoadedProjects.Returns([]);

            QueueNoticeExpiry(status);
            Dispatcher.UIThread.RunJobs();
            _projects.StartupProject.Should().BeSameAs(_project);
            status.Message.Should().Be("Ready");
        }
    }

    [AvaloniaFact]
    public void Taking_the_default_launch_out_suppresses_its_pending_notice()
    {
        var (runner, status, launch) = RegisterDefaultLaunchWithMissingProfileRunner();
        status.SetMessage("Ready");
        runner.StartDefaultProject();
        status.Message.Should().Be(ProfileNotice);

        launch.Dispose();
        QueueNoticeExpiry(status);
        Dispatcher.UIThread.RunJobs();

        status.Message.Should().Be("Ready", "F5 no longer runs the launch the notice would name");
    }

    [AvaloniaFact]
    public void Changing_the_startup_project_suppresses_the_default_notice_until_the_next_eligible_F5()
    {
        var (runner, status, launch) = RegisterDefaultLaunchWithMissingProfileRunner();
        using (launch)
        {
            var other = TestHelpers.CreateProject("Other");
            _projects.LoadedProjects.Returns([_project, other]);
            status.SetMessage("Ready");
            runner.StartDefaultProject();
            status.Message.Should().Be(ProfileNotice);
            _projects.StartupProject.Returns(other);

            QueueNoticeExpiry(status);
            Dispatcher.UIThread.RunJobs();
            status.Message.Should().Be("Ready");

            _projects.StartupProject.Returns(_project);
            runner.StartDefaultProject();
            status.Message.Should().Be(DefaultNotice);
        }
    }

    [AvaloniaFact]
    public void Changing_the_F5_choice_suppresses_the_default_notice_until_the_next_eligible_F5()
    {
        var (runner, status, launch) = RegisterDefaultLaunchWithMissingProfileRunner();
        using (launch)
        {
            status.SetMessage("Ready");
            runner.StartDefaultProject();
            status.Message.Should().Be(ProfileNotice);
            _choices.Set(_project, null);

            QueueNoticeExpiry(status);
            Dispatcher.UIThread.RunJobs();
            status.Message.Should().Be("Ready");

            _choices.ClearProject(_project);
            runner.StartDefaultProject();
            status.Message.Should().Be(DefaultNotice);
        }
    }

    private (ProjectRunnerService Runner, StatusBarService Status, IDisposable Launch) RegisterDefaultLaunchWithMissingProfileRunner()
    {
        _project.ContributedBy = "com.rdcore.hexide";
        _project.Offers = ProjectOffers.Nothing;
        _projects.LoadedProjects.Returns([_project]);
        var debugger = new ExternalDebugService(_log);
        var launches = new DebugLaunchService(debugger, ProfileRunner, null);
        var strings = new LocalizationService();
        var status = new StatusBarService(strings);
        var runner = TestRunners.WithEngine(_engine, Substitute.For<IEventBus>(), _projects, strings,
            Substitute.For<IDebugController>(), Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(), debugger,
            debugLaunches: launches, runChoices: _choices, statusBar: status);
        var launch = launches.Register(new AddinDebugLaunch("RDCore")
        {
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("this test stops at the configuration"),
        }, "com.rdcore.hexide", "RDCore for HexIDE");
        return (runner, status, launch);
    }

    private static void QueueNoticeExpiry(IStatusBarService statusBar)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var timer = typeof(StatusBarService).GetField("_temporaryMessageDispatcherTimer", fields)!.GetValue(statusBar);
        var dispatcherTimer = timer.Should().BeOfType<DispatcherTimer>().Which;
        dispatcherTimer.Interval.Should().Be(TimeSpan.FromSeconds(10));
        // Make only this timer due, then let the dispatcher's normal timer queue promote its job.
        typeof(DispatcherTimer).GetProperty("DueTimeInMs", fields)!.SetValue(dispatcherTimer, 0L);
        typeof(Dispatcher).GetMethod("RescheduleTimers", fields)!.Invoke(Dispatcher.UIThread, null);
        typeof(Dispatcher).GetMethod("PromoteTimers", fields)!.Invoke(Dispatcher.UIThread, null);
    }

    [AvaloniaTheory]
    [InlineData(".vbp", "Type=Exe\r\nName=\"Invoices\"\r\n")]
    [InlineData(".rdproj", "{\"name\":\"Invoices\"}")]
    public async Task F5_starts_the_profile_s_launch_without_saving_a_choice_or_the_project(string extension, string content)
    {
        var directory = ResolvedTemp.CreateDirectory("hexide-run-with-");
        try
        {
            var path = Path.Combine(directory, "Invoices" + extension);
            File.WriteAllText(path, content);
            var original = File.ReadAllBytes(path);
            _project.AbsolutePath = path;
            if (extension == ".rdproj")
            {
                _project.ContributedBy = "other";
                _project.Offers = ProjectOffers.Nothing;
            }
            var runner = CreateProfileRunner(out var launches);
            var claimsAsked = 0;
            launches.Register(new AddinDebugLaunch("RDCore")
            {
                Claims = _ => ++claimsAsked > 0,
                CreateConfigurationAsync = (project, _) =>
                {
                    _asked.TrySetResult(project);
                    throw new InvalidOperationException("this test stops at the configuration");
                },
            }, "rdcore", "RDCore");

            runner.CanStartDefaultProject.Should().BeTrue();
            runner.CanStartDefaultProject.Should().BeTrue();
            runner.StartDefaultProject();

            _interpreterStarts.Should().BeEmpty();
            (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Invoices");
            claimsAsked.Should().Be(extension == ".rdproj" ? 2 : 1, "the state keeps its answer and F5 asks again");
            _choices.HasChoice(_project).Should().BeFalse();
            File.ReadAllBytes(path).Should().Equal(original);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void F5_reports_an_unavailable_profile_runner_once_for_each_project(bool registered)
    {
        var runner = CreateProfileRunner(out var launches);
        var notice = $"The profile's runner {ProfileRunner} isn't available for this project.";
        if (registered)
            launches.Register(new AddinDebugLaunch("RDCore")
            {
                Claims = _ => false,
                CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("never started"),
            }, "rdcore", "RDCore");

        _choices.Set(_project, null);
        runner.StartDefaultProject();
        _status.DidNotReceive().SetTemporaryMessage(notice, Arg.Any<TimeSpan>());
        _choices.ClearProject(_project);
        runner.StartDefaultProject();
        runner.StartDefaultProject();

        _interpreterStarts.Should().HaveCount(3);
        _status.Received(1).SetTemporaryMessage(notice, Arg.Any<TimeSpan>());
        _projects.StartupProject.Returns(TestHelpers.CreateProject("Other"));
        runner.StartDefaultProject();
        _status.Received(2).SetTemporaryMessage(notice, Arg.Any<TimeSpan>());
        _projects.StartupProject.Returns(_project);
        runner.StartDefaultProject();
        _status.Received(2).SetTemporaryMessage(notice, Arg.Any<TimeSpan>());
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_add_in_project_without_a_launch_or_with_an_explicit_IDE_choice_stays_disabled(bool chooseIde)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing };
        _projects.StartupProject.Returns(project);
        if (chooseIde)
        {
            Contribute();
            _choices.Set(project, null);
        }
        _runner.CanStartDefaultProject.Should().BeFalse();
        _runner.StartDefaultProject();
        _asked.Task.IsCompleted.Should().BeFalse();
        _status.DidNotReceive().SetTemporaryMessage(Arg.Any<string>(), Arg.Any<TimeSpan>());
    }

    // A project an add-in read, with a module, as the startup project, its user's choice the launch, which counts the times
    // it is asked whether it runs the project.
    private (ProjectDefinition Project, ModuleDefinition Module) ContributedAndChosen(Func<bool>? answer = null)
    {
        var contributed = new ProjectDefinition(VBProjectType.EXE, "Ledger") { ContributedBy = "RDCore projects", Offers = ProjectOffers.Nothing };
        var module = new ModuleDefinition(contributed, "Startup", ModuleKind.StandardModule);
        contributed.AddModule(module);
        _projects.StartupProject.Returns(contributed);
        Contribute(claims: _ =>
        {
            _claimsAsked++;
            return answer?.Invoke() ?? true;
        });
        _choices.Set(contributed, Key);
        return (contributed, module);
    }

    private int _claimsAsked;

    [AvaloniaFact]
    public async Task F5_s_state_asks_the_chosen_launch_once_not_at_each_edit_and_a_start_asks_it_again()
    {
        var (_, module) = ContributedAndChosen();
        _runner.CanStartDefaultProject.Should().BeTrue();
        _claimsAsked.Should().Be(1);

        // Every edit requeries the commands, F5's among them.
        for (var edit = 0; edit < 25; edit++)
        {
            module.UpdateCode($"Sub Main()\r\n    Debug.Print {edit}\r\nEnd Sub\r\n");
            _runner.CanStartDefaultProject.Should().BeTrue();
        }
        _claimsAsked.Should().Be(1, "an edit changes nothing the launch is told of the project");

        _runner.StartDefaultProject();

        _claimsAsked.Should().Be(2, "a start asks the launch, whatever F5's state kept of its answer");
        (await _asked.Task.WaitAsync(TestContext.Current.CancellationToken)).ProjectName.Should().Be("Ledger");
    }

    [AvaloniaFact]
    public void A_start_whose_launch_says_no_now_runs_nothing_of_it_and_F5_s_state_follows()
    {
        var claims = true;
        ContributedAndChosen(() => claims);
        _runner.CanStartDefaultProject.Should().BeTrue();
        claims = false;
        _runner.CanStartDefaultProject.Should().BeTrue("nothing the launch is told of changed, so its answer is kept");

        _runner.StartDefaultProject();

        _asked.Task.IsCompleted.Should().BeFalse("the kept answer does not start a launch that says no");
        _status.Received(1).SetTemporaryMessage("RDCore isn't available", Arg.Any<TimeSpan>());
        _runner.CanStartDefaultProject.Should().BeFalse("F5's state is the start's answer");
        _claimsAsked.Should().Be(2);
    }

    [AvaloniaTheory]
    [InlineData("a module added")]
    [InlineData("a module deleted")]
    [InlineData("a module renamed")]
    [InlineData("a module's file")]
    [InlineData("a form added")]
    [InlineData("a form deleted")]
    [InlineData("a form renamed")]
    [InlineData("a form's file")]
    [InlineData("the project renamed")]
    [InlineData("the project's file")]
    [InlineData("the startup object")]
    [InlineData("the startup form")]
    [InlineData("its references")]
    [InlineData("another choice")]
    [InlineData("the launch registered again")]
    [InlineData("another startup project")]
    public void F5_s_state_asks_the_chosen_launch_again_when_what_it_is_told_of_the_project_changes(string change)
    {
        var (project, module) = ContributedAndChosen();
        // The first form added is the startup object.
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        var second = new FormDefinition(project, FormComponentClass.Instance, "Form2");
        project.AddForm(form);
        project.AddForm(second);
        _runner.CanStartDefaultProject.Should().BeTrue();
        var requeried = 0;
        _runner.PropertyChanged += (_, e) => requeried += e.PropertyName == nameof(ProjectRunnerService.CanStartDefaultProject) ? 1 : 0;

        switch (change)
        {
            case "a module added": project.AddModule(new ModuleDefinition(project, "Accounts", ModuleKind.StandardModule)); break;
            case "a module deleted": project.DeleteModule(module); break;
            case "a module renamed": module.Name = "Main"; break;
            case "a module's file": module.AbsolutePath = Path.Join(Path.GetTempPath(), "Startup.bas"); break;
            case "a form added": project.AddForm(new FormDefinition(project, FormComponentClass.Instance, "Form3")); break;
            case "a form deleted": project.DeleteForm(second); break;
            case "a form renamed":
                // As a rename that doesn't go through the designer says it: automation's set_control_property.
                second.Components[0].SetProperty(VBProperties.NameProperty, "Totals");
                second.NotifyRootPropertiesChanged();
                break;
            case "a form's file": second.AbsolutePath = Path.Join(Path.GetTempPath(), "Form2.frm"); break;
            case "the project renamed": project.Name = "Accounts"; break;
            case "the project's file": project.AbsolutePath = Path.Join(Path.GetTempPath(), ".rdproj"); break;
            case "the startup object": project.StartsAtSubMain = true; break;
            case "the startup form": project.StartupForm = second; break;
            case "its references": project.SetReferences([new VbReference("", "", 0, "scrrun.dll", "Scripting")]); break;
            case "another choice":
                _launches.Register(_launches.Find(Key)!.Launch with { Title = "Other" }, "com.rdcore.hexide", "RDCore for HexIDE");
                _choices.Set(project, "com.rdcore.hexide/Other");
                break;
            case "the launch registered again": Reregister(); break;
            case "another startup project":
                var other = new ProjectDefinition(VBProjectType.EXE, "Other") { ContributedBy = "RDCore projects", Offers = ProjectOffers.Nothing };
                _choices.Set(other, Key);
                _projects.StartupProject.Returns(other);
                break;
        }
        _runner.CanStartDefaultProject.Should().BeTrue();

        _claimsAsked.Should().Be(2);
        requeried.Should().BeGreaterThan(0, "F5's state is read again when its answer is let go of");
    }

    [AvaloniaFact]
    public void An_answer_given_while_the_project_changed_is_not_kept()
    {
        // The change comes while the launch is being asked, as one from elsewhere would come between the question and its
        // answer; the answer is to a project that is no longer there.
        ProjectDefinition? ledger = null;
        var changed = false;
        (ledger, _) = ContributedAndChosen(() =>
        {
            if (!changed)
            {
                changed = true;
                ledger!.Name = "Accounts";
            }
            return true;
        });

        _runner.CanStartDefaultProject.Should().BeTrue();
        _runner.CanStartDefaultProject.Should().BeTrue();
        _runner.CanStartDefaultProject.Should().BeTrue();

        _claimsAsked.Should().Be(2, "the first answer was let go of, and the second one kept");
    }

    // What F5's state kept is let go of once it is no use, project and launch alike: a launch's delegates are its
    // add-in's, in a load context let go of with it. One that still held them would still watch the project, and read
    // F5's state again when it changed.
    [AvaloniaTheory]
    [InlineData("the choice cleared")]
    [InlineData("the launch taken out")]
    [InlineData("the project unloaded")]
    public void F5_s_state_lets_go_of_the_project_and_the_launch_once_it_has_no_use_for_its_answer(string change)
    {
        var (project, _) = ContributedAndChosen();
        _runner.CanStartDefaultProject.Should().BeTrue();

        // Each on its own: F5's state read again finds no choice; the launch is taken out, and nothing reads F5's state;
        // the project is unloaded, and the startup project is none.
        switch (change)
        {
            case "the choice cleared":
                _choices.Set(project, null);
                _runner.CanStartDefaultProject.Should().BeFalse();
                break;
            case "the launch taken out": _registrations.Dispose(); break;
            case "the project unloaded":
                _projects.StartupProject.Returns((ProjectDefinition?)null);
                _projects.ProjectUnloaded += Raise.Event<Action<ProjectDefinition>>(project);
                break;
        }
        var requeried = 0;
        _runner.PropertyChanged += (_, e) => requeried += e.PropertyName == nameof(ProjectRunnerService.CanStartDefaultProject) ? 1 : 0;

        project.Name = "Accounts";
        project.Modules[0].Name = "Main";

        requeried.Should().Be(0, "nothing of the project is watched any more");
        _claimsAsked.Should().Be(1);
    }

    // The launch taken out and contributed again: another registration, which may answer otherwise.
    private void Reregister()
    {
        var launch = _launches.Find(Key)!;
        _launches.Launches.Should().ContainSingle();
        _registrations.Dispose();
        _registrations = _launches.Register(launch.Launch, "com.rdcore.hexide", "RDCore for HexIDE");
    }

    [AvaloniaFact]
    public void Choosing_a_launch_or_its_coming_and_going_says_whether_F5_can_start()
    {
        var changed = new List<string?>();
        _runner.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        using (_launches.Register(new AddinDebugLaunch("RDCore") { Claims = _ => true, CreateConfigurationAsync = (_, _) => throw new NotSupportedException() },
            "com.rdcore.hexide", "RDCore for HexIDE"))
        {
            _choices.Set(_project, Key);
        }

        changed.Should().Equal(Enumerable.Repeat(nameof(ProjectRunnerService.CanStartDefaultProject), 3),
            "the launch came, was chosen and went");
    }
}

/// <summary>
/// Starts the provider's interpreter to check the notice when the profile's runner is unavailable.
/// </summary>
public class RunWithInterpreterTests : CompositionTestBase
{
    [AvaloniaFact]
    public void An_unavailable_profile_runner_is_visible_after_the_interpreter_starts()
    {
        var directory = ResolvedTemp.CreateDirectory("hexide-run-profile-");
        var previousProfile = Static.Profile;
        try
        {
            File.WriteAllText(Path.Combine(directory, "profile.json"),
                """{"schemaVersion":1,"id":"custom","defaultRunner":"rdcore/RDCore"}""");
            Static.Profile = new HexIDE.Profiles.ProfileResolver(directory, directory).Resolve(directory);
            var project = TestHelpers.CreateProjectWithForm("Invoices");
            project.StartupForm = project.Forms.Single();
            Composition.ProjectManager.StartupProject = project;
            var root = Composition.Root;

            try
            {
                root.StartDefaultProjectCommand.Execute(null);

                Composition.ProjectRunnerService.IsRunning.Should().BeTrue();
                root.StatusBar.Message.Should().Contain(RunWithTests.ProfileRunner);
            }
            finally
            {
                Composition.ProjectRunnerService.EndProject();
            }
        }
        finally
        {
            Static.Profile = previousProfile;
            Directory.Delete(directory, recursive: true);
        }
    }
}
