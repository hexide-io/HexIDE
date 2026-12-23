using System.IO;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.Conversations;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;

namespace HexIDE.Tests.DebugAdapter;

/// <summary>
/// An external session whose launch says <c>appliesSavedEditsOnResume</c> saves the modules edited at a stop before it
/// resumes, so the adapter applies them (#7478, #7616). Every case goes through the real resume path: the external session,
/// the project runner's gate, the project service's own save and code trust, against an adapter process that prints what
/// it reads from disk when each resume reaches it. What the adapter printed is the evidence of the order, since a save made
/// after the resume was sent would show as the old text.
/// </summary>
public sealed class SavedEditsResumeTests : IAsyncDisposable
{
    private const string Zone = "[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://example.invalid/probe.zip\r\n";
    private const string NeedsStreams = "The Mark of the Web is an NTFS stream.";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-7616-" + Guid.NewGuid().ToString("N"));
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = new LocalizationService();
    private readonly FileBaselineStore baselines = new();
    private readonly List<string> asked = [];
    private readonly StringBuilder adapterOutput = new();
    private readonly List<(string Line, bool Held)> notices = [];
    private readonly List<string> refusals = [];
    private readonly List<string> failures = [];
    private Task<MessageBoxResult> answer = Task.FromResult(MessageBoxResult.No);
    private ConversationLog? log;
    private ExternalDebugService? external;
    private Task? run;
    private ProjectDefinition? opened;

    public SavedEditsResumeTests()
    {
        Directory.CreateDirectory(directory);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
                Arg.Any<Window?>(), Arg.Any<MessageBoxLayout>())
            .Returns(call =>
            {
                asked.Add(call.ArgAt<string>(0));
                return answer;
            });
    }

    public async ValueTask DisposeAsync()
    {
        if (external is not null)
        {
            await external.StopAsync();
            if (run is not null) await run.WaitAsync(Patience, CancellationToken.None);
        }
        if (log is not null) await log.DisposeAsync();
        try { Directory.Delete(directory, true); } catch (IOException) { }
        try { if (Directory.Exists(outsideFolder)) Directory.Delete(outsideFolder, true); } catch (IOException) { }
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    private string Module1 => Path.Combine(directory, "Module1.bas");
    private string Module2 => Path.Combine(directory, "Module2.bas");
    private string Vbp => Path.Combine(directory, "Probe.vbp");

    private static string? MarkOn(string path) =>
        DownloadMark.Read(path) is { } mark ? Encoding.UTF8.GetString(mark) : null;

    // Module1 is in the project's folder, marked when asked; Outside is a module in a folder beside it, which a save may not
    // write without the developer's consent given once in the IDE.
    private void WriteProject(bool markModule1 = false, bool withOutside = false)
    {
        File.WriteAllText(Vbp, "Type=Exe\r\nModule=Module1; Module1.bas\r\n"
            + (withOutside ? "Module=Outside; ..\\" + Path.GetFileName(outsideFolder) + "\\Outside.bas\r\n" : "") + "Name=\"Probe\"\r\n");
        File.WriteAllText(Module1, "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\n    Debug.Print 1\r\nEnd Sub\r\n");
        if (markModule1)
            File.WriteAllText(Module1 + ":Zone.Identifier", Zone);
        if (withOutside)
        {
            Directory.CreateDirectory(OutsideFolder);
            File.WriteAllText(Outside, "Attribute VB_Name = \"Outside\"\r\nSub Elsewhere()\r\nEnd Sub\r\n");
        }
    }

    // Beside the project's folder, under a name of its own, so two runs never share it.
    private readonly string outsideFolder = Path.Combine(Path.GetTempPath(), "hexide-7616-outside-" + Guid.NewGuid().ToString("N"));
    private string OutsideFolder => outsideFolder;
    private string Outside => Path.GetFullPath(Path.Combine(OutsideFolder, "Outside.bas"));

    private async Task<string> LaunchFile(bool applies, string mode)
    {
        var executable = Path.GetFullPath("../../../dotnet" + (OperatingSystem.IsWindows() ? ".exe" : ""),
            System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory());
        var file = Path.Combine(directory, "launch.json");
        object launch = applies
            ? new { executable, arguments = new[] { typeof(Dap.TestAdapter.Program).Assembly.Location, mode }, adapterId = "fixture",
                launch = new { }, appliesSavedEditsOnResume = true }
            : new { executable, arguments = new[] { typeof(Dap.TestAdapter.Program).Assembly.Location, mode }, adapterId = "fixture",
                launch = new { } };
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(launch), Token);
        return file;
    }

    private sealed record Rig(ExternalDebugService External, ProjectRunnerService Runner, ProjectService Service,
        ProjectDefinition Project, RunScope Scope, CodeTrust Trust, string Launch);

    /// <summary>Opens the project, then starts a session on it, stopped at its entry, as Start External Debug Session does.</summary>
    private async Task<Rig> StartAsync(bool applies = true, string mode = "saved-edits", CodeTrust? trust = null,
        bool markModule1 = false, bool withOutside = false, bool askAtStart = false)
    {
        WriteProject(markModule1, withOutside);
        trust ??= new CodeTrust(windows, localization, baselines: baselines);
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(_ => opened is null ? new List<ProjectDefinition>() : [opened]);
        projects.When(manager => manager.AddProject(Arg.Any<ProjectDefinition>())).Do(call => opened = call.Arg<ProjectDefinition>());
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<HexIDE.Forms.ViewModels.BaseEditorWindowViewModel>());
        var service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"),
            windows, Substitute.For<IEventBus>(), projects, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), sidecar, baselines, localization,
            new HeaderRefresher(new EventBus(), dock, new BreakpointService(), new HexIDE.Bookmarks.BookmarkService()),
            InBoxRegistry.Create(), trust: trust);
        await service.OpenProject(Vbp);
        var project = opened ?? throw new InvalidOperationException("The project did not open.");

        log = new ConversationLog();
        external = new ExternalDebugService(log, localization);
        external.Output += text => { lock (adapterOutput) adapterOutput.Append(text); };
        external.ResumeNotice += (line, held) => notices.Add((line, held));
        external.EditsRefused += refusals.Add;
        external.Failed += failures.Add;
        var scope = new RunScope();
        var runner = new ProjectRunnerService(Substitute.For<IEventBus>(), projects, localization, Substitute.For<IDebugGate>(),
            Substitute.For<IBreakpointService>(), new WatchService(), scope, new StandInRunEngine(), null, null,
            externalDebugger: external, trust: trust, projects: () => service);
        var launch = await LaunchFile(applies, mode);
        if (askAtStart)
            (await DebugLaunchGateTests.AskAboutTheCodeAloneAsync(trust, projects, windows, localization, launch)).Should().BeTrue("the start's question was answered Yes");
        run = external.StartUnaskedAsync(launch);
        await ExternalDebugServiceTests.WaitFor(external, () => external.CanEvaluate);
        return new Rig(external, runner, service, project, scope, trust, launch);
    }

    private string AdapterOutput { get { lock (adapterOutput) return adapterOutput.ToString(); } }

    /// <summary>What the adapter read of <paramref name="file"/> as each <paramref name="command"/> reached it, the file's lines joined.</summary>
    private IEnumerable<string> ReadBy(string command, string file) => AdapterOutput.ReplaceLineEndings().Split(Environment.NewLine)
        .Where(line => line.StartsWith($"resume {command} read {file}: ", StringComparison.Ordinal));

    private static void Edit(ModuleDefinition module, string line) =>
        module.UpdateCode(module.Code.Replace("End Sub", "    " + line + "\r\nEnd Sub"));

    /// <summary>Resumes as <paramref name="how"/> does and waits for the program to stop somewhere new.</summary>
    private async Task ResumeAndWaitForTheNextStopAsync(ExternalDebugService session, string how)
    {
        var before = session.Stop;
        await Resume(session, how);
        await ExternalDebugServiceTests.WaitFor(session, () => session.Stop is { } stop && stop != before && session.CanEvaluate);
    }

    private async Task Resume(ExternalDebugService session, string how)
    {
        var callee = new Uri(Path.Combine(directory, "Callee.bas")).AbsoluteUri;
        await (how switch
        {
            "goto" => session.SetNextStatementAsync(callee, 19),
            "cursor" => session.RunToCursorAsync(callee, 19),
            _ => session.CommandAsync(how),
        });
    }

    // --- A resume saves what was edited at the stop, before the adapter reads it ---

    [AvaloniaTheory]
    [InlineData("continue")]
    [InlineData("next")]
    [InlineData("stepIn")]
    [InlineData("stepOut")]
    [InlineData("goto")]
    [InlineData("cursor")]
    public async Task Each_resume_saves_the_modules_edited_at_the_stop_before_the_adapter_reads_them(string how)
    {
        var rig = await StartAsync();
        var vbp = File.ReadAllBytes(Vbp);
        Edit(rig.Project.Modules.Single(), "Debug.Print \"edited at the stop\"");
        var command = how switch { "goto" => "goto", "cursor" => "continue", _ => how };

        await ResumeAndWaitForTheNextStopAsync(rig.External, how);

        ReadBy(command, "Module1.bas").Should().ContainSingle().Which.Should().Contain("Debug.Print \"edited at the stop\"",
            "the adapter read the file as the request reached it, so the save came first");
        File.ReadAllText(Module1).Should().Contain("edited at the stop");
        File.ReadAllBytes(Vbp).Should().Equal(vbp, "only the edited module is written");
        notices.Should().Equal([("Saved Module1 before resuming.", false)]);
        failures.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task A_resume_with_nothing_edited_at_the_stop_saves_nothing_and_says_nothing()
    {
        var rig = await StartAsync();
        Edit(rig.Project.Modules.Single(), "Debug.Print 2");
        await ResumeAndWaitForTheNextStopAsync(rig.External, "next");
        var written = File.GetLastWriteTimeUtc(Module1);
        notices.Clear();

        await ResumeAndWaitForTheNextStopAsync(rig.External, "next");

        notices.Should().BeEmpty();
        File.GetLastWriteTimeUtc(Module1).Should().Be(written, "the edit was saved by the resume that took it");
    }

    [AvaloniaFact]
    public async Task A_session_whose_launch_says_nothing_saves_nothing()
    {
        var rig = await StartAsync(applies: false);
        var before = File.ReadAllBytes(Module1);
        Edit(rig.Project.Modules.Single(), "Debug.Print 2");

        await rig.External.CommandAsync("next");
        await ExternalDebugServiceTests.WaitFor(rig.External, () => rig.External.CanEvaluate);

        rig.External.AppliesSavedEditsOnResume.Should().BeFalse();
        rig.External.TakesEditsAtStop.Should().BeFalse();
        File.ReadAllBytes(Module1).Should().Equal(before);
        notices.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task An_edit_lands_without_the_prompt_only_while_such_a_session_is_stopped()
    {
        var rig = await StartAsync();

        rig.External.AppliesSavedEditsOnResume.Should().BeTrue();
        rig.External.TakesEditsAtStop.Should().BeTrue();
        var whileResuming = new List<bool>();
        void Changed() { if (rig.External.IsBusy) whileResuming.Add(rig.External.TakesEditsAtStop); }
        rig.External.Changed += Changed;
        await ResumeAndWaitForTheNextStopAsync(rig.External, "next");
        rig.External.Changed -= Changed;

        whileResuming.Should().NotBeEmpty().And.AllSatisfy(takes => takes.Should().BeFalse());
        rig.External.TakesEditsAtStop.Should().BeTrue("stopped again");
        await rig.External.StopAsync();
        await run!.WaitAsync(Patience, Token);
        rig.External.AppliesSavedEditsOnResume.Should().BeFalse("a session's flag ends with it");
    }

    // --- A save that can't be made holds the resume ---

    [AvaloniaFact]
    public async Task A_module_with_no_file_yet_holds_the_resume_and_nothing_reaches_the_adapter()
    {
        var rig = await StartAsync();
        var added = new ModuleDefinition(rig.Project, "Scratch", ModuleKind.StandardModule);
        rig.Project.AddModule(added);
        added.UpdateCode("Attribute VB_Name = \"Scratch\"\r\nSub S()\r\nEnd Sub\r\n");
        // As its code window reports each edit: a module added during the run has no starting code to compare with.
        rig.Scope.RecordEdit(DocumentIdentity.For(added), added.Code);
        var stop = rig.External.Stop;
        windows.ClearReceivedCalls();

        await rig.External.CommandAsync("next");

        windows.ReceivedCalls().Select(call => call.GetMethodInfo().Name).Should().BeEmpty(
            "a stand-in picker answers as cancelled, which would also hold the resume; a resume shows no window at all");
        notices.Should().Equal([("Not resumed: Scratch wasn't saved. Save it, then resume.", true)]);
        AdapterOutput.Should().NotContain("resume ");
        rig.External.Stop.Should().Be(stop);
        rig.External.IsBusy.Should().BeFalse();
        asked.Should().BeEmpty("a resume opens no picker and asks nothing of its own");
    }

    [AvaloniaFact]
    public async Task A_save_Save_would_refuse_holds_the_resume_and_one_already_saved_stays_saved()
    {
        var rig = await StartAsync(withOutside: true);
        var outsideBefore = File.ReadAllBytes(Outside);
        Edit(rig.Project.Modules.Single(module => module.Name == "Module1"), "Debug.Print \"inside\"");
        Edit(rig.Project.Modules.Single(module => module.Name == "Outside"), "Debug.Print \"outside\"");
        var stop = rig.External.Stop;

        await rig.External.CommandAsync("next");

        File.ReadAllText(Module1).Should().Contain("inside", "each module is saved as Save saves it, on its own");
        File.ReadAllBytes(Outside).Should().Equal(outsideBefore,
            "a file outside the project's folder needs the developer's consent, which a resume never asks for");
        notices.Should().Equal([("Not resumed: Outside wasn't saved. Save it, then resume.", true)]);
        AdapterOutput.Should().NotContain("resume ");
        rig.External.Stop.Should().Be(stop);
        asked.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task A_question_already_open_holds_the_resume()
    {
        var rig = await StartAsync();
        Edit(rig.Project.Modules.Single(), "Debug.Print 2");
        var pending = new TaskCompletionSource<MessageBoxResult>();
        answer = pending.Task;
        var open = rig.Trust.AskAsync("Elsewhere", [new UntrustedFile(Path.Combine(directory, "Other.bas"), CodeOrigin.Downloaded)]);
        var before = File.ReadAllBytes(Module1);

        await rig.External.CommandAsync("next");

        notices.Should().Equal([("Not resumed: a question is waiting for an answer. Answer it, then resume.", true)]);
        File.ReadAllBytes(Module1).Should().Equal(before);
        AdapterOutput.Should().NotContain("resume ");
        pending.SetResult(MessageBoxResult.No);
        (await open).Should().BeFalse();
    }

    // --- A refusal keeps the edits for the next resume ---

    [AvaloniaFact]
    public async Task An_adapter_refusing_the_edits_leaves_the_program_stopped_and_the_next_resume_carries_them_again()
    {
        var rig = await StartAsync(mode: "saved-edits-refuse");
        Edit(rig.Project.Modules.Single(), "Debug.Print \"refused once\"");
        var stop = rig.External.Stop;

        await rig.External.CommandAsync("next");

        refusals.Should().Equal(["fixture refused the edit"]);
        failures.Should().BeEmpty("a refusal of saved edits is reported as one, for the reset prompt to ask");
        // The refusal reaches the session as a stop of its own, after the reply: waited for, or the next wait would take it
        // for the next resume's stop.
        await ExternalDebugServiceTests.WaitFor(rig.External, () => rig.External.Stop is { } refused
            && refused.Generation != stop!.Generation && rig.External.CanEvaluate);
        rig.External.Stop!.NavigationGeneration.Should().Be(stop!.NavigationGeneration, "the program is where it was");

        await ResumeAndWaitForTheNextStopAsync(rig.External, "next");

        notices.Should().Equal([("Saved Module1 before resuming.", false), ("Saved Module1 before resuming.", false)],
            "the refused edits stayed edited at this stop, so the next resume saved them again");
        ReadBy("next", "Module1.bas").Should().HaveCount(2, "the refused resume read the saved edit too")
            .And.AllSatisfy(read => read.Should().Contain("Debug.Print \"refused once\""));
        (rig.Runner.CodeEditNote() ?? "").Should().NotContain("Module1",
            "the resume the adapter took applied the edit, so it is no longer a change the run hasn't taken");
    }

    [AvaloniaFact]
    public async Task A_refusal_of_a_resume_with_nothing_saved_is_reported_as_before()
    {
        var rig = await StartAsync(mode: "saved-edits-refuse");

        await rig.External.CommandAsync("next");

        failures.Should().Equal(["fixture refused the edit"]);
        refusals.Should().BeEmpty("no edits rode on it, so there is nothing to reset for");
    }

    // --- Code from outside this computer runs through a resume only once allowed ---

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_marked_module_added_during_the_break_answered_No_is_not_saved_and_the_adapter_gets_no_resume()
    {
        var rig = await StartAsync();
        var added = await AddMarkedModuleAsync(rig);
        var bytes = File.ReadAllBytes(Module2);
        Edit(added, "Debug.Print \"downloaded\"");
        rig.Scope.RecordEdit(DocumentIdentity.For(added), added.Code);
        var stop = rig.External.Stop;
        answer = Task.FromResult(MessageBoxResult.No);

        await rig.External.CommandAsync("next");

        asked.Should().ContainSingle().Which.Should().Contain("Module2.bas");
        File.ReadAllBytes(Module2).Should().Equal(bytes, "a No saves nothing");
        MarkOn(Module2).Should().Be(Zone, "and leaves its mark");
        AdapterOutput.Should().NotContain("resume ", "the adapter got no resume");
        rig.External.Stop.Should().Be(stop);
        notices.Should().Equal([("Not resumed, and nothing saved: running Module2.bas wasn't allowed.", true)]);
    }

    // The adapter runs what is on disk, so the question covers every file of the project's code, not only the ones about to
    // be saved (the supervisor's review of #7616): a module added and saved into the project during the break, which no code
    // window edited, can be loaded by an adapter that reloads the saved sources.
    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_marked_module_saved_into_the_project_during_the_break_with_no_edit_is_asked_about_and_a_No_holds_the_resume()
    {
        var rig = await StartAsync();
        await AddMarkedModuleAsync(rig);
        await rig.Service.SaveProject(rig.Project, saveAs: false);
        File.ReadAllText(Vbp).Should().Contain("Module2.bas", "the project file now names it");
        rig.Scope.EditedSinceStop().Should().BeEmpty("no code window edited it, so nothing is about to be saved");
        asked.Should().BeEmpty("adding and saving asked nothing");
        var bytes = File.ReadAllBytes(Module2);
        var stop = rig.External.Stop;
        answer = Task.FromResult(MessageBoxResult.No);

        await rig.External.CommandAsync("next");

        asked.Should().ContainSingle().Which.Should().Contain("Module2.bas");
        File.ReadAllBytes(Module2).Should().Equal(bytes);
        MarkOn(Module2).Should().Be(Zone);
        AdapterOutput.Should().NotContain("resume ", "the adapter got no resume");
        rig.External.Stop.Should().Be(stop);
        notices.Should().Equal([("Not resumed, and nothing saved: running Module2.bas wasn't allowed.", true)]);
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_marked_module_saved_into_the_project_during_the_break_with_no_edit_resumes_once_allowed()
    {
        var rig = await StartAsync();
        await AddMarkedModuleAsync(rig);
        await rig.Service.SaveProject(rig.Project, saveAs: false);
        answer = Task.FromResult(MessageBoxResult.Yes);

        await ResumeAndWaitForTheNextStopAsync(rig.External, "next");

        asked.Should().ContainSingle().Which.Should().Contain("Module2.bas");
        ReadBy("next", "Module2.bas").Should().ContainSingle("the step was sent once it was allowed");
        notices.Should().BeEmpty("nothing was edited, so nothing was saved or said");
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_marked_module_added_during_the_break_answered_Yes_is_saved_and_applied()
    {
        var rig = await StartAsync();
        var added = await AddMarkedModuleAsync(rig);
        Edit(added, "Debug.Print \"downloaded\"");
        rig.Scope.RecordEdit(DocumentIdentity.For(added), added.Code);
        answer = Task.FromResult(MessageBoxResult.Yes);

        await ResumeAndWaitForTheNextStopAsync(rig.External, "next");

        asked.Should().ContainSingle().Which.Should().Contain("Module2.bas");
        ReadBy("next", "Module2.bas").Should().ContainSingle().Which.Should().Contain("Debug.Print \"downloaded\"");
        notices.Should().Equal([("Saved Module2 before resuming.", false)]);
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_module_allowed_at_the_start_is_not_asked_about_again()
    {
        answer = Task.FromResult(MessageBoxResult.Yes);
        var rig = await StartAsync(markModule1: true, askAtStart: true);
        // Were the resume to ask again, this No would hold it.
        answer = Task.FromResult(MessageBoxResult.No);
        Edit(rig.Project.Modules.Single(), "Debug.Print \"allowed\"");

        await ResumeAndWaitForTheNextStopAsync(rig.External, "next");

        asked.Should().ContainSingle("only the start asked");
        ReadBy("next", "Module1.bas").Should().ContainSingle().Which.Should().Contain("Debug.Print \"allowed\"");
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_mark_the_starts_Yes_couldnt_remove_is_kept_by_the_resumes_save()
    {
        // The resume-path twin of MarkThroughSaveTests' A_mark_a_Yes_couldnt_remove_is_kept_by_a_later_save_so_the_next_session_asks.
        var trust = new CodeTrust(windows, localization, baselines: baselines) { RemoveMark = _ => false };
        answer = Task.FromResult(MessageBoxResult.Yes);
        var rig = await StartAsync(trust: trust, markModule1: true, askAtStart: true);
        MarkOn(Module1).Should().Be(Zone, "the removal failed");
        Edit(rig.Project.Modules.Single(), "Debug.Print \"kept\"");

        await ResumeAndWaitForTheNextStopAsync(rig.External, "next");

        asked.Should().ContainSingle("the start's Yes stands for the session");
        File.ReadAllText(Module1).Should().Contain("kept");
        MarkOn(Module1).Should().Be(Zone, "no Yes removed the mark, so the resume's save writes it again");
        new CodeTrust(windows, localization).Unapproved(rig.Project).Should().ContainSingle("the next session asks");
    }

    private async Task<ModuleDefinition> AddMarkedModuleAsync(Rig rig)
    {
        File.WriteAllText(Module2, "Attribute VB_Name = \"Module2\"\r\nSub Fetched()\r\nEnd Sub\r\n");
        File.WriteAllText(Module2 + ":Zone.Identifier", Zone);
        var adopted = await rig.Service.AddExistingModule(rig.Project, Module2, ModuleKind.StandardModule);
        return adopted.Document ?? throw new InvalidOperationException($"Module2 was not added: {adopted.Refusal}");
    }
}
