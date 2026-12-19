using System.Text;
using System.Text.Json;
using HexIDE.Conversations;
using HexIDE.Dap;
using HexIDE.Redaction;
using Peer = HexIDE.Tests.DebugAdapter.DapConnectionTests.Peer;

namespace HexIDE.Tests.DebugAdapter;

/// <summary>
/// A debug session's launch configuration leaves the machine with its values replaced (#7118).
/// </summary>
/// <remarks>
/// The <c>launch</c> request's <c>arguments</c> are the object a user wrote in their launch file, and an adapter's
/// <c>env</c>, <c>args</c> or a token-bearing field sits there. The body rule is textual and finds paths and document
/// addresses, so those went out as written. Each value is now replaced whole, as a language server's settings are
/// (#7114). Keys, nesting, <c>true</c>, <c>false</c> and <c>null</c> are kept.
///
/// <para>
/// The frames come from <see cref="DapConnection"/> through <see cref="DapCapture"/>, the writer a debug session
/// uses, so the body under test is the shape that crosses the wire.
/// </para>
/// </remarks>
public class LaunchConfigurationRedactionTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;
    private const string Id = "dap:launch";

    private const string Nested = "SENTINELNESTED7118";
    private const string Element = "SENTINELELEMENT7118";
    private const string Number = "987654321";
    private const string Environment = "SENTINELENV7118";
    private static readonly string[] Secrets = [Nested, Element, Number, Environment];

    private static ConversationRedactor Redactor(bool pseudonymise = true) =>
        new(new Pseudonymiser(new Random(7118)), pseudonymise);

    private static JsonElement Launch(string? padding = null) => JsonSerializer.SerializeToElement(new Dictionary<string, object?>
    {
        ["env"] = padding is null
            ? new Dictionary<string, string> { ["API_TOKEN"] = Environment }
            : new Dictionary<string, string> { ["API_TOKEN"] = Environment, ["PADDING"] = padding },
        ["options"] = new { server = new { host = Nested, port = long.Parse(Number, System.Globalization.CultureInfo.InvariantCulture) } },
        ["args"] = new[] { "--verbose", Element },
        ["noDebug"] = true,
        ["console"] = null,
    });

    /// <summary>An armed session that sends one <c>launch</c> and has it answered.</summary>
    private static async Task<ConversationLog> LaunchedAsync(CaptureLimits? limits = null, string? padding = null)
    {
        var log = new ConversationLog(limits, armEveryConnection: true);
        await using var peer = new Peer(capture: new(log, Id));
        var launch = peer.Request("launch", Launch(padding));
        await peer.Reply(await peer.Receive());
        await launch.WaitAsync(Patience, TestToken);
        await log.DrainAsync();
        return log;
    }

    // ── The export ───────────────────────────────────────────────────────────

    [Fact]
    public async Task An_export_replaces_every_launch_value_and_keeps_what_was_set()
    {
        await using var log = await LaunchedAsync();

        var raw = await ConversationExporter.ExportAsync(log, Redactor(pseudonymise: false), Id);
        foreach (var secret in Secrets)
            raw.Messages.Should().Contain(secret, "without pseudonymising, the values go out as sent");

        var export = await ConversationExporter.ExportAsync(log, Redactor(), Id);
        foreach (var secret in Secrets)
        {
            export.Messages.Should().NotContain(secret, "a launch value is replaced whole");
            export.Manifest.Should().NotContain(secret);
        }

        var lines = export.Messages.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines) JsonDocument.Parse(line).Dispose();

        using var launch = JsonDocument.Parse(lines.Single(l => l.Contains("\"command\":\"launch\"") && l.Contains("\"type\":\"request\"")));
        var root = launch.RootElement;
        root.GetProperty("seq").ValueKind.Should().Be(JsonValueKind.Number, "only the arguments are replaced");
        var arguments = root.GetProperty("arguments");
        arguments.GetProperty("noDebug").GetBoolean().Should().BeTrue("true and false can carry no secret");
        arguments.GetProperty("console").ValueKind.Should().Be(JsonValueKind.Null);
        arguments.GetProperty("args").GetArrayLength().Should().Be(2, "the shape is kept");
        arguments.GetProperty("env").GetProperty("API_TOKEN").GetString().Should().NotBeNullOrEmpty(
            "a value is replaced, not dropped, and the variable's name is kept");
    }

    [Fact]
    public async Task A_launch_cut_short_by_the_frame_limit_is_withheld_rather_than_half_redacted()
    {
        // A truncated body is a head and a tail, neither of them JSON, so its arguments can't be found. The text rule
        // alone would let an environment value through, so the body doesn't leave at all.
        await using var log = await LaunchedAsync(new CaptureLimits(FrameBytes: 1024), padding: new string('x', 4096));
        var launch = log.Snapshot(Id).Single(e => e.Method == "launch");
        log.Body(Id, launch.Sequence)!.IsTruncated.Should().BeTrue("the premise");

        var raw = await ConversationExporter.ExportAsync(log, Redactor(pseudonymise: false), Id);
        raw.Messages.Should().Contain(Environment, "the head holds the environment value");

        var export = await ConversationExporter.ExportAsync(log, Redactor(), Id);
        export.Messages.Should().NotContain(Environment).And.Contain("withheld");
        export.BodiesAbsent.Should().Be(raw.BodiesAbsent, "a withheld body is counted as absent, as a truncated one is");
    }

    // ── Fetching one body for somebody else ──────────────────────────────────

    [Fact]
    public async Task A_launch_fetched_with_a_redactor_has_its_values_replaced()
    {
        await using var log = await LaunchedAsync();
        var launch = log.Snapshot(Id).Single(e => e.Method == "launch");

        var redacted = await CaptureQueries.FetchAsync(log, Id, launch.Sequence, Redactor());

        foreach (var secret in Secrets) redacted!.Head.Should().NotContain(secret);
        redacted!.Head.Should().Contain("\"arguments\"").And.Contain("\"command\":\"launch\"");
        (await CaptureQueries.FetchAsync(log, Id, launch.Sequence))!.Head.Should().Contain(Environment,
            "without a redactor the body is the bytes that crossed the wire");
    }

    // ── The redactor itself ──────────────────────────────────────────────────

    [Theory]
    [InlineData("launch", """{"seq":1,"type":"request","command":"launch","arguments":{"env":{"K":"@V@"}}}""")]
    [InlineData("attach", """{"seq":1,"type":"request","command":"attach","arguments":{"processId":"@V@"}}""")]
    [InlineData("restart", """{"seq":1,"type":"request","command":"restart","arguments":{"arguments":{"env":{"K":"@V@"}}}}""")]
    [InlineData("runInTerminal", """{"seq":1,"type":"request","command":"runInTerminal","arguments":{"args":["app","@V@"],"env":{"K":"@V@"}}}""")]
    [InlineData("startDebugging", """{"seq":1,"type":"request","command":"startDebugging","arguments":{"request":"launch","configuration":{"token":"@V@"}}}""")]
    public void Every_message_that_carries_a_launch_configuration_has_its_values_replaced(string command, string body)
    {
        // HexIDE sends only launch today and advertises neither reverse request; the other rows cover them once it
        // does. restart, runInTerminal and startDebugging carry the configuration back by specification.
        ConversationRedactor.CarriesConfiguration(command, isAnswer: false).Should().BeTrue();
        ConversationRedactor.CarriesConfiguration(command, isAnswer: true).Should().BeFalse("a reply carries no configuration");

        var head = Redactor().Message(body.Replace("@V@", Environment), null, command, isAnswer: false)!.Value.Head;

        head.Should().NotContain(Environment).And.Contain($"\"command\":\"{command}\"");
    }

    [Fact]
    public void A_value_keeps_one_name_under_a_key_called_path()
    {
        // The text rule renames a JSON path field, and it ran over the name the configuration step had just given,
        // so one value came back under two names: measured before the fix, hx-MAUVE in one field and hx-chick under path.
        var head = Redactor().Message(
            """{"seq":1,"type":"request","command":"launch","arguments":{"path":"@V@","other":"@V@"}}""".Replace("@V@", Environment),
            null, "launch", isAnswer: false)!.Value.Head;

        using var document = JsonDocument.Parse(head);
        var arguments = document.RootElement.GetProperty("arguments");
        arguments.GetProperty("path").GetString().Should().NotBe(Environment)
            .And.Be(arguments.GetProperty("other").GetString());
    }

    [Fact]
    public void A_language_server_message_of_the_same_name_is_left_as_it_was()
    {
        // The rows are keyed on the method alone. A JSON-RPC message carries params and no top-level arguments, so a
        // language server's own method called launch has nothing found in it and keeps its bytes; the same holds for
        // a debug session's initialize against the language-server row of that name.
        var redactor = Redactor();
        const string rpc = """{"jsonrpc":"2.0","id":1,"method":"launch","params":{"token":"not-a-secret"}}""";
        redactor.Message(rpc, null, "launch", isAnswer: false)!.Value.Head.Should().Be(rpc);

        const string initialize = """{"seq":1,"type":"request","command":"initialize","arguments":{"adapterID":"coreclr"}}""";
        redactor.Message(initialize, null, "initialize", isAnswer: false)!.Value.Head.Should().Be(initialize);
    }
}
