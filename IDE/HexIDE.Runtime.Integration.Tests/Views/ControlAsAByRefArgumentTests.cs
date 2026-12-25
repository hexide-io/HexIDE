using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A ByRef parameter given a control or <c>Me</c> (#8106). Neither is a variable, so what the procedure does to its parameter stays
/// there: VB6 SP6, native and p-code, in docs/vb6-fidelity-oracle/a-control-given-to-a-byref-parameter.md.
/// </summary>
public class ControlAsAByRefArgumentTests
{
    private static string[] Printed(string procedures, string body, string main = "Load Form1\nForm1.Go")
    {
        var run = MDIChildRuntimeTests.Run(main, """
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
            """, ordinaryForm: true, form1Events: $"{procedures}\nPublic Sub Go()\n{body}\nEnd Sub\n");

        run.Errors.Should().BeEmpty();
        return [.. run.Log.Where(line => line.StartsWith('>') || line.EndsWith(" Terminate"))];
    }

    private static string P(string parameter, string statement) =>
        $"Private Sub P({parameter})\n{statement}\nDebug.Print \">\" & TypeName(a)\nEnd Sub";

    [AvaloniaTheory]
    [InlineData("a", "Set a = Nothing", "Text1", "Nothing")]
    [InlineData("a As TextBox", "Set a = Nothing", "Text1", "Nothing")]
    [InlineData("a As Control", "Set a = Nothing", "Text1", "Nothing")]
    [InlineData("a As Object", "Set a = Nothing", "Text1", "Nothing")]
    [InlineData("a", "Set a = Text2(0)", "Text1", "TextBox")]
    [InlineData("a As TextBox", "Set a = Text2(0)", "Text1", "TextBox")]
    [InlineData("a", "a = 5", "Text1", "Integer")]
    [InlineData("a", "ReDim a(3)", "Text1", "Variant()")]
    [InlineData("a", "Set a = Nothing", "Me.Text1", "Nothing")]
    [InlineData("a", "Set a = Nothing", "Controls(\"Text1\")", "Nothing")]
    [InlineData("a", "Set a = Nothing", "(Text1)", "Nothing")]
    [InlineData("a", "Set a = Nothing", "Text2(0)", "Nothing")]
    [InlineData("a As TextBox", "Set a = Nothing", "Me.Text2(0)", "Nothing")]
    public void The_control_stays(string parameter, string statement, string given, string inside) =>
        Printed(P(parameter, statement), $"P {given}\nDebug.Print \">\" & Text1.Text & \",\" & TypeName(Text1) & \",\" & Text2(0).Text")
            .Should().Equal(">" + inside, ">still,TextBox,two");

    // The parameter is the other control, and the caller's name isn't.
    [AvaloniaTheory]
    [InlineData("a")]
    [InlineData("a As TextBox")]
    [InlineData("ParamArray a()")]
    public void A_parameter_set_to_another_control_is_that_one(string parameter)
    {
        var a = parameter.StartsWith("ParamArray", StringComparison.Ordinal) ? "a(0)" : "a";

        Printed($"Private Sub P({parameter})\nSet {a} = Text2(0)\nDebug.Print \">\" & {a}.Text\n{a}.Text = \"new\"\nEnd Sub",
            "P Text1\nDebug.Print \">\" & Text1.Text & Text2(0).Text").Should().Equal(">two", ">stillnew");
    }

    // An element of a ParamArray is the caller's variable, or else the call's own copy.
    [AvaloniaTheory]
    [InlineData("Text1", ">stilltwo")]
    [InlineData("Text2(0)", ">stilltwo")]
    [InlineData("v", ">Nothing")]
    public void An_element_of_a_ParamArray_is_the_same(string given, string after) =>
        Printed("Private Sub P(ParamArray a())\nSet a(0) = Nothing\nDebug.Print \">\" & TypeName(a(0))\nEnd Sub",
            $"Dim v\nSet v = Text1\nP {given}\nIf TypeName(v) = \"Nothing\" Then Debug.Print \">Nothing\" Else Debug.Print \">\" & Text1.Text & Text2(0).Text")
            .Should().Equal(">Nothing", after);

    // What the procedure puts in its parameter goes when the call does, by an error too, though a control was given.
    [AvaloniaTheory]
    [InlineData("a", "", 0)]
    [InlineData("ByVal a", "", 0)]
    [InlineData("a As Object", "", 0)]
    [InlineData("a", "Err.Raise 5", 5)]
    public void An_object_put_in_the_parameter_goes_with_the_call(string parameter, string then, int error) =>
        Printed($"Private Sub P({parameter})\nSet a = New Form2\nDebug.Print \">leaving\"\n{then}\nEnd Sub",
            "On Error Resume Next\nP Text1\nDebug.Print \">back \" & Err.Number & Text1.Text")
            .Should().StartWith([">leaving", "Form2 Terminate", $">back {error}still"]);

    // The parameter is still of its own type.
    [AvaloniaTheory]
    [InlineData("a As TextBox", "Text1", "TextBox")]
    [InlineData("a As Form1", "Me", "Form1")]
    public void A_typed_parameter_refuses_another_class(string parameter, string given, string type) =>
        Printed($"Private Sub P({parameter})\nOn Error Resume Next\nDim o As Object\nSet o = New Collection\nSet a = o\nDebug.Print \">\" & Err.Number & TypeName(a)\nEnd Sub",
            $"P {given}\nDebug.Print \">\" & Text1.Text").Should().Equal(">13" + type, ">still");

    [AvaloniaTheory]
    [InlineData("a", "Me")]
    [InlineData("a As Form", "Me")]
    [InlineData("a As Form1", "Me")]
    [InlineData("a As Form", "Forms(0)")]
    [InlineData("a As Form", "Text1.Parent")]
    public void The_form_stays(string parameter, string given) =>
        Printed(P(parameter, "Set a = Nothing"), $"Me.Tag = \"t\"\nP {given}\nDebug.Print \">\" & TypeName(Me) & Me.Tag & Forms.Count & Text1.Text")
            .Should().Equal(">Nothing", ">Form1t1still");

    // A call that names the procedure's module, whose arguments are bound on a path of their own (#7974).
    [AvaloniaTheory]
    [InlineData("a", "Text1", "TextBox")]
    [InlineData("a As TextBox", "Text1", "TextBox")]
    [InlineData("a As TextBox", "Text2(0)", "TextBox")]
    [InlineData("a", "Me", "Form1")]
    public void They_stay_when_the_call_names_the_module(string parameter, string given, string type) =>
        Printed("", $"Module1.Fill {given}\nDebug.Print \">\" & Text1.Text & Text2(0).Text & TypeName({given})",
            $"Load Form1\nForm1.Go\nEnd Sub\nPublic Sub Fill({parameter})\nSet a = Nothing\nDebug.Print \">\" & TypeName(a)")
            .Should().Equal(">Nothing", ">stilltwo" + type);

    [AvaloniaFact]
    public void They_stay_inside_a_With() =>
        Printed(P("a", "Set a = Nothing"), "With Me\nP .Text1\nP .Text2(0)\nEnd With\nDebug.Print \">\" & Text1.Text & Text2(0).Text")
            .Should().Equal(">Nothing", ">Nothing", ">stilltwo");

    // The copy lets go of the form when the call ends, by an error too, so Terminate comes when the last variable goes.
    [AvaloniaTheory]
    [InlineData("a", "Set a = Nothing", 0)]
    [InlineData("a As Form", "Debug.Print \">\" & TypeName(a)\nErr.Raise 5", 5)]
    [InlineData("a", "Set a = Nothing\nErr.Raise 5", 5)]
    [InlineData("a", "ReDim a(3)", 0)]
    public void A_form_given_as_Me_goes_when_its_variable_does(string parameter, string statement, int error)
    {
        var printed = Printed($"Private Sub P({parameter})\n{statement}\nEnd Sub", "P Me",
            "On Error Resume Next\nDim f As Form1\nSet f = New Form1\nLoad f\nf.Go\nDebug.Print \">err \" & Err.Number\nUnload f\nDebug.Print \">unloaded\"\nSet f = Nothing\nDebug.Print \">end\"");

        printed.Where(line => line != ">Form1").Should().Equal($">err {error}", ">unloaded", "Form1 Terminate", ">end");
    }

    // What is a variable goes on being shared.
    [AvaloniaTheory]
    [InlineData("Dim v\nSet v = Text1\nP v\nDebug.Print \">\" & TypeName(v) & Text1.Text")]
    [InlineData("Dim v As TextBox\nSet v = Text1\nP v\nDebug.Print \">\" & TypeName(v) & Text1.Text")]
    [InlineData("Dim v As Form\nSet v = Me\nP v\nDebug.Print \">\" & TypeName(v) & Text1.Text")]
    public void A_variable_that_holds_one_is_set(string body) =>
        Printed(P("a", "Set a = Nothing"), body).Should().Equal(">Nothing", ">Nothingstill");

    // A procedure's own parameter is a variable, so the next procedure sets it.
    [AvaloniaTheory]
    [InlineData("a")]
    [InlineData("a As TextBox")]
    public void A_parameter_passed_on_is_shared_and_the_control_stays(string parameter) =>
        Printed($"{P(parameter, "Set a = Nothing")}\nPrivate Sub Q({parameter})\nP a\nDebug.Print \">back \" & TypeName(a)\nEnd Sub",
            "Q Text1\nDebug.Print \">\" & Text1.Text").Should().Equal(">Nothing", ">back Nothing", ">still");

    // Setting the control's own members goes to the control.
    [AvaloniaTheory]
    [InlineData("a", "a.Text = \"new\"", "new")]
    [InlineData("a As TextBox", "a = 5", "5")]
    [InlineData("a As Object", "a = 5", "5")]
    public void Its_members_are_the_controls(string parameter, string statement, string text) =>
        Printed(P(parameter, statement), "P Text1\nDebug.Print \">\" & Text1.Text").Should().Equal(">TextBox", ">" + text);
}
