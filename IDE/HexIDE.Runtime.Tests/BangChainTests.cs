using Antlr4.Runtime;
using Antlr4.Runtime.Tree;

namespace HexIDE.Runtime.Tests;

public class BangChainTests : BaseVBTestFixture
{
    // VB6 SP6, native and p-code, measured in https://github.com/hexide-io/HexIDE/issues/5875.
    [Theory]
    [InlineData("r = c!x!y!z\nL r", "9")]
    [InlineData("L c!x!y!z", "9")]
    [InlineData("Set o = c!x!y\nL o.Count", "1")]
    [InlineData("r = c!x!y(\"z\")\nL r", "9")]
    [InlineData("r = c(\"x\")!y!z\nL r", "9")]
    public async Task Reads_collection_items_in_order(string statement, string expected)
    {
        await Run($"""
            Option Explicit

            Private Sub L(ByVal value As Variant)
                Debug.Print value
            End Sub

            Sub Main()
                Dim c As New Collection, d As New Collection, e As New Collection
                Dim r As Variant, o As Object
                e.Add 9, "z"
                d.Add e, "y"
                c.Add d, "x"
                {statement}
            End Sub

            Main
            """);

        written.ToString().Trim().Should().Be(expected);
    }

    [Fact]
    public void Unindexed_With_bang_still_parses_as_a_member_assignment()
    {
        var parser = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream("""
            Sub Probe(p As Form)
                With p
                    !Text1.Top = 5
                End With
            End Sub
            """))));
        parser.RemoveErrorListeners();
        var tree = parser.startRule();
        parser.NumberOfSyntaxErrors.Should().Be(0);
        var assignment = Trees.FindAllRuleNodes(tree, VB6Parser.RULE_letStmt)
            .Cast<VB6Parser.LetStmtContext>().Should().ContainSingle().Subject;
        var members = assignment.implicitCallStmt_InStmt().iCS_S_MembersCall();
        members.iCS_S_DictionaryCall().GetText().Should().Be("!Text1");
        members.iCS_S_MemberCall().Should().ContainSingle().Which.GetText().Should().Be(".Top");
    }

    [Fact]
    public async Task An_unmeasured_single_bang_index_on_a_collection_item_is_refused()
    {
        Func<Task> run = () => Run("""
            Dim c As New Collection, item As New Collection, result As Variant
            item.Add 9, "z"
            c.Add item, "x"
            result = c!x("z")
            """);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#6965*");
    }

    [Theory]
    [InlineData("!Text1(0).Top", new[] { "!Text1(0).Top" })]
    [InlineData("!Text1.Top", new[] { "!Text1", ".Top" })]
    public void An_indexed_With_bang_and_its_member_are_one_output_item(string expression, string[] items)
    {
        var parser = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream(
            $"Sub Probe(p As Form)\nWith p\nDebug.Print {expression}\nEnd With\nEnd Sub\n"))));
        parser.RemoveErrorListeners();
        var tree = parser.startRule();
        parser.NumberOfSyntaxErrors.Should().Be(0);
        Trees.FindAllRuleNodes(tree, VB6Parser.RULE_outputList_Expression).Select(item => item.GetText())
            .Should().Equal(items);
    }

    [Theory]
    [InlineData("c!x", 1, 0)]
    [InlineData("k.Items!x", 1, 0)]
    [InlineData("c!", 0, 1)]
    [InlineData("c!x!y", 2, 0)]
    public void Debug_Print_keeps_the_expression_in_one_item(string expression, int bangs, int typeHints)
    {
        var parser = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream(
            $"Sub Main()\nDebug.Print {expression}\nEnd Sub\n"))));
        parser.RemoveErrorListeners();
        var tree = parser.startRule();
        parser.NumberOfSyntaxErrors.Should().Be(0);
        var list = Trees.FindAllRuleNodes(tree, VB6Parser.RULE_outputList)
            .Cast<VB6Parser.OutputListContext>().Single();
        var item = list.outputList_Expression().Should().ContainSingle().Subject;
        item.valueStmt().GetText().Should().Be(expression);
        Trees.FindAllRuleNodes(item, VB6Parser.RULE_dictionaryCallStmt).Should().HaveCount(bangs);
        Trees.FindAllRuleNodes(item, VB6Parser.RULE_typeHint).Should().HaveCount(typeHints);
    }
}
