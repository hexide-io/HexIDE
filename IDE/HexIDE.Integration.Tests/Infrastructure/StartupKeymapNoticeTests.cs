using System.IO;
using System.Reflection;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Infrastructure;
using HexIDE.Keymaps;

namespace HexIDE.Integration.Tests.Infrastructure;

/// <summary>
/// App's own startup announces a retired shortcut (#7635). The other notice tests call
/// <see cref="KeymapService.ReportMigrationNoticesTo"/> themselves, so none of them fails when App doesn't.
/// </summary>
/// <remarks>Here rather than beside AppExitTests: it writes the profile's settings and overrides, and this suite's is temporary.</remarks>
public class StartupKeymapNoticeTests
{
    [AvaloniaFact]
    public async Task Real_App_names_a_retired_shortcut_once_its_window_is_shown()
    {
        UserDataPath.IsRedirected.Should().BeTrue("this must never touch a person's own settings");
        var overrides = Path.Combine(UserDataPath.For("keymaps"), "overrides", "bindings.json");
        var settingsPath = UserDataPath.For("settings.json");
        var oldOverrides = File.Exists(overrides) ? File.ReadAllText(overrides) : null;
        var oldSettings = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
        var gestures = CommandKeyMapping.Table.Values.ToDictionary(command => command, command => command.Gestures.ToArray());
        var oldStartup = Static.StartupProjectHook;
        var oldDesktop = Static.DesktopStartupHook;
        var oldForce = Static.ForceCloseWithoutPrompt;
        var oldMain = Static.MainView;
        var oldRoot = Static.RootViewModel;
        var oldSingle = Static.SingleView;
        var oldRunning = RunningProgram.Current;
        var oldWrittenHandlers = RunningProgram.WrittenHandlers;
        var oldLogger = Serilog.Log.Logger;
        var application = Application.Current!;
        var lifetimeField = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(field => field.FieldType == typeof(IApplicationLifetime));
        var oldLifetime = lifetimeField.GetValue(application);
        DISetup? setup = null;
        using var desktop = new ClassicDesktopStyleApplicationLifetime();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(overrides)!);
            File.WriteAllText(overrides, """{"bindings":{"RunWithVb6Command":"Ctrl+Shift+F12"}}""");
            File.Delete(settingsPath);
            Static.ForceCloseWithoutPrompt = true;
            Static.StartupProjectHook = (_, _) => Task.CompletedTask;
            Static.DesktopStartupHook = (di, _) => setup = di;
            lifetimeField.SetValue(application, desktop);
            // As HexIDE.Tests' AppExitTests does: the headless runner has set up its own application already.
            typeof(ClassicDesktopStyleApplicationLifetime).GetMethod("BeforeInit", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(desktop, null);
            var app = new App { ApplicationLifetime = desktop };
            app.LoadMarkup();
            app.OnFrameworkInitializationCompleted();

            setup.Should().NotBeNull();
            var status = setup!.Root.StatusBar;
            status.Message.Should().NotContain("Ctrl+Shift+F12", "nobody can read the status bar yet");
            desktop.MainWindow!.Show();
            Dispatcher.UIThread.RunJobs();

            status.Message.Should().Contain("Ctrl+Shift+F12").And.Contain("Start Once With");
            ((SettingsService)setup.SettingsService).HasKeymapMigrationNotice("RunWithVb6Command:"
                + KeyGesture.Parse("Ctrl+Shift+F12")).Should().BeTrue();
        }
        finally
        {
            if (setup is not null)
            {
                setup.FileWatcherService.Dispose();
                setup.Recovery.EndRun();
                await setup.LspClient.DisposeAsync();
            }
            desktop.MainWindow?.Close();
            desktop.Dispose();
            LoggingSetup.Shutdown();
            Serilog.Log.Logger = oldLogger;
            lifetimeField.SetValue(application, oldLifetime);
            Static.StartupProjectHook = oldStartup;
            Static.DesktopStartupHook = oldDesktop;
            Static.ForceCloseWithoutPrompt = oldForce;
            Static.MainView = oldMain;
            Static.RootViewModel = oldRoot;
            Static.SingleView = oldSingle;
            RunningProgram.Current = oldRunning;
            RunningProgram.WrittenHandlers = oldWrittenHandlers;
            foreach (var (command, saved) in gestures)
            {
                command.Gestures.Clear();
                foreach (var gesture in saved) command.Gestures.Add(gesture);
            }
            if (oldOverrides is null) File.Delete(overrides);
            else File.WriteAllText(overrides, oldOverrides);
            if (oldSettings is null) File.Delete(settingsPath);
            else File.WriteAllText(settingsPath, oldSettings);
        }
    }
}
