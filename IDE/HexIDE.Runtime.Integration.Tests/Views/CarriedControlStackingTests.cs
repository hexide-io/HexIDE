using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class CarriedControlStackingTests
{
    // #7536 reproduced the reversed hit order in a Frame and a PictureBox at 150% scaling.
    // The first-block rule comes from docs/vb6-fidelity-oracle/where-vb6s-designer-puts-a-controls-block.md.
    [AvaloniaTheory]
    [InlineData(null, 1)]
    [InlineData(null, 1.5)]
    [InlineData("VB.Frame", 1)]
    [InlineData("VB.Frame", 1.5)]
    [InlineData("VB.PictureBox", 1)]
    [InlineData("VB.PictureBox", 1.5)]
    public async Task The_first_saved_UpDown_receives_the_click(string? host, double scaling)
    {
        var controls = Block("MSComCtl2.UpDown", "UpDown1") + Block("MSComCtl2.UpDown", "UpDown2");
        if (host is not null)
            controls = $"""
                Begin {host} Holder
                    Left = 300
                    Top = 150
                    Width = 3000
                    Height = 1500
                {controls}
                End
                """;
        using var run = Run(controls, """
            Private Sub UpDown1_Change()
                Debug.Print "UpDown1_Change"
            End Sub
            Private Sub UpDown2_Change()
                Debug.Print "UpDown2_Change"
            End Sub
            """);

        if (host is not null)
            Named(run, "UpDown1").Parent.Should().BeSameAs(((IVBContainerControl)Named(run, "Holder")).ChildHost);
        ClickOverlap(run, scaling);
        await run.Code("Debug.Print UpDown1.Value, UpDown2.Value");

        run.Lib.Printed.Should().Equal(new Vb6Value("UpDown1_Change"), new Vb6Value(1L), new Vb6Value(0L));
    }

    // #7536 round 5 measured this overlap in HexIDE on the merge base and on the branch.
    [AvaloniaTheory]
    [InlineData("VB.Frame", 1)]
    [InlineData("VB.Frame", 1.5)]
    [InlineData("VB.PictureBox", 1)]
    [InlineData("VB.PictureBox", 1.5)]
    public void An_UpDown_inside_an_MDI_childs_container_receives_the_click(string host, double scaling)
    {
        var run = MDIChildRuntimeTests.Run("Form1.Show\nDoEvents", designerLines: HolderWithUpDown(host),
            scaling: scaling, input: window => ClickAtOverlap(window, window.GetVisualDescendants().OfType<VBUpDown>().Single()),
            form1Events: OverlapHandlers);

        run.Errors.Should().BeEmpty();
        run.Log.Should().EndWith("UpDown1_Change 1");
    }

    [AvaloniaTheory]
    [InlineData("VB.Frame", 1)]
    [InlineData("VB.Frame", 1.5)]
    [InlineData("VB.PictureBox", 1)]
    [InlineData("VB.PictureBox", 1.5)]
    public void An_UpDown_inside_a_UserControls_own_container_raises_Change_in_the_UserControl(string host, double scaling)
    {
        using var run = new UserControlKeyTests.Run("ClientHeight = 1500\n" + HolderWithUpDown(host),
            controlCode: OverlapHandlers, blocks: """
                Begin P.Dial uc1
                    Width = 1200
                    Height = 1500
                End

                """);

        ClickOverlap(run, scaling);

        run.Lib.Printed.Should().Equal(new Vb6Value("UpDown1_Change 1"));
    }

    private static string HolderWithUpDown(string type) => $"""
        Begin {type} Holder
            Left = 0
            Top = 0
            Width = 1200
            Height = 1500
        {Block("MSComCtl2.UpDown", "UpDown1")}
        End
        """;

    private const string OverlapHandlers = """
        Private Sub UpDown1_Change()
            Debug.Print "UpDown1_Change " & UpDown1.Value
        End Sub
        Private Sub Holder_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
            Debug.Print "Holder_MouseDown " & UpDown1.Value
        End Sub
        """;

    // #7536 round 6 compares these clicks against main in all three hosts and at both scalings.
    [AvaloniaTheory]
    [InlineData("Form", "VB.Frame", "VB.PictureBox", 1)]
    [InlineData("Form", "VB.Frame", "VB.PictureBox", 1.5)]
    [InlineData("Form", "VB.PictureBox", "VB.Frame", 1)]
    [InlineData("Form", "VB.PictureBox", "VB.Frame", 1.5)]
    [InlineData("MDI child", "VB.Frame", "VB.PictureBox", 1)]
    [InlineData("MDI child", "VB.Frame", "VB.PictureBox", 1.5)]
    [InlineData("MDI child", "VB.PictureBox", "VB.Frame", 1)]
    [InlineData("MDI child", "VB.PictureBox", "VB.Frame", 1.5)]
    [InlineData("UserControl", "VB.Frame", "VB.PictureBox", 1)]
    [InlineData("UserControl", "VB.Frame", "VB.PictureBox", 1.5)]
    [InlineData("UserControl", "VB.PictureBox", "VB.Frame", 1)]
    [InlineData("UserControl", "VB.PictureBox", "VB.Frame", 1.5)]
    public void An_UpDown_inside_two_nested_containers_receives_the_click(
        string host, string outer, string inner, double scaling)
    {
        var blocks = ContainerBlock(outer, "Outer", ContainerBlock(inner, "Holder", Block("MSComCtl2.UpDown", "UpDown1")));
        AssertOverlap(host, scaling, blocks, """
            Private Sub Holder_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
                Debug.Print "holder " & UpDown1.Value
            End Sub
            """, "up1 1");
    }

    // The first saved block is on top within its plane (in-box-controls-the-animation.md, #1096). A carried FlatScrollBar
    // and UpDown overlapping in a Frame follow it in VB6 SP6, measured 2026-12-22 (how-a-running-form-stacks-its-controls.md,
    // "Carried controls in a Frame, and project UserControls").
    [AvaloniaTheory]
    [InlineData("Form", 1)]
    [InlineData("Form", 1.5)]
    [InlineData("MDI child", 1)]
    [InlineData("MDI child", 1.5)]
    [InlineData("UserControl", 1)]
    [InlineData("UserControl", 1.5)]
    public void A_carried_FlatScrollBar_saved_before_the_UpDown_receives_the_click(string host, double scaling)
    {
        var blocks = ContainerBlock("VB.Frame", "Holder", FlatScrollBarBlock("Flat1") + Block("MSComCtl2.UpDown", "UpDown1"));
        AssertOverlap(host, scaling, blocks, """
            Private Sub Flat1_Change()
                Debug.Print "flat " & Flat1.Value
            End Sub
            """, "flat 4");
    }

    // VB6 SP6 put the UpDown first in sa Form2 (#7659, how-a-running-form-stacks-its-controls.md).
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void A_carried_UpDown_saved_before_the_FlatScrollBar_receives_the_click(double scaling)
    {
        var blocks = ContainerBlock("VB.Frame", "Holder", Block("MSComCtl2.UpDown", "UpDown1") + FlatScrollBarBlock("FlatScrollBar1"));
        AssertOverlap("Form", scaling, blocks, """
            Private Sub FlatScrollBar1_Change()
                Debug.Print "flat " & FlatScrollBar1.Value
            End Sub
            """, "up1 1");
    }

    // Exercise the first-block rule for carried controls (#7659, how-a-running-form-stacks-its-controls.md)
    // on a form with no UpDown or Animation to trigger the restack.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void The_first_of_two_carried_FlatScrollBars_receives_the_click(double scaling)
    {
        var blocks = ContainerBlock("VB.Frame", "Holder", FlatScrollBarBlock("FlatScrollBar1") + FlatScrollBarBlock("FlatScrollBar2"));
        using var run = Run(blocks, """
            Private Sub FlatScrollBar1_Change()
                Debug.Print "flat1 " & FlatScrollBar1.Value
            End Sub
            Private Sub FlatScrollBar2_Change()
                Debug.Print "flat2 " & FlatScrollBar2.Value
            End Sub
            """);

        ClickOverlap(run, scaling, "FlatScrollBar1");

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value("flat1 4"));
    }

    // #7536 round 7 pins main's click routing until #7594 refuses this nesting.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void An_UpDown_placed_on_the_form_canvas_by_the_Toolbar_fallback_receives_the_click(double scaling)
    {
        var blocks = $"""
            Begin MSComctlLib.Toolbar Toolbar1
                Align = 1
                Width = 4560
                Height = 1050
                Begin VB.CommandButton Holder
                    Left = 150
                    Top = 450
                    Width = 900
                    Height = 495
            {Block("MSComCtl2.UpDown", "UpDown1")}
                End
            End
            """;
        AssertOverlap("Form", scaling, blocks, """
            Private Sub Holder_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
                Debug.Print "holder " & UpDown1.Value
            End Sub
            """, "up1 1");
    }

    // This spelling of _version leaves the FlatScrollBar carried.
    private static string FlatScrollBarBlock(string name) => $"""
        Begin MSComCtl2.FlatScrollBar {name}
            Left = 150
            Top = 450
            Width = 255
            Height = 495
            _version = 393216
            Value = 5
            Orientation = 0
        End

        """;

    [AvaloniaTheory]
    [InlineData("Form", 1)]
    [InlineData("Form", 1.5)]
    [InlineData("MDI child", 1)]
    [InlineData("MDI child", 1.5)]
    [InlineData("UserControl", 1)]
    [InlineData("UserControl", 1.5)]
    public void A_button_saved_before_the_Frame_receives_the_click_when_an_Animation_is_present(string host, double scaling)
    {
        var blocks = Block("VB.CommandButton", "Command1") + HolderWithUpDown("VB.Frame") + "\n" + """
            Begin MSComCtl2.Animation Animation1
                Left = 1800
                Width = 900
                Height = 600
            End

            """;
        AssertOverlap(host, scaling, blocks, """
            Private Sub Command1_Click()
                Debug.Print "button " & UpDown1.Value
            End Sub
            """, "button 0");
    }

    private static string ContainerBlock(string type, string name, string children) => $"""
        Begin {type} {name}
            Left = 0
            Top = 0
            Width = 1200
            Height = 1500
        {children}
        End

        """;

    private static void AssertOverlap(string host, double scaling, string blocks, string otherHandlers, string expected)
    {
        var code = """
            Private Sub UpDown1_Change()
                Debug.Print "up1 " & UpDown1.Value
            End Sub

            """ + otherHandlers;
        if (host == "MDI child")
        {
            var child = MDIChildRuntimeTests.Run("Form1.Show\nDoEvents", designerLines: blocks,
                scaling: scaling, input: window => ClickAtOverlap(window, window.GetVisualDescendants().OfType<VBUpDown>().Single()),
                form1Events: code);

            child.Errors.Should().BeEmpty();
            child.Log.Should().EndWith(expected);
            return;
        }

        using var run = host == "UserControl"
            ? new UserControlKeyTests.Run("ClientHeight = 1500\n" + blocks, controlCode: code, blocks: """
                Begin P.Dial uc1
                    Width = 2400
                    Height = 1500
                End

                """)
            : Run(blocks, code);
        ClickOverlap(run, scaling);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(expected));
    }

    [AvaloniaTheory]
    [InlineData(true, "Command1_Click")]
    [InlineData(false, "UpDown1_Change")]
    public void The_first_saved_windowed_control_receives_the_click(bool buttonFirst, string handler)
    {
        var button = Block("VB.CommandButton", "Command1");
        var upDown = Block("MSComCtl2.UpDown", "UpDown1");
        using var run = Run(buttonFirst ? button + upDown : upDown + button, """
            Private Sub Command1_Click()
                Debug.Print "Command1_Click"
            End Sub
            Private Sub UpDown1_Change()
                Debug.Print "UpDown1_Change"
            End Sub
            """);

        ClickOverlap(run, 1.5);

        run.Lib.Printed.Should().Equal(new Vb6Value(handler));
    }

    // The running form's windowless plane is measured in how-a-running-form-stacks-its-controls.md.
    [AvaloniaFact]
    public void A_Label_saved_first_is_below_the_carried_UpDown()
    {
        using var run = Run(Block("VB.Label", "Label1") + Block("MSComCtl2.UpDown", "UpDown1"));

        Named(run, "Label1").ZIndex.Should().BeLessThan(Named(run, "UpDown1").ZIndex);
    }

    // A project UserControl takes the plane its .ctl's Windowless setting gives it (usercontrol-files.md), as VB6 SP6 was
    // measured doing on 2026-12-22 (how-a-running-form-stacks-its-controls.md, "Carried controls in a Frame, and project
    // UserControls").
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public async Task A_windowless_UserControl_saved_first_is_below_the_carried_UpDown(double scaling)
    {
        using var run = new UserControlKeyTests.Run("Windowless = -1",
            blocks: Block("P.Dial", "uc1") + Block("MSComCtl2.UpDown", "UpDown1"), formCode: """
            Private Sub UpDown1_Change()
                Debug.Print "UpDown1_Change"
            End Sub
            """);

        ClickOverlap(run, scaling);
        await run.Code("Debug.Print UpDown1.Value");

        run.Lib.Printed.Should().Equal(new Vb6Value("UpDown1_Change"), new Vb6Value(1L));
    }

    [AvaloniaFact]
    public void A_windowless_UserControl_saved_first_is_below_the_CommandButton()
    {
        using var run = new UserControlKeyTests.Run("Windowless = -1",
            blocks: Block("P.Dial", "uc1") + Block("VB.CommandButton", "Command1"), formCode: """
            Private Sub Command1_Click()
                Debug.Print "Command1_Click"
            End Sub
            """);

        ClickOverlap(run, 1.5, "Command1");

        run.Lib.Printed.Should().Equal(new Vb6Value("Command1_Click"));
    }

    [AvaloniaFact]
    public async Task A_windowed_UserControl_saved_first_receives_the_click()
    {
        using var run = new UserControlKeyTests.Run("", blocks: Block("P.Dial", "uc1") + Block("MSComCtl2.UpDown", "UpDown1"));
        var pressed = 0;
        Named(run, "uc1").PointerPressed += (_, _) => pressed++;

        ClickOverlap(run, 1.5);
        await run.Code("Debug.Print UpDown1.Value");

        pressed.Should().Be(1);
        run.Lib.Printed.Should().Equal(new Vb6Value(0L));
    }

    // #7631: an element loaded into a UserControl array takes its .ctl's plane, so it goes under its template as a loaded
    // CommandButton goes under its own (#1497). With only the template's plane read from the .ctl, a windowless element
    // landed in the windowed plane, above its template even after the template's ZOrder 0. In VB6 SP6 a loaded element goes
    // under its template, windowless as windowed, measured 2026-12-22 (how-a-running-form-stacks-its-controls.md, "Carried
    // controls in a Frame, and project UserControls").
    [AvaloniaTheory]
    [InlineData("Windowless = -1", 1, "")]
    [InlineData("Windowless = -1", 1.5, "")]
    [InlineData("Windowless = -1", 1, "uc1(0).ZOrder 0")]
    [InlineData("Windowless = -1", 1.5, "uc1(0).ZOrder 0")]
    [InlineData("", 1, "")]
    [InlineData("", 1.5, "")]
    [InlineData("", 1.5, "uc1(0).ZOrder 0")]
    public async Task A_loaded_UserControl_element_goes_under_its_template(string windowless, double scaling, string then)
    {
        using var run = new UserControlKeyTests.Run(windowless + LabelInside, controlCode: LabelPrintsIndex,
            blocks: UserControlKeyTests.Block("P.Dial", "uc1", 1, extra: "Index = 0"));
        await run.Code($"Load uc1(1)\nuc1(1).Visible = True\n{then}\n");
        run.Lib.Printed.Clear();

        ClickElement(run, "uc1", 0, scaling);

        run.Lib.Printed.Should().Equal(new Vb6Value("index 0"));
    }

    // #7641, Forms P, Q and R in what-zorder-does-at-run-time.md (VB6 SP6 native and p-code).
    [AvaloniaTheory]
    [InlineData("", "Extender.ZOrder 0", 1, "index 0")]
    [InlineData("", "Extender.ZOrder 0", 1.5, "index 0")]
    [InlineData("Windowless = -1", "Extender.ZOrder 0", 1, "index 1")]
    [InlineData("Windowless = -1", "Extender.ZOrder 0", 1.5, "index 1")]
    [InlineData("Windowless = -1", "", 1, "LabelF")]
    [InlineData("Windowless = -1", "", 1.5, "LabelF")]
    public async Task A_loaded_UserControls_Resize_can_restack_a_windowless_element(string windowless, string resizeCall,
        double scaling, string expectedClick)
    {
        var label = windowless.Length == 0 ? "" : UserControlKeyTests.Block("VB.Label", "LabelF", 1);
        using var run = new UserControlKeyTests.Run(windowless + LabelInside, controlCode: LabelPrintsIndex + $$"""
            Private Sub UserControl_Resize()
                If Extender.Index <> 1 Then Exit Sub
                {{resizeCall}}
                Debug.Print "resize 1"
            End Sub
            """, formCode: """
            Private Sub LabelF_Click()
                Debug.Print "LabelF"
            End Sub
            """, blocks: label + UserControlKeyTests.Block("P.Dial", "uc1", 1, extra: "Index = 0"));

        // Before Load, so the element is created at this scaling too.
        run.Window.SetRenderScaling(scaling);
        await run.Code("Load uc1(1)");
        run.Lib.Printed.Should().Equal(new Vb6Value("resize 1"));
        await run.Code("uc1(1).Visible = True");

        ClickElement(run, "uc1", 0, scaling);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value("resize 1"), new Vb6Value(expectedClick));
    }

    // #7641, Form S in what-zorder-does-at-run-time.md (VB6 SP6 native and p-code).
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public async Task A_loaded_CommandButton_brought_to_the_front_after_Load_receives_the_click(double scaling)
    {
        using var run = Run(UserControlKeyTests.Block("VB.CommandButton", "Command1", 1, extra: "Index = 0"), """
            Private Sub Command1_Click(Index As Integer)
                Debug.Print "command " & Index
            End Sub
            """);
        // Before Load, so the element is created at this scaling too.
        run.Window.SetRenderScaling(scaling);
        await run.Code("Load Command1(1)\nCommand1(1).Visible = True\nCommand1(1).ZOrder 0");

        ClickElement(run, "Command1", 0, scaling);

        run.Lib.Printed.Should().Equal(new Vb6Value("command 1"));
    }

    [AvaloniaFact]
    public async Task A_loaded_windowless_UserControl_element_brought_to_the_front_stays_under_a_CommandButton()
    {
        using var run = new UserControlKeyTests.Run("Windowless = -1" + LabelInside, controlCode: LabelPrintsIndex, formCode: """
            Private Sub Command1_Click()
                Debug.Print "Command1_Click"
            End Sub
            """, blocks: UserControlKeyTests.Block("P.Dial", "uc1", 1, extra: "Index = 0")
                + UserControlKeyTests.Block("VB.CommandButton", "Command1", 1));
        await run.Code("Load uc1(1)\nuc1(1).Visible = True\nuc1(1).ZOrder 0\n");
        run.Lib.Printed.Clear();

        ClickElement(run, "uc1", 1, 1.5);

        run.Lib.Printed.Should().Equal(new Vb6Value("Command1_Click"));
    }

    private const string LabelInside = "\nBegin VB.Label Label1\nWidth = 1200\nHeight = 375\nEnd\n";
    private const string LabelPrintsIndex = "Private Sub Label1_Click()\nDebug.Print \"index \" & Extender.Index\nEnd Sub\n";

    private static void ClickElement(UserControlKeyTests.Run run, string name, int index, double scaling)
    {
        run.Window.SetRenderScaling(scaling);
        Dispatcher.UIThread.RunJobs();
        run.Window.UpdateLayout();
        var element = run.Window.GetVisualDescendants().OfType<Control>()
            .Single(control => VBProps.GetName(control) == name && VBProps.GetIndex(control) == index);
        var point = element.TranslatePoint(new Point(5, 3), run.Window)!.Value;
        run.Window.MouseDown(point, MouseButton.Left);
        run.Window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void The_first_saved_button_is_on_top_with_only_modelled_controls()
    {
        // Use the runtime reader's registration so this Toolbar is modelled in the fixture.
        var registry = new Dictionary<string, ComponentBaseClass>
        {
            [ToolbarComponentClass.Instance.VBTypeName] = ToolbarComponentClass.Instance,
        };
        var toolbar = """
            Begin MSComctlLib.Toolbar Toolbar1
                Align = 1
                Width = 4560
                Height = 420
            End

            """;
        using var run = Run(Block("VB.CommandButton", "Command1") + Block("VB.CommandButton", "Command2") + toolbar,
            components: registry);

        Named(run, "Toolbar1").Should().BeOfType<VBToolbar>();
        Named(run, "Command1").ZIndex.Should().BeGreaterThan(Named(run, "Command2").ZIndex);
    }

    private static Control Named(UserControlKeyTests.Run run, string name) =>
        run.Window.GetVisualDescendants().OfType<Control>().Single(control => VBProps.GetName(control) == name);

    private static void ClickOverlap(UserControlKeyTests.Run run, double scaling, string target = "UpDown1")
    {
        run.Window.SetRenderScaling(scaling);
        Dispatcher.UIThread.RunJobs();
        run.Window.UpdateLayout();
        ClickAtOverlap(run.Window, Named(run, target));
    }

    private static void ClickAtOverlap(Window window, Control target)
    {
        var point = target.TranslatePoint(new Point(5, 3), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static string Block(string type, string name) => $"""
        Begin {type} {name}
            Left = 150
            Top = 450
            Width = 255
            Height = 495
        End

        """;

    private static UserControlKeyTests.Run Run(string controls, string code = "",
        IReadOnlyDictionary<string, ComponentBaseClass>? components = null)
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
            Substitute.For<IDeserializeErrorSink>(), extraComponents: components)!;
        project.AddForm(form);
        return new UserControlKeyTests.Run(form);
    }
}
