using System.Text.Json;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using Microsoft.Extensions.Logging;
using Nerdbank.Streams;
using StreamJsonRpc;

namespace HexIDE.Tests.LspClient;

public class CodeActionTests : IAsyncDisposable
{
    private readonly Peer peer = new();
    private JsonRpc? server;
    private VBLspClient? client;
    private static readonly HexIDE.Lsp.Messages.Range Range = new(new(2, 1), new(2, 5));

    private async Task<ILspClient> Connect(bool start = true)
    {
        var (local, remote) = FullDuplexStream.CreatePair();
        server = new JsonRpc(new LspMessageHandler(remote, remote, new SystemTextJsonFormatter()), peer);
        server.StartListening();
        var transport = Substitute.For<ILspTransport>();
        transport.IsAlive.Returns(true);
        transport.ConnectAsync(Arg.Any<IJsonRpcMessageFormatter>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IJsonRpcMessageHandler?>(new LspMessageHandler(local, local, ci.Arg<IJsonRpcMessageFormatter>())));
        client = new VBLspClient(transport, Substitute.For<ILogger<VBLspClient>>(), "vb6");
        if (start) await client.StartAsync(TestContext.Current.CancellationToken);
        return client;
    }

    [Fact]
    public async Task KindFilterAndActionKindsSurviveTheWire()
    {
        peer.Actions = """[{"title":"Sort","kind":"source.sortMembers","data":{"id":42}},{"title":"Fix","diagnostics":[{}]}]""";
        var sut = await Connect();
        var actions = await sut.RequestCodeActionsAsync("file:///a.bas", Range, [], ["source"], TestContext.Current.CancellationToken);
        peer.Request!.Value.GetProperty("context").GetProperty("only").EnumerateArray().Select(v => v.GetString()).Should().Equal("source");
        peer.Request.Value.GetProperty("range").Deserialize<HexIDE.Lsp.Messages.Range>().Should().Be(Range);
        actions[0].Kind.Should().Be("source.sortMembers");
        actions[1].IsQuickFix.Should().BeTrue();
    }

    [Fact]
    public async Task DiagnosticsAndOpaqueDataReachTheServerUnchanged()
    {
        var sut = await Connect();
        const string data = "{\"number\":1.00, \"escaped\":\"\\u0041\"}";
        using var token = JsonDocument.Parse(data);
        var diagnostic = new Diagnostic(Range, "problem", Data: token.RootElement.Clone());
        var actions = await sut.RequestCodeActionsAsync("file:///a.bas", Range, [diagnostic], TestContext.Current.CancellationToken);
        actions.Select(a => a.Title).Should().Equal("Fix", "Unavailable", "Lazy");
        peer.Request!.Value.GetProperty("textDocument").GetProperty("uri").GetString().Should().Be("file:///a.bas");
        peer.Request.Value.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32().Should().Be(2);
        var context = peer.Request.Value.GetProperty("context");
        context.GetProperty("triggerKind").GetInt32().Should().Be(1);
        context.GetProperty("only").EnumerateArray().Select(v => v.GetString()).Should().Equal("quickfix");
        context.GetProperty("diagnostics")[0].GetProperty("data").GetRawText().Should().Be(data);
        actions[1].DisabledReason.Should().Be("Save first");
    }

    [Fact]
    public async Task InitializeDeclaresTheRelayCapabilities()
    {
        await Connect();
        var textDocument = peer.InitializeParams!.Value.GetProperty("capabilities").GetProperty("textDocument");
        textDocument.GetProperty("publishDiagnostics").GetProperty("dataSupport").GetBoolean().Should().BeTrue();
        var caps = textDocument.GetProperty("codeAction");
        caps.GetProperty("dataSupport").GetBoolean().Should().BeTrue();
        caps.GetProperty("disabledSupport").GetBoolean().Should().BeTrue();
        caps.GetProperty("codeActionLiteralSupport").GetProperty("codeActionKind").GetProperty("valueSet")
            .EnumerateArray().Select(v => v.GetString()).Should().Equal("", "quickfix", "refactor", "refactor.extract", "refactor.inline", "refactor.rewrite", "source", "source.organizeImports", "source.fixAll");
        caps.GetProperty("resolveSupport").GetProperty("properties").EnumerateArray().Select(v => v.GetString()).Should().Equal("edit");
    }

    [Fact]
    public async Task LazyPayloadIsResolvedAndItsCommandReturnsToItsOrigin()
    {
        var sut = await Connect();
        var actions = await sut.RequestCodeActionsAsync("file:///a.bas", Range, [], TestContext.Current.CancellationToken);
        var resolved = await actions[2].Resolve!(TestContext.Current.CancellationToken);
        peer.ResolveParams!.Value.GetProperty("data").GetProperty("id").GetInt32().Should().Be(42);
        resolved.Edit.Should().NotBeNull();
        await resolved.Execute!(resolved.Command!, TestContext.Current.CancellationToken);
        peer.CommandParams!.Value.GetProperty("command").GetString().Should().Be("server.fix");
        peer.CommandParams.Value.GetProperty("arguments")[0].GetInt32().Should().Be(42);
        peer.Order.Should().Equal("request", "resolve", "command");
    }

    [Fact]
    public async Task BareCommandsAreKeptAndExecutedWithoutResolve()
    {
        peer.Actions = """[{"title":"Run","command":"server.fix","arguments":[7]}]""";
        var sut = await Connect();
        var action = (await sut.RequestCodeActionsAsync("file:///a.bas", Range, [], TestContext.Current.CancellationToken)).Single();
        action.Resolve.Should().BeNull();
        await action.Execute!(action.Command!, TestContext.Current.CancellationToken);
        peer.CommandParams!.Value.GetProperty("arguments")[0].GetInt32().Should().Be(7);
        peer.ResolveParams.Should().BeNull();
    }

    [Fact]
    public async Task StartupAndAnUnofferingServerStayQuietUntilACapableServerIsAsked()
    {
        peer.Capabilities = "{}";
        var sut = await Connect();
        peer.Request.Should().BeNull();
        (await sut.RequestCodeActionsAsync("file:///a.bas", Range, [], TestContext.Current.CancellationToken)).Should().BeEmpty();
        peer.Request.Should().BeNull();
        await client!.DisposeAsync();
        server!.Dispose();
        peer.Capabilities = "{\"codeActionProvider\":true}";
        sut = await Connect();
        await sut.RequestCodeActionsAsync("file:///a.bas", Range, [], TestContext.Current.CancellationToken);
        peer.Request.Should().NotBeNull();
    }

    [Fact]
    public async Task EveryOfferingClaimantContributesWithItsServerIdentity()
    {
        var capable = new[] { Substitute.For<ILspClient>(), Substitute.For<ILspClient>() };
        foreach (var c in capable)
        {
            c.IsRunning.Returns(true);
            using var caps = JsonDocument.Parse("""{"codeActionProvider":true}""");
            c.AdvertisedCapabilities.Returns(caps.RootElement.Clone());
            c.RequestCodeActionsAsync(Arg.Any<string>(), Range, Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>())
                .Returns([new OfferedCodeAction("", "Fix", null, null, null)]);
        }
        var silent = Substitute.For<ILspClient>();
        silent.IsRunning.Returns(true);
        await using var registry = new LspClientRegistry([
            new LanguageServerRegistration("first", "First", [".bas"], "vb6", () => capable[0]),
            new LanguageServerRegistration("second", "Second", [".bas"], "vb6", () => capable[1]),
            new LanguageServerRegistration("silent", "Silent", [".bas"], "vb6", () => silent)],
            Substitute.For<ILogger<LspClientRegistry>>());
        await registry.OpenDocumentAsync("file:///a.bas", "code", TestContext.Current.CancellationToken);
        var diagnostic = new Diagnostic(Range, "problem");
        foreach (var owner in new[] { "first", "second" })
            await registry.InjectDiagnosticsAsync("file:///a.bas", [diagnostic], owner);
        var actions = await registry.RequestCodeActionsAsync("file:///a.bas", Range, [diagnostic], TestContext.Current.CancellationToken);
        actions.Select(a => a.Server).Should().BeEquivalentTo("first", "second");
        await silent.DidNotReceive().RequestCodeActionsAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UnlistedActionCommandsNeverReachTheServer()
    {
        peer.Actions = """[{"title":"Run","command":"unknown.fix"}]""";
        var sut = await Connect();
        var action = (await sut.RequestCodeActionsAsync("file:///a.bas", Range, [], TestContext.Current.CancellationToken)).Single();
        await action.Execute!(action.Command!, TestContext.Current.CancellationToken);
        peer.CommandParams.Should().BeNull();
    }

    [Fact]
    public async Task EachClaimantReceivesOnlyItsOwnDiagnosticData()
    {
        var clients = new[] { Substitute.For<ILspClient>(), Substitute.For<ILspClient>() };
        using var caps = JsonDocument.Parse("""{"codeActionProvider":true}""");
        foreach (var c in clients)
        {
            c.IsRunning.Returns(true);
            c.AdvertisedCapabilities.Returns(caps.RootElement.Clone());
            c.RequestCodeActionsAsync(Arg.Any<string>(), Range, Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>())
                .Returns([new OfferedCodeAction("", "Fix", null, null, null)]);
        }
        await using var registry = new LspClientRegistry([
            new LanguageServerRegistration("one", "First server", [".bas"], "vb6", () => clients[0]),
            new LanguageServerRegistration("two", "Second server", [".bas"], "vb6", () => clients[1])],
            Substitute.For<ILogger<LspClientRegistry>>());
        const string uri = "file:///a.bas";
        await registry.OpenDocumentAsync(uri, "code", TestContext.Current.CancellationToken);
        using var data = JsonDocument.Parse("""{"token":1.00}""");
        var first = new Diagnostic(Range, "same", Data: data.RootElement.Clone());
        var second = new Diagnostic(Range, "same", Data: JsonSerializer.SerializeToElement(2));
        clients[0].DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(clients[0], new PublishDiagnosticsParams(uri, [first]));
        clients[1].DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(clients[1], new PublishDiagnosticsParams(uri, [second]));
        var actions = await registry.RequestCodeActionsAsync(uri, Range, [first, second], TestContext.Current.CancellationToken);
        for (var i = 0; i < 2; i++)
        {
            var expected = i == 0 ? first : second;
            await clients[i].Received(1).RequestCodeActionsAsync(uri, Range,
                Arg.Is<Diagnostic[]>(ds => ds.Length == 1 && ReferenceEquals(ds[0], expected)), Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task EachClaimantReceivesItsOwnFirstDiagnosticRangeOnTheWire()
    {
        await using var first = new CodeActionTests();
        await using var second = new CodeActionTests();
        var clients = new[] { await first.Connect(false), await second.Connect(false) };
        await using var registry = new LspClientRegistry([
            new LanguageServerRegistration("one", "One", [".bas"], "vb6", () => clients[0]),
            new LanguageServerRegistration("two", "Two", [".bas"], "vb6", () => clients[1])],
            Substitute.For<ILogger<LspClientRegistry>>());
        const string uri = "file:///a.bas";
        await registry.OpenDocumentAsync(uri, "code", TestContext.Current.CancellationToken);
        var published = new TaskCompletionSource<Diagnostic[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        registry.DiagnosticsPublished += (_, p) =>
        {
            if (p.Diagnostics.Length == 2) published.TrySetResult(p.Diagnostics);
        };
        var otherRange = new HexIDE.Lsp.Messages.Range(new(2, 0), new(2, 8));
        await first.server!.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics",
            new PublishDiagnosticsParams(uri, [new Diagnostic(Range, "first")]));
        await second.server!.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics",
            new PublishDiagnosticsParams(uri, [new Diagnostic(otherRange, "second")]));
        var diagnostics = await published.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await registry.RequestCodeActionsAsync(uri, Range, diagnostics, TestContext.Current.CancellationToken);
        first.peer.Request!.Value.GetProperty("range").Deserialize<HexIDE.Lsp.Messages.Range>().Should().Be(Range);
        second.peer.Request!.Value.GetProperty("range").Deserialize<HexIDE.Lsp.Messages.Range>().Should().Be(otherRange);
        first.peer.Request.Value.GetProperty("context").GetProperty("diagnostics")[0].GetProperty("message").GetString().Should().Be("first");
        second.peer.Request.Value.GetProperty("context").GetProperty("diagnostics")[0].GetProperty("message").GetString().Should().Be("second");
    }

    [Fact]
    public async Task ClaimantWithoutADiagnosticAtTheCaretIsNotAsked()
    {
        var sut = await Connect(false);
        await using var registry = new LspClientRegistry([
            new LanguageServerRegistration("one", "One", [".bas"], "vb6", () => sut)],
            Substitute.For<ILogger<LspClientRegistry>>());
        const string uri = "file:///a.bas";
        await registry.OpenDocumentAsync(uri, "code", TestContext.Current.CancellationToken);
        await registry.RequestCodeActionsAsync(uri, Range, [new Diagnostic(Range, "another server")], TestContext.Current.CancellationToken);
        peer.Request.Should().BeNull();
    }

    [Fact]
    public async Task ActionGroupUsesTheServerDisplayName()
    {
        var source = Substitute.For<ILspClient>();
        source.IsRunning.Returns(true);
        using var caps = JsonDocument.Parse("""{"codeActionProvider":true}""");
        source.AdvertisedCapabilities.Returns(caps.RootElement.Clone());
        source.RequestCodeActionsAsync(Arg.Any<string>(), Range, Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>())
            .Returns([new OfferedCodeAction("", "Fix", null, null, null)]);
        await using var registry = new LspClientRegistry([
            new LanguageServerRegistration("rdcore-vba", "RDCore VBA", [".bas"], "vb6", () => source)],
            Substitute.For<ILogger<LspClientRegistry>>());
        await registry.OpenDocumentAsync("file:///a.bas", "code", TestContext.Current.CancellationToken);
        var diagnostic = new Diagnostic(Range, "problem");
        await registry.InjectDiagnosticsAsync("file:///a.bas", [diagnostic], "rdcore-vba");
        var actions = await registry.RequestCodeActionsAsync("file:///a.bas", Range, [diagnostic], TestContext.Current.CancellationToken);
        var action = actions.Should().ContainSingle().Which;
        action.Server.Should().Be("rdcore-vba");
        action.ServerDisplayName.Should().Be("RDCore VBA");
    }

    // ── Asked for the lightbulb, and by nobody ──────────────

    [Theory]
    [InlineData("""[{"title":"Without a kind, as RDCore's"}]""", true)]
    [InlineData("""[{"title":"Empty kind","kind":""}]""", true)]
    [InlineData("""[{"title":"Fix","kind":"quickfix"}]""", true)]
    [InlineData("""[{"title":"Fix","kind":"quickfix.ruff.F401"}]""", true)]
    [InlineData("""[{"title":"Run","command":"server.fix"}]""", true)]
    [InlineData("""[{"title":"Unavailable","disabled":{"reason":"Save first"}},{"title":"Fix"}]""", true)]
    [InlineData("""[{"title":"Unavailable","disabled":{"reason":"Save first"}}]""", false)]
    [InlineData("""[{"title":"Extract","kind":"refactor.extract"}]""", false)]
    [InlineData("""[{"title":"Another word","kind":"quickfixes"}]""", false)]
    [InlineData("[]", false)]
    [InlineData("null", false)]
    public async Task OnlyAFixThatCanBeAppliedCounts(string answer, bool expected)
    {
        peer.Actions = answer;
        var sut = await Connect();

        (await sut.HasQuickFixAsync("file:///a.bas", Range, [new Diagnostic(Range, "problem")], TestContext.Current.CancellationToken)).Should().Be(expected);

        peer.Request!.Value.GetProperty("range").Deserialize<HexIDE.Lsp.Messages.Range>().Should().Be(Range);
        var context = peer.Request.Value.GetProperty("context");
        context.GetProperty("triggerKind").GetInt32().Should().Be(2, "nobody asked");
        context.GetProperty("only").EnumerateArray().Select(v => v.GetString()).Should().Equal("quickfix");
        context.GetProperty("diagnostics")[0].GetProperty("message").GetString().Should().Be("problem");
        peer.Order.Should().Equal("request");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"not":"a list"}""")]
    [InlineData("""[{"kind":"quickfix"}]""")]
    public async Task AServerThatFailsHasNoFixAndNothingIsThrown(string? answer)
    {
        peer.Actions = answer ?? "";   // no JSON at all, which the server fails on
        var sut = await Connect();

        (await sut.HasQuickFixAsync("file:///a.bas", Range, [new Diagnostic(Range, "problem")], TestContext.Current.CancellationToken)).Should().BeFalse();
    }

    [Fact]
    public async Task TheNextQuestionWaitsForTheServersAnswerToTheLastOneEvenWhenItWasCancelled()
    {
        var answer = new TaskCompletionSource();
        peer.BeforeAnswering = () => answer.Task;
        var sut = await Connect();
        var problem = new Diagnostic(Range, "problem");
        using var moved = new CancellationTokenSource();
        var first = sut.HasQuickFixAsync("file:///a.bas", Range, [problem], moved.Token);
        await Eventually(() => peer.Requests == 1);
        await moved.CancelAsync();
        (await first).Should().BeFalse();

        var second = sut.HasQuickFixAsync("file:///a.bas", Range, [problem], TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        peer.Requests.Should().Be(1, "the server is still busy with the first");
        // Somebody's own request waits for nothing.
        var asked = sut.RequestCodeActionsAsync("file:///a.bas", Range, [problem], TestContext.Current.CancellationToken);
        await Eventually(() => peer.Requests == 2);

        answer.SetResult();
        (await second).Should().BeTrue();
        (await asked).Should().NotBeEmpty();
        peer.Requests.Should().Be(3);
    }

    // A server that publishes whenever it's asked has the lightbulb ask again each time.
    [Fact]
    public async Task TheSameQuestionIsAskedOnceForTheSameTextAndProblems()
    {
        const string uri = "file:///a.bas";
        var sut = await Connect();
        await sut.OpenDocumentAsync(uri, "code", TestContext.Current.CancellationToken);
        Task<bool> Asks(params Diagnostic[] problems) => sut.HasQuickFixAsync(uri, Range, problems, TestContext.Current.CancellationToken);
        Diagnostic Problem(string text = "problem", int data = 1) => new(Range, text, Data: JsonDocument.Parse(data.ToString()).RootElement);

        (await Asks(Problem())).Should().BeTrue();
        peer.Actions = "[]";
        (await Asks(Problem())).Should().BeTrue();
        peer.Requests.Should().Be(1);

        (await Asks(Problem(data: 2))).Should().BeFalse("the server knows something new about it");
        (await Asks(Problem(data: 2))).Should().BeFalse();
        peer.Requests.Should().Be(2);
        await sut.ChangeDocumentAsync(uri, 2, "changed", TestContext.Current.CancellationToken);
        await Asks(Problem(data: 2));
        peer.Requests.Should().Be(3);
        await sut.RequestCodeActionsAsync(uri, Range, [Problem(data: 2)], TestContext.Current.CancellationToken);
        peer.Requests.Should().Be(4, "somebody's own request always goes out");
    }

    // Such a server may also say something new of the problem each time.
    [Fact]
    public async Task OnePlaceInOneTextIsAskedAboutFourTimesAtMost()
    {
        const string uri = "file:///a.bas";
        var sut = await Connect();
        await sut.OpenDocumentAsync(uri, "code", TestContext.Current.CancellationToken);
        var data = 0;
        async Task AsksTenTimes(int at)
        {
            var place = new HexIDE.Lsp.Messages.Range(new(1, at), new(1, at + 3));
            for (var i = 0; i < 10; i++)
                (await sut.HasQuickFixAsync(uri, place, [new Diagnostic(place, "problem", Data: JsonDocument.Parse($"{data++}").RootElement)],
                    TestContext.Current.CancellationToken)).Should().BeTrue();
        }

        await AsksTenTimes(1);
        peer.Requests.Should().Be(4);
        await AsksTenTimes(5);
        peer.Requests.Should().Be(8, "another problem, on the same line");
        await sut.ChangeDocumentAsync(uri, 2, "changed", TestContext.Current.CancellationToken);
        await AsksTenTimes(5);
        peer.Requests.Should().Be(12, "another text");
    }

    [Theory]
    [InlineData(-32603, 1)]
    [InlineData(-32800, 4)]
    [InlineData(-32801, 4)]
    [InlineData(-32802, 4)]
    public async Task AServerThatFailsIsAskedAgainOnlyWhereItPutTheQuestionOff(int code, int requests)
    {
        peer.BeforeAnswering = () => throw new LocalRpcException("no") { ErrorCode = code };
        var sut = await Connect();

        for (var i = 0; i < 10; i++)
            (await sut.HasQuickFixAsync("file:///a.bas", Range, [new Diagnostic(Range, "problem")], TestContext.Current.CancellationToken)).Should().BeFalse();

        peer.Requests.Should().Be(requests);
    }

    private static async Task Eventually(Func<bool> done)
    {
        for (var i = 0; i < 1000 && !done(); i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        done().Should().BeTrue();
    }

    // One server hangs, one fails, and one has a fix.
    [Fact]
    public async Task ServersAreHeardWithoutWaitingForEachOther()
    {
        const string uri = "file:///a.bas";
        var clients = new[] { Offering(), Offering(), Offering() };
        clients[0].HasQuickFixAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns(new TaskCompletionSource<bool>().Task);
        clients[1].HasQuickFixAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns(false);
        clients[2].HasQuickFixAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns(true);
        await using var registry = Registry(clients);
        await registry.OpenDocumentAsync(uri, "code", TestContext.Current.CancellationToken);
        var problem = new Diagnostic(Range, "problem");
        foreach (var owner in new[] { "0", "1", "2" }) await registry.InjectDiagnosticsAsync(uri, [problem], owner);

        (await registry.HasQuickFixAsync(uri, Range, [problem], TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Should().BeTrue();
    }

    // Another server's problem over the whole line, as VB6's own errors are, changes nothing for this one.
    [Theory]
    [InlineData(11, "near")]
    [InlineData(13, "near,inside")]
    [InlineData(20, "near,inside")]   // no longer in it, and the nearest with what is at its place
    [InlineData(22, "near,inside")]
    [InlineData(1, "far")]
    [InlineData(3, "far")]
    public async Task AServerIsAskedAboutItsOwnProblemsAtTheCaretOrElseItsNearest(int caret, string expected)
    {
        const string uri = "file:///a.bas";
        var clients = new[] { Offering(), Offering() };
        await using var registry = Registry(clients);
        await registry.OpenDocumentAsync(uri, "code", TestContext.Current.CancellationToken);
        Diagnostic At(int from, int to, string message) => new(new(new(2, from), new(2, to)), message);
        var (far, near, inside, others) = (At(0, 3, "far"), At(10, 20, "near"), At(12, 14, "inside"), At(0, 999, "another server's"));
        await registry.InjectDiagnosticsAsync(uri, [far, near, inside], "0");
        await registry.InjectDiagnosticsAsync(uri, [others], "1");
        var place = new HexIDE.Lsp.Messages.Range(new(2, caret), new(2, caret));
        var onTheLine = caret < 5 ? new[] { others, far, near, inside } : [others, near, inside, far];

        await registry.HasQuickFixAsync(uri, place, onTheLine, TestContext.Current.CancellationToken);
        await registry.RequestCodeActionsAsync(uri, place, onTheLine, TestContext.Current.CancellationToken);

        var (first, names) = (expected == "far" ? far : near, expected.Split(','));
        await clients[0].Received(1).HasQuickFixAsync(uri, first.Range,
            Arg.Is<Diagnostic[]>(own => own.Select(d => d.Message).SequenceEqual(names)), Arg.Any<CancellationToken>());
        await clients[0].Received(1).RequestCodeActionsAsync(uri, first.Range,
            Arg.Is<Diagnostic[]>(own => own.Select(d => d.Message).SequenceEqual(names)), Arg.Any<CancellationToken>());
        await clients[1].Received(1).HasQuickFixAsync(uri, others.Range, Arg.Is<Diagnostic[]>(own => own.SequenceEqual(new[] { others })), Arg.Any<CancellationToken>());
        await clients[1].Received(1).RequestCodeActionsAsync(uri, others.Range,
            Arg.Is<Diagnostic[]>(own => own.SequenceEqual(new[] { others })), Arg.Any<CancellationToken>());
    }

    // The other server is the quicker one. What this one knows is of the text before the change.
    [Fact]
    public async Task AfterAChangeAServerIsAskedOnlyOnceItHasPublishedAgain()
    {
        const string uri = "file:///a.bas";
        var clients = new[] { Offering(), Offering() };
        foreach (var each in clients) each.HasQuickFixAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns(true);
        await using var registry = Registry(clients);
        await registry.OpenDocumentAsync(uri, "code", TestContext.Current.CancellationToken);
        var (quick, slow) = (new Diagnostic(Range, "the quick one's"), new Diagnostic(Range, "the slow one's"));
        void Publishes(int server, params Diagnostic[] problems) =>
            clients[server].DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(clients[server], new PublishDiagnosticsParams(uri, problems));
        Task<bool> Asks() => registry.HasQuickFixAsync(uri, Range, [quick, slow], TestContext.Current.CancellationToken);
        Task Asked(int server, int times) => clients[server].Received(times).HasQuickFixAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>());
        Publishes(1, slow);
        (await Asks()).Should().BeTrue();

        await registry.ChangeDocumentAsync(uri, 2, "code, changed", TestContext.Current.CancellationToken);
        (await Asks()).Should().BeFalse();
        Publishes(0);
        (await Asks()).Should().BeFalse("the quick one has no problem there");
        await Asked(1, 1);

        Publishes(1, slow);
        (await Asks()).Should().BeTrue();
        await Asked(1, 2);
        await Asked(0, 0);
    }

    [Fact]
    public async Task AServerWithoutFixesOrWithoutAProblemThereIsntAsked()
    {
        const string uri = "file:///a.bas";
        var clients = new[] { Offering("{}"), Offering() };
        await using var registry = Registry(clients);
        await registry.OpenDocumentAsync(uri, "code", TestContext.Current.CancellationToken);
        var problem = new Diagnostic(Range, "problem");
        await registry.InjectDiagnosticsAsync(uri, [problem], "0");

        (await registry.HasQuickFixAsync(uri, Range, [problem], TestContext.Current.CancellationToken)).Should().BeFalse();

        foreach (var each in clients)
            await each.DidNotReceive().HasQuickFixAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheFixAServerPrefersIsKnown()
    {
        peer.Actions = """[{"title":"A","isPreferred":false},{"title":"B","isPreferred":true},{"title":"C"}]""";
        var sut = await Connect();
        (await sut.RequestCodeActionsAsync("file:///a.bas", Range, [], TestContext.Current.CancellationToken))
            .Select(action => action.IsPreferred).Should().Equal(false, true, false);
    }

    private static ILspClient Offering(string capabilities = """{"codeActionProvider":true}""")
    {
        var offering = Substitute.For<ILspClient>();
        offering.IsRunning.Returns(true);
        using var caps = JsonDocument.Parse(capabilities);
        offering.AdvertisedCapabilities.Returns(caps.RootElement.Clone());
        offering.RequestCodeActionsAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns([]);
        return offering;
    }

    // Registered as "0", "1" and so on.
    private static LspClientRegistry Registry(ILspClient[] clients) => new(
        [.. clients.Select((each, n) => new LanguageServerRegistration(n.ToString(), "Server " + n, [".bas"], "vb6", () => each))],
        Substitute.For<ILogger<LspClientRegistry>>());

    public async ValueTask DisposeAsync()
    {
        if (client is not null) await client.DisposeAsync();
        server?.Dispose();
        GC.SuppressFinalize(this);
    }

    private sealed class Peer
    {
        public string Capabilities = """{"codeActionProvider":{"resolveProvider":true},"executeCommandProvider":{"commands":["server.fix"]}}""";
        public string Actions = """[{"title":"Fix","edit":{"changes":{}}},{"title":"Unavailable","disabled":{"reason":"Save first"}},{"title":"Lazy","data":{"id":42}}]""";
        public JsonElement? InitializeParams, Request, ResolveParams, CommandParams;
        public List<string> Order = [];
        private static JsonElement Json(string text) { using var doc = JsonDocument.Parse(text); return doc.RootElement.Clone(); }
        [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
        public JsonElement Initialize(JsonElement p) { InitializeParams = p.Clone(); return Json("{\"capabilities\":" + Capabilities + "}"); }
        [JsonRpcMethod("initialized")] public void Initialized(JsonElement _) { }
        [JsonRpcMethod("shutdown")] public object? Shutdown() => null;
        [JsonRpcMethod("exit")] public void Exit() { }
        [JsonRpcMethod("textDocument/codeAction", UseSingleObjectParameterDeserialization = true)]
        public async Task<JsonElement> ActionsFor(JsonElement p)
        {
            Request = p.Clone(); Order.Add("request"); Requests++;
            await BeforeAnswering();
            return Json(Actions);
        }
        public volatile int Requests;
        public Func<Task> BeforeAnswering = () => Task.CompletedTask;
        [JsonRpcMethod("codeAction/resolve", UseSingleObjectParameterDeserialization = true)]
        public JsonElement Resolve(JsonElement p)
        {
            ResolveParams = p.Clone(); Order.Add("resolve");
            return Json("""{"title":"Lazy","edit":{"changes":{}},"command":{"title":"Run","command":"server.fix","arguments":[42]}}""");
        }
        [JsonRpcMethod("workspace/executeCommand", UseSingleObjectParameterDeserialization = true)]
        public object? Command(JsonElement p) { CommandParams = p.Clone(); Order.Add("command"); return null; }
    }
}
