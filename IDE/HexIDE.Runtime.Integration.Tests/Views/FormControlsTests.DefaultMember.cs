using System;
using System.Collections.Generic;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

// A form's default member is its Controls (#9027). VB6 SP6's own answers, native code, each line in a program of its own on 2026-12-26: the
// oracle's "Me("Text1"), a form's default member".
public partial class FormControlsTests
{
    private const string Six = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           ClientHeight    =   4500
           ClientWidth     =   6000
           Begin VB.TextBox txtB
              Height          =   375
              Left            =   120
              Text            =   "two"
              Top             =   120
              Width           =   1215
           End
           Begin VB.Label lbl
              Caption         =   "cap0"
              Height          =   375
              Left            =   120
              Top             =   600
              Width           =   1215
           End
           Begin VB.OptionButton opt
              Caption         =   "o0"
              Height          =   375
              Index           =   0
              Left            =   120
              Top             =   1000
              Width           =   1215
           End
           Begin VB.OptionButton opt
              Caption         =   "o1"
              Height          =   375
              Index           =   1
              Left            =   120
              Top             =   1400
              Width           =   1215
           End
           Begin VB.Timer tmr
              Interval        =   0
              Left            =   3000
              Top             =   100
           End
           Begin VB.Menu mnuA
              Caption         =   "men"
           End
        End
        Attribute VB_Name = "Form1"

        """;

    private const string Declared = "Dim r As Variant, x As Object, k As Control, f As Form, said As String\r\n";

    [AvaloniaTheory]
    [InlineData("r = Me(\"txtB\").Text", 0, "two")]
    [InlineData("r = Me(\"txtB\")", 0, "two")]
    [InlineData("r = Me(\"TXTB\").Name", 0, "txtB")]
    [InlineData("Me(\"txtB\").Text = \"q\": r = txtB", 0, "q")]
    [InlineData("r = Form1(\"txtB\").Text", 0, "two")]
    [InlineData("Form1(\"txtB\").Text = \"f\": r = txtB", 0, "f")]
    [InlineData("r = Me(0).Name", 0, "txtB")]
    [InlineData("r = Me(1).Name", 0, "opt")]
    [InlineData("r = Me(\"nope\").Name", 730, "")]
    [InlineData("r = Me(99).Name", 9, "")]
    [InlineData("r = Me(-1).Name", 9, "")]
    [InlineData("Set k = Me(\"txtB\"): r = k.Name", 0, "txtB")]
    [InlineData("Set x = Me(\"opt\"): r = TypeName(x) & x.Count", 0, "Object2")]
    [InlineData("r = Me(\"opt\")(1).Caption", 0, "o1")]
    [InlineData("Me(\"opt\")(1).Caption = \"new\": r = opt(1).Caption", 0, "new")]
    [InlineData("r = TypeName(Me(\"txtB\"))", 0, "TextBox")]
    [InlineData("r = Me(\"txt\" & \"B\").Text", 0, "two")]
    [InlineData("Set f = Me: r = f(\"txtB\").Text", 0, "two")]
    [InlineData("Set f = Me: f(\"txtB\").Text = \"g\": r = txtB", 0, "g")]
    [InlineData("Set f = Me: f(\"txtB\") = \"h\": r = txtB", 0, "h")]
    [InlineData("Set x = Me: r = x(\"txtB\").Text", 0, "two")]
    [InlineData("Set x = Me: x(\"txtB\").Text = \"i\": r = txtB", 0, "i")]
    [InlineData("Set x = Me: x(\"txtB\") = \"j\": r = txtB", 0, "j")]
    [InlineData("Set x = Me: r = x(0).Name", 0, "txtB")]
    [InlineData("Set x = Me: r = x(\"nope\").Name", 730, "")]
    [InlineData("With Me(\"txtB\")\n.Text = \"w\": r = .Text\nEnd With", 0, "w")]
    [InlineData("Me(\"txtB\").Move 5, 5: r = txtB.Left", 0, "5")]
    [InlineData("r = Len(Me(\"txtB\"))", 0, "3")]
    [InlineData("r = Me(\"lbl\")", 0, "cap0")]
    [InlineData("r = Me(\"lbl\") & Me(\"txtB\")", 0, "cap0two")]
    [InlineData("r = Me(\"mnuA\").Caption", 0, "men")]
    [InlineData("Me(\"mnuA\").Checked = True: r = mnuA.Checked", 387, "False")]
    [InlineData("r = Me(\"tmr\").Interval", 0, "0")]
    [InlineData("r = Me.Controls(\"opt\")(0).Caption", 0, "o0")]
    [InlineData("r = Me(\"txtB\", 1).Name", 344, "")]
    [InlineData("r = Me().Name", 438, "")]
    [InlineData("Set x = Me: r = TypeName(x(\"opt\")) & x(\"opt\").Count", 0, "Object2")]
    [InlineData("Set x = Me: x(\"opt\")(0).Caption = \"late\": r = opt(0).Caption", 0, "late")]
    [InlineData("For Each k In Me: said = said & k.Name & \" \": Next", 0, " txtB opt opt tmr lbl mnuA")]
    [InlineData("Set x = Me: For Each k In x: said = said & k.Name & \" \": Next", 0, " txtB opt opt tmr lbl mnuA")]
    [InlineData("r = TypeName(Me.Controls) & \" \" & Me.Count", 0, "Object 6")]
    [InlineData("Set x = Me: r = x.Count", 0, "6")]
    [InlineData("r = Me.Controls(\"txtB\")", 0, "two")]
    [InlineData("Set x = Me.Controls: x(\"txtB\") = \"z\": r = txtB", 0, "z")]
    [InlineData("r = Me.Controls(\"txtB\") & \"!\"", 0, "two!")]
    [InlineData("r = Me.Controls(\"txtB\", 1).Name", 344, "")]
    [InlineData("r = Me(Null).Name", 13, "")]
    [InlineData("r = Me(\"\").Name", 728, "")]
    [InlineData("r = Me(\"1\").Name", 0, "opt")]
    [InlineData("r = Me(1.5).Name", 0, "opt")]
    [InlineData("r = Me(\"1e0\").Name", 0, "opt")]
    [InlineData("Dim i As Integer: i = 2: r = Me(i).Name", 0, "opt")]
    [InlineData("Me(\"txtB\").Text = Me(\"txtB\").Text & \"!\": r = txtB", 0, "two!")]
    [InlineData("r = Me(\"opt\", 1).Name", 0, "opt")]
    [InlineData("r = Me(\"opt\").Count & Me(\"opt\").LBound & Me(\"opt\").UBound", 0, "201")]
    [InlineData("r = Me(\"opt\")(5).Caption", 340, "")]
    [InlineData("r = Me(\"opt\")(\"1\").Caption", 0, "o1")]
    [InlineData("r = IsObject(Me(\"txtB\")) & (Me(\"txtB\") Is txtB)", 0, "TrueTrue")]
    [InlineData("r = TypeOf Me(\"txtB\") Is TextBox", 0, "True")]
    [InlineData("Dim g As Form1: Set g = Me: r = g(\"txtB\").Text", 0, "two")]
    [InlineData("r = Forms(0)(\"txtB\").Text", 0, "two")]
    [InlineData("Forms(0)(\"txtB\").Text = \"m\": r = txtB", 0, "m")]
    [InlineData("Forms(0)(\"txtB\") = \"n\": r = txtB", 0, "n")]
    [InlineData("Me(\"txtB\").Text = \"a\": Me(\"lbl\").Caption = Me(\"txtB\"): r = lbl", 0, "a")]
    [InlineData("Me(\"txtB\").Tag = 5: r = txtB.Tag", 0, "5")]
    [InlineData("r = Me.Controls.Count & Me.Count & Me.Controls.Item(\"txtB\").Name", 0, "66txtB")]
    [InlineData("r = UCase(Me(\"txtB\"))", 0, "TWO")]
    [InlineData("r = Me(\"txtB\") + Me(\"lbl\")", 0, "twocap0")]
    [InlineData("If Me(\"txtB\") = \"two\" Then r = \"yes\"", 0, "yes")]
    [InlineData("Dim i2 As Integer: For i2 = 0 To 1: r = r & Me(\"opt\")(i2).Caption: Next", 0, "o0o1")]
    [InlineData("Me(\"opt\")(0).Value = True: r = opt(0).Value", 0, "True")]
    [InlineData("Dim v As Variant: v = Me(\"txtB\"): r = TypeName(v) & v", 0, "Stringtwo")]
    [InlineData("Set r = Me(\"txtB\"): said = r.Name: r = \"\"", 0, " txtB")]
    [InlineData("Unload Me(\"opt\")(1)", 362, "")]
    [InlineData("Me(\"tmr\").Interval = 50: r = tmr.Interval", 0, "50")]
    [InlineData("Set f = Form1: r = f.Controls(\"txtB\").Name & f(0).Name", 0, "txtBtxtB")]
    [InlineData("r = CallByName(Me(\"txtB\"), \"Text\", VbGet)", 0, "two")]
    [InlineData("Dim c As New Collection: c.Add Me(\"txtB\"): r = TypeName(c(1))", 0, "TextBox")]
    [InlineData("r = Me((0)).Name", 0, "txtB")]
    [InlineData("r = Me(txtB).Name", 730, "")]
    [InlineData("txtB = \"lbl\": r = Me(txtB).Name", 0, "lbl")]
    [InlineData("With Me\nr = .Controls(\"txtB\")\nEnd With", 0, "two")]
    public void A_forms_controls_are_its_default_member(string line, int error, string given) =>
        Printed(Declared + "On Error Resume Next\r\n" + line + "\r\nDebug.Print Err.Number & \" \" & r & \" \" & said", Six)
            .Should().ContainSingle().Which.TrimEnd().Should().Be($"{error} {given}".TrimEnd());

    // Count is the form's by its bare name too, unless the program has one of its own (measured, #9027).
    [AvaloniaTheory]
    [InlineData("Debug.Print Count", " 6 ")]
    [InlineData("For i = 0 To Count - 1: said = said & Controls(i).Name & \" \": Next: Debug.Print said", "txtB opt opt tmr lbl mnuA ")]
    [InlineData("Dim Count As Integer: Count = Count + 1: Debug.Print Count", " 1 ")]
    [InlineData("Debug.Print TypeName(Count) & TypeName(Me.Count)", "IntegerInteger")]
    [InlineData("On Error Resume Next\r\nSet x = Me: x.Count = 5\r\nDebug.Print Err.Number & Err.Description", "383'Count' property is read-only")]
    public void A_bare_Count_is_the_forms(string line, string printed) =>
        Printed(Declared + "Dim i As Integer\r\n" + line, Six).Should().Equal(printed);

    [AvaloniaTheory]
    [InlineData("Count = Count + 1")]
    [InlineData("Count = 5")]
    [InlineData("Me.Count = 5")]
    public void A_value_given_to_Count_is_a_compile_error(string line)
    {
        var (printed, errors) = Run(line + "\r\nDebug.Print \"went on\"", Six);

        printed.Should().BeEmpty();
        errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>().Which.Message.Should().Contain("marked as restricted");
    }

    // VB6 knows the control only as an Object there, and doesn't compile a value given to it.
    [AvaloniaTheory]
    [InlineData("Me(\"txtB\") = \"z\": r = txtB")]
    [InlineData("Me(\"lbl\") = \"cap\": r = lbl.Caption")]
    [InlineData("Me.Controls(\"txtB\") = \"z\": r = txtB")]
    [InlineData("Form1(\"txtB\") = \"x\": r = txtB")]
    [InlineData("Dim g As Form1: Set g = Me: g(\"txtB\") = \"k\": r = txtB")]
    public void A_value_given_to_one_is_a_compile_error_where_VB6_knows_the_form(string line)
    {
        var (printed, errors) = Run(Declared + "On Error Resume Next\r\n" + line + "\r\nDebug.Print \"went on\"", Six);

        printed.Should().BeEmpty();
        errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>().Which.Message.Should().Contain("marked as restricted");
    }
}
