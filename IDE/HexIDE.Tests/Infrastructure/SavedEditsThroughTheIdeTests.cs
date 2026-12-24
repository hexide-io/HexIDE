using System.Text.Json;
using Avalonia.Headless.XUnit;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.DebugAdapter;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// Edit and Continue through an external session whose launch says <c>appliesSavedEditsOnResume</c>, as the IDE composes it
/// (#7616): text typed into a code window at the stop lands without the reset prompt, the step saves it before the adapter
/// reads it, Immediate says so, and a step the gate holds is reported by the automation tool as held, at once.
/// </summary>
public class SavedEditsThroughTheIdeTests : CompositionTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(string Directory, string Project, string Launch)> WriteAsync()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-7616-ide-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var project = Path.Combine(directory, "Probe.vbp");
        await File.WriteAllTextAsync(project, "Type=Exe\r\nModule=Module1; Module1.bas\r\nName=\"Probe\"\r\n", Token);
        await File.WriteAllTextAsync(Path.Combine(directory, "Module1.bas"),
            "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\n    Debug.Print 1\r\nEnd Sub\r\n", Token);
        var executable = Path.GetFullPath("../../../dotnet" + (OperatingSystem.IsWindows() ? ".exe" : ""),
            System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory());
        var launch = Path.Combine(directory, "launch.json");
        await File.WriteAllTextAsync(launch, JsonSerializer.Serialize(new
        {
            executable, arguments = new[] { typeof(Dap.TestAdapter.Program).Assembly.Location, "saved-edits" },
            adapterId = "fixture", launch = new { }, appliesSavedEditsOnResume = true,
        }), Token);
        return (directory, project, launch);
    }

    private Forms.ViewModels.CodeEditorViewModel CodeWindow(ModuleDefinition module)
    {
        Composition.EditorService.EditCode(module);
        return Composition.DocumentDockService.OpenDocuments.OfType<Forms.ViewModels.CodeEditorViewModel>()
            .Single(tab => tab.ModuleDefinition == module);
    }

    [AvaloniaFact]
    public async Task Text_typed_at_the_stop_lands_without_the_prompt_and_the_step_saves_it_before_the_adapter_reads_it()
    {
        var composition = Composition;
        var root = composition.Root;
        var external = composition.ExternalDebugger;
        var (directory, projectFile, launch) = await WriteAsync();
        Task? run = null;
        try
        {
            await composition.ProjectService.OpenProject(projectFile);
            var module = composition.ProjectManager.LoadedProjects.Single().Modules.Single();
            var code = CodeWindow(module);
            code.TakesEditsAtCurrentStop.Should().BeFalse("nothing is running");

            run = external.StartUnaskedAsync(launch);
            await ExternalDebugServiceTests.WaitFor(external, () => external.CanEvaluate);
            code.TakesEditsAtCurrentStop.Should().BeTrue("the launch applies saved edits and the program is stopped");
            var line = code.Document.Text.IndexOf("Debug.Print 1", StringComparison.Ordinal) + "Debug.Print 1".Length;
            code.Document.Insert(line, ", \"typed\"");
            composition.ProjectRunnerService.CodeEditNote(edit: true).Should().Contain(
                "applies the saved sources when it resumes", "get_debug_state and the edit tools tell automation the same");
            var before = external.Stop;

            composition.ProjectRunnerService.StepOverProject();
            await ExternalDebugServiceTests.WaitFor(external, () => external.Stop is { } stop && stop != before && external.CanEvaluate);

            var immediate = root.Immediate.Document.Text;
            immediate.Should().Contain("Saved Module1 before resuming.");
            immediate.Should().Contain("resume next read Module1.bas: ").And.Contain("Debug.Print 1, \"typed\"",
                "what was typed in the code window reached the file before the adapter read it");
            File.ReadAllText(Path.Combine(directory, "Module1.bas")).Should().Contain("Debug.Print 1, \"typed\"");
        }
        finally
        {
            await external.StopAsync();
            if (run is not null) await run.WaitAsync(Patience, CancellationToken.None);
            composition.ProjectManager.UnloadAllProjects();
            // The adapter's working folder, which its process can still hold for a moment after the session ends.
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    [AvaloniaFact]
    public async Task A_step_the_gate_holds_is_reported_by_the_tool_as_held_without_waiting_out_its_wait()
    {
        var composition = Composition;
        var external = composition.ExternalDebugger;
        var (directory, projectFile, launch) = await WriteAsync();
        Task? run = null;
        using var context = new IdeContext(composition.ProjectManager, composition.DocumentDockService,
            Substitute.For<ILspClient>(), null!, composition.ProjectRunnerService, null!, null!, null!, null!,
            composition.DebugController, composition.Root, null!, null!, null!, null!, composition.Capture,
            null!, composition.LocalizationService, null!);
        var tools = new HexIdeTools(context);
        try
        {
            await composition.ProjectService.OpenProject(projectFile);
            var project = composition.ProjectManager.LoadedProjects.Single();
            run = external.StartUnaskedAsync(launch);
            await ExternalDebugServiceTests.WaitFor(external, () => external.CanEvaluate);
            // A module added at the stop, with no file yet: its save would need the picker, which a resume never opens.
            var scratch = new ModuleDefinition(project, "Scratch", ModuleKind.StandardModule);
            project.AddModule(scratch);
            var code = CodeWindow(scratch);
            code.Document.Insert(code.Document.TextLength, "Sub S()\r\nEnd Sub\r\n");
            var stop = external.Stop;
            var started = System.Diagnostics.Stopwatch.StartNew();

            var reply = await tools.StepOverAsync(Token);

            reply.Success.Should().BeFalse();
            reply.Error.Should().Be("Not resumed: Scratch wasn't saved. Save it, then resume.");
            reply.Note.Should().Contain("nothing was sent");
            // The tool waits 2 s for a step's stop. A held step sends nothing and is reported when the gate holds it, which is
            // all in one pass of the UI thread, so well inside that wait.
            started.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1.5), "a held resume is reported, not waited out");
            external.Stop.Should().Be(stop);
            composition.Root.Immediate.Document.Text.Should().Contain("Not resumed: Scratch wasn't saved.");
        }
        finally
        {
            await external.StopAsync();
            if (run is not null) await run.WaitAsync(Patience, CancellationToken.None);
            composition.ProjectManager.UnloadAllProjects();
            // The adapter's working folder, which its process can still hold for a moment after the session ends.
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
