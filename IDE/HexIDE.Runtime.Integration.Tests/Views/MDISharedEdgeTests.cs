using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Running;
using static HexIDE.Runtime.Integration.Tests.Views.MDIChildRuntimeTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
public class MDISharedEdgeTests
{
    private static readonly string Rc = Blocks(
        Picture("PB", 1, 300, 600, 2), Picture("PC", 1, 900, 300, 0), Picture("PE", 2, 2415, 300, 4),
        Picture("PA", 1, 0, 300, 1), Picture("PD", 2, 2715, 300, 3));

    private static readonly string Rc2 = Blocks(
        Picture("PC", 2, 2265, 300, 3), Picture("PB", 1, 900, 300, 2), Picture("PM", 1, 0, 300, 4),
        Picture("PK", 2, 2565, 450, 1), Picture("PZ", 1, 300, 600, 0));

    private static readonly string Rd = Blocks(Toolbar("TB", 420), Toolbar("TC", 840), Toolbar("TA", 0),
        Picture("PH", 1, 1260, 300, 3, "Visible = 0"));

    private static readonly string Qg = Blocks(Toolbar("Toolbar1", 0), Picture("Picture1", 1, 420, 600, 1),
        Picture("Picture2", 2, 2340, 300, 2), StatusBar);

    private static readonly string WithLeftBox = Blocks(StatusBar, Picture("Picture1", 1, 0, 600, 1),
        Toolbar("Toolbar1", 600), Picture("Picture2", 3, 1020, 1620, 3), Picture("Picture3", 2, 2340, 300, 4, "Visible = 0"));

    private const string StatusBar = """
           Begin MSComctlLib.StatusBar StatusBar1
              Align = 2
              Left = 0
              Top = 2640
              Width = 4560
              Height = 375
              BeginProperty Panels
                 NumPanels = 1
                 BeginProperty Panel1
                 EndProperty
              EndProperty
           End
        """;

    private static readonly string[] RcShow =
        ["4500|1155", "PA|4560|300", "PB|4560|600", "PC|4560|300", "PD|4560|300", "PE|4560|300"];
    private static readonly string[] Rc2Show =
        ["4500|1005", "PM|4560|300", "PZ|4560|600", "PB|4560|300", "PK|4560|450", "PC|4560|300"];
    private static readonly string[] QgShow = ["4500|1260", "Picture1|4560|600", "Picture2|4560|300"];
    private static readonly string[] WithLeftBoxShow = ["3600|1560", "Picture1|4560|600", "Picture3|4560|300", "Picture2|900|1620"];

    [AvaloniaFact]
    public void Rc_height_then_hide_only_resizes_the_box_whose_height_changed()
    {
        var run = Show(Rc, """
            Debug.Print .PA.Top & "|" & .PB.Top & "|" & .PC.Top & "|" & .PD.Top & "|" & .PE.Top & "|" & .ScaleHeight
            .PB.Height = 900
            Debug.Print .PC.Top & "|" & .ScaleHeight
            .PA.Visible = False
            Debug.Print .PA.Top & "|" & .PB.Top & "|" & .PC.Top & "|" & .ScaleHeight
            """, ["PA", "PB", "PC", "PD", "PE"]);

        Printed(run, RcShow, "0|300|900|2715|2415|1155", "PB|4560|900", "1200|855", "0|0|900|1155");
    }

    [AvaloniaFact]
    public void Rc_hiding_the_outer_bottom_box_leaves_it_at_the_edge()
    {
        var run = Show(Rc, """
            .PD.Visible = False
            Debug.Print .PD.Top & "|" & .PE.Top
            """, ["PA", "PB", "PC", "PD", "PE"]);

        Printed(run, RcShow, "2715|2715");
    }

    [AvaloniaFact]
    public void Rc_widening_the_form_resizes_every_box_in_stack_order()
    {
        var run = Show(Rc, """
            .PB.Height = 900
            .Width = .Width + 1500
            DoEvents
            Debug.Print .PA.Top & "|" & .PB.Top & "|" & .PC.Top & "|" & .PD.Top & "|" & .PE.Top & "|" & .ScaleHeight
            """, ["PA", "PB", "PC", "PD", "PE"]);

        Printed(run, RcShow, "PB|4560|900", "MDIForm1 Resize", "6000|855", "PA|6060|300", "PB|6060|900",
            "PC|6060|300", "PD|6060|300", "PE|6060|300", "0|300|1200|2715|2415|855");
    }

    [AvaloniaFact]
    public void Rc_heightening_the_form_raises_only_the_forms_resize()
    {
        // qg step 6 measured the same height-only change with PictureBoxes on both horizontal edges.
        // The area adds 600 to rc's initial 1155.
        var run = Show(Rc, """
            .Height = .Height + 600
            DoEvents
            """, ["PA", "PB", "PC", "PD", "PE"]);

        Printed(run, RcShow, "MDIForm1 Resize", "4500|1755");
    }

    [AvaloniaTheory]
    [InlineData("PK", "PC", "2565|2715")]
    [InlineData("PZ", "PB", "300|300")]
    public void Rc2_uses_saved_positions_for_the_initial_order_and_closes_up_after_a_hide(
        string hidden, string inside, string tops)
    {
        var run = Show(Rc2, $"""
            Debug.Print .PM.Top & "|" & .PZ.Top & "|" & .PB.Top & "|" & .PK.Top & "|" & .PC.Top
            .{hidden}.Visible = False
            Debug.Print .{hidden}.Top & "|" & .{inside}.Top
            """, ["PM", "PZ", "PB", "PK", "PC"]);

        Printed(run, Rc2Show, "0|300|900|2565|2265", tops);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Rd_hidden_box_follows_the_toolbar_stack_without_taking_space(double scaling)
    {
        var run = Show(Rd, """
            Debug.Print .TA.Top & "|" & .TB.Top & "|" & .TC.Top & "|" & .PH.Top & "|" & .PH.Visible & "|" & .ScaleHeight
            .TB.Visible = False
            Debug.Print .TB.Top & "|" & .TC.Top & "|" & .PH.Top & "|" & .ScaleHeight
            """, ["PH"], scaling);

        Printed(run, ["4500|1695", "PH|4560|300"], "0|420|840|1260|False|1695", "420|420|840|2115");
    }

    [AvaloniaTheory]
    [InlineData("Toolbar1", "Picture1", "0|0|1680", 1)]
    [InlineData("StatusBar1", "Picture2", "2640|2715|1635", 1)]
    [InlineData("Toolbar1", "Picture1", "0|0|1680", 1.5)]
    [InlineData("StatusBar1", "Picture2", "2640|2715|1635", 1.5)]
    public void Qg_the_outer_bars_share_the_edges_and_hiding_one_moves_its_neighbour(
        string bar, string picture, string afterHide, double scaling)
    {
        var run = Show(Qg, $"""
            Debug.Print .Toolbar1.Top & "|" & .Picture1.Top & "|" & .Picture2.Top & "|" & .StatusBar1.Top
            .{bar}.Visible = False
            Debug.Print .{bar}.Top & "|" & .{picture}.Top & "|" & .ScaleHeight
            """, ["Picture1", "Picture2"], scaling);

        Printed(run, QgShow, "0|420|2340|2640", afterHide);
    }

    [AvaloniaFact]
    public void Sf_bottom_order_uses_the_outside_of_the_box_even_when_the_outer_box_is_shorter()
    {
        var run = Show(Blocks(Picture("Picture5", 2, 2265, 450, 1), Picture("Picture4", 2, 2715, 300, 0)), """
            Debug.Print .Picture4.Top & "|" & .Picture5.Top & "|" & .ScaleHeight
            .Picture4.Visible = False
            Debug.Print .Picture4.Top & "|" & .Picture5.Top & "|" & .ScaleHeight
            """, ["Picture4", "Picture5"]);

        Printed(run, ["4500|2205", "Picture4|4560|300", "Picture5|4560|450"], "2715|2265|2205", "2715|2565|2505");
    }

    [AvaloniaFact]
    public void A_hidden_bottom_box_gets_initial_resize_before_the_left_box()
    {
        var run = Show(WithLeftBox, """
            Debug.Print .Picture3.Top & "|" & .Picture3.Visible & "|" & .ScaleHeight
            """, ["Picture1", "Picture2", "Picture3"]);

        Printed(run, WithLeftBoxShow, "2340|False|1560");
    }

    [AvaloniaFact]
    public void Hiding_the_toolbar_resizes_only_the_left_box()
    {
        // The 420-twip increase comes from step 3. Adding it to step 1 gives 2040 and 1980:
        // the measured run first showed Picture3 in step 2, which this run skips.
        var run = Show(WithLeftBox, """
            .Toolbar1.Visible = False
            Debug.Print .Picture2.Height & "|" & .ScaleHeight
            """, ["Picture1", "Picture2", "Picture3"]);

        Printed(run, WithLeftBoxShow, "Picture2|900|2040", "2040|1980");
    }

    [AvaloniaFact]
    public void A_saved_hidden_picture_alone_keeps_its_top_and_takes_no_space()
    {
        // Inferred from rd's hidden PH and the existing positioning rule for a lone hidden control.
        var run = Show(Picture("PH", 1, 1260, 300, 0, "Visible = 0"), """
            Debug.Print .PH.Top & "|" & .PH.Visible & "|" & .ScaleHeight
            """, ["PH"]);

        Printed(run, ["4500|2955", "PH|4560|300"], "1260|False|2955");
    }

    [AvaloniaFact]
    public void Showing_an_already_visible_box_is_a_no_op()
    {
        // Inferred from the ordinary form's Visible rule.
        var run = Show(Rc, """
            .PA.Visible = True
            Debug.Print .PA.Top & "|" & .PB.Top & "|" & .PC.Top & "|" & .PD.Top & "|" & .PE.Top & "|" & .ScaleHeight
            """, ["PA", "PB", "PC", "PD", "PE"]);

        Printed(run, RcShow, "0|300|900|2715|2415|1155");
    }

    [AvaloniaTheory]
    [InlineData("PK", "PictureBox", true)]
    [InlineData("TB", "Toolbar", true)]
    [InlineData("PH", "PictureBox", false)]
    [InlineData("StatusBar1", "StatusBar", true)]
    public void Showing_a_hidden_control_on_a_shared_edge_refuses_before_changing_layout(
        string control, string type, bool hideFirst)
    {
        var blocks = control switch { "PK" => Rc2, "StatusBar1" => Qg, _ => Rd };
        RefusesAssignment(blocks, hideFirst ? $".{control}.Visible = False" : "",
            $".{control}.Visible = True", $"{type} shown again on a shared edge");
    }

    [AvaloniaTheory]
    [InlineData("Top", "Top = 150")]
    [InlineData("Left", "Left = 150")]
    [InlineData("Move", "Move 150, 150, 3000, 900")]
    public void Shared_picture_box_coordinates_and_move_refuse_at_the_statement(string member, string statement) =>
        RefusesAssignment(Rc, "", $".PB.{statement}", $"PictureBox {member} on a shared edge");

    [AvaloniaFact]
    public void Shared_picture_box_height_refuses_if_it_would_resize_the_left_box() =>
        RefusesAssignment(WithLeftBox, "", ".Picture1.Height = 900", "PictureBox Height assignment");

    private static void RefusesAssignment(string blocks, string setup, string statement, string feature)
    {
        Func<(double Height, (double Left, double Top, bool Visible)[] Controls)>? readLayout = null;
        (double Height, (double Left, double Top, bool Visible)[] Controls) before = default;
        var run = Show(blocks, $"""
            {setup}
            DoEvents
            Debug.Print "before statement"
            {statement}
            Debug.Print "returned"
            """, [], onOutput: (window, line) =>
        {
            if (line != "before statement")
                return;
            var controls = window.GetVisualDescendants()
                .Where(control => control is VBPictureBox or VBToolbar or VBStatusBar).Cast<Control>().ToArray();
            controls.Should().NotBeEmpty();
            var workspace = window.Context.MdiWorkspace!;
            readLayout = () => (workspace.ClientSize.Height,
                controls.Select(control => (Canvas.GetLeft(control), Canvas.GetTop(control), VBVisibility.GetOwn(control))).ToArray());
            before = readLayout();
        });

        var refusal = run.Errors.Should().ContainSingle().Which.Should().BeOfType<MDIFormRunRefusal>().Which;
        refusal.Feature.Should().Be($"MDIForm ({feature})");
        refusal.Message.Should().Contain("#5313");
        run.Log[^1].Should().Be("before statement");
        var after = readLayout!();
        after.Height.Should().Be(before.Height);
        after.Controls.Should().Equal(before.Controls);
    }

    private static Result Show(string blocks, string statements, string[] pictures, double scaling = 1,
        Action<VBFormRuntime, string>? onOutput = null) => Run($"""
        MDIForm1.Show
        DoEvents
        With MDIForm1
            {statements}
        End With
        """, mdiBlocks: blocks, scaling: scaling, mdiResize: """Debug.Print ScaleWidth & "|" & ScaleHeight""",
        mdiEvents: Blocks(pictures.Select(name => $"""
            Private Sub {name}_Resize()
                Debug.Print "{name}|" & {name}.Width & "|" & {name}.Height
            End Sub
            """).ToArray()), onOutput: onOutput);

    private static void Printed(Result run, string[] initialResize, params string[] statements)
    {
        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(["MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize",
            .. initialResize, "MDIForm1 Activate", .. statements]);
    }

    private static string Picture(string name, int align, int top, int height, int tabIndex, string extra = "") => $"""
           Begin VB.PictureBox {name}
              Align = {align}
              TabIndex = {tabIndex}
              Top = {top}
              Width = 900
              Height = {height}
              {extra}
           End
        """;

    private static string Toolbar(string name, int top) => $"""
           Begin MSComctlLib.Toolbar {name}
              Align = 1
              Left = 0
              Top = {top}
              Width = 4560
              Height = 420
              ButtonHeight = 582
           End
        """;

    private static string Blocks(params string[] blocks) => string.Join("\r\n", blocks);
}
