using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Running;

/// <summary>
/// <c>Debug.Print</c> reaches the Immediate window when the run engine registers after the window exists, which is the
/// order the IDE starts in (#5945). The main view is built, and subscribes the Immediate window, before
/// <c>DesktopStartupHook</c> registers the Basic provider and its run engine (<c>DesktopStartup.cs</c>). Registering
/// replaced <see cref="RunningProgram.Current"/>, so a window subscribed to <c>Current.Written</c> stayed on the empty
/// program, and every run's output was lost to it.
/// </summary>
/// <remarks>
/// No test saw it, because none began where the IDE begins. <c>TestApp</c> installs an interpreter's program as it starts,
/// and every interpreter program relays the same static console, so a window built over that one heard every run. This
/// test installs the empty program the IDE starts with (<c>IRunningProgram.cs</c>), and the order the IDE builds things in.
/// </remarks>
public class ImmediateFollowsRunEngineTests
{
    [AvaloniaFact]
    public async Task A_run_prints_to_the_Immediate_window_when_the_engine_registered_after_it()
    {
        var composition = new DISetup();
        var programBefore = RunningProgram.Current;
        var writtenHandlersBefore = RunningProgram.WrittenHandlers;
        IDisposable? engine = null;
        try
        {
            // As the IDE starts: no run engine yet, so the empty program...
            RunningProgram.Current = new EmptyRunningProgram();
            // ...then the main view, with its Immediate window...
            var root = composition.Root;
            // ...then the provider's interpreter, through the host an add-in is given, as DesktopStartupHook registers it.
            var host = new HexIDE.Addins.AddinOwnedHost(composition.HexIdeHost, null!, HexIDE.Desktop.BasicProviderComposition.Origin);
            engine = host.RegisterRunEngine(services => new HexIDE.Runtime.Running.InterpreterRunEngine(services));
            // ...then a run that prints.
            var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
            var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
            module.UpdateCode("Sub Main()\r\n    Debug.Print \"from-main\"\r\nEnd Sub\r\n");
            project.AddModule(module);
            composition.ProjectManager.AddProject(project);
            composition.ProjectManager.StartupProject = project;

            composition.ProjectRunnerService.StartDefaultProject();

            var clock = Stopwatch.StartNew();
            while (!root.Immediate.Document.Text.Contains("from-main", StringComparison.Ordinal) && clock.Elapsed < TimeSpan.FromSeconds(10))
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }
            root.Immediate.Document.Text.Should().Contain("from-main");
        }
        finally
        {
            if (composition.ProjectRunnerService.CanEndProject)
                composition.ProjectRunnerService.EndProject();
            engine?.Dispose();
            RunningProgram.Current = programBefore;
            RunningProgram.WrittenHandlers = writtenHandlersBefore;
            await composition.LspClient.DisposeAsync();
        }
    }
}
