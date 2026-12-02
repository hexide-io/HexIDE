using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Projects;

namespace HexIDE.Tests.LspClient;

/// <summary>
/// A project's <c>Reference=*\A…</c> line names another loaded project in the language-server workspace (#6120). The line
/// is judged before it is matched, since expanding a short name in it would go through a link on the way to a network
/// host. This is the case the check must still allow: a reference to a loaded sibling project, on this computer.
/// </summary>
public sealed class ProjectReferenceWorkspaceTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("hexide-6120-ref-").FullName;

    public void Dispose() => Directory.Delete(dir, true);

    private ProjectDefinition ProjectIn(string folder, string name)
    {
        Directory.CreateDirectory(Path.Combine(dir, folder));
        var project = TestHelpers.CreateProject(name);
        project.AbsolutePath = Path.Combine(dir, folder, name + ".vbp");
        return project;
    }

    private static WorkspaceProjectSnapshot SnapshotOf(string name, params ProjectDefinition[] projects)
    {
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(projects);
        manager.StartupProject.Returns(projects[0]);
        return new ProjectLspWorkspace(() => manager).Projects.Single(context => context.Project.Name == name).Project;
    }

    [Fact]
    public void A_reference_to_a_loaded_sibling_project_names_it()
    {
        var app = ProjectIn("App", "App");
        var lib = ProjectIn("Lib", "Lib");
        app.UnknownPreSectionLines.Add((0, @"Reference=*\A..\Lib\Lib.vbp"));

        SnapshotOf("App", app, lib).References.Should().ContainSingle(reference => reference.IsProject)
            .Which.Name.Should().Be("Lib");
    }

    [Fact]
    public void A_reference_to_no_loaded_project_names_none()
    {
        var app = ProjectIn("App", "App");
        var lib = ProjectIn("Lib", "Lib");
        app.UnknownPreSectionLines.Add((0, @"Reference=*\A..\Other\Other.vbp"));

        SnapshotOf("App", app, lib).References.Should().NotContain(reference => reference.IsProject);
    }
}
