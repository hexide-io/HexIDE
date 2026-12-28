using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Interpreter-debugger Phase 1 (Core) — the cooperative pause-gate driven directly through IDebugController
/// (headless; the same gate the live IDE/MCP run uses). Await the <see cref="IDebugController.Stopped"/> event to
/// know the walk has reached a break (robust to the time-slice yield, which can make the walk go async before the
/// break under load), then assert the paused state and drive Continue/Stop.
/// </summary>
public class DebuggerTests : BaseVBTestFixture
{
    [Fact]
    public async Task SynchronousResume_DeepRecursionUnwindsTheStack()
    {
        // #4433: a Continue that completes the break before the walk awaits it must still unwind the walk's stack.
        // 545 deep, not 1,000, as a mitigation (#5449). The test timed out under full-suite load during GC pauses of
        // 15 to 20 s. Its own share of that is small: alone, a 1,000-deep run allocated 36 MB, 35 MB of it the walk's own
        // with no breakpoint set, and paused for GC for about 30 ms of its 0.8 to 1.3 s. So the pause is the loaded
        // run's, and a shorter walk only spends less time exposed to it. 545 still fails with #4433's fix reverted:
        // Error 28, three runs of three on WSL and on Windows.
        const int depth = 545;
        var (vb, dbg) = NewDebuggable($"Work {depth}\nSub Work(ByVal n As Long)\nDebug.Print n\nIf n > 0 Then Work n - 1\nEnd Sub\n");
        dbg.SetBreakpoints("Module1", [3]);
        var stops = 0;
        dbg.Stopped += _ => { stops++; dbg.Continue(); };
        // On a fresh stack, and off the unwind afterwards. A test starts on whatever stack the runner resumes it on, which
        // measured 451 frames deep here, and a 1,000-deep walk's return path nests its continuations inline, so this one
        // ended 3,304 to 4,102 frames deep. A test inheriting that stack fails its first call with Error 28.
        await Task.Run(() => vb.Execute(), TestContext.Current.CancellationToken).Guarded();
        await Task.Yield();
        stops.Should().Be(depth + 1);
        AssertDebugLog(Enumerable.Range(0, depth + 1).Reverse().Select(n => new Vb6Value((long)n)).ToList());
    }

    [Fact]
    public void SynchronousResume_PostsToTheCapturedContext()
    {
        // #4433: an immediate Continue must post back to the UI context before passing the break.
        var (vb, dbg) = NewDebuggable("Debug.Print 1\n");
        dbg.SetBreakpoints("Module1", [1]);
        var stops = 0;
        dbg.Stopped += _ => { stops++; dbg.Continue(); };
        var previous = SynchronizationContext.Current;
        var pump = new ResumePump();
        SynchronizationContext.SetSynchronizationContext(pump);
        try
        {
            var run = vb.Execute();
            stops.Should().Be(1);
            run.IsCompleted.Should().BeFalse();
            debug.Should().BeEmpty();
            pump.Drain();
            run.IsCompletedSuccessfully.Should().BeTrue();
            AssertDebugLog([1]);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private sealed class ResumePump : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> pending = new();
        public override void Post(SendOrPostCallback callback, object? state) => pending.Enqueue((callback, state));
        public void Drain()
        {
            while (pending.TryDequeue(out var work))
                work.Callback(work.State);
        }
    }

    // A task that completes when the controller next enters Break (one-shot).
    private static Task<StoppedInfo> NextStop(DebugController dbg)
    {
        var tcs = new TaskCompletionSource<StoppedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(StoppedInfo info) { dbg.Stopped -= Handler; tcs.TrySetResult(info); }
        dbg.Stopped += Handler;
        return tcs.Task;
    }

    [Fact]
    public async Task ConditionalBreakpoint_UsesLocalFrame_AndSkipsFalse()
    {
        var (vb, dbg) = NewDebuggable("Helper\nSub Helper()\nDim i As Integer\nFor i = 1 To 3\nDebug.Print i\nNext\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", [5]);
        dbg.SetBreakpointConditions("m", new Dictionary<int, string> { [5] = "i = 2" });
        var hits = new List<string?>();
        dbg.Stopped += _ => { hits.Add(dbg.EvaluateAsync("i").GetAwaiter().GetResult()); dbg.Continue(); };
        await vb.Execute().Guarded();
        hits.Should().Equal("2");
        AssertDebugLog([1, 2, 3]);
    }

    [Theory]
    [InlineData("x >", "Syntax error")]
    [InlineData("missingName", "Variable not defined")]
    public async Task ConditionalBreakpoint_ErrorStopsWithoutProgramOutput(string expression, string error)
    {
        var (vb, dbg) = NewDebuggable("Debug.Print 1\nSub Other()\nDim missingName As Integer\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", [1]);
        dbg.SetBreakpointConditions("M", new Dictionary<int, string> { [1] = expression });
        var output = new List<string>();
        var hits = 0;
        void Capture(string text) => output.Add(text);
        VBDebugConsole.Written += Capture;
        StoppedInfo? stopped = null;
        dbg.Stopped += info => { stopped = info; hits++; dbg.Continue(); };
        try { await vb.Execute().Guarded(); }
        finally { VBDebugConsole.Written -= Capture; }
        using (new AwesomeAssertions.Execution.AssertionScope())
        {
            hits.Should().Be(1);
            stopped.Should().NotBeNull();
            stopped?.Reason.Should().Be(StopReason.Breakpoint);
            stopped?.ConditionExpression.Should().Be(expression);
            stopped?.ConditionError.Should().Be(error);
            dbg.CurrentStop.Should().BeNull();
            output.Should().NotContain(text => text.Contains(error, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConditionalBreakpoint_FalsePreservesOtherStops(bool runToCursor)
    {
        var (vb, dbg) = NewDebuggable("Debug.Print 1\nDebug.Print 2\n", "M");
        dbg.SetBreakpoints("M", [1, 2]);
        dbg.SetBreakpointConditions("M", new Dictionary<int, string> { [1] = "False", [2] = "False" });
        if (runToCursor) dbg.RunToCursor("M", 1); else dbg.StepInto();
        var hits = 0;
        dbg.Stopped += info =>
        {
            info.Reason.Should().Be(runToCursor ? StopReason.Breakpoint : StopReason.Step);
            hits++;
            dbg.Continue();
        };
        await vb.Execute().Guarded();
        hits.Should().Be(1);
    }

    [Theory]
    [InlineData("Sub Helper()", "Debug.Print 1", "End Sub", "Helper", 3)]
    [InlineData("Sub Helper()", "Debug.Print 1", "End Sub", "Helper", 5)]
    [InlineData("Function Helper() As Integer", "Helper = 1", "End Function", "Debug.Print Helper()", 5)]
    public async Task ProcedureBoundaries_BreakBeforeBodyAndBeforeReturn(string declaration, string body, string end, string call, int line)
    {
        var (vb, dbg) = NewDebuggable($"{call}\nDebug.Print 2\n{declaration}\n{body}\n{end}\n", "M");
        dbg.SetBreakpoints("M", new[] { line });
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(line);
        dbg.GetCallStack()[0].Line.Should().Be(line);
        if (line == 3)
            debug.Should().BeEmpty();
        debug.Should().NotContain(v => v.Value != null && v.Value.ToString() == "2");
        dbg.Continue();
        await run.Guarded();
        debug.Last().Value!.ToString().Should().Be("2");
    }

    [Fact]
    public async Task PropertyGetEnd_BreaksBeforeReturningValue()
    {
        var (vb, dbg) = NewDebuggable("Dim o As New C\nDebug.Print o.Helper\nDebug.Print 2\n", "M",
            ("C", "Public Property Get Helper() As Integer\nHelper = 1\nEnd Property\n"));
        dbg.SetBreakpoints("C", new[] { 3 });
        var stop = NextStop(dbg);
        var run = vb.Execute();
        var info = await stop.Guarded();
        info.Module.Should().Be("C");
        info.Line.Should().Be(3);
        debug.Should().BeEmpty();
        dbg.Continue();
        await run.Guarded();
        AssertDebugLog([1, 2]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StepFromLastStatement_StopsOnEndThenCallersNextLine(bool function)
    {
        var (vb, dbg) = NewDebuggable(function
            ? "x = Helper()\nDebug.Print 2\nFunction Helper() As Integer\nHelper = 1\nEnd Function\n"
            : "Helper\nDebug.Print 2\nSub Helper()\nDebug.Print 1\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 4 });
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(4);
        var atEnd = NextStop(dbg);
        dbg.StepOver();
        (await atEnd.Guarded()).Line.Should().Be(5);
        var atCaller = NextStop(dbg);
        dbg.StepOver();
        (await atCaller.Guarded()).Line.Should().Be(2);
        dbg.Continue();
        await run.Guarded();
    }

    [Fact]
    public async Task Breakpoint_StopsAtLine_ThenContinueResumes()
    {
        var (vb, dbg) = NewDebuggable("Debug.Print \"a\"\nDebug.Print \"b\"\nDebug.Print \"c\"\n", "M");
        dbg.SetBreakpoints("M", new[] { 2 });

        var stop = NextStop(dbg);
        var run = vb.Execute();
        var info = await stop.Guarded();

        info.Line.Should().Be(2);
        info.Reason.Should().Be(StopReason.Breakpoint);
        dbg.State.Should().Be(DebugState.Paused);
        debug.Should().HaveCount(1);   // only "a" ran before the break
        run.IsCompleted.Should().BeFalse();

        dbg.Continue();
        await run.Guarded();
        dbg.State.Should().Be(DebugState.Running);
        AssertDebugLog(["a", "b", "c"]);
    }

    [Fact]
    public async Task NoBreakpoint_RunsToCompletion_NeverPauses()
    {
        var (vb, dbg) = NewDebuggable("Debug.Print \"x\"\nDebug.Print \"y\"\n", "M");
        await vb.Execute().Guarded();
        dbg.State.Should().Be(DebugState.Running);   // never entered Break
        AssertDebugLog(["x", "y"]);
    }

    [Fact]
    public async Task StopStatement_UnderController_EntersBreak()
    {
        var (vb, dbg) = NewDebuggable("Debug.Print \"before\"\nStop\nDebug.Print \"after\"\n", "M");

        var stop = NextStop(dbg);
        var run = vb.Execute();
        var info = await stop.Guarded();

        info.Reason.Should().Be(StopReason.StopStatement);
        info.Line.Should().Be(2);
        debug.Should().HaveCount(1);   // "before" only

        dbg.Continue();
        await run.Guarded();
        AssertDebugLog(["before", "after"]);
    }

    [Fact]
    public async Task StopStatement_Headless_TerminatesProgram_NoNotImplemented()
    {
        // Run() uses a null controller — the compiled/standalone path. `Stop` ends the program (does NOT throw
        // NotImplementedException as before), so the statement after Stop never runs.
        await Run("Debug.Print \"before\"\nStop\nDebug.Print \"after\"\n").Guarded();
        AssertDebugLog(["before"]);
    }

    [Fact]
    public async Task Reset_UnwindsWithoutFiringClassTerminate()
    {
        // Break inside Go() while its local `c` (a live object with a Class_Terminate) is held; then Stop (reset).
        // The unwind runs Go's refcount teardown finally, but VB6 End fires NO Terminate (oracle-verified) — the
        // aborting-guard suppresses it — and nothing escapes the run.
        var (vb, dbg) = NewDebuggable(
            "Go\nDebug.Print \"top-after\"\n" +
            "Sub Go()\nDim c As Ob\nSet c = New Ob\nDebug.Print \"in-go\"\nEnd Sub\n", "M",
            ("Ob", "Private Sub Class_Terminate()\nDebug.Print \"TERMINATE\"\nEnd Sub\n"));
        dbg.SetBreakpoints("M", new[] { 6 });   // the "in-go" line, inside Go, with c live

        var stop = NextStop(dbg);
        var run = vb.Execute();
        var info = await stop.Guarded();
        info.Line.Should().Be(6);

        dbg.Stop();
        await run.Guarded();   // StopExecutionSignal unwinds cleanly and is swallowed
        // Nothing printed: "in-go" was never reached, the reset skipped "top-after", and NO "TERMINATE" fired.
        AssertDebugLog([]);
    }

    [Fact]
    public async Task OnErrorResumeNext_DoesNotSwallowBreak()
    {
        // A breakpoint on a statement inside an On Error Resume Next scope still Stops (the On-Error trap catches
        // only VBRunTimeException, never the break suspension).
        var (vb, dbg) = NewDebuggable("On Error Resume Next\nDebug.Print \"a\"\nDebug.Print \"b\"\n", "M");
        dbg.SetBreakpoints("M", new[] { 3 });

        var stop = NextStop(dbg);
        var run = vb.Execute();
        var info = await stop.Guarded();
        info.Line.Should().Be(3);
        debug.Should().HaveCount(1);   // "a" ran, break before "b"

        dbg.Continue();
        await run.Guarded();
        AssertDebugLog(["a", "b"]);
    }

    [Fact]
    public async Task Break_FreezesNewActivations_UntilContinue()
    {
        // While paused, a newly-fired activation (simulated Timer/event) must not run its body until Continue.
        var (vb, dbg) = NewDebuggable(
            "Debug.Print \"main1\"\nDebug.Print \"main2\"\n" +
            "Sub Other()\nDebug.Print \"other\"\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 2 });

        var stop = NextStop(dbg);
        var run = vb.Execute();
        await stop.Guarded();
        debug.Should().HaveCount(1);   // "main1"

        var other = vb.ExecuteSub("Other");   // fires while paused → frozen at its first gate (before printing)
        other.IsCompleted.Should().BeFalse();  // can't complete while frozen on the resume gate

        dbg.Continue();
        await run.Guarded();
        await other.Guarded();
        // Count first: Contain/Contain passes on a TWO-element log, so it caught the loss that dropped
        // "other" and would have missed the one that dropped "main2" — and both directions occur (#139).
        debug.Should().HaveCount(3, "no Debug.Print may be lost when two walks resume together");
        debug.Select(v => v.Value?.ToString()).Should().Contain("other").And.Contain("main2");
    }

    [Fact]
    public async Task StopThenReset_WhilePaused_UnwindsStaleWalk_DoesNotResurrect()
    {
        // Reproduces the RestartProject-while-paused race at the controller level: End (Stop) then a new run's
        // Reset() happen in one turn, before the parked walk's posted continuation runs. Reset() clears _isAborting,
        // so the session generation — not the abort flag — must kill the stale walk. It must NOT resume and run the
        // post-break statements onto the (now new) session.
        var (vb, dbg) = NewDebuggable("Debug.Print \"a\"\nDebug.Print \"b\"\nDebug.Print \"c\"\n", "M");
        dbg.SetBreakpoints("M", new[] { 2 });

        var stop = NextStop(dbg);
        var run = vb.Execute();
        await stop.Guarded();
        debug.Should().HaveCount(1);   // "a" only

        dbg.Stop();     // End
        dbg.Reset();    // new run's fresh session, clearing _isAborting in the same turn

        await run.Guarded();    // the stale walk unwinds via the session check
        debug.Should().HaveCount(1);   // "b"/"c" never ran — no resurrection
        debug.Select(v => v.Value?.ToString()).Should().NotContain("b").And.NotContain("c");
    }

    private sealed class YieldContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> pending = new();
        public override void Post(SendOrPostCallback callback, object? state) => pending.Enqueue((callback, state));
        public void Pump()
        {
            while (pending.TryDequeue(out var work))
                work.Callback(work.State);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stop_WhileTimeSliceYielded_UnwindsBeforePrinting(bool reset)
    {
        var (vb, dbg) = NewDebuggable("Debug.Print \"stale\"\n", "M");
        dbg.TimeSliceMs = -1;   // every statement yields, without depending on a clock tick
        var previous = SynchronizationContext.Current;
        var pump = new YieldContext();
        SynchronizationContext.SetSynchronizationContext(pump);
        try
        {
            var run = vb.Execute();
            run.IsCompleted.Should().BeFalse();
            debug.Should().BeEmpty();
            dbg.Stop();
            if (reset) dbg.Reset();
            pump.Pump();
            run.IsCompletedSuccessfully.Should().BeTrue();
            AssertDebugLog([]);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [Fact]
    public void Pause_at_dispatch_idle_has_no_statement_and_continue_clears_the_request()
    {
        // #4261, measured in VB6's IDE (oracle PR #4270).
        var dbg = new DebugController { TimeSliceMs = null };
        dbg.Reset();
        dbg.NotifyDispatchIdle();
        var stops = new List<StoppedInfo>();
        dbg.Stopped += stops.Add;
        dbg.Pause();
        dbg.State.Should().Be(DebugState.Paused);
        stops.Should().ContainSingle().Which.Should().Be(new StoppedInfo(StopReason.Pause, "", 0));
        dbg.GetLocals().Should().BeNull();
        dbg.GetCallStack().Should().BeEmpty();
        dbg.Continue();
        dbg.OnStatementAsync(2, "M", null).IsCompletedSuccessfully.Should().BeTrue();
    }

    [Theory]
    [InlineData("Into")]
    [InlineData("Over")]
    [InlineData("Out")]
    public void StepReturningToIdle_LeavesBreakModeAndReleasesFrozenEvents(string step)
    {
        var previous = SynchronizationContext.Current;
        var pump = new YieldContext();
        SynchronizationContext.SetSynchronizationContext(pump);
        var dbg = new DebugController { TimeSliceMs = null };
        try
        {
            dbg.SetBreakpoints("M", new[] { 1 });
            var decider = dbg.OnStatementAsync(1, "M", null).AsTask();
            var newcomer = dbg.OnStatementAsync(2, "Other", null).AsTask();
            newcomer.IsCompleted.Should().BeFalse();
            var continued = 0;
            dbg.Continued += () => continued++;

            if (step == "Into") dbg.StepInto();
            else if (step == "Over") dbg.StepOver();
            else dbg.StepOut();
            pump.Pump();
            decider.IsCompletedSuccessfully.Should().BeTrue();
            continued.Should().Be(0);
            newcomer.IsCompleted.Should().BeFalse();

            dbg.NotifyDispatchIdle();
            continued.Should().Be(1);
            dbg.State.Should().Be(DebugState.Running);
            dbg.CurrentStop.Should().BeNull();
            pump.Pump();
            // #4269 overturns D4's old disarm. With no frame, Over/Out fall back to Into.
            dbg.State.Should().Be(DebugState.Paused);
            dbg.CurrentStop!.Value.Reason.Should().Be(StopReason.Step);
            newcomer.IsCompleted.Should().BeFalse();
            dbg.Continue();
            pump.Pump();
            newcomer.IsCompletedSuccessfully.Should().BeTrue();
            dbg.NotifyDispatchIdle();
            continued.Should().Be(2);
            dbg.OnStatementAsync(3, "Other", null).IsCompletedSuccessfully.Should().BeTrue();
        }
        finally
        {
            dbg.Stop();
            pump.Pump();
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [Fact]
    public async Task Stop_WhilePaused_RaisesContinued_SoTheCurrentLineBarClears()
    {
        // Ending while paused must signal "left break mode" so the editor clears the amber current-statement bar
        // (its only other clear path is the Continued event on resume).
        var (vb, dbg) = NewDebuggable("Debug.Print \"a\"\nDebug.Print \"b\"\n", "M");
        dbg.SetBreakpoints("M", new[] { 2 });

        var stop = NextStop(dbg);
        var run = vb.Execute();
        await stop.Guarded();

        var continued = false;
        dbg.Continued += () => continued = true;
        dbg.Stop();
        await run.Guarded();

        continued.Should().BeTrue();
    }

    [Fact]
    public async Task StepInto_FromStart_BreaksBeforeEachStatement_InOrder()
    {
        // F8-from-idle: arm step before the run so it breaks at the FIRST statement (before it executes), then
        // steps line by line.
        var (vb, dbg) = NewDebuggable("Debug.Print \"a\"\nDebug.Print \"b\"\nDebug.Print \"c\"\n", "M");
        dbg.StepInto();   // arm step (as ProjectRunnerService does on F8-from-idle)

        var s1 = NextStop(dbg);
        var run = vb.Execute();
        var i1 = await s1.Guarded();
        i1.Line.Should().Be(1);
        i1.Reason.Should().Be(StopReason.Step);
        debug.Should().BeEmpty();   // broke BEFORE line 1 ran

        var s2 = NextStop(dbg);
        dbg.StepInto();
        (await s2.Guarded()).Line.Should().Be(2);
        debug.Select(v => v.Value?.ToString()).Should().Equal("a");   // line 1 ran, break before line 2

        var s3 = NextStop(dbg);
        dbg.StepInto();
        (await s3.Guarded()).Line.Should().Be(3);

        dbg.Continue();   // F5 from a step break runs free
        await run.Guarded();
        AssertDebugLog(["a", "b", "c"]);
    }

    [Fact]
    public async Task StepInto_DescendsIntoCalledSub()
    {
        var (vb, dbg) = NewDebuggable(
            "Debug.Print \"main-before\"\nFoo\nDebug.Print \"main-after\"\n" +
            "Sub Foo()\nDebug.Print \"in-foo\"\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 2 });   // the "Foo" call line

        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(2);
        debug.Select(v => v.Value?.ToString()).Should().Equal("main-before");

        // #5295: VB6 stops at the standard module Sub declaration first.
        // Measured: docs/vb6-fidelity-oracle/where-step-into-stops-around-dim-static-const-and-redim.md.
        var s2 = NextStop(dbg);
        dbg.StepInto();
        var inFoo = await s2.Guarded();
        inFoo.Line.Should().Be(4);
        inFoo.Reason.Should().Be(StopReason.Step);
        debug.Select(v => v.Value?.ToString()).Should().Equal("main-before");

        var body = NextStop(dbg);
        dbg.StepInto();
        var firstStatement = await body.Guarded();
        firstStatement.Line.Should().Be(5);
        firstStatement.Reason.Should().Be(StopReason.Step);
        debug.Select(v => v.Value?.ToString()).Should().Equal("main-before");

        dbg.Continue();
        await run.Guarded();
        AssertDebugLog(["main-before", "in-foo", "main-after"]);
    }

    [Fact]
    public async Task StepOver_CalledSub_ReturnsToCaller()
    {
        // #5295: preserve today's Step Over behaviour; only Step Into was measured in VB6.
        var (vb, dbg) = NewDebuggable(
            "Debug.Print \"main-before\"\nFoo\nDebug.Print \"main-after\"\n" +
            "Sub Foo()\nDebug.Print \"in-foo\"\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", [2]);
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(2);

        var next = NextStop(dbg);
        dbg.StepOver();
        var info = await next.Guarded();
        info.Line.Should().Be(3);
        info.Reason.Should().Be(StopReason.Step);
        debug.Select(v => v.Value?.ToString()).Should().Equal("main-before", "in-foo");

        dbg.Continue();
        await run.Guarded();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StepInto_ClassSub_StopsAtItsDeclaration(bool initialize)
    {
        // #8254, measured: docs/vb6-fidelity-oracle/a-breakpoint-on-a-procedures-end-line-or-its-header.md.
        var (vb, dbg) = NewDebuggable(
            "Dim c As C\nSet c = New C\nc.Go\nDebug.Print \"after\"\n", "M",
            ("C", initialize
                ? "Private Sub Class_Initialize()\nDebug.Print \"initialize\"\nEnd Sub\nPublic Sub Go()\nDebug.Print \"go\"\nEnd Sub\n"
                : "Public Sub Go()\nDebug.Print \"go\"\nEnd Sub\n"));
        dbg.SetBreakpoints("M", [initialize ? 2 : 3]);
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(initialize ? 2 : 3);

        var next = NextStop(dbg);
        dbg.StepInto();
        var info = await next.Guarded();
        info.Module.Should().Be("C");
        info.Line.Should().Be(1);
        info.Reason.Should().Be(StopReason.Step);
        debug.Should().BeEmpty();

        dbg.Continue();
        await run.Guarded();
        AssertDebugLog(initialize ? ["initialize", "go", "after"] : ["go", "after"]);
    }

    [Fact]
    public async Task StepInto_a_procedure_passes_over_its_Attribute_lines()
    {
        // VB6's code window does not show a procedure's Attribute lines, so a step never stops on one (#832).
        var (vb, dbg) = NewDebuggable(
            "Debug.Print Answer()\n" +
            "Function Answer()\nAttribute Answer.VB_Description = \"x\"\nAttribute Answer.VB_UserMemId = 0\n" +
            "Answer = 42\nEnd Function\n", "M");
        dbg.SetBreakpoints("M", new[] { 1 });

        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(1);

        var s2 = NextStop(dbg);
        dbg.StepInto();
        (await s2.Guarded()).Line.Should().Be(2, "its declaration is a stop (#8254)");
        var s3 = NextStop(dbg);
        dbg.StepInto();
        var inAnswer = await s3.Guarded();
        inAnswer.Line.Should().Be(5, "the first statement, after the two attribute lines");
        inAnswer.Reason.Should().Be(StopReason.Step);

        dbg.Continue();
        await run.Guarded();
        AssertDebugLog([42]);
    }

    // #4326: docs/vb6-fidelity-oracle/where-step-into-stops-around-dim-static-const-and-redim.md.
    [Fact]
    public async Task DeclarationLines_StepInto_matches_the_measured_probe()
    {
        var (vb, dbg) = NewDebuggable(
            "n = 1\nProcDim\nProcStatic\nProcConst\nProcReDim\nProcMid\nProcOnlyDim\nn = 99\n" +
            "Private Sub ProcDim()\nDim dimA As Integer\ndimA = 11\nEnd Sub\n" +
            "Private Sub ProcStatic()\nStatic stB As Integer\nstB = 22\nEnd Sub\n" +
            "Private Sub ProcConst()\nConst kC = 33\nn = kC\nEnd Sub\n" +
            "Private Sub ProcReDim()\nReDim rD(2) As Integer\nrD(1) = 44\nEnd Sub\n" +
            "Private Sub ProcMid()\nn = 55\nDim midE As Integer\nmidE = 66\nStatic midF As Integer\nmidF = 77\nConst midG = 88\nn = midG\nEnd Sub\n" +
            "Private Sub ProcOnlyDim()\nDim onlyZ As Integer\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", [1]);
        var lines = new List<int>();
        dbg.Stopped += info => { lines.Add(info.Line); dbg.StepInto(); };
        await vb.Execute().Guarded();
        // Each procedure's declaration is a stop as well (#5295): the page's table lists them first.
        lines.Should().Equal(1, 2, 9, 11, 12, 3, 13, 15, 16, 4, 17, 19, 20, 5, 21, 22, 23, 24,
            6, 25, 26, 28, 30, 32, 33, 7, 34, 36, 8);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeclarationLines_explicit_targets_still_pause(bool runToCursor)
    {
        // These are existing HexIDE behaviours, not measured VB6 results (#4326).
        var (vb, dbg) = NewDebuggable("Go\nSub Go()\nDim a As Integer\nConst b = 5\na = b\nDebug.Print a\nEnd Sub\n", "M");
        if (runToCursor)
            dbg.RunToCursor("M", 3);
        else
            dbg.SetBreakpoints("M", [3]);
        var stop = NextStop(dbg);
        var run = vb.Execute();
        var info = await stop.Guarded();
        info.Line.Should().Be(3);
        info.Reason.Should().Be(StopReason.Breakpoint);
        var next = NextStop(dbg);
        dbg.StepInto();
        (await next.Guarded()).Line.Should().Be(5);
        dbg.Continue();
        await run.Guarded();
        AssertDebugLog([5]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeclarationLines_StepOver_passes_over_declarations(bool nested)
    {
        var body = "Debug.Print 1\nDim a As Integer\nStatic b As Integer\nConst c = 5\na = c\nDebug.Print a\n";
        var (vb, dbg) = NewDebuggable("Go\nSub Go()\n" + (nested ? "If True Then\n" + body + "End If\n" : body) + "End Sub\n", "M");
        var first = nested ? 4 : 3;
        dbg.SetBreakpoints("M", [first]);
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(first);
        var next = NextStop(dbg);
        dbg.StepOver();
        (await next.Guarded()).Line.Should().Be(first + 4);
        dbg.Continue();
        await run.Guarded();
        AssertDebugLog([1, 5]);
    }

    [Fact]
    public async Task DeclarationLines_same_line_statement_stops_once_before_assignment()
    {
        var (vb, dbg) = NewDebuggable("Go\nSub Go()\nDim a As Integer: a = 5\nDebug.Print a\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", [1]);
        var lines = new List<int>();
        dbg.Stopped += info =>
        {
            lines.Add(info.Line);
            if (info.Line == 3)
                dbg.EvaluateAsync("a").GetAwaiter().GetResult().Should().Be("0");
            dbg.StepInto();
        };
        await vb.Execute().Guarded();
        // Line 2, Go's declaration, is Step Into's first stop in it (#5295).
        lines.Should().Equal(1, 2, 3, 4, 5);
        AssertDebugLog([5]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeclarationLines_watch_waits_for_the_next_statement(bool nested)
    {
        // #4326: break-type watches use statement positions too; only F8 was pressed in the oracle.
        var body = "Dim a As Integer\na = 1\nDim b As Integer\nStatic c As Integer\nConst d = 5\nDebug.Print a\n";
        var (vb, dbg) = NewDebuggable("Go\nSub Go()\n" + (nested ? "If True Then\n" + body + "End If\n" : body) + "End Sub\n", "M");
        dbg.SetWatchBreaks([new WatchBreakSpec("a = 1", BreakOnChange: false)]);
        var stop = NextStop(dbg);
        var run = vb.Execute();
        var info = await stop.Guarded();
        info.Line.Should().Be(nested ? 9 : 8);
        info.Reason.Should().Be(StopReason.Watch);
        dbg.SetWatchBreaks([]);
        dbg.Continue();
        await run.Guarded();
        AssertDebugLog([1]);
    }

    [Fact]
    public async Task StepInto_passes_over_an_Attribute_line_nested_in_a_block()
    {
        // Only a hand-edited file puts one there, but a step still treats it as metadata, not a statement.
        var (vb, dbg) = NewDebuggable(
            "Go\nSub Go()\nIf True Then\nAttribute Go.VB_Description = \"x\"\nDebug.Print 1\nEnd If\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 3 });

        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(3);

        var s2 = NextStop(dbg);
        dbg.StepInto();
        var inBlock = await s2.Guarded();
        inBlock.Line.Should().Be(5, "the If's first statement, after its Attribute line");
        inBlock.Reason.Should().Be(StopReason.Step);

        dbg.Continue();
        await run.Guarded();
        AssertDebugLog([1]);
    }

    [Fact]
    public async Task Continue_FromStepBreak_RunsFree_NoFurtherStepBreaks()
    {
        var (vb, dbg) = NewDebuggable("Debug.Print \"a\"\nDebug.Print \"b\"\nDebug.Print \"c\"\n", "M");
        dbg.StepInto();

        var stop = NextStop(dbg);
        var run = vb.Execute();
        await stop.Guarded();   // paused at line 1 (step)

        dbg.Continue();                // disarms step
        await run.Guarded();
        AssertDebugLog(["a", "b", "c"]);   // ran to completion, no further step break
    }

    [Fact]
    public async Task Stepping_DoesNotOrphanAFrozenNewcomer_ReleasedOnContinue()
    {
        // A Timer/control event that froze while paused must still run when the user eventually Continues, even
        // after several Step Into presses (the resume gate persists across step re-breaks, not orphaned).
        var (vb, dbg) = NewDebuggable(
            "Debug.Print \"m1\"\nDebug.Print \"m2\"\nDebug.Print \"m3\"\n" +
            "Sub Other()\nDebug.Print \"other\"\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 1 });

        var stop = NextStop(dbg);
        var run = vb.Execute();
        await stop.Guarded();   // paused at line 1

        var other = vb.ExecuteSub("Other");   // newcomer fires while paused → frozen
        other.IsCompleted.Should().BeFalse();

        var s2 = NextStop(dbg); dbg.StepInto(); (await s2.Guarded()).Line.Should().Be(2);
        var s3 = NextStop(dbg); dbg.StepInto(); (await s3.Guarded()).Line.Should().Be(3);
        other.IsCompleted.Should().BeFalse();  // still frozen across the steps, not stolen or orphaned

        dbg.Continue();
        await run.Guarded();
        await other.Guarded();          // released + ran on Continue
        // The other test with two live activations, and so the other one exposed to #139's lost update.
        // Four here: m1, m2, m3 and other.
        debug.Should().HaveCount(4, "no Debug.Print may be lost when two walks resume together");
        debug.Select(v => v.Value?.ToString()).Should().Contain("other");
    }

    [Fact]
    public void IsSessionActive_IsTrueBetweenResetAndStop()
    {
        // The IDE reads this to know a run is live (running OR paused) without depending on the project runner —
        // it drives the "edit while running → reset your project?" prompt.
        var (_, dbg) = NewDebuggable("Debug.Print \"a\"\n", "M");
        dbg.IsSessionActive.Should().BeFalse();   // fresh controller = idle

        dbg.Reset();
        dbg.IsSessionActive.Should().BeTrue();     // a run started

        dbg.Stop();
        dbg.IsSessionActive.Should().BeFalse();    // the run ended
    }

    // Regression (CI, intermittent): SuspendAtBreakAsync created the per-break TCS, invoked `Stopped`
    // SYNCHRONOUSLY on the walk's thread, and then awaited `_breakTcs` — reading the FIELD a second time.
    // Every resume path (Continue/Step/Stop/Reset) captures that TCS into a local and then nulls the field,
    // so a handler that resumes from inside the event left the await dereferencing null.
    //
    // In the wild it needs the resume to land between the invoke and the await, which is why it surfaced on
    // a busy multi-core CI runner and not locally. Resuming INLINE from the handler makes it deterministic:
    // Continue() nulls the field before SuspendAtBreakAsync ever reaches the await.
    [Fact]
    public async Task AStoppedHandlerMayResumeInlineWithoutNullingTheBreakGate()
    {
        var (vb, dbg) = NewDebuggable("Debug.Print 1\nDebug.Print 2\n", "M");
        dbg.SetBreakpoints("M", new[] { 1 });
        dbg.Stopped += _ => dbg.Continue();

        await vb.Execute();

        // The point is that this completes at all rather than throwing NullReferenceException; the values
        // confirm the walk actually resumed instead of being abandoned mid-break.
        AssertDebugLog([1, 2]);
    }
}
