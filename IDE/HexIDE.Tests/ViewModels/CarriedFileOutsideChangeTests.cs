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

    // Keep was an answer about the edit. Once that is undone, the text is the one from before the other program's version, whatever is typed after that (#8852).
    [AvaloniaTheory]
    [InlineData("undo", 2)]
    [InlineData("undo, type", 2)]
    [InlineData("undo, redo", 1)]
    [InlineData("undo, redo, type", 1)]
    [InlineData("type", 1)]
    public async Task After_keep_and_an_undo_a_save_asks_once_more(string steps, int times)
    {
        var editor = Open("README.md");
        var before = HexIDE.IDE.FileHasher.Hash(File.ReadAllBytes(At("README.md")));
        editor.Document.Insert(0, "typed ");
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Keep);
        Reported("README.md");

        foreach (var step in steps.Split(", "))
            switch (step)
            {
                case "undo": editor.Document.UndoStack.Undo(); break;
                case "redo": editor.Document.UndoStack.Redo(); break;
                default: editor.Document.Insert(editor.Document.TextLength, "later"); break;
            }
        editor.IsDirty.Should().BeTrue();
        // The backup names the version that the text is from, so that restoring it says that the file has changed.
        editor.UnsavedText()!.DiskHash.Should().Be(times == 2 ? before : HexIDE.IDE.FileHasher.Hash("theirs"u8.ToArray()));
        Reported("README.md");
        asked.Should().ContainSingle("only a save asks about the same version again");
        if (times == 2) Answers(Answer.Keep);
        await editor.SaveAsync();

        asked.Should().HaveCount(times);
        editor.IsDirty.Should().BeFalse();
        File.ReadAllText(At("README.md")).Should().Be(editor.Document.Text);
    }

    // What was read from before a Keep counts for that answer alone. Once the text is saved, or the file read again, typing the old words is an edit like any other.
    [AvaloniaTheory]
    [InlineData("save")]
    [InlineData("reload")]
    public async Task The_old_text_typed_after_a_save_or_a_reload_asks_nothing(string settled)
    {
        var editor = Open("README.md");
        var before = editor.Document.Text;
        editor.Document.Insert(0, "typed ");
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Keep, Answer.Reload);
        Reported("README.md");
        if (settled == "save") await editor.SaveAsync();
        else
        {
            File.WriteAllText(At("README.md"), "theirs again");
            Reported("README.md");
            editor.Document.Text.Should().Be("theirs again");
        }
        editor.IsDirty.Should().BeFalse();
        var times = asked.Count;

        editor.Document.Text = before;
        await editor.SaveAsync();

        asked.Should().HaveCount(times);
        File.ReadAllText(At("README.md")).Should().Be(before);
    }

    // Two versions came from outside, and both were answered with Keep. The text from before the first is still what an Undo leads back to.
    [AvaloniaFact]
    public async Task After_two_keeps_an_undo_is_asked_about_too()
    {
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        Answers(Answer.Keep, Answer.Keep, Answer.Keep);
        File.WriteAllText(At("README.md"), "theirs");
        Reported("README.md");
        File.WriteAllText(At("README.md"), "theirs again");
        Reported("README.md");
        asked.Should().HaveCount(2);

        editor.Document.UndoStack.Undo();
        await editor.SaveAsync();

        asked.Should().HaveCount(3);
        File.ReadAllText(At("README.md")).Should().Be(editor.Document.Text);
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

    // Another program writes the file when the save has already looked at it, and the new text isn't in its place yet (#8413).
    [AvaloniaTheory]
    [InlineData("Reload")]
    [InlineData("Keep")]
    [InlineData("Cancel")]
    public async Task A_change_in_the_last_moment_of_a_save_is_asked_about(string choice)
    {
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        var writes = 0;
        AtomicFileWriter.OpenStream.Value = _ =>
        {
            if (writes++ == 0) File.WriteAllText(At("README.md"), "theirs");
            return null!;
        };
        Answers(Enum.Parse<Answer>(choice));

        try { await editor.SaveAsync(); }
        finally { AtomicFileWriter.OpenStream.Value = null; }

        asked.Should().ContainSingle().Which.Should().Equal("README.md");
        editor.Document.Text.Should().Be(choice == "Reload" ? "theirs" : "typed one\r\ntwo\r\nthree\r\n");
        editor.IsDirty.Should().Be(choice == "Cancel");
        File.ReadAllText(At("README.md")).Should().Be(choice == "Keep" ? "typed one\r\ntwo\r\nthree\r\n" : "theirs");
        // Not by a pattern: README.md.* matches README.md as well.
        Directory.GetFiles(dir).Where(file => Path.GetFileName(file).StartsWith("README.md.", StringComparison.Ordinal))
            .Select(File.ReadAllText).Should().BeEquivalentTo(choice == "Keep" ? new[] { "theirs" } : []);
    }

    // The look says there's no file, and the writer finds one: neither will change its mind.
    [AvaloniaFact]
    public async Task A_save_that_cant_agree_with_the_file_ends_and_keeps_the_edit()
    {
        strings.GetString("Str.Archive.SaveChanged").Returns("{0} has changed");
        var editor = Open("README.md");
        editor.Document.Insert(0, "typed ");
        File.WriteAllText(At("README.md"), "theirs");
        var there = HexIDE.IO.ProjectPathReach.FileExists;
        HexIDE.IO.ProjectPathReach.FileExists = _ => false;
        try
        {
            var save = () => editor.SaveAsync();
            await save.Should().ThrowAsync<IOException>().WithMessage("README.md has changed");
        }
        finally { HexIDE.IO.ProjectPathReach.FileExists = there; }

        asked.Should().BeEmpty();
        editor.IsDirty.Should().BeTrue();
        File.ReadAllText(At("README.md")).Should().Be("theirs");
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
        Answers(Answer.Cancel, Answer.Cancel);

        Reported("README.md");
        asked.Should().HaveCount(2, "the later one is asked about by itself");
        await editor.SaveAsync();

        asked.Should().HaveCount(3, "and nothing was chosen for it");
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
    public async Task A_version_whose_question_was_cancelled_doesnt_bring_it_back_by_itself()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Cancel, Answer.Cancel, Answer.Keep);
        Reported("README.md");

        File.WriteAllText(At("README.md"), "theirs");
        Reported("README.md");
        asked.Should().ContainSingle("the file holds what it did when the question was cancelled");

        File.WriteAllText(At("README.md"), "theirs again");
        Reported("README.md");
        asked.Should().HaveCount(2);

        await editor.SaveAsync();
        asked.Should().HaveCount(3, "a save would write over it");
        File.ReadAllText(At("README.md")).Should().Be("mine");
    }

    // A question in the middle of a drag, or a text that changes under an open dialog, isn't what a developer expects (#8579).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_change_waits_until_an_edit_that_can_be_half_done_is_over(bool edited)
    {
        var editor = Open("README.md");
        if (edited) editor.Document.Text = "mine";
        var before = editor.Document.Text;
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Reload);
        windows.IsNativeDialogOpen.Returns(true);

        Reported("README.md");
        asked.Should().BeEmpty();
        editor.Document.Text.Should().Be(before);
        watcher.HasPendingChanges.Should().BeTrue("it's looked at once the dialog has closed");

        windows.IsNativeDialogOpen.Returns(false);
        Reported("README.md");
        asked.Should().HaveCount(edited ? 1 : 0);
        editor.Document.Text.Should().Be("theirs");
    }

    // What's said about files that were read again waits for both kinds of question, since an answer can change it (#8587).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_is_to_be_said_comes_after_a_carried_files_question(bool undoneMeanwhile)
    {
        var editor = Open("README.md", "original");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        var told = new List<string>();
        var more = true;
        answers.Enqueue(() => { told.Add("question"); return Answer.Reload; });
        var gate = new ConflictGate(windows, _ => Task.CompletedTask, _ => Task.CompletedTask, () => null)
        {
            HasMoreToSay = () => more,
            SayIt = () => { more = false; told.Add("said"); return Task.CompletedTask; },
        };

        var agreeing = editor.AgreeWithDiskAsync(gate.AskAsync);
        if (undoneMeanwhile) editor.Document.Text = "theirs";
        Dispatcher.UIThread.RunJobs();

        told.Should().Equal(undoneMeanwhile ? ["said"] : ["question", "said"]);
        (await agreeing).Should().Be(RelatedDocumentEditorViewModel.DiskAgreement.Taken);
        editor.Document.Text.Should().Be("theirs");
        editor.IsDirty.Should().BeFalse();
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
        Answers(Answer.Keep);
        await editor.SaveAsync();

        asked.Should().HaveCount(2, "nobody had chosen to write the old text over it");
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
    public async Task A_carried_file_doesnt_take_a_modules_place_in_the_question()
    {
        var editor = Open("Module1.bas");
        editor.Document.Text = "mine";
        File.WriteAllText(At("Module1.bas"), "theirs");
        List<WatchedFileTarget> kept = [];
        Answers(Answer.Keep);
        var gate = new ConflictGate(windows, _ => Task.CompletedTask,
            targets => { kept.AddRange(targets); return Task.CompletedTask; }, () => null);

        var agreeing = editor.AgreeWithDiskAsync(gate.AskAsync);
        gate.Enqueue([new WatchedFileTarget(At("Module1.bas"), null, null, null, null)]);
        Dispatcher.UIThread.RunJobs();

        asked.Should().ContainSingle().Which.Should().HaveCount(2);
        kept.Should().ContainSingle();
        (await agreeing).Should().Be(RelatedDocumentEditorViewModel.DiskAgreement.AgreedAfterAsking);
        editor.Document.Text.Should().Be("mine");
    }

    // ── What the file and the tab come to while a question is up ──

    [AvaloniaFact]
    public async Task An_edit_undone_to_an_older_version_than_the_files_is_unsaved()
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "A";
        editor.Document.Insert(1, "B");
        File.WriteAllText(At("README.md"), "A");
        answers.Enqueue(() => { File.WriteAllText(At("README.md"), "AB"); return Answer.Keep; });

        Reported("README.md");
        editor.IsDirty.Should().BeFalse("the file holds the text that's here");
        editor.Document.UndoStack.Undo();

        editor.Document.Text.Should().Be("A");
        editor.IsDirty.Should().BeTrue();
        await editor.SaveAsync();
        File.ReadAllText(At("README.md")).Should().Be("A");
        asked.Should().ContainSingle();
    }

    [AvaloniaFact]
    public void An_edit_is_kept_through_two_changes_the_first_of_which_matched_it()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        answers.Enqueue(() =>
        {
            foreach (var next in new[] { "mine", "second" })
            {
                File.WriteAllText(At("README.md"), next);
                Reported("README.md");
            }
            return Answer.Keep;
        });
        Answers(Answer.Keep);

        Reported("README.md");

        asked.Should().HaveCount(2, "the second version is asked about as the first was");
        editor.Document.Text.Should().Be("mine");
        editor.IsDirty.Should().BeTrue();
        editor.Document.UndoStack.CanUndo.Should().BeTrue();
    }

    // The text comes to be the version that's kept over, and then that isn't in the file either.
    [AvaloniaFact]
    public async Task A_cancel_after_a_keep_leaves_the_edit_unsaved()
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "first");
        answers.Enqueue(() =>
        {
            editor.Document.Text = "first";
            File.WriteAllText(At("README.md"), "second");
            return Answer.Keep;
        });
        Answers(Answer.Cancel, Answer.Keep);

        (await editor.SaveBeforeClosingAsync()).Should().BeFalse("nothing was saved, so the tab stays");

        editor.Document.Text.Should().Be("first");
        editor.IsDirty.Should().BeTrue();
        File.ReadAllText(At("README.md")).Should().Be("second");

        await editor.SaveAsync();
        asked.Should().HaveCount(3);
        File.ReadAllText(At("README.md")).Should().Be("first");
        editor.IsDirty.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_reload_takes_nothing_that_was_typed_after_the_question()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        answers.Enqueue(() => { editor.Document.Insert(4, " plus"); return Answer.Reload; });
        Answers(Answer.Keep);

        Reported("README.md");

        asked.Should().HaveCount(2, "the first was about the text without it");
        editor.Document.Text.Should().Be("mine plus");
        editor.IsDirty.Should().BeTrue();
        editor.Document.UndoStack.CanUndo.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_reload_takes_the_file_as_it_is_even_where_its_change_was_undone()
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "first");
        answers.Enqueue(() => { File.WriteAllText(At("README.md"), "base"); return Answer.Reload; });

        await editor.SaveAsync();

        editor.Document.Text.Should().Be("base");
        editor.IsDirty.Should().BeFalse();
        File.ReadAllText(At("README.md")).Should().Be("base");
    }

    [AvaloniaFact]
    public async Task A_waiting_question_the_file_has_caught_up_with_leaves_nothing_unsaved()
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

        editor.IsDirty.Should().BeFalse();
        await editor.SaveAsync();
        asked.Should().ContainSingle();
    }

    // The text comes to be the version that's kept over, and by then the file is gone, or holds something nobody can read.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_edit_kept_over_a_version_that_has_gone_is_unsaved(bool deleted)
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "A";
        editor.Document.Insert(1, "B");
        File.WriteAllText(At("README.md"), "A");
        FileStream? held = null;
        answers.Enqueue(() =>
        {
            editor.Document.UndoStack.Undo();
            File.Delete(At("README.md"));
            if (!deleted)
            {
                File.WriteAllText(At("README.md"), "C");
                held = new FileStream(At("README.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            return Answer.Keep;
        });

        Reported("README.md");

        editor.Document.Text.Should().Be("A");
        editor.IsDirty.Should().BeTrue();
        (await editor.SaveBeforeClosingAsync()).Should().Be(deleted);
        held?.Dispose();
        if (!deleted) Answers(Answer.Keep);
        await editor.SaveAsync();
        File.ReadAllText(At("README.md")).Should().Be("A");
        editor.IsDirty.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task An_edit_undone_to_the_version_that_was_kept_over_is_unsaved_after_a_cancel()
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "A";
        editor.Document.Insert(1, "B");
        File.WriteAllText(At("README.md"), "A");
        answers.Enqueue(() => { File.WriteAllText(At("README.md"), "C"); return Answer.Keep; });
        Answers(Answer.Cancel);
        await editor.SaveAsync();

        editor.Document.UndoStack.Undo();

        editor.Document.Text.Should().Be("A");
        editor.IsDirty.Should().BeTrue("the file holds C");
        asked.Should().HaveCount(2);
    }

    [AvaloniaFact]
    public async Task A_text_that_comes_to_be_the_files_takes_its_encoding()
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "mine";
        File.WriteAllBytes(At("README.md"), [0xE9]);
        answers.Enqueue(() => { editor.Document.Text = "é"; return Answer.Keep; });
        Reported("README.md");
        editor.IsDirty.Should().BeFalse();

        editor.Document.Insert(0, "X");
        await editor.SaveAsync();

        File.ReadAllBytes(At("README.md")).Should().Equal(0x58, 0xE9);
    }

    // It waits while HexIDE isn't the active window.
    [AvaloniaFact]
    public async Task An_edit_undone_while_its_question_waits_leaves_nothing_to_ask()
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        List<CarriedFileQuestion> waiting = [];
        var watching = editor.AgreeWithDiskAsync(question => { waiting.Add(question); return question.Answered; });

        editor.Document.Text = "base";
        waiting[0].Show().Should().BeFalse();

        (await watching).Should().Be(RelatedDocumentEditorViewModel.DiskAgreement.Taken);
        waiting.Should().ContainSingle();
        editor.Document.Text.Should().Be("theirs");
        editor.IsDirty.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_question_that_waited_is_about_the_file_and_the_text_as_they_are_when_its_shown()
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "first");
        List<CarriedFileQuestion> waiting = [];
        var watching = editor.AgreeWithDiskAsync(question => { waiting.Add(question); return question.Answered; });
        File.WriteAllText(At("README.md"), "second");
        editor.Document.Text = "mine too";

        waiting[0].Show().Should().BeTrue();
        waiting[0].Give(CarriedFileQuestion.Answer.Keep);

        (await watching).Should().Be(RelatedDocumentEditorViewModel.DiskAgreement.AgreedAfterAsking);
        waiting.Should().ContainSingle();
        editor.Document.Text.Should().Be("mine too");
    }

    // ── A file that can't be read just now ──

    [AvaloniaTheory]
    [InlineData(false, "theirs")]
    [InlineData(true, "newer")]
    public async Task A_reload_that_cant_read_the_file_is_done_later_without_another_question(bool changedSince, string expected)
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        FileStream? held = null;
        var look = () => editor.AgreeWithDiskAsync(_ =>
        {
            asked.Add(["README.md"]);
            held = new FileStream(At("README.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return Task.FromResult(CarriedFileQuestion.Answer.Reload);
        });
        await look.Should().ThrowAsync<IOException>();
        editor.Document.Text.Should().Be("mine", "there's nothing to put in its place yet");
        held!.Dispose();
        if (changedSince) File.WriteAllText(At("README.md"), "newer");

        (await look()).Should().Be(RelatedDocumentEditorViewModel.DiskAgreement.Taken);

        asked.Should().ContainSingle();
        editor.Document.Text.Should().Be(expected);
        editor.IsDirty.Should().BeFalse();
    }

    // Some programs save by deleting the file first.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reload_of_a_file_that_has_gone_keeps_the_text_until_theres_another(bool editedSince)
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        answers.Enqueue(() => { File.Delete(At("README.md")); return Answer.Reload; });
        Reported("README.md");
        editor.Document.Text.Should().Be("mine");
        editor.IsDirty.Should().BeTrue();
        if (editedSince)
        {
            editor.Document.Insert(4, " plus");
            editor.Document.UndoStack.Undo();
            Answers(Answer.Keep);
        }

        File.WriteAllText(At("README.md"), "theirs too");
        Reported("README.md");

        asked.Should().HaveCount(editedSince ? 2 : 1);
        editor.Document.Text.Should().Be(editedSince ? "mine" : "theirs too");
        await editor.SaveAsync();
        File.ReadAllText(At("README.md")).Should().Be(editor.Document.Text);
    }

    [AvaloniaFact]
    public async Task A_save_writes_a_text_that_was_given_up_for_a_file_that_has_gone()
    {
        var editor = Open("README.md", "base");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        answers.Enqueue(() => { File.Delete(At("README.md")); return Answer.Reload; });
        Reported("README.md");

        await editor.SaveAsync();

        File.ReadAllText(At("README.md")).Should().Be("mine");
        editor.IsDirty.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_locked_file_is_looked_at_again_once_its_let_go()
    {
        var editor = Open("README.md");
        // No folder is watched from here, so the only report is this test's, and the next look is HexIDE's own.
        settings.ReloadFilesChangedOutsideIde.Returns(false);
        settings.PropertyChanged += Raise.Event<System.ComponentModel.PropertyChangedEventHandler>(
            settings, new System.ComponentModel.PropertyChangedEventArgs(nameof(ISettingsService.ReloadFilesChangedOutsideIde)));
        watcher.WatchedDirectories.Should().BeEmpty();
        File.WriteAllText(At("README.md"), "theirs");
        using (new FileStream(At("README.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Reported("README.md");
        editor.Document.Text.Should().StartWith("one", "it can't be read, so nothing is known of it");
        editor.IsDirty.Should().BeFalse();

        settings.ReloadFilesChangedOutsideIde.Returns(true);
        clock.UtcNow.Returns(new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc));
        var waited = Stopwatch.StartNew();
        while (editor.Document.Text != "theirs" && waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            Thread.Sleep(20);
            Dispatcher.UIThread.RunJobs();
        }

        editor.Document.Text.Should().Be("theirs");
        asked.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task A_save_over_a_locked_file_fails_and_keeps_the_edit_and_the_question()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        using (new FileStream(At("README.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await editor.Invoking(e => e.SaveAsync()).Should().ThrowAsync<IOException>();

        editor.Document.Text.Should().Be("mine");
        editor.IsDirty.Should().BeTrue();
        Answers(Answer.Cancel);
        await editor.SaveAsync();
        asked.Should().ContainSingle("the change is still there to be asked about");
        File.ReadAllText(At("README.md")).Should().Be("theirs");
    }

    // Ctrl+S, the question, Keep, and then the write fails: without a word, the developer would take it for saved.
    [AvaloniaFact]
    public async Task A_save_by_hand_that_fails_after_a_keep_says_why()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Keep);
        // Where the save lands is judged again after the question, just before the write. That's what fails here.
        var judged = 0;
        editor.WriteGate = (_, _) => ++judged == 2 ? throw new IOException("It's in use.") : Task.FromResult(true);

        (await editor.SaveBeforeClosingAsync()).Should().BeFalse();

        asked.Should().ContainSingle();
        await windows.Received(1).MessageBox(Arg.Is<string>(text => text.StartsWith("README.md\n\n")), Arg.Any<string>(),
            MessageBoxButtons.Ok, MessageBoxIcon.Warning);
        editor.Document.Text.Should().Be("mine");
        editor.IsDirty.Should().BeTrue();
        File.ReadAllText(At("README.md")).Should().Be("theirs");
    }

    // Some programs save by deleting the file and writing a new one, and git does on a switch of branch.
    [AvaloniaFact]
    public void A_file_that_goes_and_comes_back_is_asked_about_then()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.Delete(At("README.md"));
        Reported("README.md");
        asked.Should().BeEmpty();
        editor.Document.Text.Should().Be("mine");
        editor.IsDirty.Should().BeTrue();

        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Keep);
        Reported("README.md");

        asked.Should().ContainSingle();
        editor.Document.Text.Should().Be("mine");
    }

    // ── A save, and the question that's there already ──

    [AvaloniaTheory]
    [InlineData("Keep", "mine")]
    [InlineData("Reload", "theirs")]
    [InlineData("Cancel", "theirs")]
    public async Task A_save_waits_for_the_answer_to_the_question_that_is_up(string choice, string saved)
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        Task? saving = null;
        answers.Enqueue(() =>
        {
            saving = editor.SaveAsync();
            saving.IsCompleted.Should().BeFalse();
            return Enum.Parse<Answer>(choice);
        });

        Reported("README.md");
        await saving!;

        asked.Should().ContainSingle("the one answer is for both");
        File.ReadAllText(At("README.md")).Should().Be(saved);
        editor.IsDirty.Should().Be(choice == "Cancel");
    }

    // While HexIDE is minimised its question waits. A sign-out saves first, and can't wait for that.
    [AvaloniaTheory]
    [InlineData("Keep", "mine", "Agreed")]
    [InlineData("Reload", "theirs", "Taken")]
    [InlineData("Cancel", "theirs", "Unanswered")]
    public async Task A_save_asks_a_question_that_was_still_waiting(string choice, string saved, string came)
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        List<CarriedFileQuestion> waiting = [];
        var watching = editor.AgreeWithDiskAsync(question => { waiting.Add(question); return question.Answered; });
        Answers(Enum.Parse<Answer>(choice));

        await editor.SaveAsync();

        (await watching).ToString().Should().StartWith(came);
        waiting.Should().ContainSingle().Which.Show().Should().BeFalse("it has been asked");
        asked.Should().ContainSingle();
        File.ReadAllText(At("README.md")).Should().Be(saved);
        editor.IsDirty.Should().Be(choice == "Cancel");
    }

    // The window is minimised between the two, so the second question would wait as well.
    [AvaloniaFact]
    public async Task A_save_asks_the_next_question_too()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "first");
        List<CarriedFileQuestion> waiting = [];
        var watching = editor.AgreeWithDiskAsync(question => { waiting.Add(question); return question.Answered; });
        waiting[0].Show().Should().BeTrue();
        var saving = editor.SaveAsync();
        File.WriteAllText(At("README.md"), "second");
        Answers(Answer.Keep);

        waiting[0].Give(CarriedFileQuestion.Answer.Keep);
        await saving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await watching;
        waiting.Should().ContainSingle();
        asked.Should().ContainSingle();
        File.ReadAllText(At("README.md")).Should().Be("mine");
    }

    [AvaloniaFact]
    public async Task HexIDEs_own_write_reported_during_a_later_edit_asks_nothing()
    {
        var editor = Open("README.md");
        editor.Document.Text = "first";
        await editor.SaveAsync();
        editor.Document.Text = "second";
        await editor.SaveAsync();
        editor.Document.Text = "third";

        Reported("README.md");
        Reported("README.md");

        asked.Should().BeEmpty();
        editor.Document.Text.Should().Be("third");
        editor.IsDirty.Should().BeTrue();

        File.WriteAllText(At("README.md"), "theirs");
        Answers(Answer.Reload);
        Reported("README.md");
        editor.Document.Text.Should().Be("theirs");
    }

    // ── What a wait can outlive ──

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_save_writes_nothing_once_its_tab_has_closed(bool atTheQuestion)
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        if (atTheQuestion)
        {
            File.WriteAllText(At("README.md"), "theirs");
            answers.Enqueue(() => { editor.Dispose(); return Answer.Keep; });
        }
        else
            editor.WriteGate = (_, _) => { editor.Dispose(); return Task.FromResult(true); };
        var before = File.ReadAllText(At("README.md"));

        await editor.SaveAsync();

        File.ReadAllText(At("README.md")).Should().Be(before);
    }

    [AvaloniaFact]
    public async Task Closing_the_tab_ends_a_question_that_is_still_waiting()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        var watching = editor.AgreeWithDiskAsync(question => question.Answered);

        editor.Dispose();

        (await watching).Should().Be(RelatedDocumentEditorViewModel.DiskAgreement.Unanswered);
        editor.Document.Text.Should().Be("mine");
    }

    [AvaloniaFact]
    public async Task Closing_the_tab_ends_a_saves_own_question()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        File.WriteAllText(At("README.md"), "theirs");
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(new TaskCompletionSource<bool>().Task);
        var saving = editor.SaveAsync();
        saving.IsCompleted.Should().BeFalse();

        editor.Dispose();

        await saving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        File.ReadAllText(At("README.md")).Should().Be("theirs");
    }

    [AvaloniaFact]
    public void A_file_that_moved_is_followed_where_it_is()
    {
        var editor = Open("README.md");
        File.Move(At("README.md"), At("MOVED.md"));
        editor.RelatedDocument!.AbsolutePath = At("MOVED.md");
        File.WriteAllText(At("MOVED.md"), "theirs");

        Reported("MOVED.md");

        editor.Document.Text.Should().Be("theirs");
    }

    // docs is watched for README.md alone, so nothing else that changes there is HexIDE's to read.
    [AvaloniaTheory]
    [InlineData("docs/unrelated.bas", false)]
    [InlineData("beside.bas", true)]
    public void Only_a_folder_with_the_projects_own_files_has_its_other_files_read(string changed, bool read)
    {
        Open("docs/README.md");
        File.WriteAllText(At(changed), "Option Explicit");
        List<string> reads = [];
        var readBytes = FileWatcherService.ReadBytes;
        FileWatcherService.ReadBytes = path => { reads.Add(path); return readBytes(path); };
        try { Reported(changed); }
        finally { FileWatcherService.ReadBytes = readBytes; }

        reads.Should().HaveCount(read ? 1 : 0);
    }

    // Edits, undos, saves, closings and another program's writes and deletions, in any order, some of them while a question is up. A tab
    // that says nothing's unsaved must hold what the file has held, since the last Keep where there was one. And a save that worked must
    // have written it.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Nothing_typed_is_lost_whatever_the_order(int seed)
    {
        var random = new Random(seed);
        string[] texts = ["base", "A", "AB", "C"];
        for (var round = 0; round < 60; round++)
        {
            var name = $"r{round}.md";
            var editor = Open(name, "base");
            List<string> steps = [];
            HashSet<string> held = ["base"];
            void SeeFile() { if (File.Exists(At(name))) held.Add(File.ReadAllText(At(name))); }
            var gaveUp = false;
            void Outside()
            {
                switch (random.Next(4))
                {
                    case 0: File.Delete(At(name)); steps.Add("deleted"); break;
                    case 1: editor.Document.Text = texts[random.Next(4)]; steps.Add("typed " + editor.Document.Text); break;
                    case 2: if (editor.Document.UndoStack.CanUndo) editor.Document.UndoStack.Undo(); steps.Add("undone to " + editor.Document.Text); break;
                    default:
                        var text = texts[random.Next(4)];
                        File.WriteAllText(At(name), text);
                        held.Add(text);
                        steps.Add("file is " + text);
                        break;
                }
            }
            for (var step = 0; step < 12; step++)
            {
                answers.Clear();
                for (var i = 0; i < 20; i++)
                    answers.Enqueue(() =>
                    {
                        for (var n = random.Next(3); n > 0; n--) Outside();
                        var answer = (Answer)random.Next(3);
                        gaveUp |= answer == Answer.Reload;
                        if (answer == Answer.Keep) { held.Clear(); SeeFile(); }
                        steps.Add("answered " + answer);
                        return answer;
                    });
                switch (random.Next(5))
                {
                    case 0: Reported(name); steps.Add("looked"); break;
                    case 1:
                        var (before, unsaved) = (editor.Document.Text, editor.IsDirty);
                        gaveUp = false;
                        var closes = await editor.SaveBeforeClosingAsync();
                        steps.Add($"saved {closes}");
                        if (closes && unsaved && !gaveUp && editor.Document.Text == before)
                            File.ReadAllText(At(name)).Should().Be(before, string.Join("; ", steps));
                        break;
                    default: Outside(); break;
                }
                SeeFile();
                if (!editor.IsDirty)
                    held.Should().Contain(editor.Document.Text, string.Join("; ", steps));
            }
        }
    }

    [AvaloniaFact]
    public async Task A_file_that_moves_while_its_save_waits_is_saved_where_it_is()
    {
        var editor = Open("README.md");
        editor.Document.Text = "mine";
        List<string> judged = [];
        editor.WriteGate = (carried, path) =>
        {
            judged.Add(Path.GetFileName(path));
            if (judged.Count == 1)
            {
                File.Move(path, At("MOVED.md"));
                carried.AbsolutePath = At("MOVED.md");
            }
            return Task.FromResult(true);
        };

        await editor.SaveAsync();

        judged.Should().Equal("README.md", "MOVED.md");
        File.Exists(At("README.md")).Should().BeFalse();
        File.ReadAllText(At("MOVED.md")).Should().Be("mine");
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
