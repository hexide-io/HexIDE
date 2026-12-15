using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: docs/vb6-fidelity-oracle/an-mdi-form-and-its-child-at-run-time.md and oracle PR #7076.
public class MDIChildRuntimeTests
{
    [AvaloniaTheory]
    [InlineData("Form1.Show")]
    [InlineData("Load Form1")]
    public void The_first_child_loads_and_shows_its_parent_in_order(string statement)
    {
        var run = Run($"""
            Debug.Print "before"
            {statement}
            Debug.Print "after"
            DoEvents
            Debug.Print Forms.Count & "|" & Forms(0).Name & "|" & Forms(1).Name
            Debug.Print MDIForm1.Visible & "|" & Form1.Visible & "|" & Form1.MDIChild
            """);

        Printed(run, "before", "Form1 Initialize", "MDIForm1 Initialize", "MDIForm1 Load|False",
            "Form1 Load", "MDIForm1 Resize", "Form1 Resize", "after", "MDIForm1 Activate", "Form1 Activate",
            "2|MDIForm1|Form1", "True|True|True");
    }

    [AvaloniaFact]
    public void A_child_of_a_shown_parent_loads_and_resizes_before_it_activates()
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            Debug.Print MDIForm1.ActiveForm Is Nothing
            Debug.Print "before"
            Load Form1
            Debug.Print "after"
            DoEvents
            Debug.Print MDIForm1.ActiveForm.Name & "|" & Form1.Visible
            """);

        Printed(run, "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "MDIForm1 Activate",
            "True", "before", "Form1 Initialize", "Form1 Load", "Form1 Resize", "after", "Form1 Activate", "Form1|True");
    }

    [AvaloniaFact]
    public void Unloading_both_forms_before_DoEvents_drops_the_posted_activations()
    {
        var run = Run("""
            Load Form1
            Unload Form1
            Unload MDIForm1
            DoEvents
            """);

        Printed(run, "Form1 Initialize", "MDIForm1 Initialize", "MDIForm1 Load|False", "Form1 Load",
            "MDIForm1 Resize", "Form1 Resize", "Form1 QueryUnload|1", "Form1 Unload", "MDIForm1 QueryUnload|1",
            "MDIForm1 Unload", "MDIForm1 Terminate", "Form1 Terminate");
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Children_take_the_cascade_size_and_position_even_when_reopened(double scaling)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            {Geometry("Form1")}
            Form2.Show
            DoEvents
            {Geometry("Form2")}
            Form1.SetFocus
            DoEvents
            Unload Form2
            Form2.Show
            DoEvents
            {Geometry("Form2")}
            """, scaling: scaling, input: window =>
        {
            var form = window.Context.Program!.LoadedForms.Single(form => form.ClassName == "Form2");
            var view = form.FormWindow.Should().BeAssignableTo<IFormView>().Which;
            view.Extent.Size.Should().Be(new Size(232 * scaling, 106 * scaling));
        });

        Printed(run, [.. InitialShow, "0|0|3720|2175|3480|1590",
            "Form2 Initialize", "Form2 Load", "Form2 Resize", "Form1 Deactivate", "Form2 Activate",
            "390|390|3720|2175|3480|1590", "Form2 Deactivate", "Form1 Activate",
            "Form2 QueryUnload|1", "Form2 Unload", "Form2 Load", "Form2 Resize", "Form1 Deactivate", "Form2 Activate",
            "780|780|3720|2175|3480|1590"]);
    }

    // The fourth creation wraps by the fitted cascade rule. The probe observed the first three positions.
    [AvaloniaFact]
    public void The_reasoned_cascade_wraps_after_three_creations()
    {
        var run = Run($"""
            Form1.Show
            Form2.Show
            Unload Form1
            Form1.Show
            Unload Form2
            Form2.Show
            DoEvents
            {Geometry("Form2")}
            """);

        run.Errors.Should().BeEmpty();
        run.Log[^1].Should().Be("0|0|3720|2175|3480|1590");
    }

    // The brief applies the measured cascade to other saved Client values as well.
    [AvaloniaFact]
    public void Other_saved_client_values_follow_the_same_cascade_by_design()
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            {Geometry("Form1")}
            """, otherClientSize: true);

        Printed(run, [.. InitialShow, "0|0|3720|2175|3480|1590"]);
    }

    [AvaloniaFact]
    public void Show_and_SetFocus_deactivate_the_old_child_before_activating_the_next()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Debug.Print "before show"
            Form2.Show
            Debug.Print "after show"
            DoEvents
            Debug.Print MDIForm1.ActiveForm.Name
            Debug.Print "before focus"
            Form1.SetFocus
            Debug.Print "after focus"
            DoEvents
            Debug.Print MDIForm1.ActiveForm.Name
            """);

        Printed(run, [.. InitialShow, "before show", "Form2 Initialize", "Form2 Load", "Form2 Resize",
            "after show", "Form1 Deactivate", "Form2 Activate", "Form2", "before focus", "after focus",
            "Form2 Deactivate", "Form1 Activate", "Form1"]);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Code_minimises_and_restores_the_child_with_Resize_before_activation(double scaling)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            Form1.SetFocus
            DoEvents
            Debug.Print "before minimise"
            Form1.WindowState = vbMinimized
            Debug.Print "after minimise"
            DoEvents
            Debug.Print MDIForm1.ActiveForm.Name & "|" & Form1.Visible & "|" & Form1.WindowState
            {Geometry("Form1")}
            Debug.Print "before restore"
            Form1.WindowState = vbNormal
            Debug.Print "after restore"
            DoEvents
            Debug.Print MDIForm1.ActiveForm.Name & "|" & Form1.WindowState
            {Geometry("Form1")}
            """, scaling: scaling);

        Printed(run, [.. InitialShow, .. SecondShow, "Form2 Deactivate", "Form1 Activate",
            "before minimise", "Form1 Resize", "after minimise", "Form1 Deactivate", "Form2 Activate",
            "Form2|True|1", "0|2535|2400|420|0|0", "before restore", "Form1 Resize", "after restore",
            "Form2 Deactivate", "Form1 Activate", "Form1|0", "0|0|3720|2175|3480|1590"]);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Closing_a_child_via_the_caption_uses_mode_zero(bool active)
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            """, input: window =>
        {
            Click(window, active ? "Form2" : "Form1", "Close");
        }, afterInput: program =>
        {
            program.LoadedForms.Select(form => form.ClassName).Should().Equal("MDIForm1", active ? "Form1" : "Form2");
        });

        // Activation on closing the active child is reasoned from the measured minimise transition.
        Printed(run, [.. InitialShow, .. SecondShow, .. (active
            ? new[] { "Form2 QueryUnload|0", "Form2 Unload", "Form1 Activate" }
            : new[] { "Form1 QueryUnload|0", "Form1 Unload" })]);
    }

    // Pointer activation follows the measured SetFocus transition by design (#5313).
    [AvaloniaFact]
    public void A_click_on_the_inactive_frame_activates_it()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            """, input: window => Click(window, "Form1", "Title"));

        Printed(run, [.. InitialShow, .. SecondShow, "Form2 Deactivate", "Form1 Activate"]);
    }

    // The caption buttons use the same transitions as the measured WindowState statements.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void The_caption_buttons_minimise_and_restore(double scaling)
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            """, scaling: scaling, input: window =>
        {
            Click(window, "Form2", "Minimize");
            Click(window, "Form2", "Restore");
        });

        Printed(run, [.. InitialShow, .. SecondShow, "Form2 Resize", "Form2 Deactivate", "Form1 Activate",
            "Form2 Resize", "Form1 Deactivate", "Form2 Activate"]);
    }

    // Caption dragging is a runtime UI choice. Check its coordinates through the real pointer route at both scales.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Dragging_the_caption_moves_the_frame_in_client_coordinates(double scaling)
    {
        var run = Run("""
            Form1.Show
            DoEvents
            """, scaling: scaling, input: window =>
        {
            var start = CaptionPoint(window, "Form1", "Title");
            var end = start + new Vector(20, 15);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }, afterInput: program =>
        {
            var child = program.LoadedForms[1];
            FormMembers.Read(child, "Left").Value.Should().Be(300f);
            FormMembers.Read(child, "Top").Value.Should().Be(225f);
        });

        Printed(run, InitialShow);
    }

    [AvaloniaFact]
    public void Unload_of_a_child_uses_mode_one_and_leaves_the_parent_loaded()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Unload Form1
            Debug.Print Forms.Count & "|" & Forms(0).Name & "|" & (MDIForm1.ActiveForm Is Nothing)
            """);

        Printed(run, [.. InitialShow, "Form1 QueryUnload|1", "Form1 Unload", "1|MDIForm1|True"]);
    }

    [AvaloniaFact]
    public void Unload_of_the_parent_queries_all_children_before_unloading_any_in_Forms_order()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            Unload MDIForm1
            Debug.Print CStr(Forms.Count)
            """);

        Printed(run, [.. InitialShow, .. SecondShow, "MDIForm1 QueryUnload|1", "Form1 QueryUnload|4",
            "Form2 QueryUnload|4", "Form1 Unload", "Form2 Unload", "MDIForm1 Unload", "0",
            "MDIForm1 Terminate", "Form1 Terminate", "Form2 Terminate"]);
    }

    [AvaloniaTheory]
    [InlineData("Form1.WindowState = vbMaximized", "Form.WindowState (MDI child)")]
    [InlineData("Form1.Hide", "Form.Hide (MDI child)")]
    [InlineData("Form1.Show vbModal", "Form.Show vbModal (MDI child)")]
    [InlineData("Form1.Width = 1000", "Form.Width assignment (MDI child)")]
    [InlineData("Form1.Move 100, 100", "Form.Move (MDI child)")]
    [InlineData("MDIForm1.Arrange 0", "MDIForm.Arrange")]
    [InlineData("Form1.mnuFile.WindowList = True", "Menu.WindowList (MDI child)")]
    [InlineData("Debug.Print Form1.mnuFile.WindowList", "Menu.WindowList (MDI child)")]
    public void Unimplemented_members_refuse_at_the_statement(string statement, string feature)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            Debug.Print "before"
            {statement}
            Debug.Print "after"
            """, designerLines: statement.Contains("WindowList", StringComparison.Ordinal) ? HiddenMenu : "");

        Refusal(run, feature);
        run.Log[^1].Should().Be("before");
    }

    [AvaloniaTheory]
    [InlineData("StartUpPosition = 0", "Form.StartUpPosition (MDI child)")]
    [InlineData("Left = 100", "Form.StartUpPosition (MDI child)")]
    [InlineData("Top = 100", "Form.StartUpPosition (MDI child)")]
    [InlineData("   Begin VB.Menu mnuFile\r\n      Caption = \"File\"\r\n   End", "Form.Menu (MDI child)")]
    public void Unimplemented_saved_child_shapes_refuse_before_Initialize(string lines, string feature)
    {
        var run = Run("Form1.Show", designerLines: lines);

        Refusal(run, feature);
        run.Log.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Child_cancellation_while_unloading_the_parent_is_refused_before_either_unloads()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Unload MDIForm1
            """, cancelChild: true);

        Refusal(run, "Form.QueryUnload Cancel (MDI child)");
        run.Log.Should().Equal([.. InitialShow, "MDIForm1 QueryUnload|1", "Form1 QueryUnload|4"]);
    }

    [AvaloniaFact]
    public void Showing_a_child_of_an_already_loaded_hidden_parent_refuses()
    {
        var run = Run("""
            Load MDIForm1
            Form1.Show
            """);

        Refusal(run, "Loading an MDI child with its parent already loaded and hidden");
        run.Log.Should().Equal("MDIForm1 Initialize", "MDIForm1 Load|False", "Form1 Initialize");
    }

    [AvaloniaFact]
    public void Top_level_forms_keep_their_existing_resize_activation_and_unload_order()
    {
        var run = Run("""
            Form1.Show
            Debug.Print "after Show"
            DoEvents
            Unload Form1
            """, ordinaryForm: true);

        Printed(run, "Form1 Initialize", "Form1 Load", "Form1 Resize", "after Show", "Form1 Activate",
            "Form1 QueryUnload|1", "Form1 Unload", "Form1 Terminate");
    }

    private const string HiddenMenu = """
           Begin VB.Menu mnuFile
              Caption = "File"
              Visible = 0
           End
        """;

    private static readonly string[] InitialShow =
    [
        "Form1 Initialize", "MDIForm1 Initialize", "MDIForm1 Load|False", "Form1 Load", "MDIForm1 Resize",
        "Form1 Resize", "MDIForm1 Activate", "Form1 Activate"
    ];

    private static readonly string[] SecondShow =
    [
        "Form2 Initialize", "Form2 Load", "Form2 Resize", "Form1 Deactivate", "Form2 Activate"
    ];

    private static string Geometry(string name) =>
        $"""
        Debug.Print {name}.Left & "|" & {name}.Top & "|" & {name}.Width & "|" & {name}.Height & "|" & {name}.ScaleWidth & "|" & {name}.ScaleHeight
        """;

    private static void Printed(Result run, params string[] lines)
    {
        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(lines);
    }

    private static void Refusal(Result run, string feature)
    {
        var refusal = run.Errors.Should().ContainSingle().Which.Should().BeOfType<MDIFormRunRefusal>().Which;
        refusal.Feature.Should().Be(feature);
        refusal.Message.Should().Contain(feature).And.Contain("#5313");
    }

    private static void Click(VBFormRuntime window, string form, string part)
    {
        var point = CaptionPoint(window, form, part);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Point CaptionPoint(VBFormRuntime window, string form, string part)
    {
        var frame = window.GetVisualDescendants().OfType<Control>().Single(control => control.Name == form);
        var target = frame.GetVisualDescendants().OfType<Control>()
            .Single(control => control.Name == part && control.IsEffectivelyVisible);
        var point = part == "Title" ? new Point(8, target.Bounds.Height / 2) : target.Bounds.Center - target.Bounds.Position;
        return target.TranslatePoint(point, window)!.Value;
    }

    internal sealed record Result(List<string> Log, List<Exception> Errors);

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    internal static Result Run(string main, string designerLines = "", double scaling = 1, bool cancelChild = false,
        bool ordinaryForm = false, bool otherClientSize = false, Action<VBFormRuntime>? input = null,
        Action<VBProgram>? afterInput = null, string mdiBlocks = "", string mdiResize = "", string mdiEvents = "",
        string form1Resize = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        AddForm($"""
            VERSION 5.00
            Begin VB.MDIForm MDIForm1
               BackColor = &H8000000C&
               Caption = "MDIForm1"
               ClientLeft = 120
               ClientTop = 465
               ClientWidth = 4560
               ClientHeight = 3015
               StartUpPosition = 3
            {mdiBlocks}
            End
            Attribute VB_Name = "MDIForm1"
            """, "MDIForm1", "MDIForm");
        AddChild("Form1", designerLines);
        AddChild("Form2", "");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode(("Sub Main()\r\n" + main + "\r\nEnd Sub\r\n").ReplaceLineEndings("\r\n"));
        project.AddModule(module);

        var run = new Result([], []);
        var owner = new Window();
        VBFormRuntime? mdi = null;
        var program = new VBProgram(project, new VBWindowContext(new StandaloneStandardLib(owner, "")), null, definition =>
        {
            var view = VBLoader.OpenWindow(definition);
            if (definition.Name == "MDIForm1" && view is VBFormRuntime window)
            {
                mdi = window;
                window.SetRenderScaling(scaling);
            }
            return view;
        });
        void Faulted(VBWindowContext _, Exception error) => run.Errors.Add(error);
        void RuntimeError(VBWindowContext _, VBRunTimeException error) => run.Errors.Add(error);
        void CompileError(VBWindowContext _, VBCompileErrorException error) => run.Errors.Add(error);
        VBDebugConsole.Output += run.Log.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += RuntimeError;
        VBWindowContext.CompileError += CompileError;
        try
        {
            var task = program.RunMainAsync();
            Dispatcher.UIThread.RunJobs();
            task.IsCompleted.Should().BeTrue("the dispatcher has completed Sub Main");
            task.GetAwaiter().GetResult();
            if (input is not null && run.Errors.Count == 0)
            {
                mdi.Should().NotBeNull();
                mdi!.UpdateLayout();
                input(mdi);
                afterInput?.Invoke(program);
            }
        }
        catch (Exception error) when (error is NotImplementedException or VBCompileErrorException or VBRunTimeException)
        {
            run.Errors.Add(error);
        }
        finally
        {
            program.Abandon();
            owner.Close();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= run.Log.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= RuntimeError;
            VBWindowContext.CompileError -= CompileError;
        }
        return run;

        void AddChild(string name, string extra) => AddForm($"""
            VERSION 5.00
            Begin VB.Form {name}
               Caption = "{name}"
               ClientLeft = 60
               ClientTop = 345
               ClientWidth = {(otherClientSize ? 4800 : 3000)}
               ClientHeight = 2000
               ScaleWidth = 3000
               ScaleHeight = 2000
               {(ordinaryForm ? "" : "MDIChild = -1")}
            {extra}
            End
            Attribute VB_Name = "{name}"
            """, name, "Form");

        void AddForm(string header, string name, string prefix)
        {
            var load = prefix == "MDIForm" ? " & \"|\" & Me.Visible" : "";
            var cancel = cancelChild && name == "Form1" ? "Cancel = 1" : "";
            var resize = name == "Form1" ? form1Resize : prefix == "MDIForm" ? mdiResize : "";
            var extraEvents = prefix == "MDIForm" ? mdiEvents : "";
            var source = header + "\r\n" + $"""
                Private Sub {prefix}_Initialize()
                    Debug.Print "{name} Initialize"
                End Sub
                Private Sub {prefix}_Load()
                    Debug.Print "{name} Load"{load}
                End Sub
                Private Sub {prefix}_Resize()
                    Debug.Print "{name} Resize"
                    {resize}
                End Sub
                Private Sub {prefix}_Activate()
                    Debug.Print "{name} Activate"
                End Sub
                Private Sub {prefix}_Deactivate()
                    Debug.Print "{name} Deactivate"
                End Sub
                Private Sub {prefix}_QueryUnload(Cancel As Integer, UnloadMode As Integer)
                    Debug.Print "{name} QueryUnload|" & UnloadMode
                    {cancel}
                End Sub
                Private Sub {prefix}_Unload(Cancel As Integer)
                    Debug.Print "{name} Unload"
                End Sub
                Private Sub {prefix}_Terminate()
                    Debug.Print "{name} Terminate"
                End Sub
                {extraEvents}
                """;
            project.AddForm(new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new Sink())!);
        }
    }

}
