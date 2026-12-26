using System.Collections.Generic;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// <c>F1.Text1 = 5</c>, <c>T(1) = 5</c>, <c>k.o = 5</c> and <c>a(1) = 5</c> set the default member of the control they reach (#790). Every
/// expectation is what VB6 SP6 wrote, native code and p-code agreeing: the oracle's <i>A control set through its form, a field or an
/// array</i>.
/// </summary>
public class ControlDefaultThroughTests
{
    private const string Form = """
        VERSION 5.00
        Begin VB.Form F1
           Caption         =   "F1"
           ClientHeight    =   4000
           ClientLeft      =   60
           ClientTop       =   345
           ClientWidth     =   4800
           ScaleHeight     =   4000
           ScaleWidth      =   4800
           Begin VB.Shape Sh1
              Height          =   300
              Left            =   3000
              Top             =   600
              Width           =   300
           End
           Begin VB.Line Ln1
              X1              =   3000
              X2              =   3300
              Y1              =   1200
              Y2              =   1200
           End
           Begin VB.Frame Fr1
              Height          =   300
              Left            =   120
              Top             =   3000
              Width           =   1500
           End
           Begin VB.ListBox List1
              Height          =   300
              Left            =   120
              Top             =   3300
              Width           =   1500
           End
           Begin VB.CommandButton Cmd1
              Height          =   300
              Left            =   120
              Top             =   3500
              Width           =   1500
           End
           Begin VB.OptionButton Opt1
              Height          =   300
              Left            =   120
              Top             =   3700
              Width           =   1500
           End
           Begin VB.Timer Tm1
              Interval        =   5000
              Left            =   3000
              Top             =   100
           End
           Begin VB.HScrollBar H1
              Height          =   300
              Left            =   120
              Top             =   2600
              Width           =   1500
           End
           Begin VB.ComboBox Combo1
              Height          =   300
              Left            =   120
              Top             =   2200
              Width           =   1500
           End
           Begin VB.CheckBox Check1
              Height          =   300
              Left            =   120
              Top             =   1800
              Width           =   1500
           End
           Begin VB.Label Label1
              Height          =   300
              Left            =   120
              Top             =   1400
              Width           =   1500
           End
           Begin VB.TextBox T
              Height          =   300
              Index           =   1
              Left            =   120
              Top             =   1000
              Width           =   1500
           End
           Begin VB.TextBox T
              Height          =   300
              Index           =   0
              Left            =   120
              Top             =   600
              Width           =   1500
           End
           Begin VB.TextBox Text1
              Height          =   300
              Left            =   120
              Top             =   120
              Width           =   1500
           End
        End
        Attribute VB_Name = "F1"
        Attribute VB_GlobalNameSpace = False
        Attribute VB_Creatable = False
        Attribute VB_PredeclaredId = True
        Attribute VB_Exposed = False
        Public tv As TextBox
        Public ov As Object
        Private Sub Cmd1_Click()
        Text1.Text = "clicked"
        End Sub
        Private Sub Opt1_Click()
        Text1.Text = "clicked"
        End Sub
        Private Sub Check1_Click()
        Text1.Text = "clicked"
        End Sub

        """;

    private const string Class = """
        Public o As Object
        Public c As Control
        Public t As TextBox
        Public v As Variant
        Public Sub SetT(x)
        t = x
        End Sub
        Public Sub PutMe(x)
        Me.t = x
        End Sub

        """;

    private const string Module = """
        Public Type U1
        o As Object
        c As Control
        t As TextBox
        End Type
        Public Type U2
        a(2) As TextBox
        End Type
        Public Type U3
        d() As Object
        End Type
        Public Type U4
        f As F1
        End Type
        Public mv
        Public mo As Object
        Public mt As TextBox
        Public ma(2) As TextBox
        Sub BR(t As TextBox)
        t = 16
        End Sub

        """;

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    // Runs the statements as F1 loads, then prints the error's number, or what `shown` gives.
    private static (List<string> Printed, List<System.Exception> Errors) Run(string code, string shown, bool inForm)
    {
        var row = $"Public Sub Row()\n{code}\nEnd Sub\n";
        var load = "Private Sub Form_Load()\nOn Error Resume Next\n" + (inForm ? "Row" : "M.Row")
            + $"\nIf Err.Number Then Debug.Print \"error \" & Err.Number Else Debug.Print {shown}\nEnd Sub\n";
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project,
            (Form + (inForm ? row : "") + load).ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        foreach (var (name, kind, text) in new[] { ("M", ModuleKind.StandardModule, Module + (inForm ? "" : row)), ("K", ModuleKind.ClassModule, Class) })
        {
            var module = new ModuleDefinition(project, name, kind);
            module.UpdateCode(text.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }

        var printed = new List<string>();
        var errors = new List<System.Exception>();
        void OnFaulted(VBWindowContext _, System.Exception e) => errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => errors.Add(e);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out var window);
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        return (printed, errors);
    }

    [AvaloniaTheory]
    [InlineData("F1.Text1 = 5", "F1.Text1.Text", "5")]
    [InlineData("F1.Label1 = \"x\"", "F1.Label1.Caption", "x")]
    [InlineData("F1.Check1 = 1", "F1.Check1.Value", "1")]
    [InlineData("F1.Combo1 = \"k\"", "F1.Combo1.Text", "k")]
    [InlineData("F1.H1 = 3", "F1.H1.Value", "3")]
    [InlineData("With F1\n.Text1 = \"w\"\nEnd With", "F1.Text1.Text", "w")]
    [InlineData("Dim f As F1\nSet f = F1\nf.Text1 = 7", "F1.Text1.Text", "7")]
    [InlineData("Dim o As Object\nSet o = F1\no.Text1 = 8", "F1.Text1.Text", "8")]
    [InlineData("Dim t As TextBox\nSet t = F1.Text1\nt = 11", "F1.Text1.Text", "11")]
    [InlineData("Dim c As Control\nSet c = F1.Text1\nc = 12", "F1.Text1.Text", "12")]
    [InlineData("Dim c As Object\nSet c = F1.Text1\nc = 12", "F1.Text1.Text", "12")]
    [InlineData("F1.T(1) = 13", "F1.T(1).Text", "13")]
    [InlineData("Dim c As Control\nFor Each c In F1.Controls\nIf TypeOf c Is TextBox Then c = \"z\"\nNext", "F1.T(1).Text", "z")]
    [InlineData("F1.Text1 = Empty", "\"[\" & F1.Text1.Text & \"]\"", "[]")]
    [InlineData("F1.Text1 = Null", "F1.Text1.Text", "error 94")]
    [InlineData("F1.Label1 = \"from\"\nF1.Text1 = F1.Label1", "F1.Text1.Text", "from")]
    [InlineData("F1.T(9) = 1", "F1.T(1).Text", "error 340")]
    [InlineData("F1.T(\"1\") = 3", "F1.T(1).Text", "3")]
    [InlineData("F1.T(0.6) = 4", "F1.T(1).Text", "4")]
    [InlineData("Dim o As Object\nSet o = F1\no.T(1) = 5", "F1.T(1).Text", "5")]
    [InlineData("Dim o As Object\nSet o = F1\no.T(9) = 5", "F1.T(1).Text", "error 340")]
    [InlineData("Dim f As Form\nSet f = F1\nf.T(1) = 6", "F1.T(1).Text", "6")]
    [InlineData("Dim f As Form\nSet f = F1\nf.Text1 = 7", "F1.Text1.Text", "7")]
    [InlineData("Dim v\nSet v = F1\nv.Text1 = 8", "F1.Text1.Text", "8")]
    [InlineData("Dim v\nSet v = F1\nv.T(1) = 9", "F1.T(1).Text", "9")]
    [InlineData("With F1\n.T(1) = 10\nEnd With", "F1.T(1).Text", "10")]
    [InlineData("F1.T(1) = Null", "F1.T(1).Text", "error 94")]
    [InlineData("Dim n As Object\nF1.Text1 = n", "F1.Text1.Text", "error 91")]
    [InlineData("F1.Check1 = \"q\"", "F1.Check1.Value", "error 13")]
    [InlineData("F1.Check1 = 9", "F1.Check1.Value", "error 380")]
    [InlineData("F1.H1 = 70000", "F1.H1.Value", "error 6")]
    [InlineData("Dim o As Object\nSet o = F1\no.Check1 = 9", "F1.Check1.Value", "error 380")]
    [InlineData("Dim o As Object\nSet o = F1\no.Text1 = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim k1 As New K\nSet k1.o = F1.Text1\nk1.o = 20", "F1.Text1.Text", "20")]
    [InlineData("Dim k1 As New K\nSet k1.c = F1.Text1\nk1.c = 21", "F1.Text1.Text", "21")]
    [InlineData("Dim k1 As New K\nSet k1.t = F1.Text1\nk1.t = 22", "F1.Text1.Text", "22")]
    [InlineData("Dim k1 As New K\nk1.t = 24", "F1.Text1.Text", "error 91")]
    [InlineData("Dim k1 As New K\nk1.o = 25", "F1.Text1.Text", "error 91")]
    [InlineData("Dim u As U1\nSet u.o = F1.Text1\nu.o = 26", "F1.Text1.Text", "26")]
    [InlineData("Dim u As U1\nSet u.c = F1.Text1\nu.c = 27", "F1.Text1.Text", "27")]
    [InlineData("Dim u As U1\nSet u.t = F1.Text1\nu.t = 28", "F1.Text1.Text", "28")]
    [InlineData("Dim u As U1\nu.t = 29", "F1.Text1.Text", "error 91")]
    [InlineData("Dim a(2) As Object\nSet a(1) = F1.Text1\na(1) = 30", "F1.Text1.Text", "30")]
    [InlineData("Dim a(2) As Control\nSet a(1) = F1.Text1\na(1) = 31", "F1.Text1.Text", "31")]
    [InlineData("Dim a(2) As TextBox\nSet a(1) = F1.Text1\na(1) = 32", "F1.Text1.Text", "32")]
    [InlineData("Dim a(2) As TextBox\na(1) = 33", "F1.Text1.Text", "error 91")]
    [InlineData("F1.Controls.Item(\"Text1\") = 35", "F1.Text1.Text", "35")]
    [InlineData("F1!Text1 = 37", "F1.Text1.Text", "37")]
    [InlineData("F1.T(1).Text = \"el\"\nF1.Text1 = F1.T(1)", "F1.Text1.Text", "el")]
    [InlineData("F1.T(1).Text = \"ab\"\nF1.T(1) = F1.T(1) & \"x\"", "F1.T(1).Text", "abx")]
    [InlineData("Let F1.Text1 = 41", "F1.Text1.Text", "41")]
    [InlineData("Let F1.T(1) = 42", "F1.T(1).Text", "42")]
    [InlineData("F1.Text1 = True", "F1.Text1.Text", "True")]
    [InlineData("F1.Opt1 = True", "F1.Opt1.Value", "True")]
    [InlineData("F1.Tm1 = False", "F1.Tm1.Enabled", "False")]
    [InlineData("F1.List1.AddItem \"a\"\nF1.List1.AddItem \"b\"\nF1.List1 = \"b\"", "F1.List1.ListIndex", "1")]
    [InlineData("F1.Fr1 = \"fr\"", "F1.Fr1.Caption", "fr")]
    [InlineData("Dim f As Form\nSet f = F1\nf.Text1 = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim f As Form\nSet f = F1\nf.T(1) = Null", "F1.T(1).Text", "error 13")]
    [InlineData("Dim o As Object\nSet o = F1\no.T(1) = Null", "F1.T(1).Text", "error 13")]
    [InlineData("Dim v\nSet v = F1\nv.Text1 = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim k1 As New K\nSet k1.o = F1.Text1\nk1.o = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim k1 As New K\nSet k1.c = F1.Text1\nk1.c = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim k1 As New K\nSet k1.t = F1.Text1\nk1.t = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim a(2) As Object\nSet a(1) = F1.Text1\na(1) = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim a(2) As Control\nSet a(1) = F1.Text1\na(1) = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim a(2) As TextBox\nSet a(1) = F1.Text1\na(1) = Null", "F1.Text1.Text", "error 94")]
    [InlineData("Dim o As Object\nSet o = F1.Text1\no = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim c As Control\nSet c = F1.Text1\nc = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim t As TextBox\nSet t = F1.Text1\nt = Null", "F1.Text1.Text", "error 94")]
    [InlineData("Dim a(2) As Object\nSet a(1) = New K\na(1) = 5", "F1.Text1.Text", "error 438")]
    [InlineData("Dim a(2) As Object\nSet a(1) = New Collection\na(1) = 6", "F1.Text1.Text", "error 438")]
    [InlineData("Dim a(2) As Object\na(1) = 7", "F1.Text1.Text", "error 91")]
    [InlineData("Dim a(2) As Control\na(1) = 8", "F1.Text1.Text", "error 91")]
    [InlineData("Dim a(2) As Object\nSet a(1) = F1\na(1) = 9", "F1.Text1.Text", "error 438")]
    [InlineData("Dim o As Object\nSet o = F1.T\no(1) = 10", "F1.T(1).Text", "10")]
    [InlineData("Dim o As Object\nSet o = F1.T\no(9) = 11", "F1.T(1).Text", "error 340")]
    [InlineData("Dim o As Object\nSet o = F1.T\no.Item(1) = 12", "F1.T(1).Text", "12")]
    [InlineData("F1.T.Item(1) = 13", "F1.T(1).Text", "13")]
    [InlineData("Dim o As Object\nSet o = F1\no.Controls(\"Text1\") = 14", "F1.Text1.Text", "14")]
    [InlineData("Dim o As Object\nSet o = F1\no.Controls.Item(\"Text1\") = 15", "F1.Text1.Text", "15")]
    [InlineData("F1.Controls.Item(\"Text1\") = Null", "F1.Text1.Text", "error 13")]
    [InlineData("F1.Controls.Item(\"Nope\") = 1", "F1.Text1.Text", "error 730")]
    [InlineData("Dim a(2, 2) As TextBox\nSet a(1, 1) = F1.Text1\na(1, 1) = 16", "F1.Text1.Text", "16")]
    [InlineData("Dim a() As TextBox\nReDim a(2)\nSet a(1) = F1.Text1\na(1) = 17", "F1.Text1.Text", "17")]
    [InlineData("Dim a() As Object\nReDim a(2)\nSet a(1) = F1.Text1\na(1) = 18\nIf a(1) Is F1.Text1 Then F1.Text1.Text = F1.Text1.Text & \" same\"", "F1.Text1.Text", "18 same")]
    [InlineData("Dim a(2)\nF1.Text1.Text = \"was\"\nSet a(1) = F1.Text1\na(1) = 19\nF1.Text1.Text = F1.Text1.Text & TypeName(a(1))", "F1.Text1.Text", "wasInteger")]
    [InlineData("Dim a(2) As Object\na(9) = 20", "F1.Text1.Text", "error 9")]
    [InlineData("Dim k1 As New K, o As Object\nSet k1.t = F1.Text1\nSet o = k1\no.t = 23", "F1.Text1.Text", "23")]
    [InlineData("Dim k1 As New K, o As Object\nSet k1.t = F1.Text1\nSet o = k1\no.t = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim o As Object\nSet o = F1\no.T(1, 2) = 25", "F1.T(1).Text", "error 450")]
    [InlineData("Dim o As Object\nSet o = F1\no.T = 27", "F1.T(1).Text", "error 450")]
    [InlineData("F1.Sh1 = 3", "F1.Sh1.Shape", "3")]
    [InlineData("Dim o As Object\nSet o = F1\no.Sh1 = 4", "F1.Sh1.Shape", "4")]
    [InlineData("F1.Ln1 = False", "F1.Ln1.Visible", "False")]
    [InlineData("Dim o As Object\nSet o = F1\no.Ln1 = False", "F1.Ln1.Visible", "False")]
    [InlineData("F1.Text1.Text = F1.Ln1.Visible\nF1.Ln1 = False\nF1.Text1.Text = F1.Text1.Text & F1.Ln1.Visible", "F1.Text1.Text", "TrueFalse")]
    [InlineData("Dim s As Shape\nSet s = F1.Sh1\ns = 2", "F1.Sh1.Shape", "2")]
    [InlineData("Dim l As Line\nSet l = F1.Ln1\nl = False", "F1.Ln1.Visible", "False")]
    [InlineData("F1.Sh1 = Null", "F1.Sh1.Shape", "error 94")]
    [InlineData("F1.Sh1 = 9", "F1.Sh1.Shape", "error 380")]
    [InlineData("F1.Text1.Text = \"no\"\nF1.Cmd1 = True", "F1.Text1.Text & F1.Cmd1.Value", "clickedFalse")]
    [InlineData("F1.Text1.Text = \"no\"\nF1.Cmd1.Value = True", "F1.Text1.Text & F1.Cmd1.Value", "clickedFalse")]
    [InlineData("F1.Text1.Text = \"no\"\nF1.Opt1 = True", "F1.Text1.Text & F1.Opt1.Value", "clickedTrue")]
    [InlineData("F1.Text1.Text = \"no\"\nF1.Check1 = 1", "F1.Text1.Text & F1.Check1.Value", "clicked1")]
    [InlineData("Set F1.tv = F1.Text1\nF1.tv = 5", "F1.Text1.Text", "5")]
    [InlineData("Set F1.tv = F1.Text1\nF1.tv = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Set F1.ov = F1.Text1\nF1.ov = 6", "F1.Text1.Text", "6")]
    [InlineData("Dim k1 As New K\nSet k1.t = F1.Text1\nk1.SetT 8", "F1.Text1.Text", "8")]
    [InlineData("Dim k1 As New K\nSet k1.t = F1.Text1\nk1.PutMe Null", "F1.Text1.Text", "error 13")]
    [InlineData("Set mt = F1.Text1\nmt = Null", "F1.Text1.Text", "error 94")]
    [InlineData("Set mt = F1.Text1\nM.mt = 9", "F1.Text1.Text", "9")]
    [InlineData("Set mt = F1.Text1\nM.mt = Null", "F1.Text1.Text", "error 94")]
    [InlineData("Set ma(1) = F1.Text1\nM.ma(1) = 10", "F1.Text1.Text", "10")]
    [InlineData("Set ma(1) = F1.Text1\nma(1) = 11", "F1.Text1.Text", "11")]
    [InlineData("Dim u As U2\nSet u.a(1) = F1.Text1\nu.a(1) = 12", "F1.Text1.Text", "12")]
    [InlineData("Dim u As U2\nSet u.a(1) = F1.Text1\nu.a(1) = Null", "F1.Text1.Text", "error 94")]
    [InlineData("Dim u As U1\nSet u.t = F1.Text1\nu.t = Null", "F1.Text1.Text", "error 94")]
    [InlineData("Dim u As U1\nSet u.o = F1.Text1\nu.o = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim u As U1\nSet u.c = F1.Label1\nu.c = \"lb\"", "F1.Label1.Caption", "lb")]
    [InlineData("Dim u As U1\nSet u.o = F1.Check1\nu.o = 1", "F1.Check1.Value", "1")]
    [InlineData("Dim ua(2) As U1\nSet ua(1).t = F1.Text1\nua(1).t = 13", "F1.Text1.Text", "13")]
    [InlineData("Dim a(2) As Control\nSet a(1) = F1.Label1\na(1) = 14", "F1.Label1.Caption", "14")]
    [InlineData("Dim a(2) As TextBox, b(2) As TextBox\nSet a(1) = F1.Text1\nSet b(1) = F1.T(1)\nb(1).Text = \"bb\"\na(1) = b(1)", "F1.Text1.Text & (F1.T(1) = \"bb\")", "bbTrue")]
    [InlineData("Dim a(2) As Object\nSet a(1) = F1.Text1\nF1.T(1).Text = \"cc\"\na(1) = F1.T(1)", "F1.Text1.Text", "cc")]
    [InlineData("BR F1.Text1", "F1.Text1.Text", "16")]
    [InlineData("Dim a(2) As TextBox\nSet a(1) = F1.Text1\nBR a(1)", "F1.Text1.Text", "16")]
    [InlineData("Dim a(1) As Object, c\nSet a(0) = F1.Text1\nSet a(1) = F1.T(1)\nFor Each c In a\nc.Text = \"e\"\nNext\na(1) = 17", "F1.Text1.Text & F1.T(1).Text", "e17")]
    [InlineData("Dim a(1) As TextBox\nSet a(0) = F1.Text1\nSet a(1) = F1.T(1)\na(1).Text = \"q\"\na(0) = a(1) & \"x\"", "F1.Text1.Text", "qx")]
    [InlineData("F1.Text1.Text = \"was\"\nSet mv = F1.Text1\nM.mv = 5", "F1.Text1.Text & TypeName(mv)", "wasInteger")]
    [InlineData("Set mo = F1.Text1\nM.mo = 6", "F1.Text1.Text", "6")]
    [InlineData("Set mo = F1.Text1\nM.mo = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Set mt = Nothing\nM.mt = 7", "F1.Text1.Text", "error 91")]
    [InlineData("Set mo = Nothing\nM.mo = 7", "F1.Text1.Text", "error 91")]
    [InlineData("Set mo = New K\nM.mo = 8", "F1.Text1.Text", "error 438")]
    [InlineData("Set mt = F1.Text1\nP.mt = 9", "F1.Text1.Text", "9")]
    [InlineData("Set mt = F1.Text1\nP.M.mt = 10", "F1.Text1.Text", "10")]
    [InlineData("Dim u As U2\nu.a(1) = 11", "F1.Text1.Text", "error 91")]
    [InlineData("Dim u As U3\nReDim u.d(2)\nSet u.d(1) = F1.Text1\nu.d(1) = 12", "F1.Text1.Text", "12")]
    [InlineData("Dim u As U3\nReDim u.d(2)\nSet u.d(1) = F1.Text1\nu.d(1) = Null", "F1.Text1.Text", "error 13")]
    [InlineData("Dim a(2) As Object, v\nSet a(1) = F1.Text1\nv = a\nv(1) = 13", "F1.Text1.Text", "13")]
    [InlineData("Dim a(2) As TextBox, v\nSet a(1) = F1.Text1\nv = a\nv(1) = 14", "F1.Text1.Text", "14")]
    [InlineData("Dim a(2) As Object, v(1)\nSet a(1) = F1.Text1\nv(0) = a\nv(0)(1) = 15", "F1.Text1.Text", "15")]
    [InlineData("Erase ma\nM.ma(1) = 16", "F1.Text1.Text", "error 91")]
    [InlineData("Set ma(1) = F1.Text1\nM.ma(1) = Null", "F1.Text1.Text", "error 94")]
    [InlineData("Static sa(2) As TextBox\nSet sa(1) = F1.Text1\nsa(1) = 17", "F1.Text1.Text", "17")]
    [InlineData("Dim a(2) As Shape\nSet a(1) = F1.Sh1\na(1) = 2", "F1.Sh1.Shape", "2")]
    [InlineData("Dim a(2) As F1\nSet a(1) = F1\na(1).Text1 = 18", "F1.Text1.Text", "18")]
    [InlineData("Dim a(2) As F1\nSet a(1) = F1\na(1).T(1) = 19", "F1.T(1).Text", "19")]
    [InlineData("Dim u As U4\nSet u.f = F1\nu.f.Text1 = 20", "F1.Text1.Text", "20")]
    [InlineData("Dim u As U4\nSet u.f = F1\nu.f.T(1) = 21", "F1.T(1).Text", "21")]
    [InlineData("Dim k1 As New K\nSet k1.o = F1\nk1.o.Text1 = 22", "F1.Text1.Text", "22")]
    [InlineData("Dim k1 As New K\nSet k1.o = F1\nk1.o.T(1) = 23", "F1.T(1).Text", "23")]
    [InlineData("F1.Text1.Parent.Text1 = 24", "F1.Text1.Text", "24")]
    [InlineData("Forms(0).Text1 = 25", "F1.Text1.Text", "25")]
    [InlineData("Forms(0).T(1) = 26", "F1.T(1).Text", "26")]
    public void From_a_module(string code, string shown, string expected)
    {
        var (printed, errors) = Run(code, shown, inForm: false);

        errors.Should().BeEmpty();
        printed.ConvertAll(line => line.Trim()).Should().Equal(expected);
    }

    [AvaloniaTheory]
    [InlineData("Me.Text1 = 9", "F1.Text1.Text", "9")]
    [InlineData("Text1 = 10", "F1.Text1.Text", "10")]
    [InlineData("T(1) = 13", "F1.T(1).Text", "13")]
    [InlineData("T(9) = 1", "F1.T(1).Text", "error 340")]
    [InlineData("Me.T(1) = 2", "F1.T(1).Text", "2")]
    [InlineData("T(1) = Null", "F1.T(1).Text", "error 94")]
    [InlineData("T(1).Text = \"4\"\nT(1) = T(1) + 1", "F1.T(1).Text", "5")]
    [InlineData("Sh1 = 5", "F1.Sh1.Shape", "5")]
    [InlineData("Text1 = Null", "F1.Text1.Text", "error 94")]
    [InlineData("Ln1 = False", "F1.Ln1.Visible", "False")]
    [InlineData("Set tv = Text1\ntv = 7", "F1.Text1.Text", "7")]
    [InlineData("Set tv = Text1\ntv = Null", "F1.Text1.Text", "error 94")]
    [InlineData("Set Me.tv = Text1\nMe.tv = Null", "F1.Text1.Text", "error 13")]
    public void From_the_form_itself(string code, string shown, string expected)
    {
        var (printed, errors) = Run(code, shown, inForm: true);

        errors.Should().BeEmpty();
        printed.ConvertAll(line => line.Trim()).Should().Equal(expected);
    }

    // VB6 won't compile these. HexIDE stops on the statement with the same words.
    [AvaloniaTheory]
    [InlineData("F1.T = 26", "Argument not optional")]
    [InlineData("F1.T(1, 2) = 24", "Wrong number of arguments or invalid property assignment")]
    [InlineData("F1.Text1(1) = 28", "Can't assign to read-only property")]
    public void What_VB6_will_not_compile(string code, string message)
    {
        var (printed, errors) = Run(code, "\"ran\"", inForm: false);

        printed.Should().BeEmpty();
        errors.Should().ContainSingle().Which.Message.Should().Contain(message);
    }
}
