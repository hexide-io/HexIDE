using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using HexIDE.Processes;
using Microsoft.Extensions.Logging;
using StreamJsonRpc;
using HexIDE.Shared;

namespace HexIDE.Lsp;

/// <summary>Which side of a named pipe HexIDE takes.</summary>
/// <remarks>
/// There is no single convention, which is why both are supported. The widespread
/// <c>--pipe</c> arrangement (as used by the vscode-languageserver family) has the <em>editor</em>
/// create the pipe and the server dial in — that is <see cref="Listen"/>. A server that creates its
/// own endpoint and waits to be dialled needs <see cref="Connect"/>. Picking the wrong one does not
/// fail loudly; both sides simply wait, which is precisely the silent-hang shape this transport's
/// connect timeout exists to convert into a log line.
/// </remarks>
public enum NamedPipeRole
{
    /// <summary>HexIDE creates the pipe and waits for the server to connect to it.</summary>
    Listen,

    /// <summary>The server owns the pipe; HexIDE connects to it.</summary>
    Connect,
}

/// <summary>
/// How to start a server that needs launching before the pipe can be used.
/// </summary>
/// <remarks>
/// <paramref name="Arguments"/> may contain four placeholders:
/// <list type="bullet">
///   <item><c>{pipe}</c> — the agreed pipe name.</item>
///   <item><c>{pid}</c> — HexIDE's process ID, for a server that watches its owner.</item>
///   <item><c>{workspaceUri}</c> — the open workspace as a <c>file:</c> URI, spelled exactly as the
///     client's <c>rootUri</c> spells it.</item>
///   <item><c>{workspaceDir}</c> — the same directory as a plain path, for a server that wants one.</item>
/// </list>
///
/// <para>
/// <b>The workspace ones exist because a pipe server cannot be told any other way.</b> A stdio server
/// inherits the workspace as its working directory; a pipe server that requires the workspace as an
/// argument had no route to it, so an entry could only ever hard-code one absolute path and would then
/// serve exactly one project on one machine.
/// </para>
/// </remarks>
/// <param name="FileName">Executable to start.</param>
/// <param name="Arguments">Command line; the placeholders above are substituted.</param>
/// <param name="WorkingDirectory">
/// Working directory for the child. Not cosmetic: a server may resolve its own configuration
/// relative to the process CWD, in which case launching from the wrong directory fails in a way that
/// looks like a transport problem.
/// </param>
public sealed record NamedPipeLaunch(string FileName, string Arguments, string? WorkingDirectory = null,
    string[]? ArgumentList = null, IReadOnlyDictionary<string, string>? Environment = null);

/// <summary>
/// Desktop/IPC transport: speaks LSP as JSON-RPC over a named pipe with Content-Length framing —
/// the same framing as stdio, a different channel. Named pipes are the usual same-machine transport
/// for a language server that does not want its stdio consumed (and are how a server that logs to
/// stdout avoids corrupting the protocol stream).
///
/// <para>
/// The server may already be running (<see cref="NamedPipeRole.Connect"/> with no launch) or be
/// started by this transport (<paramref name="launch"/>), and HexIDE may own either end of the pipe.
/// </para>
/// </summary>
/// <remarks>
/// <para>
/// <b>The connect timeout is not the initialize timeout.</b> This bounds only "the channel came up".
/// A server can connect its pipe promptly and then take seconds to answer <c>initialize</c> — one
/// real server was measured at <b>6.35 s</b> for the round trip, because it spawns its own children
/// inside the initialize handler. Bounding the handshake is <see cref="VBLspClient"/>'s job, and any
/// value chosen there has to clear that mark or it will cut off a server that is merely slow.
/// </para>
/// <para>
/// A pipe that drops mid-session is surfaced through <c>JsonRpc.Disconnected</c> rather than
/// <see cref="Closed"/>, because StreamJsonRpc owns the read loop once the handler is bound.
/// <see cref="Closed"/> fires only for a launched child that exits, which this transport can observe
/// directly.
/// </para>
/// </remarks>
public sealed class NamedPipeLspTransport : ILspTransport
{
    // Measured against a real third-party server: its pipe came up 9.6s after launch on one run, and
    // its initialize round trip is 6.35s of which ~5.0s is a hardcoded sleep. 15s left no headroom on
    // a slow machine for something that was working correctly.
    private const int DefaultConnectTimeoutSeconds = 30;

    private readonly string _pipeName;
    private readonly NamedPipeRole _role;
    private readonly NamedPipeLaunch? _launch;
    private readonly ILspWorkspace? _workspace;
    private readonly TimeSpan _connectTimeout;
    private readonly ILogger<NamedPipeLspTransport> _logger;

    private PipeStream? _pipe;
    private Process? _process;
    private readonly Lock _exitGate = new();
    private bool _exitReported;
    private volatile bool _shutdownCompleted;
    private volatile bool _endedAfterShutdown;

    private bool _disposing;
    private ChildProcessJob? _job;

    /// <summary>
    /// Set when a launch was configured, ran, and produced no handle to own.
    /// </summary>
    /// <remarks>
    /// <c>Process.Start</c> returns null when the OS handed the request to an existing instance. There is
    /// then a server, and it is not ours: no exit code, no standard error. Without this flag that case
    /// reads as <see cref="Unobservable"/> null — the record promising a completeness it does not have —
    /// because the only thing distinguishing it from a healthy launch is the missing handle.
    /// </remarks>
    private bool _launchedWithoutHandle;

    /// <summary>The working directory a child was actually launched with, or null if none was launched.</summary>
    /// <remarks>
    /// Recorded at launch rather than recomputed when a failure is reported. Asking
    /// <see cref="WorkingDirectory"/> again would log its "does not exist" warning a second time for the
    /// same start, and would answer for a launch that never happened when this transport only dials.
    /// </remarks>
    private string? _launchCwd;

    /// <summary>The cwd as a message fragment, empty when no child was launched to have one.</summary>
    private string LaunchCwdForMessage() => _launchCwd is null
        ? ""
        : $" (server cwd: {(_launchCwd.Length == 0 ? "<inherited>" : _launchCwd)})";

    public NamedPipeLspTransport(
        string pipeName,
        NamedPipeRole role,
        ILogger<NamedPipeLspTransport> logger,
        NamedPipeLaunch? launch = null,
        ILspWorkspace? workspace = null,
        TimeSpan? connectTimeout = null)
    {
        // The second line of defence, for a caller that did not come through the config loader. The
        // framework's own error names a socket path rather than the pipe name, and arrives at connect
        // time with a registration already standing (#694); this arrives on construction and says which
        // argument is wrong.
        if (PipeNameLimit.IsTooLong(pipeName))
            throw new ArgumentOutOfRangeException(nameof(pipeName), PipeNameLimit.Refusal(pipeName));

        _pipeName = pipeName;
        _role = role;
        _logger = logger;
        _launch = launch;
        _workspace = workspace;
        _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(DefaultConnectTimeoutSeconds);
    }

    // Test seam for checking exit-lock ownership and flag publication at termination (#3217).
    internal Action<Process> KillProcess { get; set; } = LaunchedServerGuard.Kill;

    // Test seam: let an immediate child exit before startup observation continues (#2685).
    internal Action<Process>? ExitObservationEnabled { get; set; }

    public bool IsAlive => _pipe is { IsConnected: true } && _process is not { HasExited: true };

    public void ShutdownCompleted()
    {
        _shutdownCompleted = true;
    }

    // A server this transport launched is one-shot, matching StdioProcessLspTransport: a crash does
    // not auto-respawn. A pre-existing endpoint we merely dialled can be re-dialled.
    /// <summary>Why the last connect attempt failed, in this transport's words. See ILspTransport.</summary>
    public string? LastFailure { get; private set; }
    public bool WaitingForWorkspace { get; private set; }

    /// <summary>
    /// Nothing when HexIDE launched the server behind this pipe and can see it, and the process half when
    /// it cannot.
    /// </summary>
    /// <remarks>
    /// The same distinction <see cref="CanReconnect"/> turns on, read the other way round. A pipe HexIDE
    /// dialled has a server on the far end that somebody else started and somebody else will stop, so its
    /// lifetime is not this IDE's to report on — while the messages crossing it are captured exactly as
    /// they are anywhere else.
    ///
    /// <para>
    /// <b>The null arm is a claim, and it has to be earned.</b> It says the record is complete, so it is
    /// only true because this transport now reports standard error and the exit code of a server it
    /// launched. It did not before, and the null was a promise nothing kept — the same defect
    /// hexide-io/HexIDE#369 fixed for stdio, which is why the third arm below exists rather than being
    /// folded into the second.
    /// </para>
    /// </remarks>
    public string? Unobservable =>
        _launch is null
            ? "This server was already running when " + HexIDE.IDE.Distribution.DisplayName + " connected to it, so its start, its exit code and "
              + "anything it writes to standard error belong to whoever launched it. Messages are captured in full."
        : _launchedWithoutHandle
            ? HexIDE.IDE.Distribution.DisplayName + " started this server but the operating system gave back no handle for it — the request "
              + "went to an instance that was already running — so its exit code and standard error cannot be "
              + "read. Messages are captured in full."
            : null;

    public bool CanReconnect => _launch is null;

    public bool LeaveServerRunning => _process is null;

    private EventHandler? _closed;
    private bool _closedReported;
    private EventHandler<TransportNotice>? _notice;
    private readonly List<TransportNotice> _notices = [];
    private bool _noticeSubscribed;
    private readonly Queue<Action> _notifications = new();
    private bool _dispatching;
    private readonly AsyncLocal<bool> _delivering = new();

    // Called under _exitGate; delivery is serialized, but never holds the process/readers' gate.
    private void QueueNotification(Action notification)
    {
        _notifications.Enqueue(notification);
        if (_dispatching) return;
        _dispatching = true;
        _ = Task.Run(DispatchNotifications);
    }

    private void DispatchNotifications()
    {
        _delivering.Value = true;
        while (true)
        {
            Action notification;
            lock (_exitGate)
            {
                if (!_notifications.TryDequeue(out notification!))
                {
                    _dispatching = false;
                    return;
                }
            }
            try { notification(); }
            catch (Exception ex) { _logger.LogWarning(ex, "Named pipe transport subscriber failed."); }
        }
    }

    private Task DrainNotificationsAsync()
    {
        // Disposal from a handler (including its async continuations) must not wait for itself.
        if (_delivering.Value) return Task.CompletedTask;
        lock (_exitGate)
        {
            if (!_dispatching) return Task.CompletedTask;
            var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            QueueNotification(() => drained.SetResult());
            return drained.Task;
        }
    }

    private void QueueClosed(EventHandler? handlers)
    {
        if (handlers is null) return;
        foreach (EventHandler handler in handlers.GetInvocationList())
            QueueNotification(() => handler(this, EventArgs.Empty));
    }

    private void QueueNotice(EventHandler<TransportNotice>? handlers, TransportNotice notice)
    {
        if (handlers is null) return;
        foreach (EventHandler<TransportNotice> handler in handlers.GetInvocationList())
            QueueNotification(() => handler(this, notice));
    }

    public event EventHandler? Closed
    {
        add
        {
            lock (_exitGate)
            {
                _closed += value;
                if (_closedReported) QueueClosed(value);
            }
        }
        remove { lock (_exitGate) _closed -= value; }
    }

    /// <summary>
    /// Standard error and the exit code, for a server this transport launched.
    /// </summary>
    /// <remarks>
    /// <b>This used to be a no-op, on the grounds that a spawned server goes through the stdio transport.
    /// It does not</b> — a pipe server that HexIDE starts is launched right here, and a pipe server is the
    /// case where the process half matters most: the channel is dialled rather than inherited, so a server
    /// that dies before its pipe exists presents as a bare connect timeout with no stream to attribute and
    /// nothing else to go on.
    ///
    /// <para>
    /// Silent for a pipe that was merely dialled, where there is genuinely no process here;
    /// <see cref="Unobservable"/> says so in words the reader sees.
    /// </para>
    /// </remarks>
    public event EventHandler<TransportNotice>? Notice
    {
        add
        {
            lock (_exitGate)
            {
                if (value is null) return;
                _notice += value;
                if (!_noticeSubscribed)
                {
                    _noticeSubscribed = true;
                    foreach (var notice in _notices) QueueNotice(value, notice);
                    _notices.Clear();
                }
            }
        }
        remove { lock (_exitGate) _notice -= value; }
    }

    private void PublishNotice(TransportNotice notice)
    {
        // Subscription and publication share a gate: a late observer gets each notice once (#2685).
        lock (_exitGate)
        {
            if (!_noticeSubscribed) _notices.Add(notice);
            QueueNotice(_notice, notice);
        }
    }

    public async Task<IJsonRpcMessageHandler?> ConnectAsync(
        IJsonRpcMessageFormatter formatter, CancellationToken cancellationToken = default)
    {
        // Drop any previous connection (reconnect) so the far side observes the close and frees its
        // endpoint, rather than leaking a half-open pipe that the next dial would collide with.
        await DisposeAsync();
        lock (_exitGate)
        {
            _disposing = false;
            _exitReported = false;
            _closedReported = false;
            _notices.Clear();
            _shutdownCompleted = false;
            _endedAfterShutdown = false;
        }

        // Resolved before the pipe exists and before anything is started, because a placeholder that
        // cannot be filled is a knowable precondition rather than a connect failure — and reporting it as
        // a timeout thirty seconds later would describe the wrong problem.
        WaitingForWorkspace = false;
        LastFailure = null;
        string? arguments = null;
        string[]? argumentList = null;
        _fillDirectory = _fillUri = null;
        if (_launch?.ArgumentList is { } list)
        {
            var resolved = new List<string>();
            foreach (var argument in list)
            {
                if (ResolveArguments(argument) is not { } value) return null;
                resolved.Add(value);
            }
            argumentList = resolved.ToArray();
        }
        else if (_launch is not null && (arguments = ResolveArguments(_launch.Arguments)) is null)
            return null;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_connectTimeout);

        try
        {
            // Order matters in Listen mode: the pipe must exist BEFORE the child starts, or a server
            // that dials immediately races us and fails to find it.
            PipeStream pipe = _role == NamedPipeRole.Listen ? CreateListener() : CreateDialler();
            _pipe = pipe;

            StartServerIfConfigured(arguments, argumentList);

            _logger.LogInformation(
                "Connecting to VB LSP server over named pipe '{Pipe}' ({Role}).", _pipeName, _role);

            switch (pipe)
            {
                case NamedPipeServerStream server:
                    await server.WaitForConnectionAsync(timeoutCts.Token);
                    break;
                case NamedPipeClientStream client:
                    await client.ConnectAsync(timeoutCts.Token);
                    break;
            }
        }
        catch (ToolStartException refused)
        {
            LastFailure = $"could not start '{_launch!.FileName}': {refused.Message}";
            _logger.LogWarning("{Failure}.", LastFailure);
            await DisposeAsync();
            return null;
        }
        catch (Exception ex)
        {
            // Graceful absence, exactly as the other transports do: the IDE runs with LSP features
            // disabled rather than failing startup. A timeout lands here as OperationCanceledException.
            var timedOut = ex is OperationCanceledException && !cancellationToken.IsCancellationRequested;
            _logger.LogWarning(
                ex,
                timedOut
                    ? "Named pipe '{Pipe}' did not connect within {Timeout:g} — LSP unavailable. If the "
                    + "server is running, check which side is expected to create the pipe."
                    : "Named pipe LSP connect failed ('{Pipe}', timeout {Timeout:g}) — LSP unavailable.",
                _pipeName,
                _connectTimeout);
            // The timed-out / did-not-connect distinction was already computed here and discarded. It is
            // the useful half: a timeout means nothing was listening, and everything else means something
            // was and refused.
            // `Process.Start` for the child happens inside this same try, so a fault launching it is
            // reported here too — and without the cwd it reads as "could not use pipe '<name>': The
            // directory name is invalid", blaming the pipe for a directory fault one indirection away.
            // Read from the field rather than re-asking WorkingDirectory(), which would log its warning a
            // second time and would name a directory even when there was no child to launch at all.
            LastFailure = timedOut
                ? $"nothing connected on pipe '{_pipeName}' within {_connectTimeout:g}"
                : $"could not use pipe '{_pipeName}'{LaunchCwdForMessage()}: {ex.Message}";
            await DisposeAsync();
            return null;
        }

        // Same stream both ways — a named pipe opened InOut is duplex. The 3-arg ctor is required:
        // the shorter overloads default to the Newtonsoft formatter, bypassing the shared AOT-safe
        // SystemTextJsonFormatter + LspJsonContext.
        //
        // Tapped, so the record can say when the first bytes actually reached the server and came back, not only
        // when a message was serialized (#390). One tap for both directions, as the pipe is one stream.
        var tapped = new ChannelTapStream(_pipe!,
            text => PublishNotice(new TransportNotice(TransportNoticeKind.Lifecycle, text)));
        return new LspMessageHandler(tapped, tapped, formatter, _logger);
    }

    /// <summary>
    /// <c>Asynchronous</c> is load-bearing, not a style choice: both ends wrap the one duplex handle
    /// as reader <em>and</em> writer, and on a non-overlapped handle the OS serialises I/O on the file
    /// object, so the read loop blocks every write and the handshake never completes.
    /// <c>CurrentUserOnly</c> is the defence against pipe-squatting — a pipe name is a machine-global
    /// string, so without it any local process can claim the name and impersonate a language server,
    /// or read what we send one.
    /// </summary>
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    private NamedPipeServerStream CreateListener() =>
        new(_pipeName, PipeDirection.InOut, maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte, Options);

    private NamedPipeClientStream CreateDialler() =>
        new(serverName: ".", _pipeName, PipeDirection.InOut, Options);

    // What {workspaceDir} and {workspaceUri} become for this start, where the arguments ask for them.
    private string? _fillDirectory;
    private string? _fillUri;

    /// <summary>
    /// The launch arguments with their own placeholders filled in and the workspace's found, or null when one of them
    /// cannot be.
    /// </summary>
    /// <remarks>
    /// Null is a refusal, not an empty string. Substituting nothing for <c>{workspaceUri}</c> hands the
    /// server a flag with no value, and a server whose workspace argument is mandatory then fails in its
    /// own vocabulary — a startup error the reader has to decode back into "no project was open". Saying
    /// so here costs one line and names the actual cause.
    /// </remarks>
    private string? ResolveArguments(string configured)
    {
        var arguments = configured
            .Replace("{pipe}", _pipeName, StringComparison.Ordinal)
            .Replace("{pid}", Environment.ProcessId.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

        var wantsUri = arguments.Contains("{workspaceUri}", StringComparison.Ordinal);
        var wantsDir = arguments.Contains("{workspaceDir}", StringComparison.Ordinal);
        if (!wantsUri && !wantsDir) return arguments;

        var directory = WorkspaceDirectory();
        if (string.IsNullOrWhiteSpace(directory))
        {
            WaitingForWorkspace = true;
            LastFailure =
                $"'{_launch!.FileName}' is configured with a workspace placeholder and "
                + "no project is open or the project has not been saved yet, so there is no workspace to give it";
            return null;
        }

        if (wantsUri)
        {
            // The same spelling the client sends as rootUri. If they disagree the server loads one
            // workspace and answers about another, which does not look like a failure from here.
            var uri = LspWorkspaceUri.For(directory);
            if (uri is null)
            {
                LastFailure =
                    $"the workspace directory '{directory}' cannot be expressed as a URI, "
                    + $"which '{_launch!.FileName}' was configured to require";
                _logger.LogWarning("{Failure}.", LastFailure);
                return null;
            }

            _fillUri = uri;
        }

        // Put in by ToolStart as the server's started, since how depends on what reads the arguments.
        if (wantsDir) _fillDirectory = directory;
        return arguments;
    }

    /// <summary>
    /// Where the server PROCESS runs: the explicit setting if there is one, else the open workspace.
    /// </summary>
    /// <remarks>
    /// The same rule the stdio transport applies, and for the same reason — a server resolves its own
    /// configuration relative to where it runs, and servers start lazily, so the answer is not knowable
    /// when the registration is built. An explicit setting always wins: somebody who named one meant it.
    ///
    /// <para>
    /// It is now literally the same rule rather than the same rule written out twice. Both transports call
    /// <see cref="LspLaunchDirectory"/>, which also declines a workspace directory that does not exist on
    /// disk — the ordinary state of a project before its first save, and previously fatal to the launch
    /// (hexide-io/HexIDE#278).
    /// </para>
    /// </remarks>
    private string WorkingDirectory() =>
        LspLaunchDirectory.For(_launch?.WorkingDirectory, _workspace, _logger);

    /// <summary>
    /// Which workspace the server should ANALYSE. Always the open project, never the launch directory.
    /// </summary>
    /// <remarks>
    /// <b>Deliberately not <see cref="WorkingDirectory"/>, though the first draft of this used it.</b> The
    /// two answer different questions and only coincide by accident. A server with a required layout is
    /// launched from its own install directory — that is what <c>workingDirectory</c> is for — while the
    /// code it must analyse is wherever the user's project is. Filling <c>{workspaceUri}</c> from the
    /// launch directory would hand such a server its own installation as the workspace: it would start,
    /// report cleanly, and answer every question about the wrong tree. A wrong answer, not a failure.
    ///
    /// <para>
    /// <b>Do not "fix" the asymmetry with <see cref="WorkingDirectory"/>, which now declines a directory
    /// that does not exist.</b> This one deliberately does not. An unsaved project's directory is where its
    /// files are about to be written, and it is the parent of every document URI the server will be sent, so
    /// it is the right answer to "which tree" even before anything is in it. Withholding it would instead
    /// drop the project from <c>workspaceFolders</c> and leave every document outside any root — a far
    /// larger change than the one #278 asked for.
    /// </para>
    /// </remarks>
    private string? WorkspaceDirectory() =>
        _workspace?.Directory is { } d && !string.IsNullOrWhiteSpace(d) ? d : null;

    private void StartServerIfConfigured(string? arguments, string[]? argumentList)
    {
        if (_launch is null)
            return;

        var startInfo = ToolStart.Info(_launch.FileName, arguments ?? _launch.Arguments, argumentList, WorkingDirectory(),
            _launch.Environment?.Select(variable => KeyValuePair.Create(variable.Key, (string?)variable.Value)), _fillDirectory, _fillUri);
        // The protocol rides the pipe; both streams carry the server's own words.
        // Redirect what is read; read what is redirected, so neither can block the child.
        startInfo.RedirectStandardError = true;
        startInfo.RedirectStandardOutput = true;

        // Kept so a failure reported from the connect catch can name it without re-resolving.
        _launchCwd = startInfo.WorkingDirectory;

        // The arguments themselves only at Debug: one can be a key, and the log is shared (#7652).
        _logger.LogInformation(
            "Starting VB LSP server: {Exe} with {ArgumentCount} argument(s) (cwd: {Cwd})",
            startInfo.FileName,
            LaunchArgumentLog.Count(startInfo),
            string.IsNullOrEmpty(startInfo.WorkingDirectory) ? "<inherited>" : startInfo.WorkingDirectory);
        _logger.LogDebug("Language server arguments: {Args}", LaunchArgumentLog.Text(startInfo));

        _job = new ChildProcessJob();
        LaunchedServerGuard.Wrap(startInfo);
        var process = Process.Start(startInfo);
        if (process is null)
        {
            // Process.Start returning null means the OS reused an existing instance; there is no child
            // to own or observe, so leave _process null and let the connect attempt decide the outcome.
            // Recorded, because "launched and watchable" and "launched and not" are not the same record.
            _launchedWithoutHandle = true;
            _logger.LogWarning("Process.Start returned no handle for {Exe}.", startInfo.FileName);
            return;
        }

        _process = process;
        LaunchedServerGuard.NoteStarted(process);
        _job.Assign(process);

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not { Length: > 0 }) return;

            _logger.LogDebug("[lsp stderr] {Data}", e.Data);
            PublishNotice(new TransportNotice(TransportNoticeKind.StandardError, e.Data));
        };

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not { Length: > 0 }) return;

            _logger.LogDebug("[lsp stdout] {Data}", e.Data);
            PublishNotice(new TransportNotice(TransportNoticeKind.StandardOutput, e.Data));
        };

        // Enabling events can report an already-exited child synchronously. Subscribe first.
        process.Exited += OnServerExited;
        process.EnableRaisingEvents = true;
        ExitObservationEnabled?.Invoke(process);
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();
    }

    private void OnServerExited(object? sender, EventArgs e)
    {
        var code = ExitCode();
        lock (_exitGate)
        {
            if (!ReferenceEquals(sender, _process)) return;
            ReportExit(code);
            if (!_disposing && !_closedReported)
            {
                _closedReported = true;
                QueueClosed(_closed);
            }
        }
    }

    private void ReportExit(int? code)
    {
        if (_exitReported) return;
        _exitReported = true;
        if (_endedAfterShutdown) return;
        _logger.Log(_disposing ? LogLevel.Information : LogLevel.Warning,
            "[{Server}] Language server process exited{Code}", _launch!.FileName,
            code is null ? "" : $" with code {code}");

        // BEFORE Closed, which is what tears the connection down. An exit code arriving after the record
        // stopped accepting entries would be the one fact nobody could see — and for a pipe server that
        // died during startup it is very nearly the only fact there is.
        PublishNotice(new TransportNotice(
            TransportNoticeKind.Lifecycle,
            code is null ? "process exited" : $"process exited with code {code}",
            Fault: code is not (null or 0)));
    }

    /// <summary>The exit code, or null when the process cannot tell us.</summary>
    /// <remarks>
    /// Wrapped because reading it races teardown: a disposed or already-reaped handle throws rather than
    /// answering, and a diagnostic must never be the thing that breaks a shutdown.
    /// </remarks>
    private int? ExitCode()
    {
        try { return _process?.HasExited == true ? _process.ExitCode : null; }
        catch (Exception) { return null; }
    }

    public async ValueTask DisposeAsync()
    {
        var disposal = Stopwatch.StartNew();
        var pipe = _pipe;
        var process = _process;
        _pipe = null;
        lock (_exitGate) _disposing = true;

        if (pipe is not null)
        {
            try { await pipe.DisposeAsync(); } catch { /* best effort */ }
        }

        if (process is null)
        {
            _job?.Dispose();
            _job = null;
            await DrainNotificationsAsync();
            return;
        }

        // Keep observing the child through the grace period; deliberate teardown must not raise Closed.
        try
        {
            // A server may still be starting children after initialize answers (#313).
            await process.WaitForExitAsync().WaitAsync(LaunchedServerGuard.ExitTimeout);
        }
        catch { /* grace period elapsed, or already gone */ }

        try
        {
            if (!process.HasExited)
            {
                // Publish before Kill: the exit callback must see this without waiting on its gate.
                _endedAfterShutdown = _shutdownCompleted;
                KillProcess(process);
                if (_endedAfterShutdown)
                {
                    var detail = $"stopped after shutdown; still exiting after {LaunchedServerGuard.ExitTimeout.TotalSeconds:g} s, so ended";
                    PublishNotice(new TransportNotice(TransportNoticeKind.Lifecycle, detail));
                    _logger.LogInformation("[{Server}] {Detail}", _launch!.FileName, detail);
                }
                if (!_endedAfterShutdown)
                {
                    _logger.LogInformation("[{Server}] Language server process killed after waiting {Timeout:g} for exit.",
                        _launch!.FileName, LaunchedServerGuard.ExitTimeout);
                    PublishNotice(new TransportNotice(TransportNoticeKind.Lifecycle,
                        "process killed after waiting for exit"));
                }
                await process.WaitForExitAsync().WaitAsync(LaunchedServerGuard.ReapTimeout(disposal));
            }
        }
        catch { /* already gone */ }

        // Process queries can wait on Windows; never hold the exit callback's gate over them.
        var hasExited = process.HasExited;
        var code = ExitCode();
        lock (_exitGate)
        {
            if (hasExited) ReportExit(code);
            _process = null;
        }
        process.Exited -= OnServerExited;
        process.Dispose();
        _job?.Dispose();
        _job = null;
        await DrainNotificationsAsync();
    }
}
