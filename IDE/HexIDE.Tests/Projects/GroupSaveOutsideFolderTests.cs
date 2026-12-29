using System.IO;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A save that would write a project's own file outside its group file's folder asks first (#5983), as a member outside
/// its project's folder does (#5920). A group from a download can list <c>Project=..\Other\O.vbp</c>, and a save of the
/// group, or of that project, rewrote it with no word. A Yes is kept in the profile for the group file and the project
/// file; a No leaves the project unwritten and isn't kept. The group here is <c>G\G.vbg</c>, listing
/// <c>Inner\I.vbp</c> inside its folder and <c>..\Other\O.vbp</c> outside it.
/// </summary>
public sealed class GroupSaveOutsideFolderTests : IDisposable
{
    private const string Prompt = "Str.Dialog.SaveOutside.Prompt";
    private const string GroupNotSaved = "Str.StatusBar.SaveOutside.GroupNotSaved";
    private const string NotLocal = "Str.StatusBar.SaveOutside.NotLocal";
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-group-outside-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EventBus events = new();
    private readonly List<string> asked = [];
    private readonly Queue<MessageBoxResult> answers = new();
    private readonly List<string> status = [];
    private ProjectManager manager = null!;

    private string GroupFolder => Path.Join(root, "G");
    private string GroupFile => Path.Join(GroupFolder, "G.vbg");
    private string Inner => Path.Join(GroupFolder, "Inner", "I.vbp");
    private string Other => Path.Join(root, "Other", "O.vbp");
    // The profile's consent file, shared by every service a test makes, as one user's profile is across sessions.
    private string ConsentFile => Path.Join(root, "profile", "save-outside-consent.json");

    public GroupSaveOutsideFolderTests()
    {
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            var text = call.ArgAt<string>(0);
            if (!text.StartsWith(Prompt, StringComparison.Ordinal))
                return MessageBoxResult.Ok;
            asked.Add(text);
            return answers.Count > 0 ? answers.Dequeue() : MessageBoxResult.No;
        });
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            if (call.Arg<IDialog>() is SaveChangesViewModel vm) vm.Yes();
            return Task.FromResult(true);
        });
        events.Subscribe<StatusMessageEvent>(e => status.Add(e.Message));
        foreach (var (file, name) in new[] { (Inner, "I"), (Other, "O") })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(Path.Join(Path.GetDirectoryName(file)!, name + ".bas"), $"Attribute VB_Name = \"{name}\"\r\n'{name}\r\n");
            File.WriteAllText(file, $"Type=Exe\r\nModule={name}; {name}.bas\r\nName=\"{name}\"\r\n");
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    private ProjectService Service()
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events, () => Substitute.For<ILspClient>());
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        strings.GetString(Prompt).Returns(Prompt + " {0} | {1} | {2}");
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var types = new ContributedProjects();
        Vb6Types.Register(types, new Vb6ProjectFileFormat());
        return new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(),
            strings, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), contributed: types,
            outsideSaves: new OutsideSaveConsent(() => new ConsentStore(ConsentFile)));
    }

    private async Task<(ProjectService Service, ProjectDefinition Inner, ProjectDefinition? Other)> OpenedGroup(bool listOther = true)
    {
        File.WriteAllText(GroupFile, "VBGROUP 5.0\r\n" + (listOther ? "Project=..\\Other\\O.vbp\r\n" : "")
            + "StartupProject=Inner\\I.vbp\r\n");
        var service = Service();
        await service.OpenProject(GroupFile);
        return (service, Loaded("I")!, Loaded("O"));
    }

    private ProjectDefinition? Loaded(string name) => manager.LoadedProjects.SingleOrDefault(project => project.Name == name);

    [Fact]
    public async Task A_group_whose_projects_are_all_in_its_folder_saves_without_asking()
    {
        var (service, inner, _) = await OpenedGroup(listOther: false);
        inner.Description = "edited";

        await service.SaveAllProjects(saveAs: false);

        asked.Should().BeEmpty();
        File.ReadAllText(Inner).Should().Contain("edited");
    }

    [Fact]
    public async Task A_project_the_group_lists_outside_its_folder_is_asked_about_once_and_the_profile_keeps_the_yes()
    {
        var (service, _, other) = await OpenedGroup();
        other!.Description = "first";
        answers.Enqueue(MessageBoxResult.Yes);

        await service.SaveAllProjects(saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Other)).And.Contain(Path.GetFullPath(GroupFolder))
            .And.Contain("G.vbg");
        File.ReadAllText(Other).Should().Contain("first");

        // A later session, reading the same profile.
        var (again, _, otherAgain) = await OpenedGroup();
        otherAgain!.Description = "second";
        await again.SaveAllProjects(saveAs: false);

        asked.Should().ContainSingle("the Yes is kept for this group file and this project file");
        File.ReadAllText(Other).Should().Contain("second");
    }

    [Fact]
    public async Task A_No_leaves_the_project_byte_for_byte_says_so_saves_the_rest_and_cancels_a_close()
    {
        var (service, inner, other) = await OpenedGroup();
        var before = File.ReadAllBytes(Other);
        other!.Description = "declined";
        inner.Description = "kept";

        await service.SaveAllProjects(saveAs: false);

        asked.Should().ContainSingle();
        File.ReadAllBytes(Other).Should().Equal(before);
        File.ReadAllText(Inner).Should().Contain("kept");
        status.Should().ContainSingle().Which.Should().StartWith(GroupNotSaved).And.Contain("O.vbp");
        service.HasUnsavedChanges(other).Should().BeTrue();

        // A close saves what changed first, and a project declined there isn't taken as saved: its edit would go with it.
        var close = () => service.UnloadAllProjects();
        await close.Should().ThrowAsync<OperationCanceledException>();
        File.ReadAllBytes(Other).Should().Equal(before);
        Loaded("O").Should().BeSameAs(other);
    }

    // Nothing in it changed, so nothing needs writing there, and nothing is asked: it is left as it is.
    [Fact]
    public async Task A_project_outside_the_group_folder_that_has_not_changed_is_neither_asked_about_nor_written()
    {
        var (service, inner, _) = await OpenedGroup();
        var written = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Other, written);
        inner.Description = "edited";

        await service.SaveAllProjects(saveAs: false);

        asked.Should().BeEmpty();
        File.GetLastWriteTimeUtc(Other).Should().Be(written);
        File.ReadAllText(Inner).Should().Contain("edited");
    }

    // A project saved on its own while its group is open is judged against the group's folder too: it's the same file.
    [Fact]
    public async Task A_project_saved_on_its_own_is_asked_about_as_in_a_group_save()
    {
        var (service, _, other) = await OpenedGroup();
        var before = File.ReadAllBytes(Other);
        other!.Description = "alone";

        await service.SaveProject(other, saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Other));
        File.ReadAllBytes(Other).Should().Equal(before);
    }

    // Removing the other project leaves one, and a group of one is no group (ProjectManager.UnloadProject clears it), but the
    // project's file is still where the group file put it: it stays judged against that group's folder (#5983, hexide-sign's
    // review, which measured the save asking nothing here).
    [Fact]
    public async Task A_project_left_alone_by_removing_the_other_is_still_asked_about()
    {
        var (service, inner, other) = await OpenedGroup();
        await service.UnloadProject(inner);
        manager.CurrentGroup.Should().BeNull();
        var before = File.ReadAllBytes(Other);
        other!.Description = "alone now";

        await service.SaveProject(other, saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Other)).And.Contain("G.vbg");
        File.ReadAllBytes(Other).Should().Equal(before);
    }

    // The group's file is picked in this save, and that pick is the developer's choice of where the group goes, not of
    // where its projects are: a project outside the folder it was put in is asked about as any other.
    [Fact]
    public async Task A_group_saved_for_the_first_time_asks_about_a_project_outside_the_folder_it_is_saved_in()
    {
        var service = Service();
        await service.OpenProject(Inner);
        await service.OpenProject(Other);
        manager.CurrentGroup.Should().NotBeNull();
        manager.CurrentGroup!.AbsolutePath.Should().BeNull();
        var before = File.ReadAllBytes(Other);
        Loaded("O")!.Description = "new group";
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>())
            .Returns(Task.FromResult<string?>(GroupFile));

        await service.SaveAllProjects(saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Other)).And.Contain("G.vbg");
        File.ReadAllBytes(Other).Should().Equal(before);
        File.Exists(GroupFile).Should().BeTrue();
    }

    // A project the developer picked a new file for in this save is placed there by them, and the pick is kept as consent.
    [Fact]
    public async Task A_project_saved_as_a_file_the_developer_picks_outside_the_group_folder_is_not_asked_about()
    {
        var (service, _, other) = await OpenedGroup();
        var picked = Path.Join(root, "Picked", "O.vbp");
        Directory.CreateDirectory(Path.GetDirectoryName(picked)!);
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>())
            .Returns(Task.FromResult<string?>(picked));

        await service.SaveProject(other!, saveAs: true);

        asked.Should().BeEmpty();
        File.Exists(picked).Should().BeTrue();
    }

    // The project file tab writes the file itself, and asks first by the same rule (#5983).
    [Fact]
    public async Task The_project_file_tab_asks_before_writing_a_project_outside_the_group_folder_and_a_No_writes_nothing()
    {
        var (service, _, other) = await OpenedGroup();
        var before = File.ReadAllBytes(Other);
        var text = File.ReadAllText(Other) + "Description=\"from the tab\"\r\n";

        var applied = await service.ApplyProjectFileText(other!, text, before, () => Task.FromResult(true));

        applied.Should().BeFalse();
        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Other));
        File.ReadAllBytes(Other).Should().Equal(before);
        status.Should().ContainSingle().Which.Should().StartWith(GroupNotSaved).And.Contain("O.vbp");
    }

    // The tab's check comes before three awaited steps: the reload question, the replace confirmation and the member
    // questions. Where the write lands is judged again just before it, with no question, so a link made meanwhile can't
    // take the write anywhere consent doesn't cover (#5983, the supervisor's review).
    public static bool CanLink => SymbolicLinks.RunTests;

    // Only its own folder can judge a group's own file (#8756).
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(MessageBoxResult.No)]
    [InlineData(MessageBoxResult.Yes)]
    public async Task A_group_file_that_leads_out_of_its_folder_is_asked_about(MessageBoxResult answer)
    {
        var real = Path.Join(root, "real.vbg");
        File.WriteAllText(real, "");
        File.CreateSymbolicLink(GroupFile, real);
        var (service, inner, _) = await OpenedGroup();
        var before = File.ReadAllText(real);
        manager.StartupProject = Loaded("O");
        inner.Description = "edited";
        answers.Enqueue(answer);

        await service.SaveAllProjects(saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain("G.vbg").And.Contain(real);
        (File.ReadAllText(real) == before).Should().Be(answer == MessageBoxResult.No);
        new FileInfo(GroupFile).LinkTarget.Should().Be(real);
        File.ReadAllText(Inner).Should().Contain("edited", "the rest is saved");
        status.Count(text => text.StartsWith(GroupNotSaved) && text.Contains("G.vbg")).Should().Be(answer == MessageBoxResult.No ? 1 : 0);
    }

    [Fact]
    public async Task The_project_file_tab_writes_nothing_when_its_file_became_a_link_elsewhere_after_the_check()
    {
        var elsewhere = Path.Join(root, "Elsewhere", "O.vbp");
        Directory.CreateDirectory(Path.GetDirectoryName(elsewhere)!);
        File.WriteAllText(elsewhere, "elsewhere\r\n");
        new OutsideSaveConsent(() => new ConsentStore(ConsentFile)).Grant(Path.GetFullPath(GroupFile), Path.GetFullPath(Other));
        var (service, _, other) = await OpenedGroup();
        var before = File.ReadAllBytes(Other);
        other!.Description = "changed, so the tab confirms replacing the project";
        var text = File.ReadAllText(Other) + "Description=\"from the tab\"\r\n";

        var apply = () => service.ApplyProjectFileText(other, text, before, () =>
        {
            File.Delete(Other);
            File.CreateSymbolicLink(Other, elsewhere);
            return Task.FromResult(true);
        });

        await apply.Should().ThrowAsync<OperationCanceledException>();
        asked.Should().BeEmpty("consent was kept for the file as it was");
        File.ReadAllText(elsewhere).Should().Be("elsewhere\r\n");
        new FileInfo(Other).LinkTarget.Should().Be(elsewhere);
        status.Should().ContainSingle().Which.Should().StartWith(GroupNotSaved).And.Contain("O.vbp");
        Loaded("O").Should().BeSameAs(other);
    }

    // A project file that became a link to another computer after the group opened is refused, with nothing asked of the
    // developer or of that computer, and consent kept for it changes nothing (#5983, as #5998 for members). The check for
    // a change made outside HexIDE doesn't read it either: it would follow the link.
    [WindowsOnlyFact]
    public async Task A_project_file_that_became_a_link_to_another_computer_is_refused_without_a_question_or_a_read()
    {
        const string target = @"\\203.0.113.77\s\O.vbp";
        new OutsideSaveConsent(() => new ConsentStore(ConsentFile)).Grant(Path.GetFullPath(GroupFile), target);
        var (service, _, other) = await OpenedGroup();
        File.Delete(Other);
        File.CreateSymbolicLink(Other, target);
        other!.Description = "edited";

        var network = await NetworkReadsDuring(() => service.SaveAllProjects(saveAs: false));

        network.Should().BeEmpty();
        asked.Should().BeEmpty();
        await windows.DidNotReceive().ShowDialog(Arg.Is<IDialog>(dialog => dialog is FileConflictViewModel));
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal).And.Contain("O.vbp");
        new FileInfo(Other).LinkTarget.Should().Be(target);
        service.HasUnsavedChanges(other).Should().BeTrue();
    }

    // Whether a project file leads outside this computer is judged from where the project was opened, not from the group's
    // folder: a project the developer opened from a share keeps it, as it does with no group, and is asked about as any
    // project outside the group's folder. Judged from the group's folder on a local drive, it was refused outright. The
    // share is never reached: the walk reads attributes through LocalPath.Attributes, which answers here.
    [WindowsOnlyFact]
    public async Task A_project_opened_from_a_share_is_asked_about_not_refused()
    {
        const string share = @"\\203.0.113.78\s";
        var onShare = share + @"\P\O.vbp";
        var (service, _, _) = await OpenedGroup(listOther: false);
        var project = new ProjectDefinition(VBProjectType.EXE, "O") { AbsolutePath = onShare };
        var original = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(share, StringComparison.OrdinalIgnoreCase)
            ? path.EndsWith(".vbp", StringComparison.OrdinalIgnoreCase) ? FileAttributes.Normal : FileAttributes.Directory
            : original(path);
        try
        {
            (await service.MayWriteProjectFile(project, onShare)).Should().BeFalse();
        }
        finally { HexIDE.IO.LocalPath.Attributes = original; }

        asked.Should().ContainSingle().Which.Should().Contain(onShare);
        status.Should().ContainSingle().Which.Should().StartWith(GroupNotSaved);
    }

    // The network paths whose attributes the check asks while act runs. Asking one is the contact: Windows connects to that
    // computer and offers it the user's credentials (#5998). Each is refused here, so a check that asked contacts nothing.
    private static async Task<List<string>> NetworkReadsDuring(Func<Task> act)
    {
        var network = new List<string>();
        var original = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path =>
        {
            if (path.Length > 1 && path[0] is '\\' or '/' && path[1] is '\\' or '/')
            {
                network.Add(path);
                throw new IOException("asked a network path: " + path);
            }
            return original(path);
        };
        try { await act(); }
        finally { HexIDE.IO.LocalPath.Attributes = original; }
        return network;
    }
}
