using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace HexIDE.Automation.Pipe;

/// <summary>
/// The IDE's end of the automation pipe (#6843; design: openspec/changes/2026-12-12-automation-as-an-addin, §2). The host,
/// not the add-in, owns the listener and every connection it hands over. So the controls hold whatever the add-in does:
/// the exclusive claim on the session's name, the health answer, the refusal of the IDE's own process and of other users,
/// and <see cref="DisposeAsync"/>, which is Stop.
/// <para>
/// Each connection is checked and its preamble read apart from the accept loop. A client that stops halfway through the
/// preamble stalls only its own connection, and is closed after <see cref="AutomationPreamble.Timeout"/>. Log lines name
/// the session, never the pipe or socket path, because logs go into diagnostic exports.
/// </para>
/// </summary>
internal sealed class AutomationHost : IAsyncDisposable
{
    private readonly IAutomationListener listener;
    private readonly AutomationEndpoint endpoint;
    private readonly Func<IAutomationConnectionHandler?> handler;
    private readonly Action<string> log;
    private readonly int ownProcessId;
    private readonly uint? ownUserId;
    private readonly CancellationTokenSource stop = new();
    private readonly ConcurrentDictionary<Stream, Task> connections = new();
    // Held while a connection is handed over and while Stop takes the list to close, so no connection falls between (#7287).
    private readonly Lock handover = new();
    private bool stopping;
    private readonly Task accepting;
    private int served;
    private int disposed;

    private AutomationHost(IAutomationListener listener, AutomationEndpoint endpoint, Func<IAutomationConnectionHandler?> handler,
        Action<string> log, int ownProcessId, uint? ownUserId)
    {
        this.listener = listener;
        this.endpoint = endpoint;
        this.handler = handler;
        this.log = log;
        this.ownProcessId = ownProcessId;
        this.ownUserId = OperatingSystem.IsWindows() ? null : ownUserId ?? UnixPeer.EffectiveUserId();
        accepting = Task.Run(AcceptLoopAsync);
    }

    internal string Session => endpoint.Session;

    /// <summary>How many connections have been handed to the add-in since the host started.</summary>
    internal int ConnectionsServed => Volatile.Read(ref served);

    /// <summary>Raised, on a thread-pool thread, each time a connection is handed to the add-in.</summary>
    internal event Action? Served;

    /// <summary>
    /// Claims the endpoint and starts accepting, or returns <see langword="null"/> with <paramref name="refusal"/> saying
    /// why, in words for the log and status bar.
    /// </summary>
    /// <param name="handler">The granted add-in's handler, read at each connection; <see langword="null"/> while none is
    /// granted.</param>
    /// <param name="ownProcessId">The process whose connections are refused, which is this one except in a test that
    /// connects from inside its own process.</param>
    /// <param name="ownUserId">On Linux and macOS, the only user whose connections are served: this process's effective
    /// user, except in a test that stands in for another user's IDE.</param>
    internal static AutomationHost? TryStart(AutomationEndpoint endpoint, Func<IAutomationConnectionHandler?> handler,
        Action<string> log, out string? refusal, int? ownProcessId = null, uint? ownUserId = null)
    {
        IAutomationListener? listener;
        if (OperatingSystem.IsWindows())
        {
            listener = WindowsAutomationPipe.Claim(endpoint.Address, out var taken);
            refusal = taken ? Taken(endpoint) : null;
        }
        else
        {
            listener = UnixAutomationSocket.Claim(endpoint, out var why);
            refusal = why switch
            {
                UnixAutomationSocket.Refusal.None => null,
                UnixAutomationSocket.Refusal.Taken => Taken(endpoint),
                UnixAutomationSocket.Refusal.DirectoryNotPrivate =>
                    $"Automation for session '{endpoint.Session}' didn't start: its socket directory isn't private to this user " +
                    "(it must be a directory owned by the user, with mode 0700).",
                UnixAutomationSocket.Refusal.LockingDisabled =>
                    $"Automation for session '{endpoint.Session}' didn't start: .NET's file locking is turned off " +
                    "(System.IO.DisableFileLocking), so the session couldn't be claimed safely.",
                _ => $"Automation for session '{endpoint.Session}' didn't start: something other than this user's socket " +
                     "is at the session's socket path, or beside it.",
            };
        }

        if (listener is null)
        {
            log(refusal!);
            return null;
        }

        log($"Automation is listening for session '{endpoint.Session}'.");
        return new AutomationHost(listener, endpoint, handler, log, ownProcessId ?? Environment.ProcessId, ownUserId);
    }

    /// <summary>Whether <paramref name="refusal"/>, from <see cref="TryStart"/>, says another process serves the session.</summary>
    internal static bool IsTaken(AutomationEndpoint endpoint, string? refusal) =>
        string.Equals(refusal, Taken(endpoint), StringComparison.Ordinal);

    private static string Taken(AutomationEndpoint endpoint) =>
        $"Automation for session '{endpoint.Session}' didn't start: another process already serves that session.";

    private async Task AcceptLoopAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            AutomationConnection connection;
            try
            {
                connection = await listener.AcceptAsync(stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (ObjectDisposedException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log($"Automation for session '{endpoint.Session}' stopped accepting: {ex.GetType().Name}: {ex.Message}");
                return;
            }

            // The connection is listed before its work can reply, and under the lock Stop takes. Started first and listed second,
            // one served in between was missed by Stop's close (#7287). Accepted after Stop took the list, it is closed here.
            bool refused;
            lock (handover)
            {
                refused = stopping;
                if (!refused)
                {
                    var work = Task.Run(() => ServeAsync(connection));
                    connections[connection.Stream] = work;
                    _ = work.ContinueWith(_ => connections.TryRemove(connection.Stream, out Task? _), TaskScheduler.Default);
                }
            }
            if (refused)
            {
                await connection.Stream.DisposeAsync().ConfigureAwait(false);
                return;
            }
        }
    }

    private async Task ServeAsync(AutomationConnection connection)
    {
        await using var stream = connection.Stream;
        try
        {
            if (connection.ClientProcessId == ownProcessId)
            {
                log($"Automation for session '{endpoint.Session}' refused a connection from the IDE's own process.");
                return;
            }
            if (ownUserId is { } user && connection.ClientUserId != user)
            {
                log($"Automation for session '{endpoint.Session}' refused a connection from another user, or one whose user it couldn't read.");
                return;
            }

            var line = await AutomationPreamble.ReadLineAsync(stream, stop.Token).ConfigureAwait(false);
            if (line is null || AutomationPreamble.ParseRequest(line) is not { } request)
            {
                log($"Automation for session '{endpoint.Session}' closed a connection that didn't open with an automation preamble.");
                return;
            }

            if (request.Session != endpoint.Session)
            {
                await ReplyAsync(stream, false, $"This IDE serves automation session '{endpoint.Session}', not '{request.Session}'.")
                    .ConfigureAwait(false);
                return;
            }

            var granted = handler();
            if (request.Kind == AutomationPreamble.PreambleKind.Health)
            {
                await ReplyAsync(stream, granted is not null, null).ConfigureAwait(false);
                return;
            }
            if (granted is null)
            {
                await ReplyAsync(stream, false, "The automation add-in isn't installed or isn't serving in this IDE.").ConfigureAwait(false);
                return;
            }

            await ReplyAsync(stream, true, null).ConfigureAwait(false);
            Interlocked.Increment(ref served);
            Served?.Invoke();
            await granted.ServeAsync(stream, stop.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The client went, or Stop closed the connection: nothing left to answer.
        }
        catch (Exception ex)
        {
            log($"Automation for session '{endpoint.Session}' dropped a connection: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private async Task ReplyAsync(Stream stream, bool serving, string? refusal)
    {
        var reply = AutomationPreamble.Format(new AutomationPreamble.Reply(Environment.ProcessId, endpoint.Session, serving, refusal));
        await stream.WriteAsync(reply, stop.Token).ConfigureAwait(false);
        await stream.FlushAsync(stop.Token).ConfigureAwait(false);
    }

    /// <summary>
    /// Stop: closes the listener and every connection the host handed over, whatever the add-in is doing with them.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1)
            return;
        await stop.CancelAsync().ConfigureAwait(false);
        listener.Dispose();
        Stream[] handedOver;
        lock (handover)
        {
            stopping = true;
            handedOver = [.. connections.Keys];
        }
        foreach (var stream in handedOver)
            await stream.DisposeAsync().ConfigureAwait(false);
        try
        {
            await Task.WhenAll([accepting, .. connections.Values]).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Trace.TraceWarning("Automation's connections hadn't finished 5 s after Stop.");
        }
        stop.Dispose();
        log($"Automation stopped for session '{endpoint.Session}'.");
    }
}
