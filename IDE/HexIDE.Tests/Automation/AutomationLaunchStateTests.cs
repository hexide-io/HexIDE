using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Automation.Pipe;

namespace HexIDE.Tests.Automation;

/// <summary>
/// Where a launch's automation stands, which the status bar shows (#6844; design §3): not opted in, listening, left to
/// another process, not started, or stopped; whether the automation add-in is serving; and a change event for each.
/// </summary>
public sealed class AutomationLaunchStateTests : IAsyncDisposable
{
    private readonly List<AutomationLaunch> launches = [];
    private readonly List<string> sessions = [];
    private int changes;

    private AutomationLaunch Launch(bool optedIn = true)
    {
        var grants = new AutomationGrants(RegistrationGrants.All, _ => { });
        if (optedIn)
            grants.OptIn();
        var launch = new AutomationLaunch(grants);
        launch.Changed += () => Interlocked.Increment(ref changes);
        launches.Add(launch);
        return launch;
    }

    private string Session()
    {
        var session = AutomationHostTests.NewSession();
        sessions.Add(session);
        return session;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var launch in launches)
            await launch.StopAsync();
        foreach (var session in sessions)
            if (AutomationEndpoint.For(session, out _) is { Directory: not null } endpoint)
                File.Delete(endpoint.Address + ".lock");
    }

    [Fact]
    public void A_launch_that_hasnt_started_automation_shows_nothing()
    {
        var launch = Launch();

        launch.State.Should().Be(AutomationLaunchState.NotOptedIn);
        launch.Session.Should().BeNull();
        launch.IsServing.Should().BeFalse();
        changes.Should().Be(0);
    }

    [Fact]
    public void Starting_listens_for_the_session_and_says_so()
    {
        var launch = Launch();
        var session = Session();

        launch.Start(session, AutomationRoute.CommandLine).Should().NotBeNull();

        launch.State.Should().Be(AutomationLaunchState.Listening);
        launch.Session.Should().Be(session);
        launch.IsServing.Should().BeFalse("no add-in holds the grant");
        launch.ConnectionsServed.Should().Be(0);
        changes.Should().BeGreaterThan(0);
    }

    [Fact]
    public void A_session_another_process_serves_is_left_to_it_and_said_to_be_taken()
    {
        var session = Session();
        Launch().Start(session, AutomationRoute.CommandLine).Should().NotBeNull();
        var second = Launch();

        second.Start(session, AutomationRoute.CommandLine).Should().BeNull();

        second.State.Should().Be(AutomationLaunchState.Taken);
        second.Session.Should().Be(session);
    }

    [Fact]
    public void A_session_name_outside_the_grammar_is_not_started()
    {
        var launch = Launch();

        launch.Start("Not A Session", AutomationRoute.CommandLine).Should().BeNull();

        launch.State.Should().Be(AutomationLaunchState.NotStarted);
        launch.Session.Should().Be("Not A Session");
    }

    [Fact]
    public async Task Stop_says_it_stopped_and_stays_stopped()
    {
        var launch = Launch();
        var session = Session();
        launch.Start(session, AutomationRoute.CommandLine);
        var before = changes;

        await launch.StopAsync();

        launch.State.Should().Be(AutomationLaunchState.Stopped);
        launch.Host.Should().BeNull();
        changes.Should().BeGreaterThan(before);
        launch.Start(session, AutomationRoute.CommandLine).Should().BeNull();
        launch.State.Should().Be(AutomationLaunchState.Stopped);
    }

    [Fact]
    public async Task Stopping_a_launch_that_was_left_out_keeps_saying_why()
    {
        var session = Session();
        Launch().Start(session, AutomationRoute.CommandLine);
        var second = Launch();
        second.Start(session, AutomationRoute.CommandLine);

        await second.StopAsync();

        second.State.Should().Be(AutomationLaunchState.Taken);
    }

    [Fact]
    public void Serving_follows_the_grant_and_each_change_is_raised()
    {
        var launch = Launch();
        launch.Start(Session(), AutomationRoute.CommandLine);
        var facade = new AddinOwnedHost(Substitute.For<IHexIdeHost>(), Substitute.For<IToolWindowContributor>(),
            new AddinOrigin(RegistrationGrants.AutomationAddin, "HexIDE Automation", IsFirstParty: true));
        var before = changes;

        var registration = facade.ServeAutomation(new AutomationHostTests.EchoHandler(), launch.Grants)!;

        launch.IsServing.Should().BeTrue();
        changes.Should().Be(before + 1);

        registration.Dispose();

        launch.IsServing.Should().BeFalse();
        changes.Should().Be(before + 2);
    }
}
