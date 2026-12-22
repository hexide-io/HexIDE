using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Infrastructure;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A member's folder can become a link to another computer after its project has loaded, and the load-time refusal (#5998,
/// #6132) can't see that. #6906 measured six places that then reached that host, on save, on opening a code window, on
/// reload, on Save As and on Run, with a TCP watcher on 203.0.113.0/24, one contact per site. Each now judges the path with
/// the walk before anything reads through it, or works it out by its text.
/// </summary>
/// <remarks>
/// <para>
/// <b>The stand-in for another computer.</b> No test can watch a network contact, and a link to a real network path gives
/// main's answer too, after contacting it. So a folder link to <c>C:\</c> stands in for the share, and the walk's
/// attribute hook refuses <c>C:\PROGRA~1</c> as it can't read a host it won't contact. A path through the link to
/// <c>PROGRA~1</c> then leaves, as far as the walk can tell. GetFullPath, which main used, expands that short name through
/// the link to <c>Program Files</c>, so each row fails on main by its value and needs no network.
/// </para>
/// <para>
/// The two sites a save reaches through shared files (ProjectService.SharedFiles), and the reload's path comparison, are
/// covered by the measurement only. The automation write gate is too, and is in DEBUG builds only.
/// </para>
/// </remarks>
public sealed class PostLoadLinkReachTests : IDisposable
{
    private const string ShortName = @"C:\PROGRA~1";

    // Needs a link, and a short name GetFullPath expands, as C:\PROGRA~1 is wherever 8.3 names are on.
    public static bool CanStandIn => OperatingSystem.IsWindows() && SymbolicLinks.RunTests && Directory.Exists(ShortName)
        && !string.Equals(Path.GetFullPath(ShortName), ShortName, StringComparison.OrdinalIgnoreCase);

    private const string Skip = @"Needs symbolic links on Windows and a short name GetFullPath expands, C:\PROGRA~1";

    private readonly Func<string, FileAttributes> attributesOf = LocalPath.Attributes;
    private string? dir;

    public void Dispose()
    {
        LocalPath.Attributes = attributesOf;
        if (dir is not null)
            try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    // A project folder named with a "~", as the measurement's was, holding a link to C:\ that stands in for a share. Returns
    // the project folder; the stand-in member path is Through(project).
    private string StandIn()
    {
        // Long-spelled, so only the link's short name differs between main's answer and this one: the temp folder itself
        // often has a short name, as the CI runner's profile folder does.
        dir = Path.GetFullPath(Directory.CreateTempSubdirectory("hexide-6906-").FullName);
        var project = Directory.CreateDirectory(Path.Combine(dir, "pre~1")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(project, "L"), @"C:\");
        LocalPath.Attributes = path => path.StartsWith(ShortName, StringComparison.OrdinalIgnoreCase)
            ? throw new IOException("stands in for a computer the walk won't contact")
            : attributesOf(path);
        return project;
    }

    private static string Through(string project) => Path.Combine(project, @"L\PROGRA~1\HexIDE-6906\Swapped.bas");

    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public void The_stand_in_is_what_GetFullPath_expands_and_the_walk_does_not_follow()
    {
        var project = StandIn();
        var member = Through(project);

        Path.GetFullPath(member).Should().Contain(@"\L\Program Files\", "GetFullPath expands the short name through the link");
        LocalPath.Follow(member, null).Should().BeNull("the walk can't read the stand-in, so the path doesn't stay");
        LocalPath.MayExpand(member).Should().BeFalse();
        LocalPath.MayExpand(Path.Combine(project, "Project1.vbp")).Should().BeTrue("the project folder is local");
    }

    // ProjectLspWorkspace.Refresh gives each member's path relative to the project folder, and the project file's writer
    // does the same: both sides expand, or neither does.
    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public void A_relative_path_through_the_link_keeps_its_short_name()
    {
        var project = StandIn();

        LocalPath.RelativePathIfLocal(project, Through(project)).Should().Be(@"L\PROGRA~1\HexIDE-6906\Swapped.bas");
    }

    // A folder spelled short and a member spelled long are still one place where both stay local, as GetRelativePath found.
    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void A_local_folder_and_member_spelled_differently_still_relate()
    {
        var longName = Path.GetFullPath(ShortName);

        LocalPath.RelativePathIfLocal(ShortName + @"\HexIDE-6906", longName + @"\HexIDE-6906\sub\M.bas").Should().Be(@"sub\M.bas");
        LocalPath.RelativePathIfLocal(longName + @"\HexIDE-6906", ShortName + @"\HexIDE-6906\M.bas").Should().Be("M.bas");
    }

    public static bool HasShortName => OperatingSystem.IsWindows() && Directory.Exists(ShortName)
        && !string.Equals(Path.GetFullPath(ShortName), ShortName, StringComparison.OrdinalIgnoreCase);

    // Opening a code window names the document to the language server: measured contacting the host (#6906).
    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public void A_documents_URI_through_the_link_keeps_its_short_name()
    {
        var project = StandIn();

        LspDocumentUri.ForFile(Through(project)).Should().Be(new Uri(Through(project)).AbsoluteUri);
    }

    // A local document's URI is what it was: short names expanded, so the server sees one spelling.
    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void A_local_documents_URI_still_expands_its_short_names()
    {
        var path = ShortName + @"\HexIDE-6906\Module1.bas";

        LspDocumentUri.ForFile(path).Should().Be(new Uri(Path.GetFullPath(path)).AbsoluteUri);
    }

    // Run asks whether the code came from outside this computer, reading each file's download mark: measured contacting
    // the host (#6906). A member that leads off this computer is taken as marked, and its mark is never read.
    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public void Run_takes_a_member_that_leads_off_this_computer_as_marked_without_reading_it()
    {
        var project = StandIn();
        var read = new List<string>();
        var trust = new CodeTrust(Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(),
            path => { read.Add(path); return false; });
        var definition = Project(project, Through(project));

        // Said to lead away, never to be marked: nobody read a mark (#6914).
        trust.Unapproved(definition).Should().Equal(new UntrustedFile(Through(project), CodeOrigin.OffThisComputer));
        read.Should().NotContain(path => path.Contains(@"\L\", StringComparison.OrdinalIgnoreCase));
    }

    // A mark HexIDE read before the folder became a link stays recorded, and a Yes goes to remove the marks it read, which
    // reads the file first. Through the link, that contacts the host, so a file that leads away isn't one of them (#6914).
    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public async Task A_Yes_leaves_alone_a_marked_file_whose_path_came_to_lead_off_this_computer()
    {
        var project = StandIn();
        var through = Through(project);
        var baselines = Substitute.For<IFileBaselineStore>();
        var removed = new List<string>();
        var windows = Substitute.For<IWindowManager>();
        windows.MessageBox(default!, default, default, default, default, default).ReturnsForAnyArgs(MessageBoxResult.Yes);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns("{0}");
        var trust = new CodeTrust(windows, strings, baselines: baselines)
        {
            ReadMark = path => string.Equals(path, through, StringComparison.OrdinalIgnoreCase) ? [1] : null,
            RemoveMark = path => { removed.Add(path); return true; },
        };
        trust.Observe(through);

        (await trust.AskAsync("Probe", trust.Unapproved(Project(project, through)))).Should().BeTrue();

        baselines.ReceivedCalls().Should().BeEmpty("a mark that may be removed is one whose file is looked at first");
        removed.Should().BeEmpty();
        trust.Unapproved(Project(project, through)).Should().BeEmpty("the Yes still lets it run");
    }

    // Save As records that the code under the new name came with the old one's mark: measured contacting the host by
    // reading the old file's mark (#6906).
    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public void Save_As_carries_the_mark_of_a_file_that_leads_off_this_computer_without_reading_it()
    {
        var project = StandIn();
        var read = new List<string>();
        var trust = new CodeTrust(Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(),
            path => { read.Add(path); return false; });
        var copy = Path.Combine(project, "Copy.bas");
        File.WriteAllText(copy, "x");

        trust.Moved(Through(project), copy);

        trust.Unapproved(Project(project, copy)).Should().Equal(new UntrustedFile(copy, CodeOrigin.Downloaded));
        read.Should().NotContain(path => path.Contains(@"\L\", StringComparison.OrdinalIgnoreCase));
    }

    // Each save attaches the file watcher to the project's folders again: measured contacting the host, from the folder's
    // full path and from asking whether it exists (#6906). A folder that leads off this computer isn't watched.
    [Fact(Skip = Skip, SkipUnless = nameof(CanStandIn))]
    public void The_watcher_leaves_a_folder_that_leads_off_this_computer_unwatched()
    {
        var project = StandIn();
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        var manager = new ProjectManager(Substitute.For<IEditorService>(), new EventBus());
        using var watcher = new FileWatcherService(manager, Substitute.For<IDocumentDockService>(),
            Substitute.For<IProjectRunnerService>(), settings, Substitute.For<IFileBaselineStore>(),
            Substitute.For<IProjectService>(), new EventBus(), Substitute.For<IWindowManager>(),
            Substitute.For<IStatusBarService>(), Substitute.For<ILocalizationService>(), Substitute.For<IClock>(),
            Substitute.For<IHeaderRefresher>());

        // A member directly in the stand-in folder, which exists through the link (it is C:\Program Files), so only the
        // walk keeps it unwatched: asking whether it exists says yes.
        var member = Path.Combine(project, @"L\PROGRA~1\Swapped.bas");
        Directory.Exists(Path.GetDirectoryName(member)).Should().BeTrue();

        manager.AddProject(Project(project, member));

        watcher.WatchedDirectories.Should().Equal(project);
    }

    private static ProjectDefinition Project(string folder, string member)
    {
        var path = Path.Combine(folder, "Project1.vbp");
        File.WriteAllText(path, "Type=Exe\r\n");
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1") { AbsolutePath = path };
        project.AddModule(new ModuleDefinition(project, Path.GetFileNameWithoutExtension(member), ModuleKind.StandardModule)
            { AbsolutePath = member });
        return project;
    }
}
