using System;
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
/// What a click, a key or a statement does to the control being left: its Validate, and the order of the events that follow.
/// Every expected line is vb6.exe's own log, SP6 with real input, native and p-code alike (the oracle's "Validate, and leaving a
/// control", #7947 and #7948). Each row starts with the focus in Text1.
/// </summary>
public sealed class LeavingAControlTests : IDisposable
{
    // The menu rows drive the in-window menu bar, which isn't the live one on macOS (as RuntimeMenuFocusTests has it, #7460).
    private readonly bool systemMenuBar = FormNativeMenu.UseSystemMenuBar;

    public LeavingAControlTests() => FormNativeMenu.UseSystemMenuBar = false;

    public void Dispose() => FormNativeMenu.UseSystemMenuBar = systemMenuBar;

    private static readonly string[] Focusable =
        ["Text1", "TextV", "TextN", "CmdV", "CmdN", "Check1", "Option1", "Option2", "List1", "Combo1", "HScroll1", "Picture1", "TextP", "TextF", "CmdDefault", "CmdCancel"];
    private static readonly string[] Pressable =
        ["TextV", "TextN", "CmdV", "CmdN", "Check1", "Option1", "List1", "Picture1", "Frame1", "Image1", "LabelP", "TextOff", "CmdOff", "LabelOff"];

    private static string Block(string type, string name, int left, int top, int tab, string more = "", string inside = "", int width = 1200, int height = 420) =>
        $"Begin VB.{type} {name}\nHeight = {height}\nLeft = {left}\nTop = {top}\nWidth = {width}\n"
        + (type is "Image" or "Shape" ? "" : $"TabIndex = {tab}\n") + $"{more}{inside}End\n";

    private const string Skips = "CausesValidation = 0\n";
    private const string Off = "Enabled = 0\n";

    // An option selected already raises no Click as the focus reaches it, so Option2 starts selected.
    private static readonly string Source =
        "VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 9000\nClientHeight = 6000\n"
        + Block("TextBox", "Text1", 120, 120, 0) + Block("TextBox", "TextV", 1440, 120, 1) + Block("TextBox", "TextN", 2760, 120, 2, Skips)
        + Block("CommandButton", "CmdV", 4080, 120, 3, "Caption = \"&v\"\n") + Block("CommandButton", "CmdN", 5400, 120, 4, Skips + "Caption = \"&n\"\n")
        + Block("CheckBox", "Check1", 4080, 720, 5, "Caption = \"&c\"\n")
        + Block("OptionButton", "Option1", 5400, 720, 6, "Caption = \"&o\"\n") + Block("OptionButton", "Option2", 6720, 720, 7, "Caption = \"&p\"\n")
        + Block("ListBox", "List1", 120, 1440, 8, height: 900) + Block("ComboBox", "Combo1", 1440, 1440, 9) + Block("HScrollBar", "HScroll1", 2760, 1440, 10)
        + Block("PictureBox", "Picture1", 4080, 1440, 11, height: 1200, width: 1800, inside: Block("TextBox", "TextP", 120, 600, 12, width: 900))
        + Block("Frame", "Frame1", 6240, 1440, 13, "Caption = \"f\"\n", Block("TextBox", "TextF", 120, 600, 14, width: 900), 1800, 1200)
        + Block("Image", "Image1", 120, 2880, 0, "BorderStyle = 1\n") + Block("Label", "LabelP", 1440, 2880, 15, "Caption = \"plain\"\n")
        + Block("TextBox", "TextOff", 2760, 2880, 16, Off) + Block("CommandButton", "CmdOff", 4080, 2880, 17, Off) + Block("Label", "LabelOff", 5400, 2880, 18, Off)
        + Block("CommandButton", "CmdDefault", 120, 3600, 19, "Default = -1\n") + Block("CommandButton", "CmdCancel", 1440, 3600, 20, "Cancel = -1\n")
        + "Begin VB.Menu mnuTop\nCaption = \"&Menu\"\nBegin VB.Menu mnuKey\nCaption = \"Key\"\nShortcut = {F5}\nEnd\nEnd\n"
        + "End\nAttribute VB_Name = \"Form1\"\n"
        + """
          Public Hold As Boolean
          Public Does As String
          Private Function Act() As String
              Act = " (active " & Me.ActiveControl.Name & ")"
          End Function
          Private Sub Deed()
              Dim d As String
              d = Does
              Does = ""
              If d = "" Then Exit Sub
              On Error Resume Next
              Select Case d
                  Case "box": MsgBox "no"
                  Case "stop": Stop
                  Case "focus": TextP.SetFocus
                  Case "disable TextV": TextV.Enabled = False
                  Case "disable CmdV": CmdV.Enabled = False
                  Case "hide CmdV": CmdV.Visible = False
                  Case "hide Text1": Text1.Visible = False
                  Case "disable Text1": Text1.Enabled = False
                  Case "unload": Unload Me
                  Case "error": On Error GoTo 0: Err.Raise 5
                  Case "end": End
              End Select
              Debug.Print d & " done, err " & Err.Number & Act()
              Err.Clear
          End Sub
          Private Sub Form_Load()
              List1.AddItem "a": List1.AddItem "b": Combo1.AddItem "a": Option2.Value = True
          End Sub
          Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)
              Debug.Print "Form QueryUnload"
          End Sub
          Private Sub Form_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
              Debug.Print "Form MouseDown"
          End Sub
          Private Sub Form_Click()
              Debug.Print "Form Click"
          End Sub
          Public Sub HoldOn()
              Hold = True
          End Sub
          Public Sub Validates()
              On Error Resume Next
              Me.ValidateControls
              Debug.Print "err " & Err.Number
          End Sub
          Public Sub Reads()
              Debug.Print Text1.CausesValidation & " " & CmdN.CausesValidation
              Text1.CausesValidation = False
              CmdN.CausesValidation = True
              Debug.Print Text1.CausesValidation & " " & CmdN.CausesValidation
          End Sub
          Public Sub CmdNAsks()
              CmdN.CausesValidation = True
          End Sub
          Public Sub UnloadMe()
              Unload Me
          End Sub

          """
        + string.Concat(Focusable.Select(n => $"""
          Private Sub {n}_GotFocus()
              Debug.Print "{n} GotFocus" & Act()
          End Sub
          Private Sub {n}_LostFocus()
              Debug.Print "{n} LostFocus" & Act()
          End Sub
          Private Sub {n}_Validate(Cancel As Boolean)
              Debug.Print "{n} Validate" & Act()
              Deed
              If Hold Then Cancel = True
          End Sub
          Public Sub Focus_{n}()
              {n}.SetFocus
          End Sub
          Public Sub Does_{n}()
          End Sub

          """))
        + string.Concat(Pressable.Select(n => $"""
          Private Sub {n}_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)
              Debug.Print "{n} MouseDown" & Act()
          End Sub
          Private Sub {n}_MouseUp(Button As Integer, Shift As Integer, X As Single, Y As Single)
              Debug.Print "{n} MouseUp"
          End Sub

          """))
        + string.Concat(Pressable.Concat(["Option2", "CmdDefault", "CmdCancel", "mnuKey"]).Distinct().Select(n =>
            $"Private Sub {n}_Click()\nDebug.Print \"{n} Click\"\nEnd Sub\n"))
        + string.Concat(new[] { "box", "stop", "focus", "disable TextV", "disable CmdV", "hide CmdV", "hide Text1", "disable Text1", "unload", "error", "end" }.Select(d =>
            $"Public Sub Do_{d.Replace(" ", "")}()\nDoes = \"{d}\"\nEnd Sub\n"));

    // action | allowed | cancelled. An empty cell is no event at all.
    private const string Leaving = """
        click TextV | Text1 Validate (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp; TextV Click | Text1 Validate (active Text1)
        click TextN | TextN MouseDown (active TextN); Text1 LostFocus (active TextN); TextN GotFocus (active TextN); TextN MouseUp; TextN Click | =
        click CmdV | Text1 Validate (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp | Text1 Validate (active Text1)
        click CmdN | CmdN MouseDown (active CmdN); Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN); CmdN Click; CmdN MouseUp | =
        click Check1 | Text1 Validate (active Text1); Check1 MouseDown (active Check1); Text1 LostFocus (active Check1); Check1 GotFocus (active Check1); Check1 Click; Check1 MouseUp | Text1 Validate (active Text1)
        click Option1 | Text1 Validate (active Text1); Option1 MouseDown (active Option1); Text1 LostFocus (active Option1); Option1 GotFocus (active Option1); Option1 Click; Option1 MouseUp | Text1 Validate (active Text1)
        click List1 | Text1 Validate (active Text1); List1 MouseDown (active List1); Text1 LostFocus (active List1); List1 GotFocus (active List1); List1 Click; List1 MouseUp | Text1 Validate (active Text1)
        click Combo1 | Text1 Validate (active Text1); Text1 LostFocus (active Combo1); Combo1 GotFocus (active Combo1) | Text1 Validate (active Text1)
        click HScroll1 | Text1 Validate (active Text1); Text1 LostFocus (active HScroll1); HScroll1 GotFocus (active HScroll1) | Text1 Validate (active Text1)
        click Picture1 | Text1 Validate (active Text1); Picture1 MouseDown (active Picture1); Text1 LostFocus (active Picture1); Picture1 GotFocus (active Picture1); Picture1 MouseUp; Picture1 Click | Text1 Validate (active Text1)
        click TextP | Text1 Validate (active Text1); Text1 LostFocus (active TextP); TextP GotFocus (active TextP) | Text1 Validate (active Text1)
        click TextF | Text1 Validate (active Text1); Text1 LostFocus (active TextF); TextF GotFocus (active TextF) | Text1 Validate (active Text1)
        click Frame1 | Text1 Validate (active Text1); Frame1 MouseDown (active Text1); Frame1 MouseUp; Frame1 Click | Text1 Validate (active Text1)
        click Image1 | Text1 Validate (active Text1); Image1 MouseDown (active Text1); Image1 MouseUp; Image1 Click | Text1 Validate (active Text1)
        click LabelP | Text1 Validate (active Text1); LabelP MouseDown (active Text1); LabelP MouseUp; LabelP Click | Text1 Validate (active Text1)
        right CmdV | Text1 Validate (active Text1); CmdV MouseDown (active Text1); CmdV MouseUp | Text1 Validate (active Text1)
        right Frame1 | Text1 Validate (active Text1); Frame1 MouseDown (active Text1); Frame1 MouseUp; Frame1 Click | Text1 Validate (active Text1)
        right LabelP | Text1 Validate (active Text1); LabelP MouseDown (active Text1); LabelP MouseUp; LabelP Click | Text1 Validate (active Text1)
        click TextOff | Form MouseDown; Form Click | =
        click CmdOff | Form MouseDown; Form Click | =
        click LabelOff | Form MouseDown; Form Click | =
        click form | Form MouseDown; Form Click | =
        tab | Text1 Validate (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1)
        alt V | Text1 Validate (active Text1); CmdV Click; Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV) | Text1 Validate (active Text1)
        alt N | CmdN Click; Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN) | =
        alt C | Text1 Validate (active Text1); Check1 Click; Text1 LostFocus (active Check1); Check1 GotFocus (active Check1) | Text1 Validate (active Text1)
        alt O | Text1 Validate (active Text1); Text1 LostFocus (active Option1); Option1 GotFocus (active Option1); Option1 Click | Text1 Validate (active Text1)
        Enter | CmdDefault Click | =
        Escape | CmdCancel Click | =
        F5 | mnuKey Click | =
        click mnuTop | | =
        alt M | | =
        call Focus_TextV | Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | =
        call Focus_CmdN | Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN) | =
        call Validates | Text1 Validate (active Text1); err 0 | Text1 Validate (active Text1); err 380
        call UnloadMe | Form QueryUnload | =
        """;

    public static TheoryData<string, bool, string, bool> LeavingRows()
    {
        var rows = new TheoryData<string, bool, string, bool>();
        foreach (var cells in Leaving.ReplaceLineEndings("\n").Split('\n').Select(line => line.Split('|').Select(cell => cell.Trim()).ToArray()))
        {
            foreach (var yields in new[] { false, true })
            {
                rows.Add(cells[0], false, cells[1], yields);
                rows.Add(cells[0], true, cells[2] == "=" ? cells[1] : cells[2], yields);
            }
        }
        return rows;
    }

    // Each row runs twice. Under the IDE's debugger a handler gives up the thread at its time slice, which is every statement here,
    // so the answer comes after the button or the key has been let go.
    [AvaloniaTheory]
    [MemberData(nameof(LeavingRows))]
    public void Leaving_a_control_asks_it_first(string action, bool cancels, string expected, bool yields)
    {
        using var run = new Form(cancels, yields ? Yielding() : null);
        run.Do(action).Should().Be(expected);
        run.Errors.Should().BeEmpty();
    }

    private static HexIDE.Runtime.Debugging.DebugController Yielding()
    {
        var debugger = new HexIDE.Runtime.Debugging.DebugController { TimeSliceMs = -1 };
        debugger.Reset();
        return debugger;
    }

    // The control asked is the last that took the focus with CausesValidation True, whichever has it now, and the focus goes back
    // to it. This is the least obvious of the rules.
    [AvaloniaTheory]
    [InlineData("click CmdN", "click TextV", false, "Text1 Validate (active CmdN); TextV MouseDown (active TextV); CmdN LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp; TextV Click")]
    [InlineData("click CmdN", "click TextV", true, "Text1 Validate (active CmdN); CmdN LostFocus (active Text1); Text1 GotFocus (active Text1)")]
    [InlineData("click CmdN", "call Validates", true, "Text1 Validate (active CmdN); err 380; CmdN LostFocus (active Text1); Text1 GotFocus (active Text1)")]
    [InlineData("click TextN", "tab", false, "Text1 Validate (active TextN); TextN LostFocus (active CmdV); CmdV GotFocus (active CmdV)")]
    [InlineData("click TextN", "tab", true, "Text1 Validate (active TextN); TextN LostFocus (active Text1); Text1 GotFocus (active Text1)")]
    [InlineData("click LabelP", "click TextV", false, "Text1 Validate (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp; TextV Click")]
    public void A_control_left_for_one_that_skips_validation_is_still_the_one_asked(string first, string then, bool cancels, string expected)
    {
        using var run = new Form(cancels);
        run.Do(first);
        run.Do(then).Should().Be(expected);
    }

    // Text1 itself is no move: nothing is asked, though the focus is elsewhere.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Going_back_to_the_control_that_would_be_asked_asks_nothing(bool cancels)
    {
        using var run = new Form(cancels);
        run.Do("click CmdN");
        run.Do("click Text1").Should().Be("CmdN LostFocus (active Text1); Text1 GotFocus (active Text1)");
    }

    [AvaloniaFact]
    public void Tab_asks_each_control_that_causes_validation()
    {
        using var run = new Form(false);
        var asked = Enumerable.Range(0, 13).Select(_ => run.Do("tab")).SelectMany(line => line.Split("; ")).Where(e => e.Contains(" Validate"));
        // TextN and CmdN skip it, and CmdV has no such event: its Sub of that name never runs.
        asked.Select(e => e.Split(' ')[0]).Should().Equal("Text1", "TextV", "Check1", "Option2", "List1", "Combo1", "HScroll1", "Picture1", "TextP", "TextF");
        run.Errors.Should().BeEmpty();
    }

    // What the handler does itself: the move still goes ahead, or the focus still comes back.
    [AvaloniaTheory]
    [InlineData("focus", "click CmdV", false, "Text1 Validate (active Text1); focus done, err 0 (active TextP); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); TextP GotFocus (active CmdV); TextP LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp")]
    [InlineData("focus", "click CmdV", true, "Text1 Validate (active Text1); focus done, err 0 (active TextP); Text1 LostFocus (active Text1); TextP GotFocus (active Text1); TextP LostFocus (active Text1); Text1 GotFocus (active Text1)")]
    [InlineData("focus", "tab", false, "Text1 Validate (active Text1); focus done, err 0 (active TextP); Text1 LostFocus (active TextV); TextP GotFocus (active TextV); TextP LostFocus (active TextV); TextV GotFocus (active TextV)")]
    [InlineData("focus", "tab", true, "Text1 Validate (active Text1); focus done, err 0 (active TextP); Text1 LostFocus (active Text1); TextP GotFocus (active Text1); TextP LostFocus (active Text1); Text1 GotFocus (active Text1)")]
    [InlineData("disableTextV", "tab", false, "Text1 Validate (active Text1); disable TextV done, err 0 (active Text1)")]
    [InlineData("unload", "click CmdV", false, "Text1 Validate (active Text1); unload done, err 365 (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp")]
    [InlineData("unload", "tab", true, "Text1 Validate (active Text1); unload done, err 365 (active Text1)")]
    [InlineData("unload", "call Validates", false, "Text1 Validate (active Text1); unload done, err 365 (active Text1); err 0")]
    public void A_Validate_that_acts_itself(string does, string action, bool cancels, string expected)
    {
        using var run = new Form(cancels);
        run.Do($"call Do_{does}");
        run.Do(action).Should().Be(expected);
        // And the next click is an ordinary one.
        run.Do("call HoldOff");
        run.Do("click LabelP").Should().EndWith("LabelP MouseUp; LabelP Click");
    }

    // The handler takes away what was clicked. VB6 gives a disabled button its MouseDown, Click and MouseUp without the focus, and a
    // hidden one all it would have had. Here neither has a Click and the hidden one doesn't get the focus, which the oracle page lists.
    // Whatever comes, nothing is left holding the pointer.
    [AvaloniaTheory]
    [InlineData("disable CmdV", false, "CmdV MouseDown (active Text1); CmdV MouseUp", false)]
    [InlineData("disable CmdV", false, "CmdV MouseDown (active Text1); CmdV MouseUp", true)]
    [InlineData("disable CmdV", true, "", false)]
    [InlineData("disable CmdV", true, "", true)]
    [InlineData("hide CmdV", false, "CmdV MouseDown (active Text1); CmdV MouseUp", false)]
    [InlineData("hide CmdV", false, "CmdV MouseDown (active Text1); CmdV MouseUp", true)]
    [InlineData("hide CmdV", true, "", false)]
    [InlineData("hide CmdV", true, "", true)]
    public void A_Validate_that_takes_the_target_away(string does, bool cancels, string rest, bool yields)
    {
        using var run = new Form(cancels, yields ? Yielding() : null);
        run.Do($"call Do_{does.Replace(" ", "")}");
        run.Do("click CmdV").Should().Be($"Text1 Validate (active Text1); {does} done, err 0 (active Text1)" + (rest == "" ? "" : "; " + rest));
        run.Do("call HoldOff");
        run.Do("click form").Should().Be("Form MouseDown; Form Click");
        run.Do("click LabelP").Should().EndWith("LabelP MouseDown (active Text1); LabelP MouseUp; LabelP Click");
        run.Do("click CmdN").Should().EndWith("CmdN Click; CmdN MouseUp");
        run.Do("click TextV").Should().EndWith("TextV GotFocus (active TextV); TextV MouseUp; TextV Click");
        run.Errors.Should().BeEmpty();
    }

    // The handler hides or disables its own control. What VB6 raises then, a second Validate inside the first, is #7978. Here it's that
    // the form goes on working: a click goes where it's made, and Tab starts from a control that can have the focus.
    [AvaloniaTheory]
    [InlineData("hide Text1", false, false)]
    [InlineData("hide Text1", false, true)]
    [InlineData("hide Text1", true, false)]
    [InlineData("hide Text1", true, true)]
    [InlineData("disable Text1", false, false)]
    [InlineData("disable Text1", false, true)]
    [InlineData("disable Text1", true, false)]
    [InlineData("disable Text1", true, true)]
    public void A_Validate_that_takes_its_own_control_away_leaves_a_form_that_works(string does, bool cancels, bool yields)
    {
        using var run = new Form(cancels, yields ? Yielding() : null);
        run.Do($"call Do_{does.Replace(" ", "")}");
        var log = run.Do("click CmdV");
        log.Should().Contain($"{does} done, err 0");
        if (cancels)
            log.Should().NotContain("CmdV");
        else
            log.Should().EndWith("CmdV Click; CmdV MouseUp");
        run.Do("call HoldOff");
        run.Do("click LabelP").Should().EndWith("LabelP MouseUp; LabelP Click");
        run.Do("tab").Should().NotContain("Text1 GotFocus");
        run.Do("click TextV");
        run.Do("click CmdN").Should().EndWith("CmdN Click; CmdN MouseUp");
        run.Do("click CmdV").Should().EndWith("CmdV Click; CmdV MouseUp");
        run.Errors.Should().BeEmpty();
    }

    // An array's Validate has the Index first, and a WithEvents variable hears the event after the control's own handler. Both are how
    // every other event of theirs comes; neither was logged for Validate itself.
    [AvaloniaTheory]
    [InlineData(false, "Text2 1 Validate; watched Validate; Command1 Click")]
    [InlineData(true, "Text2 1 Validate")]
    public void An_array_element_and_a_WithEvents_variable_are_asked(bool cancels, string expected)
    {
        using var run = OptionTabStopTests.Start($"""
            VERSION 5.00
            Begin VB.Form Form1
            ClientWidth = 6000
            ClientHeight = 3000
            {Block("TextBox", "Text1", 120, 120, 0)}{Block("TextBox", "Text2", 1440, 120, 1, "Index = 0\n")}{Block("TextBox", "Text2", 2760, 120, 2, "Index = 1\n")}{Block("CommandButton", "Command1", 120, 720, 3)}
            End
            Attribute VB_Name = "Form1"
            Private WithEvents Watched As TextBox
            Private Sub Text2_Validate(Index As Integer, Cancel As Boolean)
                Debug.Print "Text2 " & Index & " Validate"
                Cancel = {(cancels ? "True" : "False")}
            End Sub
            Private Sub Text1_Validate(Cancel As Boolean)
                Debug.Print "Text1 Validate"
            End Sub
            Private Sub Watched_Validate(Cancel As Boolean)
                Debug.Print "watched Validate"
            End Sub
            Private Sub Command1_Click()
                Debug.Print "Command1 Click"
            End Sub
            Public Sub Focus_Array()
                Text2(1).SetFocus
            End Sub
            Public Sub Watch()
                Set Watched = Text1
                Text1.SetFocus
            End Sub
            """);
        run.Window.UpdateLayout();
        run.Call("Focus_Array");
        Click(run, "Command1");
        // An array element can't be watched (459), so the variable has its own turn on Text1.
        run.Call("Watch");
        if (!cancels)
        {
            run.Printed.RemoveAll(line => line == "Command1 Click");
            Click(run, "Command1");
        }
        string.Join("; ", run.Printed).Should().Be(expected.Replace("; watched", "; Text1 Validate; watched"));
        run.Errors.Should().BeEmpty();
    }

    // The control inside is asked first, then the UserControl on the form. A cancel inside stops a move out to the form too.
    [AvaloniaTheory]
    [InlineData("TextB", false, "TextA Validate; TextB GotFocus")]
    [InlineData("TextB", true, "TextA Validate")]
    [InlineData("Command1", false, "TextA Validate; uc1 Validate; Command1 Click")]
    [InlineData("Command1", true, "TextA Validate")]
    public void Leaving_a_control_inside_a_UserControl(string target, bool cancels, string expected)
    {
        var inside = Block("TextBox", "TextA", 0, 0, 0, width: 500, height: 300) + Block("TextBox", "TextB", 600, 0, 1, width: 500, height: 300);
        using var run = new UserControlKeyTests.Run(inside, """
            Private Sub uc1_Validate(Cancel As Boolean)
                Debug.Print "uc1 Validate"
            End Sub
            Private Sub Command1_Click()
                Debug.Print "Command1 Click"
            End Sub
            """, $"""
            Private Sub TextA_Validate(Cancel As Boolean)
                Debug.Print "TextA Validate"
                Cancel = {(cancels ? "True" : "False")}
            End Sub
            Private Sub TextB_GotFocus()
                Debug.Print "TextB GotFocus"
            End Sub
            """);
        run.Window.UpdateLayout();
        Press(run.Window, run.Named("TextA"));
        run.Lib.Printed.Clear();
        Press(run.Window, run.Named(target));
        string.Join("; ", run.Lib.Printed.Select(v => v.Value)).Should().Be(expected);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
    }

    private static void Click(OptionTabStopTests.Run run, string name) =>
        Press(run.Window, run.Window.GetVisualDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == name));

    private static void Press(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(8, 8), window)!.Value;
        window.MouseMove(new Point(1, 1));
        window.MouseDown(point, MouseButton.Left);
        OptionTabStopTests.Pump();
        window.MouseUp(point, MouseButton.Left);
        OptionTabStopTests.Pump();
    }

    // A menu never has the focus, so choosing from it asks nothing of the control being worked in. Measured with the item's letter, and with
    // its shortcut in the table above. A click on the item is taken to be the same.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_menu_item_clicked_by_mouse_never_asks(bool cancels)
    {
        using var run = new Form(cancels);
        ChooseFromTheMenu(run);
        run.Printed.Should().Equal("mnuKey Click");
        // Nor has it changed who is asked next.
        run.Do("click TextV").Should().StartWith("Text1 Validate (active Text1)").And.NotContain("Validate (active TextV)");
        run.Errors.Should().BeEmpty();
    }

    // CmdN had CausesValidation False as it took the focus, so Text1 is still the one asked. A menu gives CmdN the focus back as it
    // closes, which in VB6 is no move at all.
    [AvaloniaFact]
    public void A_menu_that_closes_doesnt_change_who_is_asked()
    {
        using var run = new Form(true);
        run.Do("click CmdN");
        run.Do("call CmdNAsks");
        ChooseFromTheMenu(run);
        run.Do("click Check1").Should().Be("Text1 Validate (active CmdN); CmdN LostFocus (active Text1); Text1 GotFocus (active Text1)");
        run.Errors.Should().BeEmpty();
    }

    private static void ChooseFromTheMenu(Form run)
    {
        run.Do("click mnuTop").Should().BeEmpty();
        Press(((MenuItem)run.Named("mnuTop")).Items.OfType<MenuItem>().Single());
    }

    private static void Press(Control item)
    {
        var popup = TopLevel.GetTopLevel(item)!;
        var point = item.TranslatePoint(new Point(8, 4), popup)!.Value;
        popup.MouseDown(point, MouseButton.Left);
        OptionTabStopTests.Pump();
        popup.MouseUp(point, MouseButton.Left);
        OptionTabStopTests.Pump();
    }

    // Alt and a button's letter: the button has the focus in its Click, and a SetFocus there takes it on. Then the focus events come.
    [AvaloniaTheory]
    [InlineData(PhysicalKey.V, "", "CmdV Click, active CmdV; Text1 LostFocus; CmdV GotFocus")]
    [InlineData(PhysicalKey.V, "Text1", "CmdV Click, active CmdV; now Text1; Text1 LostFocus; CmdV GotFocus; CmdV LostFocus; Text1 GotFocus")]
    [InlineData(PhysicalKey.V, "TextV", "CmdV Click, active CmdV; now TextV; Text1 LostFocus; CmdV GotFocus; CmdV LostFocus; TextV GotFocus")]
    [InlineData(PhysicalKey.K, "", "Check1 Click, active Check1; Text1 LostFocus; Check1 GotFocus")]
    [InlineData(PhysicalKey.K, "Text1", "Check1 Click, active Check1; now Text1; Text1 LostFocus; Check1 GotFocus; Check1 LostFocus; Text1 GotFocus")]
    [InlineData(PhysicalKey.K, "TextV", "Check1 Click, active Check1; now TextV; Text1 LostFocus; Check1 GotFocus; Check1 LostFocus; TextV GotFocus")]
    [InlineData(PhysicalKey.P, "", "Text1 LostFocus; Option1 GotFocus; Option1 Click, active Option1")]
    [InlineData(PhysicalKey.P, "Text1", "Text1 LostFocus; Option1 GotFocus; Option1 Click, active Option1; now Text1; Option1 LostFocus; Text1 GotFocus")]
    [InlineData(PhysicalKey.P, "TextV", "Text1 LostFocus; Option1 GotFocus; Option1 Click, active Option1; now TextV; Option1 LostFocus; TextV GotFocus")]
    public void An_access_key_whose_Click_moves_the_focus_on(PhysicalKey letter, string to, string expected)
    {
        foreach (var yields in new[] { false, true })
        {
            using var run = OptionTabStopTests.Start("VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 6000\nClientHeight = 3000\n"
                + Block("TextBox", "Text1", 120, 120, 0) + Block("TextBox", "TextV", 1440, 120, 1) + Block("CommandButton", "CmdV", 120, 720, 2, "Caption = \"&Vee\"\n")
                + Block("CheckBox", "Check1", 1440, 720, 3, "Caption = \"&Kay\"\n") + Block("OptionButton", "Option1", 2760, 720, 4, "Caption = \"O&pt\"\n")
                + "End\nAttribute VB_Name = \"Form1\"\n"
                + string.Concat(new[] { "Text1", "TextV", "CmdV", "Check1", "Option1" }.Select(n =>
                    $"Private Sub {n}_GotFocus()\nDebug.Print \"{n} GotFocus\"\nEnd Sub\nPrivate Sub {n}_LostFocus()\nDebug.Print \"{n} LostFocus\"\nEnd Sub\n"))
                + string.Concat(new[] { "CmdV", "Check1", "Option1" }.Select(n => $"Private Sub {n}_Click()\nDebug.Print \"{n} Click, active \" & ActiveControl.Name\n"
                    + (to == "" ? "" : $"{to}.SetFocus\nDebug.Print \"now \" & ActiveControl.Name\n") + "End Sub\n")), yields ? Yielding() : null);
            run.Printed.Clear();
            run.Window.KeyPressQwerty(letter, RawInputModifiers.Alt);
            OptionTabStopTests.Pump();
            string.Join("; ", run.Printed).Should().Be(expected);
            run.Errors.Should().BeEmpty();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_loaded_element_has_the_CausesValidation_its_first_has_now(bool saved)
    {
        using var run = OptionTabStopTests.Start($"""
            VERSION 5.00
            Begin VB.Form Form1
            ClientWidth = 6000
            ClientHeight = 3000
            {Block("CommandButton", "Cmd", 120, 120, 0, "Index = 0\n" + (saved ? "" : Skips))}
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                Load Cmd(1)
                Cmd(0).CausesValidation = Not Cmd(0).CausesValidation
                Load Cmd(2)
                Debug.Print Cmd(1).CausesValidation & " " & Cmd(2).CausesValidation
            End Sub
            """);
        run.Printed.Should().Equal($"{saved} {!saved}");
        run.Errors.Should().BeEmpty();
    }

    // The open list is over the form, not in it. Its handler has sent the focus back to Text1, so a press on an item is a move from there.
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(2)]
    public void An_item_of_a_combos_open_list_asks_first(int style)
    {
        using var run = OptionTabStopTests.Start($"""
            VERSION 5.00
            Begin VB.Form Form1
            ClientWidth = 6000
            ClientHeight = 3000
            {Block("TextBox", "Text1", 120, 120, 0)}{Block("ComboBox", "Combo1", 1440, 120, 1, $"Style = {style}\n")}
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                Combo1.AddItem "a": Combo1.AddItem "b"
            End Sub
            Private Sub Text1_Validate(Cancel As Boolean)
                Debug.Print "Validate"
                Cancel = True
            End Sub
            Private Sub Combo1_DropDown()
                Text1.SetFocus
            End Sub
            Private Sub Combo1_Click()
                Debug.Print "Click"
            End Sub
            Public Sub Shows()
                Combo1.SetFocus
            End Sub
            """);
        run.Window.UpdateLayout();
        run.Call("Shows");
        var combo = run.Window.GetVisualDescendants().OfType<VBComboBox>().Single();
        combo.IsDropDownOpen = true;
        OptionTabStopTests.Pump();
        run.Printed.Clear();
        Press(combo.ContainerFromIndex(1)!);
        run.Printed.Should().Equal("Validate");
        combo.SelectedIndex.Should().Be(-1);
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void CausesValidation_reads_as_saved_and_can_be_set()
    {
        using var run = new Form(true);
        run.Do("call Reads").Should().Be("True False; False True");
        // It's judged as the control takes the focus, so Text1 is still asked.
        run.Do("click CmdN").Should().Be("Text1 Validate (active Text1)");
        run.Errors.Should().BeEmpty();
    }

    internal sealed class Form : IDisposable
    {
        private readonly OptionTabStopTests.Run run;

        internal Form(bool cancels, HexIDE.Runtime.Debugging.IDebugGate? debugger = null)
        {
            run = OptionTabStopTests.Start(Source.Replace("Public Sub HoldOn()", "Public Sub HoldOff()\nHold = False\nEnd Sub\nPublic Sub HoldOn()"), debugger);
            run.Window.UpdateLayout();
            if (cancels)
                run.Call("HoldOn");
            run.Printed.Clear();
        }

        internal List<Exception> Errors => run.Errors;
        internal Window Window => run.Window;
        internal List<string> Printed => run.Printed;

        internal Control Named(string name) => run.Window.GetVisualDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == name);

        // Near its corner: clear of what a Frame or a PictureBox holds, and on a scroll bar's arrow or a list's first row.
        internal Point At(string name) => name == "form"
            ? Named("Text1").TranslatePoint(new Point(552, 372), run.Window)!.Value
            : Named(name).TranslatePoint(new Point(6, name == "Frame1" ? 20 : 8), run.Window)!.Value;

        /// <summary>Does one thing as a person or the program would, and gives the events it logged.</summary>
        internal string Do(string action)
        {
            run.Printed.Clear();
            var (verb, what) = action.Split(' ') is [var v, var w] ? (v, w) : (action, "");
            switch (verb)
            {
                case "click" or "right":
                    var button = verb == "click" ? MouseButton.Left : MouseButton.Right;
                    run.Window.MouseMove(new Point(1, 1));
                    run.Window.MouseDown(At(what), button);
                    OptionTabStopTests.Pump();
                    run.Window.MouseUp(At(what), button);
                    break;
                case "tab":
                    run.Tab();
                    break;
                case "alt":
                    run.Window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
                    run.Window.KeyPressQwerty(Enum.Parse<PhysicalKey>(what), RawInputModifiers.Alt);
                    run.Window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
                    break;
                case "call":
                    run.Call(what);
                    break;
                default:
                    run.Press(Enum.Parse<PhysicalKey>(verb));
                    break;
            }
            OptionTabStopTests.Pump();
            return string.Join("; ", run.Printed);
        }

        public void Dispose() => run.Dispose();
    }
}
