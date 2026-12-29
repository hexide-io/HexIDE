using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// An open project's own file changes on disk, as when git switches branches. HexIDE took the changed forms and modules, but went
/// on with the old project: no new module appeared, and a deleted one stayed (#8586). It opens the project again now by itself,
/// and asks once if anything is unsaved.
/// </summary>
public sealed partial class ProjectFileChangedOutsideTests : IDisposable
{
    private const string Edit = "' eine Stunde Arbeit\r\n";
    private const string Theirs = "' vom anderen Zweig\r\n";
    private const string Head = "Type=Exe\r\n";
    private const string Tail = "Startup=\"Sub Main\"\r\nName=\"P\"\r\nRevisionVer=0\r\n";
    private const string One = "Module=Module1; Module1.bas\r\n";
    private const string Two = "Module=Module2; Module2.bas\r\n";
    private const string Three = "Module=Module3; Module3.bas\r\n";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-checkout-").FullName;
    private readonly List<BaseEditorWindowViewModel> open = [];
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IProjectRunnerService runner = Substitute.For<IProjectRunnerService>();
    private readonly ISettingsService settings = Substitute.For<ISettingsService>();
    private readonly FileBaselineStore known = new();
    private readonly EventBus events = new();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly BuildGuard builds = new();
    private readonly ProjectManager manager;
    private readonly ProjectService service;

    private readonly List<string[]> questions = [];
    private readonly List<string[]> lists = [];
    private readonly List<string> messages = [];
    private int opened;
    private int readAgain;
    private Action<FileConflictViewModel> choose = question => question.KeepAll();
    private Action<SaveChangesViewModel> answer = list => list.Yes();
    private Func<Task> loadingSidecar = () => Task.CompletedTask;

    public ProjectFileChangedOutsideTests()
    {
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        manager.ProjectLoaded += _ => opened++;
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(_ => loadingSidecar());
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        events.Subscribe<StatusMessageEvent>(message => messages.Add(message.Message));
        events.Subscribe<FileReloadedFromDiskEvent>(_ => readAgain++);
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            questions.Add([.. question.Files.Select(file => file.Name)]);
            return Answered(question, choose);
        });
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            var list = call.Arg<SaveChangesViewModel>();
            lists.Add([.. list.ChangedFiles.Select(file => file.Name)]);
            return Answered(list, answer);
        });
        var documents = Substitute.For<IDocumentDockService>();
        documents.OpenDocuments.Returns(open);
        // The registered type, as in the IDE, and not [Vb6Format]: with that, a project that has only been read has a format too.
        var types = new ContributedProjects();
        Vb6Types.Register(types, new Vb6ProjectFileFormat());
        service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, known, localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), documents: documents, builds: builds, runner: () => runner,
            contributed: types)
        { FilesToCome = TimeSpan.FromMilliseconds(1500) };
        watcher = new Lazy<FileWatcherService>(() =>
        {
            var clock = Substitute.For<HexIDE.IDE.IClock>();
            clock.UtcNow.Returns(_ => now());
            return new FileWatcherService(manager, documents, runner, settings, known, service, events, windows,
                Substitute.For<IStatusBarService>(), localization, clock, Substitute.For<IHeaderRefresher>());
        });
    }

    private readonly Lazy<FileWatcherService> watcher;

    private static Task<bool> Answered<T>(T dialog, Action<T> how) where T : IDialog
    {
        var result = false;
        dialog.CloseRequested += given => result = given;
        how(dialog);
        return Task.FromResult(result);
    }

    public void Dispose()
    {
        if (watcher.IsValueCreated) watcher.Value.Dispose();
        foreach (var editor in open.OfType<IDisposable>())
            editor.Dispose();
        foreach (var project in manager.LoadedProjects.ToArray())
            events.Publish(new ProjectUnloadedEvent(project));
        DirectoryCleanup.DeleteWhenReleased(directory);
    }

    private string FileOf(string name) => Path.Join(directory, name);
    private static string Text(string module) => $"Attribute VB_Name = \"{module}\"\r\nPublic Sub Von{module}()\r\nEnd Sub\r\n";
    private void Write(string module, string more = "") => File.WriteAllText(FileOf(module + ".bas"), Text(module) + more);
    private void WriteProject(string text, string file = "P.vbp") => File.WriteAllText(FileOf(file), text);
    private ProjectDefinition Project => manager.LoadedProjects.Single();
    private string[] Modules => [.. Project.Modules.Select(module => module.Name)];

    private async Task<ProjectDefinition> Open(string members = One + Two, TimeSpan? wait = null, bool watched = true)
    {
        service.FilesToCome = wait ?? service.FilesToCome;
        Write("Module1");
        Write("Module2");
        WriteProject(Head + members + Tail);
        await service.OpenProject(FileOf("P.vbp"));
        if (watched) _ = watcher.Value;   // where it isn't, a test says itself what the watcher is told
        // On macOS a write made just before a watch starts can still reach it.
        await Wait(() => false, 600);
        opened = 0;
        messages.Clear();
        return Project;
    }

    // What the watcher takes for the time.
    private Func<DateTime> now = () => DateTime.UtcNow;

    private static async Task<bool> Wait(Func<bool> until, int milliseconds = 10000)
    {
        for (var over = DateTime.UtcNow.AddMilliseconds(milliseconds); !until() && DateTime.UtcNow < over;)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
        return until();
    }

    // Until the watcher has had nothing to do for a while. One that holds a change back, as while a program runs, never gets there.
    private Task Quiet()
    {
        var since = DateTime.UtcNow;
        return Wait(() =>
        {
            if (!watcher.IsValueCreated || watcher.Value.HasPendingChanges || watcher.Value.IsReopening)
                since = DateTime.UtcNow;
            return DateTime.UtcNow - since > TimeSpan.FromMilliseconds(700);
        }, 1500);
    }

    // The other branch: Module2 is gone, Module3 is new, and Module1 has another text. Deleted first, as git does.
    private void Switch()
    {
        File.Delete(FileOf("Module2.bas"));
        Write("Module1", Theirs);
        Write("Module3");
        WriteProject(Head + One + Three + Tail);
    }

    // ── Nothing unsaved: it opens again by itself ───────────

    [AvaloniaFact]
    public async Task It_opens_again_once_and_says_so()
    {
        var before = await Open();

        Switch();
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        opened.Should().Be(1);
        readAgain.Should().Be(0, "its files came with it");
        Project.Should().NotBeSameAs(before);
        Modules.Should().Equal("Module1", "Module3");
        Project.Modules[0].Code.Should().EndWith(Theirs);
        service.HasUnsavedChanges(Project).Should().BeFalse();
        messages.Should().Equal("Str.StatusBar.FileReloaded P.vbp");
        questions.Should().BeEmpty();
        lists.Should().BeEmpty();
        manager.StartupProject.Should().BeSameAs(Project);
        await service.SaveProject(Project, saveAs: false);
        File.Exists(FileOf("Module2.bas")).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task To_the_other_branch_and_back_gives_the_first_project_again()
    {
        await Open();
        Switch();
        (await Wait(() => opened == 1)).Should().BeTrue();

        File.Delete(FileOf("Module3.bas"));
        Write("Module1");
        Write("Module2");
        WriteProject(Head + One + Two + Tail);

        (await Wait(() => opened == 2)).Should().BeTrue();
        await Quiet();
        Modules.Should().Equal("Module1", "Module2");
        Project.Modules[0].Code.Should().NotContain(Theirs);
        opened.Should().Be(2);
        questions.Should().BeEmpty();
    }

    // git writes the files one after another, and the project file isn't always the last.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_waits_a_moment_for_a_file_the_project_file_names(bool comes)
    {
        await Open();

        WriteProject(Head + One + Two + Three + Tail);
        await Wait(() => opened > 0, 900);
        opened.Should().Be(0);
        if (comes) Write("Module3");

        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();
        opened.Should().Be(1);
        Modules.Should().Equal(comes ? ["Module1", "Module2", "Module3"] : ["Module1", "Module2"]);
    }

    // Opening a project doesn't read a file on another computer that it names, so nothing waits for one, or looks for it (#5946).
    [AvaloniaFact]
    public async Task It_doesnt_wait_for_a_file_that_it_may_not_read()
    {
        await Open(wait: TimeSpan.FromMinutes(1));

        WriteProject(Head + One + "Module=Weit; \\\\hexide.invalid\\share\\Weit.bas\r\n" + Tail);

        (await Wait(() => opened > 0)).Should().BeTrue();
        Modules.Should().Equal("Module1");
    }

    // ── Not now ─────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_program_started_while_it_waits_for_a_file_keeps_its_project()
    {
        var before = await Open();
        WriteProject(Head + One + Three + Tail);
        await Wait(() => false, 900);

        runner.IsRunning.Returns(true);
        await Quiet();
        await Quiet();
        Project.Should().BeSameAs(before);

        runner.IsRunning.Returns(false);
        (await Wait(() => opened > 0)).Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData("run")]
    [InlineData("build")]
    [InlineData("dialog")]
    public async Task It_waits_until_nothing_is_in_the_way(string what)
    {
        var before = await Open();
        switch (what)
        {
            case "run": runner.IsRunning.Returns(true); break;
            case "build": builds.TryEnter().Should().BeTrue(); break;
            default: windows.IsNativeDialogOpen.Returns(true); break;
        }

        Switch();
        await Quiet();
        Project.Should().BeSameAs(before);
        questions.Should().BeEmpty();

        runner.IsRunning.Returns(false);
        if (what == "build") builds.Exit();
        windows.IsNativeDialogOpen.Returns(false);
        (await Wait(() => opened > 0)).Should().BeTrue();
        Modules.Should().Equal("Module1", "Module3");
    }

    [AvaloniaFact]
    public async Task With_the_option_off_nothing_happens_by_itself()
    {
        var before = await Open();
        settings.ReloadFilesChangedOutsideIde.Returns(false);

        Switch();
        await Quiet();

        Project.Should().BeSameAs(before);
        questions.Should().BeEmpty();
        messages.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_project_files_own_tab_stays_open_and_shows_the_file(bool settingsOnly)
    {
        await Open();
        var tab = new ProjectFileDocumentViewModel(new ProjectFileSource(Project), events, service);
        open.Add(tab);

        if (settingsOnly) WriteProject(Head + One + Two + Tail + "HelpContextID=\"0\"\r\n");
        else Switch();
        (await Wait(() => tab.Document.Text.Contains(settingsOnly ? "HelpContextID" : "Module3"))).Should().BeTrue();
        await Quiet();

        opened.Should().Be(settingsOnly ? 0 : 1);
        tab.Source.Owner.Should().BeSameAs(Project);
        tab.Applying.Should().BeFalse();
        tab.IsModified.Should().BeFalse();
        tab.Document.Text.Should().Be(File.ReadAllText(FileOf("P.vbp")));
    }

    // ── A file that can't be read ───────────────────────────

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("<<<<<<< HEAD\r\n" + Head + "=======\r\n" + Head + ">>>>>>> b\r\n" + One + Tail)]
    public async Task One_that_cant_be_read_leaves_the_project_open_and_a_save_still_asks(string text)
    {
        var before = await Open();

        WriteProject(text);
        (await Wait(() => messages.Count > 0)).Should().BeTrue();
        await Quiet();

        // Written once more as it was, it isn't news.
        WriteProject(text);
        await Quiet();
        messages.Should().ContainSingle().Which.Should().StartWith("Str.StatusBar.ProjectNotReloaded");
        Project.Should().BeSameAs(before);
        Modules.Should().Equal("Module1", "Module2");
        windows.ReceivedCalls().Should().NotContain(call => call.GetMethodInfo().Name == "MessageBox", "a box would come from nowhere");
        before.Name = "Umbenannt";
        choose = question => question.Cancel();
        var save = () => service.SaveProject(before, saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().ContainSingle().Which.Should().Equal("P.vbp");
        File.ReadAllText(FileOf("P.vbp")).Should().Be(text);
    }

    private FileStream Lock() => new(FileOf("P.vbp"), FileMode.Open, FileAccess.Read, FileShare.None);

    // git and virus scanners hold a file for a moment, and nothing tells when they let go. The change was passed over for good.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_that_another_program_holds_for_a_moment_is_opened_once_its_free(bool unsaved)
    {
        await Open();
        if (unsaved)
        {
            Project.Modules.Single(module => module.Name == "Module1").UpdateCode(Text("Module1") + Edit);
            choose = question => question.ReloadAll();
        }
        Switch();
        using (Lock())
        {
            // The batch is read in here, on the timer's thread.
            await Wait(() => false, 2000);
            opened.Should().Be(0);
            questions.Should().BeEmpty();
        }

        (await Wait(() => opened == 1)).Should().BeTrue();
        await Quiet();

        Modules.Should().Equal("Module1", "Module3");
        opened.Should().Be(1);
        questions.Should().HaveCount(unsaved ? 1 : 0);
        windows.ReceivedCalls().Should().NotContain(call => call.GetMethodInfo().Name == "MessageBox");
    }

    // HexIDE's own save, and a virus scanner that looks at the file it wrote.
    [AvaloniaFact]
    public async Task One_that_is_held_and_is_as_HexIDE_wrote_it_is_no_change()
    {
        var project = await Open();
        project.Name = "Neu";
        await service.SaveProject(project, saveAs: false);
        project.Name = "Neuer";
        using (Lock())
            await Wait(() => false, 2000);
        await Quiet();

        questions.Should().BeEmpty();
        (await service.TakeProjectFileChange(project, () => false, [])).Should().Be(ProjectFileChange.Left);
        Project.Should().BeSameAs(project);
        project.Name.Should().Be("Neuer");
    }

    // It has been read by then, so whatever another program does to the file changes nothing about the project that opens.
    [AvaloniaFact]
    public async Task A_program_that_locks_it_as_the_project_closes_keeps_nothing_from_opening()
    {
        var before = await Open();
        settings.ReloadFilesChangedOutsideIde.Returns(false);   // so only the call below looks at it
        Switch();
        FileStream? held = null;
        manager.ProjectUnloaded += _ => held = Lock();

        var taken = service.TakeProjectFileChange(before, () => false, []);
        (await Wait(() => taken.IsCompleted)).Should().BeTrue();
        held.Should().NotBeNull();
        held!.Dispose();

        (await taken).Should().Be(ProjectFileChange.Reopened);
        Modules.Should().Equal("Module1", "Module3");
    }

    [AvaloniaFact]
    public async Task One_that_stays_held_leaves_the_project_open_and_says_so()
    {
        var before = await Open(wait: TimeSpan.FromMilliseconds(300));
        settings.ReloadFilesChangedOutsideIde.Returns(false);
        Switch();

        using (new FileStream(FileOf("P.vbp"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var taken = service.TakeProjectFileChange(before, () => false, []);
            (await Wait(() => taken.IsCompleted)).Should().BeTrue();
            (await taken).Should().Be(ProjectFileChange.Left);
        }

        Project.Should().BeSameAs(before);
        messages.Should().ContainSingle().Which.Should().StartWith("Str.StatusBar.ProjectNotReloaded");
    }

    [AvaloniaFact]
    public async Task Once_it_can_be_read_again_it_opens()
    {
        await Open();
        WriteProject("");
        (await Wait(() => messages.Count > 0)).Should().BeTrue();

        Switch();

        (await Wait(() => opened > 0)).Should().BeTrue();
        Modules.Should().Equal("Module1", "Module3");
    }

    // Whatever goes wrong with the project file, the forms and modules that changed with it are read again as before.
    [AvaloniaFact]
    public async Task An_error_in_it_doesnt_stop_the_modules()
    {
        var project = await Open();
        var other = Substitute.For<IProjectService>();
        other.TakeProjectFileChange(Arg.Any<ProjectDefinition>(), Arg.Any<Func<bool>>(), Arg.Any<IReadOnlyCollection<object>>())
            .Returns(Task.FromException<ProjectFileChange>(new InvalidOperationException("broken")));
        other.ReloadModuleFromDisk(Arg.Any<ModuleDefinition>()).Returns(true);
        var clock = Substitute.For<HexIDE.IDE.IClock>();
        clock.UtcNow.Returns(DateTime.UtcNow);
        using var second = new FileWatcherService(manager, Substitute.For<IDocumentDockService>(), runner, settings, known, other, events, windows,
            Substitute.For<IStatusBarService>(), localization, clock, Substitute.For<IHeaderRefresher>());
        settings.ReloadFilesChangedOutsideIde.Returns(false);   // only the batch below, and not what the watchers see

        WriteProject("");
        Write("Module1", Theirs);
        second.ProcessBatch([FileOf("P.vbp"), FileOf("Module1.bas")]);

        (await Wait(() => other.ReceivedCalls().Any(call => call.GetMethodInfo().Name == nameof(IProjectService.ReloadModuleFromDisk))))
            .Should().BeTrue();
        await other.Received(1).ReloadModuleFromDisk(project.Modules[0]);
    }

    // ── Only settings that HexIDE passes through ────────────

    // VB6 itself writes the next RevisionVer as it makes a program of a project with AutoIncrementVer=1, and fills in what's
    // missing the first time: docs/vb6-fidelity-oracle/where-make-puts-its-output.md.
    [AvaloniaFact]
    public async Task Settings_are_taken_over_and_everything_stays_open()
    {
        var before = await Open();
        var module = before.Modules[0];
        module.UpdateCode(module.Code + Edit);

        WriteProject(Head + One + Two + Tail.Replace("RevisionVer=0", "RevisionVer=1") + "HelpContextID=\"0\"\r\nFavorPentiumPro(tm)=0\r\n");
        (await Wait(() => before.PreSectionValue("RevisionVer") == "1")).Should().BeTrue();
        await Quiet();

        Project.Should().BeSameAs(before);
        opened.Should().Be(0);
        questions.Should().BeEmpty();
        module.Code.Should().EndWith(Edit);
        service.HasUnsavedChanges(before).Should().BeFalse();
        await service.SaveProject(before, saveAs: false);
        questions.Should().BeEmpty();
        File.ReadAllText(FileOf("P.vbp")).Should().Contain("RevisionVer=1").And.Contain("FavorPentiumPro(tm)=0");
        File.ReadAllText(FileOf("Module1.bas")).Should().EndWith(Edit);
    }

    [AvaloniaTheory]
    [InlineData("CondComp=\"A = 1\"\r\n")]
    [InlineData("Object={831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0; MSCOMCTL.OCX\r\n")]
    [InlineData("Reference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#stdole2.tlb#OLE Automation\r\n")]
    public async Task Ones_the_IDE_itself_uses_open_it_again(string line)
    {
        await Open();

        WriteProject(Head + line + One + Two + Tail);

        (await Wait(() => opened > 0)).Should().BeTrue();
    }

    // ── Something unsaved: it asks, and never opens by itself ───

    public enum Unsaved { Text, NewModule, Name, Window }

    [AvaloniaTheory]
    [InlineData(Unsaved.Text)]
    [InlineData(Unsaved.Window)]
    [InlineData(Unsaved.NewModule)]
    [InlineData(Unsaved.Name)]
    public async Task With_something_unsaved_it_asks_once_and_Keep_leaves_everything(Unsaved what)
    {
        var before = await Open();
        var module = before.Modules[1];
        Change(before, module, what);

        Switch();
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().Equal("P.vbp");
        lists.Should().BeEmpty();
        opened.Should().Be(0);
        Project.Should().BeSameAs(before);
        events.Publish(new ApplyAllUnsavedChangesEvent());
        if (what is Unsaved.Text or Unsaved.Window) module.Code.Should().EndWith(Edit);
        // A file nobody has edited here is taken as it is, whatever the answer.
        before.Modules[0].Code.Should().EndWith(Theirs);

        // Touched again with nothing new in it, it isn't asked about again.
        WriteProject(File.ReadAllText(FileOf("P.vbp")));
        await Quiet();
        questions.Should().HaveCount(1);
    }

    private void Change(ProjectDefinition project, ModuleDefinition module, Unsaved what)
    {
        switch (what)
        {
            case Unsaved.Text:
                module.UpdateCode(module.Code + Edit);
                break;
            case Unsaved.Window:
                var editor = ExternalFormChangeTests.Editor(service, events).Initialize(module);
                open.Add(editor);
                editor.Document.Text += Edit;
                module.Code.Should().NotContain(Edit, "only the window has it so far");
                break;
            case Unsaved.NewModule:
                project.AddModule(new ModuleDefinition(project, "Neu", ModuleKind.StandardModule));
                break;
            default:
                project.Name = "Umbenannt";
                break;
        }
    }

    // HexIDE has nothing of its own for the project file, so a save leaves the branch's as it is, whatever was kept.
    [AvaloniaFact]
    public async Task After_Keep_a_save_writes_the_edit_and_leaves_the_branchs_project_file()
    {
        var before = await Open();
        before.Modules[0].UpdateCode(before.Modules[0].Code + Edit);
        WriteProject(Head + One + Two + "Module=Module3; Module3.bas\r\n" + Tail);
        Write("Module3");
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        messages.Clear();
        await service.SaveProject(before, saveAs: false);

        File.ReadAllText(FileOf("P.vbp")).Should().Contain("Module3.bas");
        File.ReadAllText(FileOf("Module1.bas")).Should().EndWith(Edit);
        questions.Should().HaveCount(1);
        messages.Should().NotBeEmpty();
        messages[^1].Should().Be("Str.StatusBar.ProjectFileLeft P.vbp", "nobody would learn of Module3 otherwise");
    }

    [AvaloniaFact]
    public async Task After_Keep_a_save_writes_the_projects_own_change_without_asking_again()
    {
        var before = await Open();
        before.Name = "Umbenannt";
        WriteProject(Head + One + Two + Tail + "Title=\"Theirs\"\r\nCondComp=\"A = 1\"\r\n");
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        await service.SaveProject(before, saveAs: false);

        File.ReadAllText(FileOf("P.vbp")).Should().Contain("Name=\"Umbenannt\"").And.NotContain("Theirs");
        questions.Should().HaveCount(1);
    }

    // ── With a file the project carries (#8288) ─────────────

    private const string Notes = "RelatedDoc=notes.txt\r\n";

    // The project with an open notes.txt that it carries. The dock is a stand-in, so it closes a project's tabs here as the real one does.
    private async Task<RelatedDocumentEditorViewModel> OpenCarried(string typed = "", HexIDE.Lsp.ILspClient? client = null)
    {
        events.Subscribe<ProjectUnloadedEvent>(gone =>
        {
            foreach (var tab in open.OfType<RelatedDocumentEditorViewModel>().Where(tab => tab.RelatedDocument?.Owner == gone.Project).ToArray())
            {
                open.Remove(tab);
                tab.Dispose();
            }
        });
        File.WriteAllText(FileOf("notes.txt"), "eins\r\n");
        var project = await Open(One + Two + Notes);
        var editor = new RelatedDocumentEditorViewModel(client ?? Substitute.For<HexIDE.Lsp.ILspClient>(), windows, localization, settings, editors: null)
            .Initialize(project.RelatedDocuments.Single()).WritingAnywhere();
        open.Add(editor);
        events.Publish(new FileOpenedEvent(editor.Title));
        await Wait(() => false, 600);
        if (typed.Length > 0) editor.Document.Insert(0, typed);
        return editor;
    }

    private void SwitchWithNotes(string? text = "zwei\r\n")
    {
        File.Delete(FileOf("Module2.bas"));
        Write("Module1", Theirs);
        Write("Module3");
        if (text is not null) File.WriteAllText(FileOf("notes.txt"), text);
        WriteProject(Head + One + Three + Notes + Tail);
    }

    [AvaloniaFact]
    public async Task An_open_carried_file_that_changed_with_it_is_no_reason_to_ask()
    {
        await OpenCarried();
        var inPlace = new List<bool>();
        manager.ReloadStarted += () => inPlace.Add(manager.ReopensInPlace);
        manager.ReloadFinished += () => inPlace.Add(manager.ReopensInPlace);

        SwitchWithNotes();
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        opened.Should().Be(1);
        Modules.Should().Equal("Module1", "Module3");
        Project.RelatedDocuments.Should().ContainSingle();
        inPlace.Should().Equal([true, true], "nobody asked for another project, so nothing asks for the keyboard");
        manager.ReopensInPlace.Should().BeFalse();
        questions.Should().BeEmpty();
        lists.Should().BeEmpty();
        File.ReadAllText(FileOf("notes.txt")).Should().Be("zwei\r\n");
    }

    // One question for both. Its text was given up in it, so opening the project again neither offers to save it nor writes it.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_edited_carried_file_that_changed_with_it_is_asked_about_in_the_same_question(bool reload)
    {
        var editor = await OpenCarried("meins ");
        choose = question => { if (reload) question.ReloadAll(); else question.KeepAll(); };

        SwitchWithNotes();
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().BeEquivalentTo("P.vbp", "notes.txt");
        lists.Should().BeEmpty();
        opened.Should().Be(reload ? 1 : 0);
        File.ReadAllText(FileOf("notes.txt")).Should().Be("zwei\r\n");
        if (reload)
            Modules.Should().Equal("Module1", "Module3");
        else
        {
            open.Should().Contain(editor);
            editor.Document.Text.Should().Be("meins eins\r\n");
            editor.IsDirty.Should().BeTrue();
        }
    }

    // git writes one file after another, and HexIDE waits for those the project file names. What's typed meanwhile is in the old text.
    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task One_thats_typed_into_while_the_checkout_is_still_running_is_asked_about(bool reload, bool changedToo)
    {
        var editor = await OpenCarried();
        choose = question => { if (reload) question.ReloadAll(); else question.KeepAll(); };
        answer = list => list.Yes();

        File.Delete(FileOf("Module2.bas"));
        if (changedToo) File.WriteAllText(FileOf("notes.txt"), "zwei\r\n");
        WriteProject(Head + One + Three + Notes + Tail);
        await Wait(() => false, 900);
        opened.Should().Be(0, "Module3.bas isn't there yet");
        editor.Document.Insert(0, "meins ");
        Write("Module3");
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().BeEquivalentTo(changedToo ? ["P.vbp", "notes.txt"] : new[] { "P.vbp" });
        opened.Should().Be(reload ? 1 : 0);
        lists.Should().HaveCount(reload && !changedToo ? 1 : 0);
        File.ReadAllText(FileOf("notes.txt")).Should().Be(changedToo ? "zwei\r\n" : reload ? "meins eins\r\n" : "eins\r\n");
        if (!reload) editor.Document.Text.Should().Be("meins eins\r\n");
    }

    // Its file hasn't changed, so the question names the project alone, and the text is offered to be saved, as closing does.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_edited_carried_file_that_the_branch_left_alone_is_offered_to_be_saved(bool save)
    {
        await OpenCarried("meins ");
        choose = question => question.ReloadAll();
        answer = list => { if (save) list.Yes(); else list.No(); };

        SwitchWithNotes(null);
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().Equal("P.vbp");
        lists.Should().ContainSingle().Which.Should().Equal("notes.txt");
        opened.Should().Be(1);
        File.ReadAllText(FileOf("notes.txt")).Should().Be(save ? "meins eins\r\n" : "eins\r\n");
    }

    // ── Reload ──────────────────────────────────────────────

    // Named in the question, its edit has been given up there: it isn't in the list as well.
    [AvaloniaFact]
    public async Task One_checkout_is_one_question_and_what_it_named_isnt_asked_about_again()
    {
        var before = await Open();
        before.Modules[0].UpdateCode(before.Modules[0].Code + Edit);
        choose = question => question.ReloadAll();

        Switch();
        (await Wait(() => opened > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().BeEquivalentTo("P.vbp", "Module1");
        lists.Should().BeEmpty();
        opened.Should().Be(1);
        Modules.Should().Equal("Module1", "Module3");
        Project.Modules[0].Code.Should().EndWith(Theirs);
    }

    [AvaloniaTheory]
    [InlineData("yes")]
    [InlineData("no")]
    [InlineData("cancel")]
    public async Task An_unsaved_module_the_branch_has_deleted_is_offered_as_no_longer_in_the_project(string how)
    {
        var before = await Open();
        before.Modules[1].UpdateCode(before.Modules[1].Code + Edit);
        choose = question => question.ReloadAll();
        answer = list => { if (how == "yes") list.Yes(); else if (how == "no") list.No(); else list.Cancel(); };

        Switch();
        (await Wait(() => how == "cancel" ? lists.Count > 0 : opened > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().Equal("P.vbp");
        lists.Should().ContainSingle().Which.Should().Equal("Str.Dialog.SaveChanges.NotInProject Module2");
        opened.Should().Be(how == "cancel" ? 0 : 1);
        if (how == "cancel")
        {
            Project.Should().BeSameAs(before);
            before.Modules[1].Code.Should().EndWith(Edit);
            File.Exists(FileOf("Module2.bas")).Should().BeFalse();
            return;
        }
        Modules.Should().Equal("Module1", "Module3");
        File.Exists(FileOf("Module2.bas")).Should().Be(how == "yes");
        if (how != "yes") return;
        File.ReadAllText(FileOf("Module2.bas")).Should().EndWith(Edit);
        messages[^1].Should().Be("Str.StatusBar.SavedOutsideProject Module2.bas");
    }

    // Only its line has gone, and the file has another text now: a save asks before it writes over that, as for any file.
    [AvaloniaFact]
    public async Task One_whose_file_is_there_with_another_text_isnt_written_over_without_a_question()
    {
        var before = await Open();
        before.Modules[1].UpdateCode(before.Modules[1].Code + Edit);
        settings.ReloadFilesChangedOutsideIde.Returns(false);
        Write("Module2", Theirs);
        WriteProject(Head + One + Tail);
        var asked = 0;
        choose = question => { if (asked++ == 0) question.ReloadAll(); else question.Cancel(); };
        before.Name = "Umbenannt";

        var save = () => service.SaveProject(before, saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();

        questions.Should().HaveCount(2);
        questions[1].Should().Equal("Module2.bas");
        File.ReadAllText(FileOf("Module2.bas")).Should().EndWith(Theirs);
        Project.Should().BeSameAs(before);
    }

    [AvaloniaFact]
    public async Task One_in_a_folder_that_went_with_it_is_saved_there_all_the_same()
    {
        Directory.CreateDirectory(FileOf("Unter"));
        File.WriteAllText(FileOf("Unter/Module4.bas"), Text("Module4"));
        var before = await Open(One + "Module=Module4; Unter\\Module4.bas\r\n");
        before.Modules[1].UpdateCode(before.Modules[1].Code + Edit);
        choose = question => question.ReloadAll();

        Directory.Delete(FileOf("Unter"), recursive: true);
        WriteProject(Head + One + Tail);
        (await Wait(() => opened > 0)).Should().BeTrue();

        File.ReadAllText(FileOf("Unter/Module4.bas")).Should().EndWith(Edit);
        Modules.Should().Equal("Module1");
    }

    [AvaloniaFact]
    public async Task A_question_that_waited_isnt_asked_about_a_project_that_has_been_closed()
    {
        var project = await Open();
        foreach (var module in project.Modules)
            module.UpdateCode(module.Code + Edit);
        var answered = new TaskCompletionSource<bool>();
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            questions.Add([.. call.Arg<FileConflictViewModel>().Files.Select(file => file.Name)]);
            return answered.Task;
        });

        Write("Module1", Theirs);
        (await Wait(() => questions.Count == 1)).Should().BeTrue();
        WriteProject(Head + One + Two + Three + Tail);
        await Quiet();
        await Quiet();
        questions.Should().HaveCount(1, "one question is open already");

        manager.UnloadProject(project);
        answered.SetResult(true);
        await Quiet();

        questions.Should().ContainSingle().Which.Should().Equal("Module1");
    }

    // ── In a group ──────────────────────────────────────────

    [AvaloniaFact]
    public async Task In_a_group_each_changed_project_opens_again_in_its_place_and_the_others_stay()
    {
        Write("Module1");
        Write("Module2");
        foreach (var name in new[] { "A", "B", "C" })
            WriteProject((Head + One + Tail).Replace("\"P\"", $"\"{name}\""), name + ".vbp");
        WriteProject("VBGROUP 5.0\r\nStartupProject=B.vbp\r\nProject=A.vbp\r\nProject=C.vbp\r\n", "G.vbg");
        await service.OpenProject(FileOf("G.vbg"));
        _ = watcher.Value;
        await Wait(() => false, 600);
        var before = manager.LoadedProjects.ToDictionary(project => project.Name);
        var order = manager.LoadedProjects.Select(project => project.Name).ToArray();
        opened = 0;

        foreach (var name in new[] { "A", "B" })
            WriteProject((Head + One + Two + Tail).Replace("\"P\"", $"\"{name}\""), name + ".vbp");
        Write("Module1", Theirs);
        (await Wait(() => opened == 2)).Should().BeTrue();
        await Quiet();

        opened.Should().Be(2);
        manager.LoadedProjects.Select(project => project.Name).Should().Equal(order);
        manager.StartupProject!.Name.Should().Be("B");
        var after = manager.LoadedProjects.ToDictionary(project => project.Name);
        after["C"].Should().BeSameAs(before["C"]);
        after["A"].Modules.Should().HaveCount(2);
        after["B"].Modules.Should().HaveCount(2);
        after["A"].Modules[0].Code.Should().EndWith(Theirs);
        after["B"].Modules[0].Code.Should().EndWith(Theirs);
        after["C"].Modules[0].Code.Should().EndWith(Theirs, "its own copy of the shared module is read again too (#8741)");
        questions.Should().BeEmpty();
    }

    private async Task<(ProjectDefinition A, ProjectDefinition B)> OpenTwoThatShareModule1(bool watched = true)
    {
        Write("Module1");
        Write("Module2");
        foreach (var name in new[] { "A", "B" })
            WriteProject((Head + One + Tail).Replace("\"P\"", $"\"{name}\""), name + ".vbp");
        WriteProject("VBGROUP 5.0\r\nStartupProject=A.vbp\r\nProject=B.vbp\r\n", "G.vbg");
        await service.OpenProject(FileOf("G.vbg"));
        if (watched) _ = watcher.Value;
        await Wait(() => false, 600);
        opened = 0;
        return (manager.LoadedProjects.Single(project => project.Name == "A"), manager.LoadedProjects.Single(project => project.Name == "B"));
    }

    // One checkout changes the shared module and one of the two project files. The other project's copy has an edit.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_edited_copy_of_a_shared_module_is_asked_about_when_the_other_project_opens_again(bool reload)
    {
        var (_, b) = await OpenTwoThatShareModule1();
        b.Modules[0].UpdateCode(b.Modules[0].Code + Edit);
        if (reload) choose = question => question.ReloadAll();

        WriteProject((Head + One + Two + Tail).Replace("\"P\"", "\"A\""), "A.vbp");
        Write("Module1", Theirs);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        opened.Should().Be(1, "A has nothing unsaved");
        questions.Should().ContainSingle().Which.Should().Equal("Module1 (B)");
        manager.LoadedProjects.Should().Contain(b);
        b.Modules[0].Code.Should().EndWith(reload ? Theirs : Edit);
        manager.LoadedProjects.Single(project => project.Name == "A").Modules[0].Code.Should().EndWith(Theirs);
    }

    // The module's change is reported after the project has been opened again with it, so it's no news to HexIDE by then.
    [AvaloniaFact]
    public async Task Another_projects_copy_isnt_forgotten_when_the_project_that_opened_again_has_read_the_file()
    {
        var (a, b) = await OpenTwoThatShareModule1();
        a.Name = "Umbenannt";
        // The answer takes a while, and the module changes in the meantime.
        var answered = new TaskCompletionSource();
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(async call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            questions.Add([.. question.Files.Select(file => file.Name)]);
            settings.ReloadFilesChangedOutsideIde.Returns(false);
            Write("Module1", Theirs);
            await answered.Task;
            return await Answered(question, chosen => chosen.ReloadAll());
        });
        WriteProject((Head + One + Two + Tail).Replace("\"P\"", "\"A\""), "A.vbp");
        (await Wait(() => questions.Count > 0)).Should().BeTrue();

        answered.SetResult();
        (await Wait(() => opened == 1)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().Equal("A.vbp");
        manager.LoadedProjects.Should().Contain(b);
        b.Modules[0].Code.Should().EndWith(Theirs);
    }

    // The same where the project is opened again by itself.
    [AvaloniaFact]
    public async Task Nor_when_the_project_opened_again_by_itself()
    {
        var (_, b) = await OpenTwoThatShareModule1(watched: false);
        Write("Module1", Theirs);
        WriteProject((Head + One + Two + Tail).Replace("\"P\"", "\"A\""), "A.vbp");

        watcher.Value.ProcessBatch([FileOf("A.vbp")]);
        (await Wait(() => opened == 1)).Should().BeTrue();
        await Quiet();

        questions.Should().BeEmpty();
        manager.LoadedProjects.Should().Contain(b);
        b.Modules[0].Code.Should().EndWith(Theirs);
    }

    // Kept back by No to updating it, as another project's copy was saved: that text is in no file any more (#8741).
    [AvaloniaFact]
    public async Task A_copy_that_was_kept_back_is_still_asked_about()
    {
        var (a, b) = await OpenTwoThatShareModule1();
        a.Modules[0].UpdateCode(a.Modules[0].Code + Edit);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(MessageBoxResult.No);
        await service.SaveModule(a.Modules[0], saveAs: false);
        await Quiet();
        questions.Clear();
        var text = b.Modules[0].Code;
        text.Should().NotContain(Edit);

        WriteProject((Head + One + Two + Tail).Replace("\"P\"", "\"A\""), "A.vbp");
        Write("Module1", Theirs);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().Equal("Module1 (B)");
        b.Modules[0].Code.Should().Be(text);
    }

    // Neither answer (#8635): everything stays, the same version isn't asked about again, and a save still asks.
    [AvaloniaFact]
    public async Task With_neither_answer_everything_stays_and_a_save_asks()
    {
        var before = await Open();
        before.Name = "Umbenannt";
        choose = question => question.Cancel();
        Switch();
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();
        WriteProject(File.ReadAllText(FileOf("P.vbp")));
        await Quiet();

        questions.Should().ContainSingle().Which.Should().Equal("P.vbp");
        Project.Should().BeSameAs(before);
        var save = () => service.SaveProject(before, saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();
        questions.Should().HaveCount(2);
        File.ReadAllText(FileOf("P.vbp")).Should().Contain("Module3.bas");
    }

    // Each switch of branch opens the project again, and what can't be read is mostly the same.
    [AvaloniaFact]
    public async Task What_opening_it_had_to_say_isnt_said_again_unless_its_new()
    {
        int Boxes() => windows.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox));
        const string gone = "Module=Weg; Weg.bas\r\n";
        await Open(One + gone);
        Boxes().Should().Be(1);
        Write("Module3");

        async Task SwitchTo(string members, int boxes)
        {
            opened = 0;
            WriteProject(Head + members + Tail);
            (await Wait(() => opened == 1)).Should().BeTrue();
            await Quiet();
            Boxes().Should().Be(boxes);
        }

        await SwitchTo(One + Three + gone, 1);
        await SwitchTo(One + gone + "Module=Auch; Auch.bas\r\n", 2);
        await SwitchTo(One, 2);
        await SwitchTo(One + gone, 3);

        // Opened by the user, it says everything.
        await service.UnloadAllProjects();
        await service.OpenProject(FileOf("P.vbp"));
        Boxes().Should().Be(4);
    }

    // The project stays open while another program holds its file, and can be typed into.
    [AvaloniaTheory]
    [InlineData(Unsaved.Text)]
    [InlineData(Unsaved.Window)]
    public async Task What_is_typed_while_another_program_holds_the_file_is_asked_about(Unsaved what)
    {
        var before = await Open();
        WriteProject(Head + One + Two + Three + Tail);   // and Module3.bas isn't there yet, so HexIDE waits for it
        await Wait(() => false, 700);
        using (new FileStream(FileOf("P.vbp"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Write("Module3");
            await Wait(() => false, 500);
            manager.LoadedProjects.Should().Contain(before);
            Change(before, before.Modules[0], what);
            await Wait(() => false, 200);
        }
        (await Wait(() => questions.Count > 0 || opened > 0)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle();
        opened.Should().Be(0);
        Project.Should().BeSameAs(before);
    }

    // Or it's closed in that moment, and then it stays closed.
    [AvaloniaFact]
    public async Task One_that_is_closed_while_another_program_holds_the_file_isnt_opened_again()
    {
        var before = await Open();
        WriteProject(Head + One + Two + Three + Tail);
        await Wait(() => false, 700);
        using (new FileStream(FileOf("P.vbp"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            // Module3 never comes. HexIDE stops waiting for it and has only to get hold of the project file.
            await Wait(() => false, 2000);
            manager.LoadedProjects.Should().Contain(before);
            manager.UnloadProject(before);
            await Wait(() => false, 200);
        }
        await Quiet();

        manager.LoadedProjects.Should().BeEmpty();
        opened.Should().Be(0);
        questions.Should().BeEmpty();
    }

    // After Reload too, what's typed until the project is closed is offered to be saved.
    [AvaloniaFact]
    public async Task What_is_typed_after_Reload_while_the_file_is_held_is_offered_to_be_saved()
    {
        var before = await Open();
        before.Name = "Umbenannt";
        FileStream? held = null;
        choose = question =>
        {
            held = new FileStream(FileOf("P.vbp"), FileMode.Open, FileAccess.Read, FileShare.None);
            question.ReloadAll();
        };
        Switch();
        (await Wait(() => held is not null)).Should().BeTrue();
        await Wait(() => false, 400);
        manager.LoadedProjects.Should().Contain(before);
        before.Modules[0].UpdateCode(before.Modules[0].Code + Edit);
        await Wait(() => false, 200);
        held!.Dispose();
        (await Wait(() => opened > 0)).Should().BeTrue();

        lists.Should().ContainSingle().Which.Should().ContainSingle().Which.Should().Contain("Module1");
    }

    // Only the binary half of a form changed with the project file, and both had to wait.
    [AvaloniaFact]
    public async Task A_change_to_a_forms_binary_file_that_had_to_wait_isnt_lost()
    {
        const string form = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption = \"F\"\r\n   Icon = \"Form1.frx\":0000\r\nEnd\r\n"
            + "Attribute VB_Name = \"Form1\"\r\n";
        File.WriteAllText(FileOf("Form1.frm"), form);
        File.WriteAllBytes(FileOf("Form1.frx"), [4, 0, 0, 0, 1, 2, 3, 4]);
        var before = await Open("Form=Form1.frm\r\n" + One, watched: false);
        before.Name = "Umbenannt";   // so the project isn't opened again, which would read the form anyway
        runner.IsRunning.Returns(true);
        var known2 = known.TryGet(FileOf("Form1.frx"));
        known2.Should().NotBeNull();

        File.WriteAllBytes(FileOf("Form1.frx"), [4, 0, 0, 0, 5, 6, 7, 8]);
        WriteProject(Head + "Form=Form1.frm\r\n" + One + Two + Tail);
        watcher.Value.ProcessBatch([FileOf("Form1.frx"), FileOf("P.vbp")]);
        await Wait(() => false, 300);
        runner.IsRunning.Returns(false);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        await Quiet();

        known.TryGet(FileOf("Form1.frx"))!.Hash.Should().NotBe(known2!.Hash, "the form has been read again with it");
    }

    [AvaloniaFact]
    public async Task Two_projects_with_unsaved_work_are_one_question()
    {
        Write("Module1");
        Write("Module2");
        WriteProject((Head + One + Tail).Replace("\"P\"", "\"A\""), "A.vbp");
        WriteProject((Head + Two + Tail).Replace("\"P\"", "\"B\""), "B.vbp");
        WriteProject("VBGROUP 5.0\r\nStartupProject=B.vbp\r\nProject=A.vbp\r\n", "G.vbg");
        await service.OpenProject(FileOf("G.vbg"));
        _ = watcher.Value;
        await Wait(() => false, 600);
        opened = 0;
        foreach (var project in manager.LoadedProjects)
            project.Modules[0].UpdateCode(project.Modules[0].Code + Edit);
        choose = question => question.ReloadAll();
        answer = list => list.No();

        WriteProject((Head + One + Three + Tail).Replace("\"P\"", "\"A\""), "A.vbp");
        WriteProject((Head + Two + Three + Tail).Replace("\"P\"", "\"B\""), "B.vbp");
        Write("Module3");
        (await Wait(() => opened == 2)).Should().BeTrue();
        await Quiet();

        questions.Should().ContainSingle().Which.Should().BeEquivalentTo("A.vbp", "B.vbp");
        lists.Should().HaveCount(2);
        manager.LoadedProjects.Should().OnlyContain(project => project.Modules.Count == 2 && !project.Modules[0].Code.EndsWith(Edit));
    }
}
