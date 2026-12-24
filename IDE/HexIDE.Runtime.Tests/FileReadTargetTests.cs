using System.IO;
using System.Text;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What <c>Line Input #</c> and <c>Input #</c> can read into (#7977): a variable, an array's element or a Type's field. Every
/// row is what vb6.exe gave, native and p-code alike, under en-GB: docs/vb6-fidelity-oracle/what-line-input-and-input-can-read-into.md.
/// Each gives the error number, what the target holds afterwards, and the next line left in the file, <c>(end)</c> for none.
/// </summary>
public class FileReadTargetTests : BaseVBTestFixture, IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("hexide-read-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    // `|` stands for a line's end in a file's text.
    [Theory]
    [InlineData("x y,2|two", "Input #1, a(1)", "T(a(1))", "0 String[x y] next=2")]
    [InlineData("3,4|two", "Input #1, l(1)", "T(l(1))", "0 Long[3] next=4")]
    [InlineData("abcdef,4|two", "Input #1, f(1)", "T(f(1))", "0 String[abc] next=4")]
    [InlineData("abc,4|two", "Input #1, l(1)", "T(l(1))", "0 Long[0] next=4")]
    [InlineData("40000,4|two", "Input #1, n(1)", "T(n(1))", "6 Integer[0] next=4")]
    [InlineData("3,4|two", "Input #1, v(1)", "T(v(1))", "0 Integer[3] next=4")]
    [InlineData("abc,4|two", "Input #1, v(1)", "T(v(1))", "0 String[abc] next=4")]
    [InlineData("x,4|two", "Input #1, u.S", "T(u.S)", "0 String[x] next=4")]
    [InlineData("3,4|two", "Input #1, u.N", "T(u.N)", "0 Integer[3] next=4")]
    [InlineData("x,4|two", "Input #1, Module1.GA(1)", "T(GA(1))", "0 String[x] next=4")]
    [InlineData("3,4|two", "Input #1, u.V", "T(u.V)", "0 Integer[3] next=4")]
    [InlineData("abcdef,4|two", "Input #1, u.F", "T(u.F)", "0 String[abc] next=4")]
    [InlineData("x,4|two", "Input #1, u.A(1)", "T(u.A(1))", "0 String[x] next=4")]
    [InlineData("x,4|two", "With u: Input #1, .S, .N: End With", "T(u.S) & T(u.N)", "0 String[x]Integer[4] next=two")]
    [InlineData("2,b,c|two", "Input #1, i, a(i)", "T(i) & T(a(0)) & T(a(2))", "0 Integer[2]String[b]String[] next=c")]
    [InlineData("1,2,x|two", "Input #1, a(0), l(1), u.S", "T(a(0)) & T(l(1)) & T(u.S)",
        "0 String[1]Long[2]String[x] next=two")]
    [InlineData("p,q,r|two", "Input #1, a(0), a(9), a(1)", "T(a(0)) & T(a(1))", "9 String[]String[] next=p,q,r")]
    [InlineData("p,q,r|two", "Input #1, a(0), l(1), a(1)", "T(a(0)) & T(l(1)) & T(a(1))",
        "0 String[p]Long[0]String[r] next=two")]
    [InlineData("p|q|r", "Input #1, a(0), a(1), a(2)", "T(a(0)) & T(a(1)) & T(a(2))",
        "0 String[p]String[q]String[r] next=(end)")]
    [InlineData("p|q", "a(2) = \"kept\": Input #1, a(0), a(1), a(2)", "T(a(0)) & T(a(1)) & T(a(2))",
        "62 String[p]String[q]String[kept] next=(end)")]
    [InlineData("one|two|three", "x = PS(a(1))", "T(a(1)) & T(x)", "0 String[one]String[one] next=two")]
    [InlineData("one|two|three", "x = PV(a(1))", "T(a(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "x = PS(u.S)", "T(u.S)", "0 String[one] next=two")]
    [InlineData("3|two", "x = PV(l(1))", "T(l(1))", "13 Long[0] next=3")]
    [InlineData("abc|two", "x = PV(l(1))", "T(l(1))", "13 Long[0] next=abc")]
    [InlineData("one|two|three", "Line Input #1, a(1)", "T(a(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, dy(1)", "T(dy(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, GA(1)", "T(GA(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, Module1.GA(1)", "T(Module1.GA(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, m(1, 2)", "T(m(1, 2))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, v(1)", "T(v(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, x(1)", "T(x(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, f(1)", "T(f(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, a(9)", "T(\"-\")", "9 String[-] next=one")]
    [InlineData("one|two|three", "Line Input #1, a(-1)", "T(\"-\")", "9 String[-] next=one")]
    [InlineData("one|two|three", "Line Input #1, au(9).S", "T(\"-\")", "9 String[-] next=one")]
    [InlineData("one|two|three", "Line Input #1, x(9)", "T(\"-\")", "9 String[-] next=one")]
    [InlineData("one|two|three", "Line Input #1, s: Line Input #1, s: Line Input #1, a(1): Line Input #1, a(1)", "T(a(1))",
        "62 String[three] next=(end)")]
    [InlineData("one|two|three", "a(1) = \"kept\": Seek #1, LOF(1) + 1: Line Input #1, a(1)", "T(a(1))",
        "62 String[kept] next=(end)")]
    [InlineData("one|two|three", "a(1) = \"kept\": Seek #1, LOF(1) + 1: Line Input #1, a(9)", "T(a(1))",
        "9 String[kept] next=(end)")]
    [InlineData("one|two|three", "Close #1: Line Input #1, a(9)", "\"-\"", "9 - next=(end)")]
    [InlineData("one|two|three", "Close #1: Line Input #1, a(1)", "\"-\"", "52 - next=(end)")]
    [InlineData("one|two|three", "Line Input #1, u.S", "T(u.S)", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, Module1.GU.S", "T(Module1.GU.S)", "0 String[one] next=two")]
    [InlineData("one|two|three", "With u: Line Input #1, .S: End With", "T(u.S)", "0 String[one] next=two")]
    [InlineData("one|two|three", "With au(1): Line Input #1, .A(1): End With", "T(au(1).A(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, u.V", "T(u.V)", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, u.F", "T(u.F)", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, u.A(1)", "T(u.A(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, u.T.S", "T(u.T.S)", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, au(1).A(2)", "T(au(1).A(2))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, au(1).T.S", "T(au(1).T.S)", "0 String[one] next=two")]
    [InlineData("1|2|three", "Line Input #1, a(Nx())", "T(a(0)) & T(a(1)) & T(a(2))",
        "0 String[]String[2]String[] next=three")]
    [InlineData("one|two|three", "i = 1: Line Input #1, a(i)", "T(a(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, Module1.G", "T(Module1.G)", "0 String[one] next=two")]
    [InlineData("one|two|three", "Line Input #1, x", "T(x)", "0 String[one] next=two")]
    [InlineData("|two", "Line Input #1, s", "T(s)", "0 String[] next=two")]
    [InlineData("3,4|two", "x = IV(l(1))", "T(l(1)) & T(x)", "0 Long[3]String[Long 3] next=4")]
    [InlineData("abc,4|two", "x = IV(l(1))", "T(l(1)) & T(x)", "0 Long[0]String[Long 0] next=4")]
    [InlineData("1.5,4|two", "x = IV(l(1))", "T(l(1)) & T(x)", "0 Long[2]String[Long 2] next=4")]
    [InlineData("3,4|two", "x = IV(a(1))", "T(a(1)) & T(x)", "0 String[3]String[String 3] next=4")]
    [InlineData("x y,4|two", "x = IV(u.S)", "T(u.S)", "0 String[x y] next=4")]
    [InlineData("3|two", "x = PV(i)", "T(i)", "13 Integer[0] next=3")]
    [InlineData("3,4|two", "x = IV(v(1))", "T(v(1)) & T(x)", "0 Integer[3]String[Integer 3] next=4")]
    [InlineData("one|two|three", "v(1) = \"kept\": Seek #1, LOF(1) + 1: Input #1, v(1)", "T(v(1))", "62 Empty next=(end)")]
    [InlineData("one|two|three", "u.V = \"kept\": Seek #1, LOF(1) + 1: Input #1, u.V", "T(u.V)", "62 Empty next=(end)")]
    [InlineData("one|two|three", "u.S = \"kept\": Seek #1, LOF(1) + 1: Input #1, u.S", "T(u.S)", "62 String[kept] next=(end)")]
    [InlineData("one|two|three", "l(1) = 7: Seek #1, LOF(1) + 1: Input #1, l(1)", "T(l(1))", "62 Long[7] next=(end)")]
    [InlineData("one|two|three", "v(1) = \"kept\": Seek #1, LOF(1) + 1: Line Input #1, v(1)", "T(v(1))",
        "62 String[kept] next=(end)")]
    [InlineData("one|two|three", "x = \"kept\": Seek #1, LOF(1) + 1: Line Input #1, x", "T(x)", "62 String[kept] next=(end)")]
    [InlineData("one|two|three", "f(1) = \"abc\": Seek #1, LOF(1) + 1: Line Input #1, f(1)", "T(f(1))",
        "62 String[abc] next=(end)")]
    [InlineData("x|two", "f(1) = \"abc\": Line Input #1, f(1)", "T(f(1))", "0 String[x  ] next=two")]
    [InlineData("x,4|two", "f(1) = \"abc\": Input #1, f(1)", "T(f(1))", "0 String[x  ] next=4")]
    [InlineData("abcdef|two", "Line Input #1, u.F", "T(u.F)", "0 String[abc] next=two")]
    [InlineData("x|two", "x = PV(f(1))", "T(f(1))", "0 String[x  ] next=two")]
    [InlineData("x|two", "x = PS(f(1))", "T(f(1))", "0 String[x  ] next=two")]
    [InlineData("one|two|three", "Set x = k: Line Input #1, x", "T(x)", "0 String[one] next=two")]
    [InlineData("one|two|three", "x = Null: Line Input #1, x", "T(x)", "0 String[one] next=two")]
    [InlineData("3,4", "Set x = k: Input #1, x", "T(x)", "0 Integer[3] next=4")]
    [InlineData("3,4", "x = Array(1, 2): Input #1, x", "T(x)", "0 Integer[3] next=4")]
    [InlineData("3,4", "Set v(1) = k: Input #1, v(1)", "T(v(1))", "0 Integer[3] next=4")]
    [InlineData("one|two|three", "dy(1) = \"kept\": Erase dy: Line Input #1, dy(1)", "\"-\"", "9 - next=one")]
    [InlineData("1|2|3", "Input #1, a(Nx()), a(2)", "T(a(0)) & T(a(1)) & T(a(2))", "0 String[]String[2]String[3] next=(end)")]
    [InlineData("5,6", "Close #1: Input #1, a(9)", "\"-\"", "9 - next=(end)")]
    [InlineData("5,6", "Input #7, a(9)", "\"-\"", "9 - next=5,6")]
    [InlineData("5,6", "Input #1, a(0), a(1), a(2)", "T(a(0)) & T(a(1)) & T(a(2))",
        "62 String[5]String[6]String[] next=(end)")]
    [InlineData("3|two", "l(1) = 9: x = l: Line Input #1, x(1)", "T(x(1)) & T(l(1))", "13 Long[9]Long[9] next=3")]
    [InlineData("abc|two", "l(1) = 9: x = l: Line Input #1, x(1)", "T(x(1))", "13 Long[9] next=abc")]
    [InlineData("one|two|three", "x = a: Line Input #1, x(1)", "T(x(1)) & T(a(1))", "0 String[one]String[] next=two")]
    [InlineData("3,4|two", "l(1) = 9: x = l: Input #1, x(1)", "T(x(1))", "0 Long[3] next=4")]
    [InlineData("abc,4|two", "l(1) = 9: x = l: Input #1, x(1)", "T(x(1))", "0 Long[0] next=4")]
    [InlineData("1.5,4|two", "l(1) = 9: x = l: Input #1, x(1)", "T(x(1))", "0 Long[2] next=4")]
    [InlineData("3,4|two", "x = a: Input #1, x(1)", "T(x(1))", "0 String[3] next=4")]
    [InlineData("one|two|three", "x = a: Seek #1, LOF(1) + 1: x(1) = \"kept\": Input #1, x(1)", "T(x(1))",
        "62 String[kept] next=(end)")]
    [InlineData("3,4|two", "x = v: Input #1, x(1)", "T(x(1))", "0 Integer[3] next=4")]
    [InlineData("one|two|three", "x = v: Line Input #1, x(1)", "T(x(1))", "0 String[one] next=two")]
    [InlineData("a|b|c", "i = 0: Do Until EOF(1): Line Input #1, a(i): i = i + 1: Loop", "T(i) & T(a(0)) & T(a(2))",
        "0 Integer[3]String[a]String[c] next=(end)")]
    [InlineData("n,1|m,2", "i = 0: Do Until EOF(1): Input #1, au(i).S, au(i).N: i = i + 1: Loop", "T(i) & T(au(0).S) & T(au(1).S) & T(au(1).N)",
        "0 Integer[2]String[n]String[m]Integer[2] next=(end)")]
    [InlineData("one|two|three", "x = Array(1, Array(2, 3)): Line Input #1, x(1)(0)", "T(x(1)(0))", "0 String[one] next=two")]
    [InlineData("3,4", "x = Array(1, Array(2, 3)): Input #1, x(1)(0)", "T(x(1)(0))", "0 Integer[3] next=4")]
    [InlineData("one|two|three", "u.V = Array(1, 2): Line Input #1, u.V(1)", "T(u.V(1))", "0 String[one] next=two")]
    [InlineData("one|two|three", "x = OwnS()", "T(x)", "0 String[one] next=two")]
    [InlineData("one|two|three", "x = OwnV()", "T(x)", "0 String[one] next=two")]
    [InlineData("3,4", "x = OwnL()", "T(x)", "0 Long[3] next=4")]
    [InlineData("one|two|three", "x = VB(\"q\")", "T(x)", "0 String[one] next=two")]
    public async Task A_value_read_goes_where_vb6_puts_it(string file, string statement, string shown, string expected)
    {
        await RunRow(file, statement, shown);
        AssertDebugLog([expected]);
    }

    // VB6 refuses these while compiling, and HexIDE as the statement runs: nothing is read, and On Error doesn't catch it.
    [Theory]
    [InlineData("Line Input #1, KC", "Variable required")]
    [InlineData("Input #1, k.P", "Variable required")]
    [InlineData("Line Input #1, o.P", "Variable required")]
    [InlineData("Line Input #1, o", "Type mismatch")]
    [InlineData("Line Input #1, k.P", "Variable required")]
    [InlineData("Line Input #1, u", "Type mismatch")]
    [InlineData("Line Input #1, a", "Type mismatch")]
    [InlineData("Input #1, k.S", "Variable required")]
    [InlineData("Line Input #1, l(1)", "Type mismatch")]
    [InlineData("Line Input #1, u.N", "Type mismatch")]
    [InlineData("Line Input #1, k.S", "Variable required")]
    [InlineData("Line Input #1, k.N", "Variable required")]
    [InlineData("Line Input #1, i", "Type mismatch")]
    [InlineData("Input #1, u", "Type mismatch")]
    [InlineData("Input #1, o", "Type mismatch")]
    [InlineData("Input #1, k", "Type mismatch")]
    public async Task A_target_vb6_refuses_is_refused_with_its_words(string statement, string message)
    {
        var run = () => RunRow("3|two", statement, "0");
        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage($"*{message}*");
    }

    // VB6 reads into a copy of the array and drops it, and refuses a property that takes the argument itself. HexIDE says so
    // rather than losing a line of the file.
    [Fact]
    public async Task An_element_of_an_array_a_class_gives_is_refused_by_name()
    {
        var run = () => RunRow("3|two", "Line Input #1, k.AV(1)", "0");
        (await run.Should().ThrowAsync<NotImplementedException>()).WithMessage("*k.AV(1)*");
    }

    private Task RunRow(string file, string statement, string shown)
    {
        File.WriteAllBytes(Path.Combine(dir, "in.txt"), Encoding.Latin1.GetBytes(file.Replace("|", "\r\n") + "\r\n"));
        return RunModulesAndClasses($$"""
            Private Type T2
                S As String
            End Type
            Private Type T1
                S As String
                N As Integer
                L As Long
                V As Variant
                F As String * 3
                A(2) As String
                T As T2
                D As Date
                B As Boolean
            End Type
            Public G As String
            Public GA(2) As String
            Private GU As T1
            Const KC = "c"
            Function T(x) As String
                If IsNull(x) Then
                    T = "Null"
                ElseIf IsEmpty(x) Then
                    T = "Empty"
                Else
                    T = TypeName(x) & "[" & x & "]"
                End If
            End Function
            Sub Done(ByVal e As Long, ByVal s As String)
                Dim r As String
                On Error Resume Next
                r = "(end)"
                Line Input #1, r
                Close #1
                Debug.Print e & " " & s & " next=" & r
            End Sub
            Function Nx() As Integer
                Dim s As String
                Line Input #1, s
                Nx = Val(s)
            End Function
            Function PS(x As String) As String
                Line Input #1, x
                PS = x
            End Function
            Function PV(x) As String
                Line Input #1, x
                PV = x
            End Function
            Function IV(x) As String
                Input #1, x
                IV = TypeName(x) & " " & x
            End Function
            Function OwnS() As String
                Line Input #1, OwnS
            End Function
            Function OwnV()
                Line Input #1, OwnV
            End Function
            Function OwnL() As Long
                Input #1, OwnL
            End Function
            Function VB(ByVal s As String) As String
                Line Input #1, s
                VB = s
            End Function
            Sub Main()
                Dim a(2) As String, l(2) As Long, n(2) As Integer, v(2), d(2) As Date, b(2) As Boolean, f(2) As String * 3, m(1, 2) As String, u As T1, au(2) As T1, s As String, i As Integer, x, k As New K1, o As Object, w(2) As Double, y(2) As Byte, cu(2) As Currency
                Dim dy() As String, e As Long
                ReDim dy(2)
                x = Array(0, 1, 2)
                Set o = k
                Open "{{Path.Combine(dir, "in.txt")}}" For Input As #1
                On Error GoTo Bad
                {{statement}}
                Done 0, {{shown}}
                Exit Sub
            Bad:
                e = Err.Number
                Done e, {{shown}}
            End Sub
            Main
            """, [], [("K1", """
            Public S As String
            Public N As Integer
            Public AV As Variant
            Private mP As String
            Public Property Get P() As String
                P = mP
            End Property
            Public Property Let P(ByVal x As String)
                mP = "let " & x
            End Property
            Private Sub Class_Initialize()
                AV = Array(0, 1, 2)
            End Sub
            """)]);
    }
}
