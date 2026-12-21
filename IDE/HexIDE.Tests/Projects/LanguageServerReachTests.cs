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
            "Str.CodeTrust.ServerPrompt" => "Start {0} for {1}? {2}",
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

        project.RecordRefusedMember(@"\\192.0.2.1\hexide\Remote.bas");
        // The member's refusal is read again only once something says the project changed.
        Reach().MayTell(folder).Should().BeFalse();

        var grouped = Folder("Grouped");
        loaded.Clear();
        Project("Local", grouped);
        var group = new ProjectGroupDefinition("Group") { AbsolutePath = Path.Combine(grouped, "Group.vbg") };
        manager.CurrentGroup.Returns(group);
        var groupReach = Reach();
        groupReach.MayTell(grouped).Should().BeTrue();
        group.RefusedProjects.Add(@"\\192.0.2.1\hexide\Remote.vbp");
        groupReach.MayTell(grouped).Should().BeFalse("the group's refusal is read whenever the group's refusals change");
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

        asked.Should().ContainSingle().Which.Should().Be("Start Some Server for Sample?   • Module1.bas (downloaded)");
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
