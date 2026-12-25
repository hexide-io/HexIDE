using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Runtime.Making;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

// Dialog and stop behaviour measured in #5190; see docs/vb6-fidelity-oracle/make-project-group.md.
public class MakeProjectGroupTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-group-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IEventBus events = Substitute.For<IEventBus>();
    private readonly IProjectManager manager = Substitute.For<IProjectManager>();
    private readonly IProjectToolchain toolchain = TestMakers.InstalledCompiler();
    private readonly ProjectDefinition[] projects;
    private readonly ProjectService service;

    public MakeProjectGroupTests()
    {
        projects = Enumerable.Range(1, 2).Select(i =>
        {
            var folder = Directory.CreateDirectory(Path.Join(root, "P" + i)).FullName;
            var project = new ProjectDefinition(VBProjectType.EXE, "P" + i) { AbsolutePath = Path.Join(folder, "P" + i + ".vbp") };
            File.WriteAllText(project.AbsolutePath, "original project");
            project.UnknownPreSectionLines.Add((0, $"ExeName32=\"Made{i}.exe\""));
            var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule)
                { AbsolutePath = Path.Join(folder, "Module1.bas") };
            module.UpdateCode("Sub Main()\nEnd Sub");
            project.AddModule(module);
            File.WriteAllText(module.AbsolutePath, "original module");
            return project;
        }).ToArray();
        projects[1].UnknownPreSectionLines.Add((1, "Path32=\"out\""));
        Directory.CreateDirectory(Path.Join(root, "P2", "out"));
        manager.LoadedProjects.Returns(projects);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns("message {0}");
        localization.GetString("Str.MakeProject.NoProgram").Returns("{0} has no program. Choose “{1}”.");
        localization.GetString("Str.MakeProject.NoProgramWithoutToolchain").Returns("{0} has no program. Nothing was made.");
        localization.GetString("Str.MakeProject.ProgramIsArchive").Returns("{0} would be its own archive.");
        localization.GetString("Str.Menu.File").Returns("_File");
        localization.GetString("Str.Menu.File.MakeWith").Returns("Make Wit_h");
        localization.GetString("Str.Menu.File.MakeWith.Bitness").Returns("{0} ({1})");
        localization.GetString("Str.Menu.File.MakeWith.Bits32").Returns("32-bit");
        localization.GetString(HexIDE.Runtime.Making.Vb6Toolchain.Caption).Returns("Compiler");
        service = new ProjectService(() => throw new InvalidOperationException(), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            Substitute.For<IUserSidecarService>(), new FileBaselineStore(), localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
        service.WithMaker(root, toolchain);
        var standalone = Directory.CreateDirectory(Path.Join(root, "standalone")).FullName;
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(true);
    }

    [Vb6Format]
    [Fact]
    public async Task Default_options_build_both_at_the_shared_paths_without_a_picker_or_saving_sources()
    {
        events.When(e => e.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>())).Do(_ =>
            projects[0].Modules[0].UpdateCode("Sub Main()\n' unsaved editor text\nEnd Sub"));

        await service.MakeProjectGroup();

        ProjectOutputPath.OutputExePath(projects[0]).Should().Be(Path.Join(root, "P1", "Made1.exe"));
        ProjectOutputPath.OutputExePath(projects[1]).Should().Be(Path.Join(root, "P2", "out", "Made2.exe"));
        foreach (var project in projects)
        {
            var output = ProjectOutputPath.OutputExePath(project);
            File.ReadAllText(output).Should().Be("runner");
            using var archive = ZipFile.OpenRead(Path.ChangeExtension(output, "dll"));
            archive.Entries.Should().Contain(e => e.Name.EndsWith(".vbp", StringComparison.Ordinal));
            var moduleEntry = archive.Entries.Single(e => e.Name == "Module1.bas");
            using var reader = new StreamReader(moduleEntry.Open());
            if (project == projects[0])
                reader.ReadToEnd().Should().Contain("unsaved editor text");
            File.ReadAllText(project.AbsolutePath!).Should().Be("original project");
            File.ReadAllText(project.Modules[0].AbsolutePath!).Should().Be("original module");
        }
        events.Received().Publish(Arg.Any<ApplyAllUnsavedChangesEvent>());
        await windows.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!);
    }

    // VB6 output naming measured in #6647 and oracle PR #6650.
    // The ActiveX EXE and control extensions were measured in oracle PR #6802
    // (docs/vb6-fidelity-oracle/where-make-puts-its-output.md).
    [Theory]
    [InlineData(VBProjectType.EXE, null, "Q.exe")]
    [InlineData(VBProjectType.OleExe, null, "Q.exe")]
    [InlineData(VBProjectType.OleDll, null, "Q.dll")]
    [InlineData(VBProjectType.Control, null, "Q.ocx")]
    [InlineData(VBProjectType.EXE, "Made.exe", "Made.exe")]
    [InlineData(VBProjectType.OleDll, "Made.custom", "Made.custom")]
    public void Output_path_uses_ExeName32_or_the_project_files_name(VBProjectType type, string? exeName32, string expected)
    {
        var project = new ProjectDefinition(type, "Pnm") { AbsolutePath = Path.Join(root, "Q.vbp") };
        if (exeName32 is not null)
            project.UnknownPreSectionLines.Add((0, $"ExeName32=\"{exeName32}\""));

        ProjectOutputPath.OutputExePath(project).Should().Be(Path.Join(root, expected));
    }

    [Vb6Format]
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task A_library_is_reported_without_writing_it_and_the_next_project_is_made(bool useDefaults, bool installed)
    {
        toolchain.Availability.Returns(installed ? ToolchainAvailability.Installed : ToolchainAvailability.NotInstalled);
        projects[0].ProjectType = VBProjectType.OleDll;
        projects[0].UnknownPreSectionLines.Clear();
        var library = Path.Join(root, "P1", "P1.dll");
        File.WriteAllText(library, "native library");
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            ((MakeProjectGroupViewModel)call.Arg<IDialog>()).UseDefaultBuildOptions = useDefaults;
            return true;
        });
        var program = ProjectOutputPath.OutputExePath(projects[1]);
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Path.GetDirectoryName(library))
            .Returns(Path.ChangeExtension(library, "exe"));
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Path.GetDirectoryName(projects[1].AbsolutePath))
            .Returns(program);
        MakeOutcomes.Make? refused = null;
        windows.MessageBox(Arg.Any<string>(), icon: MessageBoxIcon.Information).Returns(_ =>
        {
            refused = MakeOutcomes.Latest;
            return MessageBoxResult.Ok;
        });

        await service.MakeProjectGroup();

        var expected = installed ? "P1 has no program. Choose “File > Make With > Compiler (32-bit)”." : "P1 has no program. Nothing was made.";
        await windows.Received(1).MessageBox(expected, icon: MessageBoxIcon.Information);
        refused.Should().NotBeNull();
        var outcome = await refused!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        outcome.ProgramPath.Should().BeNull();
        outcome.WhyNot.Should().Contain("P1 builds a library or component");
        File.ReadAllText(library).Should().Be("native library");
        Directory.GetFiles(Path.GetDirectoryName(library)!).Should()
            .BeEquivalentTo([projects[0].AbsolutePath, projects[0].Modules[0].AbsolutePath, library]);
        File.ReadAllText(program).Should().Be("runner");
        await windows.Received(useDefaults ? 0 : 1).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(),
            Path.GetDirectoryName(projects[1].AbsolutePath));
        await windows.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(),
            Path.GetDirectoryName(projects[0].AbsolutePath));
    }

    [Vb6Format]
    [Fact]
    public async Task Default_options_use_the_project_files_name_for_both_program_and_archive()
    {
        projects[0].Name = "Pnm";
        projects[0].UnknownPreSectionLines.Clear();

        await service.MakeProjectGroup();

        File.ReadAllText(Path.Join(root, "P1", "P1.exe")).Should().Be("runner");
        using var archive = ZipFile.OpenRead(Path.Join(root, "P1", "P1.dll"));
        archive.GetEntry("P1.vbp").Should().NotBeNull();
        File.Exists(Path.Join(root, "P1", "Pnm.exe")).Should().BeFalse();
    }

    [Vb6Format]
    [Fact]
    public async Task Nondefault_options_ask_for_each_project_in_order_in_its_folder()
    {
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            ((MakeProjectGroupViewModel)call.Arg<IDialog>()).UseDefaultBuildOptions = false;
            return true;
        });
        var asked = 0;
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string>()).Returns(call =>
        {
            var project = projects[asked++];
            call.ArgAt<string>(1).Should().Be(Path.GetDirectoryName(project.AbsolutePath));
            call.ArgAt<FilePickerSaveOptions>(0).SuggestedFileName.Should().StartWith(project.Name);
            return Path.Join(root, project.Name + ".exe");
        });

        await service.MakeProjectGroup();

        asked.Should().Be(2);
        File.Exists(Path.Join(root, "P1.exe")).Should().BeTrue();
        File.Exists(Path.Join(root, "P2.exe")).Should().BeTrue();
    }

    [Vb6Format]
    [Fact]
    public async Task Cancel_on_the_first_picker_stops_without_writing_any_output()
    {
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            ((MakeProjectGroupViewModel)call.Arg<IDialog>()).UseDefaultBuildOptions = false;
            return true;
        });
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string>()).Returns((string?)null);

        await service.MakeProjectGroup();

        await windows.Received(1).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Path.GetDirectoryName(projects[0].AbsolutePath));
        events.Received(1).Publish(Arg.Any<ApplyAllUnsavedChangesEvent>());
        Directory.GetFiles(root, "*.dll", SearchOption.AllDirectories).Should().BeEmpty();
        File.Exists(ProjectOutputPath.OutputExePath(projects[1])).Should().BeFalse();
    }

    [Vb6Format]
    [Fact]
    public async Task Deselecting_a_project_leaves_it_out()
    {
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            var dialog = (MakeProjectGroupViewModel)call.Arg<IDialog>();
            dialog.SelectedProjects.Remove(dialog.Projects[0]);
            return true;
        });

        await service.MakeProjectGroup();

        File.Exists(ProjectOutputPath.OutputExePath(projects[0])).Should().BeFalse();
        File.Exists(ProjectOutputPath.OutputExePath(projects[1])).Should().BeTrue();
    }

    // A maker is offered only for its own type (#5621), so a project nothing loaded makes isn't in the group's list.
    [Vb6Format]
    [Fact]
    public async Task A_project_whose_type_has_no_maker_is_not_offered()
    {
        projects[0].ContributedBy = "acme.project";
        IReadOnlyList<ProjectDefinition>? offered = null;
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            offered = [.. ((MakeProjectGroupViewModel)call.Arg<IDialog>()).Projects.Select(item => item.Project)];
            return true;
        });

        await service.MakeProjectGroup();

        offered.Should().Equal(projects[1]);
        File.Exists(ProjectOutputPath.OutputExePath(projects[1])).Should().BeTrue();
    }

    [Fact]
    public async Task Failure_stops_the_group_and_is_reported_once()
    {
        events.When(e => e.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>())).Do(_ => throw new IOException("failed"));

        await service.MakeProjectGroup();

        events.Received(1).Publish(Arg.Any<ApplyAllUnsavedChangesEvent>());
        await windows.Received(1).MessageBox("message failed", icon: MessageBoxIcon.Error);
        File.Exists(ProjectOutputPath.OutputExePath(projects[1])).Should().BeFalse();
    }

    [Vb6Format]
    [Fact]
    public async Task Unsaved_project_uses_the_picker_even_with_default_options()
    {
        projects[0].AbsolutePath = null;
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), null).Returns(Path.Join(root, "Unsaved.exe"));

        await service.MakeProjectGroup();

        await windows.Received(1).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), null);
        File.Exists(Path.Join(root, "Unsaved.exe")).Should().BeTrue();
        projects[0].AbsolutePath.Should().BeNull();
        File.Exists(ProjectOutputPath.OutputExePath(projects[1])).Should().BeTrue();
    }

    [Vb6Format]
    [Fact]
    public async Task Default_options_ask_about_an_archive_already_there_and_stop_if_declined()
    {
        var archive = Path.ChangeExtension(ProjectOutputPath.OutputExePath(projects[0]), "dll");
        File.WriteAllText(archive, "existing archive");
        ProgramPlacesViewModel? question = null;
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call => (question = call.Arg<IDialog>() as ProgramPlacesViewModel) is null);

        await service.MakeProjectGroup();

        // In the group's one question, before its first build.
        question.Should().NotBeNull();
        question!.Sections.Should().ContainSingle().Which.Paths.Should().Equal(archive);
        File.ReadAllText(archive).Should().Be("existing archive");
        File.Exists(ProjectOutputPath.OutputExePath(projects[1])).Should().BeFalse();
    }

    [Vb6Format]
    [Fact]
    public async Task Default_options_refuse_a_program_that_would_overwrite_its_own_archive()
    {
        // #6973: a Standard EXE's ExeName32 can name a DLL already in the output folder.
        projects[0].UnknownPreSectionLines[0] = (0, "ExeName32=\"Foo.dll\"");
        var program = Path.Join(root, "P1", "Foo.dll");
        File.WriteAllText(program, "native library");

        await service.MakeProjectGroup();

        await windows.Received(1).MessageBox($"{program} would be its own archive.", icon: MessageBoxIcon.Information);
        await windows.DidNotReceive().ShowDialog(Arg.Any<ProgramPlacesViewModel>());
        File.ReadAllText(program).Should().Be("native library");
        File.Exists(ProjectOutputPath.OutputExePath(projects[1])).Should().BeFalse();
    }

    public void Dispose() => Directory.Delete(root, true);
}
