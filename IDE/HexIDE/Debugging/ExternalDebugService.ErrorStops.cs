using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HexIDE.Dap;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Debugging;

/// <summary>A stop on an error, as its debugger tells it (#8922).</summary>
/// <param name="Debugger">The debugger's name, fit to show.</param>
/// <param name="Text">The error's name and message, fit to show, or HexIDE's own sentence when the debugger gave neither.</param>
public sealed record ExternalErrorStop(DapStop Stop, string Debugger, string Text);

public sealed partial class ExternalDebugService
{
    /// <summary>How long a stop on an error waits for the debugger to say more of it, before it's shown with what the stop said.</summary>
    internal TimeSpan ErrorInfoWait { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The error the program is stopped on. Null at any other stop, while the program runs, and until the debugger has said what
    /// the error is or <see cref="ErrorInfoWait"/> is over.
    /// </summary>
    public ExternalErrorStop? Error { get; private set; }

    /// <summary>The program has stopped on an error, and <see cref="Error"/> says which.</summary>
    public event Action<ExternalErrorStop>? ErrorStopped;

    // An invalidated inspection and a refused resume give the same stop a new identity, at the same place.
    private static bool IsSamePlace(DapStop? stop, DapStop other) =>
        stop is not null && stop.SessionId == other.SessionId && stop.NavigationGeneration == other.NavigationGeneration;

    /// <summary>Lets go of the error once the program has gone on from it.</summary>
    private void ForgetPassedError()
    {
        if (Error is { } error && !IsSamePlace(Stop, error.Stop)) Error = null;
    }

    /// <summary>The session's debugger, fit to show. An add-in's launch by its own name and its add-in's, as the Run menu has it, so
    /// no title passes for something else.</summary>
    private string DebuggerName(ILocalizationService strings) => CodeTrust.Shown(
        startedBy is { } launch ? RunnerQuestion.NameOf(launch, strings) : Connection?.DisplayName ?? "", 120);

    // The latest inspection of a stop. An invalidated one is followed by another.
    private Task inspecting = Task.CompletedTask;

    private async Task ReportErrorAsync(DapSession current, DapStop stop)
    {
        JsonElement? info = null;
        using (var limit = new CancellationTokenSource(ErrorInfoWait))
        {
            while (info is null && current.Supports("supportsExceptionInfoRequest"))
                try
                {
                    var thread = stop.ThreadId ?? (await current.ThreadsAsync(stop, limit.Token)).Body!.Value
                        .GetProperty("threads")[0].GetProperty("id").GetInt32();
                    info = (await current.ExceptionInfoAsync(stop, thread, limit.Token)).Body;
                    break;
                }
                catch (Exception exception)
                {
                    // Invalidated meanwhile, as when symbols load late: the program hasn't moved, so it's asked again.
                    if (!limit.IsCancellationRequested && current.Snapshot.Stop is { } now && now != stop && IsSamePlace(now, stop))
                    {
                        stop = now;
                        continue;
                    }
                    // Late, refused, or asked of a stop that's gone: what the stop itself said will do.
                    Serilog.Log.Debug(exception, "The debug adapter gave no information on the error it stopped on");
                    break;
                }
            // The error's line comes with the call stack, the one asked last.
            try
            {
                for (Task? seen = null; seen != inspecting; await seen.WaitAsync(limit.Token))
                {
                    while (current.Snapshot.Stop is { } now && now != Stop && IsSamePlace(now, stop)) await Task.Delay(10, limit.Token);
                    seen = inspecting;
                }
            }
            catch (OperationCanceledException) { }
        }
        // The session can be past this stop before the UI thread has come to the message that says so.
        if (session != current || stopping is not null || resumePending || !IsSamePlace(Stop, stop) || !IsSamePlace(current.Snapshot.Stop, stop))
            return;
        var strings = localization ?? new LocalizationService();
        Error = new(Stop!, DebuggerName(strings), DebuggerErrorText.Of(stop, info) ?? strings.GetString("Str.Debug.External.ErrorUnnamed"));
        ErrorStopped?.Invoke(Error);
        Changed?.Invoke();
    }
}
