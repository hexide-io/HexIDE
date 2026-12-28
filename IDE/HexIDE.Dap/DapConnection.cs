using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;

namespace HexIDE.Dap;

/// <summary>
/// One DAP connection over owned streams. Reads start immediately. A full Events queue pauses stream reading.
/// Its single consumer must keep draining while DAP requests are pending: a response can follow queued events.
/// No UI dispatch, process ownership, handshake policy or automatic retry is hidden in this wire layer.
/// </summary>
public sealed class DapConnection : IAsyncDisposable
{
    private sealed record Pending(string Command, TaskCompletionSource<DapResponse> Reply);
    private readonly Stream _input;
    private readonly Stream _output;
    private readonly DapConnectionOptions _options;
    private readonly DapFraming _framing;
    private readonly DapCapture? _capture;
    private readonly object _sync = new();
    private readonly Dictionary<int, Pending> _pending = [];
    private readonly SemaphoreSlim _writer = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Channel<DapEvent> _events;
    private readonly Task<Exception?> _reader;
    private bool _closed;
    private Exception? _failure;
    private int _sequence;
    private long _lastMessage;
    // #4580 measured debugpy 1.8.22 sending its trailing event immediately, but waiting for stdin EOF
    // before ending stdout. Give it 250 ms of quiet, bounded by the caller's drain timeout.
    private static readonly TimeSpan DisconnectQuietWindow = TimeSpan.FromMilliseconds(250);
    // How long a connection that can no longer be written to is still read (#8355). An adapter that has gone closes its output,
    // which ends the reading at once, so this bounds only one that closed its input and lives on.
    private static readonly TimeSpan ReadAfterFailedWrite = TimeSpan.FromSeconds(2);

    /// <param name="input">Adapter output; must support cancellation or be unblocked by disposal.</param>
    /// <param name="output">Adapter input; must support cancellation or be unblocked by disposal.</param>
    /// <param name="options">Limits copied at construction. Streams are owned after successful construction.</param>
    public DapConnection(Stream input, Stream output, DapConnectionOptions? options = null, DapCapture? capture = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (!input.CanRead || !output.CanWrite) throw new ArgumentException("DAP requires readable input and writable output.");
        _options = options ?? new();
        _options.Validate();
        (_input, _output) = (input, output);
        _capture = capture;
        _framing = new(input, _options, capture);
        _events = Channel.CreateBounded<DapEvent>(new BoundedChannelOptions(_options.EventCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleWriter = false, // The delivery barrier writes alongside the wire reader.
            AllowSynchronousContinuations = false,
        });
        _capture?.Note("DAP connection opened.");
        _reader = Task.Run(ReadLoopAsync);
    }

    /// <summary>Ordered event stream; use one consumer. Completion carries the connection's failure, if any.</summary>
    public ChannelReader<DapEvent> Events => _events.Reader;

    /// <summary>Completes when input handling ends: null for local disposal, otherwise the cause of closure.</summary>
    public Task<Exception?> Completion => _reader;

    /// <summary>
    /// Sends one request and returns its successful response, preserving all JSON fields. An unsuccessful response
    /// raises DapRequestException. Timeout/cancellation abandons the local wait; it does not undo execution remotely.
    /// Cancellation during a write closes the connection because a partial frame cannot be reused safely.
    /// Connection shutdown fails requests with IOException, including disposal during an in-flight write.
    /// </summary>
    /// <param name="requestTimeout">Deadline for this request; null uses the connection default.</param>
    public async Task<DapResponse> RequestAsync(string command, JsonElement? arguments = null,
        CancellationToken cancellationToken = default, TimeSpan? requestTimeout = null) =>
        (await RequestCoreAsync(command, arguments, cancellationToken, requestTimeout, quietTimeout: null).ConfigureAwait(false))!;

    internal Task<DapResponse?> RequestUntilQuietAsync(string command, JsonElement arguments, TimeSpan quietTimeout,
        CancellationToken token)
    {
        if (quietTimeout <= TimeSpan.Zero || quietTimeout.TotalMilliseconds > uint.MaxValue - 1)
            throw new ArgumentOutOfRangeException(nameof(quietTimeout));
        return RequestCoreAsync(command, arguments, token, requestTimeout: null, quietTimeout);
    }

    internal void CaptureNote(string detail) => _capture?.Note(detail);

    private async Task<DapResponse?> RequestCoreAsync(string command, JsonElement? arguments,
        CancellationToken cancellationToken, TimeSpan? requestTimeout, TimeSpan? quietTimeout)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        if (arguments is { ValueKind: not JsonValueKind.Object })
            throw new ArgumentException("DAP arguments must be a JSON object or omitted.", nameof(arguments));
        var timeout = requestTimeout ?? _options.RequestTimeout;
        if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > uint.MaxValue - 1)
            throw new ArgumentOutOfRangeException(nameof(requestTimeout));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        deadline.CancelAfter(timeout);
        var token = deadline.Token;
        var reply = new TaskCompletionSource<DapResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sequence = 0;
        long? sentAt = null;
        // Cancellation completes the same task as a response or connection failure; none is left unobserved.
        using var registration = token.Register(() => reply.TrySetCanceled(token));
        try
        {
            await _writer.WaitAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                lock (_sync)
                {
                    ThrowIfClosed();
                    if (_pending.Count >= _options.MaximumPendingRequests)
                        throw new InvalidOperationException("Too many pending DAP requests.");
                    sequence = checked(++_sequence);
                    _pending.Add(sequence, new(command, reply));
                }
                var body = DapFraming.Serialize(writer =>
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("seq", sequence);
                    writer.WriteString("type", "request");
                    writer.WriteString("command", command);
                    if (arguments is { } args) { writer.WritePropertyName("arguments"); args.WriteTo(writer); }
                    writer.WriteEndObject();
                });
                if (body.Length > _options.MaximumMessageBytes)
                    throw new ArgumentException("DAP request exceeds the configured message limit.", nameof(arguments));
                await WriteAsync(body, token).ConfigureAwait(false);
                if (quietTimeout is not null) sentAt = Stopwatch.GetTimestamp();
            }
            finally { _writer.Release(); }
            var response = quietTimeout is { } quiet && sentAt is { } sent
                ? await WaitForReplyUntilQuietAsync(reply, sent, quiet, token).ConfigureAwait(false)
                : await reply.Task.ConfigureAwait(false);
            if (!response.Success) throw new DapRequestException(response);
            return response;
        }
        catch (ObjectDisposedException ex) when (_lifetime.IsCancellationRequested)
        {
            throw new IOException("DAP connection is closed.", ex);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            lock (_sync) ThrowIfClosed();
            if (sentAt is not null) return null;
            throw new TimeoutException($"Debug adapter did not complete '{command}' within {timeout}.");
        }
        finally
        {
            lock (_sync) _pending.Remove(sequence);
            _capture?.EndRequest(sequence, cancellationToken.IsCancellationRequested);
            // A send can fail before awaiting the reply while closure faults it concurrently.
            if (reply.Task.IsFaulted) _ = reply.Task.Exception;
        }
    }

    private async Task<DapResponse> WaitForReplyUntilQuietAsync(TaskCompletionSource<DapResponse> reply, long sentAt,
        TimeSpan quietTimeout, CancellationToken token)
    {
        while (!reply.Task.IsCompleted)
        {
            var remaining = quietTimeout - Stopwatch.GetElapsedTime(Math.Max(sentAt, Interlocked.Read(ref _lastMessage)));
            if (remaining <= TimeSpan.Zero)
            {
                reply.TrySetCanceled(token);
                break;
            }
            try { return await reply.Task.WaitAsync(remaining).ConfigureAwait(false); }
            catch (TimeoutException) { }
        }
        return await reply.Task.ConfigureAwait(false);
    }

    /// <summary>Enqueues a local barrier behind events already read, for the final consumer to acknowledge.</summary>
    public async Task QueueDeliveryBarrierAsync()
    {
        // After a failed write, more may still be read than has been: only the end of the reading is past all of it (#8355).
        lock (_sync) ThrowIfClosed();
        var delivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _events.Writer.WriteAsync(new(0, "", JsonSerializer.SerializeToElement(new { }))
            { DeliveryBarrier = delivered }, _lifetime.Token).ConfigureAwait(false);
        await delivered.Task.WaitAsync(_lifetime.Token).ConfigureAwait(false);
    }

    private void ThrowIfClosed()
    {
        if (_closed || _failure is not null) throw new IOException("DAP connection is closed.", _failure);
    }

    private async Task WriteAsync(byte[] body, CancellationToken token)
    {
        // Record before writing: an adapter can answer before WriteAsync resumes. Paired requests must
        // already be in the log. This records an attempt; a failed write is explicitly noted below.
        _capture?.Frame(body, sent: true);
        try { await DapFraming.WriteAsync(_output, body, token).ConfigureAwait(false); }
        catch (Exception ex)
        {
            var failure = new IOException("Writing a DAP frame failed; the connection cannot be reused.", ex);
            if (ex is IOException && !ReferenceEquals(_input, _output)) StopWriting(failure);
            else Close(failure);
            throw;
        }
    }

    // An adapter that has gone breaks the pipe it read from, while what it wrote before it went is still in the other one, such as
    // that the program has ended, or why the launch was refused. So nothing more is written, and that is read first (#8355).
    private void StopWriting(IOException failure)
    {
        lock (_sync)
        {
            if (_closed || _failure is not null) return;
            _failure = failure;
        }
        _ = CloseAfterReadingAsync(failure);
    }

    private async Task CloseAfterReadingAsync(IOException failure)
    {
        try { await Task.Delay(ReadAfterFailedWrite, _lifetime.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { } // The reading has ended, and closed the connection.
        Close(failure);
    }

    private async Task<Exception?> ReadLoopAsync()
    {
        byte[]? unclassified = null;
        try
        {
            while (true)
            {
                var (message, bytes) = await _framing.ReadAsync(_lifetime.Token).ConfigureAwait(false);
                Interlocked.Exchange(ref _lastMessage, Stopwatch.GetTimestamp());
                unclassified = bytes;
                void RecordFrame()
                {
                    _capture?.Frame(bytes, sent: false, message);
                    unclassified = null;
                }
                var sequence = Number(message, "seq");
                switch (Text(message, "type"))
                {
                    case "response":
                        var request = Number(message, "request_seq");
                        var command = Text(message, "command");
                        if (!message.TryGetProperty("success", out var success) ||
                            success.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                            throw new InvalidDataException("DAP response has no boolean success field.");
                        Pending? pending;
                        lock (_sync) _pending.TryGetValue(request, out pending);
                        // A late reply to a locally cancelled request is harmless and cannot complete another request.
                        if (pending is not null && pending.Command != command)
                            throw new InvalidDataException("DAP response command does not match its request.");
                        RecordFrame();
                        if (pending is null) break;
                        pending.Reply.TrySetResult(new(sequence, request, command, success.GetBoolean(), message));
                        break;
                    case "event":
                        var name = Text(message, "event");
                        RecordFrame();
                        await _events.Writer.WriteAsync(new(sequence, name, message), _lifetime.Token).ConfigureAwait(false);
                        break;
                    case "request":
                        var reverseCommand = Text(message, "command");
                        RecordFrame();
                        // One that can't be answered, as the adapter reads no more, doesn't end the reading of what else it said.
                        try { await RejectReverseRequestAsync(sequence, reverseCommand).ConfigureAwait(false); }
                        catch (IOException) when (HasStoppedWriting()) { }
                        break;
                    default:
                        throw new InvalidDataException("Unknown DAP message type.");
                }
            }
        }
        catch (Exception ex)
        {
            if (unclassified is { } bytes) _capture?.InvalidFrame(bytes, "Invalid DAP envelope: " + ex.Message);
            Close(ex);
        }
        lock (_sync) return _failure;
    }

    private async Task RejectReverseRequestAsync(int request, string command)
    {
        // Do not advertise reverse-request capabilities (e.g. runInTerminal) until a host implements them.
        // An unexpected request still gets a response, so the adapter is not left waiting indefinitely.
        await _writer.WaitAsync(_lifetime.Token).ConfigureAwait(false);
        try
        {
            int sequence;
            lock (_sync) { ThrowIfClosed(); sequence = checked(++_sequence); }
            var body = DapFraming.Serialize(writer =>
            {
                writer.WriteStartObject();
                writer.WriteNumber("seq", sequence);
                writer.WriteString("type", "response");
                writer.WriteNumber("request_seq", request);
                writer.WriteString("command", command);
                writer.WriteBoolean("success", false);
                writer.WriteString("message", "HexIDE does not support adapter-initiated requests on this connection.");
                writer.WriteEndObject();
            });
            if (body.Length > _options.MaximumMessageBytes)
                throw new InvalidDataException("DAP reverse-request response exceeds the configured message limit.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            deadline.CancelAfter(_options.RequestTimeout);
            await WriteAsync(body, deadline.Token).ConfigureAwait(false);
        }
        finally { _writer.Release(); }
    }

    private static string Text(JsonElement message, string field) =>
        message.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String &&
        value.GetString() is { Length: > 0 } text ? text
            : throw new InvalidDataException($"DAP message has no nonempty '{field}' string.");

    private static int Number(JsonElement message, string field) =>
        message.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var number) && number >= 0 ? number
            : throw new InvalidDataException($"DAP message has no valid '{field}' integer.");

    private bool HasStoppedWriting()
    {
        lock (_sync) return !_closed && _failure is not null;
    }

    private void Close(Exception? failure)
    {
        lock (_sync)
        {
            if (_closed) return;
            _closed = true;
            // A write that failed first is the cause, and not the end of the input that was read after it.
            failure = _failure ??= failure;
            foreach (var pending in _pending.Values)
                pending.Reply.TrySetException(new IOException("DAP connection closed before its response arrived.", failure));
            _pending.Clear();
            _events.Writer.TryComplete(failure);
        }
        _capture?.Closed(failure);
        _lifetime.Cancel();
        // Disposal also unblocks streams whose cancellation support is limited (e.g. process pipes).
        try { _input.Dispose(); } catch (IOException) { }
        if (!ReferenceEquals(_input, _output))
            try { _output.Dispose(); } catch (IOException) { }
    }

    public async ValueTask DisposeAsync()
    {
        Close(null);
        await _reader.ConfigureAwait(false);
    }

    /// <summary>
    /// Waits for bounded quiet before ending what this side sends, then goes on reading what the adapter writes until it
    /// closes its output or <paramref name="drain"/> passes; then closes the connection. An adapter may write after its
    /// last response: debugpy answers <c>disconnect</c> and then sends a <c>debugpySockets</c> event. Closing the read
    /// side on the response made that write fail with a broken pipe, and debugpy exit 1 (#3894).
    /// </summary>
    public async Task CloseAfterDrainAsync(TimeSpan drain)
    {
        // A duplex stream can't be half-closed, so it closes as before.
        if (!ReferenceEquals(_input, _output))
        {
            // Mitigate debugpy's race: it writes after its disconnect response and fails if stdin ends
            // in between (#4580, #3894). DAP has no "done writing" signal, so quiet is only a mitigation.
            var started = Stopwatch.GetTimestamp();
            while (!_reader.IsCompleted)
            {
                var quietRemaining = DisconnectQuietWindow - Stopwatch.GetElapsedTime(
                    Math.Max(started, Interlocked.Read(ref _lastMessage)));
                var boundRemaining = drain - Stopwatch.GetElapsedTime(started);
                if (quietRemaining <= TimeSpan.Zero || boundRemaining <= TimeSpan.Zero) break;
                var wait = quietRemaining < boundRemaining ? quietRemaining : boundRemaining;
                try { await _reader.WaitAsync(wait).ConfigureAwait(false); }
                catch (TimeoutException) { }
            }
            await _writer.WaitAsync().ConfigureAwait(false);
            try { _output.Dispose(); }
            catch (IOException) { }
            finally { _writer.Release(); }
            try { await _reader.WaitAsync(drain).ConfigureAwait(false); }
            catch (TimeoutException) { }
        }
        await DisposeAsync().ConfigureAwait(false);
    }
}
