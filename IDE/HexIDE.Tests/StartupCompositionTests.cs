namespace HexIDE.Tests;

public class StartupCompositionTests : CompositionTestBase
{
    // The composition gives the factory the grants' reserved ids, so the configuration's VB6 server is marked as the one
    // HexIDE bundles (#6215). Lose that and every unit test still passes, while a user's own VB6 server stops displacing it.
    [AvaloniaFact]
    public void TheComposedRouterMarksTheBundledServerByTheGrantsId()
    {
        var router = (HexIDE.Lsp.LspClientRegistry)Composition.LspClient;
        var entries = (IReadOnlyList<HexIDE.Lsp.LspClientRegistry.Entry>)typeof(HexIDE.Lsp.LspClientRegistry).GetField("_entries",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(router)!;
        var registrations = entries.Select(entry => entry.Registration).ToList();

        var bundled = registrations.Should().ContainSingle(r => r.Id == HexIDE.Lsp.LanguageServerDefaults.BundledVb6Id,
            "the test build carries the bundled server").Subject;
        bundled.Bundled.Should().BeTrue();
        registrations.Where(r => r.Bundled).Should().ContainSingle();
        // Registered by the provider now, not contributed as a default (#6215): its owner is the provider's, and its AI Chat
        // tools policy is the one the default route gave the same entry, an add-in id gaining it nothing and losing it nothing.
        bundled.AddinId.Should().Be(HexIDE.Addins.RegistrationGrants.BasicProvider);
        bundled.Origin.Should().Be("HexIDE.Basic");
        var asDefault = new HexIDE.Lsp.LanguageServerRegistrationFactory(
                Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance)
            .Create(HexIDE.Lsp.LanguageServerDefaults.For(
                new HexIDE.Lsp.LspServerLocator(Microsoft.Extensions.Logging.Abstractions.NullLogger<HexIDE.Lsp.LspServerLocator>.Instance),
                Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)).Single();
        bundled.ChatTools.Should().Be(asDefault.ChatTools).And.Be(HexIDE.Lsp.ServerChatToolsPolicy.Hints);
    }

    [AvaloniaFact]
    public void ErrorTrappingReachesTheRunnerInitiallyAndWhenSettingsChange()
    {
        var settings = Composition.SettingsService;
        var saved = settings.ErrorTrapping;
        try
        {
            settings.ErrorTrapping = HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnUnhandledErrors;
            _ = Composition.Root;
            Composition.ProjectRunnerService.ErrorTrapping.Should().Be(settings.ErrorTrapping);
            settings.ErrorTrapping = HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnAllErrors;
            Composition.ProjectRunnerService.ErrorTrapping.Should().Be(settings.ErrorTrapping);
            // The engine's own debugger, which the IDE's controller forwards to (#5616).
            ((HexIDE.Runtime.Debugging.IDebugGate)Engine!.Debugger).ErrorTrapping.Should().Be(settings.ErrorTrapping);
        }
        finally { settings.ErrorTrapping = saved; }
    }
}

/// <summary>
/// Composes the IDE alone, as the app does when it resolves the initial roots, before the startup hook registers the
/// provider.
/// </summary>
public class IdeStartupCompositionTests : IdeCompositionTestBase
{
    [AvaloniaFact]
    public void DesignerFactoryUsesRuntimeConstructorAndSharedToolbox()
    {
        _ = Composition.Root;
        var factory = typeof(EditorService).GetField("formEditViewModelFactory",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(Composition.EditorService).Should().BeOfType<Func<HexIDE.VisualDesigner.FormEditViewModel>>().Subject;

        using var first = factory();
        using var second = factory();
        first.Should().NotBeSameAs(second);
        first.ToolsBoxToolViewModel.Should().BeSameAs(Composition.ToolBoxViewModel);
        second.ToolsBoxToolViewModel.Should().BeSameAs(Composition.ToolBoxViewModel);
        first.UndoStack.Should().NotBeNull();
        second.UndoStack.Should().NotBeNull();
    }

    [AvaloniaFact]
    public void TheRunnerSharesTheArchiveSingleton()
    {
        // The runner refuses to start while an archive document is focused, so it must hold the archive service the
        // rest of the IDE uses. Under Pure.DI 2.5.7 it got null when the root was resolved first, as App does: the
        // generated code read the archive singleton's field without creating it (#4213; fixed upstream in
        // DevTeam/Pure.DI 392efa0e0, after 2.5.7).
        _ = Composition.Root;
        var runner = Composition.ProjectRunnerService.Should().BeOfType<ProjectRunnerService>().Subject;
        typeof(ProjectRunnerService).GetField("archives",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(runner).Should().BeSameAs(Composition.ArchiveProjects);
    }

    [AvaloniaFact]
    public void ResolvesEveryStartupRootInApplicationOrder()
    {
        // Keep the order in App.OnFrameworkInitializationCompleted: a different first root can hide a cycle.
        Composition.ThemeService.Should().NotBeNull();
        Composition.SettingsService.Should().NotBeNull();
        Composition.KeymapService.Should().NotBeNull();
        Composition.LocalizationService.Should().NotBeNull();
        Composition.Root.Should().NotBeNull();
        Composition.LanguageServerMessages.Should().NotBeNull();
        Composition.LspClient.Should().NotBeNull();
        try
        {
            Composition.FileWatcherService.Should().NotBeNull();
            Composition.Recovery.Should().NotBeNull();
            Composition.WindowStateService.Should().NotBeNull();

            // DesktopStartupHook also resolves the add-in host and, in Debug, the server context.
            Composition.AddinLoader.Should().NotBeNull();
            Composition.HexIdeHost.Should().NotBeNull();
            Composition.ContributedProjects.Should().NotBeNull();
            Composition.ProjectManager.Should().NotBeNull();
            Composition.DocumentDockService.Should().NotBeNull();
            Composition.EditorService.Should().NotBeNull();
            Composition.ProjectRunnerService.Should().NotBeNull();
            Composition.ProjectService.Should().NotBeNull();
            Composition.EventBus.Should().NotBeNull();
            Composition.BookmarkService.Should().NotBeNull();
            Composition.BreakpointService.Should().NotBeNull();
            Composition.DebugController.Should().NotBeNull();
            Composition.ToolBoxViewModel.Should().NotBeNull();
            Composition.ProfileService.Should().NotBeNull();
            Composition.AddinProjectTemplateService.Should().NotBeNull();
            Composition.LanguageSwitchService.Should().NotBeNull();
            Composition.Capture.Should().NotBeNull();
            Composition.Pseudonyms.Should().NotBeNull();
            Composition.ArchiveProjects.Should().NotBeNull();
        }
        finally
        {
            Composition.AddinLoader.Dispose();
            Composition.FileWatcherService.Dispose();
        }
    }
}
