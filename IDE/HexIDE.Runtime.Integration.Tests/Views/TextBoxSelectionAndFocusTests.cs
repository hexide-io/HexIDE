using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A text box's caret and selection as the focus comes and goes, and which clicks move the focus at all. Every value is what vb6.exe
/// SP6 logged with real mouse and keyboard input, native code and p-code alike:
/// docs/vb6-fidelity-oracle/a-text-boxs-selection-and-the-focus.md.
/// </summary>
public sealed class TextBoxSelectionAndFocusTests : IDisposable
{
    // The menu rows drive the in-window menu bar, which isn't the live one on macOS (as RuntimeMenuFocusTests has it, #7460).
    private readonly bool systemMenuBar = FormNativeMenu.UseSystemMenuBar;

    public TextBoxSelectionAndFocusTests() => FormNativeMenu.UseSystemMenuBar = false;

    public void Dispose() => FormNativeMenu.UseSystemMenuBar = systemMenuBar;

    private static string Block(string kind, string name, int left, int top, int tab, string more = "") =>
        $"Begin {kind} {name}\n{more}Height = 420\nLeft = {left}\nTabIndex = {tab}\nTop = {top}\nWidth = 1200\nEnd\n";

    private static readonly string Source =
        "VERSION 5.00\nObject = \"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"\n"
        + "Object = \"{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCT2.OCX\"\nBegin VB.Form Form1\nClientHeight = 4000\nClientWidth = 9000\n"
        + "Begin MSComctlLib.Toolbar Toolbar1\nAlign = 1\nHeight = 630\nTabIndex = 9\nWidth = 9000\nEnd\n"
        + Block("VB.TextBox", "Text1", 120, 1000, 0, "Text = \"first\"\n")
        + Block("VB.TextBox", "TextV", 1440, 1000, 1, "Text = \"abcdefgh\"\n")
        + Block("VB.CommandButton", "CmdV", 2760, 1000, 2, "Caption = \"&Copy\"\n")
        + Block("VB.TextBox", "TextS", 4080, 1000, 3, "Text = \"abcdefgh\"\n")
        + Block("VB.TextBox", "TextH", 5400, 1000, 4, "HideSelection = 0   'False\nText = \"abcdefgh\"\n")
        + Block("MSComCtl2.UpDown", "UpDown1", 6720, 1000, 5)
        + Block("VB.CheckBox", "Check1", 120, 2000, 6)
        + Block("VB.ListBox", "List1", 1440, 2000, 7)
        + Block("VB.PictureBox", "Picture1", 2760, 2000, 8)
        + Block("VB.ComboBox", "Combo1", 4080, 2000, 10, "Text = \"abcdefgh\"\n")
        + Block("VB.ComboBox", "Combo2", 5400, 2000, 11, "Style = 1   'Simple Combo\nText = \"abcdefgh\"\n")
        + Block("VB.TextBox", "TextR", 6720, 2000, 12, "Text = \"abcdefgh\"\n")
        + "Begin VB.Menu mnuTop\nCaption = \"&Menu\"\nBegin VB.Menu mnuCopy\nCaption = \"&Copy\"\nShortcut = {F5}\nEnd\nBegin VB.Menu mnuMore\nCaption = \"M&ore\"\nBegin VB.Menu mnuDeep\nCaption = \"&Deep\"\nEnd\nEnd\nEnd\nEnd\n"
        + """
        Attribute VB_Name = "Form1"
        Private Moving As Boolean
        Public Sub Move1()
            Moving = True
        End Sub
        Private Function Act() As String
            On Error Resume Next
            Act = "none"
            Act = Me.ActiveControl.Name
        End Function
        Private Function S(c As TextBox) As String
            S = c.SelStart & "," & c.SelLength & " '" & c.SelText & "' in '" & c.Text & "'"
        End Function
        Private Sub Form_Load()
            Toolbar1.Buttons.Add , "a", "Copy"
            List1.AddItem "a"
        End Sub
        Public Sub ShowV()
            Debug.Print S(TextV)
        End Sub
        Public Sub ShowS()
            Debug.Print S(TextS)
        End Sub
        Public Sub Caret3()
            TextV.SelStart = 3
        End Sub
        Public Sub Middle()
            TextV.SelStart = 2
            TextV.SelLength = 2
        End Sub
        Public Sub FocusV()
            TextV.SetFocus
        End Sub
        Public Sub Focus1()
            Text1.SetFocus
        End Sub
        Public Sub NewText()
            TextV.SelStart = 3
            TextV.Text = "new text"
        End Sub
        Public Sub FocusCombo1()
            Combo1.SetFocus
        End Sub
        Public Sub FocusCombo2()
            Combo2.SetFocus
        End Sub
        Public Sub ShowCombo1()
            Debug.Print Combo1.Text
        End Sub
        Public Sub ShowCombo2()
            Debug.Print Combo2.Text
        End Sub
        Private Sub CmdV_Click()
            Debug.Print "CmdV Click " & S(TextV) & " active " & Act()
        End Sub
        Public Opens As String
        Public Sub Opening_TextV()
            Opens = "TextV"
        End Sub
        Public Sub Opening_Text1()
            Opens = "Text1"
        End Sub
        Private Sub mnuTop_Click()
            If Opens = "TextV" Then TextV.SetFocus
            If Opens = "Text1" Then Text1.SetFocus
        End Sub
        Private Sub mnuDeep_Click()
            Debug.Print "mnuDeep Click"
        End Sub
        Private Sub TextR_GotFocus()
            Debug.Print "TextR GotFocus"
            Text1.SetFocus
        End Sub
        Private Sub Text1_KeyUp(KeyCode As Integer, Shift As Integer)
            Debug.Print "Text1 KeyUp"
        End Sub
        Public Sub ShowActive()
            Debug.Print Act() & ", Screen " & Screen.ActiveControl.Name
        End Sub
        Private Sub mnuCopy_Click()
            Debug.Print "mnuCopy Click " & S(TextV) & " active " & Act() & ", Screen " & Screen.ActiveControl.Name
            If Moving Then Text1.SetFocus
        End Sub
        Private Sub Toolbar1_ButtonClick(ByVal Button As MSComctlLib.Button)
            Debug.Print "ButtonClick " & S(TextV) & " active " & Act()
        End Sub
        Private Sub UpDown1_Change()
            Debug.Print "UpDown1 Change active " & Act()
        End Sub
        Private Sub TextS_GotFocus()
            TextS.SelStart = 0
            TextS.SelLength = Len(TextS)
        End Sub

        """
        + string.Concat(new[] { "Text1", "TextV", "CmdV", "UpDown1", "Check1", "List1", "Picture1" }.Select(n =>
            $"Private Sub {n}_GotFocus()\nDebug.Print \"{n} GotFocus\"\nEnd Sub\nPrivate Sub {n}_LostFocus()\nDebug.Print \"{n} LostFocus\"\nEnd Sub\n"))
        + string.Concat(new[] { "TextV", "CmdV", "Check1", "List1", "Picture1" }.Select(n => $"""
            Private Sub {n}_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
                Debug.Print "{n} MouseDown active " & Act()
            End Sub
            Private Sub {n}_MouseUp(Button As Integer, Shift As Integer, X As Single, Y As Single)
                Debug.Print "{n} MouseUp"
            End Sub

            """))
        + string.Concat(new[] { "Check1", "List1", "Picture1", "TextV" }.Select(n => $"Private Sub {n}_Click()\nDebug.Print \"{n} Click\"\nEnd Sub\n"));

    // Avalonia's own box selects everything on Tab, and the letter then replaced it all.
    [AvaloniaTheory]
    [InlineData("", "0,0 '' in 'abcdefgh'", "1,0 '' in 'xabcdefgh'")]
    [InlineData("Caret3", "3,0 '' in 'abcdefgh'", "4,0 '' in 'abcxdefgh'")]
    [InlineData("Middle", "2,2 'cd' in 'abcdefgh'", "3,0 '' in 'abxefgh'")]
    public void Tab_leaves_the_caret_and_the_selection_as_they_were(string before, string tabbed, string typed)
    {
        using var run = Start();
        if (before != "")
            run.Call(before);
        run.Tab();
        Shown(run, "ShowV").Should().Be(tabbed);
        Type(run, "x");
        Shown(run, "ShowV").Should().Be(typed);
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Shift_and_Tab_and_SetFocus_leave_them_too()
    {
        using var run = Start();
        run.Call("Caret3");
        Press(run, "CmdV");
        run.Tab(shift: true);
        Shown(run, "ShowV").Should().Be("3,0 '' in 'abcdefgh'");
        run.Call("Middle");
        run.Call("Focus1");
        run.Call("FocusV");
        Shown(run, "ShowV").Should().Be("2,2 'cd' in 'abcdefgh'");
        run.Errors.Should().BeEmpty();
    }

    // Code that sets Text puts the caret at the start, wherever the focus is.
    [AvaloniaFact]
    public void A_text_changed_by_code_while_the_focus_is_elsewhere()
    {
        using var run = Start();
        run.Call("NewText");
        run.Tab();
        Shown(run, "ShowV").Should().Be("0,0 '' in 'new text'");
        run.Errors.Should().BeEmpty();
    }

    // The commonest GotFocus handler there is. After a click the box has already put its caret where the click was, so the handler
    // has the last word.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_GotFocus_that_selects_all_leaves_it_all_selected(bool byClick)
    {
        using var run = Start();
        if (byClick)
            Press(run, "TextS", 40);
        else
        {
            run.Tab();
            run.Tab();
            run.Tab();
        }
        Shown(run, "ShowS").Should().Be("0,8 'abcdefgh' in 'abcdefgh'");
        Type(run, "x");
        Shown(run, "ShowS").Should().Be("1,0 '' in 'x'");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_selection_stays_when_a_button_takes_the_focus()
    {
        using var run = Selected();
        Press(run, "CmdV").Should().Equal("CmdV MouseDown active CmdV", "TextV LostFocus", "CmdV GotFocus",
            "CmdV Click 2,2 'cd' in 'abcdefgh' active CmdV", "CmdV MouseUp");
        run.Call("FocusV");
        Shown(run, "ShowV").Should().Be("2,2 'cd' in 'abcdefgh'");
        run.Errors.Should().BeEmpty();
    }

    // Neither moves the focus, so what they act on is still the active control.
    [AvaloniaFact]
    public void A_Toolbars_button_and_a_menu_leave_the_focus_where_it_is()
    {
        using var run = Selected();
        Press(run, "Toolbar1", 20).Should().Equal("ButtonClick 2,2 'cd' in 'abcdefgh' active TextV");
        run.Printed.Clear();
        run.Press(PhysicalKey.F5);
        run.Printed.Should().Equal("mnuCopy Click 2,2 'cd' in 'abcdefgh' active TextV, Screen TextV");
        Type(run, "x");
        Shown(run, "ShowV").Should().Be("3,0 '' in 'abxefgh'");
        run.Errors.Should().BeEmpty();
    }

    // The same menu opened and chosen from by mouse, or left by Escape. The box shows its selection all the while.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_open_menu_leaves_the_selection_drawn_and_as_it_was(bool chosen)
    {
        using var run = Selected();
        var presenter = Named(run, "TextV").GetVisualDescendants().OfType<TextPresenter>().Single();
        Press(run, "mnuTop");
        presenter.ShowSelectionHighlight.Should().BeTrue();
        Leave(run, chosen);
        run.Printed.Should().Equal(chosen ? ["mnuCopy Click 2,2 'cd' in 'abcdefgh' active TextV, Screen TextV"] : []);
        presenter.ShowSelectionHighlight.Should().BeTrue();
        Type(run, "x");
        Shown(run, "ShowV").Should().Be("3,0 '' in 'abxefgh'");
        run.Call("Focus1");
        presenter.ShowSelectionHighlight.Should().BeFalse();
        run.Errors.Should().BeEmpty();
    }

    // The form has a button with the same letter as the menu's item. A letter that nothing has does nothing.
    [AvaloniaTheory]
    [InlineData(PhysicalKey.C, "mnuCopy Click 2,2 'cd' in 'abcdefgh' active TextV, Screen TextV")]
    [InlineData(PhysicalKey.Z, null)]
    public void A_letter_in_an_open_menu_is_the_menus(PhysicalKey letter, string? expected)
    {
        using var run = Selected();
        Press(run, "mnuTop");
        run.Printed.Clear();
        run.Press(letter);
        run.Printed.Should().Equal(expected is null ? [] : [expected]);
        Shown(run, "ShowV").Should().Be("2,2 'cd' in 'abcdefgh'");
        run.Errors.Should().BeEmpty();
    }

    // The box is left only when the menu's Click moves the focus itself.
    [AvaloniaFact]
    public void A_menus_Click_that_moves_the_focus_raises_both_events_then()
    {
        using var run = Selected();
        run.Call("Move1");
        Press(run, "mnuTop");
        Leave(run, chosen: true);
        run.Printed.Should().Equal("mnuCopy Click 2,2 'cd' in 'abcdefgh' active TextV, Screen TextV", "TextV LostFocus", "Text1 GotFocus");
        run.Errors.Should().BeEmpty();
    }

    // Nor does a combo select its text again when a menu closes: the focus never left it.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_menu_leaves_a_combos_caret_alone(bool chosen)
    {
        using var run = Start();
        run.Call("FocusCombo1");
        Press(run, "Combo1", 17);
        Press(run, "mnuTop");
        Leave(run, chosen);
        Type(run, "x");
        Shown(run, "ShowCombo1").Should().HaveLength(9).And.EndWith("cdefgh");
        run.Errors.Should().BeEmpty();
    }

    // The same from the keyboard. The first Escape leaves the popup and the second the bar.
    [AvaloniaFact]
    public void Two_Escapes_leave_a_combos_selection_too()
    {
        using var run = Start();
        run.Call("FocusCombo1");
        Press(run, "Combo1", 17);
        Alt(run, PhysicalKey.M);
        run.Press(PhysicalKey.Escape);
        run.Press(PhysicalKey.Escape);
        Type(run, "x");
        Shown(run, "ShowCombo1").Should().HaveLength(9).And.EndWith("cdefgh");
        run.Errors.Should().BeEmpty();
    }

    // The top menu's own Click runs as it opens, and may give a control the focus while the menu is still open.
    [AvaloniaTheory]
    [InlineData("TextV", "TextV")]
    [InlineData("Text1", "Text1")]
    public void A_letter_is_the_menus_after_its_opening_Click_moved_the_focus(string opens, string active)
    {
        using var run = Selected();
        run.Call("Opening_" + opens);
        Press(run, "mnuTop");
        run.Press(PhysicalKey.Z);
        run.Printed.Should().NotContain(line => line.Contains("CmdV", StringComparison.Ordinal));
        run.Press(PhysicalKey.C);
        run.Printed.Should().Contain($"mnuCopy Click 2,2 'cd' in 'abcdefgh' active {active}, Screen {active}");
        run.Printed.Should().NotContain(line => line.Contains("CmdV", StringComparison.Ordinal));
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Letters_open_a_submenu_and_choose_from_it(bool byKey)
    {
        using var run = Selected();
        if (byKey)
            Alt(run, PhysicalKey.M);
        else
            Press(run, "mnuTop");
        run.Press(PhysicalKey.O);
        run.Press(PhysicalKey.D);
        run.Printed.Should().Equal("mnuDeep Click");
        Shown(run, "ShowV").Should().Be("2,2 'cd' in 'abcdefgh'");
        run.Errors.Should().BeEmpty();
    }

    // It's then the menu that has the keyboard, not the control: Escape leaves the menu, and the control sees no part of a letter.
    [AvaloniaFact]
    public void Every_key_is_the_menus_after_its_opening_Click_moved_the_focus()
    {
        using var run = Selected();
        run.Call("Opening_Text1");
        Press(run, "mnuTop");
        run.Printed.Should().Equal("TextV LostFocus", "Text1 GotFocus");
        run.Printed.Clear();
        foreach (var key in new[] { PhysicalKey.Z, PhysicalKey.Digit1 })
        {
            run.Press(key);
            run.Window.KeyReleaseQwerty(key, RawInputModifiers.None);
            OptionTabStopTests.Pump();
        }
        run.Printed.Should().BeEmpty();
        run.Press(PhysicalKey.Escape);
        run.Press(PhysicalKey.Escape);
        run.Window.GetVisualDescendants().OfType<VBMenuBar>().Single().IsOpen.Should().BeFalse();
        run.Press(PhysicalKey.C);
        run.Printed.Should().NotContain(line => line.Contains("mnuCopy", StringComparison.Ordinal));
        Shown(run, "ShowActive").Should().Be("Text1, Screen Text1");
        run.Errors.Should().BeEmpty();
    }

    // The combo was left for Text1, so coming back to it is an ordinary arrival, and all its text is selected.
    [AvaloniaFact]
    public void A_combo_left_and_focused_again_under_an_open_menu_selects_all()
    {
        using var run = Start();
        run.Call("FocusCombo1");
        Press(run, "Combo1", 17);
        run.Call("Opening_Text1");
        Press(run, "mnuTop");
        run.Call("FocusCombo1");
        run.Press(PhysicalKey.Escape);
        run.Press(PhysicalKey.Escape);
        Type(run, "x");
        Shown(run, "ShowCombo1").Should().Be("x");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.C)]
    [InlineData(PhysicalKey.Escape)]
    public void A_closed_menu_is_forgotten(PhysicalKey key)
    {
        using var run = Selected();
        Press(run, "mnuTop");
        VBMenuBar.InUse.Should().NotBeNull();
        run.Press(key);
        run.Press(key);
        VBMenuBar.InUse.Should().BeNull();
    }

    // What acts on Me.ActiveControl must not get the box the focus was only passing through.
    [AvaloniaFact]
    public void A_GotFocus_that_sends_the_focus_back_leaves_ActiveControl_right()
    {
        using var run = Start();
        run.Call("FocusCombo2");
        run.Printed.Clear();
        run.Tab();
        run.Printed.Should().Equal("TextR GotFocus", "Text1 GotFocus");
        Shown(run, "ShowActive").Should().Be("Text1, Screen Text1");
        run.Errors.Should().BeEmpty();
    }

    // A handler of the press that throws keeps the rest of it from coming back up the form.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_press_that_failed_doesnt_hold_later_focus_events(bool byCode)
    {
        using var run = Start();
        var button = Named(run, "CmdV");
        button.AddHandler(InputElement.PointerPressedEvent, (_, _) => throw new InvalidOperationException("this press fails"), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var point = button.TranslatePoint(new Point(8, 8), run.Window)!.Value;
        FluentActions.Invoking(() => run.Window.MouseDown(point, MouseButton.Left)).Should().Throw<InvalidOperationException>();
        run.Printed.Clear();
        if (byCode)
            run.Call("FocusV");
        else
            run.Tab();
        run.Printed.Should().Equal("Text1 LostFocus", "TextV GotFocus");
    }

    private static void Alt(OptionTabStopTests.Run run, PhysicalKey letter)
    {
        run.Window.KeyPressQwerty(letter, RawInputModifiers.Alt);
        OptionTabStopTests.Pump();
    }

    private static void Leave(OptionTabStopTests.Run run, bool chosen)
    {
        run.Printed.Clear();
        if (chosen)
        {
            run.Press(PhysicalKey.ArrowDown);
            run.Press(PhysicalKey.Enter);
        }
        else
        {
            // The first leaves the popup and the second the bar, for a menu opened by mouse too (#8065).
            run.Press(PhysicalKey.Escape);
            run.Press(PhysicalKey.Escape);
        }
    }

    // A click on an UpDown leaves the focus too, though Tab stops at one.
    [AvaloniaFact]
    public void A_click_on_an_UpDown_leaves_the_focus_and_Tab_reaches_it()
    {
        using var run = Selected();
        Press(run, "UpDown1").Should().Equal("UpDown1 Change active TextV");
        for (var i = 0; i < 4; i++)
            run.Tab();
        run.Printed.Should().EndWith("UpDown1 GotFocus");
        run.Errors.Should().BeEmpty();
    }

    // A combo's edit box is the exception: all its text is selected each time the focus comes to it, a first click included, so what's
    // typed replaces it.
    [AvaloniaTheory]
    [InlineData("Combo1")]
    [InlineData("Combo2")]
    public void A_combo_selects_all_its_text_as_the_focus_comes(string combo)
    {
        using var byCode = Start();
        byCode.Call("Focus" + combo);
        Type(byCode, "x");
        Shown(byCode, "Show" + combo).Should().Be("x");

        using var byClick = Start();
        Press(byClick, combo, 17);
        Type(byClick, "x");
        Shown(byClick, "Show" + combo).Should().Be("x");

        // A click once it has the focus puts the caret down, as in any text box.
        using var again = Start();
        again.Call("Focus" + combo);
        Press(again, combo, 17);
        Type(again, "x");
        Shown(again, "Show" + combo).Should().HaveLength(9).And.EndWith("cdefgh");
        byCode.Errors.Concat(byClick.Errors).Concat(again.Errors).Should().BeEmpty();
    }

    // Pixel row by pixel row down a combo at its usual height, and then along it (#8140). VB6's border is three pixels wide and HexIDE's
    // is one, so the rows between say nothing here. HexIDE opened the list for a click above or below the line of text.
    [AvaloniaTheory]
    [InlineData(17, 0, "selected")]
    [InlineData(17, 3, "caret")]
    [InlineData(17, 4, "caret")]
    [InlineData(17, 5, "caret")]
    [InlineData(17, 10, "caret")]
    [InlineData(17, 15, "caret")]
    [InlineData(17, 16, "caret")]
    [InlineData(17, 17, "caret")]
    [InlineData(17, 20, "selected")]
    [InlineData(0, 10, "selected")]
    [InlineData(72, 10, "open")]
    public void Only_a_combos_button_opens_its_list(int x, int y, string expected)
    {
        using var run = OptionTabStopTests.Start(Source.Replace("Text = \"abcdefgh\"\nHeight = 420\nLeft = 4080", "Text = \"abcdefgh\"\nHeight = 315\nLeft = 4080"));
        run.Window.UpdateLayout();
        run.Call("FocusCombo1");
        var combo = (VBComboBox)Named(run, "Combo1");
        combo.Bounds.Size.Should().Be(new Size(80, 21));
        Press(run, "Combo1", x, y);
        combo.IsDropDownOpen.Should().Be(expected == "open");
        combo.IsKeyboardFocusWithin.Should().BeTrue();
        if (expected == "open")
            return;
        Type(run, "x");
        Shown(run, "ShowCombo1").Should().EndWith(expected == "caret" ? "cdefgh" : "x").And.HaveLength(expected == "caret" ? 9 : 1);
        run.Errors.Should().BeEmpty();
    }

    // A Simple Combo's edit box takes a press above or below its text too, and in both a drag from there selects.
    [AvaloniaTheory]
    [InlineData("Combo1", 3)]
    [InlineData("Combo1", 10)]
    [InlineData("Combo1", 17)]
    [InlineData("Combo2", 3)]
    [InlineData("Combo2", 10)]
    [InlineData("Combo2", 17)]
    public void A_press_beside_a_combos_text_is_the_texts(string name, int y)
    {
        using var run = OptionTabStopTests.Start(Source.Replace("Text = \"abcdefgh\"\nHeight = 420\nLeft = 4080", "Text = \"abcdefgh\"\nHeight = 315\nLeft = 4080"));
        run.Window.UpdateLayout();
        run.Call("Focus" + name);
        Press(run, name, 17, y);
        Type(run, "x");
        Shown(run, "Show" + name).Should().EndWith("cdefgh").And.HaveLength(9);

        using var drag = OptionTabStopTests.Start(Source.Replace("Text = \"abcdefgh\"\nHeight = 420\nLeft = 4080", "Text = \"abcdefgh\"\nHeight = 315\nLeft = 4080"));
        drag.Window.UpdateLayout();
        drag.Call("Focus" + name);
        var combo = Named(drag, name);
        var (from, to) = (combo.TranslatePoint(new Point(17, y), drag.Window)!.Value, combo.TranslatePoint(new Point(40, y), drag.Window)!.Value);
        drag.Window.MouseMove(from);
        drag.Window.MouseDown(from, MouseButton.Left);
        drag.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        drag.Window.MouseUp(to, MouseButton.Left);
        OptionTabStopTests.Pump();
        Type(drag, "x");
        Shown(drag, "Show" + name).Should().StartWith("ab").And.Match(s => s.Length < 8 && s.Contains('x'));
        run.Errors.Concat(drag.Errors).Should().BeEmpty();
    }

    // Its font says how high a combo is, whatever the form's file has, and its text stands on VB6's line (#8908).
    [AvaloniaTheory]
    [InlineData(315)]
    [InlineData(420)]
    public void A_combos_text_stands_where_VB6_has_it(int height)
    {
        using var run = OptionTabStopTests.Start(Source.Replace("Text = \"abcdefgh\"\nHeight = 420\nLeft = 4080", $"Text = \"abcdefgh\"\nHeight = {height}\nLeft = 4080"));
        run.Window.UpdateLayout();
        var combo = Named(run, "Combo1");
        var text = combo.GetVisualDescendants().OfType<TextPresenter>().Single();
        combo.Bounds.Height.Should().Be(21);
        text.TranslatePoint(new Point(0, text.TextLayout.Baseline), combo)!.Value.Y.Should().BeApproximately(14, 0.5);
        text.GetVisualAncestors().OfType<TextBox>().First().Bounds.Height.Should().Be(17, "it stands inside the edge");
    }

    // On its own, since a form with a mask box on it is still refused (#1098).
    [AvaloniaFact]
    public void A_mask_box_keeps_its_caret_and_selection_as_a_text_box_does()
    {
        FormDeserializer.TryGetComponentClass("MSMask.MaskEdBox", out var component).Should().BeTrue();
        var mask = (TextBox)component!.Instantiate(new ComponentInstance(component, "Mask1"));
        var bag = (ICSharpPropertyBag)mask;
        bag.TrySetProperty("Text", new("abcdefgh")).Should().BeTrue();
        bag.TrySetProperty("SelStart", new(3)).Should().BeTrue();
        var (before, after) = (new Button { TabIndex = mask.TabIndex }, new Button { TabIndex = mask.TabIndex });
        var window = new Window { Content = new StackPanel { Children = { before, mask, after } } };
        window.Show();
        try
        {
            before.Focus();
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            OptionTabStopTests.Pump();
            mask.IsFocused.Should().BeTrue();
            (mask.SelectionStart, mask.SelectionEnd).Should().Be((3, 3));
            bag.TrySetProperty("SelStart", new(2)).Should().BeTrue();
            bag.TrySetProperty("SelLength", new(2)).Should().BeTrue();
            after.Focus();
            OptionTabStopTests.Pump();
            (mask.SelectionStart, mask.SelectionEnd).Should().Be((2, 4));
        }
        finally
        {
            window.Close();
        }
    }

    // HideSelection, True unless the form says otherwise, is about the look alone.
    [AvaloniaTheory]
    [InlineData("TextV", false)]
    [InlineData("TextH", true)]
    public void What_a_selection_looks_like_without_the_focus(string name, bool drawn)
    {
        using var run = Start();
        var box = (VBTextBox)Named(run, name);
        var presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        Press(run, name);
        presenter.ShowSelectionHighlight.Should().BeTrue();
        run.Call("Focus1");
        presenter.ShowSelectionHighlight.Should().Be(drawn);
    }

    // The order of a click's events on each kind of control (#7948). On main the two focus events came first.
    [AvaloniaTheory]
    [InlineData("TextV", "TextV MouseDown active TextV; Text1 LostFocus; TextV GotFocus; TextV MouseUp; TextV Click")]
    [InlineData("CmdV", "CmdV MouseDown active CmdV; Text1 LostFocus; CmdV GotFocus; CmdV Click 0,0 '' in 'abcdefgh' active CmdV; CmdV MouseUp")]
    [InlineData("Check1", "Check1 MouseDown active Check1; Text1 LostFocus; Check1 GotFocus; Check1 Click; Check1 MouseUp")]
    [InlineData("List1", "List1 MouseDown active List1; Text1 LostFocus; List1 GotFocus; List1 Click; List1 MouseUp")]
    [InlineData("Picture1", "Picture1 MouseDown active Picture1; Text1 LostFocus; Picture1 GotFocus; Picture1 MouseUp; Picture1 Click")]
    public void A_clicks_events_come_in_VB6s_order(string control, string expected)
    {
        using var run = Start();
        string.Join("; ", Press(run, control)).Should().Be(expected);
        run.Errors.Should().BeEmpty();
    }

    private static OptionTabStopTests.Run Start()
    {
        var run = OptionTabStopTests.Start(Source);
        run.Window.UpdateLayout();
        run.Errors.Should().BeEmpty();
        run.Printed.Clear();
        return run;
    }

    private static OptionTabStopTests.Run Selected()
    {
        var run = Start();
        run.Call("FocusV");
        run.Call("Middle");
        run.Printed.Clear();
        return run;
    }

    private static Control Named(OptionTabStopTests.Run run, string name) =>
        run.Window.GetVisualDescendants().OfType<Control>().First(c => VBProps.GetName(c) == name);

    private static List<string> Press(OptionTabStopTests.Run run, string name, int x = 8, int y = 8)
    {
        run.Printed.Clear();
        var point = Named(run, name).TranslatePoint(new Point(x, y), run.Window)!.Value;
        run.Window.MouseMove(new Point(1, 1));
        run.Window.MouseDown(point, MouseButton.Left);
        OptionTabStopTests.Pump();
        run.Window.MouseUp(point, MouseButton.Left);
        OptionTabStopTests.Pump();
        return [.. run.Printed];
    }

    private static void Type(OptionTabStopTests.Run run, string text)
    {
        run.Window.KeyTextInput(text);
        OptionTabStopTests.Pump();
    }

    private static string Shown(OptionTabStopTests.Run run, string sub)
    {
        run.Printed.Clear();
        run.Call(sub);
        return run.Printed.Single();
    }
}
