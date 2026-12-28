using HexIDE.Runtime.Debugging;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Where F8 and a breakpoint stop on the lines that close a block or divide it, as the VB6 IDE does (#8254). Each program ran there, and
/// each list of stops is what it did. A line's number is in its own comment.
/// </summary>
public class BlockLineStopTests : BaseVBTestFixture
{
    // docs/vb6-fidelity-oracle/a-breakpoint-on-a-procedures-end-line-or-its-header.md, its second and third programs.
    private const string EveryBlock = """
        Option Explicit
        Sub Main() 'L2
            Dim i As Integer, n As Integer, c As New Collection, v As Variant 'L3
            c.Add 1 'L4
            For i = 1 To 2 'L5
                n = n + 1 'L6
            Next i 'L7
            For Each v In c 'L8
                n = n + 10 'L9
            Next v 'L10
            Do While n < 14 'L11
                n = n + 1 'L12
            Loop 'L13
            Do 'L14
                n = n + 1 'L15
            Loop Until n > 14 'L16
            While n < 16 'L17
                n = n + 1 'L18
            Wend 'L19
            If n = 16 Then 'L20
                n = 20 'L21
            ElseIf n = 7 Then 'L22
                n = 8 'L23
            Else 'L24
                n = 9 'L25
            End If 'L26
            If n = 0 Then 'L27
                n = 1 'L28
            ElseIf n = 20 Then 'L29
                n = 30 'L30
            End If 'L31
            If n = 0 Then 'L32
                n = 1 'L33
            Else 'L34
                n = 40 'L35
            End If 'L36
            Select Case n 'L37
                Case 1 'L38
                    n = 2 'L39
                Case 40 'L40
                    n = 50 'L41
                Case Else 'L42
                    n = 3 'L43
            End Select 'L44
            With c 'L45
                n = .Count 'L46
            End With 'L47
            If n = 1 Then n = 60 Else n = 61 'L48
            n = 70 'L49
        End Sub 'L50
        """;

    private const string EveryBlockStops = "2 4 5 6 7 6 7 8 9 10 11 12 13 11 12 13 11 14 15 16 17 18 19 17 20 21 26 27 29 30 31 32 34 35 36 37 38 40 41 44 45 46 47 48 48 49 50";

    // Lines 56 to 61 are left out here: a GoTo into an If from outside it isn't supported yet (#8062).
    private const string OtherWaysThrough = """
        Option Explicit
        Dim m As Integer
        Function G(ByVal k As Integer) As Integer 'L3
            G = k 'L4
        End Function 'L5
        Sub Main() 'L6
            Dim i As Integer, j As Integer, n As Integer, z As Integer, c As New Collection, v As Variant 'L7
            Do 'L8
                n = n + 1 'L9
            Loop Until n = 2 'L10
            Do 'L11
                n = n + 1 'L12
                If n > 3 Then Exit Do 'L13
            Loop 'L14
            If n = 0 Then 'L15
                n = 1 'L16
            End If 'L17
            If n = 0 Then 'L18
                n = 1 'L19
            ElseIf n = 1 Then 'L20
                n = 2 'L21
            End If 'L22
            Select Case n 'L23
                Case 1 'L24
                    n = 2 'L25
                Case 2, 3 'L26
                    n = 4 'L27
            End Select 'L28
            For i = 5 To 1 'L29
                n = 9 'L30
            Next 'L31
            For i = 1 To 3 'L32
                Exit For 'L33
            Next 'L34
            For i = 1 To 2: n = n + 1: Next 'L35
            For i = 1 To 2 'L36
            Next 'L37
            For i = 1 To 2 'L38
                For j = 1 To 1 'L39
                    n = n + 1 'L40
            Next j, i 'L41
            Do Until n > 0 'L42
                n = n + 1 'L43
            Loop 'L44
            If n > 0 Then n = 1: m = 2 'L45
            If n = 0 Then n = 1 'L46
            If n = 0 Then n = 1 Else n = 2: m = 3 'L47
            If n = 0 Then Else 'L48
            With c 'L49
            End With 'L50
            For Each v In c 'L51
                n = 1 'L52
            Next 'L53
            While n < 0 'L54
            Wend 'L55






            On Error Resume Next 'L62
            If 1 \ z = 1 Then 'L63
                n = 7 'L64
            End If 'L65
            For i = 1 To 2 'L66
                If i = 1 Then 'L67
                    n = G(i) 'L68
                End If 'L69
            Next 'L70
            For i = 1 To 2 'L71
                Dim q As Integer 'L72
                n = 2 'L73
            Next 'L74
            For i = 1 To 2 'L75
                Dim r As Integer 'L76
            Next 'L77
            Do While n < 4: n = n + 1: Loop 'L78
            Select Case 1 'L79
                Case 1: n = 2 'L80
            End Select 'L81
            Do While 1 \ z = 1 'L82
                n = 3 'L83
                Exit Do 'L84
            Loop 'L85
            n = 99 'L86
        End Sub 'L87
        """;

    private const string OtherWaysThroughStops =
        "6 8 9 10 9 10 11 12 13 14 12 13 13 15 17 18 20 22 23 24 26 28 29 32 33 35 35 35 35 35 36 37 37 38 39 40 41 41 39 40 41 41 42 45 45 45 46 47 47 47 48 49 50 51 54 62 63 64 65 66 67 68 3 4 5 69 70 67 69 70 71 73 74 73 74 75 77 77 78 78 78 78 78 79 80 80 81 82 83 84 86 87";

    private const string OneLiners = """
        Option Explicit
        Sub Main() 'L2
            Dim a As Integer, b As Integer, i As Integer 'L3
            a = 1: b = 2 'L4
            If a = 1 Then b = 3 'L5
            If a = 1 Then b = 3: a = 2 'L6
            If a = 1 Then b = 3 Else a = 3 'L7
            For i = 1 To 2: b = b + 1: Next 'L8
            Do While b < 7: b = b + 1: Loop 'L9
            Do: b = b + 1: Loop Until b > 8 'L10
            While b < 11: b = b + 1: Wend 'L11
            Select Case a 'L12
                Case 3: b = 9 'L13
            End Select 'L14
            If a = 3 Then GoTo Past 'L15
            a = 4 'L16
        Past: a = 5 'L17
            b = 6 'L18
        End Sub 'L19
        """;

    private const string OneLinersStops = "2 4 4 5 5 6 6 6 7 7 8 8 8 8 8 9 9 9 9 9 10 10 10 11 11 11 11 11 12 13 13 14 15 15 17 18 19";

    private const string EveryProcedure = """
        Option Explicit
        Dim m As Long 'L2
        Function F(ByVal k As Long) As Long 'L3
            F = k 'L4
        End Function 'L5
        Property Get P() As Long 'L6
            P = m 'L7
        End Property 'L8
        Property Let P(ByVal v As Long) 'L9
            m = v 'L10
        End Property 'L11
        Sub Main() 'L12
            Dim c As C1 'L13
            m = F(2) 'L14
            P = 3 'L15
            m = P 'L16
            Set c = New C1 'L17
            c.Go 'L18
            m = c.Twice(2) 'L19
            c.Size = 4 'L20
            m = c.Size 'L21
            Set c.Other = c 'L22
            Early 'L23
            Set c = Nothing 'L24
        End Sub 'L25
        Sub Early() 'L26
            If m > 0 Then Exit Sub 'L27
            m = 1 'L28
        End Sub 'L29
        """;

    private const string EveryProcedureClass = """
        Option Explicit
        Private o As Object, n As Long 'C2
        Private Sub Class_Initialize() 'C3
            n = 1 'C4
        End Sub 'C5
        Public Sub Go() 'C6
            n = 2 'C7
        End Sub 'C8
        Public Function Twice(ByVal k As Long) As Long 'C9
            Twice = 2 * k 'C10
        End Function 'C11
        Public Property Get Size() As Long 'C12
            Size = n 'C13
        End Property 'C14
        Public Property Let Size(ByVal v As Long) 'C15
            n = v 'C16
        End Property 'C17
        Public Property Set Other(ByVal v As Object) 'C18
            Set o = Nothing 'C19
        End Property 'C20
        Private Sub Class_Terminate() 'C21
            n = 0 'C22
        End Sub 'C23
        """;

    private async Task<List<int>> Stops(string program, Action<DebugController> next, int[]? breakpoints = null, int most = 500)
    {
        var lines = program.ReplaceLineEndings("\n").Split('\n');
        var call = lines.Length + 1;
        var (vb, debugger) = NewDebuggable(program + "\nMain\n");
        var stops = new List<int>();
        debugger.SetBreakpoints("Module1", breakpoints ?? [call]);
        debugger.Stopped += stop =>
        {
            if (stop.Line != call)
                stops.Add(int.Parse(lines[stop.Line - 1].Split("'L")[1]));
            if (stops.Count >= most)
                debugger.Stop();
            else
                next(debugger);
        };
        await vb.Execute().Guarded();
        return stops;
    }

    [Theory]
    [InlineData(EveryBlock, EveryBlockStops)]
    [InlineData(OtherWaysThrough, OtherWaysThroughStops)]
    [InlineData(OneLiners, OneLinersStops)]
    public async Task F8_stops_where_VB6s_does(string program, string stops)
    {
        var seen = await Stops(program, debugger => debugger.StepInto());

        string.Join(' ', seen).Should().Be(stops);
    }

    [Fact]
    public async Task A_breakpoint_on_each_of_those_lines_pauses_there()
    {
        var seen = await Stops(EveryBlock, debugger => debugger.Continue(),
            [7, 10, 13, 16, 19, 22, 24, 26, 29, 31, 34, 36, 38, 40, 42, 44, 47]);

        seen.Should().Equal(7, 7, 10, 13, 13, 16, 19, 26, 29, 31, 34, 36, 38, 40, 44, 47);
    }

    // It's on the first statement of its line, and a one-line Do While asks again at its own start.
    [Fact]
    public async Task A_breakpoint_on_a_line_of_several_statements_pauses_once_for_it()
    {
        var seen = await Stops(OneLiners, debugger => debugger.Continue(), [4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17]);

        seen.Should().Equal(4, 5, 6, 7, 8, 9, 9, 9, 10, 11, 11, 11, 13, 15, 17);
    }

    [Theory]
    [InlineData("Dim a\n10 a = 1: a = 2", 2, 1)]
    [InlineData("Dim a\nHere: a = 1: a = 2", 2, 1)]
    [InlineData("Dim a\nSub T()\nDim b: b = 1\nEnd Sub\nT", 3, 1)]
    [InlineData("Dim a\nIf a = 0 Then\na = 1\nElse: a = 2\nEnd If", 4, 0)]
    [InlineData("Dim a\nDo: a = a + 1\nLoop Until a = 3", 2, 1)]
    public async Task A_breakpoint_is_met_once_each_time_its_line_is(string body, int line, int expected)
    {
        var (vb, debugger) = NewDebuggable(body + "\n");
        debugger.SetBreakpoints("Module1", [line]);
        var pauses = 0;
        debugger.Stopped += _ => { pauses++; debugger.Continue(); };

        await vb.Execute().Guarded();

        pauses.Should().Be(expected);
    }

    // A Function, a Property Get and Let, a class's Sub, Function, Get, Let and Set, Class_Initialize and Class_Terminate.
    [Theory]
    [InlineData(null, "L12 L14 L3 L4 L5 L15 L9 L10 L11 L16 L6 L7 L8 L17 C3 C4 C5 L18 C6 C7 C8 L19 C9 C10 C11 L20 C15 C16 C17 L21 C12 C13 C14 "
        + "L22 C18 C19 C20 L23 L26 L27 L27 L24 C21 C22 C23 L25")]
    [InlineData(new[] { 3, 5, 6, 8, 9, 11, 26, 29 }, "L3 L5 L9 L11 L6 L8 L26")]
    public async Task Every_procedures_first_and_last_lines_are_stops(int[]? breakpoints, string stops)
    {
        string[] main = EveryProcedure.ReplaceLineEndings("\n").Split('\n'), type = EveryProcedureClass.ReplaceLineEndings("\n").Split('\n');
        var call = main.Length + 1;
        var (vb, debugger) = NewDebuggable(EveryProcedure + "\nMain\n", "Module1", ("C1", EveryProcedureClass + "\n"));
        debugger.SetBreakpoints("Module1", breakpoints ?? [call]);
        List<string> seen = [];
        debugger.Stopped += stop =>
        {
            if (stop.Module == "C1" || stop.Line != call)
                seen.Add((stop.Module == "C1" ? type : main)[stop.Line - 1].Split(" '")[^1]);
            if (breakpoints is null) debugger.StepInto(); else debugger.Continue();
        };

        await vb.Execute().Guarded();

        string.Join(' ', seen).Should().Be(stops);
    }
}
