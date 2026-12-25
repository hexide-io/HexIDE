using Avalonia.Headless.XUnit;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A control where a function or a statement wants a value (#8112): VB6 SP6, native and p-code, in
/// docs/vb6-fidelity-oracle/a-control-where-a-value-is-wanted-is-its-default-member.md. It worked on the control's .NET type name.
/// </summary>
public class ControlWhereAValueIsWantedTests
{
    private const string Procedures = """
        Private Function PS(ByVal s As String) As String
        PS = "S" & s
        End Function
        Private Function PL(ByVal n As Long) As String
        PL = "L" & n
        End Function
        Private Function PV(ByVal v) As String
        PV = TypeName(v) & IsObject(v)
        End Function
        Private Function PO(Optional ByVal s As String = "z") As String
        PO = "O" & s
        End Function
        """;

    private const string Rest = """
        Begin VB.TextBox Text2
           Index = 0
           Text = "zero"
           Width = 900
        End
        Begin VB.TextBox Text2
           Index = 1
           Text = "one"
           Width = 900
        End
        Begin VB.CheckBox Check1
           Left = 100
        End
        Begin VB.ListBox List1
           Left = 100
        End
        Begin VB.ComboBox Combo1
           Left = 100
        End
        Begin VB.Timer Timer1
           Left = 100
        End
        Begin VB.Shape Shape1
           Left = 100
        End
        """;

    private static string Box(string text) => $"Begin VB.TextBox Text1\nText = \"{text}\"\nEnd\n";

    private static string Row(string statement) =>
        $"r = \"?\"\n{statement}\nDebug.Print \">\" & IIf(Err.Number, \"err \" & Err.Number, TypeName(r) & \" \" & r)\nErr.Clear\n";

    // Each row's answer, or why the program stopped in place of the rest.
    private static string[] Answers(string controls, string setup, IEnumerable<string> rows)
    {
        var run = MDIChildRuntimeTests.Run("Load Form1\nForm1.Go", controls, ordinaryForm: true,
            form1Events: $"{Procedures}\nPublic Sub Go()\nDim r, i, n\n{setup.Replace("$TEMP", $"\"{Path.GetTempPath()}\"")}\nOn Error Resume Next\n{string.Concat(rows.Select(Row))}End Sub\n");
        return [.. run.Log.Where(line => line.StartsWith('>')).Select(line => line[1..]), .. run.Errors.Select(error => error.Message)];
    }

    private static readonly (string Expression, string Answer)[] Functions =
    [
        ("Len(#)", "Long 2"),
        ("LenB(#)", "Long 4"),
        ("VarType(#)", "Long 8"),
        ("TypeName(#)", "String TextBox"),
        ("IsNumeric(#)", "Boolean True"),
        ("IsEmpty(#)", "Boolean False"),
        ("IsNull(#)", "Boolean False"),
        ("IsDate(#)", "Boolean False"),
        ("IsArray(#)", "Boolean False"),
        ("IsError(#)", "Boolean False"),
        ("IsObject(#)", "Boolean True"),
        ("Trim(#)", "String 12"),
        ("LTrim$(#)", "String 12"),
        ("RTrim(#)", "String 12"),
        ("UCase(#)", "String 12"),
        ("LCase$(#)", "String 12"),
        ("Left(#, 2)", "String 12"),
        ("Right$(#, 2)", "String 12"),
        ("Mid(#, 2, 1)", "String 2"),
        ("InStr(#, \"2\")", "Long 2"),
        ("InStr(\"0123\", #)", "Long 2"),
        ("InStrRev(#, \"2\")", "Long 2"),
        ("Replace(#, \"1\", \"x\")", "String x2"),
        ("StrReverse(#)", "String 21"),
        ("String(2, #)", "String 11"),
        ("Asc(#)", "Integer 49"),
        ("AscW(#)", "Integer 49"),
        ("Val(#)", "Double 12"),
        ("CStr(#)", "String 12"),
        ("CInt(#)", "Integer 12"),
        ("CLng(#)", "Long 12"),
        ("CDbl(#)", "Double 12"),
        ("CSng(#)", "Single 12"),
        ("CCur(#)", "Currency 12"),
        ("CByte(#)", "Byte 12"),
        ("CBool(#)", "Boolean True"),
        ("CVar(#)", "String 12"),
        ("CDec(#)", "Decimal 12"),
        ("Int(#)", "Double 12"),
        ("Fix(#)", "Double 12"),
        ("Abs(#)", "Double 12"),
        ("Sgn(#)", "Integer 1"),
        ("Round(#)", "Double 12"),
        ("Hex(#)", "String C"),
        ("Oct$(#)", "String 14"),
        ("Str(#)", "String  12"),
        ("Format(#, \"000\")", "String 012"),
        ("Format(#)", "String 12"),
        ("StrComp(#, \"12\")", "Integer 0"),
        ("IIf(True, #, 1)", "String 12"),
        ("Split(#, \"2\")(0)", "String 1"),
        ("Join(Array(#, #), \"-\")", "String 12-12"),
        ("Array(#)(0)", "String 12"),
        ("Choose(1, #)", "String 12"),
        ("Switch(True, #)", "String 12"),
        ("StrConv(#, 1)", "String 12"),
        ("RGB(#, 0, 0)", "Long 12"),
        ("QBColor(#)", "Long 255"),
        ("TypeName(CVErr(#))", "String Error"),
        ("IsMissing(#)", "Boolean False"),
        ("Exp(0 * #)", "Double 1"),
        ("Atn(0 * #)", "Double 0"),
        ("VarType(CVar(#))", "Long 8"),
        ("# & \"x\"", "String 12x"),
        ("# + 1", "Double 13"),
        ("-#", "Double -12"),
        ("Not #", "Long -13"),
        ("# = \"12\"", "Boolean True"),
        ("# = 12", "Boolean True"),
        ("# > 5", "Boolean True"),
        ("# Like \"1*\"", "Boolean True"),
        ("(#)", "String 12"),
        ("Len((#))", "Long 2"),
        ("VarType((#))", "Long 8"),
        ("Len(# & \"\")", "Long 2"),
        ("LenB(# & \"\")", "Long 4"),
        ("Len(Trim(#)) = 0", "Boolean False"),
    ];

    [AvaloniaTheory]
    [InlineData("Text1", "")]
    [InlineData("c", "Dim c As TextBox\nSet c = Text1")]
    [InlineData("c", "Dim c As Control\nSet c = Text1")]
    [InlineData("c", "Dim c\nSet c = Text1")]
    public void A_function_takes_a_TextBoxs_text(string box, string setup)
    {
        var answers = Answers(Box("12"), setup, Functions.Select(row => "r = " + row.Expression.Replace("#", box)));

        Functions.Select(row => row.Expression).Zip(answers).Should().Equal(Functions.Select(row => (row.Expression, row.Answer)));
    }

    private static readonly string[] Uses = ["VarType(#)", "IsNumeric(#)", "CStr(#)", "CLng(#)", "Val(#)", "\"\" & #", "PS(#)", "PV(#)", "If", "TypeName(#)", "TypeName(CVar(#))", "TypeName(Array(#)(0))", "TypeName(IIf(True, #, 0))", "TypeName(Choose(1, #))", "TypeName(Switch(True, #))", "IsObject(#)"];

    // Its value first, then what keeps the control itself.
    [AvaloniaTheory]
    [InlineData("Begin VB.Label X\nCaption = \"apple\"\nEnd", "", "Long 8|Boolean False|String apple|err 13|Double 0|String apple|String Sapple|String LabelTrue|err 13|String Label|String Label|String Label|String Label|String Label|String Label|Boolean True")]
    [InlineData("Begin VB.Frame X\nCaption = \"frame\"\nEnd", "", "Long 8|Boolean False|String frame|err 13|Double 0|String frame|String Sframe|String FrameTrue|err 13|String Frame|String Frame|String Frame|String Frame|String Frame|String Frame|Boolean True")]
    [InlineData("Begin VB.CheckBox X\nLeft = 100\nEnd", "X.Value = 1", "Long 2|Boolean True|String 1|Long 1|Double 1|String 1|String S1|String CheckBoxTrue|String yes|String CheckBox|String CheckBox|String CheckBox|String CheckBox|String CheckBox|String CheckBox|Boolean True")]
    [InlineData("Begin VB.OptionButton X\nLeft = 100\nEnd", "", "Long 11|Boolean True|String False|Long 0|Double 0|String False|String SFalse|String OptionButtonTrue|String no|String OptionButton|String OptionButton|String OptionButton|String OptionButton|String OptionButton|String OptionButton|Boolean True")]
    [InlineData("Begin VB.CommandButton X\nLeft = 100\nEnd", "", "Long 11|Boolean True|String False|Long 0|Double 0|String False|String SFalse|String CommandButtonTrue|String no|String CommandButton|String CommandButton|String CommandButton|String CommandButton|String CommandButton|String CommandButton|Boolean True")]
    [InlineData("Begin VB.ListBox X\nLeft = 100\nEnd", "", "Long 8|Boolean False|String |err 13|Double 0|String |String S|String ListBoxTrue|err 13|String ListBox|String ListBox|String ListBox|String ListBox|String ListBox|String ListBox|Boolean True")]
    [InlineData("Begin VB.ListBox X\nLeft = 100\nEnd", "X.AddItem \"abc\"\nX.ListIndex = 0", "Long 8|Boolean False|String abc|err 13|Double 0|String abc|String Sabc|String ListBoxTrue|err 13|String ListBox|String ListBox|String ListBox|String ListBox|String ListBox|String ListBox|Boolean True")]
    [InlineData("Begin VB.ComboBox X\nText = \"combo\"\nEnd", "", "Long 8|Boolean False|String combo|err 13|Double 0|String combo|String Scombo|String ComboBoxTrue|err 13|String ComboBox|String ComboBox|String ComboBox|String ComboBox|String ComboBox|String ComboBox|Boolean True")]
    [InlineData("Begin VB.Timer X\nLeft = 100\nEnd", "", "Long 11|Boolean True|String True|Long -1|Double 0|String True|String STrue|String TimerTrue|String yes|String Timer|String Timer|String Timer|String Timer|String Timer|String Timer|Boolean True")]
    [InlineData("Begin VB.Shape X\nLeft = 100\nEnd", "", "Long 2|Boolean True|String 0|Long 0|Double 0|String 0|String S0|String ShapeTrue|String no|String Shape|String Shape|String Shape|String Shape|String Shape|String Shape|Boolean True")]
    [InlineData("Begin VB.Line X\nX1 = 100\nEnd", "", "Long 11|Boolean True|String True|Long -1|Double 0|String True|String STrue|String LineTrue|String yes|String Line|String Line|String Line|String Line|String Line|String Line|Boolean True")]
    [InlineData("Begin VB.Image X\nLeft = 100\nEnd", "", "Long 3|Boolean True|String 0|Long 0|Double 0|String 0|String S0|String ImageTrue|String no|String Image|String Image|String Image|String Image|String Image|String Image|Boolean True")]
    [InlineData("Begin VB.PictureBox X\nLeft = 100\nEnd", "", "Long 3|Boolean True|String 0|Long 0|Double 0|String 0|String S0|String PictureBoxTrue|String no|String PictureBox|String PictureBox|String PictureBox|String PictureBox|String PictureBox|String PictureBox|Boolean True")]
    [InlineData("Begin VB.FileListBox X\nLeft = 100\nEnd", "X.Path = $TEMP", "Long 8|Boolean False|String |err 13|Double 0|String |String S|String FileListBoxTrue|err 13|String FileListBox|String FileListBox|String FileListBox|String FileListBox|String FileListBox|String FileListBox|Boolean True")]
    [InlineData("Begin VB.TextBox X\nText = \"\"\nEnd", "", "Long 8|Boolean False|String |err 13|Double 0|String |String S|String TextBoxTrue|err 13|String TextBox|String TextBox|String TextBox|String TextBox|String TextBox|String TextBox|Boolean True")]
    public void Every_intrinsic_control_has_its_value(string control, string setup, string answers)
    {
        foreach (var (name, declared) in new[] { ("X", ""), ("o", "Dim o As Object\nSet o = X\n") })
        {
            var said = Answers(control, declared + setup, Uses.Select(use => use switch
            {
                "If" => $"If {name} Then r = \"yes\" Else r = \"no\"",
                _ => "r = " + use.Replace("#", name),
            }));

            Uses.Zip(said).Should().Equal(Uses.Zip(answers.Split('|')));
        }
    }

    [AvaloniaTheory]
    [InlineData("If Text1 Then r = \"yes\" Else r = \"no\"", "String yes")]
    [InlineData("If Not Text1 Then r = \"yes\" Else r = \"no\"", "String yes")]
    [InlineData("If Text1 And True Then r = \"yes\" Else r = \"no\"", "String yes")]
    [InlineData("Select Case Text1\nCase \"3\": r = \"text\"\nCase Else: r = \"else\"\nEnd Select", "String text")]
    [InlineData("Select Case Text1\nCase 3: r = \"number\"\nCase Else: r = \"else\"\nEnd Select", "String number")]
    [InlineData("Select Case 3\nCase 1 To Text1: r = \"in\"\nCase Else: r = \"else\"\nEnd Select", "String in")]
    [InlineData("Select Case 3\nCase Is = Text1: r = \"is\"\nCase Else: r = \"else\"\nEnd Select", "String is")]
    [InlineData("n = 0\nFor i = 1 To Text1\nn = n + 1\nNext\nr = n", "Integer 3")]
    [InlineData("n = 0\nFor i = Text1 To 5\nn = n + 1\nNext\nr = n", "Integer 3")]
    [InlineData("n = 0\nFor i = 1 To 7 Step Text1\nn = n + 1\nNext\nr = n", "Integer 3")]
    [InlineData("n = 0\nDo While Text1 > n\nn = n + 1\nLoop\nr = n", "Integer 3")]
    [InlineData("n = 0\nDo Until Text1 = n\nn = n + 1\nLoop\nr = n", "Integer 3")]
    [InlineData("n = 0\nWhile Text1 <> n\nn = n + 1\nWend\nr = n", "Integer 3")]
    [InlineData("Dim q(5) As Long\nq(3) = 33\nr = q(Text1)", "Long 33")]
    [InlineData("Dim q2(5) As Long\nq2(Text1) = 44\nr = q2(3)", "Long 44")]
    [InlineData("Dim q3()\nReDim q3(Text1)\nr = UBound(q3)", "Long 3")]
    [InlineData("Dim c As New Collection\nc.Add \"a\"\nc.Add \"b\"\nc.Add \"c\", \"k\"\nr = c(Text1)", "err 5")]
    [InlineData("r = PS(Text1)", "String S3")]
    [InlineData("r = PL(Text1)", "String L3")]
    [InlineData("r = PV(Text1)", "String TextBoxTrue")]
    [InlineData("r = PO(Text1)", "String O3")]
    [InlineData("Me.Caption = Text1\nr = Me.Caption", "String 3")]
    [InlineData("Me.Tag = Text1\nr = Me.Tag", "String 3")]
    [InlineData("Text2(0).Width = Text1 * 300\nr = Text2(0).Width", "Single 900")]
    [InlineData("Dim e(1)\ne(0) = Text1\nr = TypeName(e(0)) & e(0)", "String String3")]
    [InlineData("Dim s As String\ns = Text1\nr = s", "String 3")]
    [InlineData("Dim l As Long\nl = Text1\nr = l", "Long 3")]
    [InlineData("Dim s4 As String\ns4 = \"abcde\"\nMid(s4, 2) = Text1\nr = s4", "String a3cde")]
    [InlineData("Dim s5 As String\ns5 = \"abcde\"\nMid(s5, Text1) = \"X\"\nr = s5", "String abXde")]
    [InlineData("r = -Text1", "Double -3")]
    [InlineData("On Text1 GoSub 1, 2, 3\nr = r & \"after\"\nGoTo 9\n1 r = \"one\"\nReturn\n2 r = \"two\"\nReturn\n3 r = \"three\"\nReturn\n9 ", "String threeafter")]
    [InlineData("Dim s2 As String\ns2 = \".....\"\nLSet s2 = Text1\nr = s2", "String 3    ")]
    [InlineData("Dim s3 As String\ns3 = \".....\"\nRSet s3 = Text1\nr = s3", "String     3")]
    public void A_statement_takes_a_TextBoxs_text(string statement, string answer) =>
        Answers(Box("3") + Rest, "", [statement]).Should().Equal(answer);

    [AvaloniaTheory]
    [InlineData("List1.AddItem Text1\nr = List1.List(List1.ListCount - 1)", "String 3")]
    [InlineData("Combo1.AddItem Text1\nr = Combo1.List(0)", "String 3")]
    [InlineData("Dim c As New Collection\nc.Add Text1\nr = TypeName(c(1))", "String TextBox")]
    [InlineData("Dim c2 As New Collection\nc2.Add \"v\", Text1\nr = c2(\"3\")", "String v")]
    [InlineData("Dim c3 As New Collection\nc3.Add \"v\", \"3\"\nr = c3(Text1)", "String v")]
    [InlineData("Text2(0).Text = \"ab\"\nText2(0).SelStart = 1\nText2(0).SelText = Text1\nr = Text2(0).Text", "String a3b")]
    [InlineData("Timer1.Interval = Text1\nr = Timer1.Interval", "Long 3")]
    [InlineData("Text2(1).Visible = Text1\nr = Text2(1).Visible", "Boolean False")]
    [InlineData("Shape1.Shape = Text1\nr = Shape1.Shape", "Integer 3")]
    [InlineData("r = Join(Array(\"a\", \"b\"), Text1)", "String a3b")]
    [InlineData("r = Join(Array(Text1, Text1), \"-\")", "String 3-3")]
    [InlineData("r = UBound(Filter(Array(\"a3\", \"b\"), Text1))", "Long 0")]
    [InlineData("r = UBound(Filter(Array(\"a3\", \"b\"), \"3\", Text1))", "Long 0")]
    [InlineData("CallByName Text2(0), \"Text\", VbLet, Text1\nr = Text2(0).Text", "String 3")]
    [InlineData("Dim q4()\nReDim q4(Text1 To 5)\nr = LBound(q4)", "Long 3")]
    [InlineData("Set r = Text1\nr = TypeName(r)", "String TextBox")]
    [InlineData("r = Not Text1 = \"3\"", "Boolean False")]
    [InlineData("Me.BackColor = Text1\nr = Me.BackColor", "Long 3")]
    [InlineData("List1.Clear\nFor n = 0 To 4: List1.AddItem \"i\" & n: Next\nList1.RemoveItem Text1\nr = \"\": For n = 0 To List1.ListCount - 1: r = r & List1.List(n) & \",\": Next", "String i0,i1,i2,i4,")]
    [InlineData("List1.Clear\nFor n = 0 To 4: List1.AddItem \"i\" & n: Next\nList1.AddItem \"new\", Text1\nr = \"\": For n = 0 To List1.ListCount - 1: r = r & List1.List(n) & \",\": Next", "String i0,i1,i2,new,i3,i4,")]
    [InlineData("List1.Clear\nFor n = 0 To 4: List1.AddItem \"i\" & n: Next\nList1.ListIndex = Text1\nr = List1.Text & List1.ListIndex", "String i33")]
    [InlineData("List1.Clear\nFor n = 0 To 4: List1.AddItem \"i\" & n: Next\nList1.List(Text1) = \"new\"\nr = \"\": For n = 0 To List1.ListCount - 1: r = r & List1.List(n) & \",\": Next", "String i0,i1,i2,new,i4,")]
    [InlineData("List1.Clear\nFor n = 0 To 4: List1.AddItem \"i\" & n: Next\nr = List1.List(Text1)", "String i3")]
    [InlineData("List1.Clear\nFor n = 0 To 4: List1.AddItem \"i\" & n: Next\nList1.ListIndex = 3\nr = List1.Selected(Text1) & List1.Selected(2)", "String TrueFalse")]
    [InlineData("List1.Clear\nFor n = 0 To 4: List1.AddItem \"i\" & n: Next\nList1.ItemData(Text1) = 7\nr = List1.ItemData(3) & \",\" & List1.ItemData(0)", "String 7,0")]
    [InlineData("Err.Raise 1000, Text1, Text1\nr = Err.Source & \"|\" & Err.Description & \"|\" & Err.Number\nErr.Clear", "String 3|3|1000")]
    [InlineData("Dim c As New Collection\nc.Add \"a\"\nc.Add \"b\", \"3\"\nc.Add \"c\", , Text1\nr = c(1) & c(2) & c(3)", "String acb")]
    [InlineData("Dim c As New Collection\nc.Add \"a\"\nc.Add \"b\", \"3\"\nc.Remove Text1\nr = c.Count & c(1)", "String 1a")]
    [InlineData("Dim c As New Collection\nc.Add \"a\"\nc.Add \"b\"\nCheck1.Value = 2\nr = c(Check1)", "String b")]
    [InlineData("Dim c As New Collection\nc.Add \"a\", Check1", "err 13")]
    [InlineData("Text1.Text = \"abc\"\nr = LeftB(Text1, 2)", "String a")]
    [InlineData("Text1.Text = \"abc\"\nr = MidB(Text1, 3, 2)", "String b")]
    [InlineData("Text1.Text = \"abc\"\nr = InStrB(Text1, \"b\")", "Long 3")]
    [InlineData("Text1.Text = \"66\"\nr = ChrW(Text1)", "String B")]
    [InlineData("Text1.Text = \"66\"\nr = LenB(ChrB(Text1))", "Long 1")]
    public void A_method_or_a_property_takes_a_TextBoxs_text(string statement, string answer) =>
        Answers(Box("3") + Rest, "", [statement]).Should().Equal(answer);

    // A drive and a folder are this machine's own.
    [AvaloniaTheory]
    [InlineData("DriveListBox", "Drive", "")]
    [InlineData("DirListBox", "Path", "X.Path = $TEMP")]
    public void A_drives_and_a_folders_are_theirs(string kind, string property, string setup) =>
        Answers($"Begin VB.{kind} X\nLeft = 100\nEnd", setup, [$"r = CStr(X) & (Len(X) = Len(X.{property}))", $"r = X.{property} & True"])
            .Should().Match<string[]>(said => said[0] == said[1]);

    // Nothing in an operator, a condition, a bound and a subscript. The loop raises 91, and Next, with no loop to go on with, 92.
    [AvaloniaTheory]
    [InlineData("Dim o As Object, p As Object\nr = o + 1", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = 1 - o", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = -o", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = Not o", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = o And 1", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = o = p", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = o <> p", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = o > 1", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = 1 < o", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = o Like \"a\"", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = o Mod 2", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = o ^ 2", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = o & p", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = o Is p", "Boolean True")]
    [InlineData("Dim t As TextBox\nr = t = \"a\"", "err 91")]
    [InlineData("Dim t As TextBox, u As TextBox\nr = t = u", "err 91")]
    [InlineData("Dim t As TextBox\nr = Text1 = t", "err 91")]
    [InlineData("Dim o As Object, p As Object\nn = 0\nFor i = 1 To o: n = n + 1: Next\nr = n", "err 92")]
    [InlineData("Dim o As Object, p As Object\nDim a(3)\nr = a(o)", "err 91")]
    [InlineData("Dim o As Object, p As Object\nSelect Case 1\nCase o: r = \"case\"\nCase Else: r = \"else\"\nEnd Select", "err 91")]
    [InlineData("Dim o As Object, p As Object\nIf False Then\nr = 1\nElseIf o Then\nr = 2\nElse\nr = 3\nEnd If", "err 91")]
    [InlineData("Dim o As Object, p As Object\nn = 0\nDo While o: n = n + 1: If n > 3 Then Exit Do\nLoop\nr = n", "err 91")]
    public void Nothing_has_no_value_in_an_operator_or_a_condition(string statement, string answer) =>
        Answers(Box("3") + Rest, "", [statement]).Should().Equal(answer);

    // Switch reads its conditions in turn, and none after the one that holds. A form is the exception.
    [AvaloniaTheory]
    [InlineData("Dim o As Object, p As Object\nr = Switch(True, 1, o, 2)", "Integer 1")]
    [InlineData("Dim o As Object, p As Object\nr = Switch(o, 1, True, 2)", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = Switch(False, 1, o, 2)", "err 91")]
    [InlineData("Dim o As Object, p As Object\nr = Switch(o)", "err 5")]
    [InlineData("r = Switch(Text1, 1, True, 2)", "Integer 1")]
    [InlineData("Text1.Text = \"x\"\nr = Switch(True, 1, Text1, 2)", "Integer 1")]
    [InlineData("Text1.Text = \"x\"\nr = Switch(False, 1, Text1, 2)", "err 13")]
    [InlineData("r = Switch(True, 1, Me, 2)", "err 450")]
    public void Switch_reads_no_further_than_it_needs(string statement, string answer) =>
        Answers(Box("3") + Rest, "", [statement]).Should().Equal(answer);

    [AvaloniaTheory]
    [InlineData("Image")]
    [InlineData("PictureBox")]
    [InlineData("TextBox")]
    [InlineData("Label")]
    [InlineData("Timer")]
    public void A_removed_control_has_no_value(string kind) =>
        Answers(Box("3"), $"Dim o As Object, v\nSet o = Controls.Add(\"VB.{kind}\", \"Made\")\nControls.Remove \"Made\"", ["r = CStr(o)", "v = o\nr = v", "r = VarType(o)"])
            .Should().Equal("err 735", "err 735", "Long 9");

    // The one that began it: an empty box, and one that isn't.
    [AvaloniaTheory]
    [InlineData("", "empty")]
    [InlineData("x", "filled")]
    public void An_empty_box_is_seen_to_be_empty(string text, string answer) =>
        Answers(Box(text), "", ["If Len(Text1) = 0 Then r = \"empty\" Else r = \"filled\"", "If Trim(Text1) = \"\" Then r = \"empty\" Else r = \"filled\""])
            .Should().Equal("String " + answer, "String " + answer);

    // Neither has a value to give.
    private static readonly string[] WantAValue =
    [
        "Len(o)", "LenB(o)", "CStr(o)", "CBool(o)", "CLng(o)", "CDbl(o)", "Trim(o)", "UCase$(o)", "Val(o)", "Left(o, 2)", "InStr(o, \"a\")", "Abs(o)",
        "Format(o)", "Format(o, \"0.0\")", "Format(1.5, o)", "Str(o)", "Hex(o)", "StrComp(o, \"a\")", "Replace(o, \"a\", \"b\")", "\"\" & o", "PS(o)", "PL(o)",
    ];

    [AvaloniaTheory]
    [InlineData("Dim o As Object", "err 91", "Nothing")]
    [InlineData("Dim o As TextBox", "err 91", "Nothing")]
    [InlineData("Dim o As Object\nSet o = Me", "err 450", "Form1")]
    public void Nothing_and_a_form_have_no_value(string setup, string error, string type)
    {
        Answers(Box("3"), setup, WantAValue.Select(use => "r = " + use)).Should().Equal(WantAValue.Select(_ => error));
        Answers(Box("3"), setup, ["Select Case o\nCase Else: r = \"else\"\nEnd Select", "If o Then r = \"yes\" Else r = \"no\""]).Should().Equal(error, error);
        Answers(Box("3"), setup, ["r = VarType(o)", "r = IsNumeric(o)", "r = IsEmpty(o)", "r = IsObject(o)", "r = TypeName(o)", "r = TypeName(Array(o)(0))",
            "r = TypeName(IIf(True, o, 0))", "r = TypeName(Switch(True, o))", "r = PV(o)"])
            .Should().Equal("Long 9", "Boolean False", "Boolean False", "Boolean True", "String " + type, "String " + type, "String " + type, "String " + type,
                $"String {type}True");
    }

    // One whose value HexIDE doesn't have stops the program by name. It never goes on with a type's name.
    [AvaloniaTheory]
    [InlineData("r = Len(X)")]
    [InlineData("r = Trim(X)")]
    [InlineData("r = PS(X)")]
    [InlineData("r = VarType(X)")]
    [InlineData("r = IsNumeric(X)")]
    public async Task A_control_whose_value_is_not_there_yet_is_refused(string statement)
    {
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(
            "VERSION 5.00\nBegin VB.Form Form1\nBegin VB.PictureBox X\nLeft = 100\nEnd\nEnd\nAttribute VB_Name = \"Form1\"\n".ReplaceLineEndings("\r\n"));
        ((VBPictureBox)ContainerRuntimeHarness.Child(canvas, "X")).PictureData = PictureBoxAutoSizeTests.Bitmap();
        var library = Substitute.For<IBasicStandardLibrary>();
        var act = () => new BasicInterpreter(library, ctx, env, $"{Procedures}\nSub T()\nDim r\n{statement}\nDebug.Print r\nEnd Sub\nT").Execute();

        (await act.Should().ThrowAsync<NotImplementedException>()).WithMessage("*PictureBox*#790*");
        library.DidNotReceiveWithAnyArgs().DebugPrint(default);
    }
}
