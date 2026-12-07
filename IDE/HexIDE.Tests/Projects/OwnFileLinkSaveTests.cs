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
/// A project's own file, or a group's, that became a link to another computer after it opened is neither read nor written
/// when it is saved (#6024). Before anything wrote it, the save asked whether it had changed outside HexIDE, and the project
/// file tab compared it with what it read, and both read it through the link: Windows connected to that computer and
/// offered it the signed-in account's credentials, measured at 21 s for a group's project in #5983. A group save already
/// judged its projects' files; a lone project and the group file itself were judged by nothing. Each link here leads to its
/// own address in 203.0.113.0/24, which is never routed, since Windows remembers an unreachable host.
/// </summary>
public sealed class OwnFileLinkSaveTests : IDisposable
{
    private const string NotLocal = "Str.StatusBar.SaveOutside.NotLocal";
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-6024-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EventBus events = new();
    private readonly List<string> status = [];
    private ProjectManager manager = null!;

    private string Folder => Path.Join(root, "P");
    private string ProjectFile => Path.Join(Folder, "P.vbp");

    public OwnFileLinkSaveTests()
    {
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(MessageBoxResult.Ok);
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            if (call.Arg<IDialog>() is SaveChangesViewModel vm) vm.Yes();
            return Task.FromResult(true);
        });
        events.Subscribe<StatusMessageEvent>(e => status.Add(e.Message));
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Join(Folder, "M.bas"), "Attribute VB_Name = \"M\"\r\n'M\r\n");
        File.WriteAllText(ProjectFile, "Type=Exe\r\nModule=M; M.bas\r\nName=\"P\"\r\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    public static bool OnWindowsWithLinks => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    public static bool AdminShareAnswers => CompanionReachableTests.AdminShareAnswers;

    private ProjectService Service()
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events, () => Substitute.For<ILspClient>());
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var types = new ContributedProjects();
        Vb6Types.Register(types, new Vb6ProjectFileFormat());
        return new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(),
            strings, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), contributed: types,
            outsideSaves: new OutsideSaveConsent(() => new ConsentStore(Path.Join(root, "profile", "save-outside-consent.json"))));
    }

    private async Task<(ProjectService Service, ProjectDefinition Project)> Opened(string path)
    {
        var service = Service();
        await service.OpenProject(path);
        return (service, manager.LoadedProjects.Should().ContainSingle().Subject);
    }

    // The case #6024 was filed for. Before the fix the check for a change made outside HexIDE read the file through the
    // link, waited out the network, took the failed read as a change and showed the conflict dialog, then wrote over the link.
    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task A_lone_projects_file_that_became_a_link_to_another_computer_is_neither_read_nor_written()
    {
        const string target = @"\\203.0.113.86\s\P.vbp";
        var (service, project) = await Opened(ProjectFile);
        File.Delete(ProjectFile);
        File.CreateSymbolicLink(ProjectFile, target);
        project.Description = "edited";

        var network = await NetworkReadsDuring(() => service.SaveAllProjects(saveAs: false));

        network.Should().BeEmpty();
        await windows.DidNotReceive().ShowDialog(Arg.Is<IDialog>(dialog => dialog is FileConflictViewModel));
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal).And.Contain("P.vbp");
        new FileInfo(ProjectFile).LinkTarget.Should().Be(target);
        service.HasUnsavedChanges(project).Should().BeTrue();
    }

    // The same from the project file tab, whose apply compared the file with what the tab read before it wrote.
    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task The_project_file_tab_neither_reads_nor_writes_a_lone_projects_file_that_became_a_link_to_another_computer()
    {
        const string target = @"\\203.0.113.87\s\P.vbp";
        var (service, project) = await Opened(ProjectFile);
        var before = File.ReadAllBytes(ProjectFile);
        var text = File.ReadAllText(ProjectFile) + "Description=\"from the tab\"\r\n";
        File.Delete(ProjectFile);
        File.CreateSymbolicLink(ProjectFile, target);
        var confirmed = false;

        var applied = false;
        var network = await NetworkReadsDuring(async () =>
            applied = await service.ApplyProjectFileText(project, text, before, () => Task.FromResult(confirmed = true)));

        applied.Should().BeFalse();
        confirmed.Should().BeFalse("nothing got as far as replacing the project");
        network.Should().BeEmpty();
        await windows.DidNotReceive().ShowDialog(Arg.Is<IDialog>(dialog => dialog is FileConflictViewModel));
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal).And.Contain("P.vbp");
        new FileInfo(ProjectFile).LinkTarget.Should().Be(target);
    }

    // A group file that became a link to another computer is refused too, and its projects are still saved.
    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task A_group_file_that_became_a_link_to_another_computer_is_not_written_and_its_projects_are()
    {
        const string target = @"\\203.0.113.88\s\G.vbg";
        var groupFile = Path.Join(root, "G.vbg");
        File.WriteAllText(groupFile, "VBGROUP 5.0\r\nStartupProject=P\\P.vbp\r\n");
        var service = Service();
        await service.OpenProject(groupFile);
        var project = manager.LoadedProjects.Should().ContainSingle().Subject;
        File.Delete(groupFile);
        File.CreateSymbolicLink(groupFile, target);
        project.Description = "edited";

        var network = await NetworkReadsDuring(() => service.SaveAllProjects(saveAs: false));

        network.Should().BeEmpty();
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal).And.Contain("G.vbg");
        new FileInfo(groupFile).LinkTarget.Should().Be(target);
        File.ReadAllText(ProjectFile).Should().Contain("edited");
    }

    // A project opened from a share still saves there: opening it reached that share already. Read and written through
    // this machine's own administrative share.
    [Fact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public async Task A_project_opened_from_a_share_still_saves_there()
    {
        var (service, project) = await Opened(CompanionReachableTests.OnShare(ProjectFile));
        project.Description = "edited on the share";

        await service.SaveAllProjects(saveAs: false);

        status.Should().BeEmpty();
        File.ReadAllText(ProjectFile).Should().Contain("edited on the share");
    }

    // A lone project whose file is in its own folder, as nearly every one is, saves as before.
    [Fact]
    public async Task A_lone_project_in_its_own_folder_saves_as_before()
    {
        var (service, project) = await Opened(ProjectFile);
        project.Description = "edited";

        await service.SaveAllProjects(saveAs: false);

        status.Should().BeEmpty();
        File.ReadAllText(ProjectFile).Should().Contain("edited");
    }

    // The network paths whose attributes the walk asks while act runs. Asking one is the contact: Windows connects to that
    // computer and offers it the user's credentials (#5998). Each is refused here, so a walk that asked contacts nothing.
    // A read that bypasses the walk, as the check for an outside change did, shows instead as the conflict dialog.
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
