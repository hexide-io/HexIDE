using System.Diagnostics;
using System.Threading.Channels;

namespace HexIDE.Conversations;

/// <summary>
/// Everything recorded about every connection, and the only thing a tap talks to.
/// </summary>
/// <remarks>
/// <b>The tap must never make the protocol wait, and the measurements are unambiguous about why.</b> A
/// capture point in this pipeline is fully in-line: twenty-five milliseconds of work per call turned ten
/// round trips into six hundred. So <see cref="Record"/> does the least possible — decide, copy, hand off —
/// and every expensive thing happens on a pump that nothing is waiting for.
///
/// <para>
/// <b>Handing off is also why sequence numbers are allocated here rather than at the tap.</b> A single
/// reader on a channel preserves the order things were written in, and the pipeline itself already
/// guarantees frames arrive in order, so numbering in the pump costs nothing and keeps the tap cheaper.
/// </para>
///
/// <para>
/// <b>Overflow drops rather than blocks.</b> A full queue means the pump is behind; waiting for it would
/// push that delay directly into the language service. The count is kept and reported, because a record
/// that quietly loses frames reads exactly like one that had fewer to lose.
/// </para>
/// </remarks>
public sealed class ConversationLog : IAsyncDisposable
{
    public ServerOutputLog Output { get; } = new();

    private sealed class Connection(CaptureLimits limits, PayloadBudget budget)
    {
        public ConversationRing Ring { get; } = new(limits);
        public PayloadStore Bodies { get; } = new(limits, budget);

        /// <summary>
        /// Whether message bodies are being retained for this connection.
        /// </summary>
        /// <remarks>
        /// Read on the RPC thread on every single frame, so it is a plain volatile field rather than
        /// anything that takes a lock. Being one frame late either way is harmless; contending with the
        /// language service is not.
        /// </remarks>
        public volatile bool Armed;

        /// <summary>Frames seen at the tap, used only to recognise the opening of a connection.</summary>
        public int Seen;

        /// <summary>
        /// The id of the client's <c>initialize</c> while its reply is awaited, so the reply is known as the
        /// handshake's. Read and written on the pump thread only.
        /// </summary>
        public string? HandshakeId;

        /// <summary>Which protocol this connection speaks, which decides the direction <c>initialized</c> comes from.</summary>
        public volatile ConversationProtocol Protocol;

        /// <summary>Requests sent and not yet answered, keyed by who started them.</summary>
        public Dictionary<(ConversationDirection Origin, string Id), (long Sequence, long StartedAt)> Outstanding { get; } = [];
    }

    private readonly record struct Pending(
        string ConnectionId,
        DateTimeOffset Timestamp,
        ConversationDirection Direction,
        ConversationEntryKind Kind,
        string? Method,
        string? CorrelationId,
        int SizeBytes,
        byte[]? Body,
        string? Detail,
        // A marker rather than an entry. The pump reads strictly in order, so a fence completing proves
        // everything written before it has been processed — which polling a queue length does not, since
        // an item can be out of the queue and still in flight.
        // Completed with the last sequence taken when the pump reached it: everything at or below it is recorded.
        TaskCompletionSource<long>? Fence = null,

        // The second marker, and it rides the queue for the same reason the fence does: clearing touches
        // per-connection state the pump owns, so doing it from a caller's thread would race the pump
        // rather than order against it. `ConnectionId` empty means every connection.
        TaskCompletionSource<int>? ClearTo = null,
        ConversationOutcome? EndOutcome = null,
        ConversationDirection? EndOrigin = null,
        bool Fault = false,
        bool AnswerDropped = false);

    private readonly CaptureLimits _limits;
    private readonly TimeProvider _clock;
    private readonly PayloadBudget _budget;
    private volatile bool _armsEveryConnection;
    private readonly Channel<Pending> _queue;
    private readonly Task _pump;
    private readonly Task _pumpGate;
    private readonly Dictionary<string, Connection> _connections = [];
    private readonly Dictionary<string, CaptureLimits>? _perConnection;
    private readonly object _connectionsLock = new();

    private long _sequence;
    private long _recorded;
    private long _queueDropped;

    /// <param name="limits">What a connection may hold when it has not overridden anything.</param>
    /// <param name="perConnection">
    /// Overrides by connection id, for the servers whose configuration asked for one.
    /// </param>
    /// <remarks>
    /// <b>Per-connection budgets rather than one pool, measured rather than assumed.</b> Over an identical
    /// twenty-edit script one server returned roughly a hundred times another's inbound bytes, almost
    /// entirely completion replies. Under a single budget the noisy server silently evicts the quiet one's
    /// history, and a single drop count reports a loss nobody can attribute to anything.
    ///
    /// <para>
    /// Overrides are clamped here as well as where they were read. Defence in depth rather than
    /// duplication: this constructor is public and a caller who never went near the configuration file can
    /// still not hand it a payload budget above the ceiling. The configuration path is the one that
    /// <em>reports</em> a correction, because that is where a person wrote the value.
    /// </para>
    /// </remarks>
    /// <param name="armEveryConnection">
    /// Arms every connection as it first appears, rather than waiting to be asked.
    /// </param>
    /// <remarks>
    /// <b>A default rather than a loop over the configured servers, and the difference matters.</b> Arming
    /// by id at startup can only reach ids somebody has already written down, and a connection is created
    /// lazily by whoever first needs one — for a server respawned after a crash, or for a registration that
    /// came from a file this process has not read. A default applies to every connection there turns out to
    /// be, which is what "arm capture at start" has to mean if it is to survive the restart-per-iteration
    /// development loop it exists for.
    ///
    /// <para>
    /// It does not make arming permanent. A connection armed this way disarms like any other; the default
    /// only decides what a connection starts as.
    /// </para>
    /// </remarks>
    public ConversationLog(
        CaptureLimits? limits = null,
        TimeProvider? clock = null,
        int queueDepth = 4096,
        IReadOnlyDictionary<string, CaptureLimits>? perConnection = null,
        bool armEveryConnection = false)
        : this(Task.CompletedTask, limits, clock, queueDepth, perConnection, armEveryConnection)
    {
    }

    /// <param name="pumpGate">
    /// The pump reads nothing until this completes. For tests that need the queue to overflow: a consumer
    /// that is merely hoped to fall behind keeps up on a fast machine, and a count of drops that depends on
    /// scheduling asserts nothing (#558).
    /// </param>
    internal ConversationLog(
        Task pumpGate,
        CaptureLimits? limits = null,
        TimeProvider? clock = null,
        int queueDepth = 4096,
        IReadOnlyDictionary<string, CaptureLimits>? perConnection = null,
        bool armEveryConnection = false)
    {
        _pumpGate = pumpGate;
        _armsEveryConnection = armEveryConnection;
        _limits = (limits ?? CaptureLimits.Default).Clamped(out var adjustments);
        Adjustments = adjustments;

        _perConnection = perConnection is null
            ? null
            : perConnection.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Clamped(out _),
                StringComparer.Ordinal);
        _clock = clock ?? TimeProvider.System;
        _budget = new PayloadBudget(_limits.GlobalPayloadBytes);

        _queue = Channel.CreateBounded<Pending>(new BoundedChannelOptions(queueDepth)
        {
            // `Wait` paired with `TryWrite`, which is NOT the obvious combination and is the correct one.
            //
            // `DropWrite` sounds like what is wanted and is a trap: it discards the item and reports
            // SUCCESS, so a drop counter built on the return value can never increment and the record
            // loses frames in exactly the silent way this design forbids everywhere else. `Wait` only
            // affects the awaiting overload; `TryWrite` on a full channel returns false immediately
            // without blocking, which is both halves of what a tap needs — never wait, always know.
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
        });

        _pump = Task.Run(PumpAsync);
    }

    /// <summary>What the configured limits had to be corrected to, if anything.</summary>
    public IReadOnlyList<string> Adjustments { get; }

    /// <summary>Frames the capture could not keep up with. Never silent.</summary>
    public long QueueDropped => Interlocked.Read(ref _queueDropped);

    /// <summary>Entries appended since this capture began, including entries since evicted or cleared.</summary>
    public long Recorded => Interlocked.Read(ref _recorded);

    public CaptureLimits Limits => _limits;

    /// <summary>
    /// What one connection may hold: its own override where it has one, the shared default otherwise.
    /// </summary>
    /// <remarks>
    /// Public because an export has to state the limits a record was taken under. A reader looking at a
    /// short timeline needs to know whether it is short because little happened or because the budget for
    /// that server was small, and those two are indistinguishable without this.
    /// </remarks>
    public CaptureLimits LimitsFor(string connectionId) =>
        _perConnection is not null && _perConnection.TryGetValue(connectionId, out var own) ? own : _limits;

    /// <summary>Whether bodies are being retained for a connection.</summary>
    public bool IsArmed(string connectionId) => Of(connectionId).Armed;

    /// <summary>
    /// Says which protocol a connection speaks. A connection speaks the Language Server Protocol unless told
    /// otherwise; a debug session's capture says so before its first frame.
    /// </summary>
    /// <remarks>
    /// It decides one thing: which direction an unarmed connection keeps <c>initialized</c> from. The handshake's
    /// other names are the same in both protocols (#7115).
    /// </remarks>
    public void SetProtocol(string connectionId, ConversationProtocol protocol) => Of(connectionId).Protocol = protocol;

    /// <summary>
    /// How many frames at the start of an unarmed connection a tap copies, so the handshake among them can
    /// be kept.
    /// </summary>
    /// <remarks>
    /// Generous rather than exact. The handshake is an initialize request, its reply and an initialized
    /// notification, and a server can volunteer frames before its reply — a banner, a capability
    /// registration attempt. Counting precisely would mean recognising methods, and the copy has to be
    /// decided before a frame has been read. Only the handshake's copies are kept; the record drops the
    /// rest once it can read them (#7066).
    /// </remarks>
    public const int OpeningFrames = 8;

    /// <summary>
    /// Whether a tap should copy this frame's body: because someone armed the connection, or because the
    /// connection has only just started and the frame may be its handshake.
    /// </summary>
    /// <remarks>
    /// <b>The handshake is kept unconditionally, and it is the one exception to arming.</b> Servers start
    /// lazily, when a document of their language is first opened, so arming after the fact provably cannot
    /// reach an <c>initialize</c> that has already happened — and several of the costliest defects in this
    /// project's history turn on what that exchange contained. The cost is fixed and tiny: three frames,
    /// once per process.
    ///
    /// <para>
    /// <b>A copy is not a keep.</b> The opening also carries that first document's <c>didOpen</c>, with its
    /// whole text, and these frames used to be kept as they were copied (#7066). Now the record keeps an
    /// unarmed connection's copy only when the frame turns out to be the handshake: see
    /// <see cref="IsHandshake"/>, which reads the method once the frame has been decoded.
    /// </para>
    ///
    /// <para>
    /// The copy is decided by position rather than by method, deliberately. Recognising <c>initialize</c>
    /// here would mean reading the frame first and then deciding whether to copy it, which depends on the
    /// inbound buffer still being valid after the inner formatter has run — something nothing here has
    /// measured. Counting frames needs no such assumption.
    /// </para>
    ///
    /// <para>
    /// Called once per frame in each direction, so the count advances roughly twice per exchange. That is
    /// why the allowance is generous rather than precise.
    /// </para>
    /// </remarks>
    public bool ShouldKeepBody(string connectionId)
    {
        var connection = Of(connectionId);
        if (connection.Armed) return true;

        // Saturating, so a long-lived connection cannot roll this counter over and start capturing again.
        var seen = Interlocked.Increment(ref connection.Seen);
        if (seen > OpeningFrames) Interlocked.Exchange(ref connection.Seen, OpeningFrames + 1);
        return seen <= OpeningFrames;
    }

    /// <summary>
    /// Tells the record that this connection is being established again, so its opening counts afresh.
    /// </summary>
    /// <remarks>
    /// <b>Without this the handshake rule quietly stops applying after the first connection.</b> The
    /// allowance is a frame count, and a respawned server produces a whole new handshake against a counter
    /// that has already run out — so the one exchange the rule exists to protect would be kept on the first
    /// connection and dropped on every one after it.
    ///
    /// <para>
    /// Arming is deliberately NOT reset. It belongs to the connection rather than to the process, and a
    /// crash is what somebody armed capture to watch — taking the tool away at that moment would take it
    /// away exactly when it was about to be useful.
    /// </para>
    /// </remarks>
    public void Reconnecting(string connectionId) => Interlocked.Exchange(ref Of(connectionId).Seen, 0);

    /// <summary>
    /// Starts or stops retaining bodies for one connection.
    /// </summary>
    /// <remarks>
    /// Per connection, because several servers can be attached and a developer is nearly always chasing
    /// one of them. Arming everything would multiply the only expensive part of this for no gain.
    /// </remarks>
    public void Arm(string connectionId, bool armed)
    {
        var connection = Of(connectionId);
        if (connection.Armed == armed) return;

        connection.Armed = armed;
        ArmingChanged?.Invoke(this, connectionId);
    }

    /// <summary>
    /// Whether a connection is armed the moment it first appears.
    /// </summary>
    /// <remarks>
    /// <b>Settable, because a server that has not started cannot be armed by id.</b> Servers start on the
    /// first document of a language they claim, so the ids a person would want to arm often do not exist
    /// yet — which is the same reason the launch flag exists, and the launch flag is no use to somebody who
    /// is already running.
    ///
    /// <para>
    /// It governs connections created from here on and deliberately does not reach back: turning it on is
    /// not a claim about what has already been recorded, and turning it off must not silently disarm a
    /// connection somebody armed on purpose.
    /// </para>
    /// </remarks>
    public bool ArmsEveryConnection
    {
        get => _armsEveryConnection;
        set
        {
            if (_armsEveryConnection == value) return;

            _armsEveryConnection = value;
            ArmingChanged?.Invoke(this, null);
        }
    }

    /// <summary>
    /// Raised when arming changes: for one connection, or — with a null id — for the default.
    /// </summary>
    /// <remarks>
    /// <b>Arming has three ways in and every one of them is somebody else's.</b> The connection list has the
    /// checkbox, the automation surface has a tool, and the launch flag sets the default before anything
    /// exists. A surface that read arming once and never heard again would show a stale toggle, and a
    /// control that lies about its own state is worse than no control.
    ///
    /// <para>
    /// Raised from whichever thread armed it — an automation request is not on the user interface thread —
    /// so a subscriber that touches a view has to marshal.
    /// </para>
    /// </remarks>
    public event EventHandler<string?>? ArmingChanged;

    /// <summary>
    /// Every connection the log knows about, whether or not it currently holds anything for them.
    /// </summary>
    /// <remarks>
    /// <b>Measured need, not symmetry.</b> A caller reporting what is being recorded used to derive the
    /// list from the envelopes present, which is the same answer until somebody clears the record — and
    /// then it says there are no connections at all, while they are alive and armed. An agent that cleared
    /// a misspelled id and one that cleared a real one got the identical reply, which is the exact
    /// confusion reporting the state was meant to remove.
    /// </remarks>
    public IReadOnlyList<string> ConnectionIds
    {
        get { lock (_connectionsLock) return [.. _connections.Keys]; }
    }

    /// <summary>
    /// Discards a connection's record, or every connection's, keeping whatever was armed armed.
    /// </summary>
    /// <remarks>
    /// <b>Arming survives a clear, and separating the two is the point.</b> Arming is a decision somebody
    /// made about what to watch; the record is what has been watched so far. A loop that exercises a
    /// feature, reads the record, clears it and exercises the next one would be pointless if clearing also
    /// stopped the recording.
    ///
    /// <para>
    /// What is <em>not</em> reset is how many frames the connection has seen. The opening allowance exists
    /// because a handshake cannot be captured retrospectively, and a clear does not make a connection new
    /// again — treating it as new would hand a second opening allowance to a server that has been running
    /// for an hour.
    /// </para>
    ///
    /// <para>
    /// Ordered through the pump rather than applied in place, so it cannot race a frame being recorded.
    /// Everything written before the call is discarded; anything written after it survives.
    /// </para>
    /// </remarks>
    /// <returns>How many envelopes were discarded, so a caller can say what it did.</returns>
    public async Task<int> ClearAsync(string? connectionId = null)
    {
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            await _queue.Writer.WriteAsync(new Pending(
                connectionId ?? "", default, default, default, null, null, 0, null, null,
                ClearTo: done)).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            // The log is going away and disposal clears everything anyway.
            return 0;
        }

        return await done.Task.ConfigureAwait(false);
    }

    /// <summary>
    /// Records one thing that happened. Called on the RPC thread; does as little as possible.
    /// </summary>
    /// <param name="body">
    /// The bytes, which the caller must have copied already — a buffer handed to a tap is invalid the
    /// instant the tap returns, measured across forty-two held sequences, all of which threw on re-read.
    /// Null when nothing was retained, which is the ordinary case for an unarmed connection.
    /// </param>
    public void Record(
        string connectionId,
        ConversationDirection direction,
        ConversationEntryKind kind,
        string? method,
        string? correlationId,
        int sizeBytes,
        byte[]? body = null,
        string? detail = null,
        bool fault = false)
    {
        var pending = new Pending(
            connectionId, _clock.GetUtcNow(), direction, kind, method, correlationId, sizeBytes, body, detail, Fault: fault);

        if (!_queue.Writer.TryWrite(pending)) Interlocked.Increment(ref _queueDropped);
    }

    /// <summary>Marks a received reply that failed deferred result deserialization.</summary>
    public void DropAnswer(string connectionId, string correlationId, string detail)
    {
        if (!_queue.Writer.TryWrite(new Pending(connectionId, default, default, default, null, correlationId,
                0, null, detail, AnswerDropped: true)))
            Interlocked.Increment(ref _queueDropped);
    }

    /// <summary>Ends unanswered requests locally, ordered with captured frames. Null filters match all.</summary>
    public void EndRequests(string connectionId, ConversationDirection? origin = null, string? correlationId = null,
        ConversationOutcome outcome = ConversationOutcome.Abandoned)
    {
        if (outcome is not (ConversationOutcome.Cancelled or ConversationOutcome.Abandoned or ConversationOutcome.TimedOut))
            throw new ArgumentOutOfRangeException(nameof(outcome));
        if (!_queue.Writer.TryWrite(new Pending(connectionId, default, default, default, null, correlationId,
                0, null, null, EndOutcome: outcome, EndOrigin: origin)))
            Interlocked.Increment(ref _queueDropped);
    }

    /// <summary>Everything held, across every connection, in the order it happened.</summary>
    /// <remarks>
    /// Ordered by sequence rather than by timestamp. Connections are recorded independently and a clock has
    /// finite resolution, so timestamps tie; the sequence is a total order by construction and survives
    /// being merged.
    /// </remarks>
    public IReadOnlyList<ConversationEnvelope> Snapshot(string? connectionId = null)
    {
        List<Connection> connections;
        lock (_connectionsLock)
        {
            connections = connectionId is null
                ? [.. _connections.Values]
                : _connections.TryGetValue(connectionId, out var one) ? [one] : [];
        }

        return [.. connections.SelectMany(c => c.Ring.Snapshot()).OrderBy(e => e.Sequence)];
    }

    /// <summary>The body retained for a sequence, or null if it was never held or has been evicted.</summary>
    /// <remarks>
    /// Answers are held here too, under the sequence they were allocated —
    /// <see cref="ConversationEnvelope.AnswerSequence"/> on the request is how that number is found, since
    /// a response has no entry of its own.
    /// </remarks>
    public StoredBody? Body(string connectionId, long sequence) => Of(connectionId).Bodies.Find(sequence);

    /// <summary>What this connection has lost, and to what.</summary>
    public (long Envelopes, long Bodies, long Refused) Losses(string connectionId)
    {
        var connection = Of(connectionId);
        return (connection.Ring.Dropped, connection.Bodies.DroppedBodies, connection.Bodies.RefusedBodies);
    }

    /// <summary>
    /// Waits until everything recorded so far has been processed, and returns the last sequence taken by then: every
    /// envelope and outcome at or below it is in the record. For tests, export, and a poll's cursor (#961).
    /// </summary>
    /// <remarks>
    /// Sends a fence through the queue rather than watching its length. An item can be out of the queue and
    /// still being processed, so a length of zero proves nothing; a fence cannot be reached until
    /// everything written ahead of it has been.
    ///
    /// <para>
    /// <b>The fence waits for room, and this is the one place in the capture that is allowed to.</b> The tap
    /// never waits — it writes with <c>TryWrite</c> and counts what it could not place, because a language
    /// service must not be slowed by a diagnostic. A drain is the opposite kind of call: waiting is the
    /// entire request. An earlier version used <c>TryWrite</c> here too and returned a completed task when
    /// the queue was full, which meant a caller asking "is everything processed" could be told yes while a
    /// frame was still in flight — recorded nowhere, counted nowhere, and appearing for all the world like
    /// a hole in the accounting. It was measured as exactly that: nine hundred and ninety-nine frames of a
    /// thousand, on a CI runner, against a deliberately tiny queue.
    /// </para>
    /// </remarks>
    public async Task<long> DrainAsync()
    {
        var fence = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            await _queue.Writer.WriteAsync(new Pending(
                "", default, default, default, null, null, 0, null, null, fence)).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            // The log is being disposed. There is nothing left to drain towards, and dispose releases any
            // fence it finds still queued, so nobody is left waiting either way.
            return Interlocked.Read(ref _sequence);
        }

        return await fence.Task.ConfigureAwait(false);
    }

    private Connection Of(string connectionId)
    {
        lock (_connectionsLock)
        {
            if (_connections.TryGetValue(connectionId, out var existing)) return existing;
            var created = new Connection(LimitsFor(connectionId), _budget) { Armed = ArmsEveryConnection };
            _connections[connectionId] = created;
            return created;
        }
    }

    private async Task PumpAsync()
    {
        await _pumpGate.ConfigureAwait(false);
        await foreach (var pending in _queue.Reader.ReadAllAsync())
        {
            // Nothing in here may throw into the channel loop: a dead pump would take the whole record
            // with it and the language service would carry on none the wiser.
            try { Process(pending); }
            catch (Exception) { /* a capture is never worth breaking anything for */ }
        }
    }

    private void Process(Pending pending)
    {
        if (pending.Fence is { } fence)
        {
            fence.TrySetResult(_sequence);
            return;
        }

        if (pending.ClearTo is { } cleared)
        {
            cleared.TrySetResult(ClearOnPump(pending.ConnectionId));
            return;
        }

        var connection = Of(pending.ConnectionId);
        if (pending.AnswerDropped)
        {
            var entry = connection.Ring.Snapshot().LastOrDefault(e => e.Kind == ConversationEntryKind.Request
                && e.Direction == ConversationDirection.Sent && e.CorrelationId == pending.CorrelationId
                && e.Outcome == ConversationOutcome.Answered);
            if (entry is not null)
                connection.Ring.Complete(entry.Sequence, ConversationOutcome.Failed, entry.Elapsed ?? TimeSpan.Zero,
                    entry.AnswerSequence, entry.AnswerSizeBytes, ++_sequence, pending.Detail, true);
            return;
        }
        if (pending.EndOutcome is { } outcome)
        {
            // An ending takes a sequence as a reply does, once for every request it ends, so a poll after the
            // last sequence it saw finds them ended (#961). None is taken when nothing was waiting.
            long? ended = null;
            foreach (var (key, started) in connection.Outstanding.ToArray())
            {
                if (pending.EndOrigin is { } origin && key.Origin != origin) continue;
                if (pending.CorrelationId is { } endId && key.Id != endId) continue;
                connection.Outstanding.Remove(key);
                ended ??= ++_sequence;
                connection.Ring.Complete(started.Sequence, outcome, Stopwatch.GetElapsedTime(started.StartedAt),
                    completedSequence: ended);
            }
            return;
        }
        var sequence = ++_sequence;   // single reader, so no interlock needed

        // An unarmed connection keeps a body only for its handshake (#7066). The tap copied this frame by
        // its position, before it could read it; here it has been read, so the method decides. Recognised
        // whatever the arming, so the reply to initialize is still known if the connection is disarmed.
        if (!IsHandshake(connection, pending) && pending.Body is not null && !connection.Armed)
            pending = pending with { Body = null };

        if (TryComplete(connection, pending, sequence)) return;

        if (pending.Body is { } body) connection.Bodies.TryAdd(sequence, body);

        connection.Ring.Add(new ConversationEnvelope(
            sequence,
            pending.ConnectionId,
            pending.Timestamp,
            pending.Direction,
            pending.Kind,
            pending.Method,
            pending.CorrelationId,
            pending.SizeBytes,
            Detail: pending.Detail,
            Fault: pending.Fault));
        Interlocked.Increment(ref _recorded);

        if (pending.Kind == ConversationEntryKind.Request && pending.CorrelationId is { } id)
            connection.Outstanding[(pending.Direction, id)] = (sequence, Stopwatch.GetTimestamp());
    }

    /// <summary>
    /// Whether this frame is part of the connection's handshake: the client's <c>initialize</c>, the reply to
    /// it, or <c>initialized</c>. These are the only bodies an unarmed connection keeps.
    /// </summary>
    /// <remarks>
    /// <b>An allow-list, so what it doesn't know isn't kept.</b> The opening can also hold <c>didOpen</c>,
    /// <c>didChange</c>, a server's diagnostics, its log messages, its configuration requests and our answers
    /// to them, and a capability registration whose patterns can carry a folder's address. A frame nothing
    /// could decode has no method, so it isn't kept either: it could hold anything.
    ///
    /// <para>
    /// <b>The names are the same in the Language Server Protocol and the Debug Adapter Protocol,</b> which
    /// share this record. Only <c>initialized</c>'s direction differs: a language client sends it, and a debug
    /// adapter raises it as an event. So it is kept only from that side, by the connection's
    /// <see cref="ConversationProtocol"/>, which <see cref="SetProtocol"/> sets (#7115). A debug session's
    /// <c>launch</c> and <c>attach</c>, which carry a program's path, arguments and environment, are not the
    /// handshake.
    /// </para>
    ///
    /// <para>
    /// <b>The reply is matched by who asked as well as by id,</b> for the reason <see cref="TryComplete"/>
    /// gives: ids collide across directions, and our answer to a server's own request 1 is not the reply to
    /// our <c>initialize</c> 1. A new <c>initialize</c>, after a reconnect, replaces the id it waits for.
    /// </para>
    /// </remarks>
    private static bool IsHandshake(Connection connection, Pending pending)
    {
        switch (pending.Kind)
        {
            case ConversationEntryKind.Request
                when pending.Direction == ConversationDirection.Sent && pending.Method == "initialize":
                connection.HandshakeId = pending.CorrelationId;
                return true;

            case ConversationEntryKind.Response or ConversationEntryKind.ErrorResponse
                when pending.Direction == ConversationDirection.Received
                     && pending.CorrelationId is { } id && id == connection.HandshakeId:
                connection.HandshakeId = null;
                return true;

            case ConversationEntryKind.Notification:
                // Only from the side that sends it: the client, or a debug adapter. The Language Server Protocol
                // defines no server-sent initialized, so one would be content a server chose (#7115).
                return pending.Method == "initialized"
                    && pending.Direction == (connection.Protocol == ConversationProtocol.DebugAdapter
                        ? ConversationDirection.Received
                        : ConversationDirection.Sent);

            default:
                return false;
        }
    }

    /// <summary>
    /// Completes the request a response answers, if this is one.
    /// </summary>
    /// <remarks>
    /// <b>Keyed on who STARTED the exchange, not on who sent this frame.</b> Ids collide across directions
    /// — measured, a server-initiated request numbered 2 arriving while our own outbound request 2 was
    /// still open — so pairing on the id alone merges two unrelated messages. A response therefore looks up
    /// the opposite direction from its own.
    /// </remarks>
    /// <param name="sequence">
    /// The number this response was allocated. It gets no entry, but its body is kept under it and the
    /// request it answers is told where to find it.
    /// </param>
    private static bool TryComplete(Connection connection, Pending pending, long sequence)
    {
        if (pending.Kind is not (ConversationEntryKind.Response or ConversationEntryKind.ErrorResponse)) return false;
        if (pending.CorrelationId is not { } id) return false;

        var origin = pending.Direction == ConversationDirection.Received
            ? ConversationDirection.Sent
            : ConversationDirection.Received;

        if (!connection.Outstanding.Remove((origin, id), out var started)) return false;

        // The response is not itself an entry. It is the second half of one, and a timeline that showed
        // both would double every request in a view whose entire job is to be read in order.
        //
        // ITS BODY IS STILL KEPT, which it was not, and the omission cost the single most valuable frame
        // in the record: no response could be read back at all, `InitializeResult` included, so the only
        // way to see what a server advertised was to drive it from outside the IDE. The entry stays
        // single; only the bytes are two.
        var kept = pending.Body is { } body && connection.Bodies.TryAdd(sequence, body);

        connection.Ring.Complete(
            started.Sequence,
            pending.Kind == ConversationEntryKind.ErrorResponse
                ? ConversationOutcome.Failed
                : ConversationOutcome.Answered,
            Stopwatch.GetElapsedTime(started.StartedAt),
            // Null unless something is actually there to fetch. A number that answers nothing is worse
            // than no number: it reads as a body the reader has failed to find.
            kept ? sequence : null,
            // The size, by contrast, is recorded whatever the arming says — it is metadata, and the
            // envelope tier is the one that is always on.
            pending.SizeBytes,
            // And where the outcome landed, kept or not, which is what a poll after a sequence asks about.
            sequence);

        return true;
    }

    /// <summary>
    /// The pump-thread half of <see cref="ClearAsync"/>. Never called from anywhere else.
    /// </summary>
    /// <remarks>
    /// <c>Outstanding</c> is the reason this cannot be done in place: it is a plain dictionary that only
    /// the single reader touches, so it carries no lock to take. Clearing it matters — its entries name
    /// sequence numbers that no longer exist, and a reply arriving afterwards would otherwise be paired
    /// against a vanished envelope.
    /// </remarks>
    private int ClearOnPump(string connectionId)
    {
        List<Connection> targets;
        lock (_connectionsLock)
        {
            targets = connectionId.Length == 0
                ? [.. _connections.Values]
                : _connections.TryGetValue(connectionId, out var one) ? [one] : [];
        }

        var discarded = 0;
        foreach (var connection in targets)
        {
            discarded += connection.Ring.Count;
            connection.Ring.Clear();
            connection.Bodies.Clear();
            connection.Outstanding.Clear();
        }

        return discarded;
    }

    public async ValueTask DisposeAsync()
    {
        _queue.Writer.TryComplete();
        try { await _pump; } catch (Exception) { /* shutting down */ }

        // Anything still waiting on a fence that was never reached is released rather than left hanging.
        while (_queue.Reader.TryRead(out var leftover)) leftover.Fence?.TrySetResult(Interlocked.Read(ref _sequence));

        lock (_connectionsLock)
        {
            foreach (var connection in _connections.Values) connection.Bodies.Clear();
            _connections.Clear();
        }
    }
}
