using System.Text;
using System.Text.Json;
using HexIDE.Conversations;
using HexIDE.Redaction;

namespace HexIDE.Tests.Conversations;

/// <summary>
/// A server's configured settings leave the machine with their values replaced, wherever the client sends them
/// (#7114).
/// </summary>
/// <remarks>
/// A registration's <c>initializationOptions</c> and <c>settings</c> come from <c>lsp-servers.json</c>, written by
/// hand, and some servers take a token there. The client sends them in three places: <c>initialize</c>,
/// <c>workspace/didChangeConfiguration</c>, and its reply to <c>workspace/configuration</c>. The body rule is
/// textual and finds paths and document addresses, so a token passed through it untouched. Each value is now
/// replaced whole, as a launch argument is. Keys, nesting, <c>true</c>, <c>false</c> and <c>null</c> are kept,
/// since a reader needs to see which settings were sent, and none of those can carry a secret.
/// </remarks>
public class ServerSettingsRedactionTests : IAsyncDisposable
{
    private const string Connection = "lsp";
    private const string Token = "SENTINELTOKEN7114";
    private const string Item = "SENTINELITEM7114";
    private const string Number = "987654321";
    private const string Setting = "SENTINELSETTING7114";
    private const string Answer = "SENTINELANSWER7114";
    private static readonly string[] Secrets = [Token, Item, Number, Setting, Answer];

    private ConversationLog _log = new();

    public async ValueTask DisposeAsync()
    {
        await _log.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    private static ConversationRedactor Redactor(bool pseudonymise = true) =>
        new(new Pseudonymiser(new Random(7114)), pseudonymise);

    private static readonly string Initialize =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"processId":4242,"initializationOptions":"""
        + """{"token":"@T@","nested":{"list":["@I@",@N@]},"enabled":true,"cacheDirectory":null}}}"""
            .Replace("@T@", Token).Replace("@I@", Item).Replace("@N@", Number);

    private void Record(ConversationDirection direction, ConversationEntryKind kind, string? method, string? id,
        string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        _log.Record(Connection, direction, kind, method, id, bytes.Length,
            _log.ShouldKeepBody(Connection) ? bytes : null);
    }

    /// <summary>The three carriers, on an armed connection so every body is kept.</summary>
    private void AllThreeCarriers()
    {
        _log.Arm(Connection, true);
        Record(ConversationDirection.Sent, ConversationEntryKind.Request, "initialize", "1", Initialize);
        Record(ConversationDirection.Received, ConversationEntryKind.Response, null, "1",
            """{"jsonrpc":"2.0","id":1,"result":{"capabilities":{}}}""");
        Record(ConversationDirection.Sent, ConversationEntryKind.Notification, "workspace/didChangeConfiguration", "",
            """{"jsonrpc":"2.0","method":"workspace/didChangeConfiguration","params":{"settings":{"python":{"apiKey":"@S@"}}}}"""
                .Replace("@S@", Setting));
        Record(ConversationDirection.Received, ConversationEntryKind.Request, "workspace/configuration", "5",
            """{"jsonrpc":"2.0","id":5,"method":"workspace/configuration","params":{"items":[{"section":"python"}]}}""");
        Record(ConversationDirection.Sent, ConversationEntryKind.Response, null, "5",
            """{"jsonrpc":"2.0","id":5,"result":[{"apiKey":"@A@"}]}""".Replace("@A@", Answer));
    }

    // ── The export ───────────────────────────────────────────────────────────

    [Fact]
    public async Task An_export_replaces_every_configured_value_and_keeps_what_was_set()
    {
        AllThreeCarriers();

        var raw = await ConversationExporter.ExportAsync(_log, Redactor(pseudonymise: false), Connection);
        foreach (var secret in Secrets)
            raw.Messages.Should().Contain(secret, "without pseudonymising, the values go out as sent");

        var export = await ConversationExporter.ExportAsync(_log, Redactor(), Connection);
        foreach (var secret in Secrets)
        {
            export.Messages.Should().NotContain(secret, "a configured value is replaced whole");
            export.Manifest.Should().NotContain(secret);
        }

        var lines = export.Messages.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines) JsonDocument.Parse(line).Dispose();

        using var initialize = JsonDocument.Parse(lines[0]);
        var options = initialize.RootElement.GetProperty("params").GetProperty("initializationOptions");
        options.GetProperty("enabled").GetBoolean().Should().BeTrue("true and false can carry no secret");
        options.GetProperty("cacheDirectory").ValueKind.Should().Be(JsonValueKind.Null);
        options.GetProperty("nested").GetProperty("list").GetArrayLength().Should().Be(2, "the shape is kept");
        options.GetProperty("token").GetString().Should().NotBeNullOrEmpty("a value is replaced, not dropped");
        initialize.RootElement.GetProperty("params").GetProperty("processId").GetInt32().Should().Be(4242,
            "only the settings are replaced; the rest of the message is as it was");
    }

    [Fact]
    public async Task A_carrier_cut_short_by_the_frame_limit_is_withheld_rather_than_half_redacted()
    {
        // A truncated body is a head and a tail, neither of them JSON, so its settings can't be found. The text rule
        // alone would let a token through, so the body doesn't leave at all.
        await _log.DisposeAsync();
        _log = new ConversationLog(new CaptureLimits(FrameBytes: 1024));
        _log.Arm(Connection, true);
        var padded = Initialize.Replace("\"enabled\":true", "\"enabled\":true,\"padding\":\"" + new string('x', 4096) + "\"");
        Record(ConversationDirection.Sent, ConversationEntryKind.Request, "initialize", "1", padded);
        await _log.DrainAsync();
        _log.Body(Connection, _log.Snapshot(Connection).Single().Sequence)!.IsTruncated.Should().BeTrue("the premise");

        var raw = await ConversationExporter.ExportAsync(_log, Redactor(pseudonymise: false), Connection);
        raw.Messages.Should().Contain(Token, "the head holds the token");

        var export = await ConversationExporter.ExportAsync(_log, Redactor(), Connection);
        export.Messages.Should().NotContain(Token).And.Contain("withheld");
        export.BodiesAbsent.Should().Be(1, "a withheld body is counted as absent, as a truncated one is");
    }

    [Fact]
    public async Task A_carrier_that_will_not_parse_is_withheld()
    {
        _log.Arm(Connection, true);
        Record(ConversationDirection.Sent, ConversationEntryKind.Request, "initialize", "1",
            Initialize[..^2]);

        var export = await ConversationExporter.ExportAsync(_log, Redactor(), Connection);

        export.Messages.Should().NotContain(Token).And.Contain("withheld");
    }

    // ── Fetching one body for somebody else ──────────────────────────────────

    [Fact]
    public async Task A_body_fetched_with_a_redactor_has_its_configured_values_replaced()
    {
        AllThreeCarriers();
        await _log.DrainAsync();
        var entries = _log.Snapshot(Connection);
        var initialize = entries.Single(e => e.Method == "initialize");
        var asked = entries.Single(e => e.Method == "workspace/configuration");

        var request = await CaptureQueries.FetchAsync(_log, Connection, initialize.Sequence, Redactor());
        var reply = await CaptureQueries.FetchAsync(_log, Connection, asked.AnswerSequence!.Value, Redactor());

        request!.Head.Should().NotContain(Token).And.NotContain(Item).And.Contain("initializationOptions");
        reply!.Head.Should().NotContain(Answer).And.Contain("apiKey");
        (await CaptureQueries.FetchAsync(_log, Connection, initialize.Sequence))!.Head.Should().Contain(Token,
            "without a redactor the body is the bytes that crossed the wire");
    }

    [Fact]
    public async Task A_body_that_has_outlived_its_envelope_is_withheld_from_a_redacted_fetch()
    {
        // The ring drops envelopes by count and the store drops bodies by size, so a small body can stay after its
        // envelope has gone. Then nothing says whether it carries settings, and the text rule alone would let the
        // value through.
        _log = new ConversationLog(new CaptureLimits(EnvelopeEntries: 100, PrologueEntries: 0));
        _log.Arm(Connection, true);
        Record(ConversationDirection.Sent, ConversationEntryKind.Notification, "workspace/didChangeConfiguration", "",
            """{"jsonrpc":"2.0","method":"workspace/didChangeConfiguration","params":{"settings":{"apiKey":"@S@"}}}"""
                .Replace("@S@", Setting));
        await _log.DrainAsync();
        var carrier = _log.Snapshot(Connection).Single().Sequence;

        for (var i = 0; i < 100; i++)
            Record(ConversationDirection.Sent, ConversationEntryKind.Notification, "noise", "",
                """{"jsonrpc":"2.0","method":"noise"}""");
        await _log.DrainAsync();

        _log.Snapshot(Connection).Should().NotContain(e => e.Sequence == carrier, "its envelope has aged out");
        (await CaptureQueries.FetchAsync(_log, Connection, carrier))!.Head.Should().Contain(Setting,
            "the body is still held, so without a redactor it comes back as sent");

        var redacted = await CaptureQueries.FetchAsync(_log, Connection, carrier, Redactor());

        redacted!.Head.Should().NotContain(Setting).And.Contain("withheld");
        redacted.Tail.Should().BeNull();
        (await CaptureQueries.FetchAsync(_log, Connection, carrier, Redactor(pseudonymise: false)))!.Head
            .Should().Contain(Setting, "a redactor that doesn't pseudonymise changes nothing");
    }

    // ── The redactor itself ──────────────────────────────────────────────────

    [Fact]
    public void Only_the_three_carriers_count_as_server_settings()
    {
        ConversationRedactor.CarriesServerSettings("initialize", isAnswer: false).Should().BeTrue();
        ConversationRedactor.CarriesServerSettings("workspace/didChangeConfiguration", isAnswer: false).Should().BeTrue();
        ConversationRedactor.CarriesServerSettings("workspace/configuration", isAnswer: true).Should().BeTrue();

        ConversationRedactor.CarriesServerSettings("workspace/configuration", isAnswer: false).Should().BeFalse(
            "the server's question names sections, and the answer is ours");
        ConversationRedactor.CarriesServerSettings("initialize", isAnswer: true).Should().BeFalse(
            "the reply to initialize is the server's capabilities");
        ConversationRedactor.CarriesServerSettings("textDocument/didOpen", isAnswer: false).Should().BeFalse();
    }

    [Fact]
    public void The_same_value_gets_the_same_name_in_every_carrier()
    {
        // A reader can still see that the token sent in initialize is the one sent again later.
        var redactor = Redactor();
        var first = redactor.Message(
            """{"method":"initialize","params":{"initializationOptions":{"token":"@T@"}}}""".Replace("@T@", Token),
            null, "initialize", isAnswer: false)!.Value.Head;
        var again = redactor.Message(
            """{"id":5,"result":[{"token":"@T@"}]}""".Replace("@T@", Token),
            null, "workspace/configuration", isAnswer: true)!.Value.Head;

        static string NameIn(string json, Func<JsonElement, JsonElement> at)
        {
            using var document = JsonDocument.Parse(json);
            return at(document.RootElement).GetString()!;
        }

        var named = NameIn(first, r => r.GetProperty("params").GetProperty("initializationOptions").GetProperty("token"));
        named.Should().NotBe(Token);
        NameIn(again, r => r.GetProperty("result")[0].GetProperty("token")).Should().Be(named);
    }
}
