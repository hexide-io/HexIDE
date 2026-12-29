using HexIDE.Runtime.Serialization;
using Avalonia.Headless.XUnit;
using HexIDE.Addins;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Infrastructure;

// Both sets of tests use these steps with their own composition.
internal static class NoRunEngineReplySteps
{
    public const string NoEngine = "No run engine in this IDE runs 'Ledger'";

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static HexIdeTools ToolsOver(DISetup composition, IProjectRunnerService runner, IProjectManager projects,
        HexIDE.Localization.ILocalizationService? strings = null, TimeSpan? startReplyWait = null) =>
        new(new IdeContext(projects, Substitute.For<IDocumentDockService>(), Substitute.For<ILspClient>(), null!, runner, null!,
            null!, null!, null!, composition.DebugController, composition.Root, null!, null!, null!, null!, composition.Capture,
            null!, strings ?? composition.LocalizationService, null!)) { StartReplyWait = startReplyWait ?? TimeSpan.FromSeconds(10) };

    public static HexIdeTools Tools(DISetup composition) =>
        ToolsOver(composition, composition.ProjectRunnerService, composition.ProjectManager);

    public static ProjectDefinition AnAddInsProjectAtStartup(DISetup composition)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger") { Offers = ProjectOffers.Nothing, ContributedBy = "rdcore", ContributorTitle = "RDCore" };
        composition.ProjectManager.AddProject(project);
        composition.ProjectManager.StartupProject = project;
        return project;
    }
}

/// <summary>
/// What a tool that needs a run engine says when none runs the startup project (#3514). This class composes no engine,
/// so none runs any project. <see cref="NoRunEngineReplyEngineTests"/> registers a stand-in engine to check that the
/// note appears only for a project no engine runs.
/// </summary>
public class NoRunEngineReplyTests : IdeCompositionTestBase
{
    private const string NoEngine = NoRunEngineReplySteps.NoEngine;
    private static CancellationToken Ct => NoRunEngineReplySteps.Ct;
    private HexIdeTools ToolsOver(IProjectRunnerService runner, IProjectManager projects, TimeSpan? startReplyWait = null) =>
        NoRunEngineReplySteps.ToolsOver(Composition, runner, projects, startReplyWait: startReplyWait);
    private HexIdeTools Tools() => NoRunEngineReplySteps.Tools(Composition);
    private ProjectDefinition AnAddInsProjectAtStartup() => NoRunEngineReplySteps.AnAddInsProjectAtStartup(Composition);

    private static AddinDebugLaunch Launch(string title) => new(title)
    {
        Claims = _ => true,
        CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("not started in this test"),
    };

    public static TheoryData<string> Starts => ["run_project", "step_into", "step_over", "step_out", "run_to_cursor"];

    private async Task<MutateResult> Start(HexIdeTools tools, string tool) => tool switch
    {
        "run_project" => await tools.RunProjectAsync(Ct),
        "step_into" => await tools.StepIntoAsync(Ct),
        "step_over" => await tools.StepOverAsync(Ct),
        "step_out" => await tools.StepOutAsync(Ct),
        "run_to_cursor" => await tools.RunToCursorAsync("Module1", 1, ct: Ct),
        _ => throw new ArgumentException(tool),
    };

    [AvaloniaTheory]
    [MemberData(nameof(Starts))]
    public async Task A_start_says_no_engine_runs_the_project_and_starts_nothing(string tool)
    {
        AnAddInsProjectAtStartup();

        var reply = await Start(Tools(), tool);

        reply.Success.Should().BeFalse();
        reply.Error.Should().StartWith(NoEngine).And.Contain("RDCore");
        reply.Error.Should().NotContain("already running").And.NotContain("load a project first");
        Composition.ProjectRunnerService.IsRunning.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Interpreter_watches_reply_uses_window_order_and_retains_stored_context()
    {
        var watches = Composition.Root.Watches;
        foreach (var (expression, context) in new[]
        {
            ("v", "Class1.X(Let)"), ("m", "Class1"), ("g", "Module1"),
            ("p", "(All Modules)"), ("Loc", "(All Modules)"), ("zq", "(All Modules)"),
            ("g", "(All Modules)"), ("1 + 1", "(All Modules)"),
        })
            watches.Service.Add(new HexIDE.Debugging.WatchExpression(expression, HexIDE.Debugging.WatchType.Expression, context));

        var reply = await Tools().GetWatchesAsync(Ct);

        reply.Watches.Select(w => w.Expression).Should().Equal("1 + 1", "Loc", "g", "p", "zq", "m", "v", "g");
        reply.Watches.Take(5).Select(w => w.Context).Should().OnlyContain(c => c == "(All Modules)");
        reply.Watches.Select(w => w.Expression).Should().Equal(watches.Rows.Select(r => r.Expression));
        watches.Service.Watches.Select(w => w.Expression).Should().Equal("v", "m", "g", "p", "Loc", "zq", "g", "1 + 1");
    }

    [AvaloniaFact]
    public async Task With_no_launch_the_reply_says_so_and_names_the_external_session()
    {
        AnAddInsProjectAtStartup();

        var reply = await Tools().RunProjectAsync(Ct);

        reply.Error.Should().Contain("No add-in offers a launch")
            .And.Contain("answer_next_file_dialog")
            .And.Contain("'Run/Start External Debug Session'");
    }

    [AvaloniaFact]
    public async Task With_launches_the_reply_names_each_as_the_menu_shows_it()
    {
        var project = AnAddInsProjectAtStartup();
        Composition.RunChoices.Set(project, null);
        using var debug = Composition.HexIdeHost.RegisterDebugLaunch(Launch("Debug"));
        using var profile = Composition.HexIdeHost.RegisterDebugLaunch(Launch("Profile"));
        var menu = Composition.Root.RunWith!;
        menu.Refresh();

        var reply = await Tools().RunProjectAsync(Ct);

        menu.Starts.Should().HaveCount(2);
        foreach (var item in menu.Starts)
            reply.Error.Should().Contain($"'Run/Start Once With/{item.Header}'");
        reply.Error.Should().Contain("as 'runner' to run_project");
        reply.Error.Should().NotContain("No add-in offers a launch");
    }

    [AvaloniaFact]
    public async Task With_two_launches_and_no_stored_choice_the_reply_explains_the_missing_engine_and_names_both_paths()
    {
        var project = AnAddInsProjectAtStartup();
        Composition.RunChoices.HasChoice(project).Should().BeFalse();
        using var debug = Composition.HexIdeHost.RegisterDebugLaunch(Launch("Debug"));
        using var profile = Composition.HexIdeHost.RegisterDebugLaunch(Launch("Profile"));

        var reply = await Tools().RunProjectAsync(Ct);

        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain(NoEngine).And.Contain("invoke_menu_item")
            .And.Contain("'Run/Start Once With/Debug (from HexIDE.Tests)'")
            .And.Contain("'Run/Start Once With/Profile (from HexIDE.Tests)'");
        Composition.ProjectRunnerService.IsRunning.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task With_no_engine_the_reply_names_the_menu_path_for_an_installed_make_and_start()
    {
        var project = TestHelpers.CreateProject("Invoices");
        Composition.ProjectManager.AddProject(project);
        var owner = new AddinOrigin(RegistrationGrants.BasicProvider, "Compiler provider") { IsComposed = true };
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns("test-compiler");
        toolchain.CaptionKey.Returns("Str.MakeProject.TestCompiler");
        toolchain.Availability.Returns(ToolchainAvailability.Installed);
        toolchain.CanStartWhatItMade.Returns(true);
        using var registration = Composition.ContributedProjects.Toolchains.Register(toolchain, Vb6ProjectType.Id, owner, owner.Id);
        var menu = Composition.Root.RunWith!;
        menu.Refresh();

        var reply = await Tools().RunProjectAsync(Ct);

        var header = menu.Starts.Should().ContainSingle().Which.Header;
        reply.Error.Should().StartWith("No run engine in this IDE runs 'Invoices'")
            .And.Contain($"'Run/Start Once With/{header}'");
    }

    [AvaloniaTheory]
    [InlineData(ToolchainAvailability.Installed)]
    [InlineData(ToolchainAvailability.NotInstalled)]
    public async Task With_no_engine_the_reply_uses_the_menus_headers_including_collisions_with_disabled_items(
        ToolchainAvailability firstAvailability)
    {
        var project = TestHelpers.CreateProject("Invoices");
        Composition.ProjectManager.AddProject(project);
        var owner = new AddinOrigin(RegistrationGrants.BasicProvider, "Compiler provider") { IsComposed = true };
        using var first = Register("first", firstAvailability);
        using var second = Register("second", ToolchainAvailability.Installed);
        var caption = Composition.LocalizationService.GetString("Str.MakeProject.TestCompiler");
        var header = string.Format(Composition.LocalizationService.GetString("Str.Menu.Run.RunWith.MakeAndStart"), caption);

        var reply = await Tools().RunProjectAsync(Ct);

        reply.Error.Should().Contain($"'Run/Start Once With/{header} (second)'");
        if (firstAvailability == ToolchainAvailability.Installed)
            reply.Error.Should().Contain($"'Run/Start Once With/{header} (first)'");
        else
            reply.Error.Should().NotContain($"'Run/Start Once With/{header} (first)'");

        IDisposable Register(string id, ToolchainAvailability availability)
        {
            var toolchain = Substitute.For<IProjectToolchain>();
            toolchain.Id.Returns(id);
            toolchain.CaptionKey.Returns("Str.MakeProject.TestCompiler");
            toolchain.Availability.Returns(availability);
            toolchain.CanStartWhatItMade.Returns(true);
            return Composition.ContributedProjects.Toolchains.Register(toolchain, Vb6ProjectType.Id, owner, owner.Id);
        }
    }

    [AvaloniaFact]
    public async Task The_menu_paths_it_names_are_in_the_IDE_s_own_language()
    {
        AnAddInsProjectAtStartup();
        using var _ = Composition.HexIdeHost.RegisterDebugLaunch(Launch("Debug"));
        var strings = Substitute.For<HexIDE.Localization.ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        strings.GetString("Str.Menu.Run").Returns("_Ausführen");
        strings.GetString("Str.Menu.Run.StartWith").Returns("Einmal _starten mit");
        strings.GetString("Str.Menu.Run.RunWith.Launch").Returns("{0} (von {1})");
        var tools = new HexIdeTools(new IdeContext(Composition.ProjectManager, Substitute.For<IDocumentDockService>(),
            Substitute.For<ILspClient>(), null!, Composition.ProjectRunnerService, null!, null!, null!, null!,
            Composition.DebugController, Composition.Root, null!, null!, null!, null!, Composition.Capture, null!, strings, null!));

        var reply = await tools.RunProjectAsync(Ct);

        reply.Error.Should().Contain("'Ausführen/Einmal starten mit/Debug (von ");
    }

    // With a launch, run_project can start it as a runner (#7492), so the refusal names that and nothing else of run_project.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_reads_a_paused_program_says_no_engine_runs_it_instead_of_sending_the_caller_to_run_project(bool launch)
    {
        AnAddInsProjectAtStartup();
        using var debug = launch ? Composition.HexIdeHost.RegisterDebugLaunch(Launch("Debug")) : null;
        var tools = Tools();

        string?[] refusals =
        [
            (await tools.GetLocalsAsync(ct: Ct)).Error,
            (await tools.GetCallStackAsync(ct: Ct)).Error,
            (await tools.EvaluateAsync("1", Ct)).Error,
        ];

        refusals.Should().AllSatisfy(error =>
        {
            error.Should().StartWith("No project is running, so ").And.Contain(NoEngine);
            error.Should().NotContain("then run_project");
            if (launch)
                error.Should().Contain("as 'runner' to run_project");
            else
                error.Should().NotContain("run_project");
        });
    }

    [AvaloniaFact]
    public async Task What_drives_a_run_says_no_engine_runs_it()
    {
        AnAddInsProjectAtStartup();
        var tools = Tools();

        string?[] refusals =
        [
            (await tools.BreakProgramAsync(Ct)).Error,
            (await tools.ContinueProgramAsync(Ct)).Error,
            (await tools.StopProjectAsync(Ct)).Error,
        ];

        refusals.Should().AllSatisfy(error => error.Should().Contain(NoEngine));
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task Set_next_statement_says_no_engine_runs_it()
    {
        var project = AnAddInsProjectAtStartup();
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Sub A()\r\nEnd Sub\r\n");
        project.AddModule(module);

        var reply = await Tools().SetNextStatementAsync("Module1", 2, ct: Ct);

        reply.Error.Should().Contain(NoEngine);
    }

    [AvaloniaFact]
    public async Task What_reports_on_a_run_says_no_engine_runs_it()
    {
        AnAddInsProjectAtStartup();
        var tools = Tools();

        (await tools.GetDebugStateAsync(Ct)).Note.Should().Contain(NoEngine);
        (await tools.GetWatchesAsync(Ct)).Note.Should().Contain(NoEngine);
        (await tools.AddWatchAsync("x", ct: Ct)).Note.Should().Contain(NoEngine);
        (await tools.GetLastRuntimeErrorAsync(Ct)).Note.Should().Contain(NoEngine);
    }

    [AvaloniaTheory]
    [InlineData("run_project", "No project loaded")]
    [InlineData("step_into", "No project to step — load a project first")]
    [InlineData("run_to_cursor", "No project to run — load a project first")]
    public async Task With_no_project_it_still_says_to_load_one(string tool, string said)
    {
        var reply = await Start(Tools(), tool);

        reply.Error.Should().Be(said);
    }

    [AvaloniaFact]
    public async Task A_refused_start_only_says_already_running_when_a_project_is()
    {
        var runner = Substitute.For<IProjectRunnerService>();
        var projects = Substitute.For<IProjectManager>();
        projects.StartupProject.Returns(TestHelpers.CreateProject("Invoices"));
        var tools = ToolsOver(runner, projects);

        var focused = await tools.RunProjectAsync(Ct);

        focused.Error.Should().NotContain("already running").And.Contain("can't be started now").And.Contain("archive");

        runner.IsRunning.Returns(true);
        (await tools.RunProjectAsync(Ct)).Error.Should().Be("Project is already running");
    }

    [AvaloniaFact]
    public async Task Run_project_does_not_claim_a_launch_started_when_no_session_became_active()
    {
        var runner = Substitute.For<IProjectRunnerService>();
        var projects = Substitute.For<IProjectManager>();
        var project = TestHelpers.CreateProject("Invoices");
        projects.StartupProject.Returns(project);
        var launch = new HexIDE.Debugging.ContributedDebugLaunch("test/Debug", "Test add-in", Launch("Debug"));
        runner.GetStartupRunners().Returns((project, new[] { ("Debug (from Test add-in)", (HexIDE.Debugging.ContributedDebugLaunch?)launch) }, false));
        runner.GetDefaultRunner(project).Returns((launch, null));
        var tools = ToolsOver(runner, projects);

        var reply = await tools.RunProjectAsync(Ct);

        runner.Received(1).StartWithRunner(project, launch);
        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("'Debug (from Test add-in)' did not become active").And.Contain("get_debug_state");
    }

    // Two launches may differ only in case, or share a name; a first match would start another adapter than the one named.
    [AvaloniaTheory]
    [InlineData("DEBUG (from Adapters)", 1, null)]
    [InlineData("debug (from adapters)", null, "fits 2 offered runners, so it doesn't say which. Pass one's id as 'runner': 'adapters/Debug' for Debug (from Adapters); 'adapters/DEBUG' for DEBUG (from Adapters)")]
    [InlineData("Profile (from Adapters)", null, "'adapters/Profile' for Profile (from Adapters); 'adapters/Profile2' for Profile (from Adapters)")]
    [InlineData("adapters/Profile2", 3, null)]
    [InlineData("adapters/debug", null, "is not an offered runner")]
    public async Task Run_project_starts_only_the_runner_its_name_picks_out(string name, int? started, string? refusal)
    {
        var runner = Substitute.For<IProjectRunnerService>();
        var projects = Substitute.For<IProjectManager>();
        var project = TestHelpers.CreateProject("Invoices");
        projects.StartupProject.Returns(project);
        HexIDE.Debugging.ContributedDebugLaunch[] launches =
        [
            new("adapters/Debug", "Adapters", Launch("Debug")), new("adapters/DEBUG", "Adapters", Launch("DEBUG")),
            new("adapters/Profile", "Adapters", Launch("Profile")), new("adapters/Profile2", "Adapters", Launch("Profile")),
        ];
        runner.GetStartupRunners().Returns((project, launches.Select(launch => ($"{launch.Title} (from Adapters)",
            (HexIDE.Debugging.ContributedDebugLaunch?)launch)).ToArray(), true));

        var reply = await ToolsOver(runner, projects).RunProjectAsync(Ct, name);

        if (started is { } index)
            runner.Received(1).StartWithRunner(project, launches[index]);
        else
        {
            runner.DidNotReceiveWithAnyArgs().StartWithRunner(default!, default);
            reply.Success.Should().BeFalse();
            reply.Error.Should().Contain(refusal).And.Contain("Nothing was started.");
        }
    }

    [AvaloniaFact]
    public async Task Run_project_starts_nothing_when_the_startup_project_changed_after_the_choice()
    {
        var runner = Substitute.For<IProjectRunnerService>();
        var projects = Substitute.For<IProjectManager>();
        var invoices = TestHelpers.CreateProject("Invoices");
        projects.StartupProject.Returns(TestHelpers.CreateProject("Ledger"));
        runner.CanRunStartupProject.Returns(true);
        runner.GetStartupRunners().Returns((invoices, new[] { ("In the IDE", (HexIDE.Debugging.ContributedDebugLaunch?)null) }, false));
        runner.GetDefaultRunner(invoices).Returns(((HexIDE.Debugging.ContributedDebugLaunch?)null, (string?)null));

        var reply = await ToolsOver(runner, projects).RunProjectAsync(Ct);

        runner.DidNotReceiveWithAnyArgs().StartWithRunner(default!, default);
        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("changed from 'Invoices' to 'Ledger'").And.Contain("Nothing was started");
    }

    [AvaloniaFact]
    public async Task Run_project_names_the_unavailable_F5_runner_when_the_fallback_fails_to_start()
    {
        var runner = Substitute.For<IProjectRunnerService>();
        var projects = Substitute.For<IProjectManager>();
        var project = TestHelpers.CreateProject("Invoices");
        projects.StartupProject.Returns(project);
        runner.CanRunStartupProject.Returns(true);
        runner.GetStartupRunners().Returns((project, new[] { ("In the IDE", (HexIDE.Debugging.ContributedDebugLaunch?)null) }, false));
        runner.GetDefaultRunner(project).Returns(((HexIDE.Debugging.ContributedDebugLaunch?)null, "rdcore/RDCore"));
        runner.When(service => service.StartWithRunner(project, null))
            .Do(_ => runner.StartFailed += Raise.Event<Action<string>>("No startup form"));

        var reply = await ToolsOver(runner, projects).RunProjectAsync(Ct);

        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("No startup form").And.Contain("'RDCore' was unavailable");
    }

    // An engine that launches a process first answers later, and the reply waits for it.
    [AvaloniaFact]
    public async Task Run_project_tells_of_a_start_that_failed_after_it_took_time()
    {
        var runner = Substitute.For<IProjectRunnerService>();
        var projects = Substitute.For<IProjectManager>();
        var project = TestHelpers.CreateProject("Invoices");
        projects.StartupProject.Returns(project);
        runner.CanRunStartupProject.Returns(true);
        runner.GetStartupRunners().Returns((project, new[] { ("In the IDE", (HexIDE.Debugging.ContributedDebugLaunch?)null) }, false));
        runner.GetDefaultRunner(project).Returns(((HexIDE.Debugging.ContributedDebugLaunch?)null, (string?)null));
        var starting = new TaskCompletionSource();
        runner.Starting.Returns(starting.Task);

        var called = new TaskCompletionSource();
        runner.When(service => service.StartWithRunner(project, null)).Do(_ => called.SetResult());

        var reply = ToolsOver(runner, projects).RunProjectAsync(Ct);
        await called.Task;
        reply.IsCompleted.Should().BeFalse("the start hasn't settled");
        runner.StartFailed += Raise.Event<Action<string>>("Syntax error");
        starting.SetResult();

        (await reply).Success.Should().BeFalse();
        (await reply).Error.Should().Contain("Syntax error");
    }

    // The reply doesn't wait for ever, and what's said of the start then isn't a refusal.
    [AvaloniaFact]
    public async Task Run_project_says_when_the_program_is_still_starting()
    {
        var runner = Substitute.For<IProjectRunnerService>();
        var projects = Substitute.For<IProjectManager>();
        var project = TestHelpers.CreateProject("Invoices");
        projects.StartupProject.Returns(project);
        runner.CanRunStartupProject.Returns(true);
        runner.GetStartupRunners().Returns((project, new[] { ("In the IDE", (HexIDE.Debugging.ContributedDebugLaunch?)null) }, false));
        runner.GetDefaultRunner(project).Returns(((HexIDE.Debugging.ContributedDebugLaunch?)null, "rdcore/RDCore"));
        runner.Starting.Returns(new TaskCompletionSource().Task);
        var tools = ToolsOver(runner, projects, startReplyWait: TimeSpan.FromMilliseconds(50));

        var reply = await tools.RunProjectAsync(Ct);

        reply.Success.Should().BeTrue();
        reply.Error.Should().BeNull();
        reply.Note.Should().StartWith("The program is still starting").And.Contain("'RDCore' was unavailable");
        (await tools.GetDebugStateAsync(Ct)).Note.Should().Be("The program is still starting.");
    }

    [Fact]
    public void Run_project_s_runner_is_optional_in_the_generated_schema()
    {
        var tool = ToolSchemas.Create(typeof(HexIdeTools).GetMethod(nameof(HexIdeTools.RunProjectAsync))!, new HexIdeTools(null!));
        var schema = tool.ProtocolTool.InputSchema;
        if (schema.TryGetProperty("required", out var required))
            required.GetArrayLength().Should().Be(0);
        schema.GetProperty("properties").EnumerateObject().Select(property => property.Name).Should().Equal("runner");
    }
}

/// <summary>
/// The control for <see cref="NoRunEngineReplyTests"/>: with an engine registered, the note appears only for a project
/// the engine doesn't run, and the IDE's own replies come back for one it does (#3663). The engine is a stand-in, since
/// these replies are the IDE's whatever runs the project.
/// </summary>
public class NoRunEngineReplyEngineTests : IdeCompositionTestBase
{
    private readonly StandInRunEngine _engine = new();
    private IDisposable? _registration;

    private static CancellationToken Ct => NoRunEngineReplySteps.Ct;
    private HexIdeTools Tools() => NoRunEngineReplySteps.Tools(Composition);
    private ProjectDefinition AnAddInsProjectAtStartup() => NoRunEngineReplySteps.AnAddInsProjectAtStartup(Composition);

    // Through an owned host under the grant the Basic provider's interpreter holds, as CompositionTestBase registers it:
    // the IDE takes an engine only from an owner whose grant lets it run projects.
    private void RegisterTheEngine()
    {
        var owner = new AddinOrigin(RegistrationGrants.BasicProvider, "Stand-in engine") { IsComposed = true };
        _registration = new AddinOwnedHost(Composition.HexIdeHost, null!, owner).RegisterRunEngine(_ => _engine);
    }

    public override async ValueTask DisposeAsync()
    {
        _registration?.Dispose();
        await base.DisposeAsync();
    }

    [AvaloniaFact]
    public async Task A_project_the_engine_runs_keeps_its_replies()
    {
        RegisterTheEngine();
        Composition.ProjectManager.AddProject(TestHelpers.CreateProject("Invoices"));
        var tools = Tools();

        (await tools.GetLocalsAsync(ct: Ct)).Error.Should().Contain("then run_project");
        (await tools.BreakProgramAsync(Ct)).Error.Should().Be("No project is running");
        (await tools.ContinueProgramAsync(Ct)).Error.Should().Be("Project is not paused");
        (await tools.StopProjectAsync(Ct)).Error.Should().Be("No project is currently running");
        (await tools.GetDebugStateAsync(Ct)).Note.Should().BeNull();
        (await tools.GetWatchesAsync(Ct)).Note.Should().BeNull();
        (await tools.GetLastRuntimeErrorAsync(Ct)).Note.Should().BeNull();
    }

    [AvaloniaFact]
    public void The_runner_names_a_startup_project_only_while_nothing_can_run_it()
    {
        RegisterTheEngine();
        var runner = Composition.ProjectRunnerService;
        runner.StartupWithNoEngine.Should().BeNull("there is no project at all");

        Composition.ProjectManager.AddProject(TestHelpers.CreateProject("Invoices"));
        runner.StartupWithNoEngine.Should().BeNull("the engine runs a project HexIDE read");

        var ledger = AnAddInsProjectAtStartup();
        runner.StartupWithNoEngine!.Project.Should().BeSameAs(ledger);
        runner.StartupWithNoEngine!.Launches.Should().BeEmpty();
    }
}

/// <summary>
/// What the last runtime error reply says after the provider's interpreter fails to parse the program it was given
/// (#3960). It runs a real program, so it keeps the provider.
/// </summary>
public class NoRunEngineReplyInterpreterTests : CompositionTestBase
{
    private static CancellationToken Ct => NoRunEngineReplySteps.Ct;
    private HexIdeTools Tools() => NoRunEngineReplySteps.Tools(Composition);

    [Vb6Format]
    [AvaloniaFact]
    public async Task Run_project_with_one_runner_keeps_the_printed_reply_and_names_the_runner()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Invoices") { StartsAtSubMain = true };
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Sub Main()\r\n    Debug.Print \"Invoice printed\"\r\nEnd Sub\r\n");
        project.AddModule(module);
        Composition.ProjectManager.AddProject(project);
        Composition.ProjectManager.StartupProject = project;
        ProgramPrinted.Shared.FollowRuns(Composition.ProjectRunnerService);
        RunningProgram.Written += ProgramPrinted.Shared.Append;

        try
        {
            var reply = await Tools().RunProjectAsync(Ct);

            reply.Success.Should().BeTrue(reply.Error);
            reply.Printed!.ReplaceLineEndings("\n").Should().Be("Invoice printed\n");
            reply.Note.Should().StartWith("The program ran and ended.").And.Contain("Ran in the IDE.")
                .And.Contain("Debug.Print wrote 1 line");
        }
        finally
        {
            RunningProgram.Written -= ProgramPrinted.Shared.Append;
            ProgramPrinted.Shared.Reset();
            Composition.ProjectManager.UnloadProject(project);
        }
    }

    // https://github.com/hexide-io/HexIDE/issues/3960: metadata survives F5 and the dialog.
    [AvaloniaTheory]
    [InlineData("x += 2")]
    [InlineData("End Sub")]
    public async Task A_parse_failure_reaches_the_last_runtime_error_reply(string statement)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Broken") { StartsAtSubMain = true };
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode(statement == "End Sub"
            ? "End Sub\r\nSub Main()\r\nEnd Sub\r\n"
            : "Sub Main()\r\n    " + statement + "\r\nEnd Sub\r\n");
        project.AddModule(module);
        Composition.ProjectManager.AddProject(project);
        Composition.ProjectManager.StartupProject = project;

        try
        {
            var tools = Tools();
            Composition.ProjectRunnerService.RunProject(project);
            var reply = await tools.GetLastRuntimeErrorAsync(Ct);

            reply.Raised.Should().BeTrue();
            reply.Module.Should().Be("Module1");
            reply.Line.Should().Be(statement == "End Sub" ? 2 : 3);
            if (statement == "End Sub")
            {
                reply.Message!.ReplaceLineEndings("\n").Should().Be("Compile error:\n\nInvalid outside procedure");
                reply.ParserDetail!.ReplaceLineEndings("\n").Should().Be(
                    "Parser: mismatched input 'End Sub' expecting <EOF> in Module1, line 2:0\nOffending symbol: End Sub");
            }
        }
        finally
        {
            Composition.ProjectManager.UnloadProject(project);
        }
    }
}
