using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// What Change sees while somebody types, and that what it does to the text and the selection stays (#9038). Every expectation is what vb6.exe's program
/// logged for the same keys in a real window: the oracle's "What Change sees while somebody types".
/// </summary>
public class ChangeWhileTypingTests
{
    // As typing-ahead programs do it: in Change (mode 1), in KeyUp (2) and in KeyPress (3). Mode 4 puts a text in from Change.
    private const string TypeAhead = """
        Private mode As Integer, said As String, busy As Boolean
        Private Function Q() As String
        Q = "[" & Box1.Text & "] " & Box1.SelStart & "+" & Box1.SelLength
        End Function
        Private Sub Full()
        Dim t As String, l As Integer
        If busy Then Exit Sub
        t = Box1.Text: l = Len(t)
        If l = 0 Then Exit Sub
        If Left$("second", l) = t Then
        busy = True
        Box1.Text = "second": Box1.SelStart = l: Box1.SelLength = 6 - l
        busy = False
        said = said & " full " & Q
        End If
        End Sub
        Private Sub Box1_Change()
        said = said & " <chg " & Q & ">"
        If mode = 1 Then Full
        If mode = 4 And Not busy Then busy = True: Box1.SelStart = 0: Box1.SelText = "z": busy = False: said = said & " put " & Q
        End Sub
        Private Sub Box1_KeyPress(KeyAscii As Integer)
        said = said & " kp" & KeyAscii & " " & Q
        If mode = 3 And KeyAscii >= 32 Then
        Dim t As String, l As Integer
        t = Left$(Box1.Text, Box1.SelStart) & Chr$(KeyAscii): l = Len(t)
        If Left$("second", l) = t Then KeyAscii = 0: Box1.Text = "second": Box1.SelStart = l: Box1.SelLength = 6 - l: said = said & " set " & Q
        End If
        End Sub
        Private Sub Box1_KeyUp(KeyCode As Integer, Shift As Integer)
        If mode = 2 And KeyCode >= 65 Then Full
        End Sub
        Private Sub Text2_Change()
        If Text2.Text = "" Then Exit Sub
        If Left$(Text2.Text, 1) = "m" Then mode = CInt(Mid$(Text2.Text, 2)): busy = True: Box1.Text = "": busy = False: said = ""
        Debug.Print Q & " :" & said
        said = ""
        End Sub
        Private Sub Form_Load()
        Me.Show
        Box1.SetFocus
        End Sub

        """;

    // m0 to m4 chooses the mode and empties the box, tx types x, k and s are a key by its number, s with Shift.
    private static readonly (string Step, string Vb6)[] Typed =
    [
        ("m0", "[] 0+0 :"),
        ("ts", "[s] 1+0 : kp115 [] 0+0 <chg [s] 1+0>"),
        ("te", "[se] 2+0 : kp101 [s] 1+0 <chg [se] 2+0>"),
        ("k37", "[se] 1+0 :"),
        ("tx", "[sxe] 2+0 : kp120 [se] 1+0 <chg [sxe] 2+0>"),
        ("k8", "[se] 1+0 : kp8 [sxe] 2+0 <chg [se] 1+0>"),
        ("s39", "[se] 1+1 :"),
        ("tq", "[sq] 2+0 : kp113 [se] 1+1 <chg [sq] 2+0>"),
        ("s37", "[sq] 1+1 :"),
        ("k46", "[s] 1+0 : <chg [s] 1+0>"),
        ("k36", "[s] 0+0 :"),
        ("ta", "[as] 1+0 : kp97 [s] 0+0 <chg [as] 1+0>"),
        ("m1", "[] 0+0 :"),
        ("ts", "[second] 1+5 : kp115 [] 0+0 <chg [s] 1+0> <chg [second] 0+0> full [second] 1+5"),
        ("te", "[second] 2+4 : kp101 [second] 1+5 <chg [se] 2+0> <chg [second] 0+0> full [second] 2+4"),
        ("tc", "[second] 3+3 : kp99 [second] 2+4 <chg [sec] 3+0> <chg [second] 0+0> full [second] 3+3"),
        ("k8", "[second] 3+3 : kp8 [second] 3+3 <chg [sec] 3+0> <chg [second] 0+0> full [second] 3+3"),
        ("tx", "[secx] 4+0 : kp120 [second] 3+3 <chg [secx] 4+0>"),
        ("m2", "[] 0+0 :"),
        ("ts", "[second] 1+5 : kp115 [] 0+0 <chg [s] 1+0> <chg [second] 0+0> full [second] 1+5"),
        ("te", "[second] 2+4 : kp101 [second] 1+5 <chg [se] 2+0> <chg [second] 0+0> full [second] 2+4"),
        ("tc", "[second] 3+3 : kp99 [second] 2+4 <chg [sec] 3+0> <chg [second] 0+0> full [second] 3+3"),
        ("k35", "[second] 6+0 :"),
        ("tz", "[secondz] 7+0 : kp122 [second] 6+0 <chg [secondz] 7+0>"),
        ("m3", "[] 0+0 :"),
        ("ts", "[second] 1+5 : kp115 [] 0+0 <chg [second] 0+0> set [second] 1+5"),
        ("te", "[second] 2+4 : kp101 [second] 1+5 set [second] 2+4"),
        ("m4", "[] 0+0 :"),
        ("ta", "[za] 1+0 : kp97 [] 0+0 <chg [a] 1+0> <chg [za] 1+0> put [za] 1+0"),
        ("tb", "[zzba] 1+0 : kp98 [za] 1+0 <chg [zba] 2+0> <chg [zzba] 1+0> put [zzba] 1+0"),
    ];

    [AvaloniaTheory]
    [InlineData("ComboBox", 0, false)]
    [InlineData("ComboBox", 0, true)]
    [InlineData("ComboBox", 1, false)]
    [InlineData("ComboBox", 1, true)]
    [InlineData("TextBox", 0, false)]
    [InlineData("TextBox", 0, true)]
    public void Typing_ahead_in_it(string control, int style, bool sliced)
    {
        var printed = ComboBoxSelectionTests.Run(ComboBoxSelectionTests.Form(control, style, "", TypeAhead), (window, _) => Press(window, Typed.Select(t => t.Step)), sliced);

        printed.Should().HaveCount(Typed.Length);
        // A combo box raises no KeyPress for Backspace yet, and a Simple Combo no key event at all (#9045).
        string Compared(string line) => (control == "TextBox" ? line : KeyPress.Replace(line, "")).TrimEnd();
        var mode = '0';
        var steps = Enumerable.Range(0, Typed.Length).Where(i =>
        {
            if (Typed[i].Step[0] == 'm')
                mode = Typed[i].Step[1];
            return style == 0 || mode is not ('2' or '3');
        }).ToList();
        string.Join("\n", steps.Select(i => $"{i} {Typed[i].Step}: {Compared(printed[i])}")).Should()
            .Be(string.Join("\n", steps.Select(i => $"{i} {Typed[i].Step}: {Compared(Typed[i].Vb6)}")));
    }

    private static readonly Regex KeyPress = new(@" kp[0-9]+ [[][a-z]*[]] [0-9][+][0-9]");

    private static void Press(VBFormRuntime window, IEnumerable<string> steps, bool asking = true)
    {
        var asked = !asking ? null : window.GetVisualDescendants().OfType<BuiltinControls.VBTextBox>().Last();
        foreach (var step in steps)
        {
            switch (step[0])
            {
                case 't':
                    var key = char.IsDigit(step[1]) ? Key.D0 + (step[1] - '0') : Enum.Parse<Key>(step[1..].ToUpperInvariant());
                    window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, step[1..]);
                    window.KeyTextInput(step[1..]);
                    window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, step[1..]);
                    break;
                case 'c':
                    var letter = Key.A + (int.Parse(step[1..]) - 'A');
                    window.KeyPress(letter, RawInputModifiers.Control, PhysicalKey.None, null);
                    window.KeyRelease(letter, RawInputModifiers.Control, PhysicalKey.None, null);
                    break;
                case 'k' or 's':
                    var named = int.Parse(step[1..]) switch { 8 => Key.Back, 13 => Key.Enter, 113 => Key.F2, 35 => Key.End, 36 => Key.Home, 37 => Key.Left, 38 => Key.Up, 39 => Key.Right, _ => Key.Delete };
                    var shift = step[0] == 's' ? RawInputModifiers.Shift : RawInputModifiers.None;
                    window.KeyPress(named, shift, PhysicalKey.None, null);
                    window.KeyRelease(named, shift, PhysicalKey.None, null);
                    break;
            }
            Dispatcher.UIThread.RunJobs();
            if (asked is null)
                continue;
            asked.Text = step[0] == 'm' ? step : "?";
            Dispatcher.UIThread.RunJobs();
            asked.Text = "";
            Dispatcher.UIThread.RunJobs();
        }
    }

    // Eight programs that change or read what's typed in Change, and VB6's text, selection and events after each key.
    [AvaloniaTheory]
    [InlineData("dash", "Private Sub Box1_Change()\nsaid = said & \"<\" & Box1.Text & \" \" & Box1.SelStart & \"+\" & Box1.SelLength & \">\"\nIf Len(Box1.Text) = 3 Then Box1.Text = Box1.Text & \"-\": Box1.SelStart = 4\nEnd Sub", "t1 t2 t3 t4 t5",
        "[1] 1+0 :<1 1+0> | [12] 2+0 :<12 2+0> | [123-] 4+0 :<123 3+0><123- 0+0> | [123-4] 5+0 :<123-4 5+0> | [123-45] 6+0 :<123-45 6+0>")]
    [InlineData("upper", "Private Sub Box1_Change()\nsaid = said & \"<\" & Box1.Text & \" \" & Box1.SelStart & \"+\" & Box1.SelLength & \">\"\nDim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p\nEnd Sub", "ta tb k37 tc k8 td",
        "[A] 1+0 :<a 1+0><A 0+0> | [AB] 2+0 :<Ab 2+0><AB 0+0> | [AB] 1+0 : | [ACB] 2+0 :<AcB 2+0><ACB 0+0> | [AB] 1+0 :<AB 1+0> | [ADB] 2+0 :<AdB 2+0><ADB 0+0>")]
    [InlineData("digits", "Private old As String\nPrivate Sub Box1_Change()\nsaid = said & \"<\" & Box1.Text & \" \" & Box1.SelStart & \"+\" & Box1.SelLength & \">\"\nIf Box1.Text <> \"\" And Not IsNumeric(Box1.Text) Then Box1.Text = old: Box1.SelStart = Len(old) Else old = Box1.Text\nEnd Sub", "t1 tx t2 k37 ty t3",
        "[1] 1+0 :<1 1+0> | [1] 1+0 :<1x 2+0><1 0+0> | [12] 2+0 :<12 2+0> | [12] 1+0 : | [12] 2+0 :<1y2 2+0><12 0+0> | [123] 3+0 :<123 3+0>")]
    [InlineData("money", "Private busy As Boolean\nPrivate Sub Box1_Change()\nsaid = said & \"<\" & Box1.Text & \" \" & Box1.SelStart & \"+\" & Box1.SelLength & \">\"\nIf busy Then Exit Sub\nbusy = True: Box1.Text = Format$(Val(Replace(Box1.Text, \",\", \"\")), \"#,##0\"): Box1.SelStart = Len(Box1.Text): busy = False\nEnd Sub", "t1 t2 t3 t4 t5 t6 t7 k8 k8",
        "[1] 1+0 :<1 1+0> | [12] 2+0 :<12 2+0> | [123] 3+0 :<123 3+0> | [1,234] 5+0 :<1234 4+0><1,234 0+0> | [12,345] 6+0 :<1,2345 6+0><12,345 0+0> | [123,456] 7+0 :<12,3456 7+0><123,456 0+0> | [1,234,567] 9+0 :<123,4567 8+0><1,234,567 0+0> | [123,456] 7+0 :<1,234,56 8+0><123,456 0+0> | [12,345] 6+0 :<123,45 6+0><12,345 0+0>")]
    [InlineData("limit", "Private Sub Box1_Change()\nsaid = said & \"<\" & Box1.Text & \" \" & Box1.SelStart & \"+\" & Box1.SelLength & \">\"\nIf Len(Box1.Text) > 3 Then Box1.Text = Left$(Box1.Text, 3): Box1.SelStart = 3\nEnd Sub", "ta tb tc td te",
        "[a] 1+0 :<a 1+0> | [ab] 2+0 :<ab 2+0> | [abc] 3+0 :<abc 3+0> | [abc] 3+0 :<abcd 4+0><abc 0+0> | [abc] 3+0 :<abce 4+0><abc 0+0>")]
    [InlineData("next", "Private hops As Integer\nPrivate Sub Box1_Change()\nsaid = said & \"<\" & Box1.Text & \" \" & Box1.SelStart & \"+\" & Box1.SelLength & \">\"\nIf Box1.SelStart = 3 Then hops = hops + 1\nEnd Sub", "ta tb tc td k8 k8",
        "[a] 1+0 :<a 1+0> hops 0 | [ab] 2+0 :<ab 2+0> hops 0 | [abc] 3+0 :<abc 3+0> hops 1 | [abcd] 4+0 :<abcd 4+0> hops 1 | [abc] 3+0 :<abc 3+0> hops 2 | [ab] 2+0 :<ab 2+0> hops 2")]
    [InlineData("nospace", "Private busy As Boolean\nPrivate Sub Box1_Change()\nsaid = said & \"<\" & Box1.Text & \" \" & Box1.SelStart & \"+\" & Box1.SelLength & \">\"\nIf busy Then Exit Sub\nbusy = True: Box1.SelStart = InStr(Box1.Text & \"y\", \"y\") - 1: Box1.SelLength = 1: If Box1.SelText = \"y\" Then Box1.SelText = \"zz\"\nbusy = False\nEnd Sub", "ta ty tb",
        "[a] 1+0 :<a 1+0> | [azz] 3+0 :<ay 2+0><azz 3+0> | [azzb] 4+0 :<azzb 4+0>")]
    [InlineData("count", "Private hops As Integer\nPrivate Sub Box1_Change()\nsaid = said & \"<\" & Box1.Text & \" \" & Box1.SelStart & \"+\" & Box1.SelLength & \">\"\nhops = hops + 1: Label1.Caption = hops\nEnd Sub", "ta tb k8 k46 tc k36 k46",
        "[a] 1+0 :<a 1+0> hops 1 | [ab] 2+0 :<ab 2+0> hops 2 | [a] 1+0 :<a 1+0> hops 3 | [a] 1+0 : hops 3 | [ac] 2+0 :<ac 2+0> hops 4 | [ac] 0+0 : hops 4 | [c] 0+0 :<c 0+0> hops 5")]
    public void Formatting_while_typing(string name, string handler, string keys, string vb6)
    {
        var hops = handler.Contains("hops") ? " & \" hops \" & hops" : "";
        var code = "Private said As String\n" + handler + $"""

            Private Sub Text2_Change()
            If Text2.Text = "" Then Exit Sub
            Debug.Print "[" & Box1.Text & "] " & Box1.SelStart & "+" & Box1.SelLength & " :" & said{hops}
            said = ""
            End Sub
            Private Sub Form_Load()
            Me.Show
            Box1.SetFocus
            End Sub

            """;
        var label = "Begin VB.Label Label1\nHeight = 300\nLeft = 100\nTop = 3000\nWidth = 900\nEnd\n";
        foreach (var (control, style, sliced) in new[]
                 {
                     ("TextBox", 0, false), ("TextBox", 0, true), ("ComboBox", 0, false), ("ComboBox", 0, true), ("ComboBox", 1, false), ("ComboBox", 1, true),
                 })
        {
            var form = ComboBoxSelectionTests.Form(control, style, "", code).Replace("Begin VB.TextBox Text2", label + "Begin VB.TextBox Text2");
            var printed = ComboBoxSelectionTests.Run(form, (window, _) => Press(window, keys.Split(' ')), sliced);

            string.Join(" | ", printed.Select(line => line.TrimEnd())).Should().Be(vb6, "{0} in a {1} of Style {2}, sliced {3}", name, control, style, sliced);
        }
    }

    // Every Change and KeyPress in order, with the text and the selection they saw, and what was there at the end. "/" stands for a line break. KeyPress
    // isn't compared for Ctrl+V and Ctrl+X, which HexIDE raises none for, nor for a combo box (#9045).
    [AvaloniaTheory]
    [InlineData("TextBox MultiLine", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "", 0, "ta tb tc td te tf tg th ti tj tk tl tm tn to tp tq tr ts tt",
        "kp97 [] 0+0 | chg [a] 1+0 | chg [A] 0+0 | kp98 [A] 1+0 | chg [Ab] 2+0 | chg [AB] 0+0 | kp99 [AB] 2+0 | chg [ABc] 3+0 | chg [ABC] 0+0 | kp100 [ABC] 3+0 | chg [ABCd] 4+0 | chg [ABCD] 0+0 | kp101 [ABCD] 4+0 | chg [ABCDe] 5+0 | chg [ABCDE] 0+0 | kp102 [ABCDE] 5+0 | chg [ABCDEf] 6+0 | chg [ABCDEF] 0+0 | kp103 [ABCDEF] 6+0 | chg [ABCDEFg] 7+0 | chg [ABCDEFG] 0+0 | kp104 [ABCDEFG] 7+0 | chg [ABCDEFGh] 8+0 | chg [ABCDEFGH] 0+0 | kp105 [ABCDEFGH] 8+0 | chg [ABCDEFGHi] 9+0 | chg [ABCDEFGHI] 0+0 | kp106 [ABCDEFGHI] 9+0 | chg [ABCDEFGHIj] 10+0 | chg [ABCDEFGHIJ] 0+0 | kp107 [ABCDEFGHIJ] 10+0 | chg [ABCDEFGHIJk] 11+0 | chg [ABCDEFGHIJK] 0+0 | kp108 [ABCDEFGHIJK] 11+0 | chg [ABCDEFGHIJKl] 12+0 | chg [ABCDEFGHIJKL] 0+0 | kp109 [ABCDEFGHIJKL] 12+0 | chg [ABCDEFGHIJKLm] 13+0 | chg [ABCDEFGHIJKLM] 0+0 | kp110 [ABCDEFGHIJKLM] 13+0 | chg [ABCDEFGHIJKLMn] 14+0 | chg [ABCDEFGHIJKLMN] 0+0 | kp111 [ABCDEFGHIJKLMN] 14+0 | chg [ABCDEFGHIJKLMNo] 15+0 | chg [ABCDEFGHIJKLMNO] 0+0 | kp112 [ABCDEFGHIJKLMNO] 15+0 | chg [ABCDEFGHIJKLMNOp] 16+0 | chg [ABCDEFGHIJKLMNOP] 0+0 | kp113 [ABCDEFGHIJKLMNOP] 16+0 | chg [ABCDEFGHIJKLMNOPq] 17+0 | chg [ABCDEFGHIJKLMNOPQ] 0+0 | kp114 [ABCDEFGHIJKLMNOPQ] 17+0 | chg [ABCDEFGHIJKLMNOPQr] 18+0 | chg [ABCDEFGHIJKLMNOPQR] 0+0 | kp115 [ABCDEFGHIJKLMNOPQR] 18+0 | chg [ABCDEFGHIJKLMNOPQRs] 19+0 | chg [ABCDEFGHIJKLMNOPQRS] 0+0 | kp116 [ABCDEFGHIJKLMNOPQRS] 19+0 | chg [ABCDEFGHIJKLMNOPQRSt] 20+0 | chg [ABCDEFGHIJKLMNOPQRST] 0+0 | end [ABCDEFGHIJKLMNOPQRST] 20+0 2[]")]
    [InlineData("ComboBox Simple", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "", 0, "ta tb tc td te tf tg th ti tj tk tl tm tn to tp tq tr ts tt",
        "chg [a] 1+0 | chg [A] 0+0 | chg [Ab] 2+0 | chg [AB] 0+0 | chg [ABc] 3+0 | chg [ABC] 0+0 | chg [ABCd] 4+0 | chg [ABCD] 0+0 | chg [ABCDe] 5+0 | chg [ABCDE] 0+0 | chg [ABCDEf] 6+0 | chg [ABCDEF] 0+0 | chg [ABCDEFg] 7+0 | chg [ABCDEFG] 0+0 | chg [ABCDEFGh] 8+0 | chg [ABCDEFGH] 0+0 | chg [ABCDEFGHi] 9+0 | chg [ABCDEFGHI] 0+0 | chg [ABCDEFGHIj] 10+0 | chg [ABCDEFGHIJ] 0+0 | chg [ABCDEFGHIJk] 11+0 | chg [ABCDEFGHIJK] 0+0 | chg [ABCDEFGHIJKl] 12+0 | chg [ABCDEFGHIJKL] 0+0 | chg [ABCDEFGHIJKLm] 13+0 | chg [ABCDEFGHIJKLM] 0+0 | chg [ABCDEFGHIJKLMn] 14+0 | chg [ABCDEFGHIJKLMN] 0+0 | chg [ABCDEFGHIJKLMNo] 15+0 | chg [ABCDEFGHIJKLMNO] 0+0 | chg [ABCDEFGHIJKLMNOp] 16+0 | chg [ABCDEFGHIJKLMNOP] 0+0 | chg [ABCDEFGHIJKLMNOPq] 17+0 | chg [ABCDEFGHIJKLMNOPQ] 0+0 | chg [ABCDEFGHIJKLMNOPQr] 18+0 | chg [ABCDEFGHIJKLMNOPQR] 0+0 | chg [ABCDEFGHIJKLMNOPQRs] 19+0 | chg [ABCDEFGHIJKLMNOPQRS] 0+0 | chg [ABCDEFGHIJKLMNOPQRSt] 20+0 | chg [ABCDEFGHIJKLMNOPQRST] 0+0 | end [ABCDEFGHIJKLMNOPQRST] 20+0 2[]")]
    [InlineData("TextBox", "", "", "Box1.Text = \"abcdef\": Box1.SelStart = 1: Box1.SelLength = 3", 0, "tx ty",
        "chg [abcdef] 0+0 | kp120 [abcdef] 1+3 | chg [axef] 2+0 | kp121 [axef] 2+0 | chg [axyef] 3+0 | end [axyef] 3+0 2[]")]
    [InlineData("ComboBox Simple", "", "", "Box1.Text = \"abcdef\": Box1.SelStart = 1: Box1.SelLength = 3", 0, "tx ty",
        "chg [abcdef] 0+0 | chg [axef] 2+0 | chg [axyef] 3+0 | end [axyef] 3+0 2[]")]
    [InlineData("TextBox", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "Box1.Text = \"ABCDEF\": Box1.SelStart = 1: Box1.SelLength = 3", 0, "tx ty",
        "chg [ABCDEF] 0+0 | kp120 [ABCDEF] 1+3 | chg [AxEF] 2+0 | chg [AXEF] 0+0 | kp121 [AXEF] 2+0 | chg [AXyEF] 3+0 | chg [AXYEF] 0+0 | end [AXYEF] 3+0 2[]")]
    [InlineData("ComboBox", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "Box1.Text = \"ABCDEF\": Box1.SelStart = 1: Box1.SelLength = 3", 0, "tx ty",
        "chg [ABCDEF] 0+0 | chg [AxEF] 2+0 | chg [AXEF] 0+0 | chg [AXyEF] 3+0 | chg [AXYEF] 0+0 | end [AXYEF] 3+0 2[]")]
    [InlineData("TextBox MultiLine", "", "If KeyAscii >= 97 And KeyAscii <= 122 Then KeyAscii = KeyAscii - 32", "", 0, "ta tb k8 tc",
        "kp97 [] 0+0 | chg [A] 1+0 | kp98 [A] 1+0 | chg [AB] 2+0 | kp8 [AB] 2+0 | chg [A] 1+0 | kp99 [A] 1+0 | chg [AC] 2+0 | end [AC] 2+0 2[]")]
    [InlineData("ComboBox", "", "If KeyAscii >= 97 And KeyAscii <= 122 Then KeyAscii = KeyAscii - 32", "", 0, "ta tb k8 tc",
        "chg [A] 1+0 | chg [AB] 2+0 | chg [A] 1+0 | chg [AC] 2+0 | end [AC] 2+0 2[]")]
    [InlineData("TextBox", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "If KeyAscii = 120 Then KeyAscii = 0", "", 0, "ta tx tb",
        "kp97 [] 0+0 | chg [a] 1+0 | chg [A] 0+0 | kp120 [A] 1+0 | kp98 [A] 1+0 | chg [Ab] 2+0 | chg [AB] 0+0 | end [AB] 2+0 2[]")]
    [InlineData("ComboBox", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "If KeyAscii = 120 Then KeyAscii = 0", "", 0, "ta tx tb",
        "chg [a] 1+0 | chg [A] 0+0 | chg [Ab] 2+0 | chg [AB] 0+0 | end [AB] 2+0 2[]")]
    [InlineData("TextBox", "", "If KeyAscii = 98 Then Box1.Text = \"x\"", "", 0, "ta tb tc",
        "kp97 [] 0+0 | chg [a] 1+0 | kp98 [a] 1+0 | chg [x] 0+0 | chg [bx] 1+0 | kp99 [bx] 1+0 | chg [bcx] 2+0 | end [bcx] 2+0 2[]")]
    [InlineData("ComboBox", "", "If KeyAscii = 98 Then Box1.Text = \"x\"", "", 0, "ta tb tc",
        "chg [a] 1+0 | chg [x] 0+0 | chg [bx] 1+0 | chg [bcx] 2+0 | end [bcx] 2+0 2[]")]
    [InlineData("TextBox", "", "If KeyAscii = 98 Then Box1.Text = \"xyz\": Box1.SelStart = 3", "", 0, "ta tb tc",
        "kp97 [] 0+0 | chg [a] 1+0 | kp98 [a] 1+0 | chg [xyz] 0+0 | chg [xyzb] 4+0 | kp99 [xyzb] 4+0 | chg [xyzbc] 5+0 | end [xyzbc] 5+0 2[]")]
    [InlineData("ComboBox", "", "If KeyAscii = 98 Then Box1.Text = \"xyz\": Box1.SelStart = 3", "", 0, "ta tb tc",
        "chg [a] 1+0 | chg [xyz] 0+0 | chg [xyzb] 4+0 | chg [xyzbc] 5+0 | end [xyzbc] 5+0 2[]")]
    [InlineData("TextBox", "", "If KeyAscii = 98 Then Box1.SelStart = 0: Box1.SelLength = 1", "", 0, "ta ta tb tc",
        "kp97 [] 0+0 | chg [a] 1+0 | kp97 [a] 1+0 | chg [aa] 2+0 | kp98 [aa] 2+0 | chg [ba] 1+0 | kp99 [ba] 1+0 | chg [bca] 2+0 | end [bca] 2+0 2[]")]
    [InlineData("ComboBox", "", "If KeyAscii = 98 Then Box1.SelStart = 0: Box1.SelLength = 1", "", 0, "ta ta tb tc",
        "chg [a] 1+0 | chg [aa] 2+0 | chg [ba] 1+0 | chg [bca] 2+0 | end [bca] 2+0 2[]")]
    [InlineData("TextBox MultiLine", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "Clipboard.Clear: Clipboard.SetText \"pst\"", 0, "ta k37 c86 tb",
        "kp97 [] 0+0 | chg [a] 1+0 | chg [A] 0+0 | chg [pstA] 3+0 | chg [PSTA] 0+0 | kp98 [PSTA] 3+0 | chg [PSTbA] 4+0 | chg [PSTBA] 0+0 | end [PSTBA] 4+0 2[]")]
    [InlineData("ComboBox Simple", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "Clipboard.Clear: Clipboard.SetText \"pst\"", 0, "ta k37 c86 tb",
        "chg [a] 1+0 | chg [A] 0+0 | chg [pstA] 3+0 | chg [PSTA] 0+0 | chg [PSTbA] 4+0 | chg [PSTBA] 0+0 | end [PSTBA] 4+0 2[]")]
    [InlineData("TextBox", "", "", "Box1.Text = \"abcdef\": Box1.SelStart = 1: Box1.SelLength = 3", 0, "c88 tx c86",
        "chg [abcdef] 0+0 | chg [aef] 1+0 | kp120 [aef] 1+0 | chg [axef] 2+0 | chg [axbcdef] 5+0 | end [axbcdef] 5+0 2[]")]
    [InlineData("ComboBox", "", "", "Box1.Text = \"abcdef\": Box1.SelStart = 1: Box1.SelLength = 3", 0, "c88 tx c86",
        "chg [abcdef] 0+0 | chg [aef] 1+0 | chg [axef] 2+0 | chg [axbcdef] 5+0 | end [axbcdef] 5+0 2[]")]
    [InlineData("TextBox", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "", 0, "ta tb c90 tc",
        "kp97 [] 0+0 | chg [a] 1+0 | chg [A] 0+0 | kp98 [A] 1+0 | chg [Ab] 2+0 | chg [AB] 0+0 | kp99 [AB] 2+0 | chg [ABc] 3+0 | chg [ABC] 0+0 | end [ABC] 3+0 2[]")]
    [InlineData("TextBox", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "Clipboard.Clear: Clipboard.SetText \"pqrs\"", 4, "ta tb tc td te k8 c86",
        "kp97 [] 0+0 | chg [a] 1+0 | chg [A] 0+0 | kp98 [A] 1+0 | chg [Ab] 2+0 | chg [AB] 0+0 | kp99 [AB] 2+0 | chg [ABc] 3+0 | chg [ABC] 0+0 | kp100 [ABC] 3+0 | chg [ABCd] 4+0 | chg [ABCD] 0+0 | kp101 [ABCD] 4+0 | kp8 [ABCD] 4+0 | chg [ABC] 3+0 | chg [ABCp] 4+0 | chg [ABCP] 0+0 | end [ABCP] 4+0 2[]")]
    [InlineData("MultiLine", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "", 0, "ta k13 tb tc k38 td k8",
        "kp97 [] 0+0 | chg [a] 1+0 | chg [A] 0+0 | kp13 [A] 1+0 | chg [A/] 3+0 | kp98 [A/] 3+0 | chg [A/b] 4+0 | chg [A/B] 0+0 | kp99 [A/B] 4+0 | chg [A/Bc] 5+0 | chg [A/BC] 0+0 | kp100 [A/BC] 1+0 | chg [Ad/BC] 2+0 | chg [AD/BC] 0+0 | kp8 [AD/BC] 2+0 | chg [A/BC] 1+0 | end [A/BC] 1+0 2[]")]
    [InlineData("MultiLine", "Box1.SelStart = Len(Box1.Text)", "", "", 0, "ta k13 tb",
        "kp97 [] 0+0 | chg [a] 1+0 | kp13 [a] 1+0 | chg [a/] 3+0 | kp98 [a/] 3+0 | chg [a/b] 4+0 | end [a/b] 4+0 2[]")]
    [InlineData("TextBox", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "Box1.Text = \"ABCD\": Box1.SelStart = 1", 0, "k46 tx k46",
        "chg [ABCD] 0+0 | chg [ACD] 1+0 | kp120 [ACD] 1+0 | chg [AxCD] 2+0 | chg [AXCD] 0+0 | chg [AXD] 2+0 | end [AXD] 2+0 2[]")]
    [InlineData("ComboBox", "Dim p As Integer: p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p", "", "Box1.Text = \"ABCD\": Box1.SelStart = 1", 0, "k46 tx k46",
        "chg [ABCD] 0+0 | chg [ACD] 1+0 | chg [AxCD] 2+0 | chg [AXCD] 0+0 | chg [AXD] 2+0 | end [AXD] 2+0 2[]")]
    [InlineData("TextBox", "If Len(Box1.Text) = 2 Then Text2.SetFocus", "", "", 0, "ta tb tc",
        "kp97 [] 0+0 | chg [a] 1+0 | kp98 [a] 1+0 | chg [ab] 2+0 | end [ab] 2+0 2[c]")]
    [InlineData("ComboBox", "If Len(Box1.Text) = 2 Then Text2.SetFocus", "", "", 0, "ta tb tc",
        "chg [a] 1+0 | chg [ab] 2+0 | end [ab] 0+0 2[c]")]
    public void Each_event_sees_what_it_sees_in_VB6(string kinds, string change, string keyPress, string load, int maxLength, string keys, string vb6)
    {
        var code = $"""
            Private busy As Boolean
            Private Function Q() As String
            Q = "[" & Replace(Box1.Text, vbCrLf, "/") & "] " & Box1.SelStart & "+" & Box1.SelLength
            End Function
            Private Sub Box1_Change()
            Debug.Print "chg " & Q
            {change}
            End Sub
            Private Sub Box1_KeyPress(KeyAscii As Integer)
            Debug.Print "kp" & KeyAscii & " " & Q
            {keyPress}
            End Sub
            Private Sub Form_Load()
            Me.Show
            Box1.SetFocus
            {load}
            End Sub
            Private Sub Form_Click()
            Debug.Print "end " & Q & " 2[" & Text2.Text & "]"
            End Sub

            """;
        foreach (var kind in kinds.Split(' '))
            foreach (var sliced in new[] { false, true })
            {
                var combo = kind is "ComboBox" or "Simple";
                var form = ComboBoxSelectionTests.Form(combo ? "ComboBox" : "TextBox", kind == "Simple" ? 1 : 0, "", code);
                if (kind == "MultiLine")
                    form = form.Replace("Height          =   315", "Height = 1500\nMultiLine = -1\nScrollBars = 2");
                if (maxLength > 0)
                    form = form.Replace("TabIndex        =   0", $"TabIndex = 0\nMaxLength = {maxLength}");
                var printed = ComboBoxSelectionTests.Run(form, (window, _) =>
                {
                    Press(window, keys.Split(' '), asking: false);
                    window.ExecuteSub("Form_Click");
                    Dispatcher.UIThread.RunJobs();
                }, sliced);

                var compared = printed.Where(line => !(combo ? line.StartsWith("kp") : line.StartsWith("kp22 ") || line.StartsWith("kp24 ")));
                string.Join(" | ", compared.Select(line => line.TrimEnd())).Should().Be(vb6, "in a {0}, sliced {1}", kind, sliced);
            }
    }

    // A KeyDown that lets the keys behind it in: VB6's text, with the keys 250 ms apart and without a pause. And code after a paste that brought nothing:
    // VB6 raises Change inside the line that sets the text, measured with a Change that only logs.
    [AvaloniaTheory]
    [InlineData("DoEvents", "ta tb tc td te", "[ABCDE] 5+0")]
    [InlineData("If KeyCode = 113 Then Box1.Text = \"x\": said = said & \"after\"", "ta c86 k113", "[X] 0+0 <x><X>after")]
    public void A_KeyDown_handler_and_the_edits_after_it(string keyDown, string keys, string vb6)
    {
        var code = $"""
            Private said As String
            Private Sub Box1_KeyDown(KeyCode As Integer, Shift As Integer)
            If KeyCode = 113 Then said = ""
            {keyDown}
            End Sub
            Private Sub Box1_Change()
            Dim p As Integer: p = Box1.SelStart
            If said <> "" Or Box1.Text = "x" Then said = said & "<" & Box1.Text & ">"
            Box1.Text = UCase$(Box1.Text): Box1.SelStart = p
            End Sub
            Private Sub Form_Load()
            Clipboard.Clear
            Me.Show
            Box1.SetFocus
            End Sub
            Private Sub Form_Click()
            Debug.Print "[" & Box1.Text & "] " & Box1.SelStart & "+" & Box1.SelLength & " " & said
            End Sub

            """;
        foreach (var (control, sliced) in new[] { ("TextBox", false), ("TextBox", true), ("ComboBox", false), ("ComboBox", true) })
        {
            var printed = ComboBoxSelectionTests.Run(ComboBoxSelectionTests.Form(control, 0, "", code), (window, _) =>
            {
                Press(window, keys.Split(' '), asking: false);
                window.ExecuteSub("Form_Click");
                Dispatcher.UIThread.RunJobs();
            }, sliced);

            printed.Should().ContainSingle().Which.TrimEnd().Should().Be(vb6, "in a {0}, sliced {1}", control, sliced);
        }
    }

    // A handler that writes the text back, often the same one: nine texts for each, typed a letter at a time. Behind the ">" stand the text at the end, SelStart
    // after each letter and the number of Change events, from VB6 SP6, native and p-code alike. VB6 leaves the caret alone when the text is the one that's there.
    [AvaloniaTheory]
    [InlineData("TextBox", "Box1.Text = UCase$(Box1.Text)",
        "123 > 123 123 3 | ABC > ABC 123 3 | abc > CBA 000 6 | a1b2 > 21BA 0101 6 | 1.5 > 1.5 123 3 | 12x3 > 312X 1201 5 | ab cd > D CBA 00100 9 | 1234567 > 1234567 1234567 7 | -12 > -12 123 3")]
    [InlineData("TextBox", "Box1 = UCase(Box1)",
        "123 > 123 123 3 | ABC > ABC 123 3 | abc > CBA 000 6 | a1b2 > 21BA 0101 6 | 1.5 > 1.5 123 3 | 12x3 > 312X 1201 5 | ab cd > D CBA 00100 9 | 1234567 > 1234567 1234567 7 | -12 > -12 123 3")]
    [InlineData("TextBox", "Box1.Text = Left$(Box1.Text, 5)",
        "123 > 123 123 3 | ABC > ABC 123 3 | abc > abc 123 3 | a1b2 > a1b2 1234 4 | 1.5 > 1.5 123 3 | 12x3 > 12x3 1234 4 | ab cd > ab cd 12345 5 | 1234567 > 71234 1234500 9 | -12 > -12 123 3")]
    [InlineData("TextBox", "Box1.Text = Trim$(Box1.Text)",
        "123 > 123 123 3 | ABC > ABC 123 3 | abc > abc 123 3 | a1b2 > a1b2 1234 4 | 1.5 > 1.5 123 3 | 12x3 > 12x3 1234 4 | ab cd > cdab 12012 6 | 1234567 > 1234567 1234567 7 | -12 > -12 123 3")]
    [InlineData("TextBox", "Box1.Text = Replace(Box1.Text, \",\", \".\")",
        "123 > 123 123 3 | ABC > ABC 123 3 | abc > abc 123 3 | a1b2 > a1b2 1234 4 | 1.5 > 1.5 123 3 | 12x3 > 12x3 1234 4 | ab cd > ab cd 12345 5 | 1234567 > 1234567 1234567 7 | -12 > -12 123 3")]
    [InlineData("TextBox", "Box1.Text = UCase$(Box1.Text): Box1.SelStart = Len(Box1.Text)",
        "123 > 123 123 3 | ABC > ABC 123 3 | abc > ABC 123 6 | a1b2 > A1B2 1234 6 | 1.5 > 1.5 123 3 | 12x3 > 12X3 1234 5 | ab cd > AB CD 12345 9 | 1234567 > 1234567 1234567 7 | -12 > -12 123 3")]
    [InlineData("TextBox", "p = Box1.SelStart: Box1.Text = UCase$(Box1.Text): Box1.SelStart = p",
        "123 > 123 123 3 | ABC > ABC 123 3 | abc > ABC 123 6 | a1b2 > A1B2 1234 6 | 1.5 > 1.5 123 3 | 12x3 > 12X3 1234 5 | ab cd > AB CD 12345 9 | 1234567 > 1234567 1234567 7 | -12 > -12 123 3")]
    [InlineData("TextBox", "If Not IsNumeric(Box1.Text) Then Box1.Text = \"\"",
        "123 > 123 123 3 | ABC >  000 6 | abc >  000 6 | a1b2 > 2 0101 6 | 1.5 > 1.5 123 3 | 12x3 > 3 1201 5 | ab cd >  00000 10 | 1234567 > 1234567 1234567 7 | -12 > 12 012 4")]
    [InlineData("TextBox", "Box1.Text = Val(Box1.Text)",
        "123 > 123 123 3 | ABC > 0 000 6 | abc > 0 000 6 | a1b2 > 21 0101 6 | 1.5 > 51 101 4 | 12x3 > 312 1201 5 | ab cd > 0 00000 10 | 1234567 > 1234567 1234567 7 | -12 > 120 012 4")]
    [InlineData("TextBox", "s = \"\": For i = 1 To Len(Box1.Text): If Mid$(Box1.Text, i, 1) Like \"#\" Then s = s & Mid$(Box1.Text, i, 1)\nNext: Box1.Text = s",
        "123 > 123 123 3 | ABC >  000 6 | abc >  000 6 | a1b2 > 21 0101 6 | 1.5 > 51 101 4 | 12x3 > 312 1201 5 | ab cd >  00000 10 | 1234567 > 1234567 1234567 7 | -12 > 12 012 4")]
    [InlineData("TextBox", "Text2.Text = Box1.Text",
        "123 > 123 123 3 | ABC > ABC 123 3 | abc > abc 123 3 | a1b2 > a1b2 1234 4 | 1.5 > 1.5 123 3 | 12x3 > 12x3 1234 4 | ab cd > ab cd 12345 5 | 1234567 > 1234567 1234567 7 | -12 > -12 123 3")]
    [InlineData("ComboBox", "Box1.Text = UCase$(Box1.Text)",
        "123 > 123 123 3 | ABC > ABC 123 3 | abc > CBA 000 6 | a1b2 > 21BA 0101 6 | 1.5 > 1.5 123 3 | 12x3 > 312X 1201 5 | ab cd > D CBA 00100 9 | 1234567 > 1234567 1234567 7 | -12 > -12 123 3")]
    [InlineData("TextBox", "Box1.Text = LCase$(Box1.Text)",
        "123 > 123 123 3 | ABC > cba 000 6 | abc > abc 123 3 | a1b2 > a1b2 1234 4 | 1.5 > 1.5 123 3 | 12x3 > 12x3 1234 4 | ab cd > ab cd 12345 5 | 1234567 > 1234567 1234567 7 | -12 > -12 123 3")]
    public void A_handler_that_writes_the_text_back(string control, string handler, string vb6)
    {
        var code = $"""
            Private n As Long
            Private Sub Box1_Change()
            Dim s As String, p As Long, i As Long
            n = n + 1
            {handler.Replace("\n", "\r\n")}
            End Sub
            Private Sub Text2_Change()
            Box1.Text = Text2.Text
            End Sub
            Public Sub Caret()
            Debug.Print Box1.SelStart
            End Sub
            Public Sub PutIn(ByVal letters As String)
            Box1.SelText = letters
            End Sub
            Public Sub Done()
            Debug.Print Box1.Text & "/" & n
            End Sub
            Private Sub Form_Load()
            Me.Show
            Box1.SetFocus
            End Sub
            """;
        foreach (var row in vb6.Split(" | "))
        {
            var typed = row[..row.IndexOf(" > ", StringComparison.Ordinal)];
            // By a key, by a key with the handler giving the thread back at every statement, and by code.
            foreach (var way in new[] { "key", "sliced", "SelText" })
            {
                var printed = ComboBoxSelectionTests.Run(ComboBoxSelectionTests.Form(control, 0, "", code), (window, _) =>
                {
                    foreach (var letter in typed)
                    {
                        if (way == "SelText")
                            window.ExecuteSub("PutIn", [new Vb6Value(letter.ToString())]);
                        else
                            window.KeyTextInput(letter.ToString());
                        Dispatcher.UIThread.RunJobs();
                        window.ExecuteSub("Caret");
                        Dispatcher.UIThread.RunJobs();
                    }
                    window.ExecuteSub("Done");
                }, sliced: way == "sliced");
                var end = printed[^1].Split('/');
                $"{typed} > {end[0]} {string.Concat(printed.SkipLast(1).Select(caret => caret.Trim()))} {end[1]}".Should().Be(row, "{0}, by {1}", handler, way);
            }
        }
    }
}
