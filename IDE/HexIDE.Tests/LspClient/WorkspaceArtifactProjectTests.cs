using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.LspClient;

public sealed class WorkspaceArtifactProjectTests
{
    [Fact]
    public void GroupProjectReferencesTrackNamesAndMembershipInDeclarationOrder()
    {
        // VB6 SP6's line shape is measured in #4899 / oracle PR #4900.
        var root = Path.Combine(Path.GetTempPath(), "artifact-group");
        var client = new ProjectDefinition(VBProjectType.EXE, "Client")
            { AbsolutePath = Path.Combine(root, "Client", "Client.vbp") };
        var lib = new ProjectDefinition(VBProjectType.OleDll, "Lib")
            { AbsolutePath = Path.Combine(root, "Lib", "Lib.vbp") };
        client.KnownLineKeys.AddRange(["Type", "Reference", "Reference", "Name"]);
        client.AddReference(new VbReference("{00020430-0000-0000-C000-000000000046}", "2.0", 0, null, "First"));
        client.AddReference(new VbReference("{00020430-0000-0000-C000-000000000046}", "2.0", 0, null, "Last"));
        client.UnknownPreSectionLines.AddRange([
            (2, @"Reference=*\A..\Lib\Lib.vbp"),
            (2, @"Reference=*\A..\Outside\Outside.vbp"),
            (2, @"Reference=*\AClient.vbp")
        ]);
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(new[] { client, lib });
        var sut = new ProjectLspWorkspace(() => manager);
        sut.Projects[0].Project.References.Select(r => (r.Name, r.IsProject))
            .Should().Equal(("First", false), ("Lib", true), ("Last", false));
        client.References.Select(r => r.Name).Should().Equal("First", "Last");
        lib.Name = "Renamed";
        sut.Projects[0].Project.References[1].Name.Should().Be("Renamed");
        manager.LoadedProjects.Returns(new[] { client });
        manager.ProjectUnloaded += Raise.Event<Action<ProjectDefinition>>(lib);
        sut.Projects[0].Project.References.Select(r => r.Name).Should().Equal("First", "Last");
        manager.LoadedProjects.Returns(new[] { client, lib });
        manager.ProjectLoaded += Raise.Event<Action<ProjectDefinition>>(lib);
        sut.Projects[0].Project.References[1].Name.Should().Be("Renamed");
        sut.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FormsAndModulesInvalidateOnAddRenameAndRemove(bool form)
    {
        var root = Path.Combine(Path.GetTempPath(), "artifact-membership");
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1")
        {
            AbsolutePath = Path.Combine(root, "Project1.vbp")
        };
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(new[] { project });
        var sut = new ProjectLspWorkspace(() => manager);
        sut.Projects.Should().ContainSingle();
        var changes = 0;
        sut.ProjectChanged += () => changes++;
        if (form)
        {
            var item = new FormDefinition(project, [], "") { AbsolutePath = Path.Combine(root, "Form1.frm") };
            project.AddForm(item);
            sut.Projects[0].Project.Files.Should().ContainSingle(f => f.HostPath == item.AbsolutePath);
            item.AbsolutePath = Path.Combine(root, "Renamed.frm");
            sut.Projects[0].Project.Files[0].ProjectPath.Should().Be("Renamed.frm");
            project.DeleteForm(item);
        }
        else
        {
            var item = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule)
            {
                AbsolutePath = Path.Combine(root, "Module1.bas")
            };
            project.AddModule(item);
            sut.Projects[0].Project.Files.Should().ContainSingle(f => f.HostPath == item.AbsolutePath);
            item.AbsolutePath = Path.Combine(root, "Renamed.bas");
            sut.Projects[0].Project.Files[0].ProjectPath.Should().Be("Renamed.bas");
            project.DeleteModule(item);
        }
        changes.Should().Be(form ? 4 : 3);
        sut.Projects[0].Project.Files.Should().BeEmpty();
        sut.Dispose();
    }

    [Fact]
    public void MembershipRenamesAndReferencesInvalidateTheProjection()
    {
        var root = Path.Combine(Path.GetTempPath(), "artifact-project");
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1")
        {
            AbsolutePath = Path.Combine(root, "Project1.vbp")
        };
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(new[] { project });
        var sut = new ProjectLspWorkspace(() => manager);
        sut.Projects.Should().ContainSingle();
        var changes = 0;
        sut.ProjectChanged += () => changes++;
        var carried = new RelatedDocumentDefinition(project, "probe.c", Path.Combine(root, "probe.c"));
        project.AddRelatedDocument(carried);
        sut.Projects[0].Project.Files.Should().ContainSingle(f => f.HostPath == carried.AbsolutePath);
        carried.AbsolutePath = Path.Combine(root, "renamed.c");
        sut.Projects[0].Project.Files[0].ProjectPath.Should().Be("renamed.c");
        project.DeleteRelatedDocument(carried);
        sut.Projects[0].Project.Files.Should().BeEmpty();
        var reference = new VbReference(Guid.NewGuid().ToString(), "1.2", 0, null, "Library");
        project.AddReference(reference);
        sut.Projects[0].Project.References.Should().ContainSingle(r => r.Name == "Library" && r.Major == 1 && r.Minor == 2);
        project.RemoveReference(reference);
        sut.Projects[0].Project.References.Should().BeEmpty();
        project.SetReferences([reference]);
        sut.Projects[0].Project.References.Should().ContainSingle();
        changes.Should().Be(6);
        sut.Dispose();
    }

    [Fact]
    public void TheProjectionLoadsNoLibraryAndKeepsTheNameTheProjectRecords()
    {
        // Opening a project mustn't load what it references: a reference names a path, and a path on another machine is
        // contacted as it loads, which hands that machine the user's credentials. On Windows, a projection that read the
        // registered OLE Automation library would name it stdole here (#2071's security review).
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1")
        {
            AbsolutePath = Path.Combine(Path.GetTempPath(), "artifact-library", "Project1.vbp")
        };
        project.AddReference(new VbReference("{00020430-0000-0000-C000-000000000046}", "2.0", 0, null, "OLE Automation"));
        project.AddReference(new VbReference(Guid.NewGuid().ToString(), "1.0", 0, @"\\host.invalid\share\remote.tlb", "Remote"));
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(new[] { project });
        var sut = new ProjectLspWorkspace(() => manager);
        sut.Projects[0].Project.References.Select(r => r.Name).Should().Equal("OLE Automation", "Remote");
        sut.Dispose();
    }

    [Fact]
    public void A_project_whose_type_writes_its_file_is_rendered_for_a_server_whoever_opened_it()
    {
        var path = Path.Combine(Path.GetTempPath(), "hexide-projection-" + Guid.NewGuid().ToString("N"), "Probe.vbp");
        var project = new ProjectDefinition(VBProjectType.EXE, "Probe") { AbsolutePath = path, ContributedBy = "rdcore" };
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(new[] { project });
        var sut = new ProjectLspWorkspace(() => manager);

        sut.Projects[0].ProjectText.Should().NotBeNull();
        sut.Dispose();
    }

    [Fact]
    public void A_project_whose_type_does_not_write_its_file_is_never_rendered_for_a_server()
    {
        var path = Path.Combine(Path.GetTempPath(), "hexide-projection-" + Guid.NewGuid().ToString("N"), ".rdproj");
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger") { AbsolutePath = path, Offers = ProjectOffers.Nothing };
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(new[] { project });
        var sut = new ProjectLspWorkspace(() => manager);

        sut.Projects[0].Project.DefinitionPath.Should().Be(path);
        sut.Projects[0].ProjectText.Should().BeNull("its file is its add-in's, in its add-in's format");
        sut.Dispose();
    }

    [AvaloniaFact]
    public async Task ProjectTextTracksUnsavedSettingsAndMembershipWithoutWritingTheProject()
    {
        var path = Path.Combine(Path.GetTempPath(), "hexide-projection-" + Guid.NewGuid().ToString("N"), "Probe.vbp");
        var format = Substitute.For<IProjectFileFormat>();
        format.RenderProject(Arg.Any<ProjectDefinition>(), Arg.Any<string>(), Arg.Any<Func<object, string?>?>(), Arg.Any<bool>())
            .Returns(call =>
            {
                var p = call.Arg<ProjectDefinition>();
                return $"project {p.Name}; description {p.Description}; members {string.Join(", ", p.Modules.Select(m => m.Name))}";
            });
        var project = new ProjectDefinition(VBProjectType.EXE, "Probe") { AbsolutePath = path, Format = format };
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(new[] { project });
        var sut = new ProjectLspWorkspace(() => manager);
        var changes = 0;
        sut.ProjectChanged += () => changes++;
        (await sut.Projects[0].ProjectText!(TestContext.Current.CancellationToken)).Should().Contain("project Probe");
        changes.Should().Be(0, "initial projection must not schedule a duplicate startup import");
        var render = sut.Projects[0].ProjectText!;
        project.Description = "Unsaved description";
        (await render(TestContext.Current.CancellationToken)).Should().Contain("description Unsaved description");
        project.AddModule(new ModuleDefinition(project, "Added", ModuleKind.StandardModule)
            { AbsolutePath = Path.Combine(Path.GetDirectoryName(path)!, "Added.bas") });
        (await render(TestContext.Current.CancellationToken)).Should().Contain("members Added");
        File.Exists(path).Should().BeFalse();
        sut.Dispose();
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    [Fact(Skip = "Type libraries are read only on Windows.", SkipUnless = nameof(OnWindows))]
    public void TheTypeLibraryNamesOleAutomationStdole()
    {
        HexIDE.TypeLibrary.TypeLibReader.ReadName("{00020430-0000-0000-C000-000000000046}", "2.0", null)
            .Should().Be("stdole");
    }

    [Fact(Skip = "Type libraries are read only on Windows.", SkipUnless = nameof(OnWindows))]
    public void ALocalTypeLibraryIsNamedFromItsFile()
    {
        HexIDE.TypeLibrary.TypeLibReader.ReadName("", "0.0", Path.Combine(Environment.SystemDirectory, "stdole2.tlb"))
            .Should().Be("stdole");
    }

    [Theory]
    [InlineData("CondComp=\"DEBUG = 1 : Trace = -2\"", 2)]
    [InlineData("CondComp=\"DEBUG = 70000\"", 0)]
    [InlineData(null, 0)]
    public void CompilationArgumentsAreProjectedAndARefusedLineGivesNone(string? line, int count)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1")
        {
            AbsolutePath = Path.Combine(Path.GetTempPath(), "artifact-arguments", "Project1.vbp")
        };
        if (line is not null) project.UnknownPreSectionLines.Add((0, line));
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(new[] { project });
        var sut = new ProjectLspWorkspace(() => manager);
        var arguments = sut.Projects[0].Project.CompilationArguments!;
        arguments.Should().HaveCount(count);
        if (count > 0)
        {
            arguments["debug"].Should().Be(1);
            arguments["TRACE"].Should().Be(-2);
        }
        sut.Dispose();
    }
}
