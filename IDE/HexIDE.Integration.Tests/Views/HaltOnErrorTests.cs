using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A run-time error nothing handles halts the program at the statement that raised it, as VB6's IDE does (#1011). Each
/// case runs through the IDE's own F5 path, with a stand-in for the IDE's dialog that holds the halt until the test
/// answers it, as a person would.
/// </summary>
/// <remarks>
/// Measured (vb6-fidelity-oracle/an-unhandled-run-time-error.md, <em>An unhandled run-time error</em>): the dialog offers End and Debug; nothing runs
/// behind it; Debug breaks at the faulting statement with its procedure live; Continue runs that statement again, all of
/// it; End raises no Unload or Terminate. A handler in the code that raised an event never sees the event's error.
/// </remarks>
public class HaltOnErrorTests
{
    private const string Caption = "HaltOnErrorTests";

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private static readonly string Header =
        "VERSION 5.00\r\n"
      + "Begin VB.Form Form1 \r\n"
      + $"   Caption         =   \"{Caption}\"\r\n"
      + "   ClientHeight    =   3000\r\n"
      + "   ClientWidth     =   4000\r\n"
      + "   Begin VB.CommandButton Command1 \r\n"
      + "      Caption         =   \"Command1\"\r\n"
      + "      Height          =   495\r\n"
      + "      Left            =   120\r\n"
      + "      Top             =   120\r\n"
      + "      Width           =   1215\r\n"
      + "   End\r\n"
      + "   Begin VB.TextBox Text1 \r\n"
      + "      Height          =   375\r\n"
      + "      Left            =   120\r\n"
      + "      Top             =   840\r\n"
      + "      Width           =   1215\r\n"
      + "   End\r\n"
      + "   Begin VB.Timer Timer1 \r\n"
      + "      Enabled         =   0   'False\r\n"
      + "      Interval        =   1000\r\n"
      + "      Left            =   2400\r\n"
      + "      Top             =   840\r\n"
      + "   End\r\n"
      + "End\r\n"
      + "Attribute VB_Name = \"Form1\"\r\n";

    // A ticking Timer, for every case that asks whether anything runs behind a wait.
    private const string Ticker = """
        Private ticks As Integer
        Private Sub Timer1_Timer()
            ticks = ticks + 1
            Debug.Print "tick " & ticks
        End Sub
        """;

    private sealed class Run : IDisposable
    {
        public required ProjectDefinition Project { get; init; }
        public required ProjectRunnerService Runner { get; init; }
        public required DebugController Controller { get; init; }
        public VBFormRuntime? Window { get; init; }
        public required List<string> Printed { get; init; }
        public required List<string> Failed { get; init; }
        public required List<string> Halts { get; init; }
        public required List<ErrorLocation?> Places { get; init; }
        public required List<ResumeRefusal> Refusals { get; init; }
        public required Queue<TaskCompletionSource<bool>> Pending { get; init; }
        public required Action Detach { get; init; }

        public void Click(string name) => Window!.GetLogicalDescendants().OfType<VBCommandButton>()
            .Single(b => VBProps.GetName(b) == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        public void Tick() => Window!.ExecuteTimer("Timer1_Timer");

        /// <summary>Answer the oldest halt's dialog: Debug, or End.</summary>
        public void Answer(bool debug)
        {
            Pending.Should().NotBeEmpty("a halt is waiting on its dialog");
            Pending.Dequeue().SetResult(debug);
            Pump();
        }

        public void Dispose()
        {
            Detach();
            while (Pending.Count > 0)
                Pending.Dequeue().TrySetResult(false);
            Runner.EndProject();
            Pump();
        }
    }

    private static Run Start(string formCode, params (string Name, ModuleKind Kind, string Code)[] modules) =>
        Start(formCode, subMain: false, modules);

    private static Run Start(string formCode, bool subMain, params (string Name, ModuleKind Kind, string Code)[] modules)
        => Start(formCode, subMain, ErrorTrapping.BreakOnUnhandledErrors, modules);

    private static Run Start(string formCode, bool subMain, ErrorTrapping errorTrapping, params (string Name, ModuleKind Kind, string Code)[] modules)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, Header + formCode.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        foreach (var (name, kind, code) in modules)
        {
            var module = new ModuleDefinition(project, name, kind);
            module.UpdateCode(code.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }
        project.StartsAtSubMain = subMain;

        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.ProjectRunner.StartupFormFailedToLoad" => "Form '{0}' failed: {1}",
            var key => key + ": {0}",
        });
        var controller = new DebugController { TimeSliceMs = -1 };
        var runner = TestRunners.WithInterpreter(
            Substitute.For<IEventBus>(), Substitute.For<IWindowManager>(), Substitute.For<IProjectManager>(),
            localization, controller, Substitute.For<IBreakpointService>(), new WatchService(), new RunScope());

        // The IDE's dialog, held until the test answers it. End ends the run, as the IDE's does.
        var halts = new List<string>();
        var places = new List<ErrorLocation?>();
        var refusals = new List<ResumeRefusal>();
        controller.ResumeRefused += refusals.Add;
        var pending = new Queue<TaskCompletionSource<bool>>();
        runner.HaltHost = async failure =>
        {
            halts.Add(failure.Text);
            places.Add(failure.Location);
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending.Enqueue(answer);
            var debug = await answer.Task;
            if (!debug && runner.CanEndProject)
                runner.EndProject();
            return debug;
        };

        VBFormRuntime? window = null;
        using var opened = Avalonia.Controls.Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((w, _) =>
        {
            if (w.Title == Caption)
                window = w;
        });
        var printed = new List<string>();
        var failed = new List<string>();
        Action<string> print = printed.Add;
        VBDebugConsole.Output += print;
        runner.StartFailed += failed.Add;
        runner.RunFailed += failed.Add;
        runner.ErrorTrapping = errorTrapping;
        runner.RunProject(project);
        Pump();
        return new Run
        {
            Project = project,
            Runner = runner,
            Controller = controller,
            Window = window,
            Printed = printed,
            Failed = failed,
            Halts = halts,
            Places = places,
            Refusals = refusals,
            Pending = pending,
            Detach = () => VBDebugConsole.Output -= print,
        };
    }

    // #1070, docs/vb6-fidelity-oracle/the-error-trapping-option.md: G1, G2 and G3.
    [AvaloniaTheory]
    [InlineData("G1", ErrorTrapping.BreakOnAllErrors)]
    [InlineData("G2", ErrorTrapping.BreakOnAllErrors)]
    [InlineData("G3", ErrorTrapping.BreakOnAllErrors)]
    [InlineData("G3", ErrorTrapping.BreakInClassModule)]
    public void Error_trapping_halts_and_Continue_retries(string program, ErrorTrapping mode)
    {
        var code = ErrorTrappingProgram(program);
        using var run = Start("", true, mode, ("Module1", ModuleKind.StandardModule, code),
            ("Class1", ModuleKind.ClassModule, FailingClass));
        run.Halts.Should().HaveCount(1);
        run.Answer(debug: true);
        var stop = run.Controller.CurrentStop!.Value;
        stop.Module.Should().Be(program == "G3" ? "Class1" : "Module1");
        var fault = FormCodeText.WholeFile(run.Project.Modules.Single(m => m.Name == stop.Module));
        var marker = program == "G3" ? "z = 1" : "x = 1";
        var lines = fault.ReplaceLineEndings("\n").Split('\n').ToList();
        var start = program == "G3" ? 0 : lines.FindIndex(l => l.Contains("Private Sub " + program));
        stop.Line.Should().Be(lines.FindIndex(start, l => l.Contains(marker)) + 1);
        run.Controller.Continue();
        Pump();
        run.Halts.Should().HaveCount(2);
        run.Printed.Should().NotContain(p => p.Contains("after") || p.Contains("handler"));
        run.Failed.Should().BeEmpty();
    }

    private const string FailingClass = """
        Public Sub Fail()
            Dim z As Long
            Debug.Print "in fail"
            z = 1 \ z
            Debug.Print "fail after"
        End Sub
        """;

    private static string ErrorTrappingProgram(string program) => $$"""
        Private zero As Long
        Private x As Long
        Public Sub Main()
            {{program}}
        End Sub
        Private Sub G1()
            On Error Resume Next
            Debug.Print "g1 start"
            x = 1 \ zero
            Debug.Print "g1 after, err " & Err.Number
        End Sub
        Private Sub G2()
            On Error GoTo h2
            Debug.Print "g2 start"
            x = 1 \ zero
            Debug.Print "g2 after"
            Exit Sub
        h2:
            Debug.Print "g2 handler " & Err.Number
        End Sub
        Private Sub G3()
            Dim c As Class1
            Set c = New Class1
            On Error GoTo h3
            Debug.Print "g3 call"
            c.Fail
            Debug.Print "g3 after"
            Exit Sub
        h3:
            Debug.Print "g3 handler " & Err.Number
        End Sub
        """;

    [AvaloniaTheory]
    [InlineData("G1", "g1 after, err 11")]
    [InlineData("G2", "g2 handler 11")]
    [InlineData("G3", "g3 handler 11")]
    public void Unhandled_default_keeps_main_programs_results(string program, string expected)
    {
        using var run = Start("", true, ("Module1", ModuleKind.StandardModule, ErrorTrappingProgram(program)),
            ("Class1", ModuleKind.ClassModule, FailingClass));
        run.Halts.Should().BeEmpty();
        run.Printed.Should().Contain(expected);
        run.Failed.Should().BeEmpty();
    }

    // #1070: unmeasured shapes deliberately preserve today's handling, not claims about VB6.
    [AvaloniaTheory]
    [InlineData(ErrorTrapping.BreakInClassModule, "own")]
    [InlineData(ErrorTrapping.BreakOnAllErrors, "own")]
    [InlineData(ErrorTrapping.BreakOnAllErrors, "formOwn")]
    [InlineData(ErrorTrapping.BreakInClassModule, "classCaller")]
    [InlineData(ErrorTrapping.BreakInClassModule, "longChain")]
    [InlineData(ErrorTrapping.BreakInClassModule, "form")]
    [InlineData(ErrorTrapping.BreakInClassModule, "standard")]
    public void Unmeasured_shapes_keep_their_handler(ErrorTrapping mode, string shape)
    {
        const string handler = "On Error GoTo handled";
        const string tail = "Exit Sub\nhandled:\n    Debug.Print \"handled \" & Err.Number\nEnd Sub";
        var mainCall = shape is "form" or "formOwn" ? "Form1.Fail" : shape == "standard" ? "Class1.Fail" : "Dim c As Class1\n    Set c = New Class1\n    c.Fail";
        var main = "Sub Main()\n    " + handler + "\n    " + mainCall + "\n" + tail;
        var own = shape == "own";
        var nested = shape is "classCaller" or "longChain";
        var body = nested ? "Dim b As ClassB\n    Set b = New ClassB\n    b.Fail" : "Dim z As Long\n    z = 1 \\ z";
        var classCode = "Public Sub Fail()\n    " + (own || shape == "classCaller" ? handler + "\n    " : "") + body + "\n" + tail;
        var formCode = shape == "formOwn" ? classCode.Replace("Public Sub Fail()", "Public Sub Fail()\n    " + handler) : classCode;
        using var run = Start(formCode, true, mode,
            ("Module1", ModuleKind.StandardModule, main),
            ("Class1", shape == "standard" ? ModuleKind.StandardModule : ModuleKind.ClassModule, classCode),
            ("ClassB", ModuleKind.ClassModule, FailingClass));
        run.Halts.Should().BeEmpty();
        run.Printed.Should().Equal(nested ? new[] { "in fail", "handled 11" } : new[] { "handled 11" });
        run.Failed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Class_module_setting_halts_for_a_form_direct_caller()
    {
        // c1: docs/vb6-fidelity-oracle/an-unhandled-run-time-error.md.
        using var run = Start("""
            Private Sub Command1_Click()
                On Error GoTo handled
                Dim c As Class1
                Set c = New Class1
                c.Fail
                Exit Sub
            handled:
                Debug.Print "handled " & Err.Number
            End Sub
            """, ("Class1", ModuleKind.ClassModule, FailingClass));
        run.Runner.ErrorTrapping = ErrorTrapping.BreakInClassModule;
        run.Click("Command1");
        Pump();
        run.Halts.Should().HaveCount(1);
        run.Answer(debug: true);
        run.Controller.CurrentStop!.Value.Module.Should().Be("Class1");
        run.Controller.Continue();
        Pump();
        run.Halts.Should().HaveCount(2);
        run.Printed.Should().Equal("in fail");
        run.Failed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Error_trapping_changes_apply_during_a_run()
    {
        using var run = Start("""
            Private Sub Command1_Click()
                On Error GoTo handled
                Dim c As Class1
                Set c = New Class1
                c.Fail
                Exit Sub
            handled:
                Debug.Print "handled " & Err.Number
            End Sub
            """, ("Class1", ModuleKind.ClassModule, FailingClass));
        run.Controller.ErrorTrapping.Should().Be(ErrorTrapping.BreakOnUnhandledErrors);
        run.Runner.ErrorTrapping = ErrorTrapping.BreakInClassModule;
        run.Click("Command1");
        Pump();
        run.Halts.Should().HaveCount(1);
        run.Answer(debug: true);
        run.Controller.CurrentStop!.Value.Module.Should().Be("Class1");
        run.Controller.ErrorTrapping.Should().Be(ErrorTrapping.BreakInClassModule);
    }

    // The file line of the code line holding marker: the form's header comes first, as the code window counts.
    private static int LineOf(string formCode, string marker) => LineOfFile(Header + formCode, marker);

    private static int LineOfFile(string text, string marker)
    {
        var index = text.ReplaceLineEndings("\n").Split('\n').ToList().FindIndex(l => l.Contains(marker));
        index.Should().BeGreaterThanOrEqualTo(0, $"the code holds '{marker}'");
        return index + 1;
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }

    // #833's in-bounds translation of the measured Compile On Demand break:
    // docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md.
    // The walk reaches the statement after printing "before", rather than compiling at procedure entry.
    [AvaloniaTheory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void A_compile_error_halts_and_Continue_meets_it_again(int nesting, bool resumeNext)
    {
        var code = $$"""
            Private Sub Command1_Click()
                {{(resumeNext ? "On Error Resume Next" : "")}}
                Debug.Print "before"
                {{(nesting == 1 ? "If True Then" : "")}}
                {{(nesting == 2 ? "If True Then NoSuchSub" : "NoSuchSub")}}
                {{(nesting == 1 ? "End If" : "")}}
                Debug.Print "after"
            End Sub
            """;
        using var run = Start(code);

        run.Click("Command1");
        Pump();
        run.Halts.Should().ContainSingle().Which.Should().Contain("Sub or Function not defined");
        run.Printed.Should().Equal("before");
        run.Answer(debug: true);
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Form1", LineOf(code, "NoSuchSub")));
        run.Controller.Continue();
        Pump();
        run.Halts.Should().HaveCount(2);
        run.Printed.Should().Equal("before");
        run.Answer(debug: false);
        run.Runner.IsRunning.Should().BeFalse();
        run.Failed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void End_from_a_compile_error_halt_ends_the_run()
    {
        using var run = Start("""
            Private Sub Command1_Click()
                NoSuchSub
                Debug.Print "after"
            End Sub
            """);
        run.Click("Command1");
        Pump();
        run.Halts.Should().ContainSingle();
        run.Answer(debug: false);
        run.Runner.IsRunning.Should().BeFalse();
        run.Printed.Should().BeEmpty();
        run.Failed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_compile_error_in_Sub_Main_halts()
    {
        using var run = Start("", subMain: true, ("Module1", ModuleKind.StandardModule, """
            Public Sub Main()
                Debug.Print "before"
                NoSuchSub
                Debug.Print "after"
            End Sub
            """));
        run.Halts.Should().ContainSingle().Which.Should().Contain("Sub or Function not defined");
        run.Printed.Should().Equal("before");
        run.Answer(debug: true);
        // ModuleDefinition adds its Attribute header, so the call is whole-file line 4.
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Module1", 4));
        run.Controller.Continue();
        Pump();
        run.Halts.Should().HaveCount(2);
        run.Answer(debug: false);
        run.Runner.IsRunning.Should().BeFalse();
        run.Printed.Should().Equal("before");
    }

    private const string StrayEndIf = "Compile error:\n\nEnd If without block If";

    private static async Task TickFromTimer(Run run)
    {
        run.Window.Should().NotBeNull();
        var window = run.Window!;
        var timer = window.GetLogicalDescendants().OfType<VBTimer>().Single();
        var previousHalts = run.Halts.Count;
        var dispatched = false;
        void Finished(VBWindowContext context)
        {
            if (ReferenceEquals(context, window.Context))
                dispatched = true;
        }

        VBWindowContext.TimerEventFinished += Finished;
        try
        {
            timer.Interval = 1;
            timer.IsEnabled = true;
            using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (run.Halts.Count == previousHalts && !dispatched)
                await Task.Delay(1, timeout.Token);
        }
        finally
        {
            timer.IsEnabled = false;
            VBWindowContext.TimerEventFinished -= Finished;
        }
    }

    // #7204, case A in docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md.
    [AvaloniaFact]
    public async Task A_timer_halts_on_the_declaration_of_its_broken_handler()
    {
        const string code = """
            Private Sub Form_Load()
                Debug.Print "load"
                GoodInForm
            End Sub
            Private Sub GoodInForm()
                Debug.Print "goodform"
            End Sub
            Private Sub Timer1_Timer()
                Debug.Print "tick"
                End If
            End Sub
            """;
        using var run = Start(code);
        run.Printed.Should().Equal("load", "goodform");

        await TickFromTimer(run);
        if (run.Pending.Count > 0)
            run.Answer(debug: true);
        var declaration = LineOf(code, "Sub Timer1_Timer");
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Form1", declaration)
        {
            EditableLines = new EditableLineRange(declaration + 1, declaration + 2, true),
        });
        run.Halts.Should().ContainSingle().Which.ReplaceLineEndings("\n").Should().Be(StrayEndIf);
        run.Places.Should().Equal(new ErrorLocation("Form1", LineOf(code, "End If")));
        run.Printed.Should().Equal("load", "goodform");
        run.Controller.GetCallStack()[0].ProcName.Should().Be("Timer1_Timer");
        run.Controller.GetLocals()!.Locals.Should().BeEmpty();
        for (var line = declaration; line <= declaration + 3; line++)
            run.Controller.SetNextStatement("Form1", line).Should().BeFalse();

        run.Controller.Continue();
        Pump();
        run.Halts.Should().HaveCount(2);
        run.Printed.Should().Equal("load", "goodform");
        run.Answer(debug: false);
        run.Runner.IsRunning.Should().BeFalse();
        run.Failed.Should().BeEmpty();
    }

    // #7204, case B, same oracle page.
    [AvaloniaFact]
    public async Task A_good_sibling_in_a_standard_module_runs_before_the_bad_one_halts()
    {
        using var run = Start("""
            Private Sub Form_Load()
                Debug.Print "load"
                GoodInMod
            End Sub
            Private Sub Timer1_Timer()
                Debug.Print "tick before"
                BadInMod
                Debug.Print "tick after"
            End Sub
            """, ("Helpers", ModuleKind.StandardModule, """
            Public Sub GoodInMod()
                Debug.Print "goodmod"
            End Sub
            Public Sub BadInMod()
                Debug.Print "in bad"
                End If
            End Sub
            """));
        run.Printed.Should().Equal("load", "goodmod");

        await TickFromTimer(run);
        run.Halts.Should().ContainSingle().Which.ReplaceLineEndings("\n").Should().Be(StrayEndIf);
        run.Printed.Should().Equal("load", "goodmod", "tick before");
        run.Answer(debug: true);
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Helpers", 5)
        {
            EditableLines = new EditableLineRange(6, 7, true),
        });
    }

    // #7204, cases C and D, same oracle page. Continue and Step Into revisit the halt without repeating argument evaluation.
    [AvaloniaFact]
    public async Task Continuing_or_stepping_from_a_deferred_error_does_not_evaluate_arguments_again()
    {
        using var run = Start("""
            Private Sub Timer1_Timer()
                BadArg Side("x")
            End Sub
            """, ("Helpers", ModuleKind.StandardModule, """
            Public Function Side(ByVal v As String) As String
                Debug.Print "arg " & v
                Side = v
            End Function
            Public Sub BadArg(ByVal v As String)
                Debug.Print "in bad"
                End If
            End Sub
            """));

        await TickFromTimer(run);
        run.Halts.Should().HaveCount(1);
        run.Printed.Should().Equal("arg x");

        run.Answer(debug: true);
        run.Controller.Continue();
        Pump();
        run.Halts.Should().HaveCount(2);
        run.Printed.Should().Equal("arg x");

        run.Answer(debug: true);
        run.Controller.StepInto();
        Pump();
        run.Halts.Should().HaveCount(3);
        run.Printed.Should().Equal("arg x");
    }

    private const string BadArgTimer = """
        Private Sub Timer1_Timer()
            Timer1.Enabled = False
            BadArg Side("x")
            Debug.Print "tick after"
        End Sub
        """;

    private const string BadArgModule = """
        Public Function Side(ByVal v As String) As String
            Debug.Print "arg " & v
            Side = v
        End Function
        Public Sub BadArg(ByVal v As String)
            Debug.Print "in bad " & v
            End If
            Debug.Print "after"
        End Sub
        """;

    private static Run StartBadArg(string code = BadArgModule) =>
        Start(BadArgTimer, ("Helpers", ModuleKind.StandardModule, code));

    private static void BlankStrayEndIf(ModuleDefinition module) =>
        module.UpdateCode(module.Code.Replace("    End If", ""));

    // #7312, case C in docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md.
    [AvaloniaFact]
    public async Task A_fixed_deferred_procedure_runs_with_the_arguments_already_evaluated()
    {
        using var run = StartBadArg();
        await TickFromTimer(run);
        run.Printed.Should().Equal("arg x");
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        var declaration = LineOfFile(FormCodeText.WholeFile(module), "Sub BadArg");
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Helpers", declaration)
        {
            EditableLines = new EditableLineRange(declaration + 1, declaration + 3, true),
        });

        BlankStrayEndIf(module);
        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        run.Printed.Should().Equal("arg x", "in bad x", "after", "tick after");
        run.Failed.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_code_window_allows_a_deferred_fix_and_prompts_for_an_edit_during_step_out(bool stepOut)
    {
        using var run = StartBadArg();
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        var windowManager = Substitute.For<IWindowManager>();
        windowManager.TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.OkCancel,
            Arg.Any<MessageBoxIcon>(), Arg.Any<Window?>()).Returns(Task.FromResult(MessageBoxResult.Cancel));
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        using var vm = new CodeEditorViewModel(windowManager, Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), new EventBus(), Substitute.For<ILspClient>(),
            settings, Substitute.For<IStatusBarService>(), new HexIDE.Bookmarks.BookmarkService(),
            new BreakpointService(), run.Controller, new RunScope { RunningProject = run.Project },
            Substitute.For<ILocalizationService>()).Initialize(module);
        var view = new CodeEditorView { DataContext = vm };
        var window = new Window { Content = view, Width = 1200, Height = 800 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var editor = view.FindControl<AvaloniaEdit.TextEditor>("TextEditor")!;
            editor.TextArea.Focus();
            var badLine = vm.Document.GetLineByNumber(LineOfFile(vm.Document.Text, "End If"));
            editor.Select(badLine.Offset, badLine.TotalLength);
            editor.TextArea.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete });
            Dispatcher.UIThread.RunJobs();

            windowManager.ReceivedCalls().Should().NotContain(call =>
                call.GetMethodInfo().Name == nameof(IWindowManager.TaskModalMessageBox));
            module.Code.Should().NotContain("End If");
            if (stepOut)
            {
                run.Runner.StepOutProject();
                run.Controller.State.Should().Be(DebugState.Running);
                run.Controller.CurrentStop.Should().BeNull();
                editor.CaretOffset = vm.Document.Text.IndexOf("Debug.Print \"after\"", StringComparison.Ordinal);
                editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "'" });
                await windowManager.Received(1).TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string?>(),
                    MessageBoxButtons.OkCancel, Arg.Any<MessageBoxIcon>(), Arg.Any<Window?>());
            }
            else
            {
                run.Controller.Continue();
            }
            Pump();

            run.Halts.Should().ContainSingle();
            run.Printed.Should().Equal(stepOut ? ["arg x", "in bad x", "after"] : ["arg x", "in bad x", "after", "tick after"]);
            run.Failed.Should().BeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task An_accepted_fix_clears_the_runs_note_after_a_refusal_cleared_the_range()
    {
        using var run = StartBadArg();
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        var original = module.Code;
        module.UpdateCode(original.Replace("Side = v", "Side = \"changed\""));
        run.Runner.ContinueProject();
        Pump();

        run.Refusals.Should().ContainSingle();
        run.Controller.State.Should().Be(DebugState.Paused);
        run.Controller.CurrentStop!.Value.EditableLines.Should().BeNull();
        run.Runner.CodeEditNote().Should().Contain("P.Helpers");

        module.UpdateCode(original.Replace("    End If", ""));
        run.Runner.ContinueProject();
        Pump();

        run.Printed.Should().Equal("arg x", "in bad x", "after", "tick after");
        run.Runner.CodeEditNote().Should().BeNull("the interpreter took the corrected module");
    }

    [AvaloniaFact]
    public async Task Deleting_a_line_in_the_last_procedure_uses_the_new_error_line()
    {
        using var run = StartBadArg(BadArgModule.Replace("    Debug.Print \"after\"", "    Debug.Print \"after\"\n    Err.Raise 5"));
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        module.UpdateCode(module.Code.Replace("    End If\r\n", ""));
        run.Controller.Continue();
        Pump();

        run.Printed.Should().Equal("arg x", "in bad x", "after");
        run.Halts.Should().HaveCount(2);
        run.Places[1].Should().Be(new ErrorLocation("Helpers", LineOfFile(FormCodeText.WholeFile(module), "Err.Raise 5")));
    }

    [AvaloniaTheory]
    [InlineData("\nPublic Sub Later()\nEnd Sub")]
    [InlineData("\nPrivate Declare Sub Later Lib \"later.dll\" ()")]
    public async Task Deleting_a_line_above_another_callable_declaration_does_not_take_the_fix(string following)
    {
        using var run = StartBadArg(BadArgModule + "\n" + following);
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        module.UpdateCode(module.Code.Replace("    End If\r\n", ""));
        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        run.Refusals.Should().ContainSingle().Which.Reason.Should()
            .Be("The edit changes text or line positions outside the deferred procedure's body.");
        run.Printed.Should().Equal("arg x");
    }

    // "Loop without Do" was measured in docs/vb6-fidelity-oracle/what-make-says-for-a-syntax-error-or-an-unbalanced-block.md.
    [AvaloniaFact]
    public async Task A_still_broken_edit_shows_its_own_error_and_can_be_fixed_again()
    {
        using var run = StartBadArg();
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        module.UpdateCode(module.Code.Replace("End If", "Loop"));
        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        var refusal = run.Refusals.Should().ContainSingle().Which;
        refusal.Reason.ReplaceLineEndings("\n").Should().Be("Compile error:\n\nLoop without Do");
        var declaration = LineOfFile(FormCodeText.WholeFile(module), "Sub BadArg");
        refusal.Module.Should().Be("Helpers");
        refusal.Line.Should().Be(declaration);
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Helpers", declaration)
        {
            EditableLines = new EditableLineRange(declaration + 1, declaration + 3, true),
        });
        module.UpdateCode(module.Code.Replace("    Loop", ""));
        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        run.Printed.Should().Equal("arg x", "in bad x", "after", "tick after");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Editing_a_sibling_does_not_take_the_fix(bool alsoFixBody)
    {
        using var run = StartBadArg();
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        var edit = module.Code.Replace("Side = v", "Side = \"changed\"");
        module.UpdateCode(alsoFixBody ? edit.Replace("    End If", "") : edit);
        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        run.Refusals.Should().ContainSingle().Which.Reason.Should()
            .Be("The edit changes text or line positions outside the deferred procedure's body.");
        run.Printed.Should().Equal("arg x");
    }

    // Case A supplies the form and halt. The edit and resume also exercise the whole-file comparison (#7312).
    [AvaloniaFact]
    public async Task A_form_handler_is_fixed_against_its_whole_file()
    {
        using var run = Start("""
            Private Sub Form_Load()
                Debug.Print "load"
                GoodInForm
            End Sub
            Private Sub GoodInForm()
                Debug.Print "goodform"
            End Sub
            Private Sub Timer1_Timer()
                Debug.Print "tick"
                End If
            End Sub
            """);
        await TickFromTimer(run);
        run.Answer(debug: true);
        var form = run.Project.Forms.Single();
        form.UpdateCode(form.Code.Replace("    End If", ""));
        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        run.Printed.Should().Equal("load", "goodform", "tick");
    }

    [AvaloniaFact]
    public async Task A_second_call_uses_the_same_rebuilt_procedure()
    {
        using var run = StartBadArg();
        await TickFromTimer(run);
        run.Answer(debug: true);
        BlankStrayEndIf(run.Project.Modules.Single());
        run.Controller.Continue();
        Pump();
        run.Halts.Should().ContainSingle();
        await TickFromTimer(run);

        run.Halts.Should().ContainSingle();
        run.Printed.Should().Equal("arg x", "in bad x", "after", "tick after", "arg x", "in bad x", "after", "tick after");
    }

    // The #7312 debugger contract. Where VB6 steps after a repair is unmeasured.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Stepping_after_a_fix_stops_at_the_first_statement(bool stepInto)
    {
        using var run = StartBadArg();
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        BlankStrayEndIf(module);
        if (stepInto)
            run.Controller.StepInto();
        else
            run.Controller.StepOver();
        Pump();

        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.Step, "Helpers",
            LineOfFile(FormCodeText.WholeFile(module), "Debug.Print \"in bad")));
        run.Printed.Should().Equal("arg x");
        run.Halts.Should().ContainSingle();
    }

    // The #7312 debugger contract: the fixed call skips the whole entry boundary, so a breakpoint on the declaration the
    // halt stood on doesn't stop it a second time. A later call stops there as on any procedure.
    [AvaloniaFact]
    public async Task Continuing_after_a_fix_passes_a_breakpoint_on_the_declaration_once()
    {
        using var run = StartBadArg();
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        var declaration = LineOfFile(FormCodeText.WholeFile(module), "Sub BadArg");
        run.Controller.SetBreakpoints("Helpers", [declaration]);
        BlankStrayEndIf(module);
        run.Controller.Continue();
        Pump();

        run.Controller.State.Should().NotBe(DebugState.Paused);
        run.Printed.Should().Equal("arg x", "in bad x", "after", "tick after");

        var timer = run.Window!.GetLogicalDescendants().OfType<VBTimer>().Single();
        timer.Interval = 1;
        timer.IsEnabled = true;
        using (var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(5)))
            while (run.Controller.State != DebugState.Paused)
                await Task.Delay(1, timeout.Token);
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.Breakpoint, "Helpers", declaration));
        run.Printed.Should().Equal("arg x", "in bad x", "after", "tick after", "arg x");

        run.Controller.SetBreakpoints("Helpers", []);
        run.Controller.Continue();
        Pump();
        run.Halts.Should().ContainSingle();
        run.Printed.Should().Equal("arg x", "in bad x", "after", "tick after", "arg x", "in bad x", "after", "tick after");
    }

    [AvaloniaFact]
    public async Task A_second_deferred_procedure_can_be_fixed_after_the_first()
    {
        using var run = Start("""
            Private Sub Timer1_Timer()
                BadOne
                BadTwo
            End Sub
            """, ("Helpers", ModuleKind.StandardModule, """
            Public Sub BadOne()
                Debug.Print "one"
                End If ' one
            End Sub
            Public Sub BadTwo()
                Debug.Print "two"
                End If ' two
            End Sub
            """));
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        module.UpdateCode(module.Code.Replace("End If ' one", ""));
        run.Controller.Continue();
        Pump();

        run.Printed.Should().Equal("one");
        run.Answer(debug: true);
        var declaration = LineOfFile(FormCodeText.WholeFile(module), "Sub BadTwo");
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Helpers", declaration)
        {
            EditableLines = new EditableLineRange(declaration + 1, declaration + 2, true),
        });
        module.UpdateCode(module.Code.Replace("End If ' two", ""));
        run.Controller.Continue();
        Pump();

        run.Halts.Should().HaveCount(2);
        run.Printed.Should().Equal("one", "two");
    }

    [AvaloniaFact]
    public async Task An_edit_that_splits_the_body_into_two_procedures_is_refused()
    {
        using var run = StartBadArg();
        await TickFromTimer(run);
        run.Answer(debug: true);
        var module = run.Project.Modules.Single();
        module.UpdateCode(module.Code.Replace("    End If", "End Sub\r\nPublic Sub Extra()"));
        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        run.Refusals.Should().ContainSingle().Which.Reason.Should()
            .Be("The edited body no longer belongs to a single deferred procedure.");
        run.Printed.Should().Equal("arg x");
    }

    // F5 measurements in #5236: docs/vb6-fidelity-oracle/what-make-says-for-a-syntax-error-or-an-unbalanced-block.md.
    // #830 measured Form_Load; #7204 applies the same entry rule to Form_Initialize.
    [AvaloniaTheory]
    [InlineData("If Then")]
    [InlineData("x = 1 +")]
    [InlineData("If x = 1")]
    [InlineData("Dim y As")]
    [InlineData("If Then", "Form_Initialize")]
    public void Malformed_startup_handler_reports_syntax_error_on_the_bad_line(string statement, string handler = "Form_Load")
    {
        var code = $$"""
            Private Sub {{handler}}()
                Debug.Print "load"
                {{statement}}
            End Sub
            """;
        var opened = new List<Window>();
        using var watching = Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((window, _) => opened.Add(window));
        using var run = Start(code);

        run.Runner.IsRunning.Should().BeTrue();
        run.Halts.Should().ContainSingle().Which.ReplaceLineEndings("\n").Should().Be("Compile error:\n\nSyntax error");
        run.Places.Should().Equal(new ErrorLocation("Form1", LineOf(code, statement)));
        run.Printed.Should().BeEmpty();
        run.Answer(debug: true);
        var declaration = LineOf(code, "Sub " + handler);
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Form1", declaration)
        {
            EditableLines = new EditableLineRange(declaration + 1, declaration + 2, true),
        });
        run.Controller.Continue();
        Pump();
        run.Halts.Should().HaveCount(2);
        run.Answer(debug: false);
        run.Runner.IsRunning.Should().BeFalse();
        run.Failed.Should().BeEmpty();
        opened.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_malformed_Sub_Main_halts_the_started_run()
    {
        using var run = Start("", subMain: true, ("Module1", ModuleKind.StandardModule, """
            Public Sub Main()
                Debug.Print "main"
                If Then
            End Sub
            """));

        run.Runner.IsRunning.Should().BeTrue();
        run.Halts.Should().ContainSingle().Which.ReplaceLineEndings("\n").Should().Be("Compile error:\n\nSyntax error");
        run.Printed.Should().BeEmpty();
        run.Answer(debug: true);
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Module1", 2)
        {
            EditableLines = new EditableLineRange(3, 4, true),
        });
        run.Controller.Continue();
        Pump();
        run.Answer(debug: false);
        run.Runner.IsRunning.Should().BeFalse();
        run.Failed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void An_unterminated_procedure_followed_by_another_fails_the_start()
    {
        using var run = Start("""
            Private Sub Form_Load()
                Debug.Print "load"
            End Sub
            """, ("Broken", ModuleKind.StandardModule, """
            Sub A()
                Debug.Print "bad"
                If True Then
            Sub B()
                Debug.Print "good"
            End Sub
            """));

        run.Failed.Should().ContainSingle().Which.ReplaceLineEndings("\n").Should().Be("Compile error:\n\nSyntax error");
        run.Runner.IsRunning.Should().BeFalse();
        run.Halts.Should().BeEmpty();
        run.Printed.Should().BeEmpty();
        run.Window.Should().BeNull();
    }

    // ---- Nothing runs behind it: the review's three cases, each a wait inside a nested handler ---------------------

    [AvaloniaFact]
    public void A_tick_waits_behind_a_MsgBox_in_a_nested_handler()
    {
        // Measured in the IDE: no tick comes while a MsgBox is up.
        var boxes = new List<Window>();
        using var opened = Avalonia.Controls.Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) =>
        {
            if (w.Content is HexIDE.Runtime.Dialogs.MessageBox)
                boxes.Add(w);
        });
        using var run = Start(Ticker + """

            Private Sub Command1_Click()
                Debug.Print "click begins"
                Text1.Text = "x"
                Debug.Print "click ends"
            End Sub
            Private Sub Text1_Change()
                MsgBox "wait"
                Debug.Print "change ends"
            End Sub
            """);

        run.Click("Command1");
        Pump();
        boxes.Should().ContainSingle("Text1_Change is waiting on its box");
        run.Tick();
        Pump();
        run.Tick();
        Pump();
        run.Printed.Should().Equal("click begins");

        boxes[0].GetLogicalDescendants().OfType<Button>().First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump();

        run.Failed.Should().BeEmpty();
        run.Printed.Should().Equal("click begins", "change ends", "click ends", "tick 1");
    }

    [AvaloniaFact]
    public void A_tick_waits_behind_a_breakpoint_in_a_nested_handler()
    {
        // Measured in the IDE: no tick runs in break mode.
        const string code = Ticker + """

            Private Sub Command1_Click()
                Debug.Print "click begins"
                Text1.Text = "x"
                Debug.Print "click ends"
            End Sub
            Private Sub Text1_Change()
                Debug.Print "change" ' break here
            End Sub
            """;
        using var run = Start(code);
        run.Controller.SetBreakpoints("Form1", [LineOf(code, "' break here")]);

        run.Click("Command1");
        Pump();
        run.Controller.State.Should().Be(DebugState.Paused);
        run.Tick();
        Pump();
        run.Tick();
        Pump();
        run.Printed.Should().Equal("click begins");

        run.Controller.Continue();
        Pump();

        run.Failed.Should().BeEmpty();
        run.Printed.Should().Equal("click begins", "change", "click ends", "tick 1");
    }

    [AvaloniaFact]
    public void A_tick_waits_behind_a_halt_in_a_nested_handler_and_End_runs_nothing_more()
    {
        const string code = Ticker + """

            Private Sub Command1_Click()
                Debug.Print "click begins"
                Text1.Text = "x"
                Debug.Print "click ends"
            End Sub
            Private Sub Text1_Change()
                Dim d As Integer
                Debug.Print 1 \ d
            End Sub
            Private Sub Form_Unload(Cancel As Integer)
                Debug.Print "unload"
            End Sub
            """;
        using var run = Start(code);

        run.Click("Command1");
        Pump();
        run.Halts.Should().ContainSingle().Which.Should().Contain("Division by zero");
        // Where it was raised, counted as the code window numbers lines: the nested handler's, not the click's (#955).
        var line = (Header + code).ReplaceLineEndings("\n").Split('\n').ToList().FindIndex(l => l.Contains(@"1 \ d")) + 1;
        run.Places.Should().ContainSingle().Which.Should().Be(new ErrorLocation("Form1", line));
        run.Tick();
        Pump();
        run.Tick();
        Pump();
        run.Printed.Should().Equal("click begins");

        run.Answer(debug: false);

        // End raises no Unload, as VB6's End does (measured), and nothing waiting runs.
        run.Runner.IsRunning.Should().BeFalse();
        run.Printed.Should().Equal("click begins");
        run.Failed.Should().BeEmpty();
    }

    // ---- Debug, and the statement again ------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Debug_breaks_at_the_statement_and_Continue_runs_it_again()
    {
        const string code = """
            Private d As Integer
            Private Sub Command1_Click()
                Debug.Print "before"
                Debug.Print 10 \ d ' faults
                Debug.Print "after"
            End Sub
            """;
        using var run = Start(code);

        run.Click("Command1");
        Pump();
        run.Answer(debug: true);

        run.Controller.State.Should().Be(DebugState.Paused);
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Form1", LineOf(code, "' faults")));
        // A statement typed in the Immediate window that raises answers with its error, and halts nothing.
        run.Controller.EvaluateAsync("d = 1 \\ 0").GetAwaiter().GetResult().Should().Contain("Division by zero");
        run.Halts.Should().ContainSingle();
        // The procedure is live: the Immediate window reaches its frame, and a statement typed there runs in it.
        run.Controller.EvaluateAsync("d = 2").GetAwaiter().GetResult();
        Pump();

        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        // A number printed alone has Print's spaces, for its sign and after it (#1380).
        run.Printed.Should().Equal("before", " 5 ", "after");
        run.Failed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void The_statement_run_again_runs_all_of_it_and_halts_again()
    {
        // Measured: for x = F() + 1 \ 0, F is called again at the F5, and the same dialog comes straight back.
        using var run = Start("""
            Private Function F() As Integer
                Debug.Print "F"
                F = 1
            End Function
            Private Sub Command1_Click()
                Dim x As Integer
                x = F() + 1 \ 0
            End Sub
            """);

        run.Click("Command1");
        Pump();
        run.Answer(debug: true);
        run.Controller.Continue();
        Pump();

        run.Halts.Should().HaveCount(2);
        run.Printed.Should().Equal("F", "F");
        run.Answer(debug: false);
        run.Runner.IsRunning.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("If True Then\n        n = n + 1\n        Debug.Print 1 \\ d\n    End If")]
    [InlineData("If True Then n = n + 1: Debug.Print 1 \\ d")]
    [InlineData("Do\n        n = n + 1\n    Loop Until 1 \\ d > 0")]
    [InlineData("If Counted() Then\n    ElseIf 1 \\ d > 0 Then\n        Debug.Print 1 \\ d\n    End If")]
    public void Only_the_statement_that_raised_runs_again_not_what_came_before_it(string statement)
    {
        // A statement in a block, one in a single-line If's tail, and a condition that is asked again on its own: a Loop
        // Until's without another pass through the body, an ElseIf's without the conditions before it.
        using var run = Start($$"""
            Private d As Integer
            Private n As Integer
            Private Function Counted() As Boolean
                n = n + 1
            End Function
            Private Sub Command1_Click()
                {{statement.Replace("\n", "\r\n")}}
                Debug.Print "n " & n
            End Sub
            """);

        run.Click("Command1");
        Pump();
        run.Answer(debug: true);
        run.Controller.EvaluateAsync("d = 1").GetAwaiter().GetResult();
        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        run.Printed.Last().Should().Be("n 1");
        run.Failed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Continue_retries_only_the_faulting_Case_test()
    {
        // Measured: docs/vb6-fidelity-oracle/what-f5-runs-again-after-debug.md (#1079).
        const string code = """
            Private d As Integer
            Private n As Integer
            Private Function Counted() As Integer
                n = n + 1
                Counted = 5
            End Function
            Private Sub Command1_Click()
                Select Case Counted()
                    Case Is < Counted() - 10
                        Debug.Print "first"
                    Case Is > 1 \ d
                        Debug.Print "second"
                End Select
                Debug.Print "n " & n
            End Sub
            """;
        using var run = Start(code);

        run.Click("Command1");
        Pump();
        run.Answer(debug: true);
        run.Controller.CurrentStop.Should().Be(new StoppedInfo(StopReason.RuntimeError, "Form1", LineOf(code, "Case Is >")));
        run.Controller.EvaluateAsync("d = 1").GetAwaiter().GetResult();
        run.Controller.Continue();
        Pump();

        run.Halts.Should().ContainSingle();
        run.Printed.Should().Equal("second", "n 2");
        run.Failed.Should().BeEmpty();
    }

    // ---- What handles it, and what doesn't -------------------------------------------------------------------------

    [AvaloniaFact]
    public void A_handler_in_the_code_that_raised_an_event_never_sees_its_error()
    {
        // b1, measured: On Error GoTo around Text1.Text = "x", and Text1_Change divides by zero. Not caught.
        using var run = Start("""
            Private Sub Command1_Click()
                On Error GoTo handled
                Text1.Text = "x"
                Exit Sub
            handled:
                Debug.Print "handled"
            End Sub
            Private Sub Text1_Change()
                Dim d As Integer
                Debug.Print 1 \ d
            End Sub
            """);

        run.Click("Command1");
        Pump();

        run.Halts.Should().ContainSingle();
        run.Answer(debug: false);
        run.Printed.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("form")]
    [InlineData("class")]
    public void A_handler_around_RaiseEvent_never_sees_the_sinks_error(string where)
    {
        // b2 and b3, measured: On Error GoTo around c.Fire in the form, or around RaiseEvent inside Fire. Not caught.
        var fire = where == "class"
            ? "Public Sub Fire()\n    On Error GoTo handled\n    RaiseEvent Boom\n    Exit Sub\nhandled:\n    Debug.Print \"handled in Fire\"\nEnd Sub"
            : "Public Sub Fire()\n    RaiseEvent Boom\nEnd Sub";
        using var run = Start("""
            Private WithEvents c As Source
            Private Sub Command1_Click()
                On Error GoTo handled
                Set c = New Source
                c.Fire
                Exit Sub
            handled:
                Debug.Print "handled in the form"
            End Sub
            Private Sub c_Boom()
                Dim d As Integer
                Debug.Print 1 \ d
            End Sub
            """, ("Source", ModuleKind.ClassModule, "Public Event Boom()\n" + fire));

        run.Click("Command1");
        Pump();

        run.Halts.Should().ContainSingle();
        run.Answer(debug: true);
        run.Controller.CurrentStop!.Value.Module.Should().Be("Form1", "the break is in the sink");
        run.Controller.Stop();
        Pump();
        run.Printed.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(ModuleKind.ClassModule)]
    [InlineData(ModuleKind.StandardModule)]
    public void A_handler_in_the_caller_catches_an_error_its_callee_does_not_handle(ModuleKind kind)
    {
        // c1 under Break on Unhandled Errors, as in compiled programs, and c2, measured the same everywhere: the form's handler runs.
        var call = kind == ModuleKind.ClassModule ? "Dim o As Helper\n    Set o = New Helper\n    o.Divide" : "Divide";
        using var run = Start($$"""
            Private Sub Command1_Click()
                On Error GoTo handled
                {{call.Replace("\n", "\r\n")}}
                Exit Sub
            handled:
                Debug.Print "handled " & Err.Number
            End Sub
            """, ("Helper", kind, "Public Sub Divide()\n    Dim d As Integer\n    Debug.Print 1 \\ d\nEnd Sub"));

        run.Click("Command1");
        Pump();

        run.Failed.Should().BeEmpty();
        run.Halts.Should().BeEmpty();
        run.Printed.Should().Equal("handled 11");
    }

    [AvaloniaFact]
    public void An_error_in_a_called_procedure_halts_inside_it()
    {
        // Measured: the break is on the faulting line of the Sub the handler called, not on the call.
        using var run = Start("""
            Private Sub Command1_Click()
                Divide
                Debug.Print "after"
            End Sub
            """, ("Helper", ModuleKind.StandardModule, "Public Sub Divide()\n    Dim d As Integer\n    Debug.Print 1 \\ d\nEnd Sub"));

        run.Click("Command1");
        Pump();
        run.Answer(debug: true);

        run.Controller.CurrentStop!.Value.Module.Should().Be("Helper");
        run.Controller.CurrentStop!.Value.Reason.Should().Be(StopReason.RuntimeError);
    }

    [AvaloniaFact]
    public void An_error_in_Form_Load_halts_the_start()
    {
        using var run = Start("""
            Private Sub Form_Load()
                Dim d As Integer
                Debug.Print 1 \ d
                Debug.Print "loaded"
            End Sub
            """);

        run.Halts.Should().ContainSingle();
        run.Answer(debug: false);
        run.Runner.IsRunning.Should().BeFalse();
        run.Printed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void An_error_in_Sub_Main_halts_it()
    {
        using var run = Start("", subMain: true, ("Module1", ModuleKind.StandardModule,
            "Sub Main()\n    Dim d As Integer\n    Debug.Print 1 \\ d\n    Debug.Print \"after\"\nEnd Sub"));

        run.Halts.Should().ContainSingle();
        run.Answer(debug: true);
        run.Controller.CurrentStop!.Value.Module.Should().Be("Module1");
        run.Controller.EvaluateAsync("d = 1").GetAwaiter().GetResult();
        run.Controller.Continue();
        Pump();

        run.Printed.Should().Equal(" 1 ", "after");
        run.Failed.Should().BeEmpty();
    }
}
