using Avalonia.Threading;
using HexIDE.Automation.Pipe;

namespace HexIDE.Automation;

/// <summary>
/// Tools → Stop Automation (#6942): the keyboard's route to the Stop that the status bar's automation section offers on
/// right-click, which a keyboard can't reach because the section takes no focus. The entry shows only in a launch that opted
/// in, by <c>--automation</c> or the setting, is enabled only while the pipe listens, and runs the same
/// <see cref="AutomationLaunch.Stop"/>.
/// </summary>
internal sealed class AutomationMenuState : IDisposable
{
    private readonly AutomationLaunch launch;
    private readonly Action changed;

    /// <param name="launch">The launch whose automation the entry stops.</param>
    /// <param name="changed">Called on the UI thread when what the entry shows may have changed.</param>
    internal AutomationMenuState(AutomationLaunch launch, Action changed)
    {
        this.launch = launch;
        this.changed = changed;
        StopCommand = new DelegateCommand(() => launch.Stop("the Tools menu"),
            () => launch.State == AutomationLaunchState.Listening);
        launch.Changed += OnChanged;
    }

    /// <summary>Whether the launch opted in to automation, which is when the entry shows.</summary>
    internal bool IsOptedIn => launch.State != AutomationLaunchState.NotOptedIn;

    /// <summary>Stop, enabled only while the pipe listens.</summary>
    internal DelegateCommand StopCommand { get; }

    // The launch raises Changed on whichever thread made the change: a connection's, or Stop's continuation.
    private void OnChanged()
    {
        if (Dispatcher.UIThread.CheckAccess()) Raise();
        else Dispatcher.UIThread.Post(Raise);
    }

    private void Raise()
    {
        StopCommand.RaiseCanExecutedChanged();
        changed();
    }

    public void Dispose() => launch.Changed -= OnChanged;
}
