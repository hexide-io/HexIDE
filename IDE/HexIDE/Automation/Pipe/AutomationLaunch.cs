using System;
using System.Threading.Tasks;
using Serilog;

namespace HexIDE.Automation.Pipe;

/// <summary>What turned automation on for a launch (#6844; Jen, q-3658-optin: both, the setting off by default).</summary>
[Flags]
internal enum AutomationRoute
{
    /// <summary>Neither: the launch didn't opt in, and nothing listens.</summary>
    None = 0,

    /// <summary><c>--automation</c>, for this launch.</summary>
    CommandLine = 1,

    /// <summary>The setting "Start automation when HexIDE starts", read once at startup.</summary>
    Setting = 2,
}

/// <summary>Where this launch's automation stands, as the status bar shows it (#6844).</summary>
internal enum AutomationLaunchState
{
    /// <summary>The launch didn't opt in, by <c>--automation</c> or the setting. The status bar shows nothing.</summary>
    NotOptedIn,

    /// <summary>The pipe is listening for the session.</summary>
    Listening,

    /// <summary>Another process already serves the session, so this launch left it alone.</summary>
    Taken,

    /// <summary>It didn't start for another reason, which the log gives: a session name outside the grammar, say.</summary>
    NotStarted,

    /// <summary>Stop was used. Nothing starts again until the next launch.</summary>
    Stopped,
}

/// <summary>
/// Starts the host's automation pipe for a launch that opted in with <c>--automation</c> (#6844; design §3). The pipe listens
/// and answers health. A connection goes to the automation add-in while it holds the grant, and is otherwise told the
/// add-in isn't serving. Nothing here hands an add-in anything: the grant does that.
/// </summary>
/// <param name="grants">The grant whose holder the pipe's connections go to.</param>
internal sealed class AutomationLaunch
{
    private readonly AutomationGrants grants;
    private readonly object gate = new();
    private int servedBeforeStop;

    internal AutomationLaunch(AutomationGrants grants)
    {
        this.grants = grants;
        grants.Changed += RaiseChanged;
    }

    /// <summary>This launch's: the one the IDE starts and the status bar's Stop stops.</summary>
    internal static AutomationLaunch Current { get; } = new(AutomationGrants.Shared);

    /// <summary>The grant whose holder the pipe's connections go to.</summary>
    internal AutomationGrants Grants => grants;

    /// <summary>What turned automation on, once <see cref="Start"/> has run; <see cref="AutomationRoute.None"/> before.</summary>
    internal AutomationRoute Route { get; private set; }

    /// <summary>
    /// The route a launch takes: <paramref name="flag"/> is <c>--automation</c>, and <paramref name="setting"/> the setting's
    /// value as read once at startup. Either alone turns automation on.
    /// </summary>
    internal static AutomationRoute RouteFor(bool flag, bool setting) =>
        (flag ? AutomationRoute.CommandLine : AutomationRoute.None) | (setting ? AutomationRoute.Setting : AutomationRoute.None);

    /// <summary>The running host, or <see langword="null"/>: not started, refused, or stopped.</summary>
    internal AutomationHost? Host { get; private set; }

    /// <summary>Where this launch's automation stands.</summary>
    internal AutomationLaunchState State { get; private set; }

    /// <summary>The session the launch asked for, as <c>--session</c> named it, or the default one; null until it asks.</summary>
    internal string? Session { get; private set; }

    /// <summary>Whether the pipe is listening and the automation add-in holds the grant.</summary>
    internal bool IsServing => State == AutomationLaunchState.Listening && grants.IsServing;

    /// <summary>How many connections have been handed to the add-in in this launch, Stop included.</summary>
    internal int ConnectionsServed => Host?.ConnectionsServed ?? servedBeforeStop;

    /// <summary>Raised, on whichever thread made the change, when anything the status bar shows changes.</summary>
    internal event Action? Changed;

    /// <summary>
    /// Claims the session's pipe and starts listening, or logs why not. A refusal never stops the IDE: it opens as it would
    /// have without <c>--automation</c>, and the log and status bar say why automation isn't running. After Stop, nothing
    /// starts again until the next launch.
    /// </summary>
    /// <param name="session">The session named by <c>--session</c>, or <see langword="null"/> for the default one.</param>
    /// <param name="route">What turned automation on; <see cref="AutomationRoute.None"/> is refused.</param>
    internal AutomationHost? Start(string? session, AutomationRoute route)
    {
        if (route == AutomationRoute.None)
            throw new ArgumentOutOfRangeException(nameof(route), "Automation starts only for a launch that opted in.");
        try
        {
            lock (gate)
            {
                if (Host is not null)
                    throw new InvalidOperationException("Automation has already started in this launch.");
                if (State == AutomationLaunchState.Stopped)
                {
                    Log.Warning("Automation didn't start: it was stopped in this launch.");
                    return null;
                }

                Session = string.IsNullOrEmpty(session) ? AutomationEndpoint.DefaultSession : session;

                // The name is checked before it names anything: a pipe, a socket file or a lock.
                var endpoint = AutomationEndpoint.For(session, out var refusal);
                if (endpoint is null)
                {
                    Log.Warning("Automation didn't start: {Refusal}", refusal);
                    State = AutomationLaunchState.NotStarted;
                    return null;
                }

                Route = route;
                Log.Information("Automation was turned on by {Route} for session '{Session}'.", Describe(route), endpoint.Session);
                var host = AutomationHost.TryStart(endpoint, () => grants.Handler,
                    message => Log.Information("{Automation}", message), out var startRefusal);
                if (host is null)
                {
                    State = AutomationHost.IsTaken(endpoint, startRefusal)
                        ? AutomationLaunchState.Taken : AutomationLaunchState.NotStarted;
                    return null;
                }

                host.Served += RaiseChanged;
                Host = host;
                State = AutomationLaunchState.Listening;
                return host;
            }
        }
        finally
        {
            RaiseChanged();
        }
    }

    /// <summary>
    /// Stop: ends the automation grant, which closes the connections its holder was serving, then closes the listener and
    /// every connection it handed over. Automation stays off until the next launch.
    /// </summary>
    /// <summary>The route as the log names it.</summary>
    internal static string Describe(AutomationRoute route) => route switch
    {
        AutomationRoute.CommandLine => "--automation",
        AutomationRoute.Setting => "the setting 'Start automation when HexIDE starts'",
        AutomationRoute.CommandLine | AutomationRoute.Setting => "--automation and the setting 'Start automation when HexIDE starts'",
        _ => "nothing",
    };

    /// <summary>
    /// Stop, as a person asks for it: from the status bar's menu or from Tools → Stop Automation (#6942). Logs where it came
    /// from, then runs <see cref="StopAsync"/> without waiting, and logs a failure.
    /// </summary>
    /// <param name="from">Where Stop was asked for, as the log names it: "the status bar", say.</param>
    internal void Stop(string from)
    {
        Log.Information("Automation for session '{Session}' stopped from {From:l}.", Session, from);
        _ = StopAsync().AsTask().ContinueWith(
            task => Log.Error(task.Exception, "Automation's Stop failed"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    internal async ValueTask StopAsync()
    {
        AutomationHost? host;
        lock (gate)
        {
            host = Host;
            Host = null;
            if (host is not null)
            {
                servedBeforeStop = host.ConnectionsServed;
                host.Served -= RaiseChanged;
            }

            // A launch that never listened has nothing to stop, and says what it said before.
            if (State is AutomationLaunchState.Listening or AutomationLaunchState.NotOptedIn)
                State = AutomationLaunchState.Stopped;
        }

        grants.Stop();
        RaiseChanged();
        if (host is not null)
            await host.DisposeAsync().ConfigureAwait(false);
    }

    private void RaiseChanged() => Changed?.Invoke();
}
