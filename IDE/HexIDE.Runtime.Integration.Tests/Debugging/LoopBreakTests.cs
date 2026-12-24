using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Debugging;

/// <summary>
/// A loop with no <c>DoEvents</c> in it can be paused and ended, and nothing of the program's own runs in the middle of it
/// (#8263).
/// </summary>
/// <remarks>
/// Every loop here gives up by itself after a few seconds, so that a fault is a failed test and not a hung run. Nothing here
/// calls <c>RunJobs</c> while a loop runs: it returns only when the dispatcher has nothing left to do, and a loop always has.
/// </remarks>
public class LoopBreakTests
{
    private sealed class Sink : IDeserializeErrorSink { public void LogError(string message) => throw new Exception(message); }

    private const string Spin = "Dim i As Long, t As Single\n    t = Timer + 4\n    Do Until Halt Or Timer > t\n        i = i + 1\n    Loop\n    Log \"loop ended\"";

    private static ProjectDefinition Program(string spinIn, string extra = "", string? click = null, string? tick = null)
    {
        string In(string place) => place == spinIn ? Spin : "";
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = spinIn == "main" };
        void Module(string name, ModuleKind kind, string code)
        {
            var module = new ModuleDefinition(project, name, kind);
            module.UpdateCode(code.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }
        void Form(string name, string controls, string code) => project.AddForm(new FormDeserializer().Deserialize(project,
            ($"VERSION 5.00\nBegin VB.Form {name}\n   Caption = \"{name}\"\n   ClientHeight = 3000\n   ClientWidth = 4000\n"
             + $"{controls}End\nAttribute VB_Name = \"{name}\"\n{code}").ReplaceLineEndings("\r\n"), new Sink())!);

        Module("Module1", ModuleKind.StandardModule, $"""
            Public Halt As Boolean
            Public n As Integer
            Public Sub Log(ByVal text As String)
                Debug.Print text
            End Sub
            Sub Main()
                {In("main")}
                Form1.Show
            End Sub
            """);
        Module("Class1", ModuleKind.ClassModule, $"Public Sub Go()\n    {In("class")}\nEnd Sub\n");
        Form("Form1", """
               Begin VB.CommandButton Command1
                  Height = 400
                  Left = 100
                  TabIndex = 0
                  Top = 100
                  Width = 1000
               End
               Begin VB.CommandButton Command2
                  Height = 400
                  Left = 100
                  TabIndex = 1
                  Top = 600
                  Width = 1000
               End
               Begin VB.TextBox Text1
                  Height = 400
                  Left = 100
                  TabIndex = 2
                  Top = 1100
                  Width = 1000
               End
               Begin VB.Timer Timer1
                  Enabled = 0
                  Interval = 50
               End
               Begin VB.Timer Timer2
                  Enabled = 0
                  Interval = 30
               End

            """, $"""
            Private Sub Form_Load()
                {In("load")}
                Timer1.Enabled = {(spinIn == "timer" ? "True" : "False")}
            End Sub
            Private Sub Timer1_Timer()
                {tick ?? "Timer1.Enabled = False"}
                {In("timer")}
                {(extra != "" && tick is null ? "Log \"tick\"" : "")}
            End Sub
            Private Sub Command1_Click()
                {(extra != "" && click is null ? "Timer1.Enabled = True" : "")}
                {click}
                {In("button")}
                {(spinIn == "class" ? "Dim c As New Class1\n    c.Go" : "")}
                {(spinIn == "modal" ? "Form2.Show vbModal" : "")}
            End Sub
            {extra}
            """);
        Form("Form2", "", $"Private Sub Form_Activate()\n    {In("modal")}\nEnd Sub\n");
        return project;
    }

    private static async Task WaitUntil(Func<bool> ready, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!ready() && DateTime.UtcNow < deadline)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        ready().Should().BeTrue(what);
    }

    private static void AtInput(Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.Input);

    private static async Task With(ProjectDefinition project, Func<DebugController, Func<VBFormRuntime>, List<string>, Task> test)
    {
        var opened = new List<VBFormRuntime>();
        using var watch = Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((w, _) => opened.Add(w));
        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;
        var debug = new DebugController();
        debug.Reset();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var run = project.StartsAtSubMain
            ? VBLoader.RunMadeProgram(project, cancellation.Token, out _, debug)
            : VBLoader.RunForm(project.Forms.First(f => f.Name == "Form1"), cancellation.Token, out _, debug);
        try
        {
            await test(debug, () => opened.First(w => w.Title == "Form1"), printed);
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            debug.Stop();
            cancellation.Cancel();
            await Task.Delay(50, TestContext.Current.CancellationToken);
            foreach (var shown in opened.ToList()) shown.Close();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    private static VBCommandButton Button(VBFormRuntime form, string name) =>
        form.GetLogicalDescendants().OfType<VBCommandButton>().First(b => VBProps.GetName(b) == name);

    private static void Click(Control button) => button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));

    [AvaloniaTheory]
    [InlineData("button")]
    [InlineData("class")]
    [InlineData("load")]
    [InlineData("main")]
    [InlineData("timer")]
    [InlineData("modal")]
    public async Task Break_lands_in_a_loop_wherever_it_runs(string place) => await With(Program(place), async (debug, form, printed) =>
    {
        if (place is "button" or "class" or "modal")
        {
            await WaitUntil(() => { try { return form().IsVisible; } catch (InvalidOperationException) { return false; } }, "the form shows");
            Click(Button(form(), "Command1"));
        }
        // The first Break or two can come before the loop does, on a busy machine.
        var first = 0L;
        for (var attempt = 0; attempt < 20 && first == 0; attempt++)
        {
            await Task.Delay(150, TestContext.Current.CancellationToken);
            AtInput(debug.Pause);
            await WaitUntil(() => debug.State == DebugState.Paused, "Break gets in while the loop runs");
            printed.Should().BeEmpty("the loop has not ended");
            debug.CurrentStop!.Value.Reason.Should().Be(StopReason.Pause);
            long.TryParse(await debug.EvaluateAsync("i"), out first);
            if (first == 0)
                debug.Continue();
        }
        first.Should().BeGreaterThan(0);

        debug.Continue();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        AtInput(debug.Pause);
        await WaitUntil(() => debug.State == DebugState.Paused, "Break gets in again");
        long.Parse((await debug.EvaluateAsync("i"))!).Should().BeGreaterThan(first, "Continue carried on with the loop");

        await debug.EvaluateAsync("Halt = True");
        debug.Continue();
        await WaitUntil(() => printed.Count > 0, "the loop ends");
        printed.Should().Equal("loop ended");
    });

    [AvaloniaFact]
    public async Task End_stops_the_program_in_the_middle_of_the_loop() => await With(Program("load"), async (debug, _, printed) =>
    {
        await Task.Delay(300, TestContext.Current.CancellationToken);

        AtInput(debug.Stop);
        await Task.Delay(500, TestContext.Current.CancellationToken);

        debug.State.Should().Be(DebugState.Stopped);
        printed.Should().BeEmpty();
    });

    // VB6 leaves all of these in the message queue until the handler ends. None of them may run in the loop, and they come in
    // the order they were made, but for the Timer's tick. That was due before any of them, and VB6 delivers it after them
    // (one-handler-at-a-time.md, part 3; the resize and the close box weren't in that probe).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_the_user_does_during_the_loop_waits_for_it(bool everyStatement) => await With(Program("button", """
        Private Sub Command2_Click()
            Log "click"
        End Sub
        Private Sub Text1_GotFocus()
            Log "focus"
        End Sub
        Private Sub Text1_KeyDown(KeyCode As Integer, Shift As Integer)
            Log "key " & KeyCode
        End Sub
        Private Sub Form_Resize()
            Log "resize"
        End Sub
        Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)
            Log "query " & UnloadMode
        End Sub
        """), async (debug, form, printed) =>
    {
        await WaitUntil(() => printed.Contains("resize"), "the form shows");
        printed.Clear();
        if (everyStatement)
            debug.TimeSliceMs = -1;
        var window = form();
        Click(Button(window, "Command1"));
        await Task.Delay(200, TestContext.Current.CancellationToken);

        AtInput(() => Click(Button(window, "Command2")));
        var text = window.GetLogicalDescendants().OfType<VBTextBox>().Single();
        AtInput(() => text.Focus());
        AtInput(() => text.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.A }));
        AtInput(() => window.Width += 40);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        AtInput(() => window.Context.UnloadFromCloseBox());
        await Task.Delay(500, TestContext.Current.CancellationToken);

        printed.Should().BeEmpty("the loop is still running");
        window.IsVisible.Should().BeTrue();
        await WaitUntil(() => printed.Contains("query 0"), "the form closes once the loop has ended");
        printed.Should().Equal("loop ended", "click", "focus", "key 65", "resize", "query 0");
    });

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Timer_due_during_the_loop_waits_behind_the_users_input(bool everyStatement) => await With(Program("button", """
        Private Sub Command2_Click()
            Log "click"
        End Sub
        Private Sub Text1_KeyDown(KeyCode As Integer, Shift As Integer)
            Log "key " & KeyCode
        End Sub
        """), async (debug, form, printed) =>
    {
        await WaitUntil(() => { try { return form().IsVisible; } catch (InvalidOperationException) { return false; } }, "the form shows");
        if (everyStatement)
            debug.TimeSliceMs = -1;
        var window = form();
        Click(Button(window, "Command1"));
        // The Timer is due 50 ms after the click, well before the input below.
        await Task.Delay(400, TestContext.Current.CancellationToken);
        AtInput(() => Click(Button(window, "Command2")));
        AtInput(() => window.GetLogicalDescendants().OfType<VBTextBox>().Single()
            .RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.A }));

        await WaitUntil(() => printed.Contains("tick"), "the tick comes once the loop has ended");
        printed.Should().Equal("loop ended", "click", "key 65", "tick");
    });

    private const string Busy = """
        Private Sub Busy(ByVal seconds As Single)
            Dim t As Single
            t = Timer + seconds
            Do Until Timer > t
            Loop
        End Sub
        Private Sub Command2_Click()
            Log "click"
        End Sub
        Private Sub Timer2_Timer()
            Log "Timer2"
            Timer2.Enabled = False
        End Sub
        """;

    // VB6's rows, native and p-code (one-handler-at-a-time.md, part 3). "send" is where the user clicks Command2. Timer2 is
    // started first here as well as due first: HexIDE doesn't yet put two that come due together in the order they were due.
    [AvaloniaTheory]
    [InlineData("Timer1.Enabled = True: Log \"send\": Busy 0.3: Log \"DoEvents 1\": DoEvents: Log \"after 1\"\n"
        + "Log \"send\": Busy 0.3: Log \"DoEvents 2\": DoEvents: Log \"after 2\": Busy 0.2: Log \"ends\"",
        "send|DoEvents 1|click|tick 1|after 1|send|DoEvents 2|click|tick 2|after 2|ends|tick 3")]
    [InlineData("Timer1.Enabled = True: Busy 0.2: Log \"send\": Busy 0.3: Log \"DoEvents 1\": DoEvents: Log \"after 1\"\n"
        + "Busy 0.2: Log \"send\": Busy 0.3: Log \"DoEvents 2\": DoEvents: Log \"after 2\": Busy 0.2: Log \"ends\"",
        "send|DoEvents 1|click|tick 1|after 1|send|DoEvents 2|click|tick 2|after 2|ends|tick 3")]
    [InlineData("n = 2: Timer1.Interval = 90: Timer2.Enabled = True: Timer1.Enabled = True: Busy 0.4: Log \"send\": Busy 0.1: Log \"ends\"",
        "send|ends|click|Timer2|tick 3")]
    [InlineData("n = 2: Timer1.Interval = 90: Timer2.Enabled = True: Timer1.Enabled = True: Busy 0.4: Log \"ends\"", "ends|Timer2|tick 3")]
    public async Task Ticks_come_last_and_in_the_order_they_were_due(string click, string expected)
    {
        foreach (var slice in new long[] { 15, -1 })
            await With(Program("nowhere", Busy, click, "n = n + 1: Log \"tick \" & n: If n = 3 Then Timer1.Enabled = False"), async (debug, form, printed) =>
            {
                await WaitUntil(() => { try { return form().IsVisible; } catch (InvalidOperationException) { return false; } }, "the form shows");
                debug.TimeSliceMs = slice;
                var button = Button(form(), "Command2");
                void Send(string line)
                {
                    if (line == "send") AtInput(() => Click(button));
                }
                VBDebugConsole.Output += Send;
                try
                {
                    Click(Button(form(), "Command1"));
                    var last = expected.Split('|')[^1];
                    await WaitUntil(() => printed.Contains(last), $"{last} comes, with the slice at {slice}");
                }
                finally
                {
                    VBDebugConsole.Output -= Send;
                }
                string.Join("|", printed).Should().Be(expected, $"the slice is {slice}");
            });
    }

    // Something that always has input to deliver would keep a program that only waits behind input from ever going on.
    [AvaloniaFact]
    public async Task A_flood_of_input_does_not_stop_the_loop() => await With(Program("button"), async (debug, form, printed) =>
    {
        await WaitUntil(() => { try { return form().IsVisible; } catch (InvalidOperationException) { return false; } }, "the form shows");
        var flood = true;
        void Again()
        {
            if (flood) AtInput(Again);
        }
        Click(Button(form(), "Command1"));
        AtInput(Again);
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (printed.Count == 0 && clock.Elapsed < TimeSpan.FromSeconds(12))
                await Task.Delay(50, TestContext.Current.CancellationToken);
            printed.Should().Equal("loop ended");
        }
        finally
        {
            flood = false;
        }
    });
}
