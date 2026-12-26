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

        // A space before the dot starts an argument, and a line continuation doesn't (VB6, #8630).
        "With z\n        Foo.Bar .y.z\n    End With",
        "With z\n        Foo.Bar .y.z, 1\n    End With",
        "With z\n        Foo.Bar 1, .y.z\n    End With",
        "With z\n        Foo.Bar.Baz .y.z.w\n    End With",
        "With z\n        .Bar .y.z\n    End With",
        "With z\n        Foo.Bar -.y.z\n    End With",
        "With z\n        Foo.Bar .y.z & .w\n    End With",
        "With z\n        Foo.Bar v:=.y.z\n    End With",
        "With z\n        Call Foo.Bar(.y.z)\n    End With",
        "With z\n        Foo.Bar _\n        .y.z\n    End With",
        "a _\n    .b _\n    .c.Clear 1, 2",
        "a.b(1) _\n    .c(2) _\n    .Add x _\n    , 1",
        "With z\n        a.b _\n            .c _\n            .Take .y.z\n    End With",
        "With z\n        .b _\n            .c.Clear\n    End With",
        "Call a _\n    .b(1) _\n    .c(2)",
        "Picture1 _\n    .Line (0, 0)-(1, 1), 3",
        "Me.Picture1 _\n    .PSet (1, 2), 3",
        "a.b(1) _\n    .Add x",
        "a.b _\n    .c _\n    .Take x",
        "Call a _\n    .c(2)",
        "Call a.b(1) _\n    .c(2)",
        "With z\n        a.b _\n            .Take .y.z\n    End With",
        "With z\n        If x Then Foo.Bar .y.z Else Foo.Bar .w\n    End With",
    ];

    // The quick and the full reading ask the same predicates, so a line both read wrongly passes the rows above. These say which
    // parts a call has.
    [Theory]
    [InlineData("With z\n        Foo.Bar .y.z\n    End With", "Foo", "Bar", ".y.z")]
    [InlineData("With z\n        Foo.Bar .y.z, 1\n    End With", "Foo", "Bar", ".y.z, 1")]
    [InlineData("With z\n        Foo.Bar.Baz .y.z\n    End With", "Foo.Bar", "Baz", ".y.z")]
    [InlineData("With z\n        .Bar .y.z\n    End With", "", "Bar", ".y.z")]
    [InlineData("With z\n        .y.Bar .y.z\n    End With", ".y", "Bar", ".y.z")]
    [InlineData("With z\n        Foo.Bar _\n        .y.z\n    End With", "Foo.Bar.y", "z", "")]
    [InlineData("a.b(1).Clear", "a.b(1)", "Clear", "")]
    [InlineData("a.b(1) _\n    .Add x", "a.b(1)", "Add", "x")]
    [InlineData("a _\n    .b _\n    .Take 1, 2", "a.b", "Take", "1, 2")]
    [InlineData("With z\n        a.b _\n            .Take .y.z\n    End With", "a.b", "Take", ".y.z")]
    [InlineData("a.b(1).c(2).Add 1", "a.b(1).c(2)", "Add", "1")]
    [InlineData("a.b (1)", "a", "b", "(1)")]
    [InlineData("k.F!List1.AddItem \"x\"", "k.F!List1", "AddItem", "\"x\"")]
    [InlineData("k.F!List1.Clear", "k.F!List1", "Clear", "")]
    [InlineData("F1!List1.AddItem \"x\", 1", "F1!List1", "AddItem", "\"x\", 1")]
    [InlineData("rs.Fields!Photo.AppendChunk b", "rs.Fields!Photo", "AppendChunk", "b")]
    [InlineData("With k\n        .F!List1.AddItem \"x\"\n    End With", ".F!List1", "AddItem", "\"x\"")]
    public void A_call_has_these_parts(string statement, string receiver, string member, string arguments)
    {
        var (tree, _, errors) = Read(InSub(statement), PredictionMode.LL);

        errors.Should().Be(0);
        var call = Descendants(tree).OfType<VisualBasic6Parser.ICS_B_MemberProcedureCallContext>().Single();
        static string Text(IParseTree? part) => System.Text.RegularExpressions.Regex.Replace(part?.GetText() ?? "", @"\s*_\r?\n\s*|(?<=^|[^,])\s+|\s+$", "").Trim();
        // A receiver that starts with a dot has a rule of its own.
        (Text(call.iCS_S_MemberCall()) + Text(call.implicitCallStmt_InStmt()), Text(call.ambiguousIdentifier()), Text(call.argsCall())).Should().Be((receiver, member, arguments));
    }

    // VB6 SP6, native and p-code alike (#8630): only a name, or a name's own brackets, takes a dot from the next line.
    [Theory]
    [InlineData("a.Take _\n    .c", "a.Take.c")]
    [InlineData("a.Take _\n.c", "a.Take.c")]
    [InlineData("a.Take _\n _\n        .c 1", "a.Take.c 1")]
    [InlineData("a _\n    .Take .c", "a.Take .c")]
    [InlineData("Call a _\n    .c(2)", "Call a.c(2)")]
    [InlineData("Me _\n    .Show 1", "Me.Show 1")]
    [InlineData("y = parts(1) _\n    .c", "y = parts(1).c")]
    [InlineData("a.b(1) _\n    .Add x", "a.b(1).Add x")]
    [InlineData("a.Name _\n    .c 1", "a.Name.c 1")]
    [InlineData("Print #1, x _\n    .c", "Print #1, x.c")]
    [InlineData("Print #1, \"a\"; _\n    .c", "Print #1, \"a\"; .c")]
    [InlineData("Picture1.Print _\n    .c", "Picture1.Print .c")]
    [InlineData("Picture1.Print (.n) _\n    .c", "Picture1.Print (.n) .c")]
    [InlineData("Picture1.Print \"a\" _\n    .c", "Picture1.Print \"a\" .c")]
    [InlineData("Debug.Assert _\n    .c", "Debug.Assert .c")]
    [InlineData("a.Take 1, _\n    .c", "a.Take 1, .c")]
    [InlineData("y = \"a\" & _\n    .c", "y = \"a\" & .c")]
    [InlineData("If x Then _\n    .c 1", "If x Then .c 1")]
    [InlineData("If Not _\n    .c Then y = 1", "If Not .c Then y = 1")]
    [InlineData("Call _\n    .c(1)", "Call .c(1)")]
    [InlineData("Set y = _\n    .c", "Set y = .c")]
    public void A_line_continued_before_a_dot_reads_like_one_line(string continued, string oneLine)
    {
        static string InWith(string statement) => "With z\n        " + statement + "\n    End With";
        static string WithoutBreaks(string tree) => System.Text.RegularExpressions.Regex.Replace(tree, @"( |_|\\r|\\n)+", " ");
        var (tree, errors) = Parse(InWith(continued), PredictionMode.LL);

        errors.Should().Be(0);
        WithoutBreaks(tree).Should().Be(WithoutBreaks(Parse(InWith(oneLine), PredictionMode.LL).Tree));
    }

    [Theory]
    [InlineData("Call k.F!List1.AddItem(\"x\")")]
    [InlineData("Me.Parent!Picture1.Line (0, 0)-(1, 1), 3")]
    [InlineData("k.F!Picture1.PSet (1, 1)")]
    [InlineData("k.F!Text1.Text = \"x\"")]
    [InlineData("x = k.F!Text1.Text")]
    [InlineData("ReDim a.b!c(1)")]
    [InlineData("If x Then k.F!List1.Clear Else F1!List1.AddItem \"x\"")]
    public void A_dot_and_a_bang_in_one_statement_are_read(string statement) =>
        Parse(statement, PredictionMode.LL).Errors.Should().Be(0);

    private static IEnumerable<IParseTree> Descendants(IParseTree node)
    {
        yield return node;
        for (var i = 0; i < node.ChildCount; i++)
            foreach (var below in Descendants(node.GetChild(i)))
                yield return below;
    }

    // ANTLR's own simulator in the given mode. SLL bails on the first error, as the language server's first stage does.
    private static (string Tree, int Errors) Parse(string statement, PredictionMode mode) => ParseModule(InSub(statement), mode);

    private static (string Tree, int Errors) ParseModule(string code, PredictionMode mode)
    {
        var (tree, parser, errors) = Read(code, mode);
        return (tree.ToStringTree(parser), errors);
    }

    private static (IParseTree Tree, VisualBasic6Parser Parser, int Errors) Read(string code, PredictionMode mode)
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
        var tree = parser.startRule();
        return (tree, parser, errors.Count);
    }

    private sealed class ErrorCount : BaseErrorListener
    {
        public int Count { get; private set; }

        public override void SyntaxError(System.IO.TextWriter output, IRecognizer recognizer, IToken offendingSymbol,
            int line, int charPositionInLine, string msg, RecognitionException e) => Count++;
    }

    private static string InSub(string statement) => "Sub X1()\n    " + statement + "\nEnd Sub\n";
}
