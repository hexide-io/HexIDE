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
/// Which entry of the Run menus a path reaches when add-ins' launches and toolchains look alike: toolchains that share a header
/// (#7638), and launches that share one with another launch or with a toolchain (#7720).
/// </summary>
public class ToolchainMenuGuardTests : IdeCompositionTestBase
{
    private const string Acme = "Make and start with Compiler (from Acme)";
    private readonly DebugLaunchService launches = new(new ExternalDebugService(new ConversationLog()), null, null);
    private readonly RunChoiceStore choices = new();
    private readonly IProjectManager projects = Substitute.For<IProjectManager>();
    private readonly IProjectRunnerService runner = Substitute.For<IProjectRunnerService>();
    private readonly IVb6ToolchainService builder = Substitute.For<IVb6ToolchainService>();
    private readonly ILocalizationService strings = Substitute.For<ILocalizationService>();
    private readonly ContributedProjects contributed = new();
    private readonly StandInRunEngine engine = new() { StartFailure = new RunFailure("Stopped at the engine", null) };
    private readonly ProjectDefinition project = TestHelpers.CreateProject("Invoices");
    private readonly RunWithMenuViewModel menu;
    private readonly List<string> started = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ToolchainMenuGuardTests()
    {
        projects.StartupProject.Returns(project);
        strings.GetString("Str.Menu.Run").Returns("_Run");
        strings.GetString("Str.Menu.Run.StartWith").Returns("Start _Once With");
        strings.GetString("Str.Menu.Run.RunWith.Interpreter").Returns("In the IDE");
        strings.GetString("Str.Menu.Run.RunWith.Launch").Returns("{0} (from {1})");
        strings.GetString("Str.Menu.Run.RunWith.LaunchFromId").Returns("{0} (from {1}, {2})");
        strings.GetString("Str.Menu.Run.RunWith.Unavailable").Returns("{0} (not available)");
        strings.GetString("Str.Menu.Run.RunWith.MakeAndStart").Returns("Make and start with {0}");
        strings.GetString("Str.Menu.ToolchainSuffix").Returns("{0} ({1})");
        runner.When(service => service.StartMakeAndStart(Arg.Any<IProjectToolchain>(), project))
            .Do(call => started.Add("toolchain " + call.Arg<IProjectToolchain>().Id));
        runner.When(service => service.StartContributedLaunch(Arg.Any<ContributedDebugLaunch>(), project))
            .Do(call => started.Add("launch " + call.Arg<ContributedDebugLaunch>().Key));
        menu = new RunWithMenuViewModel(launches, choices, projects, runner, strings, contributed, builder, engine);
    }

    // The path run_project names starts the toolchain F5 is set to, though an add-in's launch declines the project when asked
    // a second time: asking again, to name the path, let that path reach the launch.
    [AvaloniaFact]
    public async Task Run_project_asks_a_launch_once_and_its_path_starts_the_chosen_toolchain()
    {
        var queries = 0;
        using var first = Toolchain("from Acme", "Compiler");
        using var second = Toolchain("second", "Compiler");
        using var launch = Launch("Make and start with Compiler", "a", _ => ++queries != 2);
        choices.SetMakeAndStart(project, TestMakers.BasicProvider.Id, "from Acme");
        var service = new ProjectRunnerService(Substitute.For<IEventBus>(), projects, strings, Substitute.For<IDebugController>(),
            Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(), engine, contributed, builder,
            debugLaunches: launches, runChoices: choices, statusBar: Substitute.For<IStatusBarService>(),
            runnerQuestion: new RunnerQuestion(Substitute.For<IWindowManager>(), strings));
        var tools = NoRunEngineReplySteps.ToolsOver(Composition, service, projects, strings);

        await WithRunMenu(async () =>
        {
            var reply = await tools.RunProjectAsync(Ct);
            var asked = queries;
            var path = reply.Error!.Split('\'').Single(part => part.StartsWith("Run/Start Once With/", StringComparison.Ordinal));
            menu.Refresh();
            var start = await tools.InvokeMenuItemAsync(path, Ct);

            start.Success.Should().BeTrue(start.Error);
            started.Should().Equal("toolchain from Acme");
            asked.Should().Be(1);
        });
    }

    // Two launches share a header, and a toolchain's own caption reads as that header numbered: its path stays its own.
    [AvaloniaFact]
    public async Task Launches_that_share_a_header_do_not_take_a_toolchains_path()
    {
        using var a = Launch("Make and start with Compiler", "a");
        using var b = Launch("Make and start with Compiler", "b");
        using var toolchain = Toolchain("compiler", "Compiler (from Acme) 2");
        menu.Refresh();

        await WithRunMenu(async () =>
        {
            (await Invoke($"Start Once With/{Acme} 2")).Success.Should().BeTrue();
            (await Invoke($"Start Once With/{Acme}")).Success.Should().BeFalse();
            (await Invoke("Start Once With/Make and start with Compiler (from Acme, a)")).Success.Should().BeTrue();
        });

        started.Should().Equal("toolchain compiler", "launch a/Make and start with Compiler");
    }

    // Neither of two that look alike keeps the plain name, so neither looks like the real one.
    [AvaloniaTheory]
    [InlineData("Debug", "Debug")]
    [InlineData("Debug", "DEBUG")]
    [InlineData("Debug", "De bug")]
    [InlineData("Debug", "Deb\u200Bug")]
    [InlineData("Debug", "\u202EDebug")]
    [InlineData("Build_Test", "BuildTest")]
    public async Task Launches_that_look_alike_each_show_their_add_ins_id_and_start_by_it(string title, string other)
    {
        using var first = Launch(title, "acme.first");
        using var second = Launch(other, "acme.second");
        menu.Refresh();

        menu.Starts.Select(start => start.Header).Should()
            .Equal($"{title} (from Acme, acme.first)", $"{other} (from Acme, acme.second)");
        menu.Choices.Skip(1).Select(choice => choice.Header).Should().Equal(menu.Starts.Select(start => start.Header));
        await WithRunMenu(async () =>
        {
            var shared = await Invoke($"Start Once With/{MenuPath.StripAccessKey(title)} (from Acme)");
            shared.Success.Should().BeFalse();
            shared.Error.Should().Contain("(from Acme, acme.first)").And.Contain("(from Acme, acme.second)");
            started.Should().BeEmpty();
            foreach (var start in menu.Starts.ToArray())
                (await Invoke("Start Once With/" + MenuPath.StripAccessKey(start.Header))).Success.Should().BeTrue();
        });

        started.Should().Equal($"launch acme.first/{title}", $"launch acme.second/{other}");
    }

    [AvaloniaFact]
    public void A_launch_with_a_look_of_its_own_keeps_its_plain_name()
    {
        using var first = Launch("Debug", "acme.first");
        using var second = Launch("Debug 2", "acme.second");
        menu.Refresh();

        menu.Starts.Select(start => start.Header).Should().Equal("Debug (from Acme)", "Debug 2 (from Acme)");
    }

    // Every launch registered counts, offered or not, so an answer that changes between two questions doesn't rename one.
    [AvaloniaFact]
    public void A_launch_shows_its_id_while_one_like_it_declines_the_project()
    {
        using var first = Launch("Debug", "acme.first");
        using var second = Launch("Debug", "acme.second", _ => false);
        menu.Refresh();

        menu.Starts.Should().ContainSingle().Which.Header.Should().Be("Debug (from Acme, acme.first)");
    }

    [AvaloniaTheory]
    [InlineData("a\nb\u202Ec", "Debug (from Acme, a bc)")]
    [InlineData("a_b", "Debug (from Acme, a__b)")]
    public void An_id_is_shown_on_one_line_as_its_text(string id, string header)
    {
        using var first = Launch("Debug", id);
        using var second = Launch("Debug", "other");
        menu.Refresh();

        menu.Starts[0].Header.Should().Be(header);
    }

    [AvaloniaTheory]
    [InlineData("Compiler (from Acme)")]
    [InlineData("COMPILER  (from Acme)")]
    public async Task A_toolchain_and_a_launch_that_look_alike_both_show_an_id(string caption)
    {
        using var toolchain = Toolchain("compiler", caption);
        using var launch = Launch("Make and start with Compiler", "acme.first");
        menu.Refresh();

        menu.Starts.Select(start => start.Header).Should()
            .Equal("Make and start with Compiler (from Acme, acme.first)", $"Make and start with {caption} (compiler)");
        await WithRunMenu(async () =>
        {
            foreach (var start in menu.Starts.ToArray())
                (await Invoke("Start Once With/" + start.Header)).Success.Should().BeTrue();
        });

        started.Should().Equal("launch acme.first/Make and start with Compiler", "toolchain compiler");
    }

    [AvaloniaFact]
    public async Task An_id_reaches_its_launch_or_toolchain_in_either_list()
    {
        using var first = Launch("Debug", "acme.first");
        using var second = Launch("Debug", "acme.second");
        using var toolchain = Toolchain("compiler", "Compiler");
        menu.Refresh();

        await WithRunMenu(async () =>
        {
            (await Invoke("Start Once With/acme.second/Debug")).Success.Should().BeTrue();
            (await Invoke($"Start Once With/{TestMakers.BasicProvider.Id}/compiler")).Success.Should().BeTrue();
            (await Invoke("F5 Runs/acme.second/Debug")).Success.Should().BeTrue();
        });

        started.Should().Equal("launch acme.second/Debug", "toolchain compiler");
        choices.Get(project).Should().Be("acme.second/Debug");
    }

    // Two ids that differ only in what doesn't show, and an id written to be another launch's name.
    [AvaloniaTheory]
    [InlineData("Debug", "a", "Debug", "a\u200B", "Debug (from Acme, a)")]
    [InlineData("b/T", "a", "T (from Acme)", "b", "b/T (from Acme)")]
    public async Task A_path_that_fits_two_launches_starts_neither_and_lists_their_ids(string title, string id, string otherTitle, string otherId, string path)
    {
        using var first = Launch(title, id);
        using var second = Launch(otherTitle, otherId);
        menu.Refresh();

        await WithRunMenu(async () =>
        {
            var reply = await Invoke("Start Once With/" + path);
            reply.Success.Should().BeFalse();
            reply.Error.Should().Contain("fits 2 items in menu 'Start Once With'").And.Contain($"'{id}/{title}'").And.Contain($"'{otherId}/{otherTitle}'");
        });

        started.Should().BeEmpty();
    }

    // The path two launches used to share isn't handed to whatever comes nearest to it.
    [AvaloniaTheory]
    [InlineData("Compiler (from Acme)...")]
    [InlineData("Com_piler (from Acme)...")]
    public async Task A_path_does_not_reach_an_add_ins_entry_by_less_than_it_shows(string caption)
    {
        using var first = Launch("Make and start with Compiler", "acme.first");
        using var second = Launch("Make and start with Compiler", "acme.second");
        using var toolchain = Toolchain("compiler", caption);
        menu.Refresh();

        await WithRunMenu(async () => (await Invoke($"Start Once With/{Acme}")).Success.Should().BeFalse());

        started.Should().BeEmpty();
    }

    // F5's choice isn't installed. The path its checked, disabled entry shows doesn't reach another toolchain and make it F5's.
    [AvaloniaFact]
    public async Task The_unavailable_F5_choices_path_does_not_choose_another_toolchain()
    {
        using var first = Toolchain("first", "Compiler");
        using var second = Toolchain("second", "Compiler", ToolchainAvailability.NotInstalled);
        using var third = Toolchain("third", "Compiler (second) (not available)");
        choices.SetMakeAndStart(project, TestMakers.BasicProvider.Id, "second");
        menu.Refresh();
        var chosen = menu.Choices.Single(item => item.IsChecked);

        await WithRunMenu(async () =>
            (await Invoke("F5 Runs/" + MenuPath.StripAccessKey(chosen.Header))).Success.Should().BeFalse());

        chosen.Header.Should().Be("Compiler (not available)");
        choices.GetMakeAndStart(project)!.Value.Toolchain.Should().Be("second");
    }

    // A toolchain whose id holds a slash is chosen for F5 by the path its entry shows.
    [AvaloniaFact]
    public async Task A_toolchain_with_a_slash_in_its_id_is_chosen_by_its_displayed_path_under_F5_Runs()
    {
        using var first = Toolchain("cc/x64", "Compiler");
        using var second = Toolchain("second", "Compiler", ToolchainAvailability.NotInstalled);
        choices.SetMakeAndStart(project, TestMakers.BasicProvider.Id, "second");
        menu.Refresh();
        var installed = menu.Choices.Single(item => item.Header != "In the IDE" && item.Command.CanExecute(null));

        await WithRunMenu(async () =>
        {
            var reply = await Invoke("F5 Runs/" + MenuPath.StripAccessKey(installed.Header));
            reply.Success.Should().BeTrue(reply.Error);
        });

        choices.GetMakeAndStart(project)!.Value.Toolchain.Should().Be("cc/x64");
    }

    // Which launch each path starts, not only what the paths are called.
    [AvaloniaFact]
    public async Task Each_launchs_path_starts_that_launch()
    {
        using var debug = Launch("Debug", "a");
        using var profile = Launch("Profile", "b");
        menu.Refresh();

        await WithRunMenu(async () =>
        {
            foreach (var start in menu.Starts.ToArray())
                (await Invoke("Start Once With/" + MenuPath.StripAccessKey(start.Header))).Success.Should().BeTrue();
        });

        started.Should().Equal("launch a/Debug", "launch b/Profile");
    }

    private IDisposable Toolchain(string id, string caption, ToolchainAvailability availability = ToolchainAvailability.Installed)
    {
        var key = "Str.MakeProject." + id;
        strings.GetString(key).Returns(caption);
        var owner = TestMakers.BasicProvider;
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns(id);
        toolchain.CaptionKey.Returns(key);
        toolchain.BuildInput.Returns(ToolchainBuildInput.ProjectInPlace);
        toolchain.CanStartWhatItMade.Returns(true);
        toolchain.Availability.Returns(availability);
        return contributed.Toolchains.Register(toolchain, Vb6ProjectType.Id, owner, owner.Id);
    }

    private IDisposable Launch(string title, string addin, Func<AddinProjectInfo, bool>? claims = null) =>
        launches.Register(new AddinDebugLaunch(title)
        {
            Claims = claims ?? (_ => true),
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("not started in this test"),
        }, addin, "Acme");

    private static Task<MutateResult> Invoke(string path) => new HexIdeTools(null!).InvokeMenuItemAsync("Run/" + path, Ct);

    private async Task WithRunMenu(Func<Task> use)
    {
        var run = new MenuItem
        {
            Header = "_Run",
            Items =
            {
                new MenuItem { Header = "Start _Once With", ItemsSource = menu.Starts },
                new MenuItem { Header = "F5 R_uns", ItemsSource = menu.Choices },
            },
        };
        var window = new Window { Content = new Menu { Items = { run } } };
        var app = Application.Current!;
        var theme = new SimpleTheme();
        var lifetime = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        lifetime.MainWindow.Returns(window);
        var field = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(candidate => candidate.FieldType == typeof(IApplicationLifetime));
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
}
