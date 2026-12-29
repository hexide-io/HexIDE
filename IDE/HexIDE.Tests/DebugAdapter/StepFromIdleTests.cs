using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using HexIDE.Addins;
using HexIDE.Dap;
using HexIDE.Debugging;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;

namespace HexIDE.Tests.DebugAdapter;

/// <summary>F8 with nothing running starts what F5 would, stopped where the program's code begins (#8927).</summary>
public class StepFromIdleTests : IdeCompositionTestBase
{
    private const string Key = "com.example/Acme";
    private readonly ProjectDefinition project = TestHelpers.CreateProject("Invoices");
    private readonly IProjectManager projects = Substitute.For<IProjectManager>();
    private readonly RunChoiceStore choices = new();
    private readonly IStatusBarService status = Substitute.For<IStatusBarService>();
    private readonly IDebugController engineDebugger = Substitute.For<IDebugController>();
    private readonly StandInRunEngine engine = new();
    private readonly ExternalDebugService debugger;
    private readonly DebugLaunchService launches;
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-step-idle-").FullName;
    private string output = "";
    private int made;

    public StepFromIdleTests()
    {
        // The composed one, as the automation tools follow that.
        debugger = Composition.ExternalDebugger;
        debugger.Output += text => output += text;
        launches = new DebugLaunchService(debugger);
        projects.StartupProject.Returns(project);
        projects.LoadedProjects.Returns([project]);
        engine.Run.Ended.SetResult(null);
    }

    public override async ValueTask DisposeAsync()
    {
        await debugger.StopAsync();
        await ExternalDebugServiceTests.WaitFor(debugger, () => !debugger.IsActive);
        Directory.Delete(directory, true);
        await base.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    private ProjectRunnerService Runner(IWindowManager? windows = null, CodeTrust? trust = null)
    {
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        strings.GetString("Str.Menu.Run.RunWith.Launch").Returns("{0} (from {1})");
        strings.GetString("Str.Debug.StepIn.Cannot").Returns("{0} can't");
        strings.GetString("Str.Debug.StepIn.InTheIde").Returns("{0} can't, so in the IDE");
        strings.GetString("Str.Debug.RunWith.Default").Returns("F5 runs {0}");
        return TestRunners.WithEngine(engine, Substitute.For<IEventBus>(), projects, strings, engineDebugger,
            Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(), debugger, debugLaunches: launches, runChoices: choices,
            statusBar: status, trust: trust, runnerQuestion: windows is null ? null : new RunnerQuestion(windows, strings));
    }

    private IDisposable Contribute(object? stopAtStart, object? launch = null, string mode = "entry", string? fails = null) => launches.Register(new AddinDebugLaunch("Acme")
    {
        StopAtStartArguments = stopAtStart is null ? null : JsonSerializer.SerializeToElement(stopAtStart),
        CreateConfigurationAsync = (_, _) =>
        {
            made++;
            if (fails is not null) throw new InvalidOperationException(fails);
            return Task.FromResult(new AddinLaunchConfiguration
            {
                Executable = Path.GetFullPath("../../../dotnet" + (OperatingSystem.IsWindows() ? ".exe" : ""), RuntimeEnvironment.GetRuntimeDirectory()),
                Arguments = [typeof(Dap.TestAdapter.Program).Assembly.Location, mode], WorkingDirectory = directory, AdapterId = "acme",
                Launch = JsonSerializer.SerializeToElement(launch ?? new { program = "Main", stopOnEntry = false }),
            });
        },
    }, "com.example", "Acme tools");

    private static readonly object Entry = new { stopOnEntry = true };

    private static void Step(ProjectRunnerService runner, string step)
    {
        switch (step)
        {
            case "into": runner.StepIntoProject(); break;
            case "over": runner.StepOverProject(); break;
            default: runner.StepOutProject(); break;
        }
    }

    [AvaloniaTheory]
    [InlineData("into")]
    [InlineData("over")]
    [InlineData("out")]
    public async Task A_step_starts_F5s_debugger_with_its_arguments_for_the_stop(string step)
    {
        project.Offers = ProjectOffers.Nothing;
        using var launch = Contribute(Entry);
        choices.Set(project, Key);
        var runner = Runner();
        runner.CanStepIntoProject.Should().BeTrue();
        runner.StepFromIdle.Should().Be((launches.Launches.Single(), (string?)null));

        Step(runner, step);
        await ExternalDebugServiceTests.WaitFor(debugger, () => debugger.CanEvaluate);

        debugger.Stop!.Reason.Should().Be("entry");
        debugger.CurrentLocation!.Value.Line.Should().Be(3);
        using var sent = JsonDocument.Parse(output["launch: ".Length..output.IndexOf('\n')]);
        sent.RootElement.EnumerateObject().Select(member => (member.Name, member.Value.ToString())).Should()
            .BeEquivalentTo([("program", "Main"), ("stopOnEntry", "True")]);
        engine.Prepared.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task F5_leaves_the_arguments_out()
    {
        using var launch = Contribute(Entry);
        choices.Set(project, Key);

        Runner().StartDefaultProject();
        await ExternalDebugServiceTests.WaitFor(debugger, () => made == 1 && !debugger.IsActive);

        output.Should().Contain("\"stopOnEntry\":false").And.NotContain("didn't stop");
    }

    // What the debugger was told, it didn't do. Nobody could otherwise tell why the program came and went.
    [AvaloniaFact]
    public async Task A_program_that_ends_without_the_stop_says_so()
    {
        using var launch = Contribute(new { stopAtEntry = true });
        choices.Set(project, Key);
        var noticed = 0;
        debugger.Noticed += () => noticed++;

        Runner().StepIntoProject();
        await ExternalDebugServiceTests.WaitFor(debugger, () => made == 1 && !debugger.IsActive);

        output.Should().Contain("Acme (from Acme tools) didn't stop where the program begins.");
        noticed.Should().Be(1, "it shows Immediate, where the line is");
    }

    // The table of the design: which engine can run the project, what F5 would start, and what a step then does.
    [AvaloniaTheory]
    [InlineData(true, "nothing chosen", true, null)]
    [InlineData(true, "a debugger that can't", true, "Acme (from Acme tools) can't, so in the IDE")]
    [InlineData(true, "a compiler", true, null)]
    [InlineData(false, "a debugger that can't", false, "Acme (from Acme tools) can't")]
    public void A_step_without_a_debugger_that_can_stop_goes_to_the_engine_or_says_why_not(bool engineRuns, string chosen, bool starts, string? says)
    {
        if (!engineRuns) project.Offers = ProjectOffers.Nothing;
        using var launch = chosen == "nothing chosen" ? null : Contribute(null);
        if (chosen == "a debugger that can't") choices.Set(project, Key);
        if (chosen == "a compiler") choices.SetMakeAndStart(project, "com.example", "compiler");
        var runner = Runner();
        runner.CanStepIntoProject.Should().BeTrue();
        runner.StepFromIdle.Refusal.Should().Be(starts ? null : says);

        runner.StepIntoProject();

        engine.Prepared.Should().Be(starts ? 1 : 0);
        engineDebugger.Received(starts ? 1 : 0).StepInto();
        made.Should().Be(0);
        if (says is null) status.DidNotReceive().SetTemporaryMessage(Arg.Is<string>(text => text.Contains("can't")), Arg.Any<TimeSpan>());
        else status.Received(1).SetTemporaryMessage(says, Arg.Any<TimeSpan>());
    }

    [AvaloniaTheory]
    [InlineData("no project")]
    [InlineData("nothing runs it")]
    public void A_step_that_has_nothing_to_start_is_disabled(string why)
    {
        project.Offers = ProjectOffers.Nothing;
        if (why == "no project") projects.StartupProject.Returns((ProjectDefinition?)null);
        var runner = Runner();

        (runner.CanStepIntoProject, runner.CanStepOverProject, runner.CanStepOutProject).Should().Be((false, false, false));
        runner.StepFromIdle.Should().Be(((ContributedDebugLaunch?)null, (string?)null));
    }

    // Until it's answered, nobody can say that the debugger can't: another may be chosen.
    [AvaloniaFact]
    public void A_step_that_asks_first_has_no_refusal_yet()
    {
        project.Offers = ProjectOffers.Nothing;
        using var launch = Contribute(null);
        using var other = launches.Register(new AddinDebugLaunch("Other")
            { CreateConfigurationAsync = (_, _) => throw new NotSupportedException() }, "com.other", "Other tools");

        Runner(Substitute.For<IWindowManager>()).StepFromIdle.Should().Be(((ContributedDebugLaunch?)null, (string?)null));
    }

    // The question the first F5 asks. Its answer goes on with the step, not with F5.
    [AvaloniaTheory]
    [InlineData(1, "debugger")]
    [InlineData(0, "engine")]
    [InlineData(-1, "nothing")]
    public async Task The_first_step_asks_as_F5_does_and_goes_on_as_a_step(int pick, string starts)
    {
        using var launch = Contribute(Entry);
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            if (pick < 0) return Task.FromResult(false);
            var question = (ChooseRunnerViewModel)call.Arg<IDialog>();
            question.SelectedRunner = question.Runners[pick];
            return Task.FromResult(true);
        });

        Runner(windows).StepIntoProject();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        if (starts == "debugger") await ExternalDebugServiceTests.WaitFor(debugger, () => debugger.CanEvaluate);

        await windows.Received(1).ShowDialog(Arg.Any<IDialog>());
        (debugger.Stop?.Reason).Should().Be(starts == "debugger" ? "entry" : null);
        engineDebugger.Received(starts == "engine" ? 1 : 0).StepInto();
        choices.HasChoice(project).Should().Be(pick >= 0);
    }

    [AvaloniaFact]
    public async Task A_step_into_downloaded_code_goes_on_as_a_step_after_the_Yes()
    {
        project.AbsolutePath = Path.Combine(directory, "Invoices.vbp");
        var windows = Substitute.For<IWindowManager>();
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(MessageBoxResult.Yes);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        using var launch = Contribute(Entry);
        choices.Set(project, Key);

        Runner(trust: new CodeTrust(windows, strings, path => path == project.AbsolutePath)).StepIntoProject();
        await ExternalDebugServiceTests.WaitFor(debugger, () => debugger.CanEvaluate);

        debugger.Stop!.Reason.Should().Be("entry");
    }

    [Fact]
    public void The_arguments_outlive_the_document_they_come_from()
    {
        using (var document = JsonDocument.Parse("""{ "stopOnEntry": true }"""))
            launches.Register(new AddinDebugLaunch("Acme")
            {
                StopAtStartArguments = document.RootElement,
                CreateConfigurationAsync = (_, _) => throw new NotSupportedException(),
            }, "com.example", "Acme tools");

        launches.Launches.Single().Launch.StopAtStartArguments!.Value.GetProperty("stopOnEntry").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData("true")]
    [InlineData("[]")]
    [InlineData(null)]
    public void Arguments_that_are_no_object_are_refused_at_the_registration(string? json)
    {
        var register = () => launches.Register(new AddinDebugLaunch("Acme")
        {
            StopAtStartArguments = json is null ? default(JsonElement) : JsonSerializer.Deserialize<JsonElement>(json),
            CreateConfigurationAsync = (_, _) => throw new NotSupportedException(),
        }, "com.example", "Acme tools");

        register.Should().Throw<ArgumentException>();
        launches.Launches.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("can", true, "Callee.bas line 3 (entry)")]
    [InlineData("can't", false, "Acme (from Acme tools) can't")]
    [InlineData("asks", false, "F8 would ask which")]
    public async Task The_step_tool_says_where_it_stopped_or_why_nothing_started(string launchs, bool success, string says)
    {
        if (launchs != "asks") project.Offers = ProjectOffers.Nothing;
        using var launch = Contribute(launchs == "can't" ? null : Entry);
        if (launchs != "asks") choices.Set(project, Key);
        var runner = Runner(Substitute.For<IWindowManager>());
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, runner, projects);
        tools.LaunchReplyWait = TimeSpan.FromSeconds(60);

        var reply = await tools.StepIntoAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().Be(success, reply.Error ?? reply.Note);
        (reply.Error ?? reply.Note).Should().Contain(says);
        if (!success) made.Should().Be(0);
    }

    // As run_project says it: a caller would otherwise wait for a start that has failed, or take one under way for a program that ran on.
    [AvaloniaTheory]
    [InlineData("entry", "no RDX here", false, "'Acme (from Acme tools)' failed to run. no RDX here")]
    [InlineData("exit", null, false, "'Acme (from Acme tools)' failed to run. ")]
    [InlineData("silent", null, true, "'Acme (from Acme tools)' is still starting")]
    public async Task The_step_tool_tells_a_failed_start_from_a_slow_one(string mode, string? fails, bool success, string says)
    {
        project.Offers = ProjectOffers.Nothing;
        using var launch = Contribute(Entry, mode: mode, fails: fails);
        choices.Set(project, Key);
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, Runner(), projects);
        tools.LaunchReplyWait = mode == "silent" ? TimeSpan.FromMilliseconds(200) : TimeSpan.FromSeconds(60);

        var reply = await tools.StepIntoAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().Be(success, reply.Error ?? reply.Note);
        (reply.Error ?? reply.Note).Should().StartWith(says);
        made.Should().Be(1);
    }
}
