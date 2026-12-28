using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// True, Null and a date stored in a member through an object (#8211), and a CommandButton's Value (#8000). Every row is VB6 SP6's,
/// native and p-code alike, under en-GB: docs/vb6-fidelity-oracle/true-null-and-a-date-into-a-member-through-an-object.md. Each
/// prints the error number, then what the member holds afterwards.
/// </summary>
public class ValuesThroughAnObjectTests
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
           Begin VB.ListBox List1
              Height          =   645
              Left            =   3000
              TabIndex        =   0
              Top             =   100
              Width           =   1200
           End
           Begin VB.ComboBox Combo1
              Height          =   315
              Left            =   3000
              TabIndex        =   1
              Text            =   "co"
              Top             =   900
              Width           =   1200
           End
           Begin VB.TextBox Text1
              Height          =   300
              Left            =   100
              TabIndex        =   2
              Text            =   "t"
              Top             =   100
              Width           =   900
           End
           Begin VB.CommandButton Command1
              Caption         =   "c"
              Height          =   400
              Left            =   1500
              TabIndex        =   3
              Top             =   100
              Width           =   900
           End
           Begin VB.Label Label1
              Caption         =   "l"
              Height          =   300
              Left            =   1500
              TabIndex        =   4
              Top             =   1500
              Width           =   900
           End
        End
        Attribute VB_Name = "Form1"
        Attribute VB_GlobalNameSpace = False
        Attribute VB_Creatable = False
        Attribute VB_PredeclaredId = True
        Attribute VB_Exposed = False
        Private mFS As String
        Private mClicks As Integer
        Private Sub Form_Load()
            Probe Me
        End Sub
        Private Sub Command1_Click()
            mClicks = mClicks + 1
        End Sub
        Public Property Get Clicks() As Integer
            Clicks = mClicks
        End Property
        Public Property Get FS() As String
            FS = mFS
        End Property
        Public Property Let FS(ByVal x As String)
            mFS = x
        End Property
        Public Sub FM(ByVal x As String)
            mFS = x
        End Sub
        """;

    private const string Class = """
        Public S As String
        Public T As Date
        Public I As Integer
        Public B As Boolean
        Public W As Variant
        Public Got As String
        Public Property Let P(ByVal x As String)
            Got = x
        End Property
        Public Property Let Q(ByVal i As String, ByVal x As String)
            Got = i & "," & x
        End Property
        Public Sub M(ByVal x As String)
            Got = x
        End Sub
        Public Sub MO(Optional ByVal x As String = "none")
            Got = x
        End Sub
        Public Sub MD(ByVal x As Date)
            Got = CStr(x)
        End Sub
        Public Sub MR(x As String)
            Got = x
        End Sub
        Public Sub OwnM(ByVal x As Variant)
            M x
        End Sub
        Public Sub MeM(ByVal x As Variant)
            Me.M x
        End Sub
        Public Sub OwnS(ByVal x As Variant)
            S = x
        End Sub
        Public Sub MeS(ByVal x As Variant)
            Me.S = x
        End Sub
        Public Sub OwnMD(ByVal x As Variant)
            MD x
        End Sub
        Public Sub AsObj(ByVal x As Variant)
            Dim o As Object
            Set o = Me
            o.M x
        End Sub
        """;

    // Null is 94 by the member's own type, and 13 through an object. What the member held stays.
    [AvaloniaTheory]
    [InlineData("k.S = x", "k.S", "94 s")]
    [InlineData("o.S = x", "k.S", "13 s")]
    [InlineData("v.S = x", "k.S", "13 s")]
    [InlineData("With o: .S = x: End With", "k.S", "13 s")]
    [InlineData("CallByName k, \"S\", VbLet, x", "k.S", "13 s")]
    [InlineData("k.I = x", "k.I", "94 3")]
    [InlineData("o.I = x", "k.I", "13 3")]
    [InlineData("o.B = x", "k.B", "13 False")]
    [InlineData("o.W = x", "IsNull(k.W)", "0 True")]
    [InlineData("k.P = x", "k.Got", "94 ")]
    [InlineData("o.P = x", "k.Got", "13 ")]
    [InlineData("o.Q(x) = \"z\"", "k.Got", "13 ")]
    [InlineData("o.Q(\"a\") = x", "k.Got", "13 ")]
    [InlineData("k.M x", "k.Got", "94 ")]
    [InlineData("o.M x", "k.Got", "13 ")]
    [InlineData("o.M x:=x", "k.Got", "13 ")]
    [InlineData("o.MO x", "k.Got", "13 ")]
    [InlineData("o.MR (x)", "k.Got", "13 ")]
    [InlineData("CallByName k, \"M\", VbMethod, x", "k.Got", "13 ")]
    [InlineData("CallByName k, \"P\", VbLet, x", "k.Got", "13 ")]
    [InlineData("k.OwnM x", "k.Got", "94 ")]
    [InlineData("o.OwnM x", "k.Got", "94 ")]
    [InlineData("o.MeM x", "k.Got", "94 ")]
    [InlineData("o.OwnS x", "k.S", "94 s")]
    [InlineData("o.MeS x", "k.S", "94 s")]
    [InlineData("k.AsObj x", "k.Got", "13 ")]
    [InlineData("o.AsObj x", "k.Got", "13 ")]
    [InlineData("Form1.FS = x", "Form1.FS", "94 ")]
    [InlineData("f.Tag = x", "f.Tag", "94 ")]
    [InlineData("fo.FS = x", "Form1.FS", "13 ")]
    [InlineData("fo.FM x", "Form1.FS", "13 ")]
    [InlineData("Form1.List1.AddItem x", "f.List1.List(f.List1.ListCount - 1)", "94 zero")]
    [InlineData("f.List1.AddItem x", "f.List1.List(f.List1.ListCount - 1)", "13 zero")]
    [InlineData("f!List1.AddItem x", "f.List1.List(f.List1.ListCount - 1)", "13 zero")]
    [InlineData("f.Controls(\"List1\").AddItem x", "f.List1.List(f.List1.ListCount - 1)", "13 zero")]
    [InlineData("Set c = f.List1: c.AddItem x", "f.List1.List(f.List1.ListCount - 1)", "13 zero")]
    [InlineData("Set lb = f.List1: lb.AddItem x", "f.List1.List(f.List1.ListCount - 1)", "94 zero")]
    [InlineData("CallByName f.List1, \"AddItem\", VbMethod, x", "f.List1.List(f.List1.ListCount - 1)", "13 zero")]
    [InlineData("Form1.List1.List(0) = x", "f.List1.List(0)", "94 zero")]
    [InlineData("f.List1.List(0) = x", "f.List1.List(0)", "13 zero")]
    [InlineData("Form1.List1.Selected(0) = x", "f.List1.Selected(0)", "94 False")]
    [InlineData("f.List1.Selected(0) = x", "f.List1.Selected(0)", "13 False")]
    [InlineData("Form1.List1.ItemData(0) = x", "f.List1.ItemData(0)", "94 0")]
    [InlineData("f.List1.ItemData(0) = x", "f.List1.ItemData(0)", "13 0")]
    [InlineData("Form1.Combo1.AddItem x", "f.Combo1.List(f.Combo1.ListCount - 1)", "94 zero")]
    [InlineData("f.Combo1.AddItem x", "f.Combo1.List(f.Combo1.ListCount - 1)", "13 zero")]
    [InlineData("Form1.Combo1.Text = x", "f.Combo1.Text", "94 co")]
    [InlineData("Set o = f.Combo1: o.Text = x", "f.Combo1.Text", "13 co")]
    [InlineData("f.Label1.Move x", "f.Label1.Left", "13 1500")]
    [InlineData("f.Label1.Move 10, x", "f.Label1.Left", "13 1500")]
    [InlineData("Set o = f.Label1: o.Move x", "f.Label1.Left", "13 1500")]
    [InlineData("CallByName f.Label1, \"Move\", VbMethod, x", "f.Label1.Left", "13 1500")]
    [InlineData("Form1.Move x", "(f.Width > 0)", "94 True")]
    [InlineData("f.Move x", "(f.Width > 0)", "94 True")]
    [InlineData("Form1.Move 10, x", "(f.Width > 0)", "13 True")]
    [InlineData("fo.Move x", "(f.Width > 0)", "13 True")]
    [InlineData("fo.Move 10, x", "(f.Width > 0)", "13 True")]
    public void Null_is_13_through_an_object_and_94_by_name(string statement, string shown, string expected) =>
        Printed("x = Null: " + statement, shown).Should().Equal(expected);

    // VB6's own controls and forms take a Boolean as a number. A module's String takes its word.
    [AvaloniaTheory]
    [InlineData("Form1.List1.AddItem True", "f.List1.List(f.List1.ListCount - 1)", "0 True")]
    [InlineData("f.List1.AddItem True", "f.List1.List(f.List1.ListCount - 1)", "0 -1")]
    [InlineData("f.List1.AddItem False", "f.List1.List(f.List1.ListCount - 1)", "0 0")]
    [InlineData("f.List1.AddItem \"True\"", "f.List1.List(f.List1.ListCount - 1)", "0 True")]
    [InlineData("f.List1.AddItem 5", "f.List1.List(f.List1.ListCount - 1)", "0 5")]
    [InlineData("Form1.List1.List(0) = True", "f.List1.List(0)", "0 True")]
    [InlineData("f.List1.List(0) = True", "f.List1.List(0)", "0 -1")]
    [InlineData("Set c = f.List1: c.AddItem True", "f.List1.List(f.List1.ListCount - 1)", "0 -1")]
    [InlineData("Set lb = f.List1: lb.AddItem True", "f.List1.List(f.List1.ListCount - 1)", "0 True")]
    [InlineData("CallByName f.List1, \"AddItem\", VbMethod, True", "f.List1.List(f.List1.ListCount - 1)", "0 -1")]
    [InlineData("Form1.Combo1.AddItem True", "f.Combo1.List(f.Combo1.ListCount - 1)", "0 True")]
    [InlineData("f.Combo1.AddItem True", "f.Combo1.List(f.Combo1.ListCount - 1)", "0 -1")]
    [InlineData("Set o = f.Combo1: o.List(0) = True", "f.Combo1.List(0)", "0 -1")]
    [InlineData("f.List1.Selected(0) = True", "f.List1.Selected(0)", "0 True")]
    [InlineData("f.List1.ItemData(0) = True", "f.List1.ItemData(0)", "0 -1")]
    [InlineData("k.S = True", "k.S", "0 True")]
    [InlineData("o.S = True", "k.S", "0 True")]
    [InlineData("o.P = True", "k.Got", "0 True")]
    [InlineData("o.M False", "k.Got", "0 False")]
    [InlineData("CallByName k, \"S\", VbLet, True", "k.S", "0 True")]
    [InlineData("fo.FS = True", "Form1.FS", "0 True")]
    [InlineData("o.I = True", "k.I", "0 -1")]
    public void True_through_an_object(string statement, string shown, string expected) => Printed(statement, shown).Should().Equal(expected);

    [AvaloniaTheory]
    [InlineData("\"1/2/2003\"", "0 01/02/2003", "0 01/02/2003")]
    [InlineData("\"1 Feb 2003\"", "0 01/02/2003", "0 01/02/2003")]
    [InlineData("\"12:30\"", "0 12:30:00", "0 12:30:00")]
    [InlineData("\"1.5\"", "0 01:05:00", "0 01:05:00")]
    [InlineData("\"7\"", "13 00:00:00", "0 06/01/1900")]
    [InlineData("\" 7 \"", "13 00:00:00", "0 06/01/1900")]
    [InlineData("\"36000\"", "13 00:00:00", "0 24/07/1998")]
    [InlineData("\"-5\"", "13 00:00:00", "0 25/12/1899")]
    [InlineData("\"1E3\"", "13 00:00:00", "0 26/09/1902")]
    [InlineData("\"\"", "13 00:00:00", "13 00:00:00")]
    [InlineData("\"abc\"", "13 00:00:00", "13 00:00:00")]
    [InlineData("\"1.2.2003\"", "13 00:00:00", "13 00:00:00")]
    [InlineData("7", "0 06/01/1900", "0 06/01/1900")]
    [InlineData("1.5", "0 31/12/1899 12:00:00", "0 31/12/1899 12:00:00")]
    [InlineData("True", "0 29/12/1899", "0 29/12/1899")]
    [InlineData("1E+20", "6 00:00:00", "13 00:00:00")]
    [InlineData("3000000#", "6 00:00:00", "13 00:00:00")]
    public void A_Date_member_takes_text_as_a_date_only_through_an_object(string value, string through, string byName)
    {
        Printed($"x = {value}: o.T = x", "k.T").Should().Equal(through);
        Printed($"x = {value}: CallByName k, \"T\", VbLet, x", "k.T").Should().Equal(through);
        Printed($"x = {value}: o.MD x", "IIf(k.Got = \"\", CDate(0), k.Got)").Should().Equal(through);
        Printed($"x = {value}: k.T = x", "k.T").Should().Equal(byName);
        Printed($"x = {value}: k.OwnMD x", "IIf(k.Got = \"\", CDate(0), k.Got)").Should().Equal(byName);
        Printed($"x = {value}: o.OwnMD x", "IIf(k.Got = \"\", CDate(0), k.Got)").Should().Equal(byName);
    }

    // #8000: anything but True does nothing, and Value reads False after every one.
    [AvaloniaTheory]
    [InlineData("False", "0 False 0")]
    [InlineData("0", "0 False 0")]
    [InlineData("Empty", "0 False 0")]
    [InlineData("\"False\"", "0 False 0")]
    [InlineData("True", "0 False 1")]
    [InlineData("1", "0 False 1")]
    [InlineData("\"True\"", "0 False 1")]
    [InlineData("Null", "94 False 0")]
    [InlineData("\"abc\"", "13 False 0")]
    public void A_CommandButtons_Value(string value, string expected)
    {
        Printed($"Form1.Command1.Value = {value}", "Form1.Command1.Value & \" \" & Form1.Clicks").Should().Equal(expected);
        Printed($"Set o = f.Command1: o.Value = {value}", "Form1.Command1.Value & \" \" & Form1.Clicks").Should().Equal(expected.Replace("94", "13"));
    }

    private static IReadOnlyList<string> Printed(string statement, string shown)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        var project = new ProjectDefinition(VBProjectType.EXE, "P1");
        var form = new FormDeserializer().Deserialize(project, Form.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($"""
            Public Sub Probe(me_ As Form1)
                Dim f As Form, o As Object, fo As Object, v As Variant, k As New K1, x As Variant, c As Control, e As Long, lb As ListBox
                Set f = me_: Set fo = me_: Set o = k: Set v = k
                Form1.List1.AddItem "zero": Form1.Combo1.AddItem "zero"
                k.S = "s": k.I = 3
                On Error Resume Next
                {statement}
                e = Err.Number
                On Error GoTo 0
                Debug.Print e & " " & {shown}
            End Sub
            """.ReplaceLineEndings("\r\n"));
        project.AddModule(module);
        var holder = new ModuleDefinition(project, "K1", ModuleKind.ClassModule);
        holder.UpdateCode(Class.ReplaceLineEndings("\r\n"));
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
