using Antlr4.Runtime.Tree;
using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

public class WithRelativeGrammarTests
{
    // VB6 SP6 /make and run, https://github.com/hexide-io/HexIDE/issues/6604.
    [Theory]
    [InlineData("For .X = 1 To 3\n        total = total + .X\n    Next")]
    [InlineData(".Picture1.Move .Text1.Left, .Text1.Top + 400")]
    [InlineData("!Text1.Text = \"bang\"")]
    public void With_relative_statements_have_no_syntax_diagnostic(string statement)
    {
        VbDiagnosticsProvider.GetDiagnostics($"""
            Private Sub Form_Load()
                With Me
                    {statement}
                End With
            End Sub
            """).Should().BeEmpty();
    }

    // VB6 SP6, native code and p-code, builds each of these inside With (#6921). The chain is the print's output item,
    // not a member of Debug.Print.
    [Theory]
    [InlineData("Debug.Print .In1.X", ".In1.X")]
    [InlineData("Debug.Print .In1.X + 0", ".In1.X + 0")]
    [InlineData("Debug.Print .Arr(2).X", ".Arr(2).X")]
    public void Print_takes_a_With_relative_chain_as_its_output_item(string statement, string item)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree($"""
            Private Type Inner
                X As Long
            End Type
            Private Type Pt
                In1 As Inner
                Arr(1 To 2) As Inner
            End Type
            Private Sub Main()
                Dim p As Pt
                With p
                    {statement}
                End With
            End Sub
            """);

        diagnostics.Should().BeEmpty();
        var list = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_outputList)
            .Cast<VisualBasic6Parser.OutputListContext>().Single();
        list.outputList_Expression().Should().ContainSingle().Which.GetText().Replace(" ", "").Should().Be(item.Replace(" ", ""));
    }
}
