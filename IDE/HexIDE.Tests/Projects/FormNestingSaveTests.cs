using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Projects;
using HexIDE.Recovery;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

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

    private (string Project, string Form) WriteProject(string kind = "Form", string? folder = null)
    {
        folder ??= dir;
        var project = Path.Join(folder, "P.vbp");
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
        var form = Path.Join(folder, file);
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

    [Theory(Skip = SymbolicLinks.SkipReason, SkipType = typeof(SymbolicLinks), SkipUnless = nameof(SymbolicLinks.RunTests))]
    [InlineData("Form", true)]
    [InlineData("Form", false)]
    [InlineData("UserControl", true)]
    [InlineData("UserControl", false)]
    [InlineData("PropertyPage", true)]
    [InlineData("PropertyPage", false)]
    public async Task Choosing_a_link_to_the_original_asks_for_a_new_file(string kind, bool directoryLink)
    {
        var folder = Directory.CreateDirectory(Path.Join(dir, "Original")).FullName;
        var (project, path) = WriteProject(kind, folder);
        var bytes = File.ReadAllBytes(path);
        var service = MakeService();
        await service.OpenProject(project);
        var module = loaded.Single().Modules.SingleOrDefault();
        var designer = module?.FormPart ?? loaded.Single().Forms.Single();
        designer.LoadedWithErrors.Should().BeTrue();

        var file = Path.GetFileName(path);
        var alias = Path.Join(dir, file);
        if (directoryLink)
        {
            var link = Directory.CreateSymbolicLink(Path.Join(dir, "Linked"), folder);
            alias = Path.Join(link.FullName, file);
        }
        else
            File.CreateSymbolicLink(alias, path);
        var copy = Path.Join(folder, "Recovered" + Path.GetExtension(path));
        PickOriginalThen(alias, copy);

        var saved = module is null ? await service.SaveForm(designer, saveAs: true) : await service.SaveModule(module, saveAs: true);

        File.ReadAllBytes(path).Should().Equal(bytes);
        if (!directoryLink)
            new FileInfo(alias).LinkTarget.Should().NotBeNull();
        saved.Should().BeTrue();
        await windows.Received(2).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        await windows.Received(1).MessageBox($"Localized warning for {designer.Name}: choose another file.", icon: MessageBoxIcon.Warning);
        File.ReadAllText(copy).Should().Contain("PictureBox24").And.NotContain("PictureBox25");
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipType = typeof(SymbolicLinks), SkipUnless = nameof(SymbolicLinks.RunTests))]
    public async Task Choosing_a_new_file_through_a_directory_link_saves_without_a_warning()
    {
        var (project, path) = WriteProject("UserControl");
        var bytes = File.ReadAllBytes(path);
        var service = MakeService();
        await service.OpenProject(project);
        var module = loaded.Single().Modules.Single();
        module.FormPart!.LoadedWithErrors.Should().BeTrue();
        var folder = Directory.CreateDirectory(Path.Join(dir, "Copies")).FullName;
        var link = Directory.CreateSymbolicLink(Path.Join(dir, "Linked"), folder);
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>())
            .Returns(Path.Join(link.FullName, "Recovered.ctl"));
        windows.ClearReceivedCalls();

        (await service.SaveModule(module, saveAs: true)).Should().BeTrue();

        await windows.Received(1).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        await windows.DidNotReceiveWithAnyArgs().MessageBox("");
        File.ReadAllBytes(path).Should().Equal(bytes);
        File.ReadAllText(Path.Join(folder, "Recovered.ctl")).Should().Contain("PictureBox24").And.NotContain("PictureBox25");
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipType = typeof(SymbolicLinks), SkipUnless = nameof(SymbolicLinks.RunTests))]
    public void The_own_file_comparison_keeps_a_file_link_distinct()
    {
        var original = Path.Join(dir, "Form1.frm");
        File.WriteAllText(original, "source");
        var folder = Directory.CreateDirectory(Path.Join(dir, "Other")).FullName;
        var link = File.CreateSymbolicLink(Path.Join(folder, "Form1.frm"), original);

        ProjectService.IsItsOwnFile(original, link.FullName).Should().BeFalse();
    }

    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1",
        SkipType = typeof(ShortNameReachTests), SkipUnless = nameof(ShortNameReachTests.HasShortName))]
    public void The_own_file_comparison_accepts_a_real_short_name()
    {
        const string folder = @"C:\PROGRA~1";
        const string file = @"\HexIDE-6109\Form1.frm";

        ProjectService.IsItsOwnFile(Path.GetFullPath(folder) + file, folder + file).Should().BeTrue();
    }

    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1",
        SkipType = typeof(ShortNameReachTests), SkipUnless = nameof(ShortNameReachTests.HasShortName))]
    public void The_own_file_comparison_leaves_a_short_name_when_the_walk_cannot_pass_it()
    {
        const string folder = @"C:\PROGRA~1";
        const string file = @"\HexIDE-6109\Form1.frm";
        var longFolder = Path.GetFullPath(folder);
        var attributes = LocalPath.Attributes;
        LocalPath.Attributes = path => HostFilePath.Comparer.Equals(path, folder) ? throw new UnauthorizedAccessException() : attributes(path);
        try
        {
            ProjectService.IsItsOwnFile(longFolder + file, folder + file).Should().BeFalse();
        }
        finally { LocalPath.Attributes = attributes; }
    }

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
        windows.MessageBox(Arg.Any<string>(), buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
            layout: MessageBoxLayout.SecondButtonDefault)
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
            module.UpdateCode(module.Code + "' edited\r\n");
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
