using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;

namespace HexIDE.Runtime.Integration.Tests.Views;

// Measured on vb6.exe SP6, native and p-code: #1088, issuecomment-6428845889,
// docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md. Runtime object model; drawing and persistence are separate slices.
public class ToolbarRuntimeTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight = 4500
           ClientWidth = 6000
           Begin MSComctlLib.Toolbar Toolbar1
              Height = 660
              Width = 6000
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string PlainTopToolbar = """
           Begin MSComctlLib.Toolbar Toolbar1
              Align = 1
              Width = 4560
              Height = 420
              ButtonWidth = 609
              ButtonHeight = 582
              BeginProperty Buttons
                 NumButtons = 2
                 BeginProperty Button1
                    Style = 4
                    Object.Width = 1500
                 EndProperty
                 BeginProperty Button2
                 EndProperty
              EndProperty
           End
        """;

    // #7378, VB6 SP6 n0/n3/n4 and h0/h3/h4 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [AvaloniaTheory]
    [InlineData(0, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(0, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void Saved_unaligned_and_side_bars_keep_one_button_row(int align, bool held)
    {
        var reads = $$"""
            Debug.Print "bar|" & .Toolbar1.Left & "|" & .Toolbar1.Top & "|" & .Toolbar1.Width & "|" & .Toolbar1.Height
            For i = 1 To 2
                With .Toolbar1.Buttons(i)
                    Debug.Print "button|" & .Left & "|" & .Top & "|" & .Width & "|" & .Height
                End With
            Next
            Debug.Print "size|" & .Toolbar1.ButtonWidth & "|" & .Toolbar1.ButtonHeight
            {{(held ? """
            Debug.Print "combo|" & .Combo1.Container.Name & "|" & .Combo1.Left & "|" & .Combo1.Top & "|" & .Combo1.Width & "|" & .Combo1.Height & "|" & .Combo1.Visible
            Debug.Print "text|" & .Text1.Container.Name & "|" & .Text1.Left & "|" & .Text1.Top & "|" & .Text1.Width & "|" & .Text1.Height & "|" & .Text1.Visible
            """ : "")}}
            """;
        var drawnBars = new List<Rect>();
        var run = MDIChildRuntimeTests.Run($$"""
            Dim i As Integer
            Form1.Show
            With Form1
                {{reads}}
                .Width = .Width + 1500
                {{reads}}
                .Height = .Height + 900
                {{reads}}
                .Toolbar1.Buttons(1).Width = 2400
                {{reads}}
            End With
            """, designerLines: ToolbarAt(align, held), ordinaryForm: true, clientHeight: 3015, clientWidth: 4560,
            onOutput: (window, line) =>
            {
                if (!line.StartsWith("bar|", StringComparison.Ordinal)) return;
                window.UpdateLayout();
                var toolbar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
                drawnBars.Add(toolbar.Bounds);
            });

        run.Errors.Should().BeEmpty();
        var expected = new List<string>();
        var bounds = new List<Rect>();
        for (var step = 0; step < 4; step++)
        {
            var left = align == 4 && step >= 1 ? 1500 : 0;
            var height = align == 0 ? 420 : step >= 2 ? 3915 : 3015;
            expected.Add($"bar|{left}|0|4560|{height}");
            expected.Add(step == 3 ? "button|0|30.04725|2400|329.9528" : "button|0|30.04725|1500|329.9528");
            expected.Add(step == 3 ? "button|2399.811|30.04725|345.2599|329.9528" : "button|1500.095|30.04725|345.2599|329.9528");
            expected.Add("size|345.2599|329.9528");
            if (held)
                expected.AddRange(["combo|Toolbar1|60|30|1500|315|True", "text|Toolbar1|3000|30|900|285|True"]);
            bounds.Add(new Rect(left / 15, 0, 304, height / 15));
        }
        run.Log.Where(line => line.Contains('|')).Should().Equal(expected);
        drawnBars.Should().Equal(bounds);
    }

    private static string ToolbarAt(int align, bool held = false) =>
        (held ? HoldingControlsToolbar() : PlainTopToolbar).Replace("Align = 1", $"Align = {align}", StringComparison.Ordinal);

    // #7378's review, live at 150%: a side bar drew its button row halfway down, because the strip kept the row's height
    // inside a client-high bar and was centred. 1218d's buttons read Top 30.04725, along the bar's top (2 DIPs down).
    [AvaloniaTheory]
    [InlineData(0, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void A_loaded_bar_draws_its_buttons_along_its_top(int align, bool held)
    {
        double? top = null;
        var run = MDIChildRuntimeTests.Run("Form1.Show\nDebug.Print \"shown\"", designerLines: ToolbarAt(align, held),
            ordinaryForm: true, clientHeight: 3015, clientWidth: 4560, onOutput: (window, line) =>
            {
                if (line != "shown") return;
                window.UpdateLayout();
                var toolbar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
                var button = toolbar.GetVisualDescendants().OfType<Button>().First();
                top = button.TranslatePoint(new Point(0, 0), toolbar)!.Value.Y;
            });

        run.Errors.Should().BeEmpty();
        top.Should().NotBeNull();
        top!.Value.Should().BeApproximately(2, 0.01);
    }

    // #7432, VB6 SP6 nar/cap/flat/now in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [AvaloniaTheory]
    [InlineData(3, 1, "nar")]
    [InlineData(4, 1, "nar")]
    [InlineData(3, 1.5, "nar")]
    [InlineData(4, 1.5, "nar")]
    [InlineData(3, 1, "cap")]
    [InlineData(4, 1, "cap")]
    [InlineData(3, 1.5, "cap")]
    [InlineData(4, 1.5, "cap")]
    [InlineData(3, 1, "flat")]
    [InlineData(4, 1, "flat")]
    [InlineData(3, 1.5, "flat")]
    [InlineData(4, 1.5, "flat")]
    [InlineData(3, 1, "now")]
    [InlineData(4, 1, "now")]
    [InlineData(3, 1.5, "now")]
    [InlineData(4, 1.5, "now")]
    public void Saved_side_toolbar_buttons_wrap_only_when_wrappable(int align, double scaling, string row)
    {
        (FontFamily Family, double Size)? portableFace = null;
        if (row == "cap")
        {
            if (OperatingSystem.IsWindows()) RequireConsoleMessageFont();
            else portableFace = PortableFaceForAlpha();
        }

        const string reads = """
            Debug.Print "bar|" & .Left & "|" & .Top & "|" & .Width & "|" & .Height & "|" & .Visible
            Debug.Print "size|" & .ButtonWidth & "|" & .ButtonHeight
            For i = 1 To .Buttons.Count
                With .Buttons(i)
                    Debug.Print "button|" & .Left & "|" & .Top & "|" & .Width & "|" & .Height
                End With
            Next
            """;
        var narrow = row == "nar";
        var width = narrow ? 700 : 1000;
        var properties = row == "flat" ? "Style = 1" : row == "now" ? "Wrappable = 0" : "";
        var caption = row == "cap" ? "Caption = \"Alpha\"" : "";
        var drawn = new List<Point>();
        var run = MDIChildRuntimeTests.Run($$"""
            Dim i As Integer
            Form1.Show
            Debug.Print "shown"
            With Form1.Toolbar1
                {{reads}}
                Form1.Height = Form1.Height + 600
                {{reads}}
                Form1.Width = Form1.Width + 900
                {{reads}}
                .Visible = False
                {{reads}}
                .Visible = True
                {{reads}}
            End With
            """, designerLines: SideToolbar(align, width, properties, caption, caption, caption),
            ordinaryForm: true, clientWidth: 6000, clientHeight: 4005, scaling: scaling, onOutput: (window, line) =>
            {
                if (line != "shown" && !line.StartsWith("bar|", StringComparison.Ordinal)) return;
                var bar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
                if (line == "shown")
                {
                    if (portableFace is { } face)
                    {
                        bar.FontFamily = face.Family;
                        bar.FontSize = face.Size;
                    }
                    return;
                }
                if (row is not ("nar" or "now") || !bar.IsVisible) return;
                window.UpdateLayout();
                var button = bar.GetVisualDescendants().OfType<Button>().ElementAt(2);
                drawn.Add(button.TranslatePoint(new Point(0, 0), bar)!.Value);
            });

        run.Errors.Should().BeEmpty();
        string size = row == "cap" ? "569.7638|569.7638" : "345.2599|329.9528";
        string[] positions = row switch
        {
            "nar" => ["0|30.04725", "345.2599|30.04725", "0|360"],
            "cap" => ["0|30.04725", "0|599.811", "0|1170.142"],
            "flat" => ["0|0", "345.2599|0", "0|329.9528"],
            "now" => ["0|30.04725", "345.2599|30.04725", "689.9528|30.04725"],
            _ => throw new ArgumentOutOfRangeException(nameof(row)),
        };
        int snapped = narrow ? 705 : 1005;
        var shown = align == 4 && narrow ? "5295|0|705|4005" : $"{(align == 3 ? 0 : 5000)}|0|{width}|4000";
        var taller = $"{(align == 3 ? 0 : 6000 - snapped)}|0|{snapped}|4605";
        var wider = $"{(align == 3 ? 0 : 6900 - snapped)}|0|{snapped}|4605";
        string[] bounds = [shown, taller, wider, wider, wider];
        run.Log.Where(line => line.Contains('|')).Should().Equal(bounds.SelectMany((bar, step) =>
            new[] { $"bar|{bar}|{step != 3}", $"size|{size}" }.Concat(positions.Select(position => $"button|{position}|{size}"))));
        if (row is "nar" or "now")
        {
            drawn.Should().HaveCount(4);
            foreach (var point in drawn)
            {
                point.X.Should().BeApproximately(narrow ? 0 : 46, 1 / scaling);
                point.Y.Should().BeApproximately(narrow ? 24 : 2, 1 / scaling);
            }
        }
    }

    // #7432, VB6 SP6 "Beside a top bar" in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [AvaloniaTheory]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(3, 1.5)]
    [InlineData(4, 1.5)]
    public void Side_toolbar_follows_an_empty_top_toolbars_visibility(int align, double scaling)
    {
        const string reads = """
            Debug.Print "bar|" & .Toolbar1.Left & "|" & .Toolbar1.Top & "|" & .Toolbar1.Width & "|" & .Toolbar1.Height & "|" & .Toolbar1.Visible
            Debug.Print "top|" & .Top1.Left & "|" & .Top1.Top & "|" & .Top1.Width & "|" & .Top1.Height & "|" & .Top1.Visible
            For i = 1 To .Toolbar1.Buttons.Count
                With .Toolbar1.Buttons(i)
                    Debug.Print "button|" & .Left & "|" & .Top
                End With
            Next
            """;
        var run = MDIChildRuntimeTests.Run($$"""
            Dim i As Integer
            Form1.Show
            With Form1
                {{reads}}
                .Height = .Height + 600
                {{reads}}
                .Width = .Width + 900
                {{reads}}
                .Toolbar1.Visible = False
                {{reads}}
                .Toolbar1.Visible = True
                {{reads}}
                .Top1.Visible = False
                {{reads}}
                .Top1.Visible = True
                {{reads}}
            End With
            """, designerLines: PairedToolbar(align) + "\n" + EmptyTopToolbar,
            ordinaryForm: true, clientWidth: 6000, clientHeight: 4005, scaling: scaling);

        run.Errors.Should().BeEmpty();
        var expected = new List<string>();
        for (var step = 0; step < 7; step++)
        {
            var left = align == 3 ? 0 : step < 2 ? 3495 : 4395;
            var top = step == 5 ? 0 : 420;
            var height = step == 0 ? 3585 : step == 5 ? 4605 : 4185;
            expected.Add($"bar|{left}|{top}|2505|{height}|{step != 3}");
            expected.Add($"top|0|0|{(step < 2 ? 6000 : 6900)}|420|{step != 5}");
            expected.AddRange(["button|0|30.04725", "button|345.2599|30.04725"]);
        }
        run.Log.Where(line => line.Contains('|')).Should().Equal(expected);
    }

    private const string EmptyTopToolbar = """
           Begin MSComctlLib.Toolbar Top1
              Align = 1
              Left = 0
              Top = 0
              Width = 6000
              Height = 420
              ButtonWidth = 609
              ButtonHeight = 582
           End
        """;

    private static string SideToolbar(int align, int width, string properties, params string[] buttons)
    {
        var entries = buttons.Select((button, index) => $$"""
                         BeginProperty Button{{index + 1}}
                            {{button}}
                         EndProperty
            """);
        return $$"""
               Begin MSComctlLib.Toolbar Toolbar1
                  Align = {{align}}
                  Left = {{(align == 4 ? 5000 : 0)}}
                  Width = {{width}}
                  Height = 4000
                  ButtonWidth = 609
                  ButtonHeight = 582
                  {{properties}}
                  BeginProperty Buttons
                     NumButtons = {{buttons.Length}}
            {{string.Join("\n", entries)}}
                  EndProperty
               End
            """;
    }

    // #7432 tracks the configurations outside the measured #7378 rows.
    [AvaloniaTheory]
    [InlineData(0, "Align = 0", "Align = 0\n      Visible = 0")]
    [InlineData(3, "Align = 3", "Align = 3\n      Visible = 0")]
    [InlineData(4, "Align = 4", "Align = 4\n      Visible = 0")]
    [InlineData(3, "BeginProperty Button2", "BeginProperty Button2\n            Caption = \"Alpha\"")]
    [InlineData(4, "BeginProperty Button2", "BeginProperty Button2\n            Caption = \"Alpha\"")]
    [InlineData(3, "Align = 3", "Align = 3\n      Style = 1")]
    [InlineData(4, "Align = 4", "Align = 4\n      Wrappable = 0")]
    [InlineData(0, "Width = 4560", "Width = 1700")]
    [InlineData(3, "Width = 4560", "Width = 1700")]
    [InlineData(4, "Width = 4560", "Width = 1450")]
    [InlineData(0, "Height = 420", "Height = 375")]
    [InlineData(0, "NumButtons = 2", "NumButtons = 0")]
    [InlineData(3, "NumButtons = 2", "NumButtons = 0")]
    [InlineData(4, "NumButtons = 2", "NumButtons = 0")]
    public void Unmeasured_saved_toolbar_layout_refuses_before_load(int align, string before, string after) =>
        AssertUnmeasuredToolbarLoad(ToolbarAt(align).Replace(before, after, StringComparison.Ordinal));

    [AvaloniaTheory]
    [InlineData(3, 1)]
    [InlineData(4, 4)]
    public void A_side_toolbar_with_another_aligned_control_refuses_before_load(int align, int pictureAlign) =>
        AssertUnmeasuredToolbarLoad(ToolbarAt(align) + $$"""

               Begin VB.PictureBox Picture1
                  Align = {{pictureAlign}}
                  Width = 900
                  Height = 900
               End
            """);

    [AvaloniaTheory]
    [InlineData("Style = 1", "Caption = \"Alpha\"")]
    [InlineData("Wrappable = 0", "Caption = \"Alpha\"")]
    [InlineData("Style = 1\n      Wrappable = 0", "")]
    public void An_unmeasured_side_toolbar_style_and_caption_combination_refuses(string properties, string caption) =>
        AssertUnmeasuredToolbarLoad(SideToolbar(3, 1000, properties, caption, caption, caption));

    [AvaloniaFact]
    public void A_plain_side_toolbar_with_only_some_buttons_captioned_refuses() =>
        AssertUnmeasuredToolbarLoad(SideToolbar(3, 1000, "", "Caption = \"Alpha\"", "", ""));

    [AvaloniaTheory]
    [InlineData("Style = 3")]
    [InlineData("Style = 4\n            Object.Width = 600")]
    [InlineData("Style = 5")]
    [InlineData("Visible = 0")]
    public void A_side_toolbar_needing_a_second_row_with_special_or_hidden_buttons_refuses(string button) =>
        AssertUnmeasuredToolbarLoad(SideToolbar(4, 700, "", "", button, "", ""), clientWidth: 6000);

    // The rows above refuse for their button alone: the same bar with four plain ones runs.
    [AvaloniaFact]
    public void A_side_toolbar_needing_a_second_row_with_plain_buttons_runs()
    {
        var run = MDIChildRuntimeTests.Run("Form1.Show\nDebug.Print \"width|\" & Form1.Toolbar1.Width",
            designerLines: SideToolbar(4, 700, "", "", "", "", ""), ordinaryForm: true, clientHeight: 3015, clientWidth: 6000);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("width|705");
    }

    [AvaloniaFact]
    public void A_wrapping_side_toolbar_holding_controls_refuses() =>
        AssertUnmeasuredToolbarLoad(ToolbarAt(3, held: true)
            .Replace("Width = 4560", "Width = 500", StringComparison.Ordinal)
            .Replace("Style = 4", "Style = 0", StringComparison.Ordinal)
            .Replace("Object.Width = 1500", "", StringComparison.Ordinal));

    [AvaloniaTheory]
    [InlineData("Align = 3")]
    [InlineData("Align = 1\n      Visible = 0")]
    [InlineData("Align = 1\n      Index = 0")]
    [InlineData("Align = 1\n      BeginProperty Buttons\n         NumButtons = 1\n         BeginProperty Button1\n         EndProperty\n      EndProperty")]
    public void A_side_toolbar_refuses_another_aligned_toolbar_outside_the_measured_pair(string topProperties)
    {
        var neighbour = topProperties == "Align = 3"
            ? SideToolbar(3, 1000, "", "", "").Replace("Toolbar1", "Top1", StringComparison.Ordinal)
            : EmptyTopToolbar.Replace("Align = 1", topProperties, StringComparison.Ordinal);
        AssertUnmeasuredToolbarLoad(SideToolbar(4, 2500, "", "", "") + "\n" + neighbour);
    }

    [AvaloniaTheory]
    [InlineData(700, "")]
    [InlineData(2500, "Caption = \"Alpha\"")]
    public void An_empty_top_toolbar_beside_a_wrapping_or_captioned_side_toolbar_refuses(int width, string caption) =>
        AssertUnmeasuredToolbarLoad(SideToolbar(3, width, "", caption, caption, caption) + "\n" + EmptyTopToolbar);

    private static void AssertUnmeasuredToolbarLoad(string designerLines, int clientWidth = 4560)
    {
        var run = MDIChildRuntimeTests.Run("Form1.Show", designerLines: designerLines, ordinaryForm: true,
            clientHeight: 3015, clientWidth: clientWidth, errorSink: new NullSink());

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Contain("#7432");
        run.Log.Should().NotContain("Form1 Load");
    }

    // Saved as the measured pair was: the left bar at 0, 420 and the right one at 5000, 0.
    private static string PairedToolbar(int align) => SideToolbar(align, 2500, align == 3 ? "Top = 420" : "Top = 0", "", "")
        .Replace("Height = 4000", "Height = 3500", StringComparison.Ordinal);

    [AvaloniaFact]
    public void A_side_toolbar_refuses_an_empty_top_toolbar_with_unmeasured_height() =>
        AssertUnmeasuredToolbarLoad(PairedToolbar(3) + "\n" + EmptyTopToolbar.Replace("ButtonHeight = 582",
            "Style = 1\n      ButtonHeight = 1200", StringComparison.Ordinal), 6000);

    [AvaloniaTheory]
    [InlineData(3, "Left = 0", "Left = 500")]
    [InlineData(3, "Top = 420", "Top = 870")]
    [InlineData(4, "Left = 5000", "Left = 3500")]
    [InlineData(4, "Top = 0", "Top = 870")]
    public void A_side_toolbar_beside_an_empty_top_one_refuses_an_unmeasured_saved_position(int align, string saved, string position) =>
        AssertUnmeasuredToolbarLoad(PairedToolbar(align).Replace(saved, position, StringComparison.Ordinal) + "\n" + EmptyTopToolbar, 6000);

    // A StatusBar at Align 0 takes an edge when its Align is assigned, and an alignable UserControl does too. Neither was on
    // the forms #7432 measured.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_newly_admitted_side_toolbar_refuses_a_statusbar_that_could_take_an_edge(bool paired) =>
        AssertUnmeasuredToolbarLoad((paired ? PairedToolbar(3) + "\n" + EmptyTopToolbar : SideToolbar(3, 700, "", "", "", ""))
            + "\n" + UnalignedStatusBar, 6000);

    // Main runs this form already, so the gate above leaves it alone.
    [AvaloniaFact]
    public void A_side_toolbar_that_already_fitted_still_runs_beside_an_unaligned_statusbar()
    {
        var run = MDIChildRuntimeTests.Run("Form1.Show\nDebug.Print \"align|\" & Form1.StatusBar1.Align",
            designerLines: ToolbarAt(3) + "\n" + UnalignedStatusBar, ordinaryForm: true, clientHeight: 3015, clientWidth: 4560);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("align|0");
    }

    private const string UnalignedStatusBar = """
           Begin MSComctlLib.StatusBar StatusBar1
              Align = 0
              Left = 0
              Top = 0
              Width = 3000
              Height = 375
           End
        """;

    // A bar main already ran keeps its Move, and hiding it afterwards refuses as main does: VB6 was measured hiding one that
    // hadn't moved.
    [AvaloniaTheory]
    [InlineData("Form1.Toolbar1.Move 500, 420, 1500")]
    [InlineData("Form1.Toolbar1.Width = 1500")]
    [InlineData("Form1.Toolbar1.Top = 60")]
    public void A_side_toolbar_that_was_moved_refuses_to_hide(string statement)
    {
        var run = MDIChildRuntimeTests.Run($"""
            Form1.Show
            {statement}
            Debug.Print "moved"
            Form1.Toolbar1.Visible = False
            Debug.Print "hidden"
            """, designerLines: SideToolbar(3, 2500, "", "", ""), ordinaryForm: true, clientHeight: 4005, clientWidth: 6000,
            errorSink: new NullSink());

        run.Log.Should().Contain("moved").And.NotContain("hidden");
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Contain("#7432");
    }

    [AvaloniaTheory]
    [InlineData(3, "Left = 500\n      Top = 420")]
    [InlineData(4, "Left = 3000")]
    public void A_wrapping_side_toolbar_refuses_an_unmeasured_saved_position(int align, string position) =>
        AssertUnmeasuredToolbarLoad(SideToolbar(align, 700, "", "", "", "")
            .Replace($"Left = {(align == 3 ? 0 : 5000)}", position, StringComparison.Ordinal), 6000);

    // #7432 round 2: a refusal must leave both bars and their buttons as they were at the VB statement.
    [AvaloniaTheory]
    [InlineData("Form1.Top1.Buttons.Add", true)]
    [InlineData("Form1.Top1.Style = 1", true)]
    [InlineData("Form1.Top1.Top = 60", true)]
    [InlineData("Form1.Toolbar1.Width = 1500", true)]
    [InlineData("Form1.Toolbar1.Width = 1500", false)]
    [InlineData("Form1.Toolbar1.Move 60, 120, 1500", false)]
    [InlineData("Form1.Toolbar1.TextAlignment = 1", false)]
    [InlineData("Form1.Toolbar1.Buttons(1).Visible = False", false)]
    [InlineData("Set bar.ImageList = Form1.Images", false)]
    [InlineData("Set bar.HotImageList = Form1.Images", false)]
    [InlineData("Set bar.DisabledImageList = Form1.Images", false)]
    [InlineData("Form1.Toolbar1.Buttons(1).Width = 600", false)]
    [InlineData("Form1.Toolbar1.Buttons(1).Caption = \"Alpha\"", false)]
    [InlineData("Form1.Toolbar1.Buttons(1).Style = 3", false)]
    public void Unmeasured_changes_to_a_new_side_toolbar_layout_refuse_without_mutation(string statement, bool paired)
    {
        var designer = paired ? PairedToolbar(3) + "\n" + EmptyTopToolbar : SideToolbar(3, 700, "", "", "", "");
        var bars = Array.Empty<VBToolbar>();
        var before = Array.Empty<object?>();
        var run = MDIChildRuntimeTests.Run($$"""
            Dim bar As Object
            Form1.Show
            Set bar = Form1.Toolbar1
            Debug.Print "before"
            {{statement}}
            Debug.Print "after"
            """, designerLines: designer + "\n" + ToolbarTestImageList, ordinaryForm: true, clientWidth: 6000,
            clientHeight: 4005, onOutput: (window, line) =>
            {
                if (line != "before") return;
                PopulateToolbarTestImageList(window);
                window.UpdateLayout();
                bars = window.GetVisualDescendants().OfType<VBToolbar>().ToArray();
                before = bars.SelectMany(ToolbarState).ToArray();
            });

        run.Log.Should().Contain("before").And.NotContain("after");
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Contain("#7432");
        bars.Should().HaveCount(paired ? 2 : 1);
        bars.SelectMany(ToolbarState).Should().Equal(before);
    }

    [AvaloniaTheory]
    [InlineData(3)]
    [InlineData(4)]
    public void A_side_toolbar_that_already_fitted_keeps_its_existing_runtime_writes(int align)
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Debug.Print "before"
            With Form1.Toolbar1
                .Buttons(1).Width = 2400
                Debug.Print "placeholder|" & .Buttons(1).Width
                .Buttons(2).Visible = False
                Debug.Print "button|" & .Buttons(2).Visible
                .Width = 1500
                Debug.Print "width|" & .Width
                Set .ImageList = Form1.Images
                Set .HotImageList = Form1.Images
                Set .DisabledImageList = Form1.Images
                Debug.Print TypeName(.ImageList) & "|" & TypeName(.HotImageList) & "|" & TypeName(.DisabledImageList)
            End With
            """, designerLines: ToolbarAt(align) + "\n" + ToolbarTestImageList, ordinaryForm: true,
            clientHeight: 3015, clientWidth: 4560, onOutput: (window, line) =>
            {
                if (line == "before") PopulateToolbarTestImageList(window);
            });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal(
            "placeholder|2400", "button|False", "width|1500", "ImageList|ImageList|ImageList");
    }

    [AvaloniaFact]
    public void A_wrapping_side_toolbar_refuses_to_leave_the_form_canvas()
    {
        const string host = """
               Begin VB.UserControl Host
                  ClientHeight = 900
                  ClientWidth = 1200
                  ControlContainer = -1
               End
            Attribute VB_Name = "Host"
            """;
        VBToolbar? toolbar = null;
        StyledElement? parent = null;
        var before = Array.Empty<object?>();
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Debug.Print "before"
            Dim bar As Object
            Set bar = Form1.Toolbar1
            Set bar.Container = Form1.Holder
            Debug.Print "after"
            """, designerLines: SideToolbar(3, 700, "", "", "", "") + "\n" + UserControlKeyTests.Block("P.Host", "Holder", 0),
            ordinaryForm: true, clientWidth: 6000, clientHeight: 4005, userControlName: "Host", userControlSource: host,
            onOutput: (window, line) =>
            {
                if (line != "before") return;
                toolbar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
                parent = toolbar.Parent;
                before = ToolbarState(toolbar).ToArray();
            });

        run.Log.Should().Contain("before").And.NotContain("after");
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Contain("#7432");
        toolbar!.Parent.Should().BeSameAs(parent);
        ToolbarState(toolbar).Should().Equal(before);
    }

    private const string ToolbarTestImageList = """
           Begin MSComctlLib.ImageList Images
              Left = 0
           End
        """;

    private static void PopulateToolbarTestImageList(VBFormRuntime window)
    {
        var target = window.GetLogicalDescendants().OfType<VBImageList>().Single();
        var source = ToolbarImageListTests.Images();
        ((ImageListImage)source.Images.Values.First().Value!).TryGetProperty("Picture", out var picture).Should().BeTrue();
        target.Images.CallAsync("Add", [Vb6Value.Missing, Vb6Value.Missing, picture]).GetAwaiter().GetResult();
    }

    private static IEnumerable<object?> ToolbarState(VBToolbar bar)
    {
        yield return new Rect(Canvas.GetLeft(bar), Canvas.GetTop(bar), bar.Width, bar.Height);
        yield return bar.IsVisible;
        yield return bar.Buttons.Items.Count;
        yield return bar.ImageList;
        yield return bar.HotImageList;
        yield return bar.DisabledImageList;
        foreach (var member in new[] { "Style", "TextAlignment", "Wrappable" })
            yield return bar.TryGetProperty(member, out var value) ? value.Value : null;
        foreach (var button in bar.Buttons.Items)
        {
            yield return button;
            foreach (var member in new[] { "Visible", "Style", "Caption", "Width", "Left", "Top", "Height", "Image" })
                yield return button.TryGetProperty(member, out var value) ? value.Value : null;
        }
    }

    [AvaloniaFact]
    public void A_saved_nonwrappable_side_toolbar_refuses_to_turn_wrapping_on()
    {
        VBToolbar? toolbar = null;
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Debug.Print "wrappable|" & Form1.Toolbar1.Wrappable
            Form1.Toolbar1.Wrappable = True
            Debug.Print "after"
            """, designerLines: SideToolbar(4, 1000, "Wrappable = 0", "", "", ""),
            ordinaryForm: true, clientWidth: 6000, clientHeight: 4005, onOutput: (window, line) =>
            {
                if (line == "wrappable|False")
                    toolbar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
            });

        run.Log.Should().Contain("wrappable|False").And.NotContain("after");
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Contain("#7432");
        toolbar!.Wrappable.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_loaded_wrappable_side_toolbar_still_accepts_wrappable_true()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Form1.Toolbar1.Wrappable = True
            Debug.Print "wrappable|" & Form1.Toolbar1.Wrappable
            """, designerLines: ToolbarAt(4), ordinaryForm: true, clientHeight: 3015, clientWidth: 4560);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("wrappable|True");
    }

    // The #7432 refusals leave the loaded #7378 bar and its buttons intact at the VB statement.
    [AvaloniaTheory]
    [InlineData(0, "Visible = False")]
    [InlineData(3, "Visible = False")]
    [InlineData(4, "Visible = False")]
    [InlineData(0, "Buttons.Add")]
    [InlineData(3, "Buttons.Remove 1")]
    [InlineData(4, "Buttons.Clear")]
    [InlineData(0, "Buttons(1).Width = 4300")]
    [InlineData(3, "Buttons(1).Width = 4300")]
    [InlineData(4, "Buttons(1).Width = 4600")]
    [InlineData(3, "Buttons(2).Caption = \"Alpha\"")]
    [InlineData(4, "Buttons(2) = \"Alpha\"")]
    [InlineData(3, "Style = 1")]
    [InlineData(4, "Buttons(1).Style = 3")]
    [InlineData(4, "Wrappable = False")]
    [InlineData(0, "Buttons(2).Caption = \"Alpha\"")]
    [InlineData(0, "Style = 1")]
    [InlineData(0, "Buttons(1).Style = 3")]
    public void Unmeasured_loaded_toolbar_changes_refuse_without_mutation(int align, string statement)
    {
        VBToolbar? toolbar = null;
        ToolbarItem[] buttons = [];
        object?[] state = [];
        var run = MDIChildRuntimeTests.Run($$"""
            Form1.Show
            Debug.Print "before"
            Form1.Toolbar1.{{statement}}
            Debug.Print "after"
            """, designerLines: ToolbarAt(align, held: true), ordinaryForm: true, clientHeight: 3015, clientWidth: 4560,
            onOutput: (window, line) =>
            {
                if (line != "before") return;
                window.UpdateLayout();
                toolbar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
                buttons = toolbar.Buttons.Items.ToArray();
                state = ReadState(toolbar);
            });

        run.Log.Should().Contain("before").And.NotContain("after");
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Contain("#7432");
        toolbar!.Buttons.Items.Should().Equal(buttons);
        ReadState(toolbar).Should().Equal(state);

        static object?[] ReadState(VBToolbar bar)
        {
            bar.TryGetProperty("Style", out var style);
            bar.Buttons.Items[0].TryGetProperty("Style", out var placeholderStyle);
            bar.Buttons.Items[0].TryGetProperty("Width", out var width);
            return [bar.IsVisible, bar.Wrappable, style.Value, bar.Width, bar.Height, Canvas.GetLeft(bar), Canvas.GetTop(bar),
                placeholderStyle.Value, width.Value, bar.Buttons.Items[1].Caption];
        }
    }

    // #7344, VB6 SP6 pb1 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [AvaloniaFact]
    public void Plain_top_and_bottom_bars_follow_an_ordinary_forms_width()
    {
        const string bottom = """
               Begin MSComctlLib.Toolbar Toolbar2
                  Align = 2
                  Top = 2595
                  Width = 4560
                  Height = 420
                  ButtonWidth = 609
                  ButtonHeight = 582
               End
            """;
        const string reads = """
            Debug.Print "bars|" & .Toolbar1.Width & "|" & .Toolbar2.Width & "|" & .Toolbar1.Height & "|" & .Toolbar2.Height & "|" & .ScaleHeight
            """;
        var drawnWidths = new List<double>();
        var run = MDIChildRuntimeTests.Run($$"""
            Form1.Show
            DoEvents
            With Form1
                {{reads}}
                .Width = .Width + 1500
                {{reads}}
                .Toolbar1.Buttons(1).Width = 2400
                .Width = .Width - 3000
                {{reads}}
            End With
            """, designerLines: PlainTopToolbar + "\n" + bottom, ordinaryForm: true, clientHeight: 3015, clientWidth: 4560,
            onOutput: (window, line) =>
            {
                if (!line.StartsWith("bars|", StringComparison.Ordinal)) return;
                window.UpdateLayout();
                drawnWidths.AddRange(window.GetVisualDescendants().OfType<VBToolbar>().Select(bar => bar.Bounds.Width));
            });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("bars|", StringComparison.Ordinal)).Should().Equal(
            "bars|4560|4560|420|420|3015", "bars|6060|6060|420|420|3015", "bars|3060|3060|420|420|3015");
        drawnWidths.Should().Equal(304, 304, 404, 404, 204, 204);
    }

    // #7345, pb1 also measures the blank button and the placeholder on a bar holding no controls.
    [AvaloniaFact]
    public void A_button_after_a_placeholder_reads_himetric_left_but_the_placeholder_keeps_its_width()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            With Form1.Toolbar1
                Debug.Print "placeholder|" & .Buttons(1).Width & "|" & .Buttons(2).Left
                Debug.Print "blank|" & .Buttons(2).Top & "|" & .Buttons(2).Width & "|" & .Buttons(2).Height
                .Buttons(1).Width = 2400
                Debug.Print "placeholder|" & .Buttons(1).Width & "|" & .Buttons(2).Left
            End With
            """, designerLines: PlainTopToolbar, ordinaryForm: true, clientHeight: 3015, clientWidth: 4560);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal(
            "placeholder|1500|1500.095", "blank|30.04725|345.2599|329.9528", "placeholder|2400|2399.811");
    }

    // #7345, VB6 SP6 pb2 at Show and pb3 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Button_geometry_follows_the_widest_caption_as_buttons_are_added_and_removed(bool consoleFont)
    {
        if (consoleFont) RequireConsoleMessageFont();
        const string reads = """
            For i = 1 To .Buttons.Count
                Debug.Print "button|" & .Buttons(i).Left & "|" & .Buttons(i).Width
            Next
            Debug.Print "first|" & .Buttons(1).Top & "|" & .Buttons(1).Height
            Debug.Print "bar|" & .ButtonWidth & "|" & .ButtonHeight
            Debug.Print "row|" & .Buttons(1).Left & "|" & .Buttons(2).Width & "|" & .Buttons(1).Top & "|" & .Buttons(1).Height & "|" & .ButtonHeight & "|" & (.ButtonWidth = .Buttons(1).Width)
            """;
        var run = MDIChildRuntimeTests.Run($$"""
            Dim i As Integer
            Form1.Show
            With Form1.Toolbar1
                {{reads}}
                .Buttons.Add , "x", "Alphabet"
                {{reads}}
                .Buttons.Remove 5
                {{reads}}
            End With
            """, designerLines: WrappingToolbar("AsdA"), ordinaryForm: true, clientHeight: 3015, clientWidth: 4560);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("row|", StringComparison.Ordinal)).Should().Equal(
            Enumerable.Repeat("row|0|120.189|30.04725|569.7638|569.7638|True", 3));
        if (!consoleFont) return;
        string[] alpha = ["button|0|569.7638", "button|569.7638|120.189", "button|689.9528|794.8347",
            "button|1484.787|569.7638", "first|30.04725|569.7638", "bar|569.7638|569.7638"];
        run.Log.Where(line => line.Contains('|') && !line.StartsWith("row|", StringComparison.Ordinal)).Should().Equal([
            .. alpha, "button|0|824.882", "button|824.882|120.189", "button|945.0709|1049.953",
            "button|1995.024|824.882", "button|2819.906|824.882", "first|30.04725|569.7638", "bar|824.882|569.7638",
            .. alpha
        ]);
    }

    // #7356, VB6 SP6 w0–w9 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    // w7 has the first four buttons' reads only. Its separator and bar Height are covered below.
    // Skip exact Left values where the oracle gives the row but no printed read or matching pb2 position.
    [AvaloniaTheory]
    [InlineData("w0", "AsdA", "1233", "0|0|0|794.8347", 1800)]
    [InlineData("w1", "AAAAA", "11144", "0|569.7638||0|569.7638", 1230)]
    [InlineData("w2", "AAsAA", "11233", "0|569.7638|0|0|569.7638", 1800)]
    [InlineData("w3", "AsAAA", "12333", "0|0|0|569.7638|", 1800)]
    [InlineData("w4", "AAAsA", "11123", "0|569.7638||0|0", 1800)]
    [InlineData("w5", "AsAsAA", "111233", "0|569.7638|689.9528|0|0|569.7638", 1800)]
    [InlineData("w6", "sAAAA", "11144", "0|120.189||0|569.7638", 1230)]
    [InlineData("w7", "AAAAs", "1114", "0|569.7638||0", 0)]
    [InlineData("w8", "AApA", "1156", "0|569.7638|0|0", 1800)]
    [InlineData("w9", "AAsAA", "11111", "0|569.7638|||1830.047", 660)]
    public void Narrowing_a_form_reads_the_oracle_toolbar_rows(string probe, string buttons, string rows, string lefts, int height)
    {
        var run = RunWrappingToolbar(buttons, $$"""
            Dim i As Integer
            With Form1.Toolbar1
                For i = 1 To {{rows.Length}}
                    Debug.Print "button|" & .Buttons(i).Left & "|" & .Buttons(i).Top & "|" & .Buttons(i).Width & "|" & .Buttons(i).Height
                Next
                {{(height == 0 ? "" : """Debug.Print "height|" & .Height""")}}
            End With
            """, wrappable: probe != "w9");

        run.Errors.Should().BeEmpty();
        var left = lefts.Split('|');
        var actual = run.Log.Where(line => line.StartsWith("button|", StringComparison.Ordinal)).ToArray();
        actual.Should().HaveCount(rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var top = rows[i] switch
            {
                '1' => "30.04725",
                '2' or '4' or '5' => "599.811",
                '3' => "675.2126",
                '6' => "989.8583",
                _ => throw new ArgumentOutOfRangeException(nameof(rows)),
            };
            var width = buttons[i] switch { 's' => "120.189", 'p' => "600", 'd' => "794.8347", _ => "569.7638" };
            var buttonHeight = rows[i] switch { '2' => "74.83465", '5' => "390.0473", _ => "569.7638" };
            if (left[i].Length != 0) actual[i].Should().StartWith($"button|{left[i]}|", $"button {i + 1}'s Left");
            actual[i].Should().EndWith($"|{top}|{width}|{buttonHeight}", $"button {i + 1}'s Top, Width and Height");
        }
        if (height != 0) run.Log.Should().Contain($"height|{height}");
    }

    // #7356, pb2 at Show in the Toolbar oracle. w0 above repeats pb2 after narrowing.
    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(3)]
    public void A_separator_and_dropdown_read_full_button_height_in_the_first_row(int button)
    {
        var run = RunWrappingToolbar("AsdA", $$"""
            With Form1.Toolbar1.Buttons({{button}})
                Debug.Print "button|" & .Top & "|" & .Height
            End With
            """, narrow: false);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("button|30.04725|569.7638");
    }

    // #7356, pb1 at Show in the Toolbar oracle.
    [AvaloniaFact]
    public void A_placeholder_in_the_first_row_reads_the_bars_button_height()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Debug.Print "height|" & Form1.Toolbar1.Buttons(1).Height
            """, designerLines: PlainTopToolbar, ordinaryForm: true, clientHeight: 3015, clientWidth: 4560);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("height|329.9528");
    }

    // #7399, VB6 SP6 w7 and w10–w15 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md. The
    // probe's raw log also prints Left 1140.095 and 2280.189 for the third and fifth buttons in a row. The hidden button isn't
    // from VB6: it checks that a button nobody sees doesn't stop w13's separator being the last.
    [AvaloniaTheory]
    [InlineData("w7", "AAAAs", "11123", "0|569.7638|1140.095|0|0", 1800, 2370)]
    [InlineData("w10", "AAAAAs", "111223", "0|569.7638|1140.095|0|569.7638|0", 1800, 2370)]
    [InlineData("w11", "AAAAsA", "111234", "0|569.7638|1140.095|0|0|0", 1800, 2370)]
    [InlineData("w12", "AAAAss", "111234", "0|569.7638|1140.095|0|0|0", 1800, 2370)]
    [InlineData("w13", "AAAs", "1111", "0|569.7638|1140.095|1709.858", 1800, 660)]
    [InlineData("w13 with a hidden button after the separator", "AAAsh", "1111", "0|569.7638|1140.095|1709.858", 1800, 660)]
    [InlineData("w14", "AAAAp", "11123", "0|569.7638|1140.095|0|0", 1800, 2370)]
    [InlineData("w15", "AAAAs", "11111", "0|569.7638|1140.095|1709.858|2280.189", 2400, 660)]
    public void Narrowing_a_form_reads_the_measured_separator_and_placeholder_wraps(
        string probe, string buttons, string rows, string lefts, int clientWidth, int height)
    {
        var run = RunWrappingToolbar(buttons, $$"""
            Dim i As Integer
            With Form1.Toolbar1
                For i = 1 To {{rows.Length}}
                    Debug.Print "button|" & .Buttons(i).Left & "|" & .Buttons(i).Top & "|" & .Buttons(i).Width & "|" & .Buttons(i).Height
                Next
                Debug.Print "height|" & .Height
            End With
            """, clientWidth: clientWidth);

        run.Errors.Select(error => error.Message).Should().BeEmpty(probe);
        var left = lefts.Split('|');
        var expected = new List<string>();
        for (var i = 0; i < rows.Length; i++)
        {
            var top = rows[i] switch
            {
                '1' => "30.04725",
                '2' => "599.811",
                '3' => "1170.142",
                '4' => "1244.976",
                _ => throw new ArgumentOutOfRangeException(nameof(rows)),
            };
            var width = buttons[i] switch { 's' => "120.189", 'p' => "600", _ => "569.7638" };
            var buttonHeight = rows[i] != '3' ? "569.7638" : buttons[i] == 's' ? "74.83465" : "390.0473";
            expected.Add($"button|{left[i]}|{top}|{width}|{buttonHeight}");
        }
        expected.Add($"height|{height}");
        run.Log.Where(line => line.StartsWith("button|", StringComparison.Ordinal) ||
            line.StartsWith("height|", StringComparison.Ordinal)).Should().Equal(expected, probe);
    }

    // #7399 leaves these later-row shapes unmeasured.
    [AvaloniaTheory]
    [InlineData("AAAAAAAs", "Buttons(8).Left", 1800)] // Separator inside the third row.
    [InlineData("AAAAAAAAAsA", "Height", 1800)] // A separator that overflows the third row also stays unmeasured.
    [InlineData("AAAspA", "Buttons(5).Top", 1800)] // Placeholder first after a break.
    [InlineData("AAAAsd", "Buttons(6).Height", 1800)] // Dropdown after the separator's proposed break.
    [InlineData("AAAAs", "Height", 1815)] // w7's buttons at an unmeasured width.
    [InlineData("AAAs", "Height", 1815)] // w13's buttons at an unmeasured width.
    [InlineData("AAAs", "Buttons(4).Left", 1815)]
    [InlineData("AAAp", "Buttons(4).Top", 1800)] // A last placeholder overflowing the first row.
    [InlineData("AAAp", "Height", 1800)]
    [InlineData("AAs", "Buttons(3).Top", 1200)] // A last separator overflowing a shorter first row.
    [InlineData("AsAAAsA", "Height", 1815)] // A separator that overflows a later row, away from 120 px.
    public void A_later_row_refuses_unmeasured_geometry(string buttons, string read, int clientWidth)
    {
        var run = RunWrappingToolbar(buttons, $"Debug.Print Form1.Toolbar1.{read}", clientWidth: clientWidth);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Contain("#7399");
    }

    [AvaloniaTheory]
    [InlineData("AAAs", 1815)]
    [InlineData("AAAp", 1800)]
    public void Buttons_before_an_unmeasured_last_break_still_read(string buttons, int clientWidth)
    {
        var run = RunWrappingToolbar(buttons, """
            Dim i As Integer
            For i = 1 To 3
                With Form1.Toolbar1.Buttons(i)
                    Debug.Print "button|" & .Left & "|" & .Top & "|" & .Height
                End With
            Next
            """, clientWidth: clientWidth);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("button|", StringComparison.Ordinal)).Should().Equal(
            "button|0|30.04725|569.7638", "button|569.7638|30.04725|569.7638", "button|1140.095|30.04725|569.7638");
    }

    private static MDIChildRuntimeTests.Result RunWrappingToolbar(string buttons, string reads,
        bool wrappable = true, bool narrow = true, int clientWidth = 1800)
    {
        if (OperatingSystem.IsWindows()) RequireConsoleMessageFont();
        (FontFamily Family, double Size)? portableFace = OperatingSystem.IsWindows() ? null : PortableFaceForAlpha();
        // VB6 stops at Width 2040 on the oracle machine, leaving a client 1800 wide. A Fixed Dialog, 90 of frame, goes down to 810.
        var dialog = clientWidth < 1800;
        var run = MDIChildRuntimeTests.Run($$"""
            Form1.Show
            Debug.Print "shown"
            {{(narrow ? $"Form1.Width = {clientWidth + (dialog ? 90 : 240)}" : "")}}
            Debug.Print "client|" & Form1.ScaleWidth & "|" & Form1.Toolbar1.Width
            {{reads}}
            """, designerLines: (dialog ? "   BorderStyle = 3\r\n" : "") + WrappingToolbar(buttons, wrappable), ordinaryForm: true, clientHeight: 3015, clientWidth: 4560,
            onOutput: (window, line) =>
            {
                if (line != "shown") return;
                var bar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
                if (portableFace is { } face)
                {
                    bar.FontFamily = face.Family;
                    bar.FontSize = face.Size;
                }
                bar.ButtonWidth.Should().Be(38 * 15);
            });
        run.Log.Should().Contain(narrow ? $"client|{clientWidth}|{clientWidth}" : "client|4560|4560");
        return run;
    }

    // The probe's "Alpha" was 31 px wide, which made its buttons 38 px. The portable measure rounds each glyph's
    // advance, so a face whose glyphs share an advance can step over 31 at every size. Liberation Sans, which the form's
    // font falls back to where it is installed (VBFont), did on #7409's first Linux run. So take the first installed
    // face, by name, that draws it at 31, rather than the one this machine happens to fall back to.
    private static (FontFamily Family, double Size) PortableFaceForAlpha()
    {
        var families = FontManager.Current.SystemFonts.OrderBy(family => family.Name, StringComparer.Ordinal).ToList();
        foreach (var family in families)
        {
            var typeface = new Typeface(family);
            foreach (var size in Enumerable.Range(80, 161).Select(tenths => tenths / 10d))
                if (VBToolbar.PortableCaptionExtent("Alpha", typeface, size) == 31)
                    return (family, size);
        }
        throw Xunit.Sdk.SkipException.ForSkip("No installed face draws \"Alpha\" 31 px wide at sizes 8 to 24, as the probe's did. "
            + "Installed: " + string.Join(", ", families.Select(family => family.Name)));
    }

    private static string WrappingToolbar(string buttons, bool wrappable = true)
    {
        var entries = buttons.Select((button, index) => $$"""
                         BeginProperty Button{{index + 1}}
                            {{(button switch
                            {
                                'A' => "Caption = \"Alpha\"",
                                's' => "Style = 3",
                                'p' => "Style = 4\n                    Object.Width = 600",
                                'd' => "Style = 5\n                    Caption = \"Alpha\"",
                                'h' => "Object.Visible = 0",
                                _ => throw new ArgumentOutOfRangeException(nameof(buttons)),
                            })}}
                         EndProperty
            """);
        return $$"""
               Begin MSComctlLib.Toolbar Toolbar1
                  Align = 1
                  Width = 4560
                  Height = 660
                  ButtonWidth = 609
                  ButtonHeight = 582
                  Wrappable = {{(wrappable ? -1 : 0)}}
                  BeginProperty Buttons
                     NumButtons = {{buttons.Length}}
            {{string.Join(Environment.NewLine, entries)}}
                  EndProperty
               End
            """;
    }

    internal static string HoldingControlsToolbar(bool withTextBox = true, string extraControls = "") => $$"""
           Begin MSComctlLib.Toolbar Toolbar1
              Align = 1
              Left = 0
              Top = 0
              Width = 4560
              Height = 420
              TabIndex = 0
              BeginProperty Buttons
                 NumButtons = 2
                 BeginProperty Button1
                    Style = 4
                    Object.Width = 1500
                 EndProperty
                 BeginProperty Button2
                 EndProperty
              EndProperty
              Begin VB.ComboBox Combo1
                 Left = 60
                 Top = 30
                 Width = 1500
                 Height = 315
                 TabIndex = 1
              End
        {{(withTextBox ? """
              Begin VB.TextBox Text1
                 Left = 3000
                 Top = 30
                 Width = 900
                 Height = 285
                 TabIndex = 2
              End
        """ : "")}}
        {{extraControls}}
           End
        """;

    // #7309, VB6 SP6 native and p-code, th1 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [AvaloniaFact]
    public void Held_controls_follow_the_toolbar_visibility_and_keep_their_own_positions()
    {
        const string reads = """
            Debug.Print "combo|" & .Combo1.Container.Name & "|" & .Combo1.Left & "|" & .Combo1.Top & "|" & .Combo1.Width & "|" & .Combo1.Height
            Debug.Print "text|" & .Text1.Container.Name & "|" & .Text1.Left & "|" & .Text1.Top & "|" & .Text1.Width & "|" & .Text1.Height
            Debug.Print "buttons|" & .Toolbar1.Buttons(1).Left & "|" & .Toolbar1.Buttons(1).Width & "|" & .Toolbar1.Buttons(2).Left
            Debug.Print "bar|" & .Toolbar1.Left & "|" & .Toolbar1.Top & "|" & .Toolbar1.Width & "|" & .Toolbar1.Height
            Debug.Print "focus|" & Screen.ActiveControl.Name
            """;
        var run = MDIChildRuntimeTests.Run($$"""
            Form1.Show
            DoEvents
            With Form1
                {{reads}}
                .Width = .Width + 1500
                {{reads}}
                .Toolbar1.Buttons(1).Width = 2400
                Debug.Print "placeholder|" & .Toolbar1.Buttons(2).Left & "|" & .Combo1.Left
                .Toolbar1.Visible = False
                Debug.Print "hidden|" & .Combo1.Visible & "|" & .Text1.Visible
                On Error Resume Next
                Debug.Print Screen.ActiveControl.Name
                Debug.Print "error|" & Err.Number
                Err.Clear
                On Error GoTo 0
                .Toolbar1.Visible = True
                Debug.Print "shown|" & .Combo1.Visible & "|" & .Text1.Visible & "|" & Screen.ActiveControl.Name
                .Combo1.Move 300, 30
                Debug.Print "move|" & .Combo1.Left & "|" & .Combo1.Top
                .Combo1.Left = 60
                .Combo1.Top = 30
                Debug.Print "position|" & .Combo1.Container.Name & "|" & .Combo1.Left & "|" & .Combo1.Top
            End With
            """, designerLines: HoldingControlsToolbar(), ordinaryForm: true, scaling: 1.5, clientHeight: 3015, clientWidth: 4560,
            errorSink: new NullSink(),
            onOutput: (window, line) =>
            {
                if (!line.StartsWith("bar|", StringComparison.Ordinal) && !line.StartsWith("move|", StringComparison.Ordinal)
                    && !line.StartsWith("position|", StringComparison.Ordinal))
                    return;
                window.UpdateLayout();
                var toolbar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
                var combo = toolbar.GetVisualDescendants().OfType<VBComboBox>().Single();
                var text = toolbar.GetVisualDescendants().OfType<VBTextBox>().Single();
                text.Parent.Should().BeSameAs(combo.Parent);
                combo.Parent.Should().BeOfType<Canvas>().Which.ClipToBounds.Should().BeTrue();
                Canvas.GetLeft(combo).Should().Be(line.StartsWith("move|", StringComparison.Ordinal) ? 20 : 4);
                Canvas.GetTop(combo).Should().Be(2);
                Canvas.GetLeft(text).Should().Be(200);
                Canvas.GetTop(text).Should().Be(2);
            });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal(
            "combo|Toolbar1|60|30|1500|315", "text|Toolbar1|3000|30|900|285", "buttons|0|1500|1500.095",
            "bar|0|0|4560|420", "focus|Combo1",
            "combo|Toolbar1|60|30|1500|315", "text|Toolbar1|3000|30|900|285", "buttons|0|1500|1500.095",
            "bar|0|0|6060|420", "focus|Combo1",
            "placeholder|2399.811|60", "hidden|False|False", "error|91", "shown|True|True|Combo1", "move|300|30",
            "position|Toolbar1|60|30");
    }

    // #7352, kh2 in docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md.
    [AvaloniaFact]
    public void The_form_receives_keys_while_the_toolbar_is_hidden_then_the_combo_receives_them_again()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Form1.Toolbar1.Visible = False
            """, designerLines: HoldingControlsToolbar(), ordinaryForm: true, clientHeight: 3015, clientWidth: 4560,
            errorSink: new NullSink(), form1Events: """
                Public Sub ShowBar()
                    Toolbar1.Visible = True
                End Sub
                Private Sub Form_KeyDown(KeyCode As Integer, Shift As Integer)
                    Debug.Print "FD" & KeyCode & "/" & Shift
                End Sub
                Private Sub Form_KeyPress(KeyAscii As Integer)
                    Debug.Print "FP" & KeyAscii
                End Sub
                Private Sub Form_KeyUp(KeyCode As Integer, Shift As Integer)
                    Debug.Print "FU" & KeyCode & "/" & Shift
                End Sub
                Private Sub Combo1_KeyDown(KeyCode As Integer, Shift As Integer)
                    Debug.Print "CD" & KeyCode & "/" & Shift
                End Sub
                Private Sub Combo1_KeyPress(KeyAscii As Integer)
                    Debug.Print "CP" & KeyAscii
                End Sub
                Private Sub Combo1_KeyUp(KeyCode As Integer, Shift As Integer)
                    Debug.Print "CU" & KeyCode & "/" & Shift
                End Sub
                """, input: window =>
            {
                PressK(window);
                window.ExecuteSub("ShowBar");
                Dispatcher.UIThread.RunJobs();
                PressK(window);
            });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => !line.StartsWith("Form1 ", StringComparison.Ordinal))
            .Should().Equal("FD75/0", "FP107", "FU75/0", "CD75/0", "CP107", "CU75/0");

        static void PressK(Window window)
        {
            window.KeyPress(Key.K, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyTextInput("k");
            window.KeyRelease(Key.K, RawInputModifiers.None, PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
        }
    }

    // #7309 applies the measured containment rule to runnable windowed controls and ImageList by inference.
    [AvaloniaFact]
    public void A_toolbar_holds_a_picturebox_and_a_nondrawing_imagelist()
    {
        const string extra = """
              Begin VB.PictureBox Picture1
                 Left = 1800
                 Top = 30
                 Width = 900
                 Height = 285
                 TabIndex = 2
              End
              Begin MSComctlLib.ImageList Images
                 Left = 0
              End
        """;
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Debug.Print "owners|" & Form1.Picture1.Container.Name & "|" & Form1.Images.Container.Name
            """, designerLines: HoldingControlsToolbar(withTextBox: false, extraControls: extra), ordinaryForm: true,
            errorSink: new NullSink(), input: window =>
            {
                var toolbar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
                toolbar.GetVisualDescendants().OfType<VBPictureBox>().Should().ContainSingle();
                toolbar.GetLogicalDescendants().OfType<VBImageList>().Should().ContainSingle().Which.IsVisible.Should().BeFalse();
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("owners|Toolbar1|Toolbar1");
    }

    [AvaloniaTheory]
    [InlineData("Label")]
    [InlineData("Image")]
    [InlineData("Line")]
    [InlineData("Shape")]
    public async Task A_held_windowless_control_still_refuses_by_name(string type)
    {
        var extra = $"      Begin VB.{type} Held1\r\n      End";
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 3015
               ClientWidth = 4560
            {HoldingControlsToolbar(extraControls: extra)}
            End
            Attribute VB_Name = "Form1"
            """;
        var act = () => Run("Debug.Print Toolbar1.Height", source);
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage("*cannot create Held1, inside Toolbar1*");
    }

    internal static string ArrayToolbar(int index, int top, int align = 1, string extra = "") => $"""
           Begin MSComctlLib.Toolbar Toolbar1
              Index = {index}
              Align = {align}
              Top = {top}
              Width = 4560
              Height = 420
              ButtonHeight = 582
              {extra}
           End
        """;

    // #7310, VB6 SP6 native and p-code, ta1 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [AvaloniaFact]
    public void Toolbar_array_elements_stack_and_close_up_on_an_ordinary_form()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            With Form1
                Debug.Print "shown|" & .Toolbar1(0).Top & "|" & .Toolbar1(1).Top & "|" & .Controls.Count
                Debug.Print "size|" & .Toolbar1(0).Width & "|" & .Toolbar1(0).Height & "|" & .Toolbar1(1).Width & "|" & .Toolbar1(1).Height & "|" & .ScaleHeight
                .Toolbar1(0).Visible = False
                Debug.Print "hidden|" & .Toolbar1(0).Top & "|" & .Toolbar1(0).Visible & "|" & .Toolbar1(1).Top & "|" & .ScaleHeight
            End With
            """, designerLines: ArrayToolbar(1, 420) + "\n" + ArrayToolbar(0, 0), ordinaryForm: true,
            clientWidth: 4560, clientHeight: 3015, errorSink: new NullSink());

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal(
            "shown|0|420|2", "size|4560|420|4560|420|3015", "hidden|0|False|0|3015");
    }

    // #7402 stays open: VB6 stacks separate bars too, but these places guard what HexIDE did before #7400's array Load, and
    // each row passes without it as well.
    [AvaloniaTheory]
    [InlineData(1, "", 0, 420)]
    [InlineData(1, ".BarA.Visible = False", 0, 420)]
    [InlineData(1, ".BarA.Visible = False: .BarA.Visible = True", 0, 420)]
    [InlineData(1, ".BarB.Visible = False: .BarB.Visible = True", 0, 420)]
    [InlineData(1, ".Width = 2040", 0, 420)]
    [InlineData(1, ".Width = 2040: .BarA.Visible = False", 0, 420)]
    [InlineData(1, ".Width = 2040: .Width = 6240", 0, 420)]
    [InlineData(1, ".BarB.Top = 990: .Width = 2040", 0, 990)]
    [InlineData(1, ".BarB.Top = 990: .Width = 2040: .BarA.Visible = False", 0, 990)]
    [InlineData(2, "", 3580, 3160)]
    [InlineData(2, ".BarA.Visible = False", 3580, 3160)]
    [InlineData(2, ".BarA.Visible = False: .BarA.Visible = True", 3580, 3160)]
    [InlineData(2, ".BarB.Visible = False: .BarB.Visible = True", 3580, 3160)]
    public void Separate_bars_on_one_edge_stay_at_their_own_places(int align, string actions, int outer, int inner)
    {
        foreach (var scaling in new[] { 1, 1.5 })
        {
            var run = MDIChildRuntimeTests.Run($"""
                Form1.Show
                DoEvents
                With Form1
                    {actions}
                    DoEvents
                    Debug.Print "places|" & .BarA.Top & "|" & .BarB.Top
                End With
                """, designerLines: SeparateToolbar("BarA", align, align == 1 ? 0 : 3580)
                    .Replace("ButtonHeight = 582", "ButtonHeight = 582\n" + (align == 1 ? WrapButtons : ""), StringComparison.Ordinal)
                    + "\n" + SeparateToolbar("BarB", align, align == 1 ? 420 : 3160),
                ordinaryForm: true, scaling: scaling, clientWidth: 6000, clientHeight: 4005, errorSink: new NullSink());
            run.Errors.Should().BeEmpty();
            run.Log.Should().Contain($"places|{outer}|{inner}");
        }
    }

    // #7400, VB6 SP6 native and p-code, oracle PR #7716: Load of new elements into a Toolbar array on an ordinary form.
    [AvaloniaTheory]
    [InlineData(false, 0, 0, 420, null, false, null, false)]
    [InlineData(false, 1, 0, 420, 0, false, 0, false)]
    [InlineData(false, 2, 420, 840, 420, false, 0, true)]
    [InlineData(false, 3, 840, 1260, 420, true, 0, true)]
    [InlineData(false, 4, 420, 840, 0, true, null, false)]
    [InlineData(false, 5, 0, 420, null, false, null, false)]
    [InlineData(true, 2, 420, 840, 0, true, 0, false)]
    [InlineData(true, 3, 840, 1260, 420, true, 0, true)]
    public void Loaded_top_bars_stack_in_load_order(bool showTwoFirst, int step, int zero, int one,
        int? two, bool twoVisible, int? three, bool threeVisible)
    {
        string[] changes = ["Load Form1.Toolbar1(2)\nLoad Form1.Toolbar1(3)",
            showTwoFirst ? ".Toolbar1(2).Visible = True" : ".Toolbar1(3).Visible = True",
            showTwoFirst ? ".Toolbar1(3).Visible = True" : ".Toolbar1(2).Visible = True",
            "Unload Form1.Toolbar1(3)", "Unload Form1.Toolbar1(2)"];
        var expected = new List<(string, int, bool)> { ("Toolbar1(0)", zero, true), ("Toolbar1(1)", one, true) };
        if (two.HasValue)
            expected.Add(("Toolbar1(2)", two.Value, twoVisible));
        if (three.HasValue)
            expected.Add(("Toolbar1(3)", three.Value, threeVisible));
        foreach (var scaling in new[] { 1, 1.5 })
            CheckStack(ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420), string.Join(Environment.NewLine, changes.Take(step)),
                scaling, 4005, [.. expected]);
    }

    [AvaloniaTheory]
    [InlineData(0, 3580, 3160, null, true, false)]
    [InlineData(1, 3580, 3160, 3580, true, false)]
    [InlineData(2, 3165, 2745, 3580, true, true)]
    [InlineData(3, 3165, 3165, 3580, false, true)]
    [InlineData(4, 3165, 2745, 3580, true, true)]
    [InlineData(5, 3585, 3165, null, true, false)]
    public void Loaded_bottom_bars_stack_in_load_order(int step, int zero, int one, int? two, bool zeroVisible, bool twoVisible)
    {
        string[] changes = ["Load Form1.Toolbar1(2)", ".Toolbar1(2).Visible = True",
            ".Toolbar1(0).Visible = False", ".Toolbar1(0).Visible = True", "Unload Form1.Toolbar1(2)"];
        var expected = new List<(string, int, bool)> { ("Toolbar1(0)", zero, zeroVisible), ("Toolbar1(1)", one, true) };
        if (two.HasValue)
            expected.Add(("Toolbar1(2)", two.Value, twoVisible));
        foreach (var scaling in new[] { 1, 1.5 })
            CheckStack(ArrayToolbar(0, 3580, 2) + "\n" + ArrayToolbar(1, 3160, 2),
                string.Join(Environment.NewLine, changes.Take(step)), scaling, 4005, [.. expected]);
    }

    // The hidden bar's place is from before the form grew, so the new one can't take it.
    [AvaloniaFact]
    public void A_bottom_bar_loaded_after_its_hidden_neighbour_s_form_grew_goes_to_the_new_edge()
    {
        const string actions = """
            .Toolbar1(0).Visible = False
            .Height = .Height + 420
            DoEvents
            Load Form1.Toolbar1(2)
            .Toolbar1(2).Visible = True
            .Toolbar1(0).Visible = True
            """;
        CheckStack(ArrayToolbar(0, 3585, 2), actions, 1, 4425, ("Toolbar1(0)", 3585, true), ("Toolbar1(2)", 4005, true));
    }

    [AvaloniaFact]
    public void A_saved_toolbar_array_element_cannot_be_unloaded()
    {
        CheckStack(ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420), """
            On Error Resume Next
            Unload Form1.Toolbar1(1)
            Debug.Print "error|" & Err.Number
            On Error GoTo 0
            """, 1, 4005, ("Toolbar1(0)", 0, true), ("Toolbar1(1)", 420, true))
            .Log.Should().Contain("error|362");
    }

    [AvaloniaFact]
    public void Loading_a_toolbar_element_copies_its_saved_buttons()
    {
        const string buttons = """
            BeginProperty Buttons
               NumButtons = 2
               BeginProperty Button1
                  Key = "first"
               EndProperty
               BeginProperty Button2
                  Key = "second"
               EndProperty
            EndProperty
            """;
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Load Form1.Toolbar1(2)
            With Form1
                Debug.Print "count|" & .Toolbar1(2).Buttons.Count
                For i = 1 To 2
                    Debug.Print "button|" & (.Toolbar1(2).Buttons(i).Left = .Toolbar1(0).Buttons(i).Left) & "|" & (.Toolbar1(2).Buttons(i).Top = .Toolbar1(0).Buttons(i).Top) & "|" & (.Toolbar1(2).Buttons(i).Width = .Toolbar1(0).Buttons(i).Width) & "|" & (.Toolbar1(2).Buttons(i).Height = .Toolbar1(0).Buttons(i).Height)
                Next
            End With
            """, designerLines: ArrayToolbar(0, 0, extra: buttons) + "\n" + ArrayToolbar(1, 420),
            ordinaryForm: true, errorSink: new NullSink());

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal("count|2", "button|True|True|True|True", "button|True|True|True|True");
    }

    // #7400 and ta1 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [AvaloniaFact]
    public void A_toolbar_loaded_inside_its_form_starts_hidden_and_goes_last_in_Controls()
    {
        var run = CheckStack(ArrayToolbar(0, 0, extra: "TabIndex = 0") + "\n" + ArrayToolbar(1, 420, extra: "TabIndex = 1"),
            """
            .Toolbar1(0).Visible = False
            .LoadBar
            Debug.Print "loaded|" & .Toolbar1(2).Width & "|" & .Toolbar1(2).Height & "|" & .Controls.Count
            """, 1, 3015, [("Toolbar1(0)", 0, false), ("Toolbar1(1)", 0, true), ("Toolbar1(2)", 0, false)],
            """
            Public Sub LoadBar()
                Load Toolbar1(2)
            End Sub
            """, clientWidth: 4560, clientHeight: 3015);

        run.Log.Should().Contain("loaded|4560|420|3");
    }

    // An array with a bar saved hidden has always closed up at load.
    [AvaloniaFact]
    public void A_saved_hidden_outer_bottom_element_closes_up_at_load() =>
        CheckStack(ArrayToolbar(0, 3585, 2, "Visible = 0") + "\n" + ArrayToolbar(1, 3165, 2), "", 1, 4005,
            ("Toolbar1(0)", 3585, false), ("Toolbar1(1)", 3585, true));

    private const string WrapButtons = """
        BeginProperty Buttons
           NumButtons = 4
           BeginProperty Button1
              Caption = "x"
           EndProperty
           BeginProperty Button2
              Style = 4
              Object.Width = 1200
           EndProperty
           BeginProperty Button3
              Caption = "x"
           EndProperty
           BeginProperty Button4
              Caption = "x"
           EndProperty
        EndProperty
        """;

    // #7817: VB6 puts the inner bar at the wrapped one's Height, 1800. This guards what HexIDE does until then.
    [AvaloniaFact]
    public void An_array_element_below_a_wrapped_one_starts_where_its_rows_are_drawn_to()
    {
        const int wrapped = 1230, hidden = 0;
        const string outer = "Toolbar1(0)", inner = "Toolbar1(1)";
        var blocks = ArrayToolbar(0, 0, extra: WrapButtons) + "\n" + ArrayToolbar(1, 660);
        var run = MDIChildRuntimeTests.Run($"""
            Form1.Show
            With Form1
                .Width = 2040
                DoEvents
                Debug.Print "wrapped|" & .{outer}.Height & "|" & .{inner}.Top
                .{outer}.Visible = False
                DoEvents
                Debug.Print "hidden|" & .{inner}.Top
                .{outer}.Visible = True
                DoEvents
                Debug.Print "shown|" & .{inner}.Top
            End With
            """, designerLines: blocks, ordinaryForm: true, clientWidth: 4560, clientHeight: 3015,
            errorSink: new NullSink(), onOutput: (window, line) =>
            {
                if (!line.StartsWith("wrapped|", StringComparison.Ordinal) && !line.StartsWith("hidden|", StringComparison.Ordinal))
                    return;
                window.UpdateLayout();
                var bar = window.GetVisualDescendants().OfType<VBToolbar>().Single(control => VBProps.GetIndex(control) == 1);
                bar.Bounds.Y.Should().BeApproximately((line.StartsWith("wrapped", StringComparison.Ordinal) ? wrapped : hidden) / 15d, 1);
            });

        run.Log.Where(line => line.StartsWith("wrapped|", StringComparison.Ordinal) || line.StartsWith("hidden|", StringComparison.Ordinal))
            .Should().Equal($"wrapped|1800|{wrapped}", $"hidden|{hidden}");
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("Toolbar shown again on a shared edge");
    }

    // With two of an edge's bars hidden at once, VB6 can put them back in another order (#7402): there B(1), saved inside
    // B(0), comes back outside it. One hidden at a time never changes the order.
    [AvaloniaTheory]
    [InlineData(1, "Toolbar1(0).Visible = False|Toolbar1(2).Visible = False|Toolbar1(0).Visible = True")]
    [InlineData(1, "Toolbar1(0).Visible = False|Toolbar1(2).Visible = False|Toolbar1(2).Visible = True")]
    [InlineData(1, "Toolbar1(1).Visible = False|Toolbar1(0).Visible = False|Toolbar1(1).Visible = True")]
    [InlineData(2, "Toolbar1(0).Visible = False|Toolbar1(2).Visible = False|Toolbar1(0).Visible = True")]
    [InlineData(2, "Toolbar1(1).Visible = False|Toolbar1(2).Visible = False|Toolbar1(1).Visible = True")]
    public async Task Showing_an_element_refuses_once_two_on_its_edge_were_hidden_together(int align, string statements)
    {
        using var run = ToolbarArrayWithImages(align == 1 ? ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420) + "\n"
            : ArrayToolbar(0, 3585, 2) + "\n" + ArrayToolbar(1, 3165, 2) + "\n");
        await run.Code("Load Toolbar1(2)");
        await run.Code("Toolbar1(2).Visible = True");
        var steps = statements.Split('|');
        foreach (var statement in steps[..^1])
            await run.Code(statement);
        var before = run.Context.FormInstance!.Controls!.All.OfType<VBToolbar>().Select(bar => (bar, Canvas.GetTop(bar), bar.IsVisible)).ToArray();

        var show = () => run.Code(steps[^1]);

        await show.Should().ThrowAsync<NotImplementedException>().WithMessage("*Toolbar shown again on a shared edge*");
        run.Context.FormInstance!.Controls!.All.OfType<VBToolbar>().Select(bar => (bar, Canvas.GetTop(bar), bar.IsVisible))
            .Should().Equal(before);
    }

    // The same steps VB6 was measured on, one hidden at a time (`iLoad`, 2026-12-22), and a bar shown with none beside it.
    [AvaloniaTheory]
    [InlineData("Toolbar1(0).Visible = False|Toolbar1(0).Visible = True|Toolbar1(2).Visible = False|Toolbar1(2).Visible = True", "420 840 0")]
    [InlineData("Toolbar1(1).Visible = False|Toolbar1(1).Visible = True|Toolbar1(0).Visible = False", "420h 420 0")]
    [InlineData("Toolbar1(0).Visible = False|Toolbar1(1).Visible = False|Toolbar1(2).Visible = False|Toolbar1(2).Visible = True", "* * 0")]
    public async Task Showing_an_element_keeps_the_order_with_one_hidden_at_a_time(string statements, string expected)
    {
        using var run = ToolbarArrayWithImages(ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420) + "\n");
        await run.Code("Load Toolbar1(2)");
        await run.Code("Toolbar1(2).Visible = True");
        foreach (var statement in statements.Split('|'))
            await run.Code(statement);

        var tops = run.Context.FormInstance!.Controls!.All.OfType<VBToolbar>().OrderBy(bar => VBProps.GetIndex(bar))
            .Select(bar => $"{Math.Round(Canvas.GetTop(bar) * 15)}{(bar.IsVisible ? "" : "h")}").ToArray();
        tops.Zip(expected.Split(' '), (top, want) => want == "*" || top == want).Should().AllBeEquivalentTo(true, string.Join(" ", tops));
    }

    // Load keeps its refusal for a template whose copy isn't measured (#7400).
    [AvaloniaTheory]
    [InlineData("style", "Toolbar1(0).Style = 1")]
    [InlineData("wrap", "")]
    [InlineData("saved list", "")]
    [InlineData("missing list", "")]
    [InlineData("missing hot list", "")]
    [InlineData("missing disabled list", "")]
    [InlineData("assigned list", "Set Toolbar1(0).ImageList = ImageList1")]
    [InlineData("saved image", "")]
    [InlineData("new button", "Toolbar1(0).Buttons.Add")]
    [InlineData("button edit", "Toolbar1(0).Buttons(1).Caption = \"x\"")]
    [InlineData("wrappable", "Toolbar1(0).Wrappable = False")]
    [InlineData("style there and back", "Toolbar1(0).Style = 1: Toolbar1(0).Style = 0")]
    [InlineData("enabled", "Toolbar1(0).Enabled = False")]
    [InlineData("moved", "Toolbar1(0).Move 0, 0, 6000, 930")]
    [InlineData("neighbour moved", "Toolbar1(1).Top = 990")]
    public async Task Loading_an_unmeasured_toolbar_template_refuses_without_adding_or_moving_a_bar(string shape, string setup)
    {
        var extra = shape switch
        {
            "wrap" => WrapButtons,
            "saved list" => "ImageList = \"ImageList1\"",
            "missing list" => "ImageList = \"Missing\"",
            "missing hot list" => "HotImageList = \"Missing\"",
            "missing disabled list" => "DisabledImageList = \"Missing\"",
            "button edit" or "saved image" => $"""
                BeginProperty Buttons
                   NumButtons = 1
                   BeginProperty Button1
                      {(shape == "saved image" ? "ImageIndex = 1" : """Key = "saved" """)}
                   EndProperty
                EndProperty
                """,
            _ => "",
        };
        var blocks = ArrayToolbar(0, 0, extra: extra) + "\n" + ArrayToolbar(1, 420) + "\n";
        using var run = ToolbarArrayWithImages(blocks);
        var form = run.Context.FormInstance!.Controls!;
        if (shape == "wrap")
        {
            run.Window.Width = 136;
            run.Window.UpdateLayout();
            var bar = form.All.OfType<VBToolbar>().Single(control => VBProps.GetIndex(control) == 0);
            bar.Buttons.DrawingRowHeight.Should().BeGreaterThan(bar.ButtonHeight);
        }
        foreach (var statement in setup.Split(": ", StringSplitOptions.RemoveEmptyEntries))
            await run.Code(statement);
        if (shape == "missing list")
        {
            var read = () => run.Code("Debug.Print TypeName(Toolbar1(0).ImageList)");
            (await read.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(430);
        }

        var before = form.All.OfType<VBToolbar>().Select(bar => (bar, Canvas.GetTop(bar))).ToArray();
        ControlArrayGroup.TryGetArrayOf(before[0].bar, out var array).Should().BeTrue();
        var count = form.Count;
        var load = () => run.Code("Load Toolbar1(2)");
        await load.Should().ThrowAsync<NotImplementedException>()
            .WithMessage("Load of a Toolbar array element is not implemented (#8371).");
        form.Count.Should().Be(count);
        array.Elements.Keys.Should().Equal(0, 1);
        form.All.OfType<VBToolbar>().Select(bar => (bar, Canvas.GetTop(bar))).Should().Equal(before);
    }

    // The template's height settles only once the form has a width, which isn't a change to it.
    [AvaloniaTheory]
    [InlineData(4560)]
    [InlineData(6000)]
    public void A_template_with_a_captioned_button_loads_whatever_the_forms_width(int clientWidth)
    {
        const string button = """
            BeginProperty Buttons
               NumButtons = 1
               BeginProperty Button1
                  Caption = "x"
               EndProperty
            EndProperty
            """;
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Load Form1.Toolbar1(1)
            Debug.Print "copied|" & Form1.Toolbar1(1).Height & "|" & Form1.Toolbar1(1).Buttons(1).Caption
            """, designerLines: ArrayToolbar(0, 0, extra: button), ordinaryForm: true, clientWidth: clientWidth, errorSink: new NullSink());
        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("copied|660|x");
    }

    // VB6 SP6, native and p-code (2026-12-24, #7880): a Toolbar has a place in the tab order like any other control, and an
    // element loaded at run time goes last.
    [AvaloniaTheory]
    [InlineData(false, "Load Dial1(1)", "3|2")]
    [InlineData(true, "Load Dial1(1)", "2|1")]
    [InlineData(true, "Load Dial1(1)\nDial1(1).TabIndex = Dial1(1).TabIndex", "2|1")]
    [InlineData(true, "Load Toolbar1(1)\nLoad Dial1(1)", "3|1")]
    [InlineData(true, "Load Dial1(1)\nLoad Toolbar1(1)\nDial1(1).TabIndex = Dial1(1).TabIndex", "2|1")]
    [InlineData(true, "Load Toolbar1(1)\nLoad Dial1(1)\nUnload Toolbar1(1)", "2|1")]
    [InlineData(true, "Load Toolbar1(1)\nLoad Dial1(1)\nUnload Toolbar1(1)\nDial1(0).TabIndex = 0", "2|0")]
    public void A_loaded_usercontrol_is_numbered_after_the_toolbars(bool array, string actions, string expected)
    {
        var bars = array ? ArrayToolbar(0, 0, extra: "TabIndex = 0")
            : SeparateToolbar("BarA", 1, 0, "TabIndex = 0") + "\n" + SeparateToolbar("BarB", 1, 420, "TabIndex = 1");
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Form1.LoadDial
            """, designerLines: bars + "\n" + UserControlKeyTests.Block("P.Dial", "Dial1", array ? 1 : 2, extra: "Index = 0"),
            ordinaryForm: true, errorSink: new NullSink(), userControlName: "Dial", form1Events: $"""
                Public Sub LoadDial()
                    {actions}
                    Debug.Print "tabs|" & Dial1(1).TabIndex & "|" & Dial1(0).TabIndex
                End Sub
                """);
        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain($"tabs|{expected}");
    }

    // The Toolbar's block has no TabIndex line and comes first in the file, and Dial1(0) is saved as 0. VB6 SP6, native and p-code alike (#8322).
    [AvaloniaTheory]
    [InlineData("Load Dial1(1)\nDial1(1).TabIndex = Dial1(1).TabIndex", "Toolbar1(0) Dial1(0) Dial1(1)", "102")]
    [InlineData("Load Toolbar1(1)\nLoad Dial1(1)", "Toolbar1(0) Toolbar1(1) Dial1(0) Dial1(1)", "1203")]
    [InlineData("Load Dial1(1)\nLoad Toolbar1(1)", "Toolbar1(0) Toolbar1(1) Dial1(0) Dial1(1)", "1302")]
    public void A_toolbar_with_no_TabIndex_line_comes_after_the_saved_ones(string actions, string controls, string expected)
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Form1.LoadDial
            """, designerLines: ArrayToolbar(0, 0) + "\n" + UserControlKeyTests.Block("P.Dial", "Dial1", 0, extra: "Index = 0"),
            ordinaryForm: true, errorSink: new NullSink(), userControlName: "Dial", form1Events: $"""
                Public Sub LoadDial()
                    {actions}
                    Debug.Print "tabs|" & {string.Join(" & ", controls.Split(' ').Select(control => control + ".TabIndex"))}
                End Sub
                """);
        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain($"tabs|{expected}");
    }

    // Hold a reference across Unload so the binding cannot disappear by garbage collection.
    [AvaloniaFact]
    public async Task Unloading_a_toolbar_releases_its_imagelist_binding()
    {
        using var run = ToolbarArrayWithImages(ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420) + "\n");
        await run.Code("""
            Load Toolbar1(2)
            Dim retained As Object
            Set retained = Toolbar1(2)
            Set retained.ImageList = ImageList1
            Unload Toolbar1(2)
            ImageList1.ListImages.Clear
            Debug.Print ImageList1.ListImages.Count
            """);
        run.Lib.Printed.Should().Equal(new Vb6Value(0));
    }

    private static UserControlKeyTests.Run ToolbarArrayWithImages(string blocks)
    {
        var path = Path.Join(RepoTree.Root(), "corpus", "inbox-controls", "saved", "imagelist", "three", "Form1.frm");
        var source = Vb6TextFile.ReadAllText(path).ReplaceLineEndings("\n");
        var list = source[source.IndexOf("   Begin MSComctlLib.ImageList", StringComparison.Ordinal)
            ..source.IndexOf("\nEnd\n", StringComparison.Ordinal)];
        return new UserControlKeyTests.Run("", blocks: blocks + list + "\n",
            frxBlobs: FrxDeserializer.Read(File.ReadAllBytes(Path.ChangeExtension(path, ".frx")), source));
    }

    // The real pointer release delivers Click and unloads the bar during that event.
    [AvaloniaFact]
    public void A_toolbar_that_unloads_from_its_click_leaves_no_declaring_form_handler()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Load Form1.Toolbar1(2)
            Form1.Toolbar1(2).Visible = True
            DoEvents
            """, designerLines: ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420), ordinaryForm: true,
            errorSink: new NullSink(), form1Events: """
                Private Sub Toolbar1_Click(Index As Integer)
                    Unload Toolbar1(Index)
                    Debug.Print "unloaded|" & Index & "|" & Toolbar1.Count
                End Sub
                """, input: window =>
            {
                var bar = window.GetVisualDescendants().OfType<VBToolbar>().Single(control => VBProps.GetIndex(control) == 2);
                ControlEvents.DeclaringRoot(bar).Should().NotBeNull();
                var point = bar.TranslatePoint(new Point(10, 10), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                bar.GetVisualParent().Should().BeNull();
                ControlEvents.DeclaringRoot(bar).Should().BeNull();
            });
        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("unloaded|2|2");
    }

    [AvaloniaFact]
    public void A_hidden_saved_toolbar_array_element_can_show_again_on_its_edge()
    {
        CheckStack(ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420),
            ".Toolbar1(0).Visible = False\n.Toolbar1(0).Visible = True",
            1, 4005, ("Toolbar1(0)", 0, true), ("Toolbar1(1)", 420, true));
    }

    [AvaloniaFact]
    public void Loading_a_toolbar_array_element_on_an_MDI_form_still_refuses()
    {
        var run = MDIChildRuntimeTests.Run("""
            MDIForm1.Show
            Load MDIForm1.Toolbar1(2)
            """, mdiBlocks: ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420), errorSink: new NullSink());
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("Load of a Toolbar array element is not implemented (#8371).");
    }

    private static string SeparateToolbar(string name, int align, int top, string extra = "") => $"""
           Begin MSComctlLib.Toolbar {name}
              Align = {align}
              Top = {top}
              Width = 6000
              Height = 420
              ButtonHeight = 582
              {extra}
           End
        """;

    private static MDIChildRuntimeTests.Result CheckStack(string blocks, string actions, double scaling, int scaleHeight,
        params (string Name, int Top, bool Visible)[] expected) =>
        CheckStack(blocks, actions, scaling, scaleHeight, expected, "");

    private static MDIChildRuntimeTests.Result CheckStack(string blocks, string actions, double scaling, int scaleHeight,
        (string Name, int Top, bool Visible)[] expected, string formEvents, int clientWidth = 6000, int clientHeight = 4005)
    {
        var reads = string.Join(Environment.NewLine, expected.Select(entry =>
            $"Debug.Print \"bar|{entry.Name}|\" & .{entry.Name}.Top & \"|\" & .{entry.Name}.Visible"));
        var drawn = new List<(string Name, double CanvasTop, double BoundsTop, bool Visible)>();
        var run = MDIChildRuntimeTests.Run($"""
            Form1.Show
            DoEvents
            With Form1
                {actions}
                DoEvents
                {reads}
                Debug.Print "scale|" & .ScaleHeight
            End With
            """, designerLines: blocks, ordinaryForm: true, scaling: scaling, clientWidth: clientWidth,
            clientHeight: clientHeight, errorSink: new NullSink(), form1Events: formEvents,
            onOutput: (window, line) =>
            {
                if (!line.StartsWith("scale|", StringComparison.Ordinal))
                    return;
                window.UpdateLayout();
                foreach (var control in window.GetVisualDescendants().OfType<Control>().Where(c => c is VBToolbar or VBPictureBox))
                {
                    var name = VBProps.GetName(control);
                    if (VBProps.GetIndex(control) is { } index)
                        name += $"({index})";
                    drawn.Add((name ?? "", Canvas.GetTop(control), control.Bounds.Y, control.IsVisible && control.Opacity != 0));
                }
            });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("bar|", StringComparison.Ordinal))
            .Should().Equal(expected.Select(entry => $"bar|{entry.Name}|{entry.Top}|{entry.Visible}"));
        run.Log.Should().Contain($"scale|{scaleHeight}");
        drawn.Select(entry => entry.Name).Should().BeEquivalentTo(expected.Select(entry => entry.Name));
        foreach (var (name, top, visible) in expected)
        {
            var actual = drawn.Single(entry => entry.Name == name);
            actual.Visible.Should().Be(visible, name);
            actual.CanvasTop.Should().BeApproximately(top / 15d, 0.001, name);
            if (visible)
                actual.BoundsTop.Should().BeApproximately(top / 15d, 1 / scaling, name);
        }
        return run;
    }

    // #7310 applies the control-array event convention by inference.
    [AvaloniaFact]
    public void A_toolbar_array_button_click_passes_its_index_before_the_button()
    {
        const string button = """
              BeginProperty Buttons
                 NumButtons = 1
                 BeginProperty Button1
                    Key = "pick"
                 EndProperty
              EndProperty
            """;
        var run = MDIChildRuntimeTests.Run("Form1.Show\r\nDoEvents",
            designerLines: ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420, extra: button),
            ordinaryForm: true, scaling: 1.5, errorSink: new NullSink(), form1Events: """
                Private Sub Toolbar1_ButtonClick(Index As Integer, ByVal Button As MSComctlLib.Button)
                    Debug.Print "clicked|" & Index & "|" & Button.Key & "|" & (Button Is Toolbar1(Index).Buttons(1))
                End Sub
                """,
            input: window =>
            {
                var bar = window.GetVisualDescendants().OfType<VBToolbar>().Single(control => VBProps.GetIndex(control) == 1);
                var visual = bar.GetVisualDescendants().OfType<Button>().Single();
                var centre = new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2);
                var point = visual.TranslatePoint(centre, window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainSingle(line => line == "clicked|1|pick|True");
    }

    // #7356 measured wrapping changes the bar's height. #7310 applies that height to the following element.
    [AvaloniaFact]
    public void An_ordinary_toolbar_array_reflows_when_its_first_bar_wraps()
    {
        const string buttons = """
              BeginProperty Buttons
                 NumButtons = 3
                 BeginProperty Button1
                    Style = 4
                    Object.Width = 1500
                 EndProperty
                 BeginProperty Button2
                    Style = 4
                    Object.Width = 1500
                 EndProperty
                 BeginProperty Button3
                    Style = 4
                    Object.Width = 1500
                 EndProperty
              EndProperty
            """;
        const string read = """
            Debug.Print "stack|" & (.Toolbar1(1).Top = .Toolbar1(0).Height)
            """;
        var run = MDIChildRuntimeTests.Run($$"""
            Form1.Show
            With Form1
                Dim before As Single
                before = .Toolbar1(0).Height
                {{read}}
                .Width = .Width - 1500
                Debug.Print "wrapped|" & (.Toolbar1(0).Height > before)
                {{read}}
            End With
            """, designerLines: ArrayToolbar(0, 0, extra: buttons) + "\n" + ArrayToolbar(1, 420), ordinaryForm: true,
            clientWidth: 4560, clientHeight: 3015, errorSink: new NullSink());

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("stack|", StringComparison.Ordinal) || line.StartsWith("wrapped|", StringComparison.Ordinal))
            .Should().Equal("stack|True", "wrapped|True", "stack|True");
    }

    [AvaloniaTheory]
    [InlineData("Begin MSComctlLib.Toolbar Toolbar2\r\n   Align = 1\r\n   Top = 840\r\nEnd", "Toolbar array sharing an edge with another aligned control")]
    [InlineData("Begin MSComctlLib.StatusBar StatusBar1\r\n   Align = 1\r\n   Top = 840\r\nEnd", "Toolbar array sharing an edge with another aligned control")]
    [InlineData("Begin VB.PictureBox Picture1\r\n   Align = 2\r\nEnd", "Toolbar array with an aligned PictureBox")]
    [InlineData("Begin VB.PictureBox Picture1\r\n   Align = 1\r\nEnd\r\nBegin VB.PictureBox Picture2\r\n   Align = 1\r\nEnd", "Toolbar array with an aligned PictureBox")]
    [InlineData("Begin MSComctlLib.Toolbar Toolbar1\r\n   Align = 1\r\n   Index = 2\r\n   Top = 420\r\nEnd", "Toolbar array elements with the same saved position")]
    public void Ordinary_toolbar_array_layout_refusals_name_the_shape_before_Initialize(string block, string reason)
    {
        var run = MDIChildRuntimeTests.Run("Form1.Show", designerLines: ArrayToolbar(0, 0) + "\n" + ArrayToolbar(1, 420)
            + "\n" + block, ordinaryForm: true, errorSink: new NullSink());

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain(reason);
        run.Log.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task A_toolbar_array_element_with_other_alignment_still_refuses_to_load(int align)
    {
        var act = () => Run("Debug.Print Toolbar1(0).Height",
            Form.Replace("Height = 660", $"Index = 0\n      Align = {align}\n      Height = 660", StringComparison.Ordinal));
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage("*cannot create Toolbar1 (MSComctlLib.Toolbar)*");
    }

    [AvaloniaFact]
    public async Task A_toolbar_array_element_holding_a_control_still_refuses_to_load()
    {
        var act = () => Run("Debug.Print Toolbar1(0).Height",
            Form.Replace("Height = 660", """
                Index = 0
                      Align = 1
                      Height = 660
                      Begin VB.ComboBox Combo1
                      End
                """, StringComparison.Ordinal));
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage("*cannot create Combo1, inside Toolbar1*");
    }

    private static async Task<string[]> Run(string code, string? form = null)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(form ?? Form);
        var printed = await ContainerRuntimeHarness.Run(ctx, env, "On Error Resume Next\n" + code + "\n");
        return printed.Select(v => Convert.ToString(v.Value, CultureInfo.InvariantCulture) ?? "").ToArray();
    }

    private static string EmptyToolbar(int height, int? buttonHeight, int style, int align = 1, int top = 0) => $"""
           Begin MSComctlLib.Toolbar Toolbar1
              Align = {align}
              Top = {top}
              Width = 4560
              Height = {height}
              {(buttonHeight is { } saved ? $"ButtonHeight = {saved}" : "")}
              Style = {style}
           End
        """;

    private static MDIChildRuntimeTests.Result RunEmptyToolbar(string blocks, string code, List<double> drawn)
    {
        return MDIChildRuntimeTests.Run(code, designerLines: blocks, ordinaryForm: true, clientHeight: 3015,
            onOutput: (window, line) =>
            {
                if (!line.StartsWith("bar|", StringComparison.Ordinal)) return;
                window.UpdateLayout();
                drawn.Add(window.GetVisualDescendants().OfType<VBToolbar>().Single().Bounds.Height);
            });
    }

    // #7233, oracle PR #7241 (rg): each change leaves the ordinary form's ScaleHeight alone.
    [AvaloniaTheory]
    [InlineData(1, 570, 420, 360)]
    [InlineData(0, 420, 360, 420)]
    public void Empty_toolbar_follows_style_without_resizing_the_ordinary_form(int style, int loaded, int first, int second)
    {
        var drawn = new List<double>();
        var run = RunEmptyToolbar(EmptyToolbar(420, 582, style), $"""
            Form1.Show
            DoEvents
            With Form1
                Debug.Print "bar|" & .Toolbar1.Height & "|" & .ScaleHeight
                .Toolbar1.Style = {1 - style}
                DoEvents
                Debug.Print "bar|" & .Toolbar1.Height & "|" & .ScaleHeight
                .Toolbar1.Style = {style}
                DoEvents
                Debug.Print "bar|" & .Toolbar1.Height & "|" & .ScaleHeight
            End With
            """, drawn);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("bar|", StringComparison.Ordinal))
            .Should().Equal($"bar|{loaded}|3015", $"bar|{first}|3015", $"bar|{second}|3015");
        run.Log.Count(line => line == "Form1 Resize").Should().Be(1);
        drawn.Should().Equal(loaded / 15d, first / 15d, second / 15d);
    }

    // #7233, oracle PR #7267 (sa1 to sa3). The ordinary Style 0 row is inferred from qm on an MDI form (#7197).
    [AvaloniaTheory]
    [InlineData(420, 582, 1, 570)]
    [InlineData(420, 1005, 1, 600)]
    [InlineData(900, 582, 1, 570)]
    [InlineData(420, 1005, 0, 660)]
    public void Empty_toolbar_reads_and_draws_its_load_height(int height, int buttonHeight, int style, int expected)
    {
        var drawn = new List<double>();
        var run = RunEmptyToolbar(EmptyToolbar(height, buttonHeight, style), """
            Form1.Show
            DoEvents
            Debug.Print "bar|" & Form1.Toolbar1.Height
            """, drawn);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain($"bar|{expected}");
        drawn.Should().Equal(expected / 15d);
    }

    // #7268, oracle PR #7682 (sa4 to sa7), docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
    [AvaloniaTheory]
    [InlineData(688, 420, "390.0478", false)]
    [InlineData(847, 510, "480.1895", false)]
    [InlineData(1270, 750, "720.0006", false)]
    [InlineData(582, 570, "329.9533", true)]
    public void Empty_flat_toolbar_reads_its_measured_size_in_Load_and_after_Show(
        int savedButtonHeight, int height, string buttonHeight, bool bottom)
    {
        var readTop = bottom ? """ & "|" & .Top""" : "";
        var reads = $"""
            Debug.Print TypeName(.Height) & "|" & .Height & "|" & TypeName(.ButtonHeight) & "|" & .ButtonHeight{readTop}
            """;
        var drawn = new List<double>();
        var run = MDIChildRuntimeTests.Run($"""
            Form1.Show
            DoEvents
            With Form1.Toolbar1
                {reads}
            End With
            """, designerLines: EmptyToolbar(420, savedButtonHeight, 1, bottom ? 2 : 1, bottom ? 2595 : 0),
            ordinaryForm: true, clientHeight: 3015, clientWidth: 4560, form1Load: $"""
                With Toolbar1
                    {reads}
                End With
                """, onOutput: (window, line) =>
            {
                if (!window.IsVisible || !line.StartsWith("Single|", StringComparison.Ordinal)) return;
                window.UpdateLayout();
                drawn.Add(window.GetVisualDescendants().OfType<VBToolbar>().Single().Bounds.Height);
            });

        run.Errors.Should().BeEmpty();
        var size = $"Single|{height}|Single|{buttonHeight}" + (bottom ? "|2445" : "");
        run.Log.Where(line => line.Contains('|')).Should().Equal(size, size);
        drawn.Should().Equal(height / 15d);
    }

    // #7268: sa4 to sa6 measured one empty bar on a form in twips, with no Style assignment. Everything else keeps refusing.
    [AvaloniaTheory]
    [InlineData("pixels", "Height")]
    [InlineData("pixels", "ButtonHeight")]
    [InlineData("style", "Height")]
    [InlineData("style", "ButtonHeight")]
    [InlineData("array", "Height")]
    [InlineData("array", "ButtonHeight")]
    [InlineData("shared", "Height")]
    [InlineData("shared", "ButtonHeight")]
    [InlineData("second bar", "Height")]
    [InlineData("second bar", "ButtonHeight")]
    [InlineData("held", "Height")]
    [InlineData("held", "ButtonHeight")]
    public void Empty_flat_toolbar_refuses_its_size_outside_the_measured_shape(string shape, string member)
    {
        var bar = EmptyToolbar(420, 688, 1);
        var blocks = shape switch
        {
            "array" => bar.Replace("Align = 1", "Align = 1\nIndex = 0", StringComparison.Ordinal),
            "shared" => bar + "\n" + """
                Begin VB.PictureBox Picture1
                   Align = 1
                   Top = 420
                   Width = 4560
                   Height = 600
                End
                """,
            // A Toolbar saved with no Align line is on the top edge.
            "second bar" => bar + "\n" + bar.Replace("Toolbar1", "Toolbar2", StringComparison.Ordinal)
                .Replace("Align = 1", "", StringComparison.Ordinal),
            "held" => bar.Replace("Style = 1", """
                Style = 1
                Begin VB.CommandButton Command1
                   Height = 300
                   Width = 600
                End
                """, StringComparison.Ordinal),
            _ => bar,
        };
        var run = MDIChildRuntimeTests.Run($"""
            Form1.Show
            DoEvents
            {(shape == "pixels" ? "Form1.ScaleMode = 3" : shape == "style" ? "Form1.Toolbar1.Style = 0" : "")}
            Debug.Print "before read"
            Debug.Print Form1.Toolbar1{(shape == "array" ? "(0)" : "")}.{member}
            """, designerLines: blocks, ordinaryForm: true, clientHeight: 3015, clientWidth: 4560);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Contain(member).And.Contain("#7824");
        run.Log[^1].Should().Be("before read");
    }

    [AvaloniaFact]
    public void Empty_flat_bottom_toolbar_stays_on_the_client_edge_when_its_style_changes()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Debug.Print "bar|" & Form1.Toolbar1.Top & "|" & Form1.Toolbar1.Height
            """, designerLines: EmptyToolbar(420, 582, 1, align: 2, top: 2595),
            ordinaryForm: true, clientHeight: 3015, clientWidth: 4560, form1Load: "Toolbar1.Style = 0");

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("bar|2595|420");
    }

    [AvaloniaFact]
    public void A_bottom_toolbar_given_buttons_keeps_the_top_it_is_assigned()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Form1.Toolbar1.Style = 0
            Form1.Toolbar1.Buttons.Add
            Form1.Toolbar1.Top = 300
            Form1.Toolbar1.Buttons(1).Caption = "Alpha"
            DoEvents
            Debug.Print "top|" & Form1.Toolbar1.Top
            """, designerLines: EmptyToolbar(420, 582, 1, align: 2, top: 2595),
            ordinaryForm: true, clientHeight: 3015, clientWidth: 4560);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("top|300");
    }

    // Check the placement of #7268's sa7 in the headless host at fractional render scaling.
    [AvaloniaFact]
    public void Empty_flat_bottom_toolbar_meets_the_client_edge_at_fractional_render_scaling()
    {
        const double scaling = 1.5;
        double? gap = null;
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Debug.Print "shown"
            """, designerLines: EmptyToolbar(420, 582, 1, align: 2, top: 2595),
            ordinaryForm: true, clientHeight: 3015, clientWidth: 4560, scaling: scaling, onOutput: (window, line) =>
            {
                if (line != "shown") return;
                window.UpdateLayout();
                var toolbar = window.GetVisualDescendants().OfType<VBToolbar>().Single();
                var canvas = (Canvas)toolbar.Parent!;
                gap = canvas.Bounds.Height - toolbar.Bounds.Bottom;
            });

        run.Errors.Should().BeEmpty();
        gap.Should().NotBeNull();
        Math.Round(gap!.Value * scaling, 6).Should().BeInRange(-1, 1);
    }

    // #7233: recomputing on an assignment of the current Style is inferred.
    [AvaloniaFact]
    public void Assigning_the_current_style_recomputes_an_empty_toolbars_height()
    {
        var drawn = new List<double>();
        var run = RunEmptyToolbar(EmptyToolbar(900, 582, 0), """
            Form1.Show
            DoEvents
            Form1.Toolbar1.Style = 0
            DoEvents
            Debug.Print "bar|" & Form1.Toolbar1.Height
            """, drawn);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("bar|420");
        drawn.Should().Equal(28d);
    }

    // #7233, oracle PR #7267 (sa1 and sa2): the exact Single readbacks from empty bars.
    [AvaloniaTheory]
    [InlineData(582, "329.9533")]
    [InlineData(1005, "569.7643")]
    public async Task Empty_toolbar_reads_its_measured_saved_button_height(int buttonHeight, string expected)
    {
        (await Run("Debug.Print TypeName(Toolbar1.ButtonHeight), Toolbar1.ButtonHeight",
            Form.Replace("Height = 660", $"Height = 420\nStyle = 1\nButtonHeight = {buttonHeight}", StringComparison.Ordinal)))
            .Should().Equal("Single", expected);
    }

    // #7233 leaves other saved ButtonHeight reads to #7824, even in Style 0.
    [AvaloniaFact]
    public async Task Empty_toolbar_refuses_an_unmeasured_saved_button_height()
    {
        var act = () => Run("Debug.Print Toolbar1.ButtonHeight", Form.Replace("Height = 660",
            "Height = 420\nButtonHeight = 700", StringComparison.Ordinal));
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage("*ButtonHeight*#7824*");
    }

    // #7233 and #7268: the ordinary bar draws at the inferred height while the VB Height read remains refused.
    [AvaloniaTheory]
    [InlineData(700, 28)]
    [InlineData(1200, 47)]
    [InlineData(null, 40)]
    public void Empty_flat_toolbar_with_unmeasured_height_refuses_at_the_read(int? buttonHeight, int expectedPixels)
    {
        var drawn = new List<double>();
        var run = RunEmptyToolbar(EmptyToolbar(900, buttonHeight, 1), """
            Form1.Show
            DoEvents
            Debug.Print "bar|before read"
            Debug.Print Form1.Toolbar1.Height
            Debug.Print "after read"
            """, drawn);

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Contain("Height").And.Contain("#7824");
        run.Log[^1].Should().Be("bar|before read");
        drawn.Should().Equal(expectedPixels);
    }

    [AvaloniaFact]
    public async Task Designed_buttons_and_menus_load_into_the_runtime()
    {
        var configured = Form.Replace("Height = 660", """
            Height = 660
            ToolTips = 0
            Style = 1
            ButtonWidth = 1005
            ButtonHeight = 1005
            BeginProperty Buttons
               NumButtons = 2
               BeginProperty Button1
                  Caption = "Menu"
                  Key = "drop"
                  Description = "Makes one"
                  Object.ToolTipText = "New file"
                  Object.Tag = "t1"
                  ImageIndex = 3
                  Style = 5
                  BeginProperty ButtonMenus
                     NumButtonMenus = 1
                     BeginProperty ButtonMenu1
                        Enabled = 0
                        Object.Visible = 0
                        Key = "m2"
                        Object.Tag = "mt"
                        Text = "Second"
                     EndProperty
                  EndProperty
               EndProperty
               BeginProperty Button2
                  Key = "ph"
                  Style = 4
                  Object.Width = 1500
               EndProperty
            EndProperty
            """, StringComparison.Ordinal);
        (await Run("""
            Dim b As Object, m As Object
            Set b = Toolbar1.Buttons("drop")
            Set m = b.ButtonMenus(1)
            Debug.Print Toolbar1.Buttons.Count, Toolbar1.ShowTips, Toolbar1.Style
            Debug.Print b.Caption, b.Description, b.ToolTipText, b.Tag, b.Image, TypeName(b.Image), b.Style
            Debug.Print m.Text, m.Key, m.Tag, m.Enabled, m.Visible, m.Parent.Key
            Debug.Print Toolbar1.Buttons("ph").Width
            b.Image = 0
            Debug.Print b.Image
            """, configured)).Should().Equal("2", "False", "1", "Menu", "Makes one", "New file", "t1", "3", "Integer", "5",
                "Second", "m2", "mt", "False", "False", "drop", "1500", "0");
    }

    [AvaloniaFact]
    public async Task Vb6s_saved_toolbar_buttons_are_executable()
    {
        var directory = RepoTree.Root();
        var source = System.IO.File.ReadAllText(System.IO.Path.Join(directory,
            "corpus", "inbox-controls", "saved", "toolbar", "Form1.frm"));
        var definition = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new NullSink())!;
        // Exercise the button bag alone; ToolbarImageListTests covers the full saved form binding.
        var block = definition.UnknownChildSubtreeTexts.Single(t => t.Contains("Toolbar Toolbar1", StringComparison.Ordinal))
            .ReplaceLineEndings("\n")
            .Replace("      ImageList       =   \"ImageList1\"\n", "", StringComparison.Ordinal);
        var form = "VERSION 5.00\r\nBegin VB.Form Form1\r\n" + block + "\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        (await Run("""
            Debug.Print Toolbar1.Buttons.Count, Toolbar1.Buttons("new").Caption
            Debug.Print Toolbar1.Buttons("bold").Value, Toolbar1.Buttons("right").Value
            Debug.Print Toolbar1.Buttons("ph").Width, Toolbar1.Buttons("drop").ButtonMenus.Count
            Debug.Print Toolbar1.Buttons(8).MixedState, Toolbar1.Buttons(8).Enabled, Toolbar1.Buttons(9).Visible
            """, form)).Should().Equal("9", "New", "1", "1", "1500", "2", "True", "False", "False");
    }

    [AvaloniaFact]
    public async Task Designed_scalar_properties_use_the_measured_file_names()
    {
        var form = Form.Replace("Height = 660", """
            Height = 660
            Align = 2
            ToolTips = 0
            AllowCustomize = 0
            Wrappable = 0
            Appearance = 1
            HelpContextID = 7
            Style = 1
            TextAlignment = 1
            _Version = 393216
            BorderStyle = 1
            """, StringComparison.Ordinal);
        (await Run("""
            Debug.Print Toolbar1.ShowTips, Toolbar1.AllowCustomize, Toolbar1.Wrappable, Toolbar1.Appearance
            Debug.Print Toolbar1.HelpContextID, Toolbar1.Style, Toolbar1.TextAlignment, Toolbar1.BorderStyle, Toolbar1.Align
            """, form)).Should().Equal("False", "False", "False", "1", "7", "1", "1", "1", "2");
    }

    [AvaloniaFact]
    public async Task The_unread_ShowTips_file_name_is_ignored()
    {
        (await Run("Debug.Print Toolbar1.ShowTips", Form.Replace("Height = 660", "Height = 660\nShowTips = 0", StringComparison.Ordinal)))
            .Should().Equal("True");
    }

    [AvaloniaFact]
    public async Task The_empty_bars_defaults_and_types_are_measured()
    {
        (await Run("""
            Debug.Print TypeName(Toolbar1), Toolbar1.Appearance, Toolbar1.BorderStyle, Toolbar1.Style, Toolbar1.TextAlignment
            Debug.Print TypeName(Toolbar1.Style), Toolbar1.AllowCustomize, Toolbar1.Enabled, Toolbar1.ShowTips, Toolbar1.Wrappable
            Debug.Print Toolbar1.HelpContextID, Toolbar1.MousePointer, Toolbar1.OLEDropMode, Toolbar1.HelpFile
            Debug.Print Toolbar1.Align, TypeName(Toolbar1.Align), Toolbar1.Height
            Debug.Print TypeName(Toolbar1.ButtonWidth), TypeName(Toolbar1.ButtonHeight)
            """)).Should().Equal("Toolbar", "1", "0", "0", "0", "Long", "True", "True", "True", "True",
                "0", "0", "0", "", "1", "Integer", "660", "Single", "Single");
    }

    [AvaloniaTheory]
    [InlineData("Style", "1", "0", "1")]
    [InlineData("Style", "2", "380", "0")]
    [InlineData("TextAlignment", "1", "0", "1")]
    [InlineData("TextAlignment", "2", "380", "0")]
    [InlineData("Wrappable", "False", "0", "False")]
    [InlineData("BorderStyle", "1", "0", "1")]
    public async Task Measured_assignments_preserve_the_value_on_error(string property, string value, string error, string expected)
    {
        (await Run($"Toolbar1.{property} = {value}\nDebug.Print Err.Number, Toolbar1.{property}"))
            .Should().Equal(error, expected);
    }

    [AvaloniaTheory]
    [InlineData("ButtonWidth", "1000")]
    [InlineData("ButtonWidth", "10")]
    [InlineData("ButtonWidth", "0")]
    [InlineData("ButtonWidth", "-5")]
    [InlineData("ButtonHeight", "800")]
    [InlineData("Height", "2000")]
    public async Task Size_assignments_raise_nothing_and_change_nothing(string property, string value)
    {
        (await Run($"Dim before\nbefore = Toolbar1.{property}\nToolbar1.{property} = {value}\nDebug.Print Err.Number, Toolbar1.{property} = before"))
            .Should().Equal("0", "True");
    }

    [AvaloniaFact]
    public async Task Right_aligned_text_preserves_fresh_button_height()
    {
        (await Run("Toolbar1.TextAlignment = 1\nDebug.Print Abs(Toolbar1.ButtonHeight - 569.7643) < 0.001"))
            .Should().Equal("True");
    }

    [AvaloniaFact]
    public async Task Empty_button_dimensions_are_the_measured_singles()
    {
        (await Run("Debug.Print Abs(Toolbar1.ButtonWidth - 345.2604) < 0.001, Abs(Toolbar1.ButtonHeight - 569.7643) < 0.001"))
            .Should().Equal("True", "True");
    }

    [AvaloniaTheory]
    [InlineData("Font")]
    [InlineData("TabStop")]
    public async Task Missing_members_raise_the_measured_late_bound_error(string member)
    {
        (await Run($"Dim bar As Object\nSet bar = Toolbar1\nDebug.Print bar.{member}\nDebug.Print Err.Number"))
            .Should().Equal("438");
    }

    [AvaloniaTheory]
    [InlineData("Controls")]
    [InlineData("MouseIcon")]
    [InlineData("hWnd")]
    public async Task Pending_members_refuse_instead_of_returning_a_guessed_value(string member)
    {
        var act = () => Run($"Debug.Print Toolbar1.{member}");
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage($"The Toolbar's {member} is not implemented (#1088)");
    }

    [AvaloniaTheory]
    [InlineData("Toolbar1.Customize")]
    [InlineData("Toolbar1.Align = 0")]
    public async Task Pending_assignments_indexing_and_methods_refuse(string code)
    {
        var act = () => Run(code);
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage("*Toolbar*not implemented*");
    }

    [AvaloniaFact]
    public async Task An_incomplete_button_bag_does_not_silently_run_as_an_empty_one()
    {
        (await Run("Debug.Print TypeName(Toolbar1)")).Should().Equal("Toolbar");
        var configured = Form.Replace("Height = 660", "Height = 660\n              BeginProperty Buttons\n                 NumButtons = 1\n              EndProperty", StringComparison.Ordinal);
        var definition = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            configured, new NullSink())!;
        var block = definition.UnknownChildSubtreeTexts.Single();
        new FormSerializer().Serialize(definition, "Form1.frm").Item1.ReplaceLineEndings()
            .Should().Contain(block.ReplaceLineEndings());
        var act = () => Run("", configured);
        await act.Should().ThrowAsync<NotImplementedException>()
            .WithMessage("*Toolbar*not implemented*1088*");
    }

    [AvaloniaTheory]
    [InlineData("MousePointer = 99")]
    [InlineData("MousePointer = \"2\"")]
    [InlineData("OLEDropMode = 1")]
    public async Task Unmeasured_property_values_and_conversions_are_refused(string assignment)
    {
        var act = () => Run($"Toolbar1.{assignment}");
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage("*Toolbar property conversions*");
    }

    // Measured in #8913.
    [AvaloniaTheory]
    [InlineData("Style = \"1\"", "Style", "0", "1")]
    [InlineData("Style = 2", "Style", "380", "0")]
    [InlineData("Enabled = 0", "Enabled", "0", "False")]
    [InlineData("Wrappable = Null", "Wrappable", "94", "True")]
    [InlineData("AllowCustomize = \"text\"", "AllowCustomize", "13", "True")]
    [InlineData("HelpFile = 42", "HelpFile", "0", "42")]
    [InlineData("HelpContextID = 2.5", "HelpContextID", "0", "2")]
    [InlineData("HelpContextID = 1E+20", "HelpContextID", "6", "0")]
    [InlineData("Appearance = 0", "Appearance", "0", "0")]
    [InlineData("BorderStyle = 2", "BorderStyle", "380", "0")]
    [InlineData("BorderStyle = Nothing", "BorderStyle", "91", "0")]
    [InlineData("MousePointer = 42", "MousePointer", "380", "0")]
    [InlineData("OLEDropMode = -1", "OLEDropMode", "380", "0")]
    [InlineData("ShowTips = False", "ShowTips", "383", "True")]
    [InlineData("ButtonWidth = \"text\"", "Style", "13", "0")]
    public async Task A_property_converts_its_value_as_measured(string assignment, string read, string error, string value) =>
        (await Run($"On Error Resume Next\nToolbar1.{assignment}\nDebug.Print Err.Number, Toolbar1.{read}")).Should().Equal(error, value);

    [AvaloniaFact]
    public async Task The_registration_retains_its_library_identity()
    {
        (await Run("Debug.Print TypeOf Toolbar1 Is MSComctlLib.Toolbar, TypeOf Toolbar1 Is Control, TypeOf Toolbar1 Is Object"))
            .Should().Equal("True", "True", "True");
    }

    [AvaloniaFact]
    public async Task Button_and_menu_defaults_and_default_members_are_measured()
    {
        (await Run("""
            Dim b As Object, m As Object, v
            Debug.Print TypeName(Toolbar1.Buttons), TypeName(Toolbar1.Buttons.Count), Toolbar1.Buttons.Count
            Set b = Toolbar1.Buttons.Add(, "a", "Alpha")
            Debug.Print TypeName(b), b.Index, TypeName(b.Index), b.Caption, b.Key
            Debug.Print b.Tag, b.ToolTipText, b.Description, b.Enabled, b.Visible, b.MixedState
            Debug.Print b.Style, TypeName(b.Style), b.Value, TypeName(b.Value), b.Image, TypeName(b.Image)
            v = b
            Debug.Print v, TypeName(b.ButtonMenus), b.ButtonMenus.Count, Toolbar1.Height
            Set m = b.ButtonMenus.Add(, "m1", "Menu one")
            Debug.Print TypeName(m), m.Index, m.Key, m.Text, m.Enabled, m.Visible, m.Tag
            v = m
            Debug.Print v, m.Parent Is b
            """)).Should().Equal("IButtons", "Integer", "0", "IButton", "1", "Integer", "Alpha", "a",
                "", "", "", "True", "True", "False", "0", "Long", "0", "Long", "0", "Integer",
                "Alpha", "IButtonMenus", "0", "660", "IButtonMenu", "1", "m1", "Menu one", "True", "True", "", "Menu one", "True");
    }

    [AvaloniaFact]
    public async Task Collections_insert_lookup_remove_clear_and_round_numeric_indexes()
    {
        (await Run("""
            Dim c As Object, b As Object
            Set c = Toolbar1.Buttons
            Set b = c.Add(, "a", "Alpha")
            Set b = c.Add(1, "b", "Beta")
            Set b = c.Add
            Debug.Print c.Count, c(1).Caption, c("a").Index, c(1.5).Caption, c(2.5).Caption, b.Caption
            c.Remove "a"
            Debug.Print c.Count, b.Index
            c.Clear
            Debug.Print c.Count, Toolbar1.Height
            """)).Should().Equal("3", "Beta", "2", "Alpha", "Alpha", "", "2", "2", "0", "660");
    }

    [AvaloniaTheory]
    [InlineData("c.Add , \"a\"", "35602")]
    [InlineData("c.Add , \"5\"", "35603")]
    [InlineData("c.Add 0", "35600")]
    [InlineData("c.Add 99", "35600")]
    [InlineData("Debug.Print c(0)", "35600")]
    [InlineData("Debug.Print c(99)", "35600")]
    [InlineData("Debug.Print c(\"missing\")", "35601")]
    [InlineData("Debug.Print c(\"5\")", "35601")]
    [InlineData("Debug.Print c(\"\")", "35603")]
    [InlineData("c.Count = 8", "383")]
    public async Task Both_collections_raise_the_measured_errors(string operation, string error)
    {
        foreach (var collection in new[] { "Toolbar1.Buttons", "b.ButtonMenus" })
            (await Run($"Dim b As Object, c As Object, x As Object\nSet b = Toolbar1.Buttons.Add(, \"button\")\nSet c = {collection}\nSet x = c.Add(, \"a\")\n{operation}\nDebug.Print Err.Number"))
                .Should().Equal(error);
    }

    [AvaloniaTheory]
    [InlineData("Index = 2", "383")]
    [InlineData("Left = 2", "383")]
    [InlineData("Top = 2", "383")]
    [InlineData("Height = 2", "383")]
    [InlineData("Width = 2", "383")]
    [InlineData("Style = 6", "380")]
    [InlineData("Value = 2", "380")]
    [InlineData("Image = 1", "35613")]
    public async Task Button_assignments_raise_measured_errors(string assignment, string error)
    {
        (await Run($"Dim b As Object\nSet b = Toolbar1.Buttons.Add\nb.{assignment}\nDebug.Print Err.Number"))
            .Should().Equal(error);
    }

    [AvaloniaFact]
    public async Task Button_properties_can_be_changed_without_drawing()
    {
        (await Run("""
            Dim b As Object, m As Object
            Set b = Toolbar1.Buttons.Add
            b.Caption = 42
            b.Key = "key"
            b.Tag = "tag"
            b.Description = "description"
            b.ToolTipText = "tip"
            b.MixedState = True
            b.Enabled = False
            b.Visible = False
            b.Style = 4
            b.Width = 1500
            Debug.Print b.Caption, TypeName(b.Caption), b.Key, b.Tag, b.Description, b.ToolTipText
            Debug.Print b.MixedState, b.Enabled, b.Visible, b.Width, b.Height
            b.Visible = True
            Debug.Print b.Width
            Set m = b.ButtonMenus.Add
            m.Text = "text"
            m.Key = ""
            m.Tag = "mt"
            m.Enabled = False
            m.Visible = False
            Debug.Print m.Text, m.Key, m.Tag, m.Enabled, m.Visible
            """)).Should().Equal("42", "String", "key", "tag", "description", "tip", "True", "False", "False", "0", "0", "1500",
                "text", "", "mt", "False", "False");
    }

    [AvaloniaFact]
    public async Task Group_value_assignment_clears_the_previous_button_and_allows_none()
    {
        (await Run("""
            Dim a As Object, b As Object
            Set a = Toolbar1.Buttons.Add(, "a", , 2)
            Set b = Toolbar1.Buttons.Add(, "b", , 2)
            a.Value = 1
            b.Value = 1
            Debug.Print a.Value, b.Value
            b.Value = 0
            Debug.Print a.Value, b.Value
            """)).Should().Equal("0", "1", "0", "0");
    }

    [AvaloniaFact]
    public async Task Default_member_writes_and_object_assignment_errors_are_measured()
    {
        (await Run("""
            Dim b As Object, c As Object, m As Object
            Set b = Toolbar1.Buttons.Add(, "a", "Alpha")
            Toolbar1.Buttons(1) = "first"
            Debug.Print b.Caption
            Set c = Toolbar1.Buttons
            c(1) = "second"
            Debug.Print b.Caption
            b = "third"
            Debug.Print b.Caption
            Set m = b.ButtonMenus.Add
            b.ButtonMenus(1) = "menu"
            Debug.Print m.Text
            Set b.Tag = Toolbar1
            Debug.Print Err.Number
            Err.Clear
            Set Toolbar1.Buttons = Nothing
            Debug.Print Err.Number
            """)).Should().Equal("first", "second", "third", "menu", "35700", "383");
    }

    [AvaloniaTheory]
    [InlineData("Set b = Toolbar1.Buttons.Add(, , , 6)", "380")]
    [InlineData("Set b = Toolbar1.Buttons.Add(, , , , 1)", "35613")]
    public async Task Add_rejects_invalid_styles_and_images_without_an_image_list(string operation, string error)
    {
        (await Run($"Dim b As Object\n{operation}\nDebug.Print Err.Number, Toolbar1.Buttons.Count"))
            .Should().Equal(error, "0");
    }

    [AvaloniaFact]
    public async Task A_number_is_a_Boolean_as_in_a_variable()
    {
        // Measured in #8913.
        (await Run("Dim b As Object\nSet b = Toolbar1.Buttons.Add\nb.Enabled = 0\nDebug.Print b.Enabled\nb.Enabled = \"5\"\nDebug.Print b.Enabled"))
            .Should().Equal("False", "True");
    }

    [AvaloniaFact]
    public async Task Menu_collection_insert_remove_and_clear_keep_indexes_current()
    {
        (await Run("""
            Dim b As Object, c As Object, a As Object, m As Object
            Set b = Toolbar1.Buttons.Add
            Set c = b.ButtonMenus
            Set a = c.Add(, "a", "Alpha")
            Set m = c.Add(1, "m", "Menu")
            Debug.Print c.Count, a.Index, c("m").Text
            c.Remove 1
            Debug.Print c.Count, a.Index
            c.Clear
            Debug.Print c.Count
            """)).Should().Equal("2", "2", "Menu", "1", "1", "0");
    }

    [AvaloniaFact]
    public async Task Invalid_button_values_and_duplicate_keys_leave_properties_unchanged()
    {
        (await Run("""
            Dim a As Object, b As Object
            Set a = Toolbar1.Buttons.Add(, "a", , 1)
            Set b = Toolbar1.Buttons.Add(, "b")
            a.Value = 1
            a.Value = 2
            Debug.Print Err.Number, a.Value
            Err.Clear
            a.Style = 6
            Debug.Print Err.Number, a.Style
            Err.Clear
            a.Key = "b"
            Debug.Print Err.Number, a.Key
            """)).Should().Equal("380", "1", "380", "1", "35602", "a");
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task Every_measured_style_can_be_added_and_assigned(int style)
    {
        (await Run($"Dim b As Object\nSet b = Toolbar1.Buttons.Add(, , , {style})\nDebug.Print b.Style\nb.Style = 0\nb.Style = {style}\nDebug.Print Err.Number, b.Style"))
            .Should().Equal(style.ToString(CultureInfo.InvariantCulture), "0", style.ToString(CultureInfo.InvariantCulture));
    }

    [AvaloniaTheory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(3, 120.189)]
    [InlineData(4, 0)]
    [InlineData(5, 225.0709)]
    public async Task Measured_button_styles_have_their_measured_geometry(int style, double width)
    {
        // #7345 pb2: differences of two caption-sized reads can vary by one HIMETRIC with the host font.
        var tolerance = style == 5 ? "0.57" : "0.001";
        (await Run($"""
            Dim a As Object, b As Object
            Set a = Toolbar1.Buttons.Add(, "a", "Alpha")
            Set b = Toolbar1.Buttons.Add(, "b", "Alpha", {style})
            Debug.Print Abs(a.Left) < 0.001, Abs(a.Top - 30.04725) < 0.001
            Debug.Print Abs(b.Left - a.Width) < 0.001, Abs(b.Width - {(style is 3 or 4 ? "0" : "a.Width")} - {width.ToString(CultureInfo.InvariantCulture)}) < {tolerance}
            Debug.Print Abs(a.Height - 569.7638) < 0.001, TypeName(b.Width), TypeName(b.Left)
            Debug.Print Abs(Toolbar1.ButtonWidth - a.Width) < 0.001, Abs(Toolbar1.ButtonHeight - 569.7638) < 0.001, Toolbar1.Height
            """)).Should().Equal("True", "True", "True", "True", "True", "Single", "Single", "True", "True", "660");
    }

    [AvaloniaFact]
    public async Task Placeholder_resize_visibility_and_collection_edits_reposition_following_buttons()
    {
        // #7345 pb1 and pb2: the combined position, before subtracting the preceding width, is rounded to HIMETRIC.
        (await Run("""
            Dim a As Object, p As Object, b As Object
            Set a = Toolbar1.Buttons.Add(, "a", "Alpha")
            Set p = Toolbar1.Buttons.Add(, "p", , 4)
            Set b = Toolbar1.Buttons.Add(, "b", "Alpha")
            p.Width = 1500
            Debug.Print Abs(b.Left - a.Width - p.Width) < 0.57
            p.Visible = False
            Debug.Print Abs(b.Left - a.Width) < 0.001, p.Width, p.Height
            p.Visible = True
            Debug.Print Abs(b.Left - a.Width - p.Width) < 0.57
            a.Style = 3
            Debug.Print Abs(b.Left - a.Width - p.Width) < 0.57
            Toolbar1.Buttons.Remove "p"
            Debug.Print Abs(b.Left - 120.189) < 0.001, Abs(b.Left - a.Width) < 0.001
            Set p = Toolbar1.Buttons.Add(1, "p", , 4)
            p.Width = 1500
            Debug.Print Abs(b.Left - a.Width - p.Width) < 0.57
            Toolbar1.Buttons.Clear
            Debug.Print Toolbar1.Height
            """)).Should().Equal("True", "True", "0", "0", "True", "True", "True", "True", "True", "660");
    }

    [AvaloniaFact]
    public async Task Populated_size_writes_leave_measured_dimensions_unchanged()
    {
        (await Run("""
            Dim b As Object
            Set b = Toolbar1.Buttons.Add(, , "Alpha")
            Dim originalWidth As Single
            originalWidth = b.Width
            Toolbar1.ButtonWidth = -5
            Toolbar1.ButtonHeight = 800
            Toolbar1.Height = 2000
            Debug.Print Err.Number, Abs(Toolbar1.ButtonWidth - originalWidth) < 0.001, Abs(Toolbar1.ButtonHeight - 569.7638) < 0.001, Toolbar1.Height
            Toolbar1.TextAlignment = 1
            Debug.Print Abs(Toolbar1.ButtonHeight - 329.9528) < 0.001
            """)).Should().Equal("0", "True", "True", "660", "True");
    }

    [AvaloniaTheory]
    [InlineData("b.Visible = False", "b.Left")]
    [InlineData("b.Visible = False", "b.Top")]
    public async Task Measured_layout_refuses_edges_without_a_sizing_measurement(string change, string read)
    {
        (await Run("Dim b As Object\nSet b = Toolbar1.Buttons.Add(, , \"Alpha\")\nDebug.Print b.Width > 0"))
            .Should().Equal("True");
        var act = () => Run($"Dim b As Object, p As Object\nSet b = Toolbar1.Buttons.Add(, , \"Alpha\")\n{change}\nDebug.Print {read}");
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage("Toolbar item conversions or geometry are not implemented (#1088)");
    }

    [AvaloniaFact]
    public async Task Standard_dropdown_adds_fifteen_pixels()
    {
        // #4802 console measurement; compare widths so this runs with portable fonts too.
        (await Run("Dim a As Object, b As Object\nSet a = Toolbar1.Buttons.Add(, , \"Alpha\")\nSet b = Toolbar1.Buttons.Add(, , \"Alpha\", 5)\nDebug.Print Round((b.Width - a.Width) / 15)"))
            .Should().Equal("15");
    }

    [AvaloniaFact]
    public async Task First_add_applies_right_aligned_height()
    {
        // #4802, docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md: 22 px in HIMETRIC twips and 28 px for the bar.
        (await Run("Toolbar1.TextAlignment = 1\nDim b As Object\nSet b = Toolbar1.Buttons.Add(, , \"Alpha\")\nDebug.Print Abs(b.Height - 329.9528) < 0.001, Toolbar1.Height"))
            .Should().Equal("True", "420");
    }

    // Measured on VB6's console, Align 1 and 2 against 0 (#4802; the oracle's Toolbar page records the table, #4805).
    [AvaloniaTheory]
    [InlineData(1, 0, 660)]
    [InlineData(1, 1, 600)]
    [InlineData(2, 0, 660)]
    [InlineData(2, 1, 600)]
    public async Task Console_bar_height_depends_on_alignment(int align, int style, int height)
    {
        (await Run($"Dim b As Object\nSet b = Toolbar1.Buttons.Add(, , \"Alpha\")\nToolbar1.Style = {style}\nDebug.Print Toolbar1.Height",
            Form.Replace("Height = 660", $"Height = 660\nAlign = {align}", StringComparison.Ordinal)))
            .Should().Equal(height.ToString(CultureInfo.InvariantCulture));
    }

    [AvaloniaTheory]
    [InlineData(0, 630)]
    [InlineData(1, 570)]
    public async Task Unaligned_bar_preserves_existing_height(int style, int height)
    {
        // #4802's runtime-added buttons size the bar. #7378's saved Align 0 bar keeps its file height.
        var bar = new HexIDE.Runtime.BuiltinControls.VBToolbar { LoadedAlign = 0 };
        await bar.Buttons.CallAsync("Add", [Vb6Value.Missing, Vb6Value.Missing, new Vb6Value("Alpha")]);
        bar.TrySetProperty("Style", new Vb6Value(style));
        bar.TryGetProperty("Height", out var value).Should().BeTrue();
        Convert.ToSingle(value.Value).Should().Be(height);
    }

    [AvaloniaTheory]
    [InlineData("Set b = Toolbar1.Buttons.Add(, , \"Alpha\")", "b.Width", 569.7638)]
    [InlineData("Set b = Toolbar1.Buttons.Add(, , \"Alpha\")", "b.Height", 569.7638)]
    [InlineData("Set b = Toolbar1.Buttons.Add(, , \"Alpha\")", "Toolbar1.Height", 660)]
    [InlineData("Set b = Toolbar1.Buttons.Add(, , \"Alpha\", 5)", "b.Width", 794.8347)]
    [InlineData("Toolbar1.TextAlignment = 1", "Toolbar1.ButtonHeight", 569.7643)]
    [InlineData("Toolbar1.TextAlignment = 1: Set b = Toolbar1.Buttons.Add(, , \"Alpha\")", "b.Width", 870.2363)]
    [InlineData("Toolbar1.TextAlignment = 1: Set b = Toolbar1.Buttons.Add(, , \"Alpha\")", "b.Height", 329.9528)]
    [InlineData("Toolbar1.TextAlignment = 1: Set b = Toolbar1.Buttons.Add(, , \"Alpha\")", "Toolbar1.Height", 420)]
    public async Task Running_bar_uses_console_message_font(string setup, string property, double measured)
    {
        RequireConsoleMessageFont();
        // #4802 measures the console geometry; #7345 pins its HIMETRIC readback.
        (await Run($"Dim b As Object\n{setup}\nDebug.Print Abs({property} - {measured.ToString(CultureInfo.InvariantCulture)}) < 0.001"))
            .Should().Equal("True");
    }

    private static void RequireConsoleMessageFont()
    {
        if (!OperatingSystem.IsWindows())
            throw Xunit.Sdk.SkipException.ForSkip("Requires Windows with Segoe UI 9 message font");
        var font = HexIDE.Runtime.BuiltinControls.ToolbarCaptionMetrics.MessageFont() ?? throw Xunit.Sdk.SkipException.ForSkip("Windows reports no message font");
        if (font.Typeface.FontFamily.Name != "Segoe UI" || font.Size != 12)
            throw Xunit.Sdk.SkipException.ForSkip("Requires Segoe UI 9 message font");
    }

}
