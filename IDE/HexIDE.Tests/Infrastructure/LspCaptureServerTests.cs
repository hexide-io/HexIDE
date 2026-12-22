using System.Text.Json;
using HexIDE.Conversations;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Redaction;

namespace HexIDE.Tests.Infrastructure;

public class LspCaptureServerTests
{
    private const string LF = "\n";

    private const string Waiting = "Waiting for the project's code-trust answer";

    private static (ConversationLog Capture, IdeContext Context, HexIdeTools Tools) Tools(
        params LanguageServerConnection[]? registrations)
    {
        var capture = new ConversationLog();
        var client = registrations is null ? Substitute.For<ILspClient>()
            : Substitute.For<ILspClient, ILanguageConnectionRegistry>();
        if (client is ILanguageConnectionRegistry registry)
            registry.Connections.Returns(registrations!);
        var context = new IdeContext(Substitute.For<IProjectManager>(), Substitute.For<IDocumentDockService>(),
            client, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, capture, new Pseudonymiser(), null!, null!);
        return (capture, context, new HexIdeTools(context));
    }

    private static LanguageServerConnection Registration(LanguageConnectionState state = LanguageConnectionState.NotStarted) =>
        new("rumdl", "Rumdl", LanguageConnectionKind.LanguageServer, state, [".bas", ".md"], "markdown", null);

    private static LanguageServerConnection Held() => Registration() with
    {
        Attempt = new(LanguageConnectionStage.NotAttempted,
            [new(LanguageConnectionStage.NotAttempted, LanguageConnectionStepOutcome.NotAttempted, null, Waiting)],
            DateTimeOffset.UnixEpoch),
    };

    private static JsonElement ServersOf(LspCaptureStateResult reply)
    {
        var json = JsonSerializer.SerializeToElement(reply, ReplyJson.Options);
        json.TryGetProperty("servers", out var servers).Should().BeTrue("the capture state always lists the registrations");
        return servers;
    }

    [Fact]
    public async Task A_registration_never_tried_has_its_own_row()
    {
        var (capture, context, tools) = Tools(Registration());
        await using var _ = capture;
        using var __ = context;

        var reply = await tools.GetLspCaptureStateAsync(TestContext.Current.CancellationToken);

        reply.Connections.Should().BeEmpty();
        var server = ServersOf(reply).EnumerateArray().Should().ContainSingle().Subject;
        server.GetProperty("id").GetString().Should().Be("rumdl");
        server.GetProperty("displayName").GetString().Should().Be("Rumdl");
        server.GetProperty("extensions").EnumerateArray().Select(e => e.GetString()).Should().Equal(".bas", ".md");
        server.GetProperty("state").GetString().Should().Be("NotStarted");
        server.GetProperty("detail").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_held_registrations_row_says_why_it_is_waiting()
    {
        var (capture, context, tools) = Tools(Held());
        await using var _ = capture;
        using var __ = context;

        var reply = await tools.GetLspCaptureStateAsync(TestContext.Current.CancellationToken);

        reply.Connections.Should().BeEmpty();
        var server = ServersOf(reply).EnumerateArray().Should().ContainSingle().Subject;
        server.GetProperty("state").GetString().Should().Be("NotStarted");
        server.GetProperty("detail").GetString().Should().Be(Waiting);
    }

    [Fact]
    public async Task A_running_registration_and_its_capture_connection_both_have_rows()
    {
        var (capture, context, tools) = Tools(Registration(LanguageConnectionState.Running));
        await using var _ = capture;
        using var __ = context;
        capture.Record("rumdl", ConversationDirection.Sent, ConversationEntryKind.Notification, "initialized", null, 0);
        capture.Record("probe", ConversationDirection.Sent, ConversationEntryKind.Notification, "initialized", null, 0);

        var reply = await tools.GetLspCaptureStateAsync(TestContext.Current.CancellationToken);

        reply.Connections.Select(c => c.ConnectionId).Should().Equal("probe", "rumdl");
        var server = ServersOf(reply).EnumerateArray().Should().ContainSingle().Subject;
        server.GetProperty("id").GetString().Should().Be("rumdl");
        server.GetProperty("state").GetString().Should().Be("Running");
    }

    [Fact]
    public async Task A_client_without_a_registry_reports_an_empty_servers_list()
    {
        var (capture, context, tools) = Tools(null);
        await using var _ = capture;
        using var __ = context;

        var reply = await tools.GetLspCaptureStateAsync(TestContext.Current.CancellationToken);

        ServersOf(reply).EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Arm_and_clear_report_registrations_and_clearing_keeps_the_armed_connection()
    {
        var (capture, context, tools) = Tools(Registration(LanguageConnectionState.Running),
            Registration() with { Id = "waiting" });
        await using var _ = capture;
        using var __ = context;
        capture.Record("rumdl", ConversationDirection.Sent, ConversationEntryKind.Notification, "initialized", null, 0);
        var ct = TestContext.Current.CancellationToken;

        var armed = await tools.ArmLspCaptureAsync("rumdl", ct: ct);
        var cleared = await tools.ClearLspCaptureAsync(ct: ct);

        var connection = cleared.State.Connections.Should().ContainSingle().Subject;
        connection.Armed.Should().BeTrue();
        connection.Envelopes.Should().Be(0);
        ServersOf(armed).EnumerateArray().Select(s => s.GetProperty("id").GetString()).Should().Equal("rumdl", "waiting");
        ServersOf(cleared.State).EnumerateArray().Select(s => s.GetProperty("id").GetString()).Should().Equal("rumdl", "waiting");
    }

    [Fact]
    public async Task With_no_connections_the_note_explains_the_hold()
    {
        var (capture, context, tools) = Tools(Held());
        await using var _ = capture;
        using var __ = context;

        var reply = await tools.ListLspMessagesAsync(ct: TestContext.Current.CancellationToken);

        reply.Messages.Should().BeEmpty();
        reply.Note.Should().Contain("nothing recorded").And.Contain("rumdl").And.Contain("NotStarted")
            .And.Contain(Waiting).And.Contain("get_lsp_capture_state").And.NotContain("open a file");
    }

    [Fact]
    public async Task With_no_connections_or_details_the_note_still_says_to_open_a_file()
    {
        var (capture, context, tools) = Tools(Registration());
        await using var _ = capture;
        using var __ = context;

        var reply = await tools.ListLspMessagesAsync(ct: TestContext.Current.CancellationToken);

        reply.Note.Should().Be((await CaptureQueries.ListAsync(capture, new EnvelopeFilter())).Note)
            .And.Contain("open a file and ask again");
    }

    [Theory]
    [InlineData(true, Waiting)]
    [InlineData(false, ".bas, .md")]
    public async Task A_configured_connection_id_explains_why_there_is_no_connection(bool held, string expected)
    {
        var (capture, context, tools) = Tools(held ? Held() : Registration());
        await using var _ = capture;
        using var __ = context;
        capture.Record("probe", ConversationDirection.Sent, ConversationEntryKind.Notification, "initialized", null, 0);

        var reply = await tools.ListLspMessagesAsync("rumdl", ct: TestContext.Current.CancellationToken);

        reply.Messages.Should().BeEmpty();
        reply.Note.Should().Contain("rumdl").And.Contain("configured").And.Contain("no connection")
            .And.Contain("NotStarted").And.Contain(expected).And.Contain("get_lsp_capture_state");
        if (held)
            reply.Note.Should().NotContain("first document");
        else
            reply.Note.Should().Contain("first document");
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("Rumdl")]
    public async Task A_connection_id_needs_an_ordinal_registration_match_to_change_the_note(string id)
    {
        var (capture, context, tools) = Tools(Held());
        await using var _ = capture;
        using var __ = context;
        capture.Record("probe", ConversationDirection.Sent, ConversationEntryKind.Notification, "initialized", null, 0);

        var reply = await tools.ListLspMessagesAsync(id, ct: TestContext.Current.CancellationToken);

        reply.Note.Should().Be($"No connection is called '{id}'. Known connections: probe.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_cursor_from_an_earlier_run_is_still_explained_beside_the_server_note(bool otherConnection)
    {
        var (capture, context, tools) = Tools(Held());
        await using var _ = capture;
        using var __ = context;
        if (otherConnection)
            capture.Record("probe", ConversationDirection.Sent, ConversationEntryKind.Notification, "initialized", null, 0);

        var reply = await tools.ListLspMessagesAsync(otherConnection ? "rumdl" : null, afterSequence: 5000,
            ct: TestContext.Current.CancellationToken);

        reply.Note.Should().StartWith("afterSequence 5000 is beyond the last sequence recorded")
            .And.Contain(Waiting).And.Contain("get_lsp_capture_state").And.NotContain("open a file");
    }

    [Fact]
    public async Task A_failed_registration_with_no_connection_is_not_sent_to_open_a_file()
    {
        var (capture, context, tools) = Tools(Registration(LanguageConnectionState.Failed));
        await using var _ = capture;
        using var __ = context;

        var reply = await tools.ListLspMessagesAsync(ct: TestContext.Current.CancellationToken);

        reply.Note.Should().Contain("'rumdl' is Failed").And.Contain("not started again by opening a document")
            .And.NotContain("open a file");
    }

    [Fact]
    public void A_failed_server_asked_for_by_id_is_not_said_to_start_on_a_document()
    {
        var failed = new LspCaptureServerRow("rumdl", "Rumdl", [".bas"], "Failed", null);
        var refused = failed with { Detail = "could not connect: refused" };

        LspCaptureServerNote.Describe([failed], CaptureEmptyReason.NoSuchConnection, "rumdl").Should()
            .Contain("Its state is Failed.").And.Contain("not started again by opening a document")
            .And.NotContain("first document");
        LspCaptureServerNote.Describe([refused], CaptureEmptyReason.NoSuchConnection, "rumdl").Should()
            .Contain("Its state is Failed." + LF + "could not connect: refused" + LF + "A server that failed");
    }

    [Fact]
    public void A_server_neither_waiting_nor_failed_is_pointed_at_the_window()
    {
        var stopped = new LspCaptureServerRow("rumdl", "Rumdl", [".bas"], "Stopped", null);

        LspCaptureServerNote.Describe([stopped], CaptureEmptyReason.NoSuchConnection, "rumdl").Should()
            .Contain("Language & Debug Servers window shows its steps").And.NotContain("first document");
        LspCaptureServerNote.Describe([stopped], CaptureEmptyReason.NoConnections, null).Should().BeNull();
    }

    [Fact]
    public void Server_rows_are_in_ordinal_order_and_read_only_the_last_steps_detail()
    {
        var held = Held() with { Id = "Z" };
        var step = new LanguageConnectionStep(LanguageConnectionStage.Connected,
            LanguageConnectionStepOutcome.Reached, null, "earlier step detail");
        var starting = Registration(LanguageConnectionState.Starting) with
        {
            Id = "a",
            Attempt = new(LanguageConnectionStage.HandshakeSent,
                [step, new(LanguageConnectionStage.HandshakeSent, LanguageConnectionStepOutcome.Reached, null, null)],
                DateTimeOffset.UnixEpoch),
        };

        var rows = LspCaptureServerNote.Rows([starting, held]);

        rows.Select(s => s.Id).Should().Equal("Z", "a");
        rows.Select(s => s.State).Should().Equal("NotStarted", "Starting");
        rows.Select(s => s.Detail).Should().Equal(Waiting, null);
    }

    [Fact]
    public void The_no_connections_note_lists_every_server_with_a_detail()
    {
        var rows = LspCaptureServerNote.Rows([Held(), Registration() with { Id = "untried" }, Held() with { Id = "held-too" }]);

        var note = LspCaptureServerNote.Describe(rows, CaptureEmptyReason.NoConnections, null);

        note.Should().Contain($"'held-too' is NotStarted. {Waiting}").And.Contain($"'rumdl' is NotStarted. {Waiting}")
            .And.NotContain("untried");
    }

    [Theory]
    [InlineData(true, Waiting)]
    [InlineData(false, "the first document of a language it claims (.bas, .md)")]
    public void The_unknown_connection_note_uses_the_matching_registrations_detail_or_extensions(bool held, string expected)
    {
        var registration = held ? Held() : Registration();
        var rows = LspCaptureServerNote.Rows([registration, Held() with { Id = "another-server" }]);

        var note = LspCaptureServerNote.Describe(rows, CaptureEmptyReason.NoSuchConnection, "rumdl");

        note.Should().Contain(expected).And.NotContain("another-server");
    }

    [Theory]
    [InlineData(CaptureEmptyReason.NotEmpty, "rumdl")]
    [InlineData(CaptureEmptyReason.NothingRecorded, "rumdl")]
    [InlineData(CaptureEmptyReason.FilteredOut, "rumdl")]
    [InlineData(CaptureEmptyReason.NoSuchConnection, "Rumdl")]
    public void The_helper_leaves_other_notes_alone(CaptureEmptyReason reason, string id)
    {
        var rows = LspCaptureServerNote.Rows([Held()]);

        LspCaptureServerNote.Describe(rows, reason, id).Should().BeNull();
    }
}
