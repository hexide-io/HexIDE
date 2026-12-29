using HexIDE.Infrastructure;

namespace HexIDE.Tests.Infrastructure;

public class MainWindowCloseTests
{
    private readonly IProjectRunnerService runner = Substitute.For<IProjectRunnerService>();
    private readonly IProjectService projects = Substitute.For<IProjectService>();
    private readonly Func<Task> stopExternalDebugger = Substitute.For<Func<Task>>();
    private readonly Action closeWindow = Substitute.For<Action>();

    // VB6 SP6 ended the run before the prompt and kept it ended on Cancel.
    // See the measurements in https://github.com/hexide-io/HexIDE/pull/6833.
    [Fact]
    public async Task Interpreter_run_ends_before_the_save_prompt()
    {
        runner.CanEndProject.Returns(true);

        await CloseAsync();

        Received.InOrder(() =>
        {
            runner.EndProject();
            _ = projects.UnloadAllProjects(closingIde: true);
            closeWindow();
        });
    }

    [Fact]
    public async Task Cancelling_the_prompt_leaves_the_ide_open_with_the_interpreter_run_ended()
    {
        runner.CanEndProject.Returns(true);
        CancelSavePrompt();

        await CloseAsync();

        runner.Received(1).EndProject();
        closeWindow.DidNotReceive().Invoke();
    }

    [Fact]
    public async Task With_nothing_running_there_is_no_project_to_end()
    {
        await CloseAsync();

        runner.DidNotReceive().EndProject();
        closeWindow.Received(1).Invoke();
    }

    [Fact]
    public async Task Forced_close_ends_the_interpreter_run_and_skips_the_save_prompt()
    {
        runner.CanEndProject.Returns(true);

        await CloseAsync(forceCloseWithoutPrompt: true);

        await projects.DidNotReceive().UnloadAllProjects(Arg.Any<bool>());
        Received.InOrder(() =>
        {
            runner.EndProject();
            closeWindow();
        });
    }

    [Fact]
    public async Task Cancelling_the_prompt_keeps_an_external_session_running()
    {
        runner.CanEndProject.Returns(true);
        CancelSavePrompt();

        await CloseAsync(externalSessionActive: true);

        runner.DidNotReceive().EndProject();
        await stopExternalDebugger.DidNotReceive().Invoke();
        closeWindow.DidNotReceive().Invoke();
    }

    [Fact]
    public async Task Confirming_the_prompt_stops_an_external_session_then_closes_the_ide()
    {
        runner.CanEndProject.Returns(true);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        projects.UnloadAllProjects(closingIde: true).Returns(answer.Task);

        var closing = CloseAsync(externalSessionActive: true);
        await stopExternalDebugger.DidNotReceive().Invoke();
        answer.SetResult();
        await closing;

        runner.DidNotReceive().EndProject();
        Received.InOrder(() =>
        {
            _ = projects.UnloadAllProjects(closingIde: true);
            _ = stopExternalDebugger();
            closeWindow();
        });
    }

    private Task CloseAsync(bool externalSessionActive = false, bool forceCloseWithoutPrompt = false) =>
        MainWindowClose.ConfirmThenCloseAsync(runner, projects, () => externalSessionActive, stopExternalDebugger,
            forceCloseWithoutPrompt, closeWindow);

    private void CancelSavePrompt() => projects.UnloadAllProjects(closingIde: true).Returns(Task.FromCanceled(new CancellationToken(true)));
}
