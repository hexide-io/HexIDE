using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using Avalonia.Themes.Simple;
using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Conversations;
using HexIDE.Debugging;
using HexIDE.Desktop.Server;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Infrastructure;
using HexIDE.Tests.Projects;

namespace HexIDE.Tests.DebugAdapter;

/// <summary>
/// The Run menu's F5 Runs and Start Once With: hidden until an add-in offers a launch for the startup project, or, for F5
/// Runs, until the project has a choice. The menu lists each launch and the interpreter when offered, with what F5 runs
/// checked. Built only as the Run menu opens.
/// </summary>
public class RunWithMenuTests : IdeCompositionTestBase
{
    private static AddinDebugLaunch Launch(string title, Func<AddinProjectInfo, bool>? claims = null) => new(title)
    {
        Claims = claims ?? (_ => true),
        CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("not started in this test"),
    };

    [AvaloniaFact]
    public void An_add_in_s_launch_reaches_the_Run_menu_through_the_host()
    {
        var project = TestHelpers.CreateProject("Invoices");
        Composition.ProjectManager.StartupProject = project;
        var menu = Composition.Root.RunWith;
        menu.Should().NotBeNull();
        menu!.Refresh();
        menu.HasLaunches.Should().BeFalse();

        using var launch = Composition.HexIdeHost.RegisterDebugLaunch(Launch("RDCore"));
        menu.Refresh();

        menu.HasLaunches.Should().BeTrue();
        menu.Starts.Should().ContainSingle().Which.Header.Should().EndWith(
            $"(from {typeof(RunWithMenuTests).Assembly.GetName().Name})", "this test's assembly is in no add-in's load context");
    }

    private sealed class Fixture : IAsyncDisposable
    {
        public readonly ConversationLog Log = new();
        public readonly DebugLaunchService Launches;
        public readonly RunChoiceStore Choices;
        public readonly IProjectManager Projects = Substitute.For<IProjectManager>();
        public readonly IProjectRunnerService Runner = Substitute.For<IProjectRunnerService>();
        public readonly ProjectDefinition Project = TestHelpers.CreateProject("Invoices");
        public readonly RunWithMenuViewModel Menu;
        public readonly IVb6ToolchainService Builder = Substitute.For<IVb6ToolchainService>();
        public readonly IStatusBarService Status = Substitute.For<IStatusBarService>();
        public readonly StandInRunEngine Engine = new() { StartFailure = new RunFailure("Stopped at the engine", null) };
        private readonly ContributedProjects contributed = new();
        public readonly ILocalizationService Strings = Substitute.For<ILocalizationService>();

        public Fixture(string? defaultRunner = null, string? profile = null)
        {
            Choices = profile is null ? new RunChoiceStore() : new RunChoiceStore(new ProjectRunRecords(profile));
            Launches = new DebugLaunchService(new ExternalDebugService(Log), defaultRunner, null);
            Projects.StartupProject.Returns(Project);
            Strings.GetString("Str.Menu.Run.RunWith.Interpreter").Returns("In the IDE");
            Strings.GetString("Str.Menu.Run.RunWith.Launch").Returns("{0} (from {1})");
            Strings.GetString("Str.Menu.Run.RunWith.Unavailable").Returns("{0} (not available)");
            Strings.GetString("Str.Menu.Run.RunWith.MakeAndStart").Returns("Make and start with {0}");
            Strings.GetString("Str.Menu.ToolchainSuffix").Returns("{0} ({1})");
            Strings.GetString("Str.Debug.RunWith.Unavailable").Returns("{0} isn't available");
            Strings.GetString("Str.MakeProject.TestToolchain").Returns("Compiler");
            Strings.GetString("Str.MakeProject.OtherToolchain").Returns("Other Compiler");
            Strings.GetString("Str.Menu.Run").Returns("_Run");
            Strings.GetString("Str.Menu.Run.StartWith").Returns("Start _Once With");
            Builder.MakeAndStartAsync(Arg.Any<ProjectDefinition>(), Arg.Any<IProjectToolchain>()).Returns(MakeAndStartOutcome.Accepted);
            Menu = NewMenu(Runner);
        }

        public IDisposable Register(string id = "compiler", bool starts = true, bool packaged = false,
            ToolchainAvailability availability = ToolchainAvailability.Installed,
            Func<ToolchainAvailability>? readAvailability = null, string captionKey = "Str.MakeProject.TestToolchain")
        {
            var owner = TestMakers.BasicProvider;
            var toolchain = Substitute.For<IProjectToolchain>();
            toolchain.Id.Returns(id);
            toolchain.CaptionKey.Returns(captionKey);
            toolchain.BuildInput.Returns(packaged ? ToolchainBuildInput.PackagedCopy : ToolchainBuildInput.ProjectInPlace);
            toolchain.CanStartWhatItMade.Returns(starts);
            toolchain.Availability.Returns(_ => readAvailability?.Invoke() ?? availability);
            return contributed.Toolchains.Register(toolchain, Vb6ProjectType.Id, owner, owner.Id);
        }

        public RunWithMenuViewModel NewMenu(IProjectRunnerService runner) =>
            new(Launches, Choices, Projects, runner, Strings, contributed, Builder, Engine);

        public ProjectRunnerService NewRunner() => new(Substitute.For<IEventBus>(), Projects, Strings,
            Substitute.For<IDebugController>(), Substitute.For<IBreakpointService>(), new WatchService(),
            new RunScope(), Engine, contributed, Builder, debugLaunches: Launches, runChoices: Choices, statusBar: Status,
            runnerQuestion: new RunnerQuestion(Substitute.For<IWindowManager>(), Strings));

        public ValueTask DisposeAsync() => Log.DisposeAsync();
    }

    [AvaloniaFact]
    public async Task Start_Once_With_and_F5_Runs_distinguish_toolchains_with_the_same_caption()
    {
        await using var fixture = new Fixture();
        using var first = fixture.Register("first");
        using var second = fixture.Register("second");
        fixture.Choices.SetMakeAndStart(fixture.Project, TestMakers.BasicProvider.Id, "second");

        fixture.Menu.Refresh();

        fixture.Menu.Starts.Select(item => item.Header).Should()
            .Equal("Make and start with Compiler (first)", "Make and start with Compiler (second)");
        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked)).Should()
            .Equal(("In the IDE", false), ("Make and start with Compiler (first)", false), ("Make and start with Compiler (second)", true));
    }

    [AvaloniaFact]
    public async Task Invoking_each_Start_Once_With_path_reaches_its_own_toolchain()
    {
        await using var fixture = new Fixture();
        using var first = fixture.Register("first");
        using var second = fixture.Register("second/toolchain_id");
        fixture.Menu.Refresh();
        fixture.Menu.Starts.Should().HaveCount(2);
        var tools = new HexIdeTools(null!);

        await WithStartMenu(fixture.Menu, async () =>
        {
            foreach (var (start, id) in fixture.Menu.Starts.Zip(new[] { "first", "second/toolchain_id" }))
            {
                fixture.Runner.ClearReceivedCalls();
                var path = $"Run/Start Once With/{MenuPath.StripAccessKey(start.Header)}";
                var reply = await tools.InvokeMenuItemAsync(path, TestContext.Current.CancellationToken);
                reply.Success.Should().BeTrue(reply.Error);
                fixture.Runner.Received(1).StartMakeAndStart(Arg.Is<IProjectToolchain>(toolchain => toolchain.Id == id), fixture.Project);
                fixture.Runner.Received(1).StartMakeAndStart(Arg.Any<IProjectToolchain>(), fixture.Project);
            }
        });

        MenuPath.StripAccessKey(fixture.Menu.Starts[1].Header).Should().EndWith("(second/toolchain_id)");
    }

    [AvaloniaFact]
    public async Task Run_project_names_the_toolchain_path_even_when_an_add_in_launch_has_that_caption()
    {
        await using var fixture = new Fixture();
        fixture.Strings.GetString("Str.MakeProject.TestToolchain").Returns("VB6 compiler");
        using var first = fixture.Register("first");
        using var second = fixture.Register("from Acme");
        using var launch = fixture.Launches.Register(Launch("Make and start with VB6 compiler"), "acme", "Acme");
        fixture.Choices.SetMakeAndStart(fixture.Project, TestMakers.BasicProvider.Id, "from Acme");
        fixture.Menu.Refresh();
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, fixture.NewRunner(), fixture.Projects, fixture.Strings);
        var ct = TestContext.Current.CancellationToken;

        await WithStartMenu(fixture.Menu, async () =>
        {
            var reply = await tools.RunProjectAsync(ct);
            reply.Success.Should().BeFalse();
            var path = reply.Error!.Split('\'').Single(part => part.StartsWith("Run/Start Once With/", StringComparison.Ordinal));

            var start = await tools.InvokeMenuItemAsync(path, ct);
            start.Success.Should().BeTrue(start.Error);
            fixture.Runner.Received(1).StartMakeAndStart(
                Arg.Is<IProjectToolchain>(toolchain => toolchain.Id == "from Acme"), fixture.Project);
            fixture.Runner.DidNotReceiveWithAnyArgs().StartContributedLaunch(default!, default!);

            var runLaunch = await tools.InvokeMenuItemAsync("Run/Start Once With/Make and start with VB6 compiler (from Acme)", ct);
            runLaunch.Success.Should().BeTrue(runLaunch.Error);
            fixture.Runner.Received(1).StartContributedLaunch(fixture.Launches.Launches.Single(), fixture.Project);
        });
        fixture.Menu.Starts.Select(item => item.Header).Should().OnlyHaveUniqueItems();
    }

    private static async Task WithStartMenu(RunWithMenuViewModel runMenu, Func<Task> use)
    {
        var starts = new MenuItem { Header = "Start _Once With", ItemsSource = runMenu.Starts };
        var menu = new Menu { Items = { new MenuItem { Header = "_Run", Items = { starts } } } };
        var window = new Window { Content = menu };
        var app = Application.Current!;
        var theme = new SimpleTheme();
        var lifetime = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        lifetime.MainWindow.Returns(window);
        var field = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(field => field.FieldType == typeof(IApplicationLifetime));
        var previous = field.GetValue(app);
        field.SetValue(app, lifetime);
        app.Styles.Add(theme);
        try
        {
            window.Show();
            await use();
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            field.SetValue(app, previous);
        }
    }

    [AvaloniaFact]
    public async Task Both_Run_lists_offer_only_toolchains_that_can_make_in_place_and_start()
    {
        await using var fixture = new Fixture();
        using var compiler = fixture.Register();
        using var packaged = fixture.Register("packaged", packaged: true);
        using var cannotStart = fixture.Register("cannot-start", starts: false);

        fixture.Menu.Refresh();

        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked)).Should().Equal(
            ("In the IDE", true), ("Make and start with Compiler", false));
        fixture.Menu.Starts.Select(item => item.Header).Should().Equal("Make and start with Compiler");
    }

    [AvaloniaFact]
    public async Task F5_Runs_omits_the_IDE_when_no_engine_runs_the_project()
    {
        await using var fixture = new Fixture();
        fixture.Engine.RunsIt = false;
        using var compiler = fixture.Register();

        fixture.Menu.Refresh();

        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked)).Should().Equal(
            ("Make and start with Compiler", false));
    }

    [AvaloniaFact]
    public async Task F5_Runs_keeps_a_stored_IDE_choice_when_no_engine_runs_the_project()
    {
        await using var fixture = new Fixture();
        fixture.Project.Offers = ProjectOffers.Nothing;
        fixture.Engine.RunsIt = false;
        fixture.Choices.Set(fixture.Project, null);
        using var compiler = fixture.Register();

        fixture.Menu.Refresh();

        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked)).Should().Equal(
            ("In the IDE", true), ("Make and start with Compiler", false));
    }

    [AvaloniaFact]
    public async Task F5_Runs_offers_the_IDE_when_the_engine_runs_a_project_that_does_not_offer_runs()
    {
        await using var fixture = new Fixture();
        fixture.Project.Offers = ProjectOffers.Nothing;
        fixture.Engine.RunsIt = true;
        using var launch = fixture.Launches.Register(Launch("RDCore"), "com.rdcore.hexide", "RDCore for HexIDE");

        fixture.Menu.Refresh();

        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked)).Should().Equal(
            ("In the IDE", true), ("RDCore (from RDCore for HexIDE)", false));
    }

    [AvaloniaFact]
    public async Task The_F5_menu_choice_runs_the_toolchain_and_is_kept_only_in_the_profile()
    {
        var directory = Directory.CreateTempSubdirectory("hexide-make-and-start-");
        try
        {
            var profile = Path.Join(directory.FullName, "profile");
            await using var fixture = new Fixture(profile: profile);
            using var compiler = fixture.Register();
            var project = fixture.Project;
            var file = Path.Join(directory.FullName, "Invoices.vbp");
            var sidecar = Path.ChangeExtension(file, ".user.hexproj");
            project.AbsolutePath = file;
            var projectBytes = "project bytes"u8.ToArray();
            var sidecarBytes = """{"version":3,"runWith":"other/Launch"}"""u8.ToArray();
            File.WriteAllBytes(file, projectBytes);
            File.WriteAllBytes(sidecar, sidecarBytes);
            var launchOrigin = $"make-and-start:{TestMakers.BasicProvider.Id}";
            using var launch = fixture.Launches.Register(Launch("compiler"), launchOrigin, "Another add-in");
            fixture.Choices.Set(project, launchOrigin + "/compiler");
            fixture.Menu.Refresh();

            fixture.Menu.Choices.Should().ContainSingle(item => item.Header == "Make and start with Compiler")
                .Which.Command.Execute(null);

            // The choice is separate from building: /make with AutoIncrementVer=1 writes the new revision back
            // (docs/vb6-fidelity-oracle/a-name-in-another-case-in-a-vbp-or-a-frm.md).
            File.ReadAllBytes(file).Should().Equal(projectBytes);
            File.ReadAllBytes(sidecar).Should().Equal(sidecarBytes);
            var records = new ProjectRunRecords(profile);
            var reopened = new ProjectDefinition(VBProjectType.EXE, "Invoices") { AbsolutePath = file };
            var reloaded = new RunChoiceStore(records);
            reloaded.GetMakeAndStart(reopened).Should().Be((TestMakers.BasicProvider.Id, "compiler"));
            records.RunWith(file).Should().BeNull();
            fixture.Launches.ChoiceFor(project, fixture.Choices, fixture.Engine.Runs(project)).Should().BeNull();
            fixture.Menu.Refresh();
            fixture.Menu.Choices.Where(item => item.IsChecked).Select(item => item.Header)
                .Should().Equal("Make and start with Compiler");

            fixture.NewRunner().StartDefaultProject();

            await fixture.Builder.Received(1).MakeAndStartAsync(project, Arg.Is<IProjectToolchain>(tool => tool.Id == "compiler"));
            fixture.Engine.Prepared.Should().Be(0);

            var moved = Path.Join(directory.FullName, "Moved.vbp");
            project.AbsolutePath = moved;
            fixture.Choices.Keep(project);
            fixture.Choices.ClearProject(project);
            new RunChoiceStore(records).GetMakeAndStart(project).Should().Be((TestMakers.BasicProvider.Id, "compiler"));
            fixture.Choices.GetMakeAndStart(project).Should().Be((TestMakers.BasicProvider.Id, "compiler"));

            fixture.Choices.Set(project, launchOrigin + "/compiler");
            reloaded.GetMakeAndStart(project).Should().BeNull();
            reloaded.Get(project).Should().Be(launchOrigin + "/compiler");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Make_and_start_once_preserves_the_F5_choice_and_refuses_while_running()
    {
        await using var fixture = new Fixture();
        using var compiler = fixture.Register();
        var runner = fixture.NewRunner();
        var menu = fixture.NewMenu(runner);
        fixture.Choices.Set(fixture.Project, "other/Launch");
        menu.Refresh();
        var once = menu.Starts.Should().ContainSingle().Which.Command;

        once.Execute(null);

        await fixture.Builder.Received(1).MakeAndStartAsync(fixture.Project, Arg.Is<IProjectToolchain>(tool => tool.Id == "compiler"));
        fixture.Choices.Get(fixture.Project).Should().Be("other/Launch");
        fixture.Engine.Prepared.Should().Be(0);

        fixture.Engine.StartFailure = null;
        runner.RunStartupProject();
        try
        {
            runner.IsRunning.Should().BeTrue();
            once.CanExecute(null).Should().BeFalse();
            once.Execute(null);
            await fixture.Builder.Received(1).MakeAndStartAsync(fixture.Project, Arg.Any<IProjectToolchain>());
        }
        finally
        {
            runner.EndProject();
            fixture.Engine.Run.Ended.TrySetResult(null);
        }
    }

    [AvaloniaFact]
    public async Task A_build_requeries_F5_and_Start_Once_With_and_disables_their_build_commands()
    {
        await using var fixture = new Fixture();
        using var compiler = fixture.Register();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        fixture.Choices.SetMakeAndStart(fixture.Project, TestMakers.BasicProvider.Id, "compiler");
        var runner = fixture.NewRunner();
        var menu = fixture.NewMenu(runner);
        menu.Refresh();
        var once = menu.Starts.Should().ContainSingle().Which.Command;
        var f5States = new List<bool>();
        var onceStates = new List<bool>();
        runner.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(runner.CanStartDefaultProject))
                f5States.Add(runner.CanStartDefaultProject);
        };
        once.CanExecuteChanged += (_, _) => onceStates.Add(once.CanExecute(null));

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            fixture.Builder.IsBuilding.Returns(true);
            fixture.Builder.IsBuildingChanged += Raise.Event<Action>();
            runner.StartDefaultProject();
            once.Execute(null);
            fixture.Builder.IsBuilding.Returns(false);
            fixture.Builder.IsBuildingChanged += Raise.Event<Action>();
        });
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        f5States.Should().Equal(false, true);
        onceStates.Should().Equal(false, true);
        await fixture.Builder.DidNotReceiveWithAnyArgs().MakeAndStartAsync(default!, default!);
        fixture.Engine.Prepared.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(null, "compiler")]
    [InlineData(ToolchainAvailability.NotInstalled, "Compiler")]
    [InlineData(ToolchainAvailability.UnsupportedPlatform, "Compiler")]
    public async Task An_unavailable_toolchain_stays_chosen_and_F5_runs_in_the_IDE(
        ToolchainAvailability? availability, string caption)
    {
        await using var fixture = new Fixture();
        using var registration = fixture.Register(availability: availability ?? ToolchainAvailability.Installed);
        if (availability is null) registration.Dispose();
        fixture.Choices.SetMakeAndStart(fixture.Project, TestMakers.BasicProvider.Id, "compiler");

        fixture.NewRunner().StartDefaultProject();
        fixture.Menu.Refresh();

        fixture.Engine.Prepared.Should().Be(1);
        fixture.Status.Received(1).SetTemporaryMessage(caption + " isn't available", TimeSpan.FromSeconds(10));
        fixture.Choices.GetMakeAndStart(fixture.Project).Should().Be((TestMakers.BasicProvider.Id, "compiler"));
        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked, item.Command.CanExecute(null))).Should().Equal(
            ("In the IDE", false, true), ($"{caption} (not available)", true, false));
        await fixture.Builder.DidNotReceiveWithAnyArgs().MakeAndStartAsync(default!, default!);
    }

    [AvaloniaFact]
    public async Task An_unavailable_F5_choice_shows_its_caption_while_Start_Once_With_shows_the_suffix()
    {
        await using var fixture = new Fixture();
        using var first = fixture.Register("first");
        using var second = fixture.Register("second", availability: ToolchainAvailability.NotInstalled);
        fixture.Choices.SetMakeAndStart(fixture.Project, TestMakers.BasicProvider.Id, "second");

        fixture.Menu.Refresh();

        var start = fixture.Menu.Starts[1];
        start.Header.Should().Be("Make and start with Compiler (second)");
        var chosen = fixture.Menu.Choices.Should().ContainSingle(item => item.IsChecked).Which;
        chosen.Header.Should().Be("Compiler (not available)");
        chosen.Command.CanExecute(null).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task F5_reads_availability_once_and_falls_back_when_the_next_start_finds_it_unavailable()
    {
        await using var fixture = new Fixture();
        var reads = 0;
        using var compiler = fixture.Register(readAvailability: () => ++reads == 1
            ? ToolchainAvailability.Installed : ToolchainAvailability.NotInstalled);
        fixture.Choices.SetMakeAndStart(fixture.Project, TestMakers.BasicProvider.Id, "compiler");
        var runner = fixture.NewRunner();

        runner.StartDefaultProject();

        reads.Should().Be(1);
        await fixture.Builder.Received(1).MakeAndStartAsync(fixture.Project, Arg.Any<IProjectToolchain>());
        fixture.Engine.Prepared.Should().Be(0);

        runner.StartDefaultProject();

        reads.Should().Be(2);
        fixture.Engine.Prepared.Should().Be(1);
        fixture.Status.Received(1).SetTemporaryMessage("Compiler isn't available", TimeSpan.FromSeconds(10));
        await fixture.Builder.Received(1).MakeAndStartAsync(fixture.Project, Arg.Any<IProjectToolchain>());
    }

    [AvaloniaFact]
    public async Task F5_falls_back_when_the_builder_finds_the_toolchain_unavailable_after_the_availability_check()
    {
        await using var fixture = new Fixture();
        using var compiler = fixture.Register();
        fixture.Choices.SetMakeAndStart(fixture.Project, TestMakers.BasicProvider.Id, "compiler");
        fixture.Builder.MakeAndStartAsync(fixture.Project, Arg.Any<IProjectToolchain>()).Returns(MakeAndStartOutcome.Unavailable);

        fixture.NewRunner().StartDefaultProject();

        fixture.Engine.Prepared.Should().Be(1);
        fixture.Status.Received(1).SetTemporaryMessage("Compiler isn't available", TimeSpan.FromSeconds(10));
        fixture.Choices.GetMakeAndStart(fixture.Project).Should().Be((TestMakers.BasicProvider.Id, "compiler"));
    }

    [AvaloniaFact]
    public async Task A_replacement_owner_with_the_same_toolchain_id_cannot_inherit_the_F5_choice()
    {
        await using var fixture = new Fixture();
        using var replacement = fixture.Register();
        fixture.Choices.SetMakeAndStart(fixture.Project, "former-owner", "compiler");

        fixture.Menu.Refresh();
        fixture.NewRunner().StartDefaultProject();

        fixture.Menu.Choices.Where(item => item.IsChecked).Should().ContainSingle().Which.Header
            .Should().Be("compiler (not available)");
        fixture.Menu.Choices.Single(item => item.IsChecked).Command.CanExecute(null).Should().BeFalse();
        fixture.Engine.Prepared.Should().Be(1);
        fixture.Status.Received(1).SetTemporaryMessage("compiler isn't available", TimeSpan.FromSeconds(10));
        await fixture.Builder.DidNotReceiveWithAnyArgs().MakeAndStartAsync(default!, default!);
    }

    [AvaloniaTheory]
    [InlineData("Step Into")]
    [InlineData("Run To Cursor")]
    [InlineData("Restart")]
    [InlineData("Start With Full Compile")]
    public async Task Other_starts_still_use_the_engine_with_a_make_and_start_choice(string command)
    {
        await using var fixture = new Fixture();
        using var compiler = fixture.Register();
        fixture.Choices.SetMakeAndStart(fixture.Project, TestMakers.BasicProvider.Id, "compiler");
        var runner = fixture.NewRunner();
        switch (command)
        {
            case "Step Into": runner.StepIntoProject(); break;
            case "Run To Cursor":
                runner.RunToCursorProject(DocumentIdentity.For(new ModuleDefinition(fixture.Project, "Module1", ModuleKind.StandardModule)), 1);
                break;
            case "Restart": runner.RestartProject(); break;
            case "Start With Full Compile": runner.RunStartupProject(fullCompile: true); break;
        }

        fixture.Engine.Prepared.Should().Be(1);
        await fixture.Builder.DidNotReceiveWithAnyArgs().MakeAndStartAsync(default!, default!);
        fixture.Choices.GetMakeAndStart(fixture.Project).Should().Be((TestMakers.BasicProvider.Id, "compiler"));

        runner.StartDefaultProject();

        await fixture.Builder.Received(1).MakeAndStartAsync(fixture.Project, Arg.Any<IProjectToolchain>());
        fixture.Engine.Prepared.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task F5_Runs_checks_the_profile_s_launch_until_the_user_chooses_the_IDE()
    {
        await using var fixture = new Fixture("rdcore/RDCore");
        fixture.Launches.Register(Launch("RDCore"), "rdcore", "RDCore");

        fixture.Menu.Refresh();

        fixture.Menu.Choices.Select(item => item.IsChecked).Should().Equal(false, true);
        fixture.Choices.HasChoice(fixture.Project).Should().BeFalse();
        fixture.Menu.Choices[0].Command.Execute(null);
        fixture.Menu.Refresh();
        fixture.Menu.Choices.Select(item => item.IsChecked).Should().Equal(true, false);
    }

    [AvaloniaFact]
    public async Task Run_With_lists_the_interpreter_then_the_launches_that_run_the_project_with_F5_s_checked()
    {
        await using var fixture = new Fixture();
        fixture.Launches.Register(Launch("RDCore"), "com.rdcore.hexide", "RDCore for HexIDE");
        fixture.Launches.Register(Launch("Elsewhere", claims: _ => false), "com.example.another", "Another add-in");
        fixture.Menu.Refresh();

        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked)).Should().Equal(
            ("In the IDE", true), ("RDCore (from RDCore for HexIDE)", false));
        fixture.Menu.Starts.Select(item => item.Header).Should().Equal("RDCore (from RDCore for HexIDE)");

        fixture.Menu.Choices[1].Command.Execute(null);
        fixture.Choices.Get(fixture.Project).Should().Be("com.rdcore.hexide/RDCore");
        fixture.Menu.Refresh();
        fixture.Menu.Choices.Select(item => item.IsChecked).Should().Equal(false, true);
        fixture.Menu.Choices[0].Command.Execute(null);
        fixture.Choices.Get(fixture.Project).Should().BeNull("null names the explicit interpreter choice");
    }

    [AvaloniaFact]
    public async Task A_project_the_IDE_cannot_run_lists_only_its_add_in_s_launch_checked()
    {
        await using var fixture = new Fixture();
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing };
        fixture.Projects.StartupProject.Returns(project);
        fixture.Launches.Register(Launch("RDCore"), "com.rdcore.hexide", "RDCore for HexIDE");

        fixture.Menu.Refresh();

        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked)).Should().Equal(
            ("RDCore (from RDCore for HexIDE)", true));
    }

    [AvaloniaFact]
    public async Task A_stored_IDE_choice_is_checked_even_when_the_IDE_cannot_run_the_project()
    {
        await using var fixture = new Fixture();
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing };
        fixture.Projects.StartupProject.Returns(project);
        fixture.Launches.Register(Launch("RDCore"), "com.rdcore.hexide", "RDCore for HexIDE");
        fixture.Choices.Set(project, null);

        fixture.Menu.Refresh();

        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked)).Should().Equal(
            ("In the IDE", true), ("RDCore (from RDCore for HexIDE)", false));
        fixture.Menu.Choices[1].Command.Execute(null);
        fixture.Choices.Get(project).Should().Be("com.rdcore.hexide/RDCore");
    }

    [AvaloniaFact]
    public async Task Another_add_in_s_launch_does_not_offer_the_IDE_for_a_project_it_cannot_run()
    {
        await using var fixture = new Fixture();
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing };
        fixture.Projects.StartupProject.Returns(project);
        fixture.Launches.Register(Launch("External"), "com.example.another", "Another add-in");

        fixture.Menu.Refresh();

        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked)).Should().Equal(
            ("External (from Another add-in)", false));
    }

    [AvaloniaFact]
    public async Task Start_With_runs_the_launch_once_without_changing_what_F5_runs_and_not_while_something_runs()
    {
        await using var fixture = new Fixture();
        fixture.Launches.Register(Launch("RDCore"), "com.rdcore.hexide", "RDCore for HexIDE");
        fixture.Menu.Refresh();

        fixture.Menu.Starts.Single().Command.Execute(null);

        fixture.Runner.Received(1).StartContributedLaunch(
            Arg.Is<ContributedDebugLaunch>(launch => launch.Key == "com.rdcore.hexide/RDCore"), fixture.Project);
        fixture.Choices.Get(fixture.Project).Should().BeNull();
        fixture.Runner.IsRunning.Returns(true);
        fixture.Menu.Starts.Single().Command.CanExecute(null).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_chosen_launch_that_is_gone_keeps_Run_With_shown_so_the_choice_can_be_set_back()
    {
        await using var fixture = new Fixture();
        fixture.Choices.Set(fixture.Project, "com.rdcore.hexide/RDCore");

        fixture.Menu.Refresh();

        fixture.Menu.HasLaunches.Should().BeFalse("there is nothing to start");
        fixture.Menu.HasChoices.Should().BeTrue("the fallback message sends the user here");
        fixture.Menu.Choices.Select(item => (item.Header, item.IsChecked, item.Command.CanExecute(null))).Should().Equal(
            ("In the IDE", false, true), ("RDCore (not available)", true, false));
        fixture.Menu.Choices[0].Command.Execute(null);
        fixture.Choices.Get(fixture.Project).Should().BeNull();
    }

    // Through the whole composition, as the guarantee is in the wiring: only the Run menu's opening calls Refresh. The
    // view's SubmenuOpened handler itself is checked by hand.
    [AvaloniaFact]
    public void A_launch_is_asked_whether_it_runs_the_project_only_as_the_Run_menu_opens()
    {
        var asked = 0;
        var menu = Composition.Root.RunWith!;
        using var launch = Composition.HexIdeHost.RegisterDebugLaunch(Launch("RDCore", claims: _ => ++asked > 0));
        var project = TestHelpers.CreateProject("Invoices");
        var other = TestHelpers.CreateProject("Ledger");

        // The first project loaded becomes the startup project only after it has loaded, so a second load and a change of
        // startup project are what find one to ask about.
        Composition.ProjectManager.AddProject(project);
        Composition.RunChoices.Set(project, $"{typeof(RunWithMenuTests).Assembly.GetName().Name}/RDCore");
        Composition.ProjectManager.AddProject(other);
        Composition.ProjectManager.StartupProject = other;
        Composition.ProjectManager.StartupProject = project;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        asked.Should().Be(0, "nothing is asked of an add-in when a project opens, becomes the startup project or has a choice");

        menu.Refresh();
        asked.Should().BeGreaterThan(0);
    }

    [AvaloniaFact]
    public async Task The_menu_empties_when_the_launch_is_taken_out()
    {
        await using var fixture = new Fixture();
        var handle = fixture.Launches.Register(Launch("RDCore"), "com.rdcore.hexide", "RDCore for HexIDE");
        fixture.Menu.Refresh();
        fixture.Menu.HasLaunches.Should().BeTrue();

        handle.Dispose();
        fixture.Menu.Refresh();

        fixture.Menu.HasLaunches.Should().BeFalse();
        fixture.Menu.Choices.Should().BeEmpty();
    }

    // A suffix never lands on a header that is already there: a launch's, another toolchain's, or one that reads as a choice
    // that is gone. It takes the next free number (#7638).
    [AvaloniaFact]
    public async Task A_toolchains_suffix_takes_the_next_free_number_past_every_existing_header()
    {
        await using var fixture = new Fixture();
        fixture.Strings.GetString("Str.MakeProject.OtherToolchain").Returns("Compiler (from Acme) 2");
        using var first = fixture.Register("from Acme");
        using var second = fixture.Register("not available");
        using var other = fixture.Register("other", captionKey: "Str.MakeProject.OtherToolchain");
        using var launch = fixture.Launches.Register(Launch("Make and start with Compiler"), "acme", "Acme");

        fixture.Menu.Refresh();

        var expected = new[]
        {
            "Make and start with Compiler (from Acme)", // the launch's
            "Make and start with Compiler (from Acme) 3", "Make and start with Compiler (not available) 2",
            "Make and start with Compiler (from Acme) 2",
        };
        fixture.Menu.Starts.Select(item => item.Header).Should().Equal(expected);
        fixture.Menu.Choices.Select(item => item.Header).Should().Equal(["In the IDE", .. expected]);
    }

    [AvaloniaFact]
    public async Task Distinct_toolchain_captions_need_no_suffix_in_either_Run_menu()
    {
        await using var fixture = new Fixture();
        using var first = fixture.Register("first");
        using var second = fixture.Register("second", captionKey: "Str.MakeProject.OtherToolchain");
        fixture.Choices.SetMakeAndStart(fixture.Project, TestMakers.BasicProvider.Id, "second");

        fixture.Menu.Refresh();

        var expected = new[] { "Make and start with Compiler", "Make and start with Other Compiler" };
        fixture.Menu.Starts.Select(item => item.Header).Should().Equal(expected);
        fixture.Menu.Choices.Select(item => item.Header).Should().Equal(["In the IDE", .. expected]);
    }
}
