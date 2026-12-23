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
        public readonly Task Task;

        public void Stop() => cancel.Cancel();

        public Run(string load, string initialize, string load2, string later, bool timers = false, bool onForm1 = false)
        {
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            project.AddForm(Form(project, "Form1", load, initialize, $"Public Sub Later()\nState \"later\", Me\n{later}\nEnd Sub\n"
                + "Private Sub made_Timer()\nremovedTicks = removedTicks + 1\nEnd Sub\n"
                + "Public Sub Ticks1()\nDebug.Print \"ticks \" & removedTicks\nEnd Sub\nPrivate Sub Printed()\nDebug.Print \"again\"\nEnd Sub\n"
                + "Public Sub Gone()\nUnload Form2\nForm2.Ticks = 0\nEnd Sub\nPublic Sub Again()\nUnload Form2\nLoad Form2\nForm2.Ticks = 0\nEnd Sub\n"
                + "Public Sub Count2()\nDebug.Print \"since \" & Form2.Ticks\nEnd Sub\n", timers && (later == "" || onForm1)));
            project.AddForm(Form(project, "Form2", load2, "", "", timers && later != "" && !onForm1));
            VBDebugConsole.Output += Printed.Add;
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
                Private Sub Timer1_Timer()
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
            BasicInterpreter.EndReached -= OnEnd;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }
}
