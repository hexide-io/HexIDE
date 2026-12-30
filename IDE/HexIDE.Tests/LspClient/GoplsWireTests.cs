using System.Text.Json;
using HexIDE.Conversations;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using Microsoft.Extensions.Logging;

namespace HexIDE.Tests.LspClient;

/// <summary>gopls v0.25.0 over stdio, measured for #6948 in docs/foreign-language-servers.md.</summary>
public class GoplsWireTests
{
    [Theory]
    [InlineData("""{"params":{"diagnostics":[]}}""", "version=none diagnostics=0")]
    [InlineData("""{"params":{"version":1,"diagnostics":[{}]}}""", "version=1 diagnostics=1")]
    public async Task TimeoutListsPublishedDiagnostics(string frame, string expected)
    {
        await using var capture = new ConversationLog();
        capture.Arm("gopls", true);
        var body = System.Text.Encoding.UTF8.GetBytes(frame);
        capture.Record("gopls", ConversationDirection.Received, ConversationEntryKind.Notification,
            "textDocument/publishDiagnostics", null, body.Length, body);
        await capture.DrainAsync();

        GoplsWireSession.DescribeMessages(capture).Should().Contain(expected);
    }

    [ForeignServerFact("go")]
    public async Task GoplsRegistersRelativeFileWatchersAndReceivesAReply()
    {
        await using var session = new GoplsWireSession();
        await session.StartAsync();

        var request = await session.MessageAsync("client/registerCapability", ConversationDirection.Received);
        var registration = session.Frame(request).GetProperty("params").GetProperty("registrations")
            .EnumerateArray().Should().ContainSingle().Which;
        registration.GetProperty("method").GetString().Should().Be("workspace/didChangeWatchedFiles");
        var watchers = registration.GetProperty("registerOptions").GetProperty("watchers").EnumerateArray().ToArray();
        watchers.Should().Contain(w => w.GetProperty("globPattern").ValueKind == JsonValueKind.String
            && w.GetProperty("globPattern").GetString() == "**/*.{mod,work}" && w.GetProperty("kind").GetInt32() == 7);
        var relative = watchers.Should().ContainSingle(w => w.GetProperty("globPattern").ValueKind == JsonValueKind.Object).Which;
        relative.GetProperty("kind").GetInt32().Should().Be(7);
        var pattern = relative.GetProperty("globPattern");
        pattern.GetProperty("baseUri").GetString().Should().Be(session.FolderUri);
        pattern.GetProperty("pattern").GetString().Should().Be("**/*.{go,mod,sum,work,vet}");
        session.Result(request).ValueKind.Should().Be(JsonValueKind.Null);
    }

    [ForeignServerFact("go")]
    public async Task GoplsAndHexIDEUseTheDefaultUtf16Offsets()
    {
        await using var session = new GoplsWireSession();
        await session.StartAsync();
        await session.OpenAsync();

        var initialize = await session.MessageAsync("initialize", ConversationDirection.Sent);
        var offered = session.Frame(initialize).GetProperty("params").GetProperty("capabilities");
        (offered.TryGetProperty("general", out var general) && general.TryGetProperty("positionEncodings", out _))
            .Should().BeFalse();
        session.Result(initialize).GetProperty("capabilities").TryGetProperty("positionEncoding", out _)
            .Should().BeFalse();

        // This reference starts at UTF-16 column 22 and UTF-8 byte 24 because of the emoji.
        var locations = await session.Client.RequestDefinitionAsync(session.DocumentUri, new Position(3, 22),
            TestContext.Current.CancellationToken);
        var definition = await session.MessageAsync("textDocument/definition", ConversationDirection.Sent);
        var position = session.Frame(definition).GetProperty("params").GetProperty("position");
        position.GetProperty("line").GetInt32().Should().Be(3);
        position.GetProperty("character").GetInt32().Should().Be(22);
        var location = session.Result(definition).EnumerateArray().Should().ContainSingle().Which;
        location.GetProperty("uri").GetString().Should().Be(session.DocumentUri);
        var start = location.GetProperty("range").GetProperty("start");
        start.GetProperty("line").GetInt32().Should().Be(2);
        start.GetProperty("character").GetInt32().Should().Be(4);
        locations.Should().ContainSingle().Which.Range.Start.Should().Be(new Position(2, 4));
    }

    [ForeignServerFact("go")]
    public async Task GoplsReceivesItsScopedConfiguration()
    {
        await using var session = new GoplsWireSession();
        await session.StartAsync();

        var request = await session.MessageAsync("workspace/configuration", ConversationDirection.Received);
        var item = session.Frame(request).GetProperty("params").GetProperty("items")
            .EnumerateArray().Should().ContainSingle().Which;
        item.GetProperty("scopeUri").GetString().Should().Be(session.FolderUri);
        item.GetProperty("section").GetString().Should().Be("gopls");
        var answer = session.Result(request).EnumerateArray().Should().ContainSingle().Which;
        answer.GetProperty("semanticTokens").GetBoolean().Should().BeTrue();
    }

    [ForeignServerFact("go")]
    public async Task GoplsCreatesAWorkDoneTokenAndReceivesAReply()
    {
        await using var session = new GoplsWireSession();
        await session.StartAsync();

        var request = await session.MessageAsync("window/workDoneProgress/create", ConversationDirection.Received);
        var token = session.Frame(request).GetProperty("params").GetProperty("token");
        token.GetString().Should().NotBeNullOrEmpty();
        session.Result(request).ValueKind.Should().Be(JsonValueKind.Null);
        await session.MessageAsync("$/progress", ConversationDirection.Received, frame =>
        {
            var parameters = frame.GetProperty("params");
            return parameters.GetProperty("token").GetRawText() == token.GetRawText()
                && parameters.GetProperty("value").GetProperty("kind").GetString() == "begin";
        });
    }

    [ForeignServerFact("go")]
    public async Task GoplsReadsWorkspaceFoldersAndRequestsConfigurationForTheReplacement()
    {
        await using var session = new GoplsWireSession();
        await session.StartAsync();

        var initialize = await session.MessageAsync("initialize", ConversationDirection.Sent);
        var parameters = session.Frame(initialize).GetProperty("params");
        parameters.GetProperty("capabilities").GetProperty("workspace").GetProperty("workspaceFolders")
            .GetBoolean().Should().BeTrue();
        var folder = parameters.GetProperty("workspaceFolders").EnumerateArray().Should().ContainSingle().Which;
        folder.GetProperty("uri").GetString().Should().Be(session.FolderUri);
        folder.GetProperty("name").GetString().Should().Be(GoplsWireSession.InitialFolderName);
        var support = session.Result(initialize).GetProperty("capabilities")
            .GetProperty("workspace").GetProperty("workspaceFolders");
        support.GetProperty("supported").GetBoolean().Should().BeTrue();
        support.GetProperty("changeNotifications").GetString().Should().Be("workspace/didChangeWorkspaceFolders");

        var registration = await session.MessageAsync("client/registerCapability", ConversationDirection.Received);
        var oldWatch = session.Frame(registration).GetProperty("params").GetProperty("registrations")[0];
        var replacementUri = await session.ReplaceFolderAsync();
        var change = await session.MessageAsync("workspace/didChangeWorkspaceFolders", ConversationDirection.Sent);
        var changed = session.Frame(change).GetProperty("params").GetProperty("event");
        changed.GetProperty("added").EnumerateArray().Should().ContainSingle().Which
            .GetProperty("uri").GetString().Should().Be(replacementUri);
        changed.GetProperty("removed").EnumerateArray().Should().ContainSingle().Which
            .GetProperty("uri").GetString().Should().Be(session.FolderUri);
        var configuration = await session.MessageAsync("workspace/configuration", ConversationDirection.Received,
            frame => frame.GetProperty("params").GetProperty("items")[0].GetProperty("scopeUri").GetString() == replacementUri);
        configuration.Sequence.Should().BeGreaterThan(change.Sequence);
        session.Result(configuration).EnumerateArray().Should().ContainSingle();

        var unregister = await session.MessageAsync("client/unregisterCapability", ConversationDirection.Received);
        var removedWatch = session.Frame(unregister).GetProperty("params").GetProperty("unregisterations")
            .EnumerateArray().Should().ContainSingle().Which;
        removedWatch.GetProperty("id").GetString().Should().Be(oldWatch.GetProperty("id").GetString());
        removedWatch.GetProperty("method").GetString().Should().Be("workspace/didChangeWatchedFiles");
        session.Result(unregister).ValueKind.Should().Be(JsonValueKind.Null);
    }
}

internal sealed class GoplsWireSession : IAsyncDisposable
{
    // The space exercises file URI escaping, which gopls also uses in its scoped requests.
    public const string InitialFolderName = "workspace a";
    private const string Source = """
        package example

        var target = 1
        var _ = "😀"; var _ = target
        var _ int = "bad"

        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly string _root = ResolvedTemp.CreateDirectory("hexide-gopls-");
    private readonly ConversationLog _capture = new();
    private readonly ILoggerFactory _logging = LoggerFactory.Create(_ => { });
    private readonly ILspWorkspace _workspace = Substitute.For<ILspWorkspace>();
    private readonly string _folder;
    private readonly string _document;

    public GoplsWireSession()
    {
        _folder = Directory.CreateDirectory(Path.Combine(_root, InitialFolderName)).FullName;
        _document = Path.Combine(_folder, "main.go");
        _workspace.Directory.Returns(_folder);
        _workspace.Folders.Returns(new[] { new LspWorkspaceFolder(InitialFolderName, _folder) });
        _capture.Arm("gopls", true);
        var info = new LspServerInfo(ForeignServer.Go.Find()!, ForeignServer.Go.LaunchArguments, _folder,
            Environment: new Dictionary<string, string>
            {
                ["GOENV"] = "off",
                ["GOTOOLCHAIN"] = "local",
                ["GOWORK"] = "off",
                ["GOFLAGS"] = "",
                ["GOPROXY"] = "off",
                ["GOPATH"] = Path.Combine(_root, "gopath"),
                ["GOMODCACHE"] = Path.Combine(_root, "modules"),
                ["GOPLSCACHE"] = Path.Combine(_root, "cache"),
            });
        using var settings = JsonDocument.Parse("""{"gopls":{"semanticTokens":true}}""");
        Client = new VBLspClient(new StdioProcessLspTransport(info, _logging.CreateLogger<StdioProcessLspTransport>()),
            _logging.CreateLogger<VBLspClient>(), ForeignServer.Go.LanguageId, workspace: _workspace,
            capture: _capture, connectionId: "gopls", serverSettings: settings.RootElement);
    }

    public VBLspClient Client { get; }
    public string FolderUri => LspDocumentUri.ForFile(_folder);
    public string DocumentUri => LspDocumentUri.ForFile(_document);

    public async Task StartAsync()
    {
        await WriteModuleAsync(_folder, "a");
        await Client.StartAsync(Token);
    }

    public async Task OpenAsync()
    {
        await Client.OpenDocumentAsync(DocumentUri, Source, Token);
        await MessageAsync("textDocument/publishDiagnostics", ConversationDirection.Received,
            frame => frame.GetProperty("params").GetProperty("diagnostics").EnumerateArray()
                .Any(d => d.TryGetProperty("code", out var code) && code.GetString() == "IncompatibleAssign"));
    }

    public async Task<string> ReplaceFolderAsync()
    {
        const string name = "workspace b";
        var folder = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        await WriteModuleAsync(folder, "b");
        _workspace.Folders.Returns(new[] { new LspWorkspaceFolder(name, folder) });
        await Client.UpdateWorkspaceFoldersAsync(Token);
        return LspDocumentUri.ForFile(folder);
    }

    private static async Task WriteModuleAsync(string folder, string module)
    {
        await File.WriteAllTextAsync(Path.Combine(folder, "go.mod"), $"module example.com/{module}\n\ngo 1.27.0\n", Token);
        await File.WriteAllTextAsync(Path.Combine(folder, "main.go"), Source, Token);
    }

    public async Task<ConversationEnvelope> MessageAsync(string method, ConversationDirection direction,
        Func<JsonElement, bool>? matches = null, long afterSequence = 0)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        do
        {
            await _capture.DrainAsync();
            var entry = _capture.Snapshot("gopls").FirstOrDefault(e => e.Sequence > afterSequence
                && e.Method == method && e.Direction == direction
                && (e.Kind == ConversationEntryKind.Notification
                    || e.Kind == ConversationEntryKind.Request && e.Outcome != ConversationOutcome.None)
                && (matches is null || matches(Frame(e))));
            if (entry is not null) return entry;
            await Task.Delay(25, Token);
        } while (DateTime.UtcNow < deadline);

        throw new TimeoutException($"No {direction} {method} in the gopls conversation: " + DescribeMessages(_capture));
    }

    internal static string DescribeMessages(ConversationLog capture) =>
        string.Join(" | ", capture.Snapshot("gopls").Select(e =>
        {
            var detail = e.Detail;
            if (e.Method == "textDocument/publishDiagnostics"
                && capture.Body(e.ConnectionId, e.Sequence) is { IsTruncated: false } body)
            {
                using var frame = JsonDocument.Parse(body.Head);
                var parameters = frame.RootElement.GetProperty("params");
                var version = parameters.TryGetProperty("version", out var value) ? value.GetRawText() : "none";
                detail = $"version={version} diagnostics={parameters.GetProperty("diagnostics").GetArrayLength()} {detail}";
            }
            return $"{e.Direction} {e.Method} {e.Outcome} {detail}";
        }));

    public JsonElement Frame(ConversationEnvelope message) => Frame(message.Sequence);

    public JsonElement Result(ConversationEnvelope request)
    {
        request.AnswerSequence.Should().NotBeNull();
        var reply = Frame(request.AnswerSequence!.Value);
        request.Outcome.Should().Be(ConversationOutcome.Answered, "the wire reply was {0}", reply);
        reply.GetProperty("id").GetRawText().Should().Be(Frame(request).GetProperty("id").GetRawText());
        return reply.GetProperty("result");
    }

    private JsonElement Frame(long sequence)
    {
        var body = _capture.Body("gopls", sequence);
        body.Should().NotBeNull();
        body!.IsTruncated.Should().BeFalse();
        using var json = JsonDocument.Parse(body.Head);
        return json.RootElement.Clone();
    }

    public async Task<string?[]> LifecycleAsync()
    {
        await _capture.DrainAsync();
        return _capture.Snapshot("gopls").Where(e => e.Kind == ConversationEntryKind.Lifecycle)
            .Select(e => e.Detail).ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        try { await Client.DisposeAsync(); }
        finally
        {
            await _capture.DisposeAsync();
            _logging.Dispose();
            // Mitigation (#7535). gopls or a go child it started can still hold the workspace, the server's
            // working directory, when the client's dispose returns. A full fix would wait for the whole
            // process tree to exit, and the transport offers no such wait: on Windows its job object ends
            // the children, but nothing waits until they have gone (reasoned from the code, not checked).
            DirectoryCleanup.DeleteWhenReleased(_root);
        }
    }
}
