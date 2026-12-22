using System.Collections.Generic;
using System.Linq;
using Avalonia.Headless;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Integration.Tests.Views.MDIChildRuntimeTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: #7191 and docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
public class MDIAlignedBarsTests
{
    private const string Menu = """
           Begin VB.Menu mnuFile
              Caption = "&File"
           End
        """;

    private static string Toolbar(string name = "Toolbar1", int align = 1, int height = 420, int? buttonHeight = 582,
        int top = 0, string extra = "") => $"""
           Begin MSComctlLib.Toolbar {name}
              Align = {align}
              Left = 0
              Top = {top}
              Width = 4560
              Height = {height}
              {(buttonHeight is { } saved ? $"ButtonHeight = {saved}" : "")}
              {extra}
           End
        """;

    private static string StatusBar(int? align = 2, string extra = "", string name = "StatusBar1", int top = 2640,
        int width = 4560) => $"""
           Begin MSComctlLib.StatusBar {name}
              {(align is { } saved ? $"Align = {saved}" : "")}
              Left = 0
              Top = {top}
              Width = {width}
              Height = 375
              BeginProperty Panels
                 NumPanels = 1
                 BeginProperty Panel1
                 EndProperty
              EndProperty
              {extra}
           End
        """;

    private static string Blocks(params string[] blocks) => string.Join("\r\n", blocks);

    private const string Scale = """Debug.Print ScaleWidth & "|" & ScaleHeight""";

    private static string Bounds(string control) =>
        $"""{control}.Left & "|" & {control}.Top & "|" & {control}.Width & "|" & {control}.Height""";

    // #7309, VB6 SP6 native and p-code, se1 in docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
    [AvaloniaFact]
    public void An_aligned_toolbar_holds_a_combo_and_keeps_it_in_place_when_the_mdi_form_widens()
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            With MDIForm1
                Debug.Print "area|" & .Toolbar1.Height & "|" & .ScaleWidth & "|" & .ScaleHeight
                Debug.Print "combo|" & .Combo1.Container.Name & "|" & .Combo1.Left & "|" & .Combo1.Top
                .Width = .Width + 1500
                Debug.Print "combo|" & .Combo1.Container.Name & "|" & .Combo1.Left & "|" & .Combo1.Top
            End With
            """, mdiBlocks: ToolbarRuntimeTests.HoldingControlsToolbar(withTextBox: false), scaling: 1.5,
            errorSink: Substitute.For<IDeserializeErrorSink>());

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("area|420|4500|2535", "combo|Toolbar1|60|30", "combo|Toolbar1|60|30");
        run.Log.Count(line => line == "combo|Toolbar1|60|30").Should().Be(2);
    }

    [AvaloniaFact]
    public void Menu_and_bars_share_the_client_through_show_visibility_resize_and_unload()
    {
        var run = Run($"""
            Debug.Print "Show MDI"
            MDIForm1.Show
            Debug.Print "MDI Show returned"
            DoEvents
            Debug.Print {Bounds("MDIForm1.Toolbar1")}
            Debug.Print {Bounds("MDIForm1.StatusBar1")}
            Debug.Print "Show child"
            Form1.Show
            Debug.Print "child Show returned"
            DoEvents
            Debug.Print {Bounds("Form1")}
            With MDIForm1
                Debug.Print "hide Toolbar"
                .Toolbar1.Visible = False
                Debug.Print .ScaleHeight & "|" & .Toolbar1.Left & "|" & .Toolbar1.Top
                Debug.Print {Bounds("Form1")}
                Debug.Print "show Toolbar"
                .Toolbar1.Visible = True
                Debug.Print .ScaleHeight & "|" & .Toolbar1.Left & "|" & .Toolbar1.Top
                Debug.Print "hide StatusBar"
                .StatusBar1.Visible = False
                Debug.Print .ScaleHeight & "|" & .StatusBar1.Left & "|" & .StatusBar1.Top
                Debug.Print "show StatusBar"
                .StatusBar1.Visible = True
                Debug.Print .ScaleHeight & "|" & .StatusBar1.Left & "|" & .StatusBar1.Top
                Debug.Print "widen MDI"
                .Width = .Width + 1500
                Debug.Print .Toolbar1.Width & "|" & .StatusBar1.Width
                Debug.Print "heighten MDI"
                .Height = .Height + 600
                Debug.Print .StatusBar1.Left & "|" & .StatusBar1.Top
            End With
            Debug.Print "Unload MDI"
            Unload MDIForm1
            Debug.Print "Unload returned"
            """, mdiBlocks: Blocks(Toolbar(), StatusBar(), Menu), mdiResize: Scale, form1Resize: Scale);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(
            "Show MDI", "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "4500|1860",
            "MDI Show returned", "MDIForm1 Activate", "0|0|4560|420", "0|2340|4560|375",
            "Show child", "Form1 Initialize", "Form1 Load", "Form1 Resize", "3870|885",
            "child Show returned", "Form1 Activate", "0|0|4110|1470",
            "hide Toolbar", "2280|0|0", "0|0|4110|1470", "show Toolbar", "1860|0|0",
            "hide StatusBar", "2235|0|2340", "show StatusBar", "1860|0|2340",
            "widen MDI", "MDIForm1 Resize", "6000|1860", "6060|6060",
            "heighten MDI", "MDIForm1 Resize", "6000|2460", "0|2940",
            "Unload MDI", "MDIForm1 QueryUnload|1", "Form1 QueryUnload|4", "Form1 Unload",
            "MDIForm1 Unload", "Unload returned", "MDIForm1 Terminate", "Form1 Terminate");
    }

    [AvaloniaFact]
    public void The_childs_default_size_uses_the_workspace_left_by_both_bars()
    {
        var run = Run($"""
            MDIForm1.Show
            Form1.Show
            Debug.Print {Bounds("Form1")}
            """, mdiBlocks: Blocks(Toolbar(), StatusBar(), Menu));

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("0|0|4110|1470");
    }

    // Oracle PR #7197 uses 1005 HIMETRIC on top and a larger saved Height at the bottom.
    [AvaloniaFact]
    public void Empty_bars_use_the_larger_of_the_saved_height_and_the_button_height_plus_six_pixels()
    {
        var run = Run("""
            MDIForm1.Show
            With MDIForm1
                Debug.Print .Toolbar1.Height & "|" & .Toolbar2.Height & "|" & .Toolbar2.Top
            End With
            """, mdiBlocks: Blocks(Toolbar(buttonHeight: 1005), Toolbar("Toolbar2", 2, 900, top: 2115)), mdiResize: Scale);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("MDIForm1 Resize", "4500|1395", "660|900|2115");
    }

    // #7233, oracle PR #7267 (sa1 to sa3): saved Style 1 has its own load heights.
    [AvaloniaTheory]
    [InlineData(420, 582, 570, 2385)]
    [InlineData(420, 1005, 600, 2355)]
    [InlineData(900, 582, 570, 2385)]
    public void Empty_flat_toolbar_loads_at_the_measured_height(int height, int buttonHeight, int expected, int scaleHeight)
    {
        var drawn = new List<double>();
        var run = Run("""
            MDIForm1.Show
            DoEvents
            Debug.Print "bar|" & MDIForm1.Toolbar1.Height & "|" & MDIForm1.ScaleHeight
            """, mdiBlocks: Toolbar(height: height, buttonHeight: buttonHeight, extra: "Style = 1"),
            mdiResize: Scale, onOutput: (window, line) =>
            {
                if (!line.StartsWith("bar|", System.StringComparison.Ordinal)) return;
                window.UpdateLayout();
                drawn.Add(window.GetVisualDescendants().OfType<VBToolbar>().Single().Bounds.Height);
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal("MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", $"4500|{scaleHeight}",
            "MDIForm1 Activate", $"bar|{expected}|{scaleHeight}");
        drawn.Should().Equal(expected / 15d);
    }

    // #7233, oracle PR #7241 (rg): the loaded flat bar changes height in both directions without another Resize.
    [AvaloniaFact]
    public void Style_changes_replan_the_workspace_of_a_loaded_flat_toolbar()
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            With MDIForm1
                .Toolbar1.Style = 0
                DoEvents
                Debug.Print .Toolbar1.Height & "|" & .ScaleHeight
                .Toolbar1.Style = 1
                DoEvents
                Debug.Print .Toolbar1.Height & "|" & .ScaleHeight
            End With
            """, mdiBlocks: Toolbar(extra: "Style = 1"));

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal("MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "MDIForm1 Activate",
            "420|2535", "360|2595");
    }

    // #7233, oracle PR #7267 (sb): switching either bar uses its button height, even when the saved Height differs.
    [AvaloniaFact]
    public void Style_changes_replan_the_workspace_for_each_bar_without_raising_resize()
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            With MDIForm1
                .Toolbar2.Style = 1
                DoEvents
                Debug.Print .Toolbar2.Height & "|" & .ScaleHeight
                .Toolbar2.Style = 0
                DoEvents
                Debug.Print .Toolbar2.Height & "|" & .ScaleHeight
                .Toolbar1.Style = 1
                DoEvents
                Debug.Print .Toolbar1.Height & "|" & .ScaleHeight
                .Toolbar1.Style = 0
                DoEvents
                Debug.Print .Toolbar1.Height & "|" & .ScaleHeight
            End With
            """, mdiBlocks: Blocks(Toolbar(buttonHeight: 1005), Toolbar("Toolbar2", 2, 900, top: 2115)));

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal("MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "MDIForm1 Activate",
            "360|1935", "420|1875", "600|1935", "660|1875");
    }

    [AvaloniaFact]
    public void Three_plain_buttons_keep_the_toolbar_420_twips_high()
    {
        var run = Run("""
            MDIForm1.Show
            With MDIForm1
                Debug.Print .Toolbar1.Buttons.Count & "|" & .Toolbar1.Height
                .Toolbar1.Visible = False
                Debug.Print CStr(.ScaleHeight)
                .Toolbar1.Visible = True
                Debug.Print CStr(.ScaleHeight)
            End With
            """, mdiBlocks: Blocks(Toolbar(extra: """
              BeginProperty Buttons
                 NumButtons = 3
                 BeginProperty Button1
                 EndProperty
                 BeginProperty Button2
                 EndProperty
                 BeginProperty Button3
                 EndProperty
              EndProperty
          """), Menu), mdiResize: Scale);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal("MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "4500|2235",
            "3|420", "2655", "2235", "MDIForm1 Activate");
    }

    // Buttons.Clear keeps a bar's last height (in-box-controls-the-toolbar.md, Buttons). The empty-bar rule is only for
    // a bar loaded with none, so a saved Height above the button row doesn't return when they're cleared.
    [AvaloniaFact]
    public void Clearing_a_loaded_toolbars_buttons_keeps_its_height()
    {
        var run = Run("""
            MDIForm1.Show
            With MDIForm1
                Debug.Print "before " & .Toolbar1.Height
                .Toolbar1.Buttons.Clear
                Debug.Print "after " & .Toolbar1.Buttons.Count & "|" & .Toolbar1.Height
            End With
            """, mdiBlocks: Blocks(Toolbar(height: 900, extra: """
              BeginProperty Buttons
                 NumButtons = 3
                 BeginProperty Button1
                 EndProperty
                 BeginProperty Button2
                 EndProperty
                 BeginProperty Button3
                 EndProperty
              EndProperty
          """), Menu));

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("before 420", "after 0|420");
    }

    // The PictureBox Resize and the hidden Toolbar's widened Width are measured in the preceding oracle section.
    [AvaloniaFact]
    public void Hiding_a_toolbar_resizes_the_left_picture_box_and_the_hidden_toolbar_still_tracks_form_width()
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            With MDIForm1
                Debug.Print "hide"
                .Toolbar1.Visible = False
                Debug.Print "widen"
                .Width = .Width + 1500
                Debug.Print CStr(.Toolbar1.Width)
            End With
            """, mdiBlocks: Blocks(Toolbar(), """
               Begin VB.PictureBox Picture1
                  Align = 3
                  Width = 900
               End
            """), mdiEvents: """
            Private Sub Picture1_Resize()
                Static previousHeight As Single
                If previousHeight <> 0 Then Debug.Print CStr(Picture1.Height - previousHeight)
                previousHeight = Picture1.Height
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        var start = run.Log.IndexOf("hide");
        start.Should().BeGreaterThanOrEqualTo(0);
        run.Log.GetRange(start, run.Log.Count - start).Should().Equal("hide", "420", "widen", "MDIForm1 Resize", "6060");
    }

    // #7495, st1/st3/st4/st0: an-mdi-form-with-a-menu-and-aligned-pictureboxes.md, VB6 SP6 native and p-code.
    [AvaloniaTheory]
    [InlineData(1, "0|0|4560|375", "4500|2580", "0|0|6060|375")]
    [InlineData(3, "0|0|1200|3015", "3300|2955", "0|0|1200|3615")]
    [InlineData(4, "3360|0|1200|3015", "3300|2955", "4860|0|1200|3615")]
    [InlineData(null, "0|0|4560|375", "4500|2580", "0|0|6060|375")]
    public void A_status_bar_alone_on_its_edge_follows_the_MDI_client(int? align, string atShow, string area, string resized)
    {
        var arranged = new List<string>();
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            With MDIForm1
                Debug.Print "bar|" & {Bounds(".StatusBar1")}
                Debug.Print .StatusBar1.Align & "|" & .ScaleWidth & "|" & .ScaleHeight
                .Width = .Width + 1500
                DoEvents
                .Height = .Height + 600
                DoEvents
                Debug.Print "bar|" & {Bounds(".StatusBar1")}
            End With
            """, mdiBlocks: StatusBar(align, top: align is null ? 1200 : 0, width: align is 3 or 4 ? 1200 : 4560),
            scaling: 1.5, onOutput: (window, line) =>
            {
                if (!line.StartsWith("bar|", System.StringComparison.Ordinal)) return;
                window.UpdateLayout();
                var bounds = window.GetVisualDescendants().OfType<VBStatusBar>().Single().Bounds;
                arranged.Add($"{bounds.X * 15}|{bounds.Y * 15}|{bounds.Width * 15}|{bounds.Height * 15}");
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal("MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "MDIForm1 Activate",
            $"bar|{atShow}", $"{align ?? 1}|{area}", "MDIForm1 Resize", "MDIForm1 Resize", $"bar|{resized}");
        arranged.Should().Equal(atShow, resized);
    }

    // #7495 only admits a top or side StatusBar alone on its saved edge.
    [AvaloniaTheory]
    [InlineData(1, true, "top")]
    [InlineData(1, false, "top")]
    [InlineData(3, true, "left")]
    [InlineData(3, false, "left")]
    [InlineData(4, true, "right")]
    public void A_top_or_side_status_bar_on_a_shared_edge_refuses_before_Initialize(int align, bool statusFirst, string edge)
    {
        var status = StatusBar(align);
        var other = align == 4 ? StatusBar(align, name: "StatusBar2") : $"""
               Begin VB.PictureBox Picture1
                  Align = {align}
                  Width = 900
                  Height = 300
               End
            """;
        var run = Run("MDIForm1.Show", mdiBlocks: statusFirst ? Blocks(status, other) : Blocks(other, status));

        Refusal(run, $"MDIForm (StatusBar sharing the {edge} edge)");
        run.Log.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Toolbar", 0)]
    [InlineData("Toolbar", 3)]
    [InlineData("Toolbar", 4)]
    [InlineData("StatusBar", 0)]
    public void Unsupported_bar_alignments_refuse_before_Initialize(string control, int align)
    {
        var run = Run("MDIForm1.Show", mdiBlocks: control == "Toolbar" ? Toolbar(align: align) : StatusBar(align));
        Refusal(run, $"MDIForm ({control} Align {align})");
        run.Log.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(688)]
    [InlineData(700)]
    [InlineData(847)]
    [InlineData(1270)]
    [InlineData(null)]
    public void An_empty_flat_toolbar_refuses_before_Initialize(int? buttonHeight)
    {
        var run = Run("MDIForm1.Show", mdiBlocks: Toolbar(buttonHeight: buttonHeight, extra: "Style = 1"));
        var refusal = run.Errors.Should().ContainSingle().Which.Should().BeOfType<MDIFormRunRefusal>().Which;
        refusal.Message.Should().Contain("MDIForm (empty Toolbar Style 1)").And.Contain("#7268");
        run.Log.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Toolbar1", "Width = 1500", "Toolbar Width assignment")]
    [InlineData("Toolbar1", "Left = 150", "Toolbar Left assignment")]
    [InlineData("Toolbar1", "Top = 150", "Toolbar Top assignment")]
    [InlineData("Toolbar1", "Move 150, 150", "Toolbar Move")]
    [InlineData("StatusBar1", "Width = 1500", "StatusBar Width assignment")]
    [InlineData("StatusBar1", "Left = 150", "StatusBar Left assignment")]
    [InlineData("StatusBar1", "Top = 150", "StatusBar Top assignment")]
    [InlineData("StatusBar1", "Move 150, 150", "StatusBar Move")]
    [InlineData("StatusBar1", "Align = 1", "StatusBar Align assignment")]
    [InlineData("StatusBar1", "Height = 600", "StatusBar Height assignment")]
    public void Unmeasured_geometry_changes_refuse_at_the_statement(string control, string statement, string feature)
    {
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            Debug.Print "before"
            MDIForm1.{control}.{statement}
            Debug.Print "after"
            """, mdiBlocks: Blocks(Toolbar(), StatusBar()));

        Refusal(run, $"MDIForm ({feature})");
        run.Log[^1].Should().Be("before");
    }

    [AvaloniaTheory]
    [InlineData(true, "Toolbar sharing the bottom edge")]
    [InlineData(false, "control hidden at load")]
    public void Bars_keep_the_existing_supported_layout_limits(bool sharedEdge, string feature)
    {
        var run = Run("MDIForm1.Show", mdiBlocks: sharedEdge ? Blocks(Toolbar(align: 2), """
               Begin VB.PictureBox Picture1
                  Align = 2
                  Top = 2295
                  Height = 300
               End
            """)
            : Toolbar(extra: "Visible = 0"));
        Refusal(run, $"MDIForm ({feature})");
        run.Log.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Two_status_bars_on_the_bottom_edge_refuse_before_Initialize()
    {
        var run = Run("MDIForm1.Show", mdiBlocks: Blocks(StatusBar(), StatusBar(name: "StatusBar2", top: 2265)));

        Refusal(run, "MDIForm (two StatusBars on the bottom edge)");
        run.Log.Should().BeEmpty();
    }

    private static void Refusal(Result run, string feature)
    {
        var refusal = run.Errors.Should().ContainSingle().Which.Should().BeOfType<MDIFormRunRefusal>().Which;
        refusal.Feature.Should().Be(feature);
        refusal.Message.Should().Contain(feature).And.Contain("#5313");
    }
}
