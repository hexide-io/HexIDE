using Antlr4.Runtime.Tree;
using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

public class BangChainGrammarTests
{
    // VB6 SP6, native and p-code, measured in https://github.com/hexide-io/HexIDE/issues/5875.
    [Theory]
    [InlineData("r = c!x!y!z\nL r")]
    [InlineData("L c!x!y!z")]
    [InlineData("Set o = c!x!y\nL o.Count")]
    [InlineData("r = c!x!y(\"z\")\nL r")]
    [InlineData("r = c(\"x\")!y!z\nL r")]
    public void Collection_item_chains_have_no_diagnostic(string statement)
    {
        var diagnostics = VbDiagnosticsProvider.GetDiagnostics($"""
            Option Explicit

            Private Sub L(ByVal value As Variant)
            End Sub

            Sub Main()
                Dim c As New Collection, d As New Collection, e As New Collection
                Dim r As Variant, o As Object
                e.Add 9, "z"
                d.Add e, "y"
                c.Add d, "x"
                {statement}
            End Sub
            """);

        diagnostics.Should().BeEmpty();
    }

    // VB6 SP6, native and p-code, measured in https://github.com/hexide-io/HexIDE/pull/6982 (#6965).
    [Theory]
    [InlineData("Debug.Print TypeName(p!Text1)")]
    [InlineData("Debug.Print TypeName(p!Text1(0))")]
    [InlineData("With p\n!Text1(0).Top = 300\nEnd With")]
    [InlineData("With p\nx = !Text1(0).Top\nEnd With")]
    [InlineData("p!Text1(0).Top = 300")]
    [InlineData("x = p!Text1(0).Top")]
    [InlineData("With p\n!Text1(0) = \"a\"\nEnd With")]
    // The unindexed form still parses (#6604).
    [InlineData("With p\n!Text1.Top = 5\nEnd With")]
    public void Form_control_array_bang_has_no_diagnostic(string statement)
    {
        VbDiagnosticsProvider.GetDiagnostics($"""
            Sub Probe(p As Form)
                Dim x As Variant
                {statement}
            End Sub
            """).Should().BeEmpty();
    }

    [Theory]
    [InlineData("With p\nSet element = !Text1(0)\nEnd With")]
    [InlineData("p!Text1(0) = \"a\"")]
    public void Indexed_bang_can_end_a_value_or_assignment_target(string statement)
    {
        VbDiagnosticsProvider.GetDiagnostics($"""
            Sub Probe(p As Form)
                Dim element As Object
                {statement}
            End Sub
            """).Should().BeEmpty();
    }

    [Theory]
    [InlineData("!Text1(0).Top", new[] { "!Text1(0).Top" })]
    [InlineData("!Text1.Top", new[] { "!Text1", ".Top" })]
    public void An_indexed_With_bang_and_its_member_are_one_output_item(string expression, string[] items)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(
            $"Sub Probe(p As Form)\nWith p\nDebug.Print {expression}\nEnd With\nEnd Sub\n");
        diagnostics.Should().BeEmpty();
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_outputList_Expression).Select(item => item.GetText())
            .Should().Equal(items);
    }

    [Theory]
    [InlineData("c!x", 1, 0)]
    [InlineData("k.Items!x", 1, 0)]
    [InlineData("c!", 0, 1)]
    [InlineData("c!x!y", 2, 0)]
    public void Debug_Print_keeps_the_expression_in_one_item(string expression, int bangs, int typeHints)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(
            $"Sub Main()\nDebug.Print {expression}\nEnd Sub\n");
        diagnostics.Should().BeEmpty();
        var list = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_outputList)
            .Cast<VisualBasic6Parser.OutputListContext>().Single();
        var item = list.outputList_Expression().Should().ContainSingle().Subject;
        item.valueStmt().GetText().Should().Be(expression);
        Trees.FindAllRuleNodes(item, VisualBasic6Parser.RULE_dictionaryCallStmt).Should().HaveCount(bangs);
        Trees.FindAllRuleNodes(item, VisualBasic6Parser.RULE_typeHint).Should().HaveCount(typeHints);
    }
}
