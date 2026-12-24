using Antlr4.Runtime.Tree;

namespace HexIDE.VbLspServer.Tests;

// VB6 SP6 native and p-code measurements (2026-12-22): https://github.com/hexide-io/HexIDE/issues/7884
public class IndexedForTests
{
    [Theory]
    [InlineData("k(1)", "", "3")]
    [InlineData("k(1)", "k(1)", "3")]
    [InlineData("k%(1)", "k%(1)", "3")]
    [InlineData("k(1, 2)", "k(1, 2)", "3")]
    [InlineData("k(1)", "", "2 Step 0.5")]
    [InlineData("k(i)", "", "3")]
    [InlineData("k(i)", "k(i)", "3")]
    [InlineData("k(ZqF())", "", "3")]
    [InlineData("k(ZqF())", "k(ZqF())", "3")]
    [InlineData("k(1)", "k(2)", "3")]
    [InlineData("k(1)", "k(j)", "3")]
    [InlineData("k(1)", "k(0 + 1)", "3")]
    [InlineData("k(5)", "", "3")]
    [InlineData("c.K(1)", "", "3")]
    [InlineData("c.K(1)", "c.K(1)", "3")]
    [InlineData("a(1).N", "", "3")]
    [InlineData("a(1).N", "a(1).N", "3")]
    [InlineData("a(1).K(2)", "", "3")]
    [InlineData("a(1).K(2)", "a(1).K(2)", "3")]
    public void Array_counter_and_optional_Next_parse(string counter, string next, string limit)
    {
        VbDiagnosticsProvider.GetDiagnostics($"""
            Sub Main()
                For {counter} = 1 To {limit}
                Next {next}
            End Sub
            """).Should().BeEmpty();
    }

    [Fact]
    public void Indexed_For_inside_With_has_a_hint_at_Next()
    {
        const string source = """
            Sub Main()
                With h
                    For k(1) = 1 To .N
                        total = total + k(1)
                    Next k(1)
                End With
            End Sub
            """;
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(source);
        diagnostics.Should().BeEmpty();
        VbInlayHintProvider.GetHints(tree, source).Should().Contain(new LspInlayHint(new LspPosition(4, 17), "' For k(1)"));
    }

    [Theory]
    [InlineData("Next")]
    [InlineData("")]
    public void An_incomplete_For_limit_reports_one_error_and_recovers_the_following_statements(string next)
    {
        var source = $"""
            Sub Main()
                For k(1) = 1 To
                    total = total + k(1)
                {next}
                total = 42
            End Sub
            """;
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(source);
        diagnostics.Should().ContainSingle().Which.Range.Start.Should().Be(new LspPosition(1, 19));
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_letStmt).Select(node => node.GetText())
            .Should().Equal("total = total + k(1)", "total = 42");
    }

    [Fact]
    public void A_list_in_a_one_line_If_ends_at_its_Else() =>
        VbDiagnosticsProvider.GetDiagnostics("""
            Sub Main()
                If True Then For i = 1 To 2: For k(1) = 1 To 2: Debug.Print k(1): Next k(1), i Else: Debug.Print 2
            End Sub
            """).Should().BeEmpty();

    // #7884, round 2: the plain counter on main is the yardstick for recovery after a Dim.
    [Theory]
    [InlineData("    Next\nEnd Sub", new[] { 3, 4, 5 })]
    [InlineData("End Sub", new[] { 3, 4 })]
    [InlineData("End Sub\nSub Other()\nEnd Sub", new[] { 3, 4 })]
    public void An_incomplete_indexed_For_after_Dim_reports_on_the_same_lines_as_a_plain_For(
        string closingLines, int[] expectedLines)
    {
        int[] ErrorLines(string counter) => VbDiagnosticsProvider.GetDiagnostics($"""
            Sub Main()
                Dim k(2) As Integer
                For {counter} = 1 To
            {closingLines}
            """).Select(diagnostic => diagnostic.Range.Start.Line + 1).ToArray();

        var plain = ErrorLines("i");
        plain.Should().Equal(expectedLines);
        ErrorLines("k(1)").Should().Equal(plain);
    }

    [Theory]
    [InlineData("i", "k(1)", "k(1), i")]
    [InlineData("k(1)", "i", "i, k(1)")]
    [InlineData("m(0)", "k(1)", "k(1), m(0)")]
    [InlineData("i", "k(1)", "k(2), i")]
    [InlineData("i", "k(1, 2)", "k(1, 2), i")]
    public void One_Next_can_close_two_loops_with_array_counters(string outer, string inner, string next)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree($"""
            Sub Main()
                For {outer} = 1 To 2
                    For {inner} = 1 To 2
                    Next {next}
            End Sub
            """);

        diagnostics.Should().BeEmpty();
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_forNextStmt).Should().HaveCount(2);
    }
}
