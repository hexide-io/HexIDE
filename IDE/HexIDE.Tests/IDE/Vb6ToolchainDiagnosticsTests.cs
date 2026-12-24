using HexIDE.Localization;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Making;
using HexIDE.Tests.Projects;
using Microsoft.Extensions.Logging;

using LspRange = HexIDE.Lsp.Messages.Range;

namespace HexIDE.Tests.IDE;

/// <summary>
/// What a build does to the diagnostics channel.
///
/// <para>
/// The concrete <see cref="Vb6ToolchainService"/> had never been exercised by anything — it appears in the
/// test tree only as a substitute — so nothing had ever asserted what a build puts on that channel, and a
/// build erasing every form's language-server diagnostics went unnoticed (#358). These drive the real
/// method over a real router, with only the compiler invocation itself stubbed: VB6 is Windows-only and
/// installed on developer machines rather than on CI, so a test that starts the real compiler is a test
/// that never runs.
/// </para>
///
/// <para>
/// <b>What that leaves unproven, stated plainly:</b> that <c>VB6.EXE /make</c> exits as expected, that its
/// <c>/out</c> log has the shape <c>ParseVb6Errors</c> reads, and that a real build's marks land in the
/// editor. Everything from the exit code onward is real here; producing the exit code is not.
/// </para>
/// </summary>
public sealed class Vb6ToolchainDiagnosticsTests : IDisposable
{
    // The name a saved form carries since #273 task 2.1, and the one production injects under. It was
    // `vb6://form/Form1`, then briefly an `untitled:` spelling -- neither of which this form answers to,
    // because the fixture gives it a file. AFailedBuildsErrorsSitBesideTheServersOnTheSameForm never
    // proved its own name while these disagreed: the server published under one URI and the compiler
    // injected under another, two ledger documents that AddinDiagnosticsService flattens into one list.
    // Paths, because #273 task 2.9 resolves a compiler diagnostic by the absolute path vb6.exe printed
    // rather than by matching a file stem against a form's name. The fixture gave its forms none, which
    // was invisible while the regex matched nothing the compiler writes.
    private static readonly string ProjectDir =
        Path.Combine(Path.GetTempPath(), "hexide-toolchain-test");

    private static readonly string Form1Path = Path.Combine(ProjectDir, "Form1.frm");

    private static readonly string Form1Uri = LspDocumentUri.ForFile(Form1Path);

    private readonly ILspClient _lsp;
    private readonly ILspClient _server = Substitute.For<ILspClient>();
    private readonly IWindowManager _windows = Substitute.For<IWindowManager>();

    public Vb6ToolchainDiagnosticsTests()
    {
        _server.IsRunning.Returns(true);
        _server.AdvertisedCapabilities.Returns(
            System.Text.Json.JsonDocument
                .Parse("""{"textDocumentSync":{"openClose":true,"change":1}}""").RootElement.Clone());

        _lsp = new LspClientRegistry(
            [new LanguageServerRegistration(
                "vb6", "vb6", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6, () => _server, 0)],
            Substitute.For<ILogger<LspClientRegistry>>());

        _windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(),
            Arg.Any<MessageBoxIcon>()).Returns(MessageBoxResult.Ok);
    }

    public void Dispose()
    {
        if (Directory.Exists(ProjectDir))
            Directory.Delete(ProjectDir, recursive: true);
    }

    /// <summary>
    /// A build whose compiler invocation is replaced by a canned answer. The exe path only has to exist —
    /// <see cref="Vb6Toolchain.Availability"/> tests for a file, and nothing here starts it.
    /// </summary>
    // VB6's real toolchain, the Basic provider's (#5621), with only the compiler run stubbed.
    private sealed class StubbedCompiler(Vb6CompilerRun? outcome) : Vb6Toolchain
    {
        /// <summary>How many times vb6.exe would have been started.</summary>
        public int Builds { get; private set; }

        internal override Task<Vb6CompilerRun?> RunVb6Async(string projectPath, string? outputDirectory)
        {
            Builds++;
            // A build that succeeded wrote its program, named after the project file.
            if (outcome is { ExitCode: 0 })
                File.WriteAllText(Path.Combine(outputDirectory ?? ProjectDir, "Test.exe"), "built");
            return Task.FromResult(outcome);
        }
    }

    // The IDE's flow over that toolchain, registered as the provider's maker registers it.
    private sealed class StubbedBuild : Vb6ToolchainService
    {
        private readonly StubbedCompiler compiler;

        public StubbedBuild(ILspClient lsp, IWindowManager windows, ILocalizationService localization, Vb6CompilerRun? outcome,
            CodeTrust? trust = null)
            : this(lsp, windows, localization, new StubbedCompiler(outcome), trust)
        {
        }

        private StubbedBuild(ILspClient lsp, IWindowManager windows, ILocalizationService localization, StubbedCompiler compiler,
            CodeTrust? trust)
            : base(lsp, Substitute.For<IEventBus>(), windows, localization, trust ?? new CodeTrust(windows, localization, _ => false),
                new HexIDE.Debugging.ProjectRunRecords(), TestMakers.Vb6WithMaker(Path.GetTempPath(), compiler), new HexIDE.Projects.NetworkOutputConsent(),
                new HexIDE.Projects.BuildGuard(), Substitute.For<IProjectManager>(), TestMakers.OwnFiles) =>
            this.compiler = compiler;

        /// <summary>How many times vb6.exe would have been started.</summary>
        public int Builds => compiler.Builds;

        /// <summary>How many times the program it made would have been.</summary>
        public int Starts { get; private set; }

        internal override void StartExe(string exePath) => Starts++;
    }

    // --- Run with VB6 runs the program it makes, so code from outside this computer is asked about first (#1121) ---

    private StubbedBuild BuildAsking(MessageBoxResult answer) => BuildAsking(answer, out _);

    private StubbedBuild BuildAsking(MessageBoxResult answer, out CodeTrust trust, string? marked = null)
    {
        _windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt).Returns(answer);
        var strings = Localization();
        var asks = trust = new CodeTrust(_windows, strings, path =>
            marked is null ? string.Equals(path, Form1Path, StringComparison.OrdinalIgnoreCase) : Path.GetFileName(path) == marked);
        return (StubbedBuild)WithVb6ExePath(() => new StubbedBuild(
            _lsp, _windows, strings, new Vb6CompilerRun(0, ""), asks));
    }

    [Fact]
    public async Task Run_with_VB6_asks_before_making_downloaded_code_and_a_No_makes_nothing()
    {
        var build = BuildAsking(MessageBoxResult.No);

        await build.RunWithVb6Async(ProjectWithTwoForms());

        AskedWith("Str.CodeTrust.Prompt");
        build.Builds.Should().Be(0);
        await _windows.Received(1).MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
    }

    // Run asks before its build, and the build's own question finds the Yes remembered, so it's asked once (#6812).
    [Fact]
    public async Task Run_with_VB6_makes_downloaded_code_once_the_developer_says_Yes()
    {
        var build = BuildAsking(MessageBoxResult.Yes);

        await build.RunWithVb6Async(ProjectWithTwoForms());

        build.Builds.Should().Be(1);
        build.Starts.Should().Be(1);
        await _windows.Received(1).MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
    }

    // VB6's compiler declares that making may run the project's code, so Make with VB6 asks too (#6812), as the untrusted-code
    // delta's "A Make whose build runs the code" says. It used to build downloaded code unasked.
    [Fact]
    public async Task Make_with_VB6_asks_before_making_downloaded_code_and_a_No_makes_nothing()
    {
        var build = BuildAsking(MessageBoxResult.No);
        var before = MakeOutcomes.Started;

        (await build.MakeWithVb6Async(ProjectWithTwoForms())).Should().BeFalse();

        build.Builds.Should().Be(0);
        await _windows.Received(1).MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
        AskedWith("Str.CodeTrust.BuildPrompt");
        var outcome = await ReportedMake(before);
        outcome.WhyNot.Should().Be("permission to build code from outside this computer was declined");
        outcome.BoxOpen.Should().BeFalse();
    }

    // VB6 compiles a designer, which HexIDE keeps as a line and never opens, so both of VB6's builds ask about one (#7964).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_VB6_build_asks_about_a_downloaded_designer_HexIDE_never_opens(bool run)
    {
        var build = BuildAsking(MessageBoxResult.No, out _, marked: "Report.dsr");
        var project = ProjectWithTwoForms();
        project.UnknownPreSectionLines.Add((0, "Designer=Report.dsr"));

        if (run)
            await build.RunWithVb6Async(project);
        else
            await build.MakeWithVb6Async(project);

        AskedWith(run ? "Str.CodeTrust.Prompt" : "Str.CodeTrust.BuildPrompt");
        build.Builds.Should().Be(0);
    }

    // The caller used to wait until it gave up, and couldn't tell an open security prompt from a hang (#7715).
    [Fact]
    public async Task While_Make_with_VB6_asks_the_reply_says_a_security_prompt_is_open_and_not_how_to_answer_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var build = BuildAsking(MessageBoxResult.No);
        var answer = new TaskCompletionSource<MessageBoxResult>();
        _windows.MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(answer.Task);

        var making = build.MakeWithVb6Async(ProjectWithTwoForms());
        var make = MakeOutcomes.Latest!;
        var reply = await HexIDE.Desktop.Server.MakeReply.AwaitAsync(make, ct, TimeSpan.FromSeconds(30));

        reply.Should().StartWith("No program has been made: a security prompt is open")
            .And.Contain(Path.GetFileName(Form1Path) + ", marked as downloaded").And.Contain("their security decision");
        reply.Should().NotContainAny("interact", "dump_visual_tree", "Yes");
        make.Ended.IsCompleted.Should().BeFalse("Make still waits on the person");

        answer.SetResult(MessageBoxResult.Yes);
        (await making).Should().BeTrue();
        build.Builds.Should().Be(1, "Make goes on by itself once it is allowed");
    }

    // Nobody answered this build's question, since it wasn't asked, so its outcome mustn't say someone declined (#7715).
    [Fact]
    public async Task Make_with_VB6_while_another_question_is_open_says_so_and_not_that_the_person_declined()
    {
        var person = new TaskCompletionSource<MessageBoxResult>();
        var build = BuildAsking(MessageBoxResult.No, out var trust);
        _windows.MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(person.Task);
        var first = trust.AskAsync("Other", [new UntrustedFile(Form1Path, CodeOrigin.Downloaded)]);
        var before = MakeOutcomes.Started;

        (await build.MakeWithVb6Async(ProjectWithTwoForms())).Should().BeFalse();

        (await ReportedMake(before)).WhyNot.Should().Be(CodeTrust.AlreadyAsking).And.NotContain("declined");
        build.Builds.Should().Be(0);
        person.SetResult(MessageBoxResult.No);
        await first;
    }

    [Fact]
    public async Task Make_with_VB6_makes_downloaded_code_once_the_developer_says_Yes()
    {
        var build = BuildAsking(MessageBoxResult.Yes);

        (await build.MakeWithVb6Async(ProjectWithTwoForms())).Should().BeTrue();

        build.Builds.Should().Be(1);
        await _windows.Received(1).MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
    }

    // Which of the two questions was asked: about building, or about running, as Run with VB6 starts what it makes (#7413).
    private void AskedWith(string key) => _windows.ReceivedCalls()
        .Where(call => call.GetArguments() is [_, "Str.CodeTrust.Caption", ..])
        .Should().ContainSingle().Which.GetArguments()[0].Should().Be(key);

    private Vb6ToolchainService Build(int exitCode, string output = "") =>
        WithVb6ExePath(() => new StubbedBuild(
            _lsp, _windows, Localization(), new Vb6CompilerRun(exitCode, output)));

    private Vb6ToolchainService BuildThatTimesOut() =>
        WithVb6ExePath(() => new StubbedBuild(_lsp, _windows, Localization(), outcome: null));

    private static ILocalizationService Localization()
    {
        var l = Substitute.For<ILocalizationService>();
        // The key itself, except where the caller formats the result — a returned key with no placeholder
        // in it silently swallows the compiler output the message box exists to show.
        l.GetString(Arg.Any<string>()).Returns(c =>
            (string)c[0] == "Str.Vb6Toolchain.CompilationFailed" ? "Compilation failed: {0}" : (string)c[0]);
        return l;
    }

    // The constructor reads VB6_EXE, so the path is supplied there and put back straight away. The test
    // assembly's own executable is a file that exists on every platform this runs on.
    private static Vb6ToolchainService WithVb6ExePath(Func<Vb6ToolchainService> create)
    {
        var previous = Environment.GetEnvironmentVariable("VB6_EXE");
        Environment.SetEnvironmentVariable("VB6_EXE", Environment.ProcessPath);
        try { return create(); }
        finally { Environment.SetEnvironmentVariable("VB6_EXE", previous); }
    }

    private static ProjectDefinition ProjectWithTwoForms()
    {
        var project = StandInForms.CreateProjectWithForm(formName: "Form1");
        project.Forms[0].AbsolutePath = Form1Path;
        project.AddForm(new FormDefinition(project, FormComponentClass.Instance, "Form2")
        {
            AbsolutePath = Path.Combine(ProjectDir, "Form2.frm"),
        });
        project.AbsolutePath = Path.Combine(ProjectDir, "Test.vbp");
        // On disk, because the toolchain reads what the project file passes to the compiler before it builds.
        Directory.CreateDirectory(ProjectDir);
        File.WriteAllText(project.AbsolutePath, "Type=Exe\r\nForm=Form1.frm\r\nForm=Form2.frm\r\n");
        return project;
    }

    /// <summary>
    /// A failing build's log, in the shape vb6.exe actually writes -- measured, and quoted in
    /// docs/vb6-fidelity-oracle/what-make-writes-to-out-and-what-line-n-counts.md. The leading blank line is real, and so are the spaces either side of
    /// the colon.
    /// </summary>
    private static string CompileErrorIn(string path, int line = 7, string message = "Type mismatch") =>
        $"\r\nCompile Error in File '{path}', Line {line} : {message}\r\nBuild of 'Test.exe' failed.\r\n";

    private async Task GivenTheServerReportedAsyntaxErrorInForm1()
    {
        await _lsp.OpenDocumentAsync(Form1Uri, "Sub Foo()", TestContext.Current.CancellationToken);
        _server.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(
            _server,
            new PublishDiagnosticsParams(Form1Uri, [
                new Diagnostic(new LspRange(new Position(2, 0), new Position(2, 7)),
                    "Syntax error: unexpected 'End Sub'", DiagnosticSeverity.Error, "vb6")
            ]));
    }

    /// <summary>
    /// A project manager holding nothing. These tests are about which diagnostics survive which event, not
    /// about which document owns them, so the add-in service falls back to naming a diagnostic by the last
    /// segment of the URI it arrived under.
    /// </summary>
    private static IProjectManager NoProjects()
    {
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([]);
        return projects;
    }

    [Fact]
    public async Task ASuccessfulBuildLeavesTheServersDiagnosticsWhereTheyWere()
    {
        var project = ProjectWithTwoForms();
        using var seen = new AddinDiagnosticsService(_lsp, NoProjects());
        await GivenTheServerReportedAsyntaxErrorInForm1();

        (await Build(exitCode: 0).MakeWithVb6Async(project)).Should().BeTrue();

        seen.GetAll().Should().ContainSingle(
            "the compiler having nothing to say is not the server having nothing to say")
            .Which.Message.Should().Be("Syntax error: unexpected 'End Sub'");
    }

    [Fact]
    public async Task AFailedBuildWhoseErrorsReachNoFormStillLeavesTheServersDiagnostics()
    {
        // The worst shape in #358: a compile error in a .bas, or output the regex does not match. Nothing
        // is injected, a message box carries the raw text, and the editor used to be left blank.
        var project = ProjectWithTwoForms();
        using var seen = new AddinDiagnosticsService(_lsp, NoProjects());
        await GivenTheServerReportedAsyntaxErrorInForm1();

        (await Build(exitCode: 1, output: "Compile error in Module1").MakeWithVb6Async(project))
            .Should().BeFalse();

        seen.GetAll().Should().ContainSingle()
            .Which.Message.Should().Be("Syntax error: unexpected 'End Sub'");
        await _windows.Received(1).MessageBox(
            Arg.Is<string>(s => s.Contains("Compile error in Module1")), Arg.Any<string?>(),
            Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>());
    }

    [Fact]
    public async Task AFailedBuildsErrorsSitBesideTheServersOnTheSameForm()
    {
        var project = ProjectWithTwoForms();
        using var seen = new AddinDiagnosticsService(_lsp, NoProjects());
        await GivenTheServerReportedAsyntaxErrorInForm1();
        var before = MakeOutcomes.Started;

        var output = CompileErrorIn(Form1Path);
        (await Build(exitCode: 1, output).MakeWithVb6Async(project)).Should().BeFalse();

        seen.GetAll().Select(d => d.Message).Should().BeEquivalentTo([
            "Syntax error: unexpected 'End Sub'",
            "Type mismatch",
        ]);

        // On ONE document, which is what this test's name claims and what it could not previously check.
        // The server published under Form1Uri while production injected under DocumentWireName.For(form),
        // and while those disagreed they were two ledger entries that GetAll() flattens into one list --
        // so "both are present" passed whether or not they shared a document. Now that a saved form's wire
        // name IS its file URI, the two agree and the claim is testable.
        seen.GetAll().Select(d => d.FileName).Distinct().Should().ContainSingle(
            "a build's errors and a server's belong to the same document, not to two that look alike");
        var outcome = await ReportedMake(before);
        outcome.WhyNot.Should().Be("the toolchain reported a build failure. See the build diagnostics in the editor");
        outcome.BoxOpen.Should().BeFalse();
    }

    private static Task<MakeOutcomes.Outcome> ReportedMake(int before)
    {
        MakeOutcomes.Started.Should().Be(before + 1);
        return MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TheNextBuildExpiresTheLastBuildsErrors()
    {
        // The behaviour the erasing clear was there for, and which must survive scoping it to one owner.
        var project = ProjectWithTwoForms();
        using var seen = new AddinDiagnosticsService(_lsp, NoProjects());

        var output = CompileErrorIn(Form1Path);
        await Build(exitCode: 1, output).MakeWithVb6Async(project);
        seen.GetAll().Should().ContainSingle("the failing build put its error on the form");

        await Build(exitCode: 0).MakeWithVb6Async(project);

        seen.GetAll().Should().BeEmpty("the error the previous build reported has been fixed");
    }

    [Fact]
    public async Task ABuildThatTimesOutReportsThatItWasStopped()
    {
        (await BuildThatTimesOut().MakeWithVb6Async(ProjectWithTwoForms())).Should().BeFalse();

        await _windows.Received(1).MessageBox(
            "Str.Vb6Toolchain.CompilationTimedOut",
            "Str.Vb6Toolchain.BuildFailedTitle", MessageBoxButtons.Ok, MessageBoxIcon.Error);
        await _windows.DidNotReceive().MessageBox(
            "Str.Vb6Toolchain.CompilationFailedNoOutput",
            Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>());
    }

    [Fact]
    public async Task ABuildThatTimesOutStillExpiresTheLastBuildsErrors()
    {
        // The timeout used to return before the clear ran, so it was the one path that left a previous
        // build's markers on screen with nothing to remove them.
        var project = ProjectWithTwoForms();
        using var seen = new AddinDiagnosticsService(_lsp, NoProjects());

        var output = CompileErrorIn(Form1Path);
        await Build(exitCode: 1, output).MakeWithVb6Async(project);
        seen.GetAll().Should().ContainSingle();

        (await BuildThatTimesOut().MakeWithVb6Async(project)).Should().BeFalse();

        seen.GetAll().Should().BeEmpty();
    }

    [Fact]
    public async Task AFormRenamedSinceTheLastBuildIsStillCleared()
    {
        // The other half of #269. The clear follows what the compiler published, so it reaches the URI the
        // editor was opened under — which a walk over the project's CURRENT forms does not.
        var project = ProjectWithTwoForms();
        using var seen = new AddinDiagnosticsService(_lsp, NoProjects());

        var output = CompileErrorIn(Form1Path);
        await Build(exitCode: 1, output).MakeWithVb6Async(project);
        seen.GetAll().Should().ContainSingle();

        // A rename is a write to the root component's Name property — what the Properties window does,
        // and the reason FormDefinition.Name is a computed getter.
        project.Forms[0].Components[0].SetProperty(VBProperties.NameProperty, "Renamed");
        project.Forms[0].Name.Should().Be("Renamed");
        await Build(exitCode: 0).MakeWithVb6Async(project);

        seen.GetAll().Should().BeEmpty("the marks belong to the compiler wherever it put them");
    }
}
