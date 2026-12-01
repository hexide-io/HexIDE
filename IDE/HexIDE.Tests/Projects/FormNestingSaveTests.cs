using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Recovery;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

// #6004: load and Save As measured in docs/vb6-fidelity-oracle/how-deep-controls-nest-in-a-form.md.
public class FormNestingSaveTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-form-nesting-" + Guid.NewGuid().ToString("N"));
    private readonly List<ProjectDefinition> loaded = new();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();

    public FormNestingSaveTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private ProjectService MakeService()
    {
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(_ => loaded);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var localization = Substitute.For<HexIDE.Localization.ILocalizationService>();
        localization.GetString("Str.ProjectLoad.NestingLimit")
            .Returns("Line {0}: Maximum nesting level for controls exceeded with {1}.");
        localization.GetString("Str.Dialog.SaveLoadedForm.ChooseNewFile")
            .Returns("Localized warning for {0}: choose another file.");
        localization.GetString("Str.FilePicker.ReplaceExisting").Returns("Replace {0}?");
        localization.GetString("Str.Tool.ProtocolInspector.ReplaceFiles").Returns("Replace {0}?");
        return new ProjectService(
            () => throw new InvalidOperationException("new-project dialog must not be reached"), windows,
            Substitute.For<IEventBus>(), manager, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    private (string Project, string Form) WriteProject(string kind = "Form")
    {
        var project = Path.Join(dir, "P.vbp");
        const string client = "ClientHeight = 3000\r\nClientLeft = 0\r\nClientTop = 0\r\nClientWidth = 3000\r\n";
        const string scale = "ScaleHeight = 3000\r\nScaleWidth = 3000\r\n";
        var (entry, extension, properties) = kind switch
        {
            "UserControl" => (kind, ".ctl", client + scale),
            "PropertyPage" => (kind, ".pag", "Caption = \"PropertyPage1\"\r\n" + client + "PaletteMode = 0\r\n" + scale),
            "MDIForm" => ("Form", ".frm", "BackColor = &H8000000C&\r\nCaption = \"MDIForm1\"\r\n" + client + "LinkTopic = \"MDIForm1\"\r\n"),
            _ => (kind, ".frm", "Caption = \"Form1\"\r\n" + client + scale + "StartUpPosition = 3\r\n"),
        };
        var name = kind + "1";
        var file = name + extension;
        var form = Path.Join(dir, file);
        var startup = entry == "Form" ? name : "(None)";
        File.WriteAllText(project, $"Type=Exe\r\n{entry}={file}\r\nStartup=\"{startup}\"\r\nName=\"P\"\r\n");
        var source = new StringBuilder($"VERSION 5.00\r\nBegin VB.{kind} {name}\r\n").Append(properties);
        for (var i = 1; i <= 25; i++)
        {
            source.Append($"Begin VB.PictureBox PictureBox{i}\r\nHeight = 2000\r\nLeft = 10\r\nTop = 10\r\nWidth = 2000\r\nTabIndex = {i - 1}\r\n");
            if (i == 1 && kind == "MDIForm") source.Append("Align = 1\r\n");
        }
        for (var i = 0; i <= 25; i++) source.Append("End\r\n");
        File.WriteAllText(form, source.Append($"Attribute VB_Name = \"{name}\"\r\n").ToString());
        return (project, form);
    }

    [Fact]
    public async Task Opening_a_saved_project_shows_the_nesting_line_and_keeps_the_original()
    {
        var (project, path) = WriteProject();
        var bytes = File.ReadAllBytes(path);
        var time = File.GetLastWriteTimeUtc(path);
        await MakeService().OpenProject(project);
        var opened = loaded.Single().Forms.Single();
        opened.LoadedWithErrors.Should().BeTrue();
        opened.CanSaveFaithfully.Should().BeTrue();
        opened.Components.Should().HaveCount(25);
        await windows.Received().MessageBox(Arg.Is<string>(message => message.Contains(
            "Line 161: Maximum nesting level for controls exceeded with PictureBox25.")), Arg.Any<string>(),
            Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>());
        File.ReadAllBytes(path).Should().Equal(bytes);
        File.GetLastWriteTimeUtc(path).Should().Be(time);
    }

    [Fact]
    public async Task Plain_Save_uses_the_picker_and_writes_only_kept_controls()
    {
        var (project, path) = WriteProject();
        var bytes = File.ReadAllBytes(path);
        var time = File.GetLastWriteTimeUtc(path);
        var service = MakeService();
        await service.OpenProject(project);
        var opened = loaded.Single().Forms.Single();
        var copy = Path.Join(dir, "Recovered.frm");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>())
            .Returns(Task.FromResult<string?>(copy));
        (await service.SaveForm(opened, false)).Should().BeTrue();
        await windows.Received(1).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        File.ReadAllBytes(path).Should().Equal(bytes);
        File.GetLastWriteTimeUtc(path).Should().Be(time);
        var saved = File.ReadAllText(copy);
        saved.Should().Contain("PictureBox24").And.NotContain("PictureBox25");
        saved.ReplaceLineEndings("\n").Split('\n').Count(line => line.TrimStart().StartsWith("Begin ", StringComparison.Ordinal))
            .Should().Be(25);
        opened.LoadedWithErrors.Should().BeFalse();
    }

    [Theory]
    [InlineData("UserControl", 159)]
    [InlineData("PropertyPage", 161)]
    public async Task Opening_a_designer_module_keeps_the_original(string kind, int line)
    {
        var (project, path) = WriteProject(kind);
        var bytes = File.ReadAllBytes(path);
        var time = File.GetLastWriteTimeUtc(path);

        await MakeService().OpenProject(project);

        var opened = loaded.Single().Modules.Single();
        opened.AbsolutePath.Should().Be(path);
        var designer = opened.FormPart!;
        designer.AbsolutePath.Should().Be(path);
        designer.LoadedWithErrors.Should().BeTrue();
        designer.CanSaveFaithfully.Should().BeTrue();
        designer.Components.Should().HaveCount(25);
        await windows.Received().MessageBox(Arg.Is<string>(message => message.Contains(
            $"Line {line}: Maximum nesting level for controls exceeded with PictureBox25.")), Arg.Any<string>(),
            Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>());
        File.ReadAllBytes(path).Should().Equal(bytes);
        File.GetLastWriteTimeUtc(path).Should().Be(time);
    }

    private void PickOriginalThen(string original, string? next)
    {
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(original, next);
        windows.MessageBox($"Replace {Path.GetFileName(original)}?", buttons: MessageBoxButtons.YesNo,
            icon: MessageBoxIcon.Warning, layout: MessageBoxLayout.SecondButtonDefault).Returns(MessageBoxResult.Yes);
    }

    private Task<MessageBoxResult> ReceivedNewFileWarning(ModuleDefinition module) =>
        windows.Received(1).MessageBox($"Localized warning for {module.Name}: choose another file.", icon: MessageBoxIcon.Warning);

    [Theory]
    [InlineData("UserControl", false)]
    [InlineData("UserControl", true)]
    [InlineData("PropertyPage", false)]
    [InlineData("PropertyPage", true)]
    public async Task Designer_module_Save_and_Save_As_require_a_new_file(string kind, bool saveAs)
    {
        var (project, path) = WriteProject(kind);
        var bytes = File.ReadAllBytes(path);
        var time = File.GetLastWriteTimeUtc(path);
        var service = MakeService();
        await service.OpenProject(project);
        var opened = loaded.Single().Modules.Single();
        var copy = Path.Join(dir, "Recovered" + Path.GetExtension(path));
        PickOriginalThen(path, copy);

        (await service.SaveModule(opened, saveAs)).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal(bytes);
        File.GetLastWriteTimeUtc(path).Should().Be(time);
        await windows.Received(2).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        await ReceivedNewFileWarning(opened);
        var saved = File.ReadAllText(copy);
        saved.Should().Contain("PictureBox24").And.NotContain("PictureBox25");
        saved.ReplaceLineEndings("\n").Split('\n').Count(line => line.TrimStart().StartsWith("Begin ", StringComparison.Ordinal))
            .Should().Be(25);
        opened.AbsolutePath.Should().Be(copy);
        opened.FormPart!.AbsolutePath.Should().Be(copy);
        opened.FormPart.LoadedWithErrors.Should().BeFalse();
    }

    [Theory]
    [InlineData("UserControl")]
    [InlineData("PropertyPage")]
    public async Task Cancelling_designer_module_Save_As_keeps_the_original(string kind)
    {
        var (project, path) = WriteProject(kind);
        var bytes = File.ReadAllBytes(path);
        var service = MakeService();
        await service.OpenProject(project);
        var opened = loaded.Single().Modules.Single();
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns((string?)null);

        var save = () => service.SaveModule(opened, saveAs: true);
        await save.Should().ThrowAsync<OperationCanceledException>();

        opened.FormPart!.LoadedWithErrors.Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal(bytes);
    }

    [Theory]
    [InlineData("UserControl")]
    [InlineData("PropertyPage")]
    public async Task Unrequested_designer_module_Save_refuses_to_overwrite_the_original(string kind)
    {
        var (project, path) = WriteProject(kind);
        var bytes = File.ReadAllBytes(path);
        var service = MakeService();
        await service.OpenProject(project);
        var opened = loaded.Single().Modules.Single();

        var save = () => service.SaveModule(opened, saveAs: false, interactive: false);
        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage($"Refusing to overwrite {opened.Name}:*");

        await windows.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        File.ReadAllBytes(path).Should().Equal(bytes);
    }

    [Fact]
    public async Task Saving_a_project_to_its_directory_cannot_overwrite_a_recovered_designer_module()
    {
        var (project, path) = WriteProject("UserControl");
        var bytes = File.ReadAllBytes(path);
        var service = MakeService();
        await service.OpenProject(project);
        windows.MessageBox(Arg.Any<string>(), buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning)
            .Returns(MessageBoxResult.Yes);

        var save = () => service.SaveProjectToDirectory(loaded.Single(), dir);
        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("Refusing to overwrite UserControl1:*");

        File.ReadAllBytes(path).Should().Equal(bytes);
    }

    [Fact]
    public async Task A_designer_module_reloaded_with_errors_during_a_project_picker_stops_the_batch()
    {
        var (project, path) = WriteProject("UserControl");
        var damaged = File.ReadAllText(path);
        File.WriteAllText(path, "VERSION 5.00\r\nBegin VB.UserControl UserControl1\r\nEnd\r\nAttribute VB_Name = \"UserControl1\"\r\n");
        var formPath = Path.Join(dir, "Form1.frm");
        File.WriteAllText(formPath, "VERSION 5.00\r\nBegin VB.Form Form1\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        File.AppendAllText(project, "Form=Form1.frm\r\n");
        var formBytes = File.ReadAllBytes(formPath);
        var service = MakeService();
        await service.OpenProject(project);
        var opened = loaded.Single();
        var module = opened.Modules.Single();
        opened.Forms.Single().UpdateCode("Private Sub Form_Load()\r\nEnd Sub\r\n");
        var copy = Path.Join(dir, "Copy.vbp");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(async _ =>
        {
            File.WriteAllText(path, damaged);
            (await service.ReloadModuleFromDisk(module)).Should().BeTrue();
            return (string?)copy;
        });

        var save = () => service.SaveProject(opened, saveAs: true);
        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("Refusing to overwrite UserControl1:*");

        module.FormPart!.LoadedWithErrors.Should().BeTrue();
        File.ReadAllText(path).Should().Be(damaged);
        File.ReadAllBytes(formPath).Should().Equal(formBytes);
        File.Exists(copy).Should().BeFalse();
    }

    [Fact]
    public async Task MDIForm_Save_already_requires_a_new_file_and_keeps_the_original_header()
    {
        var (project, path) = WriteProject("MDIForm");
        var bytes = File.ReadAllBytes(path);
        var service = MakeService();
        await service.OpenProject(project);
        var opened = loaded.Single().Forms.Single();
        opened.LoadedWithErrors.Should().BeTrue();
        var copy = Path.Join(dir, "Recovered.frm");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(copy);

        (await service.SaveForm(opened, false)).Should().BeTrue();

        await windows.Received(1).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        File.ReadAllBytes(path).Should().Equal(bytes);
        File.ReadAllText(copy).Should().Contain("Begin VB.PictureBox PictureBox25");
    }

    [Fact]
    public async Task Make_restores_the_designer_path_and_leaves_the_original_protected()
    {
        var (project, path) = WriteProject("UserControl");
        var bytes = File.ReadAllBytes(path);
        var service = MakeService().WithMaker(dir);
        var standalone = Directory.CreateDirectory(Path.Join(dir, "standalone"));
        File.WriteAllText(Path.Join(standalone.FullName, Vb6ProjectMaker.StandaloneRunnerName()!), "the runner");
        await service.OpenProject(project);
        var opened = loaded.Single().Modules.Single();
        var designer = opened.FormPart!;
        var exe = Path.Join(dir, "Made.exe");

        await service.MakeProject(loaded.Single(), exe);

        File.ReadAllText(exe).Should().Be("the runner");
        File.Exists(Path.Join(dir, "Made.dll")).Should().BeTrue();
        opened.AbsolutePath.Should().Be(path);
        designer.AbsolutePath.Should().Be(opened.AbsolutePath);
        designer.LoadedWithErrors.Should().BeTrue();
        PickOriginalThen(path, null);

        var save = () => service.SaveModule(opened, saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();

        await windows.Received(2).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        await ReceivedNewFileWarning(opened);
        File.ReadAllBytes(path).Should().Equal(bytes);
    }

    [Fact]
    public async Task Restoring_a_normalized_designer_module_backup_keeps_the_original_protected()
    {
        var (project, path) = WriteProject("UserControl");
        var bytes = File.ReadAllBytes(path);
        var service = MakeService();
        await service.OpenProject(project);
        var opened = loaded.Single().Modules.Single();
        var file = Path.GetFileName(path);
        var (text, _) = new FormSerializer().Serialize(opened.FormPart!, opened.Code, file);
        text.Should().NotContain("PictureBox25");

        service.ApplyRecovered(opened, new UnsavedFile(file, text)).Should().BeTrue();

        var save = () => service.SaveModule(opened, saveAs: false, interactive: false);
        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage($"Refusing to overwrite {opened.Name}:*");
        opened.FormPart!.LoadedWithErrors.Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal(bytes);
    }
}
