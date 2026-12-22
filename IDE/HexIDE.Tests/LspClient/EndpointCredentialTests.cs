using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using HexIDE.Conversations;
using HexIDE.Lsp;
using HexIDE.Redaction;
using Microsoft.Extensions.Logging;
using StreamJsonRpc;

namespace HexIDE.Tests.LspClient;

/// <summary>
/// A credential written into a language server's endpoint or launch arguments, on every surface that names it: the
/// log, a transport's failure, the capture's lifecycle row, the Language &amp; Debug Servers window's step detail and
/// the export (#7652).
/// </summary>
public class EndpointCredentialTests
{
    private const string Token = "SECRET-7652-TOKEN";
    private const string Password = "pa55-7652-word";

    // Nothing listens on port 1, so a connect fails at once.
    private static readonly string Unreachable = $"ws://user:{Password}@127.0.0.1:1/lsp?token={Token}&mode=full";

    private static void ShouldHoldNoSecret(string? text, string because)
    {
        text.Should().NotBeNull(because);
        text.Should().NotContain(Token, because).And.NotContain(Password, because);
    }

    // ── The address as it is shown ───────────────────────────────────────────

    [Theory]
    [InlineData("ws://user:pw@host:8080/lsp?token=abc&mode=full#frag=x",
        "ws://<redacted>@host:8080/lsp?token=<redacted>&mode=<redacted>#frag=<redacted>")]
    [InlineData("wss://host/lsp", "wss://host/lsp")]
    [InlineData("ws://host/lsp?flag", "ws://host/lsp?<redacted>")]
    [InlineData("ws://host/lsp?empty=", "ws://host/lsp?empty=")]
    [InlineData("ws://user@host/", "ws://<redacted>@host/")]
    [InlineData("ws://[::1]:9000/a@b?x=1", "ws://[::1]:9000/a@b?x=<redacted>")]
    [InlineData("ws://us er:p w@exa mple/api?token=a b", "ws://<redacted>@exa mple/api?token=<redacted>")]
    [InlineData("HTTPS://host/docs", "HTTPS://host/docs")]
    [InlineData("tcp://127.0.0.1:2087", "tcp://127.0.0.1:2087")]
    [InlineData(@"C:\pipes\lsp", @"C:\pipes\lsp")]
    public void An_address_keeps_everything_but_its_credentials(string endpoint, string shown) =>
        EndpointCredentials.MaskEndpoint(endpoint).Should().Be(shown);

    [Fact]
    public void Text_that_repeats_a_secret_on_its_own_loses_it_too()
    {
        const string endpoint = "ws://user:longpassword@host/lsp?token=abcd%2F1234&n=1";

        EndpointCredentials.Scrub(
                $"failed at {endpoint}; it said abcd/1234 and longpassword on port 1 for user", endpoint)
            .Should().Be("failed at ws://<redacted>@host/lsp?token=<redacted>&n=<redacted>; it said <redacted> and "
                         + "<redacted> on port 1 for user",
                "a value as a parsed address shows it is found too, and a value shorter than four characters, or a "
                + "user name, would match too much of an ordinary message");
        EndpointCredentials.Scrub("failed at ws://host/lsp", "ws://host/lsp").Should().Be("failed at ws://host/lsp");
    }

    // ── The WebSocket transport's failure and log ────────────────────────────

    [Fact]
    public async Task A_failed_connect_names_the_address_without_its_credentials()
    {
        var log = new LogRecorder<WebSocketLspTransport>();
        var sut = new WebSocketLspTransport(Unreachable, log);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(30));

        (await sut.ConnectAsync(new SystemTextJsonFormatter(), cts.Token)).Should().BeNull();

        ShouldHoldNoSecret(sut.LastFailure, "the failure reaches the capture and the window");
        sut.LastFailure.Should().StartWith("could not connect to ws://<redacted>@127.0.0.1:1/lsp?token=<redacted>&mode=");
        ShouldHoldNoSecretAtAnyLevel(log, expectedAtLeast: 2);
    }

    [Fact]
    public async Task An_address_that_does_not_parse_is_named_without_its_credentials()
    {
        var log = new LogRecorder<WebSocketLspTransport>();
        var sut = new WebSocketLspTransport($"ws://user:{Password}@exa mple/lsp?token={Token}", log);

        (await sut.ConnectAsync(new SystemTextJsonFormatter(), TestContext.Current.CancellationToken)).Should().BeNull();

        sut.LastFailure.Should().EndWith("is not a valid absolute URL");
        ShouldHoldNoSecret(sut.LastFailure, "the failure reaches the capture and the window");
        ShouldHoldNoSecretAtAnyLevel(log, expectedAtLeast: 1);
    }

    [Fact]
    public async Task A_refused_listening_address_is_named_without_its_credentials()
    {
        var log = new LogRecorder<WebSocketLspTransport>();
        var sut = new WebSocketLspTransport(
            $"ws://user:{Password}@example.invalid:9/lsp?token={Token}", log, WebSocketRole.Listen);

        (await sut.ConnectAsync(new SystemTextJsonFormatter(), TestContext.Current.CancellationToken)).Should().BeNull();

        sut.LastFailure.Should().Contain("must be on this machine");
        ShouldHoldNoSecret(sut.LastFailure, "the failure reaches the capture and the window");
        ShouldHoldNoSecretAtAnyLevel(log, expectedAtLeast: 1);
    }

    [Fact]
    public async Task A_listen_that_ends_unanswered_is_named_without_its_credentials()
    {
        var log = new LogRecorder<WebSocketLspTransport>();
        var sut = new WebSocketLspTransport($"ws://127.0.0.1:{FreePort()}/lsp?token={Token}", log, WebSocketRole.Listen);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(1));

        (await sut.ConnectAsync(new SystemTextJsonFormatter(), cts.Token)).Should().BeNull();

        sut.LastFailure.Should().StartWith("could not listen on ws://127.0.0.1:");
        ShouldHoldNoSecret(sut.LastFailure, "the failure reaches the capture and the window");
        ShouldHoldNoSecretAtAnyLevel(log, expectedAtLeast: 1);
    }

    [Fact]
    public void A_logged_exception_that_repeats_a_secret_reaches_Warning_without_it()
    {
        var log = new LogRecorder<WebSocketLspTransport>();
        var ex = new System.Net.WebSockets.WebSocketException($"could not reach {Unreachable}",
            new HttpRequestException($"refused: token={Token}, password {Password}"));

        WebSocketLspTransport.LogFailure(log, "connect", EndpointCredentials.MaskEndpoint(Unreachable), Unreachable, ex);

        var shared = log.Entries.Where(e => e.Level >= LogLevel.Information).ToArray();
        shared.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Warning);
        ShouldHoldNoSecret(shared[0].Text, "the log is kept at Information and attached to bug reports");
        shared[0].Text.Should().Contain("WebSocketException: could not reach ws://<redacted>@127.0.0.1:1/lsp")
            .And.Contain("HttpRequestException: refused: token=<redacted>, password <redacted>");
        log.Entries.Should().Contain(e => e.Level == LogLevel.Debug && e.Text.Contains(Token),
            "the exception itself is kept at Debug, for someone diagnosing the failure");
    }

    // ── The capture's lifecycle row and the window's step detail ────────────

    [Fact]
    public async Task The_capture_and_the_window_get_the_failure_without_its_credentials()
    {
        await using var capture = new ConversationLog();
        var client = new VBLspClient(new WebSocketLspTransport(Unreachable, new LogRecorder<WebSocketLspTransport>()),
            Substitute.For<ILogger<VBLspClient>>(), "keyed", capture: capture, connectionId: "keyed");
        await client.StartAsync(TestContext.Current.CancellationToken);
        await client.DisposeAsync();
        await capture.DrainAsync();

        var row = capture.Snapshot("keyed")
            .Single(e => e.Detail?.StartsWith("could not connect:", StringComparison.Ordinal) == true);
        ShouldHoldNoSecret(row.Detail, "list_lsp_messages, the Protocol Inspector and the export read this row");
        row.Detail.Should().Contain("ws://<redacted>@127.0.0.1:1/lsp?token=<redacted>");

        // The Language & Debug Servers window shows the attempt's steps, and their detail.
        ShouldHoldNoSecret(client.LastAttempt?.Steps.Last().Detail, "the window shows the last step's detail");
    }

    // ── The export ───────────────────────────────────────────────────────────

    [Fact]
    public async Task An_export_masks_a_credential_in_a_recorded_address()
    {
        // As a capture made before the transports masked it would hold the failure, and as a server can send one.
        await using var capture = new ConversationLog();
        capture.Record("keyed", ConversationDirection.Local, ConversationEntryKind.Lifecycle, null, null, 0,
            detail: $"could not connect: could not connect to {Unreachable}: refused", fault: true);
        capture.Arm("keyed", true);
        var body = Encoding.UTF8.GetBytes(
            $$$"""{"jsonrpc":"2.0","method":"window/showMessage","params":{"type":3,"message":"see https://example.invalid/docs?key={{{Token}}}\u0026page=2"}}""");
        capture.Record("keyed", ConversationDirection.Received, ConversationEntryKind.Notification,
            "window/showMessage", null, body.Length, capture.ShouldKeepBody("keyed") ? body : null);

        var export = await ConversationExporter.ExportAsync(capture, new ConversationRedactor(new Pseudonymiser()));

        ShouldHoldNoSecret(export.Manifest, "the manifest carries each row's detail");
        ShouldHoldNoSecret(export.Messages, "the messages carry each body");
        using var manifest = JsonDocument.Parse(export.Manifest);
        manifest.RootElement.GetProperty("envelopes").EnumerateArray()
            .Select(e => e.TryGetProperty("detail", out var d) ? d.GetString() : null)
            .Should().Contain(d => d != null && d.Contains("ws://<redacted>@127.0.0.1:1/lsp?token=<redacted>"));
        export.Messages.Should().Contain("https://example.invalid/docs?key=<redacted>");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_body_loses_a_web_addresss_credentials_whether_or_not_names_are_pseudonymised(bool pseudonymise) =>
        new ConversationRedactor(new Pseudonymiser(), pseudonymise)
            .Body($"see {Unreachable} and https://example.invalid/docs?key={Token}")
            .Should().Be("see ws://<redacted>@127.0.0.1:1/lsp?token=<redacted>&mode=<redacted> and "
                         + "https://example.invalid/docs?key=<redacted>");

    // ── A launched server's arguments ────────────────────────────────────────

    // A full path, so the start gets as far as the log: a bare name that isn't on PATH is refused before it.
    private static readonly string NoSuchProgram = Path.Join(Path.GetTempPath(), "hexide-no-such-executable-7652");

    [Fact]
    public async Task A_stdio_servers_arguments_reach_the_log_only_at_debug()
    {
        var log = new LogRecorder<StdioProcessLspTransport>();
        await using var sut = new StdioProcessLspTransport(
            new LspServerInfo(NoSuchProgram, $"--stdio --api-key {Token}", ""), log, serverId: "keyed");

        (await sut.ConnectAsync(new SystemTextJsonFormatter(), TestContext.Current.CancellationToken)).Should().BeNull();

        ShouldHoldNoSecret(sut.LastFailure, "the failure reaches the capture and the window");
        ShouldShowArgumentsOnlyAtDebug(log, count: 3);
    }

    [Theory]
    [InlineData("tcp")]
    [InlineData("pipe")]
    public async Task A_launched_servers_arguments_reach_the_log_only_at_debug(string transport)
    {
        var launch = new NamedPipeLaunch(NoSuchProgram, $"--api-key {Token} \"two words\"");
        ILogRecorder log;
        ILspTransport sut;
        if (transport == "tcp")
        {
            var recorder = new LogRecorder<TcpLspTransport>();
            (log, sut) = (recorder, new TcpLspTransport($"tcp://127.0.0.1:{FreePort()}", TcpRole.Connect, recorder, launch,
                connectTimeout: TimeSpan.FromSeconds(2)));
        }
        else
        {
            var recorder = new LogRecorder<NamedPipeLspTransport>();
            (log, sut) = (recorder, new NamedPipeLspTransport($"hexide-7652-{Guid.NewGuid():N}"[..24], NamedPipeRole.Connect,
                recorder, launch, connectTimeout: TimeSpan.FromSeconds(2)));
        }

        try { await sut.ConnectAsync(new SystemTextJsonFormatter(), TestContext.Current.CancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException) { /* a launch that fails may throw */ }
        finally { await ((IAsyncDisposable)sut).DisposeAsync(); }

        ShouldHoldNoSecret(sut.LastFailure ?? "", "the failure reaches the capture and the window");
        ShouldShowArgumentsOnlyAtDebug(log, count: 3);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("  \t ", 0)]
    [InlineData("--stdio", 1)]
    [InlineData("--port 2087  --verbose", 3)]
    [InlineData("\"two words\" next", 2)]
    [InlineData(@"a\""b c", 2)]
    [InlineData(@"""a\\"" b", 2)]
    [InlineData(@"C:\tools\server.exe ""C:\Program Files\x""", 2)]
    public void The_logged_count_splits_as_a_command_line_does(string? arguments, int count) =>
        LaunchArgumentLog.Count(arguments).Should().Be(count);

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private interface ILogRecorder
    {
        IReadOnlyCollection<(LogLevel Level, string Text)> Entries { get; }
    }

    /// <summary>Every log call, as its message and its exception render.</summary>
    private sealed class LogRecorder<T> : ILogger<T>, ILogRecorder
    {
        private readonly ConcurrentQueue<(LogLevel Level, string Text)> _entries = new();

        public IReadOnlyCollection<(LogLevel Level, string Text)> Entries => _entries;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            _entries.Enqueue((logLevel, formatter(state, exception) + (exception is null ? "" : "\n" + exception)));
    }

    private static void ShouldHoldNoSecretAtAnyLevel(ILogRecorder log, int expectedAtLeast)
    {
        log.Entries.Should().HaveCountGreaterThanOrEqualTo(expectedAtLeast);
        foreach (var (_, text) in log.Entries) ShouldHoldNoSecret(text, "the log is attached to bug reports");
    }

    private static void ShouldShowArgumentsOnlyAtDebug(ILogRecorder log, int count)
    {
        log.Entries.Where(e => e.Level >= LogLevel.Information)
            .Should().Contain(e => e.Text.Contains($"with {count} argument(s)"), "Information gives the count")
            .And.OnlyContain(e => !e.Text.Contains(Token), "the log is kept at Information and attached to bug reports");
        log.Entries.Should().Contain(e => e.Level == LogLevel.Debug && e.Text.Contains(Token),
            "someone diagnosing a start can raise the level and see them");
    }
}
