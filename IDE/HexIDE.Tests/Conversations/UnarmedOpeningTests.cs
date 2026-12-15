using System.Text;
using HexIDE.Conversations;
using HexIDE.Lsp;
using HexIDE.Tests.LspClient;
using Microsoft.Extensions.Logging;

namespace HexIDE.Tests.Conversations;

/// <summary>
/// What an unarmed connection keeps of its opening: the handshake, and nothing a person wrote (#7066).
/// </summary>
/// <remarks>
/// The tap copies a connection's first <see cref="ConversationLog.OpeningFrames"/> frames before it can read
/// them, so it can't choose by method there. Those frames used to be kept whole, and a server starts when the
/// first document of its language opens, so they held that document's text. The record now keeps an unarmed
/// connection's copy only for the client's <c>initialize</c>, its reply and <c>initialized</c>, the exchange
/// the protocol inspector's handshake requirement names.
/// </remarks>
public class UnarmedOpeningTests : IAsyncDisposable
{
    private const string Connection = "vb6";
    private const string Sentinel = "SENTINEL7066";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly ConversationLog _log = new();
    private VBLspClient? _client;
    private DirectoryInfo? _folder;
    private int _frames;

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            try { await _client.StopAsync(); } catch { /* teardown is best effort */ }
            try { await _client.DisposeAsync(); } catch { /* ditto */ }
        }
        await _log.DisposeAsync();
        try { _folder?.Delete(recursive: true); } catch { /* a temp folder left behind costs nothing */ }
        GC.SuppressFinalize(this);
    }

    // ── A real server, as a person meets it ──────────────────────────────────

    [BundledServerFact]
    public async Task A_real_servers_first_document_leaves_none_of_its_text_in_an_unarmed_record()
    {
        _folder = Directory.CreateTempSubdirectory("hexide-7066-");
        var loggerFactory = LoggerFactory.Create(_ => { });
        var transport = new StdioProcessLspTransport(
            new LspServerInfo(BundledServer.Find()!, "", _folder.FullName),
            loggerFactory.CreateLogger<StdioProcessLspTransport>());
        _client = new VBLspClient(
            transport, loggerFactory.CreateLogger<VBLspClient>(), "vb6", capture: _log, connectionId: Connection);

        await _client.StartAsync(Token);
        var uri = new Uri(Path.Combine(_folder.FullName, "Probe7066.bas")).AbsoluteUri;
        await _client.OpenDocumentAsync(
            uri, $"Attribute VB_Name = \"Probe\"\r\nSub Main()\r\n    Debug.Print \"{Sentinel}\"\r\nEnd Sub\r\n", Token);

        // The server answers an open with its diagnostics, which name the document too. Wait for them, so
        // they are in the record as well as the didOpen.
        var entries = await WaitForAsync(e => e.Method == "textDocument/publishDiagnostics");

        var didOpen = entries.Single(e => e.Method == "textDocument/didOpen");
        didOpen.SizeBytes.Should().BeGreaterThan(Sentinel.Length, "the envelope is recorded whatever the arming");

        var held = HeldBodies(entries);
        held.Should().NotContain(text => text.Contains(Sentinel, StringComparison.Ordinal),
            "nothing was armed, so no document's text may be kept");
        held.Should().NotContain(text => text.Contains("Probe7066", StringComparison.Ordinal),
            "nor the document's address");

        var initialize = entries.Single(e => e.Method == "initialize" && e.Kind == ConversationEntryKind.Request);
        Text(initialize.Sequence).Should().Contain("\"method\":\"initialize\"", "the handshake is kept unarmed");
        initialize.AnswerSequence.Should().NotBeNull("the initialize reply is the handshake's other half");
        Text(initialize.AnswerSequence!.Value).Should().Contain("capabilities");
        Text(entries.Single(e => e.Method == "initialized").Sequence).Should().Contain("\"method\":\"initialized\"");
    }

    // ── The rule, frame by frame ─────────────────────────────────────────────

    [Fact]
    public async Task Inside_the_opening_an_unarmed_connection_keeps_the_handshake_and_nothing_else()
    {
        Frame(ConversationDirection.Sent, ConversationEntryKind.Request, "initialize", "1",
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"capabilities":{}}}""");
        Frame(ConversationDirection.Received, ConversationEntryKind.Notification, "window/logMessage", "",
            """{"jsonrpc":"2.0","method":"window/logMessage","params":{"type":3,"message":"starting"}}""");
        Frame(ConversationDirection.Received, ConversationEntryKind.Response, null, "1",
            """{"jsonrpc":"2.0","id":1,"result":{"capabilities":{"hoverProvider":true}}}""");
        Frame(ConversationDirection.Sent, ConversationEntryKind.Notification, "initialized", "",
            """{"jsonrpc":"2.0","method":"initialized","params":{}}""");
        Frame(ConversationDirection.Sent, ConversationEntryKind.Notification, "textDocument/didOpen", "",
            """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{"textDocument":{"uri":"file:///p/A.bas","text":"@S@"}}}""".Replace("@S@", Sentinel));
        Frame(ConversationDirection.Received, ConversationEntryKind.Notification, "textDocument/publishDiagnostics", "",
            """{"jsonrpc":"2.0","method":"textDocument/publishDiagnostics","params":{"uri":"file:///p/A.bas","diagnostics":[]}}""");
        Frame(ConversationDirection.Sent, ConversationEntryKind.Request, "textDocument/documentSymbol", "2",
            """{"jsonrpc":"2.0","id":2,"method":"textDocument/documentSymbol","params":{"textDocument":{"uri":"file:///p/A.bas"}}}""");
        Frame(ConversationDirection.Received, ConversationEntryKind.Response, null, "2",
            """{"jsonrpc":"2.0","id":2,"result":[{"name":"@S@"}]}""".Replace("@S@", Sentinel));
        await _log.DrainAsync();

        _frames.Should().BeLessThanOrEqualTo(ConversationLog.OpeningFrames,
            "every frame here is inside the opening, so the tap copied each one and the method alone decides");
        var entries = _log.Snapshot(Connection);

        var initialize = entries.Single(e => e.Method == "initialize");
        _log.Body(Connection, initialize.Sequence).Should().NotBeNull();
        initialize.AnswerSequence.Should().NotBeNull();
        _log.Body(Connection, initialize.AnswerSequence!.Value).Should().NotBeNull();
        _log.Body(Connection, entries.Single(e => e.Method == "initialized").Sequence).Should().NotBeNull();

        foreach (var method in new[] { "window/logMessage", "textDocument/didOpen", "textDocument/publishDiagnostics" })
            _log.Body(Connection, entries.Single(e => e.Method == method).Sequence).Should().BeNull(
                $"{method} is not the handshake, and nothing was armed");

        var symbols = entries.Single(e => e.Method == "textDocument/documentSymbol");
        symbols.AnswerSequence.Should().BeNull("a reply is the handshake's only when it answers initialize");
    }

    [Fact]
    public async Task A_reply_counts_as_the_handshakes_only_when_it_answers_the_clients_initialize()
    {
        // Ids collide across directions: a server's own request 1 can be open while the client's initialize,
        // also 1, waits. The client's answer to that request carries id 1 as well, and it is not the handshake.
        Frame(ConversationDirection.Sent, ConversationEntryKind.Request, "initialize", "1",
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""");
        Frame(ConversationDirection.Received, ConversationEntryKind.Request, "workspace/configuration", "1",
            """{"jsonrpc":"2.0","id":1,"method":"workspace/configuration","params":{"items":[{}]}}""");
        Frame(ConversationDirection.Sent, ConversationEntryKind.Response, null, "1",
            """{"jsonrpc":"2.0","id":1,"result":[{"secret":"@S@"}]}""".Replace("@S@", Sentinel));
        Frame(ConversationDirection.Received, ConversationEntryKind.Response, null, "1",
            """{"jsonrpc":"2.0","id":1,"result":{"capabilities":{}}}""");
        await _log.DrainAsync();

        var entries = _log.Snapshot(Connection);
        var asked = entries.Single(e => e.Method == "workspace/configuration");
        asked.Outcome.Should().Be(ConversationOutcome.Answered, "the exchange is recorded either way");
        asked.AnswerSequence.Should().BeNull("the client's settings are not the handshake");
        _log.Body(Connection, asked.Sequence).Should().BeNull();

        var initialize = entries.Single(e => e.Method == "initialize");
        initialize.AnswerSequence.Should().NotBeNull("the server's reply to initialize is the handshake");
        Encoding.UTF8.GetString(_log.Body(Connection, initialize.AnswerSequence!.Value)!.Head)
            .Should().Contain("capabilities").And.NotContain(Sentinel);
    }

    [Fact]
    public async Task An_undecodable_frame_in_the_opening_keeps_no_bytes_unless_the_connection_is_armed()
    {
        Frame(ConversationDirection.Received, ConversationEntryKind.Note, null, null, $"not json {Sentinel}");
        await _log.DrainAsync();
        _log.Body(Connection, _log.Snapshot(Connection).Single().Sequence).Should().BeNull(
            "a frame nothing could read could hold anything, so it is not the handshake");

        _log.Arm(Connection, true);
        Frame(ConversationDirection.Received, ConversationEntryKind.Note, null, null, $"not json {Sentinel}");
        await _log.DrainAsync();
        _log.Body(Connection, _log.Snapshot(Connection)[^1].Sequence).Should().NotBeNull("arming keeps everything");
    }

    [Fact]
    public async Task Arming_keeps_what_the_opening_would_otherwise_drop()
    {
        _log.Arm(Connection, true);
        Frame(ConversationDirection.Sent, ConversationEntryKind.Notification, "textDocument/didOpen", "",
            """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{"textDocument":{"text":"@S@"}}}""".Replace("@S@", Sentinel));
        await _log.DrainAsync();

        _log.Body(Connection, _log.Snapshot(Connection).Single().Sequence).Should().NotBeNull(
            "arming is the disclosure boundary, and it was crossed on purpose");
    }

    [Fact]
    public async Task A_reconnected_connection_keeps_its_new_handshake()
    {
        Handshake("1");
        for (var i = 0; i < ConversationLog.OpeningFrames; i++)
            Frame(ConversationDirection.Sent, ConversationEntryKind.Notification, "textDocument/didChange", "", "{}");

        _log.Reconnecting(Connection);
        Handshake("1");
        await _log.DrainAsync();

        var second = _log.Snapshot(Connection).Where(e => e.Method == "initialize").Last();
        _log.Body(Connection, second.Sequence).Should().NotBeNull("a respawned server's handshake is kept too");
        second.AnswerSequence.Should().NotBeNull();
        _log.Body(Connection, second.AnswerSequence!.Value).Should().NotBeNull();
    }

    [Fact]
    public async Task Initialized_is_kept_only_from_the_side_that_sends_it()
    {
        // A language client sends initialized and a debug adapter raises it, so one going the other way is
        // content the far side chose. The Language Server Protocol defines no server-sent one (#7115).
        Frame(ConversationDirection.Sent, ConversationEntryKind.Notification, "initialized", "",
            """{"jsonrpc":"2.0","method":"initialized","params":{}}""");
        Frame(ConversationDirection.Received, ConversationEntryKind.Notification, "initialized", "",
            """{"jsonrpc":"2.0","method":"initialized","params":{"echo":"@S@"}}""".Replace("@S@", Sentinel));

        const string Adapter = "dap:7115";
        _log.SetProtocol(Adapter, ConversationProtocol.DebugAdapter);
        Record(Adapter, ConversationDirection.Received, "initialized", """{"seq":1,"type":"event","event":"initialized"}""");
        Record(Adapter, ConversationDirection.Sent, "initialized",
            """{"seq":2,"type":"event","event":"initialized","body":{"echo":"@S@"}}""".Replace("@S@", Sentinel));
        await _log.DrainAsync();

        var language = _log.Snapshot(Connection);
        _log.Body(Connection, language[0].Sequence).Should().NotBeNull("a language client's own initialized is the handshake");
        _log.Body(Connection, language[1].Sequence).Should().BeNull("a server sends no initialized in this protocol");

        var debug = _log.Snapshot(Adapter);
        _log.Body(Adapter, debug[0].Sequence).Should().NotBeNull("a debug adapter raises initialized");
        _log.Body(Adapter, debug[1].Sequence).Should().BeNull("a debug client sends no initialized");

        void Record(string connection, ConversationDirection direction, string method, string json)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            _log.Record(connection, direction, ConversationEntryKind.Notification, method, null, bytes.Length,
                _log.ShouldKeepBody(connection) ? bytes : null);
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>One frame as a tap records it: the copy made only if the log asks for one.</summary>
    private void Frame(
        ConversationDirection direction, ConversationEntryKind kind, string? method, string? id, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        _frames++;
        _log.Record(Connection, direction, kind, method, id, bytes.Length,
            _log.ShouldKeepBody(Connection) ? bytes : null,
            kind == ConversationEntryKind.Note ? "undecodable frame" : null, fault: kind == ConversationEntryKind.Note);
    }

    private void Handshake(string id)
    {
        Frame(ConversationDirection.Sent, ConversationEntryKind.Request, "initialize", id,
            """{"jsonrpc":"2.0","id":@ID@,"method":"initialize","params":{}}""".Replace("@ID@", id));
        Frame(ConversationDirection.Received, ConversationEntryKind.Response, null, id,
            """{"jsonrpc":"2.0","id":@ID@,"result":{"capabilities":{}}}""".Replace("@ID@", id));
        Frame(ConversationDirection.Sent, ConversationEntryKind.Notification, "initialized", "",
            """{"jsonrpc":"2.0","method":"initialized","params":{}}""");
    }

    private string Text(long sequence)
    {
        var body = _log.Body(Connection, sequence);
        body.Should().NotBeNull($"sequence {sequence} should have kept its body");
        return Decode(body!);
    }

    private static string Decode(StoredBody body) =>
        Encoding.UTF8.GetString(body.Head) + (body.Tail is { } tail ? Encoding.UTF8.GetString(tail) : "");

    /// <summary>
    /// Every body the record holds for the connection: each entry's own and each reply's, since a reply has
    /// no entry and is found through the request it answers.
    /// </summary>
    private List<string> HeldBodies(IReadOnlyList<ConversationEnvelope> entries)
    {
        var held = new List<string>();
        foreach (var entry in entries)
        {
            if (_log.Body(Connection, entry.Sequence) is { } own) held.Add(Decode(own));
            if (entry.AnswerSequence is { } answer && _log.Body(Connection, answer) is { } reply) held.Add(Decode(reply));
        }
        return held;
    }

    private async Task<IReadOnlyList<ConversationEnvelope>> WaitForAsync(Func<ConversationEnvelope, bool> arrived)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (true)
        {
            await _log.DrainAsync();
            var entries = _log.Snapshot(Connection);
            if (entries.Any(arrived) || DateTime.UtcNow > deadline) return entries;
            await Task.Delay(50, Token);
        }
    }
}
