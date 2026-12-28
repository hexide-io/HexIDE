using Avalonia.Platform.Storage;
using HexIDE.Desktop.Server;
using HexIDE.Events;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.Serialization;
using static HexIDE.Tests.Projects.HeldOuterLineFormSaveTests;

namespace HexIDE.Tests.Projects;

// #6687's save refusal is a HexIDE decision. The VB6 companion measurements are in oracle PRs #6686, #6699 and #6747.
public sealed class QuotedFormTextSaveTests : IDisposable
{
    private const string Key = "Str.Dialog.Save.QuotedTextRefused";
    private const string Message = "Nothing was saved. A line break or a NUL character in {0} can't be written to the form file. Change the text before saving (#6771).";
    // Text outside ASCII holding a NUL. With a line break instead it now saves to a record, as VB6 does (#6771).
    private const string InvalidCaption = "é\0x";
    private const string FormSource = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n"
        + "   ClientHeight = 3015\r\n   ClientWidth = 4560\r\n"
        + "   Begin VB.CommandButton Command1 \r\n      Caption = \"Before\"\r\n   End\r\n";
    private const string PlainSource = "VERSION 5.00\r\nBegin VB.Form Form2 \r\n"
        + "   ClientHeight = 3015\r\n   ClientWidth = 4560\r\nEnd\r\nAttribute VB_Name = \"Form2\"\r\n";

    private readonly string directory = Path.Join(Path.GetTempPath(), "hexide-quoted-form-text-" + Guid.NewGuid().ToString("N"));
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly IEventBus events = new EventBus();

    public QuotedFormTextSaveTests()
    {
        Directory.CreateDirectory(directory);
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        localization.GetString(Key).Returns("Localized " + Message);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static string WriteProject(string folder, string projectName, bool withRecord = false, bool withPage = false)
    {
        File.WriteAllText(Path.Join(folder, "Form1.frm"), FormSource
            + (withRecord ? "   Begin VB.TextBox Text1 \r\n      Text = $\"Form1.frx\":0000\r\n   End\r\n" : "")
            + "End\r\nAttribute VB_Name = \"Form1\"\r\n");
        if (withRecord)
            File.WriteAllBytes(Path.Join(folder, "Form1.frx"), [131, 0, 0, 0, .. System.Text.Encoding.ASCII.GetBytes(new string('A', 131))]);
        File.WriteAllText(Path.Join(folder, "Form2.frm"), PlainSource);
        if (withPage)
            File.WriteAllText(Path.Join(folder, "Page1.pag"), "VERSION 5.00\r\nBegin VB.PropertyPage Page1 \r\n"
                + "   Caption = \"Before\"\r\nEnd\r\nAttribute VB_Name = \"Page1\"\r\n");
        var path = Path.Join(folder, projectName + ".vbp");
        File.WriteAllText(path, "Type=Exe\r\nForm=Form2.frm\r\nForm=Form1.frm\r\n"
            + (withPage ? "PropertyPage=Page1.pag\r\n" : "") + $"Startup=\"Form1\"\r\nName=\"{projectName}\"\r\n");
        return path;
    }

    private async Task<(ProjectService Service, ProjectDefinition Project, FormDefinition Form)> Open(
        bool withRecord = false, bool withPage = false, ILspClient? lsp = null)
    {
        var (service, manager, _) = CreateService(windows, localization, events, lsp);
        await service.OpenProject(WriteProject(directory, "P", withRecord, withPage));
        var project = manager.LoadedProjects.Single();
        return (service, project, project.Forms.Single(form => form.Name == "Form1"));
    }

    private (string Path, byte[] Bytes, DateTime Time)[] SnapshotProject() =>
        Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Select(Snapshot).ToArray();

    private static void EditCaption(FormDefinition form, string text) =>
        form.Components[1].SetProperty(VBProperties.CaptionProperty, text);

    private Task CheckWarning(string places) =>
        windows.Received(1).MessageBox("Localized " + string.Format(Message, places), Arg.Any<string>(),
            MessageBoxButtons.Ok, MessageBoxIcon.Warning);

    // #7916 and docs/vb6-fidelity-oracle/a-textboxs-multiline-and-scrollbars.md.
    [Theory]
    [InlineData("   Begin VB.TextBox Text1\r\n      MultiLine = -1\r\n      Text = \"First line\r\nSecond line\"\r\n   End",
        "Line 10: Property Text in Text1 could not be loaded.")]
    [InlineData("   garbage", "Line 8: Syntax error: property garbage in Form1 was missing an '='.")]
    public async Task Save_project_leaves_a_refused_form_byte_for_byte(string damaged, string diagnostic)
    {
        var projectPath = WriteProject(directory, "P");
        var path = Path.Join(directory, "Form1.frm");
        File.WriteAllText(path, FormSource + damaged + "\r\nEnd\r\nAttribute VB_Name = \"Form1\"");
        var original = Snapshot(path);
        localization.GetString("Str.ProjectLoad.ParseFailed").Returns("Failed to parse form file: {0}");
        var (service, manager, _) = CreateService(windows, localization, events);

        await service.OpenProject(projectPath);
        var project = manager.LoadedProjects.Single();
        await service.SaveProject(project, false);

        CheckUnwritten([original]);
        project.Forms.Select(form => form.Name).Should().Equal("Form2");
        File.ReadAllText(projectPath).Should().Contain("Form=Form1.frm");
        await windows.Received().MessageBox(Arg.Is<string>(message => message.Contains("Failed to parse form file: " + diagnostic)),
            Arg.Any<string>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>());
    }

    // #7916 round two. This UTF-8 text is also decodable as ANSI, so it needs the project record.
    [Fact]
    public async Task Save_project_keeps_the_encoding_records_of_refused_members()
    {
        var projectPath = WriteProject(directory, "P");
        var path = Path.Join(directory, "Form1.frm");
        var damaged = FormSource + "   Tag = \"café\r\nEnd\r\nAttribute VB_Name = \"Form1\"";
        File.WriteAllText(path, damaged);
        File.AppendAllText(projectPath, "Form=MissingWithRecord.frm\r\nForm=MissingWithoutRecord.frm\r\n\r\n"
            + "[HexIDE]\r\nForm1.frm=utf-8\r\nMissingWithRecord.frm=utf-8\r\n");
        var original = Snapshot(path);

        var (service, manager, _) = CreateService(windows, localization, events);
        await service.OpenProject(projectPath);
        await service.SaveProject(manager.LoadedProjects.Single(), false);

        CheckUnwritten([original]);
        File.ReadAllText(projectPath).Should().Contain("Form1.frm=utf-8").And.Contain("MissingWithRecord.frm=utf-8")
            .And.NotContain("MissingWithoutRecord.frm=utf-8");

        File.WriteAllText(path, damaged.Replace("café", "café\"", StringComparison.Ordinal));
        var (reopen, reopenedManager, _) = CreateService(windows, localization, new EventBus());
        await reopen.OpenProject(projectPath);
        var form = reopenedManager.LoadedProjects.Single().Forms.Single(form => form.Name == "Form1");
        form.Components[0].GetPropertyOrDefault(VBProperties.TagProperty).Should().Be("café");
    }

    [AvaloniaTheory]
    [InlineData("project")]
    [InlineData("all")]
    [InlineData("directory")]
    [InlineData("automation")]
    [InlineData("form")]
    [InlineData("save-as")]
    public async Task Refuses_before_writing_any_file(string route)
    {
        var (service, project, form) = await Open();
        var files = SnapshotProject();
        var target = Path.Join(directory, "copy");
        var copy = Path.Join(target, "Copy.frm");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(copy);
        EditCaption(form, InvalidCaption);

        Func<Task> save = route switch
        {
            "all" => () => service.SaveAllProjects(false),
            "directory" => () => service.SaveProjectToDirectory(project, target),
            "automation" => () => service.SaveForm(form, false, interactive: false),
            "form" => () => service.SaveForm(form, false),
            "save-as" => () => service.SaveForm(form, true),
            _ => () => service.SaveProject(project, false)
        };
        await save.Should().ThrowAsync<OperationCanceledException>().WithMessage(string.Format(Message, "Form1.Command1.Caption"));

        CheckUnwritten(files);
        Directory.Exists(target).Should().BeFalse();
        if (route == "save-as")
            await windows.Received(1).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
        if (route == "automation")
            await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
        else
            await CheckWarning("Form1.Command1.Caption");
    }

    [AvaloniaFact]
    public async Task Make_refuses_the_project_before_packaging()
    {
        var (service, project, form) = await Open();
        var files = SnapshotProject();
        service.WithMaker(directory);
        var standalone = Path.Join(directory, "standalone");
        Directory.CreateDirectory(standalone);
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
        var output = Path.Join(directory, "output", "Made.exe");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(output);
        EditCaption(form, InvalidCaption);

        Func<Task> make = () => service.MakeProject(project);
        await make.Should().ThrowAsync<OperationCanceledException>().WithMessage(string.Format(Message, "Form1.Command1.Caption"));

        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Be(string.Format(Message, "Form1.Command1.Caption"));
        outcome.ProgramPath.Should().BeNull();
        Directory.Exists(Path.GetDirectoryName(output)).Should().BeFalse();
        CheckUnwritten(files);
        await CheckWarning("Form1.Command1.Caption");
    }

    [Fact]
    public async Task A_property_page_refuses_its_project_save()
    {
        var (service, project, _) = await Open(withPage: true);
        var part = project.Modules.Single().FormPart!;
        part.RootVBTypeName.Should().Be("VB.PropertyPage");
        part.Components[0].SetProperty(VBProperties.CaptionProperty, "ab\r\ncd");
        var files = SnapshotProject();

        Func<Task> save = () => service.SaveProject(project, false);
        await save.Should().ThrowAsync<OperationCanceledException>().WithMessage(string.Format(Message, "Page1.Caption"));
        CheckUnwritten(files);
        await CheckWarning("Page1.Caption");
    }

    [Fact]
    public async Task A_quoted_nul_beside_a_record_is_dirty_and_refuses_then_saves_when_corrected()
    {
        var (service, project, form) = await Open(withRecord: true);
        var files = SnapshotProject();
        EditCaption(form, "a\0b");
        Func<Task> save = () => service.SaveProject(project, false);
        using (new AwesomeAssertions.Execution.AssertionScope())
        {
            Func<bool> dirty = () => service.HasUnsavedChanges(form);
            dirty.Should().NotThrow().Which.Should().BeTrue();
            await save.Should().ThrowAsync<OperationCanceledException>().WithMessage(string.Format(Message, "Form1.Command1.Caption"));
            CheckUnwritten(files);
        }
        await CheckWarning("Form1.Command1.Caption");

        EditCaption(form, "ab");
        await service.SaveProject(project, false);
        File.ReadAllText(form.AbsolutePath!).Should().Contain("Caption         =   \"ab\"");
        File.ReadAllBytes(Path.Join(directory, "Form1.frx")).Should().Equal(files.Single(file => file.Path.EndsWith(".frx", StringComparison.Ordinal)).Bytes);
    }

    [Fact]
    public async Task An_ascii_caption_with_a_line_break_saves_its_record()
    {
        var (service, project, form) = await Open();
        EditCaption(form, "ab\r\ncd");
        form.Components[1].SetProperty(VBProperties.ToolTipTextProperty, "Safe");

        await service.SaveProject(project, false);

        File.ReadAllText(form.AbsolutePath!).Should().Contain("Caption         =   $\"Form1.frx\":0000");
        File.ReadAllText(form.AbsolutePath!).Should().Contain("ToolTipText     =   \"Safe\"");
        File.ReadAllBytes(Path.Join(directory, "Form1.frx")).Should().Equal(Convert.FromHexString("0600000061620D0A6364"));
        await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    // VB6 SP6 at 1252, #6771's 2026-12-14 oracle section: a record of the code page's bytes, the line break included.
    [Fact]
    public async Task A_caption_outside_ASCII_with_a_line_break_saves_its_record()
    {
        var (service, project, form) = await Open();
        form.TextEncoding = new Vb6TextEncoding(1252);
        EditCaption(form, "é\r\nx");

        await service.SaveProject(project, false);

        File.ReadAllText(form.AbsolutePath!).Should().Contain("Caption         =   $\"Form1.frx\":0000");
        File.ReadAllBytes(Path.Join(directory, "Form1.frx")).Should().Equal(Convert.FromHexString("04000000E90D0A78"));
        await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    // VB6 SP6, #6771 and oracle PR #6794.
    [Fact]
    public async Task A_menu_caption_with_a_line_break_saves_its_record()
    {
        var (service, project, form) = await Open();
        var menu = new ComponentInstance(MenuComponentClass.Instance, "mnuFile")
            .SetProperty(VBProperties.CaptionProperty, "ab\r\ncd");
        form.UpdateComponents([.. form.Components, menu]);

        await service.SaveProject(project, false);

        File.ReadAllText(form.AbsolutePath!).Should().Contain("Caption         =   $\"Form1.frx\":0000");
        File.ReadAllBytes(Path.Join(directory, "Form1.frx")).Should().Equal(Convert.FromHexString("0600000061620D0A6364"));
        await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    [Fact]
    public async Task An_ansi_encoding_refusal_leaves_both_form_files_unwritten()
    {
        var (service, project, form) = await Open(withRecord: true);
        form.TextEncoding = new Vb6TextEncoding(1252);
        var files = SnapshotProject();
        EditCaption(form, new string('A', 130) + "あ\r\n");

        service.HasUnsavedChanges(form).Should().BeTrue();
        Func<Task> save = () => service.SaveProject(project, false);
        var refusal = (await save.Should().ThrowAsync<SourceEncodingRefusal>()).Which;
        (refusal.Document, refusal.CodePage, refusal.Character).Should().Be(("Form1", 1252, "あ"));
        CheckUnwritten(files);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_later_edit_stays_pending_when_a_new_file_notification_yields(bool saveToDirectory)
    {
        var lsp = Substitute.For<ILspClient>();
        var (service, project, form) = await Open(lsp: lsp);
        EditCaption(form, "Before save");
        var announced = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lsp.DidCreateFilesAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            announced.TrySetResult();
            return resume.Task;
        });
        var target = Path.Join(directory, "copy");
        if (!saveToDirectory)
            project.Forms.Single(item => item.Name == "Form2").AbsolutePath = Path.Join(directory, "NewForm2.frm");

        var saving = saveToDirectory ? service.SaveProjectToDirectory(project, target) : service.SaveProject(project, false);
        try
        {
            (await Task.WhenAny(announced.Task, saving)).Should().BeSameAs(announced.Task);
            EditCaption(form, InvalidCaption);
        }
        finally
        {
            resume.TrySetResult();
        }
        await saving;

        var savedForm = Path.Join(saveToDirectory ? target : directory, "Form1.frm");
        File.ReadAllText(savedForm).Should().Contain("Caption         =   \"Before save\"");
        service.HasUnsavedChanges(form).Should().BeTrue();
        var files = SnapshotProject();
        Func<Task> nextSave = () => service.SaveProject(project, false);
        await nextSave.Should().ThrowAsync<OperationCanceledException>()
            .WithMessage(string.Format(Message, "Form1.Command1.Caption"));
        CheckUnwritten(files);
    }

    [Fact]
    public async Task Save_all_qualifies_duplicate_form_names_and_lists_every_place()
    {
        var (service, manager, _) = CreateService(windows, localization, events);
        var otherFolder = Directory.CreateDirectory(Path.Join(directory, "Other")).FullName;
        await service.OpenProject(WriteProject(directory, "P"));
        await service.OpenProject(WriteProject(otherFolder, "Q"));
        var groupPath = Path.Join(directory, "Group1.vbg");
        File.WriteAllText(groupPath, "VBGROUP 5.0\r\nProject=Other\\Q.vbp\r\nStartupProject=P.vbp\r\n");
        manager.CurrentGroup!.AbsolutePath = groupPath;
        var first = manager.LoadedProjects[0].Forms.Single(form => form.Name == "Form1");
        var second = manager.LoadedProjects[1].Forms.Single(form => form.Name == "Form1");
        EditCaption(first, InvalidCaption);
        first.Components[1].SetProperty(VBProperties.ToolTipTextProperty, "a\0b");
        EditCaption(second, InvalidCaption);
        var files = SnapshotProject();

        const string places = "P.Form1.Command1.Caption, P.Form1.Command1.ToolTipText, Q.Form1.Command1.Caption";
        Func<Task> save = () => service.SaveAllProjects(false);
        await save.Should().ThrowAsync<OperationCanceledException>().WithMessage(string.Format(Message, places));
        CheckUnwritten(files);
        await CheckWarning(places);
    }

    [AvaloniaFact]
    public async Task Automation_returns_the_refusal_from_the_dispatcher_without_a_dialog()
    {
        var (service, manager, dock) = CreateService(windows, localization, events);
        await service.OpenProject(WriteProject(directory, "P"));
        var files = SnapshotProject();
        using var context = new IdeContext(manager, dock, Substitute.For<ILspClient>(),
            null!, Substitute.For<IProjectRunnerService>(), service, events,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, localization, null!);

        var result = await new HexIdeTools(context).SetControlPropertyAsync("Form1", "Command1", "Caption", InvalidCaption);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain(string.Format(Message, "Form1.Command1.Caption"));
        CheckUnwritten(files);
        await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_contributed_project_uses_the_check_only_with_the_vb6_writer(bool builtInWriter)
    {
        var known = new FileBaselineStore();
        var (service, manager, _) = CreateService(windows, localization, events, known: known);
        var vb6 = new Vb6ProjectFileFormat();
        var ownWriter = Substitute.For<IFormFileFormat>();
        ownWriter.RenderForm(Arg.Any<FormDefinition>(), "Form1.frm").Returns(call =>
            new RenderedFile("Custom format\r\n" + call.Arg<FormDefinition>().Code, null));
        var addinType = new AddinProjectType("Probe")
        {
            FileNames = ["*.probe"],
            FormFormat = builtInWriter ? "vb6" : null,
            Forms = builtInWriter ? null : ownWriter,
        };
        var type = new ContributedProjectType(addinType, "probe", "Probe") { FindFormFormat = _ => vb6 };
        var format = new ContributedFormFormat(type, localization);
        var project = new ProjectDefinition(VBProjectType.EXE, "P")
        {
            AbsolutePath = WriteProject(directory, "P"),
            Format = vb6,
            FormFormat = format,
        };
        format.Project = project;
        manager.AddProject(project);
        var path = Path.Join(directory, "Form1.frm");
        var form = vb6.ReadForm(project, File.ReadAllText(path), null, Substitute.For<IDeserializeErrorSink>())!;
        form.AbsolutePath = path;
        known.Record(path, File.ReadAllBytes(path));   // as opening the project does
        project.AddForm(form);
        EditCaption(form, InvalidCaption);
        var files = SnapshotProject();

        if (builtInWriter)
        {
            Func<Task> save = () => service.SaveForm(form, false);
            await save.Should().ThrowAsync<OperationCanceledException>().WithMessage(string.Format(Message, "Form1.Command1.Caption"));
            CheckUnwritten(files);
            await CheckWarning("Form1.Command1.Caption");
        }
        else
        {
            (await service.SaveForm(form, false)).Should().BeTrue();
            File.ReadAllText(path).Should().StartWith("Custom format");
            await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
        }
    }
}
