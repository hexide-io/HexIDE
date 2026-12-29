using System.ComponentModel;
using System.Text;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using HexIDE.Forms.ViewModels;
using HexIDE.Infrastructure;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A save asks before it writes over a form or module that changed on disk since HexIDE last read or wrote it (#8538). The
/// file watcher asks the same, but not while a program runs, and Ctrl+S then replaced a branch's version, or another editor's.
/// Where no watcher is made, each question is the save's own. As many of these say when it doesn't ask.
/// </summary>
public sealed class ChangedMemberSaveTests : IDisposable
{
    private const string Theirs = "' von woanders: Müller\r\n";
    private const string Ours = "' unsere Änderung\r\n";
    private static readonly Encoding Ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-changed-member-").FullName;
    private readonly List<ProjectDefinition> loaded = [];
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IProjectRunnerService runner = Substitute.For<IProjectRunnerService>();
    private readonly FileBaselineStore known = new();
    private readonly EventBus events = new();
    private readonly List<string[]> questions = [];
    private readonly List<string[]> watcherAsked = [];
    private readonly List<string> status = [];
    private readonly ProjectService service;
    private Func<FileConflictViewModel, Task> answer = _ => throw new InvalidOperationException("nothing changed, so nothing is asked");

    public ChangedMemberSaveTests()
    {
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(loaded);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(call => loaded.Add(call.Arg<ProjectDefinition>()));
        manager.When(m => m.UnloadAllProjects()).Do(_ => loaded.Clear());
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        localization.GetString("Str.StatusBar.FileReloaded").Returns("Reloaded {0}");
        events.Subscribe<Events.StatusMessageEvent>(e => status.Add(e.Message));
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            call.Arg<SaveChangesViewModel>().Yes();
            return true;
        });
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(async call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            if (question.Files.All(file => Path.GetExtension(file.Name) == ""))   // the watcher's own names members, a save's files
            {
                watcherAsked.Add([.. question.Files.Select(file => file.Name)]);
                var chosenThere = false;
                question.CloseRequested += result => chosenThere = result;
                await watcherAnswer(question);
                return chosenThere;
            }
            questions.Add([.. question.Files.Select(file => file.Name)]);
            var chosen = false;
            question.CloseRequested += result => chosen = result;
            await answer(question);
            return chosen;
        });
        service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, known, localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), runner: () => runner)
        {
            HostAnsi = new Vb6TextEncoding(1252),
        };
    }

    public void Dispose() => DirectoryCleanup.DeleteWhenReleased(directory);

    private string FileOf(string name) => Path.Join(directory, name);
    private string Text(string name) => File.ReadAllText(FileOf(name), Ansi);

    private static readonly Dictionary<string, Action<FileConflictViewModel>> Answers = new()
    {
        ["keep"] = question => question.KeepAll(),
        ["reload"] = question => question.ReloadAll(),
        ["cancel"] = question => question.Cancel(),
    };

    // The watcher's own question stays open unless a test answers it.
    private Func<FileConflictViewModel, Task> watcherAnswer = _ => new TaskCompletionSource().Task;

    private void Answer(string with) => answer = question =>
    {
        Answers[with](question);
        return Task.CompletedTask;
    };

    private async Task<ProjectDefinition> Open()
    {
        File.WriteAllText(FileOf("Form1.frm"), "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Übersicht\"\r\n"
            + "   Icon            =   \"Form1.frx\":0000\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n' Größe\r\n", Ansi);
        File.WriteAllBytes(FileOf("Form1.frx"), [4, 0, 0, 0, 1, 2, 3, 4]);
        foreach (var name in new[] { "Module1", "Module2" })
            File.WriteAllText(FileOf(name + ".bas"), $"Attribute VB_Name = \"{name}\"\r\nPublic Sub Größe{name}()\r\nEnd Sub\r\n", Ansi);
        File.WriteAllText(FileOf("P.vbp"),
            "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module2.bas\r\nName=\"P\"\r\n");
        await service.OpenProject(FileOf("P.vbp"));
        return loaded.Single();
    }

    private static object Member(ProjectDefinition project, string name) =>
        (object?)project.Forms.SingleOrDefault(form => form.Name == name) ?? project.Modules.Single(module => module.Name == name);

    private static string Edit(object member, string text = Ours)
    {
        if (member is FormDefinition form) form.UpdateCode(form.Code + text);
        else ((ModuleDefinition)member).UpdateCode(((ModuleDefinition)member).Code + text);
        return CodeOf(member);
    }

    private static string CodeOf(object member) => member is FormDefinition form ? form.Code : ((ModuleDefinition)member).Code;

    private void ChangeOutside(string file) => File.AppendAllText(FileOf(file), Theirs, Ansi);

    private Task<bool> Save(object member, bool saveAs = false, bool interactive = true) => member is FormDefinition form
        ? service.SaveForm(form, saveAs, interactive) : service.SaveModule((ModuleDefinition)member, saveAs, interactive);

    // ── It asks ─────────────────────────────────────────────

    public static TheoryData<string, string, string> Asked()
    {
        var rows = new TheoryData<string, string, string>();
        foreach (var name in new[] { "Module1.bas", "Form1.frm" })
            foreach (var route in new[] { "document", "project", "close", "exit" })
                foreach (var with in Answers.Keys)
                    rows.Add(name, route, with);
        return rows;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Asked))]
    public async Task A_save_asks_before_it_writes_over_another_version(string file, string route, string with)
    {
        var project = await Open();
        var member = Member(project, Path.GetFileNameWithoutExtension(file));
        var edited = Edit(member);
        ChangeOutside(file);
        var theirs = File.ReadAllBytes(FileOf(file));
        Answer(with);
        var closeWindow = Substitute.For<Action>();
        Func<Task> save = route switch
        {
            "document" => () => Save(member),
            "project" => () => service.SaveAllProjects(saveAs: false),
            "close" => () => service.UnloadAllProjects(),
            _ => () => MainWindowClose.ConfirmThenCloseAsync(runner, service, () => false, () => Task.CompletedTask, false, closeWindow),
        };

        if (with == "keep" || route == "exit")
            await save();
        else
            await save.Should().ThrowAsync<OperationCanceledException>("nothing goes on after it");

        questions.Should().ContainSingle().Which.Should().Equal(file);
        closeWindow.ReceivedCalls().Should().HaveCount(route == "exit" && with == "keep" ? 1 : 0);
        if (with == "keep")
        {
            Text(file).Should().Contain(Ours).And.NotContain(Theirs);
            return;
        }
        File.ReadAllBytes(FileOf(file)).Should().Equal(theirs);
        loaded.Should().ContainSingle("the project stays open");
        if (with == "cancel")
        {
            CodeOf(member).Should().Be(edited);
            Answer("keep");
            await Save(member);
            questions.Should().HaveCount(2, "the next save asks again");
            Text(file).Should().Contain(Ours).And.NotContain(Theirs);
        }
        else
        {
            CodeOf(member).Should().Contain(Theirs).And.NotContain(Ours);
            status.Should().Equal("Reloaded " + Path.GetFileNameWithoutExtension(file));
            await service.SaveAllProjects(saveAs: false);
            questions.Should().ContainSingle();
            File.ReadAllBytes(FileOf(file)).Should().Equal(theirs);
        }
    }

    // The watcher's Keep takes the file's version as known, and says that the member was kept over it. Nothing in the member is edited, as after an Undo (#8852).
    [AvaloniaTheory]
    [InlineData("Module1.bas", "keep")]
    [InlineData("Module1.bas", "reload")]
    [InlineData("Form1.frm", "keep")]
    [InlineData("Form1.frm", "reload")]
    [InlineData("Form1.frx", "keep")]
    [InlineData("Form1.frx", "reload")]
    public async Task One_that_was_kept_over_its_file_is_unsaved_until_its_saved_or_read(string file, string with)
    {
        var member = Member(await Open(), Path.GetFileNameWithoutExtension(file));
        var code = CodeOf(member);
        if (file.EndsWith(".frx")) File.WriteAllBytes(FileOf(file), [4, 0, 0, 0, 9, 9, 9, 9]);
        else ChangeOutside(file);
        var theirs = File.ReadAllBytes(FileOf(file));
        known.Record(FileOf(file), theirs);
        Unsaved().Should().BeFalse();

        service.KeptOver(member);

        Unsaved().Should().BeTrue();
        Answer(with);
        var save = () => service.SaveAllProjects(saveAs: false);
        if (with == "keep") await save();
        else await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().ContainSingle().Which.Should().Equal(Path.ChangeExtension(file, Path.GetExtension(file) == ".bas" ? ".bas" : ".frm"));
        File.ReadAllBytes(FileOf(file)).AsSpan().SequenceEqual(theirs).Should().Be(with == "reload");
        (CodeOf(member) == code).Should().Be(with == "keep" || file.EndsWith(".frx"));
        Unsaved().Should().BeFalse();

        bool Unsaved() => member is FormDefinition form ? service.HasUnsavedChanges(form) : service.HasUnsavedChanges((ModuleDefinition)member);
    }

    // The backup of one whose edit was undone holds the text from before the other program's version. So it names the file that text was read from: the offer to
    // restore can then say that the file has changed since, and the save after it asks. One that's still edited was kept over the other version on purpose.
    [AvaloniaTheory]
    [InlineData("Module1.bas", true)]
    [InlineData("Module1.bas", false)]
    [InlineData("Form1.frm", true)]
    [InlineData("Form1.frm", false)]
    [InlineData("Form1.frx", true)]
    [InlineData("Form1.frx", false)]
    public async Task A_backup_of_one_that_was_kept_names_the_version_its_text_is_from(string file, bool undone)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var member = Member(await Open(), name);
        var before = HexIDE.IDE.FileHasher.Hash(File.ReadAllBytes(FileOf(file)));
        if (!undone) Edit(member);
        if (file.EndsWith(".frx")) File.WriteAllBytes(FileOf(file), [4, 0, 0, 0, 9, 9, 9, 9]);
        else ChangeOutside(file);
        var theirs = File.ReadAllBytes(FileOf(file));
        known.Record(FileOf(file), theirs);
        service.KeptOver(member);

        var backup = service.CaptureUnsavedWork().Single().Documents.Single(document => document.Name == name);

        backup.Content.Should().NotBeNull();
        (file.EndsWith(".frx") ? backup.CompanionDiskBaseline!.Hash : backup.DiskHash).Should().Be(undone ? before : HexIDE.IDE.FileHasher.Hash(theirs));

        // HexIDE has crashed, and the backup is restored into the project as it is now.
        loaded.Clear();
        await service.OpenProject(FileOf("P.vbp"));
        member = Member(loaded.Single(), name);
        (member is FormDefinition form ? service.ApplyRecovered(form, backup) : service.ApplyRecovered((ModuleDefinition)member, backup)).Should().BeTrue();
        Answer("cancel");
        var save = () => Save(member);
        if (undone) await save.Should().ThrowAsync<OperationCanceledException>();
        else (await save()).Should().BeTrue();
        questions.Should().HaveCount(undone ? 1 : 0);
        File.ReadAllBytes(FileOf(file)).AsSpan().SequenceEqual(theirs).Should().Be(undone);
    }

    // The save asked, Keep was the answer, and then it couldn't write. An Undo brings back the text from before the other program's version, and what's typed after
    // that is no answer about it.
    [AvaloniaTheory]
    [InlineData("Module1.bas", true)]
    [InlineData("Module1.bas", false)]
    [InlineData("Form1.frm", true)]
    [InlineData("Form1.frm", false)]
    public async Task Keep_in_a_save_that_then_fails_is_no_answer_once_the_edit_is_undone(string file, bool undone)
    {
        var member = Member(await Open(), Path.GetFileNameWithoutExtension(file));
        var before = CodeOf(member);
        Edit(member);
        ChangeOutside(file);
        Answer("keep");
        AtomicFileWriter.OpenStream.Value = _ => throw new IOException("The disk is full.");
        try { await FluentActions.Awaiting(() => Save(member)).Should().ThrowAsync<Exception>(); }
        finally { AtomicFileWriter.OpenStream.Value = null; }
        questions.Should().ContainSingle();
        Text(file).Should().Contain(Theirs);

        if (undone)
        {
            SetCode(member, before);
            Unsaved(member).Should().BeTrue("the file holds something else");
        }
        Edit(member, "' later\r\n");
        await Save(member);

        questions.Should().HaveCount(undone ? 2 : 1);
        Text(file).Should().Contain("' later").And.NotContain(Theirs);
        Unsaved(member).Should().BeFalse("it's saved");
    }

    // The code alone is back, and what was changed in the designer is still there, so what was kept isn't undone.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_undo_in_the_code_window_isnt_one_of_the_designers_edit(bool designerToo)
    {
        var form = (FormDefinition)Member(await Open(), "Form1");
        var before = form.Code;
        Edit(form);
        if (designerToo) form.Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 4, 0, 0, 0, 9, 9, 9, 9 });
        ChangeOutside("Form1.frm");
        Answer("keep");
        AtomicFileWriter.OpenStream.Value = _ => throw new IOException("The disk is full.");
        try { await FluentActions.Awaiting(() => Save(form)).Should().ThrowAsync<Exception>(); }
        finally { AtomicFileWriter.OpenStream.Value = null; }

        service.CodeIsNow(form, before);
        SetCode(form, before + "' later\r\n");
        await Save(form);

        questions.Should().HaveCount(designerToo ? 1 : 2);
        Text("Form1.frm").Should().Contain("' later").And.NotContain(Theirs);
    }

    private static void SetCode(object member, string code)
    {
        if (member is FormDefinition form) form.UpdateCode(code);
        else ((ModuleDefinition)member).UpdateCode(code);
    }

    private bool Unsaved(object member) => member is FormDefinition form ? service.HasUnsavedChanges(form) : service.HasUnsavedChanges((ModuleDefinition)member);

    // Another open project carries the module's file, and its tab was saved. HexIDE wrote that itself, and this project has still
    // not seen it (#8413).
    [AvaloniaFact]
    public async Task What_a_carried_tab_wrote_into_the_same_file_is_asked_about_too()
    {
        var module = Member(await Open(), "Module1");
        var other = new ProjectDefinition(VBProjectType.EXE, "Other") { AbsolutePath = FileOf("Other.vbp") };
        loaded.Add(other);
        using var carried = new RelatedDocumentEditorViewModel(Substitute.For<HexIDE.Lsp.ILspClient>(), windows,
                Substitute.For<ILocalizationService>(), Substitute.For<ISettingsService>(), editors: null)
            .Initialize(new RelatedDocumentDefinition(other, "Module1.bas", FileOf("Module1.bas")))
            .WritingAnywhere();
        var mine = Edit(module);
        carried.Document.Insert(carried.Document.TextLength, Theirs);
        await carried.SaveAsync();
        Answer("cancel");

        var save = () => Save(module);

        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().ContainSingle().Which.Should().Equal("Module1.bas");
        Text("Module1.bas").Should().Contain(Theirs).And.NotContain(Ours);
        CodeOf(module).Should().Be(mine);
    }

    [AvaloniaTheory]
    [InlineData("keep")]
    [InlineData("reload")]
    [InlineData("cancel")]
    public async Task Several_files_are_one_question_and_only_keep_writes_any(string with)
    {
        var project = await Open();
        foreach (var name in new[] { "Form1", "Module1", "Module2" })
            Edit(Member(project, name));
        ChangeOutside("Form1.frm");
        ChangeOutside("Module2.bas");
        var before = Directory.GetFiles(directory).ToDictionary(file => file, File.ReadAllBytes);
        Answer(with);

        var save = () => service.SaveAllProjects(saveAs: false);

        if (with == "keep")
        {
            await save();
            foreach (var file in new[] { "Form1.frm", "Module1.bas", "Module2.bas" })
                Text(file).Should().Contain(Ours).And.NotContain(Theirs);
        }
        else
        {
            await save.Should().ThrowAsync<OperationCanceledException>();
            foreach (var (file, bytes) in before)
                File.ReadAllBytes(file).Should().Equal(bytes, "{0} isn't written", file);
            CodeOf(Member(project, "Module1")).Should().Contain(Ours, "the file that didn't change keeps its edit");
        }
        questions.Should().ContainSingle().Which.Should().BeEquivalentTo("Form1.frm", "Module2.bas");
    }

    [AvaloniaFact]
    public async Task A_companion_changed_alone_is_asked_about_too()
    {
        var project = await Open();
        Edit(Member(project, "Form1"));
        File.WriteAllBytes(FileOf("Form1.frx"), [4, 0, 0, 0, 5, 6, 7, 8]);
        Answer("cancel");

        var save = () => Save(Member(project, "Form1"));

        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().ContainSingle().Which.Should().Equal("Form1.frm");
        File.ReadAllBytes(FileOf("Form1.frx")).Should().Equal(4, 0, 0, 0, 5, 6, 7, 8);
    }

    [AvaloniaFact]
    public async Task A_change_made_while_the_question_is_up_is_asked_about_too()
    {
        var project = await Open();
        Edit(Member(project, "Module1"));
        ChangeOutside("Module1.bas");
        answer = question =>
        {
            // The watcher would come by now. What is being asked about isn't news to it, and a later change is.
            known.Matches(FileOf("Module1.bas"), File.ReadAllBytes(FileOf("Module1.bas"))).Should().BeTrue();
            if (questions.Count == 1)
                File.AppendAllText(FileOf("Module1.bas"), "' und noch einmal\r\n", Ansi);
            question.KeepAll();
            return Task.CompletedTask;
        };

        await Save(Member(project, "Module1"));

        questions.Should().HaveCount(2);
        Text("Module1.bas").Should().Contain(Ours).And.NotContain(Theirs).And.NotContain("noch einmal");
    }

    // Keep holds for the version it was asked about. Another question of the same save follows it here, and the file changes
    // again while that one is open.
    [AvaloniaTheory]
    [InlineData("longer")]
    [InlineData("as long and as old")]
    public async Task A_second_change_between_keep_and_the_write_is_asked_about(string how)
    {
        Directory.CreateDirectory(FileOf("sub"));
        File.WriteAllText(FileOf("Module2.bas"), "Attribute VB_Name = \"Module2\"\r\n", Ansi);
        File.WriteAllText(FileOf("sub/Module3.bas"), "Attribute VB_Name = \"Module3\"\r\n", Ansi);
        File.WriteAllText(FileOf("sub/Q.vbp"), "Type=Exe\r\nModule=Module3; Module3.bas\r\nModule=Module2; ..\\Module2.bas\r\nName=\"Q\"\r\n");
        await service.OpenProject(FileOf("sub/Q.vbp"));
        foreach (var name in new[] { "Module2", "Module3" })
            Edit(Member(loaded.Single(), name));
        var changed = FileOf("sub/Module3.bas");
        File.AppendAllText(changed, Theirs, Ansi);
        var second = how == "longer" ? Text("sub/Module3.bas") + Theirs : Text("sub/Module3.bas").Replace("woanders", "nebenan!");
        second.Length.Should().Be(Text("sub/Module3.bas").Length + (how == "longer" ? Theirs.Length : 0));
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            call.ArgAt<string>(0).Should().Be("Str.Dialog.SaveOutside.Prompt");
            var time = File.GetLastWriteTimeUtc(changed);
            File.WriteAllText(changed, second, Ansi);
            if (how != "longer")
                File.SetLastWriteTimeUtc(changed, time);
            return MessageBoxResult.Yes;
        });
        answer = question =>
        {
            if (questions.Count == 1) question.KeepAll();
            else question.Cancel();
            return Task.CompletedTask;
        };

        var save = () => service.SaveAllProjects(saveAs: false);

        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().HaveCount(2).And.AllSatisfy(asked => asked.Should().Equal("Module3.bas"));
        Text("sub/Module3.bas").Should().Be(second, "nothing is written over the version nobody was asked about");
    }

    public static bool OnLinux => OperatingSystem.IsLinux();

    // The baseline store ignores case, so the two files share an entry there. Each Keep made the other one look changed, and the
    // save went round for ever without writing either.
    [AvaloniaFact(Skip = "Windows and macOS don't keep two names that differ only in case", SkipUnless = nameof(OnLinux))]
    public async Task Two_files_whose_names_differ_only_in_case_are_saved()
    {
        File.WriteAllText(FileOf("Werte.bas"), "Attribute VB_Name = \"ModA\"\r\n", Ansi);
        File.WriteAllText(FileOf("werte.bas"), "Attribute VB_Name = \"ModB\"\r\n", Ansi);
        File.WriteAllText(FileOf("P.vbp"), "Type=Exe\r\nModule=ModA; Werte.bas\r\nModule=ModB; werte.bas\r\nName=\"P\"\r\n");
        await service.OpenProject(FileOf("P.vbp"));
        foreach (var name in new[] { "ModA", "ModB" })
            Edit(Member(loaded.Single(), name), "' " + name + "\r\n");
        answer = question =>
        {
            questions.Count.Should().BeLessThanOrEqualTo(2, "neither file is asked about twice");
            question.KeepAll();
            return Task.CompletedTask;
        };

        await service.SaveAllProjects(saveAs: false);

        Text("Werte.bas").Should().Be("Attribute VB_Name = \"ModA\"\r\n' ModA\r\n");
        Text("werte.bas").Should().Be("Attribute VB_Name = \"ModB\"\r\n' ModB\r\n");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Automation_is_refused_and_nothing_is_written(bool edited)
    {
        var project = await Open();
        if (edited)
            Edit(Member(project, "Module1"));
        ChangeOutside("Module1.bas");
        var theirs = File.ReadAllBytes(FileOf("Module1.bas"));

        var save = () => Save(Member(project, "Module1"), interactive: false);

        (await save.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("Module1.bas changed on disk");
        questions.Should().BeEmpty();
        File.ReadAllBytes(FileOf("Module1.bas")).Should().Equal(theirs);
    }

    // ── A version that can't be read ────────────────────────

    /// <summary>Another program leaves the form's file as nothing HexIDE can read as a form, and the watcher tries to take it.</summary>
    private async Task<object> OpenAndLeaveUnreadable(string text)
    {
        var form = Member(await Open(), "Form1");
        File.WriteAllText(FileOf("Form1.frm"), text);
        (await service.ReloadFormFromDisk((FormDefinition)form)).Should().BeFalse();
        CodeOf(form).Should().Contain("Größe", "it keeps the form it had");
        return form;
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("<<<<<<< HEAD\r\nVERSION 5.00\r\n")]
    public async Task A_version_that_couldnt_be_read_is_asked_about_before_it_is_written_over(string text)
    {
        var form = await OpenAndLeaveUnreadable(text);
        Edit(form);
        Answer("cancel");

        var save = () => Save(form);
        await save.Should().ThrowAsync<OperationCanceledException>();

        questions.Should().ContainSingle().Which.Should().Equal("Form1.frm");
        File.ReadAllText(FileOf("Form1.frm")).Should().Be(text);
        Answer("keep");
        await save();
        Text("Form1.frm").Should().Contain(Ours);
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("<<<<<<< HEAD\r\nVERSION 5.00\r\n")]
    public async Task Reload_of_a_version_that_cant_be_read_says_so_and_keeps_both(string text)
    {
        var form = await OpenAndLeaveUnreadable(text);
        var edited = Edit(form);
        Answer("reload");

        var save = () => Save(form);
        await save.Should().ThrowAsync<OperationCanceledException>();

        var boxes = windows.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox))
            .Select(call => (string)call.GetArguments()[0]!).ToArray();
        boxes.Should().ContainSingle().Which.Should().StartWith(FileOf("Form1.frm") + "\n\n").And.NotEndWith("\n");
        status.Should().BeEmpty();
        File.ReadAllText(FileOf("Form1.frm")).Should().Be(text);
        CodeOf(form).Should().Be(edited);
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().HaveCount(2, "the next save asks again");
    }

    // Its box can stay up for long. What another file's window was typed into since, nobody has given up (found by hexide-read).
    [AvaloniaFact]
    public async Task Whats_typed_while_that_is_said_stays()
    {
        var project = await Open();
        var (form, module) = (Member(project, "Form1"), Member(project, "Module1"));
        Edit(form);
        Edit(module);
        File.WriteAllText(FileOf("Form1.frm"), "<<<<<<< HEAD\r\nVERSION 5.00\r\n");
        ChangeOutside("Module1.bas");
        Answer("reload");
        // A code window has its text put into the module when it's told to.
        string? window = null;
        events.Subscribe<HexIDE.Events.ApplyAllUnsavedChangesEvent>(_ =>
        {
            if (window is not { } text) return;
            window = null;
            Edit(module, text);
        });
        windows.MessageBox(default!).ReturnsForAnyArgs(_ =>
        {
            window = "' seitdem\r\n";
            return MessageBoxResult.Ok;
        });

        var save = () => service.SaveAllProjects(saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();

        CodeOf(module).Should().Contain("seitdem").And.Contain(Ours).And.NotContain(Theirs);
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().HaveCount(2, "the next save asks again");
    }

    [AvaloniaFact]
    public async Task A_designer_whose_half_couldnt_be_read_is_asked_about_too()
    {
        const string start = "VERSION 5.00\r\nBegin VB.UserControl Control1 \r\n   ScaleHeight     =   3600\r\nEnd\r\nAttribute VB_Name = \"Control1\"\r\n";
        File.WriteAllText(FileOf("Control1.ctl"), start);
        File.WriteAllText(FileOf("C.vbp"), "Type=Control\r\nUserControl=Control1.ctl\r\nName=\"C\"\r\n");
        await service.OpenProject(FileOf("C.vbp"));
        var control = loaded.Single().Modules.Single();
        File.WriteAllText(FileOf("Control1.ctl"), start.Replace("VB.UserControl", "VB.Label"));
        await service.ReloadModuleFromDisk(control);
        Edit(control);
        Answer("cancel");

        var save = () => Save(control);

        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().ContainSingle().Which.Should().Equal("Control1.ctl");
        File.ReadAllText(FileOf("Control1.ctl")).Should().Contain("VB.Label");
    }

    // The project file was checked once, before the questions about its modules.
    [AvaloniaTheory]
    [InlineData("Module1.bas", "keep")]
    [InlineData("Module1.bas", "cancel")]
    [InlineData("P.vbp", "keep")]
    [InlineData("P.vbp", "cancel")]
    public async Task A_project_file_that_changes_while_a_question_is_open_is_asked_about_next(string first, string with)
    {
        const string later = "Title=\"Später\"\r\n";
        var project = await Open();
        project.Name = "Q";
        Edit(Member(project, "Module1"));
        File.AppendAllText(FileOf(first), first.EndsWith(".vbp", StringComparison.Ordinal) ? "Description=\"x\"\r\n" : Theirs, Ansi);
        answer = question =>
        {
            if (questions.Count == 1)
            {
                File.AppendAllText(FileOf("P.vbp"), later, Ansi);
                question.KeepAll();
            }
            else Answers[with](question);
            return Task.CompletedTask;
        };

        var save = () => service.SaveProject(project, saveAs: false);
        if (with == "keep") await save();
        else await save.Should().ThrowAsync<OperationCanceledException>();

        questions.Should().HaveCount(2);
        questions[0].Should().Equal(first);
        questions[1].Should().Equal("P.vbp");
        if (with == "keep") Text("P.vbp").Should().Contain("Name=\"Q\"").And.NotContain(later);
        else Text("P.vbp").Should().Contain(later).And.NotContain("Name=\"Q\"");
        Text("Module1.bas").Contains(Ours, StringComparison.Ordinal).Should().Be(with == "keep", "a save writes all of it or nothing");
    }

    // ── With the watcher ────────────────────────────────────

    private FileWatcherService Watch(IProjectService projects)
    {
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(loaded);
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        var clock = Substitute.For<HexIDE.IDE.IClock>();
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        return new FileWatcherService(manager, Substitute.For<IDocumentDockService>(), runner, settings, known, projects,
            events, windows, Substitute.For<IStatusBarService>(), Substitute.For<ILocalizationService>(), clock, Substitute.For<IHeaderRefresher>());
    }

    private static async Task Wait(Func<bool> until)
    {
        for (var i = 0; !until() && i < 200; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static Task Pause(int milliseconds)
    {
        var over = DateTime.UtcNow.AddMilliseconds(milliseconds);
        return Wait(() => DateTime.UtcNow > over);
    }

    private const string Aside = "the old file renamed, then written";
    private const string Replaced = "ReplaceFile";

    private void SaveElsewhere(string how, string file)
    {
        var path = FileOf(file);
        var theirs = File.ReadAllText(path, Ansi) + Theirs;
        var (fresh, old) = (path + ".new", path + "~");
        File.WriteAllText(fresh, theirs, Ansi);
        switch (how)
        {
            case "written in place": File.WriteAllText(path, theirs, Ansi); break;
            case "a new file moved over it": File.Move(fresh, path, overwrite: true); break;
            case "deleted and written, as git does": File.Delete(path); File.WriteAllText(path, theirs, Ansi); break;
            case Aside: File.Move(path, old); File.WriteAllText(path, theirs, Ansi); break;
            case "the old file renamed, then the new one": File.Move(path, old); File.Move(fresh, path); break;
            case Replaced: File.Replace(fresh, path, null); break;
            case "ReplaceFile with a backup": File.Replace(fresh, path, path + ".bak"); break;
            default: throw new ArgumentOutOfRangeException(nameof(how), how, null);
        }
    }

    public static TheoryData<string, string, bool> SavedElsewhere()
    {
        var rows = new TheoryData<string, string, bool>();
        foreach (var running in new[] { true, false })
        {
            foreach (var how in new[] { "written in place", "a new file moved over it", "deleted and written, as git does", Aside,
                         "the old file renamed, then the new one", Replaced, "ReplaceFile with a backup" })
                rows.Add(how, "Module1.bas", running);
            foreach (var how in new[] { Aside, Replaced })
                rows.Add(how, "Form1.frm", running);
        }
        return rows;
    }

    // The watcher is told of every step, and dropped the record when the old file was renamed away.
    [AvaloniaTheory]
    [MemberData(nameof(SavedElsewhere))]
    public async Task However_another_program_saves_a_file_the_save_asks(string how, string file, bool running)
    {
        var member = Member(await Open(), Path.GetFileNameWithoutExtension(file));
        runner.IsRunning.Returns(running);
        using var watcher = Watch(service);
        Edit(member);

        SaveElsewhere(how, file);
        await Pause(running ? 400 : 1000);
        Answer("cancel");
        var save = () => Save(member);
        await save.Should().ThrowAsync<OperationCanceledException>();

        questions.Should().ContainSingle();
        Text(file).Should().Contain(Theirs);
        CodeOf(member).Should().Contain(Ours);
    }

    [AvaloniaTheory]
    [InlineData(Aside)]
    [InlineData(Replaced)]
    public async Task A_module_with_no_window_open_is_reloaded_however_it_was_saved(string how)
    {
        var module = Member(await Open(), "Module1");
        using var watcher = Watch(service);

        SaveElsewhere(how, "Module1.bas");
        await Wait(() => CodeOf(module).Contains(Theirs));

        CodeOf(module).Should().Contain(Theirs);
    }

    // The person answers Keep about the first version, and the file has a second one by then.
    [AvaloniaTheory]
    [InlineData("Module1.bas", "Module1.bas", 0)]
    [InlineData("Module1.bas", "Module1.bas", 200)]
    [InlineData("Form1.frm", "Form1.frm", 0)]
    [InlineData("Form1.frm", "Form1.frx", 0)]
    public async Task Keep_in_the_watchers_question_is_about_the_version_it_asked_about(string file, string second, int before)
    {
        var member = Member(await Open(), Path.GetFileNameWithoutExtension(file));
        using var watcher = Watch(service);
        var edited = Edit(member);
        watcherAnswer = async question =>
        {
            if (watcherAsked.Count == 1)
            {
                ChangeOutside(second);
                await Task.Delay(before, TestContext.Current.CancellationToken);
            }
            question.KeepAll();
        };

        ChangeOutside(file);
        await Wait(() => watcherAsked.Count == 2);
        await Pause(1000);

        watcherAsked.Should().HaveCount(2, "the second version is a question of its own, and asked about once");
        questions.Should().BeEmpty();
        CodeOf(member).Should().Be(edited);
        (await Save(member)).Should().BeTrue();
        questions.Should().BeEmpty("both versions were asked about");
        Text(file).Should().Contain(Ours).And.NotContain(Theirs);
    }

    // Before the watcher has noticed the second version.
    [AvaloniaFact]
    public async Task A_save_right_after_that_answer_asks_about_the_later_version()
    {
        var module = Member(await Open(), "Module1");
        using var watcher = Watch(service);
        Edit(module);
        var kept = false;
        watcherAnswer = question =>
        {
            ChangeOutside("Module1.bas");
            question.KeepAll();
            kept = true;
            return Task.CompletedTask;
        };
        ChangeOutside("Module1.bas");
        await Wait(() => kept);
        runner.IsRunning.Returns(true);   // the watcher waits meanwhile
        Answer("cancel");

        var save = () => Save(module);
        await save.Should().ThrowAsync<OperationCanceledException>();

        questions.Should().ContainSingle();
        Text("Module1.bas").Should().Contain(Theirs + Theirs).And.NotContain(Ours);
    }

    // A second write of the same bytes, or a second notice of the first one, while the question is open.
    [AvaloniaFact]
    public async Task The_watcher_asks_about_one_version_once()
    {
        var module = Member(await Open(), "Module1");
        using var watcher = Watch(service);
        Edit(module);
        watcherAnswer = async question =>
        {
            File.WriteAllBytes(FileOf("Module1.bas"), File.ReadAllBytes(FileOf("Module1.bas")));
            await Pause(1500);
            question.KeepAll();
        };

        ChangeOutside("Module1.bas");
        await Wait(() => watcherAsked.Count > 0);
        await Pause(2500);

        watcherAsked.Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task Another_file_in_the_place_of_a_renamed_one_is_asked_about()
    {
        var member = Member(await Open(), "Module1");
        using var watcher = Watch(service);
        Edit(member);
        Answer("keep");

        File.Move(FileOf("Module1.bas"), FileOf("Anderswo.bas"));
        watcher.ProcessBatch([FileOf("Module1.bas"), FileOf("Anderswo.bas")]);
        File.WriteAllText(FileOf("Module1.bas"), Theirs, Ansi);
        await Save(member);

        questions.Should().ContainSingle().Which.Should().Equal("Module1.bas");
        Text("Module1.bas").Should().Contain(Ours);
        Text("Anderswo.bas").Should().NotContain(Ours);
    }

    private async Task WriteAndLetTheWatcherSee(FileWatcherService watcher, string file, byte[] bytes)
    {
        File.WriteAllBytes(FileOf(file), bytes);
        await Wait(() => watcher.HasPendingChanges);
        await Wait(() => !watcher.HasPendingChanges);
        await Pause(100);
    }

    // Escape, Cancel and the X all give false. It counted as Keep, and the next save then wrote over the change (#8635).
    [AvaloniaTheory]
    [InlineData("Module1.bas")]
    [InlineData("Form1.frm")]
    [InlineData("Form1.frx")]
    public async Task The_watchers_question_closed_without_a_choice_decides_nothing(string file)
    {
        var member = Member(await Open(), Path.GetFileNameWithoutExtension(file));
        using var watcher = Watch(service);
        var edited = Edit(member);
        var before = File.ReadAllBytes(FileOf(file));
        watcherAnswer = question =>
        {
            question.Cancel();
            return Task.CompletedTask;
        };
        ChangeOutside(file);
        var theirs = File.ReadAllBytes(FileOf(file));
        await Wait(() => watcherAsked.Count > 0);
        watcherAsked.Should().ContainSingle();
        CodeOf(member).Should().Be(edited);

        await WriteAndLetTheWatcherSee(watcher, file, theirs);
        watcherAsked.Should().ContainSingle("it's still the change that was asked about");

        Answer("cancel");
        var save = () => Save(member);
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().ContainSingle();
        File.ReadAllBytes(FileOf(file)).Should().Equal(theirs);

        await WriteAndLetTheWatcherSee(watcher, file, before);
        watcherAsked.Should().ContainSingle("the file is back as HexIDE knows it");
        await WriteAndLetTheWatcherSee(watcher, file, theirs);
        watcherAsked.Should().HaveCount(2, "the file changed again since then");
        await WriteAndLetTheWatcherSee(watcher, file, [.. theirs, .. theirs]);
        watcherAsked.Should().HaveCount(3);
        CodeOf(member).Should().Be(edited);
    }

    [AvaloniaFact]
    public async Task A_change_made_while_the_watchers_question_is_up_is_asked_about_after_a_cancel()
    {
        var module = Member(await Open(), "Module1");
        using var watcher = Watch(service);
        var edited = Edit(module);
        watcherAnswer = question =>
        {
            if (watcherAsked.Count == 1)
                ChangeOutside("Module1.bas");
            question.Cancel();
            return Task.CompletedTask;
        };

        ChangeOutside("Module1.bas");
        await Wait(() => watcherAsked.Count == 2);
        await Pause(1000);

        watcherAsked.Should().HaveCount(2, "the second version is a question of its own, and asked about once");
        CodeOf(module).Should().Be(edited);
    }

    // The version that was left undecided is still the one on disk, and with the edit gone there's nothing left to decide.
    [AvaloniaFact]
    public async Task One_left_undecided_is_reloaded_once_the_edit_is_undone_and_its_file_is_written_again()
    {
        var module = (ModuleDefinition)Member(await Open(), "Module1");
        var before = module.Code;
        using var watcher = Watch(service);
        Edit(module);
        watcherAnswer = question =>
        {
            question.Cancel();
            return Task.CompletedTask;
        };
        ChangeOutside("Module1.bas");
        await Wait(() => watcherAsked.Count > 0);

        module.UpdateCode(before);
        await WriteAndLetTheWatcherSee(watcher, "Module1.bas", File.ReadAllBytes(FileOf("Module1.bas")));

        module.Code.Should().Contain(Theirs);
        watcherAsked.Should().ContainSingle();
    }

    // The watcher compares with the same record, so the file goes on counting as changed.
    [AvaloniaFact]
    public async Task The_watcher_tries_a_version_it_cant_read_once()
    {
        var form = (FormDefinition)Member(await Open(), "Form1");
        var projects = Substitute.For<IProjectService>();
        projects.ReloadFormFromDisk(form).Returns(_ => service.ReloadFormFromDisk(form));
        using var watcher = Watch(projects);

        File.WriteAllText(FileOf("Form1.frm"), "");
        await Wait(() => projects.ReceivedCalls().Any(call => call.GetMethodInfo().Name == nameof(IProjectService.ReloadFormFromDisk)));
        await Pause(1000);

        await projects.Received(1).ReloadFormFromDisk(form);
        watcher.HasPendingChanges.Should().BeFalse();
        questions.Should().BeEmpty();
    }

    // ── While a program runs ────────────────────────────────

    private void Run(bool running)
    {
        Tell(running);
        Dispatcher.UIThread.RunJobs();
    }

    private void Tell(bool running)
    {
        runner.IsRunning.Returns(running);
        runner.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(runner,
            new PropertyChangedEventArgs(nameof(IProjectRunnerService.IsRunning)));
    }

    [AvaloniaFact]
    public async Task Reload_during_a_run_writes_nothing_and_waits_for_the_program_to_stop()
    {
        var project = await Open();
        var module = Member(project, "Module1");
        var edited = Edit(module);
        Run(true);
        ChangeOutside("Module1.bas");
        var theirs = File.ReadAllBytes(FileOf("Module1.bas"));
        Answer("reload");

        var save = () => Save(module);
        await save.Should().ThrowAsync<OperationCanceledException>();

        CodeOf(module).Should().Be(edited, "code under a running program doesn't change");
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().HaveCount(2, "until then a save asks again, and never writes over the version that was chosen");
        File.ReadAllBytes(FileOf("Module1.bas")).Should().Equal(theirs);

        Run(false);
        for (var i = 0; status.Count == 0 && i < 200; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        CodeOf(module).Should().Contain(Theirs).And.NotContain(Ours);
        status.Should().Equal("Reloaded Module1");
        service.HasUnsavedChanges((ModuleDefinition)module).Should().BeFalse();
        File.ReadAllBytes(FileOf("Module1.bas")).Should().Equal(theirs);
    }

    [AvaloniaFact]
    public async Task A_member_edited_after_that_answer_keeps_its_edit_and_is_asked_about_again()
    {
        var project = await Open();
        var module = Member(project, "Module1");
        Edit(module);
        Run(true);
        ChangeOutside("Module1.bas");
        Answer("reload");
        var save = () => Save(module);
        await save.Should().ThrowAsync<OperationCanceledException>();

        var later = Edit(module, "' später\r\n");
        Run(false);

        CodeOf(module).Should().Be(later);
        Answer("cancel");
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().HaveCount(2);
    }

    // The form's text is the same, since the picture is still the first in the companion.
    [AvaloniaFact]
    public async Task A_picture_set_after_that_answer_is_an_edit_too()
    {
        var form = (FormDefinition)Member(await Open(), "Form1");
        Edit(form);
        Run(true);
        ChangeOutside("Form1.frm");
        Answer("reload");
        var save = () => Save(form);
        await save.Should().ThrowAsync<OperationCanceledException>();

        form.Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 4, 0, 0, 0, 9, 9, 9, 9 });
        Run(false);
        await Pause(300);

        CodeOf(form).Should().Contain(Ours);
        Answer("cancel");
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().HaveCount(2, "the edit is still there, so the next save asks again");
    }

    // With real keys the watcher asked again nine times in ten, without a Cancel, and Keep then kept nothing: both wait for the
    // program to stop. Here the watcher is sure to be first, or the reload is.
    [AvaloniaTheory]
    [InlineData("Module1.bas", true)]
    [InlineData("Module1.bas", false)]
    [InlineData("Form1.frm", true)]
    [InlineData("Form1.frm", false)]
    public async Task Reload_during_a_run_is_one_question_with_the_watcher_on(string file, bool watcherFirst)
    {
        var member = Member(await Open(), Path.GetFileNameWithoutExtension(file));
        using var watcher = Watch(service);
        Edit(member);
        Run(true);
        ChangeOutside(file);
        await Wait(() => watcher.HasPendingChanges);
        Answer("reload");
        var save = () => Save(member);
        await save.Should().ThrowAsync<OperationCanceledException>();

        if (watcherFirst)
        {
            runner.IsRunning.Returns(false);
            await Wait(() => !watcher.HasPendingChanges);
            await Pause(100);
        }
        Run(false);
        await Wait(() => status.Contains("Reloaded " + ((member as FormDefinition)?.Name ?? ((ModuleDefinition)member).Name)));
        await Pause(700);

        CodeOf(member).Should().Contain(Theirs).And.NotContain(Ours);
        questions.Should().ContainSingle();
        watcherAsked.Should().BeEmpty();

        // The next change from outside is a new one: taken where nothing is unsaved, and asked about where something is.
        ChangeOutside(file);
        await Wait(() => CodeOf(member).Split(Theirs).Length == 3);
        CodeOf(member).Split(Theirs).Should().HaveCount(3);
        watcherAsked.Should().BeEmpty();
        Edit(member);
        ChangeOutside(file);
        await Wait(() => watcherAsked.Count > 0);
        watcherAsked.Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task One_reloaded_changes_again_while_a_box_about_another_is_open()
    {
        var module = Member(await Open(), "Module1");
        var form = Member(loaded.Single(), "Form1");
        using var watcher = Watch(service);
        Edit(module);
        Edit(form);
        Run(true);
        ChangeOutside("Module1.bas");
        File.WriteAllText(FileOf("Form1.frm"), "");
        Answer("reload");
        foreach (var member in new[] { module, form })
        {
            var save = () => Save(member);
            await save.Should().ThrowAsync<OperationCanceledException>();
        }
        var box = new TaskCompletionSource<MessageBoxResult>();
        windows.MessageBox(Arg.Any<string>(), icon: MessageBoxIcon.Warning).ReturnsForAnyArgs(box.Task);

        Run(false);
        await Wait(() => status.Contains("Reloaded Module1"));
        ChangeOutside("Module1.bas");
        await Wait(() => CodeOf(module).Split(Theirs).Length == 3);

        CodeOf(module).Split(Theirs).Should().HaveCount(3);
        watcherAsked.Should().BeEmpty();
        box.SetResult(default);
    }

    [AvaloniaFact]
    public async Task Reload_through_a_restart_is_one_question_with_the_watcher_on()
    {
        var module = Member(await Open(), "Module1");
        using var watcher = Watch(service);
        var edited = Edit(module);
        Run(true);
        ChangeOutside("Module1.bas");
        await Wait(() => watcher.HasPendingChanges);
        Answer("reload");
        var save = () => Save(module);
        await save.Should().ThrowAsync<OperationCanceledException>();

        runner.IsRunning.Returns(false);
        await Wait(() => !watcher.HasPendingChanges);
        await Pause(100);
        Tell(false);
        Tell(true);
        await Pause(300);
        CodeOf(module).Should().Be(edited);
        Run(false);
        await Wait(() => status.Contains("Reloaded Module1"));
        await Pause(700);

        CodeOf(module).Should().Contain(Theirs).And.NotContain(Ours);
        questions.Should().ContainSingle();
        watcherAsked.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_after_an_earlier_reload_keeps_the_edit(bool stopsWhileAsked)
    {
        var module = Member(await Open(), "Module1");
        var edited = Edit(module);
        Run(true);
        ChangeOutside("Module1.bas");
        Answer("reload");
        var save = () => Save(module);
        await save.Should().ThrowAsync<OperationCanceledException>();

        answer = async question =>
        {
            if (stopsWhileAsked)
            {
                Run(false);
                await Pause(200);
            }
            question.Cancel();
        };
        await save.Should().ThrowAsync<OperationCanceledException>();
        if (!stopsWhileAsked)
            Run(false);
        await Pause(300);

        CodeOf(module).Should().Be(edited);
        service.HasUnsavedChanges((ModuleDefinition)module).Should().BeTrue();
        Text("Module1.bas").Should().Contain(Theirs).And.NotContain(Ours);
    }

    [AvaloniaFact]
    public async Task Reload_waits_through_a_restart_and_a_save_in_the_second_run_asks_again()
    {
        var module = Member(await Open(), "Module1");
        var edited = Edit(module);
        Run(true);
        ChangeOutside("Module1.bas");
        Answer("reload");
        var save = () => Save(module);
        await save.Should().ThrowAsync<OperationCanceledException>();

        Tell(false);   // Run > Restart ends and starts in one go
        Tell(true);
        await Pause(200);
        CodeOf(module).Should().Be(edited, "code under a running program doesn't change");
        await save.Should().ThrowAsync<OperationCanceledException>();

        questions.Should().HaveCount(2);
        Text("Module1.bas").Should().Contain(Theirs).And.NotContain(Ours);
        Run(false);
        await Wait(() => status.Count > 0);
        CodeOf(module).Should().Contain(Theirs).And.NotContain(Ours);
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    [AvaloniaFact(Skip = "Only Windows keeps a file that another program holds from being read", SkipUnless = nameof(OnWindows))]
    public async Task After_a_reload_that_fails_the_next_save_asks_again()
    {
        var module = Member(await Open(), "Module1");
        using var watcher = Watch(service);
        var edited = Edit(module);
        // On a slow machine the watcher first looks once the file can be read again, and then it may ask as well.
        watcherAnswer = question =>
        {
            question.Cancel();
            return Task.CompletedTask;
        };
        Run(true);
        ChangeOutside("Module1.bas");
        Answer("reload");
        var save = () => Save(module);
        await save.Should().ThrowAsync<OperationCanceledException>();

        using (new FileStream(FileOf("Module1.bas"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Run(false);
            await Pause(700);
        }
        await Pause(700);

        CodeOf(module).Should().Be(edited);
        Answer("cancel");
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().HaveCount(2);
        Text("Module1.bas").Should().Contain(Theirs).And.NotContain(Ours);
    }

    [AvaloniaFact]
    public async Task Keep_during_a_run_writes_at_once()
    {
        var project = await Open();
        Edit(Member(project, "Module1"));
        Run(true);
        ChangeOutside("Module1.bas");
        Answer("keep");

        await Save(Member(project, "Module1"));

        Text("Module1.bas").Should().Contain(Ours).And.NotContain(Theirs);
    }

    // ── It doesn't ask ──────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("Module1")]
    [InlineData("Form1")]
    public async Task HexIDEs_own_saves_are_no_change(string name)
    {
        var project = await Open();
        var member = Member(project, name);
        for (var i = 0; i < 3; i++)
        {
            Edit(member, $"' {i}\r\n");
            await Save(member);
            await Save(member);
            Edit(Member(project, "Module2"), $"' {i}\r\n");
            await service.SaveAllProjects(saveAs: false);
        }
        questions.Should().BeEmpty();
        Text(name == "Form1" ? "Form1.frm" : "Module1.bas").Should().Contain("' 0\r\n' 1\r\n' 2\r\n");
    }

    [AvaloniaTheory]
    [InlineData("Module1", ".bas")]
    [InlineData("Form1", ".frm")]
    public async Task Save_as_and_the_saves_after_it_ask_nothing(string name, string extension)
    {
        var project = await Open();
        var member = Member(project, name);
        Edit(member);
        ChangeOutside(name + extension);   // the file it leaves
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(FileOf("Neu" + extension));

        await Save(member, saveAs: true);
        Edit(member, "' danach\r\n");
        await Save(member);

        questions.Should().BeEmpty();
        Text("Neu" + extension).Should().Contain(Ours).And.Contain("' danach");
        Text(name + extension).Should().Contain(Theirs);
    }

    [AvaloniaFact]
    public async Task Another_name_for_the_member_asks_nothing()
    {
        var project = await Open();
        var module = (ModuleDefinition)Member(project, "Module1");
        module.Name = "Umbenannt";
        await Save(module);
        Edit(module);
        await Save(module);

        questions.Should().BeEmpty();
        Text("Module1.bas").Should().Contain("\"Umbenannt\"").And.Contain(Ours);
    }

    [AvaloniaTheory]
    [InlineData("Module1", ".bas")]
    [InlineData("Form1", ".frm")]
    public async Task After_a_reload_or_a_keep_the_next_save_asks_nothing(string name, string extension)
    {
        var project = await Open();
        var member = Member(project, name);
        ChangeOutside(name + extension);
        (member is FormDefinition form ? await service.ReloadFormFromDisk(form)
            : await service.ReloadModuleFromDisk((ModuleDefinition)member)).Should().BeTrue();
        Edit(member);
        await Save(member);
        questions.Should().BeEmpty("the reload read it");
        Text(name + extension).Should().Contain(Theirs + Ours);

        ChangeOutside(name + extension);
        Edit(member, "' kept\r\n");
        Answer("keep");
        await Save(member);
        Edit(member, "' and again\r\n");
        await Save(member);
        questions.Should().ContainSingle("the kept version is what HexIDE wrote");
    }

    [AvaloniaTheory]
    [InlineData("the same text")]
    [InlineData("a new date")]
    [InlineData("deleted")]
    [InlineData("the same text, and nothing known")]
    public async Task Nothing_to_lose_is_no_question(string what)
    {
        var project = await Open();
        var module = Member(project, "Module1");
        Edit(module);
        switch (what)
        {
            case "the same text":
            case "the same text, and nothing known":
                File.AppendAllText(FileOf("Module1.bas"), Ours, Ansi);
                if (what.EndsWith("known", StringComparison.Ordinal)) known.Remove(FileOf("Module1.bas"));
                break;
            case "a new date":
                File.SetLastWriteTimeUtc(FileOf("Module1.bas"), DateTime.UtcNow.AddHours(1));
                break;
            default:
                File.Delete(FileOf("Module1.bas"));
                break;
        }

        await Save(module);

        questions.Should().BeEmpty();
        Text("Module1.bas").Should().Contain(Ours);
    }

    // Something is there, and HexIDE can't say what it was: it isn't written over without a question (#8595).
    [AvaloniaTheory]
    [InlineData("Module1.bas", "Module1", "keep")]
    [InlineData("Module1.bas", "Module1", "cancel")]
    [InlineData("Form1.frm", "Form1", "keep")]
    [InlineData("Form1.frm", "Form1", "cancel")]
    [InlineData("Form1.frx", "Form1", "keep")]
    [InlineData("Form1.frx", "Form1", "cancel")]
    public async Task A_file_it_knows_nothing_about_is_asked_about(string file, string name, string with)
    {
        var project = await Open();
        var member = Member(project, name);
        Edit(member);
        var ours = File.ReadAllBytes(FileOf(file));
        File.WriteAllBytes(FileOf(file), [.. ours, .. "' x\r\n"u8]);
        var theirs = File.ReadAllBytes(FileOf(file));
        known.Remove(FileOf(file));
        Answer(with);

        var save = () => Save(member);
        if (with == "keep") await save();
        else
        {
            await save.Should().ThrowAsync<OperationCanceledException>();
            File.ReadAllBytes(FileOf(file)).Should().Equal(theirs);
            await save.Should().ThrowAsync<OperationCanceledException>("the next save asks again");
            Answer("keep");
            await save();
        }

        questions.Should().HaveCount(with == "keep" ? 1 : 3).And.OnlyContain(asked => asked.SequenceEqual(new[] { name + Path.GetExtension(file).Replace("frx", "frm") }));
        Text(name + (name == "Form1" ? ".frm" : ".bas")).Should().Contain(Ours);
        File.ReadAllBytes(FileOf(file)).Should().NotEqual(theirs);
        if (file.EndsWith(".frx", StringComparison.Ordinal)) File.ReadAllBytes(FileOf(file)).Should().Equal(ours);
    }

    [AvaloniaFact]
    public async Task An_automation_callers_save_over_one_it_knows_nothing_about_is_refused()
    {
        var project = await Open();
        var member = Member(project, "Module1");
        Edit(member);
        ChangeOutside("Module1.bas");
        known.Remove(FileOf("Module1.bas"));

        var save = () => Save(member, interactive: false);

        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Module1.bas changed on disk*");
        Text("Module1.bas").Should().Contain(Theirs).And.NotContain(Ours);
    }

    // A save leaves such a file alone, so there's nothing to ask about it, whatever is typed in the form.
    [AvaloniaFact]
    public async Task A_companion_that_the_form_doesnt_name_is_no_question()
    {
        File.WriteAllText(FileOf("Form2.frm"), "VERSION 5.00\r\nBegin VB.Form Form2 \r\n   Caption         =   \"x\"\r\nEnd\r\n"
            + "Attribute VB_Name = \"Form2\"\r\n", Ansi);
        File.WriteAllBytes(FileOf("Form2.frx"), [1, 2, 3]);
        File.WriteAllText(FileOf("Q.vbp"), "Type=Exe\r\nForm=Form2.frm\r\nName=\"Q\"\r\n");
        await service.OpenProject(FileOf("Q.vbp"));
        var form = loaded.Single().Forms.Single();
        Edit(form);
        known.Remove(FileOf("Form2.frx"));

        await Save(form);

        questions.Should().BeEmpty();
        Text("Form2.frm").Should().Contain(Ours);
        File.ReadAllBytes(FileOf("Form2.frx")).Should().Equal(1, 2, 3);
    }

    [AvaloniaFact]
    public async Task A_member_with_nothing_unsaved_is_left_as_it_is_on_disk()
    {
        var project = await Open();
        ChangeOutside("Module1.bas");
        ChangeOutside("Form1.frm");
        Edit(Member(project, "Module2"));

        await Save(Member(project, "Module1"));
        await Save(Member(project, "Form1"));
        await service.SaveAllProjects(saveAs: false);

        questions.Should().BeEmpty();
        Text("Module1.bas").Should().Contain(Theirs);
        Text("Form1.frm").Should().Contain(Theirs);
        Text("Module2.bas").Should().Contain(Ours);
    }

    [AvaloniaFact]
    public async Task A_module_two_projects_hold_is_asked_about_as_a_shared_file_only()
    {
        await Open();
        File.WriteAllText(FileOf("Q.vbp"), "Type=Exe\r\nModule=Module1; Module1.bas\r\nName=\"Q\"\r\n");
        await service.OpenProject(FileOf("Q.vbp"));
        loaded.Should().HaveCount(2);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(MessageBoxResult.Yes);
        Edit(Member(loaded[0], "Module1"));
        ChangeOutside("Module1.bas");

        await Save(Member(loaded[0], "Module1"));

        questions.Should().BeEmpty();
        windows.ReceivedCalls().Select(call => call.GetArguments().FirstOrDefault() as string)
            .Count(text => text == "Str.Dialog.SharedFile.DiskChanged").Should().Be(1);
    }
}
