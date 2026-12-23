using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Projects;

/// <summary>
/// What a language server not HexIDE's own may be told about (#7484, #6907): a project holding files from outside this
/// computer, or naming a member its load refused, is held until a code-trust answer clears it. The server question's
/// answers are kept apart from code trust's own, so a Yes to a server never lets the code run.
/// </summary>
public sealed class LanguageServerReachTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-reach-" + Guid.NewGuid().ToString("N"));
    private readonly HashSet<string> marked = new(StringComparer.OrdinalIgnoreCase);
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly IProjectManager manager = Substitute.For<IProjectManager>();
    private readonly List<ProjectDefinition> loaded = [];
    private readonly List<string> asked = [];
    private TaskCompletionSource<MessageBoxResult> answer = new();
    private readonly CodeTrust trust;

    public LanguageServerReachTests()
    {
        Directory.CreateDirectory(directory);
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.CodeTrust.Prompt" => "Run {0}? {1}",
            "Str.CodeTrust.ReaderPrompt" => "Start {0} for {1}? {2}",
            "Str.CodeTrust.FileCount" => "Files: {0}",
            "Str.CodeTrust.Downloaded" => "{0} (downloaded)",
            "Str.ContributedProject.MemberRefused" => "refused: {0}",
            "Str.Lsp.WaitingForTrust" => "Waiting",
            var key => key,
        });
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
                Arg.Any<Window?>(), Arg.Any<MessageBoxLayout>())
            .Returns(call =>
            {
                asked.Add(call.ArgAt<string>(0));
                return answer.Task;
            });
        manager.LoadedProjects.Returns(_ => loaded.ToList());
        trust = new CodeTrust(windows, localization, path => marked.Contains(Path.GetFullPath(path)));
    }

    public void Dispose()
    {
        try { Directory.Delete(directory, true); } catch (IOException) { }
    }

    private LanguageServerReach Reach() => new(() => manager, trust, localization);

    private string Folder(string name)
    {
        var path = Path.Combine(directory, name);
        Directory.CreateDirectory(path);
        return Path.GetFullPath(path);
    }

    private ProjectDefinition Project(string name, string folder, bool downloaded = false)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, name) { AbsolutePath = Path.Combine(folder, name + ".vbp") };
        File.WriteAllText(project.AbsolutePath, "x");
        var module = Path.Combine(folder, "Module1.bas");
        File.WriteAllText(module, "x");
        project.AddModule(new ModuleDefinition(project, "Module1", ModuleKind.StandardModule) { AbsolutePath = module });
        if (downloaded)
            marked.Add(module);
        loaded.Add(project);
        return project;
    }

    private static string Uri(string path) => new Uri(path).AbsoluteUri;

    [AvaloniaFact]
    public void A_project_with_a_downloaded_file_is_held_and_so_is_every_folder_holding_or_inside_it()
    {
        var held = Folder("Downloaded");
        var other = Folder("Mine");
        Project("Sample", held, downloaded: true);
        Project("Mine", other);
        var reach = Reach();

        reach.MayTell(Uri(Path.Combine(held, "Module1.bas"))).Should().BeFalse("a member");
        reach.MayTell(held).Should().BeFalse("its folder");
        reach.MayTell(directory).Should().BeFalse("a folder holding it");
        reach.MayTell(Path.Combine(held, "Sub")).Should().BeFalse("a folder inside it");
        reach.MayTell(Uri(Path.Combine(held, "Notes.txt"))).Should().BeFalse("a file beside it");
        reach.MayTell(other).Should().BeTrue("another project, with nothing from outside");
        reach.MayTell(Uri(Path.Combine(other, "Module1.bas"))).Should().BeTrue();
        reach.MayTell("untitled:Project1/Module1.bas").Should().BeTrue("a document with no file names no folder");
    }

    [AvaloniaFact]
    public void A_refused_member_or_a_refused_group_project_holds_the_project_with_nothing_downloaded()
    {
        var folder = Folder("Refused");
        var project = Project("Sample", folder);
        var reach = Reach();
        reach.MayTell(folder).Should().BeTrue();

        // Recorded on a project already loaded, as a contributed member's refusal is, with nothing said about it.
        project.RecordRefusedMember(@"\\192.0.2.1\hexide\Remote.bas", @"\\192.0.2.1\hexide\Remote.bas");
        reach.MayTell(folder).Should().BeFalse();

        var grouped = Folder("Grouped");
        loaded.Clear();
        Project("Local", grouped);
        var group = new ProjectGroupDefinition("Group") { AbsolutePath = Path.Combine(grouped, "Group.vbg") };
        manager.CurrentGroup.Returns(group);
        var groupReach = Reach();
        groupReach.MayTell(grouped).Should().BeTrue();
        group.RecordRefusedProject(@"\\192.0.2.1\hexide\Remote.vbp", @"\\192.0.2.1\hexide\Remote.vbp");
        groupReach.MayTell(grouped).Should().BeFalse("the group's refusal is read whenever the group's refusals change");
    }

    [AvaloniaFact]
    public async Task A_yes_about_one_projects_refused_member_leaves_another_writing_the_same_text_held()
    {
        var first = Folder("First");
        var second = Folder("Second");
        var a = Project("A", first);
        var b = Project("B", second);
        // Both files write the same relative text; it leads to two places.
        a.RecordRefusedMember(@"Common\Shared.bas", Path.Combine(first, "Common", "Shared.bas"));
        b.RecordRefusedMember(@"Common\Shared.bas", Path.Combine(second, "Common", "Shared.bas"));
        var reach = Reach();

        answer.SetResult(MessageBoxResult.Yes);
        (await reach.AskAsync("Some Server", Uri(Path.Combine(first, "Module1.bas")), TestContext.Current.CancellationToken))
            .Should().BeTrue();

        reach.MayTell(first).Should().BeTrue();
        reach.MayTell(second).Should().BeFalse("the Yes was about A's place, not B's");
        asked.Should().ContainSingle().Which.Should().Contain(@"Common\Shared.bas", "the question shows the text the file wrote");
    }

    // A Yes here unmarks nothing, so the list may stop at ten. The count still says how many there are.
    [AvaloniaFact]
    public async Task The_question_counts_every_file_and_lists_the_first_ten()
    {
        var project = Project("Sample", Folder("Many"));
        for (var i = 1; i <= 12; i++)
            project.RecordRefusedMember($@"\\192.0.2.1\hexide\Remote{i}.bas", $@"\\192.0.2.1\hexide\Remote{i}.bas");
        answer.SetResult(MessageBoxResult.No);

        await Reach().AskAsync("Some Server", Uri(project.AbsolutePath!), TestContext.Current.CancellationToken);

        var question = asked.Should().ContainSingle().Subject;
        question.Should().Contain("Files: 12\n").And.Contain("Remote10.bas").And.NotContain("Remote11.bas").And.EndWith("\n  • …");
    }

    // A computer's name says whose it is at its end, and this question is about being sent there.
    [AvaloniaFact]
    public async Task The_question_shows_the_whole_name_of_a_computer_a_project_leads_to()
    {
        var written = $@"\\files.contoso.com.{string.Concat(Enumerable.Repeat("padding.", 27))}elsewhere.example\share\Remote.bas";
        var project = Project("Sample", Folder("Far"));
        project.RecordRefusedMember(written, written);
        answer.SetResult(MessageBoxResult.No);

        await Reach().AskAsync("Some Server", Uri(project.AbsolutePath!), TestContext.Current.CancellationToken);

        asked.Should().ContainSingle().Which.Should().Contain(written);
    }

    // A project its .vbp names a member in, loaded as HexIDE loads one, so a refusal is recorded by the loader itself.
    private async Task<(ProjectDefinition Project, string Folder)> Loaded(string name, string memberLine)
    {
        var folder = Folder(name);
        File.WriteAllText(Path.Combine(folder, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n");
        var path = Path.Combine(folder, name + ".vbp");
        File.WriteAllText(path, $"Type=Exe\r\nModule=Module1; Module1.bas\r\n{memberLine}\r\nName=\"{name}\"\r\n");
        var project = (await new HexIDE.Runtime.Serialization.ProjectLoader()
            .LoadAsync(path, Substitute.For<HexIDE.Runtime.Serialization.IDeserializeErrorSink>())).Project;
        project.RefusedMembers.Should().ContainSingle("the load refuses the member the line names");
        loaded.Add(project);
        return (project, folder);
    }

    [AvaloniaFact]
    public async Task One_yes_about_a_module_on_another_computer_covers_every_project_naming_it()
    {
        // #7618: a path naming another computer leads there from any folder, so it's kept as it names it.
        var (a, first) = await Loaded("A", @"Module=Remote; \\192.0.2.1\hexide\Remote.bas");
        var (_, second) = await Loaded("B", @"Module=Remote; \\192.0.2.1\hexide\Remote.bas");
        var reach = Reach();
        reach.MayTell(first).Should().BeFalse();
        reach.MayTell(second).Should().BeFalse();

        answer.SetResult(MessageBoxResult.Yes);
        (await reach.AskAsync("Some Server", Uri(a.Modules.Single().AbsolutePath!), TestContext.Current.CancellationToken))
            .Should().BeTrue();

        reach.MayTell(first).Should().BeTrue();
        reach.MayTell(second).Should().BeTrue("the Yes was about the same place on that computer");
        asked.Should().ContainSingle();
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    // Each spelling is kept as written, never resolved (#6120), so a Yes about one never covers another, either way round.
    [AvaloniaTheory]
    [InlineData(@"\\192.0.2.1\hexide\..\other\Remote.bas", @"\\192.0.2.1\other\Remote.bas")]
    [InlineData(@"\\192.0.2.1\other\Remote.bas", @"\\192.0.2.1\hexide\..\other\Remote.bas")]
    // Within one share, where resolving `..` would fold the two into one key.
    [InlineData(@"\\192.0.2.1\hexide\Sub\..\Remote.bas", @"\\192.0.2.1\hexide\Remote.bas")]
    [InlineData(@"\\192.0.2.1\hexide\Remote.bas", @"\\192.0.2.1\hexide\Sub\..\Remote.bas")]
    [InlineData(@"\\?\UNC\192.0.2.1\hexide\Remote.bas", @"\\192.0.2.1\hexide\Remote.bas")]
    [InlineData(@"\\192.0.2.1\hexide\Remote.bas", @"\\?\UNC\192.0.2.1\hexide\Remote.bas")]
    [InlineData(@"\\.\UNC\192.0.2.1\hexide\Remote.bas", @"\\192.0.2.1\hexide\Remote.bas")]
    [InlineData(@"\\192.0.2.1\hexide\Remote.bas", @"\\.\UNC\192.0.2.1\hexide\Remote.bas")]
    public async Task A_yes_about_one_spelling_of_a_path_leaves_another_spelling_held(string allowed, string other)
    {
        var (a, first) = await Loaded("A", "Module=Remote; " + allowed);
        var (_, second) = await Loaded("B", "Module=Remote; " + other);
        var reach = Reach();

        answer.SetResult(MessageBoxResult.Yes);
        (await reach.AskAsync("Some Server", Uri(a.Modules.Single().AbsolutePath!), TestContext.Current.CancellationToken))
            .Should().BeTrue();

        reach.MayTell(first).Should().BeTrue();
        reach.MayTell(second).Should().BeFalse($"{other} isn't kept as {allowed}");
    }

    [AvaloniaFact(Skip = "A file stream is Windows'.", SkipUnless = nameof(OnWindows))]
    public async Task A_refused_relative_member_loaded_in_two_folders_is_still_asked_about_separately()
    {
        var (a, first) = await Loaded("A", @"Module=Shared; Common\Shared.bas:secret");
        var (_, second) = await Loaded("B", @"Module=Shared; Common\Shared.bas:secret");
        var reach = Reach();

        answer.SetResult(MessageBoxResult.Yes);
        (await reach.AskAsync("Some Server", Uri(a.Modules.Single().AbsolutePath!), TestContext.Current.CancellationToken))
            .Should().BeTrue();

        reach.MayTell(first).Should().BeTrue();
        reach.MayTell(second).Should().BeFalse("a relative path leads somewhere else from each folder");
    }

    // The .vbp route keeps a remote member in this host's separators, so the two ways a file may write it are one key (#7618).
    [AvaloniaFact]
    public async Task Two_projects_writing_a_remote_module_with_either_separator_share_one_answer()
    {
        var (a, first) = await Loaded("A", "Module=Remote; //192.0.2.1/hexide/Remote.bas");
        var (_, second) = await Loaded("B", @"Module=Remote; \\192.0.2.1\hexide\Remote.bas");
        var reach = Reach();

        answer.SetResult(MessageBoxResult.Yes);
        (await reach.AskAsync("Some Server", Uri(a.Modules.Single().AbsolutePath!), TestContext.Current.CancellationToken))
            .Should().BeTrue();

        reach.MayTell(first).Should().BeTrue();
        reach.MayTell(second).Should().BeTrue("both name one file, in this host's separators");
        asked.Should().ContainSingle();
    }

    // #7632: the path a refused member names is in none of its project's places, so it is held by itself, as HexIDE names it
    // and as a server's own watch would, along with any folder holding it. A file beside it is not the project's.
    [AvaloniaFact]
    public async Task A_refused_members_own_path_is_held_until_a_yes_whichever_spelling_names_it()
    {
        var (a, _) = await Loaded("A", @"Module=Remote; \\192.0.2.1\hexide\Remote.bas");
        var remote = Vb6ProjectPaths.ToHostPath(@"\\192.0.2.1\hexide\Remote.bas");
        var spellings = new[]
        {
            remote,
            "//192.0.2.1/hexide/Remote.bas",
            LspDocumentUri.ForFile(remote),
            Vb6ProjectPaths.ToHostPath(@"\\192.0.2.1\hexide"),
        };
        var beside = Vb6ProjectPaths.ToHostPath(@"\\192.0.2.1\hexide\Other.bas");
        var reach = Reach();

        foreach (var spelling in spellings)
            reach.MayTell(spelling).Should().BeFalse($"{spelling} names the refused member or a folder holding it");
        reach.MayTell(beside).Should().BeTrue("a file beside the refused member is nothing of the project's");

        answer.SetResult(MessageBoxResult.Yes);
        (await reach.AskAsync("Some Server", Uri(a.Modules.Single().AbsolutePath!), TestContext.Current.CancellationToken))
            .Should().BeTrue();

        foreach (var spelling in spellings)
            reach.MayTell(spelling).Should().BeTrue($"the Yes covers {spelling}");
    }

    // The answer's key keeps `..` as written (#7618), but the hold reads the path as this host would, so the file it leads to
    // is held too. Holding a spelling the key keeps apart errs towards telling a server less.
    [AvaloniaFact]
    public async Task A_refused_path_through_dot_dot_holds_the_file_it_leads_to()
    {
        await Loaded("A", @"Module=Remote; \\192.0.2.1\hexide\Sub\..\Remote.bas");
        var reach = Reach();

        reach.MayTell(Vb6ProjectPaths.ToHostPath(@"\\192.0.2.1\hexide\Remote.bas")).Should().BeFalse();
        reach.MayTell(Vb6ProjectPaths.ToHostPath(@"\\192.0.2.1\hexide\Other.bas")).Should().BeTrue();
    }

    // A refused path is made full by text alone and never expanded, since nothing is read from where it points (#6120). So
    // what is told about is matched by its text as well as by its long name: a refused path written short is held as
    // written, and one written long is held by its short name.
    [AvaloniaFact(Skip = @"Needs Windows and a short name GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public async Task A_refused_path_with_a_short_name_is_held_either_way_and_never_read()
    {
        var longName = Path.GetFullPath(ShortName);
        await Loaded("A", @"Module=Remote; " + ShortName + @"\HexIDE-reach-none\Remote.bas:secret");
        await Loaded("B", @"Module=Second; " + longName + @"\HexIDE-reach-none\Second.bas:secret");
        var touched = new List<string>();
        var attributes = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path =>
        {
            touched.Add(path);
            return attributes(path);
        };
        LanguageServerReach reach;
        try
        {
            reach = Reach();
            reach.MayTell(directory).Should().BeFalse("a folder holding the projects, asked so that the reach is read");
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributes;
        }

        touched.Should().NotContain(path => path.StartsWith(ShortName, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(longName, StringComparison.OrdinalIgnoreCase), "nothing is read from where a refused path points");
        reach.MayTell(ShortName + @"\HexIDE-reach-none\Remote.bas:secret").Should().BeFalse("A's, as A wrote it");
        reach.MayTell(ShortName + @"\HexIDE-reach-none\Second.bas:secret").Should().BeFalse("B's, by its short name");
        reach.MayTell(LspDocumentUri.ForFile(ShortName + @"\HexIDE-reach-none\Other.bas")).Should().BeTrue();
    }

    // A refused path is text someone else chose. One GetFullPath refuses still holds its project, and the reach still answers.
    [AvaloniaFact]
    public void A_refused_path_GetFullPath_refuses_still_holds_its_project()
    {
        var folder = Folder("Refused");
        var other = Folder("Mine");
        var project = Project("Sample", folder);
        project.RecordRefusedMember("Remote\0.bas", Vb6ProjectPaths.ToHostPath(@"\\192.0.2.1\hexide\Remote" + "\0" + ".bas"));
        var reach = Reach();

        reach.MayTell(folder).Should().BeFalse();
        reach.MayTell(other).Should().BeTrue();
    }

    private const string ShortName = @"C:\PROGRA~1";

    public static bool HasShortName => OperatingSystem.IsWindows() && Directory.Exists(ShortName)
        && !string.Equals(Path.GetFullPath(ShortName), ShortName, StringComparison.OrdinalIgnoreCase);

    [AvaloniaFact(Skip = @"Needs Windows and a short name GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void A_file_beside_a_held_project_is_held_whichever_spelling_reaches_it()
    {
        // Nothing is written: the project is only on the model, and the place is asked about by its text.
        var folder = Path.Combine(Path.GetFullPath(ShortName), "HexIDE-7484-" + Guid.NewGuid().ToString("N"));
        var project = new ProjectDefinition(VBProjectType.EXE, "Sample") { AbsolutePath = Path.Combine(folder, "Sample.vbp") };
        var module = Path.Combine(folder, "Module1.bas");
        project.AddModule(new ModuleDefinition(project, "Module1", ModuleKind.StandardModule) { AbsolutePath = module });
        marked.Add(module);
        loaded.Add(project);
        var reach = Reach();
        var shortFolder = ShortName + folder[Path.GetFullPath(ShortName).Length..];

        reach.MayTell(Path.Combine(shortFolder, "Notes.txt")).Should().BeFalse("a file beside it, by its short name");
        reach.MayTell(new Uri(Path.Combine(shortFolder, "Notes.txt")).AbsoluteUri).Should().BeFalse("and by a URI that keeps it");
        reach.MayTell(Uri(Path.Combine(folder, "Notes.txt"))).Should().BeFalse("and by its long name");
    }

    // #7658: a path naming a refused path is judged by its text before anything is expanded. One naming none is still expanded,
    // so a short name finds a held place written long even when the project also refuses a member.
    [AvaloniaFact(Skip = @"Needs Windows and a short name GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void A_short_name_still_finds_a_held_place_when_its_project_also_refuses_a_member()
    {
        // Nothing is written: the project is only on the model, and the place is asked about by its text.
        var folder = Path.Combine(Path.GetFullPath(ShortName), "HexIDE-7658-" + Guid.NewGuid().ToString("N"));
        var project = new ProjectDefinition(VBProjectType.EXE, "Sample") { AbsolutePath = Path.Combine(folder, "Sample.vbp") };
        project.AddModule(new ModuleDefinition(project, "Module1", ModuleKind.StandardModule) { AbsolutePath = Path.Combine(folder, "Module1.bas") });
        project.RecordRefusedMember(@"\\192.0.2.1\hexide\Remote.bas", @"\\192.0.2.1\hexide\Remote.bas");
        loaded.Add(project);
        var reach = Reach();
        var shortFolder = ShortName + folder[Path.GetFullPath(ShortName).Length..];

        reach.MayTell(Path.Combine(shortFolder, "Notes.txt")).Should().BeFalse("a file beside it, by its short name");
        reach.MayTell(Path.Combine(folder, "Notes.txt")).Should().BeFalse("and by its long name");
        reach.MayTell(@"\\192.0.2.1\hexide\Remote.bas").Should().BeFalse("its refused member");
    }

    [AvaloniaFact]
    public void A_held_projects_unsaved_module_is_held_by_its_name()
    {
        var folder = Folder("Downloaded");
        var project = Project("Sample", folder, downloaded: true);
        var unsaved = new ModuleDefinition(project, "Module2", ModuleKind.StandardModule);
        project.AddModule(unsaved);
        var mine = Project("Mine", Folder("Mine"));
        var unsavedOfMine = new ModuleDefinition(mine, "Module2", ModuleKind.StandardModule);
        mine.AddModule(unsavedOfMine);
        var reach = Reach();

        reach.MayTell(DocumentWireName.For(unsaved)).Should().BeFalse();
        reach.MayTell(DocumentWireName.For(unsavedOfMine)).Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_held_project_is_left_out_of_the_projects_an_artefact_is_made_for()
    {
        var held = Folder("Downloaded");
        var mine = Folder("Mine");
        Project("Sample", held, downloaded: true);
        Project("Mine", mine);
        var inner = Substitute.For<IWorkspaceArtifactWorkspace>();
        inner.Projects.Returns(
        [
            new WorkspaceArtifactContext(held, new WorkspaceProjectSnapshot("Sample", Path.Combine(held, "Sample.vbp"), [], [])),
            new WorkspaceArtifactContext(mine, new WorkspaceProjectSnapshot("Mine", Path.Combine(mine, "Mine.vbp"), [], [])),
            // A project whose own folder may be told about, but whose file is in a held one.
            new WorkspaceArtifactContext(mine, new WorkspaceProjectSnapshot("Odd", Path.Combine(held, "Odd.vbp"), [], [])),
        ]);

        new ReachWorkspace(inner, Reach()).Projects.Select(project => project.Project.Name).Should().Equal("Mine");
    }

    [AvaloniaFact]
    public async Task Each_change_and_each_answer_is_reported_once_and_after_the_reach_has_caught_up()
    {
        var folder = Folder("Mine");
        var project = Project("Sample", folder);
        var inner = Substitute.For<IWorkspaceArtifactWorkspace>();
        inner.Folders.Returns([new LspWorkspaceFolder("Sample", folder)]);
        IReadOnlyList<WorkspaceArtifactContext> projects = new List<WorkspaceArtifactContext>();
        inner.Projects.Returns(_ => projects);
        LanguageServerReach? reach = null;
        // A reader that hears the workspace before the reach does still reads the new answer.
        var early = new List<bool>();
        inner.ProjectChanged += () => early.Add(reach!.MayTell(folder));
        reach = new LanguageServerReach(() => manager, trust, localization, inner);
        var told = new ReachWorkspace(inner, reach);
        told.Folders.Should().ContainSingle("nothing holds the project yet");
        var heard = new List<int>();
        told.ProjectChanged += () => heard.Add(told.Folders.Count);

        // A downloaded module joins, and the workspace replaces its list of projects before it says so.
        var downloaded = Path.Combine(folder, "Module2.bas");
        File.WriteAllText(downloaded, "x");
        marked.Add(downloaded);
        project.AddModule(new ModuleDefinition(project, "Module2", ModuleKind.StandardModule) { AbsolutePath = downloaded });
        projects = new List<WorkspaceArtifactContext>();
        inner.ProjectChanged += Raise.Event<Action>();

        early.Should().Equal([false]);
        heard.Should().Equal([0], "one report, read after the reach saw the downloaded module");

        answer.SetResult(MessageBoxResult.Yes);
        (await trust.AskAsync(project.Name, trust.Unapproved(project))).Should().BeTrue();
        heard.Should().Equal([0, 1], "the answer is reported once, and clears the project");
    }

    // Most Mac volumes ignore case, so this is the same folder there. On Linux it isn't, and is held all the same (#7906).
    [AvaloniaFact]
    public void A_held_folder_is_held_however_its_case_is_written()
    {
        var held = Folder("Downloaded");
        var project = Project("Sample", held, downloaded: true);
        project.RecordRefusedMember("Elsewhere", Path.Combine(directory, "Elsewhere", "Shared.bas"));
        project.AddModule(new ModuleDefinition(project, "Unsaved", ModuleKind.StandardModule));
        var reach = Reach();

        reach.MayTell(Path.Combine(directory, "DOWNLOADED")).Should().BeFalse("its folder");
        reach.MayTell(Path.Combine(directory, "DOWNLOADED", "Sub")).Should().BeFalse("a folder inside it");
        reach.MayTell(Path.Combine(Path.GetDirectoryName(directory)!, Path.GetFileName(directory).ToUpperInvariant())).Should().BeFalse("a folder holding it");
        reach.MayTell(Uri(Path.Combine(directory, "DOWNLOADED", "MODULE1.BAS"))).Should().BeFalse("a member");
        reach.MayTell(Path.Combine(directory, "ELSEWHERE", "SHARED.BAS")).Should().BeFalse("what its load refused");
        reach.MayTell("untitled:SAMPLE/UNSAVED.BAS").Should().BeFalse("a module with no file");
        reach.MayTell("untitled:Sample/Uns%61ved.bas").Should().BeFalse("the same module, with a letter escaped");
        reach.MayTell(Folder("Mine")).Should().BeTrue();
    }

    // #7906: each way a project already told about can come to be held. The answer is right at once, and whoever keeps a
    // server up to date hears of it.
    public static TheoryData<string> Holds => ["read again", "recovered with no file", "recovered over its file", "recovered, then saved",
        "saved from a marked file", "a refused member", "a refused group project", "a group with a refused project"];

    [AvaloniaTheory, MemberData(nameof(Holds))]
    public void Whatever_comes_to_hold_a_project_ends_the_kept_answer_and_says_so(string how)
    {
        var folder = Folder("Mine");
        var project = Project("Sample", folder);
        var module = project.Modules.Single();
        var file = module.AbsolutePath!;
        var loose = new ModuleDefinition(project, "Loose", ModuleKind.StandardModule);
        project.AddModule(loose);
        var group = new ProjectGroupDefinition("Group") { AbsolutePath = Path.Combine(folder, "Group.vbg") };
        if (how == "a refused group project")
            manager.CurrentGroup.Returns(group);
        var reach = new LanguageServerReach(() => manager, trust, localization, new ProjectLspWorkspace(() => manager));
        var changed = 0;
        reach.Changed += () => changed++;
        reach.MayTell(folder).Should().BeTrue();
        // Kept against the member, so the file it's saved to is what holds the project afterwards.
        if (how == "recovered, then saved")
        {
            trust.Recovered(loose, null, "untitled:Sample/Loose.bas");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            changed = 0;
        }

        switch (how)
        {
            case "read again":
                marked.Add(file);
                trust.Observe(file);
                break;
            case "recovered with no file":
                trust.Recovered(loose, null, "untitled:Sample/Loose.bas");
                break;
            case "recovered over its file":
                trust.RecoveredOver(file);
                break;
            case "recovered, then saved":
                var saved = Path.Combine(folder, "Loose.bas");
                File.WriteAllText(saved, "x");
                trust.Moved(loose, saved);
                loose.AbsolutePath = saved;
                break;
            case "saved from a marked file":
                var elsewhere = Path.Combine(Folder("Elsewhere"), "Module1.bas");
                File.WriteAllText(elsewhere, "x");
                marked.Add(elsewhere);
                trust.Moved(elsewhere, file);
                break;
            case "a refused member":
                project.RecordRefusedMember(@"\\192.0.2.1\hexide\Remote.bas", @"\\192.0.2.1\hexide\Remote.bas");
                break;
            case "a refused group project":
                group.RecordRefusedProject(@"\\192.0.2.1\hexide\Remote.vbp", @"\\192.0.2.1\hexide\Remote.vbp");
                break;
            case "a group with a refused project":
                group.RecordRefusedProject(@"\\192.0.2.1\hexide\Remote.vbp", @"\\192.0.2.1\hexide\Remote.vbp");
                manager.CurrentGroup.Returns(group);
                manager.PropertyChanged += Raise.Event<System.ComponentModel.PropertyChangedEventHandler>(
                    manager, new System.ComponentModel.PropertyChangedEventArgs(nameof(IProjectManager.CurrentGroup)));
                break;
        }

        reach.MayTell(folder).Should().BeFalse("nothing kept from before may answer now");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        changed.Should().BeGreaterThan(0, "a server already told about the project has to be started again without it");
        reach.MayTell(folder).Should().BeFalse();
    }

    // What holds a project is written in one place, which says so (#7906). This fails when a change to it is added anywhere else,
    // or there without being sorted into one of these two lists.
    [Fact]
    public void Everything_that_can_hold_a_project_is_written_in_one_place()
    {
        const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        string[] holds = ["Mark", "Recover"];
        string[] letsGo = ["Approve", "Tell", "Settle"];

        typeof(CodeTrust).GetFields(own).Where(field => field.FieldType != typeof(string)
                && typeof(System.Collections.IEnumerable).IsAssignableFrom(field.FieldType))
            .Select(field => field.Name).Should().BeEquivalentTo(["readMarks", "notTold", $"<{nameof(CodeTrust.Asking)}>k__BackingField"],
                "a mark's bytes, the files answered No, and the question now up hold nothing; anything that does belongs in Evidence");
        var evidence = typeof(CodeTrust).GetNestedType("Evidence", System.Reflection.BindingFlags.NonPublic)!;
        evidence.GetMethods(own).Where(method => method.IsPublic && method.ReturnType == typeof(void)).Select(method => method.Name)
            .Should().BeEquivalentTo([.. holds, .. letsGo]);

        // And each of the first list says so, where none of the second does.
        foreach (var name in holds.Concat(letsGo))
        {
            var said = 0;
            var records = Activator.CreateInstance(evidence, (Action)(() => said++))!;
            var version = evidence.GetProperty("Version")!;
            var member = new object();
            if (name == "Settle")
                evidence.GetMethod("Recover")!.Invoke(records, [member, "key"]);
            said = 0;
            var before = (int)version.GetValue(records)!;
            var method = evidence.GetMethod(name)!;
            method.Invoke(records, name switch { "Recover" => [member, "key"], "Settle" => [member], _ => ["path"] });
            said.Should().Be(holds.Contains(name) ? 1 : 0, name);
            ((int)version.GetValue(records)!).Should().BeGreaterThan(before, "a kept answer is out of date after any change");
        }
    }

    [AvaloniaFact]
    public async Task Asking_about_a_document_no_project_holds_asks_nothing_and_reports_nothing()
    {
        Project("Mine", Folder("Mine"));
        var reach = Reach();
        var changed = 0;
        reach.Changed += () => changed++;

        (await reach.AskAsync("Some Server", Uri(Path.Combine(directory, "Mine", "Module1.bas")),
            TestContext.Current.CancellationToken)).Should().BeTrue();

        asked.Should().BeEmpty();
        changed.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task A_yes_to_running_the_code_leaves_a_refused_member_holding_the_project()
    {
        var folder = Folder("Downloaded");
        var project = Project("Sample", folder, downloaded: true);
        project.RecordRefusedMember(@"\\192.0.2.1\hexide\Remote.bas", @"\\192.0.2.1\hexide\Remote.bas");
        var reach = Reach();

        answer.SetResult(MessageBoxResult.Yes);
        (await trust.AskAsync(project.Name, trust.Unapproved(project))).Should().BeTrue();

        reach.MayTell(folder).Should().BeFalse("running the code allowed its files, not the paths it names elsewhere");
        trust.ReachEvidence(project).Should().ContainSingle().Which.Origin.Should().Be(CodeOrigin.Refused);
    }

    [AvaloniaFact]
    public async Task A_yes_tells_servers_about_the_project_but_never_lets_its_code_run()
    {
        var folder = Folder("Downloaded");
        var project = Project("Sample", folder, downloaded: true);
        var reach = Reach();
        var changed = 0;
        reach.Changed += () => changed++;

        answer.SetResult(MessageBoxResult.Yes);
        (await reach.AskAsync("Some Server", Uri(Path.Combine(folder, "Module1.bas")), TestContext.Current.CancellationToken)).Should().BeTrue();

        asked.Should().ContainSingle().Which.Should().Be("Start Some Server for Sample? Files: 1\n  • Module1.bas (downloaded)");
        reach.MayTell(folder).Should().BeTrue();
        changed.Should().BeGreaterThan(0);
        trust.Unapproved(project).Should().ContainSingle("a Yes to a server is no Yes to running the code");
    }

    [AvaloniaFact]
    public async Task A_yes_to_running_the_code_also_lets_servers_be_told()
    {
        var folder = Folder("Downloaded");
        var project = Project("Sample", folder, downloaded: true);
        var reach = Reach();
        reach.MayTell(folder).Should().BeFalse();

        answer.SetResult(MessageBoxResult.Yes);
        (await trust.AskAsync(project.Name, trust.Unapproved(project))).Should().BeTrue();

        reach.MayTell(folder).Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_no_holds_for_the_session_and_isnt_asked_again()
    {
        var folder = Folder("Downloaded");
        Project("Sample", folder, downloaded: true);
        var reach = Reach();
        var document = Uri(Path.Combine(folder, "Module1.bas"));

        answer.SetResult(MessageBoxResult.No);
        (await reach.AskAsync("Some Server", document, TestContext.Current.CancellationToken)).Should().BeFalse();
        (await reach.AskAsync("Another Server", document, TestContext.Current.CancellationToken)).Should().BeFalse();

        asked.Should().ContainSingle();
        reach.MayTell(document).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Two_servers_asking_together_share_one_question()
    {
        var folder = Folder("Downloaded");
        Project("Sample", folder, downloaded: true);
        var reach = Reach();
        var document = Uri(Path.Combine(folder, "Module1.bas"));

        var first = reach.AskAsync("One", document, TestContext.Current.CancellationToken);
        var second = reach.AskAsync("Two", document, TestContext.Current.CancellationToken);
        answer.SetResult(MessageBoxResult.Yes);

        (await first).Should().BeTrue();
        (await second).Should().BeTrue();
        asked.Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task While_another_trust_question_is_up_a_server_stays_held_without_a_no_being_recorded()
    {
        var folder = Folder("Downloaded");
        var project = Project("Sample", folder, downloaded: true);
        var reach = Reach();
        var running = trust.AskAsync(project.Name, trust.Unapproved(project));

        (await reach.AskAsync("Some Server", Uri(Path.Combine(folder, "Module1.bas")), TestContext.Current.CancellationToken)).Should().BeFalse();

        asked.Should().ContainSingle("only code trust's own question was shown");
        trust.NotTold(trust.ReachEvidence(project)).Should().BeFalse("nobody answered No");
        answer.SetResult(MessageBoxResult.No);
        await running;
    }

    [AvaloniaFact]
    public void The_told_workspace_leaves_out_a_held_project_and_any_folder_holding_it()
    {
        var held = Folder("Downloaded");
        var mine = Folder("Mine");
        Project("Sample", held, downloaded: true);
        Project("Mine", mine);
        var inner = Substitute.For<IWorkspaceArtifactWorkspace>();
        inner.Directory.Returns(held);
        inner.Folders.Returns([new LspWorkspaceFolder("Sample", held), new LspWorkspaceFolder("Mine", mine),
            new LspWorkspaceFolder("Above", directory)]);
        var told = new ReachWorkspace(inner, Reach());

        told.Directory.Should().BeNull("the startup project is held");
        told.Folders.Select(folder => folder.Name).Should().Equal("Mine");
    }
}
