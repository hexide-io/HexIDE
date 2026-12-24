using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using Antlr4.Runtime.Misc;
using Antlr4.Runtime.Tree;

namespace HexIDE.VbLspServer.Tests;

/// <summary>
/// A member name with <c>(</c> right after it is the member's call or index (#6961). SLL predicts without the caller's
/// context, so where a later operator kept the bare-member reading alive it took that reading, and the whole module was
/// parsed again in LL: seconds, for a procedure of ordinary code reading a list's items.
/// The statement around a call, <c>Err.Clear</c>, and a module's own variables above a procedure had the same trouble (#8499).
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

    // The blank lines between a module's variables and its next procedure can only be read one way (#8499).
    [Theory]
    [MemberData(nameof(Modules))]
    public void A_module_s_own_statements_keep_it_on_the_SLL_path(string code)
    {
        var sll = ParseModule(code, PredictionMode.SLL);
        var ll = ParseModule(code, PredictionMode.LL);

        ll.Errors.Should().Be(0);
        sll.Tree.Should().Be(ll.Tree);
    }

    public static TheoryData<string> Modules =>
    [
        "Private x As Long\nPublic Sub Foo()\nEnd Sub\n",
        "Private x As Long\n\nPublic Sub Foo()\nEnd Sub\n",
        "Private x As Long\n\n' a remark\n\nPublic Sub Foo()\nEnd Sub\n",
        "Option Explicit\n\nPublic Const A As Long = 1&\n\nPrivate b(0 To A) As Long\n\nPublic Sub Foo()\n    b(1) = 2\nEnd Sub\n",
        "Private x As Long:\nPublic Sub Foo()\nEnd Sub\n",
        "Private x As Long ' why\nPrivate Type T\n    n As Long\nEnd Type\nPrivate y As T\nPrivate Enum E\n    One\nEnd Enum\nPrivate z As E\nPrivate Declare Sub S Lib \"k\" ()\nPrivate w As Long\nPublic Event Q()\nPrivate v As Long\n\nFunction F() As Long\nEnd Function\n",
        "Private x As Long\n#If A Then\nPrivate y As Long\n#Else\nPrivate z As Long\n#End If\nPublic Sub Foo()\nEnd Sub\n",
        "Private x As Long\n#If A Then\nPrivate y As Long\nSub G()\nEnd Sub\n#End If\n\nPublic Sub Foo()\nEnd Sub\n",
        "Implements I\nImplements J\n\nPrivate Const S = \"a\"\n\nPrivate Sub I_X(ByVal c As A.B)\nEnd Sub\n",
        "Private WithEvents f As Form1\n\nPrivate Sub f_Load()\nEnd Sub\n\nPublic Property Get P() As Long\nEnd Property\n",
        "Private x As Long\n",
        "Private x As Long\n\n",
        "Private x As Long\n\n' the end\n",
        "Debug.Print 1:\n",
        "Debug.Print 1: ' the end\n",
        "Debug.Print 1\nSub Foo()\nEnd Sub\nDebug.Print 2\nFoo\n",
        "Sub Foo()\nEnd Sub\n\nPrivate x As Long\n\nSub G()\nEnd Sub\n",
    ];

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

        // Where a statement calls a member, the last dot is the call's, not its receiver's. ReDim's parentheses are bounds (#8499).
        "Err.Clear",
        "Err.Clear: x = 1",
        "Err.Raise 5",
        "Err.Raise 5, , \"x\"",
        "Debug.Assert False",
        "Debug.Assert x = 1",
        "Debug.Print x",
        "Form1.Show",
        "Form1.Show vbModal, Me",
        "List1.AddItem \"x\"",
        "List1.AddItem \"x\" & y, 0",
        "a.b x:=1, y:=2",
        "a.b , 2",
        "a.b -1",
        "a.b Not x",
        "a.b (1)",
        "a.b (1), 2",
        "a.b(1)",
        "a.b \"x\", c.d, e(1).f",
        "a.b.Clear",
        "a.b.c.Clear 1, 2",
        "a(1).Clear",
        "a(1).b.Clear",
        "a(1, 2).b(3).Clear 4",
        "a.b(1).Clear",
        "a.b(1).c(2).Add 1, \"x\"",
        "a.b(f(1), g(2)).Add (1)",
        "a.Load 1",
        "a.Close",
        "a.Open \"x\"",
        "a.Line = 1",
        "x% = 1",
        "a.b.c = 1",
        "a.b(1).c = 2",
        "Set a.b = c.d",
        "Set a.b(1) = c.d(2)",
        "Call a.b",
        "Call a.b(1)",
        "Call a(1).b.c(1, 2)",
        "Me.Picture1.Print \"x\"",
        "Picture1.Cls",
        "Picture1.Line (0, 0)-(1, 1), 3",
        "Me.Picture1.Line (0, 0)-(1, 1), 3",
        "Picture1.PSet (1, 2), 3",
        "Picture1.Circle (1, 2), 3",
        "If x Then Err.Clear",
        "If x Then Err.Clear Else a.b.Clear",
        "If x Then a.b(1).Add 1 Else Form1.Show",
        "a.b _\n.Add 1",
        "a _\n.b.Clear",
        "a.b _\n        1, 2",
        "ReDim b(3)",
        "ReDim b(3) As Long",
        "ReDim b(0 To 3) As Long",
        "ReDim b(0 To 3, 1 To 2) As String, c(2)",
        "ReDim Preserve b(n - 1) As Byte",
        "ReDim a.b(1).c(5)",
        "ReDim a(1).b(5)",
        "ReDim b(0 To a.F(n) - 1)",
        "ReDim b(a.F(n) * 2 - 1) As Long",
        "ReDim Preserve a.b(c.d(1).e(2) To f(3)) As Long",
        "With z\n        .Clear\n    End With",
        "With z\n        .AddItem \"x\" & .b\n    End With",
        "With z\n        .b.Clear\n    End With",
        "With z\n        .b(1).Clear 1\n    End With",
        "With z\n        .b(1).c.Clear .d\n    End With",
        "With z\n        .b.Move .c, 1\n    End With",
        "With z\n        .Move .c, .d\n    End With",
        "With z\n        .Print \"x\"\n    End With",
        "With z\n        Call .b(1)\n    End With",
        "With z\n        Call .a.b\n    End With",
        "With z\n        .a = .b\n    End With",
        "With z\n        .a.b = .c\n    End With",
    ];

    // ANTLR's own simulator in the given mode. SLL bails on the first error, as the language server's first stage does.
    private static (string Tree, int Errors) Parse(string statement, PredictionMode mode) => ParseModule(InSub(statement), mode);

    private static (string Tree, int Errors) ParseModule(string code, PredictionMode mode)
    {
        var lexer = new VisualBasic6Lexer(new AntlrInputStream(code));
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
