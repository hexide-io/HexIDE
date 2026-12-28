using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using HexIDE.Dap;
using HexIDE.Localization;

namespace HexIDE.Debugging;

public sealed partial class ExternalDebugService
{
    // The launch the current session was started by; null for a launch file's.
    private ContributedDebugLaunch? startedBy;
    // Its launch was taken out before its adapter was started, so the start failed rather than ended.
    private bool startRefused;

    /// <summary>
    /// As <see cref="StartAsync(Func{CancellationToken, Task{DapLaunchConfiguration}})"/>, for a launch an add-in contributed,
    /// whose session ends if the launch is taken out.
    /// </summary>
    /// <param name="stopsAtStart">Whether the configuration asks the adapter to stop the program where its code begins (#8927).</param>
    internal Task StartAsync(ContributedDebugLaunch launch, Func<CancellationToken, Task<DapLaunchConfiguration>> configure,
        bool stopsAtStart = false) =>
        StartAsync(configure, abandonOnEnd: true, launch, stopsAtStart);

    /// <summary>
    /// Ends the session this launch started, as End does, and says why (#3198). One with no adapter yet is refused, as a start
    /// is whose add-in lost its trust while it made the configuration. Any other session goes on.
    /// </summary>
    internal void EndIfStartedBy(ContributedDebugLaunch launch)
    {
        // An add-in can take its own launch out on any thread.
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => EndIfStartedBy(launch));
            return;
        }
        if (!IsActive || stopping is not null || !ReferenceEquals(startedBy, launch)) return;
        startRefused = session is null;
        try
        {
            Failed?.Invoke(startRefused ? RefusalOf(launch) : Message("Str.Debug.External.LaunchWithdrawn", launch));
        }
        finally
        {
            _ = StopAsync();
        }
    }

    /// <summary>What a start of this launch says when it's refused.</summary>
    internal string RefusalOf(ContributedDebugLaunch launch) => Message("Str.Addins.DebugLaunchRefused", launch);

    private string Message(string key, ContributedDebugLaunch launch) =>
        string.Format((localization ?? new LocalizationService()).GetString(key), launch.Origin);
}
