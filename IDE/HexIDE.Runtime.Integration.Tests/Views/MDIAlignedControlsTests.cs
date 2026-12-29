using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.Debugging;
using static HexIDE.Runtime.Integration.Tests.Views.MDIChildRuntimeTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class MDIAlignedControlsTests
{
    private const string Menu = """
           Begin VB.Menu mnuFile
              Caption = "&File"
              Begin VB.Menu mnuExit
                 Caption = "E&xit"
              End
           End
        """;

    private static string Picture(string name, int align, int tabIndex, string extra = "") => $"""
           Begin VB.PictureBox {name}
              Align = {align}
              TabIndex = {tabIndex}
              Height = {(align == 2 ? 300 : 600)}
              Width = 900
              {extra}
           End
        """;

    private static string Blocks(params string[] blocks) => string.Join("\r\n", blocks);

    private static string Geometry(string name, bool child = false) =>
        $"{name}.Left & \"|\" & {name}.Top & \"|\" & {name}.Width & \"|\" & {name}.Height"
        + (child ? $" & \"|\" & {name}.ScaleWidth & \"|\" & {name}.ScaleHeight" : "");

    // #7090, steps 1–6 and 9: docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Menu_controls_and_children_share_the_measured_client_area(double scaling)
    {
        var run = Run($"""
            Debug.Print "before MDI Show"
            MDIForm1.Show
            Debug.Print "after MDI Show"
            DoEvents
            With MDIForm1
                Debug.Print .Width & "|" & .Height & "|" & .ScaleWidth & "|" & .ScaleHeight
            End With
            Debug.Print {Geometry("MDIForm1.Picture1")}
            Debug.Print {Geometry("MDIForm1.Picture2")}
            Debug.Print {Geometry("MDIForm1.Picture3")}
            Debug.Print "before Form1 Show"
            Form1.Show
            Debug.Print "after Form1 Show"
            DoEvents
            Debug.Print {Geometry("Form1", child: true)}
            Debug.Print "before Form2 Show"
            Form2.Show
            Debug.Print "after Form2 Show"
            DoEvents
            Debug.Print {Geometry("Form2")}
            Debug.Print "before Height"
            MDIForm1.Picture1.Height = 1200
            Debug.Print "after Height"
            DoEvents
            Debug.Print MDIForm1.ScaleWidth & "|" & MDIForm1.ScaleHeight
            Debug.Print {Geometry("MDIForm1.Picture3")}
            Debug.Print {Geometry("Form1", child: true)}
            Debug.Print "before Visible"
            MDIForm1.Picture2.Visible = False
            Debug.Print "after Visible"
            DoEvents
            Debug.Print MDIForm1.ScaleWidth & "|" & MDIForm1.ScaleHeight
            Debug.Print MDIForm1.Picture2.Visible & "|" & {Geometry("MDIForm1.Picture2")}
            Debug.Print MDIForm1.Picture3.Width & "|" & MDIForm1.Picture3.Height
            Debug.Print "before Width"
            MDIForm1.Width = MDIForm1.Width + 1500
            Debug.Print "after Width"
            DoEvents
            With MDIForm1
                Debug.Print .Width & "|" & .Height & "|" & .ScaleWidth & "|" & .ScaleHeight
            End With
            Debug.Print "before Unload"
            Unload MDIForm1
            Debug.Print "after Unload"
            """, scaling: scaling,
            mdiBlocks: Blocks(Picture("Picture3", 3, 2), Picture("Picture2", 2, 1), Picture("Picture1", 1, 0), Menu),
            mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight""",
            mdiEvents: Blocks(PictureResize(1), PictureResize(2), PictureResize(3)));

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(
            "before MDI Show", "MDIForm1 Initialize", "MDIForm1 Load|False",
            "MDIForm1 Resize", "3600|1755", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|1815",
            "after MDI Show", "MDIForm1 Activate", "4800|3600|3600|1755",
            "0|0|4560|600", "0|2415|4560|300", "0|600|900|1815",
            "before Form1 Show", "Form1 Initialize", "Form1 Load", "Form1 Resize", "after Form1 Show",
            "Form1 Activate", "0|0|3210|1365|2970|780",
            "before Form2 Show", "Form2 Initialize", "Form2 Load", "Form2 Resize", "after Form2 Show",
            "Form1 Deactivate", "Form2 Activate", "390|390|3210|1365",
            "before Height", "P3 Resize|900|1215", "P1 Resize|4560|1200", "after Height",
            "3345|900", "0|1200|900|1215", "0|0|3210|1365|2970|780",
            "before Visible", "P3 Resize|900|1515", "after Visible",
            "3345|1200", "False|0|2415|4560|300", "900|1515",
            "before Width", "MDIForm1 Resize", "4845|1200", "P1 Resize|6060|1200", "P2 Resize|6060|300",
            "after Width", "6300|3600|4845|1455",
            "before Unload", "MDIForm1 QueryUnload|1", "Form1 QueryUnload|4", "Form2 QueryUnload|4",
            "Form1 Unload", "Form2 Unload", "MDIForm1 Unload", "after Unload", "MDIForm1 Terminate",
            "Form1 Terminate", "Form2 Terminate");
    }

    private static string PictureResize(int number) => $"""
        Private Sub Picture{number}_Resize()
            Debug.Print "P{number} Resize|" & Picture{number}.Width & "|" & Picture{number}.Height
        End Sub
        """;

    // #7495, ta: VB6 SP6 native and p-code, oracle PR #7659.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void A_right_box_between_top_and_bottom_boxes_follows_the_measured_layout(double scaling)
    {
        var run = Run($"""
            MDIForm1.Show
            Debug.Print "Show returned"
            DoEvents
            Debug.Print {Geometry("MDIForm1.Picture3")}
            Debug.Print MDIForm1.Picture2.Left & "|" & MDIForm1.Picture2.Top
            Debug.Print MDIForm1.Picture1.Left & "|" & MDIForm1.Picture1.Top
            Form1.Show
            DoEvents
            Debug.Print {Geometry("Form1", child: true)}
            """, scaling: scaling,
            mdiBlocks: Blocks(Picture("Picture3", 4, 2), Picture("Picture2", 2, 1), Picture("Picture1", 1, 0), Menu),
            mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight""",
            mdiEvents: Blocks(PictureResize(1), PictureResize(2), PictureResize(3)));

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(
            "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "3600|1755",
            "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|1815", "Show returned", "MDIForm1 Activate",
            "3660|600|900|1815", "0|2415", "0|0",
            "Form1 Initialize", "Form1 Load", "Form1 Resize", "Form1 Activate", "0|0|3210|1365|2970|780");
    }

    // #7495, tb: VB6 SP6 native and p-code, oracle PR #7659.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void A_right_box_alone_follows_the_measured_layout(double scaling)
    {
        var run = Run($"""
            MDIForm1.Show
            Debug.Print "Show returned"
            DoEvents
            With MDIForm1
                Debug.Print {Geometry(".Picture3")}
                Form1.Show
                DoEvents
                Debug.Print {Geometry("Form1")}
            End With
            """, scaling: scaling, mdiBlocks: Blocks(Picture("Picture3", 4, 0), Menu),
            mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight""", mdiEvents: PictureResize(3));

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(
            "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "3600|2655",
            "P3 Resize|900|2715", "Show returned", "MDIForm1 Activate", "3660|0|900|2715",
            "Form1 Initialize", "Form1 Load", "Form1 Resize", "Form1 Activate", "0|0|2820|1875");
    }

    // #7495, tc: VB6 SP6 native and p-code, oracle PR #7659 and the round 2 measurements.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void A_right_box_saved_last_shows_its_boxes_in_the_measured_order(double scaling)
    {
        var run = Run($"""
            MDIForm1.Show
            Debug.Print "Show returned"
            DoEvents
            With MDIForm1
                Debug.Print {Geometry(".Picture3")}
                Debug.Print .ScaleWidth & "|" & .ScaleHeight
            End With
            """, scaling: scaling,
            mdiBlocks: Blocks(Picture("Picture1", 1, 0), Picture("Picture2", 2, 1), Picture("Picture3", 4, 2), Menu),
            mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight""",
            mdiEvents: Blocks(PictureResize(1), PictureResize(2), PictureResize(3)));

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(
            "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "3600|1755",
            "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|1815", "Show returned", "MDIForm1 Activate",
            "3660|600|900|1815", "3600|1755");
    }

    // #7090 step 6, with the window system's 301-device-pixel height for 201 DIPs at 150%.
    [AvaloniaFact]
    public void The_platform_report_after_a_width_assignment_does_not_raise_a_second_MDI_Resize()
    {
        var run = Run("""
            MDIForm1.Show
            Form1.Show
            Form2.Show
            MDIForm1.Picture1.Height = 1200
            MDIForm1.Picture2.Visible = False
            DoEvents
            """, scaling: 1.5,
            mdiBlocks: Blocks(Picture("Picture3", 3, 2), Picture("Picture2", 2, 1), Picture("Picture1", 1, 0), Menu),
            mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight""",
            mdiEvents: Blocks(PictureResize(1), PictureResize(2), PictureResize(3), """
                Public Sub Widen()
                    Debug.Print "before Width"
                    Me.Width = Me.Width + 1500
                    Debug.Print "after Width"
                    DoEvents
                    Debug.Print Me.Width & "|" & Me.Height & "|" & Me.ScaleWidth & "|" & Me.ScaleHeight
                End Sub
                """),
            input: window =>
            {
                // Deliver the rounded height on the platform path before assigning Width. The width change then
                // arrives through Avalonia's normal layout and dispatcher, as it does on the desktop.
                typeof(IWindowImpl).GetMethod("Resize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                    .Invoke(window.PlatformImpl, [new Size(window.ClientSize.Width, 301 / window.RenderScaling), WindowResizeReason.Unspecified]);
                Dispatcher.UIThread.RunJobs();
                window.Height.Should().Be(301 / window.RenderScaling);
                window.ExecuteSub("Widen");
                Dispatcher.UIThread.RunJobs();
            });

        run.Errors.Should().BeEmpty();
        run.Log.SkipWhile(line => line != "before Width").Should().Equal(
            "before Width", "MDIForm1 Resize", "4845|1200", "P1 Resize|6060|1200", "P2 Resize|6060|300",
            "after Width", "6300|3600|4845|1455");
    }

    // #5313 applies the measured form-width assignment's Resize order to the native resize path as well.
    // #7168 settles the edge order on a form whose file order differs.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Native_resize_dispatches_parent_Resize_before_aligned_Resizes(double scaling)
    {
        var run = Run("MDIForm1.Show\r\nDoEvents", scaling: scaling,
            mdiBlocks: Blocks(Picture("Picture1", 1, 2), Picture("Picture3", 3, 1), Picture("Picture2", 2, 0), Menu),
            mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight""",
            mdiEvents: Blocks(PictureResize(1), PictureResize(2), PictureResize(3)),
            input: window =>
            {
                // Avalonia 12's Resize is internal. Use a client size that is a whole number of device pixels at both scales.
                typeof(IWindowImpl).GetMethod("Resize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                    .Invoke(window.PlatformImpl, [new Size(404, 200), WindowResizeReason.User]);
                Dispatcher.UIThread.RunJobs();
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal("MDIForm1 Initialize", "MDIForm1 Load|False",
            "MDIForm1 Resize", "3600|1755", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|1815",
            "MDIForm1 Activate", "MDIForm1 Resize", "5100|1740", "P1 Resize|6060|600", "P2 Resize|6060|300", "P3 Resize|900|1800");
    }

    [AvaloniaFact]
    public void A_hidden_menu_does_not_take_up_client_space()
    {
        var run = Run("""
            MDIForm1.Show
            Debug.Print MDIForm1.Height & "|" & MDIForm1.ScaleHeight
            """, mdiBlocks: Menu.Replace("Caption = \"&File\"", "Caption = \"&File\"\r\n      Visible = 0"));
        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("3600|2955");
    }

    // Nonvisual controls use the existing ordinary-form runtime, as specified in #5313.
    [AvaloniaFact]
    public void Timer_CommonDialog_and_ImageList_can_load()
    {
        var run = Run("""
            Load MDIForm1
            Debug.Print MDIForm1.Controls.Count & "|" & MDIForm1.Timer1.Interval
            """, mdiBlocks: """
               Begin VB.Timer Timer1
                  Enabled = 0
                  Interval = 100
               End
               Begin MSComDlg.CommonDialog CommonDialog1
                  Tag = ""
               End
               Begin MSComctlLib.ImageList ImageList1
                  Tag = ""
               End
            """);
        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("3|100");
    }

    [AvaloniaFact]
    public void Winsock_Inet_and_MSComm_can_load()
    {
        var run = Run("""
            Load MDIForm1
            Debug.Print MDIForm1.Controls.Count & "|" & MDIForm1.W.Tag
            """, mdiBlocks: """
               Begin MSWinsockLib.Winsock W
                  Tag = "w"
               End
               Begin InetCtlsObjects.Inet N
                  Tag = ""
               End
               Begin MSCommLib.MSComm M
                  Tag = ""
               End
            """);
        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("3|w");
    }

    [AvaloniaTheory]
    [InlineData("VB.Label", "Label")]
    [InlineData("MSComctlLib.Toolbar", "Toolbar Align 0")]
    public void Other_controls_refuse_before_Initialize(string type, string name) =>
        Refuses($"   Begin {type} Control1\r\n      Tag = \"\"\r\n   End", $"MDIForm ({name})");

    [AvaloniaFact]
    public void An_ordinary_form_refuses_a_carried_WebBrowser_at_Load() =>
        LoadWithCarriedControl("Begin SHDocVwCtl.WebBrowser WebBrowser1\r\n   Tag = \"\"\r\nEnd", ordinaryForm: true)
            .Should().BeOfType<NotImplementedException>().Which.Message.Should()
            .Be("HexIDE cannot create WebBrowser1 (SHDocVwCtl.WebBrowser), which isn't implemented yet (#6995).");

    // #7500 records the VB6 rule for an unaligned control saved directly on an MDI form.
    [AvaloniaTheory]
    [InlineData("SHDocVwCtl.WebBrowser", "WebBrowser1", "")]
    [InlineData("ThirdParty.Widget", "Widget1", "")]
    [InlineData("ThirdParty.Widget", "Widget1", "\r\n   Align = 0")]
    [InlineData("ComctlLib.ImageList", "ImageList1", "")]
    public void An_unaligned_carried_control_refuses_as_on_an_ordinary_form(string type, string name, string alignLine)
    {
        var block = $"Begin {type} {name}\r\n   Tag = \"\"{alignLine}\r\nEnd";
        var ordinaryRefusal = LoadWithCarriedControl(block, ordinaryForm: true);
        ordinaryRefusal.Should().BeOfType<NotImplementedException>();
        var mdiRefusal = LoadWithCarriedControl(block, ordinaryForm: false);
        mdiRefusal.Message.Should().Be(ordinaryRefusal.Message);
        mdiRefusal.Should().BeOfType<NotImplementedException>();
    }

    private static Exception LoadWithCarriedControl(string block, bool ordinaryForm)
    {
        var form = ordinaryForm ? "Form1" : "MDIForm1";
        var run = Run($"Debug.Print \"before Load\"\r\nLoad {form}\r\nDebug.Print \"after Load\"",
            designerLines: ordinaryForm ? block : "", mdiBlocks: ordinaryForm ? "" : block,
            ordinaryForm: ordinaryForm, errorSink: Substitute.For<IDeserializeErrorSink>());
        run.Log.Should().Equal("before Load");
        return run.Errors.Should().ContainSingle().Which;
    }

    // #7242 names the saved shape in the refusal, including which class holds a nested control.
    [AvaloniaTheory]
    [InlineData("Begin ComctlLib.Toolbar Toolbar1\r\n   Align = 1\r\nEnd", "ComctlLib.Toolbar")]
    [InlineData("Begin VB.Data Data1\r\n   Align = 2\r\nEnd", "VB.Data")]
    [InlineData("Begin ThirdParty.Widget Widget1\r\n   Align = 1\r\nEnd", "ThirdParty.Widget")]
    [InlineData("Begin MSComctlLib.Toolbar Toolbar1\r\n   Index = 0\r\n   Align = 1\r\n   Begin VB.ComboBox Combo1\r\n      Tag = \"\"\r\n   End\r\nEnd", "Toolbar in a control array")]
    [InlineData("Begin MSComctlLib.Toolbar Toolbar1\r\n   Align = 1\r\n   Begin VB.Label Label1\r\n      Tag = \"\"\r\n   End\r\nEnd", "Toolbar hosting controls")]
    public void Refusals_name_the_carried_control_shape(string block, string feature) =>
        Refuses(block, $"MDIForm ({feature})", errorSink: Substitute.For<IDeserializeErrorSink>());

    // #7310, VB6 SP6 native and p-code, se2 in docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
    [AvaloniaFact]
    public void Toolbar_array_elements_stack_and_close_up_on_an_MDI_form()
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            With MDIForm1
                Debug.Print "shown|" & .Toolbar1(0).Top & "|" & .Toolbar1(1).Top
                Debug.Print "area|" & .ScaleWidth & "|" & .ScaleHeight
                .Toolbar1(0).Visible = False
                Debug.Print "hidden|" & .Toolbar1(0).Top & "|" & .Toolbar1(1).Top
            End With
            """, scaling: 1.5, mdiBlocks: Blocks(ToolbarRuntimeTests.ArrayToolbar(1, 420), ToolbarRuntimeTests.ArrayToolbar(0, 0)),
            errorSink: Substitute.For<IDeserializeErrorSink>());

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("shown|0|420", "area|4500|2115", "hidden|0|0");
    }

    [AvaloniaFact]
    public void Showing_a_hidden_toolbar_array_element_on_a_shared_MDI_edge_still_refuses()
    {
        var run = Run("""
            MDIForm1.Show
            MDIForm1.Toolbar1(0).Visible = False
            Debug.Print "before"
            MDIForm1.Toolbar1(0).Visible = True
            Debug.Print "after"
            """, mdiBlocks: Blocks(ToolbarRuntimeTests.ArrayToolbar(0, 0), ToolbarRuntimeTests.ArrayToolbar(1, 420)),
            errorSink: Substitute.For<IDeserializeErrorSink>());

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<MDIFormRunRefusal>()
            .Which.Feature.Should().Be("MDIForm (Toolbar shown again on a shared edge)");
        run.Log.Should().Contain("before").And.NotContain("after");
    }

    // #7310 uses the existing outside-in bottom edge layout for Toolbar arrays.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_bottom_toolbar_array_stacks_from_the_outside_in(bool ordinaryForm)
    {
        var form = ordinaryForm ? "Form1" : "MDIForm1";
        var blocks = Blocks(ToolbarRuntimeTests.ArrayToolbar(1, 2175, align: 2), ToolbarRuntimeTests.ArrayToolbar(0, 2595, align: 2));
        var run = Run($$"""
            {{form}}.Show
            DoEvents
            With {{form}}
                Dim outer As Single
                outer = .Toolbar1(0).Top
                Debug.Print "stack|" & (.Toolbar1(1).Top + .Toolbar1(1).Height = outer)
                .Toolbar1(0).Visible = False
                Debug.Print "closed|" & (.Toolbar1(1).Top = outer)
            End With
            """, designerLines: ordinaryForm ? blocks : "", mdiBlocks: ordinaryForm ? "" : blocks,
            ordinaryForm: ordinaryForm, clientWidth: 4560, clientHeight: 3015, errorSink: Substitute.For<IDeserializeErrorSink>());

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("stack|True", "closed|True");
    }

    [AvaloniaTheory]
    [InlineData("Begin VB.PictureBox Picture2\r\n   Align = 2\r\nEnd", "PictureBox")]
    public void Refusals_name_the_container_of_a_nested_control(string block, string feature) =>
        Refuses(Picture("Picture1", 1, 0, block), $"MDIForm ({feature} inside PictureBox)");

    [AvaloniaFact]
    public void A_carried_Toolbar_refuses_with_its_saved_MDI_PictureBox()
    {
        var run = Run("Load MDIForm1", mdiBlocks: Picture("Picture1", 1, 0, "Begin MSComctlLib.Toolbar Toolbar1\r\n   Align = 0\r\nEnd"));

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should()
            .Be("HexIDE cannot create Toolbar1, inside Picture1 (VB.PictureBox), which isn't implemented yet (#1088).");
        run.Log.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(0)]
    public void Unmeasured_Align_values_refuse_before_Initialize(int align) =>
        Refuses(Picture("Picture1", align, 0), $"MDIForm (PictureBox Align {align})");

    [AvaloniaFact]
    public void Two_controls_on_the_left_edge_refuse_before_Initialize() =>
        Refuses(Blocks(Picture("Picture2", 3, 1, "Left = 900"), Picture("Picture1", 3, 0)),
            "MDIForm (two aligned controls on the left edge)");

    [AvaloniaFact]
    public void Two_boxes_on_the_right_edge_refuse_before_Initialize() =>
        Refuses(Blocks(Picture("Picture2", 4, 1, "Left = 2760"), Picture("Picture1", 4, 0, "Left = 3660")),
            "MDIForm (two aligned controls on the right edge)");

    // #7495 round 2 leaves right-edge control arrays, positioning and Width before Show unmeasured.
    [AvaloniaFact]
    public void An_indexed_right_box_refuses_before_Initialize() =>
        Refuses(Picture("Picture3", 4, 0, "Index = 0"), "MDIForm (aligned PictureBox array on the right edge)");

    [AvaloniaTheory]
    [InlineData("Left = 120", "Left")]
    [InlineData("Top = 120", "Top")]
    [InlineData("Move 120, 120", "Move")]
    public void Direct_positioning_of_a_right_box_refuses(string statement, string member) =>
        Refuses(Blocks(Picture("Picture3", 4, 0), Menu), $"MDIForm (PictureBox {member} with a box on the right edge)",
            $"MDIForm1.Show\r\nMDIForm1.Picture3.{statement}");

    [AvaloniaFact]
    public void A_box_on_each_side_refuses_before_Initialize() =>
        Refuses(Blocks(Picture("Picture2", 4, 1), Picture("Picture1", 3, 0)),
            "MDIForm (aligned controls on the left and right edges)");

    [AvaloniaFact]
    public void Two_bottom_boxes_with_the_same_saved_outside_position_refuse_before_Initialize() =>
        Refuses(Blocks(Picture("Picture2", 2, 1, "Top = 2565\r\n   Height = 450"), Picture("Picture1", 2, 0, "Top = 2715")),
            "MDIForm (aligned controls with the same saved position)");

    [AvaloniaFact]
    public void A_saved_hidden_status_bar_refuses_before_Initialize() =>
        Refuses("""
               Begin MSComctlLib.StatusBar StatusBar1
                  Align = 2
                  Visible = 0
               End
            """, "MDIForm (control hidden at load)");

    // #7238, steps 1–5 with ScrollBars False: docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
    [AvaloniaTheory]
    [InlineData(1, "0")]
    [InlineData(1.5, "0")]
    [InlineData(1, "0 'False")]
    [InlineData(1, "False")]
    public void Saved_disabled_scroll_bars_leave_the_measured_workspace_for_overflowing_children(double scaling, string savedValue)
    {
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            Form1.Show
            DoEvents
            Debug.Print {Geometry("Form1")}
            Form2.Show
            DoEvents
            Debug.Print Form2.Width & "|" & Form2.Height
            MDIForm1.Picture3.Height = 1200
            DoEvents
            Debug.Print MDIForm1.ScaleWidth & "|" & MDIForm1.ScaleHeight
            MDIForm1.Width = MDIForm1.Width + 1500
            DoEvents
            With MDIForm1
                Debug.Print .Width & "|" & .Height & "|" & .ScaleWidth & "|" & .ScaleHeight
            End With
            """, scaling: scaling,
            mdiBlocks: Blocks($"   ScrollBars = {savedValue}",
                Picture("Picture1", 3, 1), Picture("Picture3", 1, 0), Picture("Picture2", 2, 2), Menu),
            mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight""",
            mdiEvents: Blocks(PictureResize(1), PictureResize(2), PictureResize(3)));

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(
            "MDIForm1 Initialize", "MDIForm1 Load|False",
            "MDIForm1 Resize", "3600|1755", "P3 Resize|4560|600", "P2 Resize|4560|300", "P1 Resize|900|1815",
            "MDIForm1 Activate", "Form1 Initialize", "Form1 Load", "Form1 Resize", "Form1 Activate", "0|0|3210|1365",
            "Form2 Initialize", "Form2 Load", "Form2 Resize", "Form1 Deactivate", "Form2 Activate", "3210|1365",
            "P1 Resize|900|1215", "P3 Resize|4560|1200", "3600|1155",
            "MDIForm1 Resize", "5100|1155", "P3 Resize|6060|1200", "P2 Resize|6060|300", "6300|3600|5100|1155");
    }

    // #7168, steps 1 and 4: docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
    [AvaloniaFact]
    public void Permuted_boxes_raise_Resize_by_edge_on_Show_and_the_assigned_box_last_on_Height()
    {
        var run = Run("""
            MDIForm1.Show
            Debug.Print "Show returned"
            MDIForm1.Picture3.Height = 1200
            Debug.Print "assignment returned"
            DoEvents
            """, mdiBlocks: Blocks(Picture("Picture1", 3, 1), Picture("Picture3", 1, 0), Picture("Picture2", 2, 2), Menu),
            mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight""",
            mdiEvents: Blocks(PictureResize(1), PictureResize(2), PictureResize(3)));

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(
            "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "3600|1755",
            "P3 Resize|4560|600", "P2 Resize|4560|300", "P1 Resize|900|1815", "Show returned",
            "P1 Resize|900|1215", "P3 Resize|4560|1200", "assignment returned", "MDIForm1 Activate");
    }

    [AvaloniaTheory]
    [InlineData("Picture2.Height = 600", "Height")]
    [InlineData("Picture3.Width = 1200", "Width")]
    [InlineData("Picture1.Width = 1200", "Width")]
    public void Unmeasured_assignments_refuse_at_the_statement(string assignment, string member)
    {
        Refuses(Blocks(Picture("Picture3", 3, 2), Picture("Picture2", 2, 1), Picture("Picture1", 1, 0)),
            $"MDIForm (PictureBox {member} assignment)", $"MDIForm1.Show\r\nMDIForm1.{assignment}");
    }

    [AvaloniaFact]
    public void A_left_box_still_refuses_Width_assignment_at_the_statement() =>
        Refuses(Picture("Picture3", 3, 0), "MDIForm (PictureBox Width assignment)",
            "MDIForm1.Show\r\nMDIForm1.Picture3.Width = 1200");

    // #7495: none of these was measured in ta, tb or tc (oracle PR #7659).
    [AvaloniaTheory]
    [InlineData("Picture3.AutoSize = True", "AutoSize")]
    [InlineData("Picture3.Visible = False", "Visible")]
    [InlineData("Picture3.Height = 1200", "Height")]
    [InlineData("Picture3.Align = 1", "Align")]
    [InlineData("Picture3.ZOrder 1", "ZOrder")]
    [InlineData("Picture2.Visible = False", "Visible")]
    [InlineData("Picture1.Left = 300", "Left")]
    [InlineData("Picture2.Move 120, 120", "Move")]
    public void An_unmeasured_layout_change_with_a_right_box_refuses(string statement, string member) =>
        Refuses(Blocks(Picture("Picture3", 4, 2), Picture("Picture2", 2, 1), Picture("Picture1", 1, 0), Menu),
            $"MDIForm (PictureBox {member} with a box on the right edge)", $"MDIForm1.Show\r\nMDIForm1.{statement}");

    [AvaloniaTheory]
    [InlineData("box")]
    [InlineData("MDIForm1.Picture3")]
    public void A_right_box_refuses_Container_assignment(string receiver) =>
        Refuses(Blocks(Picture("Picture3", 4, 0), Menu), "MDIForm (PictureBox Container with a box on the right edge)", $"""
            MDIForm1.Show
            Dim box As Object
            Set box = MDIForm1.Picture3
            Set {receiver}.Container = MDIForm1
            """);

    [AvaloniaFact]
    public void A_right_box_with_saved_AutoSize_refuses_before_Initialize() =>
        Refuses(Picture("Picture3", 4, 0, "AutoSize = -1"), "MDIForm (PictureBox AutoSize with a box on the right edge)");

    [AvaloniaTheory]
    [InlineData("Visible = 0", "Visible")]
    [InlineData("", "layout")]
    public void An_unmeasured_saved_layout_with_a_right_box_refuses_before_Initialize(string saved, string member) =>
        Refuses(saved.Length == 0 ? Blocks(Picture("Picture3", 4, 1), Picture("Picture1", 1, 0)) : Picture("Picture3", 4, 0, saved),
            $"MDIForm (PictureBox {member} with a box on the right edge)");

    [AvaloniaFact]
    public void A_menu_height_change_with_a_right_box_refuses() =>
        Refuses(Blocks(Picture("Picture3", 4, 0), Menu), "MDIForm (menu bar height with a box on the right edge)",
            "MDIForm1.Show\r\nMDIForm1.mnuFile.Visible = False\r\nDoEvents");

    // #7495 round 4: ta, tb and tc (oracle PR #7659) use empty boxes and only two saved orders for the three edges.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void A_right_box_with_an_UpDown_refuses_before_Initialize(double scaling) =>
        Refuses(Blocks(Picture("Picture3", 4, 0, """
            Begin MSComCtl2.UpDown UpDown1
               Left = 120
               Top = 120
               Width = 255
               Height = 480
            End
            """), Menu), "MDIForm (PictureBox contents with a box on the right edge)", scaling: scaling);

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void An_unmeasured_order_of_three_boxes_refuses_before_Initialize(double scaling) =>
        Refuses(Blocks(Picture("Picture1", 1, 0), Picture("Picture3", 4, 2), Picture("Picture2", 2, 1), Menu),
            "MDIForm (PictureBox layout with a box on the right edge)", scaling: scaling);

    // #7495 round 5: none of these was measured in ta, tb or tc (oracle PR #7659).
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void A_saved_WindowState_with_a_right_box_refuses_before_Initialize(double scaling) =>
        Refuses(Blocks("   WindowState = 1", Picture("Picture3", 4, 0), Menu),
            "MDIForm (saved WindowState with a box on the right edge)", scaling: scaling);

    // #7495: ta, tb and tc (oracle PR #7659) measured some of these. None is implemented yet.
    [AvaloniaTheory]
    [InlineData("Width = MDIForm1.Width + 1500", "Width", "")]
    [InlineData("Width = MDIForm1.Width - 1500", "Width", "")]
    [InlineData("Width = MDIForm1.Width - 1", "Width", "")]
    [InlineData("Height = MDIForm1.Height + 900", "Height", "")]
    [InlineData("Move 300, 300, 6300, 4500", "Move", "")]
    [InlineData("WindowState = vbMaximized", "WindowState", "")]
    [InlineData("WindowState = vbMinimized", "WindowState", "")]
    [InlineData("Picture3.Width = 1200", "PictureBox Width", "")]
    [InlineData("Picture3.Width = -10", "PictureBox Width", "")]
    [InlineData("Picture1.Height = 1200", "PictureBox Height", "")]
    [InlineData("Picture1.Height = -10", "PictureBox Height", "")]
    [InlineData("", "Height", "Me.Height = Me.Height + 900")]
    [InlineData("", "PictureBox Width", "Picture3.Width = 1200")]
    public void A_size_assigned_with_a_right_box_refuses(string statement, string member, string load) =>
        Refuses(Blocks(Picture("Picture3", 4, 2), Picture("Picture2", 2, 1), Picture("Picture1", 1, 0), Menu),
            $"MDIForm ({member} with a box on the right edge)",
            "MDIForm1.Show" + (statement.Length == 0 ? "" : $"\r\nMDIForm1.{statement}"), mdiLoad: load);

    [AvaloniaTheory]
    [InlineData(1, false)]
    [InlineData(1.5, false)]
    [InlineData(1, true)]
    public void A_width_assigned_after_DoEvents_in_the_first_Resize_refuses(double scaling, bool startup)
    {
        var blocks = Blocks(Picture("Picture3", 4, 0), Menu);
        const string resize = "DoEvents\r\nPicture3.Width = 1200";
        var run = startup
            ? RunStartup(CreateProject(null, mdiBlocks: blocks, mdiResize: resize, mdiEvents: PictureResize(3)),
                ide: false, new DebugController(), endsByItself: false)
            : Run("MDIForm1.Show", mdiBlocks: blocks, scaling: scaling, mdiResize: resize, mdiEvents: PictureResize(3));

        AssertRefusal(run, "MDIForm (PictureBox Width with a box on the right edge)");
        run.Log.Should().NotContain(line => line.StartsWith("P3 Resize|1200", StringComparison.Ordinal));
    }

    // #7495: a person's resize is put back without a Resize, and the program runs on.
    [AvaloniaTheory]
    [InlineData("drag", 1)]
    [InlineData("drag", 1.5)]
    [InlineData("shrink", 1)]
    [InlineData("shrink", 1.5)]
    [InlineData("snap", 1)]
    [InlineData("snap", 1.5)]
    [InlineData("maximize", 1)]
    [InlineData("maximize", 1.5)]
    public void A_person_resizing_a_form_with_a_right_box_finds_it_put_back(string route, double scaling)
    {
        Size before = default, after = default;
        var state = WindowState.Maximized;
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            Debug.Print "ready"
            DoEvents
            Debug.Print "running on|" & {Geometry("MDIForm1.Picture3")} & "|" & MDIForm1.Width & "|" & MDIForm1.WindowState
            """, scaling: scaling, mdiBlocks: Blocks(Picture("Picture3", 4, 0), Menu), mdiEvents: PictureResize(3),
            onOutput: (window, line) =>
            {
                if (line != "ready") return;
                before = window.ClientSize;
                for (var again = 0; again < 2; again++)
                {
                    if (route == "maximize")
                        window.WindowState = WindowState.Maximized;
                    else
                        Report(window, route == "shrink" ? new Size(before.Width - 100, before.Height)
                            : new Size(before.Width + 100, before.Height + 60),
                            route == "snap" ? WindowResizeReason.Unspecified : WindowResizeReason.User);
                    Dispatcher.UIThread.RunJobs();
                }
                window.UpdateLayout();
                after = window.ClientSize;
                state = window.WindowState;
            });

        run.Errors.Should().BeEmpty();
        // At 150% the platform rounds the size asked for to whole pixels.
        after.Width.Should().BeApproximately(before.Width, 0.5);
        after.Height.Should().BeApproximately(before.Height, 0.5);
        state.Should().Be(WindowState.Normal);
        run.Log.Should().Contain("running on|3660|0|900|2715|4800|0");
        run.Log.Count(line => line == "MDIForm1 Resize").Should().Be(1);
        run.Log.Count(line => line.StartsWith("P3 Resize|", StringComparison.Ordinal)).Should().Be(1);
        run.Log.Count(line => line.StartsWith("HexIDE put the MDI form back", StringComparison.Ordinal))
            .Should().Be(1, "it says why once in a run");
    }

    // A tiling window manager keeps the size it gives. The program runs on, reads the size it had, and nothing goes round.
    [AvaloniaTheory]
    [InlineData(1, false)]
    [InlineData(1.5, false)]
    [InlineData(1, true)]
    [InlineData(1.5, true)]
    public void A_size_the_window_system_insists_on_is_not_read_by_the_program(double scaling, bool shownAgain)
    {
        const string sizes = """
            Debug.Print "form|" & MDIForm1.Width & "|" & MDIForm1.Height & "|" & MDIForm1.ScaleWidth & "|" & MDIForm1.ScaleHeight
            Debug.Print "P1|" & MDIForm1.Picture1.Left & "|" & MDIForm1.Picture1.Top & "|" & MDIForm1.Picture1.Width & "|" & MDIForm1.Picture1.Height
            Debug.Print "P2|" & MDIForm1.Picture2.Left & "|" & MDIForm1.Picture2.Top & "|" & MDIForm1.Picture2.Width & "|" & MDIForm1.Picture2.Height
            Debug.Print "P3|" & MDIForm1.Picture3.Left & "|" & MDIForm1.Picture3.Top & "|" & MDIForm1.Picture3.Width & "|" & MDIForm1.Picture3.Height
            """;
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            {sizes}
            Debug.Print "ready"
            {sizes}
            DoEvents
            {(shownAgain ? "MDIForm1.Hide\r\nMDIForm1.Show\r\nDoEvents" : "")}
            Debug.Print "after"
            {sizes}
            Debug.Print "running on"
            """, scaling: scaling, mdiBlocks: Blocks(Picture("Picture3", 4, 2), Picture("Picture2", 2, 1), Picture("Picture1", 1, 0), Menu),
            mdiEvents: PictureResize(3),
            onOutput: (window, line) =>
            {
                if (line != "ready") return;
                var asked = 0;
                window.Resized += (_, e) =>
                {
                    if (e.ClientSize.Width != 500 && ++asked < 50)
                        Report(window, new Size(500, 400), WindowResizeReason.Unspecified);
                };
                Report(window, new Size(500, 400), WindowResizeReason.Unspecified);
                Dispatcher.UIThread.RunJobs();
                asked.Should().BeLessThan(10);
                window.ClientSize.Should().Be(new Size(500, 400));
            });

        run.Errors.Should().BeEmpty();
        run.Log[^1].Should().Be("running on");
        var ready = run.Log.ToList().IndexOf("ready");
        var before = run.Log.Skip(ready - 4).Take(4).ToArray();
        before[0].Should().StartWith("form|").And.NotContain("7500");
        run.Log.Skip(ready + 1).Where(line => !line.StartsWith("HexIDE put", StringComparison.Ordinal)).Take(4).Should().Equal(before, "a read straight after");
        run.Log.SkipWhile(line => line != "after").Skip(1).Take(4).Should().Equal(before, "a read after DoEvents");
        if (!shownAgain)
            run.Log.Count(line => line == "MDIForm1 Resize").Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Minimizing_and_restoring_a_form_with_a_right_box_raises_nothing(double scaling)
    {
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            Debug.Print "ready"
            DoEvents
            Debug.Print "minimized|" & MDIForm1.WindowState
            Debug.Print "restore"
            DoEvents
            Debug.Print "restored|" & {Geometry("MDIForm1.Picture3")} & "|" & MDIForm1.WindowState
            """, scaling: scaling, mdiBlocks: Blocks(Picture("Picture3", 4, 0), Menu), mdiEvents: PictureResize(3),
            onOutput: (window, line) =>
            {
                if (line is not ("ready" or "restore")) return;
                window.WindowState = line == "ready" ? WindowState.Minimized : WindowState.Normal;
                Dispatcher.UIThread.RunJobs();
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("ready", "minimized|1", "restore", "restored|3660|0|900|2715|0");
        run.Log.Count(line => line == "MDIForm1 Resize").Should().Be(1);
        run.Log.Should().NotContain(line => line.StartsWith("HexIDE put", StringComparison.Ordinal));
    }

    // The platform reports the same size again, rounded to another screen's pixels.
    [AvaloniaTheory]
    [InlineData(1, 1.5)]
    [InlineData(1.5, 1)]
    [InlineData(1, 1.75)]
    public void Moving_a_form_with_a_right_box_to_a_screen_with_another_scaling_changes_nothing(double from, double to)
    {
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            Debug.Print "ready"
            DoEvents
            Debug.Print "running on|" & {Geometry("MDIForm1.Picture3")}
            """, scaling: from, mdiBlocks: Blocks(Picture("Picture3", 4, 0), Menu), mdiEvents: PictureResize(3),
            onOutput: (window, line) =>
            {
                if (line != "ready") return;
                window.SetRenderScaling(to);
                var size = new Size(Math.Round(window.Width * to) / to, Math.Round(window.Height * to) / to);
                Report(window, size, WindowResizeReason.DpiChange);
                Dispatcher.UIThread.RunJobs();
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("running on|3660|0|900|2715");
        run.Log.Count(line => line == "MDIForm1 Resize").Should().Be(1);
        run.Log.Should().NotContain(line => line.StartsWith("HexIDE put", StringComparison.Ordinal));
    }

    // Avalonia 12's Resize is internal. Deliver what the platform reports.
    private static void Report(Window window, Size size, WindowResizeReason reason) =>
        typeof(IWindowImpl).GetMethod("Resize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(window.PlatformImpl, [size, reason]);

    [AvaloniaTheory]
    [InlineData(1, "")]
    [InlineData(1.5, ", MDIForm1.Picture3")]
    public void Controls_Add_with_a_right_box_refuses(double scaling, string container) =>
        Refuses(Blocks(Picture("Picture3", 4, 0), Menu), "MDIForm (Controls.Add with a box on the right edge)", $"""
            MDIForm1.Show
            Dim made As Object
            Set made = MDIForm1.Controls.Add("VB.CommandButton", "NewButton"{container})
            """, scaling: scaling);

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Loading_a_control_array_element_with_a_right_box_refuses(double scaling) =>
        Refuses(Blocks(Picture("Picture3", 4, 0), Menu, """
               Begin VB.Timer Timer1
                  Index = 0
                  Enabled = 0
               End
            """), "MDIForm (Load control array element with a box on the right edge)",
            "MDIForm1.Show", mdiLoad: "Load Timer1(1)", scaling: scaling);

    [AvaloniaFact]
    public void Assigning_a_control_from_another_form_into_a_right_box_refuses()
    {
        var run = Run("""
            Form1.Show
            Set Form1.Text1.Container = MDIForm1.Picture3
            """, mdiBlocks: Blocks(Picture("Picture3", 4, 0), Menu), designerLines: """
               Begin VB.TextBox Text1
                  Width = 900
                  Height = 300
               End
            """);

        AssertRefusal(run, "MDIForm (PictureBox Container with a box on the right edge)");
    }

    [AvaloniaFact]
    public void Top_height_with_a_left_neighbour_later_in_the_file_refuses() =>
        Refuses(Blocks(Picture("Picture1", 1, 1), Picture("Picture3", 3, 0)),
            "MDIForm (PictureBox Height assignment)", "MDIForm1.Show\r\nMDIForm1.Picture1.Height = 1200");

    [AvaloniaFact]
    public void Changing_visibility_when_two_controls_would_resize_refuses()
    {
        var bitmap = Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "SavePicture", "x24.bmp");
        // AutoSize makes the top PictureBox narrower. Hiding the bottom one would then resize the top and left.
        Refuses(Blocks(Picture("Picture3", 3, 2), Picture("Picture2", 2, 1), Picture("Picture1", 1, 0)),
            "MDIForm (PictureBox Visible assignment)", $"""
            MDIForm1.Show
            Dim p As Object
            Set p = MDIForm1.Picture1
            p.AutoSize = True
            Set p.Picture = LoadPicture({LoadPictureFileTests.Literal(bitmap)})
            MDIForm1.Picture2.Visible = False
            """);
    }

    [AvaloniaFact]
    public void A_saved_WindowList_below_the_top_level_refuses_before_Initialize() =>
        Refuses(Menu.Replace("Caption = \"E&xit\"", "Caption = \"E&xit\"\r\n         WindowList = -1"), "Menu.WindowList (MDI form)");

    [AvaloniaFact]
    public void A_second_saved_WindowList_refuses_before_Initialize() =>
        Refuses(Blocks(Menu.Replace("Caption = \"&File\"", "Caption = \"&File\"\r\n      WindowList = -1"), """
               Begin VB.Menu mnuWindow
                  Caption = "&Window"
                  WindowList = -1
               End
            """), "Menu.WindowList (MDI form)");

    [AvaloniaTheory]
    [InlineData("Debug.Print MDIForm1.mnuFile.WindowList")]
    [InlineData("MDIForm1.mnuFile.WindowList = True")]
    public void WindowList_access_on_the_MDI_form_refuses_at_the_statement(string statement) =>
        Refuses(Menu, "Menu.WindowList (MDI form)", $"MDIForm1.Show\r\n{statement}");

    [AvaloniaFact]
    public void On_an_ordinary_form_the_resized_client_resizes_an_aligned_PictureBox()
    {
        // #7126 and oracle PR #7166 measure top-aligned PictureBoxes spanning the client.
        var run = Run("""
            Form1.Show
            Debug.Print Form1.ScaleWidth & "|" & Form1.Picture1.Width
            Form1.Width = Form1.Width + 1500
            Debug.Print Form1.ScaleWidth & "|" & Form1.Picture1.Width
            """, designerLines: Picture("Picture1", 1, 0), ordinaryForm: true);
        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("3000|3000", "4500|4500");
    }

    // Overflow is inferred to be scroll bars in #7090. Exercise caption drag and scroll input in the real viewport.
    [AvaloniaTheory]
    [InlineData(1, 100)]
    [InlineData(1.5, 100)]
    [InlineData(1, -50)]
    [InlineData(1.5, -50)]
    public void A_child_dragged_past_the_workspace_can_be_scrolled_into_view(double scaling, int distance)
    {
        var run = Run("Form1.Show\r\nDoEvents", scaling: scaling, input: window =>
        {
            var title = window.GetVisualDescendants().OfType<Control>().Single(control => control.Name == "Title");
            var start = title.TranslatePoint(new Point(8, 8), window)!.Value;
            var end = start + new Vector(distance, distance);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var view = window.GetVisualDescendants().OfType<ScrollViewer>().Single();
            view.HorizontalScrollBarVisibility.Should().Be(ScrollBarVisibility.Visible);
            view.VerticalScrollBarVisibility.Should().Be(ScrollBarVisibility.Visible);
            view.Viewport.Should().Be(new Size(view.Width - 17, view.Height - 17));
            window.MouseWheel(start + new Vector(20, 20), new Vector(0, -3), RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            view.Offset.Y.Should().BeGreaterThan(0);
        });
        run.Errors.Should().BeEmpty();
    }

    // #7495: a form with no right-edge box keeps the events it had, by code and by a person's hand.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void A_form_with_a_left_box_resizes_as_it_did(double scaling)
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            MDIForm1.Width = MDIForm1.Width + 1500
            MDIForm1.Height = MDIForm1.Height + 900
            Debug.Print "drag"
            DoEvents
            Debug.Print "maximize"
            DoEvents
            Debug.Print "minimize"
            DoEvents
            Debug.Print "restore"
            DoEvents
            Debug.Print "end|" & MDIForm1.WindowState
            """, scaling: scaling, mdiBlocks: Blocks(Picture("Picture3", 3, 0), Menu),
            mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight & "|" & WindowState""", mdiEvents: PictureResize(3),
            onOutput: (window, line) =>
            {
                if (line == "drag")
                    typeof(IWindowImpl).GetMethod("Resize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                        .Invoke(window.PlatformImpl, [new Size(500, 400), WindowResizeReason.User]);
                else if (line is "maximize" or "minimize" or "restore")
                    window.WindowState = line == "maximize" ? WindowState.Maximized
                        : line == "minimize" ? WindowState.Minimized : WindowState.Normal;
                else
                    return;
                Dispatcher.UIThread.RunJobs();
            });

        run.Errors.Should().BeEmpty();
        // Recorded from main at ec1a6781f, before right-edge boxes. These are HexIDE's events, not VB6 measurements.
        run.Log.Should().Equal(
            "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "3600|2655|0", "P3 Resize|900|2715",
            "MDIForm1 Activate", "MDIForm1 Resize", "5100|2655|0", "MDIForm1 Resize", "5100|3555|0",
            "P3 Resize|900|3615", "drag", "MDIForm1 Resize", "6540|5640|0", "P3 Resize|900|5700", "maximize",
            "MDIForm1 Resize", "6540|5640|2", "minimize", "MDIForm1 Resize", "6540|5640|1", "restore",
            "MDIForm1 Resize", "6540|5640|0", "end|0");
    }

    private static void Refuses(string blocks, string feature, string? statement = null, IDeserializeErrorSink? errorSink = null,
        string mdiLoad = "", Action<VBFormRuntime, string>? onOutput = null, double scaling = 1, string mdiResize = "")
    {
        var run = Run(statement ?? "Load MDIForm1", mdiBlocks: blocks, errorSink: errorSink, mdiLoad: mdiLoad,
            onOutput: onOutput, scaling: scaling, mdiResize: mdiResize);
        AssertRefusal(run, feature);
        if (statement is null)
            run.Log.Should().BeEmpty();
    }

    private static void AssertRefusal(Result run, string feature)
    {
        var refusal = run.Errors.Should().ContainSingle().Which;
        var named = refusal.Should().BeOfType<MDIFormRunRefusal>("the statement should refuse the MDI feature: {0}", refusal.Message).Which;
        named.Feature.Should().Be(feature);
        named.Message.Should().Contain(feature).And.Contain("#5313");
    }
}
