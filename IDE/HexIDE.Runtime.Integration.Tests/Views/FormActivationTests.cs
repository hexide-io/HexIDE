using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Platform;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// When a running form raises Resize, Activate and Deactivate (#994). Every expectation was measured on vb6.exe in the
/// console, native and p-code agreeing line for line: the oracle's <i>A form's Resize, Activate and Deactivate</i>. Run from
/// <see cref="VBLoader.RunForm"/>, where F5 starts on the desktop.
/// </summary>
/// <remarks>
/// Headless, a window is activated when it is shown and when the program activates it, as on the desktop. Nothing else
/// activates one: the window that was active is not told, and when the active window hides or closes no other is
/// activated, which on the desktop Windows does. So the rows where VB6 activates the next form after a Hide or an Unload
/// are the desktop's, and are checked there.
/// </remarks>
public class FormActivationTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private static string Header(string name, bool controls = true, int clientHeight = 3000) =>
        "VERSION 5.00\r\n"
      + $"Begin VB.Form {name} \r\n"
      + $"   Caption         =   \"{name}\"\r\n"
      + $"   ClientHeight    =   {clientHeight}\r\n"
      + "   ClientWidth     =   4000\r\n"
      + (controls ? "   Begin VB.CommandButton Command1 \r\n"
      + "      Caption         =   \"Command1\"\r\n"
      + "      Height          =   495\r\n"
      + "      Left            =   120\r\n"
      + "      TabIndex        =   0\r\n"
      + "      Top             =   120\r\n"
      + "      Width           =   1215\r\n"
      + "   End\r\n" : "")
      + "End\r\n"
      + $"Attribute VB_Name = \"{name}\"\r\n";

    // Every form logs the events this is about, prefixed f1 or f2.
    private static string Logged(string prefix) => $"""
        Private Sub Form_Initialize()
            Debug.Print "{prefix} initialize"
        End Sub
        Private Sub Form_Load()
            Debug.Print "{prefix} load"
        End Sub
        Private Sub Form_Resize()
            Debug.Print "{prefix} resize"
        End Sub
        Private Sub Form_Activate()
            Debug.Print "{prefix} activate"
        End Sub
        Private Sub Form_Deactivate()
            Debug.Print "{prefix} deactivate"
        End Sub
        Private Sub Form_GotFocus()
            Debug.Print "{prefix} gotfocus"
        End Sub
        Private Sub Form_LostFocus()
            Debug.Print "{prefix} lostfocus"
        End Sub
        Private Sub Form_Unload(Cancel As Integer)
            Debug.Print "{prefix} unload"
        End Sub

        """;

    // Form1's button runs the next step of the test's script, one a click.
    private static string Steps(params string[] steps)
    {
        var cases = string.Concat(steps.Select((step, i) => $"    Case {i + 1}\n        {step.Replace("\n", "\n        ")}\n"));
        return "Private n As Integer\nPrivate Sub Command1_Click()\n    n = n + 1\n    Select Case n\n" + cases
            + "    End Select\nEnd Sub\n";
    }

    // Form2's button unloads it.
    private static readonly string Form2Code = Logged("f2") + "Private Sub Command1_Click()\n    Unload Me\nEnd Sub\n";

    private sealed class Run : IDisposable
    {
        public required CancellationTokenSource Cancel { get; init; }
        public required List<string> Printed { get; init; }
        public required List<Exception> Errors { get; init; }
        public required Dictionary<string, VBFormRuntime> Opened { get; init; }
        public required Action Detach { get; init; }

        /// <summary>What was printed since the start's own lines.</summary>
        public List<string> Since(int count) => Printed.Skip(count).ToList();

        public void Click(string form)
        {
            Opened[form].GetLogicalDescendants().OfType<VBCommandButton>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
        }

        public void Dispose()
        {
            Cancel.Cancel();
            Pump();
            Detach();
        }
    }

    private static FormDefinition Form(ProjectDefinition project, string name, string code, bool controls = true, int clientHeight = 3000) =>
        new FormDeserializer().Deserialize(project, (Header(name, controls, clientHeight) + code).ReplaceLineEndings("\r\n"), new NullSink())!;

    /// <summary>Run Form1, with Form2 in the project, as F5 does, and let its start run.</summary>
    private static Run Start(string form1Code, bool logEvents = true, bool form2Controls = true, int clientHeight = 3000,
        Action<VBFormRuntime>? beforeShow = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form1 = Form(project, "Form1", (logEvents ? Logged("f1") : "") + form1Code, clientHeight: clientHeight);
        project.AddForm(form1);
        project.AddForm(Form(project, "Form2", Form2Code, form2Controls));

        var printed = new List<string>();
        var errors = new List<Exception>();
        var opened = new Dictionary<string, VBFormRuntime>();
        Action<string> print = printed.Add;
        void OnFaulted(VBWindowContext _, Exception e) => errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => errors.Add(e);
        VBDebugConsole.Output += print;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        var watch = Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((w, _) => opened[w.Title ?? ""] = w);
        var cancel = new CancellationTokenSource();
        var debugger = beforeShow is null ? null : new DebugController();
        debugger?.Reset();
        _ = VBLoader.RunForm(form1, cancel.Token, out var window, debugger);
        Pump();
        var run = new Run
        {
            Cancel = cancel,
            Printed = printed,
            Errors = errors,
            Opened = opened,
            Detach = () =>
            {
                watch.Dispose();
                VBDebugConsole.Output -= print;
                VBWindowContext.Faulted -= OnFaulted;
                VBWindowContext.RunTimeError -= OnRunTimeError;
                VBWindowContext.CompileError -= OnCompileError;
            },
        };
        if (beforeShow is null)
            return run;
        try
        {
            debugger!.State.Should().Be(DebugState.Paused);
            window.IsVisible.Should().BeFalse();
            beforeShow(window);
            debugger.Continue();
            Pump();
            return run;
        }
        catch
        {
            debugger!.Stop();
            run.Dispose();
            throw;
        }
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }

    private static readonly string[] Started = ["f1 initialize", "f1 load", "f1 resize", "f1 activate"];

    // ── On show ──────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void The_startup_form_raises_Initialize_Load_one_Resize_then_Activate()
    {
        using var run = Start("");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(Started, "showing the window raises Resize once, as VB6 does, however the window settles");
    }

    // #5512 and the first Show in docs/vb6-fidelity-oracle/the-drawing-methods-line-pset-circle-cls-and-point.md.
    // On the Windows desktop at 150%, both Resize handlers read the saved ScaleHeight of 3015 twips.
    [AvaloniaFact]
    public void A_scaled_startup_form_raises_one_Resize_when_the_platform_truncates_its_client_height()
    {
        using var run = StartScaledForm();
        var window = run.Opened["Form1"];
        run.Printed.Should().Equal("resize 3015", "activate");

        ReportNativeHeight(window, 301, WindowResizeReason.Unspecified);
        window.ExecuteSub("ProbeHeight");
        Pump();

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("resize 3015", "activate", "height 3015");
    }

    private static Run StartScaledForm() => Start("""
            Private Sub Form_Load()
                Stop
            End Sub
            Private Sub Form_Resize()
                Debug.Print "resize " & CStr(Me.ScaleHeight)
            End Sub
            Private Sub Form_Activate()
                Debug.Print "activate"
            End Sub
            Private Sub ProbeHeight()
                Debug.Print "height " & CStr(Me.ScaleHeight)
            End Sub
            """, logEvents: false, clientHeight: 3015, beforeShow: window => window.SetRenderScaling(1.5));

    // #5512 asks to preserve native resizes. The one-device-pixel row records HexIDE's existing response;
    // that drag has not been measured in VB6.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(6)]
    public void A_native_drag_after_scaled_startup_raises_one_Resize(int shrinkInDevicePixels)
    {
        using var run = StartScaledForm();
        var window = run.Opened["Form1"];
        ReportNativeHeight(window, 301, WindowResizeReason.Unspecified);
        var before = run.Printed.Count;

        ReportNativeHeight(window, 301 - shrinkInDevicePixels, WindowResizeReason.User);

        run.Errors.Should().BeEmpty();
        run.Since(before).Should().ContainSingle().Which.Should().StartWith("resize ");
    }

    private static void ReportNativeHeight(VBFormRuntime window, int devicePixels, WindowResizeReason reason)
    {
        var height = devicePixels / window.RenderScaling;
        // Resize is internal in Avalonia 12; invoke the real headless platform implementation.
        typeof(IWindowImpl).GetMethod("Resize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(window.PlatformImpl, [new Size(window.ClientSize.Width, height), reason]);
        Pump();
        window.ClientSize.Height.Should().Be(height);
    }

    [AvaloniaFact]
    public void Load_raises_no_Resize_and_Show_raises_one_inside_the_statement_with_Activate_after_it()
    {
        using var run = Start(Steps(
            "Debug.Print \"load\"\nLoad Form2\nDebug.Print \"loaded\"",
            "Debug.Print \"show\"\nForm2.Show\nDebug.Print \"shown\""));

        run.Click("Form1");
        run.Since(Started.Length).Should().Equal("load", "f2 initialize", "f2 load", "loaded");

        run.Click("Form1");
        run.Errors.Should().BeEmpty();
        run.Since(Started.Length + 4).Should().Equal("show", "f2 resize", "shown", "f1 deactivate", "f2 activate");
    }

    [AvaloniaFact]
    public void A_form_shown_again_after_Hide_raises_no_Resize_and_a_hidden_form_that_was_not_active_raises_nothing()
    {
        using var run = Start(Steps("Form2.Show", "Me.SetFocus\nDebug.Print \"focused\"", "Form2.Hide", "Form2.Show"));
        run.Click("Form1");
        var before = run.Printed.Count;

        run.Click("Form1");
        run.Since(before).Should().Equal(["focused", "f2 deactivate", "f1 activate"],
            "SetFocus activates the form, and the activation comes after the handler, as Windows posts it");
        run.Click("Form1");
        run.Since(before + 3).Should().BeEmpty("Form2 was not the active form");
        run.Click("Form1");

        run.Errors.Should().BeEmpty();
        run.Since(before + 3).Should().Equal("f1 deactivate", "f2 activate");
    }

    [AvaloniaFact]
    public void The_active_form_unloaded_raises_no_Deactivate_and_loaded_again_raises_Load_and_Resize()
    {
        using var run = Start(Steps("Form2.Show", "Unload Form2", "Form2.Show"));
        run.Click("Form1");
        var before = run.Printed.Count;

        // Measured: the unloaded form gets no Deactivate, and the form shown before it is activated, without waiting for
        // the window system (oracle, "A form's Resize, Activate and Deactivate", run 1's Unload Form2; #3936).
        run.Click("Form1");
        run.Since(before).Should().Equal("f2 unload", "f1 activate");
        run.Click("Form1");

        run.Errors.Should().BeEmpty();
        run.Since(before + 2).Should().Equal("f2 load", "f2 resize", "f1 deactivate", "f2 activate");
    }

    // #7748 and oracle PR #7780: ordinary forms give the same DoEvents log as MDI children.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Posted_form_focus_events_end_with_the_unloaded_window(bool reload)
    {
        var run = MDIChildRuntimeTests.RunQueuedActivation(reload, ordinaryForm: true);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(["Form1 Initialize", "Form1 Load", "Form1 Resize", "Form1 Activate", "Form1 GotFocus",
            "Form2 Initialize", "Form2 Load", "Form2 Resize", "Form1 QueryUnload|1", "Form1 Unload",
            .. MDIChildRuntimeTests.AfterQueuedUnload(reload)]);
    }

    // The two cases a review of #7748 found: an event raised after the reload is the new form's, whoever raises it.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_WithEvents_variable_still_hears_its_control_after_its_form_is_reloaded(bool ordinaryForm)
    {
        var run = MDIChildRuntimeTests.Run("""
            Form2.Show
            Form1.Show
            DoEvents
            Form1.Watch Form2.Text1
            Unload Form1
            Form1.Show
            Form1.Caption = "fresh"
            DoEvents
            Form2.Text1.Text = "second"
            DoEvents
            Debug.Print Form1.Caption
            """, ordinaryForm: ordinaryForm, form2Blocks: """
               Begin VB.TextBox Text1
                  Height = 300
                  Width = 900
               End
            """, form1Events: """
            Private WithEvents t As VB.TextBox
            Public Sub Watch(o As Object)
                Set t = o
            End Sub
            Private Sub t_Change()
                Me.Caption = t.Text
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Log.Should().EndWith("second");
    }

    [AvaloniaFact]
    public void A_tick_left_from_before_an_unload_does_not_swallow_the_reloaded_forms_own()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Debug.Print "tick old"
            Unload Form1
            Form1.Show
            Form1.Caption = "fresh"
            Debug.Print "tick new"
            DoEvents
            Debug.Print Form1.Caption
            """, ordinaryForm: true, designerLines: """
               Begin VB.Timer Timer1
                  Enabled = 0
                  Interval = 60000
               End
            """, form1Events: """
            Private Sub Timer1_Timer()
                Debug.Print "Timer1 ran"
                Me.Caption = "ticked"
            End Sub
            """, onOutput: (window, line) =>
            {
                // As a tick that falls due while Sub Main is still running.
                using var posting = window.Context.Events.Posting();
                if (line.StartsWith("tick "))
                    window.Context.ExecuteTimer("Timer1_Timer");
            });

        run.Errors.Should().BeEmpty();
        run.Log.Count(line => line == "Timer1 ran").Should().Be(1);
        run.Log.Should().EndWith("ticked");
    }

    // HexIDE's own rule (#7748). VB6 was measured on form focus events only.
    [AvaloniaFact]
    public void Posted_TabStrip_input_cannot_run_in_a_reloaded_form()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Debug.Print "click TabStrip"
            Unload Form1
            Form1.Show
            Form1.Caption = "fresh"
            DoEvents
            Debug.Print Form1.Caption
            """, ordinaryForm: true, designerLines: """
               Begin MSComctlLib.TabStrip TabStrip1
                  Left = 120
                  Top = 120
                  Width = 2400
                  Height = 1200
               End
            """, form1Load: "TabStrip1.Tabs(1).Caption = \"Alpha\"", form1Events: """
            Private Sub TabStrip1_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
                Debug.Print "TabStrip1 MouseDown"
                Me.Caption = "changed"
            End Sub
            """, onOutput: (window, line) =>
            {
                if (line != "click TabStrip")
                    return;
                window.UpdateLayout();
                var strip = window.GetLogicalDescendants().OfType<VBTabStrip>().Single();
                var point = strip.TranslatePoint(new Point(10, 10), window)!.Value;
                using var posting = window.Context.Events.Posting();
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                window.Context.Events.WaitingHandlers.Should().Contain("TabStrip1_MouseInput");
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal("Form1 Initialize", "Form1 Load", "Form1 Resize", "Form1 Activate", "click TabStrip",
            "Form1 QueryUnload|1", "Form1 Unload", "Form1 Load", "Form1 Resize", "Form1 Activate", "fresh");
    }

    [AvaloniaFact]
    public void Show_vbModal_raises_Resize_inside_the_Show_and_Activate_while_the_modal_form_runs()
    {
        using var run = Start(Steps("Debug.Print \"modal\"\nForm2.Show vbModal\nDebug.Print \"back\""));

        run.Click("Form1");
        run.Since(Started.Length).Should().Equal("modal", "f2 initialize", "f2 load", "f2 resize", "f1 deactivate", "f2 activate");

        // Measured: the modal form unloads, Show vbModal returns, then the form beneath is activated (oracle, run 1's
        // Form5.Show vbModal; #3936).
        run.Click("Form2");
        run.Errors.Should().BeEmpty();
        run.Since(Started.Length + 6).Should().Equal("f2 unload", "back", "f1 activate");
    }

    // #2579: docs/vb6-fidelity-oracle/a-forms-resize-activate-and-deactivate.md, run 1 Form4.Show.
    [AvaloniaFact]
    public void Run1_Form4_Show_no_controls_raises_GotFocus_after_Activate()
    {
        using var run = Start(Steps("Form2.Show"), form2Controls: false);
        run.Click("Form1");

        run.Errors.Should().BeEmpty();
        run.Since(Started.Length).Should().Equal("f2 initialize", "f2 load", "f2 resize",
            "f1 deactivate", "f2 activate", "f2 gotfocus");
    }

    // The measured activation switch order: LostFocus, Deactivate, Activate, GotFocus (#2579).
    [AvaloniaFact]
    public void Run1_Me_SetFocus_leaves_form_focus_before_Deactivate()
    {
        using var run = Start(Steps("Form2.Show", "Me.SetFocus"), form2Controls: false);
        run.Click("Form1");
        var before = run.Printed.Count;
        run.Click("Form1");

        run.Errors.Should().BeEmpty();
        run.Since(before).Should().Equal("f2 lostfocus", "f2 deactivate", "f1 activate");
    }

    // ── What raises nothing ──────────────────────────────────────────────────────────────────────────────

    // Leaving for another application raises nothing, and coming back to the form that was active raises nothing either
    // (measured with Notepad). Headless, the window is activated again as it is coming back.
    [AvaloniaFact]
    public void The_active_form_activated_again_raises_nothing()
    {
        using var run = Start("");

        run.Opened["Form1"].Activate();
        Pump();

        run.Printed.Should().Equal(Started);
    }

    [AvaloniaFact]
    public void A_form_held_by_a_modal_form_is_not_activated()
    {
        using var run = Start(Steps("Form2.Show vbModal"));
        run.Click("Form1");
        var before = run.Printed.Count;

        run.Opened["Form1"].Activate();
        Pump();

        run.Errors.Should().BeEmpty();
        run.Since(before).Should().BeEmpty("Windows doesn't activate a window the modal form has disabled");
    }

    // ── Resize after the show ────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("Width")]
    [InlineData("Height")]
    public void A_size_assignment_raises_Resize_before_the_next_statement_and_layout_does_not_repeat_it(string dimension)
    {
        using var run = Start(Steps($"Debug.Print \"before\"\nMe.{dimension} = Me.{dimension} + 300\nDebug.Print \"after\"",
            $"Me.{dimension} = Me.{dimension}\nDebug.Print \"same\""));

        run.Click("Form1");
        run.Since(Started.Length).Should().Equal("before", "f1 resize", "after");
        run.Click("Form1");
        run.Errors.Should().BeEmpty();
        run.Since(Started.Length).Should().Equal("before", "f1 resize", "after", "same");
    }

    [AvaloniaFact]
    public void Size_assignments_in_Load_raise_Resize_while_hidden_and_Show_raises_its_own()
    {
        using var run = Start("""
            Private Sub Form_Load()
                Me.Width = 6000
                Debug.Print "width"
                Me.Height = 4000
                Debug.Print "height"
            End Sub
            Private Sub Form_Resize()
                Debug.Print "resize " & Me.Visible
            End Sub
            """, logEvents: false);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("resize False", "width", "resize False", "height", "resize True");
    }

    [AvaloniaFact]
    public void Resize_comes_once_for_each_change_of_size_and_not_at_all_for_the_same_size()
    {
        using var run = Start("");
        var window = run.Opened["Form1"];

        window.Width += 30;
        Pump();
        run.Since(Started.Length).Should().Equal("f1 resize");

        window.Width += 0;
        window.InvalidateMeasure();
        Pump();

        run.Errors.Should().BeEmpty();
        run.Since(Started.Length).Should().Equal("f1 resize");
    }
    private static void NativeSize(VBFormRuntime window, double width, double height)
    {
        var platform = window.PlatformImpl!;
        // Resize() posts asynchronously headlessly; model a native notification with its backend size already updated.
        var size = new Avalonia.Size(width, height);
        platform.GetType().GetProperty("ClientSize")!.SetValue(platform, size);
        var resized = (Action<Avalonia.Size, WindowResizeReason>)platform.GetType().GetProperty("Resized")!.GetValue(platform)!;
        resized(size, WindowResizeReason.User);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_native_border_or_corner_drag_raises_Resize_then_Paint_per_move_and_nothing_on_release(bool corner)
    {
        using var run = Start("""
            Private Sub Form_Resize()
                Debug.Print "resize"
            End Sub
            Private Sub Form_Paint()
                Debug.Print "paint"
            End Sub
            """, logEvents: false);
        var window = run.Opened["Form1"];
        NativeSize(window, 300, 200);
        Pump();
        run.Printed.Clear();
        for (var i = 1; i <= (corner ? 1 : 5); i++)
        {
            NativeSize(window, 300 + (corner ? 40 : 20 * i), 200 + (corner ? 30 : 0));
            Pump();
            run.Printed.Should().Equal(Enumerable.Range(0, i).SelectMany(_ => new[] { "resize", "paint" }));
        }
        run.Printed.Clear();
        Pump();
        run.Printed.Should().BeEmpty("releasing a border does not change the size");
        run.Errors.Should().BeEmpty();
    }

}
