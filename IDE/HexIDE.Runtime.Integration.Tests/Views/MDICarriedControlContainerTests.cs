using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Integration.Tests.Views.MDIChildRuntimeTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class MDICarriedControlContainerTests
{
    private const string UpDown = """
        Begin MSComCtl2.UpDown UpDown1
            Left = 150
            Top = 150
            Width = 255
            Height = 495
        End
        """;

    private const string TextBox = """
        Begin VB.TextBox Text1
            Left = 450
            Top = 150
            Width = 1200
            Height = 315
            Text = "2"
        End
        """;

    private const string UserControlSource = """
        VERSION 5.00
        Begin VB.UserControl UserControl1
           ClientHeight = 1500
           ClientWidth = 3000
           ScaleHeight = 1500
           ScaleWidth = 3000
           ControlContainer = -1
        End
        Attribute VB_Name = "UserControl1"
        """;

    // #7528 applies the ordinary-form container rule from #7504 to MDI children.
    [AvaloniaTheory]
    [InlineData("VB.PictureBox", 1)]
    [InlineData("VB.PictureBox", 1.5)]
    [InlineData("VB.Frame", 1)]
    [InlineData("VB.Frame", 1.5)]
    public void A_carried_UpDown_follows_its_container_on_an_MDI_child(string containerType, double scaling)
    {
        var states = new List<(Point? Position, bool Drawn)>();
        var run = Run("""
            Form1.Show
            DoEvents
            Debug.Print Form1.UpDown1.Container Is Form1.Holder
            Debug.Print "shown"
            Form1.Holder.Visible = False
            DoEvents
            Debug.Print "hidden"
            Form1.Holder.Move 900, 450
            Form1.Holder.Visible = True
            DoEvents
            Debug.Print "moved"
            """, designerLines: Holder(containerType), scaling: scaling, clientWidth: 4560,
            errorSink: Substitute.For<IDeserializeErrorSink>(), onOutput: (window, line) =>
        {
            if (line is not ("shown" or "hidden" or "moved"))
                return;
            window.UpdateLayout();
            var child = window.GetVisualDescendants().OfType<MdiChildFrame>().Single();
            var upDown = child.GetVisualDescendants().OfType<VBUpDown>().Single();
            states.Add((upDown.TranslatePoint(default, child), upDown.IsEffectivelyVisible
                && upDown.GetSelfAndVisualAncestors().All(ancestor => ancestor.Opacity > 0)));
        }, input: window => AssertPlacement(window, "Holder"));

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("True", "shown", "hidden", "moved");
        states.Select(state => state.Drawn).Should().Equal(true, false, true);
        states[0].Position.Should().NotBeNull();
        states[2].Position.Should().Be(states[0].Position!.Value + new Vector(40, 20));
    }

    // #7528 covers saved-owner registration. See usercontrol-containers-drawing-and-events.md for Container reads.
    [AvaloniaFact]
    public void A_carried_UpDown_reads_its_saved_UserControl_as_Container_on_an_MDI_child()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Debug.Print Form1.UpDown1.Container Is Form1.Holder
            """, designerLines: Holder("P.UserControl1"), userControlName: "UserControl1", userControlSource: UserControlSource,
            errorSink: Substitute.For<IDeserializeErrorSink>(), input: window => AssertPlacement(window, "Holder"));

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainSingle(line => line == "True");
    }

    // #2458 measures UpDown Change during Form_Load. The child already dispatches it before #7528.
    [AvaloniaFact]
    public void A_carried_UpDown_raises_Change_in_the_MDI_child_during_Load()
    {
        var run = Run("Form1.Show", designerLines: Holder("VB.PictureBox"), errorSink: Substitute.For<IDeserializeErrorSink>(),
            form1Load: """
                UpDown1.Value = 4
                Debug.Print "after assignment"
                """, form1Events: """
                Private Sub UpDown1_Change()
                    Debug.Print "change"
                End Sub
                """);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("Form1 Load", "change", "after assignment");
        run.Log.Should().ContainSingle(line => line == "change");
    }

    // #7528 applies the Form_Load order measured in in-box-controls-the-updown.md (#2458) to MDI forms and children.
    [AvaloniaTheory]
    [InlineData("Form1", true)]
    [InlineData("MDIForm1", false)]
    [InlineData("Form1", false)]
    public void A_saved_UpDown_raises_its_buddys_Change_first_during_Load(string form, bool ordinaryForm)
    {
        const string load = """
            Set UpDown1.BuddyControl = Text1
            UpDown1.SyncBuddy = True
            UpDown1.Min = 0
            UpDown1.Max = 10
            UpDown1.Value = 4
            Debug.Print "Tag=" & Me.Tag
            """;
        const string events = """
            Private Sub Text1_Change()
                Dim text As String
                text = Text1.Text
                Debug.Print "T[" & text & "]"
                Me.Tag = "changed"
            End Sub
            Private Sub UpDown1_Change()
                Debug.Print "U" & CStr(UpDown1.Value)
            End Sub
            """;
        var main = $"{form}.Show";
        var errorSink = Substitute.For<IDeserializeErrorSink>();
        var run = form == "MDIForm1"
            ? Run(main, mdiBlocks: InAlignedPictureBox("Begin VB.Image Image1", UpDown),
                mdiLoad: load, mdiEvents: events, errorSink: errorSink)
            : Run(main, designerLines: Holder("VB.PictureBox", TextBox + "\n" + UpDown), ordinaryForm: ordinaryForm,
                form1Load: load, form1Events: events, errorSink: errorSink);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("T[", StringComparison.Ordinal) || line.StartsWith('U')
            || line.StartsWith("Tag=", StringComparison.Ordinal)).Should().Equal("T[4]", "U4", "Tag=changed");
    }

    // #7528 covers the TextBox's Change dispatch during Load independently of UpDown's buddy binding.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_saved_TextBox_in_a_PictureBox_raises_Change_during_Load(bool mdiForm)
    {
        const string load = """
            Text1.Text = "x"
            Debug.Print "after assignment"
            """;
        const string events = """
            Private Sub Text1_Change()
                Debug.Print "text change"
            End Sub
            """;
        var run = mdiForm
            ? Run("MDIForm1.Show", mdiBlocks: MDIPictureBoxControlsTests.ParentControls, mdiLoad: load, mdiEvents: events)
            : Run("Form1.Show", designerLines: Holder("VB.PictureBox", TextBox), form1Load: load, form1Events: events);

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder(mdiForm ? "MDIForm1 Load|False" : "Form1 Load", "text change", "after assignment");
        run.Log.Should().ContainSingle(line => line == "text change");
    }

    // #7504 routes the hosted control's event to its declaring form. #7528 covers the same route on an MDI child.
    [AvaloniaFact]
    public void A_saved_control_hosted_by_a_UserControl_raises_its_event_in_the_MDI_child()
    {
        const string formEvents = """
            Private Sub Command1_Click()
                Debug.Print "form click"
            End Sub
            """;
        const string userControlEvents = """
            Private Sub Command1_Click()
                Debug.Print "user control click"
            End Sub
            """;
        var run = Run("""
            Form1.Show
            DoEvents
            Form1.Command1.Value = True
            """, designerLines: Holder("P.UserControl1", UserControlKeyTests.Block("VB.CommandButton", "Command1", 1)),
            form1Events: formEvents, userControlName: "UserControl1", userControlSource: UserControlSource + "\n" + userControlEvents);

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line is "form click" or "user control click").Should().Equal("form click");
    }

    [AvaloniaFact]
    public void A_carried_UpDown_without_a_child_host_refuses_before_the_MDI_child_initializes()
    {
        var run = Run("Load Form1", designerLines: Holder("VB.CommandButton"), errorSink: Substitute.For<IDeserializeErrorSink>());

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should()
            .Be("HexIDE cannot create UpDown1, inside Holder (VB.CommandButton).");
        run.Log.Should().NotContain("Form1 Initialize");
    }

    // #7528 applies the containment measured for intrinsic controls in project ra (oracle PR #7241).
    [AvaloniaTheory]
    [InlineData("Picture1", "Begin VB.Image Image1")]
    [InlineData("Frame1", "Begin VB.Label Label2")]
    public void A_carried_UpDown_uses_its_saved_container_in_an_aligned_MDI_PictureBox(string owner, string marker)
    {
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            Debug.Print MDIForm1.UpDown1.Container Is MDIForm1.{owner}
            """, mdiBlocks: InAlignedPictureBox(marker, UpDown), errorSink: Substitute.For<IDeserializeErrorSink>(),
            input: window => AssertPlacement(window, owner));

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainSingle(line => line == "True");
    }

    [AvaloniaFact]
    public void An_uncreatable_carried_control_names_its_saved_MDI_PictureBox()
    {
        var run = Run("Load MDIForm1", mdiBlocks: InAlignedPictureBox("Begin VB.Image Image1", """
            Begin MSWinsockLib.Winsock Control1
                Left = 900
                Top = 405
                Width = 900
                Height = 330
                TabIndex = 10
            End
            """), errorSink: Substitute.For<IDeserializeErrorSink>());

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should()
            .Be("HexIDE cannot create Control1, inside Picture1 (VB.PictureBox), which isn't implemented yet (#6394).");
        run.Log.Should().BeEmpty();
    }

    private static void AssertPlacement(Window window, string owner)
    {
        var upDown = window.GetVisualDescendants().OfType<VBUpDown>().Single();
        var container = window.GetVisualDescendants().OfType<Control>().Single(control => VBProps.GetName(control) == owner);
        var host = container is VBUserControl userControl
            ? userControl.ContainerHost
            : container.Should().BeAssignableTo<IVBContainerControl>().Which.ChildHost;
        host.Should().NotBeNull();
        upDown.GetVisualAncestors().Should().Contain(host);
        upDown.TranslatePoint(default, host!).Should().Be(new Point(10, 10));
    }

    private static string Holder(string type, string contents = UpDown) => $"""
        Begin {type} Holder
            Left = 300
            Top = 150
            Width = 2400
            Height = 1500
        {contents}
        End
        """;

    private static string InAlignedPictureBox(string marker, string block) =>
        MDIPictureBoxControlsTests.ParentControls.Replace(marker, block + "\n" + marker);
}
