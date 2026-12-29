using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Commands;

namespace HexIDE.Tests.Projects;

/// <summary>
/// What an outside change to a file open in the designer meets: a question while anything is unsaved, and none once
/// it's saved (#8548).
/// </summary>
/// <remarks>
/// <b>A wrong answer costs work either way.</b> Calling a saved form unsaved offers "Keep My Changes", and the next save
/// then writes over the other program's change. Calling an unsaved one saved reloads it, and the edits go without a
/// question. So each edit is judged before its save, after it, after an Undo and after a Redo.
/// </remarks>
public class SavedDesignerReloadTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-saveddesigner-" + Guid.NewGuid().ToString("N"));
    private readonly List<ProjectDefinition> loaded = new();
    private readonly EventBus events = new();
    private readonly FileBaselineStore baselines = new();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly List<FormEditViewModel> designers = new();

    public SavedDesignerReloadTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        foreach (var designer in designers)
            designer.Dispose();
        // A code window closed with unsaved text leaves its language-server session to the project (#3064).
        foreach (var project in loaded)
            events.Publish(new ProjectUnloadedEvent(project));
        try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    public enum Edit { Property, Add, Delete, Picture }

    private static readonly byte[] SavedPicture = [4, 0, 0, 0, 1, 2, 3, 4];

    /// <summary>As long as <see cref="SavedPicture"/>, so the source's text is the same with either.</summary>
    private static readonly byte[] OtherPicture = [4, 0, 0, 0, 5, 6, 7, 8];

    private const string Menu = "   Begin VB.Menu mnuFile \r\n      Caption         =   \"File\"\r\n   End\r\n";

    private static string Source(string begin, string name, string companion, string more) =>
        $"VERSION 5.00\r\nBegin {begin} {name} \r\n" +
        "   Begin VB.CommandButton Command1 \r\n      Caption         =   \"One\"\r\n      Height          =   495\r\n" +
        "      Left            =   240\r\n      TabIndex        =   0\r\n      Top             =   240\r\n      Width           =   1215\r\n   End\r\n" +
        "   Begin VB.Image Image1 \r\n      Height          =   255\r\n      Left            =   240\r\n" +
        $"      Picture         =   \"{companion}\":0000\r\n      Top             =   960\r\n      Width           =   255\r\n   End\r\n" +
        more + $"End\r\nAttribute VB_Name = \"{name}\"\r\nOption Explicit\r\n";

    private sealed record Open(ProjectService Service, WatchedFileTarget Target, FormEditViewModel Designer, DirtyDetector Detector)
    {
        public ReloadDecision Decision => Detector.Classify(Target);

        public bool Unsaved => Target.Form is { } form ? Service.HasUnsavedChanges(form) : Service.HasUnsavedChanges(Target.Module!);

        public ComponentInstance Control(string name) => Designer.AllComponents
            .Single(c => c.Instance.GetPropertyOrDefault(VBProperties.NameProperty) == name).Instance;

        public async Task Save() => (await Service.SaveForm(Designer.FormDefinition!, saveAs: false, interactive: false)).Should().BeTrue();
    }

    /// <summary>A project of one form, UserControl or property page, saved once and then opened in the designer.</summary>
    private async Task<Open> OpenInDesigner(string kind, string more = "")
    {
        var (begin, name, extension, companion) = kind switch
        {
            "Form" => ("VB.Form", "Form1", ".frm", ".frx"),
            "UserControl" => ("VB.UserControl", "UserControl1", ".ctl", ".ctx"),
            _ => ("VB.PropertyPage", "PropertyPage1", ".pag", ".pgx"),
        };
        var path = Path.Join(dir, name + extension);
        File.WriteAllText(path, Source(begin, name, name + companion, more));
        File.WriteAllBytes(Path.Join(dir, name + companion), SavedPicture);
        File.WriteAllText(Path.Join(dir, "Test.vbp"), $"Type=Exe\r\n{kind}={name}{extension}\r\nName=\"Test\"\r\n");

        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(_ => loaded);
        projects.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var service = new ProjectService(() => throw new InvalidOperationException("new-project dialog must not be reached"),
            windows, events, projects, Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            sidecar, baselines, Substitute.For<ILocalizationService>(), Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
        await service.OpenProject(Path.Join(dir, "Test.vbp"));
        var project = loaded.Single();
        await service.SaveProject(project, saveAs: false);

        var form = project.Forms.SingleOrDefault();
        var module = project.Modules.SingleOrDefault();
        var designer = Designer(service, form ?? module!.FormPart!);
        return new Open(service, new WatchedFileTarget(path, form, module, null, designer), designer, new DirtyDetector(baselines, service));
    }

    // The question can come for an edit that this window knows nothing of, and an add-in's form is asked about with everything saved (#8852).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_designer_shows_that_a_form_was_kept(bool keep)
    {
        var open = await OpenInDesigner("Form");
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(_ => loaded);
        var documents = Substitute.For<IDocumentDockService>();
        documents.OpenDocuments.Returns(_ => designers);
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        var asked = 0;
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            asked++;
            if (keep) call.Arg<FileConflictViewModel>().KeepAll();
            else call.Arg<FileConflictViewModel>().Cancel();
            return Task.FromResult(keep);
        });
        using var watcher = new FileWatcherService(projects, documents, Substitute.For<IProjectRunnerService>(), settings, baselines, open.Service, events, windows,
            Substitute.For<IStatusBarService>(), Substitute.For<ILocalizationService>(), clock, Substitute.For<IHeaderRefresher>());
        open.Target.Form!.UpdateCode(open.Target.Form.Code + "' mine\r\n");
        open.Designer.IsModified.Should().BeFalse();

        File.AppendAllText(open.Target.SourcePath, "' theirs\r\n");
        for (var over = DateTime.UtcNow.AddSeconds(10); !open.Designer.IsModified && DateTime.UtcNow < over;)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        asked.Should().Be(1);
        open.Designer.IsModified.Should().BeTrue();
    }

    private FormEditViewModel Designer(IProjectService service, FormDefinition form)
    {
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        var designer = new FormEditViewModel(toolbox, events, service, null!, windows, Substitute.For<ISettingsService>(),
            Substitute.For<ILocalizationService>()).Initialize(form);
        designers.Add(designer);
        return designer;
    }

    private static void Make(Edit edit, Open open)
    {
        switch (edit)
        {
            case Edit.Property:
                Set(open, open.Control("Command1"), VBProperties.CaptionProperty, "Changed");
                break;
            case Edit.Picture:
                Set(open, open.Control("Image1"), VBProperties.PictureProperty, OtherPicture);
                break;
            case Edit.Add:
                open.Designer.SpawnControlAt(CommandButtonComponentClass.Instance, new Rect(20, 120, 60, 24));
                break;
            case Edit.Delete:
                open.Designer.SelectedComponent = open.Designer.AllComponents.Single(c => c.Instance == open.Control("Command1"));
                open.Designer.DeleteSelected();
                break;
        }
    }

    private static void Set(Open open, ComponentInstance target, PropertyClass property, object value)
    {
        var command = new SetPropertyCommand(target, property, target.TryGetBoxedProperty(property, out var before) ? before : null, value);
        command.Execute(open.Designer);
        open.Designer.UndoStack.Push(command);
    }

    public static TheoryData<string, Edit> KindsAndEdits
    {
        get
        {
            var data = new TheoryData<string, Edit>();
            foreach (var kind in new[] { "Form", "UserControl", "PropertyPage" })
                foreach (var edit in Enum.GetValues<Edit>())
                    data.Add(kind, edit);
            return data;
        }
    }

    [Vb6Format]
    [AvaloniaTheory]
    [MemberData(nameof(KindsAndEdits))]
    public async Task An_edit_asks_until_its_saved_and_not_after(string kind, Edit edit)
    {
        var open = await OpenInDesigner(kind);
        open.Decision.Should().Be(ReloadDecision.CleanReload, "nothing was edited");

        Make(edit, open);
        open.Decision.Should().Be(ReloadDecision.Conflict, "the edit isn't saved");

        await open.Save();
        open.Designer.CanUndo.Should().BeTrue("a save keeps the undo list");
        open.Designer.IsModified.Should().BeFalse("the tab shows the form as saved");
        open.Decision.Should().Be(ReloadDecision.CleanReload, "everything is saved");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [MemberData(nameof(KindsAndEdits))]
    public async Task An_edit_after_a_save_still_asks(string kind, Edit edit)
    {
        var open = await OpenInDesigner(kind);
        Set(open, open.Control("Image1"), VBProperties.LeftProperty, 480d);
        await open.Save();

        Make(edit, open);

        open.Decision.Should().Be(ReloadDecision.Conflict);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [MemberData(nameof(KindsAndEdits))]
    public async Task Undoing_a_saved_edit_asks_and_redoing_it_loses_nothing(string kind, Edit edit)
    {
        var open = await OpenInDesigner(kind);
        Make(edit, open);
        await open.Save();
        var saved = File.ReadAllText(open.Target.SourcePath);

        open.Designer.UndoStack.Undo();
        open.Designer.CanUndo.Should().BeFalse("the only edit is undone");
        open.Decision.Should().Be(ReloadDecision.Conflict, "the form differs from its file");

        open.Designer.UndoStack.Redo();
        open.Decision.Should().Be(ReloadDecision.CleanReload, "the form is what was saved");
        await open.Save();
        File.ReadAllText(open.Target.SourcePath).Should().Be(saved, "a reload would have lost nothing");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task An_edit_in_the_code_window_asks_beside_a_saved_designer()
    {
        var open = await OpenInDesigner("Form");
        Make(Edit.Property, open);
        await open.Save();
        using var editor = ExternalFormChangeTests.Editor(open.Service, events).Initialize(open.Target.Form!);
        var both = open with { Target = open.Target with { CodeEditor = editor } };
        both.Decision.Should().Be(ReloadDecision.CleanReload, "both windows show what was saved");

        editor.Document.Text += "' typed\r\n";

        both.Decision.Should().Be(ReloadDecision.Conflict);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task Saving_as_another_file_settles_the_edit_there()
    {
        var open = await OpenInDesigner("Form");
        Make(Edit.Picture, open);
        var copy = Path.Join(dir, "Copy.frm");
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>())
            .Returns(Task.FromResult<string?>(copy));

        (await open.Service.SaveForm(open.Target.Form!, saveAs: true)).Should().BeTrue();
        var there = open with { Target = open.Target with { SourcePath = copy } };
        open.Target.Form!.AbsolutePath.Should().Be(copy);
        there.Decision.Should().Be(ReloadDecision.CleanReload);

        Make(Edit.Property, there);
        there.Decision.Should().Be(ReloadDecision.Conflict);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Form")]
    [InlineData("UserControl")]
    [InlineData("PropertyPage")]
    public async Task Controls_the_model_doesnt_have_yet_ask(string kind)
    {
        var open = await OpenInDesigner(kind);
        Make(Edit.Property, open);
        await open.Save();

        open.Designer.AllComponents.Remove(open.Designer.AllComponents.Single(c => c.Instance == open.Control("Command1")));

        open.Unsaved.Should().BeFalse("the project service compares the model, which still has the button");
        open.Decision.Should().Be(ReloadDecision.Conflict);
    }

    // ── While an edit can be half done (#8579) ──────────────

    private readonly List<string> asked = [];
    private readonly List<string> reloaded = [];

    /// <summary>The file watcher over <paramref name="open"/>, with <paramref name="shown"/> as the IDE's windows. Its question is answered Keep.</summary>
    private FileWatcherService Watch(Open open, params Window[] shown)
    {
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            asked.AddRange(call.Arg<FileConflictViewModel>().Files.Select(file => file.Name));
            call.Arg<FileConflictViewModel>().KeepAll();
            return true;
        });
        events.Subscribe<FileReloadedFromDiskEvent>(e => reloaded.Add(Path.GetFileName(e.AbsolutePath)));
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(loaded);
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        var clock = Substitute.For<HexIDE.IDE.IClock>();
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        var documents = Substitute.For<IDocumentDockService>();
        documents.OpenDocuments.Returns([open.Designer]);
        return new FileWatcherService(projects, documents, Substitute.For<IProjectRunnerService>(), settings, baselines, open.Service,
            events, windows, Substitute.For<IStatusBarService>(), Substitute.For<ILocalizationService>(), clock,
            Substitute.For<IHeaderRefresher>()) { OpenWindows = () => shown };
    }

    private static async Task Wait(Func<bool> until, int milliseconds = 8000)
    {
        for (var over = DateTime.UtcNow.AddMilliseconds(milliseconds); !until() && DateTime.UtcNow < over;)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>Changes the button's caption in the file, and gives the watcher more than the time it takes to act on that.</summary>
    private async Task ChangeOutsideAndSeeNothingHappen(Open open, FileWatcherService watcher)
    {
        File.WriteAllText(open.Target.SourcePath, File.ReadAllText(open.Target.SourcePath).Replace("\"One\"", "\"Theirs\""));
        await Wait(() => watcher.HasPendingChanges);
        await Wait(() => false, 1200);
        watcher.HasPendingChanges.Should().BeTrue("the change waits");
        asked.Should().BeEmpty();
        reloaded.Should().BeEmpty();
    }

    private static async Task Settle(FileWatcherService watcher)
    {
        await Wait(() => !watcher.HasPendingChanges);
        watcher.HasPendingChanges.Should().BeFalse();
        await Wait(() => false, 200);
    }

    private static string? CaptionOf(Open open, string control) => open.Control(control).GetPropertyOrDefault(VBProperties.CaptionProperty);

    // The reload replaced the menus under the open Menu Editor, and OK then changed the ones that were gone.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_change_outside_waits_until_the_menu_editor_is_closed(bool ok)
    {
        var open = await OpenInDesigner("Form", Menu);
        var (ide, dialog) = (new Window(), new Window());
        ide.Show();
        MenuEditorViewModel? editor = null;
        windows.ShowDialog(Arg.Any<MenuEditorViewModel>()).Returns(async call =>
        {
            var chosen = false;
            editor = call.Arg<MenuEditorViewModel>();
            editor.CloseRequested += result =>
            {
                chosen = result;
                dialog.Close();
            };
            await dialog.ShowDialog(ide);
            return chosen;
        });
        try
        {
            using var watcher = Watch(open, ide, dialog);
            var editing = open.Designer.EditMenu();
            editor!.FlatMenu[0].Caption = "Datei";

            await ChangeOutsideAndSeeNothingHappen(open, watcher);
            if (ok) editor.Accept();
            else editor.Cancel();
            await editing;
            await Settle(watcher);

            asked.Should().Equal(ok ? ["Form1"] : [], "OK makes it an unsaved edit");
            CaptionOf(open, "mnuFile").Should().Be(ok ? "Datei" : "File");
            CaptionOf(open, "Command1").Should().Be(ok ? "One" : "Theirs");
        }
        finally
        {
            dialog.Close();
            ide.Close();
        }
    }

    // A reload while the button is held takes the control away from under the pointer, before it has moved as well as after.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Form", true)]
    [InlineData("Form", false)]
    [InlineData("UserControl", true)]
    [InlineData("PropertyPage", true)]
    public async Task A_change_outside_waits_until_a_drag_is_over(string kind, bool moved)
    {
        var open = await OpenInDesigner(kind);
        using var watcher = Watch(open);
        var button = open.Designer.AllComponents.Single(c => c.Instance == open.Control("Command1"));

        open.Designer.BeginDrag([button]);
        await ChangeOutsideAndSeeNothingHappen(open, watcher);
        if (moved)
            button.Left += 20;
        open.Designer.EndDrag();
        await Settle(watcher);

        asked.Should().HaveCount(moved ? 1 : 0);
        CaptionOf(open, "Command1").Should().Be(moved ? "One" : "Theirs");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task A_companion_that_changed_alone_isnt_forgotten_while_it_waits()
    {
        var open = await OpenInDesigner("Form");
        var (ide, dialog) = (new Window(), new Window());
        ide.Show();
        _ = dialog.ShowDialog(ide);
        try
        {
            using var watcher = Watch(open, ide, dialog);
            File.WriteAllBytes(Path.ChangeExtension(open.Target.SourcePath, ".frx"), OtherPicture);
            await Wait(() => watcher.HasPendingChanges);
            await Wait(() => false, 1200);
            reloaded.Should().BeEmpty();

            dialog.Close();
            await Settle(watcher);

            reloaded.Should().Equal("Form1.frm");
            open.Control("Image1").GetPropertyOrDefault(VBProperties.PictureProperty).Should().BeEquivalentTo(OtherPicture);
        }
        finally
        {
            dialog.Close();
            ide.Close();
        }
    }

    // Its writer can leave out what it can't hold, and say nothing, so that nothing counts as unsaved (#8548, #8929).
    [AvaloniaFact]
    public void A_form_an_addin_writes_asks_while_it_can_undo()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { FormFormat = Substitute.For<IFormFileFormat>() };
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        var service = Substitute.For<IProjectService>();
        var designer = Designer(service, form);
        var target = new WatchedFileTarget(Path.Join(dir, "Form1.frm"), form, null, null, designer);
        var detector = new DirtyDetector(baselines, service);
        detector.Classify(target).Should().Be(ReloadDecision.CleanReload);

        designer.UndoStack.Push(new LockControlsCommand(false, true));

        service.HasUnsavedChanges(form).Should().BeFalse("what it wrote is all the service has to compare");
        detector.Classify(target).Should().Be(ReloadDecision.Conflict);
    }
}
