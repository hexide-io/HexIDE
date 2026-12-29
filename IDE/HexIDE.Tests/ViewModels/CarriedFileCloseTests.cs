using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Dock.Model.Controls;
using Dock.Model.Core;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// Unsaved text in a file a project carries, such as a README, is asked about before its editor goes (#8285). The editor holds
/// the only copy, so closing the tab, the project or HexIDE used to throw it away without a word.
/// </summary>
public class CarriedFileCloseTests : IDisposable
{
    private enum Answer { Yes, No, Cancel, YesWithNothingTicked }

    private readonly string dir = Path.Combine(Path.GetTempPath(), "hexide-carried-close-" + Guid.NewGuid().ToString("N"));
    private readonly MainViewViewModel.DockFactory factory;
    private readonly DocumentDockService dock;
    private readonly ProjectManager projects;
    private readonly ProjectService service;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly List<string[]> asked = [];
    private readonly Queue<Answer> answers = new();
    private readonly List<string> messages = [];
    private ProjectDefinition project;

    public CarriedFileCloseTests()
    {
        Directory.CreateDirectory(dir);
        var bus = new EventBus();
        (factory, _) = DockFactoryTests.CreateFactory();
        factory.InitLayout(factory.CreateLayout());
        dock = new DocumentDockService(new DockFactoryReference { Value = factory }, bus);
        projects = new ProjectManager(Substitute.For<IEditorService>(), bus);
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            var prompt = (SaveChangesViewModel)call.Arg<IDialog>();
            asked.Add([.. prompt.ChangedFiles.Select(file => file.Name)]);
            prompt.SelectedFiles.Should().Equal(prompt.ChangedFiles, "every file listed starts ticked");
            switch (answers.Dequeue())
            {
                case Answer.Yes: prompt.Yes(); return Task.FromResult(true);
                case Answer.No: prompt.No(); return Task.FromResult(true);
                case Answer.YesWithNothingTicked: prompt.SelectedFiles.Clear(); prompt.Yes(); return Task.FromResult(true);
                default: prompt.Cancel(); return Task.FromResult(false);
            }
        });
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>())
            .ReturnsForAnyArgs(call =>
            {
                messages.Add(call.ArgAt<string>(0));
                return Task.FromResult(MessageBoxResult.Ok);
            });
        service = new ProjectService(() => throw new InvalidOperationException("no new project here"), windows, bus, projects,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            Substitute.For<IUserSidecarService>(), new FileBaselineStore(), Substitute.For<ILocalizationService>(),
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), documents: dock);
        project = AddProject("Notes");
    }

    public void Dispose()
    {
        foreach (var editor in dock.OpenDocuments.ToArray()) editor.Dispose();
        dock.Dispose();
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        GC.SuppressFinalize(this);
    }

    private ProjectDefinition AddProject(string name)
    {
        var added = new ProjectDefinition(VBProjectType.EXE, name)
        {
            AbsolutePath = Path.Combine(dir, name + ".vbp"), Format = new Vb6ProjectFileFormat(),
        };
        File.WriteAllText(added.AbsolutePath!, "Type=Exe\r\nName=\"" + name + "\"" + "\r\n");
        projects.AddProject(added);
        return added;
    }

    // Opened from its file and saved once, so it has nothing unsaved of its own and the prompt lists only what a test edits.
    private async Task OpenCleanProject()
    {
        projects.UnloadProject(project);
        await service.OpenProject(project.AbsolutePath!);
        project = projects.LoadedProjects.Single();
        await service.SaveProject(project, saveAs: false);
    }

    private RelatedDocumentEditorViewModel Open(string name, string? typed = "typed", ProjectDefinition? owner = null)
    {
        var path = Path.Combine(dir, name);
        if (!File.Exists(path)) File.WriteAllText(path, "saved");
        var editor = new RelatedDocumentEditorViewModel(Substitute.For<ILspClient>(), windows,
                Substitute.For<ILocalizationService>(), Substitute.For<ISettingsService>(), editors: null)
            .Initialize(new RelatedDocumentDefinition(owner ?? project, name, path))
            .WritingAnywhere();
        dock.OpenDocument(editor);
        if (typed is not null) editor.Document.Text = typed;
        return editor;
    }

    private string OnDisk(string name) => File.ReadAllText(Path.Combine(dir, name));

    private void Answers(params Answer[] given)
    {
        foreach (var answer in given) answers.Enqueue(answer);
    }

    // What the tab's close box runs, what its right-click menu runs, and what close_document_tab runs.
    public static TheoryData<string> Routes => ["box", "all", "others", "automation"];

    private void Close(string route, RelatedDocumentEditorViewModel editor)
    {
        switch (route)
        {
            case "box": factory.CloseDockable(editor); break;
            case "all": factory.CloseAllDockables(editor); break;
            case "others":
                var other = Open("other.txt", typed: null);
                factory.CloseOtherDockables(other);
                break;
            default: dock.TryCloseAny(tab => ReferenceEquals(tab, editor)).Should().BeTrue(); break;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Routes))]
    public void Cancel_keeps_the_tab_and_its_text(string route)
    {
        var editor = Open("README.md");
        Answers(Answer.Cancel);

        Close(route, editor);

        asked.Should().ContainSingle().Which.Should().Equal("README.md");
        dock.OpenDocuments.Should().Contain(editor);
        editor.Document.Text.Should().Be("typed");
        editor.IsDirty.Should().BeTrue();
        OnDisk("README.md").Should().Be("saved");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Routes))]
    public void No_closes_the_tab_and_leaves_the_file(string route)
    {
        var editor = Open("README.md");
        Answers(Answer.No);

        Close(route, editor);

        asked.Should().ContainSingle();
        dock.OpenDocuments.Should().NotContain(editor);
        OnDisk("README.md").Should().Be("saved");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Routes))]
    public void Yes_saves_then_closes(string route)
    {
        var editor = Open("README.md");
        Answers(Answer.Yes);

        Close(route, editor);

        asked.Should().ContainSingle();
        dock.OpenDocuments.Should().NotContain(editor);
        OnDisk("README.md").Should().Be("typed");
    }

    [AvaloniaFact]
    public void A_tab_with_nothing_unsaved_closes_without_a_question()
    {
        var editor = Open("README.md", typed: null);

        factory.CloseDockable(editor);

        asked.Should().BeEmpty();
        dock.OpenDocuments.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Closing_a_split_off_area_asks()
    {
        Open("first.txt", typed: null);
        var editor = Open("README.md");
        var original = factory.DocumentDock!;
        var split = factory.CreateDocumentDock();
        split.VisibleDockables = factory.CreateList<IDockable>();
        factory.MoveDockable(original, split, editor, null);
        factory.SplitToDock(original, split, DockOperation.Bottom);
        asked.Should().BeEmpty("moving a tab closes nothing");
        Answers(Answer.Cancel, Answer.Yes);

        factory.CloseAllDockables(editor);
        split.VisibleDockables.Should().Equal(editor);
        factory.CloseAllDockables(editor);

        asked.Should().HaveCount(2);
        dock.OpenDocuments.Should().NotContain(editor);
        OnDisk("README.md").Should().Be("typed");
    }

    // A floated document's window took its tab with it when it closed, and the file couldn't be opened again. A code window
    // and a designer can't be floated either.
    [AvaloniaFact]
    public void A_carried_tab_does_not_float()
    {
        var editor = Open("README.md");

        factory.FloatDockable(editor);

        editor.CanFloat.Should().BeFalse();
        factory.DocumentDock!.VisibleDockables.Should().Contain(editor);
        editor.Owner.Should().BeSameAs(factory.DocumentDock);
    }

    [AvaloniaFact]
    public async Task Close_all_asks_about_one_file_at_a_time_and_Cancel_stops_there()
    {
        var first = Open("a.txt");
        var second = Open("b.txt");
        var third = Open("c.txt");
        var open = new List<TaskCompletionSource<bool>>();
        var prompts = new List<SaveChangesViewModel>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            prompts.Add((SaveChangesViewModel)call.Arg<IDialog>());
            open.Add(new TaskCompletionSource<bool>());
            return open[^1].Task;
        });

        factory.CloseAllDockables(first);
        factory.CloseDockable(third);

        prompts.Should().ContainSingle("the next question waits for this one's answer").Which.ChangedFiles.Single().Name
            .Should().Be("c.txt");
        prompts[0].No();
        open[0].SetResult(true);
        await Eventually(() => prompts.Count == 2);
        dock.OpenDocuments.Should().Equal(first, second);
        prompts[1].ChangedFiles.Single().Name.Should().Be("b.txt");
        open[1].SetResult(false);
        await Eventually(() => true);

        prompts.Should().HaveCount(2, "Cancel stops the rest");
        dock.OpenDocuments.Should().Equal(first, second);
        first.Document.Text.Should().Be("typed");

        factory.CloseDockable(first);
        prompts.Should().HaveCount(3, "a tab kept by Cancel asks again when it is closed again");
    }

    // The .vbp's own tab asked at the same moment as a carried file's (#8413).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Close_all_asks_about_the_project_file_and_a_carried_file_one_after_the_other(bool cancel)
    {
        await OpenCleanProject();
        var carried = Open("a.txt");
        var file = new ProjectFileDocumentViewModel(new ProjectFileSource(project), null, service);
        dock.OpenDocument(file);
        file.Document.Insert(file.Document.TextLength, "Typed=1\r\n");
        file.IsModified.Should().BeTrue();
        var open = new List<TaskCompletionSource<bool>>();
        var prompts = new List<SaveChangesViewModel>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            prompts.Add((SaveChangesViewModel)call.Arg<IDialog>());
            open.Add(new TaskCompletionSource<bool>());
            return open[^1].Task;
        });

        factory.CloseAllDockables(carried);

        prompts.Should().ContainSingle("the next question waits for this one's answer").Which.ChangedFiles.Single().Name
            .Should().Be(file.Title);
        prompts[0].No();
        open[0].SetResult(!cancel);
        await Eventually(() => prompts.Count == (cancel ? 1 : 2));
        if (cancel)
        {
            dock.OpenDocuments.Should().Equal(carried, file);
            file.IsModified.Should().BeTrue();
            carried.IsDirty.Should().BeTrue();
            return;
        }
        dock.OpenDocuments.Should().Equal(carried);
        prompts[1].ChangedFiles.Single().Name.Should().Be("a.txt");
        prompts[1].No();
        open[1].SetResult(true);
        await Eventually(() => dock.OpenDocuments.Count == 0);
    }

    [AvaloniaFact]
    public async Task A_tab_that_went_while_it_waited_is_asked_nothing()
    {
        var first = Open("a.txt");
        var second = Open("b.txt");
        var third = Open("c.txt");
        var answer = new TaskCompletionSource<bool>();
        var prompts = new List<SaveChangesViewModel>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            prompts.Add((SaveChangesViewModel)call.Arg<IDialog>());
            return prompts.Count == 1 ? answer.Task : Task.FromResult(false);
        });
        factory.CloseAllDockables(first);

        factory.CloseWithoutSharedQuestion(second);
        prompts[0].No();
        answer.SetResult(true);
        await Eventually(() => prompts.Count == 2);

        prompts[1].ChangedFiles.Single().Name.Should().Be("a.txt");
        dock.OpenDocuments.Should().Equal(first);
        third.IsDirty.Should().BeTrue("No saved nothing");
    }

    private static async Task Eventually(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Yield();
        }
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        done().Should().BeTrue();
    }

    // Two projects that carry one file have an editor each, and each holds text the other doesn't.
    [AvaloniaFact]
    public void Two_editors_on_one_file_each_ask_for_their_own_text()
    {
        var mine = Open("README.md", "mine");
        var theirs = Open("README.md", "theirs", AddProject("Other"));
        Answers(Answer.No, Answer.Yes);

        factory.CloseDockable(mine);
        theirs.Document.Text.Should().Be("theirs");
        factory.CloseDockable(theirs);

        asked.Should().HaveCount(2);
        dock.OpenDocuments.Should().BeEmpty();
        OnDisk("README.md").Should().Be("theirs");
    }

    // Closing the project, and leaving HexIDE or opening another project, which both close every project first.
    public static TheoryData<bool> Unloads => [true, false];

    private Task Unload(bool all) => all ? service.UnloadAllProjects() : service.UnloadProject(project);

    [AvaloniaTheory]
    [MemberData(nameof(Unloads))]
    public async Task Closing_the_project_lists_the_file_and_Yes_saves_it(bool all)
    {
        await OpenCleanProject();
        Open("README.md");
        Open("same.txt", typed: null);
        Answers(Answer.Yes);

        await Unload(all);

        asked.Should().ContainSingle("the tab closes with its project and asks nothing more").Which.Should().Equal("README.md");
        OnDisk("README.md").Should().Be("typed");
        projects.LoadedProjects.Should().BeEmpty();
        dock.OpenDocuments.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task Closing_the_project_with_No_or_nothing_ticked_leaves_the_file(bool all, bool unticked)
    {
        await OpenCleanProject();
        Open("README.md");
        Answers(unticked ? Answer.YesWithNothingTicked : Answer.No);

        await Unload(all);

        asked.Should().ContainSingle();
        OnDisk("README.md").Should().Be("saved");
        projects.LoadedProjects.Should().BeEmpty();
        dock.OpenDocuments.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Unloads))]
    public async Task Cancel_keeps_the_project_the_tab_and_the_text(bool all)
    {
        await OpenCleanProject();
        var editor = Open("README.md");
        Answers(Answer.Cancel);

        await this.Invoking(_ => Unload(all)).Should().ThrowAsync<OperationCanceledException>();

        projects.LoadedProjects.Should().Contain(project);
        dock.OpenDocuments.Should().Contain(editor);
        editor.Document.Text.Should().Be("typed");
        OnDisk("README.md").Should().Be("saved");
    }

    // What Windows' sign-out asks, to know whether to hold the session for the save prompt.
    [AvaloniaFact]
    public async Task An_unsaved_carried_file_counts_as_unsaved_work()
    {
        await OpenCleanProject();
        var editor = Open("README.md", typed: null);
        service.FirstUnsavedProjectName().Should().BeNull();

        editor.Document.Text = "typed";

        service.FirstUnsavedProjectName().Should().Be("Notes");
    }

    [AvaloniaFact]
    public async Task Closing_one_project_leaves_the_others_carried_files_alone()
    {
        await OpenCleanProject();
        var theirs = Open("theirs.txt", owner: AddProject("Other"));
        Open("README.md");
        Answers(Answer.No);

        await service.UnloadProject(project);

        asked.Should().ContainSingle().Which.Should().Equal("README.md");
        dock.OpenDocuments.Should().Equal(theirs);
        theirs.Document.Text.Should().Be("typed");
    }

    /// <summary>The ways a save can fail to write: refused by where the file is, and by the disk.</summary>
    private static void MakeUnwritable(RelatedDocumentEditorViewModel editor, bool refused)
    {
        if (refused)
        {
            editor.WriteGate = (_, _) => Task.FromResult(false);
            return;
        }
        // Something else has the file's name now, which no platform lets a file replace.
        var path = editor.RelatedDocument!.AbsolutePath!;
        File.Delete(path);
        Directory.CreateDirectory(path);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_save_that_fails_keeps_the_tab_and_its_text(bool refused)
    {
        var editor = Open("README.md");
        MakeUnwritable(editor, refused);
        Answers(Answer.Yes);

        factory.CloseDockable(editor);

        dock.OpenDocuments.Should().Contain(editor);
        editor.Document.Text.Should().Be("typed");
        editor.IsDirty.Should().BeTrue();
        // The gate says why itself; the disk's reason is shown, since nothing else would.
        if (refused) messages.Should().BeEmpty();
        else messages.Should().ContainSingle().Which.Should().StartWith("README.md\n\n");
    }

    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task A_save_that_fails_keeps_the_project_open(bool all, bool refused)
    {
        await OpenCleanProject();
        var editor = Open("README.md");
        MakeUnwritable(editor, refused);
        Answers(Answer.Yes);

        await this.Invoking(_ => Unload(all)).Should().ThrowAsync<OperationCanceledException>();

        projects.LoadedProjects.Should().Contain(project);
        dock.OpenDocuments.Should().Contain(editor);
        editor.Document.Text.Should().Be("typed");
        editor.IsDirty.Should().BeTrue();
    }

    public static bool ReadOnlyCounts => OperatingSystem.IsWindows() || HexIDE.Tests.Projects.FailedSaveTests.HexIdeRefuses;

    [AvaloniaFact(Skip = "To root no file is read-only", SkipUnless = nameof(ReadOnlyCounts))]
    public void A_read_only_file_keeps_the_tab_and_its_text()
    {
        var editor = Open("README.md");
        var path = Path.Combine(dir, "README.md");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        Answers(Answer.Yes);
        try
        {
            factory.CloseDockable(editor);

            dock.OpenDocuments.Should().Contain(editor);
            editor.Document.Text.Should().Be("typed");
            OnDisk("README.md").Should().Be("saved");
            messages.Should().ContainSingle().Which.Should().StartWith("README.md\n\n");
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    // ── Save Project (#8779) ────────────────────────────────────

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_Project_saves_it_too(bool all)
    {
        await OpenCleanProject();
        var other = AddProject("Other");
        File.Delete(other.AbsolutePath!);   // one that HexIDE hasn't read is asked about
        var (own, others, clean) = (Open("README.md"), Open("other.txt", owner: other), Open("clean.txt", typed: null));

        if (all) await service.SaveAllProjects(saveAs: false);
        else await service.SaveProject(project, saveAs: false);

        OnDisk("README.md").Should().Be("typed");
        own.IsDirty.Should().BeFalse();
        OnDisk("other.txt").Should().Be(all ? "typed" : "saved");
        others.IsDirty.Should().Be(!all);
        clean.IsDirty.Should().BeFalse();
        asked.Should().BeEmpty();
        messages.Should().BeEmpty();
    }

    // The modules are saved first, and every other carried file after it.
    [AvaloniaFact]
    public async Task One_that_cant_be_saved_says_so_and_holds_up_nothing()
    {
        File.WriteAllText(Path.Combine(dir, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n");
        File.WriteAllText(project.AbsolutePath!, "Type=Exe\r\nModule=Module1; Module1.bas\r\nName=\"Notes\"\r\n");
        await OpenCleanProject();
        project.Modules.Single().UpdateCode("Attribute VB_Name = \"Module1\"\r\n' neu\r\n");
        File.WriteAllBytes(Path.Combine(dir, "a.txt"), [0x67, 0x72, 0xFC, 0xDF]);   // "grüß" in the ANSI code page
        var (stuck, after) = (Open("a.txt", "привет"), Open("b.txt"));

        await service.SaveProject(project, saveAs: false);

        OnDisk("Module1.bas").Should().Contain("neu");
        OnDisk("b.txt").Should().Be("typed");
        after.IsDirty.Should().BeFalse();
        stuck.IsDirty.Should().BeTrue();
        File.ReadAllBytes(Path.Combine(dir, "a.txt")).Should().Equal(0x67, 0x72, 0xFC, 0xDF);
        messages.Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task Where_a_module_cant_be_saved_neither_is_it()
    {
        File.WriteAllText(Path.Combine(dir, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n");
        File.WriteAllText(project.AbsolutePath!, "Type=Exe\r\nModule=Module1; Module1.bas\r\nName=\"Notes\"\r\n");
        await OpenCleanProject();
        project.Modules.Single().UpdateCode("Attribute VB_Name = \"Module1\"\r\n' привет\r\n");
        var readme = Open("README.md");

        var save = () => service.SaveProject(project, saveAs: false);
        await save.Should().ThrowAsync<Exception>();

        OnDisk("README.md").Should().Be("saved");
        readme.IsDirty.Should().BeTrue();
    }

    // ── The versions a save replaces (#9021) ────────────────────

    [AvaloniaFact]
    public async Task They_go_in_the_profile_and_not_beside_it()
    {
        var root = Path.Combine(dir, "profile");
        var editor = Open("README.md");
        editor.RecoveryRoot = root;
        for (var save = 1; save <= 7; save++)
        {
            editor.Document.Text = "version " + save;
            (await editor.SaveBeforeClosingAsync()).Should().BeTrue();
            await Task.Delay(32, TestContext.Current.CancellationToken);   // The five newest are kept, and two copies made within one step of the system clock have the same time.
        }

        Directory.GetFiles(dir, "*.recovery").Should().BeEmpty();
        var kept = Directory.GetFiles(root, "*.recovery", SearchOption.AllDirectories);
        kept.Should().HaveCount(5).And.OnlyContain(file => Path.GetFileName(file).StartsWith("README.md."));
        kept.Select(File.ReadAllText).Should().BeEquivalentTo("version 2", "version 3", "version 4", "version 5", "version 6");
        kept.Select(Path.GetDirectoryName).Distinct().Should().ContainSingle();
    }

    // The profile can be on a full disk, or on a home folder in the network that's away. A copy beside the file is less than an edit that can't be saved.
    [AvaloniaFact]
    public async Task Where_the_profile_cant_take_one_it_goes_beside_the_file_and_the_edit_is_saved()
    {
        var root = Path.Combine(dir, "profile");
        File.WriteAllText(root, "a file where the folder would be");
        var editor = Open("README.md");
        editor.RecoveryRoot = root;
        for (var save = 1; save <= 7; save++)
        {
            editor.Document.Text = "version " + save;
            (await editor.SaveBeforeClosingAsync()).Should().BeTrue();
            await Task.Delay(32, TestContext.Current.CancellationToken);   // The five newest are kept, and two copies made within one step of the system clock have the same time.
        }

        OnDisk("README.md").Should().Be("version 7");
        Directory.GetFiles(dir, "README.md.*.recovery").Select(File.ReadAllText).Should().BeEquivalentTo("version 2", "version 3", "version 4", "version 5", "version 6");

        File.Delete(root);
        editor.Document.Text = "version 8";
        (await editor.SaveBeforeClosingAsync()).Should().BeTrue();

        Directory.GetFiles(root, "*.recovery", SearchOption.AllDirectories).Select(File.ReadAllText).Should().Equal("version 7");
        Directory.GetFiles(dir, "README.md.*.recovery").Should().HaveCount(5);
    }

    // Two projects can each have a README.md, and the five copies kept are of one file.
    [Fact]
    public void Each_file_has_a_folder_of_its_own_there()
    {
        var one = RecoveryFolder.For(dir, Path.Combine(dir, "a", "README.md"));

        one.Should().StartWith(dir).And.Be(RecoveryFolder.For(dir, Path.Combine(dir, "b", "..", "a", "README.md")));
        RecoveryFolder.For(dir, Path.Combine(dir, "b", "README.md")).Should().StartWith(dir).And.NotBe(one);
        RecoveryFolder.For(null, Path.Combine(dir, "a", "README.md")).Should().BeNull();
    }
}
