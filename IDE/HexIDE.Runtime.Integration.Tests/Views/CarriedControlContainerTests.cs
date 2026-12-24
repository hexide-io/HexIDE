using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions.Execution;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class CarriedControlContainerTests
{
    private const string UpDown = """
        Begin MSComCtl2.UpDown UpDown1
            Left = 150
            Top = 450
            Width = 255
            Height = 495
        End
        """;

    private const string UpDownLoadEvents = """
        Private Sub Form_Load()
            UpDown1.Value = 4
            Debug.Print "load"
        End Sub
        Private Sub Form_Activate()
            Debug.Print "activate"
        End Sub
        Private Sub UpDown1_Change()
            Debug.Print "change"
        End Sub
        """;

    private const string FormUpDownChange = """
        Private Sub UpDown1_Change()
            Debug.Print "form"
        End Sub
        """;

    private const string UserControlUpDownChange = """
        Private Sub UpDown1_Change()
            Debug.Print "user control"
        End Sub
        """;

    // #7504 applies the saved container rule to carried controls. See #2064 for Container reads and
    // in-box-controls-the-updown.md for the UpDown's saved geometry.
    [AvaloniaTheory]
    [InlineData("VB.PictureBox", true)]
    [InlineData("VB.Frame", true)]
    [InlineData("VB.PictureBox", false)]
    public async Task A_saved_UpDown_uses_its_own_container(string containerType, bool nested)
    {
        var form = ReadForm(Container(containerType, nested ? UpDown : "") + (nested ? "" : "\n" + UpDown));
        using var cancel = new CancellationTokenSource();
        var run = VBLoader.RunForm(form, cancel.Token, out var window);
        try
        {
            window.SetRenderScaling(1.5);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var canvas = ((DockPanel)window.Content!).Children.OfType<Canvas>().Single();
            var spin = window.GetVisualDescendants().OfType<VBUpDown>().Single();
            var owner = nested ? "Holder" : "Form1";
            var context = window.Context;
            var values = await ContainerRuntimeHarness.Run(context.ExecutionContext, context.InstanceEnv, $"""
                Debug.Print UpDown1.Container Is {owner}, UpDown1.Left, UpDown1.Top
                """);
            using var assertions = new AssertionScope();
            values.Select(value => value.Value).Should().Equal(true, 150f, 450f);

            var host = nested ? ContainerRuntimeHarness.HostOf(canvas, "Holder") : canvas;
            var position = spin.TranslatePoint(default, canvas)!.Value;
            var origin = host.TranslatePoint(default, canvas)!.Value;
            position.Should().Be(origin + new Vector(10, 30));
            var localBounds = new Rect(spin.TranslatePoint(default, host)!.Value, spin.Bounds.Size);
            new Rect(host.Bounds.Size).Contains(localBounds).Should().BeTrue();
            IsDrawn(spin).Should().BeTrue();

            await ContainerRuntimeHarness.Run(context.ExecutionContext, context.InstanceEnv, "Holder.Visible = False");
            Dispatcher.UIThread.RunJobs();
            IsDrawn(spin).Should().Be(!nested);

            var moved = await ContainerRuntimeHarness.Run(context.ExecutionContext, context.InstanceEnv, """
                Holder.Move 900, 450
                Holder.Visible = True
                Debug.Print UpDown1.Left, UpDown1.Top
                """);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            IsDrawn(spin).Should().BeTrue();
            spin.TranslatePoint(default, canvas).Should().Be(nested ? position + new Vector(40, 20) : position);
            moved.Select(value => value.Value).Should().Equal(150f, 450f);
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            await run;
        }
    }

    // VB6 SP6 native and p-code, #7596 and oracle PR #7662, "Lower-case property names".
    [AvaloniaTheory]
    [InlineData(1, "UpDown1", 150, 255, 495)]
    [InlineData(1, "UpDown2", 600, 255, 495)]
    [InlineData(1, "Text1", 1050, 600, 285)]
    [InlineData(1, "UpDown3", 2700, 255, 495)]
    [InlineData(1.5, "UpDown1", 150, 255, 495)]
    [InlineData(1.5, "UpDown2", 600, 255, 495)]
    [InlineData(1.5, "Text1", 1050, 600, 285)]
    [InlineData(1.5, "UpDown3", 2700, 255, 495)]
    public void Saved_property_case_is_ignored_in_and_outside_a_Frame(double scaling, string name, float left, float width, float height)
    {
        var nested = """
            Begin MSComCtl2.UpDown UpDown1
                left = 150
                top = 450
                Width = 255
                Height = 495
                visible = 0   'False
            End
            Begin MSComCtl2.UpDown UpDown2
                Left = 600
                Top = 450
                Width = 255
                Height = 495
                Visible = 0
            End
            Begin VB.TextBox Text1
                left = 1050
                top = 450
                Width = 600
                Height = 285
                visible = 0
            End
            """;
        var topLevel = """
            Begin MSComCtl2.UpDown UpDown3
                left = 2700
                top = 450
                Width = 255
                Height = 495
                visible = 0
            End
            """;
        var form = ReadForm(Container("VB.Frame", nested) + "\n" + topLevel, $$"""
            Private Sub Form_Activate()
                Debug.Print {{name}}.Left, {{name}}.Top, {{name}}.Width, {{name}}.Height, {{name}}.Visible
            End Sub
            """);
        using var run = new UserControlKeyTests.Run(form, activate: true, renderScaling: scaling);
        run.Window.RenderScaling.Should().Be(scaling);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Select(value => value.Value).Should().Equal(left, 450f, width, height, false);
    }

    // VB6 SP6 native and p-code, oracle PR #7716. The TabIndex probe reads 1, also the first free place.
    [AvaloniaTheory]
    [InlineData("width = 600", "Width", 600)]
    [InlineData("height = 900", "Height", 900)]
    [InlineData("orientation = 1", "Orientation", 1)]
    [InlineData("tabindex = 1", "TabIndex", 1)]
    public void An_UpDown_reads_other_lower_case_saved_names(string saved, string property, long expected)
    {
        var controls = UserControlKeyTests.Block("VB.TextBox", "Text1", 0)
            + UpDown.Replace("End", saved + "\nEnd", StringComparison.Ordinal) + "\n"
            + UserControlKeyTests.Block("VB.TextBox", "Text2", 2);
        var form = ReadForm(controls, $$"""
            Private Sub Form_Activate()
                Debug.Print CLng(UpDown1.{{property}})
            End Sub
            """);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(expected));
    }

    // VB6 SP6 native and p-code, oracle PR #7716.
    [AvaloniaFact]
    public void An_UpDown_reads_its_lower_case_saved_range_and_value()
    {
        var form = ReadForm(UpDown.Replace("End", "min = 5\nmax = 50\nvalue = 7\nEnd", StringComparison.Ordinal), """
            Private Sub Form_Activate()
                Debug.Print UpDown1.Min, UpDown1.Max, UpDown1.Value
            End Sub
            """);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Select(value => value.Value).Should().Equal(5L, 50L, 7L);
    }

    // #7596 applies the same spelling rule to the original rectangle in in-box-controls-the-updown.md.
    // The first saved OrigLeft wins, just as when both lines use VB6's capitals.
    [AvaloniaTheory]
    [InlineData("BuddyControl", "orig")]
    [InlineData("buddycontrol", "Orig")]
    public void An_UpDown_remembers_its_original_rectangle_regardless_of_saved_case(string buddy, string prefix)
    {
        var properties = $"""
            {buddy} = "NoSuch"
            {prefix}Left = 3000
            OrigLeft = 150
            {prefix}Top = 1800
            {prefix}Right = 3255
            {prefix}Bottom = 2295
            """;
        var controls = UserControlKeyTests.Block("VB.TextBox", "Text1", 0)
            + UpDown.Replace("End", properties + "\nEnd", StringComparison.Ordinal);
        var form = ReadForm(controls, """
            Private Sub Form_Activate()
                UpDown1.BuddyControl = "Text1"
                UpDown1.BuddyControl = ""
                Debug.Print UpDown1.Left, UpDown1.Top, UpDown1.Width, UpDown1.Height
            End Sub
            """);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Select(value => value.Value).Should().Equal(3000f, 1800f, 255f, 495f);
    }

    // #7596 keeps the existing last assignment for repeated geometry lines in the carried readers.
    [AvaloniaTheory]
    [InlineData("MSComCtl2.UpDown")]
    [InlineData("MSComCtl2.DTPicker")]
    public void The_last_saved_geometry_line_wins_when_its_case_differs(string type)
    {
        var form = ReadForm($"""
            Begin {type} Child1
                Left = 600
                left = 150
            End
            """, """
            Private Sub Form_Activate()
                Debug.Print Child1.Left
            End Sub
            """);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(150f));
    }

    // #7596 applies the existing geometry and tab-order readers in any case. VB6 coordinates in oracle PR #7716.
    [AvaloniaTheory]
    [InlineData("left = 150", "Left", 150)]
    [InlineData("top = 450", "Top", 450)]
    [InlineData("width = 1500", "Width", 1500)]
    [InlineData("height = 750", "Height", 750)]
    [InlineData("tabindex = 1", "TabIndex", 1)]
    public void A_DTPicker_reads_its_supported_saved_names_in_lower_case(string saved, string property, long expected)
    {
        var picker = $"""
            Begin MSComCtl2.DTPicker Child1
                {saved}
            End
            """;
        var controls = UserControlKeyTests.Block("VB.TextBox", "Text1", 0) + picker + "\n"
            + UserControlKeyTests.Block("VB.TextBox", "Text2", 2);
        var form = ReadForm(controls, $$"""
            Private Sub Form_Activate()
                Debug.Print CLng(Child1.{{property}})
            End Sub
            """);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(expected));
    }

    // VB6 SP6 native and p-code, oracle PR #7716. Lower-case _version keeps the FlatScrollBar carried.
    [AvaloniaTheory]
    [InlineData("MSComCtl2.Animation", "")]
    [InlineData("MSComCtl2.FlatScrollBar", "_version = 393216")]
    public void A_carried_control_reads_lower_case_geometry_and_visibility(string type, string extra)
    {
        var form = ReadForm($"""
            Begin {type} Child1
                left = 150
                top = 450
                visible = 0
                {extra}
            End
            """, """
            Private Sub Form_Activate()
                Debug.Print Child1.Left, Child1.Top, Child1.Visible
            End Sub
            """);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Select(value => value.Value).Should().Equal(150f, 450f, false);
    }

    // Oracle PR #7716 measures the saved names. #1092 still gates the form path, so exercise the reader here.
    [AvaloniaFact]
    public void The_ImageCombo_reader_accepts_lower_case_geometry_and_visibility()
    {
        var (block, _) = new VbFrmFormatDeserializer().Deserialize("""
            Begin MSComctlLib.ImageCombo Combo1
                left = 150
                top = 450
                visible = 0
            End
            """);
        var combo = new VBImageCombo(new EventPump(), () => Task.CompletedTask);
        combo.Load(block);
        (Canvas.GetLeft(combo) * 15, Canvas.GetTop(combo) * 15, combo.IsVisible).Should().Be((150d, 450d, false));
    }

    // Hidden containers stay attached so their controls can still dispatch events.
    private static bool IsDrawn(Visual visual) =>
        visual.IsEffectivelyVisible && visual.GetSelfAndVisualAncestors().All(ancestor => ancestor.Opacity > 0);

    // #7504 round 2. See #1010 for TextBox Change in Load and #2458 for UpDown Change there.
    [AvaloniaTheory]
    [InlineData("VB.PictureBox", "VB.TextBox", "Text1", "Text = \"x\"")]
    [InlineData("VB.Frame", "VB.TextBox", "Text1", "Text = \"x\"")]
    [InlineData("VB.PictureBox", "MSComCtl2.UpDown", "UpDown1", "Value = 4")]
    [InlineData("VB.Frame", "MSComCtl2.UpDown", "UpDown1", "Value = 4")]
    public void Event_route_reaches_the_form_during_Load(string container, string type, string control, string assignment)
    {
        var child = type == "MSComCtl2.UpDown" ? UpDown : UserControlKeyTests.Block(type, control, 1);
        var form = ReadForm(Container(container, child), $$"""
            Private Sub Form_Load()
                {{control}}.{{assignment}}
                Debug.Print "load"
            End Sub
            Private Sub Form_Activate()
                Debug.Print "activate"
            End Sub
            Private Sub {{control}}_Change()
                Debug.Print "change"
            End Sub
            """);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Select(value => value.Value).Should().Equal("change", "load", "activate");
    }

    // #7504 round 2 measures the HexIDE event route for a control declared by the form and hosted by a UserControl.
    [AvaloniaTheory]
    [InlineData("VB.CommandButton", "Command1", "Click", "Value = True")]
    [InlineData("MSComCtl2.UpDown", "UpDown1", "Change", "Value = 4")]
    public async Task Event_route_uses_the_declaring_form_inside_a_UserControl(string type, string control, string eventName, string assignment)
    {
        var child = type == "MSComCtl2.UpDown" ? UpDown : UserControlKeyTests.Block(type, control, 1);
        string Handler(string module) => $"Private Sub {control}_{eventName}()\nDebug.Print \"{module}\"\nEnd Sub\n";
        using var run = RunWithUserControl(child, Handler("form"), Handler("user control"));
        await run.Code($"{control}.{assignment}");
        run.Lib.Printed.Select(value => value.Value).Should().Equal("form");
    }

    // #7504 round 2 and the ControlContainer measurement in usercontrol-containers-drawing-and-events.md.
    [AvaloniaFact]
    public async Task A_carried_UpDown_reads_its_saved_UserControl_as_Container()
    {
        using var run = RunWithUserControl(UpDown);
        await run.Code("Debug.Print UpDown1.Container Is UserControl11");
        run.Lib.Printed.Should().Equal(new Vb6Value(true));
    }

    private static UserControlKeyTests.Run RunWithUserControl(string child, string formCode = "", string controlCode = "") =>
        new("ControlContainer = -1", formCode, controlCode, controlName: "UserControl1",
            blocks: UserControlKeyTests.Block("P.UserControl1", "UserControl11", 0, child));

    // #7504 round 3. Measured in SP6, native and p-code (oracle PR #7598): a TextBox and an UpDown inside a Frame or
    // PictureBox read Visible False in Form_Load and True in Form_Activate. The Animation and DTPicker rows are reasoned.
    [AvaloniaTheory]
    [InlineData("VB.Frame", "VB.TextBox")]
    [InlineData("VB.PictureBox", "VB.TextBox")]
    [InlineData("VB.Frame", "MSComCtl2.UpDown")]
    [InlineData("VB.PictureBox", "MSComCtl2.UpDown")]
    [InlineData("VB.Frame", "MSComCtl2.Animation")]
    [InlineData("VB.Frame", "MSComCtl2.DTPicker")]
    public void A_saved_control_follows_the_forms_visibility_during_startup(string container, string type)
    {
        var form = ReadForm(Container(container, UserControlKeyTests.Block(type, "Child1", 1)), """
            Private Sub Form_Load()
                Debug.Print Child1.Visible
            End Sub
            Private Sub Form_Activate()
                Debug.Print Child1.Visible
            End Sub
            """);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(false), new Vb6Value(true));
    }

    // #7504 round 3. Changing Container changes the host and preserves the declaration in the form.
    [AvaloniaFact]
    public async Task An_UpDown_moved_into_a_UserControl_still_raises_Change_in_the_form()
    {
        var userControl = UserControlKeyTests.Block("P.UserControl1", "UserControl11", 0);
        using var run = new UserControlKeyTests.Run("ControlContainer = -1", FormUpDownChange, UserControlUpDownChange,
            controlName: "UserControl1", blocks: userControl + UpDown + "\n");
        await run.Code("""
            Set UpDown1.Container = UserControl11
            UpDown1.Value = 4
            Debug.Print UpDown1.Container Is UserControl11
            """);
        run.Lib.Printed.Should().Equal(new Vb6Value("form"), new Vb6Value(true));
    }

    // #7790, measured on vb6.exe SP6 (2026-12-22): nothing in a UserControl draws past its edge, moved there or saved there.
    [AvaloniaTheory]
    [InlineData("Command1", true)]
    [InlineData("Label1", true)]
    [InlineData("Inside", false)]
    public async Task A_control_wider_than_its_UserControl_is_clipped_at_its_edge(string name, bool moved)
    {
        using var run = new UserControlKeyTests.Run("ControlContainer = -1",
            child: UserControlKeyTests.Block("VB.CommandButton", "Inside", 0));
        await run.Code($"""
            {(moved ? $"Set {name}.Container = uc1" : "")}
            {name}.Move 0, 0, uc1.Width * 2, uc1.Height
            {name}.ZOrder
            """);
        Dispatcher.UIThread.RunJobs();
        run.Window.UpdateLayout();
        var holder = run.Named("uc1");
        var control = run.Named(name);
        control.Bounds.Width.Should().BeGreaterThan(holder.Bounds.Width);

        // GetVisualsAt answers from the last frame drawn, so draw one with the move in it.
        using var frame = run.Window.CaptureRenderedFrame();
        bool IsAt(double x) => run.Window.GetVisualsAt(holder.TranslatePoint(new Point(x, holder.Bounds.Height / 2), run.Window)!.Value)
            .Any(visual => ReferenceEquals(visual, control) || control.IsVisualAncestorOf(visual));

        IsAt(holder.Bounds.Width - 4).Should().BeTrue("it is drawn up to the edge");
        IsAt(holder.Bounds.Width + 4).Should().BeFalse("the UserControl clips it there");
    }

    // #7504 round 3 exercises the carried Toolbar's own reader with a nested Frame and a project UserControl.
    [AvaloniaFact]
    public void An_UpDown_inside_a_Toolbars_Frame_raises_Change_in_Form_Load()
    {
        var form = ReadForm(Toolbar(Container("VB.Frame", UpDown)), UpDownLoadEvents);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Select(value => value.Value).Should().Equal("change", "load", "activate");
    }

    [AvaloniaFact]
    public async Task An_UpDown_inside_a_Toolbars_UserControl_keeps_its_form_handler_and_UserControl_owner()
    {
        var userControl = UserControlKeyTests.Block("P.UserControl1", "UserControl11", 0, UpDown);
        using var run = new UserControlKeyTests.Run("ControlContainer = -1", FormUpDownChange, UserControlUpDownChange,
            controlName: "UserControl1", blocks: Toolbar(userControl));
        await run.Code("UpDown1.Value = 4");
        using var assertions = new AssertionScope();
        run.Lib.Printed.Should().Equal(new Vb6Value("form"));
        Func<Task> readContainer = () => run.Code("Debug.Print UpDown1.Container Is UserControl11");
        await readContainer.Should().NotThrowAsync();
        run.Lib.Printed.Should().Equal(new Vb6Value("form"), new Vb6Value(true));
    }

    private static string Toolbar(string children) =>
        UserControlKeyTests.Block("MSComctlLib.Toolbar", "Toolbar1", 0, children, extra: "Align = 1");

    [AvaloniaTheory]
    [InlineData("VB.CommandButton")]
    [InlineData("VB.Menu")]
    public void A_carried_control_without_a_child_host_refuses_with_its_saved_container(string containerType) =>
        Refusal(Container(containerType, UpDown))
            .Should().Be($"HexIDE cannot create UpDown1, inside Holder ({containerType}).");

    [AvaloniaTheory]
    [InlineData("MSWinsockLib.Winsock", 6394)]
    [InlineData("InetCtlsObjects.Inet", 6395)]
    public void An_uncreatable_network_control_names_its_issue(string type, int issue) =>
        Refusal($"""
            Begin {type} Network1
                Left = 150
                Top = 450
            End
            """)
            .Should().Be($"HexIDE cannot create Network1 ({type}), which isn't implemented yet (#{issue}).");

    [AvaloniaTheory]
    [InlineData("MSWinsockLib.Winsock", "Winsock1", 6394)]
    [InlineData("InetCtlsObjects.Inet", "Inet1", 6395)]
    public void An_uncreatable_network_control_names_its_saved_Frame(string type, string name, int issue) =>
        Refusal(Container("VB.Frame", $"""
            Begin {type} {name}
                Left = 150
                Top = 450
            End
            """))
            .Should().Be($"HexIDE cannot create {name}, inside Holder (VB.Frame), which isn't implemented yet (#{issue}).");

    // The saved container is named as its file spells it, VB5's ComctlLib included (#824).
    [AvaloniaTheory]
    [InlineData("MSComctlLib.ProgressBar")]
    [InlineData("ComctlLib.ProgressBar")]
    public void A_refusal_names_its_saved_containers_library_as_saved(string type) =>
        Refusal($"""
            Begin {type} Holder
                Left = 300
                Top = 150
                Width = 3000
                Height = 300
                Begin MSWinsockLib.Winsock Winsock1
                    Left = 150
                    Top = 450
                End
            End
            """)
            .Should().Be($"HexIDE cannot create Winsock1, inside Holder ({type}), which isn't implemented yet (#6394).");

    [AvaloniaTheory]
    [InlineData("VB.CommandButton", false)]
    [InlineData("VB.PictureBox", true)]
    public async Task Unhostable_carried_controls_are_all_refused_before_placement_or_Initialize(string type, bool detached)
    {
        var controls = UserControlKeyTests.Block("VB.TextBox", "Text1", 0)
            + Container(type, UpDown + "\n" + UpDown.Replace("UpDown1", "UpDown2"));
        var form = ReadForm(controls, InitializeMarker);
        if (detached)
        {
            var holder = form.Components.Single(component => component.GetPropertyOrDefault(VBProperties.NameProperty) == "Holder");
            holder.SetContainer(new ComponentInstance(FrameComponentClass.Instance, "Detached"));
        }
        await AssertRefusedBeforePlacement(form, $"""
            HexIDE cannot create UpDown1, inside Holder ({type}).
            HexIDE cannot create UpDown2, inside Holder ({type}).
            """);
    }

    // #7594: VB6's designer can't save a control inside a CommandButton, so this refusal is HexIDE's own rule, not
    // measured VB6 behaviour. The Toolbar's contents come from a reader of their own.
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Carried_controls_without_a_child_host_inside_a_Toolbar_are_all_refused_before_placement(bool insideFrame,
        bool winsock)
    {
        var holder = Container("VB.CommandButton", UpDown + "\n" + UpDown.Replace("UpDown1", "UpDown2"));
        var contents = insideFrame ? UserControlKeyTests.Block("VB.Frame", "Frame1", 1, holder) : holder;
        var form = ReadForm(UserControlKeyTests.Block("VB.TextBox", "Text1", 0) + Toolbar(contents)
            + (winsock ? UserControlKeyTests.Block("MSWinsockLib.Winsock", "Winsock1", 2) : ""), InitializeMarker);
        // Each line sorts by its block's place in its own read, so the form's Winsock falls between the Toolbar's two.
        var winsockLine = winsock ? "\nHexIDE cannot create Winsock1 (MSWinsockLib.Winsock), which isn't implemented yet (#6394)." : "";
        await AssertRefusedBeforePlacement(form, "HexIDE cannot create UpDown1, inside Holder (VB.CommandButton)." + winsockLine
            + "\nHexIDE cannot create UpDown2, inside Holder (VB.CommandButton).");
    }

    [AvaloniaTheory]
    [InlineData("MSComCtl2.UpDown")]
    [InlineData("MSComCtl2.Animation")]
    [InlineData("MSComCtl2.DTPicker")]
    public void A_carried_control_in_a_Toolbars_CommandButton_refuses_with_its_saved_container(string type) =>
        Refusal(Toolbar(Container("VB.CommandButton", UserControlKeyTests.Block(type, "Child1", 1))))
            .Should().Be("HexIDE cannot create Child1, inside Holder (VB.CommandButton).");

    // The Toolbar's reader declines a bar whose CommandButton holds a Frame, so the whole bar is refused.
    [AvaloniaFact]
    public void An_UpDown_in_a_Frame_in_a_Toolbars_CommandButton_refuses_with_the_whole_bar() =>
        Refusal(Toolbar(Container("VB.CommandButton", UserControlKeyTests.Block("VB.Frame", "Frame1", 1, UpDown))))
            .Should().StartWith("HexIDE cannot create Toolbar1 (MSComctlLib.Toolbar)");

    // The check reaches the Toolbar's own children too, and leaves a valid placement alone.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_UpDown_a_Toolbar_can_host_still_runs(bool insideFrames)
    {
        var contents = insideFrames
            ? UserControlKeyTests.Block("VB.Frame", "Outer", 1, UserControlKeyTests.Block("VB.PictureBox", "Inner", 2, UpDown))
            : UpDown;
        using var run = new UserControlKeyTests.Run(ReadForm(Toolbar(contents)), activate: true);
        await run.Code($"Debug.Print UpDown1.Container Is {(insideFrames ? "Inner" : "Toolbar1")}");
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(true));
    }

    // #7504 round 3: even within an uncreatable subtree, the refusal names the immediate saved parent.
    [AvaloniaFact]
    public async Task A_refusal_names_each_controls_immediate_saved_parent()
    {
        var form = ReadForm(UserControlKeyTests.Block("VB.TextBox", "Text1", 0) + Container("VB.Frame", """
            Begin Missing.Grid Grid1
                Begin VB.Frame Inner
                    BeginProperty Font
                        Name = "Arial"
                    EndProperty
                    Begin MSWinsockLib.Winsock Winsock1
                        Left = 150
                    End
                End
            End
            """), InitializeMarker);
        await AssertRefusedBeforePlacement(form, """
            HexIDE cannot create Grid1, inside Holder (VB.Frame).
            HexIDE cannot create Inner, inside Grid1 (Missing.Grid).
            HexIDE cannot create Winsock1, inside Inner (VB.Frame), which isn't implemented yet (#6394).
            """);
    }

    private const string InitializeMarker = """
        Private Sub Form_Initialize()
            Debug.Print "initialized"
        End Sub
        """;

    private static async Task AssertRefusedBeforePlacement(FormDefinition form, string message)
    {
        var library = new UserControlKeyTests.Library();
        var window = new UserControlKeyTests.RunWindow();
        var context = new VBWindowContext(library) { Window = window };
        window.Context = context;
        try
        {
            Func<Task> start = async () =>
            {
                VBLoader.PrepareForm(form, context, window.SetContent, null);
                await context.StartAsync();
            };
            var refusal = (await start.Should().ThrowExactlyAsync<NotImplementedException>()).Which;
            using var assertions = new AssertionScope();
            refusal.Message.ReplaceLineEndings().Should().Be(message.ReplaceLineEndings());
            context.InstanceEnv.TryGetOwnVariableLocation("Holder", out _).Should().BeFalse();
            context.InstanceEnv.TryGetOwnVariableLocation("Text1", out _).Should().BeFalse();
            window.Content.Should().BeNull();
            library.Printed.Should().BeEmpty();
        }
        finally
        {
            context.Program?.Abandon();
            window.Close();
        }
    }

    private static string Refusal(string controls)
    {
        var form = ReadForm(controls);
        using var cancel = new CancellationTokenSource();
        Action load = () => _ = VBLoader.RunForm(form, cancel.Token, out _);
        try
        {
            var error = Record.Exception(load);
            return error.Should().BeOfType<NotImplementedException>("loading the form should refuse with the control name, but it reported {0}",
                error?.Message).Which.Message;
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static string Container(string type, string children) => $"""
        Begin {type} Holder
            Caption = "Holder"
            Left = 300
            Top = 150
            Width = 3000
            Height = 1500
        {children}
        End
        """;

    private static FormDefinition ReadForm(string controls, string code = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
                ClientWidth = 4560
                ClientHeight = 3015
            {controls}
            End
            Attribute VB_Name = "Form1"
            {code}
            """;
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"),
            Substitute.For<IDeserializeErrorSink>())!;
        project.AddForm(form);
        return form;
    }
}
