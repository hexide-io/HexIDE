using System.Text.Json;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using Microsoft.Extensions.Logging;

// `Range` is ambiguous here — HexIDE.Lsp.Messages.Range vs System.Range.
using LspRange = HexIDE.Lsp.Messages.Range;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

public class LspClientRegistryTests
{
    // The spelling a project's standard module actually carries since #273 task 2.1. It was
    // `vb6://module/Module1` until 2.6 retired that scheme -- a string with no extension, which routed
    // only through a branch that no longer exists.
    private const string Vb6Doc = "untitled:Project1/Module1.bas";

    // A server advertising the full standard set. Since capability gating landed, a fake advertising
    // NOTHING serves nothing — which is correct, and means these fakes must say what they support.
    private const string FullCapabilities = """
        {"textDocumentSync":{"openClose":true,"change":1},"hoverProvider":true,
         "documentSymbolProvider":true,"foldingRangeProvider":true,"completionProvider":{},
         "signatureHelpProvider":{},"definitionProvider":true,"documentHighlightProvider":true,
         "renameProvider":true,"documentFormattingProvider":true}
        """;

    private static ILspClient FakeServer(bool running = true, string? capabilitiesJson = FullCapabilities)
    {
        var c = Substitute.For<ILspClient>();
        c.IsRunning.Returns(running);
        c.AdvertisedCapabilities.Returns(
            capabilitiesJson is null ? null : JsonDocument.Parse(capabilitiesJson).RootElement.Clone());
        c.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>(), Arg.Any<Action>())
            .Returns(async call =>
            {
                var items = await c.RequestCompletionAsync(call.ArgAt<string>(0), call.ArgAt<Position>(1),
                    call.ArgAt<CancellationToken>(2));
                call.ArgAt<Action>(3)();
                return items;
            });
        c.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([]);
        c.RequestFormattingAsync(Arg.Any<string>(), new FormattingOptions(4, true), Arg.Any<CancellationToken>()).Returns([]);
        c.RequestBuiltinSymbolsAsync(Arg.Any<CancellationToken>()).Returns([]);
        return c;
    }

    // Extensions and language id are now separate claims: a server says which files it wants, and
    // separately what it wants them called. These tests route through the vb6:// scheme, which matches on
    // the language id, so the extensions are only here to make each registration well-formed.
    private static LanguageServerRegistration Registration(
        string id, ILspClient client, string language = DocumentLanguage.Vb6, int priority = 0) =>
        new(id, id,
            language == DocumentLanguage.Vb6 ? DocumentLanguage.Vb6Extensions : [".md", ".markdown"],
            language, () => client, priority);

    private static LspClientRegistry Registry(params LanguageServerRegistration[] registrations) =>
        new(registrations, Substitute.For<ILogger<LspClientRegistry>>());

    private static LspRange Span(int line) => new(new Position(line, 0), new Position(line, 1));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InlineValuesUseFirstNonemptyProvider(bool topIsEmpty)
    {
        var high = FakeServer(capabilitiesJson: "{\"inlineValueProvider\":true}");
        var low = FakeServer(capabilitiesJson: "{\"inlineValueProvider\":true}");
        var range = new LspRange(new Position(0, 0), new Position(0, 23));
        var context = new InlineValueContext(0, range);
        var first = new InlineValueText(range, "first");
        var second = new InlineValueText(range, "second");
        high.RequestInlineValuesAsync(Vb6Doc, range, context, Arg.Any<CancellationToken>()).Returns(topIsEmpty ? [] : [first, second]);
        low.RequestInlineValuesAsync(Vb6Doc, range, context, Arg.Any<CancellationToken>()).Returns([second]);
        await using var sut = Registry(Registration("low", low), Registration("high", high, priority: 10));
        await sut.OpenDocumentAsync(Vb6Doc, "    total = AddUp(1, 2)", TestContext.Current.CancellationToken);

        InlineValue[] expected = topIsEmpty ? [second] : [first, second];
        (await sut.RequestInlineValuesAsync(Vb6Doc, range, context, TestContext.Current.CancellationToken))
            .Should().Equal(expected);
        if (!topIsEmpty)
            await low.DidNotReceive().RequestInlineValuesAsync(Vb6Doc, range, context, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InlayHintsUseFirstNonemptyProvider(bool topIsEmpty)
    {
        var high = FakeServer(capabilitiesJson: "{\"inlayHintProvider\":true}");
        var low = FakeServer(capabilitiesJson: "{\"inlayHintProvider\":true}");
        var range = new LspRange(new Position(0, 0), new Position(0, 23));
        var first = new InlayHint(new Position(0, 18), JsonDocument.Parse("\"[first:]\"").RootElement.Clone()) { Kind = 2 };
        var second = new InlayHint(new Position(0, 21), JsonDocument.Parse("\"[second:]\"").RootElement.Clone()) { Kind = 2 };
        high.RequestInlayHintsAsync(Vb6Doc, range, Arg.Any<CancellationToken>()).Returns(topIsEmpty ? [] : [first, second]);
        low.RequestInlayHintsAsync(Vb6Doc, range, Arg.Any<CancellationToken>()).Returns([second]);
        await using var sut = Registry(Registration("low", low), Registration("high", high, priority: 10));
        await sut.OpenDocumentAsync(Vb6Doc, "    total = AddUp(1, 2)", TestContext.Current.CancellationToken);

        InlayHint[] expected = topIsEmpty ? [second] : [first, second];
        (await sut.RequestInlayHintsAsync(Vb6Doc, range, TestContext.Current.CancellationToken))
            .Should().Equal(expected);
        if (!topIsEmpty)
            await low.DidNotReceive().RequestInlayHintsAsync(Vb6Doc, range, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UserRestartKeepsLoadedRegistrationAfterConfigurationFileChanges()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hexide-restart-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "lsp-servers.json");
            await File.WriteAllTextAsync(path,
                """{"servers":[{"id":"selected","transport":"stdio","command":"original","extensions":[".bas"],"languageId":"vb6"}]}""",
                TestContext.Current.CancellationToken);
            var loaded = new LanguageServerConfigLoader(path, Substitute.For<ILogger<LanguageServerConfigLoader>>()).Load([]);
            var registration = new LanguageServerRegistrationFactory(Substitute.For<ILoggerFactory>()).Create(loaded.Entries).Single();
            var first = FakeServer();
            var second = FakeServer();
            var made = 0;
            await using var registry = Registry(registration with { CreateClient = () => ++made == 1 ? first : second });
            await registry.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(path, "invalid JSON", TestContext.Current.CancellationToken);

            await registry.RestartAsync("selected", TestContext.Current.CancellationToken);

            registry.Connections.Single().Endpoint.Should().Contain("original");
            made.Should().Be(2);
            await second.Received(1).OpenDocumentAsync(Vb6Doc, "code", Arg.Any<CancellationToken>());
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UserRestartReplacesOnlySelectedServerAndReopensLatestDocument(bool exited)
    {
        var first = FakeServer();
        var replacement = FakeServer();
        var other = FakeServer();
        var made = 0;
        await using var capture = new HexIDE.Conversations.ConversationLog();
        await using var registry = new LspClientRegistry([
            Registration("selected", first) with { CreateClient = () => ++made == 1 ? first : replacement },
            Registration("other", other)], Substitute.For<ILogger<LspClientRegistry>>(), capture: capture);
        var ct = TestContext.Current.CancellationToken;
        await registry.OpenDocumentAsync(Vb6Doc, "before", ct);
        if (exited)
        {
            first.IsRunning.Returns(false);
            first.StateChanged += Raise.Event<EventHandler>(first, EventArgs.Empty);
        }
        await registry.ChangeDocumentAsync(Vb6Doc, 2, "latest", ct);

        await registry.RestartAsync("selected", ct);

        for (var waited = 0; capture.Snapshot("selected").Count == 0 && waited < 5000; waited += 20)
            await Task.Delay(20, ct);
        capture.Snapshot("selected").Should().ContainSingle(e => e.Detail == "restart requested by user"
            && e.Kind == HexIDE.Conversations.ConversationEntryKind.Lifecycle);
        capture.Snapshot("other").Should().BeEmpty();
        made.Should().Be(2);
        await first.Received(1).StopAsync();
        await replacement.Received(1).StartAsync(Arg.Any<CancellationToken>());
        await replacement.Received(1).OpenDocumentAsync(Vb6Doc, "latest", Arg.Any<CancellationToken>());
        await other.DidNotReceive().StopAsync();
        await other.Received(1).StartAsync(Arg.Any<CancellationToken>());
        await other.Received(1).OpenDocumentAsync(Vb6Doc, "before", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreparationAsksEverySupportingClaimantAndAnyRefusalWins(bool refuse)
    {
        var caps = """{"renameProvider":{"prepareProvider":true}}""";
        var first = FakeServer(capabilitiesJson: caps);
        var second = FakeServer(capabilitiesJson: caps);
        var unsupported = FakeServer();
        first.RequestPrepareRenameAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new PrepareRenameResult(!refuse, Placeholder: "First"));
        second.RequestPrepareRenameAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new PrepareRenameResult(!refuse, Placeholder: "Second", Refusal: refuse ? "Server reason" : null));
        ILspClient sut = Registry(Registration("first", first, priority: 10), Registration("second", second), Registration("unsupported", unsupported));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        var result = await sut.RequestPrepareRenameAsync(Vb6Doc, new(0, 0), TestContext.Current.CancellationToken);
        result!.Allowed.Should().Be(!refuse);
        result.Placeholder.Should().Be(refuse ? "Second" : "First");
        result.Refusal.Should().Be(refuse ? "Server reason" : null);
        await first.Received(1).RequestPrepareRenameAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await second.Received(1).RequestPrepareRenameAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await unsupported.DidNotReceiveWithAnyArgs().RequestPrepareRenameAsync(default!, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OnTypeFormattingSelectsOneClaimantForTheSpecificTrigger()
    {
        var method = typeof(ILspClient).GetMethod("RequestOnTypeFormattingAsync");
        method.Should().NotBeNull();
        var supports = typeof(ILspClient).GetMethod("SupportsOnTypeFormatting");
        supports.Should().NotBeNull();
        var cannot = FakeServer(capabilitiesJson: """{"documentOnTypeFormattingProvider":{"firstTriggerCharacter":";"}}""");
        var high = FakeServer(capabilitiesJson: """{"documentOnTypeFormattingProvider":{"firstTriggerCharacter":"\n"}}""");
        var low = FakeServer(capabilitiesJson: """{"documentOnTypeFormattingProvider":{"firstTriggerCharacter":"\n"}}""");
        var ct = TestContext.Current.CancellationToken;
        Task<TextEdit[]> Format(ILspClient client, CancellationToken token) =>
            (Task<TextEdit[]>)method!.Invoke(client,
                [Vb6Doc, new Position(2, 4), "\n", new FormattingOptions(4, true), token])!;
        Format(high, Arg.Any<CancellationToken>()).Returns([new TextEdit(Span(2), "formatted")]);
        await using var sut = Registry(Registration("cannot", cannot, priority: 20),
            Registration("high", high, priority: 10), Registration("low", low));
        await sut.OpenDocumentAsync(Vb6Doc, "code", ct);
        ((bool)supports!.Invoke(sut, [Vb6Doc, "\n"])!).Should().BeTrue();
        ((bool)supports.Invoke(sut, ["file:///unclaimed.txt", "\n"])!).Should().BeFalse();
        ((bool)supports.Invoke(sut, [Vb6Doc, "\""])!).Should().BeFalse();
        (await Format(sut, ct)).Should().ContainSingle()
            .Which.NewText.Should().Be("formatted");
        await Format(cannot.DidNotReceive(), Arg.Any<CancellationToken>());
        await Format(low.DidNotReceive(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnTypeFormattingPreservesNoAnswerVersusEmptyAnswer(bool noAnswer)
    {
        var server = FakeServer(capabilitiesJson: """{"documentOnTypeFormattingProvider":{"firstTriggerCharacter":"\n"}}""");
        server.RequestOnTypeFormattingAsync(Vb6Doc, Arg.Any<Position>(), "\n", Arg.Any<FormattingOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<TextEdit[]?>(noAnswer ? null : []));
        await using var sut = Registry(Registration("formatter", server));
        var ct = TestContext.Current.CancellationToken;
        await sut.OpenDocumentAsync(Vb6Doc, "code", ct);
        var result = await sut.RequestOnTypeFormattingAsync(Vb6Doc, new Position(2, 4), "\n", new FormattingOptions(4, true), ct);
        if (noAnswer) result.Should().BeNull();
        else result.Should().BeEmpty();
    }

    private static Task<TextEdit[]> RangeFormat(ILspClient client, string uri, LspRange range, FormattingOptions options, CancellationToken ct)
    {
        var method = typeof(ILspClient).GetMethod("RequestRangeFormattingAsync");
        method.Should().NotBeNull();
        return (Task<TextEdit[]>)method!.Invoke(client, [uri, range, options, ct])!;
    }

    private static bool SupportsRange(ILspClient client, string uri)
    {
        var method = typeof(ILspClient).GetMethod("SupportsRangeFormatting");
        method.Should().NotBeNull();
        return (bool)method!.Invoke(client, [uri])!;
    }

    [Theory]
    [InlineData("true")]
    [InlineData("{}")]
    public async Task CallHierarchyKeepsEveryAdvertisingOwnerAndPerServerErrors(string provider)
    {
        var first = FakeServer(capabilitiesJson: "{\"callHierarchyProvider\":" + provider + "}");
        var second = FakeServer(capabilitiesJson: "{\"callHierarchyProvider\":true}");
        var absent = FakeServer();
        var item = new CallHierarchyItem("Root", 12, Vb6Doc, Span(1), Span(1),
            Data: JsonDocument.Parse("{\"owner\":42}").RootElement.Clone());
        first.PrepareCallHierarchyAsync(Vb6Doc, new Position(1, 2), Arg.Any<CancellationToken>()).Returns([item]);
        second.PrepareCallHierarchyAsync(Vb6Doc, new Position(1, 2), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<CallHierarchyItem[]>(new InvalidOperationException("refused")));
        await using var sut = Registry(Registration("first", first), Registration("second", second), Registration("absent", absent));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        sut.SupportsCallHierarchy(Vb6Doc).Should().BeTrue();
        sut.SupportsCallHierarchy("file:///unclaimed.txt").Should().BeFalse();
        var result = await sut.FindCallHierarchyAsync(Vb6Doc, new Position(1, 2), TestContext.Current.CancellationToken);
        result.Roots.Should().ContainSingle().Which.Client.Should().BeSameAs(first);
        result.Roots[0].Item.Should().BeSameAs(item);
        result.Roots[0].Server.Should().Be("first");
        result.Errors.Should().ContainSingle().Which.Server.Should().Be("second");
        await absent.DidNotReceive().PrepareCallHierarchyAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("true")]
    [InlineData("{}")]
    public async Task TypeHierarchyKeepsEveryAdvertisingOwnerAndPerServerErrors(string provider)
    {
        var first = FakeServer(capabilitiesJson: "{\"typeHierarchyProvider\":" + provider + "}");
        var second = FakeServer(capabilitiesJson: "{\"typeHierarchyProvider\":true}");
        var absent = FakeServer();
        var item = new TypeHierarchyItem("IShape", 5, Vb6Doc, Span(1), Span(1),
            Data: JsonDocument.Parse("{\"owner\":42}").RootElement.Clone());
        first.PrepareTypeHierarchyAsync(Vb6Doc, new Position(1, 2), Arg.Any<CancellationToken>()).Returns([item]);
        second.PrepareTypeHierarchyAsync(Vb6Doc, new Position(1, 2), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<TypeHierarchyItem[]>(new InvalidOperationException("refused")));
        await using var sut = Registry(Registration("first", first), Registration("second", second), Registration("absent", absent));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        sut.SupportsTypeHierarchy(Vb6Doc).Should().BeTrue();
        sut.SupportsTypeHierarchy("file:///unclaimed.txt").Should().BeFalse();
        var result = await sut.FindTypeHierarchyAsync(Vb6Doc, new Position(1, 2), TestContext.Current.CancellationToken);
        result.Roots.Should().ContainSingle().Which.Client.Should().BeSameAs(first);
        result.Roots[0].Item.Should().BeSameAs(item);
        result.Roots[0].Server.Should().Be("first");
        result.Errors.Should().ContainSingle().Which.Server.Should().Be("second");
        first.IsRunning.Returns(false);
        second.IsRunning.Returns(false);
        sut.SupportsTypeHierarchy(Vb6Doc).Should().BeFalse();
        await absent.DidNotReceive().PrepareTypeHierarchyAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunningClaimantsAreCheckedForTheCarriedFile()
    {
        const string claimed = "file:///project/notes.md";
        const string unclaimed = "file:///project/notes.txt";
        var server = FakeServer();
        await using ILspClient sut = Registry(Registration("markdown", server, "markdown"));
        var token = TestContext.Current.CancellationToken;
        await sut.OpenDocumentAsync(claimed, "# Notes", isProjectMember: false, cancellationToken: token);
        await sut.OpenDocumentAsync(unclaimed, "Notes", isProjectMember: false, cancellationToken: token);

        sut.HasRunningClaimant(claimed).Should().BeTrue();
        sut.HasRunningClaimant(unclaimed).Should().BeFalse();
        server.IsRunning.Returns(false);
        sut.HasRunningClaimant(claimed).Should().BeFalse();
    }

    [Theory]
    [InlineData("true")]
    [InlineData("{}")]
    public async Task RangeFormattingSelectsExactlyOneAdvertisingClaimant(string provider)
    {
        typeof(ILspClient).GetMethod("RequestRangeFormattingAsync").Should().NotBeNull();
        var cannot = FakeServer(capabilitiesJson: """{"documentFormattingProvider":true}""");
        var high = FakeServer(capabilitiesJson: "{\"documentRangeFormattingProvider\":" + provider + "}");
        var low = FakeServer(capabilitiesJson: """{"documentRangeFormattingProvider":true}""");
        var range = Span(2);
        var options = new FormattingOptions(8, true);
        RangeFormat(high, Vb6Doc, range, options, Arg.Any<CancellationToken>())
            .Returns([new TextEdit(range, "formatted")]);
        var sut = Registry(Registration("cannot", cannot, priority: 20),
            Registration("high", high, priority: 10), Registration("low", low));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        SupportsRange(sut, Vb6Doc).Should().BeTrue();
        (await RangeFormat(sut, Vb6Doc, range, options, TestContext.Current.CancellationToken))
            .Should().ContainSingle().Which.NewText.Should().Be("formatted");
        await RangeFormat(cannot.DidNotReceive(), Arg.Any<string>(), Arg.Any<LspRange>(), Arg.Any<FormattingOptions>(), Arg.Any<CancellationToken>());
        await RangeFormat(low.DidNotReceive(), Arg.Any<string>(), Arg.Any<LspRange>(), Arg.Any<FormattingOptions>(), Arg.Any<CancellationToken>());
        SupportsRange(sut, "file:///unclaimed.txt").Should().BeFalse();
    }

    [Fact]
    public async Task UnknownLensCommandIsNotSentAndIsLoggedOnce()
    {
        var server = FakeServer();
        var logger = Substitute.For<ILogger<LspClientRegistry>>();
        await using var capture = new HexIDE.Conversations.ConversationLog();
        await using var registry = new LspClientRegistry([Registration("server", server)], logger);
        await registry.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        logger.ClearReceivedCalls();
        await registry.ExecuteCommandAsync("unknown.lens", ct: TestContext.Current.CancellationToken);
        await registry.ExecuteCommandAsync("unknown.lens", ct: TestContext.Current.CancellationToken);
        await server.DidNotReceive().ExecuteCommandAsync(Arg.Any<string>(), Arg.Any<JsonElement[]>(), Arg.Any<CancellationToken>());
        logger.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "Log"
            && c.GetArguments()[2]?.ToString()?.Contains("unknown.lens", StringComparison.Ordinal) == true)
            .Should().Be(1);
    }

    [Fact]
    public async Task CodeLensRefreshKeepsItsIssuingConnectionThroughTheRegistry()
    {
        var first = FakeServer();
        var second = FakeServer();
        var sut = Registry(Registration("first", first), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        var origins = new List<object?>();
        sut.CodeLensRefreshRequested += (sender, _) => origins.Add(sender);
        second.CodeLensRefreshRequested += Raise.Event<EventHandler>(second, EventArgs.Empty);
        origins.Should().Equal(second);
        await sut.DisposeAsync();
        first.CodeLensRefreshRequested += Raise.Event<EventHandler>(first, EventArgs.Empty);
        origins.Should().Equal(second);
    }

    [Fact]
    public async Task EqualLensesResolveOnTheirOwnIssuingConnections()
    {
        var first = FakeServer();
        var second = FakeServer();
        var a = new CodeLens(Span(3));
        var b = new CodeLens(Span(3));
        a.Should().Be(b, "equal wire values can belong to different servers");
        first.RequestCodeLensesAsync(Vb6Doc, Arg.Any<CancellationToken>()).Returns([a]);
        second.RequestCodeLensesAsync(Vb6Doc, Arg.Any<CancellationToken>()).Returns([b]);
        var resolvedA = a with { Command = new Command("First", "first.run") };
        var resolvedB = b with { Command = new Command("Second", "second.run") };
        first.ResolveCodeLensAsync(Arg.Is<CodeLens>(l => ReferenceEquals(l, a)), Arg.Any<CancellationToken>())
            .Returns(resolvedA);
        second.ResolveCodeLensAsync(Arg.Is<CodeLens>(l => ReferenceEquals(l, b)), Arg.Any<CancellationToken>())
            .Returns(resolvedB);
        var sut = Registry(Registration("first", first), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "Sub M()\nEnd Sub", TestContext.Current.CancellationToken);
        var lenses = await sut.RequestCodeLensesAsync(Vb6Doc, TestContext.Current.CancellationToken);
        lenses.Should().HaveCount(2);
        await first.DidNotReceive().ResolveCodeLensAsync(Arg.Any<CodeLens>(), Arg.Any<CancellationToken>());
        await second.DidNotReceive().ResolveCodeLensAsync(Arg.Any<CodeLens>(), Arg.Any<CancellationToken>());

        (await sut.ResolveCodeLensAsync(lenses[1], TestContext.Current.CancellationToken)).Should().BeSameAs(resolvedB);
        await first.DidNotReceive().ResolveCodeLensAsync(Arg.Any<CodeLens>(), Arg.Any<CancellationToken>());
        (await sut.ResolveCodeLensAsync(lenses[0], TestContext.Current.CancellationToken)).Should().BeSameAs(resolvedA);
        await second.Received(1).ResolveCodeLensAsync(Arg.Any<CodeLens>(), Arg.Any<CancellationToken>());
        await first.Received(1).ResolveCodeLensAsync(Arg.Any<CodeLens>(), Arg.Any<CancellationToken>());

        // A value copied by a caller has no provenance, even when its fields match exactly.
        (await sut.ResolveCodeLensAsync(a with { }, TestContext.Current.CancellationToken)).Should().BeNull();
        await first.Received(1).ResolveCodeLensAsync(Arg.Any<CodeLens>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReferencesGatherAllServersAndDeduplicateLocations()
    {
        var first = FakeServer(capabilitiesJson: """{"referencesProvider":true}""");
        var second = FakeServer(capabilitiesJson: """{"referencesProvider":{}}""");
        var declaration = new Location(Vb6Doc, Span(1));
        var call = new Location(Vb6Doc, Span(5));
        first.RequestReferencesAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([declaration]);
        second.RequestReferencesAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([new Location(Vb6Doc, Span(1)), call]);
        ILspClient sut = Registry(Registration("first", first), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        (await sut.RequestReferencesAsync(Vb6Doc, new Position(1, 0),
            TestContext.Current.CancellationToken)).Should().Equal(declaration, call);
    }

    [Fact]
    public async Task ReferencesKeepSuccessfulLocationsWhenAnotherServerFails()
    {
        var first = FakeServer(capabilitiesJson: """{"referencesProvider":true}""");
        var second = FakeServer(capabilitiesJson: """{"referencesProvider":true}""");
        var location = new Location(Vb6Doc, Span(2));
        first.RequestReferencesAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns([location]);
        second.RequestReferencesAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Location[]>(new InvalidOperationException("broken server")));
        var sut = Registry(Registration("first", first), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        var result = await sut.FindReferencesAsync(Vb6Doc, new Position(2, 0), TestContext.Current.CancellationToken);
        result.Locations.Should().Equal(location);
        result.Errors.Should().ContainSingle().Which.Message.Should().Be("broken server");
        result.Errors[0].Server.Should().Be("second");
    }

    [Theory]
    [InlineData("Create")]
    [InlineData("Rename")]
    [InlineData("Delete")]
    public async Task FileOperationsReachEveryMatchingServerAcrossLanguageClaims(string operation)
    {
        var caps = """
            {"workspace":{"fileOperations":{
              "didCreate":{"filters":[{"pattern":{"glob":"**/*.bas"}}]},
              "didRename":{"filters":[{"pattern":{"glob":"**/*.bas"}}]},
              "didDelete":{"filters":[{"pattern":{"glob":"**/*.bas"}}]}}}}
            """;
        var first = FakeServer(capabilitiesJson: caps);
        var otherLanguage = FakeServer(capabilitiesJson: caps);
        var absent = FakeServer();
        var mismatch = FakeServer(capabilitiesJson: caps.Replace("*.bas", "*.txt"));
        var sut = Registry(Registration("first", first), Registration("other", otherLanguage, "markdown"),
            Registration("absent", absent), Registration("mismatch", mismatch));
        await sut.OpenDocumentAsync("file:///a.bas", "", TestContext.Current.CancellationToken);
        await sut.OpenDocumentAsync("file:///a.md", "", TestContext.Current.CancellationToken);
        var uris = new[] { "file:///a.bas", "file:///a.frm" };
        var renames = new[] { new FileRename("file:///a.bas", "file:///b.bas"), new FileRename("file:///a.frm", "file:///b.frm") };
        switch (operation)
        {
            case "Create": await ((ILspClient)sut).DidCreateFilesAsync(uris, TestContext.Current.CancellationToken); break;
            case "Rename": await ((ILspClient)sut).DidRenameFilesAsync(renames, TestContext.Current.CancellationToken); break;
            case "Delete": await ((ILspClient)sut).DidDeleteFilesAsync(uris, TestContext.Current.CancellationToken); break;
        }
        foreach (var client in new[] { first, otherLanguage })
        {
            switch (operation)
            {
                case "Create": await client.Received(1).DidCreateFilesAsync(Arg.Is<string[]>(a => a.Length == 1 && a[0] == uris[0]), Arg.Any<CancellationToken>()); break;
                case "Rename": await client.Received(1).DidRenameFilesAsync(Arg.Is<FileRename[]>(a => a.Length == 1 && a[0] == renames[0]), Arg.Any<CancellationToken>()); break;
                case "Delete": await client.Received(1).DidDeleteFilesAsync(Arg.Is<string[]>(a => a.Length == 1 && a[0] == uris[0]), Arg.Any<CancellationToken>()); break;
            }
        }
        foreach (var client in new[] { absent, mismatch })
        {
            await client.DidNotReceive().DidCreateFilesAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>());
            await client.DidNotReceive().DidRenameFilesAsync(Arg.Any<FileRename[]>(), Arg.Any<CancellationToken>());
            await client.DidNotReceive().DidDeleteFilesAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task SignatureHelpSkipsEmptyAnswers()
    {
        var first = FakeServer();
        var second = FakeServer();
        first.RequestSignatureHelpAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new SignatureHelp([]));
        var answer = new SignatureHelp([new SignatureInformation("Second()")]);
        second.RequestSignatureHelpAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(answer);
        var sut = Registry(Registration("first", first, priority: 10), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        (await sut.RequestSignatureHelpAsync(Vb6Doc, new Position(0, 0),
            TestContext.Current.CancellationToken)).Should().BeSameAs(answer);
    }

    [Theory]
    [InlineData("(")]
    [InlineData(",")]
    public async Task SignatureHelpRoutesTypedTriggers(string trigger)
    {
        var first = FakeServer(capabilitiesJson: """{"signatureHelpProvider":{"triggerCharacters":["("]}}""");
        var second = FakeServer(capabilitiesJson: """{"signatureHelpProvider":{"triggerCharacters":[","]}}""");
        var sut = Registry(Registration("first", first), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        await sut.RequestSignatureHelpAsync(Vb6Doc, new Position(0, 0),
            TestContext.Current.CancellationToken, trigger);

        await (trigger == "(" ? first : second).Received(1).RequestSignatureHelpAsync(
            Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await (trigger == "(" ? second : first).DidNotReceive().RequestSignatureHelpAsync(
            Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignatureHelpAsksConcurrentlyAndKeepsPriorityForExplicitInvocation()
    {
        var first = FakeServer();
        var second = FakeServer();
        var secondAsked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new SignatureHelp([new SignatureInformation("First()")]);
        first.RequestSignatureHelpAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(async _ => { await secondAsked.Task; return (SignatureHelp?)answer; });
        second.RequestSignatureHelpAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(_ => { secondAsked.TrySetResult(); return new SignatureHelp([new SignatureInformation("Second()")]); });
        var sut = Registry(Registration("second", second), Registration("first", first, priority: 10));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        try
        {
            (await sut.RequestSignatureHelpAsync(Vb6Doc, new Position(0, 0),
                TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(3),
                TestContext.Current.CancellationToken)).Should().BeSameAs(answer);
        }
        finally { secondAsked.TrySetResult(); }
    }

    [Fact]
    public async Task SignatureHelpIgnoresServerExceedingSharedBudget()
    {
        var first = FakeServer();
        var second = FakeServer();
        var gate = new TaskCompletionSource<SignatureHelp?>(TaskCreationOptions.RunContinuationsAsynchronously);
        first.RequestSignatureHelpAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(_ => gate.Task);
        var answer = new SignatureHelp([new SignatureInformation("Second()")]);
        second.RequestSignatureHelpAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(answer);
        var sut = Registry(Registration("first", first, priority: 10), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        try
        {
            (await sut.RequestSignatureHelpAsync(Vb6Doc, new Position(0, 0),
                TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(3),
                TestContext.Current.CancellationToken)).Should().BeSameAs(answer);
        }
        finally { gate.TrySetResult(null); }
    }

    [Theory]
    [InlineData("foldingRangeProvider")]
    [InlineData("documentSymbolProvider")]
    [InlineData("documentFormattingProvider")]
    [InlineData("renameProvider")]
    public async Task PickOneFeaturesExplainWhichAdvertiserWon(string capability)
    {
        var winner = FakeServer();
        var loser = FakeServer();
        var unavailable = FakeServer(capabilitiesJson: "{}");
        var unrelated = FakeServer();
        var sut = Registry(Registration("unavailable", unavailable, priority: 20),
            Registration("winner", winner, priority: 10), Registration("loser", loser),
            Registration("unrelated", unrelated, language: "markdown"));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        switch (capability)
        {
            case "foldingRangeProvider":
                await sut.RequestFoldingRangesAsync(Vb6Doc, TestContext.Current.CancellationToken);
                break;
            case "documentSymbolProvider":
                await sut.RequestDocumentSymbolsAsync(Vb6Doc, TestContext.Current.CancellationToken);
                break;
            case "documentFormattingProvider":
                await sut.RequestFormattingAsync(Vb6Doc, new FormattingOptions(4, true), TestContext.Current.CancellationToken);
                break;
            case "renameProvider":
                await sut.RequestRenameAsync(Vb6Doc, new Position(0, 0), "renamed", TestContext.Current.CancellationToken);
                break;
        }

        loser.Received(1).NotePrioritySkip(capability, "winner");
        winner.DidNotReceiveWithAnyArgs().NotePrioritySkip(default!, default!);
        unavailable.DidNotReceiveWithAnyArgs().NotePrioritySkip(default!, default!);
        unrelated.DidNotReceiveWithAnyArgs().NotePrioritySkip(default!, default!);
    }

    [Fact]
    public async Task PrioritySkipsAreRecordedOncePerCapabilityPerConnection()
    {
        await using var log = new HexIDE.Conversations.ConversationLog();
        await using var client = new VBLspClient(Substitute.For<ILspTransport>(),
            Substitute.For<ILogger<VBLspClient>>(), "vb6", capture: log, connectionId: "loser");
        ((ILspClient)client).NotePrioritySkip("foldingRangeProvider", "winner");
        ((ILspClient)client).NotePrioritySkip("foldingRangeProvider", "winner");
        ((ILspClient)client).NotePrioritySkip("renameProvider", "winner");
        await log.DrainAsync();
        var entries = log.Snapshot("loser");
        entries.Should().HaveCount(2);
        entries.Should().OnlyContain(e => e.Kind == HexIDE.Conversations.ConversationEntryKind.NeverSent
            && e.Direction == HexIDE.Conversations.ConversationDirection.Sent && !e.Fault);
        entries.Select(e => e.Detail).Should().BeEquivalentTo(
            "not asked: 'winner' has priority for 'foldingRangeProvider'",
            "not asked: 'winner' has priority for 'renameProvider'");
        await client.StopAsync();
        ((ILspClient)client).NotePrioritySkip("foldingRangeProvider", "new-winner");
        await log.DrainAsync();
        log.Snapshot("loser").Should().ContainSingle(e =>
            e.Detail == "not asked: 'new-winner' has priority for 'foldingRangeProvider'");

    }

    [Fact]
    public async Task ProgressRetainsItsServerIdentityAndStopForwardsItsEnd()
    {
        var server = FakeServer();
        await using var sut = Registry(Registration("vb6", server) with { DisplayName = "VB tools" });
        await sut.OpenDocumentAsync(Vb6Doc, "Sub Main()\nEnd Sub", TestContext.Current.CancellationToken);
        var received = new List<(object? Sender, string Kind, string? Name)>();
        sut.ProgressReceived += (sender, p) => received.Add((sender, p.Value.Kind, p.ServerDisplayName));
        var token = JsonSerializer.SerializeToElement("index");
        server.ProgressReceived += Raise.Event<EventHandler<ProgressParams>>(server,
            new ProgressParams(token, new WorkDoneProgressValue("begin", "indexing")));
        server.StopAsync().Returns(_ =>
        {
            server.ProgressReceived += Raise.Event<EventHandler<ProgressParams>>(server,
                new ProgressParams(token, new WorkDoneProgressValue("end")));
            return Task.CompletedTask;
        });
        await sut.StopAsync();
        received.Select(p => p.Kind).Should().Equal("begin", "end");
        received.Should().OnlyContain(p => p.Name == "VB tools");
        received.Should().OnlyContain(p => ReferenceEquals(p.Sender, server));
    }

    [Fact]
    public async Task StoppingStopsEveryServerAtOnce()
    {
        // #4484: a stop can wait on its server for a second or more (shutdown, exit, the end of its output). Three
        // such servers stopped one after another took three times as long; stopped together, about as long as one.
        var servers = Enumerable.Range(0, 3).Select(_ => FakeServer()).ToArray();
        var started = 0;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        foreach (var server in servers)
            server.StopAsync().Returns(_ =>
            {
                if (Interlocked.Increment(ref started) == servers.Length) allStarted.TrySetResult();
                return release.Task;
            });
        await using var sut = Registry(servers.Select((server, i) => Registration($"server{i}", server, priority: i)).ToArray());
        await sut.OpenDocumentAsync(Vb6Doc, "Sub Main()\nEnd Sub", TestContext.Current.CancellationToken);

        var stopping = sut.StopAsync();
        try
        {
            await allStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            stopping.IsCompleted.Should().BeFalse("no server has finished stopping yet");
        }
        finally
        {
            // Release the stops even when the assertion fails, or disposing the registry waits on them for good.
            release.TrySetResult();
        }
        await stopping.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        foreach (var server in servers) await server.Received(1).StopAsync();
    }

    [Fact]
    public async Task ALaunchWaitingForAWorkspaceCanStartOnTheNextOpen()
    {
        var waiting = FakeServer(running: false);
        waiting.WaitingForWorkspace.Returns(true);
        var failure = new LanguageConnectionAttempt(LanguageConnectionStage.Connecting,
            [new LanguageConnectionStep(LanguageConnectionStage.Connecting,
                LanguageConnectionStepOutcome.StoppedHere, null, "project has not been saved yet")],
            DateTimeOffset.UtcNow);
        waiting.LastAttempt.Returns(failure);
        var ready = FakeServer();
        var attempts = 0;
        var workspace = Substitute.For<ILspWorkspace>();
        string? directory = null;
        workspace.Directory.Returns(_ => directory);
        var logger = Substitute.For<ILogger<LspClientRegistry>>();
        var sut = new LspClientRegistry([new LanguageServerRegistration("vb6", "vb6",
            DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6,
            () =>
            {
                attempts++;
                return directory is null ? waiting : ready;
            })], logger, workspace);

        await sut.OpenDocumentAsync(Vb6Doc, "first", TestContext.Current.CancellationToken);
        sut.Connections.Single().State.Should().Be(LanguageConnectionState.NotStarted);
        sut.Connections.Single().Attempt.Should().Be(failure);
        await sut.OpenDocumentAsync("untitled:Project1/Module2.bas", "second", TestContext.Current.CancellationToken);
        sut.Connections.Single().State.Should().Be(LanguageConnectionState.NotStarted);
        directory = Path.Combine(Path.GetTempPath(), "hexide-saved-project");
        await sut.OpenDocumentAsync("untitled:Project1/Module3.bas", "third", TestContext.Current.CancellationToken);

        sut.Connections.Single().State.Should().Be(LanguageConnectionState.Running);
        await ready.Received(1).OpenDocumentAsync("untitled:Project1/Module3.bas", "third", Arg.Any<CancellationToken>());
        attempts.Should().Be(3);
        logger.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "Log"
            && c.GetArguments()[0] is LogLevel.Warning).Should().Be(1);
    }

    [Fact]
    public async Task OnlyServersClaimingTheDocumentsLanguageAreStarted()
    {
        // The whole point of lazy start: a project with no Markdown must not pay for a Markdown server.
        var vb6 = FakeServer();
        var markdown = FakeServer();
        var sut = Registry(
            Registration("vb6", vb6),
            Registration("md", markdown, language: "markdown"));

        await sut.StartAsync(TestContext.Current.CancellationToken);
        await sut.OpenDocumentAsync(Vb6Doc, "Sub Main()\nEnd Sub", TestContext.Current.CancellationToken);

        await vb6.Received(1).StartAsync(Arg.Any<CancellationToken>());
        await markdown.DidNotReceive().StartAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("owner", true, ".bas", true)]
    [InlineData(null, true, ".bas", false)]
    [InlineData("owner", true, ".frm", false)]
    [InlineData("other", true, ".bas", false)]
    [InlineData("owner", false, ".bas", false)]
    public async Task ProjectOwnerSelectsItsServersOnlyWhenTheyClaimTheExtension(
        string? owner, bool member, string extension, bool exclusive)
    {
        var contributed = FakeServer();
        var bundled = FakeServer();
        var configured = FakeServer();
        var another = FakeServer();
        await using var sut = Registry(
            Registration("addin", contributed) with { Extensions = [".bas"], AddinId = "owner" },
            Registration("bundled", bundled, priority: 100),
            Registration("configured", configured),
            Registration("another", another) with { AddinId = "unrelated" });
        var uri = "untitled:Project1/Module1" + extension;
        var token = TestContext.Current.CancellationToken;
        await sut.OpenDocumentAsync(uri, "code", member, token, owner);
        await sut.RequestHoverAsync(uri, new Position(0, 0), token);
        await sut.ChangeDocumentAsync(uri, 2, "changed", token);
        await sut.SaveDocumentAsync(uri, token);
        await sut.CloseDocumentAsync(uri, token);

        foreach (var server in new[] { bundled, configured, another })
        {
            var count = exclusive ? 0 : 1;
            await server.Received(count).StartAsync(Arg.Any<CancellationToken>());
            await server.Received(count).OpenDocumentAsync(uri, "code", Arg.Any<CancellationToken>());
            await server.Received(count).ChangeDocumentAsync(uri, 2, "changed", Arg.Any<CancellationToken>());
            await server.Received(count).SaveDocumentAsync(uri, Arg.Any<CancellationToken>());
            await server.Received(count).CloseDocumentAsync(uri, Arg.Any<CancellationToken>());
        }
        if (exclusive)
        {
            await contributed.Received(1).RequestHoverAsync(uri, Arg.Any<Position>(), Arg.Any<CancellationToken>());
            await bundled.DidNotReceive().RequestHoverAsync(uri, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        }
        var contributedCount = extension == ".bas" ? 1 : 0;
        await contributed.Received(contributedCount).StartAsync(Arg.Any<CancellationToken>());
        await contributed.Received(contributedCount).OpenDocumentAsync(uri, "code", Arg.Any<CancellationToken>());
        await contributed.Received(contributedCount).ChangeDocumentAsync(uri, 2, "changed", Arg.Any<CancellationToken>());
        await contributed.Received(contributedCount).SaveDocumentAsync(uri, Arg.Any<CancellationToken>());
        await contributed.Received(contributedCount).CloseDocumentAsync(uri, Arg.Any<CancellationToken>());
    }

    // VB6's projects carry VB6's identity whoever registers their type, and that identity is the bundled server's id: so a
    // member goes to the bundled server even beside a server of the provider's own. Under the provider's own id, the owner
    // route would hand it to that server alone (#5625).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_member_of_a_VB6_project_the_provider_registered_reaches_the_bundled_server(bool identityFromTheRegistration)
    {
        var owner = identityFromTheRegistration
            ? HexIDE.Tests.Infrastructure.Vb6Types.Alone().Find("Project1.vbp")!.AddinId
            : HexIDE.Addins.RegistrationGrants.BasicProvider;
        var bundled = FakeServer();
        var providers = FakeServer();
        await using var sut = Registry(
            Registration(LanguageServerDefaults.BundledVb6Id, bundled, priority: 100) with { Bundled = true },
            Registration("provider", providers) with { AddinId = HexIDE.Addins.RegistrationGrants.BasicProvider });
        var uri = "untitled:Project1/Module1.bas";
        var token = TestContext.Current.CancellationToken;

        await sut.OpenDocumentAsync(uri, "code", true, token, owner);

        await bundled.Received(identityFromTheRegistration ? 1 : 0).OpenDocumentAsync(uri, "code", Arg.Any<CancellationToken>());
        await providers.Received(1).OpenDocumentAsync(uri, "code", Arg.Any<CancellationToken>());
        if (identityFromTheRegistration) owner.Should().Be(LanguageServerDefaults.BundledVb6Id);
    }

    [Theory]
    [InlineData(".bas", true, 0, null, "vba", false, true)]
    [InlineData(".cls", true, 0, null, "vba", false, true)]
    [InlineData(".frm", true, 0, null, "vba", false, true)]
    [InlineData(".ctl", true, 0, null, "vba", true, false)]
    [InlineData(".pag", true, 0, null, "vba", true, false)]
    [InlineData(".dob", true, 0, null, "vba", true, false)]
    [InlineData(".dsr", true, 0, null, "vba", true, false)]
    [InlineData(".bas", false, 0, null, "vba", false, true)]
    [InlineData(".bas", true, LanguageServerRegistration.BundledPriority, null, "vba", true, true)]
    [InlineData(".bas", true, LanguageServerRegistration.BundledPriority - 1, null, "vba", true, true)]
    [InlineData(".cls", true, 0, null, "latex", true, false)]
    [InlineData(".bas", true, 0, "owner", "vba", true, true)]
    public async Task ConfiguredVb6ServerDisplacesBundledOnlyForItsHigherPriorityClaims(
        string extension, bool member, int priority, string? addinId, string language,
        bool bundledReceives, bool configuredReceives)
    {
        var bundled = FakeServer();
        var configured = FakeServer();
        await using var sut = Registry(
            Registration(LanguageServerDefaults.BundledVb6Id, bundled,
                priority: LanguageServerRegistration.BundledPriority) with { Bundled = true },
            Registration("configured", configured, priority: priority) with
            {
                Extensions = language == "latex" ? [".cls"] : [".bas", ".cls", ".frm"],
                LanguageId = language,
                AddinId = addinId
            });
        var uri = "untitled:Project1/Module1" + extension;
        await sut.OpenDocumentAsync(uri, "code", member, TestContext.Current.CancellationToken);

        await bundled.Received(bundledReceives ? 1 : 0).StartAsync(Arg.Any<CancellationToken>());
        await bundled.Received(bundledReceives ? 1 : 0).OpenDocumentAsync(uri, "code", Arg.Any<CancellationToken>());
        await configured.Received(configuredReceives ? 1 : 0).StartAsync(Arg.Any<CancellationToken>());
        await configured.Received(configuredReceives ? 1 : 0).OpenDocumentAsync(uri, "code", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("code", 0)]
    [InlineData("VERSION 1.0 CLASS\n", 1)]
    public async Task ConfiguredReplacementKeepsCarriedClassContentGate(string code, int count)
    {
        var bundled = FakeServer();
        var configured = FakeServer();
        await using var sut = Registry(
            Registration(LanguageServerDefaults.BundledVb6Id, bundled,
                priority: LanguageServerRegistration.BundledPriority) with { Bundled = true },
            Registration("configured", configured));
        const string uri = "untitled:Project1/Class1.cls";
        await sut.OpenDocumentAsync(uri, code, false, TestContext.Current.CancellationToken);

        await bundled.Received(0).StartAsync(Arg.Any<CancellationToken>());
        await bundled.Received(0).OpenDocumentAsync(uri, code, Arg.Any<CancellationToken>());
        await configured.Received(count).StartAsync(Arg.Any<CancellationToken>());
        await configured.Received(count).OpenDocumentAsync(uri, code, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConfiguredReplacementRespectsProjectOwnerAndBundledPriorityOverride(bool owned)
    {
        var bundled = FakeServer();
        var configured = FakeServer();
        var contributed = FakeServer();
        await using var sut = Registry(
            Registration(LanguageServerDefaults.BundledVb6Id, bundled, priority: 10) with { Bundled = true },
            Registration("configured", configured),
            Registration("addin", contributed) with { AddinId = "owner" });
        await sut.OpenDocumentAsync(Vb6Doc, "code", true, TestContext.Current.CancellationToken,
            owned ? "owner" : null);

        foreach (var server in new[] { bundled, configured })
        {
            await server.Received(owned ? 0 : 1).StartAsync(Arg.Any<CancellationToken>());
            await server.Received(owned ? 0 : 1).OpenDocumentAsync(Vb6Doc, "code", Arg.Any<CancellationToken>());
        }
        await contributed.Received(1).StartAsync(Arg.Any<CancellationToken>());
        await contributed.Received(1).OpenDocumentAsync(Vb6Doc, "code", Arg.Any<CancellationToken>());
    }

    // The add-in that owns VB6's projects will register the bundled server itself (#6215). The owner route must not take
    // that server as the project's own, or no user's server could displace it on the add-in's own projects; an ordinary
    // server of the owner's still takes the route, so the exemption is the bundled mark's, not the owner's.
    [Theory]
    [InlineData(true, 0, false, true)]
    [InlineData(true, LanguageServerRegistration.BundledPriority - 1, true, true)]
    [InlineData(false, 0, true, false)]
    public async Task The_bundled_server_an_owner_registers_is_displaced_by_a_users_own_on_the_owners_projects(
        bool marked, int userPriority, bool ownersReceives, bool usersReceives)
    {
        var owners = FakeServer();
        var users = FakeServer();
        await using var sut = Registry(
            Registration(LanguageServerDefaults.BundledVb6Id, owners, priority: LanguageServerRegistration.BundledPriority)
                with { Bundled = marked, AddinId = HexIDE.Addins.RegistrationGrants.BasicProvider },
            Registration("users", users, priority: userPriority));

        await sut.OpenDocumentAsync(Vb6Doc, "code", true, TestContext.Current.CancellationToken,
            HexIDE.Addins.RegistrationGrants.BasicProvider);

        await owners.Received(ownersReceives ? 1 : 0).OpenDocumentAsync(Vb6Doc, "code", Arg.Any<CancellationToken>());
        await users.Received(usersReceives ? 1 : 0).OpenDocumentAsync(Vb6Doc, "code", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsyncOnTheRegistryStartsNothing()
    {
        var server = FakeServer();
        var sut = Registry(Registration("vb6", server));

        await sut.StartAsync(TestContext.Current.CancellationToken);

        await server.DidNotReceive().StartAsync(Arg.Any<CancellationToken>());
        sut.Connections.Single().State.Should().Be(LanguageConnectionState.NotStarted);
    }

    [Fact]
    public async Task EveryClaimantSeesTheDocumentAndTheirCompletionsMerge()
    {
        // The merge rule, kept where it belongs. Two servers offering different candidates for one prefix
        // are adding to each other, and dropping either would hide something the user could have typed.
        var first = FakeServer();
        var second = FakeServer();
        first.RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([new CompletionItem("A", CompletionItemKind.Function)]);
        second.RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([new CompletionItem("B", CompletionItemKind.Function)]);

        var sut = Registry(Registration("a", first), Registration("b", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        var items = await sut.RequestCompletionAsync(
            Vb6Doc, new Position(0, 0), TestContext.Current.CancellationToken);

        items.Select(i => i.Label).Should().BeEquivalentTo(["A", "B"],
            "a language server beside a linter is ordinary, not exotic — both answers belong");
    }

    [Fact]
    public async Task LateCompletionIsRecordedInTheProtocolInspector()
    {
        await using var log = new HexIDE.Conversations.ConversationLog();
        await using var client = new VBLspClient(Substitute.For<ILspTransport>(),
            Substitute.For<ILogger<VBLspClient>>(), "vb6", capture: log, connectionId: "slow");

        ((ILspClient)client).NoteLateCompletion();
        await log.DrainAsync();

        log.Snapshot("slow").Should().ContainSingle(e =>
            e.Kind == HexIDE.Conversations.ConversationEntryKind.Note
            && e.Method == "textDocument/completion"
            && e.Detail == "answered after the popup opened; completion discarded");
    }

    [Theory]
    [InlineData(10)]
    [InlineData(0)]
    public async Task CompletionDuplicatesKeepPriorityThenRegistrationOrder(int priority)
    {
        var first = FakeServer();
        var second = FakeServer();
        var winner = new CompletionItem("Name", CompletionItemKind.Variable, "winner", "winnerEdit");
        first.RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([winner, new CompletionItem("Name", CompletionItemKind.Function)]);
        second.RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([new CompletionItem("Name", CompletionItemKind.Variable, "loser", "loserEdit"),
                new CompletionItem("name", CompletionItemKind.Variable)]);
        var sut = priority == 0
            ? Registry(Registration("first", first), Registration("second", second))
            : Registry(Registration("second", second), Registration("first", first, priority: priority));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        var items = await sut.RequestCompletionAsync(Vb6Doc, new Position(0, 0), TestContext.Current.CancellationToken);

        items.Should().Equal(winner, new CompletionItem("Name", CompletionItemKind.Function),
            new CompletionItem("name", CompletionItemKind.Variable));
        items[0].Should().BeSameAs(winner);
    }

    [Fact]
    public async Task CompletionBudgetReturnsFastAnswersAndDropsLateOnes()
    {
        var fast = FakeServer();
        var slow = FakeServer();
        var late = new TaskCompletionSource<CompletionItem[]>();
        var recorded = new TaskCompletionSource();
        slow.When(c => c.NoteLateCompletion()).Do(_ => recorded.SetResult());
        fast.RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([new CompletionItem("fast", CompletionItemKind.Function)]);
        slow.RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(late.Task);
        var logger = Substitute.For<ILogger<LspClientRegistry>>();
        var clock = new CompletionClock();
        var sut = new LspClientRegistry(
            [Registration("slow", slow, priority: 10), Registration("fast", fast)], logger, timeProvider: clock);
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        var pending = sut.RequestCompletionAsync(Vb6Doc, new Position(0, 0), TestContext.Current.CancellationToken);
        try
        {
            clock.HasTimer.Should().BeTrue();
            clock.Advance(TimeSpan.FromMilliseconds(999));
            pending.IsCompleted.Should().BeFalse();
            clock.Advance(TimeSpan.FromMilliseconds(1));
            var items = await pending;
            items.Select(i => i.Label).Should().Equal("fast");
            clock.Advance(TimeSpan.FromMilliseconds(1));
            late.SetResult([new CompletionItem("late", CompletionItemKind.Function)]);
            await recorded.Task;
            slow.Received(1).NoteLateCompletion();
            fast.DidNotReceive().NoteLateCompletion();
            logger.ReceivedCalls().Should().Contain(call => call.GetMethodInfo().Name == "Log"
                && Equals(call.GetArguments()[0], LogLevel.Debug)
                && call.GetArguments()[2]!.ToString()!.Contains("answered after the popup opened"));
            items.Select(i => i.Label).Should().Equal("fast");
        }
        finally { late.TrySetResult([]); }
    }

    // Only the one-shot timer used by this completion request is needed.
    private sealed class CompletionClock : TimeProvider
    {
        private long _ticks;
        private long _due;
        private Action? _fire;
        public bool HasTimer => _fire is not null;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state,
            TimeSpan dueTime, TimeSpan period)
        {
            period.Should().Be(Timeout.InfiniteTimeSpan);
            _due = _ticks + dueTime.Ticks;
            _fire = () => callback(state);
            var timer = Substitute.For<ITimer>();
            timer.When(t => t.Dispose()).Do(_ => _fire = null);
            return timer;
        }

        public void Advance(TimeSpan elapsed)
        {
            _ticks += elapsed.Ticks;
            if (_ticks < _due) return;
            var fire = _fire;
            _fire = null;
            fire?.Invoke();
        }
    }

    [Fact]
    public async Task SignatureTriggersComeOnlyFromStartedClaimantsAndAreDistinct()
    {
        var first = FakeServer(capabilitiesJson: """{"signatureHelpProvider":{"triggerCharacters":[":","("]}}""");
        var second = FakeServer(capabilitiesJson: """{"signatureHelpProvider":{"triggerCharacters":[":",","]}}""");
        var unrelated = FakeServer(capabilitiesJson: """{"signatureHelpProvider":{"triggerCharacters":["!"]}}""");
        await using var sut = Registry(Registration("first", first), Registration("second", second),
            Registration("unrelated", unrelated, language: "markdown"));
        ((ILspClient)sut).SignatureHelpTriggerCharacters(Vb6Doc).Should().BeEmpty();
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        ((ILspClient)sut).SignatureHelpTriggerCharacters(Vb6Doc).Should().Equal(":", "(", ",");
    }

    [Fact]
    public async Task CompletionTriggersAreUnionedAndRouteOnlyToAdvertisers()
    {
        var dot = FakeServer(capabilitiesJson: """{"completionProvider":{"triggerCharacters":["."]}}""");
        var bang = FakeServer(capabilitiesJson: """{"completionProvider":{"triggerCharacters":[".","!"]}}""");
        dot.RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns([]);
        bang.RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns([]);
        var unavailable = FakeServer(capabilitiesJson: "{}");
        unavailable.RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns([]);
        var sut = Registry(Registration("dot", dot), Registration("bang", bang),
            Registration("unavailable", unavailable));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        sut.CompletionTriggerCharacters(Vb6Doc).Should().Equal(".", "!");
        await sut.RequestCompletionForTriggerAsync(Vb6Doc, new Position(0, 0), "!", TestContext.Current.CancellationToken);
        await bang.Received(1).RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await dot.DidNotReceive().RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await unavailable.DidNotReceive().RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await sut.RequestCompletionAsync(Vb6Doc, new Position(0, 0), TestContext.Current.CancellationToken);
        await dot.Received(1).RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await bang.Received(2).RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await unavailable.Received(1).RequestCompletionAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DocumentSymbolsComeFromOneServer_NotEveryClaimant()
    {
        // THIS REPLACES A MERGE. The rule used to be that symbols from every claimant were concatenated,
        // on the same "a language server beside a linter" reasoning as completions. It does not hold here,
        // for two reasons found later: a linter does not advertise `documentSymbolProvider`, so it was
        // never a claimant for this call — and a document has ONE structure, so two servers that DO
        // advertise it are describing the same procedures twice, not contributing different ones.
        //
        // The visible cost was every procedure appearing twice in the VB6 procedure dropdown the moment a
        // second VB6-capable server was attached, which is precisely the configuration this seam exists
        // to make ordinary.
        var first = FakeServer();
        var second = FakeServer();
        first.RequestDocumentSymbolsAsync(Vb6Doc, Arg.Any<CancellationToken>())
            .Returns([new DocumentSymbol("A", SymbolKind.Function, Span(0), Span(0))]);
        second.RequestDocumentSymbolsAsync(Vb6Doc, Arg.Any<CancellationToken>())
            .Returns([new DocumentSymbol("A", SymbolKind.Function, Span(0), Span(0))]);

        var sut = Registry(Registration("a", first, priority: 5), Registration("b", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        var symbols = await sut.RequestDocumentSymbolsAsync(Vb6Doc, TestContext.Current.CancellationToken);

        symbols.Select(s => s.Name).Should().BeEquivalentTo(["A"],
            "both servers describe the same document, so merging duplicates rather than adds");
        await second.DidNotReceive().RequestDocumentSymbolsAsync(Vb6Doc, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SemanticTokensUseTheHighestPriorityFullProviderAndKeepItsLegend()
    {
        var unsupported = FakeServer();
        var first = FakeServer(capabilitiesJson: """{"semanticTokensProvider":{"full":true,"legend":{"tokenTypes":["class"]}}}""");
        var second = FakeServer(capabilitiesJson: """{"semanticTokensProvider":{"full":true,"legend":{"tokenTypes":["keyword"]}}}""");
        var expected = new SemanticTokenResult([0, 0, 1, 0, 0], ["class"]);
        first.RequestSemanticTokensAsync(Vb6Doc, Arg.Any<CancellationToken>()).Returns(expected);
        var sut = Registry(Registration("unsupported", unsupported, priority: 10),
            Registration("first", first, priority: 5), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "x", TestContext.Current.CancellationToken);

        (await sut.RequestSemanticTokensAsync(Vb6Doc, TestContext.Current.CancellationToken)).Should().BeSameAs(expected);
        await unsupported.DidNotReceive().RequestSemanticTokensAsync(Vb6Doc, Arg.Any<CancellationToken>());
        await second.DidNotReceive().RequestSemanticTokensAsync(Vb6Doc, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SelectionRangesComeFromTheHighestPriorityOfferingServer()
    {
        var unsupported = FakeServer();
        var first = FakeServer(capabilitiesJson: """{"selectionRangeProvider":{}}""");
        var second = FakeServer(capabilitiesJson: """{"selectionRangeProvider":true}""");
        var positions = new[] { new Position(1, 2), new Position(3, 4) };
        var expected = new[] { new SelectionRange(Span(1)) };
        first.RequestSelectionRangesAsync(Vb6Doc, positions, Arg.Any<CancellationToken>()).Returns(expected);
        var sut = Registry(Registration("unsupported", unsupported, priority: 10),
            Registration("first", first, priority: 5), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        (await sut.RequestSelectionRangesAsync(Vb6Doc, positions, TestContext.Current.CancellationToken))
            .Should().BeSameAs(expected);
        await unsupported.DidNotReceive().RequestSelectionRangesAsync(Vb6Doc, Arg.Any<Position[]>(), Arg.Any<CancellationToken>());
        await second.DidNotReceive().RequestSelectionRangesAsync(Vb6Doc, Arg.Any<Position[]>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FoldsComeFromOneServerToo()
    {
        // Sharper than the symbol case: AvaloniaEdit's FoldingManager takes one ordered set of sections,
        // and two servers' folds overlap partially in general. A partially-overlapping section is not a
        // cosmetic duplicate — it can take out folding for the whole document.
        var first = FakeServer();
        var second = FakeServer();
        first.RequestFoldingRangesAsync(Vb6Doc, Arg.Any<CancellationToken>())
            .Returns([new FoldingRange(0, 10)]);
        second.RequestFoldingRangesAsync(Vb6Doc, Arg.Any<CancellationToken>())
            .Returns([new FoldingRange(5, 15)]);

        var sut = Registry(Registration("a", first, priority: 5), Registration("b", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        var folds = await sut.RequestFoldingRangesAsync(Vb6Doc, TestContext.Current.CancellationToken);

        folds.Should().ContainSingle().Which.EndLine.Should().Be(10);
        await second.DidNotReceive().RequestFoldingRangesAsync(Vb6Doc, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FormattingGoesToExactlyOneServer()
    {
        // Two sets of edits to one document cannot both be applied. A second server's edits are not a
        // fallback; they are a different opinion about the same text.
        var low = FakeServer();
        var high = FakeServer();
        high.RequestFormattingAsync(Vb6Doc, new FormattingOptions(2, true), Arg.Any<CancellationToken>())
            .Returns([new TextEdit(Span(0), "x")]);

        var sut = Registry(Registration("low", low, priority: 0), Registration("high", high, priority: 10));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        var edits = await sut.RequestFormattingAsync(Vb6Doc, new FormattingOptions(2, true), TestContext.Current.CancellationToken);

        edits.Should().HaveCount(1);
        await low.DidNotReceive().RequestFormattingAsync(Arg.Any<string>(), Arg.Any<FormattingOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FormattingGoesToTheServerThatOFFERSIt_NotTheTopPriorityOne()
    {
        // Selection for a pick-one feature is among servers that advertise it. Otherwise a higher-priority
        // server with no formatter silently blocks a lower one that has it — and the user sees formatting
        // do nothing, with a perfectly healthy formatter installed.
        var cannotFormat = FakeServer(capabilitiesJson: """{"hoverProvider":true}""");
        var canFormat = FakeServer(capabilitiesJson: """{"documentFormattingProvider":true}""");
        canFormat.RequestFormattingAsync(Vb6Doc, new FormattingOptions(4, true), Arg.Any<CancellationToken>())
            .Returns([new TextEdit(Span(0), "formatted")]);

        var sut = Registry(
            Registration("cannot", cannotFormat, priority: 10),
            Registration("can", canFormat));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        var edits = await sut.RequestFormattingAsync(Vb6Doc, new FormattingOptions(4, true), TestContext.Current.CancellationToken);

        edits.Should().ContainSingle().Which.NewText.Should().Be("formatted");
        await cannotFormat.DidNotReceive().RequestFormattingAsync(Arg.Any<string>(), Arg.Any<FormattingOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EqualPrioritiesFallBackToRegistrationOrder()
    {
        var first = FakeServer();
        var second = FakeServer();
        var sut = Registry(Registration("first", first), Registration("second", second));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        await sut.RequestFormattingAsync(Vb6Doc, new FormattingOptions(4, true), TestContext.Current.CancellationToken);

        await first.Received(1).RequestFormattingAsync(Vb6Doc, new FormattingOptions(4, true), Arg.Any<CancellationToken>());
        await second.DidNotReceive().RequestFormattingAsync(Arg.Any<string>(), Arg.Any<FormattingOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HoverTakesTheFirstServerThatActuallyAnswers()
    {
        // Highest priority wins only if it has something to say — otherwise a silent top-priority server
        // would mask a lower one that does.
        var silent = FakeServer();
        var talkative = FakeServer();
        silent.RequestHoverAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns((HoverResult?)null);
        talkative.RequestHoverAsync(Vb6Doc, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new HoverResult(new MarkupContent("plaintext", "hello"), null));

        var sut = Registry(Registration("silent", silent, priority: 10), Registration("talkative", talkative));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        var hover = await sut.RequestHoverAsync(Vb6Doc, new Position(0, 0), TestContext.Current.CancellationToken);

        hover!.Contents.Value.Should().Be("hello");
    }

    [Fact]
    public async Task BuiltinSymbolsRouteByAdvertisedCapabilityNotByLanguage()
    {
        // It has no document to route by, so the server that DECLARES it is the one that can answer.
        var without = FakeServer(capabilitiesJson: """{"hoverProvider":true}""");
        var with = FakeServer(capabilitiesJson: """{"experimental":{"vbBuiltinSymbols":true}}""");
        with.RequestBuiltinSymbolsAsync(Arg.Any<CancellationToken>())
            .Returns([new VbaBuiltinSymbol("Len", "Len(s)", "length")]);

        var sut = Registry(Registration("without", without, priority: 10), Registration("with", with));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        var symbols = await sut.RequestBuiltinSymbolsAsync(TestContext.Current.CancellationToken);

        symbols.Should().ContainSingle().Which.Name.Should().Be("Len");
    }

    [Fact]
    public async Task AnUnrecognisedLanguageStartsNothingAndReturnsEmpty()
    {
        var server = FakeServer();
        var sut = Registry(Registration("vb6", server));

        await sut.OpenDocumentAsync("file:///c:/proj/notes.xyz", "whatever", TestContext.Current.CancellationToken);
        var symbols = await sut.RequestDocumentSymbolsAsync("file:///c:/proj/notes.xyz", TestContext.Current.CancellationToken);

        await server.DidNotReceive().StartAsync(Arg.Any<CancellationToken>());
        symbols.Should().BeEmpty("an unrecognised document opens with features absent, not with an error");
    }

    [Fact]
    public async Task AServerThatFailsToStartIsMarkedFailedAndNotRetried()
    {
        // Retrying on every document open turns one broken registration into a cost the user pays
        // repeatedly, on a path where nothing has changed to make the next attempt more likely to work.
        var server = Substitute.For<ILspClient>();
        server.StartAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("no")));
        var sut = Registry(Registration("broken", server));

        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        await sut.OpenDocumentAsync(Vb6Doc, "code again", TestContext.Current.CancellationToken);

        sut.Connections.Single().State.Should().Be(LanguageConnectionState.Failed);
        await server.Received(1).StartAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConnectionsReportNotStartedBeforeUseAndRunningAfter()
    {
        // A server that is quiet because nothing triggered it must be distinguishable from one that is
        // missing or broken — that distinction is most of what a connections view is for.
        var server = FakeServer();
        var sut = Registry(Registration("vb6", server));

        sut.Connections.Single().State.Should().Be(LanguageConnectionState.NotStarted);

        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        sut.Connections.Single().State.Should().Be(LanguageConnectionState.Running);
    }

    [Fact]
    public async Task AServerThatDiesAfterStartingStopsReportingItselfRunning()
    {
        // The projection used to read the CACHED state on one line and the LIVE capabilities on the
        // next. Entry.State is written in five places and none is a death path -- when a transport
        // closes, the client clears its own flags and tells the registry nothing -- so a crashed server
        // reported Running, for the rest of the session, beside capabilities that had already gone null.
        // Running-with-nothing-advertised is the most confusing row this record can produce.
        var alive = true;
        var server = FakeServer();
        server.IsRunning.Returns(_ => alive);
        server.AdvertisedCapabilities.Returns(_ => alive
            ? JsonDocument.Parse(FullCapabilities).RootElement.Clone()
            : (JsonElement?)null);
        var sut = Registry(Registration("vb6", server));

        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        sut.Connections.Single().State.Should().Be(LanguageConnectionState.Running);

        alive = false;   // the far end went away; nothing writes that down

        var row = sut.Connections.Single();
        row.State.Should().Be(LanguageConnectionState.Stopped,
            "a server that has gone away is Stopped, not Running -- and reporting Running beside null "
          + "capabilities is the pairing that makes a connections view actively misleading");
        row.Capabilities.Should().BeNull("the live read already knew; only the state lagged");
    }

    [Fact]
    public async Task AServerWhoseReconnectSucceededStopsReportingItselfFailed()
    {
        // The same staleness read the other way. A pipe or websocket client that comes back up through
        // its own reconnect loop is live again, while the cached state still says Failed from the first
        // attempt. Fixing only the Running direction would leave this half wrong.
        var alive = false;
        var server = FakeServer();
        server.IsRunning.Returns(_ => alive);
        var sut = Registry(Registration("vb6", server));

        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        sut.Connections.Single().State.Should().Be(LanguageConnectionState.Failed);

        alive = true;    // the reconnect loop got through

        sut.Connections.Single().State.Should().Be(LanguageConnectionState.Running);
    }

    [Fact]
    public async Task TheAggregateAndThePerConnectionStateCannotDisagree()
    {
        // IsRunning reads the client live; Connections[].State used to read the cache. The registry could
        // therefore contradict itself -- IsRunning false while the only row said Running. Whatever the
        // answer is, one object must not give two of them.
        var alive = true;
        var server = FakeServer();
        server.IsRunning.Returns(_ => alive);
        var sut = Registry(Registration("vb6", server));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        foreach (var live in new[] { true, false, true })
        {
            alive = live;
            var anyRunning = sut.Connections.Any(c => c.State == LanguageConnectionState.Running);
            anyRunning.Should().Be(sut.IsRunning,
                $"the aggregate and the rows must agree (client alive: {live})");
        }
    }

    [Fact]
    public async Task ReportingHonestlyDoesNotMakeAFailedServerRetry()
    {
        // The guard on the fix itself. Reconciling the PROJECTION must not repeal the invariant that a
        // failed server stays failed for the session -- that is an argued decision (retrying on every
        // document open turns one broken registration into a repeated cost), and a projection change is
        // exactly the kind of edit that could undo it by accident.
        var server = Substitute.For<ILspClient>();
        server.IsRunning.Returns(false);
        server.StartAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("no")));
        var sut = Registry(Registration("broken", server));

        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);
        await sut.OpenDocumentAsync(Vb6Doc, "more", TestContext.Current.CancellationToken);

        sut.Connections.Single().State.Should().Be(LanguageConnectionState.Failed);
        await server.Received(1).StartAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InjectedDiagnosticsAreRaisedWithNoServerAtAll()
    {
        // The external-compiler side channel. It must not depend on a language server, because the whole
        // point is that it comes from somewhere else.
        var sut = Registry(Registration("vb6", FakeServer()));
        PublishDiagnosticsParams? seen = null;
        sut.DiagnosticsPublished += (_, p) => seen = p;

        await sut.InjectDiagnosticsAsync(Vb6Doc, [], DiagnosticOwner.Vb6Compiler);

        seen.Should().NotBeNull();
        seen!.Uri.Should().Be(Vb6Doc);
    }

    [Fact]
    public async Task DiagnosticsFromAnyServerReachSubscribers()
    {
        var server = FakeServer();
        var sut = Registry(Registration("vb6", server));
        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        PublishDiagnosticsParams? seen = null;
        sut.DiagnosticsPublished += (_, p) => seen = p;
        server.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(
            server, new PublishDiagnosticsParams(Vb6Doc, []));

        seen.Should().NotBeNull("a diagnostic from any connection is still a diagnostic for that document");
    }

    [Fact]
    public async Task IsRunningMeansAnyConnectionIsUp()
    {
        var sut = Registry(Registration("vb6", FakeServer()));

        sut.IsRunning.Should().BeFalse("nothing has started yet");

        await sut.OpenDocumentAsync(Vb6Doc, "code", TestContext.Current.CancellationToken);

        sut.IsRunning.Should().BeTrue();
    }

    [Theory]
    [InlineData(new[] { ".bas", ".frm" }, "vb6", true)]          // the bundled shape
    [InlineData(new[] { ".bas" }, "basic", true)]                // one unambiguous extension is enough
    [InlineData(new[] { ".cls" }, "vb6", true)]                  // or the identifier, whatever it claims
    [InlineData(new[] { ".cls", ".tex", ".sty" }, "latex", false)]  // texlab: .cls alone establishes nothing
    [InlineData(new[] { ".md" }, "markdown", false)]             // "no other language uses it" is not the rule
    [InlineData(new string[0], "latex", false)]
    public void OnlyAVb6ClaimEstablishesVb6(string[] extensions, string languageId, bool expected)
    {
        // What replaced scheme routing. The scheme used to answer "is this a VB6 document"; nothing mints
        // one since #273, and the question that actually needs answering is the other way round -- has this
        // SERVER established that it serves VB6, so that a project's .cls may be offered to it.
        //
        // The .md row is the one that matters: said loosely as "an extension no other language uses", the
        // rule would admit a Markdown server, which is the opposite of what it is for.
        DocumentLanguage.EstablishesVb6(extensions, languageId).Should().Be(expected);
    }

    [Theory]
    [InlineData("file:///c:/p/Mod.bas", ".bas")]
    [InlineData("file:///c:/p/Form.FRM", ".frm")]               // normalised, so claims compare case-blind
    [InlineData("file:///c:/p/README.md", ".md")]
    [InlineData("file:///c:/p/a.bas?v=2", ".bas")]              // a URI may carry a query
    [InlineData("file:///c:/p/a.bas#frag", ".bas")]
    [InlineData("file:///c:/p/no-extension", null)]
    [InlineData("file:///c:/p.d/no-extension", null)]           // the dot is in a DIRECTORY, not the name
    [InlineData("untitled:P/Module1.bas", ".bas")]              // untitled: has no authority and still classifies
    [InlineData("", null)]
    [InlineData(null, null)]
    public void AnExtensionIsExtractedWithoutBeingInterpreted(string? uri, string? expected)
    {
        // Deliberately no mapping to a language. Which server wants a .md is a claim servers make; this only
        // supplies the key they are compared against.
        DocumentLanguage.ExtensionOf(uri).Should().Be(expected);
    }
}
