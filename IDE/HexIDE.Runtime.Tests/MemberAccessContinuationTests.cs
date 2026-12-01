using Antlr4.Runtime;
using Antlr4.Runtime.Tree;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 native and p-code measurements: https://github.com/hexide-io/HexIDE/issues/5871.
public class MemberAccessContinuationTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("L c. _\n    Count", 2L)]
    [InlineData("L c _\n    . _\n    Count", 2L)]
    [InlineData("L c _\n    ! _\n    k", 2)]
    [InlineData("Debug.Print c _\n    ! _\n    k", 2)]
    [InlineData("x = c. _\n    Count\n    L x", 2L)]
    [InlineData("c. _\n    Add 3\n    L c.Count", 3L)]
    [InlineData("L c _\n    .Count", 2L)]
    [InlineData("With c\n        L (! _\nk)\n    End With", 2)] // Preserve the existing HexIDE parse and lookup.
    public async Task MemberAccessRunsAcrossAContinuation(string statement, object expected)
    {
        await RunMain(statement);

        AssertDebugLog([expected is long count ? new Vb6Value(count) : new Vb6Value((int)expected)]);
    }

    [Theory]
    [InlineData("L c! _\n    k")]
    [InlineData("L c! _\nk")]
    [InlineData("L c. Count")] // Preserve the existing refusal. VB6 was not measured for this shape.
    [InlineData("L c _\n    !k")] // Only the continuation on both sides of the bang was measured.
    public async Task InvalidMemberAccessIsRefusedAtLoad(string statement)
    {
        Func<Task> run = () => RunMain(statement);

        // A parse refusal keeps the parser's text below VB6's message (#830).
        var error = (await run.Should().ThrowAsync<VBCompileErrorException>()).Which;
        error.ParserDetail.Should().StartWith("Parser: ");
    }

    [Fact]
    public void ContinuedBangAndAdjacentBangParseAsOneOutputItem()
    {
        // The combination of #5871 and #5875 is unmeasured. Check only the parse tree.
        var parser = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream("""
            Sub Main()
                Debug.Print c _
                    ! _
                    x!y
            End Sub
            """))));
        parser.RemoveErrorListeners();
        var tree = parser.startRule();

        parser.NumberOfSyntaxErrors.Should().Be(0);
        var list = Trees.FindAllRuleNodes(tree, VB6Parser.RULE_outputList)
            .Cast<VB6Parser.OutputListContext>().Single();
        var item = list.outputList_Expression().Should().ContainSingle().Subject;
        Trees.FindAllRuleNodes(item, VB6Parser.RULE_dictionaryCallStmt).Should().HaveCount(2);
        Trees.FindAllRuleNodes(item, VB6Parser.RULE_typeHint).Should().BeEmpty();
    }

    private Task RunMain(string statement) =>
        new BasicInterpreter(new MockStdLib(debug), context, rootEnv, $"""
            Sub Main()
                Dim c As New Collection, x As Variant
                c.Add 1
                c.Add 2, "k"
                {statement}
            End Sub

            Private Sub L(v As Variant)
                Debug.Print v
            End Sub
            """).RunStartupSubMain();
}
