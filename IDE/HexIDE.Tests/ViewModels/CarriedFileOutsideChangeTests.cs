using System.Diagnostics;
using System.IO;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.ViewModels;

/// <summary>A carried file that git, or another editor, changes while it's open here (#8288).</summary>
public class CarriedFileOutsideChangeTests : IDisposable
{
    private enum Answer { Reload, Keep, Cancel }

    private readonly string dir = Path.Combine(Path.GetTempPath(), "hexide-carried-outside-" + Guid.NewGuid().ToString("N"));
    private readonly EventBus events = new();
    private readonly List<BaseEditorWindowViewModel> open = [];
    private readonly IDocumentDockService dock = Substitute.For<IDocumentDockService>();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IStatusBarService statusBar = Substitute.For<IStatusBarService>();
    private readonly ISettingsService settings = Substitute.For<ISettingsService>();
    private readonly IClock clock = Substitute.For<IClock>();
    private readonly ILocalizationService strings = Substitute.For<ILocalizationService>();
    private readonly ProjectManager projects;
    private readonly ProjectDefinition project;
    private readonly List<string[]> asked = [];
    private readonly Queue<Func<Answer>> answers = new();
    private readonly FileWatcherService watcher;

    public CarriedFileOutsideChangeTests()
    {
        Directory.CreateDirectory(dir);
        dock.OpenDocuments.Returns(open);
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        strings.GetString("Str.StatusBar.FileReloaded").Returns("Reloaded {0}");
        // Stopped, so the coalescer never comes due, and a test's own ProcessBatch is the only report of a change.
        clock.UtcNow.Returns(new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc));
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            asked.Add([.. question.Files.Select(file => file.Name)]);
            var closed = false;
            question.CloseRequested += result => closed = result;
            switch (answers.Dequeue()())
            {
                case Answer.Reload: question.ReloadAll(); break;
                case Answer.Keep: question.KeepAll(); break;
                default: question.Cancel(); break;
            }
            return Task.FromResult(closed);
        });
        projects = new ProjectManager(Substitute.For<IEditorService>(), events);
        project = AddProject("Notes");
        watcher = new FileWatcherService(projects, dock, Substitute.For<IProjectRunnerService>(), settings,
            new FileBaselineStore(), Substitute.For<IProjectService>(), events, windows, statusBar, strings, clock,
            Substitute.For<IHeaderRefresher>());
    }

    public void Dispose()
    {
        watcher.Dispose();
        foreach (var editor in open) editor.Dispose();
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        GC.SuppressFinalize(this);
    }

    private ProjectDefinition AddProject(string name)
    {
        var added = new ProjectDefinition(VBProjectType.EXE, name) { AbsolutePath = Path.Combine(dir, name + ".vbp") };
        projects.AddProject(added);
        return added;
    }

    private string At(string name) => Path.Combine(dir, name);

    private RelatedDocumentEditorViewModel Open(string name, string text = "one\r\ntwo\r\nthree\r\n", ProjectDefinition? owner = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(name))!);
        if (!File.Exists(At(name))) File.WriteAllText(At(name), text);
        var editor = new RelatedDocumentEditorViewModel(Substitute.For<ILspClient>(), windows, strings, settings, editors: null)
            .Initialize(new RelatedDocumentDefinition(owner ?? project, name, At(name)))
            .WritingAnywhere();
        open.Add(editor);
        events.Publish(new FileOpenedEvent(editor.Title));
        return editor;
    }

    private void Answers(params Answer[] given)
    {
        foreach (var answer in given) answers.Enqueue(() => answer);
    }

    private void Reported(params string[] names)
    {
        watcher.ProcessBatch([.. names.Select(At)]);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void An_unedited_file_takes_the_change_by_itself()
    {
        var editor = Open("README.md");
        var three = editor.Document.CreateAnchor(editor.Document.Text.IndexOf("three", StringComparison.Ordinal));
        File.WriteAllText(At("README.md"), "one\r\n1.5\r\ntwo\r\nthree\r\n");

        Reported("README.md");

        editor.Document.Text.Should().Be("one\r\n1.5\r\ntwo\r\nthree\r\n");
        editor.IsDirty.Should().BeFalse();
        editor.Document.UndoStack.CanUndo.Should().BeFalse("undoing would bring back text the file no longer has");
        editor.Document.GetText(three.Offset, 5).Should().Be("three", "only what changed is replaced, so the caret stays with its text");
        asked.Should().BeEmpty();
        statusBar.Received(1).SetTemporaryMessage("Reloaded README.md", Arg.Any<TimeSpan>());
    }

    [AvaloniaFact]
    public async Task The_next_save_after_a_reload_keeps_the_change()
    {
        var editor = Open("README.md");
        File.WriteAllText(At("README.md"), "one\r\ntwo\r\nthree\r\nfour\r\n");
        Reported("README.md");

        editor.Document.Insert(0, "zero\r\n");
        await editor.SaveAsync();

        File.ReadAllText(At("README.md")).Should().Be("zero\r\none\r\ntwo\r\nthree\r\nfour\r\n");
        asked.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task The_new_files_encoding_is_the_one_a_save_uses()
    {
        var editor = Open("README.md");
        File.WriteAllBytes(At("README.md"), [0x63, 0xE9]);
        Reported("README.md");
        editor.Document.Text.Should().Be("cé");

        editor.Document.Insert(0, "d");
        await editor.SaveAsync();

        File.ReadAllBytes(At("README.md")).Should().Equal(0x64, 0x63, 0xE9);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_edited_file_asks_once_whether_to_take_the_change(bool reload)
    {
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        File.WriteAllText(At("README.md"), "theirs");
        Answers(reload ? Answer.Reload : Answer.Keep);

        Reported("README.md");

        asked.Should().ContainSingle().Which.Should().Equal("README.md");
        editor.Document.Text.Should().Be(reload ? "theirs" : "typed one\r\ntwo\r\nthree\r\n");
        editor.IsDirty.Should().Be(!reload);
        File.ReadAllText(At("README.md")).Should().Be("theirs", "nothing is written until a save");

        Reported("README.md");
        await editor.SaveAsync();

        asked.Should().ContainSingle("the same change was answered already");
        File.ReadAllText(At("README.md")).Should().Be(reload ? "theirs" : "typed one\r\ntwo\r\nthree\r\n");
    }

    [AvaloniaFact]
    public void Files_changed_together_are_one_question()
    {
        Open("a.txt").Document.Insert(0, "x");
        Open("b.txt").Document.Insert(0, "x");
        Open("c.txt");
        foreach (var name in new[] { "a.txt", "b.txt", "c.txt" }) File.WriteAllText(At(name), "theirs");
        Answers(Answer.Keep);

        Reported("a.txt", "b.txt", "c.txt");

        asked.Should().ContainSingle().Which.Should().BeEquivalentTo("a.txt", "b.txt");
    }

    [AvaloniaFact]
    public void The_same_edit_made_in_both_places_asks_nothing()
    {
        var editor = Open("README.md");
        editor.Document.Text = "same";
        File.WriteAllText(At("README.md"), "same");

        Reported("README.md");

        asked.Should().BeEmpty();
        editor.IsDirty.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task HexIDEs_own_save_is_no_change()
    {
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        await editor.SaveAsync();
        editor.Document.Insert(0, "more ");

        Reported("README.md");

        asked.Should().BeEmpty();
        editor.Document.Text.Should().StartWith("more typed one");
        editor.IsDirty.Should().BeTrue();

        // Another program's change after it is one.
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Keep);
        Reported("README.md");
        asked.Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task Two_projects_that_carry_a_file_see_each_others_saves()
    {
        var mine = Open("shared.txt");
        var theirs = Open("shared.txt", owner: AddProject("Other"));
        mine.Document.Text = "saved here";
        await mine.SaveAsync();

        Reported("shared.txt");

        theirs.Document.Text.Should().Be("saved here");
        theirs.IsDirty.Should().BeFalse();
        asked.Should().BeEmpty();
    }

    // The watcher is off here, as it is where Options turns it off, and while a program runs.
    [AvaloniaTheory]
    [InlineData("Reload")]
    [InlineData("Keep")]
    [InlineData("Cancel")]
    public async Task A_save_asks_before_it_replaces_a_change(string choice)
    {
        settings.ReloadFilesChangedOutsideIde.Returns(false);
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Enum.Parse<Answer>(choice));

        await editor.SaveAsync();

        asked.Should().ContainSingle().Which.Should().Equal("README.md");
        editor.Document.Text.Should().Be(choice == "Reload" ? "theirs" : "typed one\r\ntwo\r\nthree\r\n");
        editor.IsDirty.Should().Be(choice == "Cancel");
        File.ReadAllText(At("README.md")).Should().Be(choice == "Keep" ? "typed one\r\ntwo\r\nthree\r\n" : "theirs");
    }

    [AvaloniaFact]
    public async Task A_cancelled_save_asks_again_the_next_time()
    {
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Cancel, Answer.Keep);

        await editor.SaveAsync();
        await editor.SaveAsync();

        asked.Should().HaveCount(2);
        File.ReadAllText(At("README.md")).Should().StartWith("typed one");
    }

    [AvaloniaFact]
    public async Task A_change_made_while_the_question_is_up_is_asked_about_too()
    {
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        File.WriteAllText(At("README.md"), "theirs");
        answers.Enqueue(() =>
        {
            File.WriteAllText(At("README.md"), "theirs again");
            Reported("README.md");
            return Answer.Keep;
        });
        Answers(Answer.Reload);

        await editor.SaveAsync();

        asked.Should().HaveCount(2, "one question at a time, and the second is about the second change");
        editor.Document.Text.Should().Be("theirs again");
        File.ReadAllText(At("README.md")).Should().Be("theirs again");
    }

    [AvaloniaFact]
    public async Task A_deleted_file_is_written_again_without_a_question()
    {
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        File.Delete(At("README.md"));
        Reported("README.md");

        await editor.SaveAsync();

        asked.Should().BeEmpty();
        File.ReadAllText(At("README.md")).Should().StartWith("typed one");

        // And it's followed again from there.
        File.WriteAllText(At("README.md"), "theirs");
        Reported("README.md");
        editor.Document.Text.Should().Be("theirs");
    }

    // The question names a file, and each project's editor of it can hold another edit: B's was made to the new text.
    [AvaloniaTheory]
    [InlineData("Reload", "theirs")]
    [InlineData("Keep", "A one\r\ntwo\r\nthree\r\n")]
    public async Task An_answer_is_only_for_the_edit_it_was_asked_about(string choice, string mine)
    {
        var a = Open("README.md");
        a.Document.Insert(0, "A ");
        File.WriteAllText(At("README.md"), "theirs");
        var b = Open("README.md", owner: AddProject("Other"));
        b.Document.Insert(0, "B ");
        Answers(Enum.Parse<Answer>(choice));

        Reported("README.md");

        asked.Should().ContainSingle();
        a.Document.Text.Should().Be(mine);
        b.Document.Text.Should().Be("B theirs");
        b.IsDirty.Should().BeTrue();
        b.Document.UndoStack.CanUndo.Should().BeTrue();
        // Nothing was agreed for B, and nothing needs to be: its edit was made to this version.
        await b.SaveAsync();
        asked.Should().ContainSingle();
        File.ReadAllText(At("README.md")).Should().Be("B theirs");
    }

    // The second change comes while the first question is up, and only the second is about B's edit.
    [AvaloniaFact]
    public void A_later_question_adds_nobody_to_the_one_that_is_up()
    {
        var a = Open("README.md");
        a.Document.Text = "mine A";
        File.WriteAllText(At("README.md"), "first");
        RelatedDocumentEditorViewModel? b = null;
        answers.Enqueue(() =>
        {
            b = Open("README.md", owner: AddProject("Other"));
            b.Document.Text = "mine B";
            File.WriteAllText(At("README.md"), "second");
            Reported("README.md");
            return Answer.Reload;
        });
        Answers(Answer.Keep);

        Reported("README.md");

        asked.Should().HaveCount(2);
        a.Document.Text.Should().Be("second");
        b!.Document.Text.Should().Be("mine B");
        b.IsDirty.Should().BeTrue();
        b.Document.UndoStack.CanUndo.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData("Cancel", "mine", 3)]
    [InlineData("Reload", "second", 2)]
    public async Task Each_question_is_about_its_own_version(string second, string shown, int questions)
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "first");
        answers.Enqueue(() =>
        {
            File.WriteAllText(At("README.md"), "second");
            Reported("README.md");
            return Answer.Keep;
        });
        Answers(Enum.Parse<Answer>(second), Answer.Cancel);

        Reported("README.md");
        await editor.SaveAsync();

        editor.Document.Text.Should().Be(shown);
        asked.Should().HaveCount(questions, "the first Keep agreed to nothing about the second version");
        File.ReadAllText(At("README.md")).Should().Be("second");
    }

    // A's question was closed without an answer, and the file has gone back to what A read. Only B's edit is asked about.
    [AvaloniaFact]
    public void A_question_closed_without_an_answer_is_over()
    {
        var a = Open("README.md", "original");
        a.Document.Text = "mine A";
        File.WriteAllText(At("README.md"), "version B");
        Answers(Answer.Cancel, Answer.Reload);
        Reported("README.md");
        var b = Open("README.md", owner: AddProject("Other"));
        b.Document.Text = "mine B";
        File.WriteAllText(At("README.md"), "original");

        Reported("README.md");

        asked.Should().HaveCount(2);
        a.Document.Text.Should().Be("mine A");
        a.IsDirty.Should().BeTrue();
        b.Document.Text.Should().Be("original");
    }

    [AvaloniaFact]
    public void A_question_that_had_to_wait_is_dropped_where_nothing_is_left_to_ask()
    {
        var editor = Open("README.md", "original");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        answers.Enqueue(() =>
        {
            File.WriteAllText(At("README.md"), "theirs again");
            Reported("README.md");
            editor.Document.Text = "theirs again";
            return Answer.Keep;
        });

        Reported("README.md");

        asked.Should().ContainSingle();
    }

    // On Linux these are two files. Windows has one, and macOS keeps one by default.
    [AvaloniaFact]
    public void Two_files_whose_names_differ_in_case_are_apart()
    {
        if (!OperatingSystem.IsLinux())
            return;
        var upper = Open("README.md");
        var lower = Open("readme.md", "mine");
        upper.Document.Insert(0, "A ");
        lower.Document.Insert(0, "B ");
        File.WriteAllText(At("README.md"), "theirs");
        File.WriteAllText(At("readme.md"), "theirs too");
        Answers(Answer.Reload);
        var burst = new ChangeCoalescer(clock);
        burst.Notify(At("README.md"));
        burst.Notify(At("readme.md"));
        clock.UtcNow.Returns(new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc));
        burst.TryDrain(out var batch).Should().BeTrue();

        watcher.ProcessBatch(batch);
        Dispatcher.UIThread.RunJobs();

        asked.Should().ContainSingle().Which.Should().BeEquivalentTo("README.md", "readme.md");
        upper.Document.Text.Should().Be("theirs");
        lower.Document.Text.Should().Be("theirs too");
    }

    [AvaloniaFact]
    public void Two_folders_whose_names_differ_in_case_are_both_followed()
    {
        if (!OperatingSystem.IsLinux())
            return;
        Open("Src/a.py");
        Open("src/b.py");

        watcher.WatchedDirectories.Should().Contain([At("Src"), At("src")]);
    }

    [AvaloniaFact]
    public async Task Keep_accepts_the_version_that_was_asked_about_and_no_later_one()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        answers.Enqueue(() =>
        {
            File.WriteAllText(At("README.md"), "theirs again");
            return Answer.Keep;
        });
        Answers(Answer.Cancel);

        Reported("README.md");
        await editor.SaveAsync();

        asked.Should().HaveCount(2, "the save meets a version nobody was asked about");
        File.ReadAllText(At("README.md")).Should().Be("theirs again");
    }

    [AvaloniaFact]
    public async Task A_question_closed_without_an_answer_is_asked_again_by_the_save()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Cancel, Answer.Cancel);

        Reported("README.md");
        await editor.SaveAsync();

        asked.Should().HaveCount(2);
        File.ReadAllText(At("README.md")).Should().Be("theirs");
        editor.IsDirty.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task An_edit_kept_and_then_undone_is_still_unsaved()
    {
        var editor = Open("README.md", "original");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Keep);
        Reported("README.md");

        editor.Document.Text = "original";
        editor.IsDirty.Should().BeTrue("the file holds the other program's text");
        await editor.SaveAsync();

        File.ReadAllText(At("README.md")).Should().Be("original");
        editor.IsDirty.Should().BeFalse();
    }

    // A file outside its project's folder is asked about before it's written, and that can take as long as the developer likes.
    [AvaloniaFact]
    public async Task A_change_made_while_the_folder_is_asked_about_is_asked_about_too()
    {
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        editor.WriteGate = (_, path) =>
        {
            File.WriteAllText(path, "theirs");
            return Task.FromResult(true);
        };
        Answers(Answer.Cancel);

        await editor.SaveAsync();

        asked.Should().ContainSingle();
        File.ReadAllText(At("README.md")).Should().Be("theirs");
    }

    // The answer can be a long time coming, and by then the folder may lead somewhere else.
    [AvaloniaFact]
    public async Task Where_the_save_lands_is_judged_again_after_the_question()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        var allowed = true;
        editor.WriteGate = (_, _) => Task.FromResult(allowed);
        answers.Enqueue(() => { allowed = false; return Answer.Keep; });

        await editor.SaveAsync();

        File.ReadAllText(At("README.md")).Should().Be("theirs");
        editor.IsDirty.Should().BeTrue();
    }

    // The watcher takes the change, whose text is the same, and with it the encoding. Nothing is left to save.
    [AvaloniaFact]
    public async Task A_change_of_encoding_alone_isnt_undone_by_a_save()
    {
        var editor = Open("README.md", "e\u0301t\u00e9 plain");
        editor.Document.Text = "\u00e9";
        editor.WriteGate = (_, path) =>
        {
            File.WriteAllBytes(path, [0xE9]);
            Reported("README.md");
            return Task.FromResult(true);
        };

        await editor.SaveAsync();

        File.ReadAllBytes(At("README.md")).Should().Equal(0xE9);
        editor.IsDirty.Should().BeFalse();
        asked.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Text_typed_while_a_question_is_up_is_saved_too()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        editor.WriteGate = (_, _) =>
        {
            editor.Document.Insert(4, " and more");
            return Task.FromResult(true);
        };

        await editor.SaveAsync();

        File.ReadAllText(At("README.md")).Should().Be("mine and more");
        editor.IsDirty.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_folder_is_let_go_with_the_last_editor_of_its_files()
    {
        var first = Open("src/app.py");
        var second = Open("src/other.py");
        var folder = Path.GetDirectoryName(Path.GetFullPath(At("src/app.py")));

        Close(first);
        watcher.WatchedDirectories.Should().Contain(folder);
        Close(second);
        watcher.WatchedDirectories.Should().NotContain(folder);

        void Close(RelatedDocumentEditorViewModel editor)
        {
            open.Remove(editor);
            events.Publish(new FileClosedEvent(editor.Title));
            editor.Dispose();
        }
    }

    // One project can compile a file that another carries, and each has its own edit to lose.
    [AvaloniaFact]
    public void A_carried_file_doesnt_take_a_modules_place_in_the_question()
    {
        List<WatchedFileTarget> kept = [];
        Answers(Answer.Keep);
        var gate = new ConflictGate(windows, _ => Task.CompletedTask,
            targets => { kept.AddRange(targets); return Task.CompletedTask; }, () => null);

        gate.Enqueue([
            new WatchedFileTarget(At("Module1.bas"), null, null, null, null),
            new WatchedFileTarget(At("Module1.bas"), null, null, null, null) { CarriedEdits = [] },
        ]);

        asked.Should().ContainSingle();
        kept.Select(target => target.Carried).Should().Equal(false, true);
    }

    [AvaloniaTheory]
    [InlineData("README.md")]
    [InlineData("src/app.py")]
    public void A_file_opened_after_its_project_is_watched_where_it_is(string name)
    {
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        var editor = Open(name);
        watcher.WatchedDirectories.Should().Contain(Path.GetDirectoryName(Path.GetFullPath(At(name))));

        // Written until it's seen: on macOS a write just after a watch starts can be missed (#3650).
        var waited = Stopwatch.StartNew();
        for (var i = 0; editor.Document.Text != "theirs " + (i - 1) && waited.Elapsed < TimeSpan.FromSeconds(30); i++)
        {
            File.WriteAllText(At(name), "theirs " + i);
            var due = Stopwatch.StartNew();
            while (due.ElapsedMilliseconds < 2000 && editor.Document.Text != "theirs " + i)
            {
                Thread.Sleep(20);
                Dispatcher.UIThread.RunJobs();
            }
        }

        editor.Document.Text.Should().StartWith("theirs ");
        asked.Should().BeEmpty();
    }
}
