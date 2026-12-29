using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.IO;
using HexIDE.Forms.ViewModels;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

// What other programs write, and what the user types, around the moment in which a project is closed and opened again (#8586).
public sealed partial class ProjectFileChangedOutsideTests
{
    private const string Marks = "<<<<<<< HEAD\r\n" + Head + "=======\r\n" + Head + ">>>>>>> b\r\n" + One + Tail;

    private const string Unreadable = "Str.StatusBar.ProjectNotReloaded P.vbp";

    private int Boxes => windows.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox));

    private async Task SwitchTo(string members, string file = "P.vbp", string name = "P")
    {
        opened = 0;
        WriteProject((Head + members + Tail).Replace("\"P\"", $"\"{name}\""), file);
        (await Wait(() => opened == 1)).Should().BeTrue($"{file} has other modules now");
        await Quiet();
    }

    // ── A switch back is a change like the first one ────────

    // Two projects in one folder, one open at a time. What the closed one's file held was remembered as dealt with.
    [AvaloniaFact]
    public async Task A_project_that_wasnt_open_at_the_first_switch_follows_the_next_ones()
    {
        await Open(One);
        foreach (var members in new[] { One, One + Two, One })
        {
            WriteProject((Head + members + Tail).Replace("\"P\"", "\"Server\""), "Server.vbp");
            await Quiet();
        }
        await service.UnloadAllProjects();
        await service.OpenProject(FileOf("Server.vbp"));
        await Wait(() => false, 600);

        await SwitchTo(One + Two, "Server.vbp", "Server");
        Modules.Should().Equal("Module1", "Module2");
        await SwitchTo(One, "Server.vbp", "Server");
        Modules.Should().Equal("Module1");
        questions.Should().BeEmpty();
    }

    // Keep was an answer about the project as it was open then.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_version_that_was_kept_out_once_is_followed_after_the_project_was_opened_again(bool byHand)
    {
        var before = await Open(One);
        before.Modules[0].UpdateCode(before.Modules[0].Code + Edit);
        WriteProject(Head + One + Two + Tail);
        (await Wait(() => questions.Count == 1)).Should().BeTrue();
        await Quiet();
        await service.SaveProject(before, saveAs: false);
        if (byHand)
        {
            // Back on the first branch while nothing was open.
            await service.UnloadAllProjects();
            WriteProject(Head + One + Tail);
            await Quiet();
            await service.OpenProject(FileOf("P.vbp"));
            await Wait(() => false, 600);
            Modules.Should().Equal("Module1");
        }
        else
        {
            await SwitchTo(One + Two + Three);
            questions.Clear();
        }

        await SwitchTo(One + Two);

        Modules.Should().Equal("Module1", "Module2");
        questions.Should().HaveCount(byHand ? 1 : 0);
    }

    // ── What's written while it's closed ────────────────────

    // git is still writing. The file had been read already, and nobody watched its folder yet.
    [AvaloniaTheory]
    [InlineData("Module1.bas", One + Three)]
    [InlineData("Unter/Module1.bas", "Module=Module1; Unter\\Module1.bas\r\n" + Three)]
    public async Task A_module_written_after_it_was_read_is_read_again(string file, string members)
    {
        await Open();
        Directory.CreateDirectory(FileOf("Unter"));
        File.WriteAllText(FileOf(file), Text("Module1"));
        Write("Module3");
        await Quiet();
        var written = 0;
        manager.ProjectUnloaded += _ =>
        {
            if (written++ == 0) File.WriteAllText(FileOf(file), Text("Module1") + Theirs);
        };

        WriteProject(Head + members + Tail);
        (await Wait(() => readAgain > 0)).Should().BeTrue();
        await Quiet();

        Project.Modules[0].Code.Should().EndWith(Theirs);
        opened.Should().Be(1);
        questions.Should().BeEmpty();
        service.HasUnsavedChanges(Project).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_second_switch_in_that_moment_is_followed_too()
    {
        await Open();
        Write("Module3");
        await Quiet();
        var written = 0;
        manager.ProjectUnloaded += _ =>
        {
            if (written++ == 0) WriteProject(Head + Two + Tail);
        };

        WriteProject(Head + One + Three + Tail);
        (await Wait(() => opened == 2)).Should().BeTrue();

        Modules.Should().Equal("Module2");
    }

    // ── A checkout that takes its time ──────────────────────

    // Each file comes before the wait for it is over, and all of them take much longer.
    [AvaloniaFact]
    public async Task It_waits_as_long_as_the_files_keep_coming()
    {
        await Open(One);
        string[] names = ["Module3", "Module4", "Module5", "Module6", "Module7"];
        WriteProject(Head + One + string.Concat(names.Select(name => $"Module={name}; {name}.bas\r\n")) + Tail);
        foreach (var name in names)
        {
            await Wait(() => false, 1100);
            opened.Should().Be(0, $"{name} isn't there yet");
            Write(name);
        }

        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        Modules.Should().Equal(["Module1", .. names]);
        opened.Should().Be(1);
        Boxes.Should().Be(0);
    }

    // It's there, and yet it couldn't be read. It would never have joined the project.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_waits_for_a_module_that_another_program_is_still_writing(bool ends)
    {
        await Open(One);
        Write("Module3");
        using (var writing = new FileStream(FileOf("Module3.bas"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            WriteProject(Head + One + Three + Tail);
            await Wait(() => false, 1300);
            opened.Should().Be(0);
            if (!ends)
                (await Wait(() => opened > 0)).Should().BeTrue("it doesn't wait for ever");
        }
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        Modules.Should().Equal(ends ? ["Module1", "Module3"] : ["Module1"]);
        Boxes.Should().Be(ends ? 0 : 1);
    }

    // git deletes a file and writes it anew, one after another, so at any moment one isn't there.
    [AvaloniaFact]
    public async Task It_opens_once_when_a_long_checkout_is_over()
    {
        await Open();
        WriteProject(Head + One + Three + Tail);
        Write("Module3");
        // Its clock goes by git's steps. On a busy machine this program can stand still for a second, and to the watcher that's a checkout that is over.
        var began = DateTime.UtcNow;
        var passed = 0;
        now = () => began.AddMilliseconds(Volatile.Read(ref passed));
        for (var i = 0; i < 30; i++)
        {
            File.Delete(FileOf(i % 2 == 0 ? "Module1.bas" : "Module3.bas"));
            await Wait(() => false, 100);
            Volatile.Write(ref passed, passed + 100);
            Write(i % 2 == 0 ? "Module1" : "Module3", i < 28 ? "' halb\r\n" : Theirs);
            await Wait(() => false, 50);
            if (i == 10)
                await Task.Delay(1000, TestContext.Current.CancellationToken);
            Volatile.Write(ref passed, passed + 50);
            opened.Should().Be(0);
        }
        var ended = DateTime.UtcNow;
        now = () => began.AddMilliseconds(passed) + (DateTime.UtcNow - ended);

        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        opened.Should().Be(1);
        Modules.Should().Equal("Module1", "Module3");
        Project.Modules.Should().OnlyContain(module => module.Code.EndsWith(Theirs));
        messages.Should().NotContain(Unreadable);
        Boxes.Should().Be(0);
    }

    // Some program writes a file there all the time.
    [AvaloniaFact]
    public async Task It_doesnt_wait_for_a_folder_that_is_never_quiet()
    {
        await Open();
        watcher.Value.MostPutBack = 1;
        Write("Module3");
        WriteProject(Head + One + Three + Tail);

        for (var over = DateTime.UtcNow.AddSeconds(20); opened == 0 && DateTime.UtcNow < over;)
        {
            Write("Module1", $"' {DateTime.UtcNow.Ticks}\r\n");
            await Wait(() => false, 100);
        }

        opened.Should().Be(1);
        Modules.Should().Equal("Module1", "Module3");
    }

    // ── A project is never left closed ──────────────────────

    public enum Turned { IntoMarks, IntoNothing, Gone }

    private void Turn(Turned what)
    {
        if (what == Turned.Gone) File.Delete(FileOf("P.vbp"));
        else WriteProject(what == Turned.IntoMarks ? Marks : "");
    }

    // The project file names a module that isn't there, and while HexIDE waits for it a merge leaves its marks.
    [AvaloniaTheory]
    [InlineData(Turned.IntoMarks)]
    [InlineData(Turned.IntoNothing)]
    [InlineData(Turned.Gone)]
    public async Task One_that_cant_be_read_after_the_wait_leaves_the_project_open(Turned what)
    {
        var before = await Open();
        WriteProject(Head + One + Three + Tail);
        await Wait(() => false, 900);
        opened.Should().Be(0, "it's waiting for Module3");

        Turn(what);
        await Quiet();
        await Quiet();

        Project.Should().BeSameAs(before);
        opened.Should().Be(0);
        if (what != Turned.Gone) messages.Should().Equal(Unreadable);
        Boxes.Should().Be(0);

        // And once the merge is done, it's followed.
        Write("Module3");
        await SwitchTo(One + Three);
        Modules.Should().Equal("Module1", "Module3");
    }

    [AvaloniaTheory]
    [InlineData(Turned.IntoMarks)]
    [InlineData(Turned.Gone)]
    public async Task One_that_cant_be_read_after_a_question_leaves_the_project_open(Turned what)
    {
        var before = await Open();
        before.Modules[1].UpdateCode(before.Modules[1].Code + Edit);
        choose = question => question.ReloadAll();
        answer = list =>
        {
            Turn(what);
            list.No();
        };

        WriteProject(Head + One + Two + Three + Tail);
        Write("Module3");
        (await Wait(() => lists.Count > 0)).Should().BeTrue();
        await Quiet();

        Project.Should().BeSameAs(before);
        before.Modules[1].Code.Should().EndWith(Edit, "nothing was closed, so nothing was given up");
        opened.Should().Be(0);
    }

    // Once it's being closed, nothing more is read: whatever becomes of the file then, the project opens as it was read.
    [AvaloniaTheory]
    [InlineData(Turned.IntoMarks)]
    [InlineData(Turned.IntoNothing)]
    [InlineData(Turned.Gone)]
    public async Task One_that_turns_bad_as_the_project_closes_is_open_as_it_was_read(Turned what)
    {
        await Open();
        Write("Module3");
        await Quiet();
        manager.ProjectUnloaded += _ => Turn(what);

        WriteProject(Head + One + Three + Tail);
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        Modules.Should().Equal("Module1", "Module3");
        opened.Should().Be(1);
        if (what != Turned.Gone) messages.Should().Equal("Str.StatusBar.FileReloaded P.vbp", Unreadable);
        Boxes.Should().Be(0);
    }

    // In a group its line would go from the group's file with the next save.
    [AvaloniaFact]
    public async Task In_a_group_no_save_finds_the_project_missing()
    {
        var (a, _) = await OpenTwoThatShareModule1();
        var seen = new List<string>();
        manager.ProjectUnloaded += _ => Dispatcher.UIThread.Post(() => seen.AddRange(manager.LoadedProjects.Select(project => project.Name)),
            DispatcherPriority.MaxValue);

        await SwitchTo(One + Two, "A.vbp", "A");

        seen.Should().Equal(["A", "B"], "nothing gets a turn between closing it and opening it again");
        manager.LoadedProjects.Should().NotContain(a);
    }

    // ── Where a path leads is judged each time ──────────────

    public static bool CanStandIn => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    // A folder outside the project's that the walk refuses as it would another computer. A link to it can be made while HexIDE waits.
    private string FolderAway(out IDisposable restored)
    {
        var away = Directory.CreateTempSubdirectory("hexide-away-").FullName;
        var attributesOf = LocalPath.Attributes;
        LocalPath.Attributes = path => path.StartsWith(away, StringComparison.OrdinalIgnoreCase)
            ? throw new IOException("stands in for a computer the walk won't contact") : attributesOf(path);
        restored = new HexIDE.Utils.ActionDisposable(() =>
        {
            LocalPath.Attributes = attributesOf;
            DirectoryCleanup.DeleteWhenReleased(away);
        });
        return away;
    }

    [AvaloniaFact(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(CanStandIn))]
    public async Task A_folder_that_becomes_a_link_to_another_computer_isnt_asked_about()
    {
        await Open();
        var away = FolderAway(out var restored);
        using var _ = restored;
        File.WriteAllText(Path.Join(away, "Module4.bas"), Text("Module4"));
        var asked = new List<string>();
        var fileExists = ProjectPathReach.FileExists;
        ProjectPathReach.FileExists = path =>
        {
            asked.Add(path);
            return fileExists(path);
        };
        try
        {
            WriteProject(Head + One + "Module=Module4; Unter\\Module4.bas\r\n" + Tail);
            await Wait(() => false, 900);
            opened.Should().Be(0);
            asked.Should().NotBeEmpty("it's waiting for the file");
            Directory.CreateSymbolicLink(FileOf("Unter"), away);
            asked.Clear();
            (await Wait(() => opened > 0)).Should().BeTrue();
        }
        finally { ProjectPathReach.FileExists = fileExists; }

        asked.Should().BeEmpty();
        Modules.Should().Equal("Module1");
    }

    [AvaloniaFact(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(CanStandIn))]
    public async Task A_project_file_that_becomes_one_isnt_read()
    {
        var before = await Open();
        var away = FolderAway(out var restored);
        using var _ = restored;
        File.WriteAllText(Path.Join(away, "P.vbp"), Head + One + Tail);
        WriteProject(Head + One + Three + Tail);
        await Wait(() => false, 900);

        File.Delete(FileOf("P.vbp"));
        File.CreateSymbolicLink(FileOf("P.vbp"), Path.Join(away, "P.vbp"));
        await Quiet();
        await Quiet();

        Project.Should().BeSameAs(before);
        opened.Should().Be(0);
    }

    // ── What's typed, and what's in no file ─────────────────

    // Opening can still have something to read or to say while the project is in its place already.
    [AvaloniaFact]
    public async Task Whats_typed_into_the_project_files_own_tab_meanwhile_stays_and_a_save_asks()
    {
        await Open();
        var tab = new ProjectFileDocumentViewModel(new ProjectFileSource(Project), events, service);
        open.Add(tab);
        Write("Module3");
        await Quiet();
        var reading = new TaskCompletionSource();
        loadingSidecar = () => reading.Task;

        WriteProject(Head + One + Three + Tail);
        (await Wait(() => opened > 0)).Should().BeTrue();
        tab.Document.Insert(tab.Document.TextLength, "Description=\"meins\"\r\n");
        reading.SetResult();
        await Quiet();

        tab.Applying.Should().BeFalse();
        tab.IsModified.Should().BeTrue();
        tab.Document.Text.Should().Contain("meins").And.Contain("Module2.bas", "it was typed into the file as it was before");
        tab.Source.Owner.Should().BeSameAs(Project);
        choose = question => question.Cancel();
        var save = () => tab.SaveAsync();
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().ContainSingle().Which.Should().Equal("P.vbp");
        File.ReadAllText(FileOf("P.vbp")).Should().Contain("Module3.bas").And.NotContain("meins");
    }

    // Each unsaved text is asked about once, though everything is read again after the answers.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Each_unsaved_text_is_asked_about_once(bool save)
    {
        await Open();
        var tab = new ProjectFileDocumentViewModel(new ProjectFileSource(Project), events, service);
        open.Add(tab);
        tab.Document.Insert(tab.Document.TextLength, "Description=\"meins\"\r\n");
        foreach (var module in Project.Modules)
            module.UpdateCode(module.Code + Edit);
        choose = question => question.ReloadAll();
        answer = list => { if (save && list.ChangedFiles[0].Name != "P.vbp") list.Yes(); else list.No(); };

        WriteProject(Head + One + Two + Three + Tail);
        Write("Module3");
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle();
        lists.Should().BeEquivalentTo(new[] { new[] { "P.vbp" }, ["Module1", "Module2"] });
        Modules.Should().Equal("Module1", "Module2", "Module3");
        Project.Modules[0].Code.EndsWith(Edit).Should().Be(save);
        tab.Document.Text.Should().Be(File.ReadAllText(FileOf("P.vbp"))).And.Contain("Module3");
        tab.IsModified.Should().BeFalse();
    }

    // A virus scanner looks at the file just as the wait for another one is over.
    [AvaloniaFact]
    public async Task One_that_is_held_as_the_wait_ends_is_waited_for_too()
    {
        await Open();
        WriteProject(Head + One + Three + Tail);
        await Wait(() => false, 900);
        using (Lock())
            await Wait(() => false, 1800);
        opened.Should().Be(0);

        (await Wait(() => opened > 0)).Should().BeTrue();
        Modules.Should().Equal("Module1");
    }

    // A module that was missing before the change won't come now either.
    [AvaloniaFact]
    public async Task It_doesnt_wait_for_a_module_that_was_missing_all_along()
    {
        await Open(One + Three, wait: TimeSpan.FromSeconds(30));
        Boxes.Should().Be(1, "Module3 isn't there");

        Write("Module2");
        WriteProject(Head + One + Two + Three + Tail);

        (await Wait(() => opened > 0)).Should().BeTrue();
        Modules.Should().Equal("Module1", "Module2");
    }

    // The time for the files begins once the project file has been read, however long that took.
    [AvaloniaFact]
    public async Task A_project_file_that_takes_long_to_read_leaves_its_modules_their_time()
    {
        await Open(wait: TimeSpan.FromSeconds(3));
        WriteProject(Head + One + Three + Tail);
        using (Lock())
            await Wait(() => false, 2700);
        await Wait(() => false, 1600);
        opened.Should().Be(0);

        Write("Module3");
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();
        Modules.Should().Equal("Module1", "Module3");
        Boxes.Should().Be(0);
    }

    // Reload in the middle of a checkout, in a save and in the watcher's question. Opened at once, the project would never have had Module3.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reload_waits_for_the_modules_that_are_still_to_come(bool inASave)
    {
        var project = await Open();
        project.Description = "neu";
        choose = question =>
        {
            // The question stood for a while, and here's the next branch.
            if (!inASave) WriteProject(Head + One + Three + Tail);
            question.ReloadAll();
        };
        answer = list => list.No();

        WriteProject(Head + One + (inASave ? Three : "") + Tail);
        var save = inASave ? service.SaveProject(project, saveAs: false) : Task.CompletedTask;
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Wait(() => false, 700);
        opened.Should().Be(0, "git is still at it");
        Write("Module3");
        (await Wait(() => opened > 0)).Should().BeTrue();
        var saving = () => save;
        if (inASave) await saving.Should().ThrowAsync<OperationCanceledException>("a reload saves nothing");
        await Quiet();

        Modules.Should().Equal("Module1", "Module3");
        questions.Should().ContainSingle();
        opened.Should().Be(1);
        Boxes.Should().Be(0);
    }

    // The old text is on screen while HexIDE waits, and somebody goes on typing into what was given up a moment ago.
    [AvaloniaTheory]
    [InlineData("the question")]
    [InlineData("the list")]
    public async Task Whats_typed_into_one_that_was_given_up_is_asked_about(string givenUpIn)
    {
        await Open();
        var module = Project.Modules[0];
        module.UpdateCode(module.Code + Edit);
        choose = question => question.ReloadAll();
        answer = list => list.No();
        if (givenUpIn == "the question") Write("Module1", Theirs);

        WriteProject(Head + One + Three + Tail);
        var before = givenUpIn == "the question" ? 0 : 1;
        (await Wait(() => questions.Count == 1 && lists.Count == before)).Should().BeTrue();
        await Wait(() => false, 400);
        opened.Should().Be(0, "Module3 isn't there yet");
        module.UpdateCode(module.Code + "' seitdem\r\n");
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().BeEquivalentTo(before == 0 ? ["P.vbp", "Module1"] : new[] { "P.vbp" });
        lists.Should().HaveCount(before + 1).And.OnlyContain(list => list.Single() == "Module1");
    }

    // One question names a project file and a module of the group's other project. That module isn't in the wait, and is on screen all the same.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Whats_typed_into_the_other_projects_module_meanwhile_is_asked_about(bool typed)
    {
        Write("Module1");
        Write("Module2");
        WriteProject((Head + One + Tail).Replace("\"P\"", "\"A\""), "A.vbp");
        WriteProject((Head + Two + Tail).Replace("\"P\"", "\"B\""), "B.vbp");
        WriteProject("VBGROUP 5.0\r\nStartupProject=A.vbp\r\nProject=B.vbp\r\n", "G.vbg");
        await service.OpenProject(FileOf("G.vbg"));
        _ = watcher.Value;
        await Wait(() => false, 600);
        opened = 0;
        var other = manager.LoadedProjects[1].Modules.Single();
        other.UpdateCode(other.Code + Edit);
        manager.LoadedProjects[0].Description = "neu";
        choose = question => question.ReloadAll();

        Write("Module2", Theirs);
        WriteProject((Head + One + Three + Tail).Replace("\"P\"", "\"A\""), "A.vbp");
        (await Wait(() => questions.Count == 1)).Should().BeTrue();
        await Wait(() => false, 400);
        opened.Should().Be(0, "Module3 isn't there yet");
        choose = question => question.KeepAll();
        if (typed) other.UpdateCode(other.Code + "' seitdem\r\n");
        Write("Module3");
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        questions[0].Should().BeEquivalentTo("A.vbp", "Module2");
        questions.Skip(1).Should().BeEquivalentTo(typed ? [["Module2"]] : Array.Empty<string[]>());
        other.Code.EndsWith(Edit + "' seitdem\r\n").Should().Be(typed);
        other.Code.Contains(Edit).Should().Be(typed);
        manager.LoadedProjects[1].Modules.Single().Should().BeSameAs(other, "its project stays open");
    }

    // Reload in the save of the project file's own tab: the text that was saved is given up, and what's typed after that isn't.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Whats_typed_into_the_own_tab_while_its_reload_waits_stays(bool typed)
    {
        await Open(watched: false);
        var tab = new ProjectFileDocumentViewModel(new ProjectFileSource(Project), events, service);
        open.Add(tab);
        tab.Document.Insert(tab.Document.TextLength, "Description=\"meins\"\r\n");
        choose = question => question.ReloadAll();
        WriteProject(Head + One + Three + Tail);

        var save = tab.SaveAsync();
        await Wait(() => false, 500);
        opened.Should().Be(0);
        if (typed) tab.Document.Insert(tab.Document.TextLength, "Comments=\"seitdem\"\r\n");
        (await save).Should().BeFalse("a reload saves nothing");

        opened.Should().Be(1);
        tab.IsModified.Should().Be(typed);
        if (!typed)
        {
            tab.Document.Text.Should().Be(File.ReadAllText(FileOf("P.vbp")));
            return;
        }
        tab.Document.Text.Should().Contain("seitdem");
        choose = question => question.Cancel();
        var again = () => tab.SaveAsync();
        await again.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().HaveCount(2, "it was typed into the file as it was before");
    }

    // The watcher's own wait gives way to these, and so does one that somebody has chosen.
    [AvaloniaTheory]
    [InlineData("run")]
    [InlineData("build")]
    [InlineData("dialog")]
    [InlineData("save")]
    public async Task A_reload_that_waits_gives_way(string what)
    {
        var before = await Open(wait: TimeSpan.FromSeconds(1));
        before.Description = "neu";
        choose = question => question.ReloadAll();
        answer = list => list.No();
        WriteProject(Head + One + Three + Tail);
        (await Wait(() => questions.Count == 1)).Should().BeTrue();
        await Wait(() => false, 200);

        var asking = new TaskCompletionSource<bool>();
        var save = Task.CompletedTask;
        switch (what)
        {
            case "run": runner.IsRunning.Returns(true); break;
            case "build": builds.TryEnter().Should().BeTrue(); break;
            case "dialog": windows.IsNativeDialogOpen.Returns(true); break;
            default:
                before.Modules[0].UpdateCode(before.Modules[0].Code + Edit);
                Write("Module1", Theirs);
                windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(_ => asking.Task);
                save = service.SaveModule(before.Modules[0], saveAs: false);
                break;
        }
        if (what != "dialog") Write("Module3");
        await Wait(() => false, 1800);
        Project.Should().BeSameAs(before);
        opened.Should().Be(0);

        runner.IsRunning.Returns(false);
        if (what == "build") builds.Exit();
        windows.IsNativeDialogOpen.Returns(false);
        if (what == "dialog")
        {
            // Longer than the files have: their time begins anew.
            await Wait(() => false, 400);
            Write("Module3");
        }
        asking.SetResult(true);   // Keep
        await save;
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        Modules.Should().Equal("Module1", "Module3");
        Project.Modules[0].Code.EndsWith(Edit).Should().Be(what == "save");
        service.HasUnsavedChanges(Project).Should().BeFalse();
    }

    // Keep in a save of the whole project, while Reload still waits: that's the last word.
    [AvaloniaFact]
    public async Task A_save_that_writes_the_project_file_meanwhile_ends_the_reload()
    {
        var before = await Open(wait: TimeSpan.FromSeconds(3));
        before.Description = "neu";
        choose = question => question.ReloadAll();
        WriteProject(Head + One + Three + Tail);
        (await Wait(() => questions.Count == 1)).Should().BeTrue();
        await Wait(() => false, 300);

        choose = question => question.KeepAll();
        await service.SaveProject(before, saveAs: false);
        Write("Module3");
        await Wait(() => false, 4500);

        Project.Should().BeSameAs(before);
        opened.Should().Be(0);
        File.ReadAllText(FileOf("P.vbp")).Should().Contain("Module2").And.Contain("neu");
    }

    // Yes to the list saves its files one after the other, and waits while a language server is told of each. What's typed meanwhile is in no file, whether
    // the module was ticked or not (found by hexide-read).
    [AvaloniaTheory]
    [InlineData("ticked")]
    [InlineData("unticked")]
    [InlineData("nothing typed")]
    public async Task Whats_typed_while_the_lists_files_are_saved_is_asked_about(string how)
    {
        const string since = "' seitdem\r\n";
        var client = Substitute.For<HexIDE.Lsp.ILspClient>();
        var told = new TaskCompletionSource();
        var saving = 0;
        client.SaveDocumentAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ => { saving++; return told.Task; });
        await OpenCarried("meins ", client);
        var module = Project.Modules[0];
        module.UpdateCode(module.Code + Edit);
        choose = question => question.ReloadAll();
        answer = list =>
        {
            if (how == "unticked" && lists.Count == 1) list.SelectedFiles.Remove(list.SelectedFiles.Single(file => file.Module is not null));
            list.Yes();
        };

        Write("Module3");
        WriteProject(Head + One + Three + Notes + Tail);
        (await Wait(() => saving > 0)).Should().BeTrue();
        if (how != "nothing typed") module.UpdateCode(module.Code + since);
        await Wait(() => false, 200);
        told.SetResult();

        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();
        lists.Should().HaveCount(how == "nothing typed" ? 1 : 2);
        lists.Skip(1).Should().AllSatisfy(list => list.Should().Equal("Module1"));
        File.ReadAllText(FileOf("Module1.bas")).Contains("seitdem").Should().Be(how != "nothing typed");
        Modules.Should().Equal("Module1", "Module3");
    }

    // A file is read without holding HexIDE up, and nobody has given up what's typed in that moment (found by hexide-read).
    [AvaloniaTheory]
    [InlineData("untouched")]
    [InlineData("Reload was chosen")]
    [InlineData("Reload was chosen, and another one is read first")]
    public async Task Whats_typed_while_a_module_is_read_again_is_asked_about(string how)
    {
        const string since = "' seitdem\r\n";
        await Open();
        var module = Project.Modules[how.EndsWith("first") ? 1 : 0];
        var typed = false;
        if (how != "untouched")
            foreach (var edited in Project.Modules)
                edited.UpdateCode(edited.Code + Edit);
        choose = question =>
        {
            if (typed || how == "untouched") question.KeepAll();
            else question.ReloadAll();
        };
        // Told so just before a module's file is read, and the first thing that's done while it is.
        events.Subscribe<HexIDE.Events.ApplyAllUnsavedChangesEvent>(_ =>
        {
            if (typed || how != "untouched" && questions.Count == 0 || !new System.Diagnostics.StackTrace().ToString().Contains("AsItIs")) return;
            typed = true;
            Dispatcher.UIThread.Post(() => module.UpdateCode(module.Code + since), DispatcherPriority.Send);
        });

        Write("Module1", Theirs);
        if (how != "untouched") Write("Module2", Theirs);
        (await Wait(() => typed && questions.Count == (how == "untouched" ? 1 : 2))).Should().BeTrue();
        await Quiet();

        questions[^1].Should().Equal(module.Name);
        module.Code.Should().Contain("seitdem").And.NotContain(Theirs);
        File.ReadAllText(FileOf(module.Name + ".bas")).Should().EndWith(Theirs);
        if (how != "untouched")
            Project.Modules.Single(other => other != module).Code.Should().EndWith(Theirs, "that one was given up");
    }

    // Keep My Changes, or no answer, is about an edit. Once that's undone, the window showed the version before the other program's without a *, as if it were the
    // file's (#8852). It isn't read again by itself either: that would take away the Redo that brings the edit back.
    [AvaloniaTheory]
    [InlineData("Keep", "Reload")]
    [InlineData("Keep", "Keep")]
    [InlineData("Keep", "Cancel")]
    [InlineData("no answer", "Reload")]
    [InlineData("no answer", "Keep")]
    [InlineData("no answer", "Cancel")]
    public async Task What_was_kept_is_undone_and_the_next_save_asks_again(string first, string then)
    {
        var (module, original) = await KeptOverTheirs(first == "Keep");

        module.UpdateCode(original);
        await Quiet();
        module.Code.Should().Be(original);
        service.HasUnsavedChanges(module).Should().BeTrue("the file holds something else");
        questions.Should().ContainSingle();

        choose = question =>
        {
            if (then == "Reload") question.ReloadAll();
            else if (then == "Keep") question.KeepAll();
            else question.Cancel();
        };
        var save = () => service.SaveProject(Project, saveAs: false);
        if (then == "Keep") await save();
        else await save.Should().ThrowAsync<OperationCanceledException>();
        await Quiet();

        questions.Should().HaveCount(2);
        questions[1].Should().Equal("Module1.bas");
        module.Code.Should().Be(then == "Reload" ? original + Theirs : original);
        File.ReadAllText(FileOf("Module1.bas")).EndsWith(Theirs).Should().Be(then != "Keep");
        service.HasUnsavedChanges(module).Should().Be(then == "Cancel");
    }

    [AvaloniaFact]
    public async Task What_was_kept_is_saved_without_another_question()
    {
        var (module, original) = await KeptOverTheirs(keep: true);

        await service.SaveProject(Project, saveAs: false);

        questions.Should().ContainSingle();
        File.ReadAllText(FileOf("Module1.bas")).Should().EndWith(Edit);
        service.HasUnsavedChanges(module).Should().BeFalse();
        module.UpdateCode(original);
        await service.SaveProject(Project, saveAs: false);
        questions.Should().ContainSingle("Keep was spent with the first save");
        File.ReadAllText(FileOf("Module1.bas")).Should().NotContain(Edit);
    }

    private async Task<(ModuleDefinition Module, string Original)> KeptOverTheirs(bool keep)
    {
        await Open();
        var module = Project.Modules[0];
        var original = module.Code;
        module.UpdateCode(original + Edit);
        choose = question =>
        {
            if (keep) question.KeepAll();
            else question.Cancel();
        };
        Write("Module1", Theirs);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();
        return (module, original);
    }

    [AvaloniaFact]
    public async Task A_shared_copy_that_was_kept_counts_as_unsaved_too()
    {
        var (_, b) = await OpenTwoThatShareModule1();
        var original = b.Modules[0].Code;
        b.Modules[0].UpdateCode(original + Edit);
        choose = question => question.KeepAll();
        Write("Module1", Theirs);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        b.Modules[0].UpdateCode(original);

        service.HasUnsavedChanges(b.Modules[0]).Should().BeTrue();
    }

    // The copy that No to updating it has left behind is in the project whose own file changes now.
    [AvaloniaTheory]
    [InlineData("keep")]
    [InlineData("yes")]
    [InlineData("yes, but not over A's")]
    [InlineData("no")]
    public async Task A_copy_that_was_kept_back_is_asked_about_when_its_own_project_changes(string how)
    {
        var (a, b) = await OpenTwoThatShareModule1();
        a.Modules[0].UpdateCode(a.Modules[0].Code + Edit);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(MessageBoxResult.No);
        await service.SaveModule(a.Modules[0], saveAs: false);
        await Quiet();
        questions.Clear();
        var text = b.Modules[0].Code;
        if (how != "keep") choose = question => question.ReloadAll();
        answer = list =>
        {
            if (how == "yes")
                windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
                    Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(MessageBoxResult.Yes);
            if (how == "no") list.No(); else list.Yes();
        };

        WriteProject((Head + One + Two + Tail).Replace("\"P\"", "\"B\""), "B.vbp");
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        questions[0].Should().Equal("B.vbp");
        if (how == "keep")
        {
            manager.LoadedProjects.Should().Contain(b);
            b.Modules[0].Code.Should().Be(text);
            lists.Should().BeEmpty();
            return;
        }
        lists.Should().ContainSingle().Which.Should().Equal("Module1");
        if (how == "yes, but not over A's")
        {
            manager.LoadedProjects.Should().Contain(b, "its text is in no other place");
            b.Modules[0].Code.Should().Be(text);
            File.ReadAllText(FileOf("Module1.bas")).Should().EndWith(Edit);
            return;
        }
        manager.LoadedProjects.Should().NotContain(b);
        var now = manager.LoadedProjects.Single(project => project.Name == "B");
        now.Modules.Should().HaveCount(2);
        // Yes writes that copy, though nobody has typed in it since.
        now.Modules[0].Code.EndsWith(Edit).Should().Be(how == "no");
        File.ReadAllText(FileOf("Module1.bas")).EndsWith(Edit).Should().Be(how == "no");
    }

    // Saved as the list said, and typed into once more while HexIDE still waits for a file.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_that_was_saved_is_asked_about_again_if_its_typed_into_meanwhile(bool keptBack)
    {
        var (a, b) = await OpenTwoThatShareModule1();
        var box = MessageBoxResult.No;
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(_ => box);
        if (keptBack)
        {
            a.Modules[0].UpdateCode(a.Modules[0].Code + Edit);
            await service.SaveModule(a.Modules[0], saveAs: false);
            await Quiet();
            choose = question => question.ReloadAll();
        }
        else
        {
            b.Modules[0].UpdateCode(b.Modules[0].Code + "' eins\r\n");
            choose = question => question.ReloadAll();
        }
        box = MessageBoxResult.Yes;
        answer = list => list.Yes();

        WriteProject((Head + One + Three + Tail).Replace("\"P\"", "\"B\""), "B.vbp");
        (await Wait(() => lists.Count == 1)).Should().BeTrue();
        await Wait(() => false, 400);
        opened.Should().Be(0, "it reads the project once more after the answer, and Module3 is still missing");
        b.Modules[0].UpdateCode(b.Modules[0].Code + "' noch eins\r\n");
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        lists.Should().HaveCount(2).And.OnlyContain(list => list.Single() == "Module1");
        File.ReadAllText(FileOf("Module1.bas")).Should().EndWith("' noch eins\r\n");
    }

    // The same two projects, with nothing kept back: a switch that changes both and the module they share asks nothing.
    [AvaloniaFact]
    public async Task A_shared_module_that_changed_with_both_projects_is_no_reason_to_ask()
    {
        await OpenTwoThatShareModule1();

        Write("Module1", Theirs);
        foreach (var name in new[] { "A", "B" })
            WriteProject((Head + One + Two + Tail).Replace("\"P\"", $"\"{name}\""), name + ".vbp");
        (await Wait(() => opened == 2)).Should().BeTrue();
        await Quiet();

        questions.Should().BeEmpty();
        lists.Should().BeEmpty();
        manager.LoadedProjects.Should().OnlyContain(project => project.Modules[0].Code.EndsWith(Theirs));
    }
}
