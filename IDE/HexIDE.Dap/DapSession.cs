using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading.Channels;

namespace HexIDE.Dap;

public enum DapSessionState { Created, Starting, Running, Stopped, Ended, Faulted }
public enum DapDisconnectOutcome { Answered, UnansweredAfterTermination, UnansweredBeforeTermination }

/// <summary>A stop identity, scoped to one session. Never apply inspection replies across these identities.</summary>
public sealed record DapStop(Guid SessionId, long Generation, int? ThreadId, string Reason)
{
    // A refused resume expires inspection handles without becoming a new source-reveal location.
    public long NavigationGeneration { get; init; } = Generation;
    /// <summary>
    /// What the adapter says of the stop, for a person to read; null when it says nothing. At an error, adapters differ in which
    /// of the two has its name and which its message (#8922).
    /// </summary>
    public string? Text { get; init; }
    /// <inheritdoc cref="Text"/>
    public string? Description { get; init; }
}
/// <summary>ResumePending invalidates requests while consumers retain the last displayed inspection.</summary>
public sealed record DapSessionSnapshot(DapSessionState State, DapStop? Stop, Exception? Failure, bool ResumePending = false);
public sealed record DapSessionUpdate(DapSessionSnapshot Snapshot, DapEvent? Event);
public sealed record DapSourceBreakpoints(string Path, IReadOnlyList<int> Lines)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Condition { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? HitCondition { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? LogMessage { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<int, string> HitConditions { get; init; } = new Dictionary<int, string>();
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<int, string> LogMessages { get; init; } = new Dictionary<int, string>();
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<int, string> Conditions { get; init; } = new Dictionary<int, string>();
}

/// <summary>
/// Owns a connection (optionally its process), consumes its events, and coordinates one launch.
/// Consume Updates on one background reader and dispatch UI work yourself. A full queue pauses event reading;
/// the reader must never await a DAP response before taking its next update, since replies can follow events. Inspection results
/// must still be checked with IsCurrent at the point they are applied to the UI.
/// </summary>
public sealed class DapSession : IAsyncDisposable
{
    private readonly DapConnection _connection;
    private readonly IAsyncDisposable _owner;
    private readonly object _sync = new();
    private readonly SemaphoreSlim _commands = new(1, 1);
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Channel<DapSessionUpdate> _updates;
    private readonly TimeSpan _startupTimeout;
    // How long a disconnect goes on reading an adapter process's output after its reply; null for a bare connection,
    // whose stream may never close. A process's output ends when it exits (#3894).
    private TimeSpan? DisconnectDrain { get; init; }
    private readonly Task _events;
    private Task? _dispose;
    private readonly CancellationTokenSource _lifetime = new();
    private Task _publication = Task.CompletedTask;
    private long _generation;
    private bool _terminated;
    private DapDisconnectOutcome? _disconnectOutcome;
    private DapSessionSnapshot _snapshot = new(DapSessionState.Created, null, null);
    private JsonElement _capabilities = JsonSerializer.SerializeToElement(new { });

    public DapSession(DapConnection connection, TimeSpan? startupTimeout = null, int updateCapacity = 256)
        : this(connection, connection, startupTimeout, updateCapacity) { }

    private DapSession(DapConnection connection, IAsyncDisposable owner, TimeSpan? startupTimeout, int updateCapacity)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(updateCapacity);
        _startupTimeout = startupTimeout ?? TimeSpan.FromSeconds(60);
        if (_startupTimeout <= TimeSpan.Zero || _startupTimeout.TotalMilliseconds > uint.MaxValue - 1)
            throw new ArgumentOutOfRangeException(nameof(startupTimeout));
        (_connection, _owner) = (connection, owner);
        _updates = Channel.CreateBounded<DapSessionUpdate>(updateCapacity);
        _events = Task.Run(ReadEventsAsync);
    }

    public static DapSession Start(DapProcessOptions options)
    {
        var process = DapProcess.Start(options);
        return new(process.Connection, process, null, 256)
            { ProcessCompletion = process.Completion, DisconnectDrain = options.ShutdownTimeout };
    }

    public Guid Id { get; } = Guid.NewGuid();
    public DapSessionSnapshot Snapshot { get { lock (_sync) return _snapshot; } }
    public JsonElement Capabilities { get { lock (_sync) return _capabilities; } }
    public ChannelReader<DapSessionUpdate> Updates => _updates.Reader;
    public Task Completion => _events;
    public Task<DapProcessResult>? ProcessCompletion { get; private init; }
    // #6222 measured a slowest disconnect reply of 33 ms (netcoredbg 3.2.0-1092 while stopped).
    public TimeSpan DisconnectReplyTimeout { get; init; } = TimeSpan.FromSeconds(1);
    public DapDisconnectOutcome? DisconnectOutcome { get { lock (_sync) return _disconnectOutcome; } }
    public bool IsCurrent(DapStop stop) { lock (_sync) return _snapshot.Stop == stop && stop.SessionId == Id; }

    /// <summary>One-based lines and columns, native source paths. Launch arguments are adapter-specific.</summary>
    public async Task<IReadOnlyList<DapResponse>> LaunchAsync(string adapterId, JsonElement arguments,
        IReadOnlyList<DapSourceBreakpoints> breakpoints, CancellationToken cancellationToken = default,
        IReadOnlyList<string>? exceptionFilters = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adapterId);
        if (arguments.ValueKind != JsonValueKind.Object) throw new ArgumentException("Launch arguments must be an object.", nameof(arguments));
        ArgumentNullException.ThrowIfNull(breakpoints);
        // Copy caller-owned collections before the first await.
        var sources = breakpoints.Select(source => source with
        {
            Lines = source.Lines.ToArray(),
            Conditions = new Dictionary<int, string>(source.Conditions),
            HitConditions = new Dictionary<int, string>(source.HitConditions),
            LogMessages = new Dictionary<int, string>(source.LogMessages),
        }).ToArray();
        foreach (var source in sources)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(source.Path);
            if (source.Lines.Any(line => line < 1)) throw new ArgumentOutOfRangeException(nameof(breakpoints));
        }
        lock (_sync)
        {
            if (_snapshot.State != DapSessionState.Created) throw new InvalidOperationException("A session can launch only once.");
            Change(DapSessionState.Starting);
        }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_startupTimeout);
        var token = deadline.Token;
        Task<DapResponse>? launch = null;
        var replies = new List<DapResponse>();
        try
        {
            var initialize = await Request("initialize", new { clientID = "hexide", adapterID = adapterId,
                linesStartAt1 = true, columnsStartAt1 = true, pathFormat = "path", supportsInvalidatedEvent = true }, token).ConfigureAwait(false);
            lock (_sync) _capabilities = initialize.Body ?? JsonSerializer.SerializeToElement(new { });
            // Some adapters answer launch only AFTER configurationDone. Never await it before configuration.
            launch = _connection.RequestAsync("launch", arguments, token);
            var ready = _initialized.Task.WaitAsync(token);
            if (await Task.WhenAny(ready, launch).ConfigureAwait(false) == launch)
                await launch.ConfigureAwait(false); // observe an early refusal immediately
            await ready.ConfigureAwait(false);
            async Task<DapResponse> Configure(string command, object configuration)
            {
                if (launch.IsCompleted) await launch.ConfigureAwait(false);
                using var pendingCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
                var pending = Request(command, configuration, pendingCancellation.Token);
                try
                {
                    await Task.WhenAny(pending, launch).ConfigureAwait(false);
                    if (launch.IsCompleted) await launch.ConfigureAwait(false);
                    return await pending.ConfigureAwait(false);
                }
                catch
                {
                    // Settle the abandoned request without replacing the launch refusal.
                    pendingCancellation.Cancel();
                    try { await pending.ConfigureAwait(false); } catch { }
                    throw;
                }
            }

            // mock-debug reads the legacy lines field when setting breakpoints (#6219).
            foreach (var source in sources)
                replies.Add(await Configure("setBreakpoints", new { source = new { path = source.Path }, lines = source.Lines,
                    breakpoints = BreakpointArguments(source.Lines, source.Conditions, source.HitConditions, source.LogMessages, source.Condition, source.HitCondition, source.LogMessage) }).ConfigureAwait(false));
            if (DapExceptionFilters.Choose(Capabilities, exceptionFilters).Send is { } filters)
                await Configure("setExceptionBreakpoints", new { filters }).ConfigureAwait(false);
            lock (_sync)
                if (_snapshot.State == DapSessionState.Starting) Change(DapSessionState.Running);
            if (Supports("supportsConfigurationDoneRequest"))
                await Configure("configurationDone", new { }).ConfigureAwait(false);
            await launch.ConfigureAwait(false);
            if (Snapshot.State == DapSessionState.Faulted)
                throw new IOException("Debug session failed during startup.", Snapshot.Failure);
            return replies;
        }
        catch (Exception exception)
        {
            var failure = await RefusalBehindAsync(exception, launch).ConfigureAwait(false);
            // An adapter that says the program has ended, and goes, before its last request reached it didn't fail (#8355). Whoever sees
            // the end may cancel this start before the request has failed, and that is no failure either.
            var ended = failure is IOException or OperationCanceledException && await HasEndedAsync(failure, token).ConfigureAwait(false);
            if (ended && failure is IOException) return replies;
            if (!ended) Fail(failure);
            await DisposeAsync().ConfigureAwait(false);
            if (launch is not null) { try { await launch.ConfigureAwait(false); } catch { /* original failure wins */ } }
            if (!ReferenceEquals(failure, exception)) ExceptionDispatchInfo.Throw(failure);
            throw;
        }
    }

    /// <summary>
    /// The launch's refusal, where <paramref name="exception"/> is only what came after it. An adapter can refuse a launch and say it has
    /// ended in one write. Whoever sees the end cancels this start, and the configuration request still waiting can be cancelled before
    /// the refusal, read first, has reached the launch's own task (#7683).
    /// </summary>
    private static async Task<Exception> RefusalBehindAsync(Exception exception, Task<DapResponse>? launch)
    {
        // What cancels the start, or closes the connection, finishes the launch as well, so this wait ends.
        if (launch is null || exception is not (OperationCanceledException or IOException)) return exception;
        try { await launch.ConfigureAwait(false); }
        catch (DapRequestException refusal) { return refusal; }
        catch { /* It has no reason of its own. */ }
        return exception;
    }

    /// <summary>
    /// Whether the adapter has said that the program ended, asked where a request came to nothing. After a write that failed the connection
    /// is closed or closing, so all the adapter said is read first. Nothing is waited for after a cancel: seeing the program end can be
    /// what cancelled it.
    /// </summary>
    private async Task<bool> HasEndedAsync(Exception request, CancellationToken token)
    {
        if (request is IOException)
        {
            try { await _events.WaitAsync(token).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        lock (_sync) return _terminated && _snapshot.State == DapSessionState.Ended;
    }

    /// <summary>Waits for the update consumer to deliver all events read before this call.</summary>
    public async Task WaitForDeliveryAsync()
    {
        try
        {
            var delivered = _connection.QueueDeliveryBarrierAsync();
            if (await Task.WhenAny(delivered, Completion).ConfigureAwait(false) != delivered)
                throw new IOException("Debug session ended before updates were delivered.");
            await delivered.ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or System.Threading.Channels.ChannelClosedException)
        {
            throw new IOException("Debug session ended before updates were delivered.", exception);
        }
    }

    public bool Supports(string capability) => Capabilities.TryGetProperty(capability, out var value) && value.ValueKind == JsonValueKind.True;

    public Task<DapResponse> ThreadsAsync(DapStop stop, CancellationToken token = default) => Inspect(stop, "threads", new { }, token);
    public Task<DapResponse> ThreadsAsync(CancellationToken token = default)
    {
        if (Snapshot.State is not (DapSessionState.Running or DapSessionState.Stopped))
            throw new InvalidOperationException("The debug session is not active.");
        return Request("threads", new { }, token);
    }
    public Task<DapResponse> StackTraceAsync(DapStop stop, int threadId, CancellationToken token = default) => Inspect(stop, "stackTrace", new { threadId }, token);
    public Task<DapResponse> ScopesAsync(DapStop stop, int frameId, CancellationToken token = default) => Inspect(stop, "scopes", new { frameId }, token);
    public Task<DapResponse> VariablesAsync(DapStop stop, int variablesReference, CancellationToken token = default) => Inspect(stop, "variables", new { variablesReference }, token);

    /// <summary>Replace one source's entire set, including an empty set to clear it, while running or stopped. A <paramref name="temporaryLine"/> goes after the set with no condition, for Run To Cursor.</summary>
    public Task<DapResponse> SetBreakpointsAsync(string path, IReadOnlyList<int> lines, CancellationToken token = default,
        IReadOnlyDictionary<int, string>? conditions = null, int? temporaryLine = null,
        IReadOnlyDictionary<int, string>? hitConditions = null, IReadOnlyDictionary<int, string>? logMessages = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(lines);
        var copy = lines.ToArray();
        if (temporaryLine is < 1) throw new ArgumentOutOfRangeException(nameof(temporaryLine));
        if (copy.Any(line => line < 1)) throw new ArgumentOutOfRangeException(nameof(lines));
        if (Snapshot.State is not (DapSessionState.Running or DapSessionState.Stopped))
            throw new InvalidOperationException("The debug session is not active.");
        var breakpoints = BreakpointArguments(copy, conditions, hitConditions, logMessages);
        if (temporaryLine is { } target)
        {
            copy = [.. copy, target];
            breakpoints = [.. breakpoints, new { line = target }];
        }
        return Request("setBreakpoints", new { source = new { path }, lines = copy, breakpoints }, token);
    }

    private object[] BreakpointArguments(IReadOnlyList<int> lines, IReadOnlyDictionary<int, string>? conditions,
        IReadOnlyDictionary<int, string>? hitConditions, IReadOnlyDictionary<int, string>? logMessages,
        string? condition = null, string? hitCondition = null, string? logMessage = null) =>
        lines.Select(line =>
        {
            var fields = new Dictionary<string, object> { ["line"] = line };
            Add("condition", "supportsConditionalBreakpoints", condition ?? conditions?.GetValueOrDefault(line));
            Add("hitCondition", "supportsHitConditionalBreakpoints", hitCondition ?? hitConditions?.GetValueOrDefault(line));
            Add("logMessage", "supportsLogPoints", logMessage ?? logMessages?.GetValueOrDefault(line));
            return (object)fields;

            void Add(string field, string capability, string? value)
            {
                if (value is not null && Supports(capability)) fields[field] = value;
            }
        }).ToArray();

    /// <summary>Replaces the exception filters while the program runs or is stopped, with ones the adapter offers (#8925).</summary>
    public Task<DapResponse> SetExceptionFiltersAsync(IReadOnlyList<string> filters, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(filters);
        if (Snapshot.State is not (DapSessionState.Running or DapSessionState.Stopped))
            throw new InvalidOperationException("The debug session is not active.");
        return Request("setExceptionBreakpoints", new { filters }, token);
    }

    /// <summary>Execute adapter-specific Immediate syntax in a stopped frame. REPL evaluation may have side effects.</summary>
    public Task<DapResponse> EvaluateAsync(DapStop stop, int frameId, string expression, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return Inspect(stop, "evaluate", new { expression, frameId, context = "repl" }, token);
    }

    /// <summary>Evaluate an expression for the Watches window, preserving adapter result metadata.</summary>
    public Task<DapResponse> EvaluateWatchAsync(DapStop stop, int frameId, string expression, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return Inspect(stop, "evaluate", new { expression, frameId, context = "watch" }, token);
    }

    /// <summary>Automatic data tips require the adapter's explicit hover capability.</summary>
    public Task<DapResponse> EvaluateHoverAsync(DapStop stop, int frameId, string expression, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (!Supports("supportsEvaluateForHovers"))
            throw new InvalidOperationException("The adapter does not support hover evaluation.");
        return Inspect(stop, "evaluate", new { expression, frameId, context = "hover" }, token);
    }

    /// <summary>What stopped the program at an exception stop. Sent only to an adapter that advertises it.</summary>
    public Task<DapResponse> ExceptionInfoAsync(DapStop stop, int threadId, CancellationToken token = default)
    {
        if (!Supports("supportsExceptionInfoRequest"))
            throw new InvalidOperationException("The adapter does not support the exceptionInfo request.");
        return Inspect(stop, "exceptionInfo", new { threadId }, token);
    }

    /// <summary>
    /// Asks the adapter to end the program, which it reports with a terminated event; the session stays open for the
    /// disconnect that follows. Sent only to an adapter that advertises it: otherwise end the program with
    /// <see cref="DisconnectAsync"/>.
    /// </summary>
    public async Task TerminateAsync(CancellationToken token = default)
    {
        if (!Supports("supportsTerminateRequest"))
            throw new InvalidOperationException("The adapter does not support the terminate request.");
        await Request("terminate", new { }, token).ConfigureAwait(false);
    }

    private async Task<DapResponse> Inspect(DapStop stop, string command, object arguments, CancellationToken token)
    {
        CheckStop(stop);
        var reply = await Request(command, arguments, token).ConfigureAwait(false);
        CheckStop(stop);
        return reply;
    }

    private void CheckStop(DapStop stop)
    {
        if (!IsCurrent(stop)) throw new InvalidOperationException("This inspection belongs to an expired debug stop.");
    }

    public async Task SetNextStatementAsync(DapStop stop, string path, int line, int threadId, CancellationToken token = default)
    {
        if (!Supports("supportsGotoTargetsRequest")) throw new InvalidOperationException("The adapter does not support goto targets.");
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(line, 1);
        var reply = await Inspect(stop, "gotoTargets", new { source = new { path }, line }, token).ConfigureAwait(false);
        var targets = reply.Body!.Value.GetProperty("targets");
        if (targets.GetArrayLength() == 0)
            throw new DapRequestException(reply);
        await ResumeCoreAsync(stop, "goto", new { threadId, targetId = targets[0].GetProperty("id").GetInt32() }, token).ConfigureAwait(false);
    }

    /// <summary>Only continue/next/stepIn/stepOut. Invalidates inspection before sending, including adapters without continued events.</summary>
    public async Task ResumeAsync(DapStop stop, string command, int threadId, CancellationToken token = default)
    {
        if (command is not ("continue" or "next" or "stepIn" or "stepOut")) throw new ArgumentException("Not a resume command.", nameof(command));
        await ResumeCoreAsync(stop, command, new { threadId }, token).ConfigureAwait(false);
    }

    private async Task ResumeCoreAsync(DapStop stop, string command, object arguments, CancellationToken token)
    {
        await _commands.WaitAsync(token).ConfigureAwait(false);
        long generation = 0;
        try
        {
            lock (_sync)
            {
                CheckStop(stop);
                token.ThrowIfCancellationRequested();
                Change(DapSessionState.Running, resumePending: true);
                generation = _generation;
            }
            try { await Request(command, arguments, token).ConfigureAwait(false); }
            catch (DapRequestException)
            {
                lock (_sync)
                    if (_generation == generation && _snapshot.State == DapSessionState.Running)
                    {
                        // A refusal is definitive, but all previously issued inspections remain stale.
                        Change(DapSessionState.Stopped, stop with { Generation = _generation + 1 });
                    }
                throw;
            }
            catch (Exception exception)
            {
                // The program ended as it was told to go on (#8355).
                if (await HasEndedAsync(exception, token).ConfigureAwait(false)) return;
                // Cancellation/timeout cannot establish whether the adapter executed the request.
                Fail(exception);
                await DisposeAsync().ConfigureAwait(false);
                throw;
            }
            lock (_sync)
                if (_generation == generation && _snapshot.ResumePending)
                    Change(DapSessionState.Running);
            // A continued or fast stopped event wins over the response.
        }
        finally { _commands.Release(); }
    }

    public async Task PauseAsync(int threadId, CancellationToken token = default)
    {
        lock (_sync)
            if (_snapshot.State != DapSessionState.Running) throw new InvalidOperationException("The session is not running.");
        await Request("pause", new { threadId }, token).ConfigureAwait(false);
    }

    public async Task DisconnectAsync(CancellationToken token = default)
    {
        try
        {
            // End inspection before sending: pending replies can arrive before the adapter
            // acknowledges disconnect, and must fail their post-response CheckStop too.
            lock (_sync)
                if (_snapshot.State is not (DapSessionState.Ended or DapSessionState.Faulted))
                    Change(DapSessionState.Ended);
            DapResponse? reply;
            try
            {
                reply = await _connection.RequestUntilQuietAsync("disconnect",
                    JsonSerializer.SerializeToElement(new { terminateDebuggee = true }), DisconnectReplyTimeout, token).ConfigureAwait(false);
            }
            catch (DapRequestException)
            {
                lock (_sync) _disconnectOutcome = DapDisconnectOutcome.Answered;
                throw;
            }
            DapDisconnectOutcome outcome;
            lock (_sync)
            {
                outcome = reply is not null ? DapDisconnectOutcome.Answered
                    : _terminated ? DapDisconnectOutcome.UnansweredAfterTermination
                    : DapDisconnectOutcome.UnansweredBeforeTermination;
                _disconnectOutcome = outcome;
            }
            if (reply is null)
                _connection.CaptureNote(outcome == DapDisconnectOutcome.UnansweredAfterTermination
                    ? "DAP disconnect was not answered; closing the adapter's input."
                    : "DAP disconnect was not answered; closing the adapter's input. The debuggee's end was not confirmed.");
            // The reply can overtake events still passing from Events to Updates. A clean disconnect
            // drains those before disposal cancels blocked publications; consumers keep reading meanwhile.
            // An adapter process may still write after the reply, so its output is read to its end first (#3894).
            if (DisconnectDrain is { } drain) await _connection.CloseAfterDrainAsync(drain).ConfigureAwait(false);
            else await _connection.DisposeAsync().ConfigureAwait(false);
            await _events.WaitAsync(token).ConfigureAwait(false);
        }
        finally { await DisposeAsync().ConfigureAwait(false); }
    }

    private Task<DapResponse> Request(string command, object arguments, CancellationToken token) =>
        _connection.RequestAsync(command, JsonSerializer.SerializeToElement(arguments), token);

    private async Task ReadEventsAsync()
    {
        try
        {
            await foreach (var message in _connection.Events.ReadAllAsync(_lifetime.Token).ConfigureAwait(false))
            {
                Task publication;
                lock (_sync)
                {
                    if (message.Event == "terminated") _terminated = true;
                    if (message.DeliveryBarrier is not null) Publish(message);
                    else if (_snapshot.State == DapSessionState.Faulted) continue;
                    else if (_snapshot.State == DapSessionState.Ended) Publish(message);
                    else
                    {
                        switch (message.Event)
                        {
                            case "initialized": _initialized.TrySetResult(); Publish(message); break;
                            case "stopped":
                                var body = message.Body;
                                int? thread = body is { } b && b.TryGetProperty("threadId", out var id) ? id.GetInt32() : null;
                                var reason = body is { } r && r.TryGetProperty("reason", out var why) ? why.GetString() ?? "unknown" : "unknown";
                                string? Said(string name) => body is { } said && said.TryGetProperty(name, out var words)
                                    && words.ValueKind == JsonValueKind.String ? words.GetString() : null;
                                Change(DapSessionState.Stopped, new(Id, _generation + 1, thread, reason)
                                    { Text = Said("text"), Description = Said("description") }, message: message);
                                break;
                            case "invalidated" when _snapshot.Stop is { } stop:
                                // Area/thread/frame hints may narrow a refresh; our single-stop view refreshes in full.
                                Change(DapSessionState.Stopped, stop with { Generation = _generation + 1 }, message: message);
                                break;
                            case "continued": Change(DapSessionState.Running, message: message); break;
                            case "terminated": Change(DapSessionState.Ended, message: message); break;
                            default: Publish(message); break;
                        }
                    }
                    publication = _publication;
                }
                await publication.ConfigureAwait(false);
            }
            var failure = await _connection.Completion.ConfigureAwait(false);
            lock (_sync)
                if (_snapshot.State is not (DapSessionState.Ended or DapSessionState.Faulted))
                    Change(DapSessionState.Faulted, failure: failure ?? new IOException("Debug adapter closed before termination."));
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (IOException) when (Snapshot.State == DapSessionState.Ended)
        {
            // The program has already terminated, so neither the end of the adapter's output nor a write it no longer reads is a
            // failure (#8355). Raw transport diagnostics remain on ProcessCompletion.
        }
        catch (Exception exception) { Fail(exception); }
        finally
        {
            // Wake a startup waiting for initialized even when the stream closes first.
            _initialized.TrySetCanceled();
            await _owner.DisposeAsync().ConfigureAwait(false);
            await _publication.ConfigureAwait(false);
            _updates.Writer.TryComplete();
        }
    }

    private void Change(DapSessionState state, DapStop? stop = null, Exception? failure = null, DapEvent? message = null,
        bool resumePending = false)
    {
        ++_generation;
        _snapshot = new(state, stop, failure, resumePending);
        Publish(message);
    }

    private void Publish(DapEvent? message)
    {
        // Capture and order snapshots under _sync; the channel write runs outside it. The event reader
        // awaits this publication before taking another event, so the bounded queue backpressures the wire.
        _publication = PublishAsync(_publication, new(_snapshot, message));
    }

    private async Task PublishAsync(Task previous, DapSessionUpdate update)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try { await _updates.Writer.WriteAsync(update, _lifetime.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
    }

    private void Fail(Exception exception)
    {
        lock (_sync)
        {
            if (_snapshot.State == DapSessionState.Faulted) return;
            ++_generation;
            _snapshot = new(DapSessionState.Faulted, null, exception);
            Publish(null);
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_sync) return new(_dispose ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        // Start asynchronously so no owner disposal runs under the snapshot lock.
        await Task.Yield();
        lock (_sync)
        {
            if (_snapshot.State is not (DapSessionState.Ended or DapSessionState.Faulted))
            {
                ++_generation;
                _snapshot = new(DapSessionState.Ended, null, null);
                Publish(null);
            }
        }
        _lifetime.Cancel();
        await _owner.DisposeAsync().ConfigureAwait(false);
        await _events.ConfigureAwait(false);
    }
}
