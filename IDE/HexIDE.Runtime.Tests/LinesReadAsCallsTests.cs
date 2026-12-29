using Antlr4.Runtime;
using Antlr4.Runtime.Tree;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>Lines whose parts belong together otherwise than they look: an operator after <c>TypeOf x Is T</c> (#8831), a comparison given to a call inside a With
/// (#8737), and one after a bracket in <c>Debug.Print</c> (#8840). Each row is VB6 SP6's own answer, native and p-code alike.</summary>
public class LinesReadAsCallsTests : BaseVBTestFixture
{
    private const string Nd = "Public Tag As String, Left As Integer, N As Integer\nPublic Sub Take(ByVal a As Variant, Optional ByVal b As Variant)\n"
        + "Dim s As String\nIf Not IsMissing(b) Then s = \" and \" & b\nDebug.Print \"Take \" & TypeName(a) & \" \" & a & s\nEnd Sub\n";

    private Task Go(string lines) => RunClasses("Go\nSub Go()\nDim h As New Nd, k As New Collection, o As Object, b As Boolean, n As Integer, x As Integer, r As Variant\n"
        + $"h.Tag = \"a\": h.Left = 100: h.N = 3: Set o = h: b = True: x = 3\n{lines}\nEnd Sub\n"
        + "Sub Take2(ByVal a As Variant, Optional ByVal b As Variant)\nDebug.Print \"Take2 \" & TypeName(a) & \" \" & a\nEnd Sub\n", ("Nd", Nd));

    [Theory]
    [InlineData("TypeOf h Is Nd Or TypeOf h Is Collection", "Boolean True")]
    [InlineData("TypeOf h Is Collection Or TypeOf h Is Nd", "Boolean True")]
    [InlineData("TypeOf h Is Collection Or TypeOf h Is Object Or TypeOf h Is Nd", "Boolean True")]
    [InlineData("TypeOf h Is Nd And True", "Boolean True")]
    [InlineData("TypeOf h Is Nd = True", "Boolean True")]
    [InlineData("TypeOf h Is Nd <> False", "Boolean True")]
    [InlineData("TypeOf h Is Nd < 9", "Boolean True")]
    [InlineData("TypeOf h Is Nd = 9", "Boolean False")]
    [InlineData("TypeOf h Is Nd Xor True", "Boolean False")]
    [InlineData("TypeOf h Is Nd Eqv True", "Boolean True")]
    [InlineData("TypeOf h Is Nd Imp b", "Boolean True")]
    [InlineData("Not TypeOf h Is Nd", "Boolean False")]
    [InlineData("Not TypeOf h Is Collection And Not TypeOf k Is Nd", "Boolean True")]
    [InlineData("TypeOf h Is Nd & \"a\"", "String Truea")]
    [InlineData("\"x\" & TypeOf h Is Nd", "String xTrue")]
    [InlineData("1 + TypeOf h Is Nd", "Integer 0")]
    [InlineData("-TypeOf h Is Nd", "Integer 1")]
    [InlineData("(TypeOf h Is Collection Or TypeOf h Is Nd) And h.Tag = \"a\"", "Boolean True")]
    [InlineData("TypeOf h Is Nd And h.Tag = \"a\"", "Boolean True")]
    [InlineData("TypeOf h Is Nd And h.Left = 100", "Boolean True")]
    [InlineData("TypeOf k Is VBA.Collection Or b", "Boolean True")]
    [InlineData("TypeOf o Is Nd And b", "Boolean True")]
    [InlineData("IIf(TypeOf h Is Collection Or b, 1, 2)", "Integer 1")]
    [InlineData("TypeOf h Is Collection Or _\n TypeOf h Is Nd", "Boolean True")]
    [InlineData("TypeOf h Is Collection _\n Or TypeOf h Is Nd", "Boolean True")]
    [InlineData("TypeOf h Is _\n Nd Or b", "Boolean True")]
    public async Task TypeOf_ends_at_the_name_of_the_type(string expression, string expected)
    {
        await Go($"r = {expression}\nDebug.Print TypeName(r) & \" \" & r");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("If TypeOf h Is Collection Or TypeOf h Is Nd Then Debug.Print \"in\"", "in")]
    [InlineData("If TypeOf h Is Nd And h.Tag = \"a\" Then\nDebug.Print \"in\"\nElse\nDebug.Print \"out\"\nEnd If", "in")]
    [InlineData("If n Then\nElseIf TypeOf h Is Nd And h.Tag = \"b\" Then\nDebug.Print \"in\"\nElseIf TypeOf h Is Collection Or TypeOf h Is Nd Then\nDebug.Print \"second\"\nEnd If", "second")]
    [InlineData("Do While TypeOf k Is Collection And n < 2\nn = n + 1\nLoop\nDebug.Print CStr(n)", "2")]
    [InlineData("Do Until TypeOf k Is Nd Or n = 2\nn = n + 1\nLoop\nDebug.Print CStr(n)", "2")]
    [InlineData("Do\nn = n + 1\nLoop Until TypeOf k Is Collection And n = 2\nDebug.Print CStr(n)", "2")]
    [InlineData("While TypeOf k Is Collection And n < 2\nn = n + 1\nWend\nDebug.Print CStr(n)", "2")]
    [InlineData("Select Case True\nCase TypeOf h Is Collection Or TypeOf h Is Nd\nDebug.Print \"in\"\nEnd Select", "in")]
    [InlineData("Select Case True\nCase TypeOf h Is Collection, TypeOf h Is Nd\nDebug.Print \"in\"\nEnd Select", "in")]
    [InlineData("With h\nIf TypeOf h Is Nd And .Tag = \"a\" Then Debug.Print \"in\"\nEnd With", "in")]
    public async Task TypeOf_goes_with_an_operator_in_every_kind_of_condition(string lines, string expected)
    {
        await Go(lines);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("o.Take .N = 3", "Take Boolean True")]
    [InlineData("o.Take .N = 4", "Take Boolean False")]
    [InlineData("o.Take .N = 3, 5", "Take Boolean True and 5")]
    [InlineData("Take2 .N = 3", "Take2 Boolean True")]
    [InlineData("o.Take .N", "Take Integer 3")]
    public async Task A_space_before_the_dot_starts_what_a_call_is_given(string call, string expected)
    {
        await Go($"With h\n{call}\nEnd With");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("o.N = 7")]
    [InlineData(".N = 7")]
    [InlineData("o _\n.N = 7")]
    [InlineData("Let o.N = 7")]
    [InlineData("Let .N = 7")]
    public async Task Without_one_it_is_still_an_assignment(string assignment)
    {
        await Go($"With h\n{assignment}\nEnd With\nDebug.Print CStr(h.N)");

        AssertDebugLog([new Vb6Value("7")]);
    }

    [Theory]
    [InlineData("(x) = 3", "True")]
    [InlineData("(x) = 4", "False")]
    [InlineData("(x) + 1", " 4 ")]
    [InlineData("(x) = 3; \"a\"", "Truea")]
    [InlineData("(x) = 3, 5", "True           5 ")]
    [InlineData("(x); 4", " 3  4 ")]
    [InlineData("(x) > 2", "True")]
    [InlineData("(x) <> 3", "False")]
    [InlineData("(x = 3)", "True")]
    [InlineData("x = 3", "True")]
    [InlineData("(x) = (3)", "True")]
    [InlineData("(x) = 3 And True", "True")]
    [InlineData("(x + 1) = 4", "True")]
    [InlineData("(x)", " 3 ")]
    [InlineData("Not (x) = 3", "False")]
    [InlineData("(x)(1) = 3", " 3 False")]
    [InlineData("(x)(1)", " 3  1 ")]
    [InlineData("(x) (1)", " 3  1 ")]
    [InlineData("(x) x", " 3  3 ")]
    [InlineData("(x) = 3 (1)", "True 1 ")]
    [InlineData("(x) - 1", " 2 ")]
    [InlineData("(x) & 1", "31")]
    public async Task Debug_Print_prints_a_comparison_after_a_bracket(string items, string expected)
    {
        await Go("Debug.Print " + items);

        written.ToString().TrimEnd('\r', '\n').Should().Be(expected);
    }

    // A form's and a PictureBox's Print are read as Debug's is (measured). HexIDE doesn't draw their text yet, so this looks at the tree.
    [Theory]
    [InlineData("Print (x) = 3", "(x) = 3")]
    [InlineData("Me.Print (x) = 3", "(x) = 3")]
    [InlineData("Form1.Print (x) = 3", "(x) = 3")]
    [InlineData("Pic.Print (x) = 3", "(x) = 3")]
    [InlineData("Me.Pic.Print (x) = 3", "(x) = 3")]
    [InlineData("Pic(1).Print (x) = 3", "(x) = 3")]
    [InlineData("Pic.Print (x)(1) = 3", "(x)", "(1) = 3")]
    [InlineData("Pic.Print (x); 4", "(x)", "4")]
    public void Any_Print_is_given_a_list(string line, params string[] items)
    {
        var tree = Parsed(line);

        Trees.FindAllRuleNodes(tree, VB6Parser.RULE_letStmt).Should().BeEmpty();
        Trees.FindAllRuleNodes(tree, VB6Parser.RULE_outputList_Expression).Select(item => item.GetText()).Should().Equal(items);
    }

    [Theory]
    [InlineData("p.Print = 3")]
    [InlineData("p.Printed(1) = 3")]
    [InlineData("a(Print) = 3")]
    [InlineData("p.[Print] = 3")]
    [InlineData("p.[Print](1) = 3")]
    public void A_name_that_only_looks_like_it_is_still_assigned_to(string line)
    {
        Trees.FindAllRuleNodes(Parsed(line), VB6Parser.RULE_letStmt).Should().ContainSingle();
    }

    private static VB6Parser.StartRuleContext Parsed(string line)
    {
        var parser = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream($"Sub P()\n    {line}\nEnd Sub\n"))));
        parser.RemoveErrorListeners();
        var tree = parser.startRule();
        parser.NumberOfSyntaxErrors.Should().Be(0);
        return tree;
    }

    [Fact]
    public async Task Debug_Print_needs_no_space_before_the_bracket()
    {
        await Go("Debug.Print(x) = 3\nDebug.Assert (x) = 3\nDebug.Assert (x) = 4");

        written.ToString().TrimEnd('\r', '\n').Should().Be("True", "a program with no debugger passes over Debug.Assert");
    }
}
