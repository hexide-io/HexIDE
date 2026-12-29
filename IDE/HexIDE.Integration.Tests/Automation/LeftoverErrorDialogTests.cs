using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.Desktop.Server;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// stop_project ended a program that had halted at a run-time error, and left its error dialog open over the IDE. The next
/// run then started behind it, where a person couldn't have pressed F5 (hexide-io/HexIDE#8490).
/// </summary>
public sealed class LeftoverErrorDialogTests : IAsyncDisposable
{
    private readonly Func<(IReadOnlyList<Window>, Window?)> saved = OpenDialogNote.Windows;
    private readonly Window ide = new() { Title = "IDE", Width = 400, Height = 300 };
    private readonly List<Window> windows = [];
    private readonly List<string> happened = [];
    private readonly IProjectRunnerService runner = Substitute.For<IProjectRunnerService>();
    private readonly RealComposition owned = new();
    private readonly IdeContext context;
    private readonly HexIdeTools tools;

    public LeftoverErrorDialogTests()
    {
        ide.Show();
        windows.Add(ide);
        OpenDialogNote.Windows = () => (windows.Where(window => window.IsVisible).ToList(), ide);
        runner.When(r => r.EndProject()).Do(_ => { Running(false); happened.Add("ended"); });
        runner.CanRunStartupProject.Returns(true);
        runner.GetStartupRunners().Returns((new ProjectDefinition(VBProjectType.EXE, "P"),
            new[] { ("In the IDE", (HexIDE.Debugging.ContributedDebugLaunch?)null) }, false));
        runner.When(r => r.StepIntoProject()).Do(_ => happened.Add("started"));
        runner.When(r => r.RunStartupProject()).Do(_ => happened.Add("started"));
        context = new IdeContext(Substitute.For<IProjectManager>(), Substitute.For<IDocumentDockService>(), Substitute.For<ILspClient>(),
            Substitute.For<IEditorService>(), runner, Substitute.For<IProjectService>(), new EventBus(), null!, null!, Substitute.For<IDebugController>(), owned.Composition.Root, null!, null!, null!,
            null!, null!, null!, Substitute.For<ILocalizationService>(), null!);
        tools = new HexIdeTools(context);
    }

    public async ValueTask DisposeAsync()
    {
        OpenDialogNote.Windows = saved;
        foreach (var window in Enumerable.Reverse(windows)) window.Close();
        context.Dispose();
        await owned.DisposeAsync();
    }

    private void Running(bool running)
    {
        runner.IsRunning.Returns(running);
        runner.CanEndProject.Returns(running);
    }

    // Shown as the window manager shows it, and answered on whoever waits for it, as MainViewViewModel does.
    private DialogWindow Box(bool halted)
    {
        var dialog = new RuntimeErrorViewModel("Run-time error '11': Division by zero", canDebug: halted);
        var box = new DialogWindow { Title = "HexIDE", Content = dialog, DataContext = dialog };
        windows.Add(box);
        _ = Answered();
        return box;

        async Task Answered()
        {
            happened.Add(await box.ShowDialog<bool>(ide) ? "answered End" : "answered something else");
            if (runner.CanEndProject) runner.EndProject();
        }
    }

    [AvaloniaFact]
    public async Task Stop_closes_the_error_dialog_of_the_run_it_ends()
    {
        Running(true);
        var box = Box(halted: true);

        var reply = await tools.StopProjectAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().BeTrue();
        reply.Note.Should().StartWith("Stopped; the IDE is back in design mode.").And.Contain("run-time error dialog").And.Contain("closed");
        box.IsVisible.Should().BeFalse();
        happened.Should().Equal("ended", "answered End");
    }

    // The answer reaches whoever showed the dialog a moment later, and ends a run that's live then.
    [AvaloniaFact]
    public async Task A_run_started_straight_after_the_reply_isnt_ended_by_it()
    {
        Running(true);
        Box(halted: true);

        await tools.StopProjectAsync(TestContext.Current.CancellationToken);
        Running(true);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        happened.Should().Equal("ended", "answered End");
    }

    [AvaloniaFact]
    public async Task Stop_closes_one_that_a_run_left_when_it_ended_by_itself()
    {
        Running(false);
        var box = Box(halted: false);

        var reply = await tools.StopProjectAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().BeTrue();
        reply.Note.Should().Contain("ended already").And.Contain("closed");
        box.IsVisible.Should().BeFalse();
        happened.Should().Equal("answered End");
        (await tools.StopProjectAsync(TestContext.Current.CancellationToken)).Error.Should().StartWith("No project is currently running");
    }

    [AvaloniaFact]
    public async Task Stop_leaves_another_dialog_open()
    {
        Running(true);
        var other = new Window { Title = "Options" };
        windows.Add(other);
        _ = other.ShowDialog(ide);

        var reply = await tools.StopProjectAsync(TestContext.Current.CancellationToken);

        reply.Note.Should().StartWith("Stopped; the IDE is back in design mode.").And.NotContain("closed");
        other.IsVisible.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData("run_project")]
    [InlineData("step_into")]
    public async Task Nothing_starts_behind_a_dialog(string tool)
    {
        Running(false);
        runner.CanStepIntoProject.Returns(true);
        Box(halted: false);

        var reply = tool == "run_project" ? await tools.RunProjectAsync(TestContext.Current.CancellationToken)
            : await tools.StepIntoAsync(TestContext.Current.CancellationToken);

        reply.Success.Should().BeFalse();
        reply.Error.Should().Contain("run-time error dialog").And.Contain("Nothing was started").And.Contain("stop_project closes it");
        happened.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Another_dialog_in_the_way_is_named_with_how_to_answer_it()
    {
        Running(false);
        var other = new Window { Title = "Add Procedure" };
        windows.Add(other);
        _ = other.ShowDialog(ide);

        var reply = await tools.RunProjectAsync(TestContext.Current.CancellationToken);

        reply.Error.Should().Contain("'Add Procedure'").And.Contain("interact answers it").And.NotContain("stop_project");
    }
}
