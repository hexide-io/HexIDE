using HexIDE.Addins;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Making;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A project's <c>Path32</c> can name a folder on another computer, and a download can carry the project, so Make, Run with
/// VB6 and Make Project Group ask before anything touches that folder (#5930). Writing there offers that computer the
/// signed-in account's credentials, and whoever controls it can swap the program between Make and Run. Every path a check
/// or a read asks about is recorded, and each folder is on its own address in 203.0.113.0/24, which is never routed.
/// A <c>\\host\share</c> folder names another computer only on Windows. Under WSL, Make asked nothing for the same Path32
/// (measured 12-07). The likely reason, not checked: the made path's two leading slashes collapse into a path under <c>/</c>.
/// </summary>
public sealed class NetworkOutputFolderTests : IDisposable
{
    private const string MakeQuestion = "Str.Dialog.NetworkOutput.Make";
    private const string RunQuestion = "Str.Dialog.NetworkOutput.Run";
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-5930-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService strings = Substitute.For<ILocalizationService>();
    private readonly IProjectToolchain toolchain = TestMakers.InstalledCompiler();
    private readonly List<string> touched = [];
    private readonly List<string> asked = [];
    private readonly List<string> started = [];
    private readonly Func<string, FileAttributes> attributes = HexIDE.IO.LocalPath.Attributes;
    private MessageBoxResult answer = MessageBoxResult.No;

    public NetworkOutputFolderTests()
    {
        // The key itself, except the two questions', whose placeholders the assertions read back.
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() is var key
            && key.StartsWith("Str.Dialog.NetworkOutput.", StringComparison.Ordinal) ? key + " | {0} | {1}" : key);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            asked.Add(call.ArgAt<string>(0));
            return answer;
        });
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            if (call.Arg<IDialog>() is not HexIDE.Forms.ViewModels.ProgramPlacesViewModel question)
                return true;
            asked.Add(question.Sections[0].Heading);
            return answer == MessageBoxResult.Yes;
        });
        toolchain.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(call =>
        {
            touched.Add("build " + call.Arg<ToolchainBuildRequest>().Program);
            return Task.FromResult<ToolchainResult?>(new ToolchainResult(true, "", [], [call.Arg<ToolchainBuildRequest>().Program]));
        });
        // The walk's reads. One on a test address is recorded and refused, so a walk that asked contacts nothing.
        HexIDE.IO.LocalPath.Attributes = path =>
        {
            if (path.StartsWith(@"\\203.0.113.", StringComparison.Ordinal))
            {
                touched.Add("attributes " + path);
                throw new IOException("asked a network path: " + path);
            }
            return attributes(path);
        };
    }

    public void Dispose()
    {
        HexIDE.IO.LocalPath.Attributes = attributes;
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    public static bool OnWindowsWithLinks => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    public static bool AdminShareAnswers => CompanionReachableTests.AdminShareAnswers;

    private string Folder => Path.Join(root, "P");

    private string ProfileStore => Path.Join(root, "profile", "network-output-consent.json");

    private NetworkOutputConsent InProfile() => new(() => new ConsentStore(ProfileStore));

    private ProjectDefinition Project(string path32, string? folder = null)
    {
        folder ??= Folder;
        Directory.CreateDirectory(folder);
        var project = StandInForms.CreateProjectWithForm();
        project.AbsolutePath = Path.Join(folder, "P.vbp");
        project.UnknownPreSectionLines.Add((0, "ExeName32=\"Out.exe\""));
        project.UnknownPreSectionLines.Add((1, $"Path32=\"{path32}\""));
        File.WriteAllText(project.AbsolutePath, $"Type=Exe\r\nExeName32=\"Out.exe\"\r\nPath32=\"{path32}\"\r\n");
        return project;
    }

    private Vb6 Toolchain(NetworkOutputConsent? consent = null, Func<string, bool>? exists = null) =>
        new(this, consent ?? InProfile())
        {
            FileExists = path => { touched.Add("exists " + path); return exists?.Invoke(path) ?? false; },
            // Each build makes new bytes, as VB6's rebuilds do (oracle PR #6692): Run starts only a program its build changed
            // (#6666), so a fake whose program never changes would be refused its second Run.
            OpenRead = path =>
            {
                touched.Add("read " + path);
                return new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
                    "built " + touched.Count(entry => entry.StartsWith("build ", StringComparison.Ordinal))));
            },
        };

    private bool Built(string exePath) => touched.Contains("build " + exePath);

    private IEnumerable<string> OnOtherComputers => touched.Where(entry => entry.Contains(@"\\203.0.113.", StringComparison.Ordinal));

    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;

    // The folder can lead somewhere else by the time the build ends: here it was swapped for a link to a folder the walk
    // refuses, as a share is refused on Windows. Make asks again before it reads what the build wrote, as Run does, and a
    // No leaves the outcome saying nothing was checked, with nothing read through the link (#5930, #7550).
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public async Task A_Make_whose_folder_became_a_link_elsewhere_asks_before_reading_what_it_built()
    {
        var output = Path.Join(Folder, "out");
        var other = Path.Join(root, "other");
        var project = Project("out");
        Directory.CreateDirectory(output);
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Join(other, "Out.exe"), "replacement file!");
        var walk = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path => path == other ? throw new IOException("a test target the walk refuses") : walk(path);
        toolchain.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(call =>
        {
            var request = call.Arg<ToolchainBuildRequest>();
            touched.Add("build " + request.Program);
            File.WriteAllText(request.Program, "made");
            Directory.Move(output, output + "-built");
            Directory.CreateSymbolicLink(output, other);
            return Task.FromResult<ToolchainResult?>(new ToolchainResult(true, "", [], [request.Program]));
        });

        await Toolchain(exists: File.Exists).MakeWithVb6Async(project);

        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        asked.Should().ContainSingle().Which.Should().StartWith(MakeQuestion);
        outcome.WhyNot.Should().StartWith($"the build finished, but {output} now leads to another computer");
        outcome.ProgramSize.Should().Be(0);
        touched.SkipWhile(entry => !entry.StartsWith("build ", StringComparison.Ordinal)).Skip(1).Should().BeEmpty();
    }

    // Both the name and the folder are the project's own text. A character that reverses what follows, or hides, could make the
    // folder read as another one, and a long one could push the rest of the question away.
    [WindowsOnlyFact]
    public async Task The_question_shows_the_projects_name_and_folder_with_nothing_hidden_or_reversed_and_both_ends_of_a_long_one()
    {
        var hidden = string.Concat("\u202E", "\u200B", char.ConvertFromUtf32(0xE0041));
        var project = Project($@"\\203.0.113.140\s{hidden}\{new string('a', 150)}\{new string('b', 150)}\bin{hidden}");
        project.Name = $"P{hidden}Q\nMake it there";

        (await Toolchain().MakeWithVb6Async(project)).Should().BeFalse();

        var question = asked.Should().ContainSingle().Subject;
        question.EnumerateRunes().Should().NotContain(rune => System.Text.Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.Format);
        question.Should().Contain("PQ Make it there").And.Contain(@"\\203.0.113.140\s\aaa").And.Contain(@"bbb\bin").And.Contain("…");
        question.Length.Should().BeLessThan(700);
    }

    // A computer's name says whose it is at its end, so it's shown whole, however long. What follows the share is what gives way.
    [WindowsOnlyFact]
    public void A_long_computer_name_is_shown_to_its_end()
    {
        var host = "files.contoso.com." + string.Concat(Enumerable.Repeat("padding.", 27)) + "elsewhere.example";

        var shown = CodeTrust.ShownPath($@"\\{host}\share\{new string('a', 300)}\bin");

        shown.Should().StartWith($@"\\{host}\share\aaa").And.EndWith(@"aaa\bin").And.Contain("…");
        shown.Length.Should().BeLessThan(host.Length + 220);
        CodeTrust.ShownPath($@"\\{host}\share").Should().Be($@"\\{host}\share");
        CodeTrust.ShownPath(@"C:\Out\bin").Should().Be(@"C:\Out\bin");
    }

    // The case #5930 was filed for: a downloaded project whose Path32 is a share. A No makes nothing and touches nothing.
    [WindowsOnlyFact]
    public async Task Make_asks_before_anything_touches_a_network_output_folder_and_a_No_touches_nothing()
    {
        var project = Project(@"\\203.0.113.140\s\bin");

        (await Toolchain().MakeWithVb6Async(project)).Should().BeFalse();

        asked.Should().Equal($@"{MakeQuestion} | {project.Name} | \\203.0.113.140\s\bin");
        touched.Should().BeEmpty("nothing is asked of the folder, the program or VB6 before the answer");
        File.Exists(ProfileStore).Should().BeFalse("a No isn't kept");
    }

    [Fact]
    public async Task Make_reports_a_No_when_it_cannot_establish_the_output_folder_is_local()
    {
        var folder = Path.Join(Folder, "out");
        var project = Project(folder);
        var read = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path => path == folder ? throw new IOException("cannot read folder") : read(path);
        var before = MakeOutcomes.Started;

        (await Toolchain().MakeWithVb6Async(project)).Should().BeFalse();

        asked.Should().ContainSingle().Which.Should().StartWith(MakeQuestion);
        touched.Should().BeEmpty();
        MakeOutcomes.Started.Should().Be(before + 1);
        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Be("permission to make the program in the output folder was declined");
        outcome.BoxOpen.Should().BeFalse();
    }

    // The caller used to be told only that Make was still checking the project, after a minute (#7715).
    [Fact]
    public async Task While_Make_asks_about_the_folder_the_reply_says_a_security_prompt_is_open_and_not_how_to_answer_it()
    {
        var folder = Path.Join(Folder, "out");
        var project = Project(folder);
        var read = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path => path == folder ? throw new IOException("cannot read folder") : read(path);
        var person = new TaskCompletionSource<MessageBoxResult>();
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(person.Task);

        MakeOutcomes.Stage? afterTheAnswer = null;
        var making = Toolchain(exists: _ => { afterTheAnswer ??= MakeOutcomes.Latest!.Current; return false; }).MakeWithVb6Async(project);
        var make = MakeOutcomes.Latest!;
        var reply = await HexIDE.Desktop.Server.MakeReply.AwaitAsync(make, TestContext.Current.CancellationToken, TimeSpan.FromSeconds(30));

        reply.Should().StartWith("Make hasn't finished: a security prompt is open").And.Contain(folder)
            .And.Contain("their security decision");
        reply.Should().NotContainAny("interact", "dump_visual_tree", "Yes");
        touched.Should().BeEmpty("saying so asks nothing of the folder");
        make.Ended.IsCompleted.Should().BeFalse("Make still waits on the person");

        person.SetResult(MessageBoxResult.Yes);
        await making;
        Built(Path.Join(folder, "Out.exe")).Should().BeTrue("Make goes on by itself once it is allowed");
        afterTheAnswer.Should().Be(MakeOutcomes.Stage.Started, "a prompt that has closed isn't reported as open");
    }

    // A Yes makes the program there, and is remembered for that project and folder in the profile, across sessions.
    [WindowsOnlyFact]
    public async Task A_Yes_to_Make_is_remembered_in_the_profile_for_that_project_and_folder()
    {
        var project = Project(@"\\203.0.113.141\s\bin");
        answer = MessageBoxResult.Yes;

        (await Toolchain().MakeWithVb6Async(project)).Should().BeTrue();
        (await Toolchain().MakeWithVb6Async(project)).Should().BeTrue();

        asked.Should().ContainSingle().Which.Should().StartWith(MakeQuestion);
        touched.Where(entry => entry.StartsWith("build ", StringComparison.Ordinal)).Should()
            .Equal(@"build \\203.0.113.141\s\bin\Out.exe", @"build \\203.0.113.141\s\bin\Out.exe");
        touched.Should().NotContain(entry => entry.StartsWith("attributes ", StringComparison.Ordinal));
    }

    // Run with VB6 asks to make and start the program there, even when Make there was agreed, since whoever controls the
    // folder can swap the program after it's made. A No builds nothing and starts nothing.
    [WindowsOnlyFact]
    public async Task Run_asks_to_start_from_a_network_folder_even_after_Make_there_was_agreed()
    {
        var project = Project(@"\\203.0.113.142\s\bin");
        var consent = InProfile();
        answer = MessageBoxResult.Yes;
        (await Toolchain(consent).MakeWithVb6Async(project)).Should().BeTrue();
        touched.Clear();
        answer = MessageBoxResult.No;

        await Toolchain(consent).RunWithVb6Async(project);

        asked.Should().Equal($@"{MakeQuestion} | {project.Name} | \\203.0.113.142\s\bin",
            $@"{RunQuestion} | {project.Name} | \\203.0.113.142\s\bin");
        touched.Should().BeEmpty();
        started.Should().BeEmpty();
    }

    // A Yes to Run makes and starts the program there, and the next Run asks nothing.
    [WindowsOnlyFact]
    public async Task A_Yes_to_Run_makes_and_starts_it_there_and_is_remembered()
    {
        var project = Project(@"\\203.0.113.143\s\bin");
        answer = MessageBoxResult.Yes;

        // The program is there once a build has made it, so the second Run finds the one the first started.
        await Toolchain(exists: Built).RunWithVb6Async(project);
        await Toolchain(exists: Built).RunWithVb6Async(project);

        asked.Should().ContainSingle().Which.Should().StartWith(RunQuestion);
        started.Should().Equal(@"\\203.0.113.143\s\bin\Out.exe", @"\\203.0.113.143\s\bin\Out.exe");
    }

    // Consent comes from the profile only. A consent file shipped beside the project, as a download could carry one,
    // claiming the answer, changes nothing.
    [WindowsOnlyFact]
    public async Task A_consent_file_shipped_with_the_project_changes_nothing()
    {
        var project = Project(@"\\203.0.113.144\s\bin");
        new NetworkOutputConsent(() => new ConsentStore(Path.Join(Folder, "network-output-consent.json")))
            .Grant(project.AbsolutePath!, @"\\203.0.113.144\s\bin", NetworkOutputUse.Run);

        (await Toolchain().MakeWithVb6Async(project)).Should().BeFalse();

        asked.Should().ContainSingle().Which.Should().StartWith(MakeQuestion);
        OnOtherComputers.Should().BeEmpty();
    }

    // A local Path32, relative or absolute, never gets the network question. One outside the project's folder gets
    // ProgramPlaces' own (ProgramPlaceTests), and never both.
    [Theory]
    [InlineData("out", false)]
    [InlineData("..\\out", true)]
    [InlineData("<absolute>", true)]
    public async Task A_local_Path32_builds_without_the_network_question(string path32, bool outside)
    {
        answer = MessageBoxResult.Yes;
        var folder = path32 == "<absolute>" ? Path.Join(root, "abs") : path32;
        var project = Project(folder);

        (await Toolchain().MakeWithVb6Async(project)).Should().BeTrue();

        asked.Should().HaveCount(outside ? 1 : 0).And.OnlyContain(question => question.StartsWith("Str.Dialog.ProgramPlace.Outside", StringComparison.Ordinal));
        touched.Should().Contain(entry => entry.StartsWith("build ", StringComparison.Ordinal));
        OnOtherComputers.Should().BeEmpty();
    }

    // A local Path32 that is a link to another computer is asked about too, and the walk stops at the link.
    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task A_local_Path32_that_links_to_another_computer_is_asked_about()
    {
        var project = Project("out");
        Directory.CreateSymbolicLink(Path.Join(Folder, "out"), @"\\203.0.113.145\s\bin");

        (await Toolchain().MakeWithVb6Async(project)).Should().BeFalse();

        asked.Should().ContainSingle().Which.Should().StartWith(MakeQuestion).And.EndWith(Path.Join(Folder, "out"));
        touched.Should().BeEmpty();
    }

    // A project opened from a share builds into its own folder there with no question: opening it reached that share.
    // Read through this machine's own administrative share.
    [Fact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public async Task A_project_opened_from_a_share_builds_into_its_own_folder_there_with_no_question()
    {
        Directory.CreateDirectory(Folder);
        var project = Project("out", CompanionReachableTests.OnShare(Folder));

        (await Toolchain().MakeWithVb6Async(project)).Should().BeTrue();

        asked.Should().BeEmpty();
    }

    // Make Project Group builds with no picker when its default options are kept, so a Path32 on another computer is asked
    // about there too, and a No ends the group as a cancel does, with nothing written.
    [WindowsOnlyFact]
    public async Task Make_Project_Group_asks_before_writing_to_a_network_Path32_and_a_No_writes_nothing()
    {
        var project = Project(@"\\203.0.113.146\s\bin");
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns([project]);
        // With no runner to make a program of, Make says so and asks nothing.
        File.WriteAllText(Path.Join(Directory.CreateDirectory(Path.Join(root, "standalone")).FullName, Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
        var service = new ProjectService(() => throw new InvalidOperationException(), windows, Substitute.For<IEventBus>(), manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            Substitute.For<IUserSidecarService>(), new FileBaselineStore(), strings,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), networkOutput: InProfile()).WithMaker(root);

        await service.MakeProjectGroup();

        asked.Should().Equal($@"{MakeQuestion} | {project.Name} | \\203.0.113.146\s\bin");
        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        outcome.ProgramPath.Should().BeNull();
        outcome.WhyNot.Should().Contain("another computer");
        OnOtherComputers.Should().BeEmpty();
    }

    // The IDE's flow over a stand-in toolchain that records the program path it's given, with VB6's maker.
    private sealed class Vb6(NetworkOutputFolderTests test, NetworkOutputConsent consent)
        : Vb6ToolchainService(Substitute.For<ILspClient>(), Substitute.For<IEventBus>(), test.windows, test.strings,
            new CodeTrust(test.windows, test.strings, _ => false), new ProjectRunRecords(Path.Join(test.root, "profile")),
            TestMakers.Vb6WithMaker(Path.GetTempPath(), test.toolchain), consent, new BuildGuard(), Substitute.For<IProjectManager>())
    {
        internal override void StartExe(string exePath) => test.started.Add(exePath);
    }
}
