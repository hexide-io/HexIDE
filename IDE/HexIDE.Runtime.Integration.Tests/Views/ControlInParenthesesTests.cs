using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A control or a form in parentheses (#8155). VB6 reads its default member there, but what a call hands back in a Variant goes on
/// as it is: VB6 SP6, native and p-code, in docs/vb6-fidelity-oracle/what-parentheses-give-of-an-object.md.
/// </summary>
public class ControlInParenthesesTests
{
    private const string Declarations = """
        Private Type TT
        V As Variant
        End Type
        Private Type T2
        I As TT
        End Type
        Public PV
        Public PO As Object
        """;

    private const string Procedures = """
        Private Sub U(a)
        If IsObject(a) Then Debug.Print ">obj " & TypeName(a) Else Debug.Print ">" & TypeName(a) & ":" & a
        End Sub
        Public Sub Shown(a)
        U a
        End Sub
        Private Sub S(a As String)
        Debug.Print ">" & a
        End Sub
        Private Sub O(a As Object)
        Debug.Print ">obj " & TypeName(a)
        End Sub
        Private Sub PA(ParamArray a())
        U a(0)
        End Sub
        Private Sub PE(ParamArray a())
        U (a(0))
        End Sub
        Private Sub QV(ByVal p)
        U (p)
        End Sub
        Private Sub QT(p As TextBox)
        U (p)
        End Sub
        Private Function FT() As TextBox
        Set FT = Text1
        End Function
        Private Function FObj() As Object
        Set FObj = Text1
        End Function
        Private Function FV()
        Set FV = Text1
        End Function
        Private Function FVN(n)
        Set FVN = Text1
        End Function
        """;

    private static string Printed(string body)
    {
        var run = MDIChildRuntimeTests.Run("Load Form1\nForm1.Go", """
            Begin VB.PictureBox Picture1
               Height = 300
               Width = 900
            End
            Begin VB.Timer Timer1
               Interval = 5000
            End
            Begin VB.HScrollBar HScroll1
               Height = 300
               Width = 900
            End
            Begin VB.CheckBox Check1
               Height = 300
               Value = 1
               Width = 900
            End
            Begin VB.Label Label1
               Caption = "lab"
               Height = 300
               Width = 900
            End
            Begin VB.TextBox Text2
               Height = 300
               Index = 0
               Text = "two"
               Width = 900
            End
            Begin VB.TextBox Text1
               Height = 300
               Text = "still"
               Width = 900
            End
            """, ordinaryForm: true, form1Declarations: Declarations, form1Events: $"{Procedures}\nPublic Sub Go()\nOn Error Resume Next\n{body}\nIf Err.Number Then Debug.Print \">err \" & Err.Number\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        return string.Join(" / ", run.Log.Where(line => line.StartsWith('>')).Select(line => line[1..]));
    }

    [AvaloniaTheory]
    [InlineData("U (Text1)", "String:still")]
    [InlineData("U (Me.Text1)", "String:still")]
    [InlineData("U (Text2(0))", "String:two")]
    [InlineData("U (Me.Text2(0))", "String:two")]
    [InlineData("U (Me!Text1)", "String:still")]
    [InlineData("Call U((Text1))", "String:still")]
    [InlineData("U ((Text1))", "String:still")]
    [InlineData("U a:=(Text1)", "String:still")]
    [InlineData("With Me\nU (.Text1)\nEnd With", "String:still")]
    [InlineData("S (Text1)", "still")]
    [InlineData("PA (Text1)", "String:still")]
    [InlineData("U (Label1)", "String:lab")]
    [InlineData("U (Check1)", "Integer:1")]
    [InlineData("U (HScroll1)", "Integer:0")]
    [InlineData("U (Timer1)", "Boolean:True")]
    [InlineData("U (Picture1)", "Long:0")]
    [InlineData("U (Text1.Font)", "String:MS Sans Serif")]
    public void A_control_by_its_name_is_its_value(string body, string printed) => Printed(body).Should().Be(printed);

    [AvaloniaTheory]
    [InlineData("Dim t As TextBox\nSet t = Text1\nU (t)")]
    [InlineData("Dim t As Control\nSet t = Text1\nU (t)")]
    [InlineData("Dim t As Object\nSet t = Text1\nU (t)")]
    [InlineData("Dim t\nSet t = Text1\nU (t)")]
    [InlineData("Dim t\nSet t = Text1\nU ((t))")]
    [InlineData("Set zz = Text1\nU (zz)")]
    [InlineData("Dim t\nFor Each t In Controls\nIf t.Name = \"Text1\" Then U (t)\nNext")]
    [InlineData("Dim c(1) As Object\nSet c(1) = Text1\nU (c(1))")]
    [InlineData("Dim c(1)\nSet c(1) = Text1\nU (c(1))")]
    [InlineData("Dim v, w\nw = Array(Text1, 1)\nSet w(0) = Text1\nv = Array(w)\nU (v(0)(0))")]
    [InlineData("Dim c As TT\nSet c.V = Text1\nU (c.V)")]
    [InlineData("Dim c(1) As TT\nSet c(1).V = Text1\nU (c(1).V)")]
    [InlineData("Dim c As T2\nSet c.I.V = Text1\nU (c.I.V)")]
    [InlineData("Dim c As TT\nSet c.V = Text1\nWith c\nU (.V)\nEnd With")]
    [InlineData("QV Text1")]
    [InlineData("QT Text1")]
    [InlineData("PE Text1")]
    [InlineData("U (FT())")]
    [InlineData("U (FObj())")]
    [InlineData("Set PO = Text1\nU (Me.PO)")]
    [InlineData("Set PV = Text1\nU (PV)")]
    public void So_is_one_a_variable_or_a_typed_call_holds(string body) => Printed(body).Should().Be("String:still");

    [AvaloniaTheory]
    [InlineData("U (Controls(\"Text1\"))")]
    [InlineData("U (Me.Controls(\"Text1\"))")]
    [InlineData("Dim c As Object\nSet c = Controls\nU (c(\"Text1\"))")]
    [InlineData("Dim c As Object\nSet c = Me\nU (c.Text1)")]
    [InlineData("Dim c As New Collection\nc.Add Text1\nU (c(1))")]
    [InlineData("Dim c As New Collection\nc.Add Text1\nU ((c(1)))")]
    [InlineData("Dim c As New Collection\nc.Add Text1\nU (c.Item(1))")]
    [InlineData("Dim c As New Collection\nc.Add Text1, \"k\"\nU (c!k)")]
    [InlineData("Dim c As New Collection\nc.Add Text1\nWith c\nU (.Item(1))\nEnd With")]
    [InlineData("Dim c As New Collection, d As New Collection\nd.Add Text1\nc.Add d\nU (c(1).Item(1))")]
    [InlineData("U (FV())")]
    [InlineData("U (FVN(1))")]
    [InlineData("Set PV = Text1\nU (Me.PV)")]
    [InlineData("U (IIf(True, Text1, 0))")]
    [InlineData("U (Choose(1, Text1))")]
    [InlineData("U (CVar(Text1))")]
    [InlineData("U (CallByName(Me, \"Text1\", VbGet))")]
    [InlineData("O (FV())")]
    [InlineData("Dim c As New Collection\nc.Add Text1\nc.Add (c(1))\nU c(2)")]
    [InlineData("Dim v\nSet v = (Controls(\"Text1\"))\nU v")]
    [InlineData("Dim v, t\nSet t = Text1\nSet v = (t)\nU v")]
    [InlineData("Dim v, t(1)\nSet t(1) = Text1\nSet v = (t(1))\nU v")]
    public void What_a_call_hands_back_in_a_Variant_goes_on(string body) => Printed(body).Should().Be("obj TextBox");

    [AvaloniaTheory]
    [InlineData("Debug.Print \">\" & TypeName((Text1))", "String")]
    [InlineData("Debug.Print \">\" & IsObject((Text1))", "False")]
    [InlineData("Debug.Print \">\" & VarType((Text1))", "8")]
    [InlineData("Dim c As New Collection\nc.Add Text1\nDebug.Print \">\" & TypeName((c(1)))", "TextBox")]
    [InlineData("Dim v\nv = Array((Text1))\nU v(0)", "String:still")]
    [InlineData("Dim v\nv = (Text1)\nU v", "String:still")]
    [InlineData("Dim c As New Collection\nc.Add (Text1)\nU c(1)", "String:still")]
    [InlineData("Dim t, c As New Collection\nSet t = Text1\nc.Add (t)\nU c(1)", "String:still")]
    [InlineData("Dim t\nSet t = Text1\nDebug.Print \">\" & ((t) Is Text1)", "True")]
    [InlineData("Text1 = (Text2(0))\nU Text1.Text", "String:two")]
    [InlineData("Debug.Print \">\" & (Text1) & \"!\"", "still!")]
    [InlineData("Dim t As TextBox\nU (t)", "err 91")]
    [InlineData("Dim t As TextBox\nDebug.Print \">\" & TypeName((t))", "err 91")]
    [InlineData("Dim c As New Collection\nc.Add Nothing\nU (c(1))", "obj Nothing")]
    [InlineData("Dim v, t As Object\nSet t = Text1\nSet v = (t)", "err 424")]
    [InlineData("Dim t As Object\nSet t = Text1\nO (t)", "err 424")]
    [InlineData("U (Screen)", "err 438")]
    [InlineData("U (App)", "err 438")]
    [InlineData("U (Controls)", "err 450")]
    [InlineData("U (Forms)", "err 450")]
    public void It_is_the_same_wherever_they_are(string body, string printed) => Printed(body).Should().Be(printed);

    // A form's default member is its Controls.
    [AvaloniaTheory]
    [InlineData("U (Me)", "obj Object")]
    [InlineData("U (Form1)", "obj Object")]
    [InlineData("Dim f As Form\nSet f = Me\nU (f)", "obj Object")]
    [InlineData("Dim f As Form1\nSet f = Me\nU (f)", "obj Object")]
    [InlineData("U (Text1.Parent)", "obj Object")]
    [InlineData("O (Me)", "obj Object")]
    [InlineData("Dim v\nSet v = (Me)\nDebug.Print \">\" & v.Count & v(\"Text1\").Text", "7still")]
    [InlineData("Debug.Print \">\" & TypeName((Me))", "Object")]
    [InlineData("S (Me)", "err 450")]
    [InlineData("Dim f As Object\nSet f = Me\nU (f)", "err 450")]
    [InlineData("Dim f\nSet f = Me\nU (f)", "err 450")]
    [InlineData("U (Text1.Container)", "err 450")]
    [InlineData("Dim c As New Collection\nc.Add Me\nU (c(1))", "obj Form1")]
    [InlineData("U (Forms(0))", "obj Form1")]
    public void A_form_is_its_controls(string body, string printed) => Printed(body).Should().Be(printed);

    // Through As Form a form's own Sub is found as the program runs, so an object in a Variant goes on, as in every late-bound call. An
    // object variable gives its value. Measured with a class for the object, and it's the same for a UserControl's own Sub.
    [AvaloniaTheory]
    [InlineData("Dim f As Form", "f.Shown (v)", "obj TextBox")]
    [InlineData("Dim f As Form", "f.Shown (o)", "String:still")]
    [InlineData("Dim f As Form", "f.Shown v", "obj TextBox")]
    [InlineData("Dim f As Object", "f.Shown (v)", "obj TextBox")]
    [InlineData("Dim f As Object", "f.Shown (o)", "String:still")]
    [InlineData("Dim f As Form1", "f.Shown (v)", "String:still")]
    [InlineData("Dim f As Form1", "f.Shown v", "obj TextBox")]
    public void A_forms_own_Sub_gets_what_a_Variant_holds_only_late(string form, string call, string printed) =>
        Printed($"{form}\nDim v, o As Object\nSet f = Me: Set v = Text1: Set o = Text1\n{call}").Should().Be(printed);
}
