using System.Text.Json;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using Microsoft.Extensions.Logging;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// Every route by which a language server not HexIDE's own could be told about a project still waiting for its code-trust
/// answer (#7484, #6907): a document's open, a request or change about it, a restart's replay, a server an add-in registers
/// later, and the answer that clears it. Each asserts what reached the server, not what the registry returned.
/// </summary>
public sealed class ServerReachRoutingTests
{
    private const string Held = "file:///C:/Downloaded/Module1.bas";
    private const string Mine = "file:///C:/Mine/Module1.bas";

    private const string Capabilities = """
        {"textDocumentSync":{"openClose":true,"change":1},"hoverProvider":true}
        """;

    private sealed class FakeReach : ILanguageServerReach
    {
        public readonly HashSet<string> Waiting = new(StringComparer.Ordinal);
        public int Asked;
        // When set, the question stays up until the test answers it.
        public TaskCompletionSource<bool>? Question;

        public bool MayTell(string uriOrPath) => !Waiting.Contains(uriOrPath);

        public Task<bool> AskAsync(string serverName, string uriOrPath, CancellationToken cancellationToken = default)
        {
            // Every question here is answered No, or left open: the server stays held until Clear.
            Asked++;
            return Question?.Task ?? Task.FromResult(false);
        }

        public event Action? Changed;

        public string HeldReason => "Waiting for the project's code-trust answer";

        public void Clear(string uri)
        {
            Waiting.Remove(uri);
            Changed?.Invoke();
        }
    }

    private static ILspClient Server()
    {
        var client = Substitute.For<ILspClient>();
        client.IsRunning.Returns(true);
        client.AdvertisedCapabilities.Returns(JsonDocument.Parse(Capabilities).RootElement.Clone());
        return client;
    }

    // A server the person attached, and HexIDE's own, below it as the bundled server is.
    private static (LspClientRegistry Registry, Func<int> Made, Func<int> Launched) Registry(FakeReach reach, ILspClient external,
        ILspClient own, IWorkspaceArtifactService? artifacts = null)
    {
        var made = 0;
        var launched = 0;
        var registry = new LspClientRegistry(
        [
            new LanguageServerRegistration("theirs", "Their Server", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
                () => { made++; return external; }, BeforeLaunch: _ => { launched++; return Task.CompletedTask; }),
            new LanguageServerRegistration("hexide.vb6", "HexIDE's", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
                () => own, LanguageServerRegistration.BundledPriority) { Bundled = true, OwnServer = true },
        ], Substitute.For<ILogger<LspClientRegistry>>(), artifacts: artifacts, reach: reach);
        return (registry, () => made, () => launched);
    }

    [Fact]
    public async Task Opening_a_held_document_starts_and_tells_no_external_server_but_HexIDEs_own_serves_it()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var external = Server();
        var own = Server();
        var artifacts = Substitute.For<IWorkspaceArtifactService>();
        var (registry, made, launched) = Registry(reach, external, own, artifacts);
        await using var _ = registry;

        await registry.OpenDocumentAsync(Held, "Sub A()\r\nEnd Sub\r\n", isProjectMember: true, TestContext.Current.CancellationToken);

        reach.Asked.Should().Be(1);
        made().Should().Be(0, "no client was made for it");
        launched().Should().Be(0, "nothing ran before a launch");
        await artifacts.DidNotReceive().PrepareAsync(Arg.Is<LanguageServerRegistration>(r => r.Id == "theirs"), Arg.Any<CancellationToken>());
        await external.DidNotReceive().OpenDocumentAsync(Held, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await own.Received(1).OpenDocumentAsync(Held, Arg.Any<string>(), Arg.Any<CancellationToken>());
        registry.Connections.Single(c => c.Id == "theirs").Attempt!.Steps.Single().Detail
            .Should().Be("Waiting for the project's code-trust answer");
    }

    [Fact]
    public async Task HexIDEs_own_server_is_opened_on_a_held_document_while_the_question_is_still_up()
    {
        var reach = new FakeReach { Waiting = { Held }, Question = new TaskCompletionSource<bool>() };
        var external = Server();
        var own = Server();
        var (registry, made, _) = Registry(reach, external, own);
        await using var _r = registry;

        var opening = registry.OpenDocumentAsync(Held, "text", isProjectMember: true, TestContext.Current.CancellationToken);

        await WaitFor(() => reach.Asked == 1);
        await own.Received(1).OpenDocumentAsync(Held, Arg.Any<string>(), Arg.Any<CancellationToken>());
        registry.Connections.Single(c => c.Id == "theirs").Attempt!.Steps.Single().Detail
            .Should().Be("Waiting for the project's code-trust answer", "the row says so while the question is up");
        made().Should().Be(0);
        reach.Question.SetResult(false);
        await opening;
        made().Should().Be(0);
    }

    [Fact]
    public async Task A_running_external_server_hears_nothing_about_a_held_document()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var external = Server();
        var own = Server();
        var (registry, made, _) = Registry(reach, external, own);
        await using var _r = registry;
        await registry.OpenDocumentAsync(Mine, "", isProjectMember: true, TestContext.Current.CancellationToken);
        made().Should().Be(1, "it serves a project it may be told about");

        await registry.OpenDocumentAsync(Held, "", isProjectMember: true, TestContext.Current.CancellationToken);
        await registry.ChangeDocumentAsync(Held, 2, "changed", TestContext.Current.CancellationToken);
        await registry.RequestHoverAsync(Held, new Position(0, 0), TestContext.Current.CancellationToken);

        await external.DidNotReceive().OpenDocumentAsync(Held, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await external.DidNotReceive().ChangeDocumentAsync(Held, Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await external.DidNotReceive().RequestHoverAsync(Held, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await own.Received(1).ChangeDocumentAsync(Held, 2, "changed", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_answer_that_clears_the_project_opens_the_held_document_and_tells_a_running_server_its_folders()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var external = Server();
        var own = Server();
        var (registry, made, _) = Registry(reach, external, own);
        await using var _r = registry;
        await registry.OpenDocumentAsync(Mine, "", isProjectMember: true, TestContext.Current.CancellationToken);
        await registry.OpenDocumentAsync(Held, "text", isProjectMember: true, TestContext.Current.CancellationToken);

        reach.Clear(Held);

        await WaitFor(() => external.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ILspClient.OpenDocumentAsync)
            && Held.Equals(c.GetArguments()[0])));
        await external.Received().UpdateWorkspaceFoldersAsync(Arg.Any<CancellationToken>());
        made().Should().Be(1);
    }

    [Fact]
    public async Task An_answer_starts_an_external_server_that_only_a_held_document_claims()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var external = Server();
        var (registry, made, _) = Registry(reach, external, Server());
        await using var _r = registry;
        await registry.OpenDocumentAsync(Held, "text", isProjectMember: true, TestContext.Current.CancellationToken);
        made().Should().Be(0);

        reach.Clear(Held);

        await WaitFor(() => made() == 1);
        await WaitFor(() => external.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ILspClient.OpenDocumentAsync)));
    }

    [Fact]
    public async Task A_restart_replays_no_held_document()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var first = Server();
        var replacement = Server();
        var made = 0;
        await using var registry = new LspClientRegistry(
        [
            new LanguageServerRegistration("theirs", "Their Server", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
                () => ++made == 1 ? first : replacement),
        ], Substitute.For<ILogger<LspClientRegistry>>(), reach: reach);
        await registry.OpenDocumentAsync(Mine, "", isProjectMember: true, TestContext.Current.CancellationToken);
        await registry.OpenDocumentAsync(Held, "", isProjectMember: true, TestContext.Current.CancellationToken);

        await registry.RestartAsync("theirs", TestContext.Current.CancellationToken);

        await WaitFor(() => replacement.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ILspClient.OpenDocumentAsync)));
        await replacement.Received(1).OpenDocumentAsync(Mine, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await replacement.DidNotReceive().OpenDocumentAsync(Held, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_server_an_add_in_registers_later_is_not_opened_on_a_held_document()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var own = Server();
        await using var registry = new LspClientRegistry(
        [
            new LanguageServerRegistration("hexide.vb6", "HexIDE's", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
                () => own, LanguageServerRegistration.BundledPriority) { Bundled = true, OwnServer = true },
        ], Substitute.For<ILogger<LspClientRegistry>>(), reach: reach);
        await registry.OpenDocumentAsync(Held, "", isProjectMember: true, TestContext.Current.CancellationToken);
        var late = Server();
        var made = 0;

        registry.Add(new LanguageServerRegistration("late", "Late", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
            () => { made++; return late; }, AddinId: "com.example.late"));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        made.Should().Be(0);
        await late.DidNotReceive().OpenDocumentAsync(Held, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Two_external_claimants_are_asked_about_in_one_question()
    {
        var reach = new FakeReach { Waiting = { Held } };
        await using var registry = new LspClientRegistry(
        [
            new LanguageServerRegistration("one", "One", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6, Server),
            new LanguageServerRegistration("two", "Two", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6, Server),
        ], Substitute.For<ILogger<LspClientRegistry>>(), reach: reach);

        await registry.OpenDocumentAsync(Held, "", isProjectMember: true, TestContext.Current.CancellationToken);

        reach.Asked.Should().Be(1);
    }

    private sealed class MovingWorkspace : ILspWorkspace
    {
        public string? Directory { get; set; }
        public IReadOnlyList<LspWorkspaceFolder> Folders => Directory is null ? [] : [new("P", Directory)];
    }

    [Fact]
    public async Task A_workspace_move_reopens_no_held_document_on_an_external_server()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var first = Server();
        var replacement = Server();
        var made = 0;
        var workspace = new MovingWorkspace { Directory = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "Mine")) };
        await using var registry = new LspClientRegistry(
        [
            new LanguageServerRegistration("theirs", "Their Server", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
                () => ++made == 1 ? first : replacement),
        ], Substitute.For<ILogger<LspClientRegistry>>(), workspace, reach: reach);
        await registry.OpenDocumentAsync(Mine, "", isProjectMember: true, TestContext.Current.CancellationToken);
        await registry.OpenDocumentAsync(Held, "", isProjectMember: true, TestContext.Current.CancellationToken);
        made.Should().Be(1);

        workspace.Directory = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "Elsewhere"));
        await registry.WorkspaceChangedAsync(TestContext.Current.CancellationToken);

        await WaitFor(() => replacement.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ILspClient.OpenDocumentAsync)));
        await replacement.Received(1).OpenDocumentAsync(Mine, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await replacement.DidNotReceive().OpenDocumentAsync(Held, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await first.DidNotReceive().OpenDocumentAsync(Held, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(20, TestContext.Current.CancellationToken);
        condition().Should().BeTrue();
    }
}
