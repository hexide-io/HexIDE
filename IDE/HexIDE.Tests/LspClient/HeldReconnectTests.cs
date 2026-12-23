using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using HexIDE.Conversations;
using HexIDE.Lsp;
using Microsoft.Extensions.Logging;
using Nerdbank.Streams;
using StreamJsonRpc;

namespace HexIDE.Tests.LspClient;

/// <summary>
/// A project that comes to wait for its code-trust answer while an attached server's connection is down, and a server that
/// starting again doesn't help (#7906). What a server was told is read from the bodies of every message sent to it.
/// </summary>
public sealed class HeldReconnectTests : IDisposable
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "hexide-held-reconnect"));
    private static readonly string MineFolder = Path.Combine(Root, "Mine");
    private static readonly string OtherFolder = Path.Combine(Root, "Other");
    private static readonly string Mine = new Uri(Path.Combine(MineFolder, "Module1.bas")).AbsoluteUri;
    private static readonly string Other = new Uri(Path.Combine(OtherFolder, "Module2.bas")).AbsoluteUri;
    private readonly List<IDisposable> disposables = [];

    public void Dispose()
    {
        foreach (var disposable in disposables)
        {
            try { disposable.Dispose(); } catch { /* teardown is best effort */ }
        }
    }

    private sealed class Reach(Func<string, bool>? never = null) : ILanguageServerReach
    {
        private volatile string? waiting;

        public bool MayTell(string uriOrPath) =>
            never?.Invoke(uriOrPath) != true && (waiting is not { } name || !uriOrPath.Contains(name, StringComparison.Ordinal));

        public Task<bool> AskAsync(string serverName, string uriOrPath, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public event Action? Changed;

        public string HeldReason => "Waiting";

        public void Hold(string? name)
        {
            waiting = name;
            Changed?.Invoke();
        }
    }

    private sealed class Told(Reach reach, params string[] folders) : ILspWorkspace
    {
        public string? Directory => folders.FirstOrDefault(reach.MayTell);

        public IReadOnlyList<LspWorkspaceFolder> Folders =>
            folders.Where(reach.MayTell).Select(folder => new LspWorkspaceFolder(Path.GetFileName(folder), folder)).ToList();
    }

    // A server that answers for diagnostics when asked, over both the document and the workspace, and hears folder changes.
    private sealed class Server
    {
        public Func<int, Task>? BeforeAnswering;
        public bool WantsOpens = true;
        public int Handshakes;
        public readonly ConcurrentQueue<(string Uri, string Text, int Handshake)> Opens = new();
        public readonly ConcurrentQueue<string> Asked = new();

        [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
        public async Task<JsonElement> Initialize(JsonElement _)
        {
            var handshake = Interlocked.Increment(ref Handshakes);
            if (BeforeAnswering is { } before) await before(handshake);
            return JsonDocument.Parse("""
                {"capabilities":{"textDocumentSync":{"openClose":OPENS,"change":1},
                 "diagnosticProvider":{"interFileDependencies":true,"workspaceDiagnostics":true},
                 "workspace":{"workspaceFolders":{"supported":true,"changeNotifications":true}}}}
                """.Replace("OPENS", WantsOpens ? "true" : "false")).RootElement.Clone();
        }

        [JsonRpcMethod("initialized")]
        public void Initialized(JsonElement _) { }

        [JsonRpcMethod("textDocument/didOpen", UseSingleObjectParameterDeserialization = true)]
        public void Opened(JsonElement p)
        {
            var document = p.GetProperty("textDocument");
            Opens.Enqueue((document.GetProperty("uri").GetString()!, document.GetProperty("text").GetString()!, Volatile.Read(ref Handshakes)));
        }

        [JsonRpcMethod("textDocument/diagnostic", UseSingleObjectParameterDeserialization = true)]
        public JsonElement Diagnostic(JsonElement p)
        {
            Asked.Enqueue(p.GetProperty("textDocument").GetProperty("uri").GetString()!);
            return JsonDocument.Parse("""{"kind":"full","resultId":"1","items":[]}""").RootElement.Clone();
        }

        [JsonRpcMethod("workspace/diagnostic", UseSingleObjectParameterDeserialization = true)]
        public JsonElement WorkspaceDiagnostic(JsonElement _) => JsonDocument.Parse("""{"items":[]}""").RootElement.Clone();

        [JsonRpcMethod("shutdown")]
        public object? Shutdown() => null;
    }

    private sealed class DroppableTransport(Server server, List<IDisposable> rpcs) : ILspTransport
    {
        private Stream? stream;

        public JsonRpc? ServerSide { get; private set; }

        public bool IsAlive { get; private set; } = true;

        public string? LastFailure => null;

        public bool CanReconnect => true;

        public string? Unobservable => null;

        public event EventHandler? Closed;

        public event EventHandler<TransportNotice>? Notice { add { } remove { } }

        public Task<IJsonRpcMessageHandler?> ConnectAsync(IJsonRpcMessageFormatter formatter, CancellationToken cancellationToken = default)
        {
            var (clientSide, serverSide) = FullDuplexStream.CreatePair();
            stream = clientSide;
            ServerSide = new JsonRpc(new LspMessageHandler(serverSide, serverSide, new SystemTextJsonFormatter()), server);
            rpcs.Add(ServerSide);
            ServerSide.StartListening();
            IsAlive = true;
            return Task.FromResult<IJsonRpcMessageHandler?>(new LspMessageHandler(clientSide, clientSide, formatter));
        }

        public void Drop()
        {
            IsAlive = false;
            stream?.Dispose();
            Closed?.Invoke(this, EventArgs.Empty);
        }

        public ValueTask DisposeAsync()
        {
            stream?.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Rig(LspClientRegistry registry, Server server, ConversationLog capture, List<DroppableTransport> transports,
        List<VBLspClient> clients) : IAsyncDisposable
    {
        public LspClientRegistry Registry => registry;

        public Server Server => server;

        public List<DroppableTransport> Transports => transports;

        public List<VBLspClient> Clients => clients;

        // Every message sent so far, its body read back.
        public async Task<IReadOnlyList<string>> SentAsync()
        {
            await capture.DrainAsync();
            return capture.Snapshot("theirs").Where(entry => entry.Direction == ConversationDirection.Sent)
                .Select(entry => capture.Body("theirs", entry.Sequence) is { } body ? Encoding.UTF8.GetString(body.Head) : "")
                .ToList();
        }

        public async ValueTask DisposeAsync()
        {
            await registry.DisposeAsync();
            await capture.DisposeAsync();
        }
    }

    private Rig Make(Reach reach, params string[] folders)
    {
        var server = new Server();
        var capture = new ConversationLog();
        capture.Arm("theirs", true);
        var transports = new List<DroppableTransport>();
        var clients = new List<VBLspClient>();
        var registry = new LspClientRegistry(
        [
            new LanguageServerRegistration("theirs", "Their Server", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6, () =>
            {
                var transport = new DroppableTransport(server, disposables);
                transports.Add(transport);
                var client = new VBLspClient(transport, Substitute.For<ILogger<VBLspClient>>(), DocumentLanguage.Vb6,
                    workspace: new Told(reach, folders), capture: capture, connectionId: "theirs");
                clients.Add(client);
                return client;
            }),
        ], Substitute.For<ILogger<LspClientRegistry>>(), reach: reach);
        return new Rig(registry, server, capture, transports, clients);
    }

    private static async Task<bool> Comes(Func<bool> condition, int milliseconds = 15000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (!condition())
        {
            if (DateTime.UtcNow > until) return false;
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        return true;
    }

    [Fact]
    public async Task What_came_to_wait_while_the_connection_was_down_is_named_to_nobody_until_an_answer()
    {
        var token = TestContext.Current.CancellationToken;
        var reach = new Reach();
        await using var rig = Make(reach, MineFolder, OtherFolder);
        await rig.Registry.OpenDocumentAsync(Mine, "' mine", isProjectMember: true, token);
        await rig.Registry.OpenDocumentAsync(Other, "' before", isProjectMember: true, token);
        (await Comes(() => rig.Server.Asked.Contains(Other))).Should().BeTrue("its answer's result id is kept, and could be sent back");
        await rig.Registry.ChangeDocumentAsync(Other, 2, "' earlier", token);
        await Task.Delay(200, token);
        var before = (await rig.SentAsync()).Count;
        // Asks for a refresh between the handshake and the opening again, and waits for it to be dealt with.
        var early = false;
        rig.Clients.Single().Connected += (_, _) =>
            early = rig.Transports.Single().ServerSide!.InvokeAsync("workspace/diagnostic/refresh").Wait(TimeSpan.FromSeconds(10), token);

        rig.Transports.Single().Drop();
        reach.Hold("Other");
        (await Comes(() => rig.Server.Opens.Count(open => open.Uri == Mine) == 2)).Should().BeTrue("the connection comes back, and the rest goes on");
        await rig.Transports.Single().ServerSide!.InvokeAsync("workspace/diagnostic/refresh");
        await rig.Registry.ChangeDocumentAsync(Other, 7, "' edited", token);
        await Task.Delay(500, token);

        early.Should().BeTrue();
        rig.Transports.Should().ContainSingle("nothing held was named, so there is nothing to start it again for");
        var since = (await rig.SentAsync()).Skip(before).ToList();
        since.Should().Contain(body => body.Contains("workspace/diagnostic")).And.Contain(body => body.Contains("didOpen"));
        since.Should().NotContain(body => body.Contains("Other"));

        reach.Hold(null);

        (await Comes(() => rig.Server.Opens.Count(open => open.Uri == Other) == 2)).Should().BeTrue("an answer opens it");
        rig.Server.Opens.Last(open => open.Uri == Other).Text.Should().Be("' edited", "it was edited while it was held");
        await Task.Delay(300, token);
        rig.Server.Opens.Count(open => open.Uri == Other).Should().Be(2);
    }

    [Fact]
    public async Task Closing_what_a_reconnect_left_out_tells_the_server_nothing()
    {
        var token = TestContext.Current.CancellationToken;
        var reach = new Reach();
        await using var rig = Make(reach, MineFolder, OtherFolder);
        await rig.Registry.OpenDocumentAsync(Mine, "", isProjectMember: true, token);
        await rig.Registry.OpenDocumentAsync(Other, "", isProjectMember: true, token);
        rig.Transports.Single().Drop();
        reach.Hold("Other");
        var before = (await rig.SentAsync()).Count;
        (await Comes(() => rig.Server.Opens.Count(open => open.Uri == Mine) == 2)).Should().BeTrue();
        await Task.Delay(300, token);

        await rig.Registry.CloseDocumentAsync(Other, token);
        await rig.Registry.CloseDocumentAsync(Mine, token);

        await Task.Delay(300, token);
        var since = (await rig.SentAsync()).Skip(before).ToList();
        since.Should().Contain(body => body.Contains("didClose") && body.Contains("Mine"));
        since.Should().NotContain(body => body.Contains("Other"));
    }

    // A request about a document waits for its open to be written, which a server that wants no opens never gets.
    [Fact]
    public async Task A_server_that_wants_no_opens_isnt_asked_about_what_came_to_wait_either()
    {
        var token = TestContext.Current.CancellationToken;
        var reach = new Reach();
        await using var rig = Make(reach, MineFolder, OtherFolder);
        rig.Server.WantsOpens = false;
        await rig.Registry.OpenDocumentAsync(Mine, "", isProjectMember: true, token);
        await rig.Registry.OpenDocumentAsync(Other, "", isProjectMember: true, token);
        (await Comes(() => rig.Server.Asked.Contains(Mine) && rig.Server.Asked.Contains(Other))).Should().BeTrue();
        await Task.Delay(200, token);
        var before = (await rig.SentAsync()).Count;
        var asked = rig.Server.Asked.Count(uri => uri == Mine);
        rig.Clients.Single().Connected += (_, _) =>
            rig.Transports.Single().ServerSide!.InvokeAsync("workspace/diagnostic/refresh").Wait(TimeSpan.FromSeconds(10), token);

        rig.Transports.Single().Drop();
        reach.Hold("Other");

        (await Comes(() => rig.Server.Asked.Count(uri => uri == Mine) > asked)).Should().BeTrue("the connection comes back, and the rest goes on");
        await Task.Delay(500, token);
        (await rig.SentAsync()).Skip(before).Should().NotContain(body => body.Contains("Other"));
    }

    // The registry passes over a connection that is down, so nobody else would look at what this handshake named.
    [Fact]
    public async Task A_root_that_comes_to_wait_during_a_reconnects_handshake_isnt_kept()
    {
        var token = TestContext.Current.CancellationToken;
        var reach = new Reach();
        await using var rig = Make(reach, OtherFolder, MineFolder);
        rig.Server.BeforeAnswering = handshake =>
        {
            if (handshake == 2) reach.Hold("Other");
            return Task.CompletedTask;
        };
        await rig.Registry.OpenDocumentAsync(Mine, "", isProjectMember: true, token);

        rig.Transports.Single().Drop();

        (await Comes(() => rig.Server.Handshakes == 3)).Should().BeTrue("a server can't be told its root has gone, so it is started again");
        (await Comes(() => rig.Server.Opens.Any(open => open.Uri == Mine && open.Handshake == 3))).Should().BeTrue("and served the rest");
        (await rig.SentAsync()).Last(body => body.Contains("\"initialize\"")).Should().NotContain("Other");
    }

    // The two would have to disagree about one path for this to happen, and no path is known to do it. It would go round for
    // ever if they did, naming what is held each time.
    [Fact]
    public async Task A_server_that_starting_again_doesnt_help_is_stopped_until_something_changes()
    {
        var token = TestContext.Current.CancellationToken;
        var reach = new Reach(never: named => named.StartsWith("file:", StringComparison.Ordinal) && named.EndsWith("Other", StringComparison.Ordinal));
        await using var rig = Make(reach, OtherFolder);
        LanguageServerConnection Row() => rig.Registry.Connections.Single();
        async Task ShouldStayStoppedAt(int handshakes, string because)
        {
            await Task.Delay(500, token);
            rig.Server.Handshakes.Should().Be(handshakes, because);
            Row().State.Should().Be(LanguageConnectionState.NotStarted, because);
            Row().Attempt!.Steps.Last().Detail.Should().Be("Waiting", because);
        }

        await rig.Registry.OpenDocumentAsync(Mine, "", isProjectMember: true, token);

        (await Comes(() => rig.Server.Handshakes >= 2 && Row().State == LanguageConnectionState.NotStarted)).Should().BeTrue();
        await ShouldStayStoppedAt(2, "it was started again once");

        await rig.Registry.OpenDocumentAsync(new Uri(Path.Combine(MineFolder, "Module3.bas")).AbsoluteUri, "", isProjectMember: true, token);
        await ShouldStayStoppedAt(2, "a document isn't a change to what it may be told");

        await rig.Registry.RestartAsync("theirs", token);
        await ShouldStayStoppedAt(2, "and neither is Restart");

        reach.Hold(null);
        (await Comes(() => rig.Server.Handshakes == 4 && Row().State == LanguageConnectionState.NotStarted)).Should().BeTrue("something changed, so it is tried again");
        await ShouldStayStoppedAt(4, "and stopped again, since it still doesn't help");
    }
}
