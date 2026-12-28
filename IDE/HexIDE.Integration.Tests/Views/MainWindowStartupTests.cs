using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace HexIDE.Integration.Tests.Views;

public class MainWindowStartupTests : WindowTestFixture
{
    [AvaloniaFact]
    public async Task Opening_without_activation_runs_the_startup_hook_once()
    {
        var previous = Static.StartupProjectHook;
        var calls = 0;
        Static.StartupProjectHook = (_, _) =>
        {
            calls++;
            return Task.CompletedTask;
        };
        try
        {
            await using var owned = new RealComposition();
            var composition = owned.Composition;
            var window = new MainWindow { DataContext = composition.Root, ShowActivated = false };
            var activations = 0;
            window.Activated += (_, _) => activations++;

            window.Show();

            activations.Should().Be(0);
            calls.Should().Be(1);

            window.Activate();
            window.Hide();
            window.Show();
            calls.Should().Be(1);
        }
        finally { Static.StartupProjectHook = previous; }
    }

    // The start can ask something at once, and Windows lets go of a held window when its state changes (#8514).
    [AvaloniaTheory]
    [InlineData("applied")]
    [InlineData("failed")]
    [InlineData("closed")]
    public async Task Nothing_starts_or_asks_until_the_window_has_its_saved_place(string outcome)
    {
        var previous = Static.StartupProjectHook;
        var done = new List<string>();
        Static.StartupProjectHook = (_, _) =>
        {
            done.Add("start");
            return Task.CompletedTask;
        };
        try
        {
            await using var owned = new RealComposition();
            var place = new TaskCompletionSource();
            var window = new MainWindow { DataContext = owned.Composition.Root, Place = () => place.Task };
            new HexIDE.Desktop.StartupProjectOpen().Attach(window, new HexIDE.Projects.ContributedProjects(), () =>
            {
                done.Add("consent");
                return Task.CompletedTask;
            });

            window.Show();
            Dispatcher.UIThread.RunJobs();
            done.Should().BeEmpty();
            window.Placed.IsCompleted.Should().BeFalse();

            if (outcome == "closed") window.Close();
            if (outcome == "failed") place.SetException(new InvalidOperationException("no screen"));
            else place.SetResult();
            Dispatcher.UIThread.RunJobs();

            (await window.Placed).Should().Be(outcome != "closed");
            done.Should().BeEquivalentTo(outcome == "closed" ? [] : new[] { "start", "consent" }, "a closed window asks nothing");
            if (outcome != "closed") window.Close();
        }
        finally { Static.StartupProjectHook = previous; }
    }
}
