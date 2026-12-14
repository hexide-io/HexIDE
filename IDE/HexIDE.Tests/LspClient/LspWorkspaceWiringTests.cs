using HexIDE;
using HexIDE.Lsp;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// The language layer's view of "where is the workspace", resolved from the real dependency graph.
///
/// <para>
/// This file exists because of a defect no other test could see. <c>ProjectLspWorkspace</c> closes a
/// dependency cycle — <c>ProjectManager</c> needs an editor service, which builds code editors, which need
/// the language client, which needs the workspace, which needs the project manager. Pure.DI cannot order a
/// cycle and does not refuse one: it emits the singleton field for the back edge <b>unguarded</b>, so
/// whichever participant is built first receives <see langword="null"/>.
/// </para>
///
/// <para>
/// The cost was total. <c>Directory</c> threw on the first document opened, inside
/// <c>CodeEditorViewModel.Initialize</c>, which logs and swallows — so <c>OpenDocumentAsync</c> never
/// completed, no language server ever started, and the IDE ran with no language features at all and no
/// symptom but a line in the log. Every one of the 850-odd tests passed throughout, because every one of
/// them constructed this graph by hand.
/// </para>
///
/// <para>
/// So the assertion here is deliberately weak — it does not care <em>what</em> the answer is, only that
/// asking is safe. The bug was never a wrong directory; it was that the question could not be asked.
/// </para>
/// </summary>
public class LspWorkspaceWiringTests : IdeCompositionTestBase
{
    /// <summary>
    /// The composition as the application builds it: <c>Root</c> first, then the question.
    ///
    /// <para>
    /// The order is not incidental, it is the entire reproduction. Resolving the workspace root on its own
    /// passes even with the defect, because Pure.DI guards the project manager on <em>that</em> path;
    /// resolving <c>LspClient</c> alone passes too. Only building the application's own root reaches the
    /// path where the back edge is read unguarded — which is why a test asking a narrower question would
    /// have gone on being green while the IDE had no language features.
    /// </para>
    /// </summary>
    private DISetup AsTheApplicationBuildsIt()
    {
        var composition = Composition;
        _ = composition.Root;
        return composition;
    }

    [Fact]
    public void ProjectSavesUseTheApplicationsLanguageRegistry()
    {
        var composition = AsTheApplicationBuildsIt();
        var factory = typeof(ProjectService).GetField("lspClient",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(composition.ProjectService);
        var client = factory.Should().BeOfType<Func<ILspClient>>().Which;
        client().Should().BeSameAs(composition.LspClient);
    }

    [Fact]
    public void AskingWhereTheWorkspaceIsDoesNotThrow()
    {
        // Deliberately not asserting an answer — the defect was never a wrong directory, it was that the
        // question could not be asked at all.
        var composition = AsTheApplicationBuildsIt();

        var directory = () => composition.LspWorkspace.Directory;

        directory.Should().NotThrow();
    }

    [Fact]
    public void WithNoProjectOpenThereIsNoWorkspace()
    {
        // The defined answer for "not yet", and what a lazily started server is told if it asks before the
        // user has opened anything. Null, not a guess at the IDE's own working directory — a server rooted
        // at wherever HexIDE happened to be launched from would index the wrong tree entirely.
        var composition = AsTheApplicationBuildsIt();

        composition.LspWorkspace.Directory.Should().BeNull();
    }

    // ── One folder per loaded project (#261) ──────────────────────────────────────────────────────

    private static ProjectDefinition ProjectIn(string directory, string name)
    {
        var project = TestHelpers.CreateProject(name);
        project.AbsolutePath = Path.Combine(directory, name + ".vbp");
        return project;
    }

    private static ProjectLspWorkspace WorkspaceOver(params ProjectDefinition[] projects)
    {
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(projects);
        manager.StartupProject.Returns(projects.FirstOrDefault());
        return new ProjectLspWorkspace(() => manager);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnsavedProjectHasNoRootAndQueryingDoesNotChooseAFolder(bool folders)
    {
        var project = TestHelpers.CreateProject("Project1");
        var workspace = WorkspaceOver(project);

        if (folders) workspace.Folders.Should().BeEmpty();
        else workspace.Directory.Should().BeNull();
        project.WorkingDirectory.Should().BeNullOrEmpty();
    }

    [Fact]
    public void EachLoadedProjectContributesItsOwnFolder()
    {
        var one = Path.Combine(Path.GetTempPath(), "hexide-a");
        var two = Path.Combine(Path.GetTempPath(), "hexide-b");

        var folders = WorkspaceOver(ProjectIn(one, "Orders"), ProjectIn(two, "Shared")).Folders;

        folders.Select(f => f.Name).Should().BeEquivalentTo(["Orders", "Shared"]);
        folders.Select(f => f.Directory).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void TwoProjectsInOneDirectoryCollapseToOneFolder()
    {
        // A server should not index the same tree twice because a group happens to keep two projects
        // side by side, which is an ordinary layout rather than an odd one.
        var shared = Path.Combine(Path.GetTempPath(), "hexide-shared");

        var folders = WorkspaceOver(ProjectIn(shared, "Client"), ProjectIn(shared, "Server")).Folders;

        folders.Should().HaveCount(1);
    }

    // A member's folder can become a link to another computer after its project loads. The workspace's folders are worked out
    // as a language server starts, and resolving and testing each member there reached the host through the link: measured
    // for #6908 with a SYN to port 445 as the first code window opened, and the thread blocked in TryExpandShortFileName
    // under get_Folders. The stand-in is #6906's: a link to C:\ whose C:\PROGRA~1 the walk can't read. Through it, main
    // finds the file and adds its folder to the workspace.
    [Fact(Skip = @"Needs symbolic links on Windows, C:\PROGRA~1 as a short name, and a file in it",
        SkipUnless = nameof(CanStandInWithAFile))]
    public void AMemberThroughALinkOffThisComputerAddsNoFolder()
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "hexide-6908-" + Guid.NewGuid().ToString("N")));
        var app = Path.Combine(root, "App");
        Directory.CreateDirectory(app);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(root, "L"), @"C:\");
            var file = Path.GetFileName(Directory.EnumerateFiles(@"C:\PROGRA~1").First());
            var project = ProjectIn(app, "Client");
            project.AddModule(new ModuleDefinition(project, "Linked", ModuleKind.StandardModule)
            {
                AbsolutePath = Path.Combine(root, @"L\PROGRA~1", file)
            });
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(@"C:\PROGRA~1", StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributesOf(path);
            var workspace = WorkspaceOver(project);

            workspace.Folders.Select(f => f.Directory).Should().Equal([app],
                "the member leads off this computer, so it is neither resolved nor tested");
            workspace.Dispose();
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
            Directory.Delete(root, recursive: true);
        }
    }

    public static bool CanStandInWithAFile => HexIDE.Tests.ViewModels.DocumentSessionTests.CanStandInWithAFile;

    [Theory]
    [InlineData(ModuleKind.StandardModule)]
    [InlineData(ModuleKind.ClassModule)]
    [InlineData(ModuleKind.UserControl)]
    public void ExistingOutsideSourcesAddOneFolderAndRemovalDropsIt(ModuleKind kind)
    {
        var root = Path.Combine(Path.GetTempPath(), "hexide-outside-" + Guid.NewGuid().ToString("N"));
        var app = Path.Combine(root, "App");
        var shared = Path.Combine(root, "Shared");
        Directory.CreateDirectory(app);
        Directory.CreateDirectory(shared);
        try
        {
            var project = ProjectIn(app, "Client");
            var source = Path.Combine(shared, "Source.bas");
            File.WriteAllText(source, "");
            var item = new ModuleDefinition(project, "Source", kind) { AbsolutePath = source };
            project.AddModule(item);
            project.AddModule(new ModuleDefinition(project, "Missing", kind)
            {
                AbsolutePath = Path.Combine(root, "Missing", "Absent.bas")
            });
            File.WriteAllText(Path.Combine(app, "Local.bas"), "");
            project.AddModule(new ModuleDefinition(project, "Local", kind)
            {
                AbsolutePath = Path.Combine(app, "Local.bas")
            });
            var workspace = WorkspaceOver(project);
            workspace.Folders.Select(f => f.Directory).Should().Equal(app, shared);
            workspace.Projects.Should().ContainSingle("outside folders do not create projects");
            project.DeleteModule(item);
            workspace.Folders.Select(f => f.Directory).Should().Equal(app);
            workspace.Dispose();
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void OutsideFormsShareADeduplicatedFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "hexide-forms-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var project = ProjectIn(Path.Combine(root, "App"), "Client");
            var source = Path.Combine(root, "Shared.frm");
            File.WriteAllText(source, "");
            project.AddForm(new FormDefinition(project, [], "") { AbsolutePath = source });
            project.AddForm(new FormDefinition(project, [], "") { AbsolutePath = source });
            var workspace = WorkspaceOver(project);
            workspace.Folders.Select(f => f.Directory).Should().Equal(Path.Combine(root, "App"), root);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void WithNothingLoadedThereAreNoFolders()
    {
        // Empty, not null: "no folders" is a state the caller turns into the null the wire wants, and it
        // must not have to distinguish an empty list from a missing one.
        WorkspaceOver().Folders.Should().BeEmpty();
    }

    [Fact]
    public void TheStartupProjectStillAnswersDirectory()
    {
        // The single root stays, and is still the startup project's. clangd never parses workspaceFolders
        // at all, so this is that server's only channel — measured, not assumed.
        var one = Path.Combine(Path.GetTempPath(), "hexide-a");

        WorkspaceOver(ProjectIn(one, "Orders")).Directory.Should().NotBeNullOrWhiteSpace();
    }
}
