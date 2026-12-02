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

    public static bool LinksOnWindows => HexIDE.Tests.Projects.ShortNameReachTests.LinksOnWindows;

    // The line reaches Lib only through a folder link to a share, so the check refuses it. Nothing here holds a "~", so
    // nothing asks that host: the walk reads the link's own target, and matching compares text.
    [Fact(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(LinksOnWindows))]
    public void A_reference_through_a_link_that_leaves_names_no_project()
    {
        Directory.CreateSymbolicLink(Path.Combine(dir, "lnk"), @"\\192.0.2.118\s");
        var app = ProjectIn("App", "App");
        var lib = TestHelpers.CreateProject("Lib");
        lib.AbsolutePath = Path.Combine(dir, "lnk", "Lib", "Lib.vbp");
        app.UnknownPreSectionLines.Add((0, @"Reference=*\A..\lnk\Lib\Lib.vbp"));

        SnapshotOf("App", app, lib).References.Should().NotContain(reference => reference.IsProject);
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
