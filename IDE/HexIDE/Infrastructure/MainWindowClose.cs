using System;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.Projects;
using Serilog;

namespace HexIDE.Infrastructure;

internal static class MainWindowClose
{
    internal static bool EndProjectIfRunning(IProjectRunnerService runner, bool leaveExternalSessionRunning)
    {
        if (runner.CanEndProject && !leaveExternalSessionRunning)
        {
            runner.EndProject();
            return true;
        }

        return false;
    }

    internal static async Task ConfirmThenCloseAsync(IProjectRunnerService runner, IProjectService projects,
        Func<bool> externalSessionActive, Func<Task> stopExternalDebugger, bool forceCloseWithoutPrompt, Action closeWindow)
    {
        try
        {
            EndProjectIfRunning(runner, externalSessionActive());
            // Raises the save-changes prompt for anything dirty, saves what the user ticks,
            // and throws OperationCanceledException if they choose Cancel.
            if (!forceCloseWithoutPrompt) await projects.UnloadAllProjects(closingIde: true);
            await stopExternalDebugger();
        }
        catch (OperationCanceledException)
        {
            return; // user cancelled — stay open
        }
        catch (Exception ex)
        {
            // A save failed. Staying open keeps the work recoverable; closing would not.
            Log.Error(ex, "Save-on-exit failed — leaving the window open");
            return;
        }

        closeWindow();
    }
}
