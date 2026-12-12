using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using HexIDE.Infrastructure;

namespace HexIDE.Desktop.Server;

internal static class IdeShutdown
{
    public static (bool ProjectStopped, int DialogsClosed, bool ExternalSessionLeftRunning) Prepare(IdeContext ctx, bool force)
    {
        Static.ForceCloseWithoutPrompt = force;

        // force=false follows the user's close: a run the IDE hosts ends at once, before the save prompt.
        // An external session waits for the close to go ahead, so cancelling the prompt keeps it running.
        //
        // A running program owns windows the main window does not: its running form, and any MsgBox
        // or InputBox layered over that. Under ShutdownMode.OnLastWindowClose those keep the app
        // alive after the main window goes, and the symptom lands on whoever builds next —
        // "file is locked by HexIDE.Desktop" — which looks nothing like a shutdown problem.
        var externalSessionLeftRunning = !force && ctx.RootViewModel?.ExternalDebugger?.IsActive == true;
        var stopped = MainWindowClose.EndProjectIfRunning(ctx.ProjectRunnerService, externalSessionLeftRunning);

        var lifetime = Avalonia.Application.Current!.ApplicationLifetime as
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
        var mainWindow = lifetime?.MainWindow;

        // Whatever survived that — a dialog whose owner is gone, an IDE modal, a runtime error box.
        // Close children before parents: closing an owner does not close what it owns, and a dialog
        // outliving its owner is exactly the window that keeps the process up.
        var closed = 0;
        if (force && lifetime is not null)
        {
            foreach (var w in lifetime.Windows.Reverse().ToList())
            {
                if (w == mainWindow || !w.IsVisible || MainViewViewModel.DockFactory.IsToolHostWindow(w))
                    continue;
                w.Close();
                closed++;
            }
        }
        return (stopped, closed, externalSessionLeftRunning);
    }

    public static void CloseMainWindow()
    {
        var lifetime = Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        lifetime?.MainWindow?.Close();
    }
}
