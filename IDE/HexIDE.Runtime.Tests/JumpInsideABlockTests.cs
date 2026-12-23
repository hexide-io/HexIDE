using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// GoTo and Resume to a label inside a block, from that block or one inside it (#8047): the usual way to go on to a loop's next
/// item. Each program is a VB6 SP6 probe's, and the expected line is what it logged, native and p-code alike.
/// </summary>
public class JumpInsideABlockTests : BaseVBTestFixture
{
    public static TheoryData<string, string, string> Programs => new()
    {
        { "A Do loop", "[13] i 3 j 0 z 3", """
                Do While i < 3
                    i = i + 1
                    If i = 2 Then GoTo NextOne
                    s = s & i
                NextOne:
                    z = z + 1
                Loop
                """ },
        { "A For loop, with the label alone on the line above Next", "[13] i 4 j 0 z 0", """
                For i = 1 To 3
                    If i = 2 Then GoTo NextOne
                    s = s & i
                NextOne:
                Next
                """ },
        { "A line number", "[13] i 4 j 0 z 3", """
                For i = 1 To 3
                    If i = 2 Then GoTo 10
                    s = s & i
                10 z = z + 1
                Next
                """ },
        { "A number with a colon", "[13] i 4 j 0 z 3", """
                For i = 1 To 3
                    If i = 2 Then GoTo 10
                    s = s & i
                10: z = z + 1
                Next
                """ },
        { "For Each", "[57] i 0 j 0 z 3", """
                c.Add 5: c.Add 6: c.Add 7
                For Each v In c
                    If v = 6 Then GoTo NextOne
                    s = s & v
                NextOne:
                    z = z + 1
                Next
                """ },
        { "While", "[13] i 3 j 0 z 3", """
                While i < 3
                    i = i + 1
                    If i = 2 Then GoTo NextOne
                    s = s & i
                NextOne: z = z + 1
                Wend
                """ },
        { "Backwards, inside a For loop", "[11 12 13 21 22 23 ] i 3 j 3 z 0", """
                For i = 1 To 2
                    j = 0
                Again:
                    j = j + 1
                    s = s & i & j & " "
                    If j < 3 Then GoTo Again
                Next
                """ },
        { "A Then part", "[ac] i 0 j 0 z 0", """
                If i = 0 Then
                    s = "a"
                    GoTo Skip
                    s = s & "b"
                Skip:
                    s = s & "c"
                End If
                """ },
        { "An Else part", "[bd] i 0 j 0 z 0", """
                If i = 1 Then
                    s = "a"
                Else
                    s = "b"
                    GoTo Skip
                    s = s & "c"
                Skip:
                    s = s & "d"
                End If
                """ },
        { "A Case", "[ac] i 0 j 0 z 0", """
                Select Case i
                Case 0
                    s = "a"
                    GoTo Skip
                    s = s & "b"
                Skip:
                    s = s & "c"
                Case Else
                    s = "e"
                End Select
                """ },
        { "A With block, which keeps its object", "[568] i 0 j 0 z 0", """
                c.Add 5
                With c
                    .Add 6
                    GoTo Skip
                    .Add 7
                Skip:
                    .Add 8
                End With
                For Each v In c
                    s = s & v
                Next
                """ },
        { "The outer of two For loops, from the inner", "[11 21 31 ] i 4 j 2 z 3", """
                For i = 1 To 3
                    For j = 1 To 3
                        If j = 2 Then GoTo NextI
                        s = s & i & j & " "
                    Next
                NextI:
                    z = z + 1
                Next
                """ },
        { "A Do loop, from a With inside it", "[13 3] i 3 j 0 z 3", """
                c.Add 5
                Do
                    i = i + 1
                    With c
                        If i = 2 Then GoTo NextOne
                        .Add i
                    End With
                    s = s & i
                NextOne:
                    z = z + 1
                Loop While i < 3
                s = s & " " & c.Count
                """ },
        { "A For loop, from a For Each inside it", "[15 25 ] i 3 j 0 z 2", """
                c.Add 5: c.Add 6
                For i = 1 To 2
                    For Each v In c
                        If v = 6 Then GoTo NextOne
                        s = s & i & v & " "
                    Next
                NextOne:
                    z = z + 1
                Next
                """ },
        { "On n GoTo two labels in the loop", "[ab b 0ab ] i 4 j 0 z 0", """
                For i = 1 To 3
                    On i GoTo A, B
                    s = s & "0"
                A:
                    s = s & "a"
                B:
                    s = s & "b "
                Next
                """ },
        { "A For loop, from an If in a Case inside it", "[13] i 4 j 0 z 3", """
                For i = 1 To 3
                    Select Case i
                    Case 2
                        If z = 1 Then GoTo NextOne
                    End Select
                    s = s & i
                NextOne:
                    z = z + 1
                Next
                """ },
        { "A loop in a GoSub's routine", "[11 13 21 23 31 33 ] i 4 j 4 z 9", """
                For i = 1 To 3
                    GoSub R
                Next
                GoTo Done
                R:
                For j = 1 To 3
                    If j = 2 Then GoTo Inner
                    s = s & i & j & " "
                Inner:
                    z = z + 1
                Next
                Return
                """ },
        { "Resume to a label in the For loop that failed", "[1+2h53+] i 4 j 0 z 3", """
                On Error GoTo H
                For i = 1 To 3
                    s = s & i
                    If i = 2 Then Err.Raise 5
                    s = s & "+"
                NextOne:
                    z = z + 1
                Next
                GoTo Done
                H:
                s = s & "h" & Err.Number
                Resume NextOne
                """ },
        { "The same, with the label alone on the line above Next", "[1+2h53+] i 4 j 0 z 0", """
                On Error GoTo H
                For i = 1 To 3
                    s = s & i
                    If i = 2 Then Err.Raise 5
                    s = s & "+"
                NextOne:
                Next
                GoTo Done
                H:
                s = s & "h" & Err.Number
                Resume NextOne
                """ },
        { "The same, with the label on the Next line", "[1+2h53+] i 4 j 0 z 0", """
                On Error GoTo H
                For i = 1 To 3
                    s = s & i
                    If i = 2 Then Err.Raise 5
                    s = s & "+"
                NextOne: Next
                GoTo Done
                H:
                s = s & "h" & Err.Number
                Resume NextOne
                """ },
        { "The outer of two For loops", "[11+ 12h 21+ 22h 31+ 32h ] i 4 j 2 z 3", """
                On Error GoTo H
                For i = 1 To 3
                    For j = 1 To 3
                        s = s & i & j
                        If j = 2 Then Err.Raise 5
                        s = s & "+ "
                    Next
                NextI:
                    z = z + 1
                Next
                GoTo Done
                H:
                s = s & "h "
                Resume NextI
                """ },
        { "A With block", "[h 568] i 0 j 0 z 0", """
                On Error GoTo H
                c.Add 5
                With c
                    .Add 6
                    Err.Raise 5
                    .Add 7
                Skip:
                    .Add 8
                End With
                For Each v In c
                    s = s & v
                Next
                GoTo Done
                H:
                s = s & "h "
                Resume Skip
                """ },
        { "Backwards", "[11 12 13 21 22 23 ] i 3 j 3 z 0", """
                On Error GoTo H
                For i = 1 To 2
                    j = 0
                Again:
                    j = j + 1
                    s = s & i & j & " "
                    If j < 3 Then Err.Raise 5
                Next
                GoTo Done
                H:
                Resume Again
                """ },
        { "For Each", "[5+6h7+] i 0 j 0 z 3", """
                On Error GoTo H
                c.Add 5: c.Add 6: c.Add 7
                For Each v In c
                    s = s & v
                    If v = 6 Then Err.Raise 5
                    s = s & "+"
                NextOne:
                    z = z + 1
                Next
                GoTo Done
                H:
                s = s & "h"
                Resume NextOne
                """ },
        { "The Loop While line", "[1+2h3+4+] i 4 j 0 z 0", """
                On Error GoTo H
                Do
                    i = i + 1
                    s = s & i
                    If i = 2 Then Err.Raise 5
                    s = s & "+"
                NextOne: Loop While i < 4
                GoTo Done
                H:
                s = s & "h"
                Resume NextOne
                """ },
        { "A Then part", "[1ahc23] i 4 j 0 z 0", """
                On Error GoTo H
                For i = 1 To 3
                    If i = 2 Then
                        s = s & "a"
                        Err.Raise 5
                        s = s & "b"
                Skip:
                        s = s & "c"
                    End If
                    s = s & i
                Next
                GoTo Done
                H:
                s = s & "h"
                Resume Skip
                """ },
        { "The End If line", "[1ah23] i 4 j 0 z 0", """
                On Error GoTo H
                For i = 1 To 3
                    If i = 2 Then
                        s = s & "a"
                        Err.Raise 5
                        s = s & "b"
                Skip: End If
                    s = s & i
                Next
                GoTo Done
                H:
                s = s & "h"
                Resume Skip
                """ },
        { "Two errors in one loop", "[1+2h53h54+] i 5 j 0 z 4", """
                On Error GoTo H
                For i = 1 To 4
                    s = s & i
                    If i = 2 Or i = 3 Then Err.Raise 5
                    s = s & "+"
                NextOne:
                    z = z + 1
                Next
                GoTo Done
                H:
                s = s & "h" & Err.Number
                Resume NextOne
                """ },
        { "The Wend line", "[1+2h3+] i 3 j 0 z 0", """
                On Error GoTo H
                While i < 3
                    i = i + 1
                    s = s & i
                    If i = 2 Then Err.Raise 5
                    s = s & "+"
                NextOne: Wend
                GoTo Done
                H:
                s = s & "h"
                Resume NextOne
                """ },
    };

    [Theory]
    [MemberData(nameof(Programs))]
    public async Task A_jump_to_a_label_in_its_own_block_or_an_outer_one_goes_there(string name, string expected, string program)
    {
        await Run($"""
            Sub Probe()
                Dim i As Integer, j As Integer, z As Integer, s As String, v As Variant, c As New Collection
            {program}
            Done:
                Debug.Print "[" & s & "] i " & i & " j " & j & " z " & z
            End Sub
            Probe
            """);
        AssertDebugLog([new Vb6Value(expected)]);
        name.Should().NotBeEmpty();
    }

    // VB6 runs these. They jump into a block from outside it, and a run that can't is better than one that lands elsewhere.
    [Theory]
    [InlineData("GoTo Inside: For i = 1 To 2: z = 1\nInside:\nz = 2\nNext")]
    [InlineData("On Error GoTo Inside: For i = 1 To 2: Err.Raise 5\nInside:\nz = 2\nNext")]
    [InlineData("If i = 0 Then\nGoTo Inside\nElse\nInside:\nz = 2\nEnd If")]
    [InlineData("GoSub Inside: Exit Sub\nFor i = 1 To 2\nInside:\nz = 2\nReturn\nNext")]
    public async Task A_jump_into_a_block_from_outside_it_says_it_is_not_supported(string program)
    {
        var run = () => Run("Sub Probe()\nDim i As Integer, z As Integer\n" + program + "\nEnd Sub\nProbe\n");
        (await run.Should().ThrowAsync<NotImplementedException>()).WithMessage("A jump to Inside, which is inside a loop*");
    }

    [Fact]
    public async Task A_label_that_is_nowhere_is_still_not_defined()
    {
        var run = () => Run("Sub Probe()\nDim i As Integer\nFor i = 1 To 2\nGoTo Nowhere\nNext\nEnd Sub\nProbe\n");
        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*Label not defined: Nowhere*");
    }
}
