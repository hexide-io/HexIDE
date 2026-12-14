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

/// <summary>
/// Starts the host's automation pipe for a launch that opted in with <c>--automation</c> (#6844; design §3). The pipe listens
/// and answers health. A connection goes to the automation add-in while it holds the grant, and is otherwise told the
/// add-in isn't serving. Nothing here hands an add-in anything: the grant does that.
/// </summary>
/// <param name="grants">The grant whose holder the pipe's connections go to.</param>
internal sealed class AutomationLaunch(AutomationGrants grants)
{
    /// <summary>This launch's: the one the IDE starts and the status bar's Stop stops.</summary>
    internal static AutomationLaunch Current { get; } = new(AutomationGrants.Shared);

    private readonly object gate = new();
    private bool stopped;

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

    /// <summary>
    /// Claims the session's pipe and starts listening, or logs why not. A refusal never stops the IDE: it opens as it would
    /// have without <c>--automation</c>, and the log says why automation isn't running. After Stop, nothing starts again
    /// until the next launch.
    /// </summary>
    /// <param name="session">The session named by <c>--session</c>, or <see langword="null"/> for the default one.</param>
    /// <param name="route">What turned automation on; <see cref="AutomationRoute.None"/> is refused.</param>
    internal AutomationHost? Start(string? session, AutomationRoute route)
    {
        if (route == AutomationRoute.None)
            throw new ArgumentOutOfRangeException(nameof(route), "Automation starts only for a launch that opted in.");
        lock (gate)
        {
            if (Host is not null)
                throw new InvalidOperationException("Automation has already started in this launch.");
            if (stopped)
            {
                Log.Warning("Automation didn't start: it was stopped in this launch.");
                return null;
            }

            // The name is checked before it names anything: a pipe, a socket file or a lock.
            var endpoint = AutomationEndpoint.For(session, out var refusal);
            if (endpoint is null)
            {
                Log.Warning("Automation didn't start: {Refusal}", refusal);
                return null;
            }

            Route = route;
            Log.Information("Automation was turned on by {Route} for session '{Session}'.", Describe(route), endpoint.Session);
            Host = AutomationHost.TryStart(endpoint, () => grants.Handler, message => Log.Information("{Automation}", message),
                out _);
            return Host;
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

    internal async ValueTask StopAsync()
    {
        AutomationHost? host;
        lock (gate)
        {
            stopped = true;
            host = Host;
            Host = null;
        }

        grants.Stop();
        if (host is not null)
            await host.DisposeAsync().ConfigureAwait(false);
    }
}
