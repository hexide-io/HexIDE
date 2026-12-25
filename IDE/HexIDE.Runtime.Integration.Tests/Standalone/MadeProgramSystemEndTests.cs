using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Standalone;

namespace HexIDE.Runtime.Integration.Tests.Standalone;

/// <summary>
/// The system asks a made program to end: Windows shutting down or signing out, or Quit on a Mac (#8606). VB6 was measured at
/// real restarts of Windows 11.
/// </summary>
public sealed class MadeProgramSystemEndTests
{
    // Every form says what it's asked, under its own name.
    private const string Says = """
        Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)
            Debug.Print Me.Name & " query " & UnloadMode
        End Sub
        Private Sub Form_Unload(Cancel As Integer)
            Debug.Print Me.Name & " unload"
        End Sub
        Private Sub Form_Terminate()
            Debug.Print "terminate"
        End Sub
        """;

    private const string OpensBoth = """
        Private Sub Form_Load()
            Form2.Show
        End Sub
        """;

    [AvaloniaFact]
    public void Every_loaded_form_is_asked_before_any_unloads_and_then_the_program_ends()
    {
        using var made = new Made(Form("Form1", "Private Sub Form_Load()\nLoad Form3\nForm2.Show\nEnd Sub\n" + Says),
            Form("Form2", Says), Form("Form3", Says));

        made.MayEndNow().Should().BeFalse("the forms are asked first");

        made.Printed.Should().Equal("Form1 query 2", "Form3 query 2", "Form2 query 2", "Form1 unload", "Form3 unload", "Form2 unload");
        made.Ended.Should().BeTrue();
    }

    [AvaloniaFact]
    public void One_form_that_refuses_keeps_them_all_and_the_program_goes_on()
    {
        using var made = new Made(Form("Form1", OpensBoth + "\n" + Says), Form("Form2", """
            Private mAsked As Integer
            Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)
                mAsked = mAsked + 1
                Debug.Print "Form2 query " & UnloadMode
                Cancel = (mAsked = 1)
            End Sub
            Private Sub Command1_Click()
                Debug.Print "forms " & Forms.Count
            End Sub
            """));

        made.MayEndNow().Should().BeFalse();
        made.Click("Form2");

        made.Printed.Should().Equal("Form1 query 2", "Form2 query 2", "forms 2");
        made.Ended.Should().BeFalse();

        // The next request asks again.
        made.MayEndNow().Should().BeFalse();
        made.Ended.Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_refusal_in_Unload_comes_too_late()
    {
        using var made = new Made(Form("Form1", OpensBoth + "\n" + """
            Private Sub Form_Unload(Cancel As Integer)
                Debug.Print "Form1 unload"
                Cancel = 1
            End Sub
            """), Form("Form2", Says));

        made.MayEndNow().Should().BeFalse();

        made.Printed.Should().Equal("Form2 query 2", "Form1 unload", "Form2 unload");
        made.Ended.Should().BeTrue();
    }

    // Held up for nothing, Windows would name the program as the one that keeps it from restarting.
    [AvaloniaFact]
    public void A_program_with_no_code_for_it_ends_at_once()
    {
        using var made = new Made(Form("Form1", OpensBoth + "\nPrivate Sub Form_Terminate()\nDebug.Print \"terminate\"\nEnd Sub"), Form("Form2", ""));

        made.MayEndNow().Should().BeTrue();

        made.Printed.Should().BeEmpty();
        made.Ended.Should().BeFalse("the runner ends it, as before");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_question_is_asked_once_however_often_the_system_asks(bool yes)
    {
        using var made = new Made(Form("Form1", """
            Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)
                Debug.Print "query " & UnloadMode
                If MsgBox("Close?", vbYesNo) = vbNo Then Cancel = 1
                Debug.Print "answered"
            End Sub
            """));

        made.MayEndNow().Should().BeFalse();
        made.MayEndNow().Should().BeFalse();
        made.Boxes.Should().ContainSingle();
        made.Printed.Should().Equal("query 2");

        made.Answer(yes ? MessageBoxResult.Yes : MessageBoxResult.No);

        made.Printed.Should().Equal("query 2", "answered");
        made.Ended.Should().Be(yes);
    }

    [AvaloniaFact]
    public void No_form_is_asked_while_a_message_box_waits()
    {
        using var made = new Made(Form("Form1", Says + "\n" + """
            Private Sub Command1_Click()
                MsgBox "busy"
                Debug.Print "goes on"
            End Sub
            """));
        made.Click("Form1");

        made.MayEndNow().Should().BeFalse();
        made.Printed.Should().BeEmpty();

        made.Answer(MessageBoxResult.Ok);
        made.Printed.Should().Equal("goes on");
        made.Ended.Should().BeFalse("VB6 refuses, and doesn't come back to it");
    }

    [AvaloniaFact]
    public void A_modal_form_is_asked_like_the_rest()
    {
        using var made = new Made(Form("Form1", Says + "\n" + """
            Private Sub Command1_Click()
                Form2.Show vbModal
                Debug.Print "modal gone"
            End Sub
            """), Form("Form2", Says));
        made.Click("Form1");

        made.MayEndNow().Should().BeFalse();

        made.Printed.Should().Equal("Form1 query 2", "Form2 query 2", "Form1 unload", "Form2 unload");
        made.Ended.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData("QueryUnload(Cancel As Integer, UnloadMode As Integer)")]
    [InlineData("Unload(Cancel As Integer)")]
    public void An_error_there_is_shown_and_ends_the_program(string handler)
    {
        using var made = new Made(Form("Form1", OpensBoth + $"\nPrivate Sub Form_{handler}\nErr.Raise 5\nEnd Sub"),
            Form("Form2", "Private Sub Form_Unload(Cancel As Integer)\nDebug.Print \"went on\"\nEnd Sub"));

        made.MayEndNow().Should().BeFalse();
        made.Fatal.Should().ContainSingle().Which.Should().Contain("Run-time error '5'");
        made.Exits.Should().Be(0, "the message is still up");
        made.MayEndNow().Should().BeTrue("a program showing the error it ended on has nothing left to ask");

        made.CloseFatal();
        made.Exits.Should().Be(1);
        made.Printed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void End_there_ends_the_program_and_asks_no_other_form()
    {
        using var made = new Made(Form("Form1", OpensBoth + "\nPrivate Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)\nEnd\nEnd Sub"),
            Form("Form2", Says));
        var ends = 0;
        void OnEnd(Interpreter.BasicInterpreter interpreter) => ends++;
        Interpreter.BasicInterpreter.EndReached += OnEnd;
        try { made.MayEndNow().Should().BeFalse(); }
        finally { Interpreter.BasicInterpreter.EndReached -= OnEnd; }

        ends.Should().Be(1, "the runner ends the process there");
        made.Printed.Should().BeEmpty();
        made.MayEndNow().Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_program_that_starts_at_Sub_Main_is_asked_too()
    {
        using var made = new Made("Sub Main()\nForm1.Show\nEnd Sub", Form("Form1", Says));

        made.MayEndNow().Should().BeFalse();

        made.Printed.Should().Equal("Form1 query 2", "Form1 unload");
        made.Ended.Should().BeTrue();
    }

    // A game's loop runs as long as the program does. Left running, it would keep the process, and so the restart, waiting. This one
    // stops itself after a while, so a failure is a failure and not a test that never ends.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_loop_with_DoEvents_ends_with_the_program(bool startsAtSubMain)
    {
        const string loop = """
            Dim start As Single
            start = Timer
            Debug.Print "looping"
            Do While Timer - start < 10
                DoEvents
            Loop
            Debug.Print "after the loop"
            """;
        using var made = startsAtSubMain
            ? new Made("Sub Main()\nForm1.Show\n" + loop + "\nEnd Sub", Form("Form1", Says))
            : new Made(Form("Form1", Says + "\nPrivate Sub Command1_Click()\n" + loop + "\nEnd Sub"));
        if (!startsAtSubMain)
            made.Click("Form1");

        made.AskedInTheLoop.Should().BeFalse("the forms were asked while the loop ran");
        made.Printed.Should().Equal("looping", "Form1 query 2", "Form1 unload");
        made.Ended.Should().BeTrue();
    }

    // macOS calls a logout off at the first no, so only a form that may refuse holds it there.
    [AvaloniaTheory]
    [InlineData("Unload(Cancel As Integer)", true, false)]
    [InlineData("Unload(Cancel As Integer)", false, true)]
    [InlineData("QueryUnload(Cancel As Integer, UnloadMode As Integer)", false, false)]
    public void Where_a_first_no_is_final_only_QueryUnload_holds_the_system(string handler, bool holdForUnload, bool endsNow)
    {
        using var made = new Made(null, holdForUnload, Form("Form1", $"Private Sub Form_{handler}\nDebug.Print \"ran\"\nEnd Sub"));

        made.MayEndNow().Should().Be(endsNow);

        made.Printed.Should().Equal(endsNow ? [] : ["ran"]);
        made.Ended.Should().Be(!endsNow);
    }

    // A save question is often a form of the program's own.
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_modal_form_that_QueryUnload_opens_is_waited_for(int refuses)
    {
        using var made = new Made(Form("Form1", $"""
            Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)
                Form2.Show vbModal
                Debug.Print "decided"
                Cancel = {refuses}
            End Sub
            """), Form("Form2", """
            Private Sub Command1_Click()
                Unload Me
            End Sub
            """));

        made.MayEndNow().Should().BeFalse();
        made.MayEndNow().Should().BeFalse();
        made.Printed.Should().BeEmpty();
        made.Ended.Should().BeFalse("the form is waiting for its answer");

        made.Click("Form2");

        made.Printed.Should().Equal("decided");
        made.Ended.Should().Be(refuses == 0);
    }

    [AvaloniaFact]
    public void A_form_that_QueryUnload_leaves_open_goes_with_the_program()
    {
        using var made = new Made(Form("Form1", """
            Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)
                Form2.Show
            End Sub
            """), Form("Form2", ""));

        made.MayEndNow().Should().BeFalse();

        made.Ended.Should().BeTrue();
        made.OpenForms.Should().BeEmpty();
    }

    // What a program prints waits in memory until its file closes. A log that stays open is the usual case.
    [AvaloniaFact]
    public void A_file_left_open_is_whole_when_the_system_ends_a_program_with_nothing_to_ask()
    {
        var log = Path.GetTempFileName();
        try
        {
            using var made = new Made(Form("Form1", $"""
                Private Sub Form_Load()
                    Open "{log}" For Output As #1
                    Print #1, "kept"
                End Sub
                """));

            made.MayEndNow().Should().BeTrue();
            made.LeaveTheProcess();

            File.ReadAllText(log).Should().Be("kept" + "\r\n");
        }
        finally
        {
            File.Delete(log);
        }
    }

    [AvaloniaFact]
    public void A_file_left_open_is_whole_while_the_error_the_program_ended_on_is_shown()
    {
        var log = Path.GetTempFileName();
        try
        {
            using var made = new Made(Form("Form1", $"""
                Private Sub Command1_Click()
                    Open "{log}" For Output As #1
                    Print #1, "kept"
                    Err.Raise 5
                End Sub
                """));

            made.Click("Form1");

            made.Fatal.Should().ContainSingle();
            made.Exits.Should().Be(0, "the message is still up");
            File.ReadAllText(log).Should().Be("kept\r\n");
        }
        finally
        {
            File.Delete(log);
        }
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    private static (string Name, string Code) Form(string name, string code) => (name, code);

    /// <summary>A made program, run by the runner's own class with its message boxes and its exit in the test's hands.</summary>
    private sealed class Made : IDisposable
    {
        private readonly StandaloneRun runner;
        private readonly CancellationTokenSource cancel = new();
        private readonly Task run;
        private readonly List<Window> fatal = [];
        private readonly List<Window> windows = [];
        private readonly IDisposable watch;

        internal Made(params (string Name, string Code)[] forms) : this(null, forms) { }

        internal Made(string? main, params (string Name, string Code)[] forms) : this(main, true, forms) { }

        internal Made(string? main, bool holdForUnload, params (string Name, string Code)[] forms)
        {
            var project = new ProjectDefinition(VBProjectType.EXE, "Made");
            foreach (var (name, code) in forms)
            {
                var form = new FormDeserializer().Deserialize(project, ($"""
                    VERSION 5.00
                    Begin VB.Form {name}
                       Caption = "{name}"
                       ClientHeight = 1500
                       ClientWidth = 3000
                       Begin VB.CommandButton Command1
                          Caption = "Go"
                          Height = 495
                          Width = 1215
                       End
                    End
                    Attribute VB_Name = "{name}"

                    """ + code).ReplaceLineEndings("\r\n"), new Sink())!;
                project.AddForm(form);
            }
            if (main is null)
                project.StartupForm = project.Forms[0];
            else
            {
                var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
                module.UpdateCode(main.ReplaceLineEndings("\r\n"));
                project.AddModule(module);
                project.StartsAtSubMain = true;
            }
            watch = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
            VBDebugConsole.Output += Print;
            runner = new StandaloneRun(project, window =>
            {
                fatal.Add(window);
                var closed = new TaskCompletionSource();
                window.Closed += (_, _) => closed.TrySetResult();
                window.Show();
                return closed.Task;
            }, () => Exits++, key => key) { HoldForUnload = holdForUnload };
            run = runner.Run(cancel.Token);
            Pump();
        }

        internal List<string> Printed { get; } = [];

        // What the system was told when it asked inside the program's own loop, where a pump from outside never gets a turn.
        internal bool? AskedInTheLoop { get; private set; }

        private void Print(string line)
        {
            Printed.Add(line);
            if (line == "looping")
                Dispatcher.UIThread.Post(() => AskedInTheLoop = runner.MayEndNow(), DispatcherPriority.Background);
        }

        internal int Exits { get; private set; }
        internal bool Ended => run.IsCompleted;
        internal IEnumerable<string?> Fatal => fatal.Select(window => ((MessageBox)window.Content!).Text);
        internal IReadOnlyList<Window> Boxes => windows.Where(window => window is { IsVisible: true, Content: MessageBox }).ToList();

        internal IEnumerable<string?> OpenForms => windows.OfType<VBFormRuntime>().Where(window => window.IsVisible).Select(window => window.Title);

        internal bool MayEndNow()
        {
            var now = runner.MayEndNow();
            Pump();
            return now;
        }

        internal void Click(string form)
        {
            windows.OfType<VBFormRuntime>().Last(window => window.Title == form).GetLogicalDescendants().OfType<Button>().First()
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
        }

        internal void Answer(MessageBoxResult result)
        {
            var label = result.ToString();
            Boxes.Should().ContainSingle().Which.GetLogicalDescendants().OfType<Button>()
                .Single(button => string.Equals(button.Content?.ToString()?.Replace("_", ""), label, StringComparison.OrdinalIgnoreCase))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
        }

        internal void CloseFatal()
        {
            fatal.Single().Close();
            Pump();
        }

        // The runner disposes its run as the process exits (App.axaml.cs).
        internal void LeaveTheProcess() => runner.Dispose();

        private static void Pump()
        {
            for (var i = 0; i < 20; i++)
                Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            VBDebugConsole.Output -= Print;
            watch.Dispose();
            cancel.Cancel();
            Pump();
            runner.Dispose();
            foreach (var window in fatal)
                window.Close();
            Pump();
            cancel.Dispose();
        }
    }
}
