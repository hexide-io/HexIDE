using HexIDE.Lsp;
using HexIDE.Projects;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// The composition hands each part that tells a language server anything the pieces of #7484: the registry the reach, the
/// artefacts and the trial the told workspace, and the factory both and the test for HexIDE's own server. A unit test of
/// each piece passes with any of these lines lost, so this is what notices.
/// </summary>
public sealed class ServerReachCompositionTests : CompositionTestBase
{
    [AvaloniaFact]
    public void Every_part_that_tells_a_server_anything_is_given_the_reach_or_the_told_workspace()
    {
        var registry = (LspClientRegistry)Composition.LspClient;
        var told = Composition.ReachWorkspace;

        registry.Reach.Should().BeSameAs(Composition.LanguageServerReach);
        registry.Artifacts.Should().BeOfType<WorkspaceArtifactService>().Which.Workspace.Should().BeSameAs(told);
        Composition.LanguageServerRegistrations.ExternalWorkspace.Should().BeSameAs(told);
        Composition.LanguageServerRegistrations.Workspace.Should().BeSameAs(Composition.LspWorkspace);
        Composition.LanguageServerTrial.Factory.Workspace.Should().BeSameAs(told);
        told.Folders.Should().BeEmpty("nothing is loaded, so this only shows the told workspace answers");
    }

    // The located server with HexIDE's own arguments, through the composition's own locator: the one check that the test for
    // HexIDE's own server matches the entry the provider registers, in the build that runs it.
    [AvaloniaFact]
    public void The_bundled_server_the_provider_registers_is_HexIDEs_own_and_a_reused_name_is_not()
    {
        var registrations = Composition.LanguageServerRegistrations;
        var provided = HexIDE.Desktop.BasicProviderComposition.LanguageServers()
            .Should().ContainSingle("the test build carries the bundled server").Subject;

        registrations.IsOwnServer.Should().NotBeNull();
        registrations.IsOwnServer!(provided).Should().BeTrue();
        registrations.Create([provided]).Single().OwnServer.Should().BeTrue();
        provided.Command = provided.Command + ".elsewhere";
        registrations.IsOwnServer(provided).Should().BeFalse();
        registrations.Create([provided]).Single().OwnServer.Should().BeFalse();
    }
}
