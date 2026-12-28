using System.Text.Json;
using HexIDE.Conversations;
using HexIDE.Dap;
using Peer = HexIDE.Tests.DebugAdapter.DapConnectionTests.Peer;

namespace HexIDE.Tests.DebugAdapter;

public class DapSessionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    internal const string UnansweredAfterNote = "DAP disconnect was not answered; closing the adapter's input.";
    internal const string UnansweredBeforeNote = UnansweredAfterNote + " The debuggee's end was not confirmed.";
    private static JsonElement Args => JsonSerializer.SerializeToElement(new { module = "Module1", entryPoint = "Main" });

    private static async Task<DapSessionUpdate> Until(DapSession session, Func<DapSessionUpdate, bool> predicate)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Token);
        deadline.CancelAfter(Patience);
        while (true)
        {
            var update = await session.Updates.ReadAsync(deadline.Token);
            if (predicate(update)) return update;
        }
    }

    private static async Task<DapStop> Stop(Peer peer, DapSession session)
    {
        await peer.Send("""{"seq":11,"type":"event","event":"stopped","body":{"threadId":1,"reason":"breakpoint"}}""");
        return (await Until(session, u => u.Event?.Event == "stopped")).Snapshot.Stop!;
    }

    private static async Task Launch(Peer peer, DapSession session, bool configuration = true, string? capabilities = null)
    {
        var pending = session.LaunchAsync("external", Args, [], Token);
        var initialize = await peer.Receive();
        initialize.GetProperty("command").GetString().Should().Be("initialize");
        initialize.GetProperty("arguments").GetProperty("linesStartAt1").GetBoolean().Should().BeTrue();
        await peer.Reply(initialize, capabilities ?? (configuration ? """{"supportsConfigurationDoneRequest":true}""" : "{}"));
        var launch = await peer.Receive();
        launch.GetProperty("command").GetString().Should().Be("launch");
        await peer.Send("""{"seq":2,"type":"event","event":"initialized"}""");
        if (configuration)
        {
            var done = await peer.Receive();
            done.GetProperty("command").GetString().Should().Be("configurationDone");
            await peer.Reply(done);
        }
        await peer.Reply(launch);
        await pending.WaitAsync(Patience, Token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Evaluate_delivery_waits_for_a_full_event_queue_or_fails_when_session_ends(bool endSession)
    {
        await using var peer = new Peer(new() { EventCapacity = 1 });
        await using var session = new DapSession(peer.Client, updateCapacity: 1);
        var stop = await Stop(peer, session);
        var evaluation = session.EvaluateAsync(stop, 0, "? output", Token);
        await peer.Reply(await peer.Receive(), """{"result":""}""");
        await evaluation.WaitAsync(Patience, Token);
        // One update occupies the session queue, one publication waits for room, and one event
        // fills the wire queue. Count confirms backpressure before the barrier is requested.
        for (var i = 0; i < 3; i++)
            await peer.Send(JsonSerializer.Serialize(new { seq = 20 + i, type = "event", @event = "output", body = new { output = i.ToString(System.Globalization.CultureInfo.InvariantCulture) } }));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Token);
        deadline.CancelAfter(Patience);
        while (!peer.Client.Events.TryPeek(out var queued) || queued.Sequence != 22)
            await Task.Delay(10, deadline.Token);
        session.Updates.Count.Should().Be(1);
        peer.Client.Events.Count.Should().Be(1);
        var delivery = session.WaitForDeliveryAsync();
        delivery.IsCompleted.Should().BeFalse("a full queue must backpressure the barrier");
        if (endSession)
        {
            await session.DisposeAsync().AsTask().WaitAsync(Patience, Token);
            await ((Func<Task>)(() => delivery.WaitAsync(Patience, Token))).Should().ThrowAsync<IOException>();
            return;
        }
        var printed = new System.Text.StringBuilder();
        while (true)
        {
            var update = await session.Updates.ReadAsync(deadline.Token);
            if (update.Event?.DeliveryBarrier is { } delivered)
            {
                printed.ToString().Should().Be("012");
                delivered.TrySetResult();
                break;
            }
            if (update.Event?.Event == "output") printed.Append(update.Event.Body!.Value.GetProperty("output").GetString());
        }
        await delivery.WaitAsync(Patience, Token);
    }

    [Fact]
    public async Task Initialize_advertises_invalidated_events()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        var pending = session.LaunchAsync("external", Args, [], Token);
        var initialize = await peer.Receive();
        var advertised = initialize.GetProperty("arguments").TryGetProperty("supportsInvalidatedEvent", out var value)
            && value.ValueKind == JsonValueKind.True;
        await peer.Reply(initialize);
        var launch = await peer.Receive();
        await peer.Send("""{"seq":2,"type":"event","event":"initialized"}""");
        await peer.Reply(launch);
        await pending.WaitAsync(Patience, Token);
        advertised.Should().BeTrue();
    }

    [Theory]
    [InlineData("stackTrace")]
    [InlineData("scopes")]
    [InlineData("variables")]
    public async Task Invalidated_expires_pending_inspection_without_resuming(string command)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        var stop = await Stop(peer, session);
        var pending = command switch
        {
            "stackTrace" => session.StackTraceAsync(stop, 1, Token),
            "scopes" => session.ScopesAsync(stop, 0, Token),
            _ => session.VariablesAsync(stop, 1, Token),
        };
        var request = await peer.Receive();
        await peer.Send("""{"seq":12,"type":"event","event":"invalidated","body":{"areas":["variables"]}}""");
        var update = await Until(session, u => u.Event?.Event == "invalidated");
        await peer.Reply(request);
        await ((Func<Task>)(() => pending)).Should().ThrowAsync<InvalidOperationException>();
        update.Snapshot.State.Should().Be(DapSessionState.Stopped);
        update.Snapshot.Stop!.ThreadId.Should().Be(stop.ThreadId);
        update.Snapshot.Stop.Reason.Should().Be(stop.Reason);
        session.IsCurrent(update.Snapshot.Stop).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Configures_before_awaiting_launch_and_preserves_breakpoint_verification(bool earlyLaunch)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        var pending = session.LaunchAsync("external", Args, [new("/workspace/Module1.bas", [4, 2])], Token);
        await peer.Reply(await peer.Receive(), """{"supportsConfigurationDoneRequest":true,"exceptionBreakpointFilters":[{"filter":"unhandled","default":true},{"filter":"all","default":false}],"future":42}""");
        var launch = await peer.Receive();
        if (earlyLaunch) await peer.Reply(launch);
        await peer.Send("""{"seq":2,"type":"event","event":"initialized"}""");
        var bp = await peer.Receive();
        bp.GetProperty("command").GetString().Should().Be("setBreakpoints");
        bp.GetProperty("arguments").GetProperty("source").GetProperty("path").GetString().Should().Be("/workspace/Module1.bas");
        bp.GetProperty("arguments").GetProperty("breakpoints").EnumerateArray().Select(item => item.GetProperty("line").GetInt32()).Should().Equal(4, 2);
        bp.GetProperty("arguments").GetProperty("lines").EnumerateArray().Select(item => item.GetInt32()).Should().Equal(4, 2);
        await peer.Reply(bp, """{"breakpoints":[{"verified":false,"message":"No executable statement"},{"verified":true,"line":2}]}""");
        var errors = await peer.Receive();
        errors.GetProperty("command").GetString().Should().Be("setExceptionBreakpoints");
        errors.GetProperty("arguments").GetProperty("filters").GetRawText().Should().Be("[\"unhandled\"]");
        var configured = peer.Reply(errors);
        await configured;
        var done = await peer.Receive();
        done.GetProperty("command").GetString().Should().Be("configurationDone");
        await peer.Reply(done);
        if (!earlyLaunch) await peer.Reply(launch);
        var results = await pending.WaitAsync(Patience, Token);
        results[0].Body!.Value.GetProperty("breakpoints")[0].GetProperty("verified").GetBoolean().Should().BeFalse();
        session.Capabilities.GetProperty("future").GetInt32().Should().Be(42);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(7, false)]
    [InlineData(0, true)]
    [InlineData(7, true)]
    public async Task Evaluation_preserves_context_syntax_and_frame_without_optional_capability(int frameId, bool watch)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session, false);
        var stop = await Stop(peer, session);
        var pending = watch ? session.EvaluateWatchAsync(stop, frameId, "? callerValue + 1", Token)
            : session.EvaluateAsync(stop, frameId, "? callerValue + 1", Token);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be("evaluate");
        var arguments = request.GetProperty("arguments");
        arguments.GetProperty("expression").GetString().Should().Be("? callerValue + 1");
        arguments.GetProperty("context").GetString().Should().Be(watch ? "watch" : "repl");
        arguments.GetProperty("frameId").GetInt32().Should().Be(frameId);
        await peer.Reply(request, """{"result":"43","variablesReference":123,"future":true}""");
        var reply = await pending;
        reply.Body!.Value.GetProperty("variablesReference").GetInt32().Should().Be(123);
        reply.Body.Value.GetProperty("future").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"supportsEvaluateForHovers\":false}")]
    [InlineData("{\"supportsEvaluateForHovers\":\"true\"}")]
    public async Task Hover_requires_explicit_boolean_capability(string capabilities)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session, false, capabilities);
        var stop = await Stop(peer, session);
        await ((Func<Task>)(() => session.EvaluateHoverAsync(stop, 0, "answer", Token)))
            .Should().ThrowAsync<InvalidOperationException>();
        // The next frame must be this explicit request, not an unsupported automatic evaluate.
        var threads = session.ThreadsAsync(stop, Token);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be("threads");
        await peer.Reply(request, """{"threads":[]}""");
        await threads;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task Hover_sends_selected_frame_and_hover_context(int frameId)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session, false, """{"supportsEvaluateForHovers":true}""");
        var stop = await Stop(peer, session);
        var pending = session.EvaluateHoverAsync(stop, frameId, "answer", Token);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be("evaluate");
        var arguments = request.GetProperty("arguments");
        arguments.GetProperty("expression").GetString().Should().Be("answer");
        arguments.GetProperty("context").GetString().Should().Be("hover");
        arguments.GetProperty("frameId").GetInt32().Should().Be(frameId);
        await peer.Reply(request, """{"result":"42","variablesReference":0}""");
        (await pending).Body!.Value.GetProperty("result").GetString().Should().Be("42");
    }

    [Fact]
    public async Task Evaluation_rejects_reply_from_expired_stop_and_preserves_adapter_refusal()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        var stop = await Stop(peer, session);
        var refused = session.EvaluateAsync(stop, 0, "bad", Token);
        await peer.Reply(await peer.Receive(), success: false);
        await ((Func<Task>)(() => refused)).Should().ThrowAsync<DapRequestException>();
        var pending = session.EvaluateAsync(stop, 0, "slow", Token);
        var request = await peer.Receive();
        await Stop(peer, session);
        await peer.Reply(request, """{"result":"old","variablesReference":0}""");
        await ((Func<Task>)(() => pending)).Should().ThrowAsync<InvalidOperationException>();
        await ((Func<Task>)(() => session.EvaluateAsync(stop, 0, "stale", Token))).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Disconnect_discards_evaluation_reply_before_disconnect_is_acknowledged()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client) { DisconnectReplyTimeout = Patience };
        await Launch(peer, session);
        var stop = await Stop(peer, session);
        var evaluation = session.EvaluateAsync(stop, 0, "wait", Token);
        var held = await peer.Receive();
        held.GetProperty("command").GetString().Should().Be("evaluate");
        var ending = session.DisconnectAsync(Token);
        var disconnect = await peer.Receive();
        disconnect.GetProperty("command").GetString().Should().Be("disconnect");
        try
        {
            // Hold the disconnect acknowledgement until the late evaluation is consumed.
            // This forces the ordering that the process fixture's two replies can race over.
            await peer.Reply(held, """{"result":"obsolete-evaluation","variablesReference":0}""");
            await ((Func<Task>)(() => evaluation.WaitAsync(Patience, Token)))
                .Should().ThrowExactlyAsync<InvalidOperationException>();
            session.IsCurrent(stop).Should().BeFalse();
            ending.IsCompleted.Should().BeFalse();
        }
        finally
        {
            await peer.Reply(disconnect);
            await ending.WaitAsync(Patience, Token);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(3)]
    public async Task Breakpoint_replacement_is_valid_while_running_and_stopped_and_empty_means_clear(int? temporaryLine)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        var pending = session.SetBreakpointsAsync("/workspace/source.bas", [5, 9], Token, temporaryLine: temporaryLine);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be("setBreakpoints");
        request.GetProperty("arguments").GetProperty("source").GetProperty("path").GetString().Should().Be("/workspace/source.bas");
        int[] expectedLines = temporaryLine is { } target ? [5, 9, target] : [5, 9];
        var arguments = request.GetProperty("arguments");
        arguments.GetProperty("breakpoints").EnumerateArray().Select(item => item.GetProperty("line").GetInt32()).Should().Equal(expectedLines);
        arguments.GetProperty("lines").EnumerateArray().Select(item => item.GetInt32()).Should().Equal(expectedLines);
        await peer.Reply(request, """{"breakpoints":[{"verified":true,"line":6,"id":0},{"verified":false,"message":"no code"}]}""");
        (await pending).Body!.Value.GetProperty("breakpoints")[0].GetProperty("id").GetInt32().Should().Be(0);
        await Stop(peer, session);
        var clear = session.SetBreakpointsAsync("/workspace/source.bas", [], Token);
        var clearing = await peer.Receive();
        clearing.GetProperty("arguments").GetProperty("breakpoints").GetArrayLength().Should().Be(0);
        clearing.GetProperty("arguments").GetProperty("lines").GetArrayLength().Should().Be(0);
        await peer.Reply(clearing, """{"breakpoints":[]}""");
        await clear;
    }

    [Fact]
    public async Task Unsupported_configuration_done_is_omitted()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session, false);
        session.Snapshot.State.Should().Be(DapSessionState.Running);
        var disconnect = session.DisconnectAsync(Token);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be("disconnect");
        await peer.Reply(request);
        await disconnect.WaitAsync(Patience, Token);
    }

    [Theory]
    [InlineData("continue")]
    [InlineData("next")]
    [InlineData("stepIn")]
    [InlineData("stepOut")]
    public async Task Fast_stop_before_resume_response_wins(string command)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        var first = await Stop(peer, session);
        var resume = session.ResumeAsync(first, command, 1, Token);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be(command);
        session.IsCurrent(first).Should().BeFalse();
        var second = await Stop(peer, session);
        await peer.Reply(request);
        await resume.WaitAsync(Patience, Token);
        session.Snapshot.Stop.Should().Be(second);
        session.Snapshot.State.Should().Be(DapSessionState.Stopped);
    }

    [Fact]
    public async Task Delayed_inspection_from_previous_stop_is_rejected_even_when_frame_ids_are_reused()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        var first = await Stop(peer, session);
        var inspection = session.VariablesAsync(first, 1, Token);
        var variables = await peer.Receive();
        var resume = session.ResumeAsync(first, "continue", 1, Token);
        var request = await peer.Receive();
        await peer.Reply(request);
        await resume;
        await Stop(peer, session);
        await peer.Reply(variables, """{"variables":[{"name":"old","value":"42","variablesReference":0}]}""");
        await ((Func<Task>)(() => inspection)).Should().ThrowExactlyAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Refused_resume_restores_a_fresh_stop_and_old_handles_stay_expired()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        var stop = await Stop(peer, session);
        var resume = session.ResumeAsync(stop, "continue", 1, Token);
        await peer.Reply(await peer.Receive(), success: false);
        await ((Func<Task>)(() => resume)).Should().ThrowExactlyAsync<DapRequestException>();
        session.Snapshot.State.Should().Be(DapSessionState.Stopped);
        session.IsCurrent(stop).Should().BeFalse();
        session.Snapshot.Stop!.Generation.Should().BeGreaterThan(stop.Generation);
    }

    [Fact]
    public async Task Launch_refusal_without_initialized_fails_promptly_and_closes_connection()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        var launch = session.LaunchAsync("external", Args, [], Token);
        await peer.Reply(await peer.Receive());
        await peer.Reply(await peer.Receive(), success: false);
        await ((Func<Task>)(() => launch.WaitAsync(Patience, Token))).Should().ThrowExactlyAsync<DapRequestException>();
        session.Snapshot.State.Should().Be(DapSessionState.Faulted);
        peer.Client.Completion.IsCompleted.Should().BeTrue();
    }

    [Fact]
    public async Task Missing_initialized_is_bounded_even_after_successful_launch_response()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client, TimeSpan.FromMilliseconds(500));
        var launch = session.LaunchAsync("external", Args, [], Token);
        await peer.Reply(await peer.Receive());
        await peer.Reply(await peer.Receive());
        await ((Func<Task>)(() => launch.WaitAsync(Patience, Token))).Should().ThrowAsync<OperationCanceledException>();
        session.Snapshot.State.Should().Be(DapSessionState.Faulted);
        peer.Client.Completion.IsCompleted.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Output_flood_backpressures_until_reader_resumes_and_inspection_completes(bool disposeWhileFull)
    {
        await using var session = DapSession.Start(new("dotnet")
        {
            Arguments = [typeof(Dap.TestAdapter.Program).Assembly.Location, "event-flood"],
            ShutdownTimeout = TimeSpan.FromSeconds(1),
        });
        await session.LaunchAsync("external", Args, [], Token);
        var stop = (await Until(session, u => u.Event?.Event == "stopped")).Snapshot.Stop!;
        var inspection = session.StackTraceAsync(stop, 1, Token);
        // Stop draining long enough to fill both bounded queues, with the reply behind the flood.
        await Task.Delay(500, Token);
        session.Snapshot.State.Should().Be(DapSessionState.Stopped);
        session.Completion.IsCompleted.Should().BeFalse();
        if (disposeWhileFull)
        {
            await session.DisposeAsync().AsTask().WaitAsync(Patience, Token);
            await ((Func<Task>)(() => inspection)).Should().ThrowAsync<IOException>();
            session.Snapshot.State.Should().Be(DapSessionState.Ended);
            return;
        }
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < 10_000; i++)
        {
            var update = await Until(session, u => u.Event?.Event == "output");
            update.Snapshot.State.Should().Be(DapSessionState.Stopped);
            text.Append(update.Event!.Body!.Value.GetProperty("output").GetString());
        }
        text.ToString().Should().Be(string.Concat(Enumerable.Range(0, 10_000).Select(i => $"line {i}\n")));
        (await inspection.WaitAsync(Patience, Token)).Body!.Value.GetProperty("stackFrames").GetArrayLength().Should().Be(2);
        session.Snapshot.State.Should().Be(DapSessionState.Stopped);
    }

    [Fact]
    public async Task Stop_from_another_session_cannot_read_locals()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        var stop = await Stop(peer, session);
        await ((Func<Task>)(() => session.ScopesAsync(stop with { SessionId = Guid.NewGuid() }, 1, Token)))
            .Should().ThrowExactlyAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Initialized_before_initialize_response_is_retained_and_stop_ids_are_preserved()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        var launch = session.LaunchAsync("external", Args, [], Token);
        var initialize = await peer.Receive();
        await peer.Send("""{"seq":1,"type":"event","event":"initialized"}""");
        await peer.Reply(initialize);
        await peer.Reply(await peer.Receive());
        await launch.WaitAsync(Patience, Token);
        var stop = await Stop(peer, session);
        var stack = session.StackTraceAsync(stop, 7, Token);
        var request = await peer.Receive();
        request.GetProperty("arguments").GetProperty("threadId").GetInt32().Should().Be(7);
        await peer.Reply(request, """{"stackFrames":[{"id":0,"name":"Main","source":{"path":"/src/a.bas","sourceReference":4},"line":6}]}""");
        var frame = (await stack).Body!.Value.GetProperty("stackFrames")[0];
        frame.GetProperty("id").GetInt32().Should().Be(0);
        frame.GetProperty("source").GetProperty("sourceReference").GetInt32().Should().Be(4);
        var scopes = session.ScopesAsync(stop, 0, Token);
        request = await peer.Receive();
        request.GetProperty("arguments").GetProperty("frameId").GetInt32().Should().Be(0);
        await peer.Reply(request, """{"scopes":[{"name":"Locals","variablesReference":42}]}""");
        (await scopes).Body!.Value.GetProperty("scopes")[0].GetProperty("variablesReference").GetInt32().Should().Be(42);
    }

    [Fact]
    public async Task Cancelled_resume_is_uncertain_and_ends_the_owned_connection()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        var stop = await Stop(peer, session);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var resume = session.ResumeAsync(stop, "continue", 1, cancel.Token);
        await peer.Receive();
        await cancel.CancelAsync();
        await ((Func<Task>)(() => resume.WaitAsync(Patience, Token))).Should().ThrowAsync<OperationCanceledException>();
        session.Snapshot.State.Should().Be(DapSessionState.Faulted);
        peer.Client.Completion.IsCompleted.Should().BeTrue();
    }

    [Fact]
    public async Task Cancelled_startup_releases_launch_wait_and_connection()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var launch = session.LaunchAsync("external", Args, [], cancel.Token);
        await peer.Reply(await peer.Receive());
        await peer.Receive();
        await cancel.CancelAsync();
        await ((Func<Task>)(() => launch.WaitAsync(Patience, Token))).Should().ThrowAsync<OperationCanceledException>();
        peer.Client.Completion.IsCompleted.Should().BeTrue();
    }

    // #8355: a program can end while a request is on its way, and its adapter go, so the request can't be written.
    [Theory]
    [InlineData("before the write failed", DapSessionState.Ended)]
    [InlineData("after the write failed", DapSessionState.Ended)]
    [InlineData("never", DapSessionState.Faulted)]
    public async Task A_failed_write_is_a_failure_only_where_the_adapter_did_not_say_the_program_had_ended(string said, DapSessionState expected)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        peer.NextWriteFails = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var threads = session.ThreadsAsync(Token);
        await peer.WriteHeld.Task.WaitAsync(Patience, Token);
        const string terminated = """{"seq":9,"type":"event","event":"terminated"}""";
        if (said == "before the write failed")
        {
            await peer.Send(terminated);
            await Until(session, u => u.Event?.Event == "terminated");
        }
        peer.NextWriteFails.SetResult();
        await ((Func<Task>)(() => threads)).Should().ThrowAsync<IOException>();
        // What was read so far isn't all there is to read, so a barrier behind it would say too soon that all was delivered.
        await ((Func<Task>)(() => session.WaitForDeliveryAsync())).Should().ThrowAsync<IOException>();
        if (said == "after the write failed")
            await peer.Send(terminated);
        await peer.Output.DisposeAsync();
        await session.Completion.WaitAsync(Patience, Token);

        session.Snapshot.State.Should().Be(expected);
        if (expected == DapSessionState.Ended) session.Snapshot.Failure.Should().BeNull();
        else session.Snapshot.Failure!.Message.Should().StartWith("Writing a DAP frame failed");
    }

    [Theory]
    [InlineData("ended")]
    [InlineData("refused")]
    [InlineData("nothing")]
    public async Task A_start_whose_last_request_is_not_read_says_what_the_adapter_said(string said)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        var pending = session.LaunchAsync("external", Args, [], Token);
        await peer.Reply(await peer.Receive(), """{"supportsConfigurationDoneRequest":true}""");
        var launch = await peer.Receive();
        peer.NextWriteFails = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await peer.Send("""{"seq":2,"type":"event","event":"initialized"}""");
        await peer.WriteHeld.Task.WaitAsync(Patience, Token);
        peer.NextWriteFails.SetResult();
        if (said == "ended")
            await peer.Send("""{"seq":3,"type":"event","event":"terminated"}""");
        if (said == "refused")
            await peer.Reply(launch, """{"error":{"format":"No such module"}}""", success: false);
        await peer.Output.DisposeAsync();

        Func<Task> start = () => pending.WaitAsync(Patience, Token);
        if (said == "ended")
        {
            await start.Should().NotThrowAsync();
            session.Snapshot.State.Should().Be(DapSessionState.Ended);
            session.Snapshot.Failure.Should().BeNull();
            return;
        }
        if (said == "refused") await start.Should().ThrowAsync<DapRequestException>();
        else await start.Should().ThrowAsync<IOException>();
        session.Snapshot.State.Should().Be(DapSessionState.Faulted);
    }

    // The IDE ends the session on `terminated`, which cancels the start's token. The write fails before that, or after it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_start_cancelled_because_the_program_ended_is_not_a_failure(bool writeFailsFirst)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var pending = session.LaunchAsync("external", Args, [], ending.Token);
        await peer.Reply(await peer.Receive(), """{"supportsConfigurationDoneRequest":true}""");
        await peer.Receive();
        peer.NextWriteFails = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await peer.Send("""{"seq":2,"type":"event","event":"initialized"}""");
        await peer.WriteHeld.Task.WaitAsync(Patience, Token);
        await peer.Send("""{"seq":3,"type":"event","event":"terminated"}""");
        await Until(session, u => u.Event?.Event == "terminated");
        if (writeFailsFirst) peer.NextWriteFails.SetResult();
        await ending.CancelAsync();
        try { await pending.WaitAsync(Patience, Token); } catch (Exception e) when (e is IOException or OperationCanceledException) { }
        peer.NextWriteFails.TrySetResult();

        session.Snapshot.State.Should().Be(DapSessionState.Ended);
        session.Snapshot.Failure.Should().BeNull();
    }

    // F5 or F8 pressed just as the program ends. There's nothing left to go on, and nothing failed.
    [Theory]
    [InlineData("continue")]
    [InlineData("next")]
    public async Task A_resume_the_program_didnt_wait_for_is_not_a_failure(string command)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        var stop = await Stop(peer, session);
        peer.NextWriteFails = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = session.ResumeAsync(stop, command, 1, Token);
        await peer.WriteHeld.Task.WaitAsync(Patience, Token);
        await peer.Send("""{"seq":9,"type":"event","event":"terminated"}""");
        peer.NextWriteFails.SetResult();
        await peer.Output.DisposeAsync();

        await resume.WaitAsync(Patience, Token);

        session.Snapshot.State.Should().Be(DapSessionState.Ended);
        session.Snapshot.Failure.Should().BeNull();
    }

    [Fact]
    public async Task Unexpected_eof_faults_and_terminated_session_cannot_be_resurrected()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await peer.Output.DisposeAsync();
        await session.Completion.WaitAsync(Patience, Token);
        session.Snapshot.State.Should().Be(DapSessionState.Faulted);

        await using var secondPeer = new Peer();
        await using var second = new DapSession(secondPeer.Client);
        await secondPeer.Send("""{"seq":1,"type":"event","event":"terminated"}""");
        await Until(second, u => u.Event?.Event == "terminated");
        await secondPeer.Send("""{"seq":2,"type":"event","event":"stopped","body":{"threadId":1}}""");
        (await Until(second, u => u.Event?.Event == "stopped")).Snapshot.State.Should().Be(DapSessionState.Ended);
        await secondPeer.Output.DisposeAsync();
        await second.Completion.WaitAsync(Patience, Token);
        second.Snapshot.Failure.Should().BeNull();
    }

    [Fact]
    public async Task Exception_info_asks_for_the_stopped_thread_only_when_the_adapter_advertises_it()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session, capabilities: """{"supportsConfigurationDoneRequest":true,"supportsExceptionInfoRequest":true}""");
        await peer.Send("""{"seq":11,"type":"event","event":"stopped","body":{"threadId":3,"reason":"exception"}}""");
        var stop = (await Until(session, u => u.Event?.Event == "stopped")).Snapshot.Stop!;
        var pending = session.ExceptionInfoAsync(stop, stop.ThreadId!.Value, Token);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be("exceptionInfo");
        request.GetProperty("arguments").GetProperty("threadId").GetInt32().Should().Be(3);
        await peer.Reply(request, """{"exceptionId":"6","description":"Overflow","breakMode":"unhandled"}""");
        (await pending).Body!.Value.GetProperty("description").GetString().Should().Be("Overflow");

        await using var silentPeer = new Peer();
        await using var silent = new DapSession(silentPeer.Client);
        await Launch(silentPeer, silent);
        var silentStop = await Stop(silentPeer, silent);
        await ((Func<Task>)(() => silent.ExceptionInfoAsync(silentStop, 1, Token))).Should().ThrowExactlyAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Terminate_is_sent_only_when_the_adapter_advertises_it_and_leaves_the_session_open()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session, capabilities: """{"supportsConfigurationDoneRequest":true,"supportsTerminateRequest":true}""");
        await Stop(peer, session);
        var terminate = session.TerminateAsync(Token);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be("terminate");
        await peer.Reply(request);
        await terminate.WaitAsync(Patience, Token);
        await peer.Send("""{"seq":12,"type":"event","event":"terminated"}""");
        await Until(session, u => u.Event?.Event == "terminated");
        peer.Client.Completion.IsCompleted.Should().BeFalse("the disconnect that follows still needs the connection");

        await using var silentPeer = new Peer();
        await using var silent = new DapSession(silentPeer.Client);
        await Launch(silentPeer, silent);
        await ((Func<Task>)(() => silent.TerminateAsync(Token))).Should().ThrowExactlyAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Terminated_during_disconnect_keeps_stdin_open_until_the_response()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client) { DisconnectReplyTimeout = Patience };
        await Launch(peer, session);
        var disconnect = session.DisconnectAsync(Token);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be("disconnect");
        await peer.Send("""{"seq":12,"type":"event","event":"terminated"}""");
        await Until(session, update => update.Event?.Event == "terminated");
        var eof = peer.Input.ReadAsync(new byte[1], Token).AsTask();
        // The adapter has consumed disconnect but deliberately has not answered it yet.
        disconnect.IsCompleted.Should().BeFalse();
        peer.Client.Completion.IsCompleted.Should().BeFalse();
        eof.IsCompleted.Should().BeFalse();
        await peer.Reply(request);
        await disconnect.WaitAsync(Patience, Token);
        (await eof.WaitAsync(Patience, Token)).Should().Be(0);
    }

    [Theory]
    [InlineData(true, DapDisconnectOutcome.UnansweredAfterTermination, UnansweredAfterNote)]
    [InlineData(false, DapDisconnectOutcome.UnansweredAfterTermination, UnansweredAfterNote)]
    [InlineData(null, DapDisconnectOutcome.UnansweredBeforeTermination, UnansweredBeforeNote)]
    public async Task Unanswered_disconnect_closes_stdin_and_records_whether_termination_was_read(
        bool? terminatedBeforeRequest, DapDisconnectOutcome outcome, string note)
    {
        const string id = "dap:unanswered";
        await using var log = new ConversationLog();
        await using var peer = new Peer(capture: new(log, id));
        // A second of quiet leaves the false row's terminated event plenty of time to arrive inside the wait.
        await using var session = new DapSession(peer.Client) { DisconnectReplyTimeout = TimeSpan.FromSeconds(1) };
        await Launch(peer, session);
        await Stop(peer, session);
        async Task Terminate()
        {
            await peer.Send("""{"seq":12,"type":"event","event":"terminated"}""");
            await Until(session, update => update.Event?.Event == "terminated");
        }

        if (terminatedBeforeRequest == true) await Terminate();
        session.DisconnectOutcome.Should().BeNull();
        var disconnect = session.DisconnectAsync(Token);
        (await peer.Receive()).GetProperty("command").GetString().Should().Be("disconnect");
        if (terminatedBeforeRequest == false) await Terminate();

        await disconnect.WaitAsync(Patience, Token);
        session.DisconnectOutcome.Should().Be(outcome);
        session.Snapshot.State.Should().Be(DapSessionState.Ended);
        (await peer.Input.ReadAsync(new byte[1], Token).AsTask().WaitAsync(Patience, Token)).Should().Be(0);
        await log.DrainAsync();
        var entries = log.Snapshot(id);
        var request = entries.Should().ContainSingle(e => e.Kind == ConversationEntryKind.Request && e.Method == "disconnect").Subject;
        request.Outcome.Should().Be(ConversationOutcome.Abandoned);
        request.AnswerSequence.Should().BeNull();
        entries.Should().ContainSingle(e => e.Kind == ConversationEntryKind.Lifecycle && e.Detail == note && !e.Fault);
    }

    [Fact]
    public async Task Incoming_frames_extend_the_quiet_disconnect_wait()
    {
        await using var peer = new Peer();
        // Frames 300 ms apart keep a 1 s wait going for 1.5 s: wide slack per gap, yet past the wait without restarts.
        await using var session = new DapSession(peer.Client) { DisconnectReplyTimeout = TimeSpan.FromSeconds(1) };
        var disconnect = session.DisconnectAsync(Token);
        var request = await peer.Receive();
        for (var i = 0; i < 5; i++)
        {
            await Task.Delay(300, Token);
            disconnect.IsCompleted.Should().BeFalse("each incoming frame restarts the quiet wait");
            await peer.Send("""{"seq":12,"type":"event","event":"output","body":{"output":"waiting\n"}}""");
            await Until(session, update => update.Event?.Event == "output");
        }
        await peer.Reply(request);
        await disconnect.WaitAsync(Patience, Token);
        session.DisconnectOutcome.Should().Be(DapDisconnectOutcome.Answered);
    }

    [Fact]
    public async Task Connection_request_deadline_also_ends_the_disconnect_reply_wait()
    {
        await using var peer = new Peer(new() { RequestTimeout = TimeSpan.FromMilliseconds(500) });
        await using var session = new DapSession(peer.Client) { DisconnectReplyTimeout = Patience };
        var disconnect = session.DisconnectAsync(Token);
        (await peer.Receive()).GetProperty("command").GetString().Should().Be("disconnect");
        await disconnect.WaitAsync(Patience, Token);
        session.DisconnectOutcome.Should().Be(DapDisconnectOutcome.UnansweredBeforeTermination);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Disconnect_interrupted_before_its_reply_leaves_outcome_unset(bool cancel)
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client) { DisconnectReplyTimeout = Patience };
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var disconnect = session.DisconnectAsync(caller.Token);
        (await peer.Receive()).GetProperty("command").GetString().Should().Be("disconnect");
        Func<Task> wait = () => disconnect.WaitAsync(Patience, Token);
        if (cancel)
        {
            caller.Cancel();
            await wait.Should().ThrowAsync<OperationCanceledException>();
        }
        else
        {
            peer.Output.Dispose();
            await wait.Should().ThrowExactlyAsync<IOException>();
        }
        session.DisconnectOutcome.Should().BeNull();
    }

    [Fact]
    public async Task Pause_waits_for_event_and_refused_disconnect_still_releases_ownership()
    {
        await using var peer = new Peer();
        await using var session = new DapSession(peer.Client);
        await Launch(peer, session);
        var pause = session.PauseAsync(1, Token);
        var request = await peer.Receive();
        request.GetProperty("command").GetString().Should().Be("pause");
        await peer.Reply(request);
        await pause.WaitAsync(Patience, Token);
        session.Snapshot.State.Should().Be(DapSessionState.Running);
        var stop = await Stop(peer, session);
        var disconnect = session.DisconnectAsync(Token);
        request = await peer.Receive();
        request.GetProperty("arguments").GetProperty("terminateDebuggee").GetBoolean().Should().BeTrue();
        await peer.Reply(request, success: false);
        await ((Func<Task>)(() => disconnect.WaitAsync(Patience, Token))).Should().ThrowExactlyAsync<DapRequestException>();
        session.DisconnectOutcome.Should().Be(DapDisconnectOutcome.Answered);
        session.IsCurrent(stop).Should().BeFalse();
        peer.Client.Completion.IsCompleted.Should().BeTrue();
        await session.DisposeAsync();
    }
}
