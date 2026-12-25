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
            ILocalizationService? strings = null, OutsideSaveConsent? outsideSaves = null)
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
                outsideSaves: outsideSaves, trust: (Trust = trust?.Invoke(this)));
        }

        public ProjectDefinition Project => Loaded.Single();

        /// <summary>The session's code trust, when the test gave it one (#7619).</summary>
        public CodeTrust? Trust { get; }
    }

    private RecoveryOffers Offers(Session session, IEventBus? bus = null, ContributedProjects? contributed = null, string? recoveryRoot = null)
    {
        var recovery = Substitute.For<IRecoveryService>();
        recovery.RunFolder.Returns(Path.Join(recoveryRoot ?? root, "this-run"));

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

        await tab.SaveAsync();
        File.ReadAllBytes(file).Should().Equal(Encoding.Latin1.GetBytes("Draft: caf\u00e9\n"));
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
            messages.Should().HaveCount(time).And.OnlyContain(m => m == "Str.Dialog.Recovery.Failed: " + (isForm ? "Form1.frm" : "Module1.bas"));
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
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Module1.bas");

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
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Form1.frm");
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
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Dial." + extension);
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
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Form1.frm");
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
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Module1.bas");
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
        messages.Should().Equal("Str.Dialog.Recovery.Failed: Test.vbp");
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
