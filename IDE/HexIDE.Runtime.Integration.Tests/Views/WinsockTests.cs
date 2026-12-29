using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Net;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A program that connects with a Winsock (#6394). The other side is this test, on 127.0.0.1. What the program prints is VB6's own answer to the same
/// lines (SP6, the oracle's "In-box controls: the Winsock"), unless a row says that HexIDE differs.
/// </summary>
public sealed class WinsockTests : IDisposable
{
    private readonly OtherSide other = new();
    private OptionTabStopTests.Run? run;

    public void Dispose()
    {
        run?.Dispose();
        other.Dispose();
    }

    private const string Form = """
        VERSION 5.00
        Object = "{248DD890-BB45-11CF-9ABC-0080C7E7B78D}#1.0#0"; "MSWINSCK.OCX"
        Begin VB.Form Form1
           Caption         =   "Form1"
           ClientHeight    =   3000
           ClientWidth     =   4000
           Begin MSWinsockLib.Winsock W
              Left            =   120
              Top             =   120
              _ExtentX        =   741
              _ExtentY        =   741
              _Version        =   393216
              RemoteHost      =   "127.0.0.1"
           End
           Begin VB.Label Lbl
              Caption         =   "lbl"
              Height          =   300
              Left            =   120
              TabIndex        =   0
              Top             =   900
              Width           =   900
           End
           Begin MSWinsockLib.Winsock Quiet
              Left            =   720
              Top             =   120
              _ExtentX        =   741
              _ExtentY        =   741
              _Version        =   393216
           End
           Begin MSWinsockLib.Winsock A
              Index           =   3
              Left            =   1320
              Top             =   120
              _ExtentX        =   741
              _ExtentY        =   741
              _Version        =   393216
           End
        End
        Attribute VB_Name = "Form1"
        Attribute VB_PredeclaredId = True
        Private Type Rec
            T As String
            N As Integer
        End Type
        Private WithEvents Heard As Winsock
        Private Const Fixed = "constant"
        Private Mode As String, Got As Long, Wrong As Long, Depth As Integer
        Private Function E() As String
            If Err.Number = 0 Then E = "ok" Else E = "error " & Err.Number & " " & Err.Description
            Err.Clear
        End Function
        Private Sub Gather()
            Dim s As String
            W.GetData s
            If Len(s) = 0 Then Exit Sub
            If Asc(s) <> 65 + Got Mod 23 Or Asc(Right$(s, 1)) <> 65 + (Got + Len(s) - 1) Mod 23 Then Wrong = Wrong + 1
            Got = Got + Len(s)
        End Sub
        Private Sub W_Connect()
            Debug.Print "connect, state " & W.State
            If Mode = "send in connect" Then W.SendData "from Connect"
        End Sub
        Private Sub W_DataArrival(ByVal bytesTotal As Long)
            Dim s As String
            Debug.Print "data " & bytesTotal & ", received " & W.BytesReceived
            Select Case Mode
            Case "fetch": W.GetData s: Debug.Print "  '" & s & "', left " & W.BytesReceived
            Case "inside"
                Depth = Depth + 1: Debug.Print "  depth " & Depth: W.SendData "n"
                Do While W.BytesReceived > 0 And W.BytesReceived < 12: DoEvents: Loop
                W.GetData s: Debug.Print "  '" & s & "', left " & W.BytesReceived: Depth = Depth - 1
            Case "part": W.GetData s, vbString, 2: Debug.Print "  '" & s & "', left " & W.BytesReceived
            Case "gather": Gather
            Case "close": W.Close: Debug.Print "  closed, state " & W.State
            Case "end": End
            Case "unload": Unload Me
            End Select
        End Sub
        Private Sub W_Close()
            Debug.Print "close, state " & W.State & ", received " & W.BytesReceived
            If Mode = "again" Then Mode = "": On Error Resume Next: W.Close: W.Connect: Debug.Print "  again " & E & ", state " & W.State
        End Sub
        Private Sub W_SendProgress(ByVal bytesSent As Long, ByVal bytesRemaining As Long)
            Debug.Print "sent " & bytesSent & ", left " & bytesRemaining
        End Sub
        Private Sub W_SendComplete()
            Debug.Print "all sent"
        End Sub
        Private Sub W_Error(ByVal Number As Integer, Description As String, ByVal Scode As Long, ByVal Source As String, ByVal HelpFile As String, ByVal HelpContext As Long, CancelDisplay As Boolean)
            Debug.Print "error " & Number & " '" & Description & "' " & Hex$(Scode) & " " & Source & " " & HelpContext & " " & CancelDisplay & ", state " & W.State
            If Mode = "box" Then CancelDisplay = False
        End Sub
        Private Sub Heard_Connect()
            Debug.Print "heard connect"
        End Sub
        Private Sub Heard_DataArrival(ByVal bytesTotal As Long)
            Debug.Print "heard " & bytesTotal
        End Sub
        Private Sub A_Connect(Index As Integer)
            Debug.Print "A(" & Index & ") connect"
        End Sub
        Private Sub A_DataArrival(Index As Integer, ByVal bytesTotal As Long)
            Debug.Print "A(" & Index & ") data " & bytesTotal
        End Sub

        """;

    private int next;

    // A program whose Go does what `code` says, and whose Next does what `later` says, one after the other. Each on its own, On Error Resume Next.
    private OptionTabStopTests.Run Start(string code, bool connects = true, string[]? later = null)
    {
        var procedures = string.Concat(new[] { code }.Concat(later ?? []).Select((body, index) => $"""
            Public Sub Go{(index == 0 ? "" : index)}()
                Dim texts(2) As String, numbers(2) As Integer, five As String * 5, four(3) As Byte, rec As Rec
                Dim s As String, b() As Byte, v As Variant, i As Integer, n As Long, d As Double, x As Single, y As Byte, f As Boolean, c As Currency, o As Object
                On Error Resume Next
                {body.Replace("PORT", other.Port.ToString())}
            End Sub

            """));
        run = OptionTabStopTests.Start(Form + procedures);
        run.Errors.Should().BeEmpty("the form opens");
        Connections.AreOn = connects;
        return run;
    }

    private void Next() => run!.Call($"Go{++next}");

    private BasicInterpreter Interpreter => ((VBFormRuntime)run!.Window).Context.Program!.Interpreter;

    private ProgramConnections Connections => Interpreter.BuiltIns.Connections;

    private void Go(string code, string[]? later = null)
    {
        Start(code, later: later);
        run!.Call("Go");
    }

    private async Task Until(Func<bool> ready, string what)
    {
        for (var i = 0; i < 3000 && !ready(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        ready().Should().BeTrue($"{what}, and it has printed: {string.Join(" | ", run!.Printed)}; {string.Join(" | ", run.Errors)}");
    }

    private Task Printed(string line) => Until(() => run!.Printed.Contains(line), $"it prints \"{line}\"");

    [AvaloniaFact]
    public async Task It_connects_while_the_program_is_idle()
    {
        Go("W.RemotePort = PORT: W.Connect: Debug.Print \"state \" & W.State");
        await Printed("connect, state 7");

        run!.Printed.Should().Equal("state 6", "connect, state 7");
        run.Errors.Should().BeEmpty();
        (await other.Accept()).Should().NotBeNull();
        run.Printed.Clear();
        Dispatcher.UIThread.RunJobs();
        Connections.OpenCount.Should().Be(1);
    }

    // It has long arrived. The program hears of it in the next DoEvents: all of it at once.
    [AvaloniaFact]
    public async Task Nothing_happens_while_the_program_works()
    {
        using var flag = new TemporaryFile();
        Start($"""
            W.Connect , PORT
                Do While Dir$("{flag.Path}") = "": Loop
                Debug.Print "worked, state " & W.State & ", received " & W.BytesReceived
                For i = 1 To 200: DoEvents: Next
                Debug.Print "after DoEvents"
            """);
        var talk = Task.Run(async () =>
        {
            using var socket = await other.Accept();
            await socket.SendAsync("hello"u8.ToArray());
            socket.Shutdown(SocketShutdown.Send);
            await Task.Delay(100);
            await File.WriteAllTextAsync(flag.Path, "sent");
            await other.ReadToEnd(socket);
        });
        run!.Call("Go");
        await Printed("close, state 8, received 5");

        run!.Printed[0].Should().Be("worked, state 6, received 0");
        run.Printed.Where(line => line != "after DoEvents").Should().Equal(
            "worked, state 6, received 0", "connect, state 7", "data 5, received 5", "close, state 8, received 5");
        run.Cancel.Cancel();
        await talk;
    }

    // GetData doesn't reach for what the system still has, and BytesReceived doesn't count it.
    [AvaloniaFact]
    public async Task What_no_event_brought_in_cant_be_fetched()
    {
        using var flag = new TemporaryFile();
        Go("W.Connect , PORT", later: [$"""
            Do While Dir$("{flag.Path}") = "": Loop
                Debug.Print W.BytesReceived & " waiting": W.GetData s: Debug.Print s & ", then " & W.BytesReceived: W.GetData s: Debug.Print "'" & s & "'"
            """]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        await socket.SendAsync("AAA"u8.ToArray());
        await Printed("data 3, received 3");
        var more = Task.Run(async () =>
        {
            await socket.SendAsync("BBBBCCCCC"u8.ToArray());
            await Task.Delay(100);
            await File.WriteAllTextAsync(flag.Path, "sent");
        });
        Next();
        await more;
        await Printed("data 9, received 9");
        run!.Printed.Skip(2).Should().Equal("3 waiting", "AAA, then 0", "''", "data 9, received 9");
    }

    [AvaloniaFact]
    public async Task An_event_brings_64_KB_at_most()
    {
        using var flag = new TemporaryFile();
        Go("W.Connect , PORT", later: [$"Do While Dir$(\"{flag.Path}\") = \"\": Loop"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        var sending = Task.Run(async () =>
        {
            socket.Send(new byte[200_000]);
            await Task.Delay(100);
            await File.WriteAllTextAsync(flag.Path, "sent");
        });
        Next();
        await sending;
        await Printed("data 200000, received 200000");
        long[] waiting = [0, .. run!.Printed.Skip(1).Select(line => long.Parse(line.Split(' ', ',')[1]))];
        waiting.Zip(waiting.Skip(1), (before, after) => after - before).Should().OnlyContain(more => more > 0 && more <= 65536);
    }

    // The innermost gets all of it, the outer ones an empty text and no error.
    [AvaloniaFact]
    public async Task An_arrival_during_the_handlers_DoEvents_comes_inside_it()
    {
        Go("Mode = \"inside\": W.Connect , PORT");
        using var socket = await other.Accept();
        // In the handler's loop the program never rests, so this side runs by itself: each piece once the one before is being handled.
        var talk = Task.Run(async () =>
        {
            foreach (var piece in new[] { "AAA", "BBBB", "CCCCC" })
            {
                await socket.SendAsync(Encoding.ASCII.GetBytes(piece));
                await OtherSide.Read(socket, 1);
            }
        });
        await Until(() => run!.Printed.Count(line => line.StartsWith("  '")) == 3, "all three end");
        await talk;
        run!.Printed.Skip(1).Where(line => !line.Contains("sent")).Should().Equal("data 3, received 3", "  depth 1", "data 7, received 7", "  depth 2", "data 12, received 12", "  depth 3",
            "  'AAABBBBCCCCC', left 0", "  '', left 0", "  '', left 0");
    }

    // The system has a part of it by then, which still arrives. VB6's other side got 131072 of 3,000,000.
    [AvaloniaFact]
    public async Task Closing_while_it_sends_loses_the_rest()
    {
        Go("W.Connect , PORT", later: ["W.SendData String$(60000000, \"a\")", "W.Close"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        Next();
        await Until(() => run!.Printed.Count > 1, "some of it goes out");
        await Settle();
        Next();
        (await other.ReadToEnd(socket)).Length.Should().BeInRange(65536, 59_000_000);
        run!.Printed.Should().NotContain("all sent");
    }

    [AvaloniaFact]
    public async Task What_it_sends_arrives_and_the_answer_too()
    {
        Go("Mode = \"fetch\": W.Connect , PORT", later: ["W.SendData \"one\": W.SendData \"two\": Debug.Print \"queued\""]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        Next();
        (await OtherSide.Read(socket, 6)).Should().Be("6F6E6574776F");
        await Printed("all sent");
        await socket.SendAsync("back"u8.ToArray());
        await Printed("  'back', left 0");

        run!.Printed.Should().Equal("connect, state 7", "queued", "sent 6, left 0", "all sent", "data 4, received 4", "  'back', left 0");
    }

    // VB6 sends in DoEvents or while idle, so this is what a program gets that doesn't wait for SendComplete.
    [AvaloniaTheory]
    [InlineData("W.SendData \"goodbye\": W.Close")]
    [InlineData("W.SendData String$(1000000, \"m\"): W.Close")]
    [InlineData("W.SendData \"goodbye\": Unload Me")]
    public async Task What_is_sent_just_before_Close_never_goes_out(string code)
    {
        Go("W.Connect , PORT", later: [code]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        Next();
        (await other.ReadToEnd(socket)).Should().Be("");
    }

    [AvaloniaTheory]
    [InlineData("", "data 3, received 3|data 7, received 7|data 12, received 12")]
    [InlineData("fetch", "data 3, received 3|  'AAA', left 0|data 4, received 4|  'BBBB', left 0|data 5, received 5|  'CCCCC', left 0")]
    [InlineData("part", "data 3, received 3|  'AA', left 1|data 5, received 5|  'AB', left 3|data 8, received 8|  'BB', left 6")]
    [InlineData("close", "data 3, received 3|  closed, state 0")]
    public async Task Each_arrival_tells_of_all_that_waits(string mode, string printed)
    {
        Go($"Mode = \"{mode}\": W.Connect , PORT");
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        var lines = printed.Split('|');
        foreach (var piece in new[] { "AAA", "BBBB", "CCCCC" })
        {
            var before = run!.Printed.Count;
            // It has closed, so the next piece may not go out.
            if (mode == "close" && piece != "AAA")
                break;
            await socket.SendAsync(Encoding.ASCII.GetBytes(piece));
            await Until(() => run.Printed.Count >= before + (mode == "" ? 1 : 2), $"{piece} arrives");
        }
        await Settle();
        run!.Printed.Skip(1).Should().Equal(lines);
    }

    /// <summary>The bytes 1 to 12 wait, and one call fetches from them.</summary>
    [AvaloniaTheory]
    [InlineData("W.GetData b: Debug.Print TypeName(b) & \" \" & LBound(b) & \" to \" & UBound(b) & \": \" & b(0) & \" \" & b(11)", "Byte() 0 to 11: 1 12", 0)]
    [InlineData("W.GetData v: Debug.Print TypeName(v) & \" \" & UBound(v)", "Byte() 11", 0)]
    [InlineData("W.GetData v, vbString: Debug.Print TypeName(v) & \" \" & Len(v)", "String 12", 0)]
    [InlineData("v = \"text\": W.GetData v: Debug.Print TypeName(v) & \" \" & Len(v)", "String 12", 0)]
    [InlineData("v = 5&: W.GetData v: Debug.Print TypeName(v) & \" \" & v", "Long 67305985", 8)]
    [InlineData("W.GetData i: Debug.Print i", "513", 10)]
    [InlineData("W.GetData n: Debug.Print n", "67305985", 8)]
    [InlineData("W.GetData y: Debug.Print y", "1", 11)]
    [InlineData("W.GetData d: Debug.Print d > 0 And d < 1", "True", 4)]
    [InlineData("W.GetData v, vbInteger: Debug.Print TypeName(v) & \" \" & v", "Integer 513", 10)]
    [InlineData("W.GetData v, vbArray + vbByte: Debug.Print TypeName(v) & \" \" & UBound(v)", "Byte() 11", 0)]
    [InlineData("W.GetData v, vbLong, 2: Debug.Print TypeName(v) & \" \" & E", "Long ok", 12)]
    [InlineData("W.GetData s, , 5: Debug.Print Len(s)", "5", 7)]
    [InlineData("W.GetData b, vbArray + vbByte, 4: Debug.Print UBound(b)", "3", 8)]
    [InlineData("s = \"x\": W.GetData s, vbString, 0: Debug.Print \"'\" & s & \"' \" & E", "'' ok", 12)]
    [InlineData("s = \"x\": W.GetData s, vbString, -1: Debug.Print \"'\" & s & \"' \" & E", "'' error 10014 Invalid argument", 12)]
    [InlineData("W.GetData s, vbInteger: Debug.Print TypeName(s) & \" \" & Len(s)", "String 12", 0)]
    [InlineData("W.PeekData s: Debug.Print Len(s)", "12", 12)]
    [InlineData("W.PeekData i: W.PeekData i: Debug.Print i", "513", 12)]
    [InlineData("Set o = W: o.GetData s: Debug.Print Len(s)", "12", 0)]
    [InlineData("Call W.GetData(s): Debug.Print Len(s)", "12", 0)]
    [InlineData("With W: .GetData s: End With: Debug.Print Len(s)", "12", 0)]
    [InlineData("Controls(\"W\").GetData s: Debug.Print Len(s)", "12", 0)]
    [InlineData("v = \"text\": W.GetData v, vbLong: Debug.Print TypeName(v)", "Long", 8)]
    [InlineData("W.GetData v, vbDate: Debug.Print TypeName(v)", "Date", 4)]
    [InlineData("W.GetData v, vbByte: Debug.Print TypeName(v)", "Byte", 11)]
    [InlineData("W.GetData n, vbString: Debug.Print n", "67305985", 8)]
    [InlineData("W.GetData c: Debug.Print c > 0", "True", 4)]
    [InlineData("W.GetData five: Debug.Print Len(five)", "5", 0)]
    [InlineData("W.GetData texts(1): Debug.Print Len(texts(1))", "12", 0)]
    [InlineData("W.GetData rec.T: Debug.Print Len(rec.T)", "12", 0)]
    [InlineData("W.GetData rec.N: Debug.Print rec.N", "513", 10)]
    [InlineData("s = \"unset\": W.GetData (s): Debug.Print s", "unset", 0)]
    [InlineData("i = 5: W.GetData (i): Debug.Print i", "5", 10)]
    [InlineData("W.GetData \"text\": Debug.Print E", "ok", 0)]
    [InlineData("W.GetData Fixed: Debug.Print Fixed & E", "constantok", 0)]
    [InlineData("W.GetData Caption: Debug.Print Caption & E", "Form1ok", 0)]
    [InlineData("W.GetData four: Debug.Print UBound(four) & four(0) & E", "30ok", 0)]
    [InlineData("W.GetData texts: Debug.Print E", "error 40018 Unsupported variant types", 12)]
    [InlineData("W.GetData numbers: Debug.Print E", "error 40018 Unsupported variant types", 12)]
    [InlineData("W.GetData o: Debug.Print E", "error 40018 Unsupported variant types", 12)]
    [InlineData("Set v = Me: W.GetData v: Debug.Print E", "error 40018 Unsupported variant types", 12)]
    [InlineData("v = Null: W.GetData v: Debug.Print E & TypeName(v)", "error 40018 Unsupported variant typesNull", 12)]
    [InlineData("v = texts: W.GetData v: Debug.Print E & TypeName(v)", "error 40018 Unsupported variant typesString()", 12)]
    // Less than the number takes, by what waits or by the length: no error.
    [InlineData("n = 7: W.GetData s, , 10: W.GetData n: Debug.Print n & \" \" & E", "7 ok", 2)]
    [InlineData("n = 7: W.GetData s: W.GetData n: Debug.Print n & \" \" & E", "7 ok", 0)]
    [InlineData("ReDim b(5): W.GetData s: W.GetData b: Debug.Print UBound(b) & \" \" & E", "-1 ok", 0)]
    [InlineData("W.GetData s: W.GetData v: Debug.Print TypeName(v) & \" \" & E", "Byte() ok", 0)]
    [InlineData("W.GetData undeclared: Debug.Print TypeName(undeclared)", "Byte()", 0)]
    public async Task It_fetches_what_the_variable_takes(string code, string printed, int left)
    {
        Go("W.Connect , PORT", later: [code + ": Debug.Print \"left \" & W.BytesReceived"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        await socket.SendAsync(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 });
        await Printed("data 12, received 12");
        run!.Printed.Clear();
        Next();
        run.Errors.Should().BeEmpty();
        run.Printed.Select(line => line.Trim()).Should().Equal(printed, $"left {left}");
    }

    // VB6 keeps the bits. HexIDE's Boolean is True or False, so it refuses them, as Get does with a file's.
    [AvaloniaFact]
    public async Task Bits_that_no_Boolean_here_can_hold_stop_the_program()
    {
        Go("W.Connect , PORT", later: ["W.GetData f: Debug.Print f", "W.GetData f: Debug.Print f"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        await socket.SendAsync(new byte[] { 255, 255, 1, 2 });
        await Printed("data 4, received 4");
        Next();
        run!.Printed.Last().Should().Be("True");
        Next();
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().StartWith("W.GetData: Get of a Boolean stored as 513 ");
    }

    [AvaloniaTheory]
    [InlineData("\"abc\"", "616263")]
    [InlineData("ChrW$(233) & ChrW$(8364) & ChrW$(1488) & ChrW$(0) & \"z\"", "E9803F007A")]
    [InlineData("258", "0201")]
    [InlineData("16909060", "04030201")]
    [InlineData("1.5", "000000000000F83F")]
    [InlineData("True", "FFFF")]
    [InlineData("CByte(7)", "07")]
    [InlineData("CCur(2)", "204E000000000000")]
    [InlineData("b", "0100FF")]
    [InlineData("CSng(1.5)", "0000C03F")]
    [InlineData("#1/2/2000#", "00000000E0D5E140")]
    [InlineData("CVErr(5)", "05000A80")]
    [InlineData("five", "6162202020")]
    [InlineData("v", "4142")]
    [InlineData("texts(1)", "656C")]
    [InlineData("Lbl", "6C626C")]
    [InlineData("o", "6C626C")]
    public async Task It_sends_a_values_own_bytes(string value, string sent)
    {
        Go("W.Connect , PORT", later: [$"ReDim b(1): b(0) = 65: b(1) = 66: v = b: ReDim b(2): b(0) = 1: b(1) = 0: b(2) = 255: five = \"ab\": texts(1) = \"el\": Set o = Lbl: W.SendData {value}: Debug.Print E"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        Next();
        await Printed("all sent");
        (await OtherSide.Read(socket, sent.Length / 2)).Should().Be(sent);
        run!.Printed.Should().Contain("ok");
    }

    [AvaloniaTheory]
    [InlineData("\"\"", "ok")]
    [InlineData("Null", "ok")]
    [InlineData("Nothing", "ok")]
    [InlineData("New Collection", "ok")]
    [InlineData("b", "ok")]
    [InlineData("Empty", "error 40018 Unsupported variant types")]
    [InlineData("v", "error 40018 Unsupported variant types")]
    [InlineData("numbers", "error 40018 Unsupported variant types")]
    [InlineData("CDec(5)", "error 40018 Unsupported variant types")]
    [InlineData("Array(\"p\", \"q\")", "error 40018 Unsupported variant types")]
    public async Task These_send_nothing(string value, string answer)
    {
        Go("W.Connect , PORT", later: [$"Set v = Lbl: W.SendData {value}: Debug.Print E", "W.Close"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        Next();
        await Settle();
        run!.Printed.Skip(1).Should().Equal(answer);
        Next();
        (await other.ReadToEnd(socket)).Should().Be("");
    }

    // What wasn't fetched by then is gone, though BytesReceived still counts it. That's VB6's rule, and its programs know it.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_other_side_closes_or_resets(bool reset)
    {
        Go("W.Connect , PORT", later: ["s = \"kept\": W.GetData s: Debug.Print E & \", \" & s: W.PeekData s: Debug.Print E: W.SendData \"x\": Debug.Print E: W.Connect: Debug.Print E & \", state \" & W.State: W.Close: Debug.Print E & \", state \" & W.State"]);
        var socket = await other.Accept();
        await Printed("connect, state 7");
        await socket.SendAsync("last words"u8.ToArray());
        await Printed("data 10, received 10");
        if (reset)
            socket.LingerState = new LingerOption(true, 0);
        socket.Close();
        await Printed("close, state 8, received 10");
        run!.Printed.Clear();
        Next();
        const string badState = "error 40006 Wrong protocol or connection state for the requested transaction or request";
        run.Printed.Should().Equal($"{badState}, kept", badState, badState, "error 40020 Invalid operation at current state, state 8", "ok, state 0");
    }

    [AvaloniaTheory]
    [InlineData("W.Close: Debug.Print E", "ok")]
    [InlineData("W.SendData \"x\": Debug.Print E", "error 40006 Wrong protocol or connection state for the requested transaction or request")]
    [InlineData("W.GetData s: Debug.Print E", "error 40006 Wrong protocol or connection state for the requested transaction or request")]
    [InlineData("W.Connect , 0: Debug.Print E & \", state \" & W.State", "error 10049 Address is not available from the local machine, state 1")]
    [InlineData("W.RemotePort = 80: W.RemotePort = 70000: Debug.Print E & \", \" & W.RemotePort", "error 40014 The argument passed to a function was not in the correct format or in the specified range, 80")]
    [InlineData("W.RemotePort = -1: Debug.Print E", "error 40014 The argument passed to a function was not in the correct format or in the specified range")]
    [InlineData("W.LocalPort = 5: W.LocalPort = 70000: Debug.Print E & \", \" & W.LocalPort", "error 380 Invalid property value, 5")]
    [InlineData("W.Protocol = 2: Debug.Print E & \", \" & W.Protocol", "error 380 Invalid property value, 0")]
    [InlineData("Debug.Print W.RemoteHost & \" \" & W & \" \" & W.SocketHandle & \" '\" & W.RemoteHostIP & \"' \" & W.BytesReceived", "127.0.0.1 127.0.0.1 -1 '' 0")]
    [InlineData("W = \"example\": Debug.Print E & \", \" & W.RemoteHost", "ok, example")]
    [InlineData("Debug.Print TypeName(W.State) & \" \" & TypeName(W.RemotePort) & \" \" & TypeName(W.BytesReceived) & \" \" & TypeName(W.Protocol)", "Integer Long Long Long")]
    [InlineData("W.RemoteHost = 5: W.RemotePort = \"81\": Debug.Print W.RemoteHost & \" \" & W.RemotePort: W.RemotePort = 1.5: Debug.Print W.RemotePort", "5 81|2")]
    [InlineData("W.RemotePort = \"abc\": Debug.Print E", "error 13 Type mismatch")]
    [InlineData("W.RemoteHost = Null: Debug.Print E", "error 94 Invalid use of Null")]
    [InlineData("W.SendData 5: Debug.Print Err.Source: W.LocalPort = -1: Debug.Print Err.Source: W.Protocol = 2: Debug.Print Err.Source", "Winsock|Winsock|P")]
    [InlineData("W.Connect , \"abc\": Debug.Print E & \", state \" & W.State", "error 40018 Unsupported variant types, state 0")]
    [InlineData("W.Connect , 70000: Debug.Print E & \", state \" & W.State", "error 40014 The argument passed to a function was not in the correct format or in the specified range, state 0")]
    [InlineData("W.LocalPort = PORT: W.Connect , PORT: Debug.Print E & \", state \" & W.State", "error 10048 Address in use, state 0")]
    [InlineData("Load A(4): A(3).RemoteHost = \"first\": Load A(5): Debug.Print \"'\" & A(4).RemoteHost & \"' '\" & A(5).RemoteHost & \"'\"", "'' 'first'")]
    public void Without_a_connection(string code, string printed)
    {
        Go(code);
        run!.Errors.Should().BeEmpty();
        run.Printed.Select(line => line.Trim()).Should().Equal(printed.Split('|'));
        Connections.OpenCount.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task What_a_connection_fixes_cant_be_changed()
    {
        Go("W.Connect , PORT", later: ["For i = 1 To 5: Err.Clear: Select Case i\n Case 1: W.RemoteHost = \"other\"\n Case 2: W.RemotePort = 5\n Case 3: W.LocalPort = 5\n Case 4: W.Protocol = 1\n Case 5: W.Connect\n End Select\n Debug.Print Err.Number: Next: Err.Clear"
            + ": Debug.Print W.RemoteHost & \" \" & W.RemoteHostIP & \" \" & (W.RemotePort = PORT) & \" \" & (W.LocalPort > 0) & \" \" & (W.SocketHandle <> -1)"
            + ": W.Close: Debug.Print W.RemoteHost & \" \" & W.RemoteHostIP & \" \" & (W.RemotePort = PORT) & \" \" & W.LocalPort & \" \" & W.SocketHandle"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        run!.Printed.Clear();
        Next();
        run.Printed.Select(line => line.Trim()).Should().Equal("40020", "40020", "40020", "40020", "40020", "127.0.0.1 127.0.0.1 True True True", "127.0.0.1 127.0.0.1 True 0 -1");
    }

    // On a computer without a network, or with HEXIDE_NO_CONNECTIONS set. No socket is made and no name is looked up.
    [AvaloniaTheory]
    [InlineData("127.0.0.1")]
    [InlineData("example.invalid")]
    public async Task With_connections_off_the_program_hears_that_there_is_no_network(string host)
    {
        Start($"W.Connect \"{host}\", PORT: Debug.Print \"going on\"", connects: false, later: ["W.Connect: Debug.Print E: W.Close: Debug.Print CStr(W.State)"]);
        Connections.FindHost = (_, _) => throw new InvalidOperationException("a name was looked up");
        run!.Call("Go");
        await Settle();
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("HEXIDE_NO_CONNECTIONS is set, so this program gets no connection.", "going on", "error 10051 'The network cannot be reached from this host at this time' 800A2743 MSWINSCK.OCX 0 True, state 9");
        run.Printed.Clear();
        Next();
        run.Printed.Should().Equal("error 40020 Invalid operation at current state", "0");
        other.Pending.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Nobody_listens()
    {
        var port = other.Port;
        other.Dispose();
        Start($"W.Connect , {port}", later: ["W.Connect: Debug.Print E & \", has a socket \" & (W.SocketHandle <> -1): W.Close: Debug.Print \"state \" & W.State & \", has a socket \" & (W.SocketHandle <> -1)"]).Call("Go");
        await Until(() => run!.Printed.Count > 0, "the Error event comes");
        run!.Printed.Should().Equal("error 10061 'Connection is forcefully rejected' 800A274D MSWINSCK.OCX 0 True, state 9");
        Next();
        run.Printed.Skip(1).Should().Equal("error 40020 Invalid operation at current state, has a socket True", "state 0, has a socket False");
        Connections.OpenCount.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task A_name_is_looked_up_and_State_says_so()
    {
        var found = new TaskCompletionSource<IPAddress[]>();
        Start("W.Connect \"some.name\", PORT: Debug.Print \"state \" & W.State", later: ["Debug.Print W.RemoteHost & \" \" & W.RemoteHostIP"]);
        Connections.FindHost = (name, _) => name == "some.name" ? found.Task : throw new InvalidOperationException(name);
        run!.Call("Go");
        run.Printed.Should().Equal("state 4");
        found.SetResult([IPAddress.Loopback]);
        await Printed("connect, state 7");
        Next();
        run.Printed.Last().Should().Be("some.name 127.0.0.1");
    }

    /// <summary>What is an address and what is a name that has to be looked up. State tells: 6 or 4.</summary>
    [AvaloniaTheory]
    [InlineData("127.1", 6, "connect, state 7")]
    [InlineData("", 4, "connect, state 7")]
    [InlineData("LOCALHOST", 4, "connect, state 7")]
    [InlineData("127.0.0.1 ", 6, "connect, state 7")]
    [InlineData(" 127.0.0.1", 4, "error 11001 'Authoritative answer: Host not found' 800A2AF9 MSWINSCK.OCX 0 True, state 9")]
    [InlineData("http://127.0.0.1", 4, "error 11001 'Authoritative answer: Host not found' 800A2AF9 MSWINSCK.OCX 0 True, state 9")]
    [InlineData("::1", 4, "error 11001 'Authoritative answer: Host not found' 800A2AF9 MSWINSCK.OCX 0 True, state 9")]
    public async Task How_an_address_may_be_written(string host, int state, string then)
    {
        Start($"W.Connect \"{host}\", PORT: Debug.Print \"state \" & W.State", later: ["Debug.Print W.RemoteHostIP"]);
        // Nobody is asked about a name that can't be one.
        Connections.FindHost = (name, _) => name == "LOCALHOST" ? Task.FromResult(new[] { IPAddress.Loopback }) : throw new InvalidOperationException(name);
        run!.Call("Go");
        await Printed(then);
        run!.Printed.Should().Equal($"state {state}", then);
        Next();
        run.Printed.Last().Should().Be(then.StartsWith("connect") ? "127.0.0.1" : "");
    }

    [AvaloniaFact]
    public async Task It_connects_again_in_its_Close_event()
    {
        Go("Mode = \"again\": W.Connect , PORT");
        var socket = await other.Accept();
        await Printed("connect, state 7");
        socket.Dispose();
        using var second = await other.Accept();
        await Until(() => run!.Printed.Count(line => line == "connect, state 7") == 2, "it connects again");
        run!.Printed.Should().Equal("connect, state 7", "close, state 8, received 0", "  again ok, state 6", "connect, state 7");
        Connections.OpenCount.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task What_Connect_sends_goes_out()
    {
        Go("Mode = \"send in connect\": W.Connect , PORT");
        using var socket = await other.Accept();
        await Printed("all sent");
        (await OtherSide.Read(socket, 12)).Should().Be(Convert.ToHexString("from Connect"u8));
        run!.Printed.Should().Equal("connect, state 7", "sent 12, left 0", "all sent");
    }

    [AvaloniaFact]
    public async Task A_name_nobody_knows()
    {
        Start("W.Connect \"no.such.name\", PORT");
        Connections.FindHost = (_, _) => Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound));
        run!.Call("Go");
        await Until(() => run.Printed.Count > 0, "the Error event comes");
        run.Printed.Should().Equal("error 11001 'Authoritative answer: Host not found' 800A2AF9 MSWINSCK.OCX 0 True, state 9");
    }

    // HexIDE's own limit: VB6 showed none. The other side has to wait, and nothing is lost.
    [AvaloniaFact]
    public async Task What_isnt_fetched_has_a_limit_and_nothing_is_lost()
    {
        Start("W.Connect , PORT", later: ["Mode = \"gather\": Gather", "Debug.Print Got & \" \" & Wrong"]);
        Connections.Limit = 100_000;
        run!.Call("Go");
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        var bytes = Enumerable.Range(0, 60_000_000).Select(i => (byte)(65 + i % 23)).ToArray();
        // Piece by piece: Windows takes a single send whole, whatever its size.
        var sending = Task.Run(() =>
        {
            for (var at = 0; at < bytes.Length; at += 65536)
                socket.Send(bytes.AsSpan(at, Math.Min(65536, bytes.Length - at)));
        });
        await Until(() => run.Printed.Any(line => line.StartsWith("W has ")), "it says that it's full");
        await Settle();
        sending.IsCompleted.Should().BeFalse("the other side has to wait");
        run.Printed.Count(line => line.StartsWith("W has ")).Should().Be(1);
        var arrivals = run.Printed.Count(line => line.StartsWith("data "));
        await Settle();
        run.Printed.Count(line => line.StartsWith("data ")).Should().Be(arrivals, "nothing more is read");

        Next();
        await sending;
        socket.Shutdown(SocketShutdown.Send);
        await Until(() => run.Printed.Any(line => line.StartsWith("close, ")), "all of it has come");
        Next();
        run.Printed.Last().Should().Be("60000000 0");
        run.Printed.Count(line => line.StartsWith("W has ")).Should().Be(1, "once for each connection");
    }

    [AvaloniaTheory]
    [InlineData("End")]
    [InlineData("Unload Me")]
    [InlineData("Dim nothingThere As Object: On Error GoTo 0: nothingThere.Stop")]
    [InlineData("On Error GoTo 0: W.Listen", true)]
    [InlineData("stop")]
    [InlineData("the user closes the form")]
    public async Task However_the_program_ends_its_connections_end_too(string way, bool stops = false)
    {
        Go("W.Connect , PORT", later: way.Contains(' ') && way.StartsWith("the") || way == "stop" ? null : [way]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        var connections = Connections;
        if (way == "stop")
            run!.Cancel.Cancel();
        else if (way == "the user closes the form")
        {
            // What its close box does.
            ((VBFormRuntime)run!.Window).Context.UnloadFromCloseBox();
            await Settle();
        }
        else
            Next();
        // An error leaves the program standing until somebody ends it, as in VB6's IDE.
        if (way.Contains("nothingThere") || stops)
        {
            run!.Errors.Should().ContainSingle();
            run.Cancel.Cancel();
        }
        connections.OpenCount.Should().Be(0);
        (await other.ReadToEnd(socket)).Should().Be("");
        connections.Invoking(all => all.Begin(0)).Should().Throw<SocketException>("the run is over");
    }

    // The handler that ends it is the arrival's own. So few bytes that all have come by then: if the other side is still sending as this one closes,
    // every system cuts it off.
    [AvaloniaTheory]
    [InlineData("end")]
    [InlineData("unload")]
    public async Task It_ends_in_the_middle_of_an_arrival(string mode)
    {
        Go($"Mode = \"{mode}\": W.Connect , PORT");
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        var connections = Connections;
        await socket.SendAsync(new byte[10_000]);
        await Until(() => connections.OpenCount == 0, "it ends");
        await Settle();
        run!.Printed.Skip(1).Should().ContainSingle().Which.Should().StartWith("data ");
        run.Errors.Should().BeEmpty();
        (await other.ReadToEnd(socket)).Should().Be("");
    }

    [AvaloniaTheory]
    [InlineData("W.Close")]
    [InlineData("Close")]
    [InlineData("Reset")]
    public async Task The_statements_that_close_files_leave_a_connection_open(string statement)
    {
        Go("W.Connect , PORT", later: [statement + ": Debug.Print \"state \" & W.State"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        Next();
        run!.Printed.Last().Should().Be(statement == "W.Close" ? "state 0" : "state 7");
        Connections.OpenCount.Should().Be(statement == "W.Close" ? 0 : 1);
    }

    // The system can't be stopped while it looks up a name on Linux and macOS. The run doesn't wait for it, and nothing connects afterwards.
    [AvaloniaFact]
    public async Task The_run_ends_while_a_name_is_looked_up()
    {
        var hangs = new TaskCompletionSource<IPAddress[]>();
        Start("W.Connect \"some.name\", PORT");
        Connections.FindHost = (_, _) => hangs.Task;
        run!.Call("Go");
        var connections = Connections;
        run.Cancel.Cancel();
        connections.OpenCount.Should().Be(0);
        hangs.SetResult([IPAddress.Loopback]);
        await Settle();
        other.Pending.Should().BeFalse();
        run.Printed.Should().BeEmpty();
    }

    // Loading a form, looking at it and reading what it says ask nobody.
    [AvaloniaFact]
    public void Only_Connect_connects()
    {
        Start("""
            Debug.Print W.RemoteHost & W.RemotePort & W.LocalPort & W.State & W.Protocol & W.BytesReceived & W.SocketHandle & W.RemoteHostIP
                n = Len(W.LocalIP) + Len(W.LocalHostName): Debug.Print n > 8: W.RemoteHost = "example.invalid": W.RemotePort = 80: W.Close
            """);
        Connections.FindHost = (_, _) => throw new InvalidOperationException("a name was looked up");
        run!.Call("Go");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("127.0.0.100000-1", "True");
        Connections.Asked.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData("W.Listen", "W.Listen: a program can connect to another computer, but it can't wait for others to connect yet (#6394).")]
    [InlineData("W.Bind 5000", "W.Bind: a program can connect to another computer, but it can't wait for others to connect yet (#6394).")]
    [InlineData("W.Accept 5", "W.Accept: a program can connect to another computer, but it can't wait for others to connect yet (#6394).")]
    [InlineData("W.Protocol = sckUDPProtocol: W.SendData \"x\"", "W.SendData: a program can't use UDP yet, only TCP (#6394).")]
    [InlineData("W.Protocol = sckUDPProtocol: W.Connect", "W.Connect: a program can't use UDP yet, only TCP (#6394).")]
    [InlineData("W.Protocol = sckUDPProtocol: W.GetData s", "W.GetData: a program can't use UDP yet, only TCP (#6394).")]
    [InlineData("W.Protocol = sckUDPProtocol: W.Bind 5000", "W.Bind: a program can connect to another computer, but it can't wait for others to connect yet (#6394).")]
    public void Waiting_for_others_and_UDP_stop_the_program(string code, string message)
    {
        Go(code + ": Debug.Print \"went on\"");
        run!.Printed.Should().BeEmpty();
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Be(message);
        Connections.Asked.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task An_element_of_a_control_array_says_which_it_is()
    {
        Go("Load A(4): A(4).Connect \"127.0.0.1\", PORT", later: ["Unload A(4)"]);
        using var socket = await other.Accept();
        await Printed("A(4) connect");
        await socket.SendAsync(new byte[7]);
        await Printed("A(4) data 7");
        Next();
        (await other.ReadToEnd(socket)).Should().Be("");
    }

    // Polling, as programs without a DataArrival do.
    [AvaloniaFact]
    public async Task A_control_without_handlers_receives_in_DoEvents()
    {
        Start("""
            Quiet.Connect "127.0.0.1", PORT
                Do While Quiet.State <> sckConnected: DoEvents: Loop
                Quiet.SendData "ready"
                Do While Quiet.BytesReceived < 5: DoEvents: Loop
                Quiet.GetData s: Debug.Print s: Quiet.SendData "got it"
                Do While Quiet.State = sckConnected: DoEvents: Loop
                Debug.Print CStr(Quiet.State)
            """);
        var talk = Task.Run(async () =>
        {
            using var socket = await other.Accept();
            await OtherSide.Read(socket, 5);
            await socket.SendAsync("hello"u8.ToArray());
            await OtherSide.Read(socket, 6);
        });
        run!.Call("Go");
        await Printed("8");
        run!.Printed.Should().Equal("hello", "8");
        await talk;
    }

    [AvaloniaFact]
    public async Task A_slow_other_side_hears_all_of_it_in_order()
    {
        Go("W.Connect , PORT", later: ["W.SendData String$(8000000, \"a\"): W.SendData \"second\": W.SendData \"third\": Debug.Print \"state \" & W.State"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        Next();
        await Until(() => run!.Printed.Any(line => line.StartsWith("sent ")), "some of it goes out");
        run!.Printed.Should().NotContain("all sent");
        var read = await Task.Run(() => OtherSide.Read(socket, 8_000_011));
        read.Should().EndWith(Convert.ToHexString("aasecondthird"u8));
        await Printed("all sent");
        run.Printed.Count(line => line == "all sent").Should().Be(1);
        run.Printed.Last(line => line.StartsWith("sent ")).Should().EndWith(", left 0");
        run.Printed.Where(line => line.StartsWith("sent ")).Sum(line => int.Parse(line.Split(' ', ',')[1])).Should().Be(8_000_011);
    }

    [AvaloniaFact]
    public async Task LocalPort_is_the_port_it_goes_out_from()
    {
        int free;
        using (var probe = new OtherSide())
            free = probe.Port;
        Go($"W.LocalPort = {free}: W.Connect , PORT");
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        ((IPEndPoint)socket.RemoteEndPoint!).Port.Should().Be(free);
    }

    [AvaloniaFact]
    public async Task CallByName_connects_and_sends_and_refuses_to_fetch()
    {
        Go("CallByName W, \"Connect\", vbMethod, \"127.0.0.1\", PORT", later: ["CallByName W, \"SendData\", vbMethod, \"by name\"", "CallByName W, \"GetData\", vbMethod, s"]);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        await socket.SendAsync("answer"u8.ToArray());
        await Printed("data 6, received 6");
        Next();
        (await OtherSide.Read(socket, 7)).Should().Be(Convert.ToHexString("by name"u8));
        Next();
        run!.Errors.Should().ContainSingle().Which.Message.Should().Be("W.GetData: through CallByName it isn't known what it's to write into (#6394).");
    }

    [AvaloniaFact]
    public void A_named_argument_isnt_taken_for_a_text()
    {
        Go("W.SendData data:=5");
        run!.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("data:=");
    }

    [AvaloniaFact]
    public async Task A_WithEvents_variable_hears_it_too()
    {
        Go("Set Heard = W: Debug.Print E: Heard.Connect \"127.0.0.1\", PORT: Debug.Print E");
        run!.Printed.Take(2).Should().Equal("ok", "ok");
        run.Printed.RemoveRange(0, 2);
        using var socket = await other.Accept();
        await Printed("connect, state 7");
        await socket.SendAsync(new byte[7]);
        await Until(() => run!.Printed.Count >= 4, "both hear of the data");
        run!.Printed.Should().BeEquivalentTo("connect, state 7", "heard connect", "data 7, received 7", "heard 7");
    }

    // Only a handler that sets CancelDisplay to False gets one. Its title is VB6's without the path.
    [AvaloniaTheory]
    [InlineData("box", true)]
    [InlineData("", false)]
    public async Task An_Error_shows_a_box_if_the_handler_wants_it(string mode, bool shows)
    {
        var port = other.Port;
        other.Dispose();
        var boxes = new List<Window>();
        using var watch = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => { if (window.Content is MessageBox) boxes.Add(window); });
        Go($"Mode = \"{mode}\": W.Connect , {port}");
        await Until(() => run!.Printed.Count > 0, "the Error event comes");
        await Settle();
        boxes.Should().HaveCount(shows ? 1 : 0);
        foreach (var box in boxes)
        {
            ((MessageBox)box.Content!).Text.Should().Be("Connection is forcefully rejected");
            box.Title.Should().Be("MSWINSCK.OCX");
            box.Close();
        }
        await Settle();
    }

    // What VB6's IDE saves. A form with a UDP Winsock opens too, and stops where it uses it.
    [AvaloniaFact]
    public void It_begins_with_what_the_forms_file_says()
    {
        run = OptionTabStopTests.Start(Form.Replace("""
                  RemoteHost      =   "127.0.0.1"
            """, """
                  Protocol        =   1
                  RemoteHost      =   "saved.example"
                  RemotePort      =   81
                  LocalPort       =   82
            """) + "Public Sub Go()\nDebug.Print W.Protocol & W.RemoteHost & W.RemotePort & W.LocalPort & W.State\nW.Protocol = 0\nDebug.Print W.Protocol\nEnd Sub\n");
        run.Call("Go");
        run.Errors.Should().BeEmpty();
        run.Printed.Select(line => line.Trim()).Should().Equal("1saved.example81820", "0");
        Connections.Asked.Should().Be(0);
    }

    // What Locals and a watch show is read from the control, and nobody is asked.
    [AvaloniaFact]
    public void The_debugger_reads_it_without_a_connection()
    {
        Start("");
        Connections.FindHost = (_, _) => throw new InvalidOperationException("a name was looked up");
        var winsock = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(run!.Window).OfType<HexIDE.Runtime.BuiltinControls.VBWinsock>().First();
        var rows = HexIDE.Runtime.Debugging.DebugInspector.NodeFor("W", new Vb6Value(winsock), Interpreter.ExecutionContext).Expand();
        rows.Should().NotBeNull();
        foreach (var member in new[] { "RemoteHost", "RemotePort", "RemoteHostIP", "LocalHostName", "LocalIP", "LocalPort", "Protocol", "State", "SocketHandle", "BytesReceived" })
            winsock.TryRead(member, out _).Should().BeTrue();
        Connections.Asked.Should().Be(0);
    }

    // A login window: it's shown vbModal, asks the server, and closes itself once the server has answered.
    [AvaloniaFact]
    public async Task A_modal_form_hears_the_other_side()
    {
        var project = new HexIDE.Runtime.ProjectElements.ProjectDefinition(HexIDE.Runtime.ProjectElements.VBProjectType.EXE, "Chat");
        void Add(string text) => project.AddForm(new HexIDE.Runtime.Serialization.FormDeserializer().Deserialize(project, text.ReplaceLineEndings("\r\n"), new Sink())!);
        Add("""
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "before"
               ClientHeight = 3000
               ClientWidth = 4000
            End
            Attribute VB_Name = "Form1"
            Public Heard As String
            Public Sub Go()
                Login.Show vbModal
                Caption = "after Show, " & Heard
            End Sub
            """);
        Add($"""
            VERSION 5.00
            Object = "{"{248DD890-BB45-11CF-9ABC-0080C7E7B78D}"}#1.0#0"; "MSWINSCK.OCX"
            Begin VB.Form Login
               Caption = "Login"
               ClientHeight = 3000
               ClientWidth = 4000
               Begin MSWinsockLib.Winsock W
                  Left = 120
                  Top = 120
               End
            End
            Attribute VB_Name = "Login"
            Private Sub Form_Load()
                W.Connect "127.0.0.1", {other.Port}
            End Sub
            Private Sub W_Connect()
                W.SendData "jane"
            End Sub
            Private Sub W_DataArrival(ByVal bytesTotal As Long)
                Dim s As String
                W.GetData s
                Form1.Heard = s
                Unload Me
            End Sub
            """);
        using var cancel = new CancellationTokenSource();
        var running = HexIDE.Runtime.VBLoader.RunForm(project.Forms[0], cancel.Token, out var window);
        await Settle();
        var connections = window.Context.Program!.Interpreter.BuiltIns.Connections;
        connections.AreOn = true;

        window.ExecuteSub("Go");
        using var socket = await other.Accept();
        var name = new byte[4];
        var asked = socket.ReceiveAsync(name);
        for (var i = 0; i < 3000 && !asked.IsCompleted; i++)
            await Settle();
        System.Text.Encoding.ASCII.GetString(name).Should().Be("jane");
        window.Title.Should().Be("before", "the login window is still up");
        await socket.SendAsync("welcome"u8.ToArray());
        for (var i = 0; i < 3000 && window.Title == "before"; i++)
            await Settle();

        window.Title.Should().Be("after Show, welcome");
        connections.OpenCount.Should().Be(0, "its form is gone");
        cancel.Cancel();
        await running.ContinueWith(_ => { }, TaskScheduler.Default);
    }

    // The disk is full, or the share is gone: the last of what the program printed can't be written. It has ended all the same.
    [AvaloniaTheory]
    [InlineData("Stop")]
    [InlineData("End")]
    public async Task A_file_that_cant_be_closed_holds_nothing_else_open(string by)
    {
        var project = new HexIDE.Runtime.ProjectElements.ProjectDefinition(HexIDE.Runtime.ProjectElements.VBProjectType.EXE, "P");
        project.AddForm(new HexIDE.Runtime.Serialization.FormDeserializer().Deserialize(project,
            (Form + $"Public Sub Go()\nW.Connect , {other.Port}\nEnd Sub\nPublic Sub Leave()\nEnd\nEnd Sub\n").ReplaceLineEndings("\r\n"), new Sink())!);
        using var cancel = new CancellationTokenSource();
        var running = HexIDE.Runtime.VBLoader.RunForm(project.Forms[0], cancel.Token, out var window);
        await Settle();
        var builtIns = window.Context.Program!.Interpreter.BuiltIns;
        builtIns.Connections.AreOn = true;
        window.ExecuteSub("Go");
        using var socket = await other.Accept();
        for (var i = 0; i < 5; i++)
            await Settle();
        builtIns.Connections.OpenCount.Should().Be(1);
        var (full, second) = (new Written(fails: true), new Written(fails: false));
        builtIns.Files.Hold(1, new("full.txt", VbFileMode.Output, false) { Output = full });
        builtIns.Files.Hold(2, new("second.txt", VbFileMode.Output, false) { Output = second });

        if (by == "End")
            window.ExecuteSub("Leave");
        else
            cancel.Invoking(run => run.Cancel()).Should().Throw<AggregateException>().WithInnerException<IOException>();
        await Settle();

        builtIns.Connections.OpenCount.Should().Be(0);
        (await other.ReadToEnd(socket)).Should().Be("");
        second.IsClosed.Should().BeTrue("one file's failure isn't the next one's");
        if (by == "End")
            cancel.Cancel();   // as the host does: nothing is left that could fail a second time
        await Settle();
        running.IsCompleted.Should().BeTrue();
    }

    private sealed class Written(bool fails) : MemoryStream
    {
        public bool IsClosed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsClosed = true;
            base.Dispose(disposing);
            if (fails)
                throw new IOException("There is not enough space on the disk.");
        }
    }

    // The card with a way out, which isn't the first where a virtual machine's switch or a VPN is one.
    [AvaloniaFact]
    public void LocalIP_is_a_card_with_a_way_out_where_there_is_one()
    {
        var ways = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(card => card.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up).Select(card => card.GetIPProperties()).Where(HexIDE.Runtime.BuiltinControls.VBWinsock.HasGateway)
            .SelectMany(card => card.UnicastAddresses).Where(each => each.Address.AddressFamily == AddressFamily.InterNetwork).Select(each => each.Address.ToString()).ToList();
        Start("Debug.Print W.LocalIP").Call("Go");
        var said = run!.Printed.Single().Trim();
        IPAddress.TryParse(said, out _).Should().BeTrue();
        if (ways.Count > 0)
            ways.Should().Contain(said);
    }

    // VB6 writes no such file.
    [AvaloniaTheory]
    [InlineData("RemotePort", "70000")]
    [InlineData("LocalPort", "70000")]
    public void A_port_that_cant_be_in_the_forms_file_is_an_error_at_Connect(string property, string value)
    {
        run = OptionTabStopTests.Start(Form.ReplaceLineEndings("\n").Replace("Winsock W\n", $"Winsock W\n      {property} = {value}\n")
            + $"Public Sub Go()\nOn Error Resume Next\nW.Connect \"127.0.0.1\"{(property == "LocalPort" ? $", {other.Port}" : "")}\nDebug.Print Err.Number & \" \" & W.State\nEnd Sub\n");
        Connections.AreOn = true;
        run.Call("Go");
        run.Printed.Should().ContainSingle().Which.Trim().Should().Be("40014 0");
    }

    // However the system or the program ends it, the other side sees an end and no reset.
    [AvaloniaTheory]
    [InlineData("the system")]
    [InlineData("End")]
    [InlineData("the process")]
    [InlineData("an error's box")]
    // VB6 has sent it by the time its box is up, and raises neither SendProgress nor SendComplete (measured).
    [InlineData("an error's box, with something sent")]
    public async Task A_made_program_ends_its_connections(string by)
    {
        var project = new HexIDE.Runtime.ProjectElements.ProjectDefinition(HexIDE.Runtime.ProjectElements.VBProjectType.EXE, "Made");
        var code = Form + $"Public Sub Go()\nW.Connect , {other.Port}\nEnd Sub\nPublic Sub Leave()\nEnd\nEnd Sub\nPublic Sub Fail()\nErr.Raise 5\nEnd Sub\nPublic Sub SendAndFail()\nW.SendData \"ORDER\"\nErr.Raise 5\nEnd Sub\n";
        project.AddForm(new HexIDE.Runtime.Serialization.FormDeserializer().Deserialize(project, code.ReplaceLineEndings("\r\n"), new Sink())!);
        project.StartupForm = project.Forms[0];
        VBFormRuntime? window = null;
        using var watch = Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((opened, _) => window = opened);
        using var cancel = new CancellationTokenSource();
        var boxes = 0;
        var runner = new HexIDE.Standalone.StandaloneRun(project, box => { boxes++; box.Close(); return Task.CompletedTask; }, () => { }, key => key);
        var running = runner.Run(cancel.Token);
        await Settle();
        var connections = window!.Context.Program!.Interpreter.BuiltIns.Connections;
        connections.AreOn = true;
        window.ExecuteSub("Go");
        using var socket = await other.Accept();
        for (var i = 0; i < 3000 && connections.OpenCount == 0; i++)
            await Settle();
        await socket.SendAsync("unread"u8.ToArray());
        await Settle();

        if (by == "the system")
            runner.MayEndNow();
        else if (by == "End")
            window.ExecuteSub("Leave");
        else if (by == "an error's box")
            window.ExecuteSub("Fail");
        else if (by == "an error's box, with something sent")
            window.ExecuteSub("SendAndFail");
        if (by is "the system" or "the process")
            runner.Dispose();
        await Settle();

        connections.OpenCount.Should().Be(0);
        boxes.Should().Be(by.StartsWith("an error's box") ? 1 : 0);
        (await other.ReadToEnd(socket)).Should().Be(by.EndsWith("something sent") ? "ORDER" : "");
        cancel.Cancel();
        await Settle();
        runner.Dispose();
        await running;
        window.Close();
    }

    private sealed class Sink : HexIDE.Runtime.Serialization.IDeserializeErrorSink { public void LogError(string _) { } }

    // Lets what's on its way come: the program idle, some turns long.
    private static async Task Settle()
    {
        for (var i = 0; i < 40; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    private sealed class TemporaryFile : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(HexIDE.Tests.Infrastructure.TestRunDirectory.Root, $"winsock-{Guid.NewGuid():N}.txt");

        public void Dispose() => File.Delete(Path);
    }

    /// <summary>The computer the program talks to: this test, on a free port of 127.0.0.1.</summary>
    internal sealed class OtherSide : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource patience = new(TimeSpan.FromSeconds(30));

        public OtherSide() => listener.Start();

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public bool Pending => listener.Pending();

        public Task<Socket> Accept() => Task.Run(async () => await listener.AcceptSocketAsync(patience.Token));

        // Without giving the thread back.
        public Socket AcceptNow() => listener.AcceptSocket();

        public static async Task<string> Read(Socket from, int count)
        {
            var bytes = new byte[count];
            for (var at = 0; at < count;)
                at += await from.ReceiveAsync(bytes.AsMemory(at)) is > 0 and var some ? some : throw new EndOfStreamException($"only {at} bytes came");
            return Convert.ToHexString(bytes);
        }

        // All that comes until the program's side ends, as text.
        public Task<string> ReadToEnd(Socket from) => Task.Run(async () =>
        {
            var all = new MemoryStream();
            var piece = new byte[65536];
            while (await from.ReceiveAsync(piece, patience.Token) is > 0 and var some)
                all.Write(piece, 0, some);
            return Encoding.ASCII.GetString(all.ToArray());
        });

        public void Dispose()
        {
            listener.Stop();
            patience.Cancel();
        }
    }
}
