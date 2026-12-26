using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Interpreter;
using HexIDE.Tools;

namespace HexIDE.Tests.Debugging;

/// <summary>
/// A value changed in the Immediate window at a break shows in Locals and Watches at once, as in VB6 (#8440). Over the interpreter
/// itself, so what they show is what the paused program holds.
/// </summary>
public class ImmediateAssignmentTests
{
    [AvaloniaFact]
    public async Task A_value_changed_in_the_Immediate_window_shows_in_Locals_and_Watches()
    {
        var debugger = new DebugController();
        var program = new BasicInterpreter(Substitute.For<IBasicStandardLibrary>(), new ModuleExecutionContext(), new ExecutionEnvironment(),
            "Go\nSub Go()\nDim total As Long\ntotal = 1\nDebug.Print total\nEnd Sub\n", "Module1") { DebugController = debugger };
        var watched = new WatchService();
        watched.Add(new WatchExpression("total + 1", WatchType.Expression, "Module1.Go"));
        var locals = new LocalsToolViewModel(Substitute.For<ILocalizationService>(), debugger);
        var watches = new WatchesToolViewModel(Substitute.For<ILocalizationService>(), watched, debugger, Substitute.For<IWindowManager>());
        debugger.SetBreakpoints("Module1", [5]);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        debugger.Stopped += _ => stopped.TrySetResult();
        var run = program.Execute();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        try
        {
            await Shows("1", "2");

            await debugger.EvaluateAsync("total = 50");
            await Shows("50", "51");
        }
        finally
        {
            debugger.Stop();
            try { await run; } catch (Exception) { /* ended at the break */ }
        }

        async Task Shows(string local, string watch)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (Watched() != watch && DateTime.UtcNow < deadline)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            Watched().Should().Be(watch);
            locals.Roots.Single(node => node.Expression == "total").Value.Trim().Should().Be(local);
        }

        string Watched() => watches.Rows.Single().Value.Trim();
    }
}
