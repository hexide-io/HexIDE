namespace HexIDE.Runtime.Tests;

/// <summary>
/// An error in a one-line If under On Error Resume Next: the next statement on the line runs, as it does in a block (#9036). It left the whole
/// line, so <c>If Len(old) Then Kill old: FileCopy new, old</c> didn't copy. VB6 SP6, native and p-code alike:
/// docs/vb6-fidelity-oracle/resume-next-in-a-one-line-if.md.
/// </summary>
public class SingleLineIfErrorTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("If True Then Bad: B", "B 5")]
    [InlineData("If True Then A: Bad: B", "A B 5")]
    [InlineData("If True Then A: Bad: B Else C", "A B 5")]
    [InlineData("If False Then A Else Bad: B", "B 5")]
    [InlineData("If False Then A Else Bad: B: Bad", "B 5")]
    [InlineData("If False Then A Else If True Then Bad: B Else C", "B 5")]
    [InlineData("If True Then A: If True Then Bad: B", "A B 5")]
    [InlineData("If True Then If True Then If True Then Bad: B: Bad: C", "B C 5")]
    // A condition that raises runs the Then part, and an error there goes on as well.
    [InlineData("If BadF(1) Then Bad: B Else C", "B 5")]
    [InlineData("If Not (1 / y) Then Bad: B Else C", "B 5")]
    // Whatever raises it.
    [InlineData("If True Then n = 1 / y: n = n + 7: Say n", "7 11")]
    [InlineData("If True Then Set o = Nob.X: B", "B 91")]
    [InlineData("If True Then n = BadF(1): B", "B 5")]
    [InlineData("If True Then Take BadF(1): B", "B 5")]
    [InlineData("If True Then n = CInt(\"x\"): B", "B 13")]
    [InlineData("If True Then n = few(9): B", "B 9")]
    // Err is there for the next statement to read.
    [InlineData("If True Then Bad: Say Err.Number: A: Say Err.Number", "5 A 5 5")]
    [InlineData("If True Then Bad: Err.Clear: Say Err.Number: Bad: Say Err.Number", "0 5 5")]
    // A handler set or dropped on the line itself.
    [InlineData("If True Then On Error GoTo 0: On Error Resume Next: Bad: B", "B 5")]
    // Leaving the line after the error.
    [InlineData("If True Then Bad: Exit Sub\nA", "")]
    [InlineData("For i = 1 To 2\nIf True Then Bad: Exit For\nA\nNext\nSay i", "1 5")]
    [InlineData("For i = 1 To 2\nIf True Then Bad: If i = 1 Then Exit For\nA\nNext\nSay i", "1 5")]
    [InlineData("Do\ni = i + 1: If i > 3 Then Exit Do\nIf True Then Bad: Exit Do\nA\nLoop\nSay i", "1 5")]
    [InlineData("If True Then Bad: GoTo x\nA\nx: B", "B 5")]
    [InlineData("If False Then A Else Bad: GoTo x\nA\nx: B", "B 5")]
    // Other constructs on the line.
    [InlineData("If True Then Select Case 1: Case 1: Bad: B: End Select: C", "B C 5")]
    [InlineData("If True Then With k: Bad: B: End With: C", "B C 5")]
    [InlineData("If True Then Do: i = i + 1: Bad: B: Loop While i < 2: C", "B B C 5")]
    [InlineData("For i = 1 To 2: If True Then Bad: B\nNext\nC", "B B C 5")]
    [InlineData("While i < 2: i = i + 1: Bad: B: Wend: C", "B B C 5")]
    // The error leaves a Sub that has no handler of its own.
    [InlineData("Inner", "5")]
    public async Task The_line_goes_on(string lines, string expected)
    {
        await Run(Procedures + $"Sub Test()\nDim i As Long, n As Long, y As Long, o As Object, Nob As Object, k As New Collection, few(2) As Long\nOn Error Resume Next\n{lines}\nSay Err.Number\nEnd Sub\nTest\nDebug.Print Mid$(said, 2)");
        AssertDebugLog([expected]);
    }

    // A statement's temporary objects end with it. One whose Class_Terminate has an On Error of its own left Err at 0 for the next statement.
    [Theory]
    [InlineData("If y Then Set few(5) = New K1", "gone0 9")]
    [InlineData("If y Then Set few(5) = New K1 Else Say \"A\"", "gone0 9")]
    [InlineData("If y Then Set few(5) = New K1: Say Err.Number", "gone0 9 9")]
    [InlineData("If y Then x = Fails(Mk(1)): Say Err.Number: Take Mk(2): Say Err.Number", "gone1 11 t2 gone2 0 0")]
    [InlineData("If y Then Take New K1: Say \"B\"", "t0 gone0 B 0")]
    [InlineData("If y Then x = Mk(1).Ix: Say \"B\": x = Mk(2).Ix: Say \"C\"", "gone1 B gone2 C 0")]
    [InlineData("If y Then Take Mk(1): If y Then Take Mk(2): Say \"B\"", "t1 gone1 t2 gone2 B 0")]
    [InlineData("If Not y Then Say \"A\" Else Take Mk(1): Say \"B\"", "t1 gone1 B 0")]
    [InlineData("If y Then Set o = Mk(1): Say \"B\": Set o = Mk(2): Say \"C\"", "B gone1 C 0 gone2")]
    [InlineData("If y Then Take Mk(1): Exit Sub\nSay \"never\"", "t1 gone1")]
    [InlineData("If y Then Take Mk(1): GoTo z\nSay \"never\"\nz: Say \"z\"", "t1 gone1 z 0")]
    public async Task A_statements_temporary_objects_end_with_it(string lines, string expected)
    {
        await RunModulesAndClasses("Public said As String\nPublic Sub Say(ByVal s As String)\nsaid = said & \" \" & s\nEnd Sub\n"
            + "Private Function Mk(ByVal n As Long) As K1\nSet Mk = New K1: Mk.Ix = n\nEnd Function\nPrivate Sub Take(k As K1)\nSay \"t\" & k.Ix\nEnd Sub\n"
            + "Private Function Fails(k As K1) As Long\nErr.Raise 11\nEnd Function\n"
            + $"Private Sub Test()\nDim x As Long, y As Boolean, o As K1, few(1) As K1\nOn Error Resume Next\ny = True\n{lines}\nSay Err.Number\nEnd Sub\n"
            + "Test\nDebug.Print Mid$(said, 2)", [],
            [("K1", "Public Ix As Long\nPrivate Sub Class_Terminate()\nOn Error Resume Next\nSay \"gone\" & Ix\nEnd Sub")]);
        AssertDebugLog([expected]);
    }

    // The error's line number is the If's, on a continued line too.
    [Theory]
    [InlineData("10 If True Then Bad: Say Erl: Bad: Say Erl", "10 10")]
    [InlineData("10 If True Then A\n20 If True Then Bad: Say Erl Else B\n30 Say Erl", "A 20 20")]
    [InlineData("10 If True Then A: _\nBad: Say Erl", "A 10")]
    [InlineData("10 If True Then If True Then Bad: Say Erl\nSay Erl", "10 10")]
    public async Task Erl_is_the_lines(string lines, string expected)
    {
        await Run(Procedures + $"Sub Test()\nOn Error Resume Next\n{lines}\nEnd Sub\nTest\nDebug.Print Mid$(said, 2)");
        AssertDebugLog([expected]);
    }

    // A handler set in the middle of the line is that Sub's from there on.
    [Theory]
    [InlineData("If True Then On Error Resume Next: Bad: B\nBad: C\nExit Sub\nh: Say \"h\"", "B C")]
    [InlineData("If True Then On Error GoTo h: Bad: B\nC\nExit Sub\nh: Say \"h\": Resume Next", "h B C")]
    [InlineData("On Error Resume Next\nIf True Then On Error GoTo h: Bad: B\nC\nExit Sub\nh: Say \"h\": Resume Next", "h B C")]
    [InlineData("On Error Resume Next\nIf True Then Bad: On Error GoTo h: Bad: B\nC\nExit Sub\nh: Say \"h\": Resume Next", "h B C")]
    public async Task A_handler_set_on_the_line(string lines, string expected)
    {
        await Run(Procedures + $"Sub Test()\n{lines}\nEnd Sub\nTest\nDebug.Print Mid$(said, 2)");
        AssertDebugLog([expected]);
    }

    // A step after the error stops at the next statement of the line, as one does without an error.
    [Fact]
    public async Task A_step_goes_on_along_the_line()
    {
        const string program = """
            Sub Test()
            Dim n As Long, y As Long
            On Error Resume Next
            If y = 0 Then n = 1 \ y: Debug.Print "B": Debug.Print "C"
            Debug.Print "D"
            End Sub
            Test
            """;
        var (vb, debugger) = NewDebuggable(program);
        var stops = new List<string>();
        debugger.SetBreakpoints("Module1", [4]);
        debugger.Stopped += stop =>
        {
            stops.Add(stop.Line + ":" + string.Concat(debug.Select(v => v.Value)));
            if (stops.Count < 6) debugger.StepInto(); else debugger.Continue();
        };
        await vb.Execute().Guarded();
        stops.Should().Equal("4:", "4:", "4:", "4:B", "5:BC", "6:BCD");
    }

    private const string Procedures = """
        Private said As String
        Sub Say(ByVal x As Variant)
            said = said & " " & x
        End Sub
        Sub A()
            Say "A"
        End Sub
        Sub B()
            Say "B"
        End Sub
        Sub C()
            Say "C"
        End Sub
        Sub Bad()
            Err.Raise 5
        End Sub
        Function BadF(ByVal n As Long) As Long
            Err.Raise 5
        End Function
        Sub Take(ByVal n As Long)
            Say "took"
        End Sub
        Sub Inner()
            If True Then Bad: B
            C
        End Sub

        """;
}
