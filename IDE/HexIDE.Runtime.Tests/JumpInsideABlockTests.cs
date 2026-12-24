using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// GoTo and Resume reach a label on a statement inside a loop, an If, a Case or a With, from that block or from one inside it (#8047).
/// They stopped with "Label not defined". VB6 SP6, native and p-code:
/// docs/vb6-fidelity-oracle/a-label-on-a-closing-or-middle-line-of-a-block.md.
/// </summary>
public class JumpInsideABlockTests : BaseVBTestFixture
{
    private async Task Prints(string body, params string[] expected)
    {
        await Run($"Sub Main()\nDim z, i, v, n\n{body}\nEnd Sub\nMain");

        AssertDebugLog([.. expected.Select(line => new Vb6Value(line))]);
    }

    [Theory]
    [InlineData("Do While i < 3\ni = i + 1\nIf i = 2 Then GoTo NextOne\nDebug.Print \"b\" & i\nNextOne:\nz = z + 1\nLoop\nDebug.Print \"\" & z", "b1", "b3", "3")]
    [InlineData("Do While i < 3\ni = i + 1\nIf i = 2 Then GoTo NextOne\nDebug.Print \"b\" & i\nNextOne: z = z + 1\nLoop\nDebug.Print \"\" & z", "b1", "b3", "3")]
    [InlineData("For i = 1 To 3\nIf i = 2 Then GoTo H\nDebug.Print \"b\" & i\nH: z = z + i\nNext\nDebug.Print \"\" & z", "b1", "b3", "6")]
    [InlineData("For i = 1 To 3\nIf i = 2 Then GoTo 10\nDebug.Print \"b\" & i\n10 z = z + i\nNext\nDebug.Print \"\" & z", "b1", "b3", "6")]
    [InlineData("For i = 1 To 2\nGoTo 10\n10: z = z + 1: Next\nDebug.Print \"\" & z", "2")]
    [InlineData("For Each v In Array(1, 2, 3)\nIf v = 2 Then GoTo H\nDebug.Print \"b\" & v\nH: z = z + v\nNext\nDebug.Print \"\" & z", "b1", "b3", "6")]
    [InlineData("While i < 3\ni = i + 1\nIf i = 2 Then GoTo H\nDebug.Print \"b\" & i\nH: z = z + i\nWend\nDebug.Print \"\" & z", "b1", "b3", "6")]
    [InlineData("For i = 1 To 3\nIf i = 2 Then GoTo H\nDebug.Print \"b\" & i\nH:\nNext\nDebug.Print \"after\"", "b1", "b3", "after")]
    [InlineData("For i = 1 To 3\nIf i = 2 Then GoTo H\nDebug.Print \"b\" & i\nH: ' a remark\nNext\nDebug.Print \"after\"", "b1", "b3", "after")]
    [InlineData("For i = 1 To 2\nn = 0\nAgain: n = n + 1\nIf n < 3 Then GoTo Again\nDebug.Print i & \":\" & n\nNext", "1:3", "2:3")]
    [InlineData("For i = 1 To 2\nOn i GoTo A, B\nDebug.Print \"skipped\"\nA: Debug.Print \"a\"\nB: Debug.Print \"b\"\nNext", "a", "b", "b")]
    public Task A_loop_goes_on_from_its_label(string body, params string[] expected) => Prints(body, expected);

    [Theory]
    [InlineData("If True Then\nGoTo H\nDebug.Print \"skipped\"\nH: Debug.Print \"h\"\nEnd If")]
    [InlineData("If False Then\nDebug.Print \"t\"\nElse\nGoTo H\nDebug.Print \"skipped\"\nH: Debug.Print \"h\"\nEnd If")]
    [InlineData("If False Then\nElseIf True Then\nGoTo H\nDebug.Print \"skipped\"\nH: Debug.Print \"h\"\nEnd If")]
    [InlineData("Select Case 1\nCase 1\nGoTo H\nDebug.Print \"skipped\"\nH: Debug.Print \"h\"\nCase 2\nDebug.Print \"2\"\nEnd Select")]
    [InlineData("With Err\nGoTo H\nDebug.Print \"skipped\"\nH: If .Number = 0 Then Debug.Print \"h\"\nEnd With")]
    public Task And_so_does_any_other_block(string body) => Prints(body + "\nDebug.Print \"after\"", "h", "after");

    [Theory]
    [InlineData("For i = 1 To 2\nFor n = 1 To 3\nIf n = 2 Then GoTo H\nDebug.Print i & \".\" & n\nNext\nDebug.Print \"skipped\"\nH: z = z + 1\nNext\nDebug.Print z & \",\" & n", "1.1", "2.1", "2,2")]
    [InlineData("For i = 1 To 2\nWith Err\nIf i = 1 Then GoTo H\nDebug.Print \"w\" & .Number\nEnd With\nH: z = z + 1\nNext\nDebug.Print \"\" & z", "w0", "2")]
    [InlineData("Dim c As New Collection\nc.Add 5\nc.Add 6\nFor i = 1 To 2\nFor Each v In c\nGoTo H\nNext\nDebug.Print \"skipped\"\nH: Debug.Print i & \":\" & v\nNext", "1:5", "2:5")]
    [InlineData("Dim a\na = Array(5, 6)\nFor i = 1 To 2\nFor Each v In a\nGoTo H\nNext\nDebug.Print \"skipped\"\nH: Debug.Print i & \":\" & v\nNext", "1:5", "2:5")]
    [InlineData("For i = 1 To 2\nDo\nWith Err\nIf True Then\nGoTo H\nEnd If\nEnd With\nLoop\nDebug.Print \"skipped\"\nH: Debug.Print \"h\" & i\nNext", "h1", "h2")]
    public Task A_jump_leaves_the_blocks_inside_the_labels_own(string body, params string[] expected) => Prints(body, expected);

    // The loop whose statement raised the error carries on from the label.
    [Theory]
    [InlineData("For i = 1 To 2\nDebug.Print \"\" & 1 / z\nDebug.Print \"skipped\"\nH: Debug.Print \"h\" & i\nNext", "h1", "h2")]
    [InlineData("Do While i < 3\ni = i + 1\nIf i = 2 Then Err.Raise 5\nDebug.Print \"b\" & i\nH:\nLoop", "b1", "b3")]
    [InlineData("Do While i < 3\ni = i + 1\nIf i = 2 Then Err.Raise 5\nDebug.Print \"b\" & i\nH: Loop", "b1", "b3")]
    [InlineData("For i = 1 To 3\nIf i = 2 Then Err.Raise 5\nDebug.Print \"b\" & i\nH: Next", "b1", "b3")]
    [InlineData("For i = 1 To 3\nFor n = 1 To 2\nIf i = 2 Then Err.Raise 5\nDebug.Print i & \".\" & n\nNext\nH:\nNext", "1.1", "1.2", "3.1", "3.2")]
    [InlineData("For i = 1 To 3\nFor n = 1 To 2\nIf i = 2 Then Err.Raise 5\nDebug.Print i & \".\" & n\nNext\nH: z = z + 1\nNext\nDebug.Print \"z\" & z", "1.1", "1.2", "3.1", "3.2", "z3")]
    [InlineData("For i = 1 To 3\nErr.Raise 5\nH: z = z + 1\nNext\nDebug.Print \"z\" & z", "z3")]
    [InlineData("For Each v In Array(1, 2, 3)\nIf v = 2 Then Err.Raise 5\nDebug.Print \"\" & v\nH:\nNext", "1", "3")]
    [InlineData("If True Then\nErr.Raise 5\nDebug.Print \"skipped\"\nH: Debug.Print \"h\"\nEnd If\nDebug.Print \"after\"", "h", "after")]
    [InlineData("With Err\nFor i = 1 To 2\nErr.Raise 5\nNext\nH: Debug.Print \"h\" & .Number\nEnd With", "h0")]
    [InlineData("Do\ni = i + 1\nIf i = 2 Then Err.Raise 5\nDebug.Print \"b\" & i\nH: Loop Until i = 3", "b1", "b3")]
    [InlineData("While i < 3\ni = i + 1\nIf i = 2 Then Err.Raise 5\nDebug.Print \"b\" & i\nH: Wend", "b1", "b3")]
    [InlineData("For Each v In Array(1, 2, 3)\nIf v = 2 Then Err.Raise 5\nDebug.Print \"b\" & v\nH: Next", "b1", "b3")]
    [InlineData("For i = 1 To 3\nFor n = 1 To 2\nIf i = 2 Then Err.Raise 5\nDebug.Print i & \".\" & n\nNext\nH: Next", "1.1", "1.2", "3.1", "3.2")]
    [InlineData("If True Then\nErr.Raise 5\nDebug.Print \"skipped\"\nH: End If\nDebug.Print \"after\"", "after")]
    [InlineData("With Err\nErr.Raise 5\nDebug.Print \"skipped\"\nH: End With\nDebug.Print \"after\"", "after")]
    [InlineData("Select Case 1\nCase 1\nErr.Raise 5\nDebug.Print \"skipped\"\nH: End Select\nDebug.Print \"after\"", "after")]
    public Task Resume_goes_back_into_the_loop(string body, params string[] expected) =>
        Prints($"On Error GoTo Handler\n{body}\nExit Sub\nHandler: Resume H", expected);

    // The name's case makes no difference (measured).
    [Theory]
    [InlineData("Do While i < 3\ni = i + 1\nIf i = 2 Then GoTo NEXTONE\nDebug.Print \"b\" & i\nNextOne: z = z + 1\nLoop\nDebug.Print \"\" & z", "b1", "b3", "3")]
    [InlineData("For i = 1 To 3\nIf i = 2 Then GoTo nexti\nDebug.Print \"b\" & i\nNextI: Next\nDebug.Print \"after\"", "b1", "b3", "after")]
    [InlineData("GoTo SKIPIT\nDebug.Print \"skipped\"\nSkipIt: Debug.Print \"there\"", "there")]
    [InlineData("On Error GoTo OOPS\nFor i = 1 To 3\nIf i = 2 Then Err.Raise 5\nDebug.Print \"b\" & i\nNextI: z = z + 1\nNext\nDebug.Print \"\" & z\nExit Sub\nOops: Resume NEXTI", "b1", "b3", "3")]
    [InlineData("GoSub SUBR\nDebug.Print \"after\"\nExit Sub\nSubr: Debug.Print \"in\"\nReturn", "in", "after")]
    public Task A_label_is_found_whatever_its_case(string body, params string[] expected) => Prints(body, expected);

    // What the error left behind is over: each pass's object goes, and Resume Next works as before after it. VB6 lets the object go when
    // the With runs again or the procedure ends, not at the label, so this doesn't say when.
    [Fact]
    public async Task Resume_ends_what_was_running_inside()
    {
        await RunClasses("""
            Sub Main()
            Dim i, k As C
            On Error GoTo Handler
            For i = 1 To 2
            With New C
            Err.Raise 5
            Debug.Print "skipped"
            End With
            H: Debug.Print "h" & i
            Next
            Err.Raise 6
            Debug.Print "end"
            Exit Sub
            Handler: If Err.Number = 6 Then Resume Next
            Resume H
            End Sub
            Main
            """, ("C", "Private Sub Class_Terminate()\nDebug.Print \"gone\"\nEnd Sub\n"));

        debug.Select(v => v.Value).Where(v => v is not "gone").Should().Equal("h1", "h2", "end");
        debug.Count(v => v.Value is "gone").Should().Be(2);
    }

    // VB6 runs these too. Each would enter a block that isn't running, so it stays refused, and never goes anywhere else.
    [Theory]
    [InlineData("GoTo H\nDebug.Print \"skipped\"\nIf False Then\nH: Debug.Print \"h\"\nEnd If")]
    [InlineData("GoTo H\nDebug.Print \"skipped\"\nDo While z < 2\nH: z = z + 1\nLoop")]
    [InlineData("Select Case 1\nCase 1\nGoTo H\nCase 2\nH: Debug.Print \"h\"\nEnd Select")]
    [InlineData("If True Then\nGoTo H\nElse\nH: Debug.Print \"h\"\nEnd If")]
    [InlineData("For i = 1 To 1\nGoTo H\nIf False Then\nH: Debug.Print \"h\"\nEnd If\nNext")]
    [InlineData("On Error GoTo E\nErr.Raise 5\nFor i = 1 To 2\nH: Debug.Print \"h\"\nNext\nExit Sub\nE: Resume H")]
    [InlineData("For i = 1 To 2\nGoSub H\nExit Sub\nH: Debug.Print \"h\"\nReturn\nNext")]
    [InlineData("For i = 1 To 2\nOn Error GoTo H\nErr.Raise 5\nH: Debug.Print \"h\"\nNext")]
    public async Task Into_a_block_that_isnt_running_it_is_still_refused(string body)
    {
        var run = () => Run($"Sub Main()\nDim z, i\n{body}\nDebug.Print \"after\"\nEnd Sub\nMain");

        (await run.Should().ThrowAsync<NotImplementedException>()).WithMessage("A jump to H, which is inside a loop*(#8062)");
        AssertDebugLog([]);
    }

    [Fact]
    public async Task A_label_that_is_nowhere_is_still_not_defined()
    {
        var run = () => Run("Sub Main()\nDim i\nFor i = 1 To 2\nGoTo Nowhere\nNext\nEnd Sub\nMain");

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*Label not defined: Nowhere*");
    }

    // Measured by hexide-int.
    [Theory]
    [InlineData("For i = 1 To 3\nGoSub R\nNext\nGoTo Done\nR:\nFor j = 1 To 3\nIf j = 2 Then GoTo Inner\ns = s & i & j & \" \"\nInner:\nz = z + 1\nNext\nReturn", "11 13 21 23 31 33 ", 9)]
    [InlineData("On Error GoTo H\nFor i = 1 To 2\nj = 0\nAgain:\nj = j + 1\ns = s & i & j & \" \"\nIf j < 3 Then Err.Raise 5\nNext\nGoTo Done\nH: Resume Again", "11 12 13 21 22 23 ", 0)]
    [InlineData("On Error GoTo H\nc.Add 5\nWith c\n.Add 6\nErr.Raise 5\n.Add 7\nSkip:\n.Add 8\nEnd With\nFor Each v In c\ns = s & v\nNext\nGoTo Done\nH: Resume Skip", "568", 0)]
    public async Task A_routine_a_retry_and_a_With_carry_on_from_the_label(string body, string expected, int z)
    {
        await Run($"Sub Main()\nDim i, j, z, s, v, c As New Collection\nz = 0\n{body}\nDone: Debug.Print s\nDebug.Print z\nEnd Sub\nMain");

        debug.Select(value => value.Value is short number ? (int)number : value.Value).Should().Equal(expected, z);
    }

    // The blocks round the label are let go of too when leaving the ones inside it raises.
    [Fact]
    public async Task An_error_in_Class_Terminate_on_the_way_to_the_label_leaves_nothing_behind()
    {
        var run = () => RunClasses("Sub Main()\nDim i\nOn Error GoTo H\nWith New Good\nFor i = 1 To 2\nWith New Bad\nErr.Raise 5\nEnd With\nSkip: Debug.Print \"skip\"\nNext\nEnd With\nExit Sub\nH: Resume Skip\nEnd Sub\nMain",
            ("Good", "Private Sub Class_Terminate()\nDebug.Print \"good gone\"\nEnd Sub\n"),
            ("Bad", "Private Sub Class_Terminate()\nDebug.Print \"bad gone\"\nErr.Raise 1234\nEnd Sub\n"));

        await run.Should().ThrowAsync<Exception>();
        debug.Select(value => value.Value).Should().Equal("bad gone", "good gone");
    }

    // A retry loop made with GoTo: each jump leaves nothing behind it, on the stack or the heap.
    [Fact]
    public async Task Jumping_back_leaves_nothing_behind()
    {
        const string code = "Sub Main()\nDim n As Long\nDo\nAgain: n = n + 1\nIf n < {0} Then GoTo Again\nLoop Until True\nDebug.Print CStr(n)\nEnd Sub\nMain";
        async Task<long> KeptAfter(int jumps)
        {
            debug.Clear();
            await Run(string.Format(code, jumps));
            AssertDebugLog([new($"{jumps}")]);
            return GC.GetTotalMemory(forceFullCollection: true);
        }
        await KeptAfter(100);

        // The figure is the whole process's, so another test's work can add to it now and then. What a jump kept would add to it every time.
        var added = long.MaxValue;
        for (var round = 0; round < 5 && added >= 2_000_000; round++)
        {
            var few = await KeptAfter(100);
            added = Math.Min(added, await KeptAfter(20_000) - few);
        }

        // A jump that kept only a stack frame's worth would hold several times this.
        added.Should().BeLessThan(2_000_000);
    }

    [Fact]
    public async Task Stop_ends_a_loop_that_only_jumps_back()
    {
        var (vb, dbg) = NewDebuggable("Go\nSub Go()\nDim n As Long\nDo\nAgain: n = n + 1\nIf n = 50 Then Debug.Print \"running\"\nGoTo Again\nLoop\nEnd Sub\n", "M");
        var run = Task.Run(async () => await vb.Execute(), TestContext.Current.CancellationToken);
        await Eventually(() => debug.Count > 0);

        dbg.Stop();

        await run.Guarded();
        AssertDebugLog([new("running")]);
    }

    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        condition().Should().BeTrue();
    }

    [Fact]
    public async Task Stepping_stops_on_the_label()
    {
        var (vb, dbg) = NewDebuggable("Go\nSub Go()\nDim i\nFor i = 1 To 1\nGoTo H\nDebug.Print \"skipped\"\nH: Debug.Print \"h\"\nNext\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 5 });
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(5);

        stop = NextStop(dbg);
        dbg.StepInto();
        (await stop.Guarded()).Line.Should().Be(7);

        dbg.Continue();
        await run.Guarded();
        AssertDebugLog([new("h")]);
    }

    private static Task<StoppedInfo> NextStop(DebugController dbg)
    {
        var stopped = new TaskCompletionSource<StoppedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(StoppedInfo info) { dbg.Stopped -= Handler; stopped.TrySetResult(info); }
        dbg.Stopped += Handler;
        return stopped.Task;
    }
}
