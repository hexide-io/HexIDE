using System.Threading.Tasks;
using Avalonia.Controls.ApplicationLifetimes;
using HexIDE.Addins;
#if DEBUG
using System.Threading;
using System.Runtime.InteropServices;
using HexIDE.Desktop.Server;   // MCP server — DEBUG-only (compiled out of Release)
#endif
using HexIDE.Bookmarks;
using HexIDE.IDE;
using HexIDE.Projects;

namespace HexIDE.Desktop;

internal static class DesktopStartup
{
    /// <summary>
    /// The provider the startup composed, kept only so tests can release what it registered (#5642). The product never
    /// disposes it: its themes stay while windows close, as <see cref="BasicProviderComposition.Register"/> says.
    /// </summary>
    internal static HexIDE.Runtime.BasicProvider? ComposedProvider { get; set; }

    public static void Register()
    {
        HexIDE.Static.IsRecoveryMode = ServerOptions.Profile == "none";

        // Deliberately OUTSIDE the #if DEBUG below, and the asymmetry is the point: developer mode is
        // inert in a distributed build by design, while the capture ships in one. Gating this the same way
        // would take the inspector away from the people it exists for.
        HexIDE.Static.CaptureLsp = ServerOptions.CaptureLsp;

        // Session developer mode — set before the UI builds so the title suffix and Developer node
        // see it. Never persisted; a launch without --developer-mode is never in developer mode.
        // DEBUG-only: in Release builds the flag is inert (and DeveloperModeService.IsEnabled is
        // hard-false), so a distributed binary cannot enter developer mode at all.
#if DEBUG
        HexIDE.Static.DeveloperMode = ServerOptions.DeveloperMode;
        HexIDE.Static.WithoutVb6 = ServerOptions.NoVb6;

        // Before any project is read, because a document takes the host code page when it is created.
        if (ServerOptions.AnsiCodePage is { } codePage)
            Vb6TextEncoding.SimulateHostCodePage(codePage);
#endif

        var startupProject = new StartupProjectOpen();
        if (ServerOptions.NewProjectUnsaved)
            HexIDE.Static.StartupProjectHook = (ps, _) => ps.CreateDefaultProject();
        else if (ServerOptions.NewProject)
            HexIDE.Static.StartupProjectHook = async (ps, pm) =>
            {
                // The project this creates, which is not always the startup project: one crash recovery restored
                // just before stays the startup project, and saving that instead wrote its recovered work over its
                // files (hexide-io/HexIDE#499).
                var before = pm.LoadedProjects.ToList();
                await ps.CreateDefaultProject();
                if (pm.LoadedProjects.FirstOrDefault(p => !before.Contains(p)) is { } project)
                {
                    // Through the shared helper, NOT a second copy of the same path rule. This line
                    // used to build "%TEMP%/hexide_{Name}" itself, and since --newproject always names
                    // the project Project1, every automation run in every session saved into one
                    // directory — the larger half of what hexide-io/HexIDE#260 observed, because the MCP
                    // dev loop uses this flag constantly. Two implementations of one rule is the same
                    // shape as the didOpen replay that drifted in #272.
                    var dir = ProjectService.ProjectFilesDirectory(project);
                    await ps.SaveProjectToDirectory(project, dir);
                }
            };
        else if (ServerOptions.ProjectPath is { } path)
            HexIDE.Static.StartupProjectHook = (ps, _) => startupProject.Open(ps, path);
        else if (ServerOptions.MissingPath is { } missing)
            HexIDE.Static.StartupProjectNotThere = () => startupProject.ProjectNotThere(missing);

        HexIDE.Static.DesktopStartupHook = (setup, desktop) =>
        {
            // First, before add-ins load and before the startup project opens: the provider's themes are what the first
            // designer draws with (#5396). In recovery sessions too, where VB6 projects still open.
#if DEBUG
            if (ServerOptions.NoProvider)
            {
                ComposedProvider = null;
                Serilog.Log.Information("Basic provider composition skipped (--no-provider)");
            }
            else
#endif
            {
                ComposedProvider = BasicProviderComposition.Register(setup.HexIdeHost);
            }

            // Automation's opt-in (#6844): --automation for this launch, or the setting for every launch, which is read here,
            // once, and never again in this session (Jen, q-3658-optin). Before the add-ins load, so the automation add-in
            // can take the grant as it initializes.
            var automationRoute = HexIDE.Automation.Pipe.AutomationLaunch.RouteFor(
                ServerOptions.Automation, setup.SettingsService.StartAutomation);
            if (automationRoute != HexIDE.Automation.Pipe.AutomationRoute.None)
                HexIDE.Automation.Pipe.AutomationLaunch.Current.Grants.OptIn();

            // The registry also guards loading in recovery sessions.
            var loader = setup.AddinLoader;
            loader.LoadAll(setup.HexIdeHost);
            loader.StartRevocationChecks();
            DisposeOnShutdown(desktop, loader);

            // The chosen look (#7491): once everything that can offer one has, and before the main window is shown.
            setup.LookService.Start(desktop.MainWindow!, HexIDE.Static.IsRecoveryMode, ServerOptions.NoLook);
            desktop.Exit += (_, _) => setup.LookService.End();

            startupProject.Attach(desktop.MainWindow!, setup.ContributedProjects, loader.PromptPendingConsentAsync,
                loader.TellWhatWasNotLoadedAsync);

            // --automation, in every build (#6844, design §3). After the add-ins have loaded, so the automation add-in can
            // hold the grant before the first client arrives. Until one does, a client is told the add-in isn't serving.
            if (automationRoute != HexIDE.Automation.Pipe.AutomationRoute.None
                && HexIDE.Automation.Pipe.AutomationLaunch.Current.Start(ServerOptions.Session, automationRoute) is not null)
            {
                // The socket file and the session's lock go with the host, so the next launch finds the session free.
                desktop.Exit += (_, _) => HexIDE.Automation.Pipe.AutomationLaunch.Current.StopAsync().AsTask().Wait(TimeSpan.FromSeconds(5));
            }

#if DEBUG
            // MCP server: DEV-only (compiled out of Release), and only when --server-port is specified.
            if (ServerOptions.Port is not { } port)
                return;

            var ctx = new IdeContext(setup.ProjectManager, setup.DocumentDockService, setup.LspClient, setup.EditorService, setup.ProjectRunnerService, setup.ProjectService, setup.EventBus, setup.BookmarkService, setup.BreakpointService, setup.DebugController, HexIDE.Static.RootViewModel!, setup.ToolBoxViewModel, setup.ProfileService, setup.AddinProjectTemplateService, setup.LanguageSwitchService, setup.Capture, setup.Pseudonyms, setup.LocalizationService, setup.SettingsService, setup.ArchiveProjects);
            var cts = new CancellationTokenSource();
            var termination = OperatingSystem.IsWindows() ? null :
                PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal =>
                {
                    signal.Cancel = true;
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        // Closes without the save prompt, as shutdown_ide does, but nobody chose to lose the work, so
                        // it is backed up and kept for the next start (#499).
                        setup.Recovery.KeepForRecovery();
                        IdeShutdown.Prepare(ctx, force: true);
                        IdeShutdown.CloseMainWindow();
                    });
                });

            desktop.MainWindow!.Opened += (_, _) =>
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await IdeServer.RunAsync(port, ServerOptions.Session, ctx, cts.Token);
                    }
                    // Fatal, and said aloud. Carrying on would leave an IDE that looks normal and serves
                    // nothing, while a client goes on driving whichever process still holds the port --
                    // the old one, after a relaunch that did not take (hexide-io/HexIDE#53). No dialog: a
                    // modal would wedge exactly the automation run that needs to see this exit.
                    catch (IdeServerStartException ex)
                    {
                        var (exitCode, message) = HexIDE.Net.ServerStartFailure.Describe(ex.InnerException!, ex.Port);
                        Serilog.Log.Error(ex, "HexIDE MCP server failed to start on port {Port}; exiting with {ExitCode}", ex.Port, exitCode);
                        ConsoleOutput.Write(message);
                        // The forced Shutdown still closes every window, so the main window's Closing handler
                        // runs and cannot veto. What it skips is ShutdownRequested, so the cleanup that matters
                        // is done here by hand. The add-in loader goes first, because it must be disposed before
                        // the forced Shutdown closes a consent dialog: until then, that dialog reads on its
                        // return as a refusal and is persisted as Block for an add-in the user never answered
                        // about (hexide-io/HexIDE#547). The log is closed only once the windows have closed, so
                        // anything they log on the way out, a failed save on exit included, still reaches the
                        // file; the language server and file watcher are left to process exit. The exit itself is
                        // unconditional, because exit code 3 is what the rebuild cycle relies on (#53, #525).
                        // A launch that failed still writes to the profile it shares: hexide-io/HexIDE#557.
                        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                            HexIDE.Infrastructure.ForcedExitCleanup.Run(loader, cts, ctx, exitCode,
                                code => desktop.Shutdown(code), HexIDE.Infrastructure.LoggingSetup.Shutdown));
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        Serilog.Log.Error(ex, "HexIDE MCP server stopped with an error on port {Port}", port);
                    }
                });

            // ShutdownRequested can be cancelled. Keep automation available while any window survives.
            desktop.Exit += (_, _) =>
            {
                termination?.Dispose();
                ctx.Dispose();
                cts.Cancel();
            };
#endif
        };
    }

    internal static void DisposeOnShutdown(IClassicDesktopStyleApplicationLifetime desktop, IAddinLoader loader)
    {
        // App's handlers run first: this hook is invoked at the end of OnFrameworkInitializationCompleted.
        // Keep this on ShutdownRequested so disposal precedes closing any consent dialog (#547).
        desktop.ShutdownRequested += (_, e) =>
        {
            if (!e.Cancel) loader.Dispose();
        };
    }
}
