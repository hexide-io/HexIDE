using System;
using System.Linq;
using HexIDE.Runtime.Debugging;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Interpreter-debugger v2·P7b — Set Next Statement: move the execution point to a target line without running the
/// statements in between. TOP-LEVEL-body granularity only — a target nested inside an If/For/Do block, or a move
/// requested while paused inside such a block, is refused (a documented divergence from VB6, which allows nested
/// moves within a procedure).
/// </summary>
public class SetNextStatementTests : BaseVBTestFixture
{

    private static Task<StoppedInfo> NextStop(DebugController dbg)
    {
        var tcs = new TaskCompletionSource<StoppedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(StoppedInfo info) { dbg.Stopped -= Handler; tcs.TrySetResult(info); }
        dbg.Stopped += Handler;
        return tcs.Task;
    }

    [Fact]
    public async Task SetNext_Forward_SkipsInterveningStatements()
    {
        var (vb, dbg) = NewDebuggable(
            "Go\nSub Go()\nDebug.Print 1\nDebug.Print 2\nDebug.Print 3\nDebug.Print 4\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 3 });
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(3);
        debug.Should().BeEmpty();

        dbg.SetNextStatement("M", 5).Should().BeTrue();   // move to Debug.Print 3 — skips Print 1 & 2
        dbg.Continue();
        await run.Guarded();
        debug.Select(v => v.Value).Should().Equal(3, 4);   // 1 & 2 never ran
    }

    [Fact]
    public async Task SetNext_Backward_ReRunsFromTarget()
    {
        var (vb, dbg) = NewDebuggable(
            "Go\nSub Go()\nDebug.Print 1\nDebug.Print 2\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 4 });   // paused at Debug.Print 2 (1 already printed)
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(4);
        debug.Select(v => v.Value).Should().Equal(1);

        dbg.SetNextStatement("M", 3).Should().BeTrue();   // move back to Debug.Print 1 — re-runs it
        dbg.SetBreakpoints("M", Array.Empty<int>());       // clear the line-4 breakpoint so it doesn't re-trap on the re-run
        dbg.Continue();
        await run.Guarded();
        debug.Select(v => v.Value).Should().Equal(1, 1, 2);   // 1 re-printed, then 2
    }

    // #8468: docs/vb6-fidelity-oracle/the-vb6-ide-while-a-program-is-stopped.md, "Set Next Statement from a Stop".
    // Debug.Assert pauses as Stop does; VB6 was asked about Stop.
    [Theory]
    [InlineData("Stop")]
    [InlineData("Debug.Assert False")]
    public async Task SetNext_from_a_Stop_on_the_last_line_runs_from_the_target(string stops)
    {
        var (vb, dbg) = NewDebuggable($"Go\nSub Go()\nDebug.Print 1\nDebug.Print 2\n{stops}\nEnd Sub\n", "M");
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(5);

        dbg.SetNextStatement("M", 4).Should().BeTrue();
        var again = NextStop(dbg);
        dbg.Continue();
        (await again.Guarded()).Line.Should().Be(5, "it runs on to the same line again");
        debug.Select(v => v.Value).Should().Equal(1, 2, 2);

        dbg.Continue();
        await run.Guarded();
        debug.Select(v => v.Value).Should().Equal(1, 2, 2);
    }

    [Theory]
    [InlineData("Stop")]
    [InlineData("Debug.Assert False")]
    public async Task SetNext_from_a_Stop_then_Step_Into_runs_the_target_and_stops_after_it(string stops)
    {
        var (vb, dbg) = NewDebuggable(
            $"Go\nSub Go()\nDebug.Print 1\nDebug.Print 2\n{stops}\nDebug.Print 3\nEnd Sub\n", "M");
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(5);

        dbg.SetNextStatement("M", 3).Should().BeTrue();
        var next = NextStop(dbg);
        dbg.StepInto();
        (await next.Guarded()).Line.Should().Be(4, "line 3 ran, with no stop on line 6 first");
        debug.Select(v => v.Value).Should().Equal(1, 2, 1);

        dbg.SetNextStatement("M", 6).Should().BeTrue();
        dbg.Continue();
        await run.Guarded();
        debug.Select(v => v.Value).Should().Equal(1, 2, 1, 3);
    }

    [Fact]
    public async Task Continuing_from_a_Stop_with_no_move_goes_on_to_the_next_line()
    {
        var (vb, dbg) = NewDebuggable("Go\nSub Go()\nDebug.Print 1\nStop\nDebug.Print 2\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", [5]);
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(4);

        var next = NextStop(dbg);
        dbg.Continue();
        (await next.Guarded()).Line.Should().Be(5, "a breakpoint on the line after a Stop still pauses");
        dbg.Continue();
        await run.Guarded();
        debug.Select(v => v.Value).Should().Equal(1, 2);
    }

    [Fact]
    public async Task SetNext_NestedTarget_Refused_TopLevelTarget_Accepted()
    {
        var (vb, dbg) = NewDebuggable(
            "Go\nSub Go()\nIf True Then\nDebug.Print 1\nEnd If\nDebug.Print 2\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 3 });   // the If — a top-level statement
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(3);

        dbg.SetNextStatement("M", 4).Should().BeFalse();   // line 4 is nested inside the If — refused
        dbg.SetNextStatement("M", 6).Should().BeTrue();    // line 6 is top-level — accepted (skips the whole If)
        dbg.Continue();
        await run.Guarded();
        debug.Select(v => v.Value).Should().Equal(2);   // the If's body (Print 1) skipped
    }

    [Fact]
    public async Task SetNext_onto_an_Attribute_line_is_refused()
    {
        // An Attribute line is metadata, so it is no more a statement to move to than a blank line is (#832).
        var (vb, dbg) = NewDebuggable(
            "Go\nSub Go()\nAttribute Go.VB_Description = \"x\"\nDebug.Print 1\nDebug.Print 2\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 5 });
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(5);

        dbg.SetNextStatement("M", 3).Should().BeFalse();   // the Attribute line
        dbg.SetNextStatement("M", 4).Should().BeTrue();    // the first statement after it
        dbg.SetBreakpoints("M", Array.Empty<int>());       // so the re-run does not stop on line 5 again
        dbg.Continue();
        await run.Guarded();
        debug.Select(v => v.Value).Should().Equal(1, 1, 2);
    }

    [Fact]
    public async Task SetNext_WhilePausedInsideBlock_Refused()
    {
        var (vb, dbg) = NewDebuggable(
            "Go\nSub Go()\nIf True Then\nDebug.Print 1\nEnd If\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 4 });   // Debug.Print 1 — INSIDE the If (nested)
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(4);

        dbg.SetNextStatement("M", 4).Should().BeFalse();   // paused in a nested block — refused
        dbg.Continue();
        await run.Guarded();
    }
    [Fact]
    public async Task A_move_from_a_Stop_in_a_one_line_If_leaves_the_rest_of_the_line()
    {
        var (vb, dbg) = NewDebuggable("Go\nSub Go()\nDebug.Print 1\nIf True Then Stop: Debug.Print 2: Debug.Print 3\nDebug.Print 4\nDebug.Print 5\nEnd Sub\n", "M");
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(4);

        var moved = dbg.SetNextStatement("M", 6);
        dbg.Continue();
        await run.Guarded();

        moved.Should().BeTrue();
        debug.Select(v => v.Value).Should().Equal(1, 5);
    }
}
