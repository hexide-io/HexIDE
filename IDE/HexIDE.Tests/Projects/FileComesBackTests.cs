using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A module's file goes away and comes back, as when git switches to a branch that doesn't have it and back again. The file
/// watcher forgot a file that was gone, and then took an edited module for an unedited one: it read the file again, and the
/// unsaved work, its undo steps and its crash backup went without a question (#8607). A save in the moment before the watcher
/// had looked wrote over what had come back (#8595). It no longer forgets one.
/// </summary>
public sealed class FileComesBackTests : IDisposable
{
    private const string Edit = "' eine Stunde Arbeit\r\n";
    private const string Theirs = "' von woanders\r\n";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-comes-back-").FullName;
    private readonly List<ProjectDefinition> loaded = [];
    private readonly List<BaseEditorWindowViewModel> open = [];
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IProjectRunnerService runner = Substitute.For<IProjectRunnerService>();
    private readonly IProjectManager manager = Substitute.For<IProjectManager>();
    private readonly FileBaselineStore known = new();
    private readonly EventBus events = new();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly TaskCompletionSource answered = new();
    private readonly List<string[]> questions = [];
    private readonly ProjectService service;

    public FileComesBackTests()
    {
        manager.LoadedProjects.Returns(loaded);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(call => loaded.Add(call.Arg<ProjectDefinition>()));
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(async call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            questions.Add([.. question.Files.Select(file => file.Name)]);
            await answered.Task;
            question.KeepAll();
            return true;
        });
        service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, known, localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    public void Dispose()
    {
        foreach (var editor in open.OfType<IDisposable>())
            editor.Dispose();
        // A code window closed with unsaved text leaves its language-server session to the project (#3064).
        foreach (var project in loaded)
            events.Publish(new ProjectUnloadedEvent(project));
        DirectoryCleanup.DeleteWhenReleased(directory);
    }

    private string FileOf(string name) => Path.Join(directory, name);

    private async Task<ModuleDefinition> Open(string file, bool window, bool withName = true, string lineEnd = "\r\n")
    {
        File.WriteAllText(FileOf("Module1.bas"), ((withName ? "Attribute VB_Name = \"Module1\"\r\n" : "") + "Public Sub Eins()\r\nEnd Sub\r\n").Replace("\r\n", lineEnd));
        File.WriteAllText(FileOf("Class1.cls"), ("VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\nAttribute VB_Name = \"Class1\"\r\n"
            + "Attribute VB_GlobalNameSpace = False\r\nAttribute VB_Creatable = True\r\nAttribute VB_PredeclaredId = False\r\n"
            + "Attribute VB_Exposed = False\r\nPublic Sub Eins()\r\nEnd Sub\r\n").Replace("\r\n", lineEnd));
        File.WriteAllText(FileOf("P.vbp"), "Type=Exe\r\nModule=Module1; Module1.bas\r\nClass=Class1; Class1.cls\r\nStartup=\"Sub Main\"\r\nName=\"P\"\r\n");
        await service.OpenProject(FileOf("P.vbp"));
        var module = loaded.Single().Modules.Single(module => module.Name == Path.GetFileNameWithoutExtension(file));
        if (window)
            open.Add(ExternalFormChangeTests.Editor(service, events).Initialize(module));
        return module;
    }

    // As crash recovery does every few seconds, the text in the code window is copied into the module. Nothing is saved by that.
    private void Type(ModuleDefinition module)
    {
        if (open.OfType<CodeEditorViewModel>().SingleOrDefault() is { } editor)
        {
            editor.Document.Text += Edit;
            events.Publish(new ApplyAllUnsavedChangesEvent());
        }
        else
            module.UpdateCode(module.Code + Edit);
        module.Code.Should().EndWith(Edit);
        service.HasUnsavedChanges(module).Should().BeTrue();
    }

    private FileWatcherService Watch()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        var clock = Substitute.For<HexIDE.IDE.IClock>();
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        var documents = Substitute.For<IDocumentDockService>();
        documents.OpenDocuments.Returns(open);
        return new FileWatcherService(manager, documents, runner, settings, known, service, events, windows,
            Substitute.For<IStatusBarService>(), localization, clock, Substitute.For<IHeaderRefresher>());
    }

    private static async Task<bool> Wait(Func<bool> until, int milliseconds = 8000)
    {
        for (var over = DateTime.UtcNow.AddMilliseconds(milliseconds); !until() && DateTime.UtcNow < over;)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
        return until();
    }

    // The window says that its text isn't the file's, and Redo still brings the edit back (#8852).
    [AvaloniaFact]
    public async Task The_star_stays_after_keep_and_an_undo()
    {
        await Open("Module1.bas", window: true);
        using var watcher = Watch();
        var editor = open.OfType<CodeEditorViewModel>().Single();
        editor.Document.Insert(editor.Document.TextLength, Edit);
        editor.IsModified.Should().BeTrue();
        await Wait(() => false, 600);
        File.AppendAllText(FileOf("Module1.bas"), Theirs);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        answered.SetResult();
        await Wait(() => false, 600);

        editor.Document.UndoStack.Undo();

        editor.Document.Text.Should().NotContain(Edit);
        editor.IsModified.Should().BeTrue("the file holds something else");
        await Wait(() => false, 1500);
        editor.Document.UndoStack.Redo();
        editor.Document.Text.Should().EndWith(Edit);
    }

    // Keep was an answer about the edit. Once that is undone, one letter more is no answer about the other program's version, so the save asks. Redo brings back the
    // text that was kept, and the answer with it.
    [AvaloniaTheory]
    [InlineData("undo, type", 2)]
    [InlineData("undo, flush, type", 2)]
    [InlineData("undo, redo", 1)]
    [InlineData("undo, redo, type", 1)]
    [InlineData("type", 1)]
    public async Task What_is_typed_after_keep_and_an_undo_is_asked_about(string steps, int asked)
    {
        var module = await Open("Module1.bas", window: true);
        using var watcher = Watch();
        var editor = open.OfType<CodeEditorViewModel>().Single();
        editor.Document.Insert(editor.Document.TextLength, Edit);
        await Wait(() => false, 600);
        File.AppendAllText(FileOf("Module1.bas"), Theirs);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        answered.SetResult();
        await Wait(() => false, 600);

        foreach (var step in steps.Split(", "))
            switch (step)
            {
                case "undo": editor.Document.UndoStack.Undo(); break;
                case "redo": editor.Document.UndoStack.Redo(); break;
                case "flush": events.Publish(new ApplyAllUnsavedChangesEvent()); break;
                default: editor.Document.Insert(editor.Document.TextLength, "' later\r\n"); break;
            }
        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();

        questions.Should().HaveCount(asked);
        File.ReadAllText(FileOf("Module1.bas")).Should().NotContain(Theirs);
    }

    // By Redo the window can come back to what was last saved, and then a save wrote nothing, though the file held the other version (#8852).
    [AvaloniaFact]
    public async Task The_star_stays_after_keep_and_a_redo_to_the_last_save()
    {
        var module = await Open("Module1.bas", window: true);
        using var watcher = Watch();
        var editor = open.OfType<CodeEditorViewModel>().Single();
        editor.Document.Insert(editor.Document.TextLength, Edit);
        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();
        editor.IsModified.Should().BeFalse();
        editor.Document.UndoStack.Undo();
        await Wait(() => false, 600);
        File.AppendAllText(FileOf("Module1.bas"), Theirs);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        answered.SetResult();
        await Wait(() => false, 600);

        editor.Document.UndoStack.Redo();

        editor.Document.Text.Should().EndWith(Edit);
        editor.IsModified.Should().BeTrue("the file holds something else");
        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();
        File.ReadAllText(FileOf("Module1.bas")).Should().EndWith(Edit);
    }

    // A save writes CRLF, so the file never held what a save would write, and HexIDE asked about modules nobody had touched (#8578).
    [AvaloniaTheory]
    [InlineData("Module1.bas", false, false)]
    [InlineData("Module1.bas", false, true)]
    [InlineData("Module1.bas", true, false)]
    [InlineData("Module1.bas", true, true)]
    [InlineData("Class1.cls", false, false)]
    [InlineData("Class1.cls", false, true)]
    [InlineData("Class1.cls", true, false)]
    [InlineData("Class1.cls", true, true)]
    public async Task A_module_with_LF_line_ends_is_asked_about_only_once_its_edited(string file, bool window, bool edited)
    {
        var module = await Open(file, window, lineEnd: "\n");
        using var watcher = Watch();
        if (edited)
            Type(module);

        File.AppendAllText(FileOf(file), Theirs.Replace("\r\n", "\n"));
        (await Wait(() => edited ? questions.Count > 0 : module.Code.Contains(Theirs))).Should().BeTrue();

        questions.Should().HaveCount(edited ? 1 : 0);
        module.Code.Contains(Theirs).Should().Be(!edited);
        module.Code.EndsWith(Edit).Should().Be(edited);
        answered.SetResult();
    }

    private string? BackupOf(string file) => service.CaptureUnsavedWork().SelectMany(project => project.Documents)
        .SingleOrDefault(document => document.Path == FileOf(file))?.Content?.Text;

    [AvaloniaTheory]
    [InlineData("Module1.bas", true)]
    [InlineData("Module1.bas", false)]
    [InlineData("Class1.cls", true)]
    [InlineData("Class1.cls", false)]
    public async Task An_edited_module_whose_file_comes_back_changed_is_asked_about_and_kept(string file, bool window)
    {
        var module = await Open(file, window);
        using var watcher = Watch();
        Type(module);
        byte[] bytes = [.. File.ReadAllBytes(FileOf(file)), .. System.Text.Encoding.ASCII.GetBytes(Theirs)];

        GoneForAWhile(watcher, file);
        File.WriteAllBytes(FileOf(file), bytes);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();

        module.Code.Should().EndWith(Edit, "the question isn't answered yet");
        BackupOf(file).Should().EndWith(Edit, "nor is the backup given up before the answer");
        answered.SetResult();
        await Wait(() => known.Matches(FileOf(file), bytes));

        questions.Should().ContainSingle().Which.Should().Equal(module.Name);
        module.Code.Should().EndWith(Edit);
        service.HasUnsavedChanges(module).Should().BeTrue();
        BackupOf(file).Should().EndWith(Edit);
        File.ReadAllBytes(FileOf(file)).Should().Equal(bytes);
    }

    // To another branch and back: the file is what it was, so there's nothing to choose between.
    [AvaloniaTheory]
    [InlineData("Module1.bas", true)]
    [InlineData("Module1.bas", false)]
    [InlineData("Class1.cls", true)]
    [InlineData("Class1.cls", false)]
    public async Task One_that_comes_back_as_it_was_keeps_the_edit_without_a_question(string file, bool window)
    {
        var module = await Open(file, window);
        using var watcher = Watch();
        Type(module);
        var bytes = File.ReadAllBytes(FileOf(file));

        GoneForAWhile(watcher, file);
        File.WriteAllBytes(FileOf(file), bytes);
        watcher.ProcessBatch([FileOf(file)]);
        await Wait(() => false, 700);

        module.Code.Should().EndWith(Edit);
        service.HasUnsavedChanges(module).Should().BeTrue();
        BackupOf(file).Should().EndWith(Edit);
        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();
        File.ReadAllText(FileOf(file)).Should().EndWith(Edit);
        questions.Should().BeEmpty();
    }

    // The watcher needs a moment to notice a file, and a save can come first.
    [AvaloniaTheory]
    [InlineData("Module1.bas")]
    [InlineData("Class1.cls")]
    public async Task A_save_before_the_watcher_has_looked_asks_about_what_came_back(string file)
    {
        var module = await Open(file, window: true);
        using var watcher = Watch();
        Type(module);
        var text = File.ReadAllText(FileOf(file));

        GoneForAWhile(watcher, file);
        File.WriteAllText(FileOf(file), text + Theirs);
        var saving = service.SaveModule(module, saveAs: false);

        questions.Should().ContainSingle().Which.Should().Equal(file);
        File.ReadAllText(FileOf(file)).Should().EndWith(Theirs, "the question isn't answered yet");
        answered.SetResult();
        (await saving).Should().BeTrue();
        File.ReadAllText(FileOf(file)).Should().EndWith(Edit);
    }

    // Gone for so long that the watcher has looked, and found nothing there.
    private void GoneForAWhile(FileWatcherService watcher, string file)
    {
        File.Delete(FileOf(file));
        watcher.ProcessBatch([FileOf(file)]);
    }

    // With no window open it kept its old text, and the next edit and save wrote that over what had come back.
    [AvaloniaTheory]
    [InlineData("Module1.bas", true)]
    [InlineData("Module1.bas", false)]
    [InlineData("Class1.cls", true)]
    [InlineData("Class1.cls", false)]
    public async Task One_with_nothing_unsaved_takes_what_comes_back(string file, bool window)
    {
        var module = await Open(file, window);
        using var watcher = Watch();
        var text = File.ReadAllText(FileOf(file));

        GoneForAWhile(watcher, file);
        File.WriteAllText(FileOf(file), text + Theirs);

        (await Wait(() => module.Code.EndsWith(Theirs, StringComparison.Ordinal))).Should().BeTrue();
        service.HasUnsavedChanges(module).Should().BeFalse();
        await service.SaveProject(loaded.Single(), saveAs: false);
        File.ReadAllText(FileOf(file)).Should().Be(text + Theirs);
        questions.Should().BeEmpty();
    }

    // A save would put the missing name line in, so what HexIDE would write never matches such a file, edited or not.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_that_a_save_would_write_differently_counts_as_unedited_too(bool gone)
    {
        var module = await Open("Module1.bas", window: false, withName: false);
        using var watcher = Watch();
        service.HasUnsavedChanges(module).Should().BeFalse();
        var text = File.ReadAllText(FileOf("Module1.bas"));

        if (gone) GoneForAWhile(watcher, "Module1.bas");
        File.WriteAllText(FileOf("Module1.bas"), text + Theirs);

        (await Wait(() => module.Code.EndsWith(Theirs, StringComparison.Ordinal) || questions.Count > 0)).Should().BeTrue();
        questions.Should().BeEmpty();
        module.Code.Should().EndWith(Theirs);
    }

    [AvaloniaFact]
    public async Task While_a_program_runs_the_edit_stays_and_the_question_comes_when_it_stops()
    {
        var module = await Open("Module1.bas", window: true);
        using var watcher = Watch();
        Type(module);
        var text = File.ReadAllText(FileOf("Module1.bas"));
        runner.IsRunning.Returns(true);

        File.Delete(FileOf("Module1.bas"));
        await Wait(() => false, 700);
        File.WriteAllText(FileOf("Module1.bas"), text + Theirs);
        await Wait(() => false, 700);
        questions.Should().BeEmpty();
        module.Code.Should().EndWith(Edit);

        runner.IsRunning.Returns(false);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        module.Code.Should().EndWith(Edit).And.NotContain(Theirs);
        BackupOf("Module1.bas").Should().EndWith(Edit);
        answered.SetResult();
    }
}
