using System.IO;
using Avalonia.Platform.Storage;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.Projects;

// #6711: Member attributes oracle Q1–Q3 and oracle PRs #6712 and #6836.
public sealed class UnchangedProjectMemberSaveTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-project-save-").FullName;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EventBus events = new();
    private readonly List<DocumentSavedEvent> saved = [];
    private readonly ProjectManager manager;
    private readonly ProjectService service;

    public UnchangedProjectMemberSaveTests()
    {
        events.Subscribe<DocumentSavedEvent>(saved.Add);
        manager = new ProjectManager(Substitute.For<IEditorService>(), events, () => Substitute.For<ILspClient>());
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var types = new ContributedProjects();
        Vb6Types.Register(types, new Vb6ProjectFileFormat());
        service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows,
            events, manager, Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            sidecar, new FileBaselineStore(), strings, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(),
            contributed: types);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private string PathOf(string file) => Path.Join(directory, file);

    private static string FormSource(string name, string clientHeight = "   ClientHeight = 3015\r\n") =>
        $"VERSION 5.00\r\nBegin VB.Form {name}\r\n   Caption = \"{name}\"\r\n"
        + "   ClientLeft = 60\r\n   ClientTop = 345\r\n   ClientWidth = 4560\r\n" + clientHeight
        + $"End\r\nAttribute VB_Name = \"{name}\"\r\n";

    private static string ModuleSource(string name) => $"Attribute VB_Name = \"{name}\"\r\nOption Explicit\r\n";

    private void StageProject()
    {
        File.WriteAllText(PathOf("P.vbp"), "Type=Control\r\nForm=Form1.frm\r\nForm=Form2.frm\r\n"
            + "Module=First; First.bas\r\nClass=Second; Second.cls\r\nUserControl=Widget.ctl\r\nName=\"P\"\r\n");
        File.WriteAllText(PathOf("Form1.frm"), FormSource("Form1"));
        File.WriteAllText(PathOf("Form2.frm"), FormSource("Form2"));
        File.WriteAllText(PathOf("First.bas"), ModuleSource("First"));
        File.WriteAllText(PathOf("Second.cls"), "VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1\r\nEND\r\n" + ModuleSource("Second"));
        File.WriteAllText(PathOf("Widget.ctl"), "VERSION 5.00\r\nBegin VB.UserControl Widget\r\n"
            + "   Begin VB.Image Image1\r\n      Picture = \"Widget.ctx\":0000\r\n   End\r\nEnd\r\n"
            + ModuleSource("Widget"));
        File.WriteAllBytes(PathOf("Widget.ctx"), [4, 0, 0, 0, 1, 2, 3, 4]);
    }

    private async Task<ProjectDefinition> OpenProject()
    {
        StageProject();
        await service.OpenProject(PathOf("P.vbp"));
        return manager.LoadedProjects.Single();
    }

    private record FileOnDisk(string Path, byte[] Bytes, DateTime Time)
    {
        public static FileOnDisk Capture(string path)
        {
            File.SetLastWriteTimeUtc(path, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            return new(path, File.ReadAllBytes(path), File.GetLastWriteTimeUtc(path));
        }

        public void CheckUntouched()
        {
            File.GetLastWriteTimeUtc(Path).Should().Be(Time, "{0} was untouched", Path);
            File.ReadAllBytes(Path).Should().Equal(Bytes, "{0} was untouched", Path);
        }

        public void CheckWritten() => File.GetLastWriteTimeUtc(Path).Should().BeAfter(Time, "{0} was saved", Path);
    }

    private FileOnDisk[] CaptureFiles() => Directory.GetFiles(directory).Order().Select(FileOnDisk.Capture).ToArray();

    private static void CheckWrites(IEnumerable<FileOnDisk> files, params string[] written)
    {
        foreach (var file in files)
            if (written.Contains(Path.GetFileName(file.Path)))
                file.CheckWritten();
            else
                file.CheckUntouched();
    }

    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task A_project_save_only_writes_edited_members(bool edit, bool saveAs)
    {
        var project = await OpenProject();
        var files = CaptureFiles();
        var first = project.Modules.Single(module => module.Name == "First");
        var second = project.Modules.Single(module => module.Name == "Second");
        using var editor = new CodeEditorViewModel(windows, Substitute.For<IEditorService>(), service, events,
            Substitute.For<ILspClient>(), Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(),
            Substitute.For<IBookmarkService>(), Substitute.For<IBreakpointService>(),
            Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(), Substitute.For<IRunScope>(),
            Substitute.For<ILocalizationService>()).Initialize(second);
        editor.IsModified.Should().BeFalse();
        if (edit)
            first.UpdateCode(first.Code + "' edited\r\n");
        if (saveAs)
            windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(PathOf("Copy.vbp"));

        await service.SaveProject(project, saveAs);

        CheckWrites(files, saveAs ? ["First.bas"] : edit ? ["First.bas", "P.vbp"] : ["P.vbp"]);
        if (edit)
            File.ReadAllText(PathOf("First.bas")).Should().Contain("' edited");
        if (saveAs)
        {
            File.ReadAllText(PathOf("Copy.vbp")).Should().Contain("Class=Second; Second.cls");
            project.AbsolutePath.Should().Be(PathOf("Copy.vbp"));
        }
        saved.Select(item => (object?)item.Module ?? item.Form).Should().Equal(edit ? [first] : []);
        editor.IsModified.Should().BeFalse();
        project.Forms.Should().OnlyContain(form => !service.HasUnsavedChanges(form));
        project.Modules.Should().OnlyContain(module => !service.HasUnsavedChanges(module));

        await service.UnloadAllProjects();

        await windows.DidNotReceive().ShowDialog(Arg.Any<SaveChangesViewModel>());
    }

    [Fact]
    public async Task Save_Project_keeps_the_original_bytes_of_a_form_with_a_missing_client_height()
    {
        StageProject();
        var path = PathOf("Form1.frm");
        File.WriteAllText(path, FormSource("Form1", clientHeight: ""));
        await service.OpenProject(PathOf("P.vbp"));
        var project = manager.LoadedProjects.Single();
        var original = FileOnDisk.Capture(path);

        await service.SaveProject(project, false);

        File.ReadAllBytes(path).Should().Equal(original.Bytes);
        original.CheckUntouched();

        (await service.SaveForm(project.Forms.Single(form => form.Name == "Form1"), false)).Should().BeTrue();
        File.ReadAllLines(path).Should().Contain(line => line.TrimStart().StartsWith("ClientHeight", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Save_All_leaves_the_other_members_of_both_projects_alone()
    {
        StageProject();
        File.WriteAllText(PathOf("Q.vbp"), "Type=Exe\r\nModule=Third; Third.bas\r\nName=\"Q\"\r\n");
        File.WriteAllText(PathOf("Third.bas"), ModuleSource("Third"));
        File.WriteAllText(PathOf("Group.vbg"), "VBGROUP 5.0\r\nProject=P.vbp\r\nStartupProject=Q.vbp\r\n");
        await service.OpenProject(PathOf("Group.vbg"));
        var files = CaptureFiles();
        var projects = manager.LoadedProjects.ToArray();
        var group = manager.CurrentGroup;
        projects[0].Modules.Single(module => module.Name == "First").UpdateCode("' edited in P\r\n");

        await service.SaveAllProjects(false);

        CheckWrites(files, "First.bas", "P.vbp", "Q.vbp", "Group.vbg");
        File.ReadAllText(PathOf("First.bas")).Should().Contain("' edited in P");
        File.ReadAllLines(PathOf("Group.vbg")).Should().ContainInOrder("Project=P.vbp", "StartupProject=Q.vbp");
        manager.CurrentGroup.Should().BeSameAs(group);
        group!.Name.Should().Be("Group");
        group.AbsolutePath.Should().Be(PathOf("Group.vbg"));
        manager.LoadedProjects.Should().Equal(projects);
        manager.StartupProject.Should().BeSameAs(projects[1]);
        service.FirstUnsavedProjectName().Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_modules_own_Save_writes_it_even_when_unchanged(bool saveAs)
    {
        var project = await OpenProject();
        var module = project.Modules.Single(module => module.Name == "First");
        var original = FileOnDisk.Capture(PathOf("First.bas"));
        if (saveAs)
            windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(PathOf("Copy.bas"));

        (await service.SaveModule(module, saveAs)).Should().BeTrue();

        if (saveAs)
        {
            File.ReadAllText(PathOf("Copy.bas")).Should().Contain("Option Explicit");
            original.CheckUntouched();
        }
        else
            original.CheckWritten();
    }

    [Fact]
    public async Task A_directory_save_writes_every_member_to_the_new_folder()
    {
        var project = await OpenProject();
        var files = CaptureFiles();
        var destination = Directory.CreateDirectory(PathOf("copy")).FullName;

        await service.SaveProjectToDirectory(project, destination);

        Directory.GetFiles(destination).Select(Path.GetFileName).Should().BeEquivalentTo(files.Select(file => Path.GetFileName(file.Path)));
        CheckWrites(files);
    }

    [Fact]
    public async Task Save_Project_asks_for_and_writes_a_never_saved_member()
    {
        var project = await OpenProject();
        var module = await service.AddNewModule(project, "NewModule", ModuleKind.StandardModule);
        var path = PathOf("NewModule.bas");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(path);

        await service.SaveProject(project, false);

        module.AbsolutePath.Should().Be(path);
        File.ReadAllText(path).Should().Contain("Attribute VB_Name = \"NewModule\"");
        File.ReadAllText(PathOf("P.vbp")).Should().Contain("Module=NewModule; NewModule.bas");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_Project_writes_both_UserControl_files_after_an_edit_to_either_half(bool editPicture)
    {
        var project = await OpenProject();
        var module = project.Modules.Single(module => module.Name == "Widget");
        (await service.SaveModule(module, false)).Should().BeTrue();
        var ctl = FileOnDisk.Capture(PathOf("Widget.ctl"));
        var ctx = FileOnDisk.Capture(PathOf("Widget.ctx"));
        var picture = module.FormPart!.Components.Single(component => component.BaseClass is ImageComponentClass);
        picture.GetPropertyOrDefault(VBProperties.PictureProperty).Should().Equal(ctx.Bytes);
        if (editPicture)
            picture.SetProperty(VBProperties.PictureProperty, new byte[] { 4, 0, 0, 0, 5, 6, 7, 8 });
        else
            module.UpdateCode(module.Code + "' edited code\r\n");
        service.HasUnsavedChanges(module).Should().BeTrue();

        await service.SaveProject(project, false);

        ctl.CheckWritten();
        ctx.CheckWritten();
        if (editPicture)
        {
            File.ReadAllBytes(ctl.Path).Should().Equal(ctl.Bytes, "the rendered change is confined to the companion record");
            File.ReadAllBytes(ctx.Path).Should().Equal(new byte[] { 4, 0, 0, 0, 5, 6, 7, 8 });
        }
        else
            File.ReadAllText(ctl.Path).Should().Contain("' edited code");
        service.HasUnsavedChanges(module).Should().BeFalse();
    }

    [Theory]
    [InlineData("First.bas")]
    [InlineData("Form1.frm")]
    [InlineData("Widget.ctx")]
    public async Task Save_Project_recreates_a_deleted_member_file(string file)
    {
        var project = await OpenProject();
        var path = PathOf(file);
        var original = File.ReadAllBytes(path);
        File.Delete(path);

        await service.SaveProject(project, false);

        File.Exists(path).Should().BeTrue();
        if (file == "Widget.ctx")
            File.ReadAllBytes(path).Should().Equal(original);
    }
}
