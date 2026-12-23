using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Tab and Shift+Tab pass a control whose TabStop is False, whatever it holds (#8058). A ListBox's items and a combo's edit box
/// were stops of their own. Measured on VB6 SP6, native and p-code, with real keys and mouse: every control but Text1 and Text2
/// had its TabStop off, saved in the form or set in code. VB6's form held a MonthView too, whose TabStop isn't implemented.
/// </summary>
public class TabStopTests : WindowTestFixture
{
    private static readonly string[] Between =
        ["List1", "List2", "Combo1", "Combo2", "Combo3", "Dir1", "File1", "Drive1", "Command1", "Picture1", "HScroll1"];

    private sealed class Form(OptionTabStopTests.Run run) : IDisposable
    {
        public Control this[string name] => run.Window.GetVisualDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == name);

        public List<string> Printed => run.Printed;

        public string Focused()
        {
            for (var at = run.Window.FocusManager!.GetFocusedElement() as Visual; at is not null and not Window; at = at.GetVisualParent())
                if (at is Control control && VBProps.GetName(control) is { Length: > 0 } name && name != "Form1")
                    return name;
            return "nothing";
        }

        public void Call(string sub)
        {
            run.Call(sub);
            run.Errors.Should().BeEmpty();
        }

        public string Press(PhysicalKey key, bool shift = false)
        {
            var modifiers = shift ? RawInputModifiers.Shift : RawInputModifiers.None;
            run.Window.KeyPressQwerty(key, modifiers);
            run.Window.KeyReleaseQwerty(key, modifiers);
            OptionTabStopTests.Pump();
            return Focused();
        }

        public string[] Tab(int times, bool shift = false) =>
            Enumerable.Range(0, times).Select(_ => Press(PhysicalKey.Tab, shift)).ToArray();

        public void Click(string name)
        {
            var at = this[name].TranslatePoint(new Point(12, 9), run.Window)!.Value;
            run.Window.MouseDown(at, MouseButton.Left);
            run.Window.MouseUp(at, MouseButton.Left);
            OptionTabStopTests.Pump();
        }

        public void Dispose() => run.Dispose();
    }

    // Every control 40 pixels high, one below another, in the order of its TabIndex.
    private static Form Start(bool? savedOff)
    {
        var top = 60;
        var index = 0;
        string Control(string type, string name, string extra = "")
        {
            var stop = savedOff == true && Between.Contains(name) ? "\n      TabStop         =   0   'False" : "";
            var text = $"   Begin VB.{type} {name}\n      Height          =   600\n      Left            =   120\n      TabIndex        =   {index++}{stop}\n"
                + $"      Top             =   {top}\n      Width           =   1800\n{extra}   End\n";
            top += 700;
            return text;
        }
        string All(bool stop) => string.Concat(Between.Select(name => $"    {name}.TabStop = {stop}\n"));
        var form = new Form(OptionTabStopTests.Start("VERSION 5.00\nBegin VB.Form Form1\n   ClientHeight    =   9300\n   ClientWidth     =   4000\n"
            + Control("TextBox", "Text1") + Control("ListBox", "List1") + Control("ListBox", "List2", "      Style           =   1  'Checkbox\n")
            + Control("ComboBox", "Combo1") + Control("ComboBox", "Combo2", "      Style           =   1  'Simple Combo\n")
            + Control("ComboBox", "Combo3", "      Style           =   2  'Dropdown List\n") + Control("DirListBox", "Dir1")
            + Control("FileListBox", "File1") + Control("DriveListBox", "Drive1") + Control("CommandButton", "Command1")
            + Control("PictureBox", "Picture1") + Control("HScrollBar", "HScroll1") + Control("TextBox", "Text2")
            + "End\nAttribute VB_Name = \"Form1\"\n"
            + "Private Sub Form_Load()\n    Dim i As Integer\n    For i = 1 To 4\n        List1.AddItem \"a\" & i\n        List2.AddItem \"b\" & i\n"
            + "        Combo1.AddItem \"c\" & i\n        Combo2.AddItem \"d\" & i\n        Combo3.AddItem \"e\" & i\n    Next\nEnd Sub\n"
            + $"Public Sub AllOn()\n{All(true)}End Sub\nPublic Sub AllOff()\n{All(false)}End Sub\nPublic Sub First()\n    List1.ListIndex = 0\nEnd Sub\n"
            + string.Concat(Between.Append("Text1").Select(name => $"Public Sub On{name}()\n    {name}.TabStop = True\nEnd Sub\n"
                + $"Public Sub Off{name}()\n    {name}.TabStop = False\nEnd Sub\nPublic Sub Focus{name}()\n    {name}.SetFocus\nEnd Sub\n"
                + $"Public Sub Say{name}()\n    Debug.Print {name}.TabStop\nEnd Sub\n"))));
        form.Call("FocusText1");
        if (savedOff == false)
            form.Call("AllOff");
        return form;
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tab_and_Shift_Tab_pass_every_control_with_its_TabStop_off(bool saved)
    {
        using var run = Start(saved);
        run.Tab(3).Should().Equal("Text2", "Text1", "Text2");
        run.Tab(3, shift: true).Should().Equal("Text1", "Text2", "Text1");
    }

    [AvaloniaFact]
    public void Every_control_is_one_stop_in_order_both_ways()
    {
        using var run = Start(savedOff: null);
        var order = Between.Append("Text2").Append("Text1").ToArray();
        run.Tab(order.Length).Should().Equal(order);
        run.Tab(order.Length, shift: true).Should().Equal(order.Reverse().Skip(1).Append("Text1"));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TabStop_on_again_puts_each_control_back_as_one_stop(bool saved)
    {
        using var run = Start(saved);
        run.Call("AllOn");
        var order = Between.Append("Text2").Append("Text1").ToArray();
        run.Tab(order.Length).Should().Equal(order);
        run.Tab(order.Length, shift: true).Should().Equal(order.Reverse().Skip(1).Append("Text1"));
    }

    [AvaloniaTheory]
    [InlineData("List1")]
    [InlineData("Combo1")]
    [InlineData("Combo2")]
    public void One_control_with_its_TabStop_on_is_the_only_stop_between(string name)
    {
        using var run = Start(savedOff: true);
        run.Call("On" + name);
        run.Tab(3).Should().Equal(name, "Text2", "Text1");
    }

    [AvaloniaTheory]
    [InlineData("List1", true)]
    [InlineData("List1", false)]
    [InlineData("List2", true)]
    [InlineData("List2", false)]
    [InlineData("Combo1", true)]
    [InlineData("Combo1", false)]
    [InlineData("Combo2", true)]
    [InlineData("Combo2", false)]
    [InlineData("Dir1", true)]
    [InlineData("Dir1", false)]
    [InlineData("File1", true)]
    [InlineData("File1", false)]
    public void A_click_and_SetFocus_still_focus_it_and_Tab_leaves_it(string name, bool saved)
    {
        using var run = Start(saved);
        run.Click(name);
        run.Focused().Should().Be(name);
        run.Tab(1).Should().Equal("Text2");
        run.Click(name);
        run.Tab(1, shift: true).Should().Equal("Text1");
        run.Call("Focus" + name);
        run.Focused().Should().Be(name);
        run.Tab(1).Should().Equal("Text2");
        run.Printed.Clear();
        run.Call("Say" + name);
        run.Printed.Should().Equal("False");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_arrow_keys_still_work_inside_a_list(bool saved)
    {
        using var run = Start(saved);
        run.Call("First");
        run.Call("FocusList1");
        run.Press(PhysicalKey.ArrowDown).Should().Be("List1");
        ((VBListBox)run["List1"]).ListIndex.Should().Be(1);
        run.Tab(1).Should().Equal("Text2");
    }

    // With nothing selected, Down selects the first item, whichever way the list was entered.
    [AvaloniaTheory]
    [InlineData("Text1", false)]
    [InlineData("List2", true)]
    public void Down_selects_the_first_item_of_a_list_entered_with_Tab(string from, bool shift)
    {
        using var run = Start(savedOff: null);
        run.Call("Focus" + from);
        run.Tab(1, shift).Should().Equal("List1");
        run.Press(PhysicalKey.ArrowDown).Should().Be("List1");
        ((VBListBox)run["List1"]).ListIndex.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData("List1")]
    [InlineData("Combo1")]
    [InlineData("Combo2")]
    public void Turned_off_while_it_has_the_focus_it_keeps_it_until_Tab(string name)
    {
        using var run = Start(savedOff: false);
        run.Call("AllOn");
        run.Click(name);
        run.Call("Off" + name);
        run.Focused().Should().Be(name);
        run.Call("AllOff");
        run.Tab(1).Should().Equal("Text2");
    }

    // #8026: the ways out of an editable combo, each with one press, as in the order above.
    [AvaloniaTheory]
    [InlineData("Combo1", "List2", "Combo2")]
    [InlineData("Combo2", "Combo1", "Combo3")]
    [InlineData("List1", "Text1", "List2")]
    public void Tab_and_Shift_Tab_leave_it_with_one_press_after_a_click(string name, string before, string after)
    {
        using var run = Start(savedOff: false);
        run.Call("AllOn");
        run.Click(name);
        run.Tab(1).Should().Equal(after);
        run.Click(name);
        run.Tab(1, shift: true).Should().Equal(before);
    }

    // An item of the open list has the focus until the list closes, and Shift+Tab mustn't look for it there.
    [AvaloniaTheory]
    [InlineData("Combo1", "Combo2", PhysicalKey.Escape)]
    [InlineData("Combo1", "Combo2", PhysicalKey.Enter)]
    [InlineData("Combo3", "Dir1", PhysicalKey.Escape)]
    [InlineData("Combo3", "Dir1", PhysicalKey.Enter)]
    [InlineData("Combo3", "Dir1", PhysicalKey.F4)]
    [InlineData("Drive1", "Command1", PhysicalKey.Escape)]
    public void Shift_Tab_goes_back_to_a_combo_whose_list_was_opened_and_closed(string name, string after, PhysicalKey close)
    {
        using var run = Start(savedOff: null);
        run.Call("Focus" + name);
        run.Press(PhysicalKey.F4);
        run.Press(PhysicalKey.ArrowDown);
        run.Press(close).Should().Be(name);
        run.Tab(1).Should().Equal(after);
        run.Tab(1, shift: true).Should().Equal(name);
        run.Tab(1).Should().Equal(after);
    }

    // An SSTab turns off the stop of what a hidden tab holds, and gives it back.
    [AvaloniaFact]
    public void A_list_on_an_SSTab_is_a_stop_only_while_its_tab_shows()
    {
        using var run = new Form(OptionTabStopTests.Start("""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight    =   4200
               ClientWidth     =   6000
               Begin VB.TextBox Text1
                  Height          =   315
                  Left            =   120
                  TabIndex        =   0
                  Top             =   3600
                  Width           =   1215
               End
               Begin TabDlg.SSTab SSTab1
                  Height          =   3195
                  Left            =   120
                  TabIndex        =   1
                  Top             =   120
                  Width           =   4995
                  Tabs            =   2
                  TabHeight       =   520
                  Tab(0).ControlEnabled=   -1  'True
                  Tab(0).Control(0)=   "Combo1"
                  Tab(0).ControlCount=   1
                  Tab(1).ControlEnabled=   0   'False
                  Tab(1).Control(0)=   "List1"
                  Tab(1).ControlCount=   1
                  Begin VB.ComboBox Combo1
                     Height          =   315
                     Left            =   240
                     TabIndex        =   2
                     Top             =   900
                     Width           =   1500
                  End
                  Begin VB.ListBox List1
                     Height          =   645
                     Left            =   -74760
                     TabIndex        =   3
                     Top             =   900
                     Width           =   1500
                  End
               End
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                List1.AddItem "a": List1.AddItem "b": Combo1.AddItem "c"
            End Sub
            Public Sub FocusText1(): Text1.SetFocus: End Sub
            Public Sub Second(): SSTab1.Tab = 1: End Sub
            Public Sub First(): SSTab1.Tab = 0: End Sub
            """));
        run.Call("FocusText1");
        run.Tab(3).Should().Equal("SSTab1", "Combo1", "Text1");
        run.Call("Second");
        run.Tab(3).Should().Equal("SSTab1", "List1", "Text1");
        run.Call("First");
        run.Tab(3).Should().Equal("SSTab1", "Combo1", "Text1");
        run.Tab(3, shift: true).Should().Equal("Combo1", "SSTab1", "Text1");
    }
}
