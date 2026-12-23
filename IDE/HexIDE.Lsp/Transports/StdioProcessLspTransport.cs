using System.Diagnostics;
using HexIDE.Processes;
using Microsoft.Extensions.Logging;
using StreamJsonRpc;
using HexIDE.Shared;

namespace HexIDE.Lsp;

/// <summary>
/// Desktop transport: launches a language server as a child process and speaks LSP over its stdio using
/// Content-Length framing. This is the only place in the LSP client that depends on
/// <see cref="System.Diagnostics.Process"/>; keeping it here lets <see cref="VBLspClient"/> stay
/// transport-agnostic (and platform-agnostic for future WebSocket / in-process transports).
///
/// <para>
/// <b>The command is given, not looked up.</b> This used to take <see cref="ILspServerLocator"/> and ask it
/// where "the" server was — which described a world with exactly one, bundled, server. A transport that
/// finds its own server can only ever launch that one, so every server the IDE could speak to had to be the
/// same server. The locator still exists and still solves a real problem (the bundled server's path differs
/// between a dev build and a publish), but it now computes the <em>default entry's</em> command rather than
/// being a dependency of the transport.
/// </para>
/// </summary>
public sealed class StdioProcessLspTransport : ILspTransport
{
    private readonly LspServerInfo _serverInfo;
    private readonly string _serverId;
    private readonly ILogger<StdioProcessLspTransport> _logger;
    private readonly ILspWorkspace? _workspace;
    private Process? _process;
    private ChildProcessJob? _job;
    private readonly Lock _exitGate = new();
    private bool _exitReported;
    private volatile bool _shutdownCompleted;
    private volatile bool _endedAfterShutdown;

    private bool _disposing;
    private readonly SemaphoreSlim _disposeGate = new(1, 1);
    private ChannelTapStream? _input;
    private ChannelTapStream? _output;

    internal bool UnansweredInitializeReached => IsAlive
        && _input?.FirstWriteReached == true && _output?.FirstReadWaiting == true;

    /// <summary>
    /// Completes when the first request has reached the server's channel and a read is waiting for its answer, which
    /// is when a server can first be said to have kept anyone waiting.
    /// </summary>
    internal Task FirstRequestDelivered => Task.WhenAll(_input!.FirstWriteFinished, _output!.FirstReadIssued);

    /// <param name="serverInfo">
    /// What to launch. Resolving this — and deciding what to do when it cannot be resolved — belongs to
    /// whoever built the registration, because an entry naming a server that is not there should not be
    /// offered at all rather than fail at connect time.
    /// </param>
    /// <param name="workspace">
    /// Consulted at connect time when <paramref name="serverInfo"/> names no working directory of its own,
    /// so a server launched lazily runs in whichever project is open by then. An explicit working directory
    /// always wins: a user who named one meant it.
    /// </param>
    /// <param name="serverId">Configuration identity for logs; defaults to the executable for direct callers.</param>
    public StdioProcessLspTransport(
        LspServerInfo serverInfo, ILogger<StdioProcessLspTransport> logger, ILspWorkspace? workspace = null,
        string? serverId = null)
    {
        _serverInfo = serverInfo;
        _serverId = serverId ?? serverInfo.FileName;
        _logger = logger;
        _workspace = workspace;
    }

    // Test seam for ordering process exit against the native job assignment (#2752).
    internal Action<ChildProcessJob, Process> AssignProcessToJob { get; set; } = (job, process) => job.Assign(process);

    // Test seam for holding a request on its way to the server, as a busy thread pool does (#3553).
    internal Func<Stream, Stream> ServerInput { get; set; } = stream => stream;

    // Test seam for checking exit-lock ownership and flag publication at termination (#3217).
    internal Action<Process> KillProcess { get; set; } = LaunchedServerGuard.Kill;

    public bool IsAlive => _process is { HasExited: false };

    public void ShutdownCompleted()
    {
        _shutdownCompleted = true;
    }

    // A spawned subprocess is one-shot: a crash does not auto-respawn (preserves desktop behaviour).
    /// <summary>Why the last connect attempt failed, in this transport's words. See ILspTransport.</summary>
    public string? LastFailure { get; private set; }

    /// <summary>
    /// Nothing. This transport spawns the server, so its start, its standard error and its exit code are
    /// all HexIDE's to observe.
    /// </summary>
    public string? Unobservable => null;

    public bool CanReconnect => false;

    public event EventHandler? Closed;

    /// <summary>Standard error and the exit code, which this transport is the only thing that can see.</summary>
    public event EventHandler<TransportNotice>? Notice;

    public Task<IJsonRpcMessageHandler?> ConnectAsync(IJsonRpcMessageFormatter formatter, CancellationToken cancellationToken = default)
    {
        _disposing = false;
        _exitReported = false;
        _shutdownCompleted = false;
        _endedAfterShutdown = false;
        LastFailure = null;
        var serverInfo = _serverInfo;

        // There used to be an interposed debug proxy here, reached by
        // setting VB6_LSP_DEBUG_PROXY=1, which relaunched the server underneath a byte-forwarding process
        // that logged every frame to its own stderr. The protocol inspector reads the same traffic from
        // inside this client and reads strictly more of it — see docs/lsp-client.md.
        string fileName;
        try
        {
            // Found first, so nothing below looks for a bare name in a current folder.
            fileName = ToolStart.Find(serverInfo.FileName);
        }
        catch (ToolStartException refused)
        {
            LastFailure = $"could not start '{serverInfo.FileName}': {refused.Message}";
            _logger.LogError("[{Server}] {Failure}.", _serverId, LastFailure);
            return Task.FromResult<IJsonRpcMessageHandler?>(null);
        }
        string arguments = serverInfo.Arguments;
        var argumentList = serverInfo.ArgumentList?.ToList();

        if (!OperatingSystem.IsWindows())
        {
            // Unix apphosts have historically shipped without the execute bit (neither the Content-copy
            // into the IDE output nor the publish tar sets it), so Process.Start on the apphost fails and
            // SILENTLY disables all LSP intelligence off-Windows. The previous fix was to ALWAYS launch the
            // managed dll through the shared `dotnet` host — correct for a framework-dependent layout, but
            // it reintroduces the very failure it was written to prevent in a SELF-CONTAINED bundle, which
            // carries its own runtime and has no `dotnet` on PATH at all.
            //
            // So: prefer the apphost whenever it is genuinely executable, and fall back to `dotnet <dll>`
            // only when it is not. The release pipeline chmod +x's the server apphost, so a published
            // tarball takes the first path and works with or without a machine-wide .NET install.
            //
            // This is not VB6-specific machinery even though a .NET apphost is what motivated it: the whole
            // branch is skipped for anything already executable, so an ordinary third-party server binary
            // never reaches it. When one DOES land here it is because the user named something they cannot
            // execute, and saying so is the right answer.
            var apphostIsExecutable = false;
            try
            {
                const UnixFileMode anyExecute =
                    UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
                apphostIsExecutable = File.Exists(fileName)
                    && (File.GetUnixFileMode(fileName) & anyExecute) != 0;
            }
            catch (IOException) { /* unreadable mode — fall through to the dotnet host */ }
            catch (UnauthorizedAccessException) { /* ditto */ }

            if (!apphostIsExecutable)
            {
                var dll = Path.ChangeExtension(fileName, ".dll");
                if (File.Exists(dll))
                {
                    arguments = string.IsNullOrEmpty(serverInfo.Arguments) ? $"\"{dll}\"" : $"\"{dll}\" {serverInfo.Arguments}";
                    if (argumentList is not null) argumentList.Insert(0, dll);
                    fileName = "dotnet";
                }
                else
                {
                    _logger.LogWarning("LSP server apphost is not executable and no dll was found next to it ({Dll}); launching the apphost directly.", dll);
                }
            }
        }

        ProcessStartInfo startInfo;
        try
        {
            startInfo = ToolStart.Info(fileName, arguments, argumentList, WorkingDirectory(),
                serverInfo.Environment?.Select(variable => KeyValuePair.Create(variable.Key, (string?)variable.Value)));
        }
        catch (ToolStartException refused)
        {
            LastFailure = $"could not start '{fileName}': {refused.Message}";
            _logger.LogError("[{Server}] {Failure}.", _serverId, LastFailure);
            return Task.FromResult<IJsonRpcMessageHandler?>(null);
        }
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        _process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };


        _process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not { Length: > 0 }) return;

            _logger.LogDebug("[{Server}] stderr: {Data}", _serverId, e.Data);

            // Onto the record as well as into the log. A debug log line is not somewhere a person looks
            // when a server dies mid-conversation; the timeline beside the last message it managed to
            // send is. This is what makes Unobservable's "all HexIDE's to observe" true rather than a
            // claim (hexide-io/HexIDE#369 task 2.9).
            Notice?.Invoke(this, new TransportNotice(TransportNoticeKind.StandardError, e.Data));
        };

        _process.Exited += OnProcessExited;

        // The named-pipe transport has logged this since it was written and this one logged nothing about
        // where the child would run, which made a cwd fault the hardest kind to diagnose: the exception
        // names the executable and Windows' message for a bad working directory does not name the
        // directory. Same "<inherited>" spelling as the pipe transport, so the two logs read alike.
        // The arguments themselves only at Debug: one can be a key, and the log is shared (#7652).
        _logger.LogInformation(
            "[{Server}] Starting language server: {Exe} with {ArgumentCount} argument(s) (cwd: {Cwd})",
            _serverId,
            fileName,
            LaunchArgumentLog.Count(_process.StartInfo),
            string.IsNullOrEmpty(_process.StartInfo.WorkingDirectory)
                ? "<inherited>"
                : _process.StartInfo.WorkingDirectory);
        _logger.LogDebug("[{Server}] Language server arguments: {Args}", _serverId,
            LaunchArgumentLog.Text(_process.StartInfo));

        try
        {
            _job = new ChildProcessJob();
            LaunchedServerGuard.Wrap(_process.StartInfo);
            _process.Start();
            LaunchedServerGuard.NoteStarted(_process);
            try
            {
                AssignProcessToJob(_job, _process);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException && _process.HasExited)
            {
                // A fast exit can beat Windows job assignment. It still started: drain stderr and
                // retain the exit code instead of turning the assignment error into a launch failure.
            }
            _process.BeginErrorReadLine();
        }
        catch (Exception ex)
        {
            // The server exe is missing or can't launch (Win32Exception / FileNotFoundException). Don't let it escape
            // as a faulted/unobserved task, and don't leave a never-started Process whose HasExited access throws —
            // IsAlive would then throw on every poll. Tear it down and report "no transport"; LSP features simply
            // degrade off (no diagnostics/definition/rename) rather than crashing the IDE.
            _logger.LogError(ex, "[{Server}] Failed to start the language server process ({File})", _serverId, fileName);
            // The command is the first thing anyone needs: "not on PATH" and "there but not runnable"
            // are different problems and the exception distinguishes them.
            //
            // The working directory is the second, and it used to be missing. A third problem the comment
            // above did not anticipate is a cwd that cannot be used, and Windows renders that as "The
            // directory name is invalid" WITHOUT naming the directory — so the whole message read
            // "could not start 'HexIDE.VbLspServer': The directory name is invalid", pointing at the
            // executable for a fault that had nothing to do with it. LspLaunchDirectory now screens the
            // common case, but a directory can still vanish between that check and this call, or be
            // unreadable to this process, so the message has to carry it.
            var cwd = _process.StartInfo.WorkingDirectory;
            LastFailure =
                $"could not start '{fileName}' (cwd: {(string.IsNullOrEmpty(cwd) ? "<inherited>" : cwd)}): {ex.Message}";
            _process.Exited -= OnProcessExited;
            try { LaunchedServerGuard.Kill(_process); } catch { /* not started, or already gone */ }
            _job?.Dispose();
            _job = null;
            try { _process.WaitForExit(2000); } catch { /* not started, or already gone */ }
            _process.Dispose();
            _process = null;
            return Task.FromResult<IJsonRpcMessageHandler?>(null);
        }

        // Tapped, so the record can say when the first bytes actually reached the server and came back, not only
        // when a message was serialized (#390).
        NoteChannel($"process started with pid {_process.Id}");
        _input = new ChannelTapStream(ServerInput(_process.StandardInput.BaseStream), NoteChannel);
        _output = new ChannelTapStream(_process.StandardOutput.BaseStream, NoteChannel);
        var handler = new LspMessageHandler(
            _input,
            _output,
            formatter, _logger);

        return Task.FromResult<IJsonRpcMessageHandler?>(handler);
    }

    /// <summary>
    /// Where to run the server. An explicit setting wins; otherwise the workspace, resolved now rather than
    /// when this transport was built, because the server starts on first use.
    ///
    /// <para>
    /// Empty when there is neither — which hands the child the IDE's own working directory. That is not a
    /// good root, but it is the one .NET uses when none is given, and inventing a temp path instead would
    /// silently point a server's configuration lookup somewhere the user has never heard of.
    /// </para>
    ///
    /// <para>
    /// Empty too when the workspace names a directory that <b>does not exist yet</b>, which is the ordinary
    /// state of a project between File → New Project and its first save (hexide-io/HexIDE#278). Handing that
    /// path to <see cref="Process.Start()"/> throws and costs the whole connection. The rule and its
    /// reasoning live in <see cref="LspLaunchDirectory"/>, shared with the named-pipe transport, because
    /// this is the same rule in both places rather than two that happen to agree.
    /// </para>
    /// </summary>
    private string WorkingDirectory() =>
        LspLaunchDirectory.For(_serverInfo.WorkingDirectory, _workspace, _logger);

    private void NoteChannel(string text) =>
        Notice?.Invoke(this, new TransportNotice(TransportNoticeKind.Lifecycle, text));

    private void OnProcessExited(object? sender, EventArgs e)
    {
        var code = ExitCode();
        bool disposing;
        lock (_exitGate)
        {
            ReportExit(code);
            disposing = _disposing;
        }
        if (!disposing) Closed?.Invoke(this, EventArgs.Empty);
    }

    private void ReportExit(int? code)
    {
        if (_exitReported) return;
        _exitReported = true;
        if (_endedAfterShutdown) return;
        _logger.Log(_disposing ? LogLevel.Information : LogLevel.Warning,
            "[{Server}] Language server process exited{Code}", _serverId, code is null ? "" : $" with code {code}");

        // BEFORE Closed, which is what tears the connection down. An exit code that arrived after the
        // record had stopped accepting entries would be the one fact nobody could see.
        Notice?.Invoke(this, new TransportNotice(
            TransportNoticeKind.Lifecycle,
            code is null ? "process exited" : $"process exited with code {code}",
            Fault: code is not (null or 0)));
    }

    /// <summary>
    /// The exit code, or null when the process cannot tell us.
    /// </summary>
    /// <remarks>
    /// LSP specifies 0 after shutdown and 1 otherwise; measured ruff returns 2 on refusal (#491). This is how
    /// hexide-io/HexIDE#312 was found. Nothing in the LSP client read one before this: the only thing in
    /// the tree that ever did was the debug proxy, which logged it to its own stderr and was removed in
    /// the same change that added this. It is wrapped because reading it races teardown: a disposed or
    /// already-reaped handle throws rather than answering, and a diagnostic must never be the thing that
    /// breaks a shutdown.
    /// </remarks>
    private int? ExitCode()
    {
        try { return _process?.HasExited == true ? _process.ExitCode : null; }
        catch (Exception) { return null; }
    }

    public bool TryEndOutput()
    {
        if (_input is null) return false;
        try { _input.Dispose(); return true; }
        catch { return false; /* already ended or disconnected */ }
    }

    public async ValueTask DisposeAsync()
    {
        // Stop can arrive while a silent-handshake restart is tearing down the same process.
        await _disposeGate.WaitAsync();
        try { await DisposeProcessAsync(); }
        finally { _disposeGate.Release(); }
    }

    private async ValueTask DisposeProcessAsync()
    {
        var process = _process;
        if (process is null) return;

        var disposal = Stopwatch.StartNew();
        lock (_exitGate) _disposing = true;
        // Give a server that received exit time to finish before terminating a wedged wrapper and its children.
        try
        {
            await process.WaitForExitAsync().WaitAsync(LaunchedServerGuard.ExitTimeout);
        }
        catch (TimeoutException)
        {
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
                        Notice?.Invoke(this, new TransportNotice(TransportNoticeKind.Lifecycle, detail));
                        _logger.LogInformation("[{Server}] {Detail}", _serverId, detail);
                    }
                    if (!_endedAfterShutdown)
                    {
                        _logger.LogInformation("[{Server}] Language server process killed after waiting {Timeout:g} for exit.",
                            _serverId, LaunchedServerGuard.ExitTimeout);
                        NoteChannel("process killed after waiting for exit");
                    }
                }
            }
            catch { /* already gone */ }
            try { await process.WaitForExitAsync().WaitAsync(LaunchedServerGuard.ReapTimeout(disposal)); } catch { /* best effort */ }
        }
        // Process queries can wait on Windows; never hold the exit callback's gate over them.
        var hasExited = process.HasExited;
        var code = ExitCode();
        lock (_exitGate)
        {
            if (hasExited) ReportExit(code);
            _process = null;
        }
        process.Exited -= OnProcessExited;
        process.Dispose();

        _job?.Dispose();
        _job = null;
    }
}
