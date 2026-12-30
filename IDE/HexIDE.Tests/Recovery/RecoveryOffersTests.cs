using HexIDE.Tests.Infrastructure;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Recovery;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Projects;
using HexIDE.VisualDesigner;
using static HexIDE.Tests.Projects.CompanionTextReadTests;

namespace HexIDE.Tests.Recovery;

/// <summary>
/// Offering back what a crashed run left (hexide-io/HexIDE#499 task group 2): where each project's work is offered,
/// what restoring it puts in the IDE, and what is left on disk afterwards.
/// </summary>
/// <remarks>
/// Each test is two IDE sessions: the first opens and edits a project and is "killed" by writing its capture to a run
/// nobody ends, and the second starts, finds that run and offers it. Both use a real <see cref="ProjectService"/> and
/// <see cref="FileBaselineStore"/>: whether a restored document reads as edited is the store's answer, not a flag.
/// </remarks>
public sealed class RecoveryOffersTests : IDisposable
{
    // A start time no running process has, so the crashed run reads as over though its id is this process's.
    private static readonly DateTime LongAgo = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly string dir = Path.Join(TestRunDirectory.Root, "hexide-restore-" + Guid.NewGuid().ToString("N"));
    private readonly string root;
    private readonly List<RecoveryDialogViewModel> shown = [];
    private readonly List<string> messages = [];
    private readonly Queue<Func<RecoveryDialogViewModel, Task>> answers = new();
    private MessageBoxResult confirm = MessageBoxResult.Yes;
    private MessageBoxLayout confirmLayout;

    public RecoveryOffersTests()
    {
        Directory.CreateDirectory(dir);
        root = Path.Join(dir, "Recovery");
    }

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
    }

    private static Task Restore(RecoveryDialogViewModel dialog) => dialog.RestoreSelectedAsync();

    private static Task Discard(RecoveryDialogViewModel dialog) => dialog.DiscardSelectedAsync();

    private static Task Later(RecoveryDialogViewModel dialog) => Task.CompletedTask;

    /// <summary>One IDE: a project service with its own store and loaded projects.</summary>
    private sealed class Session
    {
        public readonly List<ProjectDefinition> Loaded = [];
        public readonly FileBaselineStore Store = new();
        public readonly IProjectManager Manager = Substitute.For<IProjectManager>();
        public readonly EventBus Bus = new();
        public readonly IWindowManager Windows = Substitute.For<IWindowManager>();
        public readonly ProjectService Service;
        public readonly List<BaseEditorWindowViewModel> Tabs = [];
        public readonly IDocumentDockService Dock = Substitute.For<IDocumentDockService>();
        public readonly EditorService Editors;
        public readonly ContributedProjects Types;

        public Session(ContributedProjects? contributed = null, bool realManager = false, Func<Session, CodeTrust>? trust = null,
            ILocalizationService? strings = null, OutsideSaveConsent? outsideSaves = null, IProjectRunnerService? runner = null)
        {
            Types = contributed ?? Vb6Types.Alone();
            Dock.OpenDocuments.Returns(Tabs);
            Dock.When(d => d.OpenDocument(Arg.Any<BaseEditorWindowViewModel>(), Arg.Any<bool>()))
                .Do(ci => Tabs.Add(ci.Arg<BaseEditorWindowViewModel>()));
            Editors = new EditorService(Substitute.For<HexIDE.IDE.IWindowManager>(), new HexIDE.Debugging.RunScope(), Dock, null!,
                () => new RelatedDocumentEditorViewModel(Substitute.For<HexIDE.Lsp.ILspClient>(), Windows, Substitute.For<ILocalizationService>(),
                    Substitute.For<ISettingsService>(), editors: null), null!, null!, () => Manager,
                Substitute.For<ILocalizationService>(), Bus, () => Service!);
            if (realManager)
                Manager = new ProjectManager(Editors, Bus);
            else
            {
                Manager.LoadedProjects.Returns(_ => Loaded);
                Manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(ci => Loaded.Add(ci.Arg<ProjectDefinition>()));
            }
            var sidecar = Substitute.For<IUserSidecarService>();
            sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
            sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
            Service = new ProjectService(                () => throw new InvalidOperationException("new-project dialog must not be reached"),
                Windows, Bus, Manager, Substitute.For<IRecentProjectsService>(),
                Substitute.For<IReferenceLibraryService>(), sidecar, Store, strings ?? Substitute.For<ILocalizationService>(),
                Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), contributed: Types, documents: Dock,
                outsideSaves: outsideSaves, trust: (Trust = trust?.Invoke(this)), runner: runner is null ? null : () => runner);
        }

        public ProjectDefinition Project => Loaded.Single();

        /// <summary>The session's code trust, when the test gave it one (#7619).</summary>
        public CodeTrust? Trust { get; }
    }

    private RecoveryOffers Offers(Session session, IEventBus? bus = null, ContributedProjects? contributed = null, string? recoveryRoot = null,
        IRecoveryService? itsOwn = null)
    {
        var recovery = itsOwn ?? Substitute.For<IRecoveryService>();
        if (itsOwn is null)
        {
            recovery.RunFolder.Returns(Path.Join(recoveryRoot ?? root, "this-run"));
            recovery.BackUpNowAsync(Arg.Any<ProjectDefinition>()).Returns(true);
        }

        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(async ci =>
        {
            var dialog = (RecoveryDialogViewModel)ci.Arg<IDialog>();
            shown.Add(dialog);
            if (answers.TryDequeue(out var answer))
                await answer(dialog);
            return true;
        });
        windows.MessageBox(default!).ReturnsForAnyArgs(ci =>
        {
            messages.Add(ci.ArgAt<string>(0));
            if (ci.ArgAt<MessageBoxButtons>(2) == MessageBoxButtons.YesNo) confirmLayout = ci.ArgAt<MessageBoxLayout>(5);
            return Task.FromResult(ci.ArgAt<MessageBoxButtons>(2) == MessageBoxButtons.YesNo ? confirm : MessageBoxResult.Ok);
        });

        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>() + ": {0}");
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        var dock = session.Dock;

        return new RecoveryOffers(recovery, session.Service, session.Manager, windows, localization, dock,
            session.Store, clock, bus ?? Substitute.For<IEventBus>(), Substitute.For<IStatusBarService>(),
            Substitute.For<IHeaderRefresher>(), editors: session.Editors, contributed: contributed ?? session.Types);
    }

    // What is restored can end HexIDE again, as a form that can't be drawn does, and then as soon as it's opened.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restored_work_is_backed_up_before_its_old_backup_goes(bool saved)
    {
        string? path = null;
        Session first;
        if (saved)
        {
            path = WriteProject(Path.Join(dir, "P"));
            first = await Opened(path);
        }
        else
        {
            WriteProject(Path.Join(dir, "Q"));
            first = (await NeverSavedWith(Path.Join(dir, "Q", "Module1.bas"))).Session;
        }
        Module(first.Project, "Module1").UpdateCode("' typed\r\n");
        var old = Crash(first);

        var second = new Session();
        var recovery = new RecoveryService(second.Service, Substitute.For<IClock>(), () => RecoveryRun.Begin(root, Environment.ProcessId, DateTime.UtcNow));
        recovery.Begin().Should().BeTrue();
        var offers = Offers(second, itsOwn: recovery);
        answers.Enqueue(Restore);
        if (path is null) await offers.OfferAtStartAsync();
        else
        {
            await second.Service.OpenProject(path);
            await offers.OfferForAsync(second.Project);
        }

        // HexIDE is gone at this moment, before the next tick.
        Directory.Exists(old).Should().BeFalse();
        var run = PendingRun.Find(root, null, (_, _) => false, DateTime.UtcNow).Should().ContainSingle().Which;
        run.Read(run.Projects.Single()).Documents.Single(document => document.Name == "Module1").Content!.Text.Should().Contain("' typed");
        run.Dispose();
    }

    // The disk is full, or the restored form can't be written any more. The old backup is all there is then.
    [Vb6Format]
    [AvaloniaFact]
    public async Task Work_that_cant_be_backed_up_again_keeps_its_old_backup()
    {
        var path = WriteProject(Path.Join(dir, "P"));
        var first = await Opened(path);
        Module(first.Project, "Module1").UpdateCode("' typed\r\n");
        var old = Crash(first);

        var second = new Session();
        var recovery = Substitute.For<IRecoveryService>();
        recovery.RunFolder.Returns(Path.Join(root, "this-run"));
        recovery.BackUpNowAsync(Arg.Any<ProjectDefinition>()).Returns(false);
        var offers = Offers(second, itsOwn: recovery);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(path);
        await offers.OfferForAsync(second.Project);

        Module(second.Project, "Module1").Code.Should().Contain("' typed");
        Directory.Exists(old).Should().BeTrue();
        offers.WaitingCount.Should().Be(1, "it's still under Recover Unsaved Work on the File menu");
    }

    /// <summary>Writes a saved project of a form and two modules into <paramref name="folder"/>, and names its file.</summary>
    private static string WriteProject(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Join(folder, "Form1.frm"),
            "VERSION 5.00\r\nBegin VB.Form Form1\r\n   Caption = \"Form1\"\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        File.WriteAllText(Path.Join(folder, "Module1.bas"),
            "Attribute VB_Name = \"Module1\"\r\nPublic Sub Original()\r\nEnd Sub\r\n");
        File.WriteAllText(Path.Join(folder, "Module2.bas"),
            "Attribute VB_Name = \"Module2\"\r\nPublic Sub Untouched()\r\nEnd Sub\r\n");
        var vbp = Path.Join(folder, "Test.vbp");
        File.WriteAllText(vbp,
            "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module2.bas\r\nName=\"Test\"\r\n");
        return vbp;
    }

    /// <summary>A first session that opens <paramref name="vbp"/> and saves it again, so every file is this build's.</summary>
    private static async Task<Session> Opened(string vbp, Session? session = null)
    {
        session ??= new Session();
        await session.Service.OpenProject(vbp);
        var project = session.Project;
        foreach (var form in project.Forms)
            (await session.Service.SaveForm(form, saveAs: false)).Should().BeTrue();
        foreach (var module in project.Modules)
            (await session.Service.SaveModule(module, saveAs: false)).Should().BeTrue();
        await session.Service.SaveProject(project, saveAs: false);
        return session;
    }

    /// <summary>The first session's IDE dies with its work captured, and leaves the run's folder.</summary>
    private string Crash(Session session, int later = 0)
    {
        // A run's folder is named for its start, so a second one needs its own.
        var run = RecoveryRun.Begin(root, Environment.ProcessId, LongAgo.AddMinutes(later));
        run.Write(session.Service.CaptureUnsavedWork(), DateTime.UtcNow.AddMinutes(later));
        return run.Folder;
    }

    private static Dictionary<string, byte[]> FilesIn(string folder) => Directory
        .EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)
        .ToDictionary(f => Path.GetFileName(f)!, File.ReadAllBytes);

    private static ModuleDefinition Module(ProjectDefinition project, string name) => project.Modules.Single(m => m.Name == name);

    // What one form threw as its project was opened ended the opening, and the offer, which comes last, never came (#9238).
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Module1")]
    [InlineData("Form1")]
    public async Task A_form_that_cant_be_written_keeps_no_work_from_being_offered(string edited)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        if (edited == "Form1") first.Project.Forms.Single().UpdateCode("' typed\r\n");
        else Module(first.Project, "Module1").UpdateCode("' typed\r\n");
        Crash(first);
        File.AppendAllText(Path.Join(dir, "Form1.frm"), "' its gauge is broken\r\n");
        var second = new Session(Vb6Types.ThatThrowAt("' its gauge is broken", "the gauge is broken"));
        var offers = Offers(second, second.Bus);
        answers.Enqueue(Restore);

        await second.Service.OpenProject(vbp);

        shown.Should().ContainSingle();
        offers.WaitingCount.Should().Be(0);
        var form = second.Project.Forms.Single();
        if (edited == "Form1")
        {
            // What came back can be written, so it's unsaved work like any other, and no longer the form that can't be.
            form.Code.Should().Contain("' typed");
            form.CanSaveFaithfully.Should().BeTrue();
            second.Service.HasUnsavedChanges(form).Should().BeTrue();
            return;
        }
        Module(second.Project, "Module1").Code.Should().Contain("' typed");
        second.Service.HasUnsavedChanges(Module(second.Project, "Module1")).Should().BeTrue();
        second.Service.HasUnsavedChanges(Module(second.Project, "Module2")).Should().BeFalse();
        form.CanSaveFaithfully.Should().BeFalse();
        second.Service.HasUnsavedChanges(form).Should().BeFalse("nobody has changed it");
    }

    // One that has been changed all the same, in the Properties window, is one the backup tries to write (#9238).
    [Vb6Format]
    [AvaloniaFact]
    public async Task A_changed_form_that_cant_be_written_keeps_no_work_from_being_backed_up()
    {
        var vbp = WriteProject(dir);
        await Opened(vbp);
        var file = Path.Join(dir, "Form1.frm");
        File.AppendAllText(file, "' its gauge is broken\r\n");
        var onDisk = File.ReadAllBytes(file);
        ContributedProjects Types() => Vb6Types.ThatThrowAt("' its gauge is broken", "the gauge is broken");
        var first = new Session(Types());
        await first.Service.OpenProject(vbp);
        var changed = first.Project.Forms.Single();
        using (var designer = new FormEditViewModel(null!, first.Bus, first.Service, null!, first.Windows, Substitute.For<ISettingsService>(),
                   Substitute.For<ILocalizationService>()).Initialize(changed))
        {
            FailedSaveTests.SetCaption(designer, "Form1", "Typed", first.Bus, first.Windows, Substitute.For<ILocalizationService>());
            first.Service.HasUnsavedChanges(changed).Should().BeTrue();
            Module(first.Project, "Module1").UpdateCode("' typed\r\n");
            Crash(first);
        }
        first.Service.NotCopied.Should().Equal([(first.Project, "Form1.frm")]);
        var second = new Session(Types());
        Offers(second, second.Bus);
        string? holds = null;
        answers.Enqueue(dialog =>
        {
            holds = dialog.Items.Single().Holds;
            return Restore(dialog);
        });

        await second.Service.OpenProject(vbp);

        holds.Should().Be("Str.Dialog.Recovery.Holds: Module1");
        Module(second.Project, "Module1").Code.Should().Contain("' typed");
        second.Service.HasUnsavedChanges(Module(second.Project, "Module1")).Should().BeTrue();
        second.Service.HasUnsavedChanges(second.Project.Forms.Single()).Should().BeFalse("its file is as it was, and so is the form");
        File.ReadAllBytes(file).Should().Equal(onDisk);
    }

    // The same with the controls that couldn't be written without the two lines VB6 always writes for them (#9238).
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("MSComctlLib.StatusBar")]
    [InlineData("MSComctlLib.TabStrip")]
    [InlineData("TabDlg.SSTab")]
    public async Task Work_beside_a_form_with_a_control_that_has_no_extents_is_offered_and_the_form_saved(string type)
    {
        var vbp = WriteProject(dir);
        var form = Path.Join(dir, "Form1.frm");
        File.WriteAllText(form, File.ReadAllText(form).Replace("End\r\nAttribute",
            $"   Begin {type} Control1\r\n      Height = 375\r\n      Left = 0\r\n      Top = 2820\r\n      Width = 4680\r\n   End\r\nEnd\r\nAttribute"));
        var first = new Session();
        await first.Service.OpenProject(vbp);
        Module(first.Project, "Module1").UpdateCode("' typed\r\n");
        first.Service.HasUnsavedChanges(first.Project.Forms.Single()).Should().BeFalse();
        Crash(first);
        var second = new Session();
        Offers(second, second.Bus);
        answers.Enqueue(Restore);

        await second.Service.OpenProject(vbp);

        shown.Should().ContainSingle();
        Module(second.Project, "Module1").Code.Should().Contain("' typed");
        second.Project.Forms.Single().UpdateCode("' typed here\r\n");
        (await second.Service.SaveForm(second.Project.Forms.Single(), saveAs: false)).Should().BeTrue();
        File.ReadAllText(form).Should().Contain("' typed here").And.Contain("_ExtentX").And.Contain($"Begin {type} Control1");
    }

    // The recovered text went into a running or stopped program's module at once, and the program ran on with the code it had
    // started with (#8991).
    [Theory]
    [InlineData("its program", MessageBoxResult.Ok)]
    [InlineData("its program", MessageBoxResult.Cancel)]
    [InlineData("another project's program", null)]
    [InlineData("its program, and nothing to bring back", null)]
    public async Task A_restore_into_a_running_program_asks_as_typing_does(string running, MessageBoxResult? answer)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        var program = Substitute.For<IProjectRunnerService>();
        var second = new Session(runner: program);
        await second.Service.OpenProject(vbp);
        var module = Module(second.Project, "Module1");
        if (running.EndsWith("bring back", StringComparison.Ordinal))
            module.UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var before = module.Code;
        var runs = true;
        program.Runs(second.Project).Returns(_ => runs && running.StartsWith("its", StringComparison.Ordinal));
        var codeWhenItEnded = "";
        program.When(p => p.EndProject()).Do(_ => (runs, codeWhenItEnded) = (false, module.Code));
        var asked = 0;
        second.Windows.TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.OkCancel, MessageBoxIcon.Warning,
            Arg.Any<Avalonia.Controls.Window?>()).Returns(_ => { asked++; return answer!.Value; });
        var offers = Offers(second);
        answers.Enqueue(Restore);

        await offers.ShowPendingAsync();

        asked.Should().Be(answer is null ? 0 : 1);
        messages.Should().BeEmpty();
        if (answer == MessageBoxResult.Cancel)
        {
            module.Code.Should().Be(before);
            offers.WaitingCount.Should().Be(1, "it can still be restored");
            shown.Single().Items.Should().ContainSingle();
            program.DidNotReceive().EndProject();
            return;
        }
        module.Code.Should().Contain("Edited");
        offers.WaitingCount.Should().Be(0);
        program.Received(answer is null ? 0 : 1).EndProject();
        if (answer is not null)
            codeWhenItEnded.Should().Be(before, "the program ends before its code changes");
    }

    private static ProjectFileDocumentViewModel ProjectTab(Session session)
    {
        session.Editors.EditProjectFile(new ProjectFileSource(session.Project));
        return session.Tabs.OfType<ProjectFileDocumentViewModel>().Single();
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    [Fact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Recovery_keeps_a_scratch_backup_when_disk_cannot_be_compared()
    {
        var (first, run) = await CrashedScratch(edited: false);
        var offers = Offers(new Session());
        await using var fifo = await UnixFifo.Create(first.Project.AbsolutePath!);
        await fifo.Run(async () =>
        {
            await offers.OfferAtStartAsync();
            shown.Should().ContainSingle();
            offers.WaitingCount.Should().Be(1);
            Directory.Exists(run).Should().BeTrue();
        });
    }

    [Fact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Recovery_reports_an_unreadable_disk_file_as_changed()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        var second = new Session();
        await second.Service.OpenProject(vbp);
        var offers = Offers(second);
        await using var fifo = await UnixFifo.Create(Path.Join(dir, "Module1.bas"));
        await fifo.Run(async () =>
        {
            await offers.OfferForAsync(second.Project);
            shown.Should().ContainSingle().Which.Items.Should().ContainSingle().Which.ChangedOnDisk
                .Should().Be("Str.Dialog.Recovery.ChangedOnDisk: Module1");
            offers.WaitingCount.Should().Be(1);
        });
    }

    // A power cut can leave the project file empty. It isn't opened, so there's nowhere to put the work, and the backup has to
    // stay until the file is mended (#8508).
    [AvaloniaFact]
    public async Task Work_in_a_project_whose_file_is_damaged_waits_until_the_file_is_mended()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var run = Crash(first);
        var whole = File.ReadAllBytes(vbp);
        File.WriteAllText(vbp, "");
        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);

        await offers.ShowPendingAsync();

        second.Loaded.Should().BeEmpty();
        messages.Should().ContainSingle().Which.Should().StartWith("Str.Dialog.Recovery.Failed");
        offers.WaitingCount.Should().Be(1);
        Directory.Exists(run).Should().BeTrue();
        File.ReadAllBytes(vbp).Should().BeEmpty();

        File.WriteAllBytes(vbp, whole);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        Module(second.Project, "Module1").Code.Should().Contain("Edited");
        offers.WaitingCount.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task Project_file_typing_is_captured_separately_and_round_trips()
    {
        var first = await Opened(WriteProject(dir));
        var tab = ProjectTab(first);
        first.Service.CaptureUnsavedWork().Should().BeEmpty("a clean tab is not captured");
        tab.Document.Text += "Title=\"Pending\"\r\n";
        var capture = first.Service.CaptureUnsavedWork().Single();
        capture.ProjectFile.Should().BeNull("typed text is not rendered model settings");
        capture.ProjectFileEdit.Should().Be(new UnsavedFile("Test.vbp", tab.Document.Text));
        var fingerprint = RecoveryRun.Fingerprint([capture]);
        RecoveryRun.Fingerprint([capture with { ProjectFileEdit = capture.ProjectFileEdit! with { Text = "later" } }])
            .Should().NotBe(fingerprint);
        first.Project.Name = "Model settings";
        var run = Crash(first);
        using var pending = PendingRun.Find(root, null, (_, _) => false, DateTime.UtcNow).Single();
        var read = pending.Read(pending.Projects.Single());
        read.ProjectFileEdit.Should().Be(capture.ProjectFileEdit);
        read.ProjectFile!.Text.Should().Contain("Model settings").And.NotContain("Pending");
        RecoveryRun.Read(run)!.Projects.Single().ProjectFileEdit.Should().NotBeNull();
        first.Project.Name = "Test";
        tab.Document.UndoStack.Undo();
        first.Service.CaptureUnsavedWork().Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Project_file_recovery_opens_a_modified_tab_without_applying_settings_or_writing(bool inGroup)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var tab = ProjectTab(first);
        tab.Document.Text = tab.Document.Text.Replace("Name=\"Test\"", "Name=\"Pending\"");
        Crash(first);
        File.AppendAllText(vbp, "Title=\"Changed outside\"\r\n");
        var bytes = File.ReadAllBytes(vbp);
        var second = new Session(realManager: true);
        var offers = Offers(second);
        var openPath = vbp;
        if (inGroup)
        {
            File.WriteAllText(Path.Join(dir, "Other.vbp"), "Type=Exe\r\nName=\"Other\"\r\n");
            openPath = Path.Join(dir, "Named.vbg");
            File.WriteAllText(openPath, "VBGROUP 5.0\r\nProject=Other.vbp\r\nProject=Test.vbp\r\nStartupProject=Test.vbp\r\n");
        }
        await second.Service.OpenProject(openPath);
        var project = second.Manager.LoadedProjects.Single(p => p.AbsolutePath == vbp);
        var group = second.Manager.CurrentGroup;
        var order = second.Manager.LoadedProjects.ToArray();
        var startup = second.Manager.StartupProject;
        var files = FilesIn(dir);
        string? warning = null;
        answers.Enqueue(dialog =>
        {
            warning = dialog.Items.Single().ChangedOnDisk;
            return Restore(dialog);
        });
        await offers.OfferForAsync(project);
        second.Manager.CurrentGroup.Should().BeSameAs(group);
        second.Manager.LoadedProjects.Should().Equal(order);
        second.Manager.StartupProject.Should().BeSameAs(startup);
        if (inGroup)
        {
            group!.Name.Should().Be("Named");
            group.AbsolutePath.Should().Be(openPath, "the group remains saved");
            second.Manager.LoadedProjects.Select(p => p.Name).Should().Equal("Other", "Test");
        }
        FilesIn(dir).Should().BeEquivalentTo(files);
        shown.Should().ContainSingle();
        warning.Should().Be("Str.Dialog.Recovery.ChangedOnDisk: Test.vbp");
        var restored = second.Tabs.OfType<ProjectFileDocumentViewModel>().Single();
        restored.Document.Text.Should().Be(tab.Document.Text);
        restored.IsModified.Should().BeTrue();
        project.Name.Should().Be("Test");
        File.ReadAllBytes(vbp).Should().Equal(bytes);
    }

    // A project that carries docs/notes.md, whose bytes UTF-8 can't read, so its editor reads and writes Latin-1.
    private static string WriteCarrying(string folder)
    {
        var vbp = WriteProject(folder);
        Directory.CreateDirectory(Path.Join(folder, "docs"));
        File.WriteAllBytes(Path.Join(folder, "docs", "notes.md"), Encoding.Latin1.GetBytes("caf\u00e9\n"));
        File.AppendAllText(vbp, "RelatedDoc=docs\\notes.md\r\n");
        return vbp;
    }

    private static RelatedDocumentEditorViewModel Notes(Session session)
    {
        session.Editors.EditRelatedDocument(session.Project.RelatedDocuments.Single());
        return session.Tabs.OfType<RelatedDocumentEditorViewModel>().Single();
    }

    // #8296.
    [AvaloniaFact]
    public async Task Typing_in_a_carried_file_is_captured_and_round_trips()
    {
        var first = await Opened(WriteCarrying(dir));
        var tab = Notes(first);
        first.Service.CaptureUnsavedWork().Should().BeEmpty("nothing is unsaved");

        tab.Document.Insert(0, "Draft: ");

        var capture = first.Service.CaptureUnsavedWork().Single();
        var text = capture.CarriedFiles!.Single();
        text.Path.Should().Be(Path.Join(dir, "docs", "notes.md"));
        text.Content.Should().Be(new UnsavedFile("notes.md", "Draft: caf\u00e9\n"));
        capture.Documents.Should().OnlyContain(document => document.Content == null);
        RecoveryRun.Fingerprint([capture with { CarriedFiles = [text with { Content = text.Content with { Text = "later" } }] }])
            .Should().NotBe(RecoveryRun.Fingerprint([capture]));
        Crash(first);
        using var pending = PendingRun.Find(root, null, (_, _) => false, DateTime.UtcNow).Single();
        pending.Read(pending.Projects.Single()).CarriedFiles.Should().Equal(text);

        await tab.SaveAsync();
        first.Service.CaptureUnsavedWork().Should().BeEmpty("it's saved");
        tab.Dispose();
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_carried_files_typing_comes_back_unsaved_in_its_editor(bool changedSince, bool moved)
    {
        var home = Path.Join(dir, "home");
        var first = await Opened(WriteCarrying(home));
        var typed = Notes(first);
        typed.Document.Insert(0, "Draft: ");
        Crash(first);
        typed.Dispose();
        if (moved)
        {
            Directory.Move(home, Path.Join(dir, "away"));
            home = Path.Join(dir, "away");
        }
        var file = Path.Join(home, "docs", "notes.md");
        if (changedSince)
            File.AppendAllText(file, "more\n");
        var bytes = File.ReadAllBytes(file);
        var second = new Session();
        await second.Service.OpenProject(Path.Join(home, "Test.vbp"));
        string? warning = null;
        answers.Enqueue(dialog =>
        {
            warning = dialog.Items.Single().ChangedOnDisk;
            dialog.Items.Single().Holds.Should().Be("Str.Dialog.Recovery.Holds: notes.md");
            return Restore(dialog);
        });

        var offers = Offers(second);
        await offers.OfferForAsync(second.Project);

        shown.Should().ContainSingle();
        warning.Should().Be(changedSince ? "Str.Dialog.Recovery.ChangedOnDisk: notes.md" : null);
        var tab = second.Tabs.OfType<RelatedDocumentEditorViewModel>().Single();
        tab.Document.Text.Should().Be("Draft: caf\u00e9\n");
        tab.IsModified.Should().BeTrue();
        File.ReadAllBytes(file).Should().Equal(bytes, "only a save writes it");
        offers.WaitingCount.Should().Be(0);

        var asked = Conflicts(second, keep: true);
        await tab.SaveAsync();
        asked.Should().HaveCount(changedSince ? 1 : 0, "a change made after the crash isn't written over without a question");
        File.ReadAllBytes(file).Should().Equal(Encoding.Latin1.GetBytes("Draft: caf\u00e9\n"));
        tab.Dispose();
    }

    // Answers the question a changed file brings, and says which files it was about.
    private static List<string> Conflicts(Session session, bool keep)
    {
        var asked = new List<string>();
        session.Windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            asked.AddRange(question.Files.Select(file => file.Name));
            if (keep) question.KeepAll();
            return Task.FromResult(keep);
        });
        return asked;
    }

    // The version it was typed over goes from one backup to the next, so a second crash doesn't lose the question.
    [AvaloniaFact]
    public async Task A_carried_file_changed_after_the_crash_is_asked_about_after_a_second_crash_too()
    {
        var vbp = WriteCarrying(dir);
        var file = Path.Join(dir, "docs", "notes.md");
        var first = await Opened(vbp);
        var typed = Notes(first);
        typed.Document.Insert(0, "Draft: ");
        var run = Crash(first);
        typed.Dispose();
        File.AppendAllText(file, "theirs\n");
        var theirs = File.ReadAllBytes(file);
        var second = new Session();
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        await Offers(second).OfferForAsync(second.Project);
        Crash(second, later: 1);
        second.Tabs.OfType<RelatedDocumentEditorViewModel>().Single().Dispose();
        Directory.Exists(run).Should().BeFalse("it was restored");
        var third = new Session();
        await third.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        await Offers(third).OfferForAsync(third.Project);
        var tab = third.Tabs.OfType<RelatedDocumentEditorViewModel>().Single();
        tab.Document.Text.Should().StartWith("Draft: ");

        var asked = Conflicts(third, keep: false);
        await tab.SaveAsync();

        asked.Should().ContainSingle();
        File.ReadAllBytes(file).Should().Equal(theirs, "nothing was chosen");
        tab.IsModified.Should().BeTrue();
        tab.Dispose();
    }

    [AvaloniaFact]
    public async Task A_carried_files_backup_without_a_version_counts_as_typed_over_the_file_as_it_is()
    {
        var vbp = WriteCarrying(dir);
        var file = Path.Join(dir, "docs", "notes.md");
        var first = await Opened(vbp);
        var typed = Notes(first);
        typed.Document.Insert(0, "Draft: ");
        var recordPath = Path.Join(Crash(first), "run.json");
        typed.Dispose();
        var json = JsonNode.Parse(File.ReadAllText(recordPath))!;
        json["projects"]![0]!["carriedFiles"]![0]!.AsObject().Remove("diskHash").Should().BeTrue();
        File.WriteAllText(recordPath, json.ToJsonString());
        File.AppendAllText(file, "theirs\n");
        var second = new Session();
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        await Offers(second).OfferForAsync(second.Project);
        var tab = second.Tabs.OfType<RelatedDocumentEditorViewModel>().Single();
        var asked = Conflicts(second, keep: true);

        await tab.SaveAsync();

        asked.Should().BeEmpty();
        File.ReadAllBytes(file).Should().Equal(Encoding.Latin1.GetBytes("Draft: caf\u00e9\n"));

        File.AppendAllText(file, "later\n");
        tab.Document.Insert(0, "More: ");
        await tab.SaveAsync();
        asked.Should().ContainSingle("from then on a change is seen as usual");
        tab.Dispose();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_carried_files_backup_goes_when_the_file_says_it_and_stays_when_there_is_nowhere_for_it(bool saved)
    {
        var vbp = WriteCarrying(dir);
        var first = await Opened(vbp);
        var typed = Notes(first);
        typed.Document.Insert(0, "Draft: ");
        Crash(first);
        if (saved)
            await typed.SaveAsync();
        else
            File.WriteAllLines(vbp, File.ReadAllLines(vbp).Where(line => !line.StartsWith("RelatedDoc=", StringComparison.Ordinal)));
        typed.Dispose();
        var second = new Session();
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);

        var offers = Offers(second);
        await offers.OfferForAsync(second.Project);

        shown.Should().HaveCount(saved ? 0 : 1);
        offers.WaitingCount.Should().Be(saved ? 0 : 1);
        messages.Should().HaveCount(saved ? 0 : 1);
        second.Tabs.Should().BeEmpty();
    }

    // Add File, some typing, and a crash before the project was saved: its file on disk doesn't name the added one (#9020).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Typing_in_a_file_added_since_the_last_save_comes_back_with_the_file(bool moved)
    {
        var home = Path.Join(dir, "home");
        await CrashWithAnAddedFile(WriteProject(home));
        if (moved)
        {
            Directory.Move(home, Path.Join(dir, "away"));
            home = Path.Join(dir, "away");
        }
        var vbp = Path.Join(home, "Test.vbp");
        var second = new Session();
        await second.Service.OpenProject(vbp);
        second.Project.RelatedDocuments.Should().BeEmpty();
        answers.Enqueue(Restore);

        var offers = Offers(second);
        await offers.OfferForAsync(second.Project);

        messages.Should().BeEmpty();
        offers.WaitingCount.Should().Be(0);
        var added = second.Project.RelatedDocuments.Should().ContainSingle().Subject;
        (added.Name, added.AbsolutePath).Should().Be(("todo.txt", Path.Join(home, "todo.txt")));
        var tab = second.Tabs.OfType<RelatedDocumentEditorViewModel>().Single();
        (tab.RelatedDocument, tab.Document.Text, tab.IsModified).Should().Be((added, "Draft: first\n", true));
        File.ReadAllText(Path.Join(home, "todo.txt")).Should().Be("first\n", "only a save writes it");

        await second.Service.SaveProject(second.Project, saveAs: false);
        File.ReadAllLines(vbp).Should().ContainSingle(line => line == "RelatedDoc=todo.txt");
        tab.Dispose();
    }

    [AvaloniaTheory]
    [InlineData("the project file was changed since")]
    [InlineData("the file is gone")]
    [InlineData("the list of files is an add-in's to change")]
    public async Task A_file_added_since_the_last_save_stays_out_where(string because)
    {
        var vbp = WriteProject(dir);
        await CrashWithAnAddedFile(vbp);
        var added = Path.Join(dir, "todo.txt");
        if (because == "the project file was changed since")
            File.AppendAllText(vbp, "Title=\"Theirs\"\r\n");
        else if (because == "the file is gone")
            File.Delete(added);
        var second = new Session();
        await second.Service.OpenProject(vbp);
        if (because == "the list of files is an add-in's to change")
            second.Project.Offers = second.Project.Offers with { ChangesMembership = false };
        answers.Enqueue(Restore);

        var offers = Offers(second);
        await offers.OfferForAsync(second.Project);

        second.Project.RelatedDocuments.Should().BeEmpty();
        second.Tabs.Should().BeEmpty();
        messages.Should().Equal("Str.Dialog.Recovery.Failed: todo.txt");
        offers.WaitingCount.Should().Be(1, "the backup is the only place that has the typing");
    }

    [AvaloniaFact(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(CanLinkAway))]
    public async Task A_file_added_since_the_last_save_that_leads_off_this_computer_by_now_is_not_asked_about()
    {
        var vbp = WriteProject(dir);
        await CrashWithAnAddedFile(vbp);
        var away = LinkAway(dir, "todo.txt");
        var second = new Session();
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        using var reads = new AskedPaths(away);

        var offers = Offers(second);
        await offers.OfferForAsync(second.Project);

        reads.Asked.Should().NotContain(Path.Join(dir, "todo.txt"));
        second.Project.RelatedDocuments.Should().BeEmpty();
        messages.Should().Equal("Str.Dialog.Recovery.Failed: todo.txt");
        offers.WaitingCount.Should().Be(1);
    }

    // Taken out as a module and added again as a file of its own. The project file still has the module.
    [AvaloniaFact]
    public async Task A_file_the_project_still_lists_as_a_module_isnt_added_beside_it()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var module = first.Project.Modules.First();
        var file = module.AbsolutePath!;
        first.Project.DeleteModule(module);
        await first.Service.AddExistingRelatedDocument(first.Project, file);
        var typed = Notes(first);
        typed.Document.Insert(0, "' Draft\r\n");
        Crash(first);
        typed.Dispose();
        var second = new Session();
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);

        var offers = Offers(second);
        await offers.OfferForAsync(second.Project);

        second.Project.RelatedDocuments.Should().BeEmpty();
        second.Project.Modules.Count(member => member.AbsolutePath == file).Should().Be(1);
        offers.WaitingCount.Should().Be(1);
    }

    private async Task CrashWithAnAddedFile(string vbp)
    {
        var added = Path.Join(Path.GetDirectoryName(vbp), "todo.txt");
        File.WriteAllText(added, "first\n");
        var first = await Opened(vbp);
        await first.Service.AddExistingRelatedDocument(first.Project, added);
        var typed = Notes(first);
        typed.Document.Insert(0, "Draft: ");
        Crash(first);
        typed.Dispose();
    }

    // What was typed since the project was opened has no other copy, and the backup has one (#8722).
    [AvaloniaFact]
    public async Task A_carried_file_with_other_unsaved_typing_keeps_that_and_the_backup_stays()
    {
        var vbp = WriteCarrying(dir);
        var first = await Opened(vbp);
        var typed = Notes(first);
        typed.Document.Insert(0, "Draft: ");
        Crash(first);
        typed.Dispose();
        var second = new Session();
        await second.Service.OpenProject(vbp);
        var tab = Notes(second);
        tab.Document.Insert(0, "Newer: ");
        answers.Enqueue(Restore);

        var offers = Offers(second);
        await offers.OfferForAsync(second.Project);

        tab.Document.Text.Should().Be("Newer: caf\u00e9\n");
        offers.WaitingCount.Should().Be(1);
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: notes.md");
        // The stand-in for the tabs doesn't find the one that's open, so the restore opened another.
        foreach (var open in second.Tabs.OfType<RelatedDocumentEditorViewModel>()) open.Dispose();
    }

    // --- Why a file was left out (#8728) ---

    [Fact]
    public async Task One_message_tells_unsaved_changes_from_a_file_that_couldn_t_be_read()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        var added = Path.Join(dir, "Form3.frm");
        File.WriteAllText(added, File.ReadAllText(Path.Join(dir, "Form1.frm")).Replace("Form1", "Form3"));
        (await first.Service.AddExistingForm(first.Project, added)).Document!.UpdateCode("Attribute VB_Name = \"Form3\"\r\nPublic Sub After()\r\nEnd Sub\r\n");
        Edit(first, "FromBefore");
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        Edit(second, "TypedNow");
        answers.Enqueue(Restore);
        using (new FileStream(added, FileMode.Open, FileAccess.Read, FileShare.None))
            await offers.OfferForAsync(second.Project);
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Module1.bas\n\nStr.Dialog.Recovery.Failed: Form3.frm");

        // What the first half says to do.
        messages.Clear();
        await second.Service.SaveModule(Module(second.Project, "Module1"), saveAs: false);
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();
        CodeOf(second).Should().Contain("FromBefore");
        messages.Should().BeEmpty();
        offers.WaitingCount.Should().Be(0);
    }

    // --- Two backups of one project are told apart (#8734) ---

    [Fact]
    public async Task The_offer_names_what_each_backup_holds()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        Edit(first, "FromBefore");
        Crash(first);
        var other = new Session();
        await other.Service.OpenProject(vbp);
        other.Project.Forms.Single(form => form.Name == "Form2").UpdateCode("Attribute VB_Name = \"Form2\"\r\nPublic Sub Other()\r\nEnd Sub\r\n");
        Module(other.Project, "Module2").UpdateCode("Public Sub Other()\r\nEnd Sub\r\n");
        Crash(other, later: 1);

        var third = new Session();
        var offers = Offers(third);
        await third.Service.OpenProject(vbp);
        answers.Enqueue(dialog =>
        {
            dialog.Items.Select(item => item.Holds).Should().BeEquivalentTo(
                "Str.Dialog.Recovery.Holds: Module1", "Str.Dialog.Recovery.Holds: Form2, Module2");
            dialog.Items.Should().OnlyContain(item => item.AccessibleName.Contains(item.Holds!));
            // Two that died together hold the same names, and then only the time is left.
            dialog.Items.Should().OnlyContain(item => System.Text.RegularExpressions.Regex.IsMatch(item.BackedUp, @"\d\d:\d\d:\d\d$"));
            return Later(dialog);
        });
        await offers.OfferForAsync(third.Project);
        shown.Should().ContainSingle();
    }

    [Fact]
    public async Task The_offer_names_eight_of_many_and_counts_the_rest()
    {
        var first = new Session();
        await first.Service.OpenProject(WriteProject(dir));
        for (var i = 1; i <= 12; i++)
        {
            var module = new ModuleDefinition(first.Project, "Added" + i, ModuleKind.StandardModule);
            first.Project.AddModule(module);
            module.UpdateCode("Public Sub Typed()\r\nEnd Sub\r\n");
        }
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(Path.Join(dir, "Test.vbp"));
        answers.Enqueue(dialog =>
        {
            dialog.Items.Single().Holds.Should().StartWith("Str.Dialog.Recovery.Holds: Added1, Added2, ")
                .And.EndWith("Added8, Str.Dialog.SaveOutside.More: 4").And.NotContain("Added9");
            return Later(dialog);
        });
        await offers.OfferForAsync(second.Project);
        shown.Should().ContainSingle();
    }

    // --- The program starts with the form it started with (#8864) ---

    [Theory]
    [InlineData("renamed, and a form added")]
    [InlineData("renamed, and another one has its name")]
    [InlineData("another one chosen")]
    public async Task The_startup_form_is_the_one_from_before_the_crash(string how)
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        var (one, two) = (first.Project.Forms.Single(form => form.Name == "Form1"), first.Project.Forms.Single(form => form.Name == "Form2"));
        first.Project.StartupForm.Should().BeSameAs(two);
        if (how == "another one chosen")
        {
            first.Project.StartupForm = one;
            Edit(first, "FromBefore");
        }
        else
        {
            RenameForm(two, "Tools");
            await first.Service.SaveForm(two, saveAs: false);
            if (how == "renamed, and a form added")
                first.Project.AddForm(new FormDefinition(first.Project, FormComponentClass.Instance, "Added"));
            else
                RenameForm(one, "Form2");
        }
        var starts = first.Project.StartupForm!.Name;
        Crash(first);

        var second = await Reopened(vbp);

        second.Project.StartupForm!.Name.Should().Be(starts);
        Path.GetFileName(second.Project.StartupForm.AbsolutePath).Should().Be(how == "another one chosen" ? "Form1.frm" : "Form2.frm");
        messages.Should().BeEmpty();
    }

    [Fact]
    public async Task Sub_Main_chosen_before_the_crash_comes_back_too()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        first.Project.StartsAtSubMain = true;
        Edit(first, "FromBefore");
        Crash(first);

        var second = await Reopened(vbp);

        second.Project.StartsAtSubMain.Should().BeTrue();
        second.Project.StartupForm.Should().BeNull();
    }

    [Fact]
    public async Task A_form_chosen_in_place_of_Sub_Main_comes_back_too()
    {
        var vbp = WriteTwoForms(dir);
        File.WriteAllText(vbp, File.ReadAllText(vbp).Replace("Startup=\"Form2\"", "Startup=\"Sub Main\""));
        var first = await Opened(vbp);
        first.Project.StartsAtSubMain.Should().BeTrue();
        first.Project.StartupForm = first.Project.Forms.Single(form => form.Name == "Form2");
        Edit(first, "FromBefore");
        Crash(first);

        var second = await Reopened(vbp);

        second.Project.StartupForm!.Name.Should().Be("Form2");
        second.Project.StartsAtSubMain.Should().BeFalse();
    }

    // The file names no startup, and nobody chose one.
    [Fact]
    public async Task Sub_Main_that_nobody_chose_isn_t_written_down()
    {
        var vbp = WriteProject(dir);
        File.WriteAllText(vbp, "Type=Exe\r\nModule=Module1; Module1.bas\r\nName=\"Test\"\r\n");
        const string code = "Attribute VB_Name = \"Module1\"\r\nPublic Sub Main()\r\nEnd Sub\r\n";
        File.WriteAllText(Path.Join(dir, "Module1.bas"), code);
        var first = await Opened(vbp);
        first.Project.SubMainIsImplied.Should().BeTrue();
        Module(first.Project, "Module1").UpdateCode(code + "Public Sub FromBefore()\r\nEnd Sub\r\n");

        first.Service.CaptureUnsavedWork().Single().Startup.Should().BeNull();
        Crash(first);
        var second = await Reopened(vbp);

        CodeOf(second).Should().Contain("FromBefore");
        second.Project.SubMainIsImplied.Should().BeTrue();
    }

    [Fact]
    public async Task A_startup_form_somebody_chose_after_the_crash_stays()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        Edit(first, "FromBefore");
        Crash(first);
        File.WriteAllText(vbp, File.ReadAllText(vbp).Replace("Startup=\"Form2\"", "Startup=\"Form1\""));

        var second = await Reopened(vbp);

        CodeOf(second).Should().Contain("FromBefore");
        second.Project.StartupForm!.Name.Should().Be("Form1");
    }

    [Fact]
    public async Task The_backup_says_which_form_starts()
    {
        var first = await Opened(WriteTwoForms(dir));
        Edit(first, "FromBefore");
        var run = Crash(first);

        RecoveryRun.Read(run)!.Projects.Single().Startup.Should().Be("Form2");
        var capture = first.Service.CaptureUnsavedWork().Single();
        RecoveryRun.Fingerprint([capture with { Startup = "Form1" }]).Should().NotBe(RecoveryRun.Fingerprint([capture]));
    }

    // --- Text of the project file's own tab, and a project file that somebody changed after the crash (#8868) ---

    [AvaloniaTheory]
    [InlineData("Cancel", false)]
    [InlineData("Reload", false)]
    [InlineData("Keep", false)]
    [InlineData("Cancel", true)]
    public async Task Saving_restored_project_file_text_asks_before_it_goes_over_a_change(string answer, bool crashesAgain)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        ProjectTab(first).Document.Text += "Title=\"Mine\"\r\n";
        Crash(first);
        File.AppendAllText(vbp, "Description=\"Theirs\"\r\n");
        var theirs = File.ReadAllText(vbp);

        var second = await RestoredTab(vbp);
        if (crashesAgain)
        {
            Crash(second, later: 1);
            second = await RestoredTab(vbp);
        }
        var tab = second.Tabs.OfType<ProjectFileDocumentViewModel>().Single();
        tab.Document.Text.Should().Contain("Mine").And.NotContain("Theirs");
        var asked = AskedAt(second, conflict =>
        {
            if (answer == "Reload") conflict.ReloadAll();
            else if (answer == "Keep") conflict.KeepAll();
            else conflict.Cancel();
        });
        var save = tab.SaveAsync;
        if (answer == "Cancel")
            await save.Should().ThrowAsync<OperationCanceledException>();
        else
            await save();

        asked.Should().Equal("Test.vbp");
        if (answer == "Keep")
        {
            File.ReadAllText(vbp).Should().Contain("Mine").And.NotContain("Theirs");
            tab.Document.Text += "HelpContextID=\"0\"\r\n";
            await tab.SaveAsync();
            asked.Should().ContainSingle("from then on it's this session's own file");
            return;
        }
        File.ReadAllText(vbp).Should().Be(theirs);
        tab.Document.Text.Contains("Mine").Should().Be(answer == "Cancel");
        tab.IsModified.Should().Be(answer == "Cancel");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Saving_restored_project_file_text_asks_nothing_where_the_file_is_as_it_was(bool changedAndPutBack)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        ProjectTab(first).Document.Text += "Title=\"Mine\"\r\n";
        Crash(first);
        var before = File.ReadAllBytes(vbp);
        if (changedAndPutBack)
            File.AppendAllText(vbp, "Description=\"Theirs\"\r\n");
        var second = await RestoredTab(vbp);
        File.WriteAllBytes(vbp, before);
        var asked = AskedAt(second, conflict => conflict.Cancel());

        await second.Tabs.OfType<ProjectFileDocumentViewModel>().Single().SaveAsync();

        asked.Should().BeEmpty();
        File.ReadAllText(vbp).Should().Contain("Mine");
    }

    // The tab opened the changed file, though the project is still the one from before.
    [AvaloniaFact]
    public async Task The_backup_keeps_the_version_the_tab_was_opened_from()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        File.AppendAllText(vbp, "Description=\"Theirs\"\r\n");
        var tab = ProjectTab(first);
        tab.Document.Text += "Title=\"Mine\"\r\n";
        var run = Crash(first);

        var record = RecoveryRun.Read(run)!.Projects.Single();
        record.ProjectFileEditBase.Should().Be(FileHasher.Hash(File.ReadAllBytes(vbp))).And.NotBe(record.ProjectFileHash);
        var capture = first.Service.CaptureUnsavedWork().Single();
        RecoveryRun.Fingerprint([capture with { ProjectFileEditBase = "another" }]).Should().NotBe(RecoveryRun.Fingerprint([capture]));

        var second = await RestoredTab(vbp);
        shown[^1].Should().NotBeNull();
        var asked = AskedAt(second, conflict => conflict.Cancel());
        await second.Tabs.OfType<ProjectFileDocumentViewModel>().Single().SaveAsync();
        asked.Should().BeEmpty("nobody changed it after the tab was opened");
        File.ReadAllText(vbp).Should().Contain("Mine").And.Contain("Theirs");
    }

    // A real manager: saving this text opens the project again.
    private async Task<Session> RestoredTab(string vbp)
    {
        var session = new Session(realManager: true);
        var offers = Offers(session);
        await session.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        await offers.OfferForAsync(session.Manager.LoadedProjects.Single());
        messages.Should().BeEmpty();
        return session;
    }

    [AvaloniaFact]
    public async Task Project_file_backup_equal_to_disk_is_not_offered()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var tab = ProjectTab(first);
        tab.Document.Text += "Title=\"Pending\"\r\n";
        var run = Crash(first);
        RecoveryRun.Read(run)!.Projects.Should().ContainSingle();
        File.WriteAllBytes(vbp, Vb6TextFile.Encode(tab.Document.Text, first.Project.TextEncoding));
        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);
        shown.Should().BeEmpty();
        second.Tabs.Should().BeEmpty();
        Directory.Exists(run).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_record_without_project_file_edit_still_restores_documents()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        ProjectTab(first).Document.Text += "Title=\"Pending\"\r\n";
        Module(first.Project, "Module1").UpdateCode("' recovered\r\n");
        var run = Crash(first);
        var recordPath = Path.Join(run, "run.json");
        var json = JsonNode.Parse(File.ReadAllText(recordPath))!;
        json["projects"]![0]!.AsObject().Remove("projectFileEdit").Should().BeTrue();
        File.WriteAllText(recordPath, json.ToJsonString());
        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);
        Module(second.Project, "Module1").Code.Should().Contain("' recovered");
        second.Tabs.Should().BeEmpty();
    }

    [Fact]
    public async Task A_saved_project_s_work_is_offered_as_it_opens_and_comes_back_unsaved()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        first.Project.Forms[0].Components[0].SetProperty(VBProperties.CaptionProperty, "Edited caption");
        var run = Crash(first);
        var onDisk = FilesIn(dir);

        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);

        shown.Should().ContainSingle();
        Module(second.Project, "Module1").Code.Should().Contain("Public Sub Edited()");
        second.Project.Forms[0].Components[0].GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("Edited caption");
        FilesIn(dir).Should().BeEquivalentTo(onDisk, "a restore puts the work in the IDE, and only a save writes it");
        second.Service.CaptureUnsavedWork().Single().Documents.Where(d => d.Content is not null).Select(d => d.Name)
            .Should().BeEquivalentTo(["Form1", "Module1"], "restored work reads as edited, so the next save writes it");
        Directory.Exists(run).Should().BeFalse("nothing in the run is left to offer");
        offers.WaitingCount.Should().Be(0);
    }

    [Fact]
    public async Task A_backup_its_files_already_hold_is_not_offered_and_goes()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var run = Crash(first);
        await first.Service.SaveProject(first.Project, saveAs: false);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);

        shown.Should().BeEmpty("restoring it would change nothing, as after a tick that landed inside a load");
        Directory.Exists(run).Should().BeFalse();
        offers.WaitingCount.Should().Be(0);
    }

    [Fact]
    public async Task Only_the_documents_whose_files_differ_from_their_backup_come_back_unsaved()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Module(first.Project, "Module2").UpdateCode("Public Sub AlsoEdited()\r\nEnd Sub\r\n");
        Crash(first);
        await first.Service.SaveModule(Module(first.Project, "Module2"), saveAs: false);

        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);

        shown.Should().ContainSingle();
        second.Service.CaptureUnsavedWork().Single().Documents.Where(d => d.Content is not null).Select(d => d.Name)
            .Should().Equal(["Module1"], "Module2's file already holds its backup");
    }

    [Fact]
    public async Task A_document_the_project_no_longer_holds_is_added_back()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var added = new ModuleDefinition(first.Project, "Module3", ModuleKind.StandardModule);
        added.UpdateCode("Public Sub NeverSaved()\r\nEnd Sub\r\n");
        first.Project.AddModule(added);
        File.WriteAllText(Path.Join(dir, "Module9.bas"), "Attribute VB_Name = \"Module9\"\r\nPublic Sub OnDisk()\r\nEnd Sub\r\n");
        await first.Service.AddExistingModule(first.Project, Path.Join(dir, "Module9.bas"), ModuleKind.StandardModule);
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);

        var module3 = Module(second.Project, "Module3");
        module3.AbsolutePath.Should().BeNull("it never had a file");
        module3.Code.Should().Contain("Public Sub NeverSaved()");
        Module(second.Project, "Module9").AbsolutePath.Should().Be(Path.Join(dir, "Module9.bas"),
            "a file added since the last save is added back from where it is");
    }

    /// <summary>A second session opens <paramref name="vbp"/> and restores what the first left.</summary>
    private async Task<Session> Reopened(string vbp)
    {
        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);
        shown.Should().ContainSingle();
        return second;
    }

    private static void Rename(ModuleDefinition module, string name) => module.Name = name;

    private static IEnumerable<(string Name, string? File)> Members(Session session) =>
        session.Project.Forms.Select(f => (f.Name, File: Path.GetFileName(f.AbsolutePath)))
            .Concat(session.Project.Modules.Select(m => (m.Name, File: Path.GetFileName(m.AbsolutePath))));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_renamed_module_comes_back_as_one_module_with_its_file(bool moved)
    {
        var folder = Path.Join(dir, "A");
        var vbp = WriteProject(folder);
        var first = await Opened(vbp);
        var module = Module(first.Project, "Module1");
        module.UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Rename(module, "Tools");
        Crash(first);
        if (moved)
        {
            Directory.Move(folder, Path.Join(dir, "B"));
            vbp = Path.Join(dir, "B", "Test.vbp");
        }

        var second = await Reopened(vbp);

        Members(second).Should().BeEquivalentTo(new (string, string?)[] { ("Form1", "Form1.frm"), ("Tools", "Module1.bas"), ("Module2", "Module2.bas") });
        Module(second.Project, "Tools").Code.Should().Contain("Public Sub Edited()");
        messages.Should().BeEmpty();
        (await second.Service.SaveModule(Module(second.Project, "Tools"), saveAs: false)).Should().BeTrue();
        await second.Service.SaveProject(second.Project, saveAs: false);
        var saved = Path.GetDirectoryName(vbp)!;
        File.ReadAllText(Path.Join(saved, "Module1.bas")).Should().Contain("VB_Name = \"Tools\"").And.Contain("Edited");
        File.ReadAllLines(vbp).Where(line => line.StartsWith("Module=", StringComparison.Ordinal))
            .Should().Equal("Module=Tools; Module1.bas", "Module=Module2; Module2.bas");
        FilesIn(saved).Keys.Should().BeEquivalentTo("Form1.frm", "Module1.bas", "Module2.bas", "Test.vbp");
    }

    [Fact]
    public async Task A_renamed_form_comes_back_as_one_form_with_its_file()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var form = first.Project.Forms[0];
        form.Components[0].SetProperty(VBProperties.NameProperty, "frmMain");
        form.UpdateCode(form.Code.Replace("Form1", "frmMain"));
        form.NotifyRootPropertiesChanged();
        Crash(first);

        var second = await Reopened(vbp);

        Members(second).Should().BeEquivalentTo(new (string, string?)[] { ("frmMain", "Form1.frm"), ("Module1", "Module1.bas"), ("Module2", "Module2.bas") });
        messages.Should().BeEmpty();
    }

    // A restore gives back a UserControl's new name, and none of the project's settings (#9259).
    [Theory]
    [InlineData("project", "Test.Dial"), InlineData("project, to a library's name", "Test.Dial"), InlineData("control", "Test.Knob")]
    public async Task A_form_comes_back_with_the_names_that_its_control_has_then(string renamed, string type)
    {
        var vbp = WriteProject(dir);
        File.WriteAllText(Path.Join(dir, "Dial.ctl"), "VERSION 5.00\r\nBegin VB.UserControl Dial \r\n   ClientHeight    =   1500\r\n"
            + "   ClientWidth     =   3000\r\nEnd\r\nAttribute VB_Name = \"Dial\"\r\n");
        File.WriteAllText(Path.Join(dir, "Form1.frm"), "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption = \"Form1\"\r\n   Begin Test.Dial Dial1 \r\n"
            + "      Height          =   1500\r\n      Left            =   120\r\n      Top             =   120\r\n      Width           =   3000\r\n"
            + "   End\r\n   Begin VB.CommandButton Command1 \r\n      Caption         =   \"Go\"\r\n      Height          =   375\r\n      Left            =   120\r\n"
            + "      Top             =   1800\r\n      Width           =   1200\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        File.WriteAllText(vbp, File.ReadAllText(vbp) + "UserControl=Dial.ctl\r\n");
        var first = await Opened(vbp);
        if (renamed.StartsWith("project")) first.Project.Name = renamed == "project" ? "Shop" : "VB";
        else ModuleRename.Apply(Module(first.Project, "Dial"), "Knob", first.Bus);
        first.Project.Forms[0].UpdateCode(first.Project.Forms[0].Code + "'typed\r\nBegin Shop.Total\r\n");
        Crash(first);

        var second = await Reopened(vbp);

        messages.Should().BeEmpty();
        var form = second.Project.Forms[0];
        form.Code.Should().Contain("'typed").And.Contain("Begin Shop.Total", "that's a call in the code");
        form.Components.Should().HaveCount(3, "both controls are there, and none is kept as text");
        await second.Service.SaveProject(second.Project, saveAs: false);
        File.ReadAllText(Path.Join(dir, "Form1.frm")).Should().Contain($"   Begin {type} Dial1 ").And.Contain("   Begin VB.CommandButton Command1 ").And.Contain("'typed");
        File.ReadAllText(vbp).Should().Contain("Name=\"Test\"");
    }

    [Fact]
    public async Task Two_modules_that_changed_names_with_each_other_keep_their_own_files()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var (one, two) = (Module(first.Project, "Module1"), Module(first.Project, "Module2"));
        one.UpdateCode("Public Sub One()\r\nEnd Sub\r\n");
        two.UpdateCode("Public Sub Two()\r\nEnd Sub\r\n");
        Rename(one, "Module2");
        Rename(two, "Module1");
        Crash(first);

        var second = await Reopened(vbp);

        Path.GetFileName(Module(second.Project, "Module2").AbsolutePath).Should().Be("Module1.bas");
        Module(second.Project, "Module2").Code.Should().Contain("One");
        Path.GetFileName(Module(second.Project, "Module1").AbsolutePath).Should().Be("Module2.bas");
        Module(second.Project, "Module1").Code.Should().Contain("Two");
        messages.Should().BeEmpty();
    }

    [Fact]
    public async Task A_class_with_a_renamed_module_s_old_name_and_that_module_both_come_back()
    {
        var vbp = WriteProject(dir);
        File.WriteAllText(Path.Join(dir, "Class1.cls"),
            "VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\nAttribute VB_Name = \"Class1\"\r\n");
        File.AppendAllText(vbp, "Class=Class1; Class1.cls\r\n");
        var first = await Opened(vbp);
        Rename(Module(first.Project, "Module1"), "Tools");
        Rename(Module(first.Project, "Class1"), "Module1");
        Module(first.Project, "Module1").UpdateCode("Public Sub InTheClass()\r\nEnd Sub\r\n");
        Crash(first);

        var second = await Reopened(vbp);

        Members(second).Should().BeEquivalentTo(new (string, string?)[]
            { ("Form1", "Form1.frm"), ("Tools", "Module1.bas"), ("Module2", "Module2.bas"), ("Module1", "Class1.cls") });
        Module(second.Project, "Module1").Kind.Should().Be(ModuleKind.ClassModule);
        Module(second.Project, "Module1").Code.Should().Contain("InTheClass");
        messages.Should().BeEmpty("the restore could never finish before");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_new_module_with_a_removed_one_s_name_never_goes_over_its_file(bool projectFileChangedSince)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        first.Project.DeleteModule(Module(first.Project, "Module1"));
        var added = new ModuleDefinition(first.Project, "Module1", ModuleKind.StandardModule);
        added.UpdateCode("Public Sub Fresh()\r\nEnd Sub\r\n");
        first.Project.AddModule(added);
        Crash(first);
        if (projectFileChangedSince)
            File.AppendAllText(vbp, "Title=\"Test\"\r\n");
        var onDisk = FilesIn(dir);

        var second = await Reopened(vbp);

        var module = Module(second.Project, "Module1");
        if (projectFileChangedSince)
        {
            // Somebody may have put it there since, so it stays, and the work stays in the backup.
            module.AbsolutePath.Should().NotBeNull();
            module.Code.Should().Contain("Original");
            messages.Should().ContainSingle().Which.Should().StartWith("Str.Dialog.Recovery.Failed");
        }
        else
        {
            module.AbsolutePath.Should().BeNull("it never had a file, so its save asks for a place");
            module.Code.Should().Contain("Fresh");
            messages.Should().BeEmpty();
        }
        FilesIn(dir).Should().BeEquivalentTo(onDisk);
    }

    // --- A document left alone for its unsaved work keeps its name as well (#8722) ---

    private async Task<(Session Session, RecoveryOffers Offers)> ReopenedAndTypedIn(string vbp, string name)
    {
        var session = new Session();
        var offers = Offers(session);
        await session.Service.OpenProject(vbp);
        answers.Enqueue(Later);
        await offers.OfferForAsync(session.Project);
        Module(session.Project, name).UpdateCode("Public Sub TypedNow()\r\nEnd Sub\r\n");
        return (session, offers);
    }

    [Fact]
    public async Task Modules_that_need_the_name_of_one_left_alone_wait_with_it()
    {
        var vbp = WriteProject(dir);
        File.WriteAllText(Path.Join(dir, "Module3.bas"), "Attribute VB_Name = \"Module3\"\r\n");
        File.AppendAllText(vbp, "Module=Module3; Module3.bas\r\n");
        var first = await Opened(vbp);
        foreach (var (from, to) in new[] { ("Module1", "Tools"), ("Module2", "Module1"), ("Module3", "Module2") })
        {
            var module = Module(first.Project, from);
            Rename(module, to);
            module.UpdateCode($"Public Sub Was{from}()\r\nEnd Sub\r\n");
        }
        Crash(first);

        var (second, offers) = await ReopenedAndTypedIn(vbp, "Module1");
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        Members(second).Should().BeEquivalentTo(new (string, string?)[]
            { ("Form1", "Form1.frm"), ("Module1", "Module1.bas"), ("Module2", "Module2.bas"), ("Module3", "Module3.bas") });
        Module(second.Project, "Module1").Code.Should().Contain("TypedNow");
        messages.Should().ContainSingle();
        offers.WaitingCount.Should().Be(1);

        (await second.Service.SaveModule(Module(second.Project, "Module1"), saveAs: false)).Should().BeTrue();
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        Members(second).Should().BeEquivalentTo(new (string, string?)[]
            { ("Form1", "Form1.frm"), ("Tools", "Module1.bas"), ("Module1", "Module2.bas"), ("Module2", "Module3.bas") });
        Module(second.Project, "Module2").Code.Should().Contain("WasModule3");
        messages.Should().ContainSingle();
        offers.WaitingCount.Should().Be(0);
    }

    [Fact]
    public async Task A_removed_module_typed_in_since_isn_t_taken_out_for_a_new_one_with_its_name()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        first.Project.DeleteModule(Module(first.Project, "Module1"));
        var added = new ModuleDefinition(first.Project, "Module1", ModuleKind.StandardModule);
        added.UpdateCode("Public Sub Fresh()\r\nEnd Sub\r\n");
        first.Project.AddModule(added);
        Crash(first);

        var (second, offers) = await ReopenedAndTypedIn(vbp, "Module1");
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        Members(second).Should().BeEquivalentTo(new (string, string?)[]
            { ("Form1", "Form1.frm"), ("Module1", "Module1.bas"), ("Module2", "Module2.bas") });
        Module(second.Project, "Module1").Code.Should().Contain("TypedNow");
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Module1.bas");
        offers.WaitingCount.Should().Be(1);
    }

    [Fact]
    public async Task What_is_typed_in_a_module_that_was_given_a_removed_one_s_name_stays()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        first.Project.DeleteModule(Module(first.Project, "Module1"));
        Rename(Module(first.Project, "Module2"), "Module1");
        Crash(first);

        var second = new Session();
        var bus = new EventBus();
        var offers = Offers(second, bus);
        await second.Service.OpenProject(vbp);
        var module = Module(second.Project, "Module2");
        bus.Subscribe<ApplyAllUnsavedChangesEvent>(_ => module.UpdateCode("Public Sub TypedNow()\r\nEnd Sub\r\n"));
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        (module.Name, module.Code).Should().Be(("Module2", "Public Sub TypedNow()\r\nEnd Sub\r\n"));
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Module2.bas");
        offers.WaitingCount.Should().Be(1);
    }

    [Fact]
    public async Task A_module_renamed_to_a_removed_one_s_name_comes_back_as_the_only_one()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        first.Project.DeleteModule(Module(first.Project, "Module1"));
        Rename(Module(first.Project, "Module2"), "Module1");
        Crash(first);

        var second = await Reopened(vbp);

        Members(second).Should().BeEquivalentTo(new (string, string?)[] { ("Form1", "Form1.frm"), ("Module1", "Module2.bas") });
        messages.Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_module_with_a_renamed_one_s_old_name_comes_back_beside_it()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Rename(Module(first.Project, "Module1"), "Tools");
        var added = new FormDefinition(first.Project, FormComponentClass.Instance, "Module1");
        first.Project.AddForm(added);
        Crash(first);

        var second = await Reopened(vbp);

        Members(second).Should().BeEquivalentTo(new (string, string?)[]
            { ("Form1", "Form1.frm"), ("Module1", null), ("Tools", "Module1.bas"), ("Module2", "Module2.bas") });
        messages.Should().BeEmpty();
    }

    [Fact]
    public async Task A_module_saved_under_another_file_name_comes_back_from_there()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var module = Module(first.Project, "Module1");
        var other = Path.Join(dir, "Other.bas");
        File.Copy(Path.Join(dir, "Module1.bas"), other);
        module.AbsolutePath = other;
        module.UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);

        var second = await Reopened(vbp);

        Members(second).Should().BeEquivalentTo(new (string, string?)[] { ("Form1", "Form1.frm"), ("Module1", "Other.bas"), ("Module2", "Module2.bas") });
        Module(second.Project, "Module1").Code.Should().Contain("Edited");
        messages.Should().BeEmpty();
    }

    // --- A document saved as another file, and a crash before the project was saved (#8688) ---

    /// <summary>A project of two forms and two modules that starts with the second form.</summary>
    private static string WriteTwoForms(string folder)
    {
        var vbp = WriteProject(folder);
        File.WriteAllText(Path.Join(folder, "Form2.frm"),
            "VERSION 5.00\r\nBegin VB.Form Form2\r\n   Caption = \"Form2\"\r\nEnd\r\nAttribute VB_Name = \"Form2\"\r\n");
        File.WriteAllText(vbp, "Type=Exe\r\nForm=Form2.frm\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module2.bas\r\n"
            + "Startup=\"Form2\"\r\nName=\"Test\"\r\n");
        return vbp;
    }

    private static async Task SaveAs(Session session, string name, string path, bool typed)
    {
        session.Windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(path);
        if (session.Project.Forms.FirstOrDefault(form => form.Name == name) is { } form)
        {
            if (typed)
                form.UpdateCode($"Attribute VB_Name = \"{name}\"\r\nPublic Sub Typed()\r\nEnd Sub\r\n");
            (await session.Service.SaveForm(form, saveAs: true)).Should().BeTrue();
            return;
        }
        if (typed)
            Module(session.Project, name).UpdateCode("Public Sub Typed()\r\nEnd Sub\r\n");
        (await session.Service.SaveModule(Module(session.Project, name), saveAs: true)).Should().BeTrue();
    }

    [Theory]
    [InlineData("Module1", "Module1", "Copy.bas", true)]
    [InlineData("Module1", "Module1", "Copy.bas", false)]
    [InlineData("Module1", "Tools", "Tools.bas", true)]
    [InlineData("Form2", "Form2", "Copy.frm", true)]
    [InlineData("Form2", "Form2", "Copy.frm", false)]
    [InlineData("Form2", "frmMain", "frmMain.frm", true)]
    [InlineData("Form1", "Form1", "Copy.frm", true)]
    public async Task A_document_saved_as_another_file_comes_back_as_that_file(string was, string name, string file, bool typed)
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        var before = File.ReadAllBytes(vbp);
        if (was != name && was == "Form2")
            RenameForm(first.Project.Forms.Single(form => form.Name == was), name);
        else if (was != name)
            Rename(Module(first.Project, was), name);
        await SaveAs(first, name, Path.Join(dir, file), typed);
        Crash(first);
        // What the session that ended would have saved.
        await first.Service.SaveProject(first.Project, saveAs: false);
        var expected = File.ReadAllText(vbp);
        expected.Should().Contain(file);
        File.WriteAllBytes(vbp, before);

        var second = await Reopened(vbp);

        Members(second).Should().Contain((name, file)).And.HaveCount(4);
        messages.Should().BeEmpty();
        second.Project.StartupForm!.Name.Should().Be(was == "Form2" ? name : "Form2");
        await second.Service.SaveProject(second.Project, saveAs: false);
        File.ReadAllText(vbp).Should().Be(expected);
    }

    [Theory]
    [InlineData("typed since")]
    [InlineData("project file changed since")]
    public async Task One_that_can_t_come_back_as_that_file_is_named_and_its_backup_kept(string how)
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        await SaveAs(first, "Module1", Path.Join(dir, "Copy.bas"), typed: true);
        Crash(first);
        if (how == "project file changed since")
            File.AppendAllText(vbp, "Title=\"Test\"\r\n");

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Later);
        await offers.OfferForAsync(second.Project);
        if (how == "typed since")
            Module(second.Project, "Module1").UpdateCode("Public Sub TypedNow()\r\nEnd Sub\r\n");
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        Members(second).Should().Contain(("Module1", "Module1.bas")).And.HaveCount(4);
        Module(second.Project, "Module1").Code.Should().Contain(how == "typed since" ? "TypedNow" : "Original");
        // The one with the unsaved changes is the one to save (#8728).
        messages.Should().Equal(how == "typed since" ? "Str.Dialog.Recovery.Unsaved: Module1.bas" : "Str.Dialog.Recovery.Failed: Copy.bas");
        offers.WaitingCount.Should().Be(1);
        if (how != "typed since")
            return;

        await second.Service.SaveModule(Module(second.Project, "Module1"), saveAs: false);
        messages.Clear();
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();
        Members(second).Should().Contain(("Module1", "Copy.bas")).And.HaveCount(4);
        messages.Should().BeEmpty();
        File.ReadAllText(Path.Join(dir, "Module1.bas")).Should().Contain("TypedNow");
    }

    [Theory]
    [InlineData("Form2", "Copy.frm")]
    [InlineData("Dial", "Copy.ctl")]
    [InlineData("Module1", "Copy.bas")]
    public async Task What_was_typed_after_that_comes_back_on_top_and_its_windows_follow_the_file(string name, string file)
    {
        var vbp = WriteTwoForms(dir);
        File.AppendAllText(vbp, "UserControl=Dial.ctl\r\n");
        File.WriteAllText(Path.Join(dir, "Dial.ctl"),
            "VERSION 5.00\r\nBegin VB.UserControl Dial \r\n   ClientHeight    =   735\r\nEnd\r\nAttribute VB_Name = \"Dial\"\r\n");
        var first = await Opened(vbp);
        var icon = "icon"u8.ToArray();
        if (name == "Form2")
            first.Project.Forms.Single(form => form.Name == name).Components[0].SetProperty(VBProperties.IconProperty, icon);
        var copy = Path.Join(dir, file);
        await SaveAs(first, name, copy, typed: false);
        const string code = "Public Sub TypedAfter()\r\nEnd Sub\r\n";
        if (name == "Form2")
            first.Project.Forms.Single(form => form.Name == name).UpdateCode("Attribute VB_Name = \"Form2\"\r\n" + code);
        else
            Module(first.Project, name).UpdateCode(code);
        Crash(first);
        var onDisk = FilesIn(dir);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        var module = second.Project.Modules.SingleOrDefault(m => m.Name == name);
        var form = second.Project.Forms.SingleOrDefault(f => f.Name == name);
        var moved = new List<object>();
        second.Bus.Subscribe<ModuleMovedEvent>(e => moved.Add(e.Module));
        second.Bus.Subscribe<FormMovedEvent>(e => moved.Add(e.Form));
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        // The member an open window shows is the one that took the file.
        moved.Should().Equal((object?)module ?? form!);
        (module?.AbsolutePath ?? form!.AbsolutePath).Should().Be(copy);
        module?.FormPart?.AbsolutePath.Should().Be(copy);
        (module?.Code ?? form!.Code).Should().Contain("TypedAfter");
        (module is null ? second.Service.HasUnsavedChanges(form!) : second.Service.HasUnsavedChanges(module)).Should().BeTrue();
        form?.Components[0].GetPropertyOrDefault(VBProperties.IconProperty).Should().Equal(icon);
        messages.Should().BeEmpty();
        offers.WaitingCount.Should().Be(0);
        FilesIn(dir).Should().BeEquivalentTo(onDisk);
    }

    [Theory]
    [InlineData("Module1", "Copy.bas")]
    [InlineData("Form2", "Copy.frm")]
    public async Task What_is_typed_while_that_file_is_read_stays(string name, string file)
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        await SaveAs(first, name, Path.Join(dir, file), typed: true);
        Crash(first);

        var second = new Session();
        var bus = new EventBus();
        var offers = Offers(second, bus);
        await second.Service.OpenProject(vbp);
        var before = Members(second).ToList();
        // What the code window hands over once the file is read.
        bus.Subscribe<ApplyAllUnsavedChangesEvent>(_ =>
        {
            const string code = "Public Sub TypedNow()\r\nEnd Sub\r\n";
            if (name == "Form2")
                second.Project.Forms.Single(form => form.Name == name).UpdateCode("Attribute VB_Name = \"Form2\"\r\n" + code);
            else
                Module(second.Project, name).UpdateCode(code);
        });
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        Members(second).Should().Equal(before);
        (second.Project.Forms.FirstOrDefault(form => form.Name == name)?.Code ?? Module(second.Project, name).Code).Should().Contain("TypedNow");
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: " + name + Path.GetExtension(file));
        offers.WaitingCount.Should().Be(1);
    }

    [Fact]
    public async Task One_whose_file_can_t_be_read_leaves_the_project_as_it_was()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        var copy = Path.Join(dir, "Copy.bas");
        await SaveAs(first, "Module1", copy, typed: true);
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        var before = Members(second).ToList();
        answers.Enqueue(Restore);
        using (new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.None))
            await offers.OfferForAsync(second.Project);

        Members(second).Should().Equal(before);
        messages.Should().ContainSingle().Which.Should().StartWith("Str.Dialog.Recovery.Failed");
        offers.WaitingCount.Should().Be(1);
    }

    // An older build's backup doesn't say which file the project lists, and a name that changed can't tell.
    [Fact]
    public async Task An_older_builds_backup_goes_by_the_name()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        await SaveAs(first, "Form2", Path.Join(dir, "Copy.frm"), typed: true);
        Forget(Crash(first), "listedAs");

        var second = await Reopened(vbp);

        Members(second).Should().Contain(("Form2", "Copy.frm")).And.HaveCount(4);
        second.Project.StartupForm!.Name.Should().Be("Form2");
        messages.Should().BeEmpty();
    }

    [Fact]
    public async Task A_backup_says_which_file_the_project_lists_until_the_project_is_saved()
    {
        var vbp = WriteTwoForms(dir);
        var session = await Opened(vbp);
        string?[] Listed() => session.Service.CaptureUnsavedWork().SelectMany(p => p.Documents).Where(d => d.ListedAs is not null)
            .Select(d => $"{d.Name} in {Path.GetFileName(d.Path)}, listed as {Path.GetFileName(d.ListedAs)}").ToArray();

        await SaveAs(session, "Module1", Path.Join(dir, "Copy.bas"), typed: false);
        await SaveAs(session, "Module1", Path.Join(dir, "Again.bas"), typed: false);
        Listed().Should().Equal("Module1 in Again.bas, listed as Module1.bas");

        await session.Service.SaveProject(session.Project, saveAs: false);
        Module(session.Project, "Module2").UpdateCode("Public Sub Later()\r\nEnd Sub\r\n");
        Listed().Should().BeEmpty();

        await SaveAs(session, "Module1", Path.Join(dir, "Third.bas"), typed: false);
        Listed().Should().Equal("Module1 in Third.bas, listed as Again.bas");
    }

    // The restored session can end the same way before its project is saved.
    [Fact]
    public async Task It_comes_back_after_a_second_crash_too()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        Rename(Module(first.Project, "Module1"), "Tools");
        await SaveAs(first, "Tools", Path.Join(dir, "Tools.bas"), typed: true);
        Crash(first);
        Crash(await Reopened(vbp), later: 1);
        shown.Clear();

        var third = await Reopened(vbp);

        Members(third).Should().Contain(("Tools", "Tools.bas")).And.HaveCount(4);
        messages.Should().BeEmpty();
    }

    [Fact]
    public async Task It_comes_back_in_a_project_that_was_moved_since()
    {
        var folder = Path.Join(dir, "A");
        var vbp = WriteTwoForms(folder);
        var first = await Opened(vbp);
        Rename(Module(first.Project, "Module1"), "Tools");
        await SaveAs(first, "Tools", Path.Join(folder, "Tools.bas"), typed: true);
        Crash(first);
        Directory.Move(folder, Path.Join(dir, "B"));

        var second = await Reopened(Path.Join(dir, "B", "Test.vbp"));

        Members(second).Should().Contain(("Tools", "Tools.bas")).And.HaveCount(4);
        Module(second.Project, "Tools").AbsolutePath.Should().Be(Path.Join(dir, "B", "Tools.bas"));
        messages.Should().BeEmpty();
    }

    // Nothing of it was unsaved, so its file is all there is to say.
    [Fact]
    public async Task A_saved_form_the_project_doesn_t_list_whose_file_can_t_be_taken_is_named()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        var added = Path.Join(dir, "Form3.frm");
        File.WriteAllText(added, File.ReadAllText(Path.Join(dir, "Form1.frm")).Replace("Form1", "Form3"));
        (await first.Service.AddExistingForm(first.Project, added)).Document.Should().NotBeNull();
        Crash(first);
        File.WriteAllText(added, "This isn't a form.");

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        var before = Members(second).ToList();
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        Members(second).Should().Equal(before);
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Form3.frm");
        offers.WaitingCount.Should().Be(1);
    }

    // --- No two members with one name, and no question once a restore has begun: VB6 refuses a project with two (#8688) ---

    // Opening changes a form whose two names disagree, so taking it out by hand asks whether to save it.
    [Fact]
    public async Task A_removed_form_that_opening_changed_makes_way_without_a_question()
    {
        var vbp = WriteTwoForms(dir);
        await Opened(vbp);
        File.WriteAllText(Path.Join(dir, "Form2.frm"),
            File.ReadAllText(Path.Join(dir, "Form2.frm")).Replace("Attribute VB_Name = \"Form2\"", "Attribute VB_Name = \"Former\""));
        var first = new Session();
        await first.Service.OpenProject(vbp);
        first.Project.DeleteForm(first.Project.Forms.Single(form => form.Name == "Form2"));
        RenameForm(first.Project.Forms.Single(), "Form2");
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        second.Service.HasUnsavedChanges(second.Project.Forms.Single(form => form.Name == "Form2")).Should().BeTrue("the test is about one that opens changed");
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        await second.Windows.DidNotReceiveWithAnyArgs().ShowDialog(default!);
        Members(second).Should().BeEquivalentTo(new (string, string?)[]
            { ("Form2", "Form1.frm"), ("Module1", "Module1.bas"), ("Module2", "Module2.bas") });
        messages.Should().BeEmpty();
        offers.WaitingCount.Should().Be(0);
    }

    // The project file then lists that file and the document's own, and both say the same name.
    [Theory]
    [InlineData("Form2", false)]
    [InlineData("frmMain", false)]
    [InlineData("Form2", true)]
    public async Task One_saved_over_a_removed_one_s_file_comes_back_once(string name, bool typedSince)
    {
        var vbp = WriteTwoForms(dir);
        File.WriteAllText(Path.Join(dir, "Form0.frm"), File.ReadAllText(Path.Join(dir, "Form1.frm")).Replace("Form1", "Form0"));
        File.WriteAllText(vbp, "Form=Form0.frm\r\n" + File.ReadAllText(vbp));
        var first = await Opened(vbp);
        first.Project.DeleteForm(first.Project.Forms.Single(form => form.Name == "Form1"));
        if (name != "Form2")
            RenameForm(first.Project.Forms.Single(form => form.Name == "Form2"), name);
        // Writing over the file that's there is asked about.
        first.Windows.MessageBox(default!).ReturnsForAnyArgs(MessageBoxResult.Yes);
        await SaveAs(first, name, Path.Join(dir, "Form1.frm"), typed: true);
        Crash(first);

        var second = new Session();
        var bus = new EventBus();
        var offers = Offers(second, bus);
        await second.Service.OpenProject(vbp);
        second.Project.Forms.Should().HaveCount(3, "the project file lists both");
        if (typedSince)
            bus.Subscribe<ApplyAllUnsavedChangesEvent>(_ => second.Project.Forms.Single(form => Path.GetFileName(form.AbsolutePath) == "Form2.frm")
                .UpdateCode("Attribute VB_Name = \"Form2\"\r\nPublic Sub TypedNow()\r\nEnd Sub\r\n"));
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        if (typedSince)
        {
            // Somebody's work stays, whatever its name, and HexIDE says that this isn't done.
            second.Project.Forms.Should().HaveCount(3);
            messages.Should().Equal("Str.Dialog.Recovery.Failed: Form1.frm");
            offers.WaitingCount.Should().Be(1);
            return;
        }
        Members(second).Should().BeEquivalentTo(new (string, string?)[]
            { ("Form0", "Form0.frm"), (name, "Form1.frm"), ("Module1", "Module1.bas"), ("Module2", "Module2.bas") });
        second.Project.StartupForm!.Name.Should().Be(name);
        messages.Should().BeEmpty();
        offers.WaitingCount.Should().Be(0);
    }

    // --- Somebody changed a file after the crash: the next save asks before it writes over that (#8863) ---

    private static List<string> AskedAt(Session session, Action<FileConflictViewModel> answer)
    {
        var asked = new List<string>();
        session.Windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            var conflict = call.Arg<FileConflictViewModel>();
            asked.AddRange(conflict.Files.Select(file => file.Name));
            var goesOn = true;
            conflict.CloseRequested += result => goesOn = result;
            answer(conflict);
            return Task.FromResult(goesOn);
        });
        return asked;
    }

    private async Task<Session> RestoredOver(string vbp)
    {
        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);
        messages.Should().BeEmpty();
        return second;
    }

    [Theory]
    [InlineData("code")]
    [InlineData("name")]
    public async Task A_save_asks_before_it_writes_restored_code_over_a_change(string changed)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Edit(first, "FromBefore");
        Crash(first);
        var file = Path.Join(dir, "Module1.bas");
        File.WriteAllText(file, File.ReadAllText(file) + "Public Sub Colleague()\r\nEnd Sub\r\n");
        if (changed == "name")
        {
            File.WriteAllText(file, File.ReadAllText(file).Replace("\"Module1\"", "\"Pulled\""));
            File.WriteAllText(vbp, File.ReadAllText(vbp).Replace("Module=Module1;", "Module=Pulled;"));
        }
        var theirs = FilesIn(dir);

        var second = await RestoredOver(vbp);
        CodeOf(second).Should().Contain("FromBefore");
        var asked = AskedAt(second, conflict => conflict.Cancel());
        var save = () => second.Service.SaveProject(second.Project, saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();
        asked.Should().Equal("Module1.bas");
        FilesIn(dir).Should().BeEquivalentTo(theirs, "Cancel writes nothing");

        // Reload has theirs, and asks no more.
        asked = AskedAt(second, conflict => conflict.ReloadAll());
        await save.Should().ThrowAsync<OperationCanceledException>();
        asked.Should().Equal("Module1.bas");
        second.Project.Modules.Single(module => Path.GetFileName(module.AbsolutePath) == "Module1.bas").Code.Should().Contain("Colleague");
        await save();
        File.ReadAllText(file).Should().Contain("Colleague");
        asked.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keep_my_changes_writes_the_restored_code_and_asks_once(bool isForm)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Edit(first, "FromBefore", isForm);
        Crash(first);
        var file = Path.Join(dir, isForm ? "Form1.frm" : "Module1.bas");
        File.WriteAllText(file, File.ReadAllText(file) + "Public Sub Colleague()\r\nEnd Sub\r\n");

        var second = await RestoredOver(vbp);
        var asked = AskedAt(second, conflict => conflict.KeepAll());
        await second.Service.SaveProject(second.Project, saveAs: false);

        File.ReadAllText(file).Should().Contain("FromBefore").And.NotContain("Colleague");
        Edit(second, "Later", isForm);
        await second.Service.SaveProject(second.Project, saveAs: false);
        File.ReadAllText(file).Should().Contain("Later");
        asked.Should().Equal(Path.GetFileName(file));
    }

    // Its .frm is as the backup saw it, and only the pictures beside it have changed.
    [Fact]
    public async Task A_save_asks_about_a_changed_companion_too()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Edit(first, "Saved", isForm: true);
        await first.Service.SaveForm(first.Project.Forms.Single(), saveAs: false);
        Edit(first, "FromBefore", isForm: true);
        Crash(first);
        var companion = Path.Join(dir, "Form1.frx");
        var theirs = File.ReadAllBytes(companion);
        theirs[^1] ^= 1;
        File.WriteAllBytes(companion, theirs);

        var second = await RestoredOver(vbp);
        var asked = AskedAt(second, conflict => conflict.Cancel());
        var save = () => second.Service.SaveForm(second.Project.Forms.Single(), saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();

        asked.Should().Equal("Form1.frm");
        File.ReadAllBytes(companion).Should().Equal(theirs);
    }

    [Theory]
    [InlineData("nobody changed it")]
    [InlineData("it was put back before the restore")]
    [InlineData("it was put back after the restore")]
    [InlineData("another one was changed")]
    public async Task A_save_asks_nothing_where_the_file_is_as_the_backup_saw_it(string how)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Edit(first, "FromBefore");
        Crash(first);
        var file = Path.Join(dir, "Module1.bas");
        var before = File.ReadAllBytes(file);
        var other = Path.Join(dir, "Module2.bas");
        if (how == "another one was changed")
            File.WriteAllText(other, File.ReadAllText(other) + "Public Sub Colleague()\r\nEnd Sub\r\n");
        else if (how != "nobody changed it")
            File.WriteAllText(file, File.ReadAllText(file) + "Public Sub Colleague()\r\nEnd Sub\r\n");
        if (how == "it was put back before the restore")
            File.WriteAllBytes(file, before);

        var second = await RestoredOver(vbp);
        if (how == "it was put back after the restore")
        {
            File.WriteAllBytes(file, before);
            second.Store.Matches(file, before).Should().BeTrue("the file watcher asks this, and mustn't call it a change");
        }
        var asked = AskedAt(second, conflict => conflict.Cancel());
        await second.Service.SaveProject(second.Project, saveAs: false);

        asked.Should().BeEmpty();
        File.ReadAllText(file).Should().Contain("FromBefore");
        // It had nothing unsaved, so it's as this session opened it, and an edit to it goes on from there.
        Module(second.Project, "Module2").UpdateCode(Module(second.Project, "Module2").Code + "Public Sub Mine()\r\nEnd Sub\r\n");
        await second.Service.SaveProject(second.Project, saveAs: false);
        asked.Should().BeEmpty();
        File.ReadAllText(other).Should().Contain("Mine");
        if (how == "another one was changed")
            File.ReadAllText(other).Should().Contain("Colleague");
    }

    // Saving a file that another open project holds as well asks something else, and goes by a memory of its own.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_save_asks_about_a_file_another_open_project_holds_too(bool changed)
    {
        var vbp = WriteProject(dir);
        var other = Path.Join(dir, "Other.vbp");
        File.WriteAllText(other, "Type=Exe\r\nModule=Module1; Module1.bas\r\nStartup=\"Sub Main\"\r\nName=\"Other\"\r\n");
        var first = await Opened(vbp);
        Edit(first, "FromBefore");
        Crash(first);
        var file = Path.Join(dir, "Module1.bas");
        if (changed)
            File.WriteAllText(file, File.ReadAllText(file) + "Public Sub Colleague()\r\nEnd Sub\r\n");

        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var second = new Session(strings: strings);
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        await second.Service.OpenProject(other);
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Loaded[0]);
        var asked = new List<string>();
        second.Windows.MessageBox(default!).ReturnsForAnyArgs(call =>
        {
            asked.Add(call.ArgAt<string>(0));
            return MessageBoxResult.No;
        });
        await second.Service.SaveModule(Module(second.Loaded[0], "Module1"), saveAs: false);

        asked.Contains("Str.Dialog.SharedFile.DiskChanged").Should().Be(changed);
        File.ReadAllText(file).Should().Contain(changed ? "Colleague" : "FromBefore");
    }

    [Fact]
    public async Task After_a_second_crash_the_offer_still_says_that_the_file_changed()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Edit(first, "FromBefore");
        Crash(first);
        var file = Path.Join(dir, "Module1.bas");
        File.WriteAllText(file, File.ReadAllText(file) + "Public Sub Colleague()\r\nEnd Sub\r\n");
        var second = await RestoredOver(vbp);
        Crash(second, later: 1);

        var third = new Session();
        var offers = Offers(third);
        await third.Service.OpenProject(vbp);
        string? warning = null;
        answers.Enqueue(dialog =>
        {
            warning = dialog.Items.Single().ChangedOnDisk;
            return Restore(dialog);
        });
        await offers.OfferForAsync(third.Project);

        warning.Should().Be("Str.Dialog.Recovery.ChangedOnDisk: Module1");
        var asked = AskedAt(third, conflict => conflict.Cancel());
        var save = () => third.Service.SaveModule(Module(third.Project, "Module1"), saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();
        asked.Should().Equal("Module1.bas");
    }

    // As a git pull does it, in the module's file and in the project's.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_module_somebody_renamed_after_the_crash_keeps_that_name(bool typed)
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        if (typed)
            Edit(first, "FromBefore");
        Crash(first);
        var file = Path.Join(dir, "Module2.bas");
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"Module2\"", "\"Tools\""));
        File.WriteAllText(vbp, File.ReadAllText(vbp).Replace("Module=Module2;", "Module=Tools;"));

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        shown.Should().HaveCount(typed ? 1 : 0, "the name alone is nothing to restore");
        Members(second).Should().Contain(("Tools", "Module2.bas")).And.HaveCount(4);
        if (typed)
            CodeOf(second).Should().Contain("FromBefore");
        messages.Should().BeEmpty();
    }

    // The project file has the old names for both files, and a module opens under the name it has there.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_module_saved_over_the_file_another_one_left_has_its_own_name(bool otherSavedElsewhere)
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        first.Windows.MessageBox(default!).ReturnsForAnyArgs(MessageBoxResult.Yes);
        if (otherSavedElsewhere)
            await SaveAs(first, "Module2", Path.Join(dir, "Other.bas"), typed: true);
        else
            first.Project.DeleteModule(Module(first.Project, "Module2"));
        await SaveAs(first, "Module1", Path.Join(dir, "Module2.bas"), typed: true);
        Crash(first);

        var second = await Reopened(vbp);

        Members(second).Should().BeEquivalentTo(new (string, string?)[] { ("Form1", "Form1.frm"), ("Form2", "Form2.frm"), ("Module1", "Module2.bas") }
            .Concat(otherSavedElsewhere ? [("Module2", "Other.bas")] : []));
        Module(second.Project, "Module1").Code.Should().Contain("Typed");
        messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_file_given_another_member_s_name_since_doesn_t_bring_it_in(bool typedAfter)
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        var copy = Path.Join(dir, "Copy.frm");
        await SaveAs(first, "Form2", copy, typed: true);
        if (typedAfter)
            first.Project.Forms.Single(form => form.Name == "Form2").UpdateCode("Attribute VB_Name = \"Form2\"\r\nPublic Sub After()\r\nEnd Sub\r\n");
        Crash(first);
        File.WriteAllText(copy, File.ReadAllText(copy).Replace("Form2", "Form1"));

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        // Its backed-up text gives it its own name again.
        Members(second).Should().BeEquivalentTo(new (string, string?)[]
            { ("Form1", "Form1.frm"), ("Form2", typedAfter ? "Copy.frm" : "Form2.frm"), ("Module1", "Module1.bas"), ("Module2", "Module2.bas") });
        messages.Should().Equal(typedAfter ? [] : ["Str.Dialog.Recovery.Failed: Copy.frm"]);
        offers.WaitingCount.Should().Be(typedAfter ? 0 : 1);
    }

    [Fact]
    public async Task Of_two_forms_that_changed_names_neither_moves_when_one_s_backup_can_t_be_read()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        var (one, two) = (first.Project.Forms.Single(form => form.Name == "Form1"), first.Project.Forms.Single(form => form.Name == "Form2"));
        RenameForm(one, "Between");
        RenameForm(two, "Form1");
        RenameForm(one, "Form2");
        var run = Crash(first);
        var broken = Directory.EnumerateFiles(run, "Form2.frm", SearchOption.AllDirectories).Single();
        File.WriteAllText(broken, "This isn't a form.");

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        var before = Members(second).ToList();
        answers.Enqueue(Restore);
        await offers.OfferForAsync(second.Project);

        Members(second).Should().Equal(before);
        messages.Should().ContainSingle().Which.Should().Contain("Form1.frm").And.Contain("Form2.frm");
        offers.WaitingCount.Should().Be(1);
    }

    [Fact]
    public async Task Text_of_a_form_whose_file_is_in_use_waits_and_the_rest_comes_back()
    {
        var vbp = WriteTwoForms(dir);
        var first = await Opened(vbp);
        var added = Path.Join(dir, "Form3.frm");
        File.WriteAllText(added, File.ReadAllText(Path.Join(dir, "Form1.frm")).Replace("Form1", "Form3"));
        (await first.Service.AddExistingForm(first.Project, added)).Document!.UpdateCode("Attribute VB_Name = \"Form3\"\r\nPublic Sub After()\r\nEnd Sub\r\n");
        Edit(first, "FromBefore");
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Restore);
        using (new FileStream(added, FileMode.Open, FileAccess.Read, FileShare.None))
            await offers.OfferForAsync(second.Project);

        CodeOf(second).Should().Contain("FromBefore");
        second.Project.Forms.Should().HaveCount(2);
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Form3.frm");

        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();
        Members(second).Should().Contain(("Form3", "Form3.frm")).And.HaveCount(5);
        offers.WaitingCount.Should().Be(0);
    }

    // The question a reload asks is one place where a Save As can come in between.
    [Theory]
    [InlineData("Form2", "Form2.frm")]
    [InlineData("Module1", "Module1.bas")]
    public async Task A_reload_leaves_a_member_saved_as_another_file_meanwhile_at_that_file(string name, string file)
    {
        var vbp = WriteTwoForms(dir);
        var session = new Session();
        session.Service.HostAnsi = Japanese;
        await session.Service.OpenProject(vbp);
        var form = session.Project.Forms.SingleOrDefault(f => f.Name == name);
        var module = session.Project.Modules.SingleOrDefault(m => m.Name == name);
        // A byte pair code page 932 doesn't have, so the read falls back and says so.
        File.WriteAllBytes(Path.Join(dir, file), [.. File.ReadAllBytes(Path.Join(dir, file)), (byte)'\'', 0x81, 0xFF, (byte)'\r', (byte)'\n']);
        var elsewhere = Path.Join(dir, "Elsewhere" + Path.GetExtension(file));
        var asked = 0;
        session.Windows.MessageBox(default!).ReturnsForAnyArgs(_ =>
        {
            asked++;
            if (form is not null)
                form.AbsolutePath = elsewhere;
            else
                module!.AbsolutePath = elsewhere;
            return Task.FromResult(MessageBoxResult.Ok);
        });

        (form is not null ? await session.Service.ReloadFormFromDisk(form) : await session.Service.ReloadModuleFromDisk(module!)).Should().BeTrue();

        asked.Should().Be(1);
        (form?.AbsolutePath ?? module!.AbsolutePath).Should().Be(elsewhere);
    }

    // The load keeps the line of a file it doesn't find, for a save to write again. Kept beside the member that came back, every
    // opening from then on reported a missing file (#8689).
    [Vb6Format]
    [Theory]
    [InlineData("saved", false)]
    [InlineData("saved", true)]
    [InlineData("moved", false)]
    [InlineData("moved", true)]
    [InlineData("never saved", false)]
    [InlineData("never saved", true)]
    public async Task A_member_whose_file_is_gone_is_in_the_project_file_once(string how, bool renamed)
    {
        var folder = Path.Join(dir, "A");
        var vbp = WriteProject(folder);
        var first = how == "never saved" ? (await NeverSavedWith(Path.Join(folder, "Module1.bas"), Path.Join(folder, "Module2.bas"))).Session : await Opened(vbp);
        var module = Module(first.Project, "Module1");
        module.UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        if (renamed)
            Rename(module, "Tools");
        Crash(first);
        File.Delete(Path.Join(folder, "Module1.bas"));
        // Nothing of this one was unsaved, so it doesn't come back, and its line is all there is of it.
        File.Delete(Path.Join(folder, "Module2.bas"));
        if (how == "moved")
        {
            Directory.Move(folder, Path.Join(dir, "B"));
            vbp = Path.Join(dir, "B", "Test.vbp");
        }

        var second = how == "never saved" ? (await RestoredAtStart()).Session : await Reopened(vbp);

        var back = Module(second.Project, renamed ? "Tools" : "Module1");
        back.Code.Should().Contain("Edited");
        back.AbsolutePath.Should().BeNull();
        second.Project.PreservedItemLines.Should().ContainSingle().Which.Should().StartWith("Module=Module2; ");
        messages.Should().BeEmpty();
    }

    // VB6 writes a file on another drive that way.
    [Vb6Format]
    [Fact(Skip = "drive letters", SkipWhen = nameof(NotOnWindows))]
    public async Task A_line_that_names_the_missing_file_in_full_goes_too()
    {
        var vbp = WriteProject(dir);
        var file = Path.Join(dir, "Module1.bas");
        File.WriteAllText(vbp, File.ReadAllText(vbp).Replace("Module=Module1; Module1.bas", "Module=Module1; " + file));
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        File.Delete(file);

        var second = await Reopened(vbp);

        Module(second.Project, "Module1").Code.Should().Contain("Edited");
        second.Project.PreservedItemLines.Should().BeEmpty();
    }

    // A path from the backup can lead to another computer by now, and the load refused it then. Nothing asks about it here either.
    [Theory(Skip = "Windows network paths", SkipWhen = nameof(NotOnWindows))]
    [InlineData("PROJEC~1")]
    [InlineData("Projects")]
    public async Task A_saved_project_s_member_on_another_computer_is_matched_without_asking_about_it(string folder)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var backup = first.Service.CaptureUnsavedWork().Single();
        var share = $@"\\host.invalid\share\{folder}\Module1.bas";
        var run = RecoveryRun.Begin(root, Environment.ProcessId, LongAgo);
        run.Write([backup with { Documents = [.. backup.Documents.Select(d => d.Name == "Module1" ? d with { Path = share } : d)] }], DateTime.UtcNow);
        var (attributesOf, existsIn) = (HexIDE.IO.LocalPath.Attributes, RecoveryOffers.FileExists);
        var asked = new List<string>();
        try
        {
            HexIDE.IO.LocalPath.Attributes = path =>
            {
                asked.Add(path);
                return path.StartsWith('\\') ? throw new IOException("stands in for a computer that isn't contacted") : attributesOf(path);
            };
            RecoveryOffers.FileExists = path =>
            {
                asked.Add(path);
                return !path.StartsWith('\\') && existsIn(path);
            };

            var second = await Reopened(vbp);

            asked.Should().NotContain(path => path.Contains("host.invalid", StringComparison.Ordinal));
            var module = Module(second.Project, "Module1");
            module.Code.Should().Contain("Edited");
            module.AbsolutePath.Should().BeNull("Module1.bas isn't the file it was in");
            messages.Should().BeEmpty();
        }
        finally
        {
            (HexIDE.IO.LocalPath.Attributes, RecoveryOffers.FileExists) = (attributesOf, existsIn);
        }
    }

    [Fact]
    public async Task A_module_whose_file_was_renamed_on_disk_since_is_found_by_its_name()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        File.Move(Path.Join(dir, "Module1.bas"), Path.Join(dir, "First.bas"));
        File.WriteAllText(vbp, File.ReadAllText(vbp).Replace("Module1.bas", "First.bas"));

        var second = await Reopened(vbp);

        Path.GetFileName(Module(second.Project, "Module1").AbsolutePath).Should().Be("First.bas");
        Module(second.Project, "Module1").Code.Should().Contain("Edited");
        messages.Should().BeEmpty();
    }

    [Fact]
    public async Task A_renamed_module_whose_file_changed_since_is_named_before_restoring()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Rename(Module(first.Project, "Module1"), "Tools");
        Crash(first);
        File.AppendAllText(Path.Join(dir, "Module1.bas"), "' changed\r\n");

        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Later);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);

        shown.Single().Items.Single().ChangedOnDisk.Should().Contain("Tools");
    }

    // Restoring adds back a document the project no longer holds from where its file is, and asked File.Exists about that
    // path first. Its folder can have become a link to another computer, which the load refused and File.Exists follows:
    // measured for #6908 with a SYN to port 445 as Restore went on, and the thread in File.Exists under OverlayAsync. The
    // stand-in is #6906's. On main the document is added back from the path through the link.
    [Fact(Skip = @"Needs symbolic links on Windows, C:\PROGRA~1 as a short name, and a file in it",
        SkipUnless = nameof(CanStandInWithAFile))]
    public async Task A_document_through_a_link_off_this_computer_is_not_added_back_from_there()
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        try
        {
            var vbp = WriteProject(dir);
            var first = await Opened(vbp);
            File.WriteAllText(Path.Join(dir, "Module9.bas"), "Attribute VB_Name = \"Module9\"\r\nPublic Sub OnDisk()\r\nEnd Sub\r\n");
            await first.Service.AddExistingModule(first.Project, Path.Join(dir, "Module9.bas"), ModuleKind.StandardModule);
            var run = Crash(first);
            Directory.CreateSymbolicLink(Path.Join(dir, "L"), @"C:\");
            var linked = Path.Join(dir, @"L\PROGRA~1", Path.GetFileName(Directory.EnumerateFiles(@"C:\PROGRA~1").First()));
            var record = Path.Join(run, "run.json");
            var original = System.Text.Json.JsonSerializer.Serialize(Path.Join(dir, "Module9.bas"));
            File.ReadAllText(record).Should().Contain(original);
            File.WriteAllText(record, File.ReadAllText(record).Replace(original, System.Text.Json.JsonSerializer.Serialize(linked)));

            var second = new Session();
            var offers = Offers(second);
            answers.Enqueue(Restore);
            await second.Service.OpenProject(vbp);
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(@"C:\PROGRA~1", StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributesOf(path);
            await offers.OfferForAsync(second.Project);

            second.Project.Modules.Should().NotContain(m => m.AbsolutePath == linked,
                "the document's file leads off this computer, so it isn't added back from there");
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
        }
    }

    [Vb6Format]
    [Fact]
    public async Task A_document_a_contributed_project_no_longer_lists_is_not_added_back()
    {
        File.WriteAllText(Path.Join(dir, ".rdproj"), "{}");
        File.WriteAllText(Path.Join(dir, "Main.bas"), "Attribute VB_Name = \"Main\"\r\nPublic Sub Kept()\r\nEnd Sub\r\n");
        File.WriteAllText(Path.Join(dir, "Gone.bas"), "Attribute VB_Name = \"Gone\"\r\nPublic Sub Listed()\r\nEnd Sub\r\n");
        ContributedProjects Reading(params string[] members)
        {
            var types = new ContributedProjects();
            types.Register(new AddinProjectType("RDCore projects")
            {
                FileNames = [".rdproj"],
                OpenAsync = (_, _, _) => Task.FromResult(new AddinProjectContent("Ledger")
                {
                    Members = [.. members.Select(name => new AddinProjectMember(Path.Join(dir, name), AddinMemberKind.StandardModule))],
                }),
            }, new AddinOrigin("rdcore", "RDCore for HexIDE"));
            return types;
        }
        var first = new Session(Reading("Main.bas", "Gone.bas"));
        await first.Service.OpenProject(Path.Join(dir, ".rdproj"));
        Module(first.Project, "Gone").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);

        // Its program took Gone out between the two runs, and left its file.
        var second = new Session(Reading("Main.bas"));
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(Path.Join(dir, ".rdproj"));
        await offers.OfferForAsync(second.Project);

        shown.Should().ContainSingle();
        second.Project.Modules.Select(module => module.Name).Should().Equal(["Main"], "its membership is its add-in's");
        await second.Windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    [Vb6Format]
    [Fact]
    public async Task A_never_saved_project_is_offered_at_start_and_restored_without_a_file()
    {
        var first = new Session();
        var project = TestHelpers.CreateProjectWithForm("Scratch");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Public Sub Typed()\r\nEnd Sub\r\n");
        project.AddModule(module);
        first.Loaded.Add(project);
        var run = Crash(first);
        var renderedAt = RecoveryRun.Read(run)!.Projects.Single().RenderedAt;

        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        (await offers.OfferAtStartAsync()).Should().BeTrue();

        var restored = second.Project;
        restored.Name.Should().Be("Scratch");
        restored.AbsolutePath.Should().BeNull("it was never saved, and is not saved now");
        restored.Forms.Should().ContainSingle(f => f.Name == "Form1" && f.AbsolutePath == null);
        Module(restored, "Module1").AbsolutePath.Should().BeNull();
        Module(restored, "Module1").Code.Should().Contain("Public Sub Typed()");
        Directory.Exists(Path.GetDirectoryName(renderedAt)).Should().BeFalse("the files it was rebuilt from are gone");
        Directory.Exists(run).Should().BeFalse();
    }

    [Vb6Format]
    [Fact]
    public async Task A_never_saved_backup_waits_until_its_type_is_registered_again()
    {
        var first = new Session();
        first.Loaded.Add(TestHelpers.CreateProjectWithForm("Waiting"));
        var run = Crash(first);
        var second = new Session(new ContributedProjects());
        var offers = Offers(second, contributed: new ContributedProjects());

        (await offers.OfferAtStartAsync()).Should().BeFalse();
        shown.Should().BeEmpty();
        offers.WaitingCount.Should().Be(1);
        Directory.Exists(run).Should().BeTrue();

        // A later process has no earlier session's exclusive claim. Copy the persisted backup, without that claim,
        // into its store so this test can keep both sessions alive without changing the coordinator's lifetime.
        var laterRoot = Path.Join(dir, "LaterRecovery");
        var laterRun = Path.Join(laterRoot, Path.GetFileName(run));
        foreach (var file in Directory.EnumerateFiles(run, "*", SearchOption.AllDirectories)
                     .Where(file => Path.GetFileName(file) != "claim"))
        {
            var copy = Path.Join(laterRun, Path.GetRelativePath(run, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        var third = new Session(Vb6Types.Alone());
        answers.Enqueue(Restore);
        (await Offers(third, recoveryRoot: laterRoot).OfferAtStartAsync()).Should().BeTrue();
        third.Project.Name.Should().Be("Waiting");
        third.Project.AbsolutePath.Should().BeNull();
        third.Project.Forms.Should().ContainSingle();
        Directory.Exists(laterRun).Should().BeFalse();
    }

    [Fact]
    public async Task A_saved_backup_without_its_type_is_listed_as_waiting_and_cannot_restore()
    {
        var first = await Opened(WriteProject(dir));
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var run = Crash(first);
        var offers = Offers(new Session(new ContributedProjects()), contributed: new ContributedProjects());

        await offers.ShowPendingAsync();

        var dialog = shown.Should().ContainSingle().Subject;
        dialog.SelectedItem!.AccessibleName.Should().Contain("Str.Dialog.Recovery.WaitingForType: Test.vbp");
        dialog.RestoreCommand.CanExecute(null).Should().BeFalse();
        dialog.DiscardCommand.CanExecute(null).Should().BeTrue();
        offers.WaitingCount.Should().Be(1);
        Directory.Exists(run).Should().BeTrue();
        await dialog.RestoreSelectedAsync();
        messages.Should().BeEmpty("a disabled restore must not try opening the project");
        await dialog.DiscardSelectedAsync();
        offers.WaitingCount.Should().Be(0);
        Directory.Exists(run).Should().BeFalse();
    }

    [Fact]
    public async Task A_scratch_backup_without_its_type_is_kept_even_if_its_files_hold_it()
    {
        var (_, run) = await CrashedScratch(edited: false);
        var offers = Offers(new Session(new ContributedProjects()), contributed: new ContributedProjects());

        (await offers.OfferAtStartAsync()).Should().BeFalse();

        shown.Should().BeEmpty();
        offers.WaitingCount.Should().Be(1);
        Directory.Exists(run).Should().BeTrue();
    }

    [Fact]
    public async Task An_old_record_is_judged_by_its_path_without_a_type_field()
    {
        var run = RecoveryRun.Begin(root, Environment.ProcessId, LongAgo);
        // The original format has neither a type identifier nor RenderedAt.
        File.WriteAllText(Path.Join(run.Folder, "run.json"), $$"""
            {
              "format": 1, "processId": {{Environment.ProcessId}}, "processStart": "2000-01-01T00:00:00Z",
              "savedAt": "2000-01-01T00:01:00Z", "capture": "s1",
              "projects": [
                { "name": "Old", "path": "Old.vbp", "codePage": 1252, "utf8Bom": false, "documents": [] }
              ]
            }
            """);
        var offers = Offers(new Session(new ContributedProjects()), contributed: new ContributedProjects());

        await offers.ShowPendingAsync();

        shown.Single().SelectedItem!.AccessibleName.Should().Contain("Str.Dialog.Recovery.WaitingForType: Old.vbp");
        shown.Single().RestoreCommand.CanExecute(null).Should().BeFalse();
        Directory.Exists(run.Folder).Should().BeTrue();
    }

    [Fact]
    public async Task An_unsaved_backup_needs_a_type_with_a_format_for_its_RenderedAt()
    {
        var run = RecoveryRun.Begin(root, Environment.ProcessId, LongAgo);
        run.Write([new UnsavedProject("Other", null, null, new Vb6TextEncoding(1252),
            new UnsavedFile("Other.other", "content"), [], Path.Join(dir, "Other.other"))], DateTime.UtcNow);
        var types = Vb6Types.Alone();
        types.Register(new AddinProjectType("Read only")
        {
            FileNames = ["*.other"],
            OpenAsync = (_, _, _) => Task.FromResult(new AddinProjectContent("Other")),
        },
            new AddinOrigin("test.reader", "Reader"));
        var offers = Offers(new Session(types), contributed: types);

        await offers.OfferAtStartAsync();

        shown.Should().BeEmpty("a reader without a Format cannot rebuild an unsaved project");
        offers.WaitingCount.Should().Be(1);
        Directory.Exists(run.Folder).Should().BeTrue();
        await offers.ShowPendingAsync();
        shown.Single().SelectedItem!.AccessibleName.Should().Contain("Str.Dialog.Recovery.WaitingForType: Other.other");
        shown.Single().RestoreCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Opening_a_project_does_not_offer_or_resolve_a_backup_without_its_type()
    {
        var first = await Opened(WriteProject(dir));
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var run = Crash(first);
        var second = await Opened(first.Project.AbsolutePath!);
        var offers = Offers(second, contributed: new ContributedProjects());

        await offers.OfferForAsync(second.Project);

        shown.Should().BeEmpty();
        offers.WaitingCount.Should().Be(1);
        Directory.Exists(run).Should().BeTrue();
    }

    [Fact]
    public async Task A_record_with_empty_RenderedAt_is_still_offered_without_a_type()
    {
        var run = RecoveryRun.Begin(root, Environment.ProcessId, LongAgo);
        run.Write([new UnsavedProject("Old", null, null, new Vb6TextEncoding(1252), null, [])], DateTime.UtcNow);
        var offers = Offers(new Session(new ContributedProjects()), contributed: new ContributedProjects());

        await offers.OfferAtStartAsync();

        shown.Single().RestoreCommand.CanExecute(null).Should().BeTrue();
        offers.WaitingCount.Should().Be(1);
        Directory.Exists(run.Folder).Should().BeTrue();
    }

    /// <summary>
    /// A first session whose project is in the scratch folder <c>--newproject</c> makes, with Module1 and the project
    /// file both captured as unsaved, and crashed. Unedited, they are captured all the same: every file in the scratch
    /// folder counts as unsaved (#2678).
    /// </summary>
    private async Task<(Session First, string Run)> CrashedScratch(bool edited = true)
    {
        var first = await Opened(WriteProject(dir));
        first.Project.WorkingDirectory = Path.GetDirectoryName(first.Project.AbsolutePath);
        if (edited)
        {
            Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
            first.Project.StartsAtSubMain = true;
        }
        var run = Crash(first);
        var recorded = RecoveryRun.Read(run)!.Projects.Single();
        recorded.Scratch.Should().BeTrue();
        recorded.ProjectFile.Should().NotBeNull("the project file is compared too");
        return (first, run);
    }

    [Fact]
    public async Task A_scratch_project_its_files_already_hold_is_not_offered_at_start()
    {
        // #2678 makes every document in a scratch project count as unsaved, so a killed --newproject run leaves a
        // backup whether or not anything was edited. Nothing was here, so the files hold every byte of it.
        var (_, run) = await CrashedScratch(edited: false);
        RecoveryRun.Read(run)!.Projects.Single().Documents.Should().Contain(d => d.File != null,
            "an unedited scratch document is captured too, which is why this rule exists");

        var offers = Offers(new Session());

        (await offers.OfferAtStartAsync()).Should().BeFalse();
        shown.Should().BeEmpty();
        Directory.Exists(run).Should().BeFalse();
    }

    // #7737: at start, before any dialog, each file a scratch backup holds was looked for and read, wherever its path had
    // come to lead. The stand-in is PostLoadMemberExistsTests': the file is moved to a folder the walk can't read past, and a
    // link left in its place, so main reads it through the link, finds the backup's own bytes and drops the backup.
    [Theory(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(CanLinkAway))]
    [InlineData("Test.vbp")]
    [InlineData("Module1.bas")]
    [InlineData("Form1.frx")]
    public async Task A_scratch_file_through_a_link_off_this_computer_is_not_read_at_start(string name)
    {
        var project = Path.Join(dir, "P");
        var first = await Opened(WriteProject(project));
        first.Project.Forms[0].Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 1, 2, 3, 4 });
        (await first.Service.SaveForm(first.Project.Forms[0], saveAs: false)).Should().BeTrue();
        first.Project.WorkingDirectory = Path.GetDirectoryName(first.Project.AbsolutePath);
        var run = Crash(first);
        RecoveryRun.Read(run)!.Projects.Single().Documents.Should().Contain(d => d.Companion != null);
        var away = LinkAway(project, name);

        using var reads = new AskedPaths(away);
        var offers = Offers(new Session());
        await offers.OfferAtStartAsync();

        shown.Should().ContainSingle("a file that leads off this computer doesn't show the work is already saved");
        Directory.Exists(run).Should().BeTrue();
        reads.Asked.Should().NotContain(Path.Join(project, name));
    }

    // #7737: restoring asked where the scratch project's own file is, too. The folder still holds the project's other files,
    // so nothing is put back over them, and the work stays waiting, as when the project file has been deleted.
    [Fact(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(CanLinkAway))]
    public async Task Restoring_a_scratch_project_whose_file_leads_off_this_computer_does_not_ask_about_it()
    {
        var project = Path.Join(dir, "P");
        await CrashedScratchIn(project);
        var away = LinkAway(project, "Test.vbp");

        using var reads = new AskedPaths(away);
        var offers = Offers(new Session());
        answers.Enqueue(Restore);
        await offers.OfferAtStartAsync();

        reads.Asked.Should().NotContain(Path.Join(project, "Test.vbp"));
        messages.Should().ContainSingle().Which.Should().StartWith("Str.Dialog.Recovery.Failed");
        offers.WaitingCount.Should().Be(1);
    }

    // #7737: with the scratch folder itself replaced by a link to an empty folder, main wrote the backup's files through it.
    [Fact(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(CanLinkAway))]
    public async Task Restoring_a_scratch_project_writes_nothing_through_a_link_off_this_computer()
    {
        var project = Path.Join(dir, "P");
        await CrashedScratchIn(project);
        Directory.Delete(project, recursive: true);
        var away = Directory.CreateDirectory(Path.Join(dir, "away")).FullName;
        Directory.CreateSymbolicLink(project, away);

        using var reads = new AskedPaths(away);
        var offers = Offers(new Session());
        answers.Enqueue(Restore);
        await offers.OfferAtStartAsync();

        shown.Should().ContainSingle();
        Directory.EnumerateFileSystemEntries(away).Should().BeEmpty("the folder stands in for one on another computer");
        messages.Should().ContainSingle().Which.Should().StartWith("Str.Dialog.Recovery.Failed");
        offers.WaitingCount.Should().Be(1);
    }

    // #7737: GetFullPath asks the file system about a path that holds a short name, through any link on the way, so the
    // judge comes before it. Nothing here can see GetFullPath ask, so the log says which check refused: main's order reports
    // the first path as outside the temporary directory, which only GetFullPath's answer could say. The second is the shape
    // that reached another computer, a folder above the scratch one having become the link.
    [Theory(Skip = @"Needs symbolic links on Windows, and C:\PROGRA~1 as a short name", SkipUnless = nameof(CanStandInForARestore))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_scratch_folder_behind_a_short_name_is_judged_before_its_path_is_expanded(bool throughALink)
    {
        if (throughALink)
            Directory.CreateSymbolicLink(Path.Join(dir, "L"), @"C:\");
        var folder = Path.Join(throughALink ? Path.Join(dir, "L") : @"C:\", "PROGRA~1", "hexide-7737-" + Guid.NewGuid().ToString("N"));
        var backup = new UnsavedProject("Scratch", null, null, new Vb6TextEncoding(1252),
            new UnsavedFile("Scratch.vbp", "Type=Exe\r\nName=\"Scratch\"\r\n"), [], Path.Join(folder, "Scratch.vbp"));
        var logged = new LoggedMessages();
        var logger = Serilog.Log.Logger;
        using var reads = new AskedPaths(@"C:\PROGRA~1");
        try
        {
            Serilog.Log.Logger = new Serilog.LoggerConfiguration().WriteTo.Sink(logged).CreateLogger();
            (await new Session().Service.RestoreUnsavedProject(backup, [])).Should().BeNull();
        }
        finally
        {
            Serilog.Log.Logger = logger;
        }

        logged.Templates.Where(t => t.StartsWith("Crash recovery")).Should().ContainSingle().Which.Should().EndWith("leads off this computer");
    }

    // #7737: opening a project compares its path with each waiting backup's, whose folder can have become a link since.
    [Fact(Skip = @"Needs symbolic links on Windows, and C:\PROGRA~1 as a short name", SkipUnless = nameof(CanStandInForARestore))]
    public void An_old_path_that_leads_off_this_computer_is_compared_without_expanding_its_short_names()
    {
        Directory.CreateSymbolicLink(Path.Join(dir, "L"), @"C:\");
        var shortName = Path.Join(dir, "L", "PROGRA~1", "Test.vbp");
        var longName = Path.GetFullPath(shortName);
        longName.Should().NotContain("~");
        RecoveryOffers.SamePath(shortName, longName).Should().BeTrue("here the link stays on this computer");

        using var reads = new AskedPaths(@"C:\PROGRA~1");

        RecoveryOffers.SamePath(shortName, longName).Should().BeFalse("only asking the far side could tell the two are one");
    }

    private sealed class LoggedMessages : Serilog.Core.ILogEventSink
    {
        public List<string> Templates { get; } = [];

        public void Emit(Serilog.Events.LogEvent logEvent) => Templates.Add(logEvent.MessageTemplate.Text);
    }

    // An edited scratch project in a folder of its own, crashed.
    private async Task CrashedScratchIn(string folder)
    {
        var first = await Opened(WriteProject(folder));
        first.Project.WorkingDirectory = folder;
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()" + Environment.NewLine + "End Sub" + Environment.NewLine);
        Crash(first);
    }

    // #7737: opening a project looks for the one a waiting backup names, to tell a moved project from a copy.
    [Fact(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(CanLinkAway))]
    public async Task An_old_path_that_leads_off_this_computer_is_not_asked_about_and_its_work_stays_waiting()
    {
        var original = Path.Join(dir, "A");
        var first = await Opened(WriteProject(original));
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        var copy = Path.Join(dir, "B");
        Directory.CreateDirectory(copy);
        foreach (var file in Directory.EnumerateFiles(original))
            File.Copy(file, Path.Join(copy, Path.GetFileName(file)));
        var away = LinkAway(original, "Test.vbp");

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(Path.Join(copy, "Test.vbp"));
        using var reads = new AskedPaths(away);
        await offers.OfferForAsync(second.Project);

        reads.Asked.Should().NotContain(Path.Join(original, "Test.vbp"));
        shown.Should().BeEmpty("nothing says the original has gone, so this may be a copy");
        offers.WaitingCount.Should().Be(1);
    }

    // Moves a file to a folder of its own, and leaves a link to it.
    private string LinkAway(string folder, string name)
    {
        var away = Directory.CreateDirectory(Path.Join(dir, "away")).FullName;
        File.Move(Path.Join(folder, name), Path.Join(away, name));
        File.CreateSymbolicLink(Path.Join(folder, name), Path.Join(away, name));
        return away;
    }

    // Records what an offer looks for, with a folder that stands in for another computer.
    private sealed class AskedPaths : IDisposable
    {
        private readonly Func<string, FileAttributes> attributes = HexIDE.IO.LocalPath.Attributes;
        private readonly Func<string, bool> exists = RecoveryOffers.FileExists;

        public AskedPaths(string away)
        {
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(away, StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributes(path);
            RecoveryOffers.FileExists = path =>
            {
                Asked.Add(path);
                return exists(path);
            };
        }

        public List<string> Asked { get; } = [];

        public void Dispose()
        {
            HexIDE.IO.LocalPath.Attributes = attributes;
            RecoveryOffers.FileExists = exists;
        }
    }

    [Fact]
    public async Task An_edited_scratch_project_is_still_offered_at_start()
    {
        var (_, run) = await CrashedScratch();

        var offers = Offers(new Session());
        await offers.OfferAtStartAsync();

        shown.Should().ContainSingle();
        Directory.Exists(run).Should().BeTrue();
    }

    [Fact]
    public async Task A_saved_project_s_work_waits_for_the_project_rather_than_being_offered_at_start()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);

        var offers = Offers(new Session());

        (await offers.OfferAtStartAsync()).Should().BeFalse();
        shown.Should().BeEmpty();
        offers.WaitingCount.Should().Be(1);
    }

    [Fact]
    public async Task Opening_a_project_offers_its_work_through_the_event()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);

        var second = new Session();
        var offered = new TaskCompletionSource();
        answers.Enqueue(dialog =>
        {
            offered.SetResult();
            return Task.CompletedTask;
        });
        Offers(second, second.Bus);
        await second.Service.OpenProject(vbp);

        await offered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        shown.Single().Items.Single().Name.Should().Be("Test");
    }

    [Fact]
    public async Task A_moved_project_is_found_by_its_project_file()
    {
        var original = Path.Join(dir, "A");
        var first = await Opened(WriteProject(original));
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        var moved = Path.Join(dir, "B");
        Directory.Move(original, moved);

        var second = new Session();
        var offers = Offers(second);
        string? origin = null;
        answers.Enqueue(dialog =>
        {
            origin = dialog.Items.Single().Origin;
            return Restore(dialog);
        });
        await second.Service.OpenProject(Path.Join(moved, "Test.vbp"));
        await offers.OfferForAsync(second.Project);

        origin.Should().StartWith("Str.Dialog.Recovery.MovedFrom: ").And.EndWith(Path.DirectorySeparatorChar + "A",
            "the dialog says where the work was left, so a copy can be told from the project it came from");
        Module(second.Project, "Module1").Code.Should().Contain("Public Sub Edited()");
    }

    [Fact]
    public async Task A_copy_beside_the_original_is_not_offered_the_original_s_work()
    {
        var original = Path.Join(dir, "A");
        var vbp = WriteProject(original);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        var copy = Path.Join(dir, "B");
        Directory.CreateDirectory(copy);
        foreach (var file in Directory.EnumerateFiles(original))
            File.Copy(file, Path.Join(copy, Path.GetFileName(file)));

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(Path.Join(copy, "Test.vbp"));
        await offers.OfferForAsync(second.Project);

        shown.Should().BeEmpty("the project the work belongs to is still where it was");
        offers.WaitingCount.Should().Be(1);
    }

    // A backed-up document's folder can become a link to another computer while the IDE is down. Describing the backup for
    // the recovery list used to ask File.Exists about its path, which reached the host through the link: measured for #6908
    // with a SYN to port 445 as File > Recover Unsaved Work opened, and the UI thread blocked in File.Exists under
    // RecoveryOffers.ChangedSince. The stand-in is #6906's: a link to C:\ whose C:\PROGRA~1 the walk can't read. The record's
    // path is pointed through it at a file that exists there, whose content isn't the backup's, so main names it as changed.
    public static bool CanStandInWithAFile => HexIDE.Tests.Projects.PostLoadLinkReachTests.CanStandIn
        && Directory.EnumerateFiles(@"C:\PROGRA~1").Any();

    [Fact(Skip = @"Needs symbolic links on Windows, C:\PROGRA~1 as a short name, and a file in it",
        SkipUnless = nameof(CanStandInWithAFile))]
    public async Task A_backed_up_file_through_a_link_off_this_computer_is_not_read_to_compare()
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        try
        {
            var vbp = WriteProject(dir);
            var first = await Opened(vbp);
            Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
            var run = Crash(first);
            Directory.CreateSymbolicLink(Path.Join(dir, "L"), @"C:\");
            var linked = Path.Join(dir, @"L\PROGRA~1", Path.GetFileName(Directory.EnumerateFiles(@"C:\PROGRA~1").First()));
            var record = Path.Join(run, "run.json");
            var original = System.Text.Json.JsonSerializer.Serialize(Path.Join(dir, "Module1.bas"));
            File.ReadAllText(record).Should().Contain(original);
            File.WriteAllText(record, File.ReadAllText(record).Replace(original, System.Text.Json.JsonSerializer.Serialize(linked)));

            var second = new Session();
            var offers = Offers(second);
            await second.Service.OpenProject(vbp);
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(@"C:\PROGRA~1", StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributesOf(path);
            await offers.OfferForAsync(second.Project);

            shown.Single().Items.Single().ChangedOnDisk.Should().BeNull(
                "the backed-up file leads off this computer, so it is read as absent rather than compared");
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
        }
    }

    public static bool CanLinkAway => HexIDE.Tests.Projects.PostLoadMemberExistsTests.CanStandIn;

    // Opening a project asks whether its waiting backup would add anything. A backed-up document the project no longer holds
    // used to be asked File.Exists, and it can be a member the load has just refused because its folder became a link to
    // another computer: measured for #7147 with a SYN to port 445 as the project opened, the IDE reading attributes of that
    // member's path through the link. The stand-in is PostLoadMemberExistsTests': a link to a folder of the test's own that
    // the walk can't read past, holding a real file, so main finds it and offers the backup.
    [Fact(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(CanLinkAway))]
    public async Task A_backed_up_document_through_a_link_off_this_computer_is_not_asked_about_on_opening()
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        try
        {
            var vbp = WriteProject(dir);
            var first = await Opened(vbp);
            Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
            var run = Crash(first);
            await first.Service.SaveProject(first.Project, saveAs: false);

            var away = Directory.CreateDirectory(Path.Join(dir, "away")).FullName;
            File.WriteAllText(Path.Join(away, "Gone.bas"), "Attribute VB_Name = \"Gone\"\r\n");
            Directory.CreateSymbolicLink(Path.Join(dir, "L"), away);
            var record = Path.Join(run, "run.json");
            var json = JsonNode.Parse(File.ReadAllText(record))!;
            var module2 = Descendants(json).Single(node => node is JsonObject o && (string?)o["name"] == "Module2")!;
            module2["name"] = "Gone";
            module2["path"] = Path.Join(dir, "L", "Gone.bas");
            File.WriteAllText(record, json.ToJsonString());

            var second = new Session();
            var offers = Offers(second);
            await second.Service.OpenProject(vbp);
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(away, StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributesOf(path);
            await offers.OfferForAsync(second.Project);

            shown.Should().BeEmpty("the one document the project lacks leads off this computer, so restoring adds nothing");
            Directory.Exists(run).Should().BeFalse();
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
        }

        static IEnumerable<JsonNode?> Descendants(JsonNode? node) => node switch
        {
            JsonObject o => o.SelectMany(p => Descendants(p.Value)).Prepend(node),
            JsonArray a => a.SelectMany(Descendants).Prepend(node),
            _ => [node],
        };
    }

    [Fact]
    public async Task A_file_changed_on_disk_since_the_backup_is_named_before_restoring()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        File.WriteAllText(Path.Join(dir, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nPublic Sub ElsewhereSince()\r\nEnd Sub\r\n");

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);

        shown.Single().Items.Single().ChangedOnDisk.Should().Be("Str.Dialog.Recovery.ChangedOnDisk: Module1");
    }

    [Fact]
    public async Task Discarding_asks_first_and_then_deletes_the_backup()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var run = Crash(first);
        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);

        confirm = MessageBoxResult.No;
        answers.Enqueue(Discard);
        await offers.OfferForAsync(second.Project);

        messages.Should().ContainSingle(m => m.StartsWith("Str.Dialog.Recovery.DiscardConfirm"));
        confirmLayout.Should().Be(MessageBoxLayout.SecondButtonDefault, "Enter mustn't throw away the only copy (#8511)");
        shown.Single().Items.Should().ContainSingle("a discard not confirmed leaves the work on the list");
        Directory.Exists(run).Should().BeTrue();

        confirm = MessageBoxResult.Yes;
        await shown.Single().DiscardSelectedAsync();

        Directory.Exists(run).Should().BeFalse();
        offers.WaitingCount.Should().Be(0);
        Module(second.Project, "Module1").Code.Should().Contain("Public Sub Original()", "discarding restores nothing");
    }

    [Fact]
    public async Task Deciding_later_leaves_the_work_for_the_file_menu()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var run = Crash(first);
        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);

        answers.Enqueue(Later);
        await offers.OfferForAsync(second.Project);
        offers.WaitingCount.Should().Be(1);
        Directory.Exists(run).Should().BeTrue();

        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        shown.Should().HaveCount(2);
        Module(second.Project, "Module1").Code.Should().Contain("Public Sub Edited()",
            "the project is open already, so its work goes straight into it");
        Directory.Exists(run).Should().BeFalse();
    }

    // --- Work that isn't saved now, when an older backup is restored (#8722) ---

    /// <summary>A run that ends with Module1, or the form, edited to hold <paramref name="procedure"/>.</summary>
    private async Task<string> CrashedWith(string vbp, string procedure, bool isForm = false, int later = 0)
    {
        var session = new Session();
        await session.Service.OpenProject(vbp);
        Edit(session, procedure, isForm);
        return Crash(session, later);
    }

    private static void Edit(Session session, string procedure, bool isForm = false)
    {
        var code = $"Public Sub {procedure}()\r\nEnd Sub\r\n";
        if (isForm)
        {
            var form = session.Project.Forms[0];
            form.Components[0].SetProperty(VBProperties.IconProperty, System.Text.Encoding.ASCII.GetBytes(procedure));
            form.UpdateCode("Attribute VB_Name = \"Form1\"\r\n" + code);
        }
        else
            Module(session.Project, "Module1").UpdateCode(code);
    }

    private static string CodeOf(Session session, bool isForm = false) =>
        isForm ? session.Project.Forms[0].Code : Module(session.Project, "Module1").Code;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Work_that_isn_t_saved_stays_and_so_does_the_backup_until_it_is(bool isForm)
    {
        var vbp = WriteProject(dir);
        await Opened(vbp);
        var run = await CrashedWith(vbp, "FromBefore", isForm);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Later);
        await offers.OfferForAsync(second.Project);
        Edit(second, "TypedNow", isForm);
        var onDisk = FilesIn(dir);

        // Twice, since asking again is the first thing anybody does.
        for (var time = 1; time <= 2; time++)
        {
            answers.Enqueue(Restore);
            await offers.ShowPendingAsync();
            CodeOf(second, isForm).Should().Contain("TypedNow").And.NotContain("FromBefore");
            if (isForm)
                second.Project.Forms[0].Components[0].GetPropertyOrDefault(VBProperties.IconProperty).Should().Equal("TypedNow"u8.ToArray());
            messages.Should().HaveCount(time).And.OnlyContain(m => m == "Str.Dialog.Recovery.Unsaved: " + (isForm ? "Form1.frm" : "Module1.bas"));
            (offers.WaitingCount, Directory.Exists(run)).Should().Be((1, true));
        }
        FilesIn(dir).Should().BeEquivalentTo(onDisk);

        // Saved, it has a copy, and the backup can come back over it, unsaved.
        (isForm ? await second.Service.SaveForm(second.Project.Forms[0], saveAs: false)
            : await second.Service.SaveModule(Module(second.Project, "Module1"), saveAs: false)).Should().BeTrue();
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();
        CodeOf(second, isForm).Should().Contain("FromBefore");
        File.ReadAllText(Path.Join(dir, isForm ? "Form1.frm" : "Module1.bas")).Should().Contain("TypedNow");
        messages.Should().HaveCount(2);
        (offers.WaitingCount, Directory.Exists(run)).Should().Be((0, false));
    }

    [Fact]
    public async Task What_has_no_unsaved_work_comes_back_beside_what_has()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        Edit(first, "FromBefore");
        Module(first.Project, "Module2").UpdateCode("Public Sub AlsoFromBefore()\r\nEnd Sub\r\n");
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Later);
        await offers.OfferForAsync(second.Project);
        Edit(second, "TypedNow");
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        CodeOf(second).Should().Contain("TypedNow");
        Module(second.Project, "Module2").Code.Should().Contain("AlsoFromBefore");
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Module1.bas");

        // The person goes on with what came back, and asks once more.
        Module(second.Project, "Module2").UpdateCode("Public Sub GoneOnWith()\r\nEnd Sub\r\n");
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();
        CodeOf(second).Should().Contain("TypedNow");
        Module(second.Project, "Module2").Code.Should().Contain("GoneOnWith");
        offers.WaitingCount.Should().Be(1);
    }

    // Its two names disagree, so the opening itself changes the form (#1407). That isn't anybody's work.
    [Fact]
    public async Task A_form_the_opening_itself_changed_takes_its_backup_and_keeps_it_from_the_next_one()
    {
        var vbp = WriteProject(dir);
        var file = Path.Join(dir, "Form1.frm");
        File.WriteAllText(file, File.ReadAllText(file).Replace("Begin VB.Form Form1", "Begin VB.Form Former"));
        await CrashedWith(vbp, "Older", isForm: true);
        await CrashedWith(vbp, "Newer", isForm: true, later: 1);

        var third = new Session();
        var offers = Offers(third);
        await third.Service.OpenProject(vbp);
        third.Service.HasUnsavedChanges(third.Project.Forms[0]).Should().BeTrue("the test is about a form that opens changed");
        answers.Enqueue(async dialog =>
        {
            await dialog.RestoreSelectedAsync();
            messages.Should().BeEmpty();
            CodeOf(third, isForm: true).Should().Contain("Newer");
            await dialog.RestoreSelectedAsync();
        });
        await offers.OfferForAsync(third.Project);

        CodeOf(third, isForm: true).Should().Contain("Newer", "the first is unsaved work now");
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Form1.frm");
        offers.WaitingCount.Should().Be(1);
    }

    [Theory]
    [InlineData("UserControl", "ctl")]
    [InlineData("PropertyPage", "pag")]
    public async Task So_does_a_designer_module_the_opening_changed(string kind, string extension)
    {
        var vbp = WriteProject(dir);
        File.AppendAllText(vbp, $"{kind}=Dial.{extension}\r\n");
        File.WriteAllText(Path.Join(dir, "Dial." + extension), $"VERSION 5.00\r\nBegin VB.{kind} Dial \r\n   ClientHeight    =   735\r\nEnd\r\n"
            + "Attribute VB_Name = \"Former\"\r\n");
        foreach (var (procedure, later) in new[] { ("Older", 0), ("Newer", 1) })
        {
            var session = new Session();
            await session.Service.OpenProject(vbp);
            var before = Module(session.Project, "Dial");
            before.UpdateCode(before.Code + $"Public Sub {procedure}()\r\nEnd Sub\r\n");
            Crash(session, later);
        }

        var third = new Session();
        var offers = Offers(third);
        await third.Service.OpenProject(vbp);
        var module = Module(third.Project, "Dial");
        third.Service.HasUnsavedChanges(module).Should().BeTrue("the test is about one that opens changed");
        answers.Enqueue(async dialog =>
        {
            await dialog.RestoreSelectedAsync();
            messages.Should().BeEmpty();
            module.Code.Should().Contain("Newer");
            await dialog.RestoreSelectedAsync();
        });
        await offers.OfferForAsync(third.Project);

        module.Code.Should().Contain("Newer").And.NotContain("Older");
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Dial." + extension);
        offers.WaitingCount.Should().Be(1);
    }

    [Fact]
    public async Task A_form_put_back_to_what_the_opening_made_of_it_is_still_somebody_s_work_once_it_was_saved()
    {
        var vbp = WriteProject(dir);
        var file = Path.Join(dir, "Form1.frm");
        File.WriteAllText(file, File.ReadAllText(file).Replace("Begin VB.Form Form1", "Begin VB.Form Former"));
        await CrashedWith(vbp, "FromBefore", isForm: true);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Later);
        await offers.OfferForAsync(second.Project);
        var form = second.Project.Forms[0];
        var opened = form.Code;
        form.UpdateCode(opened + "Public Sub SavedSince()\r\nEnd Sub\r\n");
        (await second.Service.SaveForm(form, saveAs: false)).Should().BeTrue();
        form.UpdateCode(opened);
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        form.Code.Should().Be(opened);
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Form1.frm");
        offers.WaitingCount.Should().Be(1);
    }

    [Fact]
    public async Task Of_two_backups_the_second_stays_listed()
    {
        var vbp = WriteProject(dir);
        await Opened(vbp);
        await CrashedWith(vbp, "Older");
        await CrashedWith(vbp, "Newer", later: 1);

        var third = new Session();
        var offers = Offers(third);
        await third.Service.OpenProject(vbp);
        answers.Enqueue(async dialog =>
        {
            dialog.Items.Should().HaveCount(2);
            await dialog.RestoreSelectedAsync();
            await dialog.RestoreSelectedAsync();
            dialog.Items.Should().ContainSingle();
        });
        await offers.OfferForAsync(third.Project);

        CodeOf(third).Should().Contain("Newer", "the newest is offered first");
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Module1.bas");
        offers.WaitingCount.Should().Be(1);

        (await third.Service.SaveModule(Module(third.Project, "Module1"), saveAs: false)).Should().BeTrue();
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();
        CodeOf(third).Should().Contain("Older", "it was there all along");
        offers.WaitingCount.Should().Be(0);
    }

    [Fact]
    public async Task What_an_open_window_still_holds_counts_as_unsaved()
    {
        var vbp = WriteProject(dir);
        await Opened(vbp);
        await CrashedWith(vbp, "FromBefore");

        var second = new Session();
        var bus = new EventBus();
        var offers = Offers(second, bus);
        await second.Service.OpenProject(vbp);
        // As a code window does: the module has the text only once it's asked for.
        bus.Subscribe<ApplyAllUnsavedChangesEvent>(_ => Edit(second, "TypedNow"));
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        CodeOf(second).Should().Contain("TypedNow");
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Module1.bas");
        offers.WaitingCount.Should().Be(1);
    }

    // The project file doesn't list the second form yet, so the restore reads it from disk, and typing gets through meanwhile (#8514).
    [Fact]
    public async Task What_is_typed_while_a_file_is_read_stays()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var added = Path.Join(dir, "Form2.frm");
        File.WriteAllText(added, File.ReadAllText(Path.Join(dir, "Form1.frm")).Replace("Form1", "Form2"));
        (await first.Service.AddExistingForm(first.Project, added)).Document.Should().NotBeNull();
        Edit(first, "FromBefore");
        Crash(first);

        var second = new Session();
        var bus = new EventBus();
        var offers = Offers(second, bus);
        await second.Service.OpenProject(vbp);
        // What the code window has by the time the form is read, and hands over once it's asked.
        bus.Subscribe<ApplyAllUnsavedChangesEvent>(_ => Edit(second, "TypedNow"));
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        second.Project.Forms.Should().HaveCount(2);
        CodeOf(second).Should().Contain("TypedNow");
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Module1.bas");
        offers.WaitingCount.Should().Be(1);
    }

    [Fact]
    public async Task What_is_typed_in_a_removed_module_while_a_file_is_read_stays()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var added = Path.Join(dir, "Form2.frm");
        File.WriteAllText(added, File.ReadAllText(Path.Join(dir, "Form1.frm")).Replace("Form1", "Form2"));
        (await first.Service.AddExistingForm(first.Project, added)).Document.Should().NotBeNull();
        first.Project.DeleteModule(Module(first.Project, "Module1"));
        var fresh = new ModuleDefinition(first.Project, "Module1", ModuleKind.StandardModule);
        fresh.UpdateCode("Public Sub Fresh()\r\nEnd Sub\r\n");
        first.Project.AddModule(fresh);
        Crash(first);

        var second = new Session();
        var bus = new EventBus();
        var offers = Offers(second, bus);
        await second.Service.OpenProject(vbp);
        bus.Subscribe<ApplyAllUnsavedChangesEvent>(_ => Edit(second, "TypedNow"));
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        CodeOf(second).Should().Contain("TypedNow");
        Path.GetFileName(Module(second.Project, "Module1").AbsolutePath).Should().Be("Module1.bas");
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Module1.bas");
        offers.WaitingCount.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task Work_that_isn_t_saved_stays_in_a_group_s_project_too()
    {
        var vbp = WriteProject(dir);
        await Opened(vbp);
        await CrashedWith(vbp, "FromBefore");
        File.WriteAllText(Path.Join(dir, "Other.vbp"), "Type=Exe\r\nName=\"Other\"\r\n");
        var group = Path.Join(dir, "Named.vbg");
        File.WriteAllText(group, "VBGROUP 5.0\r\nProject=Other.vbp\r\nProject=Test.vbp\r\nStartupProject=Test.vbp\r\n");

        var second = new Session(realManager: true);
        var offers = Offers(second);
        await second.Service.OpenProject(group);
        var module = Module(second.Manager.LoadedProjects.Single(p => p.Name == "Test"), "Module1");
        module.UpdateCode("Public Sub TypedNow()\r\nEnd Sub\r\n");
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        module.Code.Should().Contain("TypedNow");
        offers.WaitingCount.Should().Be(1);
        (await second.Service.SaveModule(module, saveAs: false)).Should().BeTrue();
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();
        module.Code.Should().Contain("FromBefore");
        offers.WaitingCount.Should().Be(0);
        second.Manager.LoadedProjects.Should().HaveCount(2);
    }

    [AvaloniaFact]
    public async Task Text_typed_into_the_project_s_own_file_stays_too()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var tab = ProjectTab(first);
        tab.Document.Text += "Title=\"FromBefore\"\r\n";
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        answers.Enqueue(Later);
        await offers.OfferForAsync(second.Project);
        var now = ProjectTab(second);
        now.Document.Text += "Title=\"TypedNow\"\r\n";
        answers.Enqueue(Restore);
        await offers.ShowPendingAsync();

        now.Document.Text.Should().Contain("TypedNow").And.NotContain("FromBefore");
        messages.Should().Equal("Str.Dialog.Recovery.Unsaved: Test.vbp");
        offers.WaitingCount.Should().Be(1);
    }

    // A group file, perhaps from a download, put OutsideTheGroup\Test.vbp outside its own folder, and nobody has agreed to write there.
    // The run that asked has ended, so only the backup can say so (#6030).
    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public Task A_group_s_project_restored_alone_still_asks_before_its_file_is_saved_outside_the_group(bool listed, bool olderBackup) =>
        RestoreAloneAndSave(listed, olderBackup, shortName: false);

    // A project opened by a short path keeps it, and so does its backup.
    [AvaloniaFact(Skip = "No short names here", SkipUnless = nameof(HasShortNames))]
    public Task A_group_s_project_backed_up_under_a_short_name_still_asks() =>
        RestoreAloneAndSave(listed: true, olderBackup: false, shortName: true);

    // Whether a folder made in the temporary directory gets a short name, which GetFullPath expands.
    public static bool HasShortNames { get; } = FindsShortNames();

    private static bool FindsShortNames()
    {
        if (!OperatingSystem.IsWindows())
            return false;
        var parent = Directory.CreateTempSubdirectory("hexide-short-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Join(parent, "OutsideTheGroup"));
            var shortPath = Path.Join(parent, "OUTSID~1");
            return Directory.Exists(shortPath) && Path.GetFullPath(shortPath).EndsWith("OutsideTheGroup", StringComparison.Ordinal);
        }
        finally { Directory.Delete(parent, true); }
    }

    private async Task RestoreAloneAndSave(bool listed, bool olderBackup, bool shortName)
    {
        var vbp = WriteProject(Path.Join(dir, "OutsideTheGroup"));
        var groupFile = Path.Join(dir, "G", "G.vbg");
        Directory.CreateDirectory(Path.Join(dir, "G"));
        File.WriteAllText(Path.Join(dir, "G", "Inner.vbp"), "Type=Exe\r\nName=\"Inner\"\r\n");
        File.WriteAllText(groupFile, "VBGROUP 5.0\r\nProject=..\\OutsideTheGroup\\Test.vbp\r\nStartupProject=Inner.vbp\r\n");
        var first = new Session(realManager: true);
        await first.Service.OpenProject(listed ? groupFile : vbp);
        Module(first.Manager.LoadedProjects.Single(p => p.Name == "Test"), "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var run = Crash(first);
        var record = Path.Join(run, "run.json");
        var json = JsonNode.Parse(File.ReadAllText(record))!;
        if (olderBackup)
            json["projects"]![0]!.AsObject().Remove("listedBy").Should().BeTrue();
        if (shortName)
            json["projects"]![0]!["path"] = Path.Join(dir, "OUTSID~1", "Test.vbp");
        File.WriteAllText(record, json.ToJsonString());

        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>() + ": {0}");
        strings.GetString("Str.Dialog.SaveOutside.Prompt").Returns("Str.Dialog.SaveOutside.Prompt: {0} | {1} | {2}");
        var second = new Session(realManager: true, strings: strings,
            outsideSaves: new OutsideSaveConsent(() => new HexIDE.Addins.ConsentStore(Path.Join(dir, "consent.json"))));
        var asked = new List<string>();
        second.Windows.MessageBox(default!).ReturnsForAnyArgs(ci =>
        {
            asked.Add(ci.ArgAt<string>(0));
            return MessageBoxResult.No;
        });
        answers.Enqueue(Restore);
        await Offers(second).ShowPendingAsync();
        var restored = second.Manager.LoadedProjects.Should().ContainSingle().Subject;
        Module(restored, "Module1").Code.Should().Contain("Edited");
        var before = File.ReadAllBytes(vbp);
        restored.Description = "saved after the crash";

        await second.Service.SaveProject(restored, saveAs: false);

        if (listed && !olderBackup)
        {
            asked.Should().ContainSingle().Which.Should().StartWith("Str.Dialog.SaveOutside.Prompt").And.Contain(vbp).And.Contain("G.vbg");
            File.ReadAllBytes(vbp).Should().Equal(before, "the answer was No");
            // Restored and lost again, the next backup still says so.
            second.Service.CaptureUnsavedWork().Single().ListedBy.Should().Be(Path.GetFullPath(groupFile));
        }
        else
        {
            asked.Should().BeEmpty("no group is known to have listed it");
            File.ReadAllText(vbp).Should().Contain("saved after the crash");
        }
    }

    // A group opened since says where the project is now, whatever the backup says.
    [Fact]
    public async Task A_listing_seen_in_this_session_stands_over_the_backup_s()
    {
        var vbp = WriteProject(Path.Join(dir, "G"));
        var groupFile = Path.Join(dir, "G", "G.vbg");
        File.WriteAllText(Path.Join(dir, "G", "Inner.vbp"), "Type=Exe\r\nName=\"Inner\"\r\n");
        File.WriteAllText(groupFile, "VBGROUP 5.0\r\nProject=Test.vbp\r\nStartupProject=Inner.vbp\r\n");
        var session = new Session(realManager: true);
        await session.Service.OpenProject(groupFile);
        await session.Service.UnloadProject(session.Manager.LoadedProjects.Single(p => p.Name == "Inner"));

        session.Service.RecoveredListing(vbp, Path.Join(dir, "Elsewhere", "E.vbg"));

        Module(session.Manager.LoadedProjects.Single(), "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        session.Service.CaptureUnsavedWork().Single().ListedBy.Should().Be(Path.GetFullPath(groupFile));
    }

    public static bool HasAwayShortName => CanLinkAway && HexIDE.Tests.Projects.ShareShortNameGuardTests.HasShareShortName;

    // The capture runs on a timer, so it mustn't expand a short name through a folder that became a link to another computer:
    // that asks the computer. This one's admin share stands in for it, where a name that was expanded reads differently.
    [Fact(Skip = @"Needs links, and the admin share with its short name, \\localhost\C$\PROGRA~1", SkipUnless = nameof(HasAwayShortName))]
    public async Task A_capture_expands_no_short_name_in_the_group_files_path_through_a_link_off_this_computer()
    {
        Directory.CreateSymbolicLink(Path.Join(dir, "L"), @"\\localhost\C$");
        var vbp = WriteProject(dir);
        var groupFile = Path.Join(dir, "L", "PROGRA~1", "G.vbg");
        Path.GetFullPath(groupFile).Should().NotContain("PROGRA~1", "or an expanded name can't be told from one left alone");
        var session = await Opened(vbp);
        session.Service.RecoveredListing(vbp, groupFile);
        Module(session.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");

        session.Service.CaptureUnsavedWork().Single().ListedBy.Should().EndWith(Path.Join("L", "PROGRA~1", "G.vbg"));
    }

    [Fact]
    public async Task A_capture_whose_listing_group_alone_changed_is_written_again()
    {
        var first = await Opened(WriteProject(dir));
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var capture = first.Service.CaptureUnsavedWork().Single();

        capture.ListedBy.Should().BeNull();
        RecoveryRun.Fingerprint([capture with { ListedBy = Path.Join(dir, "G.vbg") }]).Should().NotBe(RecoveryRun.Fingerprint([capture]));
    }

    [Fact]
    public async Task The_file_menu_says_so_when_nothing_is_waiting()
    {
        var offers = Offers(new Session());

        await offers.ShowPendingAsync();

        shown.Should().BeEmpty();
        messages.Should().ContainSingle(m => m.StartsWith("Str.Dialog.Recovery.Nothing"));
    }

    [Vb6Format]
    [Fact]
    public async Task A_restore_that_cannot_be_made_keeps_the_work_and_says_so()
    {
        var first = new Session();
        first.Loaded.Add(TestHelpers.CreateProjectWithForm("Scratch"));
        var run = Crash(first);
        var renderedAt = RecoveryRun.Read(run)!.Projects.Single().RenderedAt;
        var occupied = Path.GetDirectoryName(renderedAt)!;
        Directory.CreateDirectory(occupied);
        File.WriteAllText(Path.Join(occupied, "someone-else.txt"), "not ours");
        try
        {
            var second = new Session();
            var offers = Offers(second);
            answers.Enqueue(Restore);

            (await offers.OfferAtStartAsync()).Should().BeFalse();

            second.Loaded.Should().BeEmpty();
            messages.Should().ContainSingle(m => m.StartsWith("Str.Dialog.Recovery.Failed"));
            shown.Single().Items.Should().ContainSingle("the work stays on the list to try again or discard");
            offers.WaitingCount.Should().Be(1);
            Directory.Exists(run).Should().BeTrue();
            File.ReadAllText(Path.Join(occupied, "someone-else.txt")).Should().Be("not ours");
        }
        finally
        {
            Directory.Delete(occupied, recursive: true);
        }
    }

    [Fact]
    public async Task A_saved_form_s_companion_comes_back_with_it()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        first.Project.Forms[0].Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 1, 2, 3, 4 });
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);

        second.Project.Forms[0].Components[0].GetPropertyOrDefault(VBProperties.IconProperty)
            .Should().Equal([1, 2, 3, 4], "the form's binary companion is backed up and read back with its text");
        File.Exists(Path.Join(dir, "Form1.frx")).Should().BeFalse("only a save writes the companion");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_companion_only_edit_is_recovered(bool editModule)
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var form = first.Project.Forms[0];
        form.Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 1, 2, 3, 4 });
        (await first.Service.SaveForm(form, saveAs: false)).Should().BeTrue();
        form.Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 5, 6, 7, 8 });
        if (editModule)
            Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var run = Crash(first);

        var backup = RecoveryRun.Read(run)!.Projects.Single().Documents.Single(d => d.Name == "Form1");
        File.ReadAllText(Path.Join(run, backup.File!)).ReplaceLineEndings()
            .Should().Be(File.ReadAllText(Path.Join(dir, "Form1.frm")).ReplaceLineEndings());
        var companion = File.ReadAllBytes(Path.Join(dir, "Form1.frx"));
        File.ReadAllBytes(Path.Join(run, backup.Companion!)).Should().NotEqual(companion);

        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);

        shown.Should().ContainSingle();
        second.Project.Forms[0].Components[0].GetPropertyOrDefault(VBProperties.IconProperty).Should().Equal([5, 6, 7, 8]);
        if (editModule)
            Module(second.Project, "Module1").Code.Should().Contain("Public Sub Edited()");
        File.ReadAllBytes(Path.Join(dir, "Form1.frx")).Should().Equal(companion, "the restored icon is still unsaved");
        Directory.Exists(run).Should().BeFalse();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task A_saved_form_warns_when_its_companion_changed_on_disk(bool editText, bool changedOnDisk)
    {
        var (vbp, first, companion) = await OpenWithAnIcon();
        var form = first.Project.Forms.Single();
        if (editText)
            form.UpdateCode("' recovered\r\n");
        else
            form.Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 5, 6, 7, 8 });
        Crash(first);
        if (changedOnDisk)
            ChangeLastByte(companion, 9);

        var second = new Session();
        Offers(second, second.Bus);
        await second.Service.OpenProject(vbp);

        shown.Should().ContainSingle().Which.Items.Should().ContainSingle().Which.ChangedOnDisk
            .Should().Be(changedOnDisk ? "Str.Dialog.Recovery.ChangedOnDisk: Form1" : null);
    }

    // #7739: a moved project's files were looked for in the folder it had left, so no change was ever named.
    [Theory]
    [InlineData("Form1.frm", "Form1")]
    [InlineData("Form1.frx", "Form1")]
    [InlineData("Module1.bas", "Module1")]
    [InlineData(null, null)]
    public async Task A_moved_project_warns_when_a_file_changed_on_disk_in_its_new_folder(string? changed, string? named)
    {
        var original = Path.Join(dir, "A");
        var first = await Opened(WriteProject(original));
        var form = first.Project.Forms.Single();
        form.Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 1, 2, 3, 4 });
        (await first.Service.SaveForm(form, saveAs: false)).Should().BeTrue();
        form.Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 5, 6, 7, 8 });
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        var moved = Path.Join(dir, "B");
        Directory.Move(original, moved);
        if (changed == "Form1.frx")
            ChangeLastByte(Path.Join(moved, changed), 9);
        else if (changed is not null)
            File.AppendAllText(Path.Join(moved, changed), "' changed outside\r\n");

        var second = new Session();
        Offers(second, second.Bus);
        await second.Service.OpenProject(Path.Join(moved, "Test.vbp"));

        var item = shown.Should().ContainSingle().Which.Items.Should().ContainSingle().Which;
        item.Origin.Should().StartWith("Str.Dialog.Recovery.MovedFrom");
        item.ChangedOnDisk.Should().Be(named is null ? null : "Str.Dialog.Recovery.ChangedOnDisk: " + named);
    }

    [Fact]
    public async Task An_outside_companion_edit_is_named_even_when_the_backup_clears_the_icon()
    {
        var (vbp, first, companion) = await OpenWithAnIcon();
        first.Project.Forms.Single().Components[0].SetProperty(VBProperties.IconProperty, null);
        var run = Crash(first);
        RecoveryRun.Read(run)!.Projects.Single().Documents.Single(d => d.Name == "Form1").Companion.Should().BeNull();
        ChangeLastByte(companion, 9);

        var second = new Session();
        Offers(second, second.Bus);
        await second.Service.OpenProject(vbp);

        shown.Should().ContainSingle().Which.Items.Should().ContainSingle().Which.ChangedOnDisk
            .Should().Be("Str.Dialog.Recovery.ChangedOnDisk: Form1");
    }

    [Theory]
    [InlineData("UserControl", "ctl", "ctx")]
    [InlineData("PropertyPage", "pag", "pgx")]
    public async Task A_designer_modules_companion_is_compared_with_its_load_baseline(string kind, string extension, string binary)
    {
        var vbp = WriteProject(dir);
        var fileName = "Designer1." + extension;
        var companionName = "Designer1." + binary;
        var companion = Path.Join(dir, companionName);
        File.AppendAllText(vbp, $"{kind}={fileName}\r\n");
        File.WriteAllText(Path.Join(dir, fileName), Source(kind, "Designer1", Citation(companionName)));
        File.WriteAllBytes(companion, CompanionTextReadTests.Record);
        var first = new Session();
        first.Service.HostAnsi = Japanese;
        await first.Service.OpenProject(vbp);
        var module = Module(first.Project, "Designer1");
        Label(module.FormPart!).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
        (first.Store.TryGet(companion)?.Hash).Should().Be(FileHasher.Hash(CompanionTextReadTests.Record));
        module.UpdateCode(module.Code + "\r\n' recovered\r\n");
        ChangeLastByte(companion, (byte)'B');
        Crash(first);

        var second = new Session();
        second.Service.HostAnsi = Japanese;
        Offers(second, second.Bus);
        await second.Service.OpenProject(vbp);

        shown.Should().ContainSingle().Which.Items.Should().ContainSingle().Which.ChangedOnDisk
            .Should().Be("Str.Dialog.Recovery.ChangedOnDisk: Designer1");
    }

    [Fact]
    public async Task An_older_backup_ignores_companion_changes_and_restores_in_a_group()
    {
        var (vbp, first, companion) = await OpenWithAnIcon();
        first.Project.Forms.Single().Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 5, 6, 7, 8 });
        var run = Crash(first);
        var recordPath = Path.Join(run, "run.json");
        var record = JsonNode.Parse(File.ReadAllText(recordPath))!;
        record["projects"]![0]!["documents"]![0]!.AsObject().Remove("companionDiskBaseline");
        File.WriteAllText(recordPath, record.ToJsonString());
        ChangeLastByte(companion, 9);
        var outside = File.ReadAllBytes(companion);

        File.WriteAllText(Path.Join(dir, "Other.vbp"), "Type=Exe\r\nName=\"Other\"\r\n");
        var groupPath = Path.Join(dir, "Named.vbg");
        File.WriteAllText(groupPath, "VBGROUP 5.0\r\nProject=Other.vbp\r\nProject=Test.vbp\r\nStartupProject=Test.vbp\r\n");
        var second = new Session(realManager: true);
        var offers = Offers(second);
        await second.Service.OpenProject(groupPath);
        var group = second.Manager.CurrentGroup!;
        var project = second.Manager.LoadedProjects.Single(p => p.AbsolutePath == vbp);
        string? warning = null;
        answers.Enqueue(dialog =>
        {
            warning = dialog.Items.Single().ChangedOnDisk;
            return Restore(dialog);
        });
        await offers.OfferForAsync(project);

        shown.Should().ContainSingle();
        warning.Should().BeNull();
        project.Forms.Single().Components[0].GetPropertyOrDefault(VBProperties.IconProperty).Should().Equal([5, 6, 7, 8]);
        File.ReadAllBytes(companion).Should().Equal(outside);
        Directory.Exists(run).Should().BeFalse();
        second.Manager.CurrentGroup.Should().BeSameAs(group);
        group.Name.Should().Be("Named");
        group.AbsolutePath.Should().Be(groupPath);
        second.Manager.LoadedProjects.Select(p => p.Name).Should().Equal("Other", "Test");
        second.Manager.StartupProject.Should().BeSameAs(project);
    }

    private async Task<(string Project, Session Session, string Companion)> OpenWithAnIcon()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        var form = first.Project.Forms.Single();
        form.Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 1, 2, 3, 4 });
        (await first.Service.SaveForm(form, saveAs: false)).Should().BeTrue();
        var companion = Path.Join(dir, FormCompanion);
        (first.Store.TryGet(companion)?.Hash).Should().Be(FileHasher.Hash(File.ReadAllBytes(companion)));
        return (vbp, first, companion);
    }

    private static void ChangeLastByte(string path, byte value)
    {
        var bytes = File.ReadAllBytes(path);
        bytes[^1] = value;
        File.WriteAllBytes(path, bytes);
    }

    [Fact]
    public async Task A_backup_whose_companion_also_matches_is_not_offered_and_goes()
    {
        var vbp = WriteProject(dir);
        var first = await Opened(vbp);
        first.Project.Forms[0].Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 1, 2, 3, 4 });
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        var run = Crash(first);
        await first.Service.SaveProject(first.Project, saveAs: false);

        var backup = RecoveryRun.Read(run)!.Projects.Single().Documents.Single(d => d.Name == "Form1");
        File.ReadAllBytes(Path.Join(run, backup.Companion!)).Should().Equal(File.ReadAllBytes(Path.Join(dir, "Form1.frx")));

        var second = new Session();
        var offers = Offers(second);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);

        shown.Should().BeEmpty();
        Directory.Exists(run).Should().BeFalse();
        offers.WaitingCount.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saved_project_overlay_uses_the_snapshot_read_outcome_in_a_group(bool known)
    {
        var vbp = WriteProject(dir);
        var formPath = Path.Join(dir, FormFile);
        var source = Vb6TextFile.Encode(Source("Form", "Form1", "\"On disk\""), Japanese);
        File.WriteAllBytes(formPath, source);
        var first = new Session();
        first.Service.HostAnsi = Japanese;
        await first.Service.OpenProject(vbp);
        Label(first.Project.Forms.Single()).SetProperty(VBProperties.CaptionProperty, Caption);
        var run = Crash(first);
        if (!known)
        {
            var recordPath = Path.Join(run, "run.json");
            var record = JsonNode.Parse(File.ReadAllText(recordPath))!;
            record["projects"]![0]!["documents"]![0]!.AsObject().Remove("readByteForByte");
            File.WriteAllText(recordPath, record.ToJsonString());
        }

        File.WriteAllText(Path.Join(dir, "Other.vbp"), "Type=Exe\r\nName=\"Other\"\r\n");
        var groupPath = Path.Join(dir, "Named.vbg");
        File.WriteAllText(groupPath, "VBGROUP 5.0\r\nProject=Other.vbp\r\nProject=Test.vbp\r\nStartupProject=Test.vbp\r\n");
        var second = new Session(realManager: true);
        second.Service.HostAnsi = Japanese;
        var offers = Offers(second);
        await second.Service.OpenProject(groupPath);
        var group = second.Manager.CurrentGroup!;
        var project = second.Manager.LoadedProjects.Single(p => p.Name == "Test");
        answers.Enqueue(Restore);

        await offers.OfferForAsync(project);

        shown.Should().ContainSingle();
        Directory.Exists(run).Should().BeFalse();
        var form = project.Forms.Single();
        if (known)
            CheckCaption(form);
        else
        {
            CheckRefusal(form);
            form.ReadByteForByte.Should().BeNull();
        }
        File.ReadAllBytes(formPath).Should().Equal(source);
        second.Manager.CurrentGroup.Should().BeSameAs(group);
        group.Name.Should().Be("Named");
        group.AbsolutePath.Should().Be(groupPath, "the group remains saved");
        second.Manager.LoadedProjects.Select(p => p.Name).Should().Equal("Other", "Test");
        second.Manager.StartupProject.Should().BeSameAs(project);
    }

    [Vb6Format]
    [Fact]
    public async Task A_never_saved_form_s_companion_comes_back_with_it()
    {
        var first = new Session();
        var project = TestHelpers.CreateProjectWithForm("Scratch");
        project.Forms[0].Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 5, 6, 7, 8 });
        first.Loaded.Add(project);
        Crash(first);

        var second = new Session();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        (await offers.OfferAtStartAsync()).Should().BeTrue();

        second.Project.Forms[0].Components[0].GetPropertyOrDefault(VBProperties.IconProperty).Should().Equal([5, 6, 7, 8]);
    }

    // --- A never-saved project's files that were on disk already (#8639) ---

    /// <summary>A first session with a never-saved project that holds the files named, added from disk.</summary>
    private static async Task<(Session Session, ProjectDefinition Project)> NeverSavedWith(params string[] files)
    {
        var session = new Session();
        var project = new ProjectDefinition(VBProjectType.EXE, "Fresh");
        session.Loaded.Add(project);
        foreach (var file in files)
        {
            object? added = file.EndsWith(".frm", StringComparison.Ordinal)
                ? (await session.Service.AddExistingForm(project, file)).Document
                : (await session.Service.AddExistingModule(project, file, ModuleKind.StandardModule)).Document;
            added.Should().NotBeNull();
        }
        return (session, project);
    }

    private static void RenameForm(FormDefinition form, string name)
    {
        form.Components[0].SetProperty(VBProperties.NameProperty, name);
        form.NotifyRootPropertiesChanged();
        form.UpdateCode($"Attribute VB_Name = \"{name}\"\r\n");
    }

    /// <summary>Another session starts and restores what is offered.</summary>
    private async Task<(Session Session, RecoveryOffers Offers)> RestoredAtStart()
    {
        var session = new Session();
        var offers = Offers(session);
        answers.Enqueue(Restore);
        (await offers.OfferAtStartAsync()).Should().BeTrue("there is a project to work in");
        shown.Should().ContainSingle();
        return (session, offers);
    }

    /// <summary>What a project holds, a line for each member: its name, the file it belongs to, and its procedures.</summary>
    private static IEnumerable<string> Held(ProjectDefinition project) => project.Forms.Select(f => (f.Name, f.AbsolutePath, f.Code))
        .Concat(project.Modules.Select(m => (m.Name, m.AbsolutePath, m.Code)))
        .Select(m => $"{m.Name} in {(m.AbsolutePath is { } path ? Path.GetFileName(path) : "no file")}: "
            + string.Join(" ", System.Text.RegularExpressions.Regex.Matches(m.Code, @"Public Sub (\w+)").Select(match => match.Groups[1].Value)));

    [Vb6Format]
    [Theory]
    [InlineData(false, false, false, "Module1 in Module1.bas: Edited")]
    [InlineData(false, true, false, "Tools in Module1.bas: Edited")]
    [InlineData(false, false, true, "Module1 in no file: Edited")]
    [InlineData(false, true, true, "Tools in no file: Edited")]
    [InlineData(true, false, false, "Form1 in Form1.frm: Edited")]
    [InlineData(true, true, false, "frmMain in Form1.frm: Edited")]
    [InlineData(true, false, true, "Form1 in no file: Edited")]
    [InlineData(true, true, true, "frmMain in no file: Edited")]
    public async Task A_never_saved_project_s_files_keep_their_unsaved_work(bool isForm, bool renamed, bool fileGone, string expected)
    {
        WriteProject(dir);
        var file = Path.Join(dir, isForm ? "Form1.frm" : "Module1.bas");
        var (first, project) = await NeverSavedWith(file);
        if (isForm)
        {
            if (renamed)
                RenameForm(project.Forms[0], "frmMain");
            project.Forms[0].UpdateCode(project.Forms[0].Code + "Public Sub Edited()\r\nEnd Sub\r\n");
        }
        else
        {
            project.Modules[0].UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
            if (renamed)
                project.Modules[0].Name = "Tools";
        }
        var run = Crash(first);
        if (fileGone)
            File.Delete(file);
        var onDisk = FilesIn(dir);

        var (second, offers) = await RestoredAtStart();

        Held(second.Project).Should().Equal(expected);
        messages.Should().BeEmpty();
        (offers.WaitingCount, Directory.Exists(run)).Should().Be((0, false), "all of it has a place, so the backup can go");
        FilesIn(dir).Should().BeEquivalentTo(onDisk, "only a save writes a file");
        second.Service.CaptureUnsavedWork().Single().Documents.Single().Content.Should().NotBeNull("it's unsaved, as it was");
        if (!fileGone)
        {
            (isForm ? await second.Service.SaveForm(second.Project.Forms[0], saveAs: false)
                : await second.Service.SaveModule(second.Project.Modules[0], saveAs: false)).Should().BeTrue();
            File.ReadAllText(file).Should().Contain($"VB_Name = \"{expected.Split(' ')[0]}\"").And.Contain("Public Sub Edited()");
        }
    }

    [Vb6Format]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_renamed_form_s_picture_comes_back_with_it(bool fileGone)
    {
        WriteProject(dir);
        var file = Path.Join(dir, "Form1.frm");
        var (first, project) = await NeverSavedWith(file);
        RenameForm(project.Forms[0], "frmMain");
        project.Forms[0].Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 5, 6, 7, 8 });
        Crash(first);
        if (fileGone)
            File.Delete(file);

        var (second, _) = await RestoredAtStart();

        Held(second.Project).Should().Equal(fileGone ? "frmMain in no file: " : "frmMain in Form1.frm: ");
        second.Project.Forms[0].Components[0].GetPropertyOrDefault(VBProperties.IconProperty).Should().Equal([5, 6, 7, 8]);
        messages.Should().BeEmpty();
    }

    [Vb6Format]
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Two_files_with_one_file_name_each_keep_their_own_work(bool firstGone, bool secondGone)
    {
        var (one, two) = (Path.Join(dir, "A", "Shared.bas"), Path.Join(dir, "B", "Shared.bas"));
        foreach (var (file, name) in new[] { (one, "First"), (two, "Second") })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, $"Attribute VB_Name = \"{name}\"\r\n");
        }
        var (first, project) = await NeverSavedWith(one, two);
        Module(project, "First").UpdateCode("Public Sub FromA()\r\nEnd Sub\r\n");
        Module(project, "Second").UpdateCode("Public Sub FromB()\r\nEnd Sub\r\n");
        // One that never had a file is backed up as Shared.bas too, after its name.
        var added = new ModuleDefinition(project, "Shared", ModuleKind.StandardModule);
        added.UpdateCode("Public Sub Fresh()\r\nEnd Sub\r\n");
        project.AddModule(added);
        Crash(first);
        if (firstGone)
            File.Delete(one);
        if (secondGone)
            File.Delete(two);

        var (second, _) = await RestoredAtStart();

        Held(second.Project).Should().BeEquivalentTo(
            $"First in {(firstGone ? "no file" : "Shared.bas")}: FromA",
            $"Second in {(secondGone ? "no file" : "Shared.bas")}: FromB",
            "Shared in no file: Fresh");
        if (!firstGone)
            Path.GetFullPath(Module(second.Project, "First").AbsolutePath!).Should().Be(Path.GetFullPath(one));
        if (!secondGone)
            Path.GetFullPath(Module(second.Project, "Second").AbsolutePath!).Should().Be(Path.GetFullPath(two));
        messages.Should().BeEmpty();
    }

    private static void SetCode(ProjectDefinition project, string name, string procedure)
    {
        var code = $"Public Sub {procedure}()\r\nEnd Sub\r\n";
        if (project.Forms.SingleOrDefault(f => f.Name == name) is { } form)
            form.UpdateCode($"Attribute VB_Name = \"{name}\"\r\n" + code);
        else
            Module(project, name).UpdateCode(code);
    }

    private static void Rename(ProjectDefinition project, string from, string to)
    {
        if (project.Forms.SingleOrDefault(f => f.Name == from) is { } form)
            RenameForm(form, to);
        else
            Module(project, from).Name = to;
    }

    // Add Form and Add Module give a new member the first name that is free, so it gets the renamed one's old name, which that
    // one's file still has. The loader then reads two members of one name.
    [Vb6Format]
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_new_member_with_a_renamed_one_s_old_name_keeps_its_own_work(bool isForm, bool fileGone)
    {
        WriteProject(dir);
        var (old, now) = isForm ? ("Form1", "frmMain") : ("Module1", "Tools");
        var file = Path.Join(dir, isForm ? "Form1.frm" : "Module1.bas");
        var (first, project) = await NeverSavedWith(file);
        Rename(project, old, now);
        SetCode(project, now, "FromTheFile");
        if (isForm)
            project.AddForm(new FormDefinition(project, FormComponentClass.Instance, old));
        else
            project.AddModule(new ModuleDefinition(project, old, ModuleKind.StandardModule));
        SetCode(project, old, "Fresh");
        var run = Crash(first);
        if (fileGone)
            File.Delete(file);
        var onDisk = FilesIn(dir);

        var (second, _) = await RestoredAtStart();

        Held(second.Project).Should().BeEquivalentTo(
            $"{now} in {(fileGone ? "no file" : Path.GetFileName(file))}: FromTheFile",
            $"{old} in no file: Fresh");
        messages.Should().BeEmpty();
        Directory.Exists(run).Should().BeFalse();
        FilesIn(dir).Should().BeEquivalentTo(onDisk);
    }

    [Vb6Format]
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    public async Task Two_members_that_changed_names_with_each_other_keep_their_own_work(bool isForm, bool firstGone, bool secondGone)
    {
        WriteProject(dir);
        var kind = isForm ? "Form" : "Module";
        var extension = isForm ? ".frm" : ".bas";
        if (isForm)
            File.WriteAllText(Path.Join(dir, "Form2.frm"), File.ReadAllText(Path.Join(dir, "Form1.frm")).Replace("Form1", "Form2"));
        var (one, two) = (Path.Join(dir, kind + "1" + extension), Path.Join(dir, kind + "2" + extension));
        var (first, project) = await NeverSavedWith(one, two);
        Rename(project, kind + "1", "Between");
        Rename(project, kind + "2", kind + "1");
        Rename(project, "Between", kind + "2");
        SetCode(project, kind + "2", "FromTheFirstFile");
        SetCode(project, kind + "1", "FromTheSecondFile");
        var run = Crash(first);
        if (firstGone)
            File.Delete(one);
        if (secondGone)
            File.Delete(two);

        var (second, _) = await RestoredAtStart();

        Held(second.Project).Should().BeEquivalentTo(
            $"{kind}2 in {(firstGone ? "no file" : Path.GetFileName(one))}: FromTheFirstFile",
            $"{kind}1 in {(secondGone ? "no file" : Path.GetFileName(two))}: FromTheSecondFile");
        messages.Should().BeEmpty();
        Directory.Exists(run).Should().BeFalse();
    }

    [Vb6Format]
    [Fact]
    public async Task A_backup_whose_text_found_no_place_is_kept_and_the_file_named()
    {
        var (first, project) = await NeverSavedWith();
        var added = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        added.UpdateCode("Public Sub Typed()\r\nEnd Sub\r\n");
        project.AddModule(added);
        var backup = first.Service.CaptureUnsavedWork().Single();
        // Of a kind this build doesn't know, as a newer one could write it.
        backup = backup with
        {
            Documents = [.. backup.Documents, new UnsavedDocument("Report1", "Report", null, new Vb6TextEncoding(1252), new UnsavedFile("Report1.dsr", "text"))],
            ProjectFileEdit = new UnsavedFile("Fresh.vbp", "typed"),
        };
        var run = RecoveryRun.Begin(root, Environment.ProcessId, LongAgo);
        run.Write([backup], DateTime.UtcNow);

        var (second, offers) = await RestoredAtStart();

        Held(second.Project).Should().Equal("Module1 in no file: Typed");
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Report1.dsr, Fresh.vbp");
        shown.Single().Items.Should().BeEmpty("its project is open now, and restoring it again there would open it twice");
        offers.WaitingCount.Should().Be(1, "it's still under File > Recover Unsaved Work");
        Directory.EnumerateFiles(run.Folder, "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith("Report1.dsr", StringComparison.Ordinal)
                || f.EndsWith("Fresh.vbp", StringComparison.Ordinal)).Select(File.ReadAllText).Should().Contain(["text", "typed"]);
    }

    [Fact]
    public async Task A_backup_naming_a_folder_outside_the_temporary_directory_is_not_written_to()
    {
        var outside = Path.Join(Path.GetPathRoot(Path.GetFullPath(Path.GetTempPath())),
            "hexide-not-temp-" + Guid.NewGuid().ToString("N"));
        var backup = new UnsavedProject("Scratch", null, null, new Vb6TextEncoding(1252),
            new UnsavedFile("Scratch.vbp", "Type=Exe\r\nName=\"Scratch\"\r\n"), [], Path.Join(outside, "Scratch.vbp"));

        var restored = await new Session().Service.RestoreUnsavedProject(backup, []);

        restored.Should().BeNull();
        Directory.Exists(outside).Should().BeFalse();
    }

    // Rebuilding a never-saved project reads a member with a file of its own from that file, and asked File.Exists about
    // its path before the load and again after it. The member's folder can have become a link to another computer while the
    // IDE was down: measured for #6908 with a SYN to port 445 as Restore went on, and the UI thread blocked in File.Exists
    // under RestoreUnsavedProject. The stand-in is #6906's: a link to C:\ whose C:\PROGRA~1 the walk can't read. On main,
    // File.Exists is asked about the member's path through the link.
    public static bool CanStandInForARestore => HexIDE.Tests.Projects.PostLoadLinkReachTests.CanStandIn
        && Directory.EnumerateFiles(@"C:\PROGRA~1").Any();

    [Vb6Format]
    [Fact(Skip = @"Needs symbolic links on Windows, C:\PROGRA~1 as a short name, and a file in it",
        SkipUnless = nameof(CanStandInForARestore))]
    public async Task A_never_saved_projects_member_through_a_link_off_this_computer_is_not_asked_about()
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        try
        {
            Directory.CreateSymbolicLink(Path.Join(dir, "L"), @"C:\");
            var linked = Path.Join(dir, @"L\PROGRA~1", Path.GetFileName(Directory.EnumerateFiles(@"C:\PROGRA~1").First()));
            var local = Path.Join(dir, "Module2.bas");
            File.WriteAllText(local, "Attribute VB_Name = \"Module2\"\r\nPublic Sub OnDisk()\r\nEnd Sub\r\n");
            var encoding = new Vb6TextEncoding(1252);
            var backup = new UnsavedProject("Scratch", null, null, encoding,
                new UnsavedFile("Scratch.vbp", $"Type=Exe\r\nModule=Module1; {linked}\r\nModule=Module2; {local}\r\nName=\"Scratch\"\r\n"),
                [
                    new UnsavedDocument("Module1", nameof(ModuleKind.StandardModule), linked, encoding,
                        new UnsavedFile("Module1.bas", "Attribute VB_Name = \"Module1\"\r\nPublic Sub Unsaved()\r\nEnd Sub\r\n")),
                    new UnsavedDocument("Module2", nameof(ModuleKind.StandardModule), local, encoding,
                        new UnsavedFile("Module2.bas", "Attribute VB_Name = \"Module2\"\r\nPublic Sub Edited()\r\nEnd Sub\r\n")),
                ],
                Path.Join(dir, "hexide-6908-" + Guid.NewGuid().ToString("N"), "Scratch.vbp"));
            var session = new Session();
            var asked = new List<string>();
            session.Service.FileExists = path =>
            {
                asked.Add(path);
                return File.Exists(path);
            };
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(@"C:\PROGRA~1", StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributesOf(path);

            var restored = await session.Service.RestoreUnsavedProject(backup, []);

            asked.Should().NotContain(linked, "the member's file leads off this computer, so it isn't asked about");
            asked.Should().Contain(local, "a member whose file stays on this computer is still read from it");
            restored!.Modules.Single(m => m.Name == "Module2").Code.Should().Contain("Public Sub Edited()",
                "it takes its backup after the load");
            var unsaved = restored.Modules.Single(m => m.Name == "Module1");
            unsaved.Code.Should().Contain("Public Sub Unsaved()", "its text is in the backup, whatever became of its file (#8639)");
            unsaved.AbsolutePath.Should().BeNull();
            restored.PreservedItemLines.Should().ContainSingle("the line of a member the load refused stays").Which.Should().Contain(linked);
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
        }
    }

    [Vb6Format]
    [Theory(Skip = "Windows network paths", SkipWhen = nameof(NotOnWindows))]
    [InlineData("PROJEC~1")]
    [InlineData("Projects")]
    public async Task A_never_saved_projects_member_on_another_computer_comes_back_without_asking_about_it(string folder)
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        var asked = new List<string>();
        try
        {
            var share = $@"\\host.invalid\share\{folder}\Module1.bas";
            var encoding = new Vb6TextEncoding(1252);
            var backup = new UnsavedProject("Scratch", null, null, encoding,
                new UnsavedFile("Scratch.vbp", $"Type=Exe\r\nModule=Module1; {share}\r\nName=\"Scratch\"\r\n"),
                [new UnsavedDocument("Module1", nameof(ModuleKind.StandardModule), share, encoding,
                    new UnsavedFile("Module1.bas", "Attribute VB_Name = \"Module1\"\r\nPublic Sub Unsaved()\r\nEnd Sub\r\n"))],
                Path.Join(dir, "hexide-8639-" + Guid.NewGuid().ToString("N"), "Scratch.vbp"));
            var session = new Session();
            session.Service.FileExists = path =>
            {
                asked.Add(path);
                return !path.StartsWith('\\') && File.Exists(path);
            };
            HexIDE.IO.LocalPath.Attributes = path =>
            {
                asked.Add(path);
                return path.StartsWith('\\') ? throw new IOException("stands in for a computer that isn't contacted") : attributesOf(path);
            };
            var unplaced = new List<string>();

            var restored = await session.Service.RestoreUnsavedProject(backup, unplaced);

            asked.Should().NotContain(path => path.Contains("host.invalid", StringComparison.Ordinal));
            var module = restored!.Modules.Single();
            module.Code.Should().Contain("Public Sub Unsaved()");
            module.AbsolutePath.Should().BeNull();
            unplaced.Should().BeEmpty();
            restored.PreservedItemLines.Should().ContainSingle("the line of a member the load refused stays").Which.Should().Contain("host.invalid");
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
        }
    }

    // --- A download mark through a crash (#7619) ---
    //
    // A backup records whether each document's code was to keep a download mark. Code a restore puts back from its backup
    // with no file of its own is then asked about as downloaded until a Yes allows it, and the file a save gives it carries a
    // mark. Linux has no mark the system writes, so the first session's marks come from a stand-in, as CodeTrust takes one;
    // a mark on a saved file is read for real where the platform has one.

    // A session whose code trust takes the files named as marked, and no other.
    private static Session Trusting(params string[] marked) => new(trust: session => new CodeTrust(session.Windows,
        Substitute.For<ILocalizationService>(), path => marked.Any(file => HexIDE.IO.HostFilePath.Comparer.Equals(
            HexIDE.IO.LocalPath.Comparable(file), HexIDE.IO.LocalPath.Comparable(path))), session.Store));

    private static IReadOnlyList<string> AskedAbout(Session session, ProjectDefinition project) =>
        session.Trust!.Unapproved(project).Select(file => Path.GetFileName(file.Path)).ToList();

    private static void Forget(string run, string field)
    {
        var recordPath = Path.Join(run, "run.json");
        var record = JsonNode.Parse(File.ReadAllText(recordPath))!;
        foreach (var document in record["projects"]![0]!["documents"]!.AsArray())
            document!.AsObject().Remove(field);
        File.WriteAllText(recordPath, record.ToJsonString());
    }

    // A first session of the saved project, with Module1 marked or not, and Module1 edited and captured.
    private async Task<(string Vbp, string Module1, string Run)> CrashedWithModule1Edited(bool marked)
    {
        var vbp = WriteProject(dir);
        var module1 = Path.Join(dir, "Module1.bas");
        var first = await Opened(vbp, marked ? Trusting(module1) : Trusting());
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        return (vbp, module1, Crash(first));
    }

    // The second session opens the project and restores its backup.
    private async Task<Session> Restored(string vbp)
    {
        var second = Trusting();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(vbp);
        await offers.OfferForAsync(second.Project);
        return second;
    }

    [Fact]
    public async Task A_downloaded_module_whose_file_is_gone_comes_back_asked_about_and_marks_the_file_it_is_saved_to()
    {
        var (vbp, module1, _) = await CrashedWithModule1Edited(marked: true);
        File.Delete(module1);

        var second = await Restored(vbp);

        var module = Module(second.Project, "Module1");
        module.AbsolutePath.Should().BeNull("its file is gone, so it comes back from its backup with none");
        module.Code.Should().Contain("Public Sub Edited()");
        AskedAbout(second, second.Project).Should().Equal(["Module1.bas"], "its first run asks, naming the file it had");
        second.Trust!.ReachEvidence(second.Project).Should().NotBeEmpty("a language server not HexIDE's own waits too");

        var saved = Path.Join(dir, "Saved1.bas");
        second.Windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(saved);
        (await second.Service.SaveModule(module, saveAs: true)).Should().BeTrue();

        module.AbsolutePath.Should().Be(saved);
        AskedAbout(second, second.Project).Should().Equal(["Saved1.bas"], "the file it was saved to stands for its code");
        if (OperatingSystem.IsWindows())
        {
            DownloadMark.Read(saved).Should().NotBeNull("the save wrote a mark onto the new file");
            new CodeTrust(second.Windows, Substitute.For<ILocalizationService>()).Unapproved(second.Project)
                .Select(file => Path.GetFileName(file.Path)).Should().Equal(["Saved1.bas"], "a later session reads it and asks");
        }
    }

    // #7906: the project says it has the form, and whoever hears that asks. A language server not HexIDE's own must not be
    // told about it on the strength of an answer given before its record was made.
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task A_downloaded_form_that_comes_back_is_held_from_language_servers_as_soon_as_the_project_has_it()
    {
        var vbp = WriteProject(dir);
        var form1 = Path.Join(dir, "Form1.frm");
        var first = await Opened(vbp, Trusting(form1));
        first.Project.Forms.Single().UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        File.Delete(form1);
        var second = Trusting();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        await second.Service.OpenProject(vbp);
        var reach = new LanguageServerReach(() => second.Manager, second.Trust!, Substitute.For<ILocalizationService>(),
            new ProjectLspWorkspace(() => second.Manager));
        reach.MayTell(dir).Should().BeTrue("nothing in it is downloaded yet");
        var heard = new List<bool>();
        reach.Changed += () => heard.Add(reach.MayTell(dir));

        await offers.OfferForAsync(second.Project);

        var form = second.Project.Forms.Single();
        form.AbsolutePath.Should().BeNull();
        heard.Should().NotBeEmpty().And.NotContain(true);
        reach.MayTell(HexIDE.Lsp.DocumentWireName.For(form)).Should().BeFalse();
    }

    [Fact]
    public async Task An_unmarked_module_whose_file_is_gone_comes_back_with_nothing_to_ask_and_no_mark()
    {
        var (vbp, module1, _) = await CrashedWithModule1Edited(marked: false);
        File.Delete(module1);

        var second = await Restored(vbp);

        var module = Module(second.Project, "Module1");
        AskedAbout(second, second.Project).Should().BeEmpty();
        var saved = Path.Join(dir, "Saved1.bas");
        second.Windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(saved);
        (await second.Service.SaveModule(module, saveAs: true)).Should().BeTrue();
        DownloadMark.Read(saved).Should().BeNull("it came with no mark");
    }

    [Fact]
    public async Task Code_allowed_to_run_before_the_crash_comes_back_with_nothing_to_ask()
    {
        var vbp = WriteProject(dir);
        var module1 = Path.Join(dir, "Module1.bas");
        var first = await Opened(vbp, Trusting(module1));
        first.Windows.MessageBox(default!).ReturnsForAnyArgs(Task.FromResult(MessageBoxResult.Yes));
        (await first.Trust!.AskAsync("Test", first.Trust.Unapproved(first.Project))).Should().BeTrue();
        Module(first.Project, "Module1").UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        Crash(first);
        File.Delete(module1);

        var second = await Restored(vbp);

        AskedAbout(second, second.Project).Should().BeEmpty("a Yes before the crash allowed this code");
    }

    [Fact]
    public async Task Downloaded_code_restored_and_then_allowed_to_run_is_saved_with_no_mark()
    {
        var (vbp, module1, _) = await CrashedWithModule1Edited(marked: true);
        File.Delete(module1);
        var second = await Restored(vbp);
        second.Windows.MessageBox(default!).ReturnsForAnyArgs(Task.FromResult(MessageBoxResult.Yes));
        (await second.Trust!.AskAsync("Test", second.Trust.Unapproved(second.Project))).Should().BeTrue();

        var saved = Path.Join(dir, "Saved1.bas");
        second.Windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(saved);
        (await second.Service.SaveModule(Module(second.Project, "Module1"), saveAs: true)).Should().BeTrue();

        AskedAbout(second, second.Project).Should().BeEmpty("the Yes follows the code to its file");
        DownloadMark.Read(saved).Should().BeNull("a Yes allowed this code, so its save writes no mark");
    }

    [Fact]
    public async Task Downloaded_code_restored_and_crashed_again_before_a_save_is_still_asked_about()
    {
        var (vbp, module1, _) = await CrashedWithModule1Edited(marked: true);
        File.Delete(module1);
        var second = await Restored(vbp);
        Crash(second);

        var third = await Restored(vbp);

        Module(third.Project, "Module1").AbsolutePath.Should().BeNull();
        AskedAbout(third, third.Project).Should().Equal(["Module1.bas"], "the second backup recorded the member's own mark");
    }

    [Fact]
    public async Task Downloaded_code_restored_and_renamed_is_still_asked_about()
    {
        var (vbp, module1, _) = await CrashedWithModule1Edited(marked: true);
        File.Delete(module1);
        var second = await Restored(vbp);

        Module(second.Project, "Module1").Name = "Renamed";

        AskedAbout(second, second.Project).Should().Equal(["Module1.bas"], "a rename changes the member, not the object");
    }

    [Fact]
    public async Task Downloaded_code_restored_over_a_file_that_lost_its_mark_is_asked_about()
    {
        var (vbp, _, _) = await CrashedWithModule1Edited(marked: true);

        var second = await Restored(vbp);

        Module(second.Project, "Module1").AbsolutePath.Should().Be(Path.Join(dir, "Module1.bas"));
        AskedAbout(second, second.Project).Should().Equal(["Module1.bas"],
            "the backup's code was downloaded code, whatever its file carries now");
    }

    [Fact]
    public async Task An_older_builds_backup_put_back_with_no_file_is_taken_as_marked()
    {
        var (vbp, module1, run) = await CrashedWithModule1Edited(marked: false);
        Forget(run, "marked");
        File.Delete(module1);

        var second = await Restored(vbp);

        AskedAbout(second, second.Project).Should().Equal(["Module1.bas"], "a backup that doesn't say is taken as marked");
    }

    [Fact]
    public async Task An_older_builds_backup_over_its_file_goes_by_the_files_own_mark()
    {
        var (vbp, _, run) = await CrashedWithModule1Edited(marked: false);
        Forget(run, "marked");

        var second = await Restored(vbp);

        Module(second.Project, "Module1").Code.Should().Contain("Public Sub Edited()");
        AskedAbout(second, second.Project).Should().BeEmpty("the file was read, and carries no mark");
    }

    // A never-saved project's member is put back beside its project file when it has no file of its own. So the marked code
    // that comes back there is code an earlier restore put back with no file, which code trust keeps against the member.
    [Vb6Format]
    [Fact]
    public async Task Downloaded_code_with_no_file_in_a_never_saved_project_comes_back_asked_about()
    {
        var first = Trusting();
        var project = TestHelpers.CreateProjectWithForm("Scratch");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Public Sub FromOutside()\r\nEnd Sub\r\n");
        project.AddModule(module);
        first.Loaded.Add(project);
        // As a restore leaves code it put back from a marked backup with no file of its own.
        first.Trust!.Recovered(module, Path.Join(dir, "Module1.bas"), "untitled:Scratch/Module1.bas");
        Crash(first);

        var second = Trusting();
        var offers = Offers(second);
        answers.Enqueue(Restore);
        (await offers.OfferAtStartAsync()).Should().BeTrue();

        var restored = Module(second.Project, "Module1");
        restored.AbsolutePath.Should().BeNull("a never-saved project's members come back unsaved");
        restored.Code.Should().Contain("Public Sub FromOutside()");
        AskedAbout(second, second.Project).Should().Equal(["Module1.bas"]);
    }
}
