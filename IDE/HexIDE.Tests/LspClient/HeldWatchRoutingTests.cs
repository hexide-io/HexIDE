using System.Collections.Concurrent;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using Microsoft.Extensions.Logging;
using Nerdbank.Streams;
using StreamJsonRpc;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// A server that registers a file watch hears nothing about a project still waiting for its code-trust answer (#7632). A
/// server can watch any folder it names, and what the connection's own watcher sees goes to it without passing through the
/// registry's gate on HexIDE's notices (#7484), so the connection asks the registry's question as it sends. Each test drives
/// a real <see cref="VBLspClient"/> made by the registry, talking to a server in this process, and reads what reached that
/// server.
/// </summary>
public sealed class HeldWatchRoutingTests : IAsyncDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-held-watch-" + Guid.NewGuid().ToString("N"));
    private readonly HashSet<string> marked = new(StringComparer.OrdinalIgnoreCase);
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly IProjectManager manager = Substitute.For<IProjectManager>();
    private readonly List<ProjectDefinition> loaded = [];
    private readonly List<IDisposable> disposables = [];
    private readonly CodeTrust trust;
    private TaskCompletionSource<MessageBoxResult> answer = new();

    public HeldWatchRoutingTests()
    {
        Directory.CreateDirectory(directory);
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.CodeTrust.ReaderPrompt" => "Start {0} for {1}? {2}",
            "Str.CodeTrust.Downloaded" => "{0} (downloaded)",
            "Str.Lsp.WaitingForTrust" => "Waiting",
            var key => key,
        });
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
                Arg.Any<Window?>(), Arg.Any<MessageBoxLayout>())
            .Returns(_ => answer.Task);
        manager.LoadedProjects.Returns(_ => loaded.ToList());
        trust = new CodeTrust(windows, localization, path => marked.Contains(Path.GetFullPath(path)));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var disposable in disposables)
        {
            try { disposable.Dispose(); } catch { /* teardown is best effort */ }
        }
        await Task.Yield();
        try { Directory.Delete(directory, true); } catch (IOException) { }
    }

    /// <summary>A server that registers watches and records each watched-file notice it is sent.</summary>
    private sealed class WatchingServer
    {
        public JsonRpc? Rpc;
        public readonly ConcurrentQueue<string> Changed = new();

        [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
        public JsonElement Initialize(JsonElement _) =>
            JsonDocument.Parse("""{"capabilities":{"textDocumentSync":1,"workspace":{"workspaceFolders":{"supported":true,"changeNotifications":true}}}}""")
                .RootElement.Clone();

        [JsonRpcMethod("initialized")]
        public void Initialized(JsonElement _) { }

        [JsonRpcMethod("textDocument/didOpen", UseSingleObjectParameterDeserialization = true)]
        public void Opened(JsonElement _) { }

        [JsonRpcMethod("workspace/didChangeWorkspaceFolders", UseSingleObjectParameterDeserialization = true)]
        public void FoldersChanged(JsonElement _) { }

        [JsonRpcMethod("workspace/didChangeWatchedFiles", UseSingleObjectParameterDeserialization = true)]
        public void WatchedFilesChanged(JsonElement p)
        {
            foreach (var change in p.GetProperty("changes").EnumerateArray())
                Changed.Enqueue(change.GetProperty("uri").GetString()!);
        }

        // An absolute watch on a folder of the server's choosing: nothing about the workspace it was told is needed for it.
        public Task<JsonElement> WatchAsync(string folder) =>
            Rpc!.InvokeWithParameterObjectAsync<JsonElement>("client/registerCapability", new
            {
                registrations = new[]
                {
                    new
                    {
                        id = "watch-1", method = "workspace/didChangeWatchedFiles",
                        registerOptions = new { watchers = new[] { new { globPattern = folder.Replace('\\', '/') + "/**", kind = 7 } } },
                    },
                },
            });
    }

    // A real connection the registry makes, over an in-process stream to `server`.
    private VBLspClient Connection(WatchingServer server)
    {
        var (clientSide, serverSide) = FullDuplexStream.CreatePair();
        var serverRpc = new JsonRpc(new LspMessageHandler(serverSide, serverSide, new SystemTextJsonFormatter()), server);
        server.Rpc = serverRpc;
        serverRpc.StartListening();
        disposables.Add(serverRpc);
        var transport = Substitute.For<ILspTransport>();
        transport.IsAlive.Returns(true);
        transport.ConnectAsync(Arg.Any<IJsonRpcMessageFormatter>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IJsonRpcMessageHandler?>(
                new LspMessageHandler(clientSide, clientSide, ci.Arg<IJsonRpcMessageFormatter>())));
        var workspace = Substitute.For<ILspWorkspace>();
        workspace.Folders.Returns([]);
        return new VBLspClient(transport, Substitute.For<ILogger<VBLspClient>>(), DocumentLanguage.Vb6, workspace: workspace);
    }

    private string Folder(string name)
    {
        var path = Path.Combine(directory, name);
        Directory.CreateDirectory(path);
        return Path.GetFullPath(path);
    }

    // A project held because its module came from outside this computer.
    private string HeldProject(string folder)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Held") { AbsolutePath = Path.Combine(folder, "Held.vbp") };
        File.WriteAllText(project.AbsolutePath, "x");
        var module = Path.Combine(folder, "Module1.bas");
        File.WriteAllText(module, "x");
        project.AddModule(new ModuleDefinition(project, "Module1", ModuleKind.StandardModule) { AbsolutePath = module });
        marked.Add(module);
        loaded.Add(project);
        return module;
    }

    private static string Uri(string path) => new Uri(path).AbsoluteUri;

    // Waits for `server` to hear about `uri`; false when it hasn't within the time.
    private static async Task<bool> Hears(WatchingServer server, string uri, int milliseconds = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < until)
        {
            if (server.Changed.Contains(uri, StringComparer.OrdinalIgnoreCase))
                return true;
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        return false;
    }

    private async Task<(LspClientRegistry Registry, WatchingServer Theirs, WatchingServer Own, LanguageServerReach Reach)> Started()
    {
        var reach = new LanguageServerReach(() => manager, trust, localization);
        var theirs = new WatchingServer();
        var own = new WatchingServer();
        var registry = new LspClientRegistry(
        [
            new LanguageServerRegistration("theirs", "Their Server", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
                () => Connection(theirs)),
            new LanguageServerRegistration("hexide.vb6", "HexIDE's", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
                () => Connection(own), LanguageServerRegistration.BundledPriority) { Bundled = true, OwnServer = true },
        ], Substitute.For<ILogger<LspClientRegistry>>(), reach: reach);
        // Both start on a document of a project nothing holds.
        var mine = Path.Combine(Folder("Mine"), "Module1.bas");
        File.WriteAllText(mine, "x");
        await registry.OpenDocumentAsync(Uri(mine), "", isProjectMember: true, TestContext.Current.CancellationToken);
        return (registry, theirs, own, reach);
    }

    [AvaloniaFact]
    public async Task A_server_watching_a_held_projects_folder_hears_nothing_of_it_until_a_yes_and_HexIDEs_own_hears_it_all()
    {
        var held = Folder("Held");
        var module = HeldProject(held);
        var (registry, theirs, own, reach) = await Started();
        await using var _ = registry;
        reach.MayTell(held).Should().BeFalse("the project waits for its code-trust answer");
        // HexIDE's own server serves the held document, which starts it; the question this puts up stays up until the Yes below.
        await registry.OpenDocumentAsync(Uri(module), "", isProjectMember: true, TestContext.Current.CancellationToken);

        await theirs.WatchAsync(held);
        await own.WatchAsync(held);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        File.WriteAllText(module, "Sub Changed()\r\nEnd Sub\r\n");

        (await Hears(own, Uri(module))).Should().BeTrue("HexIDE's own server is told about a held project");
        await Task.Delay(400, TestContext.Current.CancellationToken);
        theirs.Changed.Should().BeEmpty("its disk watcher's event is held back as it is sent");

        // HexIDE's own notice about the same file reaches the connection too, and is held there as well as in the registry.
        registry.NotifyWatchedFile(module, 2);
        await Task.Delay(400, TestContext.Current.CancellationToken);
        theirs.Changed.Should().BeEmpty();

        answer.SetResult(MessageBoxResult.Yes);
        (await reach.AskAsync("Their Server", Uri(module), TestContext.Current.CancellationToken)).Should().BeTrue();
        reach.MayTell(held).Should().BeTrue();
        File.WriteAllText(module, "Sub ChangedAgain()\r\nEnd Sub\r\n");

        (await Hears(theirs, Uri(module))).Should().BeTrue("once a Yes clears the project, its changes reach the server");
    }

    [AvaloniaFact]
    public async Task A_server_watching_a_folder_holding_a_held_project_hears_about_the_rest_of_it()
    {
        var parent = Folder("Parent");
        var held = Path.Combine(parent, "Held");
        Directory.CreateDirectory(held);
        var module = HeldProject(held);
        var other = Path.Combine(parent, "Notes.txt");
        File.WriteAllText(other, "x");
        var (registry, theirs, _, _) = await Started();
        await using var _r = registry;

        await theirs.WatchAsync(parent);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        File.WriteAllText(module, "Sub Changed()\r\nEnd Sub\r\n");
        File.WriteAllText(other, "y");

        (await Hears(theirs, Uri(other))).Should().BeTrue("a file outside the held project is told");
        await Task.Delay(400, TestContext.Current.CancellationToken);
        theirs.Changed.Should().NotContain(uri => string.Equals(uri, Uri(module), StringComparison.OrdinalIgnoreCase),
            "a file inside it isn't");
    }
}
