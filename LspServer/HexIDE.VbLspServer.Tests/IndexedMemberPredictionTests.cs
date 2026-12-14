using Antlr4.Runtime.Tree;

namespace HexIDE.VbLspServer.Tests;

/// <summary>
/// A member name with <c>(</c> right after it is the member's call or index (#6961). SLL predicts without the caller's
/// context, so where a later operator kept the bare-member reading alive it took that reading, and the whole module was
/// parsed again in LL: seconds, for a procedure of ordinary code reading a list's items.
/// </summary>
public class IndexedMemberPredictionTests
{
    [Theory]
    [InlineData("x = f(a.b(i), g(1) + 1)")]
    [InlineData("x = f(a.b(i), g + 1)")]
    [InlineData("x = f(a.b(i), g(a.b(i)) + 1)")]
    [InlineData("cnt = Val(Mid$(Lst.List(i), InStr(Lst.List(i), \":\") + 1))")]
    [InlineData("If Len(Trim$(Text0.Text)) = 0 Or InStr(1, UCase$(txt.Text), \"X0\") > 0 And Not obj.Items(i).Visible Then\n        cnt = cnt + 1\n    End If")]
    public void A_member_called_with_arguments_stays_on_the_SLL_path(string statement)
    {
        var (diagnostics, tree, report) = VbDiagnosticsProvider.GetDiagnosticsAndTreeReported(InSub(statement));

        diagnostics.Should().BeEmpty();
        tree.Should().NotBeNull();
        report.Prediction.Should().Be(ParsePrediction.Sll);
    }

    // ReDim's subscripts follow the bare member, so there the member stays bare.
    [Theory]
    [InlineData("ReDim a.b(5)", "a.b")]
    [InlineData("ReDim Preserve a.b(1 To n)", "a.b")]
    [InlineData("With a\n        ReDim .b(5)\n    End With", ".b")]
    public void ReDim_keeps_the_bare_member_before_its_subscripts(string statement, string array)
    {
        var (diagnostics, tree, report) = VbDiagnosticsProvider.GetDiagnosticsAndTreeReported(InSub(statement));

        diagnostics.Should().BeEmpty();
        report.Prediction.Should().Be(ParsePrediction.Sll);
        Trees.FindAllRuleNodes(tree!, VisualBasic6Parser.RULE_redimSubStmt)
            .Cast<VisualBasic6Parser.RedimSubStmtContext>().Single()
            .implicitCallStmt_InStmt().GetText().Should().Be(array);
    }

    private static string InSub(string statement) => "Sub X1()\n    " + statement + "\nEnd Sub\n";
}
