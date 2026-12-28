using Avalonia.Headless.XUnit;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;
using HexIDE.TestSupport;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A member's folder can become a link to another computer after its project has loaded. Six more places asked File.Exists
/// about a path through it (#7147), each measured on main with a TCP watcher on 198.51.100.0/24, one contact per site:
/// opening a related document, Find over one that isn't open, the file watcher's batch after a change in the moved folder,
/// Reload and Keep in the conflict dialog, and the recovery offer for a backup naming a member the load refused. Each now
/// asks only about a path <see cref="ProjectPathReach.MayRead"/> allows, through <see cref="ProjectPathReach.Exists"/>.
/// The recovery offer's row is in <c>RecoveryOffersTests</c>, beside the harness it needs.
/// </summary>
/// <remarks>
/// <para>
/// <b>The stand-in for another computer.</b> A folder link, <c>L</c>, to a folder of the test's own, and the walk's attribute
/// hook refusing that folder as it would a host it won't contact. The files behind the link are real, so code that asks about
/// one without the judge finds it and acts on it. That is how each row but Keep fails on main, with no network.
/// </para>
/// <para>
/// Keep's row can't fail that way: the read after its check is judged, so main and this build record the same nothing. Only
/// the question differs, so it is read from <see cref="ProjectPathReach.FileExists"/>, as #5920's rows record what is asked.
/// </para>
/// </remarks>
public sealed class PostLoadMemberExistsTests : IDisposable
{
    public static bool CanStandIn => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    private const string Skip = "Needs symbolic links on Windows";

    private readonly Func<string, FileAttributes> attributesOf = LocalPath.Attributes;
    private readonly Func<string, bool> fileExists = ProjectPathReach.FileExists;
    private readonly List<string> asked = [];
    private readonly string dir = Path.GetFullPath(Directory.CreateTempSubdirectory("hexide-7147-").FullName);
    private readonly string away;

    public PostLoadMemberExistsTests()
    {
        away = Directory.CreateDirectory(Path.Combine(dir, "away")).FullName;
        ProjectPathReach.FileExists = path =>
        {
            asked.Add(path);
            return fileExists(path);
        };
    }

    public void Dispose()
    {
        LocalPath.Attributes = attributesOf;
        ProjectPathReach.FileExists = fileExists;
        try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    private string Vbp => Path.Combine(dir, "Project1.vbp");

    // The member folder L, a link to `away`, which the walk can't read past. Returns the path of `name` through it, a real
    // file holding `text`.
    private string Through(string name, string text)
    {
        if (!Directory.Exists(Path.Combine(dir, "L")))
        {
            Directory.CreateSymbolicLink(Path.Combine(dir, "L"), away);
            LocalPath.Attributes = path => path.Equals(away, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(away + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    ? throw new IOException("stands in for a computer the walk won't contact")
                    : attributesOf(path);
        }
        File.WriteAllText(Path.Combine(away, name), text);
        return Path.Combine(dir, "L", name);
    }

    private ProjectDefinition Project() => new(VBProjectType.EXE, "Project1") { AbsolutePath = Vbp };

    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public void A_file_through_a_link_off_this_computer_counts_as_absent_and_is_never_asked_about()
    {
        var member = Through("Module1.bas", "x");
        var local = Path.Combine(dir, "Module2.bas");
        File.WriteAllText(local, "x");

        File.Exists(member).Should().BeTrue("the stand-in is a real file, so code that asks without the judge finds it");
        ProjectPathReach.Exists(member, dir).Should().BeFalse();
        ProjectPathReach.Exists(local, dir).Should().BeTrue();
        asked.Should().Equal(local);
    }

    // Find asks a project's format for its modules' code; this project has none to search.
    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn)), StandInProjectFormat]
    public void Find_leaves_out_a_related_document_through_a_link_off_this_computer()
    {
        var project = Project();
        project.AddRelatedDocument(new RelatedDocumentDefinition(project, "Notes.txt", Through("Notes.txt", "needle")));
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(new List<ProjectDefinition> { project });
        var find = new FindProjectDocuments(Substitute.For<IDocumentDockService>(), projects,
            Substitute.For<IEditorService>(), () => project);

        find.GetDocuments(allProjects: true).Should().BeEmpty("main read the document through the link to search it");
        asked.Should().BeEmpty();
    }

    // The editor holds its text in an AvaloniaEdit document.
    [AvaloniaFact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public void Opening_a_related_document_through_a_link_off_this_computer_reads_nothing_and_says_why()
    {
        var project = Project();
        var path = Through("Notes.txt", "behind the link");
        var related = new RelatedDocumentDefinition(project, "Notes.txt", path);
        project.AddRelatedDocument(related);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.ContributedProject.MemberRefused").Returns("Not opened: {0}");

        var editor = new RelatedDocumentEditorViewModel(Substitute.For<ILspClient>(), Substitute.For<IWindowManager>(),
            localization, Substitute.For<ISettingsService>(), editors: null).Initialize(related);

        editor.Document.Text.Should().BeEmpty("main read the document through the link");
        editor.LoadError.Should().Be("Not opened: " + path);
        asked.Should().BeEmpty();
    }

    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public async Task Reloading_a_module_through_a_link_off_this_computer_reads_nothing()
    {
        var project = Project();
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule)
        {
            AbsolutePath = Through("Module1.bas", "Attribute VB_Name = \"Module1\"\r\nPublic Sub BehindTheLink()\r\nEnd Sub\r\n"),
        };
        project.AddModule(module);
        module.UpdateCode("Public Sub InTheIde()\r\nEnd Sub\r\n");

        (await Service().ReloadModuleFromDisk(module)).Should().BeFalse("main read the module through the link");
        module.Code.Should().Contain("InTheIde").And.NotContain("BehindTheLink");
        asked.Should().BeEmpty();
    }

    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public void The_watcher_leaves_a_changed_file_through_a_link_off_this_computer_without_asking_about_it()
    {
        var path = Through("Module1.bas", "x");
        var baseline = Substitute.For<IFileBaselineStore>();

        using var watcher = Watcher(baseline);
        watcher.ProcessBatch([path]);

        // It once asked File.Exists, which went through the link. What the file held before is still known, as it is of any
        // file that can't be read (#8595), so a save asks before it writes over another version.
        baseline.DidNotReceive().Remove(path);
        baseline.DidNotReceive().Record(Arg.Any<string>(), Arg.Any<byte[]>());
        asked.Should().BeEmpty();
    }

    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public async Task Keep_asks_nothing_about_a_companion_through_a_link_off_this_computer()
    {
        var form = Through("Form1.frm", "x");
        Through("Form1.frx", "x");
        var baseline = Substitute.For<IFileBaselineStore>();

        using var watcher = Watcher(baseline);
        watcher.RememberWhatIsAsked([new WatchedFileTarget(form, null, null, null, null)]);
        await watcher.KeepConflictsAsync([new WatchedFileTarget(form, null, null, null, null)]);

        baseline.DidNotReceive().Record(Arg.Any<string>(), Arg.Any<byte[]>());
        asked.Should().BeEmpty("main asked File.Exists about the companion through the link");
    }

    private static FileWatcherService Watcher(IFileBaselineStore baseline)
    {
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        return new FileWatcherService(new ProjectManager(Substitute.For<IEditorService>(), new EventBus()),
            Substitute.For<IDocumentDockService>(), Substitute.For<IProjectRunnerService>(), settings, baseline,
            Substitute.For<IProjectService>(), new EventBus(), Substitute.For<IWindowManager>(),
            Substitute.For<IStatusBarService>(), Substitute.For<ILocalizationService>(), clock, Substitute.For<IHeaderRefresher>());
    }

    private static ProjectService Service()
    {
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        return new ProjectService(() => throw new InvalidOperationException("new-project dialog must not be reached"),
            Substitute.For<IWindowManager>(), Substitute.For<IEventBus>(), Substitute.For<IProjectManager>(),
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar,
            new FileBaselineStore(), Substitute.For<ILocalizationService>(), Substitute.For<IHeaderRefresher>(),
            InBoxRegistry.Create());
    }
}
