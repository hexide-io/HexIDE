using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A control reached through a form and <c>!</c> (#8075, #8210): read, set, called and passed, wherever in a chain the <c>!</c>
/// is. Every row is what vb6.exe gave, native and p-code alike, under en-GB: docs/vb6-fidelity-oracle/a-control-reached-through-a-form-and-a-bang.md.
/// Each prints the error number, then what the second argument shows afterwards.
/// </summary>
public class FormBangTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "F"
           ClientHeight    =   3000
           ClientLeft      =   60
           ClientTop       =   450
           ClientWidth     =   6000
           ScaleHeight     =   3000
           ScaleWidth      =   6000
           Begin VB.Frame Frame1
              Caption         =   "fr"
              Height          =   900
              Left            =   3000
              TabIndex        =   0
              Top             =   1500
              Width           =   1500
              Begin VB.CheckBox Check1
                 Caption         =   "ck"
                 Height          =   300
                 Left            =   100
                 TabIndex        =   1
                 Top             =   300
                 Width           =   900
              End
           End
           Begin VB.ListBox List1
              Height          =   645
              Left            =   3000
              TabIndex        =   2
              Top             =   100
              Width           =   1200
           End
           Begin VB.TextBox Text2
              Height          =   300
              Left            =   100
              TabIndex        =   3
              Text            =   "t2"
              Top             =   100
              Width           =   900
           End
           Begin VB.TextBox Text1
              Height          =   300
              Index           =   1
              Left            =   100
              TabIndex        =   4
              Text            =   "b"
              Top             =   500
              Width           =   900
           End
           Begin VB.TextBox Text1
              Height          =   300
              Index           =   0
              Left            =   100
              TabIndex        =   5
              Text            =   "a"
              Top             =   900
              Width           =   900
           End
           Begin VB.CommandButton Command1
              Caption         =   "c"
              Height          =   400
              Left            =   1500
              TabIndex        =   6
              Top             =   100
              Width           =   900
           End
           Begin VB.Image Image2
              Height          =   300
              Left            =   1500
              Top             =   900
              Width           =   300
           End
           Begin VB.Image Image1
              Height          =   300
              Left            =   1500
              Top             =   600
              Width           =   300
           End
           Begin VB.Label Label1
              Caption         =   "l"
              Height          =   300
              Left            =   1500
              TabIndex        =   7
              Top             =   1500
              Width           =   900
           End
        End
        Attribute VB_Name = "Form1"
        Private Sub Form_Load()
            Probe Me
        End Sub
        Public Pub As String
        Public Sub MeSet()
        Me!Command1.Caption = "x"
        End Sub
        Public Sub MeDef()
        Me!Text2 = "x"
        End Sub
        Public Sub WithMe()
        With Me
        !Command1.Caption = "x"
        End With
        End Sub

        """;

    [AvaloniaTheory]
    [InlineData("f!Text1(1).Text = \"x\"", "f.Text1(0).Text & f.Text1(1).Text", "0 ax")]
    [InlineData("f!Text1(9).Text = \"x\"", "\"-\"", "340 -")]
    [InlineData("f!Text1.Text = \"x\"", "f.Text1(0).Text & f.Text1(1).Text", "438 ab")]
    [InlineData("With f: !Text1(1).Text = \"x\": End With", "f.Text1(1).Text", "0 x")]
    [InlineData("f!Frame1.Caption = f!Check1.Caption & \"y\"", "f.Frame1.Caption", "0 cky")]
    [InlineData("f![Command1].Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("PutS f!Command1.Caption", "f.Command1.Caption", "0 c")]
    [InlineData("f!COMMAND1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("f!Command1.Font.Bold = True", "f.Command1.Font.Bold", "0 True")]
    [InlineData("f!Command1.Enabled = \"no\"", "TypeName(f.Command1.Enabled) & \" \" & f.Command1.Enabled",
        "13 Boolean True")]
    [InlineData("f!Command1.Visible = 2", "TypeName(f.Command1.Visible) & \" \" & f.Command1.Visible",
        "0 Boolean False")]
    [InlineData("f!Label1.BackColor = -1", "TypeName(f.Label1.BackColor) & \" \" & f.Label1.BackColor",
        "380 Long -2147483633")]
    [InlineData("f!Label1.Alignment = 7", "TypeName(f.Label1.Alignment) & \" \" & f.Label1.Alignment", "380 Integer 0")]
    [InlineData("f!Command1.Width = -5", "TypeName(f.Command1.Width) & \" \" & f.Command1.Width", "380 Single 900")]
    [InlineData("f!Check1.Value = True", "TypeName(f.Check1.Value) & \" \" & f.Check1.Value", "380 Integer 0")]
    [InlineData("f!Text2.MaxLength = 70000", "TypeName(f.Text2.MaxLength) & \" \" & f.Text2.MaxLength", "380 Long 0")]
    [InlineData("f!Command1.Caption = 5", "TypeName(f.Command1.Caption) & \" \" & f.Command1.Caption", "0 String 5")]
    [InlineData("f!Command1.Caption = Empty", "TypeName(f.Command1.Caption) & \" \" & f.Command1.Caption", "0 String ")]
    [InlineData("f!Command1.Left = \"1200\"", "TypeName(f.Command1.Left) & \" \" & f.Command1.Left", "0 Single 1200")]
    [InlineData("f!Command1.Left = \"abc\"", "TypeName(f.Command1.Left) & \" \" & f.Command1.Left", "13 Single 1500")]
    [InlineData("f!Command1.Left = 1200.7", "TypeName(f.Command1.Left) & \" \" & f.Command1.Left", "0 Single 1201")]
    [InlineData("f!Command1.Enabled = 0", "TypeName(f.Command1.Enabled) & \" \" & f.Command1.Enabled",
        "0 Boolean False")]
    [InlineData("f!Command1.Enabled = \"False\"", "TypeName(f.Command1.Enabled) & \" \" & f.Command1.Enabled",
        "0 Boolean False")]
    [InlineData("f!Text2 = \"x\"", "f.Text2.Text", "0 x")]
    [InlineData("f!Text1(1) = \"x\"", "f.Text1(1).Text", "0 x")]
    [InlineData("fa(1)!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("u.F!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("For i = 0 To 1: f!Text1(i).Text = \"n\" & i: Next", "f.Text1(0).Text & f.Text1(1).Text", "0 n0n1")]
    [InlineData("f!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("g!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("Forms(0)!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("Fm!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("Fm()!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("f!List1.AddItem \"a\": f!List1.List(0) = \"x\"", "f.List1.List(0)", "0 x")]
    [InlineData("f!Check1.Caption = \"x\"", "f.Check1.Caption", "0 x")]
    [InlineData("f!List1.AddItem \"a\": f!List1.ItemData(0) = 7", "f.List1.ItemData(0)", "0 7")]
    [InlineData("k.F!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("Let f!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("f.MeSet", "f.Command1.Caption", "0 x")]
    [InlineData("f!List1.AddItem \"x\"", "f.List1.ListCount & f.List1.List(0)", "0 1x")]
    [InlineData("With f: !List1.AddItem \"x\": End With", "f.List1.ListCount", "0 1")]
    [InlineData("f.WithMe", "f.Command1.Caption", "0 x")]
    [InlineData("f!Nope.Caption = \"x\"", "\"-\"", "730 -")]
    [InlineData("f!Command1.Nope = \"x\"", "\"-\"", "438 -")]
    [InlineData("f!Command1.Move 100, 200, 900, 600", "f.Command1.Left & \" \" & f.Command1.Top", "0 100 200")]
    [InlineData("Form1!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("Set f = Nothing: f!Command1.Caption = \"x\"", "\"-\"", "91 -")]
    [InlineData("o!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("Cap f!Command1", "f.Command1.Caption", "0 x")]
    [InlineData("f!Caption = \"x\"", "f.Caption", "730 F")]
    [InlineData("f!Pub = \"x\"", "f.Pub", "730 ")]
    [InlineData("v!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("With f: !Command1.Caption = \"x\": End With", "f.Command1.Caption", "0 x")]
    [InlineData("With f!Command1: .Caption = \"x\": End With", "f.Command1.Caption", "0 x")]
    [InlineData("With o: !Command1.Caption = \"x\": End With", "f.Command1.Caption", "0 x")]
    [InlineData("fa(1)!List1.AddItem \"x\"", "f.List1.ListCount", "0 1")]
    [InlineData("Fm!List1.AddItem \"x\"", "f.List1.ListCount", "0 1")]
    [InlineData("Forms(0)!List1.AddItem \"x\"", "f.List1.ListCount", "0 1")]
    [InlineData("k.F!List1.AddItem \"x\"", "f.List1.ListCount", "0 1")]
    [InlineData("k.F!Command1.Move 100, 200, 900, 600", "f.Command1.Left & \" \" & f.Command1.Top", "0 100 200")]
    [InlineData("u.F!List1.AddItem \"x\"", "f.List1.ListCount", "0 1")]
    [InlineData("k.F!Command1.Font.Bold = True", "f.Command1.Font.Bold", "0 True")]
    [InlineData("If k.F!Check1.Value = 0 Then r = \"zero\"", "r", "0 zero")]
    [InlineData("r = k.F!Command1 Is f.Command1", "r", "0 True")]
    [InlineData("f!Check1 = 1", "f.Check1.Value", "0 1")]
    [InlineData("f.Controls!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("f!Nope = \"x\"", "\"-\"", "730 -")]
    [InlineData("fa(1)!Text2 = \"x\"", "f.Text2.Text", "0 x")]
    [InlineData("fa(1)!Text1(1).Text = \"x\"", "f.Text1(1).Text", "0 x")]
    [InlineData("u.F!Text2 = \"x\"", "f.Text2.Text", "0 x")]
    [InlineData("f!Frame1 = \"x\"", "f.Frame1.Caption", "0 x")]
    [InlineData("k.F!Text2 = \"x\"", "f.Text2.Text", "0 x")]
    [InlineData("f!Label1 = \"x\"", "f.Label1.Caption", "0 x")]
    [InlineData("ko.F!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("f!List1 = \"x\"", "\"-\"", "0 -")]
    [InlineData("f.MeDef", "f.Text2.Text", "0 x")]
    [InlineData("Module1.GF!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("Set f = Nothing: f!Text2 = \"x\"", "\"-\"", "91 -")]
    [InlineData("ua(1).F!Command1.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("With f: !Text2 = \"x\": End With", "f.Text2.Text", "0 x")]
    [InlineData("With k: .F!Command1.Caption = \"x\": End With", "f.Command1.Caption", "0 x")]
    [InlineData("Cap k.F!Command1", "f.Command1.Caption", "0 x")]
    [InlineData("r = f!Text1.Text", "r", "438 ")]
    [InlineData("r = k.F!Command1.Font.Bold", "r", "0 False")]
    [InlineData("r = co!a.Caption", "r", "0 c")]
    [InlineData("r = \"a\" & k.F!Command1.Caption & u.F!Command1.Caption", "r", "0 acc")]
    [InlineData("r = k.F!Check1.Container.Caption", "r", "0 fr")]
    [InlineData("r = f.Controls!Command1.Caption", "r", "0 c")]
    [InlineData("r = fa(1)!Text2", "r", "0 t2")]
    [InlineData("r = fa(1)!Command1.Caption", "r", "0 c")]
    [InlineData("r = f!Text2", "r", "0 t2")]
    [InlineData("r = fa(1)!Text1(1).Text", "r", "0 b")]
    [InlineData("r = u.F!Command1.Caption", "r", "0 c")]
    [InlineData("r = u.F!Text2", "r", "0 t2")]
    [InlineData("r = f!Command1.Caption", "r", "0 c")]
    [InlineData("r = g!Command1.Caption", "r", "0 c")]
    [InlineData("r = Forms(0)!Command1.Caption", "r", "0 c")]
    [InlineData("r = Fm!Command1.Caption", "r", "0 c")]
    [InlineData("r = Fm()!Command1.Caption", "r", "0 c")]
    [InlineData("r = k.C!a", "r", "0 kv")]
    [InlineData("r = k.C!a & \"z\"", "r", "0 kvz")]
    [InlineData("r = k.F!Command1.Caption", "r", "0 c")]
    [InlineData("r = k.F!Text2", "r", "0 t2")]
    [InlineData("r = k.F!Nope.Caption", "r", "730 ")]
    [InlineData("r = ko.F!Command1.Caption", "r", "0 c")]
    [InlineData("r = Len(k.F!Command1.Caption)", "r", "0 1")]
    [InlineData("r = f!Nope.Caption", "r", "730 ")]
    [InlineData("r = Module1.GF!Command1.Caption", "r", "0 c")]
    [InlineData("r = Form1!Command1.Caption", "r", "0 c")]
    [InlineData("r = o!Command1.Caption", "r", "0 c")]
    [InlineData("r = k.F!Caption", "r", "730 ")]
    [InlineData("r = ua(1).F!Command1.Caption", "r", "0 c")]
    [InlineData("r = u.C!a", "r", "0 kv")]
    [InlineData("r = v!Command1.Caption", "r", "0 c")]
    [InlineData("Select Case k.F!Text2.Text: Case \"t2\": r = \"hit\": End Select", "r", "0 hit")]
    [InlineData("Set c = f!Command1: c.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("Set c = fa(1)!Command1: c.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("Set c = k.F!Command1: c.Caption = \"x\"", "f.Command1.Caption", "0 x")]
    [InlineData("r = TypeOf k.F!Command1 Is CommandButton", "r", "0 True")]
    [InlineData("With k.F!Command1: .Caption = \"x\": End With", "f.Command1.Caption", "0 x")]
    [InlineData("f.List1.Font.Size = 14: Set f.Controls!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set fa(1)!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set f!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set Fm!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set Fm()!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set Forms(0)!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set k.F!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set ko.F!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set Module1.GF!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set o!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set u.F!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    [InlineData("f.List1.Font.Size = 14: Set ua(1).F!Text2.Font = f.List1.Font", "f.Text2.Font.Size", "0 13.5")]
    // #7617's rows, measured on SP6 on 2026-12-21, native and p-code.
    [InlineData("f.Label1.Tag = \"10\": v = 9: r = Form1.Controls!Label1.Tag < v", "r", "0 False")]
    [InlineData("f.Label1.Tag = \"10\": v = 9: Select Case f.Controls!Label1.Tag: Case Is > 9: r = 1: Case Else: r = 2: End Select", "r", "0 1")]
    public void A_bang_finds_the_control_VB6_finds(string statement, string shown, string expected) =>
        Run(statement, shown).Should().Equal(expected);

    private static List<string> Run(string statement, string shown)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, Form.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($"""
            Private Type T1
                F As Form
                C As Collection
            End Type
            Public GF As Form
            Public Function Fm() As Form
                Set Fm = Form1
            End Function
            Public Sub PutS(p)
                p = "x"
            End Sub
            Public Sub Cap(c As Control)
                c.Caption = "x"
            End Sub
            Public Sub Probe(me_ As Form1)
                Dim f As Form, g As Form1, o As Object, v, u As T1, fa(1) As Form, k As New K1, i As Integer
                Dim ua(1) As T1, ko As Object, c As Control, r, co As New Collection, e As Long
                Set f = me_: Set g = f: Set o = f: Set v = f: Set u.F = f: Set fa(1) = f: Set k.F = f: Set GF = f: Set ua(1).F = f
                Set ko = k: co.Add f.Command1, "a"
                Set k.C = New Collection: k.C.Add "kv", "a": Set u.C = k.C
                On Error GoTo Bad
                {statement}
                Set f = me_
                Debug.Print "0 " & {shown}
                Exit Sub
            Bad:
                e = Err.Number
                Set f = me_
                Debug.Print e & " " & {shown}
            End Sub
            """.ReplaceLineEndings("\r\n"));
        project.AddModule(module);
        var holder = new ModuleDefinition(project, "K1", ModuleKind.ClassModule);
        holder.UpdateCode("Public F As Form\r\nPublic C As Collection\r\n");
        project.AddModule(holder);

        var printed = new List<string>();
        var errors = new List<Exception>();
        void OnFaulted(VBWindowContext _, Exception e) => errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => errors.Add(e);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(form, cancel.Token, out _);
            Pump();
        }
        finally
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        errors.Should().BeEmpty();
        return printed;
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }
}
