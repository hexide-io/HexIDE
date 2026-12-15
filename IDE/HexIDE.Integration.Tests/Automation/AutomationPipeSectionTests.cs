using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Automation.Pipe;
using HexIDE.Localization;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// The status bar section that says this IDE can be driven through its automation pipe, in every build, and holds Stop
/// (#6844; design §3). A distributed build that opted in must say so where its user is looking, since anything running as
/// the user can drive it, and must let them end it.
/// </summary>
public sealed class AutomationPipeSectionTests : IDisposable
{
    private readonly List<Window> windows = [];
    private readonly List<AutomationLaunch> launches = [];
    private readonly List<string> sessions = [];
    // The section reads its strings from the application's resources, where the active pack puts them.
    private readonly LocalizationService localization = new();

    public AutomationPipeSectionTests() => localization.Apply("en");

    public void Dispose()
    {
        foreach (var w in windows) w.Close();
        foreach (var launch in launches) launch.StopAsync().AsTask().Wait(TimeSpan.FromSeconds(10));
        foreach (var session in sessions)
            if (AutomationEndpoint.For(session, out _) is { Directory: not null } endpoint)
                File.Delete(endpoint.Address + ".lock");
        localization.Apply("en");
    }

    private AutomationLaunch Launch()
    {
        var grants = new AutomationGrants(RegistrationGrants.All, _ => { });
        grants.OptIn();
        var launch = new AutomationLaunch(grants);
        launches.Add(launch);
        return launch;
    }

    private string Session()
    {
        var session = "t-" + Guid.NewGuid().ToString("N")[..12];
        sessions.Add(session);
        return session;
    }

    private AutomationPipeSection Show(AutomationLaunch launch)
    {
        var section = new AutomationPipeSection(launch);
        var window = new Window { Content = section };
        windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return section;
    }

    [AvaloniaFact]
    public void Nothing_shows_in_a_launch_that_didnt_opt_in()
    {
        var section = Show(Launch());

        section.IsVisible.Should().BeFalse("a distributed build that wasn't asked for automation shows nothing");
    }

    [AvaloniaFact]
    public void A_listening_pipe_names_its_session_and_says_how_to_stop_it()
    {
        var launch = Launch();
        var session = Session();
        var section = Show(launch);

        launch.Start(session, AutomationRoute.CommandLine);
        Dispatcher.UIThread.RunJobs();

        section.IsVisible.Should().BeTrue();
        section.Shown.Should().Be($"Automation · {session}");
        AutomationProperties.GetName(section).Should().Be($"Automation · {session}");
        AutomationProperties.GetAutomationId(section).Should().Be("StatusBar.AutomationPipe");
        section.Tip().Should().Be(string.Join(Environment.NewLine,
            $"Agents can drive this IDE through automation session '{session}'. Only programs running as you can connect.",
            "Turned on by --automation.",
            "The automation add-in isn't installed or isn't serving, and an agent that connects is told so.",
            "Right-click here to stop automation until the IDE next starts."));
        section.StopItem.IsEnabled.Should().BeTrue();
        section.StopItem.Header.Should().Be("_Stop Automation");
    }

    [AvaloniaFact]
    public void The_tip_says_when_the_automation_add_in_is_serving()
    {
        var launch = Launch();
        var section = Show(launch);
        launch.Start(Session(), AutomationRoute.CommandLine);
        var facade = new AddinOwnedHost(Substitute.For<IHexIdeHost>(), Substitute.For<IToolWindowContributor>(),
            new AddinOrigin(RegistrationGrants.AutomationAddin, "HexIDE Automation", IsFirstParty: true));

        using var registration = facade.ServeAutomation(new IdleHandler(), launch.Grants);
        Dispatcher.UIThread.RunJobs();

        section.Tip().Should().Contain("The automation add-in is serving. Connections so far: 0.");
    }

    [AvaloniaFact]
    public async Task Stop_ends_automation_and_the_section_says_so()
    {
        var launch = Launch();
        var session = Session();
        var section = Show(launch);
        launch.Start(session, AutomationRoute.CommandLine);
        Dispatcher.UIThread.RunJobs();

        section.Stop();
        for (var i = 0; i < 100 && launch.State != AutomationLaunchState.Stopped; i++)
            await Task.Delay(20);
        Dispatcher.UIThread.RunJobs();

        launch.State.Should().Be(AutomationLaunchState.Stopped);
        launch.Host.Should().BeNull("Stop closed the listener");
        section.Shown.Should().Be("Automation off");
        section.Tip().Should().Be(string.Join(Environment.NewLine,
            $"Automation for session '{session}' was stopped. It stays off until the IDE next starts.",
            "Turned on by --automation."));
        section.StopItem.IsEnabled.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_session_another_process_serves_shows_as_off_and_says_why()
    {
        var session = Session();
        Launch().Start(session, AutomationRoute.CommandLine);
        var second = Launch();
        var section = Show(second);

        second.Start(session, AutomationRoute.CommandLine);
        Dispatcher.UIThread.RunJobs();

        section.IsVisible.Should().BeTrue();
        section.Shown.Should().Be("Automation off");
        section.Tip().Should().Be(string.Join(Environment.NewLine,
            $"Another process already serves automation session '{session}', so this IDE doesn't.",
            "Turned on by --automation."));
        section.StopItem.IsEnabled.Should().BeFalse();
    }

    // The setting can be turned on by any program running as the user (#6844), so the tip says when it, and not
    // --automation, is what turned automation on.
    [AvaloniaTheory]
    [InlineData(2, "Turned on by the setting that starts automation with the IDE, in Options.")]
    [InlineData(3, "Turned on by --automation and by the setting that starts automation with the IDE.")]
    public void The_tip_says_which_opt_in_turned_automation_on(int route, string expected)
    {
        var launch = Launch();
        var section = Show(launch);

        launch.Start(Session(), (AutomationRoute)route);
        Dispatcher.UIThread.RunJobs();

        section.Tip().Split(Environment.NewLine)[1].Should().Be(expected);
    }

    [AvaloniaFact]
    public void The_section_follows_a_language_switch()
    {
        var launch = Launch();
        var session = Session();
        var section = Show(launch);
        launch.Start(session, AutomationRoute.CommandLine);
        Dispatcher.UIThread.RunJobs();

        localization.Apply("de");
        Dispatcher.UIThread.RunJobs();

        section.Shown.Should().Be($"Automatisierung · {session}");
        section.StopItem.Header.Should().Be("Automatisierung _beenden");
    }

    private sealed class IdleHandler : IAutomationConnectionHandler
    {
        public Task ServeAsync(Stream connection, CancellationToken stop) => Task.CompletedTask;
    }
}
