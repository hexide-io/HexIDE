using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.Making;

namespace HexIDE.Tests.Projects;

/// <summary>
/// The Basic provider's maker and toolchains for VB6's projects, registered as the composition registers them (#5621, #6812).
/// A <see cref="ProjectService"/> a test makes has VB6's type and no maker, so Make refuses until one is registered.
/// </summary>
internal static class TestMakers
{
    /// <summary>The provider's identity, as HexIDE.Desktop composes it, which its grant names.</summary>
    internal static AddinOrigin BasicProvider { get; } = new(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true };

    /// <summary>
    /// Registers the provider's maker on <paramref name="service"/>, finding the standalone runner under
    /// <paramref name="runtimeDirectory"/>, then its toolchains: HexIDE's runner over that maker, and
    /// <paramref name="toolchain"/> second, as VB6's, where a test gives one.
    /// </summary>
    internal static ProjectService WithMaker(this ProjectService service, string runtimeDirectory, IProjectToolchain? toolchain = null)
    {
        Register(service.Makers, service.Toolchains, runtimeDirectory, toolchain);
        return service;
    }

    /// <summary>A registry of project types holding VB6's alone, with the provider's maker and toolchains for it.</summary>
    internal static ContributedProjects Vb6WithMaker(string runtimeDirectory, IProjectToolchain? toolchain = null)
    {
        var types = HexIDE.Tests.Infrastructure.Vb6Types.Alone();
        Register(types.Makers, types.Toolchains, runtimeDirectory, toolchain);
        return types;
    }

    /// <summary>
    /// A stand-in for VB6's compiler, as a substitute: installed, able to start what it made, and captioned as VB6's is, so
    /// registering it passes the provider's grant. What it builds is the test's to say.
    /// </summary>
    internal static IProjectToolchain InstalledCompiler()
    {
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns(Vb6Toolchain.ToolchainId);
        toolchain.CaptionKey.Returns(Vb6Toolchain.Caption);
        toolchain.Availability.Returns(ToolchainAvailability.Installed);
        toolchain.CanStartWhatItMade.Returns(true);
        return toolchain;
    }

    /// <summary>Builds every project from its own file, as a project with nothing unsaved is built (#749).</summary>
    internal static IVb6BuildSources OwnFiles { get; } = new OwnFileSources();

    private sealed class OwnFileSources : IVb6BuildSources
    {
        public Task<Vb6BuildSource?> PrepareVb6BuildAsync(HexIDE.Runtime.ProjectElements.ProjectDefinition project, string program,
            Func<string, Task<bool>> buildSavedFiles, Action<string, bool> refused) =>
            Task.FromResult<Vb6BuildSource?>(Vb6BuildSource.ProjectsOwn(project.AbsolutePath!));

        public Task TakeBuiltProjectFileAsync(HexIDE.Runtime.ProjectElements.ProjectDefinition project, Vb6BuildSource source) =>
            Task.CompletedTask;
    }

    private static void Register(ProjectMakers makers, ProjectToolchains toolchains, string runtimeDirectory, IProjectToolchain? toolchain)
    {
        var maker = new Vb6ProjectMaker { RuntimeDirectory = runtimeDirectory };
        makers.Register(maker, Vb6ProjectMaker.Vb6ProjectTypeId, BasicProvider);
        // The provider registered VB6's type, so its toolchains are offered for it, in the provider's order.
        toolchains.Register(new RunnerToolchain(maker), Vb6ProjectMaker.Vb6ProjectTypeId, BasicProvider, BasicProvider.Id);
        if (toolchain is not null)
            toolchains.Register(toolchain, Vb6ProjectMaker.Vb6ProjectTypeId, BasicProvider, BasicProvider.Id);
    }
}
