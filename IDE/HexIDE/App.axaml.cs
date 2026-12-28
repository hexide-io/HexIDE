using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Controls;
using HexIDE.Infrastructure;
using HexIDE.Keymaps;
using HexIDE.Themes;
using HexIDE.VisualDesigner;
using R3;
using Serilog;

namespace HexIDE;

public partial class App : Application
{
    private DISetup? _diSetup;

    public override void Initialize()
    {
        // Dock's reveal can leave nested document/tool presenters at 0.85 opacity after a switch (#900).
        Dock.Controls.DeferredContentControl.DeferredContentPresentationSettings.RevealDuration = TimeSpan.Zero;

        // A running program formats and reads text in the user's regional settings, as VB6 does (#777). Taken on
        // the line before the pin below, because from that line on the main thread's culture reads as invariant.
        // The pin stays: it keeps the IDE's language out of what a program computes. Source literals don't depend on
        // it: Standalone pins nothing, and its literals read the same in every locale measured (2026-12-21, #7648).
        IDE.UserRegion.Culture = CultureInfo.CurrentCulture;
        Localization.LocalizationService.OsUICulture = CultureInfo.CurrentUICulture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        LoadMarkup();
        Name = IDE.Distribution.DisplayName;
        ConfigureNativeMenu(OperatingSystem.IsMacOS());
    }

    internal void ConfigureNativeMenu(bool isMacOS)
    {
        if (!isMacOS)
            return;

        // This must precede Avalonia's after-setup callback, which otherwise supplies About Avalonia (#4511).
        var about = new NativeMenuItem();
        about.Bind(NativeMenuItem.HeaderProperty, this.GetResourceObservable("Str.Menu.MacApp.About"));
        about.Click += (_, _) =>
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime
                { MainWindow.DataContext: MainViewViewModel viewModel })
                viewModel.About();
        };
        var settings = new NativeMenuItem { Gesture = new KeyGesture(Key.OemComma, KeyModifiers.Meta) };
        settings.Bind(NativeMenuItem.HeaderProperty, this.GetResourceObservable("Str.Menu.MacApp.Settings"));
        settings.Click += (_, _) =>
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime
                { MainWindow.DataContext: MainViewViewModel viewModel })
                viewModel.OpenOptions();
        };

        var menu = new NativeMenu { Items = { about, settings } };
        // Avalonia 12.1.6 appends its standard items to this collection before exporting the menu.
        // Change the generated Hide Others item's gesture in place to keep its native action.
        if (menu.Items is INotifyCollectionChanged items)
        {
            items.CollectionChanged += (_, e) =>
            {
                if (e.NewItems is null)
                    return;
                foreach (var item in e.NewItems)
                    if (item is NativeMenuItem { Header: "Hide Others", Gesture: { Key: Key.Q } gesture } hideOthers
                        && gesture.KeyModifiers == (KeyModifiers.Meta | KeyModifiers.Alt))
                        hideOthers.Gesture = new KeyGesture(Key.H, gesture.KeyModifiers);
            };
        }
        NativeMenu.SetMenu(this, menu);
    }

    internal void LoadMarkup()
    {
        Automation.WaylandToolTips.Initialize();
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Initialise file logging before DI so ILogger<T> instances are backed by Serilog.
        LoggingSetup.EnsureInitialised();
        LoggingSetup.ObserveCrashes();
        LoggingSetup.ForwardTrace();
#if DEBUG
        DebugCrashHook.ArmFromEnvironment();
        HexIDE.Automation.UiAutomationDriver.TrackWindows();
#endif

        var envLevel = Environment.GetEnvironmentVariable("HEXIDE_LOG_LEVEL") ?? "Information";
        Log.Information("HexIDE starting — log level={LogLevel}, runtime={Runtime}, os={OS}",
            envLevel, Environment.Version, Environment.OSVersion);

        _diSetup = new DISetup();
        var keymaps = (HexIDE.Keymaps.KeymapService)_diSetup.KeymapService;
        if (Static.Profile is { } profile)
        {
            ((HexIDE.Themes.ThemeService)_diSetup.ThemeService).Apply(profile, (SettingsService)_diSetup.SettingsService);
            keymaps.Apply(profile, (SettingsService)_diSetup.SettingsService);
        }
        else
        {
            _diSetup.ThemeService.Apply(_diSetup.SettingsService.ActiveTheme);
            keymaps.Apply(_diSetup.SettingsService.ActiveKeymap);
        }

        if (PlatformSettings is { } platform)
        {
            var themes = (HexIDE.Themes.ThemeService)_diSetup.ThemeService;
            var settings = (SettingsService)_diSetup.SettingsService;
            themes.FollowPlatform(platform, settings, () =>
            {
                if (Static.Profile is { } currentProfile) themes.Apply(currentProfile, settings);
                else themes.Apply(settings.ActiveTheme);
            });
        }

        // Register the VB6 highlighting definition and subscribe it to theme changes before any editor
        // is built, so the first paint is already correct rather than light-until-you-switch. Must
        // follow ThemeService.Apply above, which is what sets the variant this reads.
        SyntaxHighlightingTheme.Configure(_diSetup.SettingsService, _diSetup.ThemeService);
        // Localization: apply the saved language pack. The default "system" follows the OS UI culture
        // each launch; a specific id pins that language. A pack-selector string only — does NOT touch
        // thread culture (the invariant lock set in Initialize() stands). Applied before the views are
        // built so the first render resolves every {DynamicResource Str.*}.
        _diSetup.LocalizationService.Apply(_diSetup.SettingsService.ActiveLanguage);
        var rootViewModel = _diSetup.Root;
        Static.RootViewModel = rootViewModel;

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // BindingPlugins.DataValidators no longer applies to compiled bindings (Avalonia 12+).
            // This project uses AvaloniaUseCompiledBindingsByDefault=true so no removal is needed.

            // Before the client starts, not after: a server can report a problem with its own setup
            // during the handshake, and a subscriber attached afterwards would miss exactly the message
            // that explains why nothing works.
            _ = _diSetup.LanguageServerMessages;

            // Start the VB6 LSP server in the background (Desktop only).
            _ = _diSetup.LspClient.StartAsync();

            // Eagerly construct the file watcher so it subscribes to project load/unload before the
            // startup project opens. Desktop-only — file watching makes no sense headless/WASM.
            _ = _diSetup.FileWatcherService;

            // Unsaved work is backed up from here on, so an exit nobody chose doesn't lose it (#499). Desktop only, as
            // the file watcher is.
            _diSetup.Recovery.Start();

            var windowStateService = _diSetup.WindowStateService;
            // Subscribed below, after App's own handler; made here so the Windows session-end hook can use it too.
            var exitStop = new ExitStop(desktop, _diSetup.FileWatcherService.Dispose,
                _diSetup.LspClient.StopAsync, LoggingSetup.Shutdown, ExitStop.StopTimeout);

            if (Static.ForceSingleView)
            {
                Static.SingleView = true;
                Static.MainView = new MainView
                {
                    DataContext = rootViewModel
                };

                desktop.MainWindow = new Window()
                {
                    Content = Static.MainView
                };
                HexIDE.IDE.BrandAssets.ApplyWindowIcon(desktop.MainWindow);

                rootViewModel.ObservePropertyChanged(x => x.WindowTitle)
                    .Subscribe(title => desktop.MainWindow.Title = title);

                Static.MainView.WindowInitialized();
            }
            else
            {
                var mainWindow = new MainWindow
                {
                    DataContext = rootViewModel
                };
                desktop.MainWindow = mainWindow;
                Static.SingleView = false;
                Static.MainView = mainWindow.MainView;

                // Restore must happen after Opened — setting WindowState before Show() has no effect
                // in Avalonia 12 on Windows. Deferred to Background priority so the dock framework's
                // first layout pass completes before we apply the saved state. The start waits for it (#8514).
                mainWindow.Place = async () =>
                {
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(
                        () => windowStateService.RestoreWindowState(mainWindow),
                        Avalonia.Threading.DispatcherPriority.Background);
                    windowStateService.TrackWindowState(mainWindow);
                };

                var closeConfirmed = false;

                // OS/TryShutdown requests arrive before Closing. Confirm unsaved work first; a
                // cancelled save prompt must leave the language servers and file watcher running.
                desktop.ShutdownRequested += (_, e) =>
                {
                    if (closeConfirmed) return;
                    e.Cancel = true;
                    mainWindow.Close();
                };

                // Offer to save unsaved work, then save window state. The prompt is async and Closing is
                // not, so the first close is vetoed, the dialog awaited, and the window re-closed once
                // confirmed. Cancel in the dialog aborts the exit entirely, matching VB6.
                mainWindow.Closing += (_, e) =>
                {
                    if (!closeConfirmed)
                    {
                        e.Cancel = true;
                        ConfirmThenClose();
                        return;
                    }

                    // Window state is captured here rather than later because Closing fires before the OS
                    // restores the window from Maximized.
                    windowStateService.SaveWindowState(mainWindow);
                    rootViewModel.SaveLayout();
                    // Personal state still waiting in a debounce. A close that unloaded every project has
                    // written it already; a forced one did not unload them, and the debounce would not
                    // outlive the process.
                    _diSetup.UserSidecarService.FlushAll();
                    // Somebody decided about the unsaved work on the way here: the save prompt was answered, there was
                    // none, or automation asked to discard it. So the backup goes, unless a terminate signal kept it.
                    _diSetup.Recovery.EndRun();
                };

                async void ConfirmThenClose()
                {
                    var externalDebugger = _diSetup.ExternalDebugger;
                    await MainWindowClose.ConfirmThenCloseAsync(_diSetup.ProjectRunnerService, _diSetup.ProjectService,
                        () => externalDebugger.IsActive, externalDebugger.StopAsync, Static.ForceCloseWithoutPrompt, () =>
                        {
                            closeConfirmed = true;
                            mainWindow.Close();
                        });
                }

                // Windows' end of session: answer the query at once, and stop the servers only when the session
                // really ends. Through ShutdownRequested, ExitStop's cancel vetoed every sign-out (#4646). Only on
                // Avalonia's Win32 platform: the headless one the tests run on has no window to answer on.
                if (OperatingSystem.IsWindows() && mainWindow.TryGetPlatformHandle() is { HandleDescriptor: "HWND" })
                {
                    var sessionEnd = new SessionEnd(
                        _diSetup.ProjectService.FirstUnsavedProjectName,
                        project => string.Format(_diSetup.LocalizationService.GetString("Str.SessionEnd.UnsavedWork"),
                            project),
                        // The save prompt File > Exit shows. Yes or No closes the IDE; Cancel keeps it open.
                        () => mainWindow.Close(),
                        StopForSessionEnd,
                        SessionEnd.WaitInNestedFrame,
                        CloseForSessionEnd,
                        SessionEnd.EndBound,
                        () => _diSetup.LspClient is HexIDE.Lsp.ILanguageConnectionRegistry registry
                            ? registry.Connections.Where(c => c.State == HexIDE.Lsp.LanguageConnectionState.Running)
                                .Select(c => c.Id).ToList()
                            : [],
                        id => _diSetup.LspClient is HexIDE.Lsp.ILanguageConnectionRegistry registry
                            ? registry.RestartAsync(id)
                            : Task.CompletedTask);
                    Win32SessionEndHook.Install(sessionEnd, () => mainWindow.TryGetPlatformHandle()?.Handle ?? 0,
                        desktop);
                    sessionEnd.Observe();
                    var observe = new Avalonia.Threading.DispatcherTimer { Interval = SessionEnd.ObserveEvery };
                    observe.Tick += (_, _) => sessionEnd.Observe();
                    observe.Start();
                }

                async Task StopForSessionEnd()
                {
                    _diSetup.FileWatcherService.Dispose();
                    await Task.WhenAll(_diSetup.LspClient.StopAsync(), _diSetup.ExternalDebugger.StopAsync());
                }

                void CloseForSessionEnd()
                {
                    // Unsaved work left now was not answered for: the person chose Windows' "Sign out anyway" over the
                    // save prompt, or the end was forced. Its backup is kept for the next start (#499), as on a
                    // terminate signal.
                    if (_diSetup.ProjectService.FirstUnsavedProjectName() is not null)
                        _diSetup.Recovery.KeepForRecovery();
                    // The exit File > Exit takes, without its prompt or a second stop: App's handler and ExitStop let
                    // the request through, the add-ins are disposed, Closing saves the window state, and the
                    // dispatcher ends once this message returns.
                    closeConfirmed = true;
                    exitStop.MarkStopped();
                    desktop.TryShutdown();
                    LoggingSetup.Shutdown();
                }
            }

            desktop.ShutdownRequested += exitStop.OnShutdownRequested;

            // The language pack was applied before the shell existed, so push its reading direction
            // onto the freshly-created window now (RTL packs mirror the chrome; the form-designer
            // canvas stays LTR via its own pinned FlowDirection).
            desktop.MainWindow!.FlowDirection = _diSetup.LocalizationService.FlowDirection;

            Static.DesktopStartupHook?.Invoke(_diSetup, desktop);
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            Static.SingleView = true;
            singleViewPlatform.MainView = Static.MainView = new MainView
            {
                DataContext = rootViewModel
            };
            Static.MainView.FlowDirection = _diSetup.LocalizationService.FlowDirection;
            Static.MainView.WindowInitialized();
        }

        if (Static.MainView is { } view)
        {
            // Keep a startup notice until the status bar is on screen and the saved language is applied.
            if (view.IsLoaded) ShowKeymapNotices();
            else view.Loaded += OnViewLoaded;
            void OnViewLoaded(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
            {
                view.Loaded -= OnViewLoaded;
                ShowKeymapNotices();
            }
            void ShowKeymapNotices() => keymaps.ReportMigrationNoticesTo((SettingsService)_diSetup.SettingsService,
                rootViewModel.StatusBar, _diSetup.LocalizationService);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
