using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Debugging;

/// <summary>
/// Ctrl+Break held down pauses a loop with no <c>DoEvents</c> in it, though the key's message can't arrive (#8263).
/// </summary>
/// <remarks>
/// Every loop here gives up by itself, so that a fault is a failed test and not a hung run. The key goes down and up by how often the loop has asked for it,
/// and never by the clock: on a busy machine a press that was timed came after the loop's end.
/// </remarks>
public class BreakKeyTests
{
    private sealed class Sink : IDeserializeErrorSink { public void LogError(string message) => throw new Exception(message); }

    private static string Spin(int seconds) => $"t = Timer + {seconds}\n    Do Until Halt Or Timer > t\n        i = i + 1\n    Loop\n    Log \"loop ended\"";

    private static ProjectDefinition Program(string spinIn, string? spin = null)
    {
        spin ??= Spin(30);
        string In(string place) => place == spinIn ? "Dim i As Long, t As Single\n    Log \"loop\"\n    " + spin : "";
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
               Begin VB.Timer Timer1
                  Enabled = 0
                  Interval = 50
               End

            """, $"""
            Private Sub Form_Load()
                {In("load")}
                Timer1.Enabled = {(spinIn == "timer" ? "True" : "False")}
            End Sub
            Private Sub Timer1_Timer()
                Timer1.Enabled = False
                {In("timer")}
            End Sub
            Private Sub Command1_Click()
                {In("button")}
                {(spinIn == "class" ? "Dim c As New Class1\n    c.Go" : "")}
                {(spinIn == "modal" ? "Form2.Show vbModal" : "")}
            End Sub
            """);
        Form("Form2", "", $"Private Sub Form_Activate()\n    {In("modal")}\nEnd Sub\n");
        return project;
    }

    private static async Task WaitUntil(Func<bool> ready, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(40);
        while (!ready() && DateTime.UtcNow < deadline)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        ready().Should().BeTrue(what);
    }

    // The keyboard as the loop finds it, each time it asks.
    private sealed class Key
    {
        private readonly Queue<(int Asks, bool Down, Action? First)> plan = new();
        private int asked;
        private bool down;

        internal bool IsDown()
        {
            if (plan.TryPeek(out var next) && ++asked >= next.Asks)
            {
                plan.Dequeue();
                asked = 0;
                next.First?.Invoke();
                down = next.Down;
            }
            return down;
        }

        internal void After(int asks, bool down, Action? first = null) => plan.Enqueue((asks, down, first));

        internal void LetGo() => down = false;
    }

    private static async Task With(ProjectDefinition project, bool click, bool press, Func<DebugController, Key, List<string>, Task> test, bool shows = true)
    {
        var opened = new List<VBFormRuntime>();
        using var watch = Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((w, _) => opened.Add(w));
        var printed = new List<string>();
        var key = new Key();
        void Print(string text)
        {
            printed.Add(text);
            // Armed as the loop begins: one with nothing in it never gives this thread back, so no test could do it later.
            if (text == "loop" && press)
                key.After(5, down: true);
        }
        VBDebugConsole.Output += Print;
        var debug = new DebugController { BreakKeyDown = key.IsDown };
        debug.Reset();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var run = project.StartsAtSubMain
            ? VBLoader.RunMadeProgram(project, cancellation.Token, out _, debug)
            : VBLoader.RunForm(project.Forms.First(f => f.Name == "Form1"), cancellation.Token, out _, debug);
        try
        {
            if (click)
            {
                await WaitUntil(() => opened.Any(w => w is { Title: "Form1", IsVisible: true }), "the form shows");
                opened.First(w => w.Title == "Form1").GetLogicalDescendants().OfType<VBCommandButton>().Single()
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            await test(debug, key, printed);
            // What stands after the loop shows the form, and closing it in the middle of that is a fault of its own.
            if (shows)
                await WaitUntil(() => opened.Any(w => w is { Title: "Form1", IsVisible: true }), "the form shows");
        }
        finally
        {
            VBDebugConsole.Output -= Print;
            debug.Stop();
            cancellation.Cancel();
            await Task.Delay(50, TestContext.Current.CancellationToken);
            foreach (var shown in opened.ToList()) shown.Close();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [AvaloniaTheory]
    [InlineData("button")]
    [InlineData("class")]
    [InlineData("load")]
    [InlineData("main")]
    [InlineData("timer")]
    [InlineData("modal")]
    public async Task It_pauses_a_loop_wherever_it_runs(string place) =>
        await With(Program(place), place is "button" or "class" or "modal", press: true, async (debug, key, printed) =>
    {
        await WaitUntil(() => debug.State == DebugState.Paused, "the key pauses the program");
        printed.Should().Equal("loop");
        debug.CurrentStop!.Value.Reason.Should().Be(StopReason.Pause);
        var first = long.Parse((await debug.EvaluateAsync("i"))!);
        first.Should().BeGreaterThan(0, "it paused inside the loop");

        // The same press is still held down as the program goes on, and is then let go and made again.
        var stops = 0;
        debug.Stopped += _ => stops++;
        var stopsUnderTheSamePress = -1;
        key.After(10, down: false, () => stopsUnderTheSamePress = stops);
        key.After(5, down: true);
        debug.Continue();
        await WaitUntil(() => stops > 0 || printed.Count > 1, "the second press pauses the program");
        stopsUnderTheSamePress.Should().Be(0, "one press pauses once");
        debug.State.Should().Be(DebugState.Paused);
        long.Parse((await debug.EvaluateAsync("i"))!).Should().BeGreaterThan(first, "Continue carried on with the loop");

        await debug.EvaluateAsync("Halt = True");
        debug.Continue();
        await WaitUntil(() => printed.Count > 1, "the loop ends");
        printed.Should().Equal("loop", "loop ended");
        stops.Should().Be(1);
    });

    [AvaloniaTheory]
    [InlineData("t = Timer + 4\n    Do Until Timer > t\n    Loop", "t > Timer")]
    [InlineData("t = Timer + 4\n    Do\n    Loop Until Timer > t", "t > Timer")]
    [InlineData("t = Timer + 4\n    While Timer < t\n    Wend", "t > Timer")]
    [InlineData("For i = 1 To 3000000\n    Next", "i < 3000000")]
    [InlineData("Dim d As Double\n    For d = 1 To 3000000\n    Next", "d < 3000000")]
    [InlineData("t = Timer + 4\nAgain:\n    If Timer < t Then GoTo Again", "t > Timer")]
    public async Task It_pauses_a_loop_with_nothing_in_it(string loop, string stillLooping) =>
        await With(Program("load", loop + "\n    Log \"loop ended\""), false, press: true, async (debug, _, printed) =>
    {
        await WaitUntil(() => debug.State == DebugState.Paused || printed.Count > 1, "something happens");

        // The statement after the loop would pause as well, for a key still down, and that is too late.
        printed.Should().Equal("loop");
        debug.CurrentStop!.Value.Reason.Should().Be(StopReason.Pause);
        (await debug.EvaluateAsync(stillLooping)).Should().Be("True");
    }, shows: false);

    // The key's message arrives once the program is paused, and asks for a Break as it always did.
    [AvaloniaFact]
    public async Task The_message_that_comes_after_it_does_nothing() => await With(Program("load", Spin(4)), false, press: true, async (debug, key, printed) =>
    {
        await WaitUntil(() => debug.State == DebugState.Paused, "the key pauses the program");
        var stops = 0;
        debug.Stopped += _ => stops++;

        debug.Pause();
        key.LetGo();
        debug.IsPauseRequested.Should().BeFalse();
        debug.Continue();
        await WaitUntil(() => stops > 0 || printed.Count > 1, "the loop ends");

        printed.Should().Equal("loop", "loop ended");
        stops.Should().Be(0);
    });

    [AvaloniaFact]
    public async Task With_no_key_down_the_loop_runs_to_its_end() => await With(Program("load", Spin(1)), false, press: false, async (debug, _, printed) =>
    {
        var stops = 0;
        debug.Stopped += _ => stops++;
        await WaitUntil(() => printed.Count > 1, "the loop ends");
        stops.Should().Be(0);
    });
}
