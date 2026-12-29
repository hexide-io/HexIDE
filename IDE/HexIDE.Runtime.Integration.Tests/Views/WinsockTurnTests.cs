using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Net;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// When a Winsock's events run, what they set off, and what goes out meanwhile (#6394). The other side is this test, on 127.0.0.1.
/// </summary>
public sealed class WinsockTurnTests : IDisposable
{
    private readonly WinsockTests.OtherSide other = new();
    private readonly List<Window> boxes = [];
    private readonly IDisposable watch;
    private OptionTabStopTests.Run? run;

    public WinsockTurnTests() =>
        watch = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => { if (window.Content is MessageBox) boxes.Add(window); });

    public void Dispose()
    {
        foreach (var box in boxes)
            box.Close();
        run?.Dispose();
        watch.Dispose();
        other.Dispose();
    }

    private const string Form = """
        VERSION 5.00
        Object = "{248DD890-BB45-11CF-9ABC-0080C7E7B78D}#1.0#0"; "MSWINSCK.OCX"
        Begin VB.Form Form1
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
           Begin VB.TextBox Text1
              Height          =   300
              Left            =   120
              TabIndex        =   0
              Top             =   900
              Width           =   900
           End
           Begin VB.Timer Clock
              Enabled         =   0   'False
              Interval        =   10
              Left            =   720
              Top             =   120
           End
        End
        Attribute VB_Name = "Form1"
        Attribute VB_PredeclaredId = True
        Option Explicit
        Private WithEvents Heard As Winsock
        Private Filling As Boolean, Mode As String, Pieces As Long, Got As Long
        Private Sub Fill(s As String)
            Filling = True
            Text1.Text = s
            Filling = False
            Debug.Print s & " done"
        End Sub
        Private Sub Clock_Timer()
            Debug.Print "tick"
        End Sub
        Public Property Get Worth() As String
        Attribute Worth.VB_UserMemId = 0
            Dim i As Long
            For i = 1 To 50: Next
            Worth = "worth"
        End Property
        Private Sub Text1_Change()
            Debug.Print Text1.Text & " changes, filling " & Filling
        End Sub
        Private Sub W_Connect()
            Debug.Print "state " & W.State
            Fill "Connect"
            If Mode = "greet" Then W.SendData "HELLO"
        End Sub
        Private Sub W_DataArrival(ByVal bytesTotal As Long)
            Dim s As String, i As Long
            If Mode = "close" Then W.Close: Debug.Print "closed": Exit Sub
            If Mode = "unload" Then Unload Me: Debug.Print "unloaded": Exit Sub
            W.GetData s
            If Mode = "download" Then
                Pieces = Pieces + 1: Got = Got + Len(s)
                For i = 1 To 3000: Next
                Debug.Print "piece " & Pieces
            Else
                Fill "DataArrival"
            End If
        End Sub
        Private Sub W_SendComplete()
            If Mode <> "greet" Then Fill "SendComplete"
        End Sub
        Private Sub W_Close()
            Debug.Print "state " & W.State
            If Mode = "close" Then W.Close: Debug.Print "closed": Exit Sub
            Fill "Close"
        End Sub
        Private Sub Heard_DataArrival(ByVal bytesTotal As Long)
            Dim s As String
            If Mode = "unload" Then Debug.Print "heard it"
            If Mode <> "close" Then Exit Sub
            Debug.Print "heard " & bytesTotal & ", state " & W.State
            On Error Resume Next
            W.GetData s
            Debug.Print "error " & Err.Number
        End Sub
        Private Sub Heard_Close()
            If Mode = "close" Then Debug.Print "heard close, state " & W.State
        End Sub
        Private Sub W_Error(ByVal Number As Integer, Description As String, ByVal Scode As Long, ByVal Source As String, ByVal HelpFile As String, ByVal HelpContext As Long, CancelDisplay As Boolean)
            Fill "Error"
        End Sub

        """;

    // How a time slice of the debugger falls: at every statement, never, or no debugger at all.
    private void Start(string code, long? slice = null, bool debugged = false, Func<Task<bool>>? onError = null)
    {
        run = OptionTabStopTests.Start(Form + $"Public Sub Go()\nDim i As Long\n{code.Replace("PORT", other.Port.ToString())}\nEnd Sub\n",
            debugged ? new DebugController { TimeSliceMs = slice, HaltHost = onError is null ? null : _ => onError() } : null);
        run.Errors.Should().BeEmpty("the form opens");
        ((VBFormRuntime)run.Window).Context.Program!.Interpreter.BuiltIns.Connections.AreOn = true;
    }

    private void Go() => ((VBFormRuntime)run!.Window).ExecuteSub("Go");

    private async Task Until(Func<bool> ready, string what)
    {
        for (var i = 0; i < 3000 && !ready(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        ready().Should().BeTrue($"{what}, and it has printed: {string.Join(" | ", run!.Printed.TakeLast(20))}; {string.Join(" | ", run.Errors)}");
    }

    private Task Printed(string line) => Until(() => run!.Printed.Contains(line), $"it prints \"{line}\"");

    // Measured on VB6: Change runs inside the statement that sets Text (one-handler-at-a-time.md).
    [AvaloniaTheory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(true, -1L)]
    public async Task What_an_event_sets_off_runs_inside_it(bool debugged, long? slice)
    {
        Start("W.Connect , PORT", slice, debugged);
        Go();
        using var socket = await other.Accept();
        await Printed("Connect done");
        await socket.SendAsync("data"u8.ToArray());
        await Printed("DataArrival done");
        ((VBFormRuntime)run!.Window).Context.Program!.Events.IsIdle.Should().BeTrue();
        socket.Shutdown(SocketShutdown.Send);
        await Printed("Close done");
        run.Printed.Where(line => !line.StartsWith("state ")).Should().Equal(
            "Connect changes, filling True", "Connect done",
            "DataArrival changes, filling True", "DataArrival done",
            "Close changes, filling True", "Close done");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task What_SendComplete_sets_off_runs_inside_it_too()
    {
        // More than the system takes at once, so that its last step begins in an idle program.
        Start("If W.State = 0 Then W.Connect , PORT Else W.SendData String$(8000000, \"a\")");
        Go();
        using var socket = await other.Accept();
        await Printed("Connect done");
        run!.Printed.Clear();
        Go();
        var read = Task.Run(() => WinsockTests.OtherSide.Read(socket, 8_000_000));
        await Printed("SendComplete done");
        run.Printed.Should().Equal("SendComplete changes, filling True", "SendComplete done");
        await read;
    }

    [AvaloniaFact]
    public async Task What_Error_sets_off_runs_inside_it_too()
    {
        Start("W.Connect , PORT");
        other.Dispose();
        Go();
        await Printed("Error done");
        run!.Printed.Should().Equal("Error changes, filling True", "Error done");
    }

    // The end is here before the program hears that it's connected.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Connect_comes_first_when_the_other_side_hangs_up_at_once(bool debugged)
    {
        Start("Mode = \"greet\": W.Connect , PORT", debugged: debugged);
        Go();
        // Nothing gives the program's thread back until both have happened.
        using var socket = other.AcceptNow();
        socket.Shutdown(SocketShutdown.Send);
        Thread.Sleep(100);
        await Printed("Close done");
        run!.Printed.Where(line => line.StartsWith("state ")).Should().Equal("state 7", "state 8");
        run.Errors.Should().BeEmpty();
        (await WinsockTests.OtherSide.Read(socket, 5)).Should().Be(Convert.ToHexString("HELLO"u8));
    }

    // Measured on VB6: the other side has it before anybody clicks. SendProgress and SendComplete come then too. Here they wait for the answer, as
    // every event does (#766).
    [AvaloniaTheory]
    [InlineData("MsgBox \"sent\"", 5)]
    [InlineData("MsgBox \"sent\"", 8_000_000)]
    public async Task What_was_sent_goes_out_while_a_box_is_up(string box, int count)
    {
        Start($"If W.State = 0 Then W.Connect , PORT Else W.SendData String$({count}, \"a\"): {box}: W.Close");
        Go();
        using var socket = await other.Accept();
        await Printed("Connect done");
        run!.Printed.Clear();
        Go();
        var read = Task.Run(() => WinsockTests.OtherSide.Read(socket, count));
        await Until(() => read.IsCompleted, "the other side has all of it");
        (await read).Should().Be(string.Concat(Enumerable.Repeat("61", count)));
        boxes.Should().ContainSingle().Which.IsVisible.Should().BeTrue();
        run.Printed.Should().BeEmpty();
    }

    // A file dialog the same (measured).
    [AvaloniaFact]
    public async Task What_was_sent_goes_out_while_a_file_dialog_is_up()
    {
        using var program = new UserControlKeyTests.Run("", blocks: """
            Begin MSWinsockLib.Winsock W
            Left = 0
            End
            Begin MSComDlg.CommonDialog Files
            Left = 600
            End

            """, formCode: $"""
            Public Sub Dial()
            W.Connect "127.0.0.1", {other.Port}
            End Sub
            Public Sub Go()
            W.SendData "ORDER"
            Files.ShowOpen
            W.Close
            End Sub
            """);
        program.Lib.FileDialog = new();
        program.Context.Program!.Interpreter.BuiltIns.Connections.AreOn = true;
        program.Context.ExecuteSub("Dial");
        using var socket = await other.Accept();
        for (var i = 0; i < 20; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        program.Context.ExecuteSub("Go");
        var read = Task.Run(() => WinsockTests.OtherSide.Read(socket, 5));
        for (var i = 0; i < 1000 && !read.IsCompleted; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        read.IsCompleted.Should().BeTrue("the dialog is still up, and the other side has the text");
        program.Lib.FileDialog.SetResult(null);
        Dispatcher.UIThread.RunJobs();
        program.Faults.Should().BeEmpty();
        program.RunTimeErrors.Should().BeEmpty();
    }

    // The form's own handler closes the connection, and the variable's still runs: State is 0 there, and there's nothing to fetch (measured).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_second_listener_gets_an_event_whose_first_one_closed_the_connection(bool data)
    {
        Start("Set Heard = W: Mode = \"close\": W.Connect , PORT");
        Go();
        using var socket = await other.Accept();
        await Printed("Connect done");
        run!.Printed.Clear();
        if (data)
            await socket.SendAsync("data"u8.ToArray());
        else
            socket.Shutdown(SocketShutdown.Send);
        await Until(() => run.Printed.Any(line => line.StartsWith("heard ")), "the second one hears of it");
        run.Printed.Should().Equal(data ? ["closed", "heard 4, state 0", "error 40006"] : ["state 8", "closed", "heard close, state 0"]);
    }

    [AvaloniaFact]
    public async Task What_is_sent_after_a_box_goes_out_under_the_next_one()
    {
        Start("If W.State = 0 Then W.Connect , PORT Else W.SendData \"one\": MsgBox \"1\": MsgBox \"2\": W.SendData \"two\": MsgBox \"3\"");
        Go();
        using var socket = await other.Accept();
        await Printed("Connect done");
        Go();
        foreach (var (count, text) in new[] { (1, "one"), (2, ""), (3, "two") })
        {
            await Until(() => boxes.Count == count, $"box {count} comes");
            var read = Task.Run(() => WinsockTests.OtherSide.Read(socket, text.Length));
            await Until(() => read.IsCompleted, $"the other side has \"{text}\" under box {count}");
            (await read).Should().Be(Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(text)));
            boxes[count - 1].Close();
        }
        await Printed("SendComplete done");
        run!.Printed.Count(line => line == "SendComplete done").Should().Be(1);
    }

    // Measured on VB6: what the program sent goes nowhere if it closes without having been idle. A time slice of the debugger isn't that.
    [AvaloniaTheory]
    [InlineData(false, "")]
    [InlineData(true, "For i = 1 To 50: Next: ")]
    public async Task What_was_sent_right_before_Close_doesnt_go_out(bool debugged, string work)
    {
        Start($"If W.State = 0 Then W.Connect , PORT Else W.SendData \"lost\": {work}W.Close: Debug.Print \"closed\"", slice: -1, debugged: debugged);
        Go();
        using var socket = await other.Accept();
        await Printed("Connect done");
        Go();
        await Printed("closed");
        (await other.ReadToEnd(socket)).Should().Be("");
    }

    // A box's wait isn't the only one: a built-in also waits for the program's own code, here a default member's, and that's no idle moment.
    [AvaloniaFact]
    public async Task What_was_sent_waits_while_a_built_in_runs_the_programs_code()
    {
        Start("If W.State = 0 Then W.Connect , PORT Else W.SendData \"lost\": Debug.Print CStr(Me): W.Close: Debug.Print \"closed\"", slice: -1, debugged: true);
        Go();
        using var socket = await other.Accept();
        await Printed("Connect done");
        Go();
        await Printed("closed");
        run!.Printed.Should().Contain("worth");
        (await other.ReadToEnd(socket)).Should().Be("");
    }

    // The same as in a made program. VB6's IDE wasn't asked.
    [AvaloniaFact]
    public async Task What_was_sent_goes_out_while_the_IDE_shows_a_run_time_error()
    {
        var answer = new TaskCompletionSource<bool>();
        var halted = 0;
        Start("If W.State = 0 Then W.Connect , PORT Else W.SendData \"ORDER\": Err.Raise 5", debugged: true, onError: () => { halted++; return answer.Task; });
        Go();
        using var socket = await other.Accept();
        await Printed("Connect done");
        Go();
        var read = Task.Run(() => WinsockTests.OtherSide.Read(socket, 5));
        await Until(() => read.IsCompleted, "the other side has it while the box is up");
        halted.Should().Be(1);
        (await read).Should().Be(Convert.ToHexString("ORDER"u8));
        answer.SetResult(false);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task Nothing_of_a_closed_connection_stays_behind()
    {
        Start("For i = 1 To 5: W.Close: W.Connect , PORT: Do Until W.State = 7: DoEvents: Loop: W.SendData \"lost\": Next: W.Close: Debug.Print \"closed\"");
        Go();
        await Printed("closed");
        Dispatcher.UIThread.RunJobs();
        ((VBFormRuntime)run!.Window).Context.Program!.Events.WindowListeners.Should().Be(0);
    }

    // What VB6 gives the second one after an Unload wasn't asked. It mustn't fail here.
    [AvaloniaFact]
    public async Task A_second_listener_of_an_unloaded_form_is_no_error()
    {
        Start("Set Heard = W: Mode = \"unload\": W.Connect , PORT");
        Go();
        using var socket = await other.Accept();
        await Printed("Connect done");
        await socket.SendAsync("data"u8.ToArray());
        await Printed("unloaded");
        for (var i = 0; i < 20; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        run!.Errors.Should().BeEmpty();
    }

    // Counted, not timed: how many pieces came before a click that was there after the first one got its turn. An idle program lets it in after
    // each piece, and a loop with DoEvents after eight.
    [AvaloniaTheory]
    [InlineData("", 2)]
    [InlineData(": Do Until Pieces >= 30: DoEvents: Loop: Debug.Print \"loop over\"", 9)]
    public async Task Clicks_and_Timers_get_in_while_data_keeps_coming(string wait, int most)
    {
        Start("Clock.Enabled = True: Mode = \"download\": W.Connect , PORT" + wait);
        var before = -1;
        void Watch(string line)
        {
            if (line.Trim() == "piece 1")
                Dispatcher.UIThread.Post(() => before = run!.Printed.Count(each => each.StartsWith("piece ")), DispatcherPriority.Input);
        }
        VBDebugConsole.Output += Watch;
        try
        {
            Go();
            using var socket = await other.Accept();
            using var enough = new CancellationTokenSource();
            var flood = Task.Run(async () =>
            {
                var piece = new byte[65536];
                try
                {
                    for (var i = 0; i < 400; i++)
                        await socket.SendAsync(piece, enough.Token);
                }
                catch (Exception e) when (e is OperationCanceledException or SocketException)
                {
                }
            });
            await Until(() => run!.Printed.Contains("piece 60"), "sixty pieces come");
            enough.Cancel();
            await flood;
        }
        finally
        {
            VBDebugConsole.Output -= Watch;
        }
        before.Should().BeInRange(1, most);
        run!.Printed.SkipWhile(line => line != "piece 1").TakeWhile(line => line != "piece 60").Should().Contain("tick");
        if (wait.Length > 0)
            run.Printed.Should().Contain("loop over");
    }
}
