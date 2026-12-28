using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Forms.ViewModels;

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
            // In this order: a question about an add-in comes after New Project, and so in front of it, where it can be answered.
            done.Should().Equal(outcome == "closed" ? [] : ["start", "consent"], "a closed window asks nothing");
            if (outcome != "closed") window.Close();
        }
        finally { Static.StartupProjectHook = previous; }
    }

    // Behind New Project the question can't be seen, and New Project can't be used either, since the question holds it.
    [AvaloniaFact]
    public async Task The_question_about_a_new_add_in_is_in_front_of_New_Project()
    {
        var (hook, singleView) = (Static.StartupProjectHook, Static.SingleView);
        var lifetime = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(field => field.FieldType == typeof(IApplicationLifetime));
        var previous = lifetime.GetValue(Application.Current!);
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var prompts = composition.SettingsService.PromptForProjectOnStartup;
        var window = new MainWindow { DataContext = composition.Root };
        var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        desktop.MainWindow.Returns(window);
        desktop.Windows.Returns(_ => Open(window).ToList());
        try
        {
            lifetime.SetValue(Application.Current!, desktop);
            (Static.StartupProjectHook, Static.SingleView) = (null, false);
            composition.SettingsService.PromptForProjectOnStartup = true;
            // Later than the window's opening, as the app gives it.
            window.Place = async () => await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            new HexIDE.Desktop.StartupProjectOpen().Attach(window, composition.ContributedProjects, () => new HexIDE.IDE.WindowManager(composition.LocalizationService).ShowDialog(
                new AddinConsentDialogViewModel("New add-in", "1.0", "Somebody", null, composition.LocalizationService)));

            window.Show();
            Dispatcher.UIThread.RunJobs();

            Open(window).Skip(1).Select(dialog => dialog.Content?.GetType()).Should()
                .Equal(typeof(NewProjectViewModel), typeof(AddinConsentDialogViewModel));
            Open(window).Last().IsActive.Should().BeTrue("it's the one to answer");
        }
        finally
        {
            foreach (var dialog in Open(window).Skip(1).Reverse().ToList()) dialog.Close();
            Dispatcher.UIThread.RunJobs();
            window.Close();
            composition.SettingsService.PromptForProjectOnStartup = prompts;
            (Static.StartupProjectHook, Static.SingleView) = (hook, singleView);
            lifetime.SetValue(Application.Current!, previous);
        }

        // Each window, and then those it holds, the one in front last.
        static IEnumerable<Window> Open(Window window) => window.OwnedWindows.Where(owned => owned.IsVisible).SelectMany(Open).Prepend(window);
    }
}
