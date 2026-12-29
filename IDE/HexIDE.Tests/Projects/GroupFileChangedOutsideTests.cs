using System.IO;
using Avalonia.Headless.XUnit;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A group's file that another program has changed, as a switch of git branch does. Saving the group wrote HexIDE's own list of
/// projects over it without a word (#8848).
/// </summary>
public sealed class GroupFileChangedOutsideTests : IDisposable
{
    private const string Ours = "VBGROUP 5.0\r\nStartupProject=A.vbp\r\nProject=B.vbp\r\n";
    private const string Theirs = Ours + "Project=C.vbp\r\n";
    private const string Edit = "' eine Stunde Arbeit\r\n";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-group-").FullName;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EventBus events = new();
    private readonly ProjectManager manager;
    private readonly ProjectService service;
    private readonly List<string[]> questions = [];
    private readonly List<string[]> lists = [];
    private readonly List<string> messages = [];
    private readonly List<string> boxes = [];
    private Action<FileConflictViewModel> choose = question => question.KeepAll();
    private Action<SaveChangesViewModel> answer = list => list.No();

    public GroupFileChangedOutsideTests()
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        events.Subscribe<StatusMessageEvent>(message => messages.Add(message.Message));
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
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            boxes.Add(call.ArgAt<string>(0));
            return MessageBoxResult.Ok;
        });
        var types = new ContributedProjects();
        Vb6Types.Register(types, new Vb6ProjectFileFormat());
        service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), strings,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), contributed: types);
    }

    private static Task<bool> Answered<T>(T dialog, Action<T> how) where T : IDialog
    {
        var result = false;
        dialog.CloseRequested += given => result = given;
        how(dialog);
        return Task.FromResult(result);
    }

    public void Dispose() => DirectoryCleanup.DeleteWhenReleased(directory);

    private string FileOf(string name) => Path.Join(directory, name);
    private string Group => File.ReadAllText(FileOf("G.vbg"));
    private string[] Loaded => [.. manager.LoadedProjects.Select(project => project.Name)];
    private ProjectDefinition Project(string name) => manager.LoadedProjects.Single(project => project.Name == name);

    private async Task Open()
    {
        foreach (var name in new[] { "A", "B", "C" })
        {
            File.WriteAllText(FileOf(name + ".bas"), $"Attribute VB_Name = \"M{name}\"\r\nSub Main()\r\nEnd Sub\r\n");
            File.WriteAllText(FileOf(name + ".vbp"), $"Type=Exe\r\nModule=M{name}; {name}.bas\r\nStartup=\"Sub Main\"\r\nName=\"{name}\"\r\n");
        }
        File.WriteAllText(FileOf("G.vbg"), Ours);
        await service.OpenProject(FileOf("G.vbg"));
        messages.Clear();
    }

    private void WriteGroup(string text) => File.WriteAllText(FileOf("G.vbg"), text);
    private void EditModuleOf(string name) => Project(name).Modules[0].UpdateCode(Project(name).Modules[0].Code + Edit);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task With_nothing_of_its_own_to_write_there_a_save_leaves_it_and_says_so(bool edited)
    {
        await Open();
        if (edited) EditModuleOf("A");
        WriteGroup(Theirs);

        await service.SaveAllProjects(saveAs: false);

        Group.Should().Be(Theirs);
        File.ReadAllText(FileOf("A.bas")).Contains(Edit).Should().Be(edited);
        questions.Should().BeEmpty();
        messages[^1].Should().Be("Str.StatusBar.ProjectFileLeft G.vbg");
        Loaded.Should().Equal("A", "B");
    }

    [AvaloniaFact]
    public async Task With_a_change_of_its_own_it_asks_and_Keep_writes_it()
    {
        await Open();
        manager.StartupProject = Project("B");
        WriteGroup(Theirs);

        await service.SaveAllProjects(saveAs: false);

        questions.Should().ContainSingle().Which.Should().Equal("G.vbg");
        Group.Should().Contain("StartupProject=B.vbp").And.NotContain("C.vbp");

        // What HexIDE has written is what it knows, so the next save asks nothing.
        manager.StartupProject = Project("A");
        await service.SaveAllProjects(saveAs: false);
        questions.Should().HaveCount(1);
        Group.Should().Contain("StartupProject=A.vbp");
    }

    [AvaloniaFact]
    public async Task Cancel_writes_nothing_at_all()
    {
        await Open();
        manager.StartupProject = Project("B");
        EditModuleOf("A");
        WriteGroup(Theirs);
        choose = question => question.Cancel();

        var save = () => service.SaveAllProjects(saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();

        Group.Should().Be(Theirs);
        File.ReadAllText(FileOf("A.bas")).Should().NotContain(Edit);
        Project("A").Modules[0].Code.Should().EndWith(Edit);
        manager.StartupProject!.Name.Should().Be("B");
    }

    [AvaloniaFact]
    public async Task Reload_opens_the_group_again_and_asks_about_unsaved_work_first()
    {
        var inPlace = new List<bool>();
        manager.ReloadStarted += () => inPlace.Add(manager.ReopensInPlace);
        await Open();
        manager.StartupProject = Project("B");
        EditModuleOf("A");
        WriteGroup(Theirs);
        choose = question => question.ReloadAll();
        answer = list => list.Yes();

        var save = () => service.SaveAllProjects(saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>("a reload saves nothing of the group");

        Group.Should().Be(Theirs);
        Loaded.Should().Equal("A", "B", "C");
        manager.StartupProject!.Name.Should().Be("A");
        lists.Should().ContainSingle().Which.Should().ContainSingle().Which.Should().Contain("MA");
        File.ReadAllText(FileOf("A.bas")).Should().Contain(Edit);
        manager.CurrentGroup!.AbsolutePath.Should().Be(FileOf("G.vbg"));
        inPlace.Should().Equal([true], "nobody asked for another group");
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("VBGROUP 5.0\r\n")]
    public async Task Reload_of_one_that_lists_no_project_any_more_leaves_the_group_open(string text)
    {
        await Open();
        manager.StartupProject = Project("B");
        WriteGroup(text);
        choose = question => question.ReloadAll();

        var save = () => service.SaveAllProjects(saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();

        Loaded.Should().Equal("A", "B");
        manager.StartupProject!.Name.Should().Be("B");
        boxes.Should().ContainSingle().Which.Should().Contain("Str.ProjectLoad.NoProject");
        Group.Should().Be(text);
    }

    private const string WithNew = "VBGROUP 5.0\r\nStartupProject=A.vbp\r\nProject=New.vbp\r\nProject=C.vbp\r\n";
    private void WriteNew() => File.WriteAllText(FileOf("New.vbp"), "Type=Exe\r\nModule=MNew; New.bas\r\nStartup=\"Sub Main\"\r\nName=\"New\"\r\n");

    // git writes the group's file, then the project it names, and that project's module last.
    [AvaloniaFact]
    public async Task Reload_waits_for_the_projects_and_modules_that_are_still_to_come()
    {
        await Open();
        manager.StartupProject = Project("B");
        WriteGroup(WithNew);
        choose = question => question.ReloadAll();

        var saving = service.SaveAllProjects(saveAs: false);
        foreach (var write in new[] { WriteNew, () => File.WriteAllText(FileOf("New.bas"), "Attribute VB_Name = \"MNew\"\r\n") })
        {
            await Task.Delay(700, TestContext.Current.CancellationToken);
            Loaded.Should().Equal("A", "B");
            write();
        }
        var save = () => saving;
        await save.Should().ThrowAsync<OperationCanceledException>();

        Loaded.Should().Equal("A", "New", "C");
        Project("New").Modules.Should().ContainSingle();
        boxes.Should().BeEmpty();
    }

    // A dialog is opened while HexIDE waits. The projects don't close beneath it.
    [AvaloniaFact]
    public async Task A_reload_that_waits_gives_way_to_a_dialog()
    {
        await Open();
        manager.StartupProject = Project("B");
        WriteGroup(WithNew);
        choose = question => question.ReloadAll();

        var saving = service.SaveAllProjects(saveAs: false);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        windows.IsNativeDialogOpen.Returns(true);
        WriteNew();
        File.Create(FileOf("New.bas")).Dispose();
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Loaded.Should().Equal("A", "B");

        windows.IsNativeDialogOpen.Returns(false);
        var save = () => saving;
        await save.Should().ThrowAsync<OperationCanceledException>();
        Loaded.Should().Equal("A", "New", "C");
    }

    // Another group is opened while HexIDE waits. That one stays.
    [AvaloniaFact]
    public async Task Another_group_opened_meanwhile_isnt_closed_for_it()
    {
        await Open();
        manager.StartupProject = Project("B");
        WriteGroup(WithNew);
        choose = question => question.ReloadAll();

        var saving = service.SaveAllProjects(saveAs: false);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        await service.UnloadAllProjects();
        File.WriteAllText(FileOf("H.vbg"), "VBGROUP 5.0\r\nStartupProject=B.vbp\r\nProject=C.vbp\r\n");
        await service.OpenProject(FileOf("H.vbg"));
        var save = () => saving;
        await save.Should().ThrowAsync<OperationCanceledException>();

        Loaded.Should().Equal("B", "C");
        manager.CurrentGroup!.AbsolutePath.Should().Be(FileOf("H.vbg"));
    }

    // Somebody merges while the list of unsaved files is up. The group was closed by then, and couldn't be opened again.
    [AvaloniaTheory]
    [InlineData("VBGROUP 5.0\r\n")]
    [InlineData(null)]
    public async Task One_that_cant_be_read_after_the_question_about_unsaved_work_leaves_the_group_open(string? text)
    {
        await Open();
        manager.StartupProject = Project("B");
        EditModuleOf("A");
        WriteGroup(Theirs);
        choose = question => question.ReloadAll();
        answer = list =>
        {
            if (text is null) File.Delete(FileOf("G.vbg"));
            else WriteGroup(text);
            list.No();
        };

        var save = () => service.SaveAllProjects(saveAs: false);
        if (text is null) await save.Should().ThrowAsync<FileNotFoundException>();
        else await save.Should().ThrowAsync<OperationCanceledException>();

        lists.Should().HaveCount(1);
        Loaded.Should().Equal("A", "B");
        Project("A").Modules[0].Code.Should().EndWith(Edit);
        manager.CurrentGroup.Should().NotBeNull();
    }

    [AvaloniaFact]
    public async Task One_nobody_else_has_changed_is_written_without_a_question()
    {
        await Open();
        manager.StartupProject = Project("B");

        await service.SaveAllProjects(saveAs: false);

        Group.Should().Contain("StartupProject=B.vbp");
        questions.Should().BeEmpty();
        messages.Should().NotContain(message => message.Contains("ProjectFileLeft"));
    }

    [AvaloniaFact]
    public async Task A_project_that_joined_the_group_is_a_change_of_its_own()
    {
        await Open();
        await service.OpenProject(FileOf("C.vbp"));
        WriteGroup(Ours + "Unknown=1\r\n");

        await service.SaveAllProjects(saveAs: false);

        questions.Should().ContainSingle().Which.Should().Equal("G.vbg");
        Group.Should().Contain("C.vbp");
    }
}
