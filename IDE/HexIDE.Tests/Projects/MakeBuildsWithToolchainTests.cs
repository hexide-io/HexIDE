using Avalonia.Platform.Storage;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Runtime.Debugging;
using HexIDE.VisualDesigner;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using Architecture = System.Runtime.InteropServices.Architecture;

namespace HexIDE.Tests.Projects;

/// <summary>
/// File > Make builds with the project type's first toolchain (#6812), given the folder the IDE wrote the sources into, and
/// keeps every question and report it had. A toolchain whose build may run the project's code asks about code from outside
/// this computer first, and a No makes nothing.
/// </summary>
public sealed class MakeBuildsWithToolchainTests : IDisposable
{
    private const string Vb6 = "hexide.vb6";
    private readonly string ide = Directory.CreateTempSubdirectory("hexide-make-toolchain-").FullName;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly ProjectDefinition project;
    private readonly string module;
    private string Program => Path.Join(ide, "Made.exe");

    public MakeBuildsWithToolchainTests()
    {
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(Program);
        // The maker's runner is there, so the maker answers that this machine can make a program.
        var standalone = Directory.CreateDirectory(Path.Join(ide, "standalone")).FullName;
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "the runner");

        var folder = Directory.CreateDirectory(Path.Join(ide, "source")).FullName;
        project = new ProjectDefinition(VBProjectType.EXE, "Project1") { AbsolutePath = Path.Join(folder, "Project1.vbp") };
        module = Path.Join(folder, "Module1.bas");
        var member = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule) { AbsolutePath = module };
        member.UpdateCode("Sub Main()\nEnd Sub");
        project.AddModule(member);
        File.WriteAllText(module, "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n");
    }

    public void Dispose() => Directory.Delete(ide, true);

    // A toolchain that records what it was asked to build, and what the folder it was given held then. It builds from the copy
    // File > Make packages unless a test says otherwise.
    private sealed class RecordingToolchain(BuildRunsProjectCode declares,
        ToolchainBuildInput input = ToolchainBuildInput.PackagedCopy, string id = "recording") : IProjectToolchain
    {
        public List<ToolchainBuildRequest> Requests { get; } = [];
        public List<string[]> SourcesHeld { get; } = [];
        public Func<ToolchainBuildRequest, ToolchainResult?> Result { get; set; } = request =>
        {
            File.WriteAllText(request.Program, "built by the toolchain");
            return new ToolchainResult(true, "", [], [request.Program]);
        };

        public string Id => id;
        public string CaptionKey => RunnerToolchain.Caption;
        public ToolchainAvailability Availability => ToolchainAvailability.Installed;
        public Architecture TargetArchitecture(ProjectDefinition project) => Architecture.X64;
        public BuildRunsProjectCode RunsProjectCode => declares;
        public ToolchainBuildInput BuildInput => input;

        public Task<ToolchainResult?> BuildAsync(ToolchainBuildRequest request)
        {
            Requests.Add(request);
            SourcesHeld.Add(request.Sources is { } sources
                ? [.. Directory.GetFiles(sources).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)]
                : []);
            return Task.FromResult(Result(request));
        }
    }

    // While Make works, every member points at its copy in a temporary folder, and a tab that looked at its file then compared
    // with that copy (#8799). Every module Make writes makes each tab look: an edited one whose copy was written lost its mark,
    // and the last module, whose copy wasn't there yet, got one. Crash recovery makes them look too, so the build does here.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Make_leaves_the_mark_of_every_tab_as_it_was(bool builds)
    {
        var folder = Directory.CreateDirectory(Path.Join(ide, "tabs")).FullName;
        const string member = "Public Function Wert() As Long\r\nAttribute Wert.VB_Description = \"Der Wert\"\r\n    Wert = 1\r\nEnd Function\r\n";
        foreach (var name in new[] { "Edited", "Clean" })
        {
            File.WriteAllText(Path.Join(folder, name + "Module.bas"), $"Attribute VB_Name = \"{name}Module\"\r\n{member}");
            File.WriteAllText(Path.Join(folder, name + "Class.cls"), "VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\n"
                + $"Attribute VB_Name = \"{name}Class\"\r\nAttribute VB_GlobalNameSpace = False\r\nAttribute VB_Creatable = False\r\n"
                + $"Attribute VB_PredeclaredId = False\r\nAttribute VB_Exposed = False\r\n{member}");
            File.WriteAllText(Path.Join(folder, name + "Form.frm"), $"VERSION 5.00\r\nBegin VB.Form {name}Form \r\n   Caption         =   \"x\"\r\n"
                + $"   ClientHeight    =   3000\r\n   ClientWidth     =   4500\r\nEnd\r\nAttribute VB_Name = \"{name}Form\"\r\n{member}");
        }
        var file = Path.Join(folder, "Tabs.vbp");
        File.WriteAllText(file, "Type=Exe\r\nForm=EditedForm.frm\r\nForm=CleanForm.frm\r\nModule=EditedModule; EditedModule.bas\r\n"
            + "Module=CleanModule; CleanModule.bas\r\nClass=EditedClass; EditedClass.cls\r\nClass=CleanClass; CleanClass.cls\r\n"
            + "Startup=\"EditedForm\"\r\nName=\"Tabs\"\r\n");
        var events = new EventBus();
        var manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        var toolchain = new RecordingToolchain(BuildRunsProjectCode.RunsNone);
        var service = Registered(new ProjectService(() => throw new InvalidOperationException(), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), Substitute.For<IUserSidecarService>(),
            new FileBaselineStore(), localization, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create()), toolchain);
        await service.OpenProject(file);
        var opened = manager.LoadedProjects.Single();
        CodeEditorViewModel Editor() => new(windows, Substitute.For<IEditorService>(), service, events, Substitute.For<ILspClient>(),
            Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(), Substitute.For<HexIDE.Bookmarks.IBookmarkService>(),
            Substitute.For<HexIDE.Debugging.IBreakpointService>(), Substitute.For<IDebugController>(),
            Substitute.For<HexIDE.Debugging.IRunScope>(), localization);
        var tabs = opened.Modules.Select(m => (m.Name, Tab: Editor().Initialize(m)))
            .Concat(opened.Forms.Select(f => (f.Name, Tab: Editor().Initialize(f)))).ToDictionary(t => t.Name, t => t.Tab);
        try
        {
            foreach (var (name, tab) in tabs)
                if (name.StartsWith("Edited", StringComparison.Ordinal))
                    tab.Document.Insert(tab.Document.TextLength, "' getippt\r\n");
            var before = Marks();
            before.Should().OnlyContain(mark => mark.EndsWith(mark.StartsWith("Edited", StringComparison.Ordinal) ? " *" : " -"));
            string[] written = [], during = [];
            var build = toolchain.Result;
            toolchain.Result = request =>
            {
                written = Marks();
                events.Publish(new ApplyAllUnsavedChangesEvent());
                during = Marks();
                return builds ? build(request) : new ToolchainResult(false, "it doesn't", [], []);
            };

            var make = () => service.MakeProject(opened);
            if (builds) await make();
            else await make.Should().ThrowAsync<InvalidOperationException>();

            written.Should().Equal(before);
            during.Should().Equal(before);
            Marks().Should().Equal(before);
            events.Publish(new ApplyAllUnsavedChangesEvent());
            Marks().Should().Equal(before);
            File.ReadAllText(Path.Join(folder, "EditedModule.bas")).Should().NotContain("getippt");

            // Where a member belongs is asked of the member again, once Make is through.
            var clean = opened.Modules.Single(m => m.Name == "CleanModule");
            var path = clean.AbsolutePath;
            clean.AbsolutePath = null;
            events.Publish(new ApplyAllUnsavedChangesEvent());
            Marks().Should().Contain("CleanModule *");
            clean.AbsolutePath = path;   // no edit made this mark, so the Undo below doesn't take it away
            events.Publish(new ApplyAllUnsavedChangesEvent());
            Marks().Should().Equal(before);
        }
        finally
        {
            foreach (var tab in tabs.Values)
            {
                tab.Document.UndoStack.Undo();   // a tab with unsaved text leaves its document open at the language server
                tab.Dispose();
            }
        }

        string[] Marks() => [.. tabs.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => t.Key + (t.Value.IsModified ? " *" : " -"))];
    }

    // VB6's type with the provider's maker, and the toolchains given, in that order, as the provider's registrations are.
    private ProjectService Service(CodeTrust? trust, params IProjectToolchain[] toolchains)
    {
        var service = new ProjectService(() => throw new InvalidOperationException(), windows, Substitute.For<IEventBus>(),
            Substitute.For<IProjectManager>(), Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            Substitute.For<IUserSidecarService>(), new FileBaselineStore(), localization, Substitute.For<IHeaderRefresher>(),
            InBoxRegistry.Create(), trust: trust);
        return Registered(service, toolchains);
    }

    private ProjectService Registered(ProjectService service, params IProjectToolchain[] toolchains)
    {
        service.Makers.Register(new Vb6ProjectMaker { RuntimeDirectory = ide }, Vb6, TestMakers.BasicProvider);
        foreach (var toolchain in toolchains)
            service.Toolchains.Register(toolchain, Vb6, TestMakers.BasicProvider, TestMakers.BasicProvider.Id);
        return service;
    }

    // Module1 came from outside this computer, and the question is answered with answer.
    private CodeTrust Downloaded(MessageBoxResult answer)
    {
        windows.MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            Arg.Any<Avalonia.Controls.Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt).Returns(answer);
        return new CodeTrust(windows, localization, path => string.Equals(path, module, StringComparison.OrdinalIgnoreCase));
    }

    private Task TrustAsked(int times) => windows.Received(times).MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption",
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(),
        MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);

    private static async Task<MakeOutcomes.Outcome> Ended() =>
        await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    [Vb6Format]
    [Fact]
    public async Task File_Make_builds_with_the_types_first_toolchain_from_the_sources_it_wrote()
    {
        var first = new RecordingToolchain(BuildRunsProjectCode.RunsNone);
        var maker = new Vb6ProjectMaker { RuntimeDirectory = ide };
        var service = Service(null, first, new RunnerToolchain(maker));

        await service.MakeProject(project);

        var request = first.Requests.Should().ContainSingle().Subject;
        request.Program.Should().Be(Program);
        request.Project.Should().BeSameAs(project);
        request.Sources.Should().NotBeNull("File > Make packages the sources it wrote");
        Path.GetDirectoryName(request.ProjectFile).Should().Be(request.Sources);
        first.SourcesHeld.Single().Should().Equal("Made.vbp", "Module1.bas");
        Directory.Exists(request.Sources).Should().BeFalse("the folder is the IDE's, and it's gone once the make ends");
        File.ReadAllText(Program).Should().Be("built by the toolchain", "the runner, registered second, made nothing");
        (await Ended()).ProgramPath.Should().Be(Program);
        project.Modules[0].AbsolutePath.Should().Be(module, "the paths Make repointed are put back");
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    [Vb6Format]
    [Fact(Skip = "Windows folders take their parent's rights", SkipUnless = nameof(NotOnWindows))]
    public async Task The_folder_File_Make_packages_is_this_accounts()
    {
        var toolchain = new RecordingToolchain(BuildRunsProjectCode.RunsNone);
        var build = toolchain.Result;
        UnixFileMode? mode = null;
        toolchain.Result = request =>
        {
            if (!OperatingSystem.IsWindows()) mode = File.GetUnixFileMode(request.Sources!);
            return build(request);
        };

        await Service(null, toolchain).MakeProject(project);

        mode.Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.Exists(Program).Should().BeTrue();
    }

    [Vb6Format]
    [Fact]
    public async Task With_no_toolchain_for_the_type_File_Make_fails_before_the_picker_and_writes_nothing()
    {
        var service = Service(null);

        var make = () => service.MakeProject(project);

        await make.Should().ThrowAsync<InvalidOperationException>();
        var outcome = await Ended();
        outcome.WhyNot.Should().Be("Make failed: nothing loaded builds hexide.vb6 projects, so Project1 wasn't made.");
        outcome.ProgramPath.Should().BeNull();
        await windows.Received(1).MessageBox("Str.MakeProject.Failed", icon: MessageBoxIcon.Error);
        await windows.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!);
        File.Exists(Program).Should().BeFalse();
    }

    // A toolchain that builds in place skips the checks that make makes of the program's name and folder, so File > Make never
    // hands it the packaged request, even registered first (#6812).
    [Vb6Format]
    [Fact]
    public async Task File_Make_passes_over_a_toolchain_that_builds_in_place_for_the_first_that_builds_a_packaged_copy()
    {
        var inPlace = new RecordingToolchain(BuildRunsProjectCode.RunsNone, ToolchainBuildInput.ProjectInPlace, "in-place");
        var packaged = new RecordingToolchain(BuildRunsProjectCode.RunsNone);
        var service = Service(null, inPlace, packaged);

        await service.MakeProject(project);

        inPlace.Requests.Should().BeEmpty();
        packaged.Requests.Should().ContainSingle().Which.Sources.Should().NotBeNull();
        (await Ended()).ProgramPath.Should().Be(Program);
    }

    [Vb6Format]
    [Fact]
    public async Task With_only_toolchains_that_build_in_place_File_Make_fails_before_the_picker_and_writes_nothing()
    {
        var inPlace = new RecordingToolchain(BuildRunsProjectCode.RunsNone, ToolchainBuildInput.ProjectInPlace);
        var service = Service(null, inPlace);

        var make = () => service.MakeProject(project);

        await make.Should().ThrowAsync<InvalidOperationException>();
        (await Ended()).WhyNot.Should().Be(
            "Make failed: nothing loaded builds hexide.vb6 projects from a copy File > Make packages, so Project1 wasn't made.");
        inPlace.Requests.Should().BeEmpty();
        await windows.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!);
        File.Exists(Program).Should().BeFalse();
    }

    [Vb6Format]
    [Theory]
    [InlineData(false, "Make failed: the compiler said no")]
    [InlineData(true, "Make failed: the build ran too long and was stopped.")]
    public async Task A_build_that_fails_or_runs_too_long_fails_the_Make(bool timedOut, string whyNot)
    {
        var toolchain = new RecordingToolchain(BuildRunsProjectCode.RunsNone)
        {
            Result = _ => timedOut ? null : new ToolchainResult(false, "the compiler said no", [], []),
        };
        var service = Service(null, toolchain);

        var make = () => service.MakeProject(project);

        await make.Should().ThrowAsync<InvalidOperationException>();
        var outcome = await Ended();
        outcome.WhyNot.Should().Be(whyNot);
        outcome.ProgramPath.Should().BeNull("a failed build is never reported as made");
        project.Modules[0].AbsolutePath.Should().Be(module, "the paths Make repointed are put back");
    }

    // File > Make says so too while it waits on the question, and carries on once it is allowed (#7715).
    [Vb6Format]
    [Fact]
    public async Task While_File_Make_asks_the_reply_says_a_security_prompt_is_open()
    {
        var trust = Downloaded(MessageBoxResult.No);
        var answer = new TaskCompletionSource<MessageBoxResult>();
        windows.MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(answer.Task);
        var making = Service(trust, new RecordingToolchain(BuildRunsProjectCode.Runs)).MakeProject(project);
        var make = MakeOutcomes.Latest!;

        var reply = await HexIDE.Desktop.Server.MakeReply.AwaitAsync(make, TestContext.Current.CancellationToken, TimeSpan.FromSeconds(30));

        reply.Should().StartWith("No program has been made: a security prompt is open").And.Contain("Module1.bas, marked as downloaded");
        answer.SetResult(MessageBoxResult.Yes);
        await making;
        (await Ended()).ProgramPath.Should().Be(Program);
    }

    // File > Make too: this build wasn't asked about, so its outcome mustn't say someone declined (#7715).
    [Vb6Format]
    [Fact]
    public async Task File_Make_while_another_question_is_open_says_so_and_not_that_the_person_declined()
    {
        var trust = Downloaded(MessageBoxResult.No);
        var person = new TaskCompletionSource<MessageBoxResult>();
        windows.MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(person.Task);
        var first = trust.AskAsync("Other", [new UntrustedFile(module, CodeOrigin.Downloaded)]);
        var toolchain = new RecordingToolchain(BuildRunsProjectCode.Runs);

        var make = () => Service(trust, toolchain).MakeProject(project);

        await make.Should().ThrowAsync<OperationCanceledException>();
        (await Ended()).WhyNot.Should().Be(CodeTrust.AlreadyAsking);
        toolchain.Requests.Should().BeEmpty();
        person.SetResult(MessageBoxResult.No);
        await first;
    }

    // The untrusted-code delta's "A Make whose build runs the code".
    [Vb6Format]
    [Fact]
    public async Task A_toolchain_whose_build_runs_the_code_asks_first_and_a_No_makes_nothing()
    {
        var toolchain = new RecordingToolchain(BuildRunsProjectCode.Runs);
        var service = Service(Downloaded(MessageBoxResult.No), toolchain);

        var make = () => service.MakeProject(project);

        await make.Should().ThrowAsync<OperationCanceledException>();
        await TrustAsked(1);
        // About building, not running (#7413).
        await windows.Received(1).MessageBox("Str.CodeTrust.BuildPrompt", "Str.CodeTrust.Caption", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
        toolchain.Requests.Should().BeEmpty();
        await windows.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!);
        var outcome = await Ended();
        outcome.WhyNot.Should().Be("Project1 holds code from outside this computer that its build may run, and the developer "
                                   + "said No, so nothing was written");
        File.Exists(Program).Should().BeFalse();
    }

    [Vb6Format]
    [Fact]
    public async Task A_toolchain_whose_build_runs_the_code_builds_once_the_developer_says_Yes()
    {
        var toolchain = new RecordingToolchain(BuildRunsProjectCode.Runs);
        var service = Service(Downloaded(MessageBoxResult.Yes), toolchain);

        await service.MakeProject(project);

        await TrustAsked(1);
        toolchain.Requests.Should().ContainSingle();
        (await Ended()).ProgramPath.Should().Be(Program);
    }

    // The untrusted-code delta's "A Make whose build runs no code": HexIDE's runner declares this, so File > Make asks
    // nothing it didn't ask before.
    [Vb6Format]
    [Fact]
    public async Task A_toolchain_whose_build_runs_none_of_the_code_makes_without_asking()
    {
        var toolchain = new RecordingToolchain(BuildRunsProjectCode.RunsNone);
        var service = Service(Downloaded(MessageBoxResult.No), toolchain);

        await service.MakeProject(project);

        await TrustAsked(0);
        toolchain.Requests.Should().ContainSingle();
    }

    // With no code trust to ask, which only a test makes, a build that may run the code is refused rather than made unasked.
    [Vb6Format]
    [Fact]
    public async Task With_nothing_to_ask_a_build_that_runs_the_code_is_refused()
    {
        var toolchain = new RecordingToolchain(BuildRunsProjectCode.Runs);
        var service = Service(null, toolchain);

        var make = () => service.MakeProject(project);

        await make.Should().ThrowAsync<OperationCanceledException>();
        toolchain.Requests.Should().BeEmpty();
        (await Ended()).WhyNot.Should().StartWith("Project1's build may run its code, and nothing could ask");
    }
}
