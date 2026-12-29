using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.IDE;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.Tests;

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

    // #8101: by inference from a form that is only loaded, as a minimized child draws none of its controls.
    [AvaloniaFact]
    public void A_sorted_ListView_in_a_minimized_child_sorts_when_the_child_is_restored()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form1.WindowState = vbMinimized
            Form1.FillList
            DoEvents
            Debug.Print "minimized " & Form1.ListOrder
            Form1.WindowState = vbNormal
            DoEvents
            Debug.Print "restored " & Form1.ListOrder
            Form1.ListView1.SortOrder = 1
            Debug.Print "descending " & Form1.ListOrder
            """, designerLines: """
               Begin MSComctlLib.ListView ListView1
                  Height = 900
                  Width = 1800
               End
            """, form1Events: """
            Public Sub FillList()
                ListView1.Sorted = True
                ListView1.ListItems.Add , , "d"
                ListView1.ListItems.Add , , "b"
                ListView1.ListItems.Add , , "a"
                ListView1.ListItems.Add , , "c"
            End Sub
            Public Function ListOrder() As String
                Dim current
                For Each current In ListView1.ListItems
                    ListOrder = ListOrder & current.Text
                Next
            End Function
            """);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("minimized dbac", "restored abcd", "descending dcba");
    }

    // #7435 applies the ordinary-form rows in docs/vb6-fidelity-oracle/
    // the-drawing-methods-line-pset-circle-cls-and-point.md to a child's client area by inference.
    private const string DrawRedBox = """
        Private Sub DrawRedBox()
            AutoRedraw = True
            ScaleMode = vbPixels
            Line (0, 0)-(20, 20), vbRed, BF
            Debug.Print CStr(Point(10, 10))
        End Sub
        """;

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Child_drawing_runs_during_Load(bool savedAutoRedraw)
    {
        var run = Run("Form1.Show", designerLines: savedAutoRedraw ? "   AutoRedraw = -1" : "",
            form1Load: "DrawRedBox", form1Events: DrawRedBox);

        Printed(run, [.. InitialShow[..4], "255", .. InitialShow[4..]]);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Child_drawing_covers_the_client(double scaling)
    {
        var run = Run("""
            Form1.Show
            Form1.ScaleMode = vbPixels
            Form1.Line (0, 0)-(Form1.ScaleWidth + 10, Form1.ScaleHeight + 10), vbRed, BF
            Debug.Print CStr(Form1.Point(Form1.ScaleWidth - 1, Form1.ScaleHeight - 1))
            """, scaling: scaling);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainSingle(line => line == "255");
    }

    [AvaloniaTheory]
    [InlineData("Form1.PSet (10, 10), vbRed: Debug.Print CStr(Form1.Point(10, 10))", "255")]
    [InlineData("Form1.Circle (5, 10), 5, vbRed: Debug.Print CStr(Form1.Point(10, 10))", "255")]
    [InlineData("Form1.PSet (10, 10), vbRed: Form1.Cls: Debug.Print Form1.Point(10, 10) = Form1.BackColor", "True")]
    [InlineData("Debug.Print Form1.Point(10, 10) = Form1.BackColor", "True")]
    [InlineData("Form1.PSet (10, 10), vbRed: Form1.Refresh: Debug.Print Form1.Point(10, 10) = Form1.BackColor", "True")]
    [InlineData("Debug.Print TypeName(Form1.hDC) & \"|\" & (Form1.hDC <> 0)", "Long|True")]
    [InlineData("Form1.AutoRedraw = True: Debug.Print Form1.AutoRedraw", "True")]
    public void Child_drawing_members_run_after_Show(string statement, string expected)
    {
        var run = Run($"""
            Form1.Show
            Form1.ScaleMode = vbPixels
            Form1.BackColor = vbYellow
            {statement}
            """);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainSingle(line => line == expected);
    }

    // #7435 applies the ordinary-form hDC and Draw rows in docs/vb6-fidelity-oracle/in-box-controls-the-imagelist.md.
    [AvaloniaFact]
    public void Child_drawing_accepts_ListImage_Draw_through_its_handle()
    {
        var source = ToolbarImageListTests.Images().Images.Values.First().Value.Should().BeOfType<ImageListImage>().Which;
        source.TryGetProperty("Picture", out var picture).Should().BeTrue();
        var run = Run("""
            Form1.Show
            Debug.Print "Add image"
            Form1.DrawImage
            """, designerLines: """
               Begin MSComctlLib.ImageList Images
                  Left = 0
                  Top = 0
               End
            """, form1Events: """
            Public Sub DrawImage()
                Images.ListImages(1).Draw hDC, 150, 150
                ScaleMode = vbPixels
                Debug.Print CStr(Point(18, 18))
            End Sub
            """, onOutput: (window, line) =>
            {
                if (line != "Add image") return;
                var images = window.GetLogicalDescendants().OfType<VBImageList>().Should().ContainSingle().Which;
                images.Images.CallAsync("Add", [Vb6Value.Missing, Vb6Value.Missing, picture]).GetAwaiter().GetResult();
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainSingle(line => line == "255");
    }

    [AvaloniaFact]
    public void Child_drawing_survives_minimize_and_restore()
    {
        var run = Run("""
            Form1.Show
            Form1.WindowState = vbMinimized
            DoEvents
            Debug.Print Form1.ScaleWidth & "|" & Form1.ScaleHeight
            Form1.PSet (5, 5), vbBlue
            Form1.WindowState = vbNormal
            DoEvents
            Debug.Print Form1.Point(10, 10) & "|" & Form1.Point(5, 5)
            """, form1Load: "DrawRedBox", form1Events: DrawRedBox);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("255", "0|0", "255|16711680");
    }

    [AvaloniaFact]
    public void Drawing_names_an_unsupported_surface_owner()
    {
        var owner = new Border();
        var form = new ComponentInstance(FormComponentClass.Instance, "Form1");
        RuntimeDrawing.Initialize(owner, new Canvas(), form, new DrawingHandles());

        Action readHandle = () => RuntimeDrawing.TryGet(owner, "hDC", out _);
        readHandle.Should().Throw<InvalidOperationException>().WithMessage("*Avalonia.Controls.Border*");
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

    // #7748 and oracle PR #7780: the old child's LostFocus and Deactivate never reach DoEvents.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Posted_child_focus_events_end_with_the_unloaded_window(bool reload)
    {
        var run = RunQueuedActivation(reload, ordinaryForm: false);

        Printed(run, [.. InitialShow, "Form1 GotFocus", "Form2 Initialize", "Form2 Load", "Form2 Resize",
            "Form1 QueryUnload|1", "Form1 Unload", .. AfterQueuedUnload(reload)]);
    }

    // VB6 SP6, native and p-code, 2026-12-28 (#9120): the MDI form loads first, and stands before the child.
    [AvaloniaTheory]
    [InlineData("Forms.Add \"Form1\"")]
    [InlineData("Load Form1")]
    public void Forms_Add_of_a_child_loads_the_MDI_form_first(string load)
    {
        var run = Run($"""
            {load}
            Debug.Print Forms.Count & "|" & TypeName(Forms(0)) & "|" & TypeName(Forms(1))
            """);
        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("2|MDIForm1|Form1");
    }

    internal static Result RunQueuedActivation(bool reload, bool ordinaryForm) => Run($"""
        Form1.Show
        DoEvents
        Form2.Show
        Unload Form1
        {(reload ? "Form1.Show\nForm1.Caption = \"fresh\"" : "")}
        Debug.Print "before DoEvents"
        DoEvents
        Debug.Print Form2.Caption
        {(reload ? "Debug.Print Form1.Caption" : "")}
        """, ordinaryForm: ordinaryForm, logQueuedActivation: true);

    internal static string[] AfterQueuedUnload(bool reload) => reload
        ? ["Form1 Load", "Form1 Resize", "before DoEvents", "Form2 Activate", "Form2 GotFocus",
            "Form2 LostFocus", "Form2 Deactivate", "Form1 Activate", "Form1 GotFocus", "Form2", "fresh"]
        : ["before DoEvents", "Form2 Activate", "Form2 GotFocus", "Form2"];

    [AvaloniaFact]
    public void A_child_reloaded_with_no_pending_events_raises_its_new_events()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            Unload Form1
            Form1.Show
            Form1.Caption = "fresh"
            DoEvents
            Debug.Print Form1.Caption
            """, logQueuedActivation: true);

        Printed(run, [.. InitialShow, "Form1 GotFocus", "Form2 Initialize", "Form2 Load", "Form2 Resize",
            "Form1 LostFocus", "Form1 Deactivate", "Form2 Activate", "Form2 GotFocus", "Form1 QueryUnload|1",
            "Form1 Unload", "Form1 Load", "Form1 Resize", "Form2 LostFocus", "Form2 Deactivate", "Form1 Activate",
            "Form1 GotFocus", "fresh"]);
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

    // VB6 SP6, native and p-code: #7256, oracle PR #7716. Run the rows in order with the program's DoEvents.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Hide_Show_and_Visible_dispatch_the_measured_child_transitions(double scaling)
    {
        (string Statement, string Active, string[] During, string[] After)[] rows =
        [
            ("Form1.Show", "Form1", InitialShow[..6],
                ["MDIForm1 Activate", "Form1 Activate", "Form1 GotFocus"]),
            ("Form2.Show", "Form2", SecondShow[..3],
                ["Form1 LostFocus", "Form1 Deactivate", "Form2 Activate"]),
            ("Form3.Show", "Form3", ["Form3 Initialize", "Form3 Load", "Form3 Resize"],
                ["Form2 Deactivate", "Form3 Activate", "Form3 GotFocus"]),
            ("Form3.Hide", "Form2", [], ["Form3 LostFocus", "Form3 Deactivate", "Form2 Activate"]),
            ("Form3.Show", "Form3", ["Form3 Resize"], ["Form2 Deactivate", "Form3 Activate", "Form3 GotFocus"]),
            ("Form1.Hide", "Form3", [], []),
            ("Form1.Visible = True", "Form1", ["Form1 Resize"],
                ["Form3 LostFocus", "Form3 Deactivate", "Form1 Activate", "Form1 GotFocus"]),
            ("Form2.SetFocus", "Form2", [], ["Form1 LostFocus", "Form1 Deactivate", "Form2 Activate"]),
            ("Form2.Visible = False", "Form1", [], ["Form2 Deactivate", "Form1 Activate", "Form1 GotFocus"]),
            ("Form2.Visible = True", "Form2", ["Form2 Resize"],
                ["Form1 LostFocus", "Form1 Deactivate", "Form2 Activate"]),
            ("Form1.WindowState = vbMinimized", "Form2", ["Form1 Resize"], []),
            ("""
                topBeforeHide = Form1.Top
                Form1.Hide
                Debug.Print Form1.Visible & "|" & (Form1.Top = topBeforeHide) & "|" & Form1.WindowState
                """, "Form2", ["False|True|1"], []),
            ("Form1.Show", "Form2", ["Form1 Resize"], []),
            ("Form1.WindowState = vbNormal", "Form1", ["Form1 Resize"],
                ["Form2 Deactivate", "Form1 Activate", "Form1 GotFocus"]),
            ("Form1.Hide", "Form2", [], ["Form1 LostFocus", "Form1 Deactivate", "Form2 Activate"]),
            ("Form2.Hide", "Form3", [], ["Form2 Deactivate", "Form3 Activate", "Form3 GotFocus"]),
            ("Form3.Hide", "Nothing", [], ["Form3 LostFocus"]),
            ("""
                On Error Resume Next
                Form2.SetFocus
                Debug.Print CStr(Err.Number)
                On Error GoTo 0
                """, "Nothing", ["5"], []),
            ("Form2.Show", "Form2", ["Form2 Resize"], ["Form3 Deactivate", "Form2 Activate"])
        ];

        var main = new List<string> { "Dim topBeforeHide As Single" };
        var expected = new List<string>();
        for (var i = 0; i < rows.Length; i++)
        {
            var (statement, active, during, after) = rows[i];
            var returned = $"returned {i + 1}";
            main.Add($"""
                {statement}
                Debug.Print "{returned}"
                DoEvents
                If MDIForm1.ActiveForm Is Nothing Then
                    Debug.Print "Nothing"
                Else
                    Debug.Print MDIForm1.ActiveForm.Name
                End If
                """);
            expected.AddRange([.. during, returned, .. after, active]);
        }
        var run = Run(string.Join(Environment.NewLine, main), scaling: scaling, thirdChild: true, logChildFocus: true,
            form2Blocks: """
                   Begin VB.TextBox Text1
                      TabIndex = 0
                      Height = 285
                      Width = 1215
                   End
                """);

        Printed(run, [.. expected]);
    }

    // The MDI form's own control gives up focus when the same child is shown again, as it does at a first Show. VB6 wasn't
    // measured with one.
    [AvaloniaFact]
    public void Showing_the_only_child_again_takes_focus_from_the_MDI_forms_control()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form1.Hide
            DoEvents
            MDIForm1.Text1.SetFocus
            DoEvents
            Debug.Print "before Show"
            Form1.Show
            DoEvents
            Debug.Print "after Show"
            MDIForm1.Text1.SetFocus
            DoEvents
            """, mdiBlocks: """
               Begin VB.PictureBox Picture1
                  Align = 1
                  Height = 600
                  Begin VB.TextBox Text1
                     Height = 285
                     Width = 1215
                  End
               End
            """, mdiEvents: """
            Private Sub Text1_GotFocus()
                Debug.Print "Text1 GotFocus"
            End Sub
            Private Sub Text1_LostFocus()
                Debug.Print "Text1 LostFocus"
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Log.SkipWhile(line => line != "before Show").Where(line => !line.EndsWith("Resize", StringComparison.Ordinal))
            .Should().Equal("before Show", "Text1 LostFocus", "after Show", "Text1 GotFocus");
    }

    [AvaloniaFact]
    public void Hiding_and_showing_the_only_child_keeps_its_place_and_only_raises_Resize_on_Show()
    {
        // VB6 SP6: qi steps 4 and 5 in an-mdi-form-and-its-child-at-run-time.md.
        var run = Run("""
            Load Form1
            MDIForm1.Show
            DoEvents
            Form1.Show
            DoEvents
            Debug.Print "before Hide"
            Form1.Hide
            Debug.Print "after Hide"
            DoEvents
            Debug.Print Form1.Visible & "|" & (MDIForm1.ActiveForm Is Nothing)
            Debug.Print Form1.Left & "|" & Form1.Top & "|" & Form1.Width & "|" & Form1.Height
            Debug.Print "before Show"
            Form1.Show
            Debug.Print "after Show"
            DoEvents
            Debug.Print Form1.Visible & "|" & MDIForm1.ActiveForm.Name
            """, mdiBlocks: "   AutoShowChildren = 0", childLoadVisible: true, logChildFocus: true);

        Printed(run, [.. InitialShow[..3], "Form1 Load|False", "MDIForm1 Resize", "MDIForm1 Activate", "Form1 Resize",
            "Form1 Activate", "Form1 GotFocus", "before Hide", "after Hide", "Form1 LostFocus", "False|True",
            "0|0|3720|2175", "before Show",
            "Form1 Resize", "after Show", "True|Form1"]);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Hiding_the_active_child_checks_the_next_and_Show_puts_it_last_in_the_WindowList(bool hasOwnItems)
    {
        // VB6 SP6: re2 and rf2 steps 6 and 7 in an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
        var items = new List<string[]>();
        var run = Run("""
            MDIForm1.Show
            DoEvents
            Form1.Show
            DoEvents
            Dim second As Form1
            Set second = New Form1
            second.Caption = "Second"
            second.Show
            DoEvents
            Form1.SetFocus
            DoEvents
            Form1.Caption = "Renamed"
            Form1.Hide
            DoEvents
            Debug.Print "after Hide"
            Form1.Show
            DoEvents
            Debug.Print "after Show"
            """, mdiBlocks: MDIWindowListTests.Menus(hasOwnItems ? MDIWindowListTests.OwnItems : ""),
            onOutput: (window, line) =>
            {
                if (line is "after Hide" or "after Show")
                    items.Add(MDIWindowListTests.VisibleItems(window));
            });

        run.Errors.Should().BeEmpty();
        var prefix = hasOwnItems ? new[] { "_Cascade", "_Tile", "-" } : [];
        items.Should().HaveCount(2);
        items[0].Should().Equal([.. prefix, "_1 Second (checked)"]);
        items[1].Should().Equal([.. prefix, "_1 Second", "_2 Renamed (checked)"]);
    }

    [AvaloniaFact]
    public void SetFocus_on_a_loaded_hidden_child_already_raises_error_5()
    {
        // #7256 row 16, with the child loaded hidden so main can reach SetFocus without Hide.
        var run = Run("""
            Load Form2
            On Error Resume Next
            Form2.SetFocus
            Debug.Print CStr(Err.Number)
            Debug.Print MDIForm1.ActiveForm Is Nothing
            """, mdiBlocks: "   AutoShowChildren = 0");

        Printed(run, "Form2 Initialize", "MDIForm1 Initialize", "MDIForm1 Load|False", "Form2 Load", "5", "True");
    }

    [AvaloniaTheory]
    [InlineData("Load", "Me.Hide")]
    [InlineData("Resize", "Me.Hide")]
    [InlineData("Activate", "Me.Hide")]
    [InlineData("Deactivate", "Me.Hide")]
    [InlineData("Load", "Me.Visible = False")]
    [InlineData("Resize", "Me.Visible = False")]
    [InlineData("Activate", "Me.Visible = False")]
    [InlineData("Deactivate", "Me.Visible = False")]
    public void Hiding_from_the_childs_own_event_refuses_at_the_statement(string handler, string statement)
    {
        var run = RunChildVisibilityInEvent(handler, statement);

        var member = statement == "Me.Hide" ? "Hide" : "Visible";
        Refusal(run, $"Form.{member} during Form_{handler} (MDI child)", 7744);
        run.Log.Should().Contain("before handler statement").And.NotContain("after handler statement");
    }

    [AvaloniaTheory]
    [InlineData("Load")]
    [InlineData("Resize")]
    [InlineData("Activate")]
    [InlineData("Deactivate")]
    public void Visible_True_keeps_working_from_the_childs_own_event(string handler)
    {
        var run = RunChildVisibilityInEvent(handler, """
            Debug.Print "visible " & Me.Visible
            Me.Visible = True
            Debug.Print "visible " & Me.Visible
            """, """
            Debug.Print "end|" & Form1.Visible & "|" & MDIForm1.ActiveForm.Name
            """);

        run.Errors.Should().BeEmpty();
        // Main's results at c94ade99c, before Hide ran. They aren't VB6 measurements.
        run.Log.Where(line => line.StartsWith("visible ", StringComparison.Ordinal) || line.StartsWith("end|", StringComparison.Ordinal))
            .Should().Equal(handler == "Load" ? "visible False" : "visible True", "visible True",
                handler == "Deactivate" ? "end|True|Form1" : "end|True|Form2");
    }

    private static Result RunChildVisibilityInEvent(string handler, string statement, string atEnd = "")
    {
        var body = $"""
            Debug.Print "before handler statement"
            {statement}
            Debug.Print "after handler statement"
            """;
        return Run($"""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            {atEnd}
            """, form1Load: handler == "Load" ? body : "", form1Resize: handler == "Resize" ? body : "",
            form1Activate: handler == "Activate" ? body : "", form1Deactivate: handler == "Deactivate" ? body : "");
    }

    [AvaloniaFact]
    public void Visible_True_refuses_from_the_Deactivate_of_a_child_that_has_just_hidden()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            Form2.Hide
            DoEvents
            """, form2Deactivate: """
            Debug.Print "before Visible"
            Me.Visible = True
            Debug.Print "after Visible"
            """);

        Refusal(run, "Form.Visible during Form_Deactivate (MDI child)", 7744);
        run.Log.Should().Contain("before Visible").And.NotContain("after Visible");
    }

    [AvaloniaTheory]
    [InlineData("Form2.Hide")]
    [InlineData("Form2.Visible = False")]
    public void Hiding_the_last_unminimized_child_refuses_while_a_minimized_child_is_shown(string statement)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            Form1.WindowState = vbMinimized
            DoEvents
            Debug.Print "before"
            {statement}
            Debug.Print "after"
            """);

        Refusal(run, "Hiding the last visible MDI child while another is minimized", 7744);
        run.Log[^1].Should().Be("before");
    }

    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("Form2")]
    [InlineData("MDIForm1")]
    public void Unloading_a_child_while_Deactivate_is_pending_refuses_before_child_QueryUnload(string form)
    {
        var run = Run($"""
            Load Form2
            Form1.Show
            DoEvents
            Form1.Hide
            DoEvents
            Debug.Print "before Unload"
            Unload {form}
            Debug.Print "after Unload"
            """, mdiBlocks: "   AutoShowChildren = 0");

        Refusal(run, "Unloading an MDI child while Deactivate is pending", 7744);
        run.Log.Should().Contain("before Unload").And.NotContain("after Unload").And.NotContain(
            line => line.StartsWith("Form1 QueryUnload", StringComparison.Ordinal) ||
                    line.StartsWith("Form2 QueryUnload", StringComparison.Ordinal));
    }

    // #7256: a program that hides its last child can still close, unless that child has a Deactivate to wait for.
    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("Form2")]
    [InlineData("MDIForm1")]
    public void Unloading_after_hiding_the_last_child_runs_when_it_has_no_Deactivate_handler(string form)
    {
        var run = Run($"""
            Load Form2
            Form1.Show
            DoEvents
            Form1.Hide
            DoEvents
            Debug.Print "before Unload"
            Unload {form}
            Debug.Print "after Unload"
            """, mdiBlocks: "   AutoShowChildren = 0", form1Deactivates: false);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("before Unload", $"{form} Unload", "after Unload");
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

    // #7839 and the SP6 oracle's "A child's place, size and state".
    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("o")]
    public void Code_places_and_sizes_a_child_in_workspace_twips(string child)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            Dim o As Object
            Set o = Form1
            {Bounds(child)}
            {child}.Left = 300
            {child}.Top = 200
            Debug.Print {child}.Left & "|" & {child}.Top
            {child}.Left = 307
            Debug.Print CStr({child}.Left)
            {child}.Width = 3000
            Debug.Print {child}.Width & "|" & {child}.ScaleWidth
            {child}.Height = 2400
            Debug.Print {child}.Height & "|" & {child}.ScaleHeight
            {child}.Move 100, 150
            Debug.Print {child}.Left & "|" & {child}.Top
            {child}.Move 500
            Debug.Print {child}.Left & "|" & {child}.Top
            {child}.Move 60, 75, 2000, 1800
            {Bounds(child)}
            {child}.Move 0, 0, 2620, 1905
            {Geometry(child)}
            {child}.Width = 100
            Debug.Print CStr({child}.Width)
            {child}.Height = 100
            Debug.Print {child}.Height & "|" & {child}.ScaleHeight
            """, mdiClientWidth: 9000, mdiClientHeight: 6000);

        Printed(run, [.. InitialShow, "0|0|6990|3990", "300|200", "307", "Form1 Resize", "3000|2760",
            "Form1 Resize", "2400|1815", "100|150", "500|150", "Form1 Resize", "60|75|2040|1800",
            "Form1 Resize", "0|0|2620|1905|2385|1320", "Form1 Resize", "2040", "Form1 Resize", "585|0"]);
    }

    // Every BorderStyle's frame and smallest size, "An MDI child of each BorderStyle" in the SP6 oracle. "R" is a Resize during the statement: a
    // size that's the same in whole pixels raises none, as 2627 by 1907 after 2620 by 1905.
    [AvaloniaTheory]
    [InlineData(0, "R 0|0|3000|3000|3000|3000; R 0|0|3000|2400|3000|2400; R 0|0|100|2400|105|2400; R 0|0|100|100|105|105; R 0|0|3000|2400|3000|2400; R 0|0|100|100|105|105; R 0|0|0|0|0|0; R 0|0|2620|1905|2625|1905; 0|0|2627|1907|2625|1905")]
    [InlineData(1, "R 0|0|3000|3435|2910|3000; R 0|0|3000|2400|2910|1965; R 0|0|100|2400|15|1965; R 0|0|100|100|15|0; R 0|0|3000|2400|2910|1965; R 0|0|100|100|15|0; R 0|0|0|0|0|0; R 0|0|2620|1905|2535|1470; 0|0|2627|1907|2535|1470")]
    [InlineData(2, "R 0|0|3000|3990|2760|3405; R 0|0|3000|2400|2760|1815; R 0|0|2040|2400|1800|1815; R 0|0|2040|585|1800|0; R 0|0|3000|2400|2760|1815; R 0|0|2040|585|1800|0; 0|0|2040|585|1800|0; R 0|0|2620|1905|2385|1320; 0|0|2627|1907|2385|1320")]
    [InlineData(3, "R 0|0|3000|3435|2910|3000; R 0|0|3000|2400|2910|1965; R 0|0|100|2400|15|1965; R 0|0|100|100|15|0; R 0|0|3000|2400|2910|1965; R 0|0|100|100|15|0; R 0|0|0|0|0|0; R 0|0|2620|1905|2535|1470; 0|0|2627|1907|2535|1470")]
    [InlineData(4, "R 0|0|3000|3435|2910|3000; R 0|0|3000|2400|2910|1965; R 0|0|100|2400|15|1965; R 0|0|100|100|15|0; R 0|0|3000|2400|2910|1965; R 0|0|100|100|15|0; R 0|0|0|0|0|0; R 0|0|2620|1905|2535|1470; 0|0|2627|1907|2535|1470")]
    [InlineData(5, "R 0|0|3000|3990|2760|3405; R 0|0|3000|2400|2760|1815; R 0|0|630|2400|390|1815; R 0|0|630|585|390|0; R 0|0|3000|2400|2760|1815; R 0|0|630|585|390|0; 0|0|630|585|390|0; R 0|0|2620|1905|2385|1320; 0|0|2627|1907|2385|1320")]
    public void A_child_of_each_BorderStyle_is_sized_from_code(int style, string expected)
    {
        string[] statements = ["Width = 3000", "Height = 2400", "Width = 100", "Height = 100", "Move 0, 0, 3000, 2400", "Move 0, 0, 100, 100", "Move 0, 0, 0, 0", "Move 0, 0, 2620, 1905", "Move 0, 0, 2627, 1907"];
        var run = Run("Form1.Show\nDoEvents\nForm1.Move 0, 0\nDebug.Print \"start\"\n" + string.Concat(statements.Select(s => $"Form1.{s}\n{Geometry("Form1")}\n")),
            designerLines: $"   BorderStyle = {style}", mdiClientWidth: 9000, mdiClientHeight: 6000, clientWidth: 4500, clientHeight: 3000);

        run.Errors.Should().BeEmpty();
        string.Join("; ", run.Log.SkipWhile(line => line != "start").Skip(1)).Replace("Form1 Resize; ", "R ").Should().Be(expected);
    }

    // A sizable child opens at the workspace's size, and one with a fixed border, or none, at the size it was saved with.
    [AvaloniaTheory]
    [InlineData(0, "0|0|4500|3000|4500|3000")]
    [InlineData(1, "0|0|4590|3435|4500|3000")]
    [InlineData(2, "0|0|6990|3990|6750|3405")]
    [InlineData(3, "0|0|4590|3435|4500|3000")]
    [InlineData(4, "0|0|4590|3435|4500|3000")]
    [InlineData(5, "0|0|6990|3990|6750|3405")]
    public void A_child_of_each_BorderStyle_opens_at_its_own_size(int style, string expected)
    {
        var run = Run("Form1.Show\nDoEvents\n" + Geometry("Form1") + "\nForm1.Width = Form1.Width\nForm1.Height = Form1.Height\nForm1.Move Form1.Left, Form1.Top, Form1.Width, Form1.Height",
            designerLines: $"   BorderStyle = {style}", mdiClientWidth: 9000, mdiClientHeight: 6000, clientWidth: 4500, clientHeight: 3000);

        Printed(run, [.. InitialShow, expected]);
    }

    // A child as large as the workspace brings no scroll bars, nor does one that's less than half a pixel larger. VB6's workspace is always whole
    // pixels. HexIDE's isn't when the MDI form was saved with an odd size, so the second row checks the exact fit alone.
    [AvaloniaTheory]
    [InlineData(9000, 6000, "0|0|6990|3990|6750|3405", "8940|5940", "8685|5685")]
    [InlineData(9001, 6000, "", "", "")]
    public void A_child_that_exactly_fits_brings_no_scroll_bars(int width, int height, string opens, string fits, string past)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            {Geometry("Form1")}
            Dim w As Single, h As Single
            w = MDIForm1.ScaleWidth: h = MDIForm1.ScaleHeight
            Form1.Move 0, 0, w, h
            Debug.Print (MDIForm1.ScaleWidth = w) & "|" & (MDIForm1.ScaleHeight = h) & "|" & MDIForm1.ScaleWidth & "|" & MDIForm1.ScaleHeight
            Form1.Move 0, 0, w + 7, h
            Debug.Print (MDIForm1.ScaleWidth = w) & "|" & (MDIForm1.ScaleHeight = h)
            Form1.Move -7, 0, 3000, 2400
            Debug.Print (MDIForm1.ScaleWidth = w) & "|" & (MDIForm1.ScaleHeight = h)
            Form1.Move -8, 0
            Debug.Print (MDIForm1.ScaleWidth = w) & "|" & (MDIForm1.ScaleHeight = h - 255)
            Form1.Move 0, 0, w + 8, h
            Debug.Print MDIForm1.ScaleWidth & "|" & MDIForm1.ScaleHeight
            """, mdiClientWidth: width, mdiClientHeight: height);

        run.Errors.Should().BeEmpty();
        var printed = run.Log.Where(line => line.Contains('|') && !line.Contains("Load", StringComparison.Ordinal)).ToList();
        printed[1].Should().StartWith("True|True|");
        if (opens == "")
            return;
        printed[0].Should().Be(opens);
        printed[1].Should().Be("True|True|" + fits);
        printed.Skip(2).Take(3).Should().Equal("True|True", "True|True", "True|True");
        printed[5].Should().Be(past);
    }

    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("o")]
    public void A_hidden_child_moves_and_resizes_before_Show(string child)
    {
        var run = Run($"""
            MDIForm1.Show
            Load Form1
            DoEvents
            Dim o As Object
            Set o = Form1
            Debug.Print {child}.Visible
            {child}.Left = 300
            Debug.Print CStr({child}.Left)
            {child}.Width = 2500
            Debug.Print CStr({child}.Width)
            {child}.Show
            Debug.Print "after Show"
            DoEvents
            """, mdiBlocks: "   AutoShowChildren = 0", mdiClientWidth: 9000, mdiClientHeight: 6000);

        run.Errors.Should().BeEmpty();
        run.Log.SkipWhile(line => line != "False").Should().Equal("False", "300", "Form1 Resize", "2500",
            "Form1 Resize", "after Show", "Form1 Activate");
    }

    [AvaloniaTheory]
    [InlineData("Me")]
    [InlineData("o")]
    public void The_child_can_move_and_resize_in_its_own_Load(string child)
    {
        var run = Run("Form1.Show: Debug.Print \"after Show\": DoEvents", form1Load: $"""
            Dim o As Object
            Set o = Me
            {child}.Left = 300
            {child}.Top = 200
            Debug.Print {child}.Left & "|" & {child}.Top
            {child}.Move 60, 75, 3000, 1800
            Debug.Print {child}.Width & "|" & {child}.Height
            {child}.Width = 2500
            Debug.Print CStr({child}.Width)
            {child}.Height = 2400
            Debug.Print CStr({child}.Height)
            """, mdiClientWidth: 9000, mdiClientHeight: 6000);

        Printed(run, [.. InitialShow[..4], "300|200", "Form1 Resize", "3000|1800", "Form1 Resize", "2500",
            "Form1 Resize", "2400", .. InitialShow[4..6], "after Show", .. InitialShow[6..]]);
    }

    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("o")]
    public void A_child_outside_the_workspace_adds_scroll_bars_without_raising_Resize(string child)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            Dim o As Object
            Set o = Form1
            Debug.Print MDIForm1.ScaleWidth & "|" & MDIForm1.ScaleHeight
            {child}.Left = 8000
            Debug.Print CStr(MDIForm1.ScaleHeight)
            {child}.Left = -500
            Debug.Print CStr(MDIForm1.ScaleHeight)
            {child}.Left = 0
            {child}.Top = 5000
            Debug.Print CStr(MDIForm1.ScaleWidth)
            DoEvents
            """, mdiClientWidth: 9000, mdiClientHeight: 6000);

        Printed(run, [.. InitialShow, "8940|5940", "5685", "5685", "8685"]);
    }

    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("o")]
    public void Fractional_pixel_Move_retains_outer_twips_at_high_scaling(string child)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            Dim o As Object
            Set o = Form1
            Debug.Print "before Move"
            {child}.Move 0, 0, 2620, 1905
            Debug.Print {child}.Left & "|" & {child}.Top & "|" & {child}.Width & "|" & {child}.Height
            Debug.Print {child}.ScaleWidth & "|" & {child}.ScaleHeight
            """, scaling: 1.5, mdiClientWidth: 9000, mdiClientHeight: 6000);

        run.Errors.Should().BeEmpty();
        run.Log.Take(run.Log.Count - 1).Should().Equal([.. InitialShow, "before Move", "Form1 Resize", "0|0|2620|1905"]);
        TestContext.Current.TestOutputHelper?.WriteLine($"ScaleWidth|ScaleHeight at 1.5: {run.Log[^1]}");
    }

    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("o")]
    public void Moving_an_inactive_child_keeps_the_other_child_and_stacking(string child)
    {
        int[]? stacking = null;
        var run = Run($"""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            Dim o As Object
            Set o = Form1
            Dim oldLeft As Single, oldTop As Single
            oldLeft = Form2.Left: oldTop = Form2.Top
            Debug.Print "before Move"
            {child}.Move 600, 900
            Debug.Print {child}.Left & "|" & {child}.Top
            Debug.Print (Form2.Left = oldLeft) & "|" & (Form2.Top = oldTop) & "|" & MDIForm1.ActiveForm.Name
            DoEvents
            """, mdiClientWidth: 9000, mdiClientHeight: 6000, onOutput: (window, line) =>
        {
            if (line is "before Move" or "True|True|Form2")
            {
                var indices = window.GetVisualDescendants().OfType<MdiChildFrame>()
                    .OrderBy(frame => frame.Name).Select(frame => frame.ZIndex).ToArray();
                indices.Should().HaveCount(2).And.BeInAscendingOrder();
                if (line == "before Move")
                    stacking = indices;
                else
                    indices.Should().Equal(stacking!);
            }
        });

        Printed(run, [.. InitialShow, .. SecondShow, "before Move", "600|900", "True|True|Form2"]);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void A_caption_drag_starts_from_the_programmed_position(double scaling)
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form1.Move 307, 200
            """, scaling: scaling, mdiClientWidth: 9000, mdiClientHeight: 6000, input: window =>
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
            FormMembers.Read(child, "Left").Value.Should().Be(607f);
            FormMembers.Read(child, "Top").Value.Should().Be(425f);
        });

        Printed(run, InitialShow);
    }

    private const string ProbeBounds = "300|300|4500|3000";
    private const string MoveWhileMinimized = "384|A form can't be moved or sized while minimized or maximized";

    public static TheoryData<string, bool, string, string, bool, int> ChildGeometryArguments()
    {
        var data = new TheoryData<string, bool, string, string, bool, int>();
        foreach (var child in new[] { "Form1", "o" })
        foreach (var hidden in new[] { false, true })
        {
            // #7839's odd and bad arguments probe. Through an Object VB6 gives 13 for the first argument's Null too (#8211).
            // It follows the #1474 named-argument rules (named-arguments.md).
            data.Add(child, hidden, "Move 600, 900, -10, 2400", ProbeBounds, false, 5);
            data.Add(child, hidden, "Move 600, 900, 3000, -10", ProbeBounds, false, 5);
            data.Add(child, hidden, "Move 3E+9", ProbeBounds, false, 6);
            data.Add(child, hidden, "Move 600, 900, 3E+9", ProbeBounds, false, 6);
            data.Add(child, hidden, "Move \"x\"", ProbeBounds, false, 13);
            data.Add(child, hidden, "Move 600, Null", ProbeBounds, false, 13);
            data.Add(child, hidden, "Move 600, 600, Null", ProbeBounds, false, 13);
            data.Add(child, hidden, "Move 600, 600, 3000, Null", ProbeBounds, false, 13);
            data.Add(child, hidden, "Move Null", ProbeBounds, false, child == "o" ? 13 : 94);
            data.Add(child, hidden, "Move 600, , 3000", ProbeBounds, false, 448);
            data.Add(child, hidden, "Move 600, 900, , 2400", ProbeBounds, false, 448);
            data.Add(child, hidden, "Move 600.5, 900.5, 3000.5, 2400.5", "600|900|3000|2400", true, 0);
            data.Add(child, hidden, "Move \"600\", \"900\"", "600|900|4500|3000", false, 0);
            data.Add(child, hidden, "Move Left:=600, Top:=900", child == "o" ? ProbeBounds : "600|900|4500|3000",
                false, child == "o" ? 448 : 0);
            data.Add(child, hidden, "Move Empty", "0|300|4500|3000", false, 0);
            data.Add(child, hidden, "Move True, 900", "-1|900|4500|3000", false, 0);
            data.Add(child, hidden, "Move -600, -900", "-600|-900|4500|3000", false, 0);
            data.Add(child, hidden, "Move 600, 900, 4500, 3000", "600|900|4500|3000", false, 0);
            data.Add(child, hidden, "Left = Null", ProbeBounds, false, child == "o" ? 13 : 94);     // measured both ways (#7569)
            data.Add(child, hidden, "Left = \"x\"", ProbeBounds, false, 13);
            data.Add(child, hidden, "Left = 3E+9", ProbeBounds, false, 6);
            data.Add(child, hidden, "Width = -10", ProbeBounds, false, 380);
        }
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(ChildGeometryArguments))]
    public void A_childs_geometry_checks_arguments_before_changing_anything(string child, bool hidden, string statement,
        string bounds, bool resize, int error)
    {
        var run = RunGeometryProbe($"""
            {child}.{statement}
            Debug.Print CStr(Err.Number)
            {Bounds(child)}
            """, hidden);

        run.Errors.Should().BeEmpty();
        var log = run.Log.SkipWhile(line => line != "before statement");
        if (resize)
            log.Should().Equal("before statement", "Form1 Resize", error.ToString(), bounds);
        else
            log.Should().Equal("before statement", error.ToString(), bounds);
    }

    [AvaloniaTheory]
    [InlineData("Form1.Move", "Argument not optional")]
    [InlineData("Form1.Move , 900", "Argument not optional")]
    [InlineData("Form1.Move Width:=3000", "Argument not optional")]
    [InlineData("Form1.Move 1, 2, 3, 4, 5", "Wrong number of arguments or invalid property assignment")]
    [InlineData("o.Move", "Argument not optional")]
    [InlineData("o.Move 1, 2, 3, 4, 5", "Wrong number of arguments or invalid property assignment")]
    public void Child_Move_shares_the_ordinary_forms_arity_errors(string statement, string description)
    {
        var run = RunGeometryProbe($"""
            {statement}
            Debug.Print "after statement"
            """, hidden: false);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>()
            .Which.Message.Should().Contain(description);
        run.Log[^1].Should().Be("before statement");
    }

    public static TheoryData<string, bool> ChildVisibilityAndBinding() =>
        new() { { "Form1", false }, { "o", false }, { "Form1", true }, { "o", true } };

    [AvaloniaTheory]
    [MemberData(nameof(ChildVisibilityAndBinding))]
    public void A_minimized_child_checks_Move_types_before_384_and_keeps_its_normal_bounds(string child, bool hidden)
    {
        var statements = new (string Statement, string Error)[]
        {
            ("Left = 300", MoveWhileMinimized), ("Top = 200", MoveWhileMinimized),
            ("Width = 3000", MoveWhileMinimized), ("Height = 2400", MoveWhileMinimized),
            ("Move 100, 150", MoveWhileMinimized), ("Move 60, 75, 2000, 1800", MoveWhileMinimized),
            ("Move \"x\"", "13"), ("Move Null", child == "o" ? "13" : "94"), ("Move 600, Null", "13"),
            ("Move 600, , 3000", "448|Named argument not found"),
            ("Move 600, 900, , 2400", "448|Named argument not found"),
            ("Move 600, 900, -10, 2400", MoveWhileMinimized), ("Move 3E+9", MoveWhileMinimized),
            ("Left = 3E+9", "6")
        };
        var cases = string.Join('\n', statements.Select(row => $"""
            {child}.{row.Statement}
            Debug.Print CStr(Err.Number){(row.Error.Contains('|') ? " & \"|\" & Err.Description" : "")}
            Err.Clear
            """));
        var run = RunGeometryProbe($"""
            Dim oldLeft As Single, oldTop As Single, oldWidth As Single, oldHeight As Single
            oldLeft = {child}.Left: oldTop = {child}.Top
            oldWidth = {child}.Width: oldHeight = {child}.Height
            {cases}
            Debug.Print ({child}.Left = oldLeft) & "|" & ({child}.Top = oldTop) & "|" & ({child}.Width = oldWidth) & "|" & ({child}.Height = oldHeight) & "|" & {child}.WindowState
            Debug.Print "before restore"
            {child}.WindowState = vbNormal
            {Bounds(child)}
            """, hidden, minimized: true);

        run.Errors.Should().BeEmpty();
        run.Log.SkipWhile(line => line != "before statement").Take(statements.Length + 3)
            .Should().Equal(["before statement", .. statements.Select(row => row.Error), "True|True|True|True|1", "before restore"]);
        run.Log.Should().ContainInOrder("before restore", ProbeBounds);
    }

    private static Result RunGeometryProbe(string code, bool hidden, bool minimized = false) => Run($"""
        MDIForm1.Show
        Load Form1
        DoEvents
        Dim o As Object
        Set o = Form1
        Debug.Print "set probe bounds"
        {(minimized ? "Form1.WindowState = vbMinimized: DoEvents" : "")}
        On Error Resume Next
        Debug.Print "before statement"
        {code}
        """, mdiBlocks: hidden ? "   AutoShowChildren = 0" : "", mdiClientWidth: 9000, mdiClientHeight: 6000,
        onOutput: (window, line) =>
        {
            if (line == "set probe bounds")
            {
                var child = window.GetVisualDescendants().OfType<MdiChildFrame>().Single();
                child.Place(child.Workspace!, new Rect(20, 20, 300, 200));
            }
        });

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
    [InlineData("Form1.Show vbModal", "Form.Show vbModal (MDI child)")]
    [InlineData("MDIForm1.Arrange 0", "MDIForm.Arrange")]
    public void Unimplemented_members_refuse_at_the_statement(string statement, string feature)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            Debug.Print "before"
            {statement}
            Debug.Print "after"
            """);

        Refusal(run, feature);
        run.Log[^1].Should().Be("before");
    }

    [AvaloniaTheory]
    [InlineData("StartUpPosition = 0", "Form.StartUpPosition (MDI child)")]
    [InlineData("Left = 100", "Form.StartUpPosition (MDI child)")]
    [InlineData("Top = 100", "Form.StartUpPosition (MDI child)")]
    [InlineData("   Begin VB.Menu mnuFile\r\n      Caption = \"File\"\r\n      WindowList = -1\r\n   End", "Menu.WindowList (MDI child)")]
    [InlineData("NegotiateMenus = -1", "Form.NegotiateMenus (MDI child)")]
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
    public void Loading_a_child_shows_its_loaded_parent_for_the_first_time()
    {
        // VB6 SP6, native and p-code: oracle PR #7187.
        var run = Run("""
            Load MDIForm1
            Load Form1
            Debug.Print "after Load"
            DoEvents
            Debug.Print MDIForm1.Visible & "|" & Form1.Visible
            """);

        Printed(run, "MDIForm1 Initialize", "MDIForm1 Load|False", "Form1 Initialize", "Form1 Load",
            "MDIForm1 Resize", "Form1 Resize", "after Load", "MDIForm1 Activate", "Form1 Activate", "True|True");
    }

    [AvaloniaFact]
    public void Showing_a_child_reshows_its_hidden_parent_without_parent_Resize_or_Activate()
    {
        // VB6 SP6, native and p-code: oracle PR #7187.
        var run = Run("""
            MDIForm1.Show
            DoEvents
            MDIForm1.Hide
            Form2.Show
            Debug.Print "after Show"
            DoEvents
            Debug.Print MDIForm1.Visible & "|" & Form2.Visible
            """);

        Printed(run, "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "MDIForm1 Activate",
            "Form2 Initialize", "Form2 Load", "Form2 Resize", "after Show", "Form2 Activate", "True|True");
    }

    [AvaloniaFact]
    public void Saved_AutoShowChildren_False_loads_children_hidden_until_each_is_shown()
    {
        // VB6 SP6, native and p-code: oracle PR #7187.
        var run = Run("""
            Load Form1
            Debug.Print Forms.Count & "|" & Forms(0).Name & "|" & Forms(1).Name
            Debug.Print MDIForm1.Visible & "|" & Form1.Visible & "|" & (MDIForm1.ActiveForm Is Nothing)
            Debug.Print Form1.Left & "|" & Form1.Top & "|" & Form1.Width & "|" & Form1.Height
            Form1.Show
            Debug.Print "after Show"
            DoEvents
            Load Form2
            Debug.Print Form2.Visible & "|" & Form2.Left & "|" & Form2.Top
            Form2.Visible = True
            Debug.Print "after Visible"
            DoEvents
            """, mdiBlocks: "   AutoShowChildren = 0", childLoadVisible: true);

        Printed(run, "Form1 Initialize", "MDIForm1 Initialize", "MDIForm1 Load|False", "Form1 Load|False",
            "2|MDIForm1|Form1", "False|False|True", "0|0|3720|2175", "MDIForm1 Resize", "Form1 Resize",
            "after Show", "MDIForm1 Activate", "Form1 Activate", "Form2 Initialize", "Form2 Load|False",
            "False|390|390", "Form2 Resize", "after Visible", "Form1 Deactivate", "Form2 Activate");
    }

    [AvaloniaFact]
    public void Assigning_AutoShowChildren_affects_future_loads_and_resets_on_reload()
    {
        // VB6 SP6, native and p-code: oracle PR #7187. Retain the instance across Unload.
        var run = Run("""
            MDIForm1.Show
            DoEvents
            MDIForm1.AutoShowChildren = False
            Load Form1
            Debug.Print MDIForm1.AutoShowChildren & "|" & Form1.Visible
            MDIForm1.AutoShowChildren = True
            Load Form2
            Debug.Print MDIForm1.AutoShowChildren & "|" & Form1.Visible & "|" & Form2.Visible
            DoEvents
            Dim parent As MDIForm1
            Set parent = MDIForm1
            Unload parent
            Load parent
            Debug.Print parent.AutoShowChildren
            """, mdiBlocks: "   AutoShowChildren = 0");

        Printed(run, "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "MDIForm1 Activate",
            "Form1 Initialize", "Form1 Load", "False|False", "Form2 Initialize", "Form2 Load", "Form2 Resize",
            "True|False|True", "Form2 Activate", "MDIForm1 QueryUnload|1", "Form1 QueryUnload|4",
            "Form2 QueryUnload|4", "Form1 Unload", "Form2 Unload", "MDIForm1 Unload", "MDIForm1 Load|False", "False");
    }

    [AvaloniaFact]
    public void Assigning_AutoShowChildren_False_over_a_saved_True_hides_later_loads()
    {
        // VB6 SP6, native and p-code: oracle PR #7187, qd.
        var run = Run("""
            MDIForm1.Show
            DoEvents
            MDIForm1.AutoShowChildren = False
            Load Form1
            Debug.Print MDIForm1.AutoShowChildren & "|" & Form1.Visible & "|" & Form1.Left & "|" & Form1.Top
            MDIForm1.AutoShowChildren = True
            Load Form2
            Debug.Print Form1.Visible & "|" & Form2.Visible & "|" & Form2.Left & "|" & Form2.Top
            DoEvents
            """);

        Printed(run, "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "MDIForm1 Activate",
            "Form1 Initialize", "Form1 Load", "False|False|0|0", "Form2 Initialize", "Form2 Load", "Form2 Resize",
            "False|True|390|390", "Form2 Activate");
    }

    [AvaloniaTheory]
    [InlineData("", false)]
    [InlineData("   AutoShowChildren = 0", false)]
    [InlineData("", true)]
    [InlineData("   AutoShowChildren = 0", true)]
    public void A_startup_child_uses_Show_and_hits_both_forms_breakpoints(string savedValue, bool ide)
    {
        // VB6 SP6, native and p-code: oracle PR #7187. Unload in Activate to let the run end on its own.
        var project = CreateProject(null, mdiBlocks: savedValue, childLoadVisible: true, childActivate: "Unload MDIForm1");
        project.StartupForm = project.Forms.Single(form => form.Name == "Form1");
        var debug = new DebugController();
        foreach (var form in project.Forms.Take(2))
        {
            var line = Array.FindIndex(FormCodeText.WholeFile(form).ReplaceLineEndings("\n").Split('\n'),
                text => text.Contains($"Debug.Print \"{form.Name} Load", StringComparison.Ordinal)) + 1;
            line.Should().BeGreaterThan(0);
            debug.SetBreakpoints(form.Name, [line]);
        }
        var breaks = new List<string>();
        debug.Stopped += stop => breaks.Add(stop.Module);

        var run = RunStartup(project, ide, debug, () =>
        {
            breaks.Should().Equal("MDIForm1");
            debug.Continue();
            Dispatcher.UIThread.RunJobs();
            breaks.Should().Equal("MDIForm1", "Form1");
            debug.Continue();
        });

        run.Errors.Should().BeEmpty();
        run.Log.Take(InitialShow.Length).Should().Equal("Form1 Initialize", "MDIForm1 Initialize", "MDIForm1 Load|False",
            "Form1 Load|False", "MDIForm1 Resize", "Form1 Resize", "MDIForm1 Activate", "Form1 Activate");
    }

    [AvaloniaFact]
    public void A_startup_parent_shows_children_from_its_own_Load_with_one_parent_Resize()
    {
        // VB6 SP6, native and p-code: oracle PR #7187, qj.
        var project = CreateProject(null, mdiLoad: """
                Form1.Show
                Load Form2
                """, childActivate: "If Me.Name = \"Form2\" Then Unload MDIForm1", childLoadVisible: true);
        project.StartupForm = project.Forms[0];

        var run = RunStartup(project, ide: false, new DebugController());

        run.Errors.Should().BeEmpty();
        run.Log.Take(13).Should().Equal("MDIForm1 Initialize", "MDIForm1 Load|False", "Form1 Initialize",
            "Form1 Load|False", "MDIForm1 Resize", "Form1 Resize", "Form2 Initialize", "Form2 Load|False", "Form2 Resize",
            "MDIForm1 Activate", "Form1 Activate", "Form1 Deactivate", "Form2 Activate");
        run.Log.Count(line => line == "MDIForm1 Resize").Should().Be(1);
    }

    [AvaloniaFact]
    public void Showing_the_parent_whose_Load_shows_a_child_raises_its_Resize_once()
    {
        // VB6 SP6, native and p-code: oracle PR #7187, qk.
        var run = Run("""
            MDIForm1.Show
            Debug.Print "after Show"
            DoEvents
            """, mdiLoad: "Form1.Show");

        Printed(run, "MDIForm1 Initialize", "MDIForm1 Load|False", "Form1 Initialize", "Form1 Load", "MDIForm1 Resize",
            "Form1 Resize", "after Show", "MDIForm1 Activate", "Form1 Activate");
    }

    [AvaloniaFact]
    public void Loading_the_parent_whose_Load_loads_a_child_leaves_the_parent_shown()
    {
        // VB6 SP6, native and p-code: oracle PR #7187, qk.
        var run = Run("""
            Load MDIForm1
            Debug.Print "after Load|" & MDIForm1.Visible
            DoEvents
            MDIForm1.Show
            Debug.Print "after Show"
            DoEvents
            """, mdiLoad: "Load Form2");

        Printed(run, "MDIForm1 Initialize", "MDIForm1 Load|False", "Form2 Initialize", "Form2 Load", "MDIForm1 Resize",
            "Form2 Resize", "after Load|True", "MDIForm1 Activate", "Form2 Activate", "after Show");
    }

    [AvaloniaFact]
    public void A_startup_parent_leaves_the_child_loaded_in_its_Load_hidden_until_child_Show()
    {
        // VB6 SP6, native and p-code: oracle PR #7187.
        var project = CreateProject(null, mdiBlocks: "   AutoShowChildren = 0",
            mdiLoad: "Load Form1", mdiActivate: """
                Debug.Print Form1.Visible
                Form1.Show
                """, childActivate: "Unload MDIForm1", childLoadVisible: true);
        project.StartupForm = project.Forms[0];

        var run = RunStartup(project, ide: false, new DebugController());

        run.Errors.Should().BeEmpty();
        run.Log.Take(9).Should().Equal("MDIForm1 Initialize", "MDIForm1 Load|False", "Form1 Initialize",
            "Form1 Load|False", "MDIForm1 Resize", "MDIForm1 Activate", "False", "Form1 Resize", "Form1 Activate");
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

    private static string Bounds(string name) =>
        $"""
        Debug.Print {name}.Left & "|" & {name}.Top & "|" & {name}.Width & "|" & {name}.Height
        """;

    private static void Printed(Result run, params string[] lines)
    {
        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(lines);
    }

    private static void Refusal(Result run, string feature, int issue = 5313)
    {
        var refusal = run.Errors.Should().ContainSingle().Which.Should().BeOfType<MDIFormRunRefusal>().Which;
        refusal.Feature.Should().Be(feature);
        refusal.Message.Should().Contain(feature).And.Contain($"#{issue}");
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

    internal static Result RunStartup(ProjectDefinition project, bool ide, DebugController debug, Action? onBreak = null,
        bool endsByItself = true)
    {
        var run = new Result([], []);
        using var cancel = new CancellationTokenSource();
        var host = Substitute.For<IProgramHost>();
        host.NotImplementedYet.Returns("Not implemented yet: {0}");
        host.StartupFormFailedToLoad(Arg.Any<string>(), Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
        using var engine = new InterpreterRunEngine(new RunEngineServices(host,
            Substitute.For<IProgramDialogWindows>(), () => false, () => false), debug);
        IEngineRun? engineRun = null;
        VBDebugConsole.Output += run.Log.Add;
        VBWindowContext.Faulted += Faulted;
        try
        {
            Task task;
            if (ide)
            {
                var start = engine.Prepare(project);
                start.Failure.Should().BeNull(start.Failure?.Text);
                engineRun = start.Run!;
                task = CheckEngineRun(engineRun);
            }
            else
                task = VBLoader.RunMadeProgram(project, cancel.Token, out _, debug);
            Dispatcher.UIThread.RunJobs();
            onBreak?.Invoke();
            Dispatcher.UIThread.RunJobs();
            if (!endsByItself)
                return run;
            task.IsCompleted.Should().BeTrue("unloading both forms ends the run");
            task.GetAwaiter().GetResult();
        }
        finally
        {
            engineRun?.End();
            debug.Stop();
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBWindowContext.Faulted -= Faulted;
            VBDebugConsole.Output -= run.Log.Add;
        }
        return run;

        void Faulted(VBWindowContext _, Exception error) => run.Errors.Add(error);

        static async Task CheckEngineRun(IEngineRun running)
        {
            var failure = await running.RunToEndAsync();
            failure.Should().BeNull(failure?.Text);
        }
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    internal static Result Run(string main, string designerLines = "", double scaling = 1, bool cancelChild = false,
        bool ordinaryForm = false, bool otherClientSize = false, Action<VBFormRuntime>? input = null,
        Action<VBProgram>? afterInput = null, string mdiBlocks = "", string mdiResize = "", string mdiEvents = "",
        bool childLoadVisible = false, string mdiLoad = "", string form1Resize = "", string form1Events = "",
        IDeserializeErrorSink? errorSink = null, Action<VBFormRuntime, string>? onOutput = null, int clientHeight = 2000,
        int? clientWidth = null, string form1Load = "", string form2Blocks = "", int mdiClientWidth = 4560,
        int mdiClientHeight = 3015, string? userControlName = null, bool userControlPlaceholder = false,
        string? userControlSource = null, bool thirdChild = false, bool logChildFocus = false, string form1Activate = "",
        string form1Deactivate = "", string form2Deactivate = "", bool form1Deactivates = true, bool logQueuedActivation = false,
        string form1Declarations = "", params string[] extraForms)
    {
        var project = CreateProject(main, designerLines, cancelChild, ordinaryForm, otherClientSize, mdiBlocks,
            mdiResize, mdiEvents, mdiLoad: mdiLoad, childLoadVisible: childLoadVisible, form1Resize: form1Resize,
            form1Events: form1Events, errorSink: errorSink, clientHeight: clientHeight, clientWidth: clientWidth,
            form1Load: form1Load, form2Blocks: form2Blocks, mdiClientWidth: mdiClientWidth, mdiClientHeight: mdiClientHeight,
            userControlName: userControlName, userControlPlaceholder: userControlPlaceholder,
            userControlSource: userControlSource, thirdChild: thirdChild, logChildFocus: logChildFocus,
            form1Activate: form1Activate, form1Deactivate: form1Deactivate, form2Deactivate: form2Deactivate,
            form1Deactivates: form1Deactivates, logQueuedActivation: logQueuedActivation, form1Declarations: form1Declarations);
        foreach (var extraForm in extraForms)
            project.AddForm(new FormDeserializer().Deserialize(project, extraForm.ReplaceLineEndings("\r\n"), new Sink())!);

        var run = new Result([], []);
        var owner = new Window();
        VBFormRuntime? window = null;
        var observedForm = ordinaryForm ? "Form1" : "MDIForm1";
        var program = new VBProgram(project, new VBWindowContext(new StandaloneStandardLib(owner, "")), null, definition =>
        {
            var view = VBLoader.OpenWindow(definition);
            if (definition.Name == observedForm && view is VBFormRuntime runtime)
            {
                window = runtime;
                window.SetRenderScaling(scaling);
            }
            return view;
        });
        void Faulted(VBWindowContext _, Exception error) => run.Errors.Add(error);
        void RuntimeError(VBWindowContext _, VBRunTimeException error) => run.Errors.Add(error);
        void CompileError(VBWindowContext _, VBCompileErrorException error) => run.Errors.Add(error);
        void Output(string line)
        {
            run.Log.Add(line);
            if (window is not null)
                onOutput?.Invoke(window, line);
        }
        VBDebugConsole.Output += Output;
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
                window.Should().NotBeNull();
                window!.UpdateLayout();
                input(window);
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
            VBDebugConsole.Output -= Output;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= RuntimeError;
            VBWindowContext.CompileError -= CompileError;
        }
        return run;
    }

    internal static ProjectDefinition CreateProject(string? main, string designerLines = "", bool cancelChild = false,
        bool ordinaryForm = false, bool otherClientSize = false, string mdiBlocks = "", string mdiResize = "",
        string mdiEvents = "", string mdiLoad = "", string mdiActivate = "", string childActivate = "",
        bool childLoadVisible = false, string form1Resize = "", string form1Events = "", IDeserializeErrorSink? errorSink = null,
        int clientHeight = 2000, int? clientWidth = null, string form1Load = "", string form2Blocks = "",
        int mdiClientWidth = 4560, int mdiClientHeight = 3015, string? userControlName = null,
        bool userControlPlaceholder = false, string? userControlSource = null, bool thirdChild = false,
        bool logChildFocus = false, string form1Activate = "", string form1Deactivate = "", string form2Deactivate = "",
        bool form1Deactivates = true, bool logQueuedActivation = false, string form1Declarations = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = main is not null };
        var components = new Dictionary<string, ComponentBaseClass>(StringComparer.OrdinalIgnoreCase);
        if (userControlName is not null && userControlPlaceholder)
        {
            // ProjectLoader registers a placeholder for a .ctl whose form part didn't load.
            components.Add($"P.{userControlName}", PlaceholderComponentClass.ForType($"P.{userControlName}"));
        }
        else if (userControlName is not null)
        {
            var module = new ModuleDefinition(project, userControlName, ModuleKind.UserControl);
            var source = (userControlSource ?? NestedUserControlProject.Control(userControlName)).ReplaceLineEndings("\r\n");
            var definition = new FormDeserializer().Deserialize(project, source, new Sink())!;
            module.UpdateFormPart(definition);
            module.UpdateCode(definition.Code);
            project.AddModule(module);
            var type = $"P.{userControlName}";
            components.Add(type, UserControlComponentClass.ForModule(type, definition, components));
        }
        AddForm($"""
            VERSION 5.00
            Begin VB.MDIForm MDIForm1
               BackColor = &H8000000C&
               Caption = "MDIForm1"
               ClientLeft = 120
               ClientTop = 465
               ClientWidth = {mdiClientWidth}
               ClientHeight = {mdiClientHeight}
               StartUpPosition = 3
            {mdiBlocks}
            End
            Attribute VB_Name = "MDIForm1"
            """, "MDIForm1", "MDIForm");
        AddChild("Form1", designerLines);
        AddChild("Form2", form2Blocks);
        if (thirdChild)
            AddChild("Form3", "");
        if (main is not null)
        {
            var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
            module.UpdateCode(("Sub Main()\r\n" + main + "\r\nEnd Sub\r\n").ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }
        return project;

        void AddChild(string name, string extra) => AddForm($"""
            VERSION 5.00
            Begin VB.Form {name}
               Caption = "{name}"
               ClientLeft = 60
               ClientTop = 345
               ClientWidth = {clientWidth ?? (otherClientSize ? 4800 : 3000)}
               ClientHeight = {clientHeight}
               ScaleWidth = {clientWidth ?? 3000}
               ScaleHeight = {clientHeight}
               {(ordinaryForm ? "" : "MDIChild = -1")}
            {extra}
            End
            Attribute VB_Name = "{name}"
            """, name, "Form");

        void AddForm(string header, string name, string prefix)
        {
            var load = prefix == "MDIForm" || childLoadVisible ? " & \"|\" & Me.Visible" : "";
            var cancel = cancelChild && name == "Form1" ? "Cancel = 1" : "";
            var resize = name == "Form1" ? form1Resize : prefix == "MDIForm" ? mdiResize : "";
            var extraEvents = prefix == "MDIForm" ? mdiEvents : name == "Form1" ? form1Events : "";
            var loadBody = prefix == "MDIForm" ? mdiLoad : name == "Form1" ? form1Load : "";
            var activateBody = prefix == "MDIForm" ? mdiActivate : name == "Form1" ? childActivate + form1Activate : childActivate;
            var deactivateBody = name == "Form1" ? logQueuedActivation ? "Me.Caption = \"changed\"" : form1Deactivate
                : name == "Form2" ? form2Deactivate : "";
            var focusEvents = (logChildFocus || logQueuedActivation) && prefix == "Form" ? $"""
                Private Sub Form_GotFocus()
                    Debug.Print "{name} GotFocus"
                End Sub
                Private Sub Form_LostFocus()
                    Debug.Print "{name} LostFocus"
                End Sub
                """ : "";
            var source = header + "\r\n" + (name == "Form1" && form1Declarations.Length > 0 ? form1Declarations + "\r\n" : "") + $"""
                Private Sub {prefix}_Initialize()
                    Debug.Print "{name} Initialize"
                End Sub
                Private Sub {prefix}_Load()
                    Debug.Print "{name} Load"{load}
                    {loadBody}
                End Sub
                Private Sub {prefix}_Resize()
                    Debug.Print "{name} Resize"
                    {resize}
                End Sub
                Private Sub {prefix}_Activate()
                    Debug.Print "{name} Activate"
                    {activateBody}
                End Sub
                Private Sub {(name == "Form1" && !form1Deactivates ? "Unused" : prefix)}_Deactivate()
                    Debug.Print "{name} Deactivate"
                    {deactivateBody}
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
                {focusEvents}
                """;
            project.AddForm(new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"),
                errorSink ?? new Sink(), extraComponents: components)!);
        }
    }

}
