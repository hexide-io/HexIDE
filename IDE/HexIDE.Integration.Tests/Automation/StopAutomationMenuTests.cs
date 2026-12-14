using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Automation.Pipe;
using HexIDE.Localization;
using HexIDE.Menus;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// Tools → Stop Automation (#6942): the status bar section's Stop, reachable from the keyboard through the menu's access
/// keys. The section takes no focus, so without this a keyboard user had no way to end automation short of closing the IDE.
/// </summary>
public sealed class StopAutomationMenuTests : IDisposable
{
    private readonly List<AutomationLaunch> launches = [];
    private readonly List<string> sessions = [];
    private readonly LocalizationService localization = new();

    public StopAutomationMenuTests() => localization.Apply("en");

    public void Dispose()
    {
        foreach (var launch in launches) launch.StopAsync().AsTask().Wait(TimeSpan.FromSeconds(10));
        foreach (var session in sessions)
            if (AutomationEndpoint.For(session, out _) is { Directory: not null } endpoint)
                File.Delete(endpoint.Address + ".lock");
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

    private static (MenuItem Entry, Separator Separator) Entry(MenuRenderer renderer)
    {
        var tools = renderer.NamedItems["ToolsMenuItem"];
        var entry = renderer.NamedItems["StopAutomationMenuItem"];
        var index = tools.Items.IndexOf(entry);
        index.Should().BePositive("the entry is in the Tools menu");
        return (entry, (Separator)tools.Items[index - 1]!);
    }

    [AvaloniaFact]
    public async Task The_entry_is_absent_in_a_launch_that_didnt_opt_in()
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        vm.UseAutomationLaunch(Launch());
        using var renderer = new MenuRenderer(vm);

        var (entry, separator) = Entry(renderer);

        entry.IsVisible.Should().BeFalse("a launch that wasn't asked for automation has nothing to stop");
        separator.IsVisible.Should().BeFalse();
        vm.StopAutomationCommand.CanExecute(null).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_entry_is_enabled_while_the_pipe_listens_and_stops_automation()
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        var launch = Launch();
        vm.UseAutomationLaunch(launch);
        using var renderer = new MenuRenderer(vm);
        var (entry, separator) = Entry(renderer);
        // The header comes from the application's resources, which reach the menu once it's in a window.
        var window = new Window { Content = renderer.Menu };
        window.Show();
        using var close = new Closing(window);

        launch.Start(Session(), AutomationRoute.Setting).Should().NotBeNull();
        Dispatcher.UIThread.RunJobs();

        entry.IsVisible.Should().BeTrue();
        separator.IsVisible.Should().BeTrue();
        entry.Header.Should().Be("_Stop Automation", "S is free among the Tools menu's access keys");
        entry.Command.Should().BeSameAs(vm.StopAutomationCommand);
        entry.Command!.CanExecute(null).Should().BeTrue("the pipe is listening");

        entry.Command.Execute(null);
        for (var i = 0; i < 200 && launch.State != AutomationLaunchState.Stopped; i++)
        {
            await Task.Delay(25);
            Dispatcher.UIThread.RunJobs();
        }
        Dispatcher.UIThread.RunJobs();

        launch.State.Should().Be(AutomationLaunchState.Stopped, "the entry runs the same Stop as the status bar");
        launch.Host.Should().BeNull("Stop closed the listener");
        entry.IsVisible.Should().BeTrue("the launch still opted in");
        entry.Command.CanExecute(null).Should().BeFalse("there is nothing left to stop until the next launch");
    }

    [AvaloniaFact]
    public async Task The_entry_is_disabled_when_another_process_serves_the_session()
    {
        var session = Session();
        Launch().Start(session, AutomationRoute.CommandLine).Should().NotBeNull();
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        var second = Launch();
        vm.UseAutomationLaunch(second);
        using var renderer = new MenuRenderer(vm);
        var (entry, _) = Entry(renderer);

        second.Start(session, AutomationRoute.CommandLine).Should().BeNull();
        Dispatcher.UIThread.RunJobs();

        second.State.Should().Be(AutomationLaunchState.Taken);
        entry.IsVisible.Should().BeTrue("the launch opted in, so the entry shows");
        entry.Command!.CanExecute(null).Should().BeFalse("this IDE isn't the one serving the session");
    }

    // A change on another thread, as a connection's or Stop's, reaches the menu on the UI thread.
    [AvaloniaFact]
    public async Task A_change_on_another_thread_reaches_the_entry()
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        var launch = Launch();
        vm.UseAutomationLaunch(launch);
        using var renderer = new MenuRenderer(vm);
        var (entry, _) = Entry(renderer);

        await Task.Run(() => launch.Start(Session(), AutomationRoute.CommandLine));
        Dispatcher.UIThread.RunJobs();

        entry.IsVisible.Should().BeTrue();
        entry.Command!.CanExecute(null).Should().BeTrue();
    }

    private sealed class Closing(Window window) : IDisposable
    {
        public void Dispose() => window.Close();
    }
}
