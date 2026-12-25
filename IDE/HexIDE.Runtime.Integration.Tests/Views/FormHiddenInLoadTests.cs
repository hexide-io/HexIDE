using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A form that hides itself in its own Load (#8066). Each row is a program run on VB6 SP6 on 2026-12-23, native and p-code alike, and
/// its lines are what that program wrote. "later" is what a Timer did once the start was over.
/// </summary>
public class FormHiddenInLoadTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string ShowForm1 = "Form1.Show\nState \"shown\", Form1";
    private const string ShowForm2 = "Form2.Show\nState \"shown\", Form2";
    private const string ShownLater = "later: False|1 Resize|shown: True|1 Activate";

    public static TheoryData<string, string, string, string, string> Programs => new()
    {
        { "", "", "", ShowForm1, "1 Load|1 loaded: False|1 Resize|1 Activate|later: True|shown: True" },
        { "Me.Hide", "", "", ShowForm1, "1 Load|1 loaded: False|" + ShownLater },
        { "Me.Visible = False", "", "", ShowForm1, "1 Load|1 loaded: False|" + ShownLater },
        { "", "Me.Hide", "", ShowForm1, "1 Load|1 loaded: False|" + ShownLater },
        { "Me.Hide\nDoEvents", "", "", ShowForm1, "1 Load|1 loaded: False|" + ShownLater },
        { "Me.Show\nMe.Hide", "", "", ShowForm1, "1 Load|1 Resize|1 loaded: False|1 Activate|later: False|shown: True" },
        { "Me.Visible = True\nMe.Visible = False", "", "", ShowForm1, "1 Load|1 Resize|1 loaded: False|1 Activate|later: False|shown: True" },
        { "Me.Hide\nMe.Show", "", "", ShowForm1, "1 Load|1 Resize|1 loaded: True|1 Activate|later: True|shown: True" },

        // A splash form goes up in place of the startup form.
        { "Form2.Show\nMe.Hide", "", "", ShowForm1,
            "1 Load|2 Load|2 loaded: False|2 Resize|1 loaded: False|2 Activate|later: False|1 Resize|shown: True|2 Deactivate|1 Activate" },
        { "Me.Hide\nForm2.Show", "", "", ShowForm1,
            "1 Load|2 Load|2 loaded: False|2 Resize|1 loaded: False|2 Activate|later: False|1 Resize|shown: True|2 Deactivate|1 Activate" },

        // Form2 shown in its own Load. Two forms shown in one Load are checked live: headless, each window's activation comes later, in turn.
        { "", "", "Me.Show", "Form2.Show",
            "1 Load|1 loaded: False|1 Resize|1 Activate|later: True|2 Load|2 Resize|2 loaded: True|1 Deactivate|2 Activate" },

        // Show and Visible = True load a form and then show it, whatever its Load did.
        { "", "", "Me.Hide", ShowForm2,
            "1 Load|1 loaded: False|1 Resize|1 Activate|later: True|2 Load|2 loaded: False|2 Resize|shown: True|1 Deactivate|2 Activate" },
        { "", "", "Me.Visible = False", ShowForm2,
            "1 Load|1 loaded: False|1 Resize|1 Activate|later: True|2 Load|2 loaded: False|2 Resize|shown: True|1 Deactivate|2 Activate" },
        { "", "", "Me.Hide", "Form2.Visible = True\nState \"shown\", Form2",
            "1 Load|1 loaded: False|1 Resize|1 Activate|later: True|2 Load|2 loaded: False|2 Resize|shown: True|1 Deactivate|2 Activate" },
        { "", "", "Me.Hide", "Load Form2\nState \"only loaded\", Form2\n" + ShowForm2,
            "1 Load|1 loaded: False|1 Resize|1 Activate|later: True|2 Load|2 loaded: False|only loaded: False|2 Resize|shown: True|1 Deactivate|2 Activate" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Programs))]
    public void A_form_hidden_in_its_Load_appears_when_it_does_in_VB6(string load, string initialize, string load2, string later, string expected)
    {
        using var run = new Run(load, initialize, load2, later);
        run.Window.IsVisible.Should().Be(expected.Contains("later: True"));
        run.Window.Context.ExecuteSub("Later");
        Pump();
        run.Errors.Should().BeEmpty();
        string.Join("|", run.Printed).Should().Be(expected);
        run.Task.IsCompleted.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_program_whose_only_form_is_hidden_ends_when_that_form_unloads()
    {
        using var run = new Run("Me.Hide", "", "", "Unload Me");
        run.Window.IsVisible.Should().BeFalse();
        run.Task.IsCompleted.Should().BeFalse();
        run.Window.Context.ExecuteSub("Later");
        Pump();
        run.Errors.Should().BeEmpty();
        run.Task.IsCompletedSuccessfully.Should().BeTrue();
    }

    // The Timer's form needn't be shown, only loaded: its first tick can come at a DoEvents in Load, and its last before Unload.
    [AvaloniaTheory]
    [InlineData("n = 0\nDo Until n >= 3\nDoEvents\nLoop", "", "", "1 Load|1 tick 1: False|1 tick 2: False|1 tick 3: False|1 loaded: False")]
    [InlineData("Me.Hide", "", "", "1 Load|1 loaded: False|1 tick 1: False|1 tick 2: False|1 tick 3: False")]
    [InlineData("", "", "Load Form2", "2 Load|2 loaded: False|2 tick 1: False|2 tick 2: False|2 tick 3: False")]
    [InlineData("", "", "Form2.Show\nForm2.Hide", "2 tick 1: False|2 tick 2: False|2 tick 3: False")]
    public async Task A_Timer_ticks_on_a_loaded_form_that_isnt_shown(string load, string load2, string later, string expected)
    {
        using var run = new Run(load, "", load2, later, timers: true);
        if (later != "")
            run.Window.Context.ExecuteSub("Later");
        // Activation comes between the ticks of a form that was shown.
        await Until(() => string.Join("|", run.Printed.Where(line => !line.EndsWith("ctivate"))).Contains(expected));
        run.Errors.Should().BeEmpty();
        if (later == "")
            return;
        run.Window.Context.ExecuteSub("Gone");
        Pump();
        run.Printed.Clear();
        await Task.Delay(150);
        run.Window.Context.ExecuteSub("Count2");
        Pump();
        run.Printed.Should().Equal("since 0");
    }

    // What outlived its window: a form loaded again has a new one, and its object's flags are that one's.
    [AvaloniaFact]
    public void A_form_loaded_again_gets_no_event_its_first_window_waited_for()
    {
        using var run = new Run("", "", "If passes = 1 Then Me.Show", "Load Form2\nUnload Form2\nPrinted\nLoad Form2");
        run.Window.Context.ExecuteSub("Later");
        Pump();
        run.Errors.Should().BeEmpty();
        run.Printed.SkipWhile(line => line != "again").Where(line => line.StartsWith('2')).Should().Equal("2 Load", "2 loaded: False");
    }

    [AvaloniaFact]
    public async Task A_Timer_stops_when_its_form_unloads_though_the_form_loads_again()
    {
        using var run = new Run("", "", "Timer1.Enabled = (passes = 1)", "Form2.Show", timers: true);
        run.Window.Context.ExecuteSub("Later");
        await Until(() => run.Printed.Contains("2 tick 2: True"));
        run.Window.Context.ExecuteSub("Again");
        Pump();
        run.Printed.Clear();
        await Task.Delay(150);
        run.Window.Context.ExecuteSub("Count2");
        Pump();
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("since 0");
    }

    [AvaloniaFact]
    public async Task A_Timer_taken_off_a_hidden_form_stops()
    {
        using var run = new Run("Me.Hide", "", "", "Set made = Controls.Add(\"VB.Timer\", \"Made\")\nmade.Interval = 20\nControls.Remove \"Made\"");
        run.Window.Context.ExecuteSub("Later");
        await Task.Delay(150);
        run.Printed.Clear();
        run.Window.Context.ExecuteSub("Ticks1");
        Pump();
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("ticks 0");
    }

    [AvaloniaTheory]
    [InlineData("End in Load")]
    [InlineData("End later")]
    [InlineData("Stop")]
    public async Task A_hidden_forms_Timer_stops_when_the_program_ends(string how)
    {
        using var run = new Run(how == "End in Load" ? "Me.Hide\nEnd" : "Me.Hide", "", "", how == "End later" ? "End" : "", timers: true, onForm1: true);
        var timer = run.Window.GetLogicalDescendants().OfType<VBTimer>().Single();
        if (how == "End later")
        {
            timer.IsRunning.Should().BeTrue();
            run.Window.Context.ExecuteSub("Later");
        }
        else if (how == "Stop")
        {
            timer.IsRunning.Should().BeTrue();
            run.Stop();
        }
        await Until(() => run.Task.IsCompleted);
        timer.IsRunning.Should().BeFalse();
    }

    // While a handler waits, as at an InputBox, a tick waits with it. The other form holds the Timer through WithEvents.
    [AvaloniaTheory]
    [InlineData("Set made = Controls.Add(\"VB.Timer\", \"Made\")", "Form1.TakeMade")]
    [InlineData("Load Form2\nSet made = Form2.Timer1", "Unload Form2\nLoad Form2")]
    public async Task A_tick_that_waited_isnt_raised_for_a_Timer_that_has_gone(string make, string remove)
    {
        using var run = new Run("Me.Hide", "", "", $"{make}\nmade.Interval = 20\nmade.Enabled = True");
        var handler = new TaskCompletionSource();
        run.Window.Context.ExecuteSub("Later");
        run.Window.Context.Events.Raise("Waits", () => handler.Task);
        await run.Do("removedTicks = 0");
        await Task.Delay(150);
        Pump();
        await run.Do(remove);
        run.Printed.Clear();
        handler.SetResult();
        Pump();
        run.Window.Context.ExecuteSub("Ticks1");
        Pump();
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("ticks 0");
    }

    // VB6 SP6, native and p-code: Enabled = False drops a tick that waits, and a new Interval keeps it (#8328). The long Interval keeps the
    // next tick away.
    [AvaloniaTheory]
    [InlineData("made.Enabled = False", 0)]
    [InlineData("made.Enabled = False\nmade.Interval = 30000\nmade.Enabled = True", 0)]
    [InlineData("made.Interval = 0\nmade.Enabled = False", 0)]
    [InlineData("made.Interval = 0", 1)]
    [InlineData("made.Interval = 30000", 1)]
    [InlineData("made.Interval = 30000\nmade.Enabled = True", 1)]
    public async Task A_tick_that_waited_isnt_raised_for_a_Timer_turned_off_since(string line, int ticks) =>
        (await TicksThatWaited(run => run.Do(line))).Should().Be($"ticks {ticks}");

    [AvaloniaFact]
    public async Task A_Timer_turned_off_and_on_again_can_have_another_tick_waiting() =>
        (await TicksThatWaited(async run =>
        {
            await run.Do("made.Enabled = False\nmade.Enabled = True");
            await Task.Delay(150);
            Pump();
            await run.Do("made.Interval = 30000");
        })).Should().Be("ticks 1");

    // Form2's own handler runs first, and Form1's WithEvents variable gets the same tick, though that handler turned the Timer off. One that
    // was dropped while it waited reaches neither (VB6 SP6, native and p-code, #8328).
    [AvaloniaTheory]
    [InlineData(false, "", 1)]
    [InlineData(true, "", 1)]
    [InlineData(true, "made.Enabled = False", 0)]
    public async Task A_tick_reaches_every_listener_or_none(bool waits, string line, int ticks)
    {
        using var run = new Run("Me.Hide", "", "", "Load Form2\nSet made = Form2.Timer1\nForm2.OneShot = True\nmade.Enabled = True");
        var handler = new TaskCompletionSource();
        run.Window.Context.ExecuteSub("Later");
        if (waits)
            run.Window.Context.Events.Raise("Waits", () => handler.Task);
        await Task.Delay(150);
        Pump();
        if (line != "")
            await run.Do(line);
        run.Printed.Clear();
        handler.SetResult();
        Pump();
        run.Window.Context.ExecuteSub("Ticks1");
        run.Window.Context.ExecuteSub("Count2");
        Pump();
        run.Errors.Should().BeEmpty();
        run.Printed.TakeLast(2).Should().Equal($"ticks {ticks}", $"since {ticks}");
    }

    private static async Task<string> TicksThatWaited(Func<Run, Task> meanwhile)
    {
        using var run = new Run("Me.Hide", "", "", "Set made = Controls.Add(\"VB.Timer\", \"Made\")\nmade.Interval = 20\nmade.Enabled = True");
        var handler = new TaskCompletionSource();
        run.Window.Context.ExecuteSub("Later");
        run.Window.Context.Events.Raise("Waits", () => handler.Task);
        await run.Do("removedTicks = 0");
        await Task.Delay(150);
        Pump();
        await meanwhile(run);
        run.Printed.Clear();
        handler.SetResult();
        Pump();
        run.Window.Context.ExecuteSub("Ticks1");
        Pump();
        run.Errors.Should().BeEmpty();
        return run.Printed.Should().ContainSingle().Which;
    }

    [AvaloniaTheory]
    [InlineData("If passes = 1 Then Unload Me: Form1.Show")]
    [InlineData("If passes = 1 Then Unload Me: Load Form1: Form1.Show")]
    public void A_startup_form_that_loads_itself_again_has_one_window(string load)
    {
        using var run = new Run(load, "", "", "");
        run.Errors.Should().BeEmpty();
        run.Window.IsVisible.Should().BeFalse();
        run.Printed.Count(line => line == "1 Resize").Should().Be(1);
    }

    // What a person did to the first window while a handler ran, taken up once the form has another.
    [AvaloniaTheory]
    [InlineData("a key")]
    [InlineData("the close box")]
    public async Task What_waited_for_a_window_isnt_the_next_ones(string input)
    {
        using var run = new Run("", "", "", "Load Form2\nForm2.Show");
        run.Window.Context.ExecuteSub("Later");
        Pump();
        var second = run.Opened[^1].Context;
        var handler = new TaskCompletionSource();
        second.Events.Raise("Waits", () => handler.Task);
        if (input == "a key")
            second.ExecuteKeyboardEvent("Text1_KeyDown", [new Vb6Value(88), new Vb6Value(0)], 0, _ => { });
        else
            second.UnloadFromCloseBox().Should().BeTrue();
        await run.Do("Unload Form2\nLoad Form2\nForm2.Show");
        run.Printed.Clear();
        handler.SetResult();
        Pump();
        await run.Do("Debug.Print Forms.Count");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().NotContain(line => line.StartsWith("key"));
        run.Printed[^1].Trim().Should().Be("2");
    }

    // Standalone and a test have no one to hear of End, where the IDE closes the windows itself.
    [AvaloniaFact]
    public async Task End_in_Load_stops_a_hidden_forms_Timer_with_no_one_listening()
    {
        using var run = new Run("Me.Hide\nEnd", "", "", "", timers: true, onForm1: true, watched: false);
        var timer = run.Window.GetLogicalDescendants().OfType<VBTimer>().Single();
        await Until(() => run.Task.IsCompleted);
        timer.IsRunning.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_window_closed_from_outside_stops_its_Timer()
    {
        using var run = new Run("", "", "", "", timers: true, onForm1: true);
        var timer = run.Window.GetLogicalDescendants().OfType<VBTimer>().Single();
        timer.IsRunning.Should().BeTrue();
        run.Window.Close();
        timer.IsRunning.Should().BeFalse();
    }

    private static async Task Until(Func<bool> done)
    {
        for (var waited = System.Diagnostics.Stopwatch.StartNew(); !done() && waited.Elapsed < TimeSpan.FromSeconds(20);)
        {
            await Task.Delay(10);
            Pump();
        }
        done().Should().BeTrue();
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }

    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource cancel = new();
        public readonly List<string> Printed = [];
        public readonly List<Exception> Errors = [];
        public readonly VBFormRuntime Window;
        /// <summary>Each window as it was first shown.</summary>
        public readonly List<VBFormRuntime> Opened = [];
        private readonly IDisposable watch;
        public readonly Task Task;

        public void Stop() => cancel.Cancel();

        /// <summary>Runs statements in Form1's code there and then, whatever handler is running.</summary>
        public async Task Do(string code)
        {
            var context = Window.Context;
            foreach (var line in code.Split('\n'))
                await new StatementExecutor(context.Interpreter!, context.InstanceEnv, context.FormInstance!.ClassDef).Visit(context.Interpreter!.TryParseStatement(line)!);
            Pump();
        }

        public Run(string load, string initialize, string load2, string later, bool timers = false, bool onForm1 = false, bool watched = true)
        {
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            project.AddForm(Form(project, "Form1", load, initialize, $"Public Sub Later()\nState \"later\", Me\n{later}\nEnd Sub\n"
                + "Private Sub made_Timer()\nremovedTicks = removedTicks + 1\nEnd Sub\n"
                + "Public Sub Ticks1()\nDebug.Print \"ticks \" & removedTicks\nEnd Sub\nPrivate Sub Printed()\nDebug.Print \"again\"\nEnd Sub\n"
                + "Public Sub TakeMade()\nControls.Remove \"Made\"\nEnd Sub\nPublic Sub Gone()\nUnload Form2\nForm2.Ticks = 0\nEnd Sub\nPublic Sub Again()\nUnload Form2\nLoad Form2\nForm2.Ticks = 0\nEnd Sub\n"
                + "Public Sub Count2()\nDebug.Print \"since \" & Form2.Ticks\nEnd Sub\n", timers && (later == "" || onForm1)));
            project.AddForm(Form(project, "Form2", load2, "", "", timers && later != "" && !onForm1));
            VBDebugConsole.Output += Printed.Add;
            watch = Avalonia.Controls.Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((window, _) => Opened.Add(window));
            if (watched)
                BasicInterpreter.EndReached += OnEnd;
            VBWindowContext.Faulted += Faulted;
            VBWindowContext.RunTimeError += Faulted;
            VBWindowContext.CompileError += Faulted;
            Task = VBLoader.RunForm(project.Forms.First(), cancel.Token, out Window);
            Pump();
        }

        private void Faulted(VBWindowContext context, Exception e) => Errors.Add(e);

        // As the IDE's run does.
        private void OnEnd(BasicInterpreter sender) => Dispatcher.UIThread.Post(cancel.Cancel);

        private static FormDefinition Form(ProjectDefinition project, string name, string load, string initialize, string more, bool timer)
        {
            var events = string.Concat(new[] { "Resize", "Activate", "Deactivate" }.Select(e => $"Private Sub Form_{e}()\nDebug.Print \"{name[^1]} {e}\"\nEnd Sub\n"));
            var source = $"""
                VERSION 5.00
                Begin VB.Form {name}
                   ClientHeight = 1500
                   ClientWidth = 3000
                   Begin VB.TextBox Text1
                      Height = 315
                      Width = 1500
                   End
                   Begin VB.Timer Timer1
                      Enabled = {(timer ? -1 : 0)}
                      Interval = 20
                   End
                End
                Attribute VB_Name = "{name}"
                Private WithEvents made As VB.Timer
                Private removedTicks As Integer
                Private n As Integer
                Private passes As Integer
                Public Ticks As Integer
                Public OneShot As Boolean
                Private Sub Timer1_Timer()
                If OneShot Then Timer1.Enabled = False
                n = n + 1
                Ticks = Ticks + 1
                If n <= 3 Then Debug.Print "{name[^1]} tick " & n & ": " & Me.Visible
                End Sub
                Private Sub Form_Initialize()
                {initialize}
                End Sub
                Private Sub Form_Load()
                passes = passes + 1
                Debug.Print "{name[^1]} Load"
                {load}
                Debug.Print "{name[^1]} loaded: " & Me.Visible
                End Sub
                Private Sub Text1_KeyDown(KeyCode As Integer, Shift As Integer)
                Debug.Print "key " & KeyCode
                End Sub
                Private Sub State(ByVal s As String, ByVal f As Object)
                Debug.Print s & ": " & f.Visible
                End Sub
                {events}{more}
                """;
            return new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new NullSink())!;
        }

        public void Dispose()
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= Printed.Add;
            watch.Dispose();
            BasicInterpreter.EndReached -= OnEnd;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }
}
