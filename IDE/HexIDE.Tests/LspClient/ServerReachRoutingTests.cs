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
    private const string HeldPath = @"C:\Downloaded\Module1.bas";
    private const string HeldToo = "file:///C:/Downloaded/Module2.bas";
    private const string Mine = "file:///C:/Mine/Module1.bas";

    private const string Capabilities = """
        {"textDocumentSync":{"openClose":true,"change":1},"hoverProvider":true,
         "workspace":{"fileOperations":{
           "didCreate":{"filters":[{"pattern":{"glob":"**/*"}}]},
           "didRename":{"filters":[{"pattern":{"glob":"**/*"}}]},
           "didDelete":{"filters":[{"pattern":{"glob":"**/*"}}]}}}}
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

        public void Hold(string uri)
        {
            Waiting.Add(uri);
            Changed?.Invoke();
        }

        public void RaiseChanged() => Changed?.Invoke();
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

        // The open finishes while the question is still up: its caller, a code window, isn't parked behind it.
        await opening.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        reach.Asked.Should().Be(1);
        await own.Received(1).OpenDocumentAsync(Held, Arg.Any<string>(), Arg.Any<CancellationToken>());
        registry.Connections.Single(c => c.Id == "theirs").Attempt!.Steps.Single().Detail
            .Should().Be("Waiting for the project's code-trust answer", "the row says so while the question is up");
        made().Should().Be(0);
        reach.Question.SetResult(false);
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

    [Fact]
    public async Task File_operations_on_a_held_projects_files_reach_no_external_server()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var external = Server();
        var (registry, _, _) = Registry(reach, external, Server());
        await using var _r = registry;
        await registry.OpenDocumentAsync(Mine, "", isProjectMember: true, TestContext.Current.CancellationToken);

        await registry.DidCreateFilesAsync([Held, Mine], TestContext.Current.CancellationToken);
        await registry.DidDeleteFilesAsync([Held], TestContext.Current.CancellationToken);
        await registry.DidRenameFilesAsync([new FileRename(Mine, Held), new FileRename(Held, Mine)],
            TestContext.Current.CancellationToken);

        await external.Received(1).DidCreateFilesAsync(Arg.Is<string[]>(files => files.SequenceEqual(new[] { Mine })),
            Arg.Any<CancellationToken>());
        await external.DidNotReceive().DidDeleteFilesAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>());
        await external.DidNotReceive().DidRenameFilesAsync(Arg.Any<FileRename[]>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_change_on_disk_in_a_held_project_reaches_no_external_server()
    {
        var reach = new FakeReach { Waiting = { Held, HeldPath } };
        var external = Server();
        var own = Server();
        var (registry, _, _) = Registry(reach, external, own);
        await using var _r = registry;
        await registry.OpenDocumentAsync(Mine, "", isProjectMember: true, TestContext.Current.CancellationToken);
        // HexIDE's own server serves the held document, the other server holding it back.
        await registry.OpenDocumentAsync(Held, "", isProjectMember: true, TestContext.Current.CancellationToken);

        registry.NotifyWatchedFile(HeldPath, 2);
        registry.NotifyWatchedFile(@"C:\Mine\Module1.bas", 2);

        external.DidNotReceive().NotifyWatchedFile(HeldPath, Arg.Any<int>());
        external.Received(1).NotifyWatchedFile(@"C:\Mine\Module1.bas", 2);
        own.Received(1).NotifyWatchedFile(HeldPath, 2);
    }

    [Fact]
    public async Task A_person_restarting_a_waiting_server_leaves_it_waiting()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var (registry, made, launched) = Registry(reach, Server(), Server());
        await using var _r = registry;
        await registry.OpenDocumentAsync(Held, "", isProjectMember: true, TestContext.Current.CancellationToken);

        await registry.RestartAsync("theirs", TestContext.Current.CancellationToken);

        made().Should().Be(0);
        launched().Should().Be(0);
        registry.Connections.Single(c => c.Id == "theirs").Attempt!.Steps.Single().Detail
            .Should().Be("Waiting for the project's code-trust answer");
    }

    [Fact]
    public async Task A_server_told_about_a_project_that_then_comes_to_wait_starts_again_without_it()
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
        await registry.OpenDocumentAsync(HeldToo, "", isProjectMember: true, TestContext.Current.CancellationToken);
        await first.Received(1).OpenDocumentAsync(HeldToo, Arg.Any<string>(), Arg.Any<CancellationToken>());

        // A downloaded module joins the project HeldToo is in.
        reach.Hold(HeldToo);

        await WaitFor(() => made == 2);
        await WaitFor(() => replacement.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ILspClient.OpenDocumentAsync)));
        await replacement.Received(1).OpenDocumentAsync(Mine, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await replacement.DidNotReceive().OpenDocumentAsync(HeldToo, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await first.Received().StopAsync();
    }

    // #7906: the server is chosen, then started, and a start can wait for a person. The project it was chosen for can come to
    // wait meanwhile. By each route that starts a server for documents: an open, and a server registered while one is open.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_document_whose_project_came_to_wait_while_the_server_started_is_not_sent(bool registeredLater)
    {
        var reach = new FakeReach();
        var external = Server();
        var starting = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        var theirs = new LanguageServerRegistration("theirs", "Their Server", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
            () => external, BeforeLaunch: async _ => { starting.TrySetResult(); await started.Task; });
        await using var registry = new LspClientRegistry(registeredLater ? [] : [theirs], Substitute.For<ILogger<LspClientRegistry>>(),
            reach: reach);
        var opening = registry.OpenDocumentAsync(HeldToo, "", isProjectMember: true, TestContext.Current.CancellationToken);
        var added = registeredLater ? registry.Add(theirs).Opened : Task.CompletedTask;
        await starting.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        reach.Hold(HeldToo);
        started.SetResult();
        await Task.WhenAll(opening, added).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await external.DidNotReceive().OpenDocumentAsync(HeldToo, Arg.Any<string>(), Arg.Any<CancellationToken>());
        reach.Asked.Should().BeGreaterThan(0, "the person is asked, and a Yes opens it");
        reach.Clear(HeldToo);
        await WaitFor(() => external.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ILspClient.OpenDocumentAsync)));
    }

    [Fact]
    public async Task A_project_that_comes_to_wait_while_its_document_is_being_sent_still_finds_the_server_it_was_sent_to()
    {
        var reach = new FakeReach();
        var external = Server();
        var sent = new TaskCompletionSource();
        external.OpenDocumentAsync(HeldToo, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(sent.Task);
        var (registry, _, _) = Registry(reach, external, Server());
        await using var _r = registry;
        var opening = registry.OpenDocumentAsync(HeldToo, "", isProjectMember: true, TestContext.Current.CancellationToken);
        await WaitFor(() => external.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ILspClient.OpenDocumentAsync)));

        reach.Hold(HeldToo);

        await WaitFor(() => external.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ILspClient.StopAsync)));
        sent.SetResult();
        await opening;
    }

    [Fact]
    public async Task A_server_told_only_about_a_project_that_comes_to_wait_is_stopped_and_waits_with_it()
    {
        var reach = new FakeReach();
        var first = Server();
        var made = 0;
        await using var registry = new LspClientRegistry(
        [
            new LanguageServerRegistration("theirs", "Their Server", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
                () => { made++; return first; }),
        ], Substitute.For<ILogger<LspClientRegistry>>(), reach: reach);
        await registry.OpenDocumentAsync(HeldToo, "", isProjectMember: true, TestContext.Current.CancellationToken);
        made.Should().Be(1);

        // A downloaded module joins the only project the server was serving.
        reach.Hold(HeldToo);

        await WaitFor(() => first.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(ILspClient.StopAsync)));
        await WaitFor(() => reach.Asked >= 1);
        made.Should().Be(1, "nothing it may be told about is left, so it waits rather than starting again");
        registry.Connections.Single(c => c.Id == "theirs").Attempt!.Steps.Single().Detail
            .Should().Be("Waiting for the project's code-trust answer");
    }

    [Fact]
    public async Task Closing_a_document_its_server_was_told_before_its_project_came_to_wait_closes_it_there()
    {
        var reach = new FakeReach();
        var external = Server();
        var (registry, _, _) = Registry(reach, external, Server());
        await using var _r = registry;
        await registry.OpenDocumentAsync(HeldToo, "", isProjectMember: true, TestContext.Current.CancellationToken);
        reach.Waiting.Add(HeldToo);

        await registry.CloseDocumentAsync(HeldToo, TestContext.Current.CancellationToken);

        await external.Received(1).CloseDocumentAsync(HeldToo, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_question_passed_over_is_asked_again_once_anything_changes()
    {
        var reach = new FakeReach { Waiting = { Held } };
        var (registry, _, _) = Registry(reach, Server(), Server());
        await using var _r = registry;
        await registry.OpenDocumentAsync(Held, "", isProjectMember: true, TestContext.Current.CancellationToken);
        reach.Asked.Should().Be(1);

        // As when the run question that was up is answered.
        reach.RaiseChanged();

        await WaitFor(() => reach.Asked == 2);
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
