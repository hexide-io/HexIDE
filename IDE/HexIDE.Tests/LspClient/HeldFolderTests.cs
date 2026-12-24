using System.Collections.Concurrent;
using System.Text.Json;
using HexIDE.Lsp;
using Microsoft.Extensions.Logging;
using Nerdbank.Streams;
using StreamJsonRpc;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// The folders a server is given in its handshake, when a project comes to wait for its code-trust answer afterwards or while
/// the server starts (#7906). Each test drives a real <see cref="VBLspClient"/> made by the registry, talking to a server in
/// this process, and reads what that server was sent.
/// </summary>
public sealed class HeldFolderTests : IDisposable
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "hexide-held-folder"));
    private static readonly string MineFolder = Path.Combine(Root, "Mine");
    private static readonly string OtherFolder = Path.Combine(Root, "Other");
    private static readonly string Mine = new Uri(Path.Combine(MineFolder, "Module1.bas")).AbsoluteUri;
    private readonly List<IDisposable> disposables = [];

    public void Dispose()
    {
        foreach (var disposable in disposables)
        {
            try { disposable.Dispose(); } catch { /* teardown is best effort */ }
        }
    }

    // Holds whatever names a folder in it.
    private sealed class Reach : ILanguageServerReach
    {
        public volatile string? Waiting;

        public bool MayTell(string uriOrPath) => Waiting is not { } name || !uriOrPath.Contains(name, StringComparison.Ordinal);

        public Task<bool> AskAsync(string serverName, string uriOrPath, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public event Action? Changed;

        public string HeldReason => "Waiting";

        public void Hold(string name)
        {
            Waiting = name;
            Changed?.Invoke();
        }
    }

    private sealed class Told(Reach reach, string first, string second) : ILspWorkspace
    {
        public string? Directory => reach.MayTell(first) ? first : null;

        public IReadOnlyList<LspWorkspaceFolder> Folders =>
            new[] { first, second }.Where(reach.MayTell).Select(folder => new LspWorkspaceFolder(Path.GetFileName(folder), folder)).ToList();
    }

    private sealed class Server(bool hearsChanges, Task? answers = null)
    {
        public readonly TaskCompletionSource Asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly ConcurrentQueue<string> Sent = new();

        [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
        public async Task<JsonElement> Initialize(JsonElement p)
        {
            Sent.Enqueue("root " + p.GetProperty("rootUri"));
            Sent.Enqueue("folders " + p.GetProperty("workspaceFolders"));
            Asked.TrySetResult();
            if (answers is not null) await answers;
            return JsonDocument.Parse("{\"capabilities\":{\"textDocumentSync\":1,\"workspace\":{\"workspaceFolders\":{\"supported\":true,\"changeNotifications\":"
                + (hearsChanges ? "true" : "false") + "}}}}").RootElement.Clone();
        }

        [JsonRpcMethod("initialized")]
        public void Initialized(JsonElement _) { }

        [JsonRpcMethod("textDocument/didOpen", UseSingleObjectParameterDeserialization = true)]
        public void Opened(JsonElement p) => Sent.Enqueue("open " + p.GetProperty("textDocument").GetProperty("uri"));

        [JsonRpcMethod("workspace/didChangeWorkspaceFolders", UseSingleObjectParameterDeserialization = true)]
        public void FoldersChanged(JsonElement p) => Sent.Enqueue("change " + p.GetProperty("event"));

        [JsonRpcMethod("shutdown")]
        public object? Shutdown() => null;

        [JsonRpcMethod("exit")]
        public void Exit() => Sent.Enqueue("exit");

        public bool Names(string kind, string folder) =>
            Sent.Any(line => line.StartsWith(kind, StringComparison.Ordinal) && line.Contains("/" + folder, StringComparison.Ordinal));
    }

    private VBLspClient Connection(Server server, ILspWorkspace workspace)
    {
        var (clientSide, serverSide) = FullDuplexStream.CreatePair();
        var rpc = new JsonRpc(new LspMessageHandler(serverSide, serverSide, new SystemTextJsonFormatter()), server);
        rpc.StartListening();
        disposables.Add(rpc);
        var transport = Substitute.For<ILspTransport>();
        transport.IsAlive.Returns(true);
        transport.ConnectAsync(Arg.Any<IJsonRpcMessageFormatter>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IJsonRpcMessageHandler?>(
                new LspMessageHandler(clientSide, clientSide, ci.Arg<IJsonRpcMessageFormatter>())));
        return new VBLspClient(transport, Substitute.For<ILogger<VBLspClient>>(), DocumentLanguage.Vb6, workspace: workspace);
    }

    private LspClientRegistry Registry(Reach reach, ILspWorkspace workspace, params Server[] servers)
    {
        var made = 0;
        return new LspClientRegistry(
        [
            new LanguageServerRegistration("theirs", "Their Server", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
                () => Connection(servers[Math.Min(made++, servers.Length - 1)], workspace)),
        ], Substitute.For<ILogger<LspClientRegistry>>(), reach: reach);
    }

    private static async Task<bool> Comes(Func<bool> condition, int milliseconds = 10000)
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
    public async Task A_server_that_hears_no_folder_changes_starts_again_when_one_of_its_folders_comes_to_wait()
    {
        var reach = new Reach();
        var first = new Server(hearsChanges: false);
        var second = new Server(hearsChanges: false);
        await using var registry = Registry(reach, new Told(reach, MineFolder, OtherFolder), first, second);
        await registry.OpenDocumentAsync(Mine, "", isProjectMember: true, TestContext.Current.CancellationToken);
        first.Names("folders", "Other").Should().BeTrue();

        reach.Hold("Other");

        (await Comes(() => second.Names("open", "Mine"))).Should().BeTrue("the rest of the workspace goes on being served");
        second.Names("root", "Mine").Should().BeTrue();
        second.Sent.Should().NotContain(line => line.Contains("Other"));
    }

    [Fact]
    public async Task A_server_that_hears_folder_changes_is_told_the_folder_has_gone_and_goes_on()
    {
        var reach = new Reach();
        var first = new Server(hearsChanges: true);
        var second = new Server(hearsChanges: true);
        await using var registry = Registry(reach, new Told(reach, MineFolder, OtherFolder), first, second);
        await registry.OpenDocumentAsync(Mine, "", isProjectMember: true, TestContext.Current.CancellationToken);

        reach.Hold("Other");

        (await Comes(() => first.Names("change", "Other"))).Should().BeTrue();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        second.Sent.Should().BeEmpty("nothing it can't be told about is left with it, so it isn't started again");
    }

    // A workspace whose root can't be told about any more after it has been read a number of times.
    private sealed class Closing(int reads) : ILspWorkspace
    {
        private int read;

        public string? Directory => Interlocked.Increment(ref read) <= reads ? MineFolder : null;

        public IReadOnlyList<LspWorkspaceFolder> Folders => [];
    }

    // What is remembered as sent decides whether the server has to start again, so it's what the handshake held, whenever the
    // project came to wait.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task The_root_remembered_as_sent_is_the_one_in_the_handshake(int reads)
    {
        var server = new Server(hearsChanges: false);
        await using var client = Connection(server, new Closing(reads));

        await client.StartAsync(TestContext.Current.CancellationToken);

        server.Sent.First().Should().Be("root " + client.SentWorkspaceRootUri);
    }

    // The handshake is sent, and the project comes to wait before the server answers it.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task What_a_handshake_named_is_looked_at_again_when_the_start_ends(bool hearsChanges, bool rootHeld)
    {
        var reach = new Reach();
        var answered = new TaskCompletionSource();
        var first = new Server(hearsChanges, answered.Task);
        var second = new Server(hearsChanges);
        var workspace = rootHeld ? new Told(reach, OtherFolder, MineFolder) : new Told(reach, MineFolder, OtherFolder);
        await using var registry = Registry(reach, workspace, first, second);
        var opening = registry.OpenDocumentAsync(Mine, "", isProjectMember: true, TestContext.Current.CancellationToken);
        await first.Asked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        first.Names("folders", "Other").Should().BeTrue();

        reach.Hold("Other");
        answered.SetResult();
        await opening;

        // A folder the server can be told about is withdrawn. A root can't be, so that server starts again.
        if (hearsChanges && !rootHeld)
            (await Comes(() => first.Names("change", "Other"))).Should().BeTrue();
        else
        {
            (await Comes(() => second.Names("open", "Mine"))).Should().BeTrue();
            second.Sent.Should().NotContain(line => line.Contains("Other"));
        }
    }
}
