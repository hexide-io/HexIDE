using Avalonia;
using AwesomeAssertions.Execution;
using HexIDE.Desktop;
using HexIDE.Lsp;
using HexIDE.Profiles;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests;

public class AppOrderCompositionTests : IdeCompositionTestBase
{
    private IDisposable? fileWatcher;
    private IDisposable? provider;

    private void RegisterProviderAfterStartupRoots()
    {
        // TestApp gives other tests scale rules. Here the provider must be free to register its own.
        ((TestApp)Application.Current!).ProviderPositions!.Dispose();

        ResolveStartupRoots();
        provider = BasicProviderComposition.Register(Composition.HexIdeHost);
    }

    private void ResolveStartupRoots()
    {
        // Match IdeStartupCompositionTests through FileWatcherService, leaving the client unstarted.
        Composition.ThemeService.Should().NotBeNull();
        Composition.SettingsService.Should().NotBeNull();
        Composition.KeymapService.Should().NotBeNull();
        Composition.LocalizationService.Should().NotBeNull();
        Composition.Root.Should().NotBeNull();
        Composition.LanguageServerMessages.Should().NotBeNull();
        Composition.LspClient.Should().NotBeNull();
        fileWatcher = Composition.FileWatcherService;
        fileWatcher.Should().NotBeNull();
    }

    [AvaloniaFact]
    public void TheRunnerCanRunTheStartupProjectAfterProviderRegistration()
    {
        RegisterProviderAfterStartupRoots();
        Composition.ProjectManager.StartupProject = new ProjectDefinition(VBProjectType.EXE, "Project1");

        Composition.ProjectRunnerService.CanRunStartupProject.Should().BeTrue(
            "the runner's forwarder should reach the engine registered by the provider");
    }

    [AvaloniaFact]
    public void TheProjectTypeAndProfileOfferingsAreAvailableAfterProviderRegistration()
    {
        var previousProfile = Static.Profile;
        Static.Profile = new ProfileResolver(Path.GetTempPath(), Path.GetTempPath()).Resolve("vb6");
        try
        {
            RegisterProviderAfterStartupRoots();

            using var assertions = new AssertionScope();
            Composition.ContributedProjects.Types.Should().ContainSingle(type => type.AddinId == Vb6ProjectType.Id);
            Composition.Root.Profile.AvailableProjectTypes.Should().Contain(Vb6ProjectType.StandardExe);
        }
        finally { Static.Profile = previousProfile; }
    }

    [AvaloniaFact]
    public void LanguageServersListsTheBundledServerAfterProviderRegistration()
    {
        RegisterProviderAfterStartupRoots();

        Composition.LanguageServersToolViewModel.Groups.SelectMany(group => group.Rows)
            .Should().ContainSingle(row => row.Id == LanguageServerDefaults.BundledVb6Id,
                "the test build carries the bundled server");
    }

    public override async ValueTask DisposeAsync()
    {
        Composition.AddinLoader.Dispose();
        fileWatcher?.Dispose();
        provider?.Dispose();
        await base.DisposeAsync();
    }
}
