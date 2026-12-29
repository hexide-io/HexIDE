using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A ComboBox's Click, Change and DropDown (#1429). Each case replays one of the probe's sequences on its form, and every
/// line is the one vb6.exe logged for the same input, native and p-code agreeing (the oracle's "A ComboBox's Click, Change
/// and DropDown, with real input").
/// </summary>
public class ComboBoxEventTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string ProbeForm = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "CEProbe"
           ClientHeight    =   3600
           ClientLeft      =   60
           ClientTop       =   400
           ClientWidth     =   6000
           ScaleHeight     =   3600
           ScaleWidth      =   6000
           Begin VB.ComboBox Combo3
              Height          =   315
              Left            =   3960
              Style           =   2  'Dropdown List
              TabIndex        =   2
              Top             =   120
              Width           =   1800
           End
           Begin VB.ComboBox Combo2
              Height          =   1335
              Left            =   2040
              Style           =   1  'Simple Combo
              TabIndex        =   1
              Text            =   "Combo2"
              Top             =   120
              Width           =   1800
           End
           Begin VB.ComboBox Combo1
              Height          =   315
              Left            =   120
              TabIndex        =   0
              Text            =   "Combo1"
              Top             =   120
              Width           =   1800
           End
        End
        Attribute VB_Name = "Form1"
        Private Function St(ByVal c As Object) As String
            St = "li=" & c.ListIndex & " text=[" & c.Text & "]"
        End Function
        Private Sub Form_Load()
            Combo1.AddItem "apple": Combo1.AddItem "Banana": Combo1.AddItem "cherry"
            Combo2.AddItem "apple": Combo2.AddItem "Banana": Combo2.AddItem "cherry"
            Combo3.AddItem "apple": Combo3.AddItem "Banana": Combo3.AddItem "cherry"
        End Sub
        Private Sub Combo1_Click()
            Debug.Print "  Combo1 Click " & St(Combo1)
        End Sub
        Private Sub Combo1_Change()
            Debug.Print "  Combo1 Change " & St(Combo1)
        End Sub
        Private Sub Combo1_DropDown()
            Debug.Print "  Combo1 DropDown " & St(Combo1)
        End Sub
        Private Sub Combo2_Click()
            Debug.Print "  Combo2 Click " & St(Combo2)
        End Sub
        Private Sub Combo2_Change()
            Debug.Print "  Combo2 Change " & St(Combo2)
        End Sub
        Private Sub Combo3_Click()
            Debug.Print "  Combo3 Click " & St(Combo3)
        End Sub
        Private Sub Combo3_Change()
            Debug.Print "  Combo3 Change " & St(Combo3)
        End Sub
        Private Sub Combo3_DropDown()
            Debug.Print "  Combo3 DropDown " & St(Combo3)
        End Sub

        """;

    /// <summary>A running form, kept open so input can be sent to it; disposing closes it.</summary>
    private sealed class Running : IDisposable
    {
        public required VBFormRuntime Window { get; init; }
        public List<string> Printed { get; } = [];
        public List<Exception> Errors { get; } = [];
        public Action? Detach { get; set; }

        public VBComboBox Combo(string name) =>
            Window.GetVisualDescendants().OfType<VBComboBox>().First(c => VBProps.GetName(c) == name);

        public void Dispose()
        {
            Window.Close();
            Detach?.Invoke();
        }
    }

    private static Running Start(string source = ProbeForm)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        VBLoader.RunForm(form, CancellationToken.None, out var window, null);
        var run = new Running { Window = window };
        void OnFaulted(VBWindowContext _, Exception e) => run.Errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => run.Errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => run.Errors.Add(e);
        VBDebugConsole.Output += run.Printed.Add;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        run.Detach = () =>
        {
            VBDebugConsole.Output -= run.Printed.Add;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        };
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        run.Printed.Clear();
        return run;
    }

    private static Avalonia.Input.Platform.PlatformHotkeyConfiguration Hotkeys =>
        Application.Current!.PlatformSettings!.HotkeyConfiguration;

    // Clicks the middle of a visual, through whichever top level holds it: the dropdown's items are in its popup.
    private static void ClickOn(Visual target)
    {
        var top = TopLevel.GetTopLevel(target)!;
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), top)!.Value;
        top.MouseDown(point, MouseButton.Left);
        top.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(Running run, Key key, PhysicalKey physical, RawInputModifiers mods = RawInputModifiers.None)
    {
        run.Window.KeyPress(key, mods, physical, null);
        run.Window.KeyRelease(key, mods, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Type(Running run, string text)
    {
        foreach (var c in text)
            run.Window.KeyTextInput(c.ToString());
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Sends the input a step's label describes, as the probe sent it.</summary>
    private static void Perform(Running run, string list, string action)
    {
        var combo = run.Combo(list);
        switch (action)
        {
            case "click arrow":
                ClickOn(combo.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(b => b.Name == "toggle"));
                break;
            case var a when a.StartsWith("click item ", StringComparison.Ordinal):
                ClickOn(combo.ContainerFromIndex(int.Parse(a["click item ".Length..]))!);
                break;
            case "click arrow, click same item":
                Perform(run, list, "click arrow");
                Perform(run, list, $"click item {combo.SelectedIndex}");
                break;
            case var a when a.StartsWith("type ", StringComparison.Ordinal):
                Type(run, a["type ".Length..]);
                break;
            case "select all":
                combo.GetVisualDescendants().OfType<TextBox>().First().SelectAll();
                break;
            case "Backspace":
                Press(run, Key.Back, PhysicalKey.Backspace);
                break;
            case "Up":
                Press(run, Key.Up, PhysicalKey.ArrowUp);
                break;
            case "Down":
                Press(run, Key.Down, PhysicalKey.ArrowDown);
                break;
            case "F4":
                Press(run, Key.F4, PhysicalKey.F4);
                break;
            case "Enter":
                Press(run, Key.Enter, PhysicalKey.Enter);
                break;
            case "Escape":
                Press(run, Key.Escape, PhysicalKey.Escape);
                break;
            case "Alt+Down":
                Press(run, Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Alt);
                break;
            default:
                throw new InvalidOperationException($"No input for '{action}'");
        }
    }

    private static void Replay(string list, (string Action, string[] Lines)[] steps)
    {
        using var run = Start();
        run.Combo(list).Focus();
        Dispatcher.UIThread.RunJobs();
        foreach (var (action, lines) in steps)
        {
            run.Printed.Clear();
            Perform(run, list, action);
            run.Errors.Should().BeEmpty(action);
            run.Printed.Should().Equal(lines, action);
        }
    }

    // The mouse marks an item of an open list, ListIndex is that item at once, and no event comes. A key goes on from there and chooses.
    // VB6 SP6 with a real mouse and real keys, native code and p-code alike (#8908). KeyDown sees the ListIndex from before the key.
    [AvaloniaTheory]
    [InlineData(2, "Enter", "5", "KeyDown 13 5|Click 5|KeyPress 13 5")]
    [InlineData(2, "Down", "6", "KeyDown 40 5|Click 6")]
    [InlineData(2, "Up", "4", "KeyDown 38 5|Click 4")]
    [InlineData(2, "Down Enter", "6", "KeyDown 40 5|Click 6|KeyDown 13 6|KeyPress 13 6")]
    [InlineData(2, "Escape", "0", "KeyDown 27 5|KeyPress 27 0")]
    [InlineData(2, "Down Escape", "6", "KeyDown 40 5|Click 6|KeyDown 27 6|KeyPress 27 6")]
    [InlineData(2, "F4", "5", "KeyDown 115 5|Click 5")]
    [InlineData(2, "Down F4", "6", "KeyDown 40 5|Click 6|KeyDown 115 6")]
    [InlineData(2, "Tab", "0", null)]
    [InlineData(0, "Enter", "0 item0", null)]
    [InlineData(0, "F4", "5 item5", "KeyDown 115 5|Click 5")]
    [InlineData(0, "Down Enter", "6 item6", null)]
    [InlineData(0, "Escape", "0 item0", null)]
    [InlineData(0, "Tab", "0 item0", null)]
    public void The_mouse_marks_an_item_of_an_open_list_and_the_keys_go_on_from_it(int style, string keys, string after, string? events)
    {
        using var run = Start($"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 6000
               ClientWidth = 4000
               Begin VB.ComboBox Combo1
                  Height = 315
                  Left = 120
                  Style = {style}
                  TabIndex = 0
                  Top = 120
                  Width = 1800
               End
               Begin VB.TextBox Text1
                  Height = 315
                  Left = 2400
                  TabIndex = 1
                  Top = 120
                  Width = 900
               End
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                Dim i
                For i = 0 To 9: Combo1.AddItem "item" & i: Next
                Combo1.ListIndex = 0
            End Sub
            Private Sub Combo1_Click()
                Debug.Print "Click " & Combo1.ListIndex
            End Sub
            Private Sub Combo1_KeyDown(KeyCode As Integer, Shift As Integer)
                Debug.Print "KeyDown " & KeyCode & " " & Combo1.ListIndex
            End Sub
            Private Sub Combo1_KeyPress(KeyAscii As Integer)
                Debug.Print "KeyPress " & KeyAscii & " " & Combo1.ListIndex
            End Sub

            """);
        var combo = run.Combo("Combo1");
        int ListIndex() => AvaloniaInteroperability.TryGet(combo, VBProperties.ListIndexProperty, out var value) ? Convert.ToInt32(value.Value) : -2;
        combo.Focus();
        Dispatcher.UIThread.RunJobs();
        Perform(run, "Combo1", "F4");
        run.Printed.Clear();
        var item = combo.ContainerFromIndex(5)!;
        var top = TopLevel.GetTopLevel(item)!;
        foreach (var x in new[] { 10, 12 })
            top.MouseMove(item.TranslatePoint(new Point(x, 5), top)!.Value);
        Dispatcher.UIThread.RunJobs();
        (ListIndex(), run.Printed.Count).Should().Be((5, 0));

        foreach (var key in keys.Split(' '))
            if (key == "Tab") Press(run, Key.Tab, PhysicalKey.Tab);
            else Perform(run, "Combo1", key);

        run.Errors.Should().BeEmpty();
        (style == 2 ? $"{ListIndex()}" : $"{ListIndex()} {combo.Text}").Should().Be(after);
        combo.IsDropDownOpen.Should().Be(keys is "Down" or "Up");
        if (events is not null)
            run.Printed.Should().Equal(events.Split('|'));
        else
            run.Printed.Where(line => line.StartsWith("Click", StringComparison.Ordinal)).Should().HaveCount(keys.StartsWith("Down", StringComparison.Ordinal) ? 1 : 0);
    }

    // A drive list's Change waits until its list closes, also by Escape. That takes back what the mouse marked, and not what a key chose.
    [AvaloniaTheory]
    [InlineData(true, "Enter", 1, 1)]
    [InlineData(true, "F4", 1, 1)]
    [InlineData(true, "Escape", 0, 0)]
    [InlineData(true, "Down Enter", 2, 1)]
    [InlineData(false, "Down Escape", 1, 1)]
    [InlineData(false, "Enter", 0, 0)]
    public void A_drive_lists_Change_comes_as_its_list_closes(bool mouse, string keys, int after, int changes)
    {
        var folder = System.IO.Path.GetTempPath();
        var list = new VBDriveListBox(new VbFiles { ReadFileSystemDrives = () => [new('C', folder), new('D', folder), new('E', folder)] }) { Width = 120 };
        list.SelectedIndex = 0;
        var window = new Window { Width = 300, Height = 300, Content = new Canvas { Children = { list } } };
        window.Show();
        try
        {
            var raised = 0;
            list.SelectionChanged += (_, _) => raised++;
            void Send(Key key, PhysicalKey physical)
            {
                window.KeyPress(key, RawInputModifiers.None, physical, null);
                window.KeyRelease(key, RawInputModifiers.None, physical, null);
                Dispatcher.UIThread.RunJobs();
            }
            list.Focus();
            Send(Key.F4, PhysicalKey.F4);
            if (mouse)
            {
                var item = list.ContainerFromIndex(1)!;
                var top = TopLevel.GetTopLevel(item)!;
                foreach (var x in new[] { 10, 12 })
                    top.MouseMove(item.TranslatePoint(new Point(x, 5), top)!.Value);
                Dispatcher.UIThread.RunJobs();
                list.ListIndex.Should().Be(1);
            }
            foreach (var key in keys.Split(' '))
            {
                raised.Should().Be(0, "the list is open");
                if (key == "Down") Send(Key.Down, PhysicalKey.ArrowDown);
                else Send(Enum.Parse<Key>(key), Enum.Parse<PhysicalKey>(key));
            }
            (list.IsDropDownOpen, list.SelectedIndex, raised).Should().Be((false, after, changes));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_Dropdown_Combo_s_mouse_and_typing_raise_DropDown_Click_and_Change_as_vb6_exe_s_do() =>
        Replay("Combo1",
        [
            ("click arrow", ["  Combo1 DropDown li=-1 text=[Combo1]"]),
            ("click item 2", ["  Combo1 Click li=2 text=[cherry]"]),
            ("type x", ["  Combo1 Change li=-1 text=[x]"]),
            ("Backspace", ["  Combo1 Change li=-1 text=[]"]),
            ("Up", ["  Combo1 Click li=0 text=[apple]"]),
            ("Down", ["  Combo1 Click li=1 text=[Banana]"]),
            ("select all", []),
            ("type apple",
            [
                "  Combo1 Change li=-1 text=[a]", "  Combo1 Change li=-1 text=[ap]", "  Combo1 Change li=-1 text=[app]",
                "  Combo1 Change li=-1 text=[appl]", "  Combo1 Change li=-1 text=[apple]",
            ]),
            ("Alt+Down", ["  Combo1 DropDown li=-1 text=[apple]"]),
            ("Escape", []),
        ]);

    [AvaloniaFact]
    public void A_Dropdown_Combo_s_keys_in_its_open_list_move_the_selection_at_once_as_vb6_exe_s_do() =>
        Replay("Combo1",
        [
            ("click arrow", ["  Combo1 DropDown li=-1 text=[Combo1]"]),
            ("click item 1", ["  Combo1 Click li=1 text=[Banana]"]),
            ("F4", ["  Combo1 DropDown li=1 text=[Banana]"]),
            ("Down", ["  Combo1 Click li=2 text=[cherry]"]),
            ("Down", []),
            ("Enter", []),
            ("F4", ["  Combo1 DropDown li=2 text=[cherry]"]),
            ("Up", ["  Combo1 Click li=1 text=[Banana]"]),
            ("Escape", []),
            ("click arrow, click same item", ["  Combo1 DropDown li=1 text=[Banana]", "  Combo1 Click li=1 text=[Banana]"]),
        ]);

    [AvaloniaFact]
    public void A_Dropdown_List_takes_the_mouse_and_keys_as_vb6_exe_s_does() =>
        Replay("Combo3",
        [
            ("click arrow", ["  Combo3 DropDown li=-1 text=[]"]),
            ("click item 1", ["  Combo3 Click li=1 text=[Banana]"]),
            ("Down", ["  Combo3 Click li=2 text=[cherry]"]),
            ("type a", ["  Combo3 Click li=0 text=[apple]"]),
            ("click arrow, click same item", ["  Combo3 DropDown li=0 text=[apple]", "  Combo3 Click li=0 text=[apple]"]),
        ]);

    [AvaloniaFact]
    public void A_Dropdown_List_s_keys_in_its_open_list_move_the_selection_at_once_as_vb6_exe_s_do() =>
        Replay("Combo3",
        [
            ("F4", ["  Combo3 DropDown li=-1 text=[]"]),
            ("Down", ["  Combo3 Click li=0 text=[apple]"]),
            ("Down", ["  Combo3 Click li=1 text=[Banana]"]),
            ("Enter", []),
            ("F4", ["  Combo3 DropDown li=1 text=[Banana]"]),
            ("Up", ["  Combo3 Click li=0 text=[apple]"]),
            ("Escape", []),
        ]);

    // A Simple Combo's list is always shown in VB6, which is #1603's; its keys and typing are what is measured here.
    [AvaloniaFact]
    public void A_Simple_Combo_s_typing_and_keys_raise_Change_and_Click_as_vb6_exe_s_do() =>
        Replay("Combo2",
        [
            ("select all", []),
            ("type x", ["  Combo2 Change li=-1 text=[x]"]),
            ("Down", ["  Combo2 Click li=0 text=[apple]"]),
        ]);

    private const string MouseForm = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight    =   6000
           ClientWidth     =   7000
           ScaleHeight     =   6000
           ScaleWidth      =   7000
           Begin VB.Frame Frame1
              Height          =   2400
              Left            =   3300
              Top             =   120
              Width           =   3300
              Begin VB.ComboBox InFrame
                 Height          =   315
                 Left            =   240
                 Style           =   2
                 Top             =   300
                 Width           =   2415
              End
           End
           Begin VB.PictureBox Picture1
              Height          =   2400
              Left            =   3300
              ScaleHeight     =   2340
              ScaleWidth      =   3240
              Top             =   3000
              Width           =   3300
              Begin VB.ComboBox InPicture
                 Height          =   315
                 Left            =   240
                 Style           =   2
                 Top             =   300
                 Width           =   2415
              End
           End
           Begin VB.ComboBox OnForm
              Height          =   315
              Left            =   240
              Style           =   0
              Top             =   420
              Width           =   2415
           End
           Begin VB.ComboBox AList
              Height          =   315
              Left            =   240
              Style           =   2
              Top             =   3300
              Width           =   2415
           End
        End
        Attribute VB_Name = "Form1"
        Private Sub Form_Load()
            Dim i As Integer
            For i = 1 To 6
                OnForm.AddItem i: AList.AddItem i: InFrame.AddItem i: InPicture.AddItem i
            Next
        End Sub
        Private Sub Form_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
            Debug.Print "Form MouseDown " & Button
        End Sub
        Private Sub Form_MouseUp(Button As Integer, Shift As Integer, X As Single, Y As Single)
            Debug.Print "Form MouseUp " & Button
        End Sub
        Private Sub Form_Click()
            Debug.Print "Form Click"
        End Sub
        Private Sub Frame1_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
            Debug.Print "Frame1 MouseDown " & Button
        End Sub
        Private Sub Frame1_MouseUp(Button As Integer, Shift As Integer, X As Single, Y As Single)
            Debug.Print "Frame1 MouseUp " & Button
        End Sub
        Private Sub Frame1_Click()
            Debug.Print "Frame1 Click"
        End Sub
        Private Sub Picture1_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
            Debug.Print "Picture1 MouseDown " & Button
        End Sub
        Private Sub Picture1_MouseUp(Button As Integer, Shift As Integer, X As Single, Y As Single)
            Debug.Print "Picture1 MouseUp " & Button
        End Sub
        Private Sub Picture1_Click()
            Debug.Print "Picture1 Click"
        End Sub
        Private Sub OnForm_Click()
            Debug.Print "OnForm Click " & OnForm.ListIndex
        End Sub
        Private Sub OnForm_DropDown()
            Debug.Print "OnForm DropDown"
        End Sub
        Private Sub AList_Click()
            Debug.Print "AList Click " & AList.ListIndex
        End Sub
        Private Sub AList_DropDown()
            Debug.Print "AList DropDown"
        End Sub
        Private Sub InFrame_Click()
            Debug.Print "InFrame Click " & InFrame.ListIndex
        End Sub
        Private Sub InFrame_DropDown()
            Debug.Print "InFrame DropDown"
        End Sub
        Private Sub InPicture_Click()
            Debug.Print "InPicture Click " & InPicture.ListIndex
        End Sub
        Private Sub InPicture_DropDown()
            Debug.Print "InPicture DropDown"
        End Sub

        """;

    // vb6.exe's own log, SP6 with real clicks on 2026-12-25 (#8472): the open list is a window of its own, and what it's on hears
    // nothing of it. The bare form's click at the end shows that the handlers are there.
    [AvaloniaFact]
    public void Picking_from_an_open_list_raises_no_mouse_event_of_what_the_ComboBox_is_on()
    {
        using var run = Start(MouseForm);

        foreach (var name in new[] { "OnForm", "AList", "InFrame", "InPicture" })
        {
            Perform(run, name, "click arrow");
            Perform(run, name, "click item 2");
        }
        run.Window.MouseDown(new Point(100, 380), MouseButton.Left);
        run.Window.MouseUp(new Point(100, 380), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(
            "OnForm DropDown", "OnForm Click 2", "AList DropDown", "AList Click 2",
            "InFrame DropDown", "InFrame Click 2", "InPicture DropDown", "InPicture Click 2",
            "Form MouseDown 1", "Form MouseUp 1", "Form Click");
    }

    private const string SelectSecondItem = "X.AddItem \"apple\": X.AddItem \"Banana\": X.ListIndex = 1";
    private const string TextWithOneItem = "X.AddItem \"apple\": X.Text = \"zz\"";

    // #7931: vb6.exe SP6 native and p-code agreed on the cleared state and logged no Change or Click.
    [AvaloniaTheory]
    [InlineData("Combo1", SelectSecondItem, "Banana", 1, 2)]
    [InlineData("Combo2", SelectSecondItem, "Banana", 1, 2)]
    [InlineData("Combo1", TextWithOneItem, "zz", -1, 1)]
    [InlineData("Combo2", TextWithOneItem, "zz", -1, 1)]
    [InlineData("Combo1", "X.Text = \"yy\"", "yy", -1, 0)]
    [InlineData("Combo2", "X.Text = \"yy\"", "yy", -1, 0)]
    [InlineData("Combo1", "X.Text = \"\"", "", -1, 0)]
    [InlineData("Combo2", "X.Text = \"\"", "", -1, 0)]
    [InlineData("Combo3", SelectSecondItem, "Banana", 1, 2)]
    public void Clear_empties_the_combo_without_raising_Change_or_Click(
        string control, string setup, string text, int listIndex, int listCount)
    {
        var source = ProbeForm.ReplaceLineEndings("\n").Replace("""
                Combo1.AddItem "apple": Combo1.AddItem "Banana": Combo1.AddItem "cherry"
                Combo2.AddItem "apple": Combo2.AddItem "Banana": Combo2.AddItem "cherry"
                Combo3.AddItem "apple": Combo3.AddItem "Banana": Combo3.AddItem "cherry"
            """.ReplaceLineEndings("\n"), "    " + setup.Replace("X.", control + ".")) + "\n" + $$"""
            Private Sub ClearCombo()
                Debug.Print St({{control}}) & " count=" & {{control}}.ListCount
                {{control}}.Clear
                Debug.Print St({{control}}) & " count=" & {{control}}.ListCount
            End Sub
            """;
        using var run = Start(source);

        run.Window.ExecuteSub("ClearCombo");
        Dispatcher.UIThread.RunJobs();

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal($"li={listIndex} text=[{text}] count={listCount}", "li=-1 text=[] count=0");
        var combo = run.Combo(control);
        if (combo.IsEditable)
            combo.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "PART_EditableTextBox")
                .Text.Should().BeNullOrEmpty();
    }

    // From code (the oracle's "A ComboBox's Text, at each Style"): ListIndex raises Click when it moves the selection, Text
    // raises Change unless it is the Text already, and Clear raises neither. The last two rows hold an item whose text
    // another shares in another case: the one chosen stays chosen, where Avalonia would select the first match.
    [AvaloniaFact]
    public void Code_s_ListIndex_raises_Click_and_its_Text_raises_Change_only_when_they_change_something()
    {
        var code = ProbeForm.Replace("""
            Combo3.AddItem "apple": Combo3.AddItem "Banana": Combo3.AddItem "cherry"
            """, """
            Combo3.AddItem "apple": Combo3.AddItem "Banana": Combo3.AddItem "cherry"
                Debug.Print "ListIndex = 1": Combo1.ListIndex = 1
                Debug.Print "ListIndex = 1": Combo1.ListIndex = 1
                Debug.Print "Text = zz": Combo1.Text = "zz"
                Debug.Print "Text = zz": Combo1.Text = "zz"
                Debug.Print "ListIndex = 0": Combo1.ListIndex = 0
                Debug.Print "Clear": Combo1.Clear
                Combo1.AddItem "Banana": Combo1.AddItem "banana"
                Debug.Print "ListIndex = 1": Combo1.ListIndex = 1
                Debug.Print "ListIndex = 0": Combo1.ListIndex = 0
            """);
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, code.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var printed = new List<string>();
        Action<string> print = printed.Add;
        VBDebugConsole.Output += print;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out var window, null);
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        finally
        {
            VBDebugConsole.Output -= print;
        }

        printed.Should().Equal(
            "ListIndex = 1", "  Combo1 Click li=1 text=[Banana]",
            "ListIndex = 1",
            "Text = zz", "  Combo1 Change li=-1 text=[zz]",
            "Text = zz",
            "ListIndex = 0", "  Combo1 Click li=0 text=[apple]",
            "Clear",
            "ListIndex = 1", "  Combo1 Click li=1 text=[banana]",
            "ListIndex = 0", "  Combo1 Click li=0 text=[Banana]");
    }
}
