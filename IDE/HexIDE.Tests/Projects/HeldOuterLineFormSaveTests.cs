using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Commands;

namespace HexIDE.Tests.Projects;

// #6736's no-Caption form, outside the frame measured in oracle PRs #6648 and #6698.
public sealed class HeldOuterLineFormSaveTests : IDisposable
{
    private const string Source = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n"
        + "   BorderStyle     =   1  'Fixed Single\r\n"
        + "   ClientLeft      =   60\r\n   ClientTop       =   345\r\n"
        + "   Height          =   5000\r\n   Left            =   1200\r\n   Top             =   1200\r\n   Width           =   8000\r\n"
        + "   Begin VB.CommandButton Command1 \r\n      Height          =   480\r\n      Width           =   1200\r\n"
        + "   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";

    private const string Refusal = "Nothing was saved. Undo the size change in Form1 before saving (#6736).";

    private readonly string directory = Path.Join(Path.GetTempPath(), "hexide-held-outer-lines-" + Guid.NewGuid().ToString("N"));
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly IEventBus events = new EventBus();

    public HeldOuterLineFormSaveTests() => Directory.CreateDirectory(directory);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private string ProjectPath => Path.Join(directory, "P.vbp");
    private string FormPath => Path.Join(directory, "Form1.frm");
    private string PlainPath => Path.Join(directory, "Form2.frm");

    private async Task<(ProjectService Service, ProjectDefinition Project, FormDefinition Form)> Open(
        bool outerLines = true, bool withDesignerModule = false)
    {
        const string plain = "VERSION 5.00\r\nBegin VB.Form Form2\r\n"
            + "   ClientHeight = 3015\r\n   ClientWidth = 4560\r\nEnd\r\nAttribute VB_Name = \"Form2\"\r\n";
        File.WriteAllText(FormPath, outerLines ? Source : plain.Replace("Form2", "Form1", StringComparison.Ordinal));
        File.WriteAllText(PlainPath, plain);
        if (withDesignerModule)
            File.WriteAllText(Path.Join(directory, "Page1.pag"), Source.Replace("Form1", "Page1", StringComparison.Ordinal));
        File.WriteAllText(ProjectPath, "Type=Exe\r\nForm=Form2.frm\r\nForm=Form1.frm\r\n"
            + (withDesignerModule ? "PropertyPage=Page1.pag\r\n" : "") + "Startup=\"Form1\"\r\nName=\"P\"\r\n");

        localization.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>());
        localization.GetString("Str.Dialog.Save.OuterLineResizeRefused").Returns("Nothing was saved. Undo the size change in {0} before saving (#6736).");
        var (service, manager, _) = CreateService(windows, localization, events);
        await service.OpenProject(ProjectPath);
        var project = manager.LoadedProjects.Single();
        return (service, project, project.Forms.Single(form => form.Name == "Form1"));
    }

    internal static (ProjectService Service, IProjectManager Manager, IDocumentDockService Dock) CreateService(
        IWindowManager windows, ILocalizationService localization, IEventBus events, ILspClient? lsp = null, FileBaselineStore? known = null,
        ContributedProjects? types = null)
    {
        var loaded = new List<ProjectDefinition>();
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(loaded);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<BaseEditorWindowViewModel>());
        var service = new ProjectService(
            () => throw new InvalidOperationException("new-project dialog must not be reached"),
            windows, events, manager, Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            sidecar, known ?? new FileBaselineStore(), localization,
            new HeaderRefresher(events, dock, new BreakpointService(), new BookmarkService()), InBoxRegistry.Create(),
            lspClient: lsp is null ? null : () => lsp, contributed: types);

        return (service, manager, dock);
    }

    private (string Path, byte[] Bytes, DateTime Time)[] SnapshotFiles() =>
        [Snapshot(PlainPath), Snapshot(FormPath), Snapshot(ProjectPath)];

    internal static (string Path, byte[] Bytes, DateTime Time) Snapshot(string path)
    {
        File.SetLastWriteTimeUtc(path, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        return (path, File.ReadAllBytes(path), File.GetLastWriteTimeUtc(path));
    }

    internal static void CheckUnwritten((string Path, byte[] Bytes, DateTime Time)[] files)
    {
        foreach (var (path, bytes, time) in files)
        {
            File.GetLastWriteTimeUtc(path).Should().Be(time, "{0} was not written", Path.GetFileName(path));
            File.ReadAllBytes(path).Should().Equal(bytes);
        }
    }

    private FormEditViewModel OpenDesigner(ProjectService service, FormDefinition form) =>
        new FormEditViewModel(null!, events, service, null!, windows, Substitute.For<ISettingsService>(), localization)
            .Initialize(form);

    private static void Resize(FormEditViewModel designer, bool propertyWindow = false)
    {
        var root = designer.Form;
        IDesignerCommand command = propertyWindow
            ? new SetPropertyCommand(root.Instance, VBProperties.HeightProperty, root.Height, 240d)
            : new MoveResizeCommand([(root, new Rect(root.Left, root.Top, root.Width, root.Height),
                new Rect(root.Left, root.Top, 320, 240))]);
        command.Execute(designer);
        designer.UndoStack.Push(command);
    }

    [Theory]
    [InlineData("project")]
    [InlineData("form")]
    [InlineData("save-as")]
    public async Task Untouched_form_keeps_its_bytes_and_its_own_save_writes_them(string save)
    {
        var (service, project, form) = await Open();
        var (_, original, time) = Snapshot(FormPath);
        Snapshot(PlainPath);
        Snapshot(ProjectPath);
        var destination = save == "save-as" ? Path.Join(directory, "Copy.frm") : FormPath;
        if (save == "save-as")
            windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(destination);

        if (save == "project")
            await service.SaveProject(project, false);
        else
            (await service.SaveForm(form, saveAs: save == "save-as")).Should().BeTrue();

        if (save == "project")
            File.GetLastWriteTimeUtc(destination).Should().Be(time);
        else
            File.GetLastWriteTimeUtc(destination).Should().BeAfter(time);
        File.ReadAllBytes(destination).Should().Equal(original);
    }

    [Fact]
    public async Task Editing_a_controls_caption_preserves_the_form_size()
    {
        var (service, project, form) = await Open();
        var (_, _, time) = Snapshot(FormPath);
        Snapshot(PlainPath);
        Snapshot(ProjectPath);
        form.Components[1].SetProperty(VBProperties.CaptionProperty, "Edited");

        await service.SaveProject(project, false);

        File.GetLastWriteTimeUtc(FormPath).Should().BeAfter(time);
        File.ReadAllText(FormPath).ReplaceLineEndings("\n").Should().Be(
            Source.Replace("Command1 \r\n", "Command1 \r\n      Caption         =   \"Edited\"\r\n", StringComparison.Ordinal)
                .ReplaceLineEndings("\n"));
    }

    [AvaloniaTheory]
    [InlineData("project", false)]
    [InlineData("project", true)]
    [InlineData("all", false)]
    [InlineData("directory", false)]
    [InlineData("automation", true)]
    public async Task Resized_form_refuses_the_save_before_any_file_is_written(string save, bool propertyWindow)
    {
        var (service, project, form) = await Open();
        var files = SnapshotFiles();
        using var designer = OpenDesigner(service, form);
        Resize(designer, propertyWindow);
        var target = Path.Join(directory, "copy");

        Func<Task> run = save switch
        {
            "automation" => () => service.SaveForm(form, false, interactive: false),
            "all" => () => service.SaveAllProjects(false),
            "directory" => () => service.SaveProjectToDirectory(project, target),
            _ => () => service.SaveProject(project, false)
        };
        await run.Should().ThrowAsync<OperationCanceledException>().WithMessage(Refusal);

        CheckUnwritten(files);
        Directory.Exists(target).Should().BeFalse();
        if (save == "automation")
            await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
        else
            await windows.Received(1).MessageBox(Refusal, Arg.Any<string>(), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
    }

    [Fact]
    public async Task A_form_root_loaded_as_a_designer_module_also_refuses_the_batch()
    {
        var (service, project, _) = await Open(withDesignerModule: true);
        var module = project.Modules.Single();
        var part = module.FormPart!;
        part.RootVBTypeName.Should().Be("VB.Form");
        part.Components[0].SetProperty(VBProperties.HeightProperty, 240d);
        var files = SnapshotFiles().Append(Snapshot(module.AbsolutePath!)).ToArray();

        Func<Task> save = () => service.SaveProject(project, false);
        await save.Should().ThrowAsync<OperationCanceledException>().WithMessage(Refusal.Replace("Form1", "Page1", StringComparison.Ordinal));
        CheckUnwritten(files);
    }

    [AvaloniaFact]
    public async Task Undo_restores_a_clean_form_and_allows_save_project()
    {
        var (service, project, form) = await Open();
        var (_, original, time) = Snapshot(FormPath);
        Snapshot(PlainPath);
        Snapshot(ProjectPath);
        using var designer = OpenDesigner(service, form);
        Resize(designer);
        designer.UndoStack.Undo();

        var root = form.Components[0];
        root.TryGetProperty(VBProperties.WidthProperty, out var width).Should().BeTrue();
        root.TryGetProperty(VBProperties.HeightProperty, out var height).Should().BeTrue();
        (width, height).Should().Be((0d, 0d));
        service.HasUnsavedChanges(form).Should().BeFalse();

        await service.SaveProject(project, false);

        File.GetLastWriteTimeUtc(FormPath).Should().Be(time);
        File.ReadAllBytes(FormPath).Should().Equal(original);
    }

    [AvaloniaFact]
    public async Task Make_refuses_to_package_a_resized_form()
    {
        var (service, project, form) = await Open();
        var files = SnapshotFiles();
        service.WithMaker(directory);
        var standalone = Path.Join(directory, "standalone");
        Directory.CreateDirectory(standalone);
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
        var output = Path.Join(directory, "Made.exe");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(output);
        using var designer = OpenDesigner(service, form);
        Resize(designer);

        Func<Task> make = () => service.MakeProject(project);
        await make.Should().ThrowAsync<OperationCanceledException>().WithMessage(Refusal);

        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Be(Refusal);
        outcome.ProgramPath.Should().BeNull();
        File.Exists(output).Should().BeFalse();
        File.Exists(Path.ChangeExtension(output, ".dll")).Should().BeFalse();
        CheckUnwritten(files);
    }

    [Fact]
    public async Task Reload_adopts_the_outer_lines_from_disk()
    {
        var (service, project, form) = await Open(outerLines: false);
        File.WriteAllText(FormPath, Source);
        var (_, original, time) = Snapshot(FormPath);
        Snapshot(PlainPath);
        Snapshot(ProjectPath);

        (await service.ReloadFormFromDisk(form)).Should().BeTrue();
        await service.SaveProject(project, false);

        File.GetLastWriteTimeUtc(FormPath).Should().Be(time);
        File.ReadAllBytes(FormPath).Should().Equal(original);

        (await service.SaveForm(form, false)).Should().BeTrue();
        File.ReadAllBytes(FormPath).Should().Equal(original);
    }
}
