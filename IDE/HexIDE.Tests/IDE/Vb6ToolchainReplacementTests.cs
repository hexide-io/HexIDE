using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Desktop.Server;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Making;
using HexIDE.Sidecar;
using HexIDE.Tests.Projects;

namespace HexIDE.Tests.IDE;

// Consent follows the IDE measurements in oracle PR #4501; Run ownership is the decision in #4504.
public sealed partial class Vb6ToolchainReplacementTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-vb6-replace-" + Guid.NewGuid().ToString("N"));
    // The user's profile, apart from the project's folder, where a download can't reach (#5922).
    private readonly string profile = Path.Combine(Path.GetTempPath(), "hexide-vb6-profile-" + Guid.NewGuid().ToString("N"));
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IEventBus events = Substitute.For<IEventBus>();
    private readonly IProjectManager projects = Substitute.For<IProjectManager>();
    private readonly ILocalizationService strings = Substitute.For<ILocalizationService>();
    private readonly UserSidecarService sidecar;
    private readonly ProjectRunRecords records;
    private readonly ProjectDefinition project;
    private readonly Build build;
    private string ExePath => Path.Combine(directory, "Output.exe");
    private string SidecarPath => Path.Combine(directory, "Test.user.hexproj");
    private string RecordPath => Path.Combine(profile, ProjectRunRecords.Key(project.AbsolutePath!) + ".json");

    public Vb6ToolchainReplacementTests()
    {
        Directory.CreateDirectory(directory);
        project = Project();
        strings.GetString(Arg.Any<string>()).Returns(c => (string)c[0]);
        strings.GetString("Str.FilePicker.ReplaceExisting").Returns("{0} already exists. Do you want to replace it?");
        Answer(MessageBoxResult.Yes);
        sidecar = NewSidecar();
        records = new ProjectRunRecords(profile);
        build = NewBuild(records);
    }

    private Build NewBuild(ProjectRunRecords store, string? outputPath = null, ILspClient? lsp = null, BuildGuard? builds = null)
    {
        var previous = Environment.GetEnvironmentVariable("VB6_EXE");
        Environment.SetEnvironmentVariable("VB6_EXE", Environment.ProcessPath);
        try
        {
            return new Build(windows, events, strings, store, outputPath ?? ExePath, new Compiler(outputPath ?? ExePath),
                builds: builds, lsp: lsp);
        }
        finally { Environment.SetEnvironmentVariable("VB6_EXE", previous); }
    }

    private ProjectDefinition Project()
    {
        var result = StandInForms.CreateProjectWithForm();
        result.AbsolutePath = Path.Combine(directory, "Test.vbp");
        result.UnknownPreSectionLines.Add((0, "ExeName32=\"Output.exe\""));
        File.WriteAllText(result.AbsolutePath, "Type=Exe\r\nExeName32=\"Output.exe\"\r\n");
        return result;
    }

    // The folder the program goes to, as the project open here has it and as its file does.
    private void InFolder(string folder)
    {
        project.UnknownPreSectionLines.Add((1, $"Path32=\"{folder}\""));
        File.AppendAllText(project.AbsolutePath!, $"Path32=\"{folder}\"\r\n");
    }

    private UserSidecarService NewSidecar() => new(
        Substitute.For<IBookmarkService>(), Substitute.For<IBreakpointService>(), projects);

    private void Answer(MessageBoxResult answer) => windows.MessageBox(
        Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
        Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(answer);

    private Task Asked(int count) => windows.Received(count).MessageBox(
        "Output.exe already exists. Do you want to replace it?", null,
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, null, MessageBoxLayout.SecondButtonDefault);

    // VB6's real toolchain, the Basic provider's (#5621), with only the compiler run stubbed: the staging, the in-place
    // build and the recovery copy around it are real.
    private sealed class Compiler(string exePath) : Vb6Toolchain
    {
        public int Builds { get; private set; }
        public int ExitCode { get; set; }
        public bool Timeout { get; set; }
        public bool WriteOnFailure { get; set; }
        public string? OutputDirectory { get; private set; }
        public Action<string>? DuringBuild { get; set; }
        public Action? AfterBuild { get; set; }
        // What the build writes, and whether it writes at all: a build can report success and leave the program as it was.
        public string? Text { get; set; }
        public bool Writes { get; set; } = true;
        internal override Task<Vb6CompilerRun?> RunVb6Async(string projectPath, string? outputDirectory)
        {
            Builds++;
            OutputDirectory = outputDirectory;
            DuringBuild?.Invoke(projectPath);
            if (Writes && (ExitCode == 0 || WriteOnFailure))
                File.WriteAllText(outputDirectory is null ? exePath : Path.Combine(outputDirectory, Path.GetFileName(exePath)),
                    Text ?? "built by RunVb6Async " + Builds);
            AfterBuild?.Invoke();
            if (Timeout) return Task.FromResult<Vb6CompilerRun?>(null);
            return Task.FromResult<Vb6CompilerRun?>(new(ExitCode, ""));
        }
    }

    // The IDE's flow over that toolchain, registered as the provider's maker registers it.
    private sealed class Build : Vb6ToolchainService
    {
        private readonly Compiler compiler;
        private readonly string exePath;

        public Build(IWindowManager windows, IEventBus events, ILocalizationService strings, ProjectRunRecords records,
            string exePath, Compiler compiler, ContributedProjects? contributed = null, BuildGuard? builds = null,
            ILspClient? lsp = null)
            : base(lsp ?? Substitute.For<ILspClient>(), events, windows, strings, new CodeTrust(windows, strings, _ => false), records,
                contributed ?? TestMakers.Vb6WithMaker(Path.GetTempPath(), compiler), new HexIDE.Projects.NetworkOutputConsent(),
                builds ?? new BuildGuard(), Substitute.For<IProjectManager>(), TestMakers.OwnFiles)
        {
            this.compiler = compiler;
            this.exePath = exePath;
            OpenRead = path => Locked ? throw new IOException("locked") : File.OpenRead(path);
        }

        /// <summary>While set, the program can't be read, as one another process holds open.</summary>
        public bool Locked { get; set; }
        public string? Text { get => compiler.Text; set => compiler.Text = value; }
        public bool Writes { get => compiler.Writes; set => compiler.Writes = value; }

        public int Builds => compiler.Builds;
        public int Starts { get; private set; }
        public int ExitCode { get => compiler.ExitCode; set => compiler.ExitCode = value; }
        public bool Timeout { get => compiler.Timeout; set => compiler.Timeout = value; }
        public bool WriteOnFailure { get => compiler.WriteOnFailure; set => compiler.WriteOnFailure = value; }
        public string? OutputDirectory => compiler.OutputDirectory;
        public Action<string>? DuringBuild { get => compiler.DuringBuild; set => compiler.DuringBuild = value; }
        public Action? AfterBuild { get => compiler.AfterBuild; set => compiler.AfterBuild = value; }
        internal override void StartExe(string path)
        {
            path.Should().Be(exePath);
            Starts++;
            StartedText.Add(File.ReadAllText(path));
        }

        /// <summary>What each program it started held when it started it.</summary>
        public List<string> StartedText { get; } = [];
    }

    [Fact]
    public async Task Make_existing_output_asks_with_No_default()
    {
        File.WriteAllText(ExePath, "original");
        await build.MakeWithVb6Async(project);
        await Asked(1);
    }

    // The output extensions came from oracle PRs #6650 and #6802.
    [Theory]
    [InlineData(VBProjectType.OleDll, "OleDll", "Q.dll")]
    [InlineData(VBProjectType.Control, "Control", "Q.ocx")]
    public async Task Make_with_VB6_asks_before_replacing_the_native_library(VBProjectType type, string typeName, string fileName)
    {
        var component = new ProjectDefinition(type, "DifferentName") { AbsolutePath = Path.Combine(directory, "Q.vbp") };
        File.WriteAllText(component.AbsolutePath, $"Type={typeName}\r\n");
        var output = Path.Combine(directory, fileName);
        File.WriteAllText(output, "original");
        var toolchain = NewBuild(records, output);

        Answer(MessageBoxResult.No);
        (await toolchain.MakeWithVb6Async(component)).Should().BeFalse();
        toolchain.Builds.Should().Be(0);
        File.ReadAllText(output).Should().Be("original");
        await windows.Received(1).MessageBox($"{fileName} already exists. Do you want to replace it?", null,
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, null, MessageBoxLayout.SecondButtonDefault);

        Answer(MessageBoxResult.Yes);
        (await toolchain.MakeWithVb6Async(component)).Should().BeTrue();
        toolchain.Builds.Should().Be(1);
        File.ReadAllText(output).Should().Be("built by RunVb6Async 1");
    }

    [Fact]
    public async Task Make_No_builds_and_writes_nothing()
    {
        File.WriteAllText(ExePath, "original");
        Answer(MessageBoxResult.No);
        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        build.Builds.Should().Be(0);
        File.ReadAllText(ExePath).Should().Be("original");
        events.DidNotReceive().Publish(Arg.Any<ApplyAllUnsavedChangesEvent>());
        File.Exists(SidecarPath).Should().BeFalse();
        records.LastRunExes(project.AbsolutePath!).Should().BeEmpty();
        Directory.GetDirectories(directory).Should().BeEmpty();
    }

    [Fact]
    public async Task Make_Yes_asks_and_builds_without_recording_Run_ownership()
    {
        File.WriteAllText(ExePath, "original");
        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        await Asked(1);
        build.Builds.Should().Be(1);
        File.ReadAllText(ExePath).Should().NotBe("original");
        File.Exists(SidecarPath).Should().BeFalse();
        records.LastRunExes(project.AbsolutePath!).Should().BeEmpty();
    }

    [Theory]
    [InlineData(MessageBoxResult.No)]
    [InlineData(MessageBoxResult.Yes)]
    public async Task Make_reports_the_replace_question_and_its_answer(MessageBoxResult decision)
    {
        File.WriteAllText(ExePath, "original");
        var answer = new TaskCompletionSource<MessageBoxResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        windows.MessageBox(Arg.Any<string>(), buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
            layout: MessageBoxLayout.SecondButtonDefault).Returns(answer.Task);
        var before = MakeOutcomes.Started;
        var building = build.MakeWithVb6Async(project);
        var make = MakeOutcomes.Latest;
        try
        {
            MakeOutcomes.Started.Should().Be(before + 1, "Make is recorded before waiting at the replace question");
            make!.Current.Should().Be(MakeOutcomes.Stage.Asking);
            make.Replacing.Should().Be(ExePath);
            make.Ended.IsCompleted.Should().BeFalse();
        }
        finally
        {
            answer.SetResult(decision);
            await building;
        }

        var outcome = await make!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        outcome.BoxOpen.Should().BeFalse();
        if (decision == MessageBoxResult.Yes)
        {
            outcome.Replaced.Should().BeTrue();
            outcome.ProgramPath.Should().Be(ExePath);
            MakeReply.Describe(outcome).Should().Contain("writing over the file that was there");
        }
        else
        {
            outcome.WhyNot.Should().Be($"replacing {ExePath} was declined");
            build.Builds.Should().Be(0);
            File.ReadAllText(ExePath).Should().Be("original");
        }
    }

    [Theory]
    [InlineData("failed", "the toolchain reported a build failure")]
    [InlineData("timed out", "the build ran too long and was stopped")]
    [InlineData("threw", "the build threw an exception")]
    public async Task Make_reports_the_build_failure_before_waiting_for_its_box(string failure, string reason)
    {
        build.ExitCode = 1;
        build.Timeout = failure == "timed out";
        if (failure == "threw")
            build.DuringBuild = _ => throw new InvalidOperationException("compiler crashed");
        var answer = new TaskCompletionSource<MessageBoxResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        windows.MessageBox(Arg.Any<string>(), "Str.Vb6Toolchain.BuildFailedTitle", MessageBoxButtons.Ok,
            MessageBoxIcon.Error).Returns(answer.Task);
        var before = MakeOutcomes.Started;
        var building = build.MakeWithVb6Async(project);
        var ct = TestContext.Current.CancellationToken;
        try
        {
            MakeOutcomes.Started.Should().Be(before + 1);
            var make = MakeOutcomes.Latest!;
            var outcome = await make.Ended.WaitAsync(TimeSpan.FromSeconds(10), ct);
            outcome.WhyNot.Should().Be(reason);
            outcome.BoxOpen.Should().BeTrue();
            outcome.ProgramPath.Should().BeNull();
            building.IsCompleted.Should().BeFalse("the failure box still needs an answer");
        }
        finally
        {
            answer.SetResult(MessageBoxResult.Ok);
            (await building).Should().BeFalse();
        }
    }

    [Fact]
    public async Task Run_with_VB6_builds_and_starts_without_beginning_a_Make()
    {
        var before = MakeOutcomes.Started;

        await build.RunWithVb6Async(project);

        build.Builds.Should().Be(1);
        build.Starts.Should().Be(1);
        MakeOutcomes.Started.Should().Be(before);
    }

    [Fact]
    public async Task Make_reports_a_throw_while_preparing_to_build()
    {
        events.When(bus => bus.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>()))
            .Do(_ => throw new IOException("could not flush changes"));
        var before = MakeOutcomes.Started;

        var make = () => build.MakeWithVb6Async(project);
        await make.Should().ThrowAsync<IOException>();

        MakeOutcomes.Started.Should().Be(before + 1);
        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Be("the build threw an exception while preparing or reporting the result");
        outcome.BoxOpen.Should().BeFalse();
        build.Builds.Should().Be(0);
    }

    [Fact]
    public async Task Run_unowned_output_asks_once_and_No_starts_nothing()
    {
        File.WriteAllText(ExePath, "original");
        Answer(MessageBoxResult.No);
        await build.RunWithVb6Async(project);
        await Asked(1);
        build.Builds.Should().Be(0);
        build.Starts.Should().Be(0);
        File.ReadAllText(ExePath).Should().Be("original");
    }

    [Fact]
    public async Task Run_replaced_output_asks_once_and_No_starts_nothing()
    {
        await build.RunWithVb6Async(project);
        File.WriteAllText(ExePath, "someone else's output");
        Answer(MessageBoxResult.No);
        await build.RunWithVb6Async(project);
        await Asked(1);
        build.Builds.Should().Be(1);
        build.Starts.Should().Be(1);
        File.ReadAllText(ExePath).Should().Be("someone else's output");
    }

    [Fact]
    public async Task Run_records_hash_and_filename_in_the_profile_and_keeps_them_on_reopen()
    {
        await sidecar.LoadAsync(project);
        await build.RunWithVb6Async(project);
        var stored = new ProjectRunRecords(profile).LastRunExes(project.AbsolutePath!).Single();
        stored.Should().Be(new LastRunExe("Output.exe", Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ExePath))))
        {
            Owner = TestMakers.BasicProvider.Id,
            Toolchain = Vb6Toolchain.ToolchainId,
        });
        File.Exists(SidecarPath).Should().BeFalse("the record is kept in the user's profile, not beside the project (#5922)");
        projects.ProjectUnloaded += Raise.Event<Action<ProjectDefinition>>(project);
        var reopened = Project();
        // A rebuild writes new bytes, as VB6's does: Run starts only a program its build changed (#6666).
        var next = NewBuild(new ProjectRunRecords(profile));
        next.Text = "rebuilt after reopening";
        await next.RunWithVb6Async(reopened);
        await Asked(0);
        next.Starts.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Make_and_start_asks_before_replacing_another_toolchains_output(bool sameId)
    {
        await build.RunWithVb6Async(project);
        var original = File.ReadAllBytes(ExePath);
        var owner = sameId ? new AddinOrigin("other", "Other") { IsComposed = true } : TestMakers.BasicProvider;
        var type = sameId ? "other" : Vb6ProjectType.Id;
        var grant = new RegistrationGrant(owner.Id, Composed: true)
        {
            BuildsProjectTypes = [type], MakesProjectTypes = [type], LanguagePackKeys = ["Str.Test.*"],
        };
        var contributed = new ContributedProjects
        {
            Makers = new ProjectMakers { Grants = [grant] },
            Toolchains = new ProjectToolchains { Grants = [grant] },
        };
        var maker = Substitute.For<IProjectMaker>();
        maker.ProgramPath(project).Returns(ExePath);
        contributed.Makers.Register(maker, type, owner);
        var first = Substitute.For<IProjectToolchain>();
        first.Id.Returns("first-compiler");
        first.CaptionKey.Returns("Str.Test.First");
        first.CanStartWhatItMade.Returns(true);
        first.Availability.Returns(ToolchainAvailability.Installed);
        using var firstRegistration = contributed.Toolchains.Register(first, type, owner, owner.Id);
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns(sameId ? Vb6Toolchain.ToolchainId : "other-compiler");
        toolchain.CaptionKey.Returns("Str.Test.Compiler");
        toolchain.CanStartWhatItMade.Returns(true);
        toolchain.Availability.Returns(ToolchainAvailability.Installed);
        using var registration = contributed.Toolchains.Register(toolchain, type, owner, owner.Id);
        if (sameId) project.ContributedBy = type;
        var next = new Build(windows, events, strings, new ProjectRunRecords(profile), ExePath, new Compiler(ExePath), contributed);
        Answer(MessageBoxResult.No);
        var selected = contributed.Toolchains.For(project).Single(option => option.Id == toolchain.Id);

        await next.MakeAndStartAsync(project, selected);

        await Asked(1);
        await toolchain.DidNotReceiveWithAnyArgs().BuildAsync(default!);
        next.Starts.Should().Be(0);
        File.ReadAllBytes(ExePath).Should().Equal(original);

        Answer(MessageBoxResult.Yes);
        toolchain.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(call =>
        {
            var request = call.Arg<ToolchainBuildRequest>();
            File.WriteAllText(request.Program, "built by the selected toolchain");
            return new ToolchainResult(true, "", [], [request.Program]);
        });
        await next.MakeAndStartAsync(project, selected);

        await Asked(2);
        await first.DidNotReceiveWithAnyArgs().BuildAsync(default!);
        next.Starts.Should().Be(1);
        new ProjectRunRecords(profile).LastRunExes(project.AbsolutePath!).Should()
            .ContainSingle(record => record.Owner == owner.Id && record.Toolchain == toolchain.Id);
    }

    [Fact]
    public async Task A_legacy_output_record_asks_once_then_is_replaced_by_the_toolchains_record()
    {
        File.WriteAllText(ExePath, "original");
        Directory.CreateDirectory(profile);
        File.WriteAllText(RecordPath, JsonSerializer.Serialize(new
        {
            lastRunExe = new { fileName = "Output.exe", hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ExePath))) },
        }));

        await build.RunWithVb6Async(project);
        await build.RunWithVb6Async(project);

        await Asked(1);
        build.Starts.Should().Be(2);
        using var saved = JsonDocument.Parse(File.ReadAllText(RecordPath));
        saved.RootElement.TryGetProperty("lastRunExe", out _).Should().BeFalse();
        saved.RootElement.GetProperty("lastRunExes").GetArrayLength().Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_make_and_start_refuses_an_overlapping_in_place_build(bool makeOnly)
    {
        var first = StandInToolchain("first");
        var second = StandInToolchain("second");
        var contributed = TestMakers.Vb6WithMaker(Path.GetTempPath(), first);
        var owner = TestMakers.BasicProvider;
        using var registration = contributed.Toolchains.Register(second, Vb6ProjectType.Id, owner, owner.Id);
        var toolchains = contributed.Toolchains.For(project);
        var service = new Build(windows, events, strings, records, ExePath, new Compiler(ExePath), contributed);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(async call =>
        {
            var output = call.Arg<ToolchainBuildRequest>().Program;
            File.WriteAllText(output, "first");
            entered.SetResult();
            await finish.Task;
            return (ToolchainResult?)new ToolchainResult(true, "", [], [output]);
        });

        var start = service.MakeAndStartAsync(project, toolchains.Single(toolchain => toolchain.Id == "first"));
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            var overlapping = toolchains.Single(toolchain => toolchain.Id == "second");
            if (makeOnly) await service.MakeInPlaceAsync(project, overlapping);
            else await service.MakeAndStartAsync(project, overlapping);
        }
        finally
        {
            finish.SetResult();
            await start;
        }

        await second.DidNotReceiveWithAnyArgs().BuildAsync(default!);
        service.Starts.Should().Be(1);
        var stored = new ProjectRunRecords(profile).LastRunExes(project.AbsolutePath!).Single();
        stored.Owner.Should().Be(owner.Id);
        stored.Toolchain.Should().Be("first");
        File.ReadAllText(ExePath).Should().Be("first");
        events.Received(1).Publish(new StatusMessageEvent("Str.StatusBar.BuildInProgress"));
    }

    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_toolchain_lost_during_the_build_delay_is_reported_and_falls_back_only_for_F5(bool f5, bool withdraw)
    {
        var toolchain = StandInToolchain("compiler");
        var contributed = TestMakers.Vb6WithMaker(Path.GetTempPath());
        var owner = TestMakers.BasicProvider;
        using var registration = contributed.Toolchains.Register(toolchain, Vb6ProjectType.Id, owner, owner.Id);
        var selected = contributed.Toolchains.For(project).Single(option => option.Id == toolchain.Id);
        var service = new Build(windows, events, strings, records, ExePath, new Compiler(ExePath), contributed);
        var engine = new StandInRunEngine { StartFailure = new RunFailure("Stopped at the engine", null) };
        var status = Substitute.For<IStatusBarService>();
        var runner = Runner(contributed, service, engine, status);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.IsBuildingChanged += () =>
        {
            if (service.IsBuilding)
                Dispatcher.UIThread.Post(() =>
                {
                    if (withdraw) registration.Dispose();
                    else toolchain.Availability.Returns(ToolchainAvailability.NotInstalled);
                });
            else
                Dispatcher.UIThread.Post(() => finished.SetResult(), DispatcherPriority.Background);
        };

        if (f5) runner.StartDefaultProject();
        else runner.StartMakeAndStart(selected, project);
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        engine.Prepared.Should().Be(f5 ? 1 : 0);
        status.Received(1).SetTemporaryMessage("Compiler isn't available", TimeSpan.FromSeconds(10));
        await toolchain.DidNotReceiveWithAnyArgs().BuildAsync(default!);
        windows.ReceivedCalls().Should().BeEmpty();
        service.Starts.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task F5_does_not_fall_back_when_another_build_takes_the_guard_during_the_availability_check()
    {
        var other = StandInToolchain("other");
        var toolchain = StandInToolchain("compiler");
        var contributed = TestMakers.Vb6WithMaker(Path.GetTempPath(), other);
        var owner = TestMakers.BasicProvider;
        using var registration = contributed.Toolchains.Register(toolchain, Vb6ProjectType.Id, owner, owner.Id);
        var otherOption = contributed.Toolchains.For(project).Single(option => option.Id == other.Id);
        var service = new Build(windows, events, strings, records, ExePath, new Compiler(ExePath), contributed);
        var engine = new StandInRunEngine { StartFailure = new RunFailure("Stopped at the engine", null) };
        var status = Substitute.For<IStatusBarService>();
        var runner = Runner(contributed, service, engine, status);
        Task<bool>? otherBuild = null;
        toolchain.Availability.Returns(_ =>
        {
            otherBuild ??= service.MakeInPlaceAsync(project, otherOption);
            return ToolchainAvailability.Installed;
        });

        runner.StartDefaultProject();
        otherBuild.Should().NotBeNull();
        (await otherBuild!).Should().BeTrue();

        events.Received(1).Publish(new StatusMessageEvent("Str.StatusBar.BuildInProgress"));
        engine.Prepared.Should().Be(0);
        status.DidNotReceiveWithAnyArgs().SetTemporaryMessage(default!, default);
        await toolchain.DidNotReceiveWithAnyArgs().BuildAsync(default!);
        service.Starts.Should().Be(0);
    }

    private ProjectRunnerService Runner(ContributedProjects contributed, Build builder, StandInRunEngine engine, IStatusBarService status)
    {
        projects.StartupProject.Returns(project);
        strings.GetString("Str.Debug.RunWith.Unavailable").Returns("{0} isn't available");
        strings.GetString("Str.MakeProject.TestCompiler").Returns("Compiler");
        var choices = new RunChoiceStore(records);
        choices.SetMakeAndStart(project, TestMakers.BasicProvider.Id, "compiler");
        return new ProjectRunnerService(events, projects, strings, engine.Debugger, Substitute.For<IBreakpointService>(),
            new WatchService(), new RunScope(), engine, contributed, builder, runChoices: choices, statusBar: status);
    }

    [Fact]
    public async Task Each_toolchains_record_survives_reopening_after_another_toolchain_builds_elsewhere()
    {
        var first = StandInToolchain("first");
        var second = StandInToolchain("second");
        var contributed = TestMakers.Vb6WithMaker(Path.GetTempPath(), first);
        var owner = TestMakers.BasicProvider;
        using var registration = contributed.Toolchains.Register(second, Vb6ProjectType.Id, owner, owner.Id);
        var toolchains = contributed.Toolchains.For(project);
        var service = new Build(windows, events, strings, records, ExePath, new Compiler(ExePath), contributed);
        var firstOption = toolchains.Single(toolchain => toolchain.Id == "first");
        await service.MakeAndStartAsync(project, firstOption);

        var otherOutput = Path.Combine(directory, "Other.exe");
        project.UnknownPreSectionLines[0] = (0, "ExeName32=\"Other.exe\"");
        var other = new Build(windows, events, strings, records, otherOutput, new Compiler(otherOutput), contributed);
        await other.MakeAndStartAsync(project, toolchains.Single(toolchain => toolchain.Id == "second"));
        other.Starts.Should().Be(1);

        var reopened = Project();
        var next = new Build(windows, events, strings, new ProjectRunRecords(profile), ExePath, new Compiler(ExePath), contributed);
        first.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(call => WriteOutput(call.Arg<ToolchainBuildRequest>(), "rebuilt"));
        await next.MakeAndStartAsync(reopened, firstOption);

        await Asked(0);
        next.Starts.Should().Be(1);
        File.ReadAllText(otherOutput).Should().Be("second");
        new ProjectRunRecords(profile).LastRunExes(reopened.AbsolutePath!)
            .Select(record => (record.Owner, record.Toolchain, record.FileName))
            .Should().BeEquivalentTo(new[] { (owner.Id, "first", "Output.exe"), (owner.Id, "second", "Other.exe") });
    }

    private static IProjectToolchain StandInToolchain(string id)
    {
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns(id);
        toolchain.CaptionKey.Returns("Str.MakeProject.TestCompiler");
        toolchain.CanStartWhatItMade.Returns(true);
        toolchain.Availability.Returns(ToolchainAvailability.Installed);
        toolchain.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(call => WriteOutput(call.Arg<ToolchainBuildRequest>(), id));
        return toolchain;
    }

    private static ToolchainResult WriteOutput(ToolchainBuildRequest request, string text)
    {
        File.WriteAllText(request.Program, text);
        return new ToolchainResult(true, "", [], [request.Program]);
    }

    // A sidecar sits beside the project, and a download can carry one naming the program it ships. Run with VB6 owns only
    // what it made for this user, so that program is asked about before it's replaced (#5922).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_shipped_sidecar_s_lastRunExe_doesn_t_let_Run_replace_the_program_it_names_unasked(bool legacy)
    {
        File.WriteAllText(ExePath, "shipped beside the project");
        var output = new
        {
            fileName = "Output.exe",
            hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ExePath))),
            owner = TestMakers.BasicProvider.Id,
            toolchain = Vb6Toolchain.ToolchainId,
        };
        object shipped = legacy ? new { version = 3, lastRunExe = output } : new { version = 3, lastRunExes = new[] { output } };
        File.WriteAllText(SidecarPath, JsonSerializer.Serialize(shipped));
        await sidecar.LoadAsync(project);
        Answer(MessageBoxResult.No);
        await build.RunWithVb6Async(project);
        await Asked(1);
        build.Builds.Should().Be(0);
        build.Starts.Should().Be(0);
        File.ReadAllText(ExePath).Should().Be("shipped beside the project");
    }

    [Fact]
    public async Task Make_without_output_asks_nothing()
    {
        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        await Asked(0);
        build.Builds.Should().Be(1);
    }

    [Fact]
    public async Task Run_twice_asks_nothing_for_its_own_output()
    {
        await build.RunWithVb6Async(project);
        await build.RunWithVb6Async(project);
        await Asked(0);
        build.Builds.Should().Be(2);
        build.Starts.Should().Be(2);
    }

    [Fact]
    public async Task Sidecar_keeps_unknown_keys()
    {
        File.WriteAllText(SidecarPath, """{"version":3,"future":{"keep":42}}""");
        await sidecar.LoadAsync(project);
        await build.RunWithVb6Async(project);
        await sidecar.SaveAsync(project);
        using var json = JsonDocument.Parse(File.ReadAllText(SidecarPath));
        json.RootElement.GetProperty("future").GetProperty("keep").GetInt32().Should().Be(42);
    }

    [Fact]
    public async Task Run_Yes_asks_only_once_and_builds_and_starts()
    {
        File.WriteAllText(ExePath, "original");
        await build.RunWithVb6Async(project);
        await Asked(1);
        build.Builds.Should().Be(1);
        build.Starts.Should().Be(1);
    }

    [Fact]
    public async Task Make_still_asks_for_the_last_Run_output()
    {
        await build.RunWithVb6Async(project);
        Answer(MessageBoxResult.No);
        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        await Asked(1);
        build.Builds.Should().Be(1);
    }

    [Theory]
    [InlineData("Different.exe")]
    [InlineData("Previous.exe")]
    [InlineData("Output.exe.old")]
    public async Task Run_same_hash_without_the_recorded_filename_asks(string fileName)
    {
        File.WriteAllText(ExePath, "original");
        Directory.CreateDirectory(profile);
        var output = new
        {
            fileName,
            hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ExePath))),
            owner = TestMakers.BasicProvider.Id,
            toolchain = Vb6Toolchain.ToolchainId,
        };
        File.WriteAllText(RecordPath, JsonSerializer.Serialize(new { lastRunExes = new[] { output } }));
        Answer(MessageBoxResult.No);
        await build.RunWithVb6Async(project);
        await Asked(1);
        build.Builds.Should().Be(0);
        build.Starts.Should().Be(0);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("hash", null)]
    [InlineData("fileName", null)]
    [InlineData("fileName", "")]
    [InlineData("owner", null)]
    [InlineData("toolchain", null)]
    public async Task Run_asks_with_a_malformed_record_and_the_next_write_drops_it(string? field, string? value)
    {
        File.WriteAllText(ExePath, "original");
        Directory.CreateDirectory(profile);
        var entry = new Dictionary<string, string>
        {
            ["fileName"] = "Output.exe",
            ["hash"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ExePath))),
            ["owner"] = TestMakers.BasicProvider.Id,
            ["toolchain"] = Vb6Toolchain.ToolchainId,
        };
        var other = new Dictionary<string, string>(entry) { ["toolchain"] = "other" };
        if (field is not null)
        {
            if (value is null) entry.Remove(field);
            else entry[field] = value;
        }
        File.WriteAllText(RecordPath, JsonSerializer.Serialize(new { lastRunExes = new[] { field is null ? null : entry, other } }));
        Answer(MessageBoxResult.No);

        await build.RunWithVb6Async(project);

        await Asked(1);
        build.Builds.Should().Be(0);
        build.Starts.Should().Be(0);
        records.LastRunExes(project.AbsolutePath!).Should().ContainSingle().Which.Toolchain.Should().Be("other");
        records.SetRunWith(project.AbsolutePath!, "");
        using var saved = JsonDocument.Parse(File.ReadAllText(RecordPath));
        saved.RootElement.GetProperty("lastRunExes").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Failed_Run_does_not_record_ownership()
    {
        build.ExitCode = 1;
        await build.RunWithVb6Async(project);
        build.Starts.Should().Be(0);
        File.Exists(SidecarPath).Should().BeFalse();
        records.LastRunExes(project.AbsolutePath!).Should().BeEmpty();
    }

    // Output locations measured in oracle PR #4756, recorded in issue #4538.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Make_Path32_checks_the_output_folder(bool staleBesideProject)
    {
        var output = Path.Combine(directory, "out", "Output.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        InFolder("out");
        File.WriteAllText(staleBesideProject ? ExePath : output, "original");
        var compiler = NewBuild(records, output);
        (await compiler.MakeWithVb6Async(project)).Should().BeTrue();
        await Asked(staleBesideProject ? 0 : 1);
        if (staleBesideProject) File.ReadAllText(ExePath).Should().Be("original");
    }

    [Fact]
    public async Task Run_Path32_starts_and_records_the_output_in_that_folder()
    {
        var output = Path.Combine(directory, "out", "Output.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        InFolder("out");
        File.WriteAllText(ExePath, "stale");
        var compiler = NewBuild(records, output);
        await compiler.RunWithVb6Async(project);
        compiler.Starts.Should().Be(1);
        await Asked(0);
        records.LastRunExes(project.AbsolutePath!).Single().Hash.Should().Be(
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(output))));
        File.ReadAllText(ExePath).Should().Be("stale");
    }

    [Fact]
    public async Task Failed_build_with_missing_Path32_creates_no_folder_or_Run_record()
    {
        InFolder("out");
        var compiler = NewBuild(records, Path.Combine(directory, "out", "Output.exe"));
        compiler.ExitCode = 1;
        await compiler.RunWithVb6Async(project);
        compiler.OutputDirectory.Should().BeNull();
        Directory.Exists(Path.Combine(directory, "out")).Should().BeFalse();
        compiler.Starts.Should().Be(0);
        records.LastRunExes(project.AbsolutePath!).Should().BeEmpty();
    }

    // With no ExeName32, VB6 writes the .vbp file's stem as the program's name (#6647, oracle PR #6650).
    [Fact]
    public async Task Make_and_Run_without_ExeName32_use_the_project_files_name()
    {
        project.Name = "Pnm";
        project.UnknownPreSectionLines.Clear();
        File.WriteAllText(project.AbsolutePath!, "Type=Exe\r\nName=\"Pnm\"\r\n");
        var output = Path.Combine(directory, "Test.exe");
        var compiler = NewBuild(records, output);

        (await compiler.MakeWithVb6Async(project)).Should().BeTrue();
        compiler.OutputDirectory.Should().NotBeNull();
        File.ReadAllText(output).Should().Be("built by RunVb6Async 1");

        await compiler.RunWithVb6Async(project);

        compiler.Starts.Should().Be(1);
    }

    [Fact]
    public async Task Path32_without_ExeName32_Make_and_Run_use_the_project_files_name_beside_the_project()
    {
        project.Name = "Pnm";
        project.UnknownPreSectionLines.Clear();
        project.UnknownPreSectionLines.Add((0, "Path32=\"out\""));
        File.WriteAllText(project.AbsolutePath!, "Type=Exe\r\nName=\"Pnm\"\r\nPath32=\"out\"\r\n");
        var output = Path.Combine(directory, "Test.exe");
        File.WriteAllText(output, "original");
        var compiler = NewBuild(records, output);
        (await compiler.MakeWithVb6Async(project)).Should().BeTrue();
        await compiler.RunWithVb6Async(project);
        compiler.Starts.Should().Be(1);
        await windows.Received(2).MessageBox(
            "Test.exe already exists. Do you want to replace it?", null,
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, null, MessageBoxLayout.SecondButtonDefault);
        Directory.Exists(Path.Combine(directory, "out")).Should().BeFalse();
    }

    [WindowsOnlyFact]
    public async Task Absolute_Path32_Make_and_Run_use_that_folder()
    {
        var outputDirectory = Path.Combine(directory, "absolute");
        Directory.CreateDirectory(outputDirectory);
        var output = Path.Combine(outputDirectory, "Output.exe");
        InFolder(outputDirectory);
        File.WriteAllText(output, "original");
        var compiler = NewBuild(records, output);
        (await compiler.MakeWithVb6Async(project)).Should().BeTrue();
        await compiler.RunWithVb6Async(project);
        await Asked(2);
        compiler.Starts.Should().Be(1);
    }

    // Staging policy and /outdir measurements: issue #4757 and oracle PR #4756.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Staged_failure_or_timeout_keeps_old_output(bool timeout)
    {
        File.WriteAllText(ExePath, "original");
        build.ExitCode = 1;
        build.Timeout = timeout;
        build.WriteOnFailure = true;
        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        File.ReadAllText(ExePath).Should().Be("original");
        Directory.GetDirectories(directory).Should().BeEmpty();
    }

    [Fact]
    public async Task Staged_success_swaps_output_from_a_unique_child_folder()
    {
        File.WriteAllText(ExePath, "original");
        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        build.OutputDirectory.Should().NotBeNull();
        Path.GetDirectoryName(build.OutputDirectory).Should().Be(directory);
        File.ReadAllText(ExePath).Should().Be("built by RunVb6Async 1");
        Directory.Exists(build.OutputDirectory).Should().BeFalse();
        var first = build.OutputDirectory;
        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        build.OutputDirectory.Should().NotBe(first);
        Directory.GetDirectories(directory).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ineligible_project_builds_in_place(bool dll)
    {
        if (dll) project.ProjectType = VBProjectType.OleDll;
        else
        {
            project.UnknownPreSectionLines.Add((1, "AutoIncrementVer=1"));
            File.AppendAllText(project.AbsolutePath!, "AutoIncrementVer=1\r\n");
        }
        File.WriteAllText(ExePath, "original");
        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        build.OutputDirectory.Should().BeNull();
        Directory.GetDirectories(directory).Should().BeEmpty();
        File.ReadAllText(ExePath).Should().Be("built by RunVb6Async 1");
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task Staged_build_repairs_only_Path32(bool hadPath, bool failed)
    {
        var original = "Type=Exe\r\nExeName32=\"Output.exe\"\r\n" + (hadPath ? "PATH32=\".\"\r\n" : "") + "Name=Before\r\n";
        // Capture after pending editor changes have been applied, not before the save event.
        events.When(e => e.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>()))
            .Do(_ => File.WriteAllText(project.AbsolutePath!, original));
        build.ExitCode = failed ? 1 : 0;
        build.DuringBuild = path => File.WriteAllText(path,
            "Type=Exe\r\nExeName32=\"Output.exe\"\r\nPath32=\"..\\x\"\r\nName=After\r\nRevisionVer=9\r\n");
        (await build.MakeWithVb6Async(project)).Should().Be(!failed);
        File.ReadAllText(project.AbsolutePath!).ReplaceLineEndings("\n").Should().Be(
            ("Type=Exe\nExeName32=\"Output.exe\"\n" + (hadPath ? "PATH32=\".\"\n" : "") + "Name=After\nRevisionVer=9\n"));
        Directory.GetDirectories(directory).Should().BeEmpty();
    }

    // The toolchain builds the project file it's given, which the IDE may write as a copy holding work not yet saved (#749),
    // and leaves the project's own file alone.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_toolchain_builds_and_repairs_the_project_file_it_is_given(bool dll)
    {
        if (dll) project.ProjectType = VBProjectType.OleDll;
        var own = File.ReadAllBytes(project.AbsolutePath!);
        var copy = Path.Combine(directory, "Copy.vbp");
        File.WriteAllText(copy, "Type=Exe\r\nExeName32=\"Output.exe\"\r\n");
        var compiler = new Compiler(ExePath);
        string? built = null;
        compiler.DuringBuild = path =>
        {
            built = path;
            File.WriteAllText(path, "Type=Exe\r\nExeName32=\"Output.exe\"\r\nPath32=\"..\\x\"\r\n");
        };

        var result = await compiler.BuildAsync(new ToolchainBuildRequest(project, copy, ExePath, null, _ => { }));

        result!.Succeeded.Should().BeTrue();
        result.FilesWritten.Should().Equal(ExePath);

        built.Should().Be(copy);
        File.ReadAllBytes(project.AbsolutePath!).Should().Equal(own);
        File.ReadAllText(ExePath).Should().Be("built by RunVb6Async 1");
        // A staged build takes back the Path32 VB6 wrote into the file it built; one in place leaves it as VB6 wrote it.
        File.ReadAllText(copy).Contains("Path32").Should().Be(dll);
        Directory.GetDirectories(directory).Should().BeEmpty();
    }

    [Fact]
    public async Task Staged_swap_failure_reports_error_and_cleans_up()
    {
        strings.GetString("Str.Vb6Toolchain.CompilationFailed").Returns("Compilation failed: {0}");
        // A directory at the destination refuses File.Move on Linux as well as Windows.
        Directory.CreateDirectory(ExePath);
        File.WriteAllText(Path.Combine(ExePath, "original"), "old bytes");
        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        File.ReadAllText(Path.Combine(ExePath, "original")).Should().Be("old bytes");
        Directory.GetDirectories(directory).Should().Equal(ExePath);
        // Windows' own text names no file, so the message names the destination itself.
        await windows.Received(1).MessageBox(
            Arg.Is<string>(message => message.StartsWith("Compilation failed: " + ExePath + ": ")),
            "Str.Vb6Toolchain.BuildFailedTitle", MessageBoxButtons.Ok, MessageBoxIcon.Error);
    }

    private void InPlace(bool dll)
    {
        if (dll) project.ProjectType = VBProjectType.OleDll;
        else File.AppendAllText(project.AbsolutePath!, "AutoIncrementVer=1\r\n");
        strings.GetString("Str.Vb6Toolchain.PreviousOutputKept").Returns("{0} may be damaged. Its previous version is kept as {1}.");
    }

    // Recovery is HexIDE policy (#4952), not a claim about interrupted VB6 writes.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    [InlineData(false, 4)]
    [InlineData(true, 4)]
    public async Task In_place_build_preserves_previous_output(bool dll, int result)
    {
        InPlace(dll);
        File.WriteAllText(ExePath, "original");
        var earlier = ExePath + ".earlier.recovery";
        File.WriteAllText(earlier, "earlier");
        build.ExitCode = result == 0 ? 0 : 1;
        build.Timeout = result == 2;
        build.WriteOnFailure = result is 1 or 2;
        build.DuringBuild = _ =>
        {
            var copies = Directory.GetFiles(directory, "*.recovery").Where(p => p != earlier).ToArray();
            copies.Should().ContainSingle();
            File.ReadAllText(copies[0]).Should().Be("original");
            if (result == 4) File.Delete(ExePath);
        };
        (await build.MakeWithVb6Async(project)).Should().Be(result == 0);
        var kept = Directory.GetFiles(directory, "*.recovery").Where(p => p != earlier).ToArray();
        var damaged = result is 1 or 2 or 4;
        if (dll && damaged)
        {
            kept.Should().ContainSingle();
            File.ReadAllText(kept[0]).Should().Be("original");
            await windows.Received(1).MessageBox(
                ExePath + " may be damaged. Its previous version is kept as " + kept[0] + ".",
                "Str.Vb6Toolchain.BuildFailedTitle", MessageBoxButtons.Ok, MessageBoxIcon.Warning);
        }
        else
        {
            kept.Should().BeEmpty();
            windows.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox))
                .Should().NotContain(call => ((string)call.GetArguments()[0]!).Contains("may be damaged"));
        }
        if (dll && damaged)
        {
            var messages = windows.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox))
                .Select(call => call.GetArguments()).ToArray();
            messages[^1][0].Should().Be(ExePath + " may be damaged. Its previous version is kept as " + kept[0] + ".");
            messages[^2][3].Should().Be(MessageBoxIcon.Error);
        }
        if (result != 4 || !dll)
            File.ReadAllText(ExePath).Should().Be(result == 0 || (dll && damaged) ? "built by RunVb6Async 1" : "original");
        File.ReadAllText(earlier).Should().Be("earlier");
    }

    [Fact]
    public async Task In_place_refused_restore_keeps_and_names_copy()
    {
        InPlace(false);
        File.WriteAllText(ExePath, "original");
        build.ExitCode = 1;
        build.DuringBuild = _ =>
        {
            File.Delete(ExePath);
            Directory.CreateDirectory(ExePath); // Refuses replacement on Linux and Windows.
        };
        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        var copy = Directory.GetFiles(directory, "*.recovery").Should().ContainSingle().Subject;
        File.ReadAllText(copy).Should().Be("original");
        await windows.Received(1).MessageBox(
            ExePath + " may be damaged. Its previous version is kept as " + copy + ".",
            "Str.Vb6Toolchain.BuildFailedTitle", MessageBoxButtons.Ok, MessageBoxIcon.Warning);
    }

    [Fact]
    public async Task In_place_success_with_refused_flush_still_succeeds_and_removes_copy()
    {
        InPlace(false);
        File.WriteAllText(ExePath, "original");
        build.DuringBuild = _ => Directory.GetFiles(directory, "*.recovery").Should().ContainSingle();
        build.AfterBuild = () =>
        {
            File.Delete(ExePath);
            Directory.CreateDirectory(ExePath);
        };
        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        Directory.GetFiles(directory, "*.recovery").Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task In_place_first_build_makes_no_recovery_copy(bool dll)
    {
        InPlace(dll);
        build.DuringBuild = _ => Directory.GetFiles(directory, "*.recovery").Should().BeEmpty();
        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        File.ReadAllText(ExePath).Should().Be("built by RunVb6Async 1");
        Directory.GetFiles(directory, "*.recovery").Should().BeEmpty();
    }

    // A build that throws rather than reporting is settled as a failed one: the copy stays only where it's needed.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task In_place_build_that_throws_settles_the_copy(bool dll, bool wrote)
    {
        InPlace(dll);
        File.WriteAllText(ExePath, "original");
        build.DuringBuild = _ =>
        {
            if (wrote) File.WriteAllText(ExePath, "partial");
            throw new InvalidOperationException("the compiler could not start");
        };
        // A toolchain that throws is a failed make, reported, and the IDE goes on (#5621). It used to escape the command.
        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        await windows.Received(1).MessageBox("Str.Vb6Toolchain.CompilationFailed", "Str.Vb6Toolchain.BuildFailedTitle",
            MessageBoxButtons.Ok, MessageBoxIcon.Error, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
        var kept = Directory.GetFiles(directory, "*.recovery");
        if (dll && wrote)
        {
            kept.Should().ContainSingle();
            File.ReadAllText(kept[0]).Should().Be("original");
            File.ReadAllText(ExePath).Should().Be("partial");
            await windows.Received(1).MessageBox(Arg.Is<string>(text => text.Contains(kept[0])), "Str.Vb6Toolchain.BuildFailedTitle",
                MessageBoxButtons.Ok, MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
        }
        else
        {
            kept.Should().BeEmpty();
            File.ReadAllText(ExePath).Should().Be("original");
        }
    }

    // A packaged Make of another project, aimed at this project's program while Run with VB6 built it, wrote over it. Run
    // then started that program and recorded it as its own last run (#7549, measured on main at a4c94acf9). With one guard
    // for every build, the Make is refused while Run holds it, and says why.
    [AvaloniaFact]
    public async Task A_packaged_Make_is_refused_while_Run_with_VB6_builds_and_starts_its_program()
    {
        var builds = new BuildGuard();
        var (service, packaged, native) = Overlapping(builds);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        native.BuildAsync(Arg.Any<ToolchainBuildRequest>()).Returns(async call =>
        {
            var output = call.Arg<ToolchainBuildRequest>().Program;
            File.WriteAllText(output, "native bytes");
            entered.SetResult();
            await finish.Task;
            return (ToolchainResult?)new ToolchainResult(true, "", [], [output]);
        });
        var other = new ProjectDefinition(VBProjectType.EXE, "Other")
            { Format = new StandInFormat(), AbsolutePath = Path.Join(directory, "Other.vbp") };

        var run = service.RunWithVb6Async(project);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            await FluentActions.Awaiting(() => packaged.MakeProject(other)).Should().ThrowAsync<OperationCanceledException>();
        }
        finally
        {
            finish.SetResult();
            await run;
        }

        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Be("another build is running, so Other wasn't made and nothing was written");
        events.Received(1).Publish(new StatusMessageEvent("Str.StatusBar.BuildInProgress"));
        await windows.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!, default);
        service.StartedText.Should().Equal("native bytes");
        records.LastRunExes(project.AbsolutePath!).Should().ContainSingle()
            .Which.Hash.Should().Be(Convert.ToHexString(SHA256.HashData("native bytes"u8)));
        builds.IsHeld.Should().BeFalse();
    }

    // The other way round: a packaged Make holds the guard from its start, so Run with VB6 asked while its save dialog is open
    // builds nothing, and F5 and Start Once With see a build running (#7549).
    [AvaloniaFact]
    public async Task Run_with_VB6_is_refused_while_a_packaged_Make_runs()
    {
        var builds = new BuildGuard();
        var (service, packaged, native) = Overlapping(builds);
        var picker = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>())
            .Returns(_ => picker.Task);
        var other = new ProjectDefinition(VBProjectType.EXE, "Other")
            { Format = new StandInFormat(), AbsolutePath = Path.Join(directory, "Other.vbp") };

        var make = packaged.MakeProject(other);
        service.IsBuilding.Should().BeTrue();
        await service.RunWithVb6Async(project);
        picker.SetResult(null);
        await FluentActions.Awaiting(() => make).Should().ThrowAsync<OperationCanceledException>();

        await native.DidNotReceiveWithAnyArgs().BuildAsync(default!);
        service.Starts.Should().Be(0);
        events.Received(1).Publish(new StatusMessageEvent("Str.StatusBar.BuildInProgress"));
        builds.IsHeld.Should().BeFalse();
        service.IsBuilding.Should().BeFalse();
    }

    // Saved under another name in its folder while it built: the record stays with the project file that was built, so the
    // renamed project's first Run asks before replacing a program its own file never built (#7549).
    [Fact]
    public async Task A_project_saved_under_another_name_while_it_builds_is_credited_under_the_file_that_was_built()
    {
        var built = project.AbsolutePath!;
        var renamed = Path.Combine(directory, "Another.vbp");
        build.DuringBuild = _ => project.AbsolutePath = renamed;

        await build.RunWithVb6Async(project);

        build.Starts.Should().Be(1);
        records.LastRunExes(built).Should().ContainSingle();
        records.LastRunExes(renamed).Should().BeEmpty();
    }

    // Make says it made a program only once it can show it (#7550). A toolchain that reports success can leave the program
    // missing, or as it was: VB6 names it by its own rules (#6647, #6654). Run already refuses to start such a file (#6666),
    // and the outcome automation reads now says nothing was made.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Make_with_VB6_reports_nothing_made_when_the_build_leaves_the_program_missing_or_unchanged(bool planted)
    {
        InPlace(dll: false);
        if (planted)
        {
            File.WriteAllText(ExePath, "planted");
            build.Text = "planted";
        }
        else build.Writes = false;

        await build.MakeWithVb6Async(project);

        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Be($"the toolchain reported success, but it didn't write {ExePath} or leave it changed");
        build.Builds.Should().Be(1);
    }

    // Yes to the replace question ends Make's wait on it at once (#7550). The flush and the hash after it used to leave
    // automation reporting a question that had already closed.
    [Fact]
    public async Task Make_leaves_the_replace_question_as_soon_as_it_is_answered()
    {
        File.WriteAllText(ExePath, "original");
        MakeOutcomes.Stage? atFlush = null;
        events.When(bus => bus.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>()))
            .Do(_ => atFlush = MakeOutcomes.Latest!.Current);

        await build.MakeWithVb6Async(project);

        await Asked(1);
        atFlush.Should().Be(MakeOutcomes.Stage.Started);
        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().BeNull();
        outcome.Replaced.Should().BeTrue();
    }

    // A build that wrote its program is reported as made, even when clearing the compiler's earlier diagnostics then fails
    // (#7550). The failure still reaches the caller, but it no longer turns a made program into "nothing was made".
    [Fact]
    public async Task A_made_program_stays_made_when_reporting_on_the_build_then_fails()
    {
        var lsp = Substitute.For<ILspClient>();
        lsp.ClearDiagnosticsFromAsync(Arg.Any<string>()).Returns(Task.FromException(new IOException("the server went away")));
        var service = NewBuild(records, lsp: lsp);

        await FluentActions.Awaiting(() => service.MakeWithVb6Async(project)).Should().ThrowAsync<IOException>();

        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().BeNull();
        outcome.ProgramPath.Should().Be(ExePath);
        File.ReadAllText(ExePath).Should().Be("built by RunVb6Async 1");
    }

    // A Make refused because another build holds the guard tells automation why, as a packaged Make does (#7549, #7550).
    [Fact]
    public async Task Make_with_VB6_refused_by_a_running_build_says_why()
    {
        var builds = new BuildGuard();
        var service = NewBuild(records, builds: builds);
        builds.TryEnter().Should().BeTrue();

        (await service.MakeWithVb6Async(project)).Should().BeFalse();

        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Be($"another build is running, so {project.Name} wasn't made and nothing was written");
        service.Builds.Should().Be(0);
        builds.IsHeld.Should().BeTrue();
    }

    // Run with VB6 over a stand-in toolchain that builds in place, and a ProjectService whose packaged Make writes HexIDE's
    // runner, here a file holding "packaged bytes", sharing one guard as the IDE's do.
    private (Build Service, ProjectService Packaged, IProjectToolchain Native) Overlapping(BuildGuard builds)
    {
        var native = StandInToolchain("in-place");
        var types = TestMakers.Vb6WithMaker(directory, native);
        var standalone = Directory.CreateDirectory(Path.Join(directory, "standalone")).FullName;
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "packaged bytes");
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>())
            .Returns(ExePath);
        var service = new Build(windows, events, strings, records, ExePath, new Compiler(ExePath), types, builds);
        var packaged = new ProjectService(null!, windows, events, projects, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), Substitute.For<IUserSidecarService>(), new FileBaselineStore(),
            strings, Substitute.For<IHeaderRefresher>(), Substitute.For<IComponentRegistry>(), contributed: types,
            trust: new CodeTrust(windows, strings, _ => false), builds: builds);
        return (service, packaged, native);
    }

    // Run with VB6 starts only a program its build wrote (#6666). An ActiveX DLL's or control's build writes no .exe at all:
    // vb6.exe names Q.vbp's program Q.dll (oracle PR #6650). So a Q.exe beside it is someone else's, even one stamped with a
    // write time after any build could run, and Run refuses before building anything.
    [Theory]
    [InlineData(VBProjectType.OleDll)]
    [InlineData(VBProjectType.Control)]
    public async Task Run_of_a_DLL_or_control_refuses_and_never_starts_a_planted_exe(VBProjectType type)
    {
        var component = StandInForms.CreateProjectWithForm();
        component.AbsolutePath = Path.Combine(directory, "Q.vbp");
        component.ProjectType = type;
        File.WriteAllText(component.AbsolutePath, type == VBProjectType.Control ? "Type=Control\r\n" : "Type=OleDll\r\n");
        var planted = Path.Combine(directory, "Q.exe");
        File.WriteAllText(planted, "planted");
        File.SetLastWriteTimeUtc(planted, DateTime.UtcNow.AddYears(1));
        strings.GetString("Str.Vb6Toolchain.RunNotAProgram").Returns("{0} has no program. Choose “{1}”.");
        strings.GetString("Str.Menu.File").Returns("_File");
        strings.GetString("Str.Menu.File.MakeWith").Returns("Make Wit_h");
        strings.GetString("Str.Menu.File.MakeWith.Bitness").Returns("{0} ({1})");
        strings.GetString("Str.Menu.File.MakeWith.Bits32").Returns("32-bit");
        strings.GetString(HexIDE.Runtime.Making.Vb6Toolchain.Caption).Returns("Compiler");

        await build.RunWithVb6Async(component);

        build.Builds.Should().Be(0);
        build.Starts.Should().Be(0);
        await windows.Received(1).MessageBox($"{component.Name} has no program. Choose “File > Make With > Compiler (32-bit)”.",
            "Str.Vb6Toolchain.RunFailedTitle",
            MessageBoxButtons.Ok, MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
        records.LastRunExes(component.AbsolutePath).Should().BeEmpty();
        File.ReadAllText(planted).Should().Be("planted");
    }

    // The same, with the profile's record keyed as #7482 keys it naming that Q.exe: the right owner and toolchain, and the
    // planted file's own hash. A record exempts a program from the replace question; it never makes a DLL's or control's
    // run start one, so the run still refuses before building, and the record is left as it was (#6666).
    [Theory]
    [InlineData(VBProjectType.OleDll)]
    [InlineData(VBProjectType.Control)]
    public async Task Run_of_a_DLL_or_control_refuses_even_with_a_record_naming_the_planted_exe(VBProjectType type)
    {
        var component = StandInForms.CreateProjectWithForm();
        component.AbsolutePath = Path.Combine(directory, "Q.vbp");
        component.ProjectType = type;
        File.WriteAllText(component.AbsolutePath, type == VBProjectType.Control ? "Type=Control\r\n" : "Type=OleDll\r\n");
        var planted = Path.Combine(directory, "Q.exe");
        File.WriteAllText(planted, "planted");
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(planted)));
        records.RecordLastRunExe(component.AbsolutePath,
            new LastRunExe("Q.exe", hash) { Owner = TestMakers.BasicProvider.Id, Toolchain = Vb6Toolchain.ToolchainId });

        await build.RunWithVb6Async(component);

        build.Builds.Should().Be(0);
        build.Starts.Should().Be(0);
        await windows.Received(1).MessageBox(Arg.Any<string>(), "Str.Vb6Toolchain.RunFailedTitle",
            MessageBoxButtons.Ok, MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
        records.LastRunExes(component.AbsolutePath).Should().ContainSingle().Which.Hash.Should().Be(hash);
        File.ReadAllText(planted).Should().Be("planted");
    }

    // A Standard EXE's build can report success and leave a program planted at its path as it was: built in place, by
    // writing nothing or the same bytes, or staged, by making the same bytes, which aren't then copied. (A staged build that
    // makes nothing fails already, at the copy.) Either way that file isn't the build's, so it isn't started, and it never
    // earns the last-run exemption, so the next Run asks before replacing it again (#6666).
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Run_whose_build_leaves_a_planted_program_unchanged_starts_nothing(bool inPlace, bool sameBytes)
    {
        if (inPlace) InPlace(dll: false);
        File.WriteAllText(ExePath, "planted");
        File.SetLastWriteTimeUtc(ExePath, DateTime.UtcNow.AddYears(1));
        if (sameBytes) build.Text = "planted";
        else build.Writes = false;

        await build.RunWithVb6Async(project);
        await build.RunWithVb6Async(project);

        build.Builds.Should().Be(2);
        build.Starts.Should().Be(0);
        await Asked(2);
        await windows.Received(2).MessageBox("Str.Vb6Toolchain.RunNotBuilt", "Str.Vb6Toolchain.RunFailedTitle",
            MessageBoxButtons.Ok, MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
        records.LastRunExes(project.AbsolutePath!).Should().BeEmpty();
        File.ReadAllText(ExePath).Should().Be("planted");
    }

    // What was there before couldn't be read, so a change can't be shown, and the program isn't started even though the
    // build wrote new bytes.
    [Fact]
    public async Task Run_starts_nothing_when_the_program_before_the_build_could_not_be_read()
    {
        File.WriteAllText(ExePath, "planted");
        build.Locked = true;
        build.DuringBuild = _ => build.Locked = false;

        await build.RunWithVb6Async(project);

        build.Builds.Should().Be(1);
        build.Starts.Should().Be(0);
        await windows.Received(1).MessageBox("Str.Vb6Toolchain.RunNotBuilt", "Str.Vb6Toolchain.RunFailedTitle",
            MessageBoxButtons.Ok, MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
        records.LastRunExes(project.AbsolutePath!).Should().BeEmpty();
    }

    // The project named another program while it built. That file's state before the build was never read, so whatever is
    // there now isn't started.
    [Fact]
    public async Task Run_starts_nothing_when_the_project_names_another_program_during_the_build()
    {
        var other = Path.Combine(directory, "Other.exe");
        build.DuringBuild = _ =>
        {
            var line = project.UnknownPreSectionLines.FindIndex(l => l.RawLine.StartsWith("ExeName32=", StringComparison.Ordinal));
            project.UnknownPreSectionLines[line] = (project.UnknownPreSectionLines[line].PositionHint, "ExeName32=\"Other.exe\"");
            File.WriteAllText(other, "written while Output.exe built");
        };

        await build.RunWithVb6Async(project);

        build.Builds.Should().Be(1);
        build.Starts.Should().Be(0);
        await windows.Received(1).MessageBox("Str.Vb6Toolchain.RunNotBuilt", "Str.Vb6Toolchain.RunFailedTitle",
            MessageBoxButtons.Ok, MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
    }

    [Fact]
    public async Task Run_whose_build_fails_starts_nothing_even_when_the_build_wrote_the_program()
    {
        File.WriteAllText(ExePath, "planted");
        build.ExitCode = 1;
        build.WriteOnFailure = true;

        await build.RunWithVb6Async(project);

        build.Builds.Should().Be(1);
        build.Starts.Should().Be(0);
        records.LastRunExes(project.AbsolutePath!).Should().BeEmpty();
    }

    // The ordinary case still runs: a new program, and a rebuild over the last one, are both changed by the build.
    [Fact]
    public async Task Run_starts_a_program_its_build_wrote_new_or_changed()
    {
        await build.RunWithVb6Async(project);
        build.Starts.Should().Be(1);
        await build.RunWithVb6Async(project);
        build.Starts.Should().Be(2);
        await windows.DidNotReceive().MessageBox("Str.Vb6Toolchain.RunNotBuilt", Arg.Any<string?>(),
            Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
    }

    public void Dispose()
    {
        Directory.Delete(directory, recursive: true);
        if (Directory.Exists(profile)) Directory.Delete(profile, recursive: true);
    }
}
