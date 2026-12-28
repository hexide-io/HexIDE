using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using AwesomeAssertions.Execution;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/issues/7861.
public class FormStatusBarLayoutTests
{
    private const string Menu = """
           Begin VB.Menu mnuFile
              Caption = "&File"
           End
        """;

    private const string Buttons = """
              BeginProperty Buttons
                 NumButtons = 1
                 BeginProperty Button1
                    Caption = "First"
                 EndProperty
              EndProperty
        """;

    private static string Toolbar(int edge, string buttons = "", int height = 420) => $"""
           Begin MSComctlLib.Toolbar Toolbar1
              Align = {edge}
              Left = 0
              Top = 0
              Width = 6000
              Height = {height}
              ButtonHeight = 582
        {buttons}
           End
        """;

    private static string Bar(int? edge = 2, int left = 0, int? top = null, int width = 6000,
        string name = "StatusBar1", string extra = "") => $"""
           Begin MSComctlLib.StatusBar {name}
              {(edge is { } align ? $"Align = {align}" : "")}
              Left = {left}
              Top = {top ?? (edge == 1 ? 0 : 3630)}
              Width = {width}
              Height = 375
              {extra}
           End
        """;

    private const string FormEvents = """
        Public Sub MarkStep(label As String)
            Me.Tag = label
        End Sub

        Public Sub ReadStep(phase As String)
            With StatusBar1
                Debug.Print "bar|" & Me.Tag & "|" & phase & "|" & ScaleWidth & "|" & ScaleHeight & "|" & .Left & "|" & .Top & "|" & .Width & "|" & .Height & "|" & .Visible
            End With
        End Sub

        Public Sub ReadBoth()
            ReadStep "after"
            DoEvents
            ReadStep "pumped"
        End Sub
        """;

    private static string Step(string label, string statement, string prefix = "") => $"""
        {prefix}MarkStep "{label}"
        {statement}
        {prefix}ReadBoth
        """;

    private sealed record Row(string Name, int ClientWidth, int ClientHeight, bool Resizes = true,
        bool Visible = true, int Height = 375, bool KeepWidth = false, bool KeepTop = false, bool AtTop = false);

    [AvaloniaTheory]
    [InlineData(1, "bottom")]
    [InlineData(1.5, "bottom")]
    [InlineData(1, "saved elsewhere")]
    [InlineData(1, "menu")]
    [InlineData(1, "empty Toolbar")]
    [InlineData(1, "Toolbar with buttons")]
    // #7861 infers the Width and Top assignment rules for the top edge from the bottom edge measurements.
    [InlineData(1, "top")]
    public void The_bar_follows_the_client_after_Form_Resize(double scaling, string shape)
    {
        var startsAtTop = shape == "top";
        var topToolbar = shape is "empty Toolbar" or "Toolbar with buttons";
        var blocks = shape == "saved elsewhere" ? Bar(left: 300, top: 2055, width: 3000) : Bar(startsAtTop ? 1 : 2);
        blocks += "\n" + (shape switch
        {
            "menu" => Menu,
            "empty Toolbar" => Toolbar(1),
            // #7861 measured an empty Toolbar. Its buttons do not affect the opposite edge, by inference.
            "Toolbar with buttons" => Toolbar(1, Buttons),
            _ => "",
        });

        const string form = "Form1.";
        var load = string.Join("\n", Step("load", ""), Step("load width", "Me.Width = Me.Width + 300"),
            Step("load height", "Me.Height = Me.Height + 300"));
        var main = string.Join("\n", "Load Form1", Step("show", "Form1.Show", form),
            Step("width", "Form1.Width = Form1.Width + 1500", form),
            Step("height", "Form1.Height = Form1.Height + 600", form),
            Step("move", "Form1.Move Form1.Left, Form1.Top, Form1.Width - 3000, Form1.Height - 900", form));
        var afterDrag = string.Join("\n", Step("hide", "StatusBar1.Visible = False"),
            Step("resize hidden", "Me.Move Me.Left, Me.Top, Me.Width + 600, Me.Height + 600"),
            Step("show bar", "StatusBar1.Visible = True"));
        var assignments = string.Join("\n", Step("bar height", "StatusBar1.Height = 600"), Step("bar width", """
            On Error Resume Next
            StatusBar1.Width = 1000
            Debug.Print "width error|" & Err.Number & "|" & Err.Description
            On Error GoTo 0
            """), Step("bar top", "StatusBar1.Top = 0"));
        if (!topToolbar)
            assignments += "\n" + string.Join("\n", Step("top edge", "StatusBar1.Align = 1"),
                Step("height at top", "Me.Height = Me.Height + 300"), Step("detach", "StatusBar1.Align = 0"),
                Step("width detached", "Me.Width = Me.Width + 300"), Step("bottom edge", "StatusBar1.Align = 2"));

        var windowBounds = new Dictionary<string, Rect>();
        var systemMenuBar = FormNativeMenu.UseSystemMenuBar;
        FormNativeMenu.UseSystemMenuBar = false;
        MDIChildRuntimeTests.Result run;
        try
        {
            run = MDIChildRuntimeTests.Run(main, blocks, scaling: scaling, ordinaryForm: true,
                clientWidth: 6000, clientHeight: 4005, form1Load: load, form1Resize: "ReadStep \"resize\"",
                form1Events: $"""
                    {FormEvents}
                    Public Sub AfterDrag()
                        {afterDrag}
                    End Sub
                    Public Sub AssignBar()
                        {assignments}
                    End Sub
                    """, input: shape == "saved elsewhere" ? null : window =>
                {
                    window.ExecuteSub("MarkStep", [new Vb6Value("drag")]);
                    ReportNativeSize(window, new Size(420, 327 + (shape == "menu" ? 20 : 0)), WindowResizeReason.User);
                    Dispatcher.UIThread.RunJobs();
                    window.ExecuteSub("ReadBoth");
                    Dispatcher.UIThread.RunJobs();
                    window.ExecuteSub("AfterDrag");
                    Dispatcher.UIThread.RunJobs();
                    if (shape == "bottom")
                    {
                        ResizeState("maximize", WindowState.Maximized, new Size(1024, 705));
                        ResizeState("restore", WindowState.Normal, new Size(460, 367));
                    }
                    if (!topToolbar)
                    {
                        window.ExecuteSub("AssignBar");
                        Dispatcher.UIThread.RunJobs();
                    }

                    // Headless has no window manager to supply the maximized and restored client sizes.
                    void ResizeState(string step, WindowState state, Size client)
                    {
                        window.ExecuteSub("MarkStep", [new Vb6Value(step)]);
                        window.WindowState = state;
                        ReportNativeSize(window, client, WindowResizeReason.Unspecified);
                        Dispatcher.UIThread.RunJobs();
                        window.ExecuteSub("ReadBoth");
                        Dispatcher.UIThread.RunJobs();
                    }
                }, onOutput: (window, line) =>
                {
                    if (!line.StartsWith("bar|", StringComparison.Ordinal) || !window.IsVisible)
                        return;
                    var fields = line.Split('|');
                    if (fields[2] != "pumped" || fields[9] != "True")
                        return;
                    window.UpdateLayout();
                    windowBounds.Add(fields[1], window.GetVisualDescendants().OfType<VBStatusBar>().Single().Bounds);
                });
        }
        finally
        {
            FormNativeMenu.UseSystemMenuBar = systemMenuBar;
        }

        run.Errors.Should().BeEmpty();
        Row[] rows =
        [
            new("load", 6000, 4005, Resizes: false, Visible: false),
            new("load width", 6300, 4005, Visible: false),
            new("load height", 6300, 4305, Visible: false),
            new("show", 6300, 4305),
            new("width", 7800, 4305),
            new("height", 7800, 4905),
            new("move", 4800, 4005),
            new("drag", 6300, 4905),
            new("hide", 6300, 4905, Resizes: false, Visible: false),
            new("resize hidden", 6900, 5505, Visible: false, KeepTop: true),
            new("show bar", 6900, 5505, Resizes: false),
            .. shape == "bottom" ? new Row[] { new("maximize", 15360, 10575), new("restore", 6900, 5505) } : Array.Empty<Row>(),
            new("bar height", 6900, 5505, Resizes: false, Height: 600),
            new("bar width", 6900, 5505, Resizes: false, Height: 600),
            new("bar top", 6900, 5505, Resizes: false, Height: 600),
            .. topToolbar ? Array.Empty<Row>() : new Row[]
            {
                new("top edge", 6900, 5505, Resizes: false, Height: 600, AtTop: true),
                new("height at top", 6900, 5805, Height: 600, AtTop: true),
                new("detach", 6900, 5805, Resizes: false, Height: 600, AtTop: true),
                new("width detached", 7200, 5805, Height: 600, KeepWidth: true, AtTop: true),
                new("bottom edge", 7200, 5805, Resizes: false, Height: 600),
            },
        ];
        // #7861 repeated the first seven rows with the misplaced saved bar and the first eleven with a top Toolbar.
        if (shape == "saved elsewhere")
            rows = rows[..7];
        else if (topToolbar)
            rows = rows[..11];
        var reads = run.Log.Where(line => line.StartsWith("bar|", StringComparison.Ordinal)).Select(line => line.Split('|')).ToArray();
        var phases = reads.ToLookup(fields => (fields[1], fields[2]));
        using var assertions = new AssertionScope();
        reads.Select(fields => (fields[1], fields[2])).Should().Equal(rows.SelectMany(row => row.Resizes
            ? new[] { (row.Name, "resize"), (row.Name, "after"), (row.Name, "pumped") }
            : new[] { (row.Name, "after"), (row.Name, "pumped") }));
        var previous = new Rect();
        foreach (var row in rows)
        {
            using var check = new AssertionScope(row.Name);
            var after = phases[(row.Name, "after")].Single();
            var pumped = phases[(row.Name, "pumped")].Single();
            var width = Number(after[3]);
            var height = Number(after[4]);
            if (scaling == 1)
                (width, height).Should().Be((row.ClientWidth, row.ClientHeight));
            var atTop = row.AtTop || startsAtTop && row.Name != "bottom edge";
            var expected = new Rect(0, row.KeepTop ? previous.Y : atTop ? 0 : height - row.Height,
                row.KeepWidth ? previous.Width : width, row.Height);
            ReadBounds(after).Should().Be(expected);
            after[9].Should().Be(row.Visible ? "True" : "False");
            pumped[3..].Should().Equal(after[3..]);
            foreach (var resize in phases[(row.Name, "resize")])
            {
                (Number(resize[3]), Number(resize[4])).Should().Be((width, height));
                ReadBounds(resize).Should().Be(previous);
            }
            if (row.Visible)
            {
                var read = ReadBounds(after);
                var drawn = windowBounds[row.Name];
                // Avalonia rounds arranged bounds to device pixels, including a 25-DIP bar at 150%.
                var tolerance = 0.5 / scaling + 1e-9;
                drawn.X.Should().BeApproximately(read.X / 15, tolerance);
                drawn.Y.Should().BeApproximately(read.Y / 15, tolerance);
                drawn.Width.Should().BeApproximately(read.Width / 15, tolerance);
                drawn.Height.Should().BeApproximately(read.Height / 15, tolerance);
            }
            previous = expected;
        }
        if (rows.Any(row => row.Name == "bar width"))
            run.Log.Should().Contain("width error|387|'Width' property can't be set on this control");
    }

    private static int Number(string field) => int.Parse(field, CultureInfo.InvariantCulture);

    private static Rect ReadBounds(string[] fields) => new(Number(fields[5]), Number(fields[6]), Number(fields[7]), Number(fields[8]));

    private static void ReportNativeSize(VBFormRuntime window, Size size, WindowResizeReason reason) =>
        typeof(IWindowImpl).GetMethod("Resize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(window.PlatformImpl, [size, reason]);

    // #7861 round 2 infers these assignments from the measured Form_Resize ordering.
    [AvaloniaTheory]
    [InlineData("Height = StatusBar1.Height")]
    [InlineData("Align = 2")]
    public void Assigning_Height_or_Align_during_Resize_keeps_the_old_width_until_it_returns(string assignment)
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Form1.Width = Form1.Width + 1500
            Debug.Print "after|" & Form1.StatusBar1.Width
            DoEvents
            Debug.Print "pumped|" & Form1.StatusBar1.Width
            """, Bar() + "\n" + """
               Begin VB.TextBox Text1
                  Width = 1500
                  Height = 375
               End
            """, ordinaryForm: true, clientWidth: 6000, clientHeight: 4005, form1Resize: $"""
            If ScaleWidth = 7500 Then
                StatusBar1.{assignment}
                Text1.Width = StatusBar1.Width
                Debug.Print "handler|" & Text1.Width
            End If
            """);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal("handler|6000", "after|7500", "pumped|7500");
    }

    // #7861 round 2 leaves these unmeasured placements as main puts them.
    [AvaloniaTheory]
    [InlineData("Left = 300", "300|3630|6000|375")]
    [InlineData("Move 600, 900, 1200, 450", "600|900|1200|450")]
    public void Placing_the_bar_during_Resize_survives_the_handler(string placement, string bounds)
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Form1.Width = Form1.Width + 1500
            Form1.ReadBounds "after"
            DoEvents
            Form1.ReadBounds "pumped"
            """, Bar(), ordinaryForm: true, clientWidth: 6000, clientHeight: 4005, form1Resize: $"""
            If ScaleWidth = 7500 Then
                StatusBar1.{placement}
                ReadBounds "handler"
            End If
            """, form1Events: """
            Public Sub ReadBounds(phase As String)
                With StatusBar1
                    Debug.Print phase & "|" & .Left & "|" & .Top & "|" & .Width & "|" & .Height
                End With
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal($"handler|{bounds}", $"after|{bounds}", $"pumped|{bounds}");
    }

    // #7861 round 2 routes the posted menu change through Form_Resize and its layout.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Showing_the_menu_moves_the_bar_after_the_posted_Resize(double scaling)
    {
        var systemMenuBar = FormNativeMenu.UseSystemMenuBar;
        FormNativeMenu.UseSystemMenuBar = false;
        try
        {
            var run = MDIChildRuntimeTests.Run("""
                Form1.Show
                DoEvents
                Form1.ReadStep "initial"
                Form1.mnuFile.Visible = True
                Form1.ReadStep "posted"
                DoEvents
                Form1.ReadStep "pumped"
                """, Bar() + "\n" + """
                   Begin VB.Menu mnuFile
                      Caption = "&File"
                      Visible = 0
                   End
                """, scaling: scaling, ordinaryForm: true, clientWidth: 6000, clientHeight: 4005,
                form1Events: FormEvents, form1Resize: "ReadStep \"resize\"");

            run.Errors.Should().BeEmpty();
            var reads = run.Log.Where(line => line.StartsWith("bar|", StringComparison.Ordinal)).Select(line => line.Split('|')).ToArray();
            reads.Select(fields => fields[2]).Should().Equal("resize", "initial", "posted", "resize", "pumped");
            var before = reads[1];
            var resized = reads[3];
            var after = reads[4];
            Number(resized[4]).Should().Be(Number(before[4]) - 300);
            reads[2][3..].Should().Equal(before[3..]);
            resized[5..].Should().Equal(before[5..]);
            after[3..5].Should().Equal(resized[3..5]);
            ReadBounds(after).Should().Be(new Rect(0, Number(after[4]) - 375, Number(after[3]), 375));
        }
        finally
        {
            FormNativeMenu.UseSystemMenuBar = systemMenuBar;
        }
    }

    // VB6 SP6, in-box-controls-the-statusbar.md, "AutoSize: how the width is shared".
    // Start with the measured three default-width panels. The resize row records that a spring takes the extra room.
    // The oracle does not give the fixed widths used at the resize. The preceding two 5000-twip panels
    // cannot leave 2069.858 twips for the spring on a 7500-twip bar, so only growth is checked here.
    [AvaloniaFact]
    public void Spring_panel_width_follows_the_bar_before_paint()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Dim springWidth As Single
            With Form1
                .StatusBar1.Panels.Clear
                .StatusBar1.Panels.Add
                .StatusBar1.Panels.Add
                .StatusBar1.Panels.Add
                .StatusBar1.Panels(2).AutoSize = 1
                springWidth = .StatusBar1.Panels(2).Width
                Debug.Print "panels|" & .StatusBar1.Panels(1).Width & "|" & springWidth & "|" & .StatusBar1.Panels(3).Width
                .Width = .Width + 1500
                Debug.Print "growth|" & CLng(.StatusBar1.Panels(2).Width - springWidth) & "|" & .StatusBar1.Panels(1).Width & "|" & .StatusBar1.Panels(3).Width
            End With
            """, Bar(), ordinaryForm: true, clientWidth: 6000, clientHeight: 4005);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("panels|1440|2789.858|1440", "growth|1500|1440|1440");
    }

    [AvaloniaTheory]
    [InlineData("no saved Align")]
    [InlineData("Align 0")]
    [InlineData("Align 3")]
    [InlineData("Align 4")]
    [InlineData("control array")]
    [InlineData("inside Frame")]
    [InlineData("aligned PictureBox")]
    [InlineData("bottom Toolbar")]
    [InlineData("top Toolbar and top StatusBar")]
    [InlineData("second StatusBar")]
    [InlineData("MDI child")]
    public void Forms_outside_the_gate_keep_mains_geometry_and_setters(string shape)
    {
        var bar = Bar(left: 300, top: 2055, width: 3000);
        var blocks = shape switch
        {
            "no saved Align" => Bar(null, 300, 2055, 3000),
            "Align 0" => Bar(0, 300, 2055, 3000),
            "Align 3" => Bar(3, 300, 2055, 3000),
            "Align 4" => Bar(4, 300, 2055, 3000),
            "control array" => Bar(left: 300, top: 2055, width: 3000, extra: "Index = 0"),
            "inside Frame" => $"""
                   Begin VB.Frame Frame1
                      Left = 0
                      Top = 0
                      Width = 4500
                      Height = 3000
                {bar}
                   End
                """,
            "aligned PictureBox" => bar + "\n" + """
                   Begin VB.PictureBox Picture1
                      Align = 2
                      Width = 6000
                      Height = 375
                   End
                """,
            "bottom Toolbar" => bar + "\n" + Toolbar(2),
            "top Toolbar and top StatusBar" => Bar(1, 300, 2055, 3000) + "\n" + Toolbar(1),
            "second StatusBar" => bar + "\n" + Bar(0, name: "StatusBar2"),
            _ => bar,
        };
        var target = shape == "control array" ? "StatusBar1(0)" : "StatusBar1";
        var reads = $"Debug.Print \"bounds|\" & {target}.Left & \"|\" & {target}.Top & \"|\" & {target}.Width & \"|\" & {target}.Height";
        var resize = shape == "MDI child" ? ""
            : "Form1.Move Form1.Left, Form1.Top, Form1.Width + 1500, Form1.Height + 600";
        var run = MDIChildRuntimeTests.Run($"""
            Form1.Show
            DoEvents
            {resize}
            DoEvents
            Form1.ExerciseBar
            """, blocks, ordinaryForm: shape != "MDI child", clientWidth: 6000, clientHeight: 4005, form1Events: $"""
            Public Sub ExerciseBar()
                {reads}
                {target}.Width = 1000
                {target}.Top = 0
                {reads}
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("bounds|", StringComparison.Ordinal)).Should().Equal(
            "bounds|300|2055|3000|375", "bounds|300|0|1000|375");
    }

    [AvaloniaFact]
    public void A_StatusBar_inside_a_UserControl_keeps_mains_geometry_and_setters()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Form1.Width = Form1.Width + 1500
            Form1.Holder1.ExerciseBar
            """, """
               Begin P.Holder Holder1
                  Width = 4500
                  Height = 3000
               End
            """, ordinaryForm: true, clientWidth: 6000, clientHeight: 4005, userControlName: "Holder", userControlSource: $"""
            VERSION 5.00
            Begin VB.UserControl Holder
               ClientWidth = 4500
               ClientHeight = 3000
            {Bar(left: 300, top: 2055, width: 3000)}
            End
            Attribute VB_Name = "Holder"
            Public Sub ExerciseBar()
                Debug.Print "bounds|" & StatusBar1.Left & "|" & StatusBar1.Top & "|" & StatusBar1.Width & "|" & StatusBar1.Height
                StatusBar1.Width = 1000
                StatusBar1.Top = 0
                Debug.Print "bounds|" & StatusBar1.Left & "|" & StatusBar1.Top & "|" & StatusBar1.Width & "|" & StatusBar1.Height
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("bounds|300|2055|3000|375", "bounds|300|0|1000|375");
    }

    // The issue leaves these assignments on the existing paths. These values are from main.
    [AvaloniaFact]
    public void Left_Move_and_side_Align_keep_mains_setters()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Form1.ExerciseBar
            """, Bar(), ordinaryForm: true, clientWidth: 6000, clientHeight: 4005, form1Events: """
            Public Sub ExerciseBar()
                StatusBar1.Left = 300
                Debug.Print "left|" & StatusBar1.Left
                StatusBar1.Move 600, 900, 1200, 450
                Debug.Print "move|" & StatusBar1.Left & "|" & StatusBar1.Top & "|" & StatusBar1.Width & "|" & StatusBar1.Height
                On Error Resume Next
                StatusBar1.Align = 3
                Debug.Print "side|" & Err.Number & "|" & StatusBar1.Align
                Err.Clear
                StatusBar1.Align = 4
                Debug.Print "side|" & Err.Number & "|" & StatusBar1.Align
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("left|300", "move|600|900|1200|450", "side|380|2", "side|380|2");
    }

    [AvaloniaFact]
    public void Assigning_top_with_a_Toolbar_uses_the_existing_setter_and_leaves_the_layout()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Form1.StatusBar1.Align = 1
            Form1.Width = Form1.Width + 1500
            Debug.Print "top|" & Form1.StatusBar1.Align & "|" & Form1.StatusBar1.Top & "|" & Form1.StatusBar1.Width
            Form1.StatusBar1.Width = 1000
            Debug.Print "width|" & Form1.StatusBar1.Width
            """, Bar() + "\n" + Toolbar(1), ordinaryForm: true, clientWidth: 6000, clientHeight: 4005);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("top|1|0|6000", "width|1000");
    }

    // #7861 round 2 keeps main's setters on the unmeasured shared form, regardless of the Toolbar's Align.
    [AvaloniaFact]
    public void Assigning_top_with_an_unaligned_Toolbar_with_buttons_leaves_the_layout()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Debug.Print "before|" & Form1.Toolbar1.Align & "|" & Form1.Toolbar1.Buttons.Count
            Form1.StatusBar1.Align = 1
            Form1.StatusBar1.Width = 1000
            Form1.Width = Form1.Width + 1500
            Debug.Print "after|" & Form1.StatusBar1.Align & "|" & Form1.StatusBar1.Top & "|" & Form1.StatusBar1.Width
            """, Bar() + "\n" + Toolbar(0, """
                  BeginProperty Buttons
                     NumButtons = 2
                     BeginProperty Button1
                        Caption = "First"
                     EndProperty
                     BeginProperty Button2
                        Caption = "Second"
                     EndProperty
                  EndProperty
            """, height: 900), ordinaryForm: true, clientWidth: 6000, clientHeight: 4005);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal("before|0|2", "after|1|0|1000");
    }
}
