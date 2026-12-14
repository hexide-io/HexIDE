using Antlr4.Runtime.Tree;
using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

// A Print output list that starts with a With-relative chain (#6921).
public class PrintWithRelativeGrammarTests
{
    // VB6 SP6, native code and p-code, builds each of these inside With (#6921). The chain is the print's output item,
    // not a member of Debug.Print.
    [Theory]
    [InlineData("Debug.Print .In1.X", "Debug", ".In1.X")]
    [InlineData("Debug.Print .In1.X + 0", "Debug", ".In1.X + 0")]
    [InlineData("Debug.Print .Arr(2).X", "Debug", ".Arr(2).X")]
    // No-space spellings: https://github.com/hexide-io/HexIDE/issues/6926 and https://github.com/hexide-io/HexIDE/pull/7035.
    [InlineData("Debug.Print.In1.X", "Debug", ".In1.X")]
    [InlineData("Debug.Print.In1.X + 0", "Debug", ".In1.X + 0")]
    [InlineData("Picture1.Print.In1.X;", "Picture1", ".In1.X")]
    [InlineData("Form1.Print.In1.X;", "Form1", ".In1.X")]
    [InlineData("Form1.Picture1.Print.In1.X;", "Form1.Picture1", ".In1.X")]
    [InlineData("o.Print.In1.X;", "o", ".In1.X")]
    [InlineData("Me.Print.In1.X;", "Me", ".In1.X")]
    [InlineData("Print.In1.X;", null, ".In1.X")]
    public void Print_takes_a_With_relative_chain_as_its_output_item(string statement, string? receiver, string item)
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
                Dim o As Object
                With p
                    {statement}
                End With
            End Sub
            """);

        diagnostics.Should().BeEmpty();
        var list = Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_outputList)
            .Should().ContainSingle().Which.Should().BeOfType<VisualBasic6Parser.OutputListContext>().Subject;
        list.outputList_Expression().Should().ContainSingle().Which.GetText().Replace(" ", "").Should().Be(item.Replace(" ", ""));
        if (receiver is null)
            list.Parent.Should().BeOfType<VisualBasic6Parser.PrintStmtContext>();
        else
            list.Parent.Should().BeOfType<VisualBasic6Parser.ICS_B_MemberProcedureCallContext>()
                .Which.implicitCallStmt_InStmt().GetText().Should().Be(receiver);
    }
}
