using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using Antlr4.Runtime.Misc;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A member name with <c>(</c> right after it is the member's call or index (#6961). SLL predicts without the caller's
/// context, so where a later operator kept the bare-member reading alive it took that reading, and the whole module was
/// parsed again in LL before F5 could start. <c>UdtArrayTests</c> runs ReDim of a member array, where the member stays bare.
/// </summary>
public class IndexedMemberPredictionTests : BaseVBTestFixture
{
    [Theory]
    [MemberData(nameof(Statements))]
    public void The_module_parses_on_the_SLL_path(string statement)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug, written, dialogs), context, new ExecutionEnvironment(),
            InSub(statement));

        vb.ModuleParsePredictionMode.Should().Be(PredictionMode.SLL);
    }

    // The predicate changes which alternative SLL picks, so check it picks LL's: the SLL tree is the LL tree, for every row.
    // LL predicts with the caller's context, so its tree is the reading the module has.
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

    // ANTLR's own simulator in the given mode. SLL bails on the first error, as the interpreter's first stage does.
    private static (string Tree, int Errors) Parse(string statement, PredictionMode mode)
    {
        var lexer = new VB6Lexer(new AntlrInputStream(InSub(statement)));
        lexer.RemoveErrorListeners();
        var parser = new VB6Parser(NextCounterList.Tokens(lexer));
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
