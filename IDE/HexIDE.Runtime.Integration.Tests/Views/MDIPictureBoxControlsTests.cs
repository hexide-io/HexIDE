using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Integration.Tests.Views.MDIChildRuntimeTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 /make, native and p-code, project ra: https://github.com/hexide-io/HexIDE/pull/7241.
public class MDIPictureBoxControlsTests
{
    private const string ChildTextBox = """
           Begin VB.TextBox Text1
              Left = 60
              Top = 60
              Width = 1200
              Height = 300
              TabIndex = 0
           End
        """;

    private const string ParentControls = """
           Begin VB.PictureBox Picture1
              Align = 1
              Height = 900
              TabIndex = 0
              Begin VB.Image Image1
                 Left = 3900
                 Top = 60
                 Width = 240
                 Height = 240
              End
              Begin VB.Line Line1
                 X1 = 60
                 Y1 = 810
                 X2 = 4140
                 Y2 = 810
              End
              Begin VB.Label Label1
                 Left = 3900
                 Top = 360
                 TabIndex = 9
              End
              Begin VB.PictureBox Picture2
                 Left = 3000
                 Top = 60
                 Width = 840
                 Height = 660
                 TabIndex = 7
                 Begin VB.Label Label3
                    Left = 60
                    Top = 60
                    TabIndex = 8
                 End
              End
              Begin VB.Frame Frame1
                 Left = 1860
                 Top = 60
                 Width = 1080
                 Height = 720
                 TabIndex = 4
                 Begin VB.Label Label2
                    Left = 60
                    Top = 480
                    TabIndex = 6
                 End
                 Begin VB.OptionButton Option1
                    Left = 60
                    Top = 240
                    Width = 960
                    Height = 240
                    TabIndex = 5
                 End
              End
              Begin VB.CheckBox Check1
                 Left = 60
                 Top = 420
                 Width = 720
                 Height = 300
                 TabIndex = 3
              End
              Begin VB.CommandButton Command1
                 Left = 840
                 Top = 60
                 Width = 960
                 Height = 300
                 TabIndex = 2
              End
              Begin VB.TextBox Text1
                 Left = 60
                 Top = 60
                 Width = 720
                 Height = 300
                 TabIndex = 1
              End
           End
           Begin VB.Menu mnuFile
              Caption = "&File"
              Begin VB.Menu mnuExit
                 Caption = "E&xit"
              End
           End
        """;

    private const string ParentEvents = """
        Private Sub Picture1_Resize()
            Debug.Print "Picture1 Resize"
        End Sub
        Private Sub Picture1_GotFocus()
            Debug.Print "Picture1 GotFocus"
        End Sub
        Private Sub Picture1_LostFocus()
            Debug.Print "Picture1 LostFocus"
        End Sub
        Private Sub Text1_GotFocus()
            Debug.Print "M Text1 GotFocus"
        End Sub
        Private Sub Text1_LostFocus()
            Debug.Print "M Text1 LostFocus"
        End Sub
        Private Sub Command1_GotFocus()
            Debug.Print "Command1 GotFocus"
        End Sub
        Private Sub Command1_LostFocus()
            Debug.Print "Command1 LostFocus"
        End Sub
        Private Sub Command1_Click()
            Debug.Print "Command1 Click"
        End Sub
        Private Sub Check1_Click()
            Debug.Print "Check1 Click"
        End Sub
        Private Sub Option1_Click()
            Debug.Print "Option1 Click"
        End Sub
        """;

    private const string ChildEvents = """
        Private Sub Text1_GotFocus()
            Debug.Print "F1 Text1 GotFocus"
        End Sub
        Private Sub Text1_LostFocus()
            Debug.Print "F1 Text1 LostFocus"
        End Sub
        """;

    private static string FocusState(bool childActive = true, bool childFocused = false)
    {
        var activeChild = childActive ? "MDIForm1.ActiveForm.Name" : "TypeName(MDIForm1.ActiveForm)";
        var childControl = childActive ? """ & "|" & Form1.ActiveControl.Name""" : "";
        var focusedForm = childFocused ? "Form1" : "MDIForm1";
        return $"""
            Debug.Print Screen.ActiveForm.Name & "|" & Screen.ActiveControl.Name & "|" & {activeChild} & "|" & MDIForm1.ActiveControl.Name{childControl}
            If Not (Screen.ActiveControl Is {focusedForm}.ActiveControl) Then Debug.Print "Screen.ActiveControl belongs to the wrong form"
            {(childActive ? """If MDIForm1.ActiveControl Is Form1.ActiveControl Then Debug.Print "The MDI form returned the child's control" """ : "")}
            """;
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Focus_and_Click_follow_the_measured_order(double scaling)
    {
        var run = Run($"""
            MDIForm1.Show
            Debug.Print "MDI Show returned"
            DoEvents
            {FocusState(childActive: false)}
            Debug.Print CStr(MDIForm1.ScaleHeight)
            Form1.Show
            Debug.Print "Form1 Show returned"
            DoEvents
            {FocusState(childFocused: true)}
            MDIForm1.Text1.SetFocus
            Debug.Print "MDI Text1 SetFocus returned"
            DoEvents
            {FocusState()}
            Form1.Text1.SetFocus
            Debug.Print "Form1 Text1 SetFocus returned"
            DoEvents
            {FocusState(childFocused: true)}
            MDIForm1.Command1.SetFocus
            Debug.Print "Command1 SetFocus returned"
            DoEvents
            {FocusState()}
            MDIForm1.Command1.Value = True
            Debug.Print "Command1 Value returned"
            DoEvents
            {FocusState()}
            MDIForm1.Check1.Value = 1
            Debug.Print "Check1 Value returned"
            MDIForm1.Option1.Value = True
            Debug.Print "Option1 Value returned"
            DoEvents
            {FocusState()}
            MDIForm1.Text1.SetFocus
            DoEvents
            Form1.SetFocus
            Debug.Print "Form1 SetFocus returned"
            DoEvents
            {FocusState(childFocused: true)}
            MDIForm1.Text1.SetFocus
            Unload Form1
            Debug.Print "Unload Form1 returned"
            DoEvents
            {FocusState(childActive: false)}
            """, designerLines: ChildTextBox, scaling: scaling, mdiBlocks: ParentControls,
            mdiEvents: ParentEvents, form1Events: ChildEvents);

        run.Errors.Should().BeEmpty("the event log was {0}", string.Join(", ", run.Log));
        run.Log.Should().Equal(
            "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "Picture1 Resize",
            "MDI Show returned", "MDIForm1 Activate", "Picture1 GotFocus", "MDIForm1|Picture1|Nothing|Picture1", "1755",
            "Form1 Initialize", "Form1 Load", "Form1 Resize", "Form1 Show returned",
            "Picture1 LostFocus", "Form1 Activate", "F1 Text1 GotFocus", "Form1|Text1|Form1|Picture1|Text1",
            "MDI Text1 SetFocus returned", "F1 Text1 LostFocus", "M Text1 GotFocus", "MDIForm1|Text1|Form1|Text1|Text1",
            "Form1 Text1 SetFocus returned", "M Text1 LostFocus", "F1 Text1 GotFocus", "Form1|Text1|Form1|Text1|Text1",
            "Command1 SetFocus returned", "F1 Text1 LostFocus", "Command1 GotFocus", "MDIForm1|Command1|Form1|Command1|Text1",
            "Command1 Click", "Command1 Value returned", "MDIForm1|Command1|Form1|Command1|Text1",
            "Check1 Click", "Check1 Value returned", "Option1 Click", "Option1 Value returned", "MDIForm1|Command1|Form1|Command1|Text1",
            "Command1 LostFocus", "M Text1 GotFocus",
            "Form1 SetFocus returned", "M Text1 LostFocus", "F1 Text1 GotFocus", "Form1|Text1|Form1|Text1|Text1",
            "Form1 QueryUnload|1", "Form1 Unload", "Unload Form1 returned",
            "M Text1 GotFocus", "MDIForm1|Text1|Nothing|Text1");
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Hiding_the_PictureBox_keeps_its_last_control_focused(double scaling)
    {
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            Form1.Show
            DoEvents
            MDIForm1.Text1.SetFocus
            DoEvents
            Debug.Print "before hide"
            MDIForm1.Picture1.Visible = False
            Debug.Print "hide returned"
            DoEvents
            {FocusState()}
            Debug.Print MDIForm1.ScaleHeight & "|" & MDIForm1.Label3.Visible
            MDIForm1.Picture1.Visible = True
            Debug.Print "show returned"
            DoEvents
            {FocusState()}
            Debug.Print CStr(MDIForm1.ScaleHeight)
            Form1.SetFocus
            Debug.Print "Form1 SetFocus returned"
            DoEvents
            {FocusState(childFocused: true)}
            """, designerLines: ChildTextBox, scaling: scaling, mdiBlocks: ParentControls,
            mdiEvents: ParentEvents, form1Events: ChildEvents);

        run.Errors.Should().BeEmpty("the event log was {0}", string.Join(", ", run.Log));
        run.Log.Should().Equal(
            "MDIForm1 Initialize", "MDIForm1 Load|False", "MDIForm1 Resize", "Picture1 Resize", "MDIForm1 Activate", "Picture1 GotFocus",
            "Form1 Initialize", "Form1 Load", "Form1 Resize", "Picture1 LostFocus", "Form1 Activate", "F1 Text1 GotFocus",
            "F1 Text1 LostFocus", "M Text1 GotFocus",
            "before hide", "hide returned", "MDIForm1|Text1|Form1|Text1|Text1", "2655|True",
            "show returned", "MDIForm1|Text1|Form1|Text1|Text1", "1755",
            "Form1 SetFocus returned", "M Text1 LostFocus", "F1 Text1 GotFocus", "Form1|Text1|Form1|Text1|Text1");
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Nested_controls_keep_their_saved_places_and_appear_once_in_Controls(double scaling)
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            Dim c As Control
            For Each c In MDIForm1.Controls
                Debug.Print c.Name
            Next
            Debug.Print CStr(MDIForm1.Controls.Count)
            With MDIForm1
                Debug.Print .Text1.Left & "|" & .Text1.Top & "|" & .Text1.Container.Name
                Debug.Print .Command1.Left & "|" & .Command1.Top & "|" & .Command1.Container.Name
                Debug.Print .Check1.Left & "|" & .Check1.Top & "|" & .Check1.Container.Name
                Debug.Print .Frame1.Left & "|" & .Frame1.Top & "|" & .Frame1.Container.Name
                Debug.Print .Option1.Left & "|" & .Option1.Top & "|" & .Option1.Container.Name
                Debug.Print .Label2.Left & "|" & .Label2.Top & "|" & .Label2.Container.Name
                Debug.Print .Picture2.Left & "|" & .Picture2.Top & "|" & .Picture2.Container.Name
                Debug.Print .Label3.Left & "|" & .Label3.Top & "|" & .Label3.Container.Name
                Debug.Print .Label1.Left & "|" & .Label1.Top & "|" & .Label1.Container.Name
                Debug.Print .Line1.X1 & "|" & .Line1.Y1 & "|" & .Line1.Container.Name
                Debug.Print .Image1.Left & "|" & .Image1.Top & "|" & .Image1.Container.Name
            End With
            """, scaling: scaling, mdiBlocks: ParentControls);

        run.Errors.Should().BeEmpty();
        run.Log.GetRange(4, 14).Should().BeEquivalentTo([
            "Picture1", "Text1", "Command1", "Check1", "Frame1", "Option1", "Label2", "Picture2", "Label3",
            "Label1", "Line1", "Image1", "mnuFile", "mnuExit"]);
        run.Log.GetRange(18, run.Log.Count - 18).Should().Equal("14", "60|60|Picture1", "840|60|Picture1",
            "60|420|Picture1", "1860|60|Picture1", "60|240|Frame1", "60|480|Frame1", "3000|60|Picture1",
            "60|60|Picture2", "3900|360|Picture1", "60|810|Picture1", "3900|60|Picture1");
    }

    // Inferred in #7494 from ordinary-form containment. Oracle PR #7241's ra measured only intrinsic controls.
    [AvaloniaTheory]
    [InlineData("ProgressBar", 1)]
    [InlineData("ProgressBar", 1.5)]
    [InlineData("ListView", 1)]
    [InlineData("ListView", 1.5)]
    public void Modelled_common_controls_keep_their_container_and_click_handler(string type, double scaling)
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            With MDIForm1.Control1
                Debug.Print .Left & "|" & .Top & "|" & .Container.Name
            End With
            """, scaling: scaling, mdiBlocks: WithControl($"MSComctlLib.{type}"), mdiEvents: """
            Private Sub Control1_Click()
                Debug.Print "Control1 Click"
            End Sub
            """, input: window =>
        {
            var control = window.GetVisualDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == "Control1");
            VBProps.GetName(control.GetVisualAncestors().OfType<VBPictureBox>().Single()).Should().Be("Picture1");
            var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        });

        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainInOrder("900|405|Picture1", "Control1 Click");
        run.Log.Count(line => line == "Control1 Click").Should().Be(1);
    }

    // #7494 keeps both of HexIDE's existing refusals. These are runtime guards for HexIDE.
    // The placeholder row is a project control whose .ctl didn't load (Astra's first-pass review of #7494's result).
    [AvaloniaTheory]
    [InlineData("P.Gauge", "Gauge", "Gauge", false)]
    [InlineData("P.Gauge", "Gauge", "Gauge", true)]
    [InlineData("MSWinsockLib.Winsock", "MSWinsockLib.Winsock", null, false)]
    public void Project_UserControls_and_carried_controls_still_refuse(string type, string feature, string? userControlName,
        bool placeholder)
    {
        var run = Run("Load MDIForm1", mdiBlocks: WithControl(type), userControlName: userControlName,
            userControlPlaceholder: placeholder, errorSink: Substitute.For<IDeserializeErrorSink>());

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<MDIFormRunRefusal>().Which.Message.Should()
            .Be($"MDIForm ({feature} inside PictureBox) is not implemented (#5313).");
        run.Log.Should().BeEmpty();
    }

    private static string WithControl(string type) => ParentControls.Replace("Begin VB.Image Image1", $"""
        Begin {type} Control1
                 Left = 900
                 Top = 405
                 Width = 900
                 Height = 330
                 TabIndex = 10
              End
              Begin VB.Image Image1
        """);

    // Inferred: ra measured Screen.ActiveForm reading the focused child with Picture1 on the MDI form, not without it.
    [AvaloniaFact]
    public void Screen_ActiveForm_follows_a_focused_MDI_child_even_without_controls_on_its_parent()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form1.Text1.SetFocus
            DoEvents
            Debug.Print "Screen.ActiveForm = " & Screen.ActiveForm.Name
            """, designerLines: ChildTextBox, form1Events: ChildEvents);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal(
            "Form1 Initialize", "MDIForm1 Initialize", "MDIForm1 Load|False", "Form1 Load", "MDIForm1 Resize",
            "Form1 Resize", "MDIForm1 Activate", "Form1 Activate", "F1 Text1 GotFocus", "Screen.ActiveForm = Form1");
    }
}
