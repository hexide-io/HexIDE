using Avalonia.Headless.XUnit;
using HexIDE.Addins;
using HexIDE.Conversations;
using HexIDE.Debugging;
using HexIDE.Desktop.Server;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Make Project Group with its default options, and a make or a start that builds with VB6 in place, make a program where its
/// project file says, and show no save dialog. So each asks before it writes one outside the project's folder and its group's,
/// and before it replaces a file it didn't make itself.
/// </summary>
public sealed class ProgramPlaceTests : IDisposable
{
    private const string Outside = "Str.Dialog.ProgramPlace.Outside";
    private const string Replaced = "Str.Dialog.ProgramPlace.Replaced";
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-place-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IEventBus events = Substitute.For<IEventBus>();
    private readonly IProjectManager manager = Substitute.For<IProjectManager>();
    private readonly ILocalizationService strings = Substitute.For<ILocalizationService>();
    private readonly IProjectToolchain compiler = TestMakers.InstalledCompiler();
    private readonly List<(string Text, MessageBoxLayout Layout)> asked = [];
    private readonly List<string> started = [];
    private readonly List<ProjectDefinition> loaded = [];
    private Func<MessageBoxResult> answer = () => MessageBoxResult.No;

    public ProgramPlaceTests()
    {
        // The key itself, with the placeholder of those whose path the assertions read back.
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            var key and ("Str.FilePicker.ReplaceExisting" or "Str.Dialog.ProgramPlace.Changed" or "Str.MakeProject.Failed"
                or "Str.Menu.Run.RunWith.MakeAndStart" or "Str.Menu.File.MakeWith.Bitness") => key + " | {0}",
            var key => key,
        });
        // The group's own dialog is built with its defaults; the question is answered, and kept as the text it shows.
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            if (call.Arg<IDialog>() is not ProgramPlacesViewModel question)
                return true;
            asked.Add((string.Join("\n\n", question.Sections.Select(section => section.Heading + "\n" + List([.. section.Paths]))
                .Append(question.Question)), MessageBoxLayout.SecondButtonDefault
                | (question.IsSecurityPrompt ? MessageBoxLayout.SecurityPrompt : 0)));
            return answer() == MessageBoxResult.Yes;
        });
        manager.LoadedProjects.Returns(loaded);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            asked.Add((call.ArgAt<string>(0), call.ArgAt<MessageBoxLayout>(5)));
            return answer();
        });
        // Each build makes new bytes, as VB6's rebuilds do.
        compiler.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(call => Built(call.Arg<ToolchainBuildRequest>()));
        var standalone = Directory.CreateDirectory(Path.Join(root, "ide", "standalone")).FullName;
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;

    private string Work => Path.Join(root, "work");
    private string Elsewhere => Directory.CreateDirectory(Path.Join(root, "elsewhere")).FullName;
    private string Profile => Path.Join(root, "profile");

    private NetworkOutputConsent Consent() => new(() => new ConsentStore(Path.Join(Profile, "network-output-consent.json")));

    // A new service each time, over the same profile, as the IDE's next start has.
    private ProjectService Service()
    {
        var service = new ProjectService(() => throw new InvalidOperationException(), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            Substitute.For<IUserSidecarService>(), new FileBaselineStore(), strings,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), networkOutput: Consent(),
            runRecords: new ProjectRunRecords(Path.Join(Profile, "records")));
        service.WithMaker(Path.Join(root, "ide"));
        return service;
    }

    private Vb6 Compiler(Func<string, bool>? exists = null) => new(this) { FileExists = exists ?? File.Exists };

    private ProjectDefinition Project(string name, string exeName32, string? path32 = null)
    {
        var folder = Directory.CreateDirectory(Path.Join(Work, name)).FullName;
        var project = new ProjectDefinition(VBProjectType.EXE, name) { AbsolutePath = Path.Join(folder, name + ".vbp") };
        File.WriteAllText(project.AbsolutePath, "Type=Exe\r\n");
        project.UnknownPreSectionLines.Add((0, $"ExeName32=\"{exeName32}\""));
        if (path32 is not null)
            project.UnknownPreSectionLines.Add((1, $"Path32=\"{path32}\""));
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule) { AbsolutePath = Path.Join(folder, "Module1.bas") };
        module.UpdateCode("Sub Main()\nEnd Sub");
        project.AddModule(module);
        File.WriteAllText(module.AbsolutePath, "original module");
        loaded.Add(project);
        return project;
    }

    private static Task<ToolchainResult?> Built(ToolchainBuildRequest request)
    {
        File.WriteAllText(request.Program, "built " + Guid.NewGuid());
        return Task.FromResult<ToolchainResult?>(new ToolchainResult(true, "", [], [request.Program]));
    }

    private static string List(params string[] paths) => string.Join("\n", paths.Select(path => "  • " + path));

    private static async Task<MakeOutcomes.Outcome> OutcomeOf(MakeOutcomes.Make make) =>
        await make.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    // --- Make Project Group ---

    [Vb6Format]
    [Fact]
    public async Task A_group_make_asks_before_it_replaces_a_file_outside_the_projects_folder()
    {
        var there = Path.Join(Elsewhere, "Made.exe");
        File.WriteAllText(there, "already there");
        Project("P1", "Made.exe", @"..\..\elsewhere");

        await Service().MakeProjectGroup();

        File.ReadAllText(there).Should().Be("already there", "nobody agreed to replace it");
        Directory.GetFiles(Elsewhere).Should().Equal(there);
        asked.Should().ContainSingle().Which.Text.Should().Be(
            $"{Outside}\n{List(there)}\n\n{Replaced}\n{List(there)}\n\nStr.Dialog.ProgramPlace.AskOutsideAndReplace");
    }

    [Vb6Format]
    [Fact]
    public async Task A_group_make_asks_before_it_writes_a_new_program_outside_the_projects_folder()
    {
        Project("P1", "Made.exe", @"..\..\elsewhere");

        await Service().MakeProjectGroup();

        Directory.GetFiles(Elsewhere).Should().BeEmpty("nobody agreed to put a program there");
        var question = asked.Should().ContainSingle().Which;
        question.Text.Should().Be($"{Outside}\n{List(Path.Join(Elsewhere, "Made.exe"))}\n\nStr.Dialog.ProgramPlace.AskOutside");
        question.Layout.Should().Be(MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt, "No is the default, and only a person answers");
        File.Exists(Path.Join(Profile, "network-output-consent.json")).Should().BeFalse("a No isn't kept");
    }

    // The Yes is kept for the project and folder, and what HexIDE made there is its own to replace, so building again is quiet.
    [Vb6Format]
    [Fact]
    public async Task A_Yes_makes_it_there_and_the_next_group_make_asks_nothing()
    {
        Project("P1", "Made.exe", @"..\..\elsewhere");
        answer = () => MessageBoxResult.Yes;
        await Service().MakeProjectGroup();
        File.ReadAllText(Path.Join(Elsewhere, "Made.exe")).Should().Be("runner");

        File.WriteAllText(Path.Join(root, "ide", "standalone", Vb6ProjectMaker.StandaloneRunnerName()!), "a newer runner");
        await Service().MakeProjectGroup();

        asked.Should().ContainSingle();
        File.ReadAllText(Path.Join(Elsewhere, "Made.exe")).Should().Be("a newer runner");
    }

    // The folder was agreed to, not every file in it.
    [Vb6Format]
    [Fact]
    public async Task A_file_that_changed_since_HexIDE_made_it_is_asked_about_even_in_an_agreed_folder()
    {
        Project("P1", "Made.exe", @"..\..\elsewhere");
        answer = () => MessageBoxResult.Yes;
        await Service().MakeProjectGroup();
        var program = Path.Join(Elsewhere, "Made.exe");
        File.WriteAllText(program, "someone else's now");
        answer = () => MessageBoxResult.No;

        await Service().MakeProjectGroup();

        File.ReadAllText(program).Should().Be("someone else's now");
        asked.Should().HaveCount(2);
        asked[1].Text.Should().Be($"{Replaced}\n{List(program)}\n\nStr.Dialog.ProgramPlace.AskReplace");
        asked[1].Layout.Should().HaveFlag(MessageBoxLayout.SecurityPrompt, "it's outside the project's folder");
    }

    // Beside the project, replacing is an ordinary question, which automation may answer; HexIDE's own file is replaced unasked.
    [Vb6Format]
    [Fact]
    public async Task In_the_projects_folder_only_a_file_HexIDE_did_not_make_is_asked_about()
    {
        var project = Project("P1", "Made.exe");
        var program = Path.Join(Path.GetDirectoryName(project.AbsolutePath), "Made.exe");
        File.WriteAllText(program, "already there");

        await Service().MakeProjectGroup();

        File.ReadAllText(program).Should().Be("already there");
        asked.Should().Equal(($"{Replaced}\n{List(program)}\n\nStr.Dialog.ProgramPlace.AskReplace", MessageBoxLayout.SecondButtonDefault));

        answer = () => MessageBoxResult.Yes;
        await Service().MakeProjectGroup();
        await Service().MakeProjectGroup();

        asked.Should().HaveCount(2, "the third make replaces what the second made");
        File.ReadAllText(program).Should().Be("runner");
    }

    [Vb6Format]
    [Fact]
    public async Task A_program_in_the_groups_folder_is_not_outside()
    {
        Project("P1", "Made.exe", @"..\bin");
        manager.CurrentGroup.Returns(new ProjectGroupDefinition("Group") { AbsolutePath = Path.Join(Work, "Group.vbg") });

        await Service().MakeProjectGroup();

        asked.Should().BeEmpty();
        File.Exists(Path.Join(Work, "bin", "Made.exe")).Should().BeTrue();
    }

    // One question, before the first build, whatever the number of projects.
    [Vb6Format]
    [Fact]
    public async Task A_group_is_asked_about_once_and_a_No_makes_none_of_it()
    {
        var inside = Project("P1", "One.exe");
        Project("P2", "Two.exe", @"..\..\elsewhere");
        Project("P3", "Three.exe", @"..\..\elsewhere\deeper");

        await Service().MakeProjectGroup();

        asked.Should().ContainSingle().Which.Text.Should().Contain(
            List(Path.Join(Elsewhere, "Two.exe"), Path.Join(Elsewhere, "deeper", "Three.exe"))).And.NotContain("One.exe");
        File.Exists(Path.Join(Path.GetDirectoryName(inside.AbsolutePath), "One.exe")).Should().BeFalse("the question comes before the first build");
        Directory.GetFileSystemEntries(Elsewhere).Should().BeEmpty();
    }

    // Asked about as it was, so what came while the question was open isn't covered by its Yes: once more is asked, and what
    // comes after that stops the make, since the project points at its copies by then.
    [Vb6Format]
    [Fact]
    public async Task What_arrives_after_the_answer_is_not_replaced_by_it()
    {
        Project("P1", "Made.exe", @"..\..\elsewhere");
        var program = Path.Join(Elsewhere, "Made.exe");
        var arrivals = 0;
        answer = () =>
        {
            File.WriteAllText(program, new string('x', ++arrivals));
            return MessageBoxResult.Yes;
        };

        await Service().MakeProjectGroup();

        asked.Should().HaveCount(2);
        asked[1].Text.Should().StartWith(Replaced);
        File.ReadAllText(program).Should().Be("xx");
        await windows.Received(1).MessageBox($"Str.MakeProject.Failed | Str.Dialog.ProgramPlace.Changed | {program}", icon: MessageBoxIcon.Error);
    }

    // A link in the project's own folder is judged by where it leads.
    [Vb6Format]
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public async Task A_folder_that_is_a_link_is_asked_about_as_the_folder_it_leads_to()
    {
        var project = Project("P1", "Made.exe", "out");
        Directory.CreateSymbolicLink(Path.Join(Path.GetDirectoryName(project.AbsolutePath), "out"), Elsewhere);

        await Service().MakeProjectGroup();

        asked.Should().ContainSingle().Which.Text.Should().Contain(List(Path.Join(Elsewhere, "Made.exe")));
        Directory.GetFiles(Elsewhere).Should().BeEmpty();
    }

    // A kept Yes is for where the program landed, so a link pointed somewhere else asks again.
    [Vb6Format]
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public async Task A_kept_Yes_does_not_follow_a_link_somewhere_else()
    {
        var project = Project("P1", "Made.exe", "out");
        var link = Path.Join(Path.GetDirectoryName(project.AbsolutePath), "out");
        Directory.CreateSymbolicLink(link, Elsewhere);
        answer = () => MessageBoxResult.Yes;
        await Service().MakeProjectGroup();
        var other = Directory.CreateDirectory(Path.Join(root, "other")).FullName;
        Directory.Delete(link);
        Directory.CreateSymbolicLink(link, other);
        answer = () => MessageBoxResult.No;

        await Service().MakeProjectGroup();

        asked.Should().HaveCount(2);
        asked[1].Text.Should().Contain(List(Path.Join(other, "Made.exe")));
        Directory.GetFiles(other).Should().BeEmpty();
    }

    // #8765: an empty extension is no extension to .NET, and the dialog made "Made." of "Made". Only off Windows does this bite.
    [Vb6Format]
    [Fact]
    public async Task The_make_dialog_adds_exe_on_Windows_and_nothing_elsewhere()
    {
        var project = Project("P1", "Made.exe");
        Avalonia.Platform.Storage.FilePickerSaveOptions? shown = null;
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(call =>
        {
            shown = call.Arg<Avalonia.Platform.Storage.FilePickerSaveOptions>();
            return Task.FromResult<string?>(null);
        });

        var make = () => Service().MakeProject(project);

        await make.Should().ThrowAsync<OperationCanceledException>();
        shown!.DefaultExtension.Should().Be(OperatingSystem.IsWindows() ? "exe" : null);
    }

    // A caller that gives a path showed it in no dialog either.
    [Vb6Format]
    [Fact]
    public async Task A_make_given_a_path_asks_as_a_groups_does()
    {
        var project = Project("P1", "Made.exe");

        var make = () => Service().MakeProject(project, Path.Join(Elsewhere, "Given.exe"));

        await make.Should().ThrowAsync<OperationCanceledException>();
        asked.Should().ContainSingle().Which.Text.Should().StartWith(Outside);
        Directory.GetFiles(Elsewhere).Should().BeEmpty();
    }

    // A project or group file in the person's home folder, in a folder that holds it, or in a drive's root would own everything
    // below. Only what is directly there is its own, so a program beside its project still asks nothing.
    [Vb6Format]
    [Theory]
    [InlineData("home", "home/Made.exe", true)]
    [InlineData("home", "home/deeper/Made.exe", false)]
    [InlineData("", "home/deeper/Made.exe", false)]
    [InlineData("home/work", "home/work/deeper/Made.exe", true)]
    [InlineData("home/work", "home/other/Made.exe", false)]
    public void A_folder_too_broad_to_be_a_projects_own_holds_only_what_is_directly_in_it(string project, string program, bool inside)
    {
        var home = Directory.CreateDirectory(Path.Join(root, "home")).FullName;
        var owner = Path.Join(root, project, "P1.vbp");
        var made = Path.Join(root, program);
        var expected = inside ? ProgramPlace.Inside : ProgramPlace.Outside;

        Places(home).Judge(owner, made).Place.Should().Be(expected);

        // The same for the open group's folder, with a project somewhere else.
        manager.CurrentGroup.Returns(new ProjectGroupDefinition("Group") { AbsolutePath = Path.Join(root, project, "Group.vbg") });
        Places(home).Judge(Path.Join(root, "apart", "P1", "P1.vbp"), made).Place.Should().Be(expected);
    }

    [Vb6Format]
    [Theory]
    [InlineData("Made.exe", true)]
    [InlineData("hexide-no-such-folder/Made.exe", false)]
    public void A_drives_root_holds_only_what_is_directly_in_it(string program, bool inside)
    {
        var drive = Path.GetPathRoot(root)!;   // with no home folder known, so the root alone decides

        Places("").Judge(Path.Join(drive, "P1.vbp"), Path.Join(drive, program)).Place
            .Should().Be(inside ? ProgramPlace.Inside : ProgramPlace.Outside);
    }

    // A program's name can be a link to a file. What was agreed to is that file, so a change to it is a change.
    [Vb6Format]
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public async Task A_change_to_the_file_a_link_leads_to_is_noticed()
    {
        var project = Project("P1", "Made.exe");
        var link = Path.Join(Path.GetDirectoryName(project.AbsolutePath), "Made.exe");
        var target = Path.Join(Elsewhere, "Target.exe");
        File.WriteAllText(target, "as agreed");
        File.CreateSymbolicLink(link, target);
        answer = () => MessageBoxResult.Yes;
        var program = new ProgramPlaces.Program("P1", project.AbsolutePath!, [link], _ => false);
        var agreed = new ProgramPlaces.Agreed();
        var places = Places(root);
        (await places.MayWriteAsync([program], agreed, null)).Should().Be(ProgramPlaces.Answer.Yes);
        places.ChangedSince(agreed, program).Should().BeNull();

        File.WriteAllText(target, "changed since then");

        places.ChangedSince(agreed, program).Should().Be(link);
    }

    // Between the question and the write, a folder can come to lead to another computer. The write is stopped, and nothing asks
    // that computer whether the file is there.
    [Vb6Format]
    [Fact]
    public async Task A_place_that_came_to_be_on_another_computer_is_stopped_without_asking_there()
    {
        var project = Project("P1", "Made.exe");
        var file = Path.Join(Path.GetDirectoryName(project.AbsolutePath), "Made.exe");
        var asks = new List<string>();
        var places = new ProgramPlaces(Consent(), windows, strings, manager)
            { Home = "", FileExists = path => { asks.Add(path); return false; } };
        var program = new ProgramPlaces.Program("P1", project.AbsolutePath!, [file], _ => false);
        var agreed = new ProgramPlaces.Agreed();
        (await places.MayWriteAsync([program], agreed, null)).Should().Be(ProgramPlaces.Answer.Yes);
        asks.Should().Equal(file);
        asks.Clear();
        var walk = HexIDE.IO.LocalPath.Attributes;
        try
        {
            HexIDE.IO.LocalPath.Attributes = path => path == file ? throw new IOException("a test target the walk refuses") : walk(path);

            places.ChangedSince(agreed, program).Should().Be(file);
        }
        finally { HexIDE.IO.LocalPath.Attributes = walk; }

        asks.Should().BeEmpty();
    }

    // What lands outside comes first, and the question says which kind it is.
    [Fact]
    public void The_question_lists_what_lands_outside_first()
    {
        var both = new ProgramPlacesViewModel(["/a/Out.exe"], ["/b/There.exe"], security: true, strings);
        var replacing = new ProgramPlacesViewModel([], ["/b/There.exe"], security: false, strings);

        both.Sections.Select(section => section.Heading).Should().Equal(Outside, Replaced);
        both.Question.Should().Be("Str.Dialog.ProgramPlace.AskOutsideAndReplace");
        ((ISecurityPrompt)both).IsSecurityPrompt.Should().BeTrue();
        replacing.Sections.Should().ContainSingle().Which.Paths.Should().Equal("/b/There.exe");
        replacing.Question.Should().Be("Str.Dialog.ProgramPlace.AskReplace");
        ((ISecurityPrompt)replacing).IsSecurityPrompt.Should().BeFalse("automation may answer about files beside the project");
    }

    // The lists scroll, so each says how many are in it, and the question, which is always in view, names all that a Yes agrees to.
    [Fact]
    public void The_question_counts_each_list_and_says_when_files_would_be_replaced()
    {
        var english = new LocalizationService();
        var both = new ProgramPlacesViewModel(["/a/1.exe", "/a/2.exe", "/a/3.exe"], ["/b/1.exe", "/b/2.exe"], security: true, english);
        var outside = new ProgramPlacesViewModel(["/a/1.exe"], [], security: true, english);

        both.Sections.Select(section => section.Heading).Should().Equal(
            "Programs to make outside their project's folder, where the project file says (3):",
            "Files already there, which would be replaced (2):");
        both.Question.Should().StartWith("Make them there, and replace the files listed? If you choose Yes, HexIDE remembers each folder");
        outside.Question.Should().StartWith("Make them there? If you choose Yes, HexIDE remembers each folder");
    }

    private ProgramPlaces Places(string home) => new(Consent(), windows, strings, manager) { Home = home };

    // --- Automation ---

    [Vb6Format]
    [Fact]
    public async Task A_group_make_says_it_waits_on_the_person_and_then_what_it_made()
    {
        Project("P1", "Made.exe", @"..\..\elsewhere");
        var program = Path.Join(Elsewhere, "Made.exe");
        MakeOutcomes.Make? waiting = null;
        MakeOutcomes.Stage? stage = null;
        answer = () =>
        {
            waiting = MakeOutcomes.Latest;
            stage = waiting!.Current;
            return MessageBoxResult.Yes;
        };

        await Service().MakeProjectGroup();

        stage.Should().Be(MakeOutcomes.Stage.AskingPlaces);
        waiting!.AskedPlaces.Should().Equal(program);
        MakeReply.AskingPlaces([program]).Should().Contain("a security prompt is open").And.Contain(program)
            .And.Contain("their security decision").And.NotContain("interact");
        (await OutcomeOf(waiting)).ProgramPath.Should().Be(program, "the Make that asked goes on to be the first project's");
    }

    [Vb6Format]
    [Fact]
    public async Task A_declined_group_make_says_so()
    {
        Project("P1", "Made.exe", @"..\..\elsewhere");

        await Service().MakeProjectGroup();

        var outcome = await OutcomeOf(MakeOutcomes.Latest!);
        outcome.WhyNot.Should().StartWith("the developer said No to where the project file puts a program");
        outcome.BoxOpen.Should().BeFalse();
    }

    // --- Make with VB6 and Start with VB6 ---

    [Vb6Format]
    [Fact]
    public async Task Make_with_VB6_asks_before_it_makes_a_new_program_outside_the_projects_folder()
    {
        var project = Project("P1", "Made.exe", @"..\..\elsewhere");

        (await Compiler().MakeWithVb6Async(project)).Should().BeFalse();

        asked.Should().Equal(($"{Outside}\n{List(Path.Join(Elsewhere, "Made.exe"))}\n\nStr.Dialog.ProgramPlace.AskOutside",
            MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt));
        await compiler.DidNotReceiveWithAnyArgs().BuildAsync(default!);
        (await OutcomeOf(MakeOutcomes.Latest!)).WhyNot.Should().Be("permission to make the program outside the project's folder was declined");
    }

    // The folder and the file in it are one question, and a Yes covers starting the program there too.
    [Vb6Format]
    [Fact]
    public async Task A_Yes_to_Make_with_VB6_covers_the_file_there_and_Start_with_VB6()
    {
        var project = Project("P1", "Made.exe", @"..\..\elsewhere");
        var program = Path.Join(Elsewhere, "Made.exe");
        File.WriteAllText(program, "already there");
        answer = () => MessageBoxResult.Yes;

        (await Compiler().MakeWithVb6Async(project)).Should().BeTrue();

        asked.Should().ContainSingle().Which.Text.Should().Contain(Outside).And.Contain(Replaced);
        File.Delete(program);
        await Compiler().RunWithVb6Async(project);
        asked.Should().ContainSingle();
        started.Should().Equal(program);
    }

    [Vb6Format]
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Make_with_VB6_names_the_whole_path_when_it_would_replace_a_file_away_from_the_project(bool away)
    {
        var project = Project("P1", "Made.exe", away ? @"..\..\elsewhere" : null);
        var program = Path.Join(away ? Elsewhere : Path.GetDirectoryName(project.AbsolutePath), "Made.exe");
        answer = () => MessageBoxResult.Yes;
        (await Compiler().MakeWithVb6Async(project)).Should().BeTrue();
        asked.Clear();
        answer = () => MessageBoxResult.No;

        (await Compiler().MakeWithVb6Async(project)).Should().BeFalse();

        asked.Should().Equal(($"Str.FilePicker.ReplaceExisting | {(away ? program : "Made.exe")}",
            MessageBoxLayout.SecondButtonDefault | (away ? MessageBoxLayout.SecurityPrompt : MessageBoxLayout.None)));
    }

    [Vb6Format]
    [Fact]
    public async Task Make_with_VB6_stops_when_a_file_arrives_after_it_asked()
    {
        var project = Project("P1", "Made.exe", @"..\..\elsewhere");
        var program = Path.Join(Elsewhere, "Made.exe");
        answer = () => MessageBoxResult.Yes;
        events.When(bus => bus.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>())).Do(_ => File.WriteAllText(program, "just arrived"));

        (await Compiler().MakeWithVb6Async(project)).Should().BeFalse();

        File.ReadAllText(program).Should().Be("just arrived");
        await windows.Received(1).MessageBox($"Str.Dialog.ProgramPlace.Changed | {program}", "Str.Vb6Toolchain.BuildFailedTitle",
            MessageBoxButtons.Ok, MessageBoxIcon.Warning);
    }

    [Vb6Format]
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public async Task Make_with_VB6_stops_when_its_folder_becomes_a_link_after_it_asked()
    {
        var project = Project("P1", "Made.exe", "out");
        var folder = Directory.CreateDirectory(Path.Join(Path.GetDirectoryName(project.AbsolutePath), "out")).FullName;
        events.When(bus => bus.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>())).Do(_ =>
        {
            Directory.Delete(folder);
            Directory.CreateSymbolicLink(folder, Elsewhere);
        });

        (await Compiler().MakeWithVb6Async(project)).Should().BeFalse();

        asked.Should().BeEmpty();
        Directory.GetFiles(Elsewhere).Should().BeEmpty();
    }

    // The program's own name can be the link. One to another computer is asked about before anything asks whether it's there,
    // which would contact that computer.
    [Vb6Format]
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public async Task A_program_whose_name_is_a_link_to_another_computer_is_not_looked_at_before_it_is_agreed()
    {
        var project = Project("P1", "Made.exe");
        var program = Path.Join(Path.GetDirectoryName(project.AbsolutePath), "Made.exe");
        var target = Path.Join(Elsewhere, "Target.exe");
        File.WriteAllText(target, "there");
        File.CreateSymbolicLink(program, target);
        var walk = HexIDE.IO.LocalPath.Attributes;
        var looked = new List<string>();
        try
        {
            // A folder the walk can't follow is judged as another computer's, as a share is on Windows.
            HexIDE.IO.LocalPath.Attributes = path => path == Elsewhere ? throw new IOException("a test target the walk refuses") : walk(path);

            (await Compiler(path => { looked.Add(path); return File.Exists(path); }).MakeWithVb6Async(project)).Should().BeFalse();
        }
        finally { HexIDE.IO.LocalPath.Attributes = walk; }

        asked.Should().ContainSingle().Which.Text.Should().Be("Str.Dialog.NetworkOutput.Make", "it gets that question, and never both");
        looked.Should().BeEmpty();
    }

    // --- What was agreed, in Options ---

    [Vb6Format]
    [Fact]
    public async Task A_kept_folder_is_listed_and_forgetting_it_asks_again()
    {
        var project = Project("P1", "Made.exe", @"..\..\elsewhere");
        answer = () => MessageBoxResult.Yes;
        await Service().MakeProjectGroup();
        var consent = Consent();

        var kept = consent.Kept().Should().ContainSingle().Which;
        kept.Kind.Should().Be(KeptConsentKind.Run, "it covers making and starting the program there");
        kept.Owner.Should().Be(project.AbsolutePath);
        kept.Target.Should().Be(Elsewhere);
        consent.Forget(kept.Keys);
        await Service().MakeProjectGroup();

        asked.Should().HaveCount(2);
        asked[1].Text.Should().StartWith(Outside);
    }

    // --- Each way a person starts an in-place build (#7635 left these as the only ones) ---

    public enum Way { FileMake, MakeWith, StartOnceWith, F5 }

    // Taken from the menu's own command, or the start F5 makes, down to the toolchain. A second toolchain is asked about as VB6's
    // is: HexIDE asks before it hands either one the project.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(Way.FileMake, false)]
    [InlineData(Way.FileMake, true)]
    [InlineData(Way.MakeWith, false)]
    [InlineData(Way.MakeWith, true)]
    [InlineData(Way.StartOnceWith, false)]
    [InlineData(Way.StartOnceWith, true)]
    [InlineData(Way.F5, false)]
    [InlineData(Way.F5, true)]
    public async Task Each_way_to_build_in_place_asks_before_a_program_goes_outside_the_projects_folder(Way way, bool second)
    {
        var project = Project("P1", "Made.exe", @"..\..\elsewhere");
        var program = Path.Join(Elsewhere, "Made.exe");
        manager.StartupProject.Returns(project);
        var types = TestMakers.Vb6WithMaker(Path.GetTempPath(), compiler);
        var toolchain = compiler;
        if (second)
        {
            toolchain = TestMakers.InstalledCompiler();
            toolchain.Id.Returns("second");
            toolchain.CaptionKey.Returns("Str.MakeProject.TestCompiler");
            toolchain.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(call => Built(call.Arg<ToolchainBuildRequest>()));
            types.Toolchains.Register(toolchain, Vb6ProjectType.Id, TestMakers.BasicProvider, TestMakers.BasicProvider.Id);
        }

        await TakeAsync(way, project, toolchain.Id, types);

        asked.Should().Equal(($"{Outside}\n{List(program)}\n\nStr.Dialog.ProgramPlace.AskOutside",
            MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt));
        await toolchain.DidNotReceiveWithAnyArgs().BuildAsync(default!);
        File.Exists(program).Should().BeFalse();
        started.Should().BeEmpty();

        answer = () => MessageBoxResult.Yes;
        await TakeAsync(way, project, toolchain.Id, types);

        asked.Should().HaveCount(2).And.OnlyContain(question => question.Text.StartsWith(Outside));
        await toolchain.Received(1).BuildAsync(Arg.Is<ToolchainBuildRequest>(request => request.Program == program));
        if (second)
            await compiler.DidNotReceiveWithAnyArgs().BuildAsync(default!);
        started.Should().Equal(way is Way.StartOnceWith or Way.F5 ? [program] : []);
    }

    private async Task TakeAsync(Way way, ProjectDefinition project, string toolchainId, ContributedProjects types)
    {
        var builder = new Vb6(this, types);
        var records = new ProjectRunRecords(Path.Join(Profile, "records"));
        // As the menus are given it: the registry's own, which contains one that throws.
        var toolchain = types.Toolchains.For(project).Single(offered => offered.Id == toolchainId);
        if (way is Way.FileMake or Way.MakeWith)
        {
            var kept = new MakeChoiceStore(records);
            var makes = new ProjectToolchainMakes(types, kept, Service(), builder, windows, strings);
            var focus = Substitute.For<HexIDE.Projects.IFocusedProjectUtil>();
            focus.FocusedOrStartupProject.Returns(project);
            var menu = new MakeWithMenuViewModel(makes, kept, focus, strings);
            menu.Refresh();
            if (way is Way.MakeWith)
                menu.Makes.Single(item => item.Header.EndsWith(toolchain.CaptionKey)).Command.Execute(null);
            else
            {
                menu.Choices.Single(item => item.Header.EndsWith(toolchain.CaptionKey)).Command.Execute(null);
                await makes.MakeAsync(project);
            }
        }
        else
        {
            var engine = new StandInRunEngine();
            var kept = new RunChoiceStore(records);
            var runner = new ProjectRunnerService(events, manager, strings, engine.Debugger, Substitute.For<IBreakpointService>(),
                new WatchService(), new RunScope(), engine, types, builder, runChoices: kept);
            await using var log = new ConversationLog();
            var menu = new RunWithMenuViewModel(new DebugLaunchService(new ExternalDebugService(log)), kept, manager, runner, strings,
                types, builder, engine);
            menu.Refresh();
            if (way is Way.StartOnceWith)
                menu.Starts.Single(item => item.Header.EndsWith(toolchain.CaptionKey)).Command.Execute(null);
            else
            {
                menu.Choices.Single(item => item.Header.EndsWith(toolchain.CaptionKey)).Command.Execute(null);
                runner.StartDefaultProject();
            }
            engine.Prepared.Should().Be(0, "nothing runs in the IDE in its place");
        }

        for (var waited = 0; builder.IsBuilding && waited < 1000; waited++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        builder.IsBuilding.Should().BeFalse();
    }

    private sealed class Vb6(ProgramPlaceTests test, ContributedProjects? types = null) : Vb6ToolchainService(
        Substitute.For<ILspClient>(), test.events, test.windows, test.strings,
        new CodeTrust(test.windows, test.strings, _ => false), new ProjectRunRecords(Path.Join(test.Profile, "records")),
        types ?? TestMakers.Vb6WithMaker(Path.GetTempPath(), test.compiler), test.Consent(), new BuildGuard(), test.manager,
        TestMakers.OwnFiles)
    {
        internal override void StartExe(string exePath) => test.started.Add(exePath);
    }
}
