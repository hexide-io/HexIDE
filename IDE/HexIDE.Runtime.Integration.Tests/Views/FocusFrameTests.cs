using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Debugging;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A LostFocus that gives the focus back, and Tab again and again (#9092). Avalonia's frame around the next control was added twice, and that error
/// ended the program. The outcome is VB6's, from real keys (p-code, SP6): the focus stays where the check sends it, and what's typed goes there.
/// </summary>
public class FocusFrameTests
{
    private static string Form(string next, string code) => $"""
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           ClientHeight    =   3600
           ClientWidth     =   4800
           Begin VB.TextBox Text1
              Height          =   315
              Left            =   120
              TabIndex        =   0
              Text            =   "a"
              Top             =   120
              Width           =   2000
           End
           Begin VB.{next} Next1
              Height          =   600
              Left            =   120
              TabIndex        =   1
              Top             =   1000
              Width           =   2000
           End
           Begin VB.CommandButton Last
              Height          =   600
              Left            =   120
              TabIndex        =   2
              Top             =   2000
              Width           =   2000
           End
        End
        Attribute VB_Name = "Form1"
        Dim n
        {code}
        """;

    private static readonly string[] Kinds = ["CommandButton", "TextBox", "CheckBox", "OptionButton", "ListBox", "ComboBox", "PictureBox", "HScrollBar"];

    public static IEnumerable<object[]> Checks() => from kind in Kinds from sliced in new[] { false, true } select new object[] { kind, sliced };

    [AvaloniaTheory]
    [MemberData(nameof(Checks))]
    public void A_check_that_gives_the_focus_back_holds_however_often_Tab_is_pressed(string next, bool sliced)
    {
        using var run = OptionTabStopTests.Start(Form(next, """
            Private Sub Text1_LostFocus()
            If Not IsNumeric(Text1.Text) Then n = n + 1: Text1.SetFocus
            End Sub
            Sub Show()
            Debug.Print n & " " & ActiveControl.Name
            End Sub
            """), sliced ? new DebugController { TimeSliceMs = -1 } : null);

        for (var i = 0; i < 10; i++)
            Tab(run.Window, i % 3 == 2);
        ((VBFormRuntime)run.Window).ExecuteSub("Show");
        OptionTabStopTests.Pump();

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("10 Text1");
    }

    // VB6's order, native and p-code: every event of the move comes before any that the check causes. In each stands the active control.
    [AvaloniaTheory]
    [InlineData("CommandButton")]
    [InlineData("TextBox")]
    [InlineData("ComboBox")]
    [InlineData("ListBox")]
    public void The_moves_own_events_come_before_those_the_check_causes(string next)
    {
        using var run = OptionTabStopTests.Start(Form(next, """
            Private Sub Text1_LostFocus()
            Debug.Print "Text1.Lost " & ActiveControl.Name
            Text1.SetFocus
            End Sub
            Private Sub Text1_GotFocus()
            Debug.Print "Text1.Got " & ActiveControl.Name
            End Sub
            Private Sub Next1_LostFocus()
            Debug.Print "Next1.Lost " & ActiveControl.Name
            End Sub
            Private Sub Next1_GotFocus()
            Debug.Print "Next1.Got " & ActiveControl.Name
            End Sub
            """));
        for (var i = 0; i < 3; i++)
        {
            run.Printed.Clear();

            Tab(run.Window, back: false);

            run.Printed.Should().Equal("Text1.Lost Next1", "Next1.Got Text1", "Next1.Lost Text1", "Text1.Got Text1");
        }
    }

    // Two keys that were waiting while the program was busy may be dealt with one right after the other: the move's events come before the letter's.
    [AvaloniaFact]
    public void The_next_key_waits_for_the_moves_events()
    {
        using var run = OptionTabStopTests.Start(Form("TextBox", """
            Private Sub Text1_LostFocus()
            Debug.Print "Text1.Lost"
            End Sub
            Private Sub Next1_GotFocus()
            Debug.Print "Next1.Got"
            End Sub
            Private Sub Next1_KeyDown(KeyCode As Integer, Shift As Integer)
            Debug.Print "Next1.Down " & KeyCode
            End Sub
            """));

        foreach (var key in new[] { Key.Tab, Key.B })
        {
            var at = (InputElement)run.Window.FocusManager!.GetFocusedElement()!;
            at.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = at });
        }

        run.Printed.Should().Equal("Text1.Lost", "Next1.Got", "Next1.Down 66");
    }

    // VB6: a control that LostFocus unloads has no GotFocus.
    [AvaloniaFact]
    public void A_control_unloaded_in_LostFocus_has_no_GotFocus()
    {
        var many = "Begin VB.CommandButton Many\nHeight = 300\nIndex = 0\nLeft = 3000\nTabIndex = 3\nTop = 120\nWidth = 1000\nEnd\n";
        using var run = OptionTabStopTests.Start(Form("CommandButton", """
            Private Sub Form_Load()
            Load Many(1)
            Many(1).Visible = True
            Many(1).TabIndex = 1
            End Sub
            Private Sub Text1_LostFocus()
            Debug.Print "Text1.Lost"
            Unload Many(1)
            End Sub
            Private Sub Many_GotFocus(Index As Integer)
            Debug.Print "Many" & Index & ".Got"
            End Sub
            """).Replace("Begin VB.CommandButton Last", many + "Begin VB.CommandButton Last"));

        Tab(run.Window, back: false);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Text1.Lost");
    }

    // An arrow in an open list moves the focus inside the ComboBox only, so its Click runs with nothing held: a form it shows has VB6's order.
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_form_shown_from_an_open_lists_Click_comes_after_LostFocus(int style)
    {
        using var run = OptionTabStopTests.Start(Form("ComboBox", """
            Private Sub Form_Activate()
            Debug.Print "Form1.Activate"
            End Sub
            Private Sub Form_Deactivate()
            Debug.Print "Form1.Deactivate"
            End Sub
            Sub Go()
            Next1.AddItem "one"
            Next1.AddItem "two"
            Next1.SetFocus
            End Sub
            Sub Finish()
            Unload Form2
            End Sub
            Private Sub Next1_LostFocus()
            Debug.Print "Next1.Lost"
            End Sub
            Private Sub Next1_Click()
            Form2.Show
            End Sub
            """).Replace("Begin VB.ComboBox Next1", $"Begin VB.ComboBox Next1\nStyle = {style}"), second: """
            VERSION 5.00
            Begin VB.Form Form2
               ClientHeight    =   2000
               ClientWidth     =   2000
               Begin VB.TextBox Text9
                  Height          =   315
                  Left            =   120
                  TabIndex        =   0
                  Top             =   120
                  Width           =   1000
               End
            End
            Attribute VB_Name = "Form2"
            Private Sub Form_Activate()
            Debug.Print "Form2.Activate"
            End Sub
            Private Sub Text9_GotFocus()
            Debug.Print "Text9.Got"
            End Sub
            """);
        ((VBFormRuntime)run.Window).ExecuteSub("Go");
        OptionTabStopTests.Pump();
        run.Printed.Clear();

        foreach (var key in new[] { Key.F4, Key.Down })
        {
            run.Window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            OptionTabStopTests.Pump();
        }

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Next1.Lost", "Form1.Deactivate", "Form2.Activate", "Text9.Got");
        ((VBFormRuntime)run.Window).ExecuteSub("Finish");
        OptionTabStopTests.Pump();
    }

    // The job that ends a hold goes with a test's dispatcher. Whichever of these comes second would hear no GotFocus otherwise.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_Tab_that_is_left_alone_holds_nothing_back_for_good(int time)
    {
        using var run = OptionTabStopTests.Start(Form("TextBox", """
            Private Sub Last_GotFocus()
            Debug.Print "Last.Got"
            End Sub
            Sub Go()
            Last.SetFocus
            End Sub
            """));
        ((VBFormRuntime)run.Window).ExecuteSub("Go");
        OptionTabStopTests.Pump();
        run.Printed.Should().Equal(["Last.Got"], $"it's time {time}");

        run.Window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
    }

    // The next control's own check, and one that sends the focus to a third.
    [AvaloniaTheory]
    [InlineData("Private Sub Next1_LostFocus()\nn = n + 1: If n < 4 Then Next1.SetFocus\nEnd Sub")]
    [InlineData("Private Sub Next1_LostFocus()\nLast.SetFocus\nEnd Sub")]
    [InlineData("Private Sub Text1_LostFocus()\nLast.SetFocus\nEnd Sub")]
    [InlineData("Private Sub Text1_LostFocus()\nNext1.Enabled = False\nNext1.Enabled = True\nEnd Sub")]
    [InlineData("Private Sub Next1_GotFocus()\nText1.SetFocus\nEnd Sub")]
    public void Other_handlers_that_move_it_go_on_too(string code)
    {
        using var run = OptionTabStopTests.Start(Form("CommandButton", code));

        for (var i = 0; i < 10; i++)
            Tab(run.Window, back: false);

        run.Errors.Should().BeEmpty();
        run.Window.IsVisible.Should().BeTrue();
    }

    // Tab without any handler: no frame is left behind, and a control that has one when it gets the focus keeps it.
    [AvaloniaFact]
    public void A_frame_goes_along_with_the_focus()
    {
        using var run = OptionTabStopTests.Start(Form("TextBox", ""));

        for (var i = 0; i < 6; i++)
        {
            Tab(run.Window, back: i > 3);
            var framed = run.Window.GetVisualDescendants().OfType<AdornerLayer>().SelectMany(layer => layer.Children)
                .Select(frame => VBProps.GetName((AdornerLayer.GetAdornedElement(frame) as Control)!));
            framed.Should().Equal(Focused(run.Window) == "Next1" ? ["Next1"] : Focused(run.Window) == "Text1" ? ["Text1"] : []);
        }
    }

    private static void Tab(TopLevel window, bool back)
    {
        var keys = back ? RawInputModifiers.Shift : RawInputModifiers.None;
        window.KeyPress(Key.Tab, keys, PhysicalKey.Tab, null);
        window.KeyRelease(Key.Tab, keys, PhysicalKey.Tab, null);
        OptionTabStopTests.Pump();
    }

    private static string? Focused(TopLevel window) => VBFormRuntime.FindControl((Control)window, window.FocusManager!.GetFocusedElement() as Avalonia.LogicalTree.ILogical) is { } control
        ? VBProps.GetName(control) : null;
}
