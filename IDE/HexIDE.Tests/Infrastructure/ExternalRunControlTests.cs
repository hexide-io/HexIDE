using HexIDE.Runtime.Serialization;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using HexIDE.Conversations;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Tests.DebugAdapter;

namespace HexIDE.Tests.Infrastructure;

public class ExternalRunControlTests : IdeCompositionTestBase
{
    // Before #870 the bindings targeted methods without predicates. Read both shapes so this external-session
    // regression guard also runs against that baseline, where it passes.
    private static bool DesignerViewCommandEnabled(MainViewViewModel root, HexIDE.Forms.ViewModels.CodeEditorViewModel code, string name)
    {
        var file = name == "ViewObject" ? "Forms/Views/CodeEditorView.axaml" : "MainView.axaml";
        var view = System.Xml.Linq.XDocument.Load(Path.Combine(RepoTree.Root(), "IDE", "HexIDE", file));
        var binding = view.Descendants().Single(e => e.Name.LocalName == "CommandBinding"
            && (string?)e.Attribute("Command") == "{x:Static vb:ApplicationCommands." + name + "Command}");
        var member = binding.Attribute("ExecutingCommand")!.Value["{CompiledBinding ".Length..^1];
        if (name == "ViewObject")
        {
            var editor = typeof(HexIDE.Forms.ViewModels.CodeEditorViewModel);
            return editor.GetMethod(member) is not null
                || ((System.Windows.Input.ICommand)editor.GetProperty(member)!.GetValue(
                    code)!).CanExecute(null);
        }
        return typeof(MainViewViewModel).GetMethod(member) is not null
            || ((System.Windows.Input.ICommand)typeof(MainViewViewModel).GetProperty(member)!.GetValue(root)!).CanExecute(null);
    }

    [Fact]
    public void Source_paths_resolve_symlinked_parent_directories()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-source-path-" + Guid.NewGuid());
        var root = Path.Combine(directory, "root");
        var rootLink = Path.Combine(directory, "root-link");
        var real = Path.Combine(rootLink, "real");
        var link = Path.Combine(rootLink, "link");
        Directory.CreateDirectory(Path.Combine(root, "real", "nested"));
        try
        {
            Directory.CreateSymbolicLink(rootLink, root);
            Directory.CreateSymbolicLink(link, real);
            var expected = ResolvePath(Path.Combine(real, "nested", "Callee.bas"));
            ResolvePath(Path.Combine(link, "nested", "Callee.bas")).Should().Be(expected);
            ResolvePath(Path.Combine(link, "nested", "Other.bas")).Should().NotBe(expected);
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link);
            if (Directory.Exists(rootLink)) Directory.Delete(rootLink);
            Directory.Delete(directory, true);
        }
    }

    // The adapter builds source paths from its process cwd, which resolves macOS's /var symlink.
    // Walk parents too: the fixture reports source filenames without creating the files.
    private static string ResolvePath(string path)
    {
        var full = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(full);
        if (parent is null) return full;
        var resolved = Path.Combine(ResolvePath(parent), Path.GetFileName(full));
        FileSystemInfo info = Directory.Exists(resolved) ? new DirectoryInfo(resolved) : new FileInfo(resolved);
        var target = info.Exists ? info.ResolveLinkTarget(true) : null;
        return target is null ? resolved : ResolvePath(target.FullName);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("goto")]
    [InlineData("disconnect-held")]
    public async Task Debug_state_and_stop_describe_the_external_session(string mode)
    {
        var composition = Composition;
        var external = composition.ExternalDebugger;
        var directory = Path.Combine(Path.GetTempPath(), "hexide-state-dap-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        var projects = Substitute.For<IProjectManager>();
        var project = TestHelpers.CreateProjectWithModule("P", "ChangedModule");
        projects.LoadedProjects.Returns([project]);
        var root = composition.Root;
        var form = new HexIDE.Runtime.ProjectElements.FormDefinition(project,
            HexIDE.Runtime.Components.FormComponentClass.Instance, "Form1");
        project.AddForm(form);
        composition.ProjectManager.AddProject(project);
        composition.EditorService.EditForm(form);
        var designer = composition.DocumentDockService.AllTabs.Single(tab => tab is HexIDE.VisualDesigner.FormEditViewModel);
        composition.EditorService.EditCode(form);
        var code = composition.DocumentDockService.OpenDocuments.OfType<HexIDE.Forms.ViewModels.CodeEditorViewModel>()
            .Single(tab => tab.FormDefinition == form);

        using var context = new IdeContext(projects, Substitute.For<IDocumentDockService>(),
            Substitute.For<ILspClient>(), null!, composition.ProjectRunnerService, null!, null!, null!, null!,
            composition.DebugController, composition.Root, null!, null!, null!, null!, composition.Capture,
            null!, composition.LocalizationService, null!);
        var tools = new HexIdeTools(context);
        var printed = new ProgramPrinted();
        printed.FollowRuns(composition.ProjectRunnerService);
        printed.Append("earlier run\r\n");
        var run = external.StartUnaskedAsync(await ExternalDebugServiceTests.Configuration(directory, mode));
        try
        {
            await ExternalDebugServiceTests.WaitFor(external, () => external.CanEvaluate);
            composition.DocumentDockService.AllTabs.Should().Contain(designer);
            foreach (var command in new[] { "ViewObject", "OpenProperties", "OpenFormLayout", "OpenToolBox" })
                DesignerViewCommandEnabled(root, code, command).Should().BeTrue(command);
            printed.Take().Should().BeEmpty("an external session also begins with a fresh output buffer");
            printed.Append("pending\r\n");
            var state = await tools.GetDebugStateAsync(TestContext.Current.CancellationToken);
            state.Running.Should().BeTrue();
            state.State.Should().Be("Paused");
            state.StopReason.Should().Be("Breakpoint");
            state.AdapterStopReason.Should().Be("breakpoint");
            state.Module.Should().Be(external.Frames[0].GetProperty("source").GetProperty("path").GetString());
            ResolvePath(state.Module!).Should().Be(ResolvePath(Path.Combine(directory, "Callee.bas")));
            state.Project.Should().BeNull();
            if (mode == "goto")
            {
                await external.SetNextStatementAsync(new Uri(Path.Combine(directory, "Callee.bas")).AbsoluteUri, 19);
                await ExternalDebugServiceTests.WaitFor(external, () => external.Stop?.Reason == "goto" && external.CanEvaluate);
                state = await tools.GetDebugStateAsync(TestContext.Current.CancellationToken);
                state.StopReason.Should().Be("Step");
                state.AdapterStopReason.Should().Be("goto");
            }
            project.Modules[0].UpdateCode("' prepared for the next run");
            var edited = JsonSerializer.Serialize(await tools.GetDebugStateAsync(TestContext.Current.CancellationToken));
            edited.Should().Contain("changed since").And.Contain("P.ChangedModule");
            var reply = await tools.StopProjectAsync(TestContext.Current.CancellationToken);
            reply.Success.Should().BeTrue();
            reply.Note.Should().Contain("External session output is not captured");
            reply.Printed.Should().BeNull();
            printed.Take().Should().Be("pending\n", "ending a session must not reset the buffer");
            await ExternalDebugServiceTests.WaitFor(external, () => external.State == HexIDE.Dap.DapSessionState.Ended);
            state = await tools.GetDebugStateAsync(TestContext.Current.CancellationToken);
            state.Running.Should().BeFalse();
            state.State.Should().Be("Ended");
            JsonSerializer.Serialize(state).Should().NotContain("changed since");
            state.StopReason.Should().BeNull();
            state.AdapterStopReason.Should().BeNull();
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            state = await tools.GetDebugStateAsync(TestContext.Current.CancellationToken);
            state.Running.Should().BeFalse();
            state.State.Should().Be("Ended");
            JsonSerializer.Serialize(state).Should().NotContain("changed since");
        }
        finally
        {
            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            composition.ProjectManager.UnloadAllProjects();
            Directory.Delete(directory, true);
        }
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("cursor", 19, false)]
    [InlineData("cursor-first", 19, false)]
    [InlineData("cursor-first", 6, false)]
    [InlineData("cursor-end", 19, false)]
    [InlineData("cursor-chatty", 19, false)]
    [InlineData("cursor", 20, false)]
    [InlineData("cursor", 10, false)]
    [InlineData("resume-refusal", 19, false)]
    [InlineData("cursor", 19, true)]
    public async Task Run_to_cursor_preserves_user_conditions_and_cleans_up_on_every_outcome(string mode, int target, bool linkedSource)
    {
        var composition = Composition;
        var external = composition.ExternalDebugger;
        var capture = composition.Capture;
        capture.ArmsEveryConnection = true;
        var directory = Path.Combine(Path.GetTempPath(), "hexide-cursor-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        var link = directory + "-link";
        if (linkedSource) Directory.CreateSymbolicLink(link, directory);
        var project = TestHelpers.CreateProjectWithModule("Target", "Callee");
        var module = project.Modules[0];
        module.AbsolutePath = Path.Combine(linkedSource ? link : directory, "Callee.bas");
        module.UpdateCode(string.Join(Environment.NewLine, Enumerable.Repeat("' target", 25)));
        var document = HexIDE.Runtime.ProjectElements.DocumentIdentity.For(module);
        composition.BreakpointService.SetDocument(document, [6]);
        composition.BreakpointService.SetCondition(document, 6, "i = 3");
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        using var context = new IdeContext(projects, Substitute.For<IDocumentDockService>(), Substitute.For<ILspClient>(),
            null!, composition.ProjectRunnerService, null!, null!, null!, null!, composition.DebugController,
            composition.Root, null!, null!, null!, null!, capture, null!, composition.LocalizationService, null!);
        var tools = new HexIdeTools(context);
        var run = external.StartUnaskedAsync(await ExternalDebugServiceTests.Configuration(directory, mode));
        Action<string>? heard = null;
        try
        {
            await ExternalDebugServiceTests.WaitFor(external, () => external.CanEvaluate && external.CanEditBreakpoints);
            var id = external.Connection!.Id;
            // Whether the restore was still awaiting its reply as each chatter line reached the IDE. A reader that waited
            // for the restore would deliver them only after it, so every entry must be true.
            var chatter = new List<bool>();
            heard = text =>
            {
                foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    if (line.StartsWith("chatter", StringComparison.Ordinal)) chatter.Add(external.RunToCursorPending);
            };
            external.Output += heard;
            var reply = await tools.RunToCursorAsync("Callee", target, ct: TestContext.Current.CancellationToken);
            var refused = target is 10 or 20 || mode == "resume-refusal";
            reply.Success.Should().Be(!refused, $"the reply was: {reply.Error ?? reply.Note}");
            if (target == 20) reply.Error.Should().Contain("no executable statement");
            else if (target == 10) reply.Error.Should().Contain("11");
            else if (mode == "resume-refusal") reply.Error.Should().Contain("fixture resume refusal");
            else if (mode == "cursor-end") reply.Note.Should().Contain("ended");
            else
            {
                reply.Note.Should().Contain("Callee.bas").And.Contain(mode == "cursor-first" ? "line 6" : "line 19");
                if (mode == "cursor-first" && target != 6) reply.Note.Should().Contain("before reaching");
                if (mode == "cursor") reply.Note.Should().NotContain("before reaching");
            }
            await capture.DrainAsync();
            var requests = capture.Snapshot(id).Where(entry => entry.Kind == ConversationEntryKind.Request).ToArray();
            var sets = requests.Where(entry => entry.Method == "setBreakpoints").Select(entry =>
                JsonDocument.Parse(capture.Body(id, entry.Sequence)!.Head).RootElement.GetProperty("arguments").Clone()).ToArray();
            // A session that ended took the temporary line with it, so nothing is restored on the wire.
            if (mode == "cursor-end")
                sets.Should().HaveCount(2, "launch and the temporary set reach the adapter, and an ended session needs no restoration");
            else
                sets.Should().HaveCount(3, "launch, temporary set and restoration must all reach the adapter");
            sets[1].GetProperty("breakpoints").EnumerateArray().Select(item => item.GetProperty("line").GetInt32()).Should().BeEquivalentTo([6, target]);
            if (mode != "cursor-end")
                sets[2].GetProperty("breakpoints").EnumerateArray().Select(item => item.GetProperty("line").GetInt32()).Should().Equal(6);
            if (mode == "cursor-chatty")
            {
                chatter.Should().HaveCount(20).And.AllSatisfy(pending => pending.Should().BeTrue(
                    "the update reader must deliver events while the restore awaits its reply, not after it"));
                external.State.Should().Be(HexIDE.Dap.DapSessionState.Stopped);
            }
            if (mode != "resume-refusal")
                foreach (var set in sets)
                    set.GetProperty("breakpoints")[0].GetProperty("condition").GetString().Should().Be("i = 3");
            sets[1].GetProperty("breakpoints")[1].EnumerateObject().Select(property => property.Name).Should().Equal("line");
            if (target is 10 or 20) requests.Should().NotContain(entry => entry.Method == "continue");
            composition.BreakpointService.GetCondition(document, 6).Should().Be("i = 3");
            composition.BreakpointService.All().Single().Value.Should().Equal(6);
        }
        finally
        {
            if (heard is not null) external.Output -= heard;
            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            if (linkedSource) Directory.Delete(link);
            Directory.Delete(directory, true);
        }
    }

    // Options reaches the interpreter and a debugger from outside by one way (#8925).
    [AvaloniaFact]
    public void The_Error_Trapping_option_reaches_an_external_session()
    {
        var composition = Composition;
        _ = composition.Root;

        foreach (var choice in new[] { HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnAllErrors, HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnUnhandledErrors })
        {
            composition.ProjectRunnerService.ErrorTrapping = choice;
            composition.ExternalDebugger.ErrorTrapping.Should().Be(choice);
        }
    }

    // The reply waits for what the debugger says of the error, so nobody has to look it up (#8922).
    [AvaloniaFact]
    public async Task Tools_name_the_error_an_external_session_stops_on()
    {
        var composition = Composition;
        var external = composition.ExternalDebugger;
        var directory = Directory.CreateTempSubdirectory("hexide-error-tools-").FullName;
        using var context = new IdeContext(Substitute.For<IProjectManager>(), Substitute.For<IDocumentDockService>(), Substitute.For<ILspClient>(),
            null!, composition.ProjectRunnerService, null!, null!, null!, null!, composition.DebugController,
            composition.Root, null!, null!, null!, null!, composition.Capture, null!, composition.LocalizationService, null!);
        var tools = new HexIdeTools(context);
        const string text = "ZeroDivisionError: division by zero";
        var run = external.StartUnaskedAsync(await ExternalDebugServiceTests.Configuration(directory, "error-stop"));
        try
        {
            await ExternalDebugServiceTests.WaitFor(external, () => external.Error is not null && external.CanEvaluate);
            var state = await tools.GetDebugStateAsync(TestContext.Current.CancellationToken);
            state.Error.Should().Be(text);
            state.StopReason.Should().Be("RuntimeError");
            var error = await tools.GetLastRuntimeErrorAsync(TestContext.Current.CancellationToken);
            error.Message.Should().Be(text);
            error.Line.Should().Be(6);

            var again = await tools.ContinueProgramAsync(TestContext.Current.CancellationToken);
            again.Note.Should().Contain("line 6 (exception)").And.Contain(text);
            var past = await tools.StepOverAsync(TestContext.Current.CancellationToken);
            past.Note.Should().Contain("line 6 (step)").And.NotContain(text);
            JsonSerializer.Serialize(await tools.GetDebugStateAsync(TestContext.Current.CancellationToken)).Should().NotContain("Error");
        }
        finally
        {
            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            Directory.Delete(directory, true);
        }
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("step_into", "stepIn", "run-control")]
    [InlineData("step_into", "stepIn", "run-control-delayed")]
    [InlineData("step_over", "next", "run-control")]
    [InlineData("step_out", "stepOut", "run-control")]
    [InlineData("continue_program", "continue", "run-control")]
    [InlineData("continue_program", "continue", "run-control-running")]
    [InlineData("continue_program", "continue", "run-control-end")]
    [InlineData("break_program", "pause", "run-control-running")]
    [InlineData("step_into", "stepIn", "resume-refusal")]
    [InlineData("step_over", "next", "resume-refusal")]
    [InlineData("step_out", "stepOut", "resume-refusal")]
    [InlineData("continue_program", "continue", "resume-refusal")]
    [InlineData("set_next_statement", "goto", "goto")]
    [InlineData("set_next_statement", "goto", "goto-refuse")]
    [InlineData("set_next_statement", "gotoTargets", "goto-empty")]
    [InlineData("set_next_statement", "gotoTargets", "goto-targets-refuse")]
    [InlineData("set_next_statement_unsaved", "", "goto")]
    [InlineData("step_over", "next", "session")]
    [InlineData("step_into", "", "evaluate-running")]
    public async Task Tools_send_menu_commands_and_report_external_state(string tool, string command, string mode)
    {
        var composition = Composition;
        var external = composition.ExternalDebugger;
        await using var capture = composition.Capture;
        capture.ArmsEveryConnection = true;
        var directory = Path.Combine(Path.GetTempPath(), "hexide-tools-dap-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        var projects = Substitute.For<IProjectManager>();
        var project = TestHelpers.CreateProjectWithModule("Target", "Callee");
        var document = project.Modules[0];
        document.AbsolutePath = tool == "set_next_statement_unsaved" ? null : Path.Combine(directory, "Target.bas");
        document.UpdateCode(string.Join(Environment.NewLine, Enumerable.Repeat("' target", 25)));
        projects.LoadedProjects.Returns([project]);
        using var context = new IdeContext(projects, Substitute.For<IDocumentDockService>(), Substitute.For<ILspClient>(),
            null!, composition.ProjectRunnerService, null!, null!, null!, null!, composition.DebugController,
            composition.Root, null!, null!, null!, null!, capture, null!, composition.LocalizationService, null!);
        var tools = new HexIdeTools(context);
        var run = external.StartUnaskedAsync(await ExternalDebugServiceTests.Configuration(directory, mode));
        try
        {
            await ExternalDebugServiceTests.WaitFor(external, () => external.CanEvaluate && external.Variables.Count == 1);
            if (tool == "break_program" || mode == "evaluate-running")
            {
                await external.CommandAsync("continue");
                await ExternalDebugServiceTests.WaitFor(external, () => composition.ProjectRunnerService.CanBreakProject && external.Stop is null);
            }
            var id = external.Connection!.Id;
            var inspection = external.Frames;
            var variables = external.Variables;
            var reply = tool switch
            {
                "step_into" => await tools.StepIntoAsync(TestContext.Current.CancellationToken),
                "step_over" => await tools.StepOverAsync(TestContext.Current.CancellationToken),
                "step_out" => await tools.StepOutAsync(TestContext.Current.CancellationToken),
                "break_program" => await tools.BreakProgramAsync(TestContext.Current.CancellationToken),
                "set_next_statement" or "set_next_statement_unsaved" => await tools.SetNextStatementAsync("Callee", 19, ct: TestContext.Current.CancellationToken),
                "run_to_cursor" => await tools.RunToCursorAsync("Callee", 19, ct: TestContext.Current.CancellationToken),
                _ => await tools.ContinueProgramAsync(TestContext.Current.CancellationToken),
            };
            if (tool == "set_next_statement_unsaved" || mode == "evaluate-running")
            {
                reply.Success.Should().BeFalse();
                reply.Error.Should().Contain(tool == "set_next_statement_unsaved" ? "must be saved" : "must be paused");
                external.Frames.Should().BeSameAs(inspection);
                await capture.DrainAsync();
                capture.Snapshot(id).Should().NotContain(entry => entry.Kind == ConversationEntryKind.Request &&
                    (entry.Method == "stepIn" || entry.Method == "gotoTargets" || entry.Method == "goto"));
                return;
            }
            var refused = mode is "resume-refusal" or "goto-refuse" or "goto-empty" or "goto-targets-refuse";
            reply.Success.Should().Be(!refused, $"the reply was: {reply.Error ?? reply.Note}");
            if (refused)
            {
                reply.Error.Should().Contain(mode == "resume-refusal" ? "fixture resume refusal" : "fixture goto refusal");
                reply.Note.Should().Contain("inspection was kept");
                external.Frames.Should().BeSameAs(inspection);
                external.Variables.Should().BeSameAs(variables);
            }
            else if (mode == "run-control-end") reply.Note.Should().Contain("ended");
            else if (mode == "run-control-delayed" || mode == "run-control-running" && tool == "continue_program") reply.Note.Should().Contain("Running");
            else if (mode == "session") reply.Note.Should().Contain("Paused; the adapter supplied no source location");
            else reply.Note.Should().Contain("Paused at").And.Contain("Callee.bas").And.Contain(mode == "goto" ? "line 19" : "line 9");
            await capture.DrainAsync();
            var sent = capture.Snapshot(id).Last(entry => entry.Kind == ConversationEntryKind.Request && entry.Method == command);
            using var frame = JsonDocument.Parse(capture.Body(id, sent.Sequence)!.Head);
            var arguments = frame.RootElement.GetProperty("arguments");
            if (command != "gotoTargets") arguments.GetProperty("threadId").GetInt32().Should().Be(1);
            if (command == "goto") arguments.GetProperty("targetId").GetInt32().Should().Be(19);
            if (tool == "set_next_statement")
            {
                reply.Project.Should().Be("Target");
                reply.Document.Should().Be("Callee");
                var targets = capture.Snapshot(id).Last(entry => entry.Kind == ConversationEntryKind.Request && entry.Method == "gotoTargets");
                using var targetFrame = JsonDocument.Parse(capture.Body(id, targets.Sequence)!.Head);
                var target = targetFrame.RootElement.GetProperty("arguments");
                target.GetProperty("source").GetProperty("path").GetString().Should().Be(document.AbsolutePath);
                target.GetProperty("line").GetInt32().Should().Be(19);
            }
        }
        finally
        {
            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            Directory.Delete(directory, true);
        }
    }
}
