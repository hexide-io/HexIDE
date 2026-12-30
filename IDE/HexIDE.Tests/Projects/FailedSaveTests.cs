using Avalonia.Platform.Storage;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Infrastructure;
using HexIDE.Localization;
using HexIDE.Recovery;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.VisualDesigner;
using static HexIDE.Tests.Projects.HeldOuterLineFormSaveTests;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A save the system refuses says so, once, whichever way it was asked for, and leaves the edit open and the file as it was.
/// It used to reach only the log, so Ctrl+S on a read-only file did nothing a person could see, and neither did Exit and Yes (#8465).
/// </summary>
public sealed class FailedSaveTests : IDisposable
{
    private const string Key = "Str.Dialog.Save.WriteFailed";
    private const string RealRefusal = "The refusals Windows makes: elsewhere, a rename replaces an open file, and HexIDE itself refuses a read-only one";
    private const string OwnRefusal = "Windows refuses a read-only file by itself, and the superuser may write to any";
    private const string Source = "Option Explicit\r\nSub Work()\r\nEnd Sub\r\n";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-failed-save-").FullName;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly Action closeWindow = Substitute.For<Action>();
    private readonly EventBus events = new();
    private FileStream? heldOpen;

    public static bool OnWindows => OperatingSystem.IsWindows();
    public static bool HexIdeRefuses => !OperatingSystem.IsWindows() && !Environment.IsPrivilegedProcess;

    public FailedSaveTests()
    {
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        localization.GetString(Key).Returns("Not saved: {0}");
        localization.GetString("Str.MakeProject.Failed").Returns("Not made: {0}");
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            call.Arg<SaveChangesViewModel>().Yes();
            return true;
        });
    }

    public void Dispose()
    {
        AtomicFileWriter.OpenStream.Value = null;
        heldOpen?.Dispose();
        foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(directory, recursive: true);
    }

    private string FileOf(string name) => Path.Join(directory, name);

    private async Task<(ProjectService Service, ProjectDefinition Project)> Open()
    {
        File.WriteAllText(FileOf("Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n" + Source);
        File.WriteAllText(FileOf("Module2.bas"), "Attribute VB_Name = \"Module2\"\r\n" + Source);
        File.WriteAllText(FileOf("P.vbp"),
            "Type=Exe\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module2.bas\r\nStartup=\"Sub Main\"\r\nName=\"P\"\r\n");
        var (service, manager, _) = CreateService(windows, localization, new EventBus());
        await service.OpenProject(FileOf("P.vbp"));
        return (service, manager.LoadedProjects.Single());
    }

    private static ModuleDefinition Edit(ProjectDefinition project, string name)
    {
        var module = project.Modules.Single(m => m.Name == name);
        module.UpdateCode(module.Code.Replace("End Sub", "    Debug.Print 1\r\nEnd Sub"));
        return module;
    }

    /// <summary>What a folder without write rights does, on every platform: the temporary file can't be made.</summary>
    private static void RefuseWritesTo(string path) =>
        AtomicFileWriter.OpenStream.Value = temporary => temporary.StartsWith(path + ".", StringComparison.Ordinal)
            ? throw new UnauthorizedAccessException($"Access to the path '{temporary}' is denied.")
            : new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);

    private async Task Save(string route, ProjectService service, ModuleDefinition module)
    {
        if (route == "exit")
        {
            // It doesn't throw: the window stays open instead.
            await MainWindowClose.ConfirmThenCloseAsync(Substitute.For<IProjectRunnerService>(), service, () => false,
                () => Task.CompletedTask, forceCloseWithoutPrompt: false, closeWindow);
            closeWindow.DidNotReceive().Invoke();
            return;
        }
        Func<Task> save = route switch
        {
            "document" => () => service.SaveModule(module, saveAs: false),
            "project" => () => service.SaveAllProjects(saveAs: false),
            "close" => () => service.UnloadAllProjects(),
            _ => throw new ArgumentOutOfRangeException(nameof(route)),
        };
        (await save.Should().ThrowAsync<Exception>()).Which
            .Should().Match(e => e is IOException || e is UnauthorizedAccessException, "whoever asked still learns of it");
    }

    private string[] Boxes() => windows.ReceivedCalls()
        .Where(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox))
        .Select(call => (string)call.GetArguments()[0]!).ToArray();

    private async Task CheckKept(ProjectService service, ModuleDefinition module, byte[] before)
    {
        var path = FileOf(module.Name + ".bas");
        File.ReadAllBytes(path).Should().Equal(before);
        Directory.GetFiles(directory, "*.tmp").Should().BeEmpty();
        module.Code.Should().Contain("Debug.Print 1");

        // Still counted as unsaved: with the cause gone, the project's own save writes it.
        AtomicFileWriter.OpenStream.Value = null;
        heldOpen?.Dispose();
        File.SetAttributes(path, FileAttributes.Normal);
        await service.SaveAllProjects(saveAs: false);
        File.ReadAllText(path).Should().Contain("Debug.Print 1");
        Boxes().Should().ContainSingle("the save that worked says nothing");
    }

    [AvaloniaTheory(Skip = RealRefusal, SkipUnless = nameof(OnWindows))]
    [InlineData("read-only", "document")]
    [InlineData("read-only", "project")]
    [InlineData("read-only", "close")]
    [InlineData("read-only", "exit")]
    [InlineData("held open", "document")]
    [InlineData("held open", "project")]
    [InlineData("held open", "close")]
    [InlineData("held open", "exit")]
    public async Task A_file_windows_wont_replace_is_named_once_and_the_edit_stays(string why, string route)
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        var path = FileOf("Module1.bas");
        var before = File.ReadAllBytes(path);
        if (why == "read-only")
            File.SetAttributes(path, FileAttributes.ReadOnly);
        else
            heldOpen = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        await Save(route, service, module);

        // The system's own words don't name the file, so the path goes above them.
        Boxes().Should().ContainSingle().Which.Should().StartWith("Not saved: " + path + "\n");
        await CheckKept(service, module, before);
    }

    // There a new file takes the old one's place whenever the folder may be written to, so HexIDE asks about the file itself (#8758).
    [AvaloniaTheory(Skip = OwnRefusal, SkipUnless = nameof(HexIdeRefuses))]
    [InlineData("document")]
    [InlineData("project")]
    [InlineData("close")]
    [InlineData("exit")]
    public async Task A_read_only_file_is_refused_on_linux_and_mac_too(string route)
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        var path = FileOf("Module1.bas");
        var before = File.ReadAllBytes(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        await Save(route, service, module);

        Boxes().Should().ContainSingle().Which.Should().Be($"Not saved: Access to the path '{path}' is denied.");
        await CheckKept(service, module, before);
    }

    [AvaloniaTheory(Skip = OwnRefusal, SkipUnless = nameof(HexIdeRefuses))]
    [InlineData("P.vbp")]
    [InlineData("Module2.bas")]
    public async Task A_read_only_file_with_nothing_to_write_keeps_no_other_from_being_saved(string readOnly)
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        File.SetAttributes(FileOf(readOnly), FileAttributes.ReadOnly);

        await service.SaveModule(module, saveAs: false);

        File.ReadAllText(FileOf("Module1.bas")).Should().Contain("Debug.Print 1");
        Boxes().Should().BeEmpty();
    }

    [AvaloniaFact(Skip = OwnRefusal, SkipUnless = nameof(HexIdeRefuses))]
    public async Task A_read_only_carried_file_is_refused_on_linux_and_mac_too()
    {
        var (_, project) = await Open();
        var path = FileOf("README.md");
        File.WriteAllText(path, "as it was");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        using var editor = new RelatedDocumentEditorViewModel(Substitute.For<HexIDE.Lsp.ILspClient>(), windows, localization,
                Substitute.For<ISettingsService>(), editors: null)
            .Initialize(new RelatedDocumentDefinition(project, "README.md", path));
        editor.WriteGate = (_, _) => Task.FromResult(true);
        editor.Document.Text = "typed";

        editor.Save();

        Boxes().Should().Equal($"README.md\n\nAccess to the path '{path}' is denied.");
        editor.IsDirty.Should().BeTrue();
        File.ReadAllText(path).Should().Be("as it was");
        Directory.GetFiles(directory).Select(Path.GetFileName).Should().NotContain(name => name!.StartsWith("README.md."));
    }

    [AvaloniaTheory]
    [InlineData("document")]
    [InlineData("project")]
    [InlineData("close")]
    [InlineData("exit")]
    public async Task A_folder_that_cant_be_written_in_is_said_once_without_the_temporary_name(string route)
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        var path = FileOf("Module1.bas");
        var before = File.ReadAllBytes(path);
        RefuseWritesTo(path);

        await Save(route, service, module);

        Boxes().Should().ContainSingle().Which.Should().Be($"Not saved: Access to the path '{path}' is denied.");
        await CheckKept(service, module, before);
    }

    [AvaloniaFact]
    public async Task A_file_written_before_the_failure_stays_written_and_only_the_other_is_named()
    {
        var (service, project) = await Open();
        Edit(project, "Module1");
        var second = Edit(project, "Module2");
        var before = File.ReadAllBytes(FileOf("Module2.bas"));
        RefuseWritesTo(FileOf("Module2.bas"));

        await Save("project", service, second);

        File.ReadAllText(FileOf("Module1.bas")).Should().Contain("Debug.Print 1");
        Boxes().Should().ContainSingle().Which.Should().Contain("Module2.bas").And.NotContain("Module1.bas");
        await CheckKept(service, second, before);
    }

    [AvaloniaFact]
    public async Task A_full_disk_is_said_with_the_files_name()
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        AtomicFileWriter.OpenStream.Value = _ => throw new IOException("There is not enough space on the disk.");

        await Save("document", service, module);

        Boxes().Should().Equal($"Not saved: {FileOf("Module1.bas")}\nThere is not enough space on the disk.");
    }

    [AvaloniaFact]
    public async Task A_carried_file_that_cant_be_written_is_said_once_by_a_save_and_once_by_a_close()
    {
        var (_, project) = await Open();
        var path = FileOf("README.md");
        File.WriteAllText(path, "as it was");
        using var editor = new RelatedDocumentEditorViewModel(Substitute.For<HexIDE.Lsp.ILspClient>(), windows, localization,
                Substitute.For<ISettingsService>(), editors: null)
            .Initialize(new RelatedDocumentDefinition(project, "README.md", path));
        editor.WriteGate = (_, _) => Task.FromResult(true);
        editor.Document.Text = "typed";
        AtomicFileWriter.OpenStream.Value = _ => throw new UnauthorizedAccessException("Access to the path is denied.");

        editor.Save();
        Boxes().Should().Equal("README.md\n\nAccess to the path is denied.");
        editor.IsDirty.Should().BeTrue();

        (await editor.ConfirmCloseAsync()).Should().BeFalse("the tab stays, with its text");
        Boxes().Should().HaveCount(2);
        File.ReadAllText(path).Should().Be("as it was");

        AtomicFileWriter.OpenStream.Value = null;
        editor.Save();
        File.ReadAllText(path).Should().Be("typed");
        editor.IsDirty.Should().BeFalse();
        Boxes().Should().HaveCount(2, "the save that worked says nothing");
    }

    [AvaloniaFact]
    public async Task Automation_gets_the_failure_and_no_box()
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        RefuseWritesTo(FileOf("Module1.bas"));

        var save = () => service.SaveModule(module, saveAs: false, interactive: false);

        await save.Should().ThrowAsync<UnauthorizedAccessException>();
        Boxes().Should().BeEmpty();
    }

    // Saving a project file's own text reloads the project, which first offers to save the members it would lose. That save
    // runs inside the other.
    [AvaloniaFact]
    public async Task A_save_inside_another_is_said_once()
    {
        var (service, project) = await Open();
        var before = File.ReadAllBytes(FileOf("P.vbp"));
        Edit(project, "Module1");
        RefuseWritesTo(FileOf("Module1.bas"));

        var save = () => service.ApplyProjectFileText(project, File.ReadAllText(FileOf("P.vbp")) + "Title=\"Typed\"\r\n", before,
            () => Task.FromResult(true));

        await save.Should().ThrowAsync<UnauthorizedAccessException>();
        Boxes().Should().ContainSingle().Which.Should().StartWith("Not saved: ");
        File.ReadAllBytes(FileOf("P.vbp")).Should().Equal(before);
    }

    [AvaloniaFact]
    public async Task A_make_that_cant_write_says_it_in_its_own_words_only()
    {
        var (service, project) = await Open();
        service.WithMaker(directory);
        var standalone = Path.Join(directory, "standalone");
        Directory.CreateDirectory(standalone);
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(FileOf("Made.exe"));
        AtomicFileWriter.OpenStream.Value = _ => throw new IOException("There is not enough space on the disk.");

        var make = () => service.MakeProject(project);

        await make.Should().ThrowAsync<IOException>();
        Boxes().Should().Equal("Not made: There is not enough space on the disk.");
    }

    // ── A fault of HexIDE's own ─────────────────────────────

    /// <summary>
    /// A project whose form can't be written: it holds the same control twice. The writer refuses that on purpose, rather than
    /// write a corrupt file, so no repair elsewhere takes it away. Any fault there will do: the one behind #8541 was a Tag that
    /// undoing had set back to nothing.
    /// </summary>
    private async Task<(ProjectService Service, ProjectDefinition Project, FormDefinition Form)> OpenWithAFormThatCantBeWritten(bool yet = true)
    {
        File.WriteAllText(FileOf("Form1.frm"), """
            VERSION 5.00
            Begin VB.Form Form1 
               Caption         =   "Form1"
               ClientHeight    =   3015
               ClientLeft      =   120
               ClientTop       =   465
               ClientWidth     =   4560
               LinkTopic       =   "Form1"
               ScaleHeight     =   3015
               ScaleWidth      =   4560
               StartUpPosition =   3  'Windows Default
            End
            Attribute VB_Name = "Form1"
            Attribute VB_GlobalNameSpace = False
            Attribute VB_Creatable = False
            Attribute VB_PredeclaredId = True
            Attribute VB_Exposed = False
            """.ReplaceLineEndings("\r\n") + "\r\n");
        File.WriteAllText(FileOf("Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n" + Source);
        File.WriteAllText(FileOf("P.vbp"), "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n");
        var (service, manager, _) = CreateService(windows, localization, new EventBus());
        await service.OpenProject(FileOf("P.vbp"));
        var project = manager.LoadedProjects.Single();
        var form = project.Forms.Single();
        if (yet) Break(form);
        return (service, project, form);
    }

    private static void Break(FormDefinition form)
    {
        var label = new ComponentInstance(LabelComponentClass.Instance, "Label1");
        form.UpdateComponents([.. form.Components, label, label]);
    }

    // The form is written every five seconds. Then the designer does something wrong to it, and the next copy can't be made: the one from
    // before was thrown away for that, with everything typed in the form since the last save.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_form_that_cant_be_written_any_more_keeps_its_last_backup(bool withAnotherFile)
    {
        var (service, project, form) = await OpenWithAFormThatCantBeWritten(yet: false);
        var root = FileOf("recovery");
        var recovery = new RecoveryService(service, Substitute.For<IClock>(), () => RecoveryRun.Begin(root, 4242, DateTime.UtcNow));
        recovery.Begin().Should().BeTrue();
        form.UpdateCode("' an hour of work\r\n");
        await recovery.Capture();
        service.NotCopied.Should().BeEmpty();

        Break(form);
        if (withAnotherFile) project.Modules.Single().UpdateCode("' and this\r\n");
        await recovery.Capture();
        await recovery.Capture();

        var run = PendingRun.Find(root, null, (_, _) => false, DateTime.UtcNow).Should().ContainSingle().Which;
        var kept = run.Read(run.Projects.Single()).Documents.Where(document => document.Content is not null).ToDictionary(document => document.Name, document => document.Content!.Text);
        run.Dispose();
        kept.Should().ContainKey("Form1").WhoseValue.Should().Contain("' an hour of work");
        kept.ContainsKey("Module1").Should().Be(withAnotherFile);
        service.NotCopied.Should().Equal([(project, "Form1.frm")], "its copy is an older one, and it's named once however often it's tried");
    }

    // Saved, or put back as it was: then there's nothing to keep, whatever becomes of the form afterwards.
    [AvaloniaFact]
    public async Task A_form_whose_edit_was_undone_leaves_no_backup_behind()
    {
        var (service, _, form) = await OpenWithAFormThatCantBeWritten(yet: false);
        var before = form.Code;
        form.UpdateCode("' given up\r\n");
        service.CaptureUnsavedWork().Should().ContainSingle();
        form.UpdateCode(before);
        service.CaptureUnsavedWork().Should().BeEmpty();

        Break(form);

        service.CaptureUnsavedWork().SelectMany(project => project.Documents).Should().NotContain(document => document.Content != null);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_form_that_was_saved_leaves_no_backup_behind(bool backedUpSince)
    {
        var (service, _, form) = await OpenWithAFormThatCantBeWritten(yet: false);
        form.UpdateCode("' saved\r\n");
        service.CaptureUnsavedWork().Should().ContainSingle();
        (await service.SaveForm(form, saveAs: false)).Should().BeTrue();
        if (backedUpSince) service.CaptureUnsavedWork().Should().BeEmpty();

        Break(form);

        service.CaptureUnsavedWork().SelectMany(project => project.Documents).Should().NotContain(document => document.Content != null, "the last copy there was had been saved");
    }

    [AvaloniaTheory]
    [InlineData("form")]
    [InlineData("project")]
    [InlineData("close")]
    [InlineData("close one")]
    [InlineData("exit")]
    public async Task A_form_hexide_cant_write_is_named_once_and_nothing_goes_on(string route)
    {
        var (service, project, form) = await OpenWithAFormThatCantBeWritten();
        Edit(project, "Module1");
        var before = Directory.GetFiles(directory).ToDictionary(file => file, File.ReadAllBytes);

        if (route == "exit")
            await Save(route, service, project.Modules.Single());
        else
        {
            Func<Task> save = route switch
            {
                "form" => () => service.SaveForm(form, saveAs: false),
                "project" => () => service.SaveAllProjects(saveAs: false),
                "close" => () => service.UnloadAllProjects(),
                _ => () => service.UnloadProject(project),
            };
            await save.Should().ThrowAsync<InvalidOperationException>("whoever asked still learns of it");
        }

        Boxes().Should().ContainSingle().Which.Should().StartWith("Not saved: " + FileOf("Form1.frm") + "\n");
        Directory.GetFiles(directory).Should().BeEquivalentTo(before.Keys);
        foreach (var (file, bytes) in before)
            File.ReadAllBytes(file).Should().Equal(bytes);
        project.Modules.Single().Code.Should().Contain("Debug.Print 1");
        service.HasUnsavedChanges(form).Should().BeTrue("what it holds can't be compared, so nobody may close it unasked");
    }

    private const string Broken = "' its gauge is broken";

    /// <summary>A project with one form or UserControl that can't be written from the start: its control throws something made up (#9238).</summary>
    private async Task<(ProjectService Service, ProjectDefinition Project, FormDefinition Designer)> OpenWithADesignerThatThrows(string file, string name = "Gauge1")
    {
        var control = file.EndsWith(".ctl", StringComparison.Ordinal);
        File.WriteAllText(FileOf(file), DesignerFile(control, name, Broken));
        File.WriteAllText(FileOf("Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n" + Source);
        File.WriteAllText(FileOf("P.vbp"), $"Type=Exe\r\n{(control ? "UserControl" : "Form")}={file}\r\nModule=Module1; Module1.bas\r\nStartup=\"Sub Main\"\r\nName=\"P\"\r\n");
        localization.GetString("Str.Dialog.UnfaithfulSave.Body.One").Returns("Left as it was: {0}");
        var (service, manager, _) = CreateService(windows, localization, events, types: Vb6Types.ThatThrowAt(Broken, "the gauge is broken"));
        await service.OpenProject(FileOf("P.vbp"));
        var project = manager.LoadedProjects.Single();
        return (service, project, control ? project.Modules.Single(m => m.Kind == ModuleKind.UserControl).FormPart! : project.Forms.Single());
    }

    private static string DesignerFile(bool control, string name, string code) =>
        $"VERSION 5.00\r\nBegin {(control ? "VB.UserControl" : "VB.Form")} Gauge1 \r\n   ClientHeight    =   3015\r\n   ClientWidth     =   4560\r\n"
        + "   Begin VB.CommandButton Command1 \r\n      Caption         =   \"One\"\r\n      Height          =   495\r\n      Left            =   240\r\n"
        + "      TabIndex        =   0\r\n      Top             =   240\r\n      Width           =   1215\r\n   End\r\n"
        + $"End\r\nAttribute VB_Name = \"{name}\"\r\nAttribute VB_Exposed = False\r\n{code}\r\n";

    // It ended the opening of the project. Every file after it counted as unsaved, and the save stopped at it before it wrote any (#9238).
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Gauge1.frm", "Gauge1")]
    [InlineData("Gauge1.frm", "Another name")]
    [InlineData("Gauge1.ctl", "Gauge1")]
    public async Task A_form_that_cant_be_written_as_it_was_read_is_read_only_and_the_others_are_saved(string file, string name)
    {
        var (service, project, designer) = await OpenWithADesignerThatThrows(file, name);
        var before = File.ReadAllBytes(FileOf(file));
        var module = project.Modules.Single(m => m.Name == "Module1");

        designer.CanSaveFaithfully.Should().BeFalse();
        designer.UnfaithfulSaveReason.Should().Be("the gauge is broken");
        project.Forms.Should().NotContain(form => service.HasUnsavedChanges(form));
        project.Modules.Should().NotContain(m => service.HasUnsavedChanges(m));
        service.HasUnsavedChanges(project).Should().BeFalse();
        service.CaptureUnsavedWork().Should().BeEmpty();
        service.NotCopied.Should().BeEmpty();

        Edit(project, "Module1");
        service.HasUnsavedChanges(module).Should().BeTrue();
        windows.ClearReceivedCalls();
        await service.SaveAllProjects(saveAs: false);

        File.ReadAllText(FileOf("Module1.bas")).Should().Contain("Debug.Print 1");
        File.ReadAllBytes(FileOf(file)).Should().Equal(before);
        Boxes().Should().BeEmpty("nobody has changed the form");
    }

    /// <summary>Selects a form's control as somebody does, and gives it a caption in the Properties window.</summary>
    internal static void SetCaption(FormEditViewModel designer, string control, string caption, IEventBus events, IWindowManager windows,
        ILocalizationService localization)
    {
        var dock = Substitute.For<IDocumentDockService>();
        var properties = new PropertiesToolViewModel(dock, events, windows, localization);
        designer.SelectedComponent = designer.AllComponents.Single(c => c.Name == control);
        dock.ActiveDocument.Returns(designer);
        dock.PropertyChanged += Raise.Event<System.ComponentModel.PropertyChangedEventHandler>(dock,
            new System.ComponentModel.PropertyChangedEventArgs(nameof(dock.ActiveDocument)));
        properties.Properties.OfType<PropertyViewModel>().Single(row => row.Name == "Caption").Value = caption;
    }

    // Read-only turns off its surface and its code window. The Properties window and the menus go on changing it, and it never counted
    // as changed, so closing lost that without a question (#9238).
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Gauge1.frm", "a caption")]
    [InlineData("Gauge1.ctl", "a caption")]
    [InlineData("Gauge1.frm", "a control deleted")]
    [InlineData("Gauge1.ctl", "Lock Controls")]
    [InlineData("Gauge1.ctl", "a new name")]
    public async Task A_form_that_cant_be_written_counts_as_changed_from_its_first_change_on(string file, string change)
    {
        var (service, project, form) = await OpenWithADesignerThatThrows(file);
        var before = File.ReadAllBytes(FileOf(file));
        bool Unsaved() => form.OwningModule is { } module ? service.HasUnsavedChanges(module) : service.HasUnsavedChanges(form);
        using var designer = new FormEditViewModel(null!, events, service, null!, windows, Substitute.For<ISettingsService>(), localization)
            .Initialize(form);
        events.Publish(new ApplyAllUnsavedChangesEvent());
        Unsaved().Should().BeFalse("it has only been looked at");
        designer.IsModified.Should().BeFalse();

        switch (change)
        {
            case "a caption": SetCaption(designer, "Command1", "Typed", events, windows, localization); break;
            case "a control deleted":
                designer.SelectedComponent = designer.AllComponents.Single(c => c.Name == "Command1");
                designer.DeleteSelected();
                break;
            case "Lock Controls": designer.ToggleLockControls(); break;
            default: ModuleRename.Apply(form.OwningModule!, "Gauge2", events); break;
        }

        Unsaved().Should().BeTrue();
        if (change != "a new name") designer.IsModified.Should().BeTrue();
        form.CanSaveFaithfully.Should().BeFalse();

        // Nothing can make a copy of it, and the others' are made all the same.
        Edit(project, "Module1");
        service.CaptureUnsavedWork().Single().Documents.Where(d => d.Content is not null).Select(d => d.Name).Should().Equal("Module1");
        service.NotCopied.Should().Equal([(project, file)]);

        windows.ClearReceivedCalls();
        await service.SaveAllProjects(saveAs: false);
        File.ReadAllText(FileOf("Module1.bas")).Should().Contain("Debug.Print 1");
        File.ReadAllBytes(FileOf(file)).Should().Equal(before);
        var name = change == "a new name" ? "Gauge2" : "Gauge1";
        Boxes().Should().Equal($"Left as it was:   \u2022 {name}: the gauge is broken");
        Unsaved().Should().BeTrue("what was changed is nowhere but here");

        string[] asked = [];
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            asked = [.. call.Arg<SaveChangesViewModel>().ChangedFiles.Select(changed => changed.Name)];
            call.Arg<SaveChangesViewModel>().Cancel();
            return false;
        });
        var close = () => service.UnloadAllProjects();
        await close.Should().ThrowAsync<OperationCanceledException>("the answer was Cancel");
        asked.Should().Equal(name);

        (form.OwningModule is { } control ? await service.ReloadModuleFromDisk(control) : await service.ReloadFormFromDisk(form)).Should().BeTrue();
        Unsaved().Should().BeFalse("what its file holds is what it holds again");
    }

    // A save wrote the citation as the tab's caption and deleted the companion with the text in it (#6731). No way out of the IDE does now.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Gauge1.frm")]
    [InlineData("Gauge1.ctl")]
    public async Task A_form_whose_text_a_save_would_lose_keeps_its_files_whatever_is_done_with_it(string file)
    {
        var control = file.EndsWith(".ctl", StringComparison.Ordinal);
        var binary = control ? "Gauge1.ctx" : "Gauge1.frx";
        File.WriteAllText(FileOf(file), DesignerFile(control, "Gauge1", "' code").Replace("End\r\nAttribute VB_Name",
            "   Begin MSComctlLib.TabStrip Strip1 \r\n      Height          =   495\r\n      Left            =   240\r\n      TabIndex        =   1\r\n"
            + "      Top             =   900\r\n      Width           =   1215\r\n      _ExtentX        =   2143\r\n      _ExtentY        =   873\r\n"
            + "      _Version        =   393216\r\n      BeginProperty Tabs {1EFB6598-857C-11D1-B16A-00C0F0283628} \r\n         NumTabs         =   1\r\n"
            + "         BeginProperty Tab1 {1EFB659A-857C-11D1-B16A-00C0F0283628} \r\n            Caption         =   $\"" + binary + "\":0000\r\n"
            + "            ImageVarType    =   2\r\n         EndProperty\r\n      EndProperty\r\n   End\r\nEnd\r\nAttribute VB_Name"));
        File.WriteAllBytes(FileOf(binary), [6, 0, 0, 0, .. "ab\r\ncd"u8]);
        File.WriteAllText(FileOf("P.vbp"), $"Type=Exe\r\n{(control ? "UserControl" : "Form")}={file}\r\nStartup=\"Sub Main\"\r\nName=\"P\"\r\n");
        localization.GetString("Str.Dialog.UnfaithfulSave.Body.One").Returns("Left as it was: {0}");
        var (service, manager, _) = CreateService(windows, localization, events);
        service.WithMaker(directory);
        Directory.CreateDirectory(FileOf("standalone"));
        File.WriteAllText(Path.Join(FileOf("standalone"), Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(FileOf("Copy" + Path.GetExtension(file)));
        await service.OpenProject(FileOf("P.vbp"));
        var project = manager.LoadedProjects.Single();
        var form = control ? project.Modules.Single().FormPart! : project.Forms.Single();
        var before = Directory.GetFiles(directory, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        bool Unsaved() => form.OwningModule is { } module ? service.HasUnsavedChanges(module) : service.HasUnsavedChanges(form);
        Task<bool> SaveIt(bool saveAs) => form.OwningModule is { } module ? service.SaveModule(module, saveAs) : service.SaveForm(form, saveAs);
        const string why = "Saving this form would lose the text of Strip1's Tab1.Caption, which is in the form's .frx file. "
            + "HexIDE can't read it from there yet, so it leaves the form's files as they are (#6731).";
        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveReason.Should().Be(why);
        Unsaved().Should().BeFalse();
        Boxes().Should().BeEmpty();

        using var designer = new FormEditViewModel(null!, events, service, null!, windows, Substitute.For<ISettingsService>(), localization).Initialize(form);
        designer.WhyReadOnly.Should().Be(why);
        SetCaption(designer, "Command1", "Typed", events, windows, localization);

        Unsaved().Should().BeTrue();
        (await SaveIt(saveAs: false)).Should().BeFalse();
        (await SaveIt(saveAs: true)).Should().BeFalse();
        await service.SaveAllProjects(saveAs: false);
        Boxes().Should().HaveCount(3).And.AllBe($"Left as it was:   \u2022 Gauge1: {why}");
        service.CaptureUnsavedWork().SelectMany(captured => captured.Documents).Should().NotContain(document => document.Content != null);
        service.NotCopied.Should().Equal([(project, file)]);
        var make = () => service.MakeProject(project, FileOf("Made.exe"));
        await make.Should().ThrowAsync<OperationCanceledException>();
        Boxes().Should().HaveCount(4).And.AllBe($"Left as it was:   \u2022 Gauge1: {why}");
        var refused = "";
        (await service.PrepareVb6BuildAsync(project, FileOf("Made.exe"), _ => Task.FromResult(true), (whyNot, _) => refused = whyNot)).Should().BeNull();
        refused.Should().Be($"HexIDE can't write Gauge1 ({why}) as they were read, so nothing was written");
        Unchanged();

        // Its companion is changed outside, and the form is read again. The banner over it hears of that.
        List<string?> raised = [];
        designer.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        before[FileOf(binary)] = [6, 0, 0, 0, .. "xy\r\nzz"u8];
        File.WriteAllBytes(FileOf(binary), before[FileOf(binary)]);
        (form.OwningModule is { } owner ? await service.ReloadModuleFromDisk(owner) : await service.ReloadFormFromDisk(form)).Should().BeTrue();
        form.CanSaveFaithfully.Should().BeFalse();
        designer.ReloadFromModel();   // as the file watcher does
        raised.Should().Contain(nameof(designer.WhyReadOnly));
        designer.WhyReadOnly.Should().Be(why);
        Unsaved().Should().BeFalse();
        (await SaveIt(saveAs: false)).Should().BeFalse();
        Unchanged();

        void Unchanged()
        {
            Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Should().BeEquivalentTo(before.Keys);
            foreach (var (path, bytes) in before)
                File.ReadAllBytes(path).Should().Equal(bytes);
        }
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Gauge1.frm")]
    [InlineData("Gauge1.ctl")]
    public async Task Saving_a_form_that_cant_be_written_as_it_was_read_says_why(string file)
    {
        var (service, project, designer) = await OpenWithADesignerThatThrows(file);
        var before = File.ReadAllBytes(FileOf(file));

        var saved = designer.OwningModule is { } module ? await service.SaveModule(module, saveAs: false) : await service.SaveForm(designer, saveAs: false);

        saved.Should().BeFalse();
        Boxes().Should().Equal("Left as it was:   \u2022 Gauge1: the gauge is broken");
        File.ReadAllBytes(FileOf(file)).Should().Equal(before);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task Its_reason_isnt_said_again_once_the_form_is_refused_for_another()
    {
        var (service, _, form) = await OpenWithADesignerThatThrows("Gauge1.frm");
        await service.SaveForm(form, saveAs: false);
        // A ListBox can't hold a control, so this form is refused too, by its reader.
        File.WriteAllText(FileOf("Gauge1.frm"), DesignerFile(false, "Gauge1", "' mended").Replace("End\r\nAttribute VB_Name",
            "   Begin VB.ListBox List1 \r\n      Begin VB.CommandButton Command1 \r\n      End\r\n   End\r\nEnd\r\nAttribute VB_Name"));
        (await service.ReloadFormFromDisk(form)).Should().BeTrue();

        (await service.SaveForm(form, saveAs: false)).Should().BeFalse();

        Boxes().Should().HaveCount(2).And.EndWith("Left as it was:   \u2022 Gauge1");
    }

    // The verdict is on what the file held, so it goes when the file is read again and can be written.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Gauge1.frm")]
    [InlineData("Gauge1.ctl")]
    public async Task A_form_that_can_be_written_after_all_once_its_file_is_read_again_is_no_longer_read_only(string file)
    {
        var (service, project, designer) = await OpenWithADesignerThatThrows(file);
        File.WriteAllText(FileOf(file), DesignerFile(designer.OwningModule is not null, "Gauge1", "' mended"));

        var read = designer.OwningModule is { } module ? await service.ReloadModuleFromDisk(module) : await service.ReloadFormFromDisk(designer);

        read.Should().BeTrue();
        designer.CanSaveFaithfully.Should().BeTrue();
        bool Unsaved() => designer.OwningModule is { } owner ? service.HasUnsavedChanges(owner) : service.HasUnsavedChanges(designer);
        Unsaved().Should().BeFalse();
        if (designer.OwningModule is { } edited) edited.UpdateCode(edited.Code + "' typed\r\n");
        else designer.UpdateCode(designer.Code + "' typed\r\n");
        Unsaved().Should().BeTrue();
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task A_form_added_to_a_project_that_cant_be_written_as_it_was_read_is_added_read_only()
    {
        var (service, project, _) = await OpenWithADesignerThatThrows("Gauge1.ctl");
        File.WriteAllText(FileOf("Form2.frm"), DesignerFile(false, "Form2", Broken).Replace("VB.Form Gauge1", "VB.Form Form2"));

        var added = await service.AddExistingForm(project, FileOf("Form2.frm"));

        added.Document.Should().BeSameAs(project.Forms.Single());
        added.Document!.CanSaveFaithfully.Should().BeFalse();
        service.HasUnsavedChanges(added.Document).Should().BeFalse();
    }

    // Nothing is known that throws there, and these don't go read-only: they count as changed, so nobody closes them unasked.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("module")]
    [InlineData("project file")]
    public async Task A_module_or_project_file_that_cant_be_written_as_it_was_read_doesnt_end_the_opening(string which)
    {
        File.WriteAllText(FileOf("Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n" + (which == "module" ? Broken + "\r\n" : "") + Source);
        File.WriteAllText(FileOf("Module2.bas"), "Attribute VB_Name = \"Module2\"\r\n" + Source);
        File.WriteAllText(FileOf("P.vbp"),
            "Type=Exe\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module2.bas\r\nStartup=\"Sub Main\"\r\nName=\"Gauges\"\r\n");
        var events = new EventBus();
        var opened = 0;
        events.Subscribe<ProjectOpenedEvent>(_ => opened++);
        var (service, manager, _) = CreateService(windows, localization, events,
            types: Vb6Types.ThatThrowAt(which == "module" ? Broken : "Gauges", "the gauge is broken"));

        await service.OpenProject(FileOf("P.vbp"));

        opened.Should().Be(1);
        var project = manager.LoadedProjects.Single();
        service.HasUnsavedChanges(project).Should().Be(which != "module");
        service.HasUnsavedChanges(project.Modules.Single(module => module.Name == "Module1")).Should().Be(which == "module");
        service.HasUnsavedChanges(project.Modules.Single(module => module.Name == "Module2")).Should().BeFalse();
        (await service.SaveModule(Edit(project, "Module2"), saveAs: false)).Should().BeTrue();
        File.ReadAllText(FileOf("Module2.bas")).Should().Contain("Debug.Print 1");
    }

    [AvaloniaTheory]
    [InlineData("module")]
    [InlineData("project file")]
    public async Task A_module_or_project_file_hexide_cant_write_is_asked_about_and_named_too(string which)
    {
        var (service, project) = await Open();
        if (which == "module")
            project.Modules.Single(module => module.Name == "Module1").UpdateCode(null!);
        else
            project.UnknownPreSectionLines.Add((0, null!));
        var asked = new List<string>();
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            asked.AddRange(call.Arg<SaveChangesViewModel>().ChangedFiles.Select(file => file.Name));
            call.Arg<SaveChangesViewModel>().Yes();
            return true;
        });

        await MainWindowClose.ConfirmThenCloseAsync(Substitute.For<IProjectRunnerService>(), service, () => false,
            () => Task.CompletedTask, forceCloseWithoutPrompt: false, closeWindow);

        closeWindow.DidNotReceive().Invoke();
        asked.Should().ContainSingle();
        Boxes().Should().ContainSingle().Which.Should()
            .StartWith("Not saved: " + FileOf(which == "module" ? "Module1.bas" : "P.vbp") + "\n");
    }

    [AvaloniaFact]
    public async Task Exit_and_no_still_closes_with_such_a_form()
    {
        var (service, _, _) = await OpenWithAFormThatCantBeWritten();
        var asked = new List<string>();
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            asked.AddRange(call.Arg<SaveChangesViewModel>().ChangedFiles.Select(file => file.Name));
            call.Arg<SaveChangesViewModel>().No();
            return true;
        });

        await MainWindowClose.ConfirmThenCloseAsync(Substitute.For<IProjectRunnerService>(), service, () => false,
            () => Task.CompletedTask, forceCloseWithoutPrompt: false, closeWindow);

        asked.Should().ContainSingle().Which.Should().Contain("Form1");
        closeWindow.Received(1).Invoke();
        Boxes().Should().BeEmpty();
    }

    // --- A member HexIDE can't reproduce, so that the save leaves it out (#8837) ---

    private const string NotReproduced = "Str.Dialog.UnfaithfulSave.Body.One";

    // Its picture is in a .frx that isn't there, so writing it would lose the picture.
    private async Task<(ProjectService Service, IProjectManager Manager, ProjectDefinition Project)> OpenWithAMissingPicture(string kind)
    {
        var (root, file, line) = kind == "form" ? ("Form", "Shown.frm", "Form=Shown.frm") : ("UserControl", "Shown.ctl", "UserControl=Shown.ctl");
        File.WriteAllText(FileOf(file), $"""
            VERSION 5.00
            Begin VB.{root} Shown
               ClientHeight    =   3015
               ClientWidth     =   4560
               ScaleHeight     =   3015
               ScaleWidth      =   4560
               Begin VB.PictureBox Picture1
                  Height          =   495
                  Left            =   120
                  Picture         =   "{Path.ChangeExtension(file, kind == "form" ? ".frx" : ".ctx")}":0000
                  Top             =   120
                  Width           =   1215
               End
            End
            Attribute VB_Name = "Shown"
            Attribute VB_GlobalNameSpace = False
            Attribute VB_Creatable = {(kind == "form" ? "False" : "True")}
            Attribute VB_PredeclaredId = {(kind == "form" ? "True" : "False")}
            Attribute VB_Exposed = False
            """.ReplaceLineEndings("\r\n") + "\r\n");
        File.WriteAllText(FileOf("Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n" + Source);
        File.WriteAllText(FileOf("P.vbp"), $"Type=Exe\r\n{line}\r\nModule=Module1; Module1.bas\r\nName=\"P\"\r\n");
        // The real manager: one that never lets a project go would keep every project open.
        var events = new EventBus();
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<BaseEditorWindowViewModel>());
        var manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        var service = new ProjectService(() => throw new InvalidOperationException(), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), Substitute.For<IUserSidecarService>(),
            new FileBaselineStore(), localization, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), documents: dock);
        await service.OpenProject(FileOf("P.vbp"));
        var project = manager.LoadedProjects.Single();
        PartOf(project).CanSaveFaithfully.Should().BeFalse("the test is about one HexIDE can't reproduce");
        windows.ClearReceivedCalls();
        return (service, manager, project);
    }

    private static FormDefinition PartOf(ProjectDefinition project) =>
        project.Forms.SingleOrDefault() ?? project.Modules.Single(module => module.Name == "Shown").FormPart!;

    // What the designer does: it takes a change to such a form, under a banner that says it won't be saved.
    private static void AddLabel(ProjectDefinition project) =>
        PartOf(project).UpdateComponents([.. PartOf(project).Components, new ComponentInstance(LabelComponentClass.Instance, "Label1")]);

    private static bool HasLabel(ProjectDefinition project) => PartOf(project).Components.Any(component => component.BaseClass is LabelComponentClass);

    private async Task Close(string route, ProjectService service, ProjectDefinition project)
    {
        switch (route)
        {
            case "exit":
                await MainWindowClose.ConfirmThenCloseAsync(Substitute.For<IProjectRunnerService>(), service, () => false,
                    () => Task.CompletedTask, forceCloseWithoutPrompt: false, closeWindow);
                break;
            case "close":
                await service.UnloadAllProjects();
                break;
            case "close one":
                await service.UnloadProject(project);
                break;
            case "project file text":
                await service.ApplyProjectFileText(project, File.ReadAllText(FileOf("P.vbp")) + "Title=\"New\"\r\n",
                    File.ReadAllBytes(FileOf("P.vbp")), () => Task.FromResult(true));
                break;
            default:
                project.Name = "Ours";
                File.AppendAllText(FileOf("P.vbp"), "Title=\"Theirs\"\r\n");
                windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
                {
                    call.Arg<FileConflictViewModel>().ReloadAll();
                    return true;
                });
                await service.SaveProject(project, saveAs: false);
                break;
        }
    }

    [AvaloniaTheory]
    [InlineData("form", "close")]
    [InlineData("form", "close one")]
    [InlineData("form", "exit")]
    [InlineData("form", "reload")]
    [InlineData("form", "project file text")]
    [InlineData("UserControl", "close one")]
    [InlineData("UserControl", "exit")]
    public async Task Closing_with_Yes_stays_open_while_a_change_can_t_be_saved(string kind, string route)
    {
        var (service, manager, project) = await OpenWithAMissingPicture(kind);
        AddLabel(project);
        Edit(project, "Module1");
        var file = FileOf(kind == "form" ? "Shown.frm" : "Shown.ctl");
        var before = File.ReadAllBytes(file);

        var close = () => Close(route, service, project);

        if (route == "exit")
            await close();
        else
            await close.Should().ThrowAsync<OperationCanceledException>();
        closeWindow.DidNotReceive().Invoke();
        manager.LoadedProjects.Should().HaveCount(1);
        ReferenceEquals(manager.LoadedProjects.Single(), project).Should().BeTrue("it isn't opened again either");
        HasLabel(project).Should().BeTrue();
        File.ReadAllBytes(file).Should().Equal(before);
        File.ReadAllText(FileOf("Module1.bas")).Should().Contain("Debug.Print 1", "what can be saved is");
        File.ReadAllText(FileOf("P.vbp")).Should().NotContain("Title=\"New\"");
        Boxes().Should().ContainSingle().Which.Should().StartWith(NotReproduced);
    }

    [AvaloniaTheory]
    [InlineData("close")]
    [InlineData("close one")]
    [InlineData("exit")]
    [InlineData("reload")]
    [InlineData("project file text")]
    public async Task Closing_with_No_goes_on_without_the_change(string route)
    {
        var (service, manager, project) = await OpenWithAMissingPicture("form");
        AddLabel(project);
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            call.Arg<SaveChangesViewModel>().No();
            return true;
        });

        if (route == "reload")
            // The save that found the change saves nothing. The project is opened again.
            await FluentActions.Awaiting(() => Close(route, service, project)).Should().ThrowAsync<OperationCanceledException>();
        else
            await Close(route, service, project);

        manager.LoadedProjects.Contains(project).Should().BeFalse();
        manager.LoadedProjects.Should().HaveCount(route is "reload" or "project file text" ? 1 : 0);
        // The save that finds the project file changed names the form by itself.
        Boxes().Should().HaveCount(route == "reload" ? 1 : 0);
    }

    // Its code window takes no typing. A restore can still put back what was typed while the .frx was there.
    [AvaloniaFact]
    public async Task Code_that_a_restore_put_into_such_a_form_isn_t_lost_on_closing()
    {
        var (service, manager, project) = await OpenWithAMissingPicture("form");
        var form = project.Forms.Single();
        var text = File.ReadAllText(FileOf("Shown.frm"));
        service.ApplyRecovered(form, new UnsavedFile("Shown.frm", text + "Public Sub Typed()\r\nEnd Sub\r\n")).Should().BeTrue();

        var close = () => service.UnloadProject(project);

        await close.Should().ThrowAsync<OperationCanceledException>();
        manager.LoadedProjects.Should().ContainSingle().Which.Forms.Single().Code.Should().Contain("Typed");
        Boxes().Should().ContainSingle().Which.Should().StartWith(NotReproduced);
    }

    [AvaloniaFact]
    public async Task Automation_gets_such_a_fault_and_no_box()
    {
        var (service, _, form) = await OpenWithAFormThatCantBeWritten();

        var save = () => service.SaveForm(form, saveAs: false, interactive: false);

        await save.Should().ThrowAsync<InvalidOperationException>();
        Boxes().Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Crash_recovery_still_keeps_the_other_files()
    {
        var (service, project, _) = await OpenWithAFormThatCantBeWritten();
        Edit(project, "Module1");

        var captured = service.CaptureUnsavedWork().Should().ContainSingle().Which;

        captured.Documents.Single(document => document.Name == "Module1").Content!.Text.Should().Contain("Debug.Print 1");
        captured.Documents.Single(document => document.Name == "Form1").Content.Should().BeNull("there is no text of it to keep");
    }

    [AvaloniaFact]
    public async Task Cancelling_a_save_says_nothing()
    {
        var (service, project) = await Open();
        var module = Edit(project, "Module1");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns((string?)null);

        var save = () => service.SaveModule(module, saveAs: true);

        await save.Should().ThrowAsync<OperationCanceledException>();
        Boxes().Should().BeEmpty();
    }
}
