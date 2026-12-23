using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Validate before a move to a control that takes its input in a way of its own, to one made at run time, and inside an MDI child
/// (#7947). VB6's rows are docs/vb6-fidelity-oracle/validate-and-leaving-a-control.md.
/// </summary>
public class LeavingAControlForOthersTests
{
    private const string Source = """
        VERSION 5.00
        Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"
        Object = "{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCT2.OCX"
        Object = "{BDC217C8-ED16-11CD-956C-0000C04E4C0A}#1.1#0"; "TABCTL32.OCX"
        Begin VB.Form Form1
           ClientHeight = 6000
           ClientWidth = 9000
           Begin VB.TextBox Text1
              Height = 420
              Left = 120
              TabIndex = 0
              Top = 1000
              Width = 1200
           End
           Begin MSComctlLib.Toolbar Toolbar1
              Align = 1
              Height = 630
              TabIndex = 1
              Width = 9000
           End
           Begin TabDlg.SSTab SSTab1
              Height = 1500
              Left = 120
              TabHeight = 520
              TabIndex = 2
              Tabs = 2
              TabCaption(0) = "&One"
              Tab(0).ControlEnabled = -1
              Tab(0).Control(0) = "TextIn"
              Tab(0).ControlCount = 1
              TabCaption(1) = "T&wo"
              Tab(1).ControlEnabled = 0
              Tab(1).ControlCount = 0
              Top = 1800
              Width = 3000
              Begin VB.TextBox TextIn
                 Height = 420
                 Left = 200
                 TabIndex = 3
                 Top = 600
                 Width = 1200
              End
           End
           Begin MSComctlLib.TabStrip TabStrip1
              Height = 1500
              Left = 3400
              TabIndex = 4
              Top = 1800
              Width = 2400
           End
           Begin MSComCtl2.MonthView MonthView1
              Height = 2370
              Left = 6000
              TabIndex = 5
              Top = 1800
              Width = 2700
           End
           Begin MSComCtl2.Animation Animation1
              Height = 600
              Left = 1600
              TabIndex = 6
              Top = 1000
              Width = 900
           End
        End
        Attribute VB_Name = "Form1"
        Private WithEvents Made As TextBox
        Private Hold As Boolean
        Public Sub HoldOn()
            Hold = True
        End Sub
        Public Sub HoldOff()
            Hold = False
        End Sub
        Public Sub MakeOne()
            Set Made = Me.Controls.Add("VB.TextBox", "Added")
            Made.Move 2760, 1000, 1200, 420
            Made.Visible = True
        End Sub
        Public Sub State()
            Debug.Print SSTab1.Tab & " " & TabStrip1.SelectedItem.Index & " " & Format$(MonthView1.Value, "yyyy-mm")
        End Sub
        Private Sub Form_Load()
            Toolbar1.Buttons.Add , "a", "Save"
            TabStrip1.Tabs(1).Caption = "&first"
            TabStrip1.Tabs.Add , , "seco&nd"
            MonthView1.Value = DateSerial(2026, 6, 15)
        End Sub
        Private Sub Text1_Validate(Cancel As Boolean)
            Debug.Print "Text1 Validate"
            Cancel = Hold
        End Sub
        Private Sub TextIn_Validate(Cancel As Boolean)
            Debug.Print "TextIn Validate"
            Cancel = Hold
        End Sub
        Private Sub Made_Validate(Cancel As Boolean)
            Debug.Print "Made Validate"
            Cancel = Hold
        End Sub
        Private Sub Made_GotFocus()
            Debug.Print "Made GotFocus"
        End Sub
        Private Sub Text1_LostFocus()
            Debug.Print "Text1 LostFocus"
        End Sub
        Private Sub Toolbar1_ButtonClick(ByVal Button As MSComctlLib.Button)
            Debug.Print "Toolbar1 ButtonClick"
        End Sub
        Private Sub SSTab1_Click(PreviousTab As Integer)
            Debug.Print "SSTab1 Click"
        End Sub
        Private Sub TabStrip1_Click()
            Debug.Print "TabStrip1 Click"
        End Sub
        Private Sub TabStrip1_BeforeClick(Cancel As Integer)
            Debug.Print "TabStrip1 BeforeClick"
        End Sub
        Private Sub TabStrip1_GotFocus()
            Debug.Print "TabStrip1 GotFocus"
        End Sub
        Private Sub MonthView1_MouseDown(Button As Integer, Shift As Integer, x As Single, y As Single)
            Debug.Print "MonthView1 MouseDown"
        End Sub
        Private Sub Animation1_MouseDown(Button As Integer, Shift As Integer, x As Single, y As Single)
            Debug.Print "Animation1 MouseDown"
        End Sub
        """;

    // What a control does by itself on a press or a key is stopped too: a tab doesn't change, a month doesn't turn.
    [AvaloniaTheory]
    [InlineData("Toolbar1", 20, 15, "Toolbar1 ButtonClick", "0 1 2026-06")]
    [InlineData("SSTab1", 120, 10, "SSTab1 Click", "1 1 2026-06")]
    [InlineData("TabStrip1", 75, 10, "TabStrip1 Click", "0 2 2026-06")]
    [InlineData("MonthView1", 14, 14, "MonthView1 MouseDown", "0 1 2026-05")]
    [InlineData("Animation1", 10, 10, "Animation1 MouseDown", "0 1 2026-06")]
    public void A_press_on_a_control_that_acts_on_it_itself(string control, int x, int y, string raised, string state)
    {
        using (var refused = Start())
        {
            refused.Call("HoldOn");
            Press(refused, control, x, y).Should().Equal("Text1 Validate");
            State(refused).Should().Be("0 1 2026-06");
            Focused(refused).Should().Be("Text1");
            refused.Errors.Should().BeEmpty();
        }

        using var run = Start();
        var allowed = Press(run, control, x, y);
        allowed[0].Should().Be("Text1 Validate");
        allowed.Should().Contain(raised);
        State(run).Should().Be(state);
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Text1", PhysicalKey.N, "Text1 Validate", "TabStrip1 Click", "0 2 2026-06")]
    [InlineData("TextIn", PhysicalKey.W, "TextIn Validate", "SSTab1 Click", "1 1 2026-06")]
    public void A_tabs_access_key(string from, PhysicalKey key, string asked, string raised, string state)
    {
        using var run = Start();
        Press(run, from, 8, 8);
        run.Call("HoldOn");
        Alt(run, key).Should().Equal(asked);
        State(run).Should().Be("0 1 2026-06");
        Focused(run).Should().Be(from);

        run.Call("HoldOff");
        var allowed = Alt(run, key);
        allowed[0].Should().Be(asked);
        allowed.Should().Contain(raised);
        State(run).Should().Be(state);
        run.Errors.Should().BeEmpty();
    }

    // A TabStrip has the focus before its tab is chosen from the keyboard, and its tab chosen before the focus from the mouse.
    [AvaloniaFact]
    public void The_order_a_TabStrip_raises_a_tabs_events_in()
    {
        using var run = Start();
        Alt(run, PhysicalKey.N).Should().Equal("Text1 Validate", "Text1 LostFocus", "TabStrip1 GotFocus", "TabStrip1 BeforeClick", "TabStrip1 Click");
        using var pressed = Start();
        Press(pressed, "TabStrip1", 75, 10).Should().Equal("Text1 Validate", "TabStrip1 BeforeClick", "Text1 LostFocus", "TabStrip1 GotFocus", "TabStrip1 Click");
    }

    // It is asked about as any other control is, and asked itself on the way out through its WithEvents variable.
    [AvaloniaFact]
    public void A_control_made_with_Controls_Add()
    {
        using var run = Start();
        run.Call("MakeOne");
        run.Call("HoldOn");
        Press(run, "Added", 8, 8).Should().Equal("Text1 Validate");
        run.Call("HoldOff");
        Press(run, "Added", 8, 8).Should().Equal("Text1 Validate", "Text1 LostFocus", "Made GotFocus");
        run.Call("HoldOn");
        Press(run, "Text1", 8, 8).Should().Equal("Made Validate");
        Focused(run).Should().Be("Added");
        run.Errors.Should().BeEmpty();
    }

    // Cancel is declared a Boolean, so what is assigned to it is one, whatever the number.
    [AvaloniaTheory]
    [InlineData("Cancel = 0.25", true)]
    [InlineData("Cancel = 5", true)]
    [InlineData("Cancel = 5: Cancel = Not Cancel", false)]
    [InlineData("Cancel = 0", false)]
    [InlineData("Cancel = \"True\"", true)]
    public void Cancel_is_a_Boolean(string statement, bool cancels)
    {
        using var run = OptionTabStopTests.Start($"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 3000
               ClientWidth = 6000
               Begin VB.TextBox Text1
                  Height = 420
                  Left = 120
                  TabIndex = 0
                  Top = 120
                  Width = 1200
               End
               Begin VB.CommandButton Command1
                  Height = 420
                  Left = 1440
                  TabIndex = 1
                  Top = 120
                  Width = 1200
               End
            End
            Attribute VB_Name = "Form1"
            Private Sub Text1_Validate(Cancel As Boolean)
                {statement}
                Debug.Print TypeName(Cancel) & " " & Cancel
            End Sub
            Private Sub Command1_Click()
                Debug.Print "Command1 Click"
            End Sub
            """);
        run.Window.UpdateLayout();
        run.Printed.Clear();
        Press(run, "Command1", 8, 8).Should().Equal(cancels ? ["Boolean True"] : ["Boolean False", "Command1 Click"]);
        run.Errors.Should().BeEmpty();
    }

    // The child's window is inside its parent's, and each press or key is the child's alone.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Inside_an_MDI_child(bool cancels)
    {
        List<string> pressed = [], tabbed = [];
        var run = MDIChildRuntimeTests.Run("MDIForm1.Show\nForm1.Show", """
            Begin VB.TextBox Text1
               Height = 420
               Left = 120
               TabIndex = 0
               Top = 120
               Width = 900
            End
            Begin VB.CommandButton Command1
               Height = 420
               Left = 1200
               TabIndex = 1
               Top = 120
               Width = 900
            End
            """, form1Events: $"""
            Private Sub Text1_Validate(Cancel As Boolean)
                Debug.Print "Text1 Validate"
                Cancel = {(cancels ? "True" : "False")}
            End Sub
            Private Sub Command1_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
                Debug.Print "Command1 MouseDown"
            End Sub
            Private Sub Command1_Click()
                Debug.Print "Command1 Click"
            End Sub
            Private Sub Command1_MouseUp(Button As Integer, Shift As Integer, X As Single, Y As Single)
                Debug.Print "Command1 MouseUp"
            End Sub
            Private Sub Command1_GotFocus()
                Debug.Print "Command1 GotFocus"
            End Sub
            """, input: window =>
            {
                Press(window, "Text1", 8, 8);
                tabbed = Logged(() => window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None));
                Press(window, "Text1", 8, 8);
                pressed = Logged(() => Press(window, "Command1", 8, 8));
            });
        run.Errors.Should().BeEmpty();
        tabbed.Should().Equal(cancels ? ["Text1 Validate"] : ["Text1 Validate", "Command1 GotFocus"]);
        pressed.Should().Equal(cancels ? ["Text1 Validate"]
            : ["Text1 Validate", "Command1 MouseDown", "Command1 GotFocus", "Command1 Click", "Command1 MouseUp"]);
    }

    // The MDI form's own controls and its child's are asked apart: going out to one of the MDI form's asks nothing of the child, and
    // coming back asks the child's last control, as a press inside the child does.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Between_an_MDI_forms_own_controls_and_its_child(bool cancels)
    {
        List<string> outward = [], back = [];
        var run = MDIChildRuntimeTests.Run("MDIForm1.Show\nForm1.Show", """
            Begin VB.TextBox Text1
               Height = 420
               Left = 120
               TabIndex = 0
               Top = 120
               Width = 900
            End
            Begin VB.TextBox TextV
               Height = 420
               Left = 1200
               TabIndex = 1
               Top = 120
               Width = 900
            End
            """, mdiBlocks: """
            Begin VB.PictureBox picBar
               Align = 1
               Height = 600
               TabIndex = 0
               Width = 4560
               Begin VB.TextBox txtBar
                  Height = 420
                  Left = 120
                  TabIndex = 1
                  Top = 60
                  Width = 1200
               End
            End
            """, mdiEvents: """
            Private Sub txtBar_GotFocus()
                Debug.Print "txtBar GotFocus"
            End Sub
            Private Sub txtBar_LostFocus()
                Debug.Print "txtBar LostFocus"
            End Sub
            """, form1Events: $"""
            Private Sub Text1_Validate(Cancel As Boolean)
                Debug.Print "Text1 Validate"
                Cancel = {(cancels ? "True" : "False")}
            End Sub
            Private Sub Text1_GotFocus()
                Debug.Print "Text1 GotFocus"
            End Sub
            Private Sub Text1_LostFocus()
                Debug.Print "Text1 LostFocus"
            End Sub
            Private Sub TextV_GotFocus()
                Debug.Print "TextV GotFocus"
            End Sub
            """, input: window =>
            {
                Press(window, "Text1", 8, 8);
                outward = Logged(() => Press(window, "txtBar", 8, 8));
                back = Logged(() => Press(window, "TextV", 8, 8));
            });
        run.Errors.Should().BeEmpty();
        outward.Should().Equal("Text1 LostFocus", "txtBar GotFocus");
        back.Should().Equal("Text1 Validate", "txtBar LostFocus", cancels ? "Text1 GotFocus" : "TextV GotFocus");
    }

    private static OptionTabStopTests.Run Start()
    {
        var run = OptionTabStopTests.Start(Source);
        run.Window.UpdateLayout();
        run.Errors.Should().BeEmpty();
        Press(run, "Text1", 8, 8);
        return run;
    }

    private static List<string> Press(OptionTabStopTests.Run run, string name, int x, int y)
    {
        run.Printed.Clear();
        Press(run.Window, name, x, y);
        return [.. run.Printed];
    }

    private static void Press(Window window, string name, int x, int y)
    {
        var control = window.GetVisualDescendants().OfType<Control>().First(c => VBProps.GetName(c) == name);
        var point = control.TranslatePoint(new Point(x, y), window)!.Value;
        window.MouseMove(new Point(1, 1));
        window.MouseDown(point, MouseButton.Left);
        OptionTabStopTests.Pump();
        window.MouseUp(point, MouseButton.Left);
        OptionTabStopTests.Pump();
    }

    private static List<string> Alt(OptionTabStopTests.Run run, PhysicalKey key)
    {
        run.Printed.Clear();
        run.Window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
        run.Window.KeyPressQwerty(key, RawInputModifiers.Alt);
        run.Window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
        OptionTabStopTests.Pump();
        return [.. run.Printed];
    }

    private static List<string> Logged(System.Action act)
    {
        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;
        try
        {
            act();
            OptionTabStopTests.Pump();
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
        }
        return printed;
    }

    private static string State(OptionTabStopTests.Run run)
    {
        run.Printed.Clear();
        run.Call("State");
        return run.Printed.Single();
    }

    private static string? Focused(OptionTabStopTests.Run run) =>
        (TopLevel.GetTopLevel(run.Window)!.FocusManager!.GetFocusedElement() as Visual)?.GetSelfAndVisualAncestors()
            .OfType<Control>().Select(VBProps.GetName).FirstOrDefault(name => name is not null);
}
