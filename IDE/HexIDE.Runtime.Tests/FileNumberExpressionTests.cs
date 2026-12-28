using Antlr4.Runtime.Atn;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What may stand after the <c>#</c> of a file number, and where. Every row is vb6.exe's own answer, native code and p-code alike
/// (SP6, docs/vb6-fidelity-oracle/file-number-hashes-and-date-literals.md, #8787).
/// </summary>
public sealed class FileNumberExpressionTests : BaseVBTestFixture, IDisposable
{
    private readonly string path = Path.GetTempFileName();

    public void Dispose() => File.Delete(path);

    private const string Declarations = """
        Private Type Inner
            c As Integer
            d(0 To 2) As Integer
            e(0 To 1, 0 To 1) As Integer
        End Type
        Private Type Outer
            b(0 To 2) As Inner
            n As Inner
            q(0 To 2) As Integer
        End Type
        Public v As Outer
        Public Function Num(ByVal i As Integer) As Integer
            Num = 7
        End Function
        Public Function Nought() As Integer
            Nought = 7
        End Function
        Public Property Get Prop() As Integer
            Prop = 7
        End Property

        """;

    private string Everywhere(string setUp, string number) => $"""
        {Declarations}
        Sub Go()
            Dim s As String, i As Integer
            i = 7
            {setUp}
            Open "{path}" For Output As #{number}
            Print #{number}, "one two"
            Close #{number}
            Open "{path}" For Input As #{number}
            Line Input #{number}, s
            Close #{number}
            Debug.Print s
            Open "{path}" For Input As #{number}
            Debug.Print Input(3, #{number})
            Close #{number}, 8, #9
        End Sub
        Go
        """;

    [Theory]
    [InlineData("Dim a As Outer: a.b(1).c = 7", "a.b(1).c")]
    [InlineData("Dim a As Outer: a.b(1).c = 7", "a.b(i - 6).c")]
    [InlineData("Dim a As Outer: a.b(1).c = 7", " a.b(1).c")]
    [InlineData("Dim a As Outer: a.q(1) = 7", "a.q(1)")]
    [InlineData("Dim a As Outer: a.n.c = 7", "a.n.c")]
    [InlineData("Dim a As Outer: a.n.d(2) = 7", "a.n.d(2)")]
    [InlineData("Dim a As Outer: a.b(1).d(2) = 7", "a.b(1).d(2)")]
    [InlineData("Dim a As Outer: a.b(1).e(1, 0) = 7", "a.b(1).e(1, 0)")]
    [InlineData("Dim a(0 To 2) As Outer: a(1).n.c = 7", "a(1).n.c")]
    [InlineData("Dim a(0 To 2) As Inner: a(1).c = 7", "a(1).c")]
    [InlineData("Dim a(0 To 2) As Outer: a(1).b(2).c = 7", "a(1).b(2).c")]
    [InlineData("Dim a(0 To 2, 0 To 2) As Integer: a(1, 2) = 7", "a(1, 2)")]
    [InlineData("Dim a%(0 To 2): a(1) = 7", "a%(1)")]
    [InlineData("", "Num(1)")]
    [InlineData("", "Nought")]
    [InlineData("", "CStr(7)")]
    [InlineData("", "Prop")]
    [InlineData("", "(3 + 4)")]
    [InlineData("", "3 + 4")]
    [InlineData("", "i - 0")]
    [InlineData("", "i-0")]
    [InlineData("", "i Mod 10")]
    [InlineData("", "-(-7)")]
    [InlineData("", "(i)")]
    [InlineData("", "i%")]
    [InlineData("", "7%")]
    [InlineData("", "7&")]
    [InlineData("", "7#")]
    [InlineData("", "7.2")]
    [InlineData("", "&H7")]
    [InlineData("", "\"7\"")]
    [InlineData("Dim t As String: t = \"7\"", "t")]
    [InlineData("Dim x As Variant: x = 7", "x")]
    [InlineData("Dim c As New Collection: c.Add 7, \"k\"", "c(\"k\")")]
    [InlineData("Dim c As New Collection: c.Add 7, \"k\"", "c.Item(1)")]
    [InlineData("Dim c As New Collection: c.Add 7, \"k\"", "c!k")]
    [InlineData("Dim ifile As Integer: ifile = 7", "ifile")]
    [InlineData("Dim endfile As Integer: endfile = 7", "endfile")]
    [InlineData("Dim elsewhere As Integer: elsewhere = 7", "elsewhere")]
    [InlineData("Dim constant As Integer: constant = 7", "constant")]
    public async Task Any_expression_may_follow_the_hash(string setUp, string number)
    {
        // Without the row's set-up, since `c.Add 7, "k"` behind a colon is read twice by itself. So is a `!`, in `x = c!k` too, until #8529.
        if (!number.Contains('!'))
            new BasicInterpreter(new MockStdLib(debug, written, dialogs), context, new ExecutionEnvironment(), Everywhere("", number))
                .ModuleParsePredictionMode.Should().BeSameAs(PredictionMode.SLL, "a module that reads files is parsed once");

        await Run(Everywhere(setUp, number));

        debug.Select(line => line.Value).Should().Equal("one two", "one");
    }

    [Fact]
    public async Task A_member_of_the_With_may_follow_the_hash()
    {
        await Run($"""
            {Declarations}
            Sub Go()
                Dim a As Outer, b(0 To 3) As Byte, x As Integer
                a.b(1).c = 7
                With a
                    Open "{path}" For Binary As #.b(1).c
                    Put #.b(1).c, , 77
                    Seek #.b(1).c, 1
                    Get #.b(1).c, , x
                    Lock #.b(1).c, 1
                    Unlock #.b(1).c, 1
                    Close #.b(1).c
                End With
                Debug.Print CStr(x)
            End Sub
            Go
            """);

        debug.Select(line => line.Value).Should().Equal("77");
    }

    [Theory]
    [InlineData("Dim d As Double: d = 7.4", "d", "printed")]
    [InlineData("Dim x As Variant: x = \" 7 \"", "x", "printed")]
    [InlineData("Dim t As Date: t = 7", "t", "printed")]
    [InlineData("Dim d As Double: d = 6.5", "d", "52")]
    [InlineData("", "0", "52")]
    [InlineData("Dim t As Boolean: t = True", "t", "52")]
    [InlineData("Dim x As Variant", "x", "52")]
    [InlineData("Dim d As Double: d = 40000", "d", "6")]
    [InlineData("Dim d As Double: d = 3000000000#", "d", "6")]
    [InlineData("Dim x As Variant: x = \"abc\"", "x", "13")]
    [InlineData("Dim x As Variant: x = Array(7)", "x", "13")]
    [InlineData("Dim x As Variant: x = CVErr(5)", "x", "13")]
    [InlineData("Dim x As Variant: x = Null", "x", "94")]
    [InlineData("Dim x As Variant: Set x = Nothing", "x", "91")]
    [InlineData("Dim o As Object", "o", "91")]
    [InlineData("Dim x As Variant: Set x = New Collection", "x", "450")]
    public async Task A_value_that_is_no_file_number_raises_what_it_raises_in_VB6(string setUp, string number, string expected)
    {
        await Run($"""
            {setUp}
            Open "{path}" For Output As #7
            On Error Resume Next
            Print #{number}, "x"
            Debug.Print IIf(Err.Number = 0, "printed", CStr(Err.Number))
            Close #7
            """);

        debug.Select(line => line.Value).Should().Equal(expected);
    }

    [Theory]
    [InlineData("Dim n(0 To 1) As Integer", "n")]
    [InlineData("Dim r As Inner", "r")]
    [InlineData("Dim r As Outer", "r.b")]
    [InlineData("Dim r As Outer", "r.n")]
    public async Task A_whole_array_or_record_doesnt_compile(string setUp, string number)
    {
        var run = () => Run($"{Declarations}\nSub Go()\n{setUp}\nOn Error Resume Next\nClose #{number}\nEnd Sub\nGo");

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Type mismatch");
    }

    [Theory]
    [InlineData("i = #i")]
    [InlineData("s = CStr(#i)")]
    [InlineData("s = EOF(#i)")]
    [InlineData("s = LOF(#(7))")]
    [InlineData("Take #i")]
    [InlineData("Call Take(#i)")]
    [InlineData("Debug.Print #i")]
    [InlineData("Debug.Print \"x\"; #i")]
    [InlineData("Close ##7")]
    public async Task A_hash_anywhere_else_is_a_syntax_error(string statement)
    {
        var run = () => Run($"Sub Take(ByVal n As Integer)\nEnd Sub\nSub Go()\nDim i As Integer, s As String\ni = 7\nOn Error Resume Next\n{statement}\nEnd Sub\nGo");

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Syntax error");
    }

    // VB6 compiles it, and what it prints to wasn't asked.
    [Theory]
    [InlineData("Debug.Print #i, \"x\"")]
    [InlineData("Debug.Print #i + 0, \"x\"")]
    public async Task Debug_Print_to_a_file_number_says_its_not_built(string statement)
    {
        var run = () => Run($"i = 7\n{statement}");

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("Debug.Print to a file number*");
    }

    // A date after the comma, and a bang on either side of it: what follows the number starts something of its own (#8787).
    [Theory]
    [InlineData("7")]
    [InlineData("n")]
    [InlineData("c!k")]
    public async Task What_follows_the_number_is_read_as_before(string number)
    {
        await Run($"""
            Dim n As Integer, c As New Collection, s As String
            n = 7
            c.Add 7, "k"
            Open "{path}" For Output As #{number}
            Write #{number}, #1/2/2000#
            Write #{number}, #1/2/2000#; #1/3/2000#
            Close #{number}: Open "{path}" For Input As #{number}
            Line Input #{number}, s
            Debug.Print s
            Line Input #{number}, s: Close #{number}
            Debug.Print s
            """);

        debug.Select(line => line.Value).Should().Equal("#2000-01-02#", "#2000-01-02#,#2000-01-03#");
    }
}
