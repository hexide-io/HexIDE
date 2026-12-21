using HexIDE.Debugging;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Running;

namespace HexIDE.IDE;

/// <summary>A project runner whose engine is the interpreter, as DI builds one, from the arguments a test already has.</summary>
internal static class TestRunners
{
    public static ProjectRunnerService WithInterpreter(IEventBus eventBus, IWindowManager windowManager, IProjectManager projectManager,
        ILocalizationService localization, IDebugGate debugController, IBreakpointService breakpointService,
        WatchService watchService, RunScope runScope, ExternalDebugService? externalDebugger = null,
        ArchiveProjectService? archives = null, DebugLaunchService? debugLaunches = null, IRunChoiceStore? runChoices = null,
        IStatusBarService? statusBar = null) =>
        new(eventBus, projectManager, localization, debugController, breakpointService, watchService, runScope,
            new InterpreterRunEngine(Services(new ProgramHost(windowManager, localization),
                // The IDE always gives the engine its real window-maker (#5616), even where a test substitutes the rest.
                windows: windowManager as WindowManager ?? new WindowManager(localization)), debugController), null, null, externalDebugger, archives, debugLaunches,
            runChoices, statusBar);

    /// <summary>
    /// A project runner around <paramref name="engine"/>, for a test about what the runner decides rather than what a program
    /// does. It takes Core's debugger contract, so such a test names nothing of the interpreter's (#3663).
    /// </summary>
    public static ProjectRunnerService WithEngine(IRunEngine engine, IEventBus eventBus, IProjectManager projectManager,
        ILocalizationService localization, IDebugController debugController, IBreakpointService breakpointService,
        WatchService watchService, RunScope runScope, ExternalDebugService? externalDebugger = null,
        ArchiveProjectService? archives = null, DebugLaunchService? debugLaunches = null, IRunChoiceStore? runChoices = null,
        IStatusBarService? statusBar = null, CodeTrust? trust = null, RunnerQuestion? runnerQuestion = null) =>
        new(eventBus, projectManager, localization, debugController, breakpointService, watchService, runScope, engine,
            null, null, externalDebugger, archives, debugLaunches, runChoices, statusBar, trust, runnerQuestion);

    /// <summary>What an engine a test makes directly is given (#5616), with the IDE's setting read from <paramref name="settings"/>.</summary>
    public static RunEngineServices Services(IProgramHost host, ISettingsService? settings = null,
        IProgramDialogWindows? windows = null) =>
        new(host, windows ?? Substitute.For<IProgramDialogWindows>(), () => settings?.RDCoreWin64OnlySetOnWindows ?? false,
            () => Static.SingleView);
}
