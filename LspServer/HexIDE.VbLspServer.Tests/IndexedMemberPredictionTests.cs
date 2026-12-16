using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using Antlr4.Runtime.Misc;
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

    // The predicate changes which alternative SLL picks, so check it picks LL's: the SLL tree is the LL tree, for every row
    // above. LL predicts with the caller's context, so its tree is the reading the module has.
    [Theory]
    [MemberData(nameof(Statements))]
    public void The_SLL_tree_is_the_LL_tree(string statement)
    {
        var sll = Parse(statement, PredictionMode.SLL);
        var ll = Parse(statement, PredictionMode.LL);

        ll.Errors.Should().Be(0);
        sll.Tree.Should().Be(ll.Tree);
    }

    public static TheoryData<string> Statements =>
    [
        "x = f(a.b(i), g(1) + 1)",
        "x = f(a.b(i), g + 1)",
        "x = f(a.b(i), g(a.b(i)) + 1)",
        "cnt = Val(Mid$(Lst.List(i), InStr(Lst.List(i), \":\") + 1))",
        "If Len(Trim$(Text0.Text)) = 0 Or InStr(1, UCase$(txt.Text), \"X0\") > 0 And Not obj.Items(i).Visible Then\n        cnt = cnt + 1\n    End If",
        "ReDim a.b(5)",
        "ReDim Preserve a.b(1 To n)",
        "With a\n        ReDim .b(5)\n    End With",
    ];

    // ANTLR's own simulator in the given mode. SLL bails on the first error, as the language server's first stage does.
    private static (string Tree, int Errors) Parse(string statement, PredictionMode mode)
    {
        var lexer = new VisualBasic6Lexer(new AntlrInputStream(InSub(statement)));
        lexer.RemoveErrorListeners();
        var parser = new VisualBasic6Parser(VbNextCounterList.Tokens(lexer));
        parser.RemoveErrorListeners();
        var errors = new ErrorCount();
        parser.AddErrorListener(errors);
        parser.Interpreter.PredictionMode = mode;
        if (mode == PredictionMode.SLL)
            parser.ErrorHandler = new BailErrorStrategy();
        return (parser.startRule().ToStringTree(parser), errors.Count);
    }

    private sealed class ErrorCount : BaseErrorListener
    {
        public int Count { get; private set; }

        public override void SyntaxError(System.IO.TextWriter output, IRecognizer recognizer, IToken offendingSymbol,
            int line, int charPositionInLine, string msg, RecognitionException e) => Count++;
    }

    private static string InSub(string statement) => "Sub X1()\n    " + statement + "\nEnd Sub\n";
}
