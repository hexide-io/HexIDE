using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What a With holds. Each row is VB6 SP6's own answer
/// (2026-12-24, #7944): docs/vb6-fidelity-oracle/what-a-with-holds.md. `E` stands for the error number so far, which it clears.
/// </summary>
public class WithHoldsItsArrayTests : BaseVBTestFixture
{
    private const string ElementsCode = """
        Private Type T
        L As Long
        S As String
        End Type
        Private Type OT
        I() As T
        End Type
        Private Type CT
        K As Collection
        X As T
        End Type
        Private gA() As T
        Sub Bump(n As Long, x() As T)
        On Error Resume Next
        ReDim x(1 To 8)
        n = n + Err.Number
        Err.Clear
        End Sub
        Sub ExitW(x() As T, r As String)
        With x(1)
        Exit Sub
        End With
        End Sub
        Sub UseR(x() As T, r As String)
        On Error Resume Next
        ReDim x(1 To 8)
        r = r & Err.Number & " "
        End Sub
        Function Raises(x() As T) As String
        On Error GoTo H
        With x(2)
        Err.Raise 5
        End With
        H:
        Raises = Err.Number & " "
        End Function
        Function Leaves() As String
        With gA(2)
        Leaves = "x "
        Exit Function
        End With
        End Function
        Sub Grow()
        ReDim gA(1 To UBound(gA) + 1)
        End Sub
        """;

    public static TheoryData<string, string> Elements => new()
    {
        { "With a(2)\nReDim a(1 To 5)\nE\nr = r & UBound(a) & \" \" & .L\nEnd With\nReDim a(1 To 6)\nE\nr = r & UBound(a)", "10 3 70 6" },
        { "With a(2)\nReDim Preserve a(1 To 5)\nE\nr = r & UBound(a) & \" \" & .L\nEnd With\nReDim Preserve a(1 To 6)\nE\nr = r & UBound(a) & \" \" & a(2).L", "10 3 70 6 7" },
        { "With a(2)\nErase a\nE\nr = r & .L\nEnd With\nErase a\nE", "10 70 " },
        { "With a(2)\n.L = 9\nBump .L, a\nE\nr = r & .L & \" \" & UBound(a)\nEnd With", "0 19 3" },
        { "With a(2)\nExitW a, r\nE\nEnd With\nr = r & UBound(a)", "0 3" },
        { "With a(2)\nGoTo Out\nEnd With\nOut:\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "10 3" },
        { "ReDim o.I(1 To 2)\no.I(1).L = 4\nWith o.I(1)\nReDim Preserve o.I(1 To 5)\nE\nr = r & UBound(o.I) & \" \" & .L\nEnd With", "10 2 4" },
        { "ReDim o.I(1 To 2)\no.I(1).L = 4\nWith o\nReDim Preserve o.I(1 To 5)\nE\nr = r & UBound(o.I) & \" \" & .I(1).L\nEnd With", "0 5 4" },
        { "ReDim b(1 To 2)\nWith a(2)\nWith b(1)\nReDim a(1 To 5)\nE\nReDim b(1 To 5)\nE\nEnd With\nReDim b(1 To 5)\nE\nEnd With\nReDim a(1 To 5)\nE\nr = r & UBound(a) & UBound(b)", "10 10 0 0 55" },
        { "With a(2)\nWith a(2)\nEnd With\nReDim a(1 To 5)\nE\nEnd With\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "10 0 5" },
        { "ReDim c(1 To 2)\nSet c(1).K = New Collection\nWith c(1).K\nReDim c(1 To 5)\nE\nr = r & UBound(c) & \" \" & .Count\nEnd With", "0 5 0" },
        { "ReDim c(1 To 2)\nc(1).X.L = 5\nWith c(1).X\nReDim c(1 To 5)\nE\nr = r & UBound(c) & \" \" & .L\nEnd With", "10 2 5" },
        { "With a(2)\nFor n = 1 To 2\nReDim a(1 To 5)\nE\nNext\nEnd With", "10 10 " },
        { "With a(2)\nUseR a, r\nEnd With\nr = r & UBound(a)", "10 3" },
        { "r = Raises(a)\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "5 0 5" },
        { "ReDim gA(1 To 3)\ngA(2).L = 7\nWith gA(2)\nGrow\nE\nr = r & UBound(gA) & \" \" & .L\nEnd With\nGrow\nE\nr = r & UBound(gA)", "10 3 70 4" },
        { "ReDim gA(1 To 3)\nr = Leaves()\nGrow\nE\nr = r & UBound(gA)", "x 0 4" },
    };

    private const string ShapesCode = """
        Private Type T0
        Q As Long
        End Type
        Private Type T
        L As Long
        I As T0
        End Type
        Private Type OT
        I() As T
        End Type
        Private Type CT
        K As Collection
        X As T
        W As Variant
        End Type
        Private gV As Variant
        Private gA() As T
        Private qA() As OT
        Sub Grow()
        ReDim gA(1 To UBound(gA) + 1)
        End Sub
        Sub GrowV()
        ReDim gV(1 To 7)
        End Sub
        Sub Put2(x() As T)
        x(2).L = 12
        End Sub
        Function Rec1(n As Long) As String
        On Error Resume Next
        With gA(n)
        If n > 1 Then Rec1 = Rec1(n - 1)
        Grow
        Rec1 = Rec1 & Err.Number & " "
        End With
        End Function
        """;

    public static TheoryData<string, string> Shapes => new()
    {
        { "Dim ob() As Collection\nReDim ob(1 To 2)\nSet ob(1) = New Collection\nWith ob(1)\nReDim ob(1 To 5)\nE\nr = r & UBound(ob) & \" \" & .Count\nEnd With", "0 5 0" },
        { "Dim va() As Variant\nReDim va(1 To 2)\nSet va(1) = New Collection\nWith va(1)\nReDim va(1 To 5)\nE\nr = r & UBound(va) & \" \" & .Count\nEnd With", "10 2 0" },
        { "With a(9)\nEnd With\nE\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "9 0 5" },
        { "For n = 1 To 2\nWith a(2)\nGoTo Out\nEnd With\nOut:\nNext\nWith a(2)\nEnd With\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "10 3" },
        { "For n = 1 To 3\nWith a(2)\nIf n < 3 Then GoTo Out\nEnd With\nOut:\nNext\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "0 5" },
        { "For n = 1 To 2\nWith a(2)\nExit For\nEnd With\nNext\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "10 3" },
        { "Do\nWith a(2)\nExit Do\nEnd With\nLoop\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "10 3" },
        { "On Error GoTo H\nWith a(2)\nErr.Raise 5\nEnd With\nGoTo Q\nH:\nr = r & Err.Number & \" \"\nResume Q\nQ:\nOn Error Resume Next\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "5 10 3" },
        { "With a(2)\nWith .I\nReDim a(1 To 5)\nE\nEnd With\nEnd With\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "10 0 5" },
        { "With a(2)\nGoSub S\nEnd With\nReDim a(1 To 5)\nE\nr = r & UBound(a)\nGoTo Z\nS:\nReDim a(1 To 4)\nE\nReturn\nZ:", "10 0 5" },
        { "With a(2)\nWith a(3)\nGoTo Out\nEnd With\nEnd With\nOut:\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "10 3" },
        { "With a(2)\nWith a(3)\nGoTo Out\nEnd With\nOut:\nEnd With\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "10 3" },
        { "ReDim o.I(1 To 2)\nWith o\nWith .I(1)\nReDim o.I(1 To 5)\nE\nEnd With\nReDim o.I(1 To 5)\nE\nEnd With\nr = r & UBound(o.I)", "10 0 5" },
        { "ReDim qA(1 To 2)\nReDim qA(1).I(1 To 2)\nWith qA(1).I(2)\nReDim qA(1).I(1 To 5)\nE\nReDim qA(1 To 5)\nE\nReDim qA(2).I(1 To 5)\nE\nEnd With\nr = r & UBound(qA) & UBound(qA(1).I)", "10 10 0 22" },
        { "ReDim gA(1 To 3)\nr = Rec1(2)\nGrow\nE\nr = r & UBound(gA)", "10 10 10 4" },
        { "ReDim qA(1 To 2)\nWith qA(1)\nReDim .I(1 To 4)\nE\nWith .I(1)\nReDim qA(1).I(1 To 5)\nE\nEnd With\nr = r & UBound(.I)\nEnd With", "0 10 4" },
        { "ReDim gV(1 To 2)\nSet gV(1) = New Collection\nWith gV(1)\nGrowV\nE\nr = r & .Count\nEnd With\nGrowV\nE\nr = r & UBound(gV)", "0 00 7" },
        { "ReDim c(1 To 2)\nSet c(1).W = New Collection\nWith c(1).W\nReDim c(1 To 5)\nE\nr = r & UBound(c) & \" \" & .Count\nEnd With", "10 2 0" },
        { "ReDim gA(1 To 3)\ngA(2).L = 7\nWith gA(2)\nPut2 gA\nr = r & .L & \" \"\nEnd With\nGrow\nE\nr = r & UBound(gA)", "12 0 4" },
    };

    private const string FixedCode = """
        Private Type T
        L As Long
        End Type
        Private Type OT
        I() As T
        End Type
        Private Type OF1
        F(1 To 3) As T
        End Type
        Private Type CT
        K As Collection
        X As T
        End Type
        Private qA() As OT
        Sub Er(n As Long, x() As T, r As String)
        On Error Resume Next
        Erase x
        r = r & Err.Number & " "
        End Sub
        Sub Er2(n As Variant, x() As Variant, r As String)
        On Error Resume Next
        ReDim x(1 To 5)
        r = r & Err.Number & " "
        End Sub
        Function MakeT() As T()
        Dim z() As T
        ReDim z(1 To 6)
        MakeT = z
        End Function
        """;

    public static TheoryData<string, string> Fixed => new()
    {
        { "Dim f(1 To 3) As T\nf(2).L = 7\nWith f(2)\nErase f\nE\nr = r & .L\nEnd With", "0 0" },
        { "Dim g As OF1\ng.F(2).L = 7\nWith g.F(2)\nErase g.F\nE\nr = r & .L\nEnd With", "0 0" },
        { "Dim f(1 To 3) As T\nf(2).L = 7\nEr f(2).L, f, r\nr = r & f(2).L", "0 0" },
        { "ReDim o.I(1 To 2)\no.I(1).L = 4\nWith o.I(1)\no.I = a\nE\nr = r & UBound(o.I) & \" \" & .L\nEnd With", "10 2 4" },
        { "Dim p2 As OT\nReDim p2.I(1 To 5)\nReDim o.I(1 To 2)\no.I(1).L = 4\nWith o.I(1)\no = p2\nE\nr = r & UBound(o.I) & \" \" & .L\nEnd With", "0 5 4" },
        { "ReDim qA(1 To 2)\nReDim qA(1).I(1 To 2)\nWith qA(1).I(2)\nErase qA(1).I\nE\nErase qA\nE\nEnd With\nr = r & UBound(qA) & UBound(qA(1).I)", "10 10 22" },
        { "With a(2)\n.L = 8\na(2).L = a(2).L + 1\nr = r & .L\nEnd With\nr = r & a(2).L", "99" },
        { "Dim p2 As OT\nReDim p2.I(1 To 5)\nReDim qA(1 To 2)\nReDim qA(1).I(1 To 2)\nWith qA(1).I(2)\nqA(1) = p2\nE\nEnd With\nr = r & UBound(qA(1).I)", "0 5" },
        { "Dim va() As Variant\nReDim va(1 To 2)\nSet va(1) = New Collection\nEr2 va(1), va, r\nr = r & UBound(va)", "10 2" },
        { "ReDim c(1 To 2)\nWith c(1)\nSet .K = New Collection\nWith .K\nReDim c(1 To 3)\nE\nEnd With\nEnd With\nReDim c(1 To 3)\nE\nr = r & UBound(c)", "10 0 3" },
        { "With a(1)\nWith a(2)\nEnd With\nReDim a(1 To 5)\nE\nEnd With\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "10 0 5" },
        { "Dim s2(1 To 2, 1 To 2) As T, d2() As T\nReDim d2(1 To 2, 1 To 2)\nWith d2(2, 1)\nReDim d2(1 To 3, 1 To 3)\nE\nEnd With\nr = r & UBound(d2)", "10 2" },
        { "With a(2)\nWith a(9)\nEnd With\nE\nEnd With\nReDim a(1 To 5)\nE\nr = r & UBound(a)", "9 0 5" },
    };

    private const string CallsCode = """
        Private Type T
        L As Long
        End Type
        Private Type OT
        I() As T
        End Type
        Private Type OF1
        F(1 To 3) As T
        End Type
        Private Type CT
        K As Collection
        X As T
        End Type
        Private qA() As OT
        Sub Er3(n As T, x() As T, r As String)
        On Error Resume Next
        Erase x
        r = r & Err.Number & " " & n.L & " "
        End Sub
        Sub Er4(n As Long, x() As Long, r As String)
        On Error Resume Next
        Erase x
        r = r & Err.Number & " " & n & " "
        End Sub
        Sub Er5(n As Variant, x() As Variant, r As String)
        On Error Resume Next
        Erase x
        r = r & Err.Number & " " & TypeName(n) & " "
        End Sub
        Sub Er6(n As Long, x As OF1, r As String)
        On Error Resume Next
        Erase x.F
        r = r & Err.Number & " " & n & " "
        End Sub
        Sub Er7(n As Long, r As String)
        On Error Resume Next
        Erase qA(1).I
        r = r & Err.Number & " ": Err.Clear
        Erase qA
        r = r & Err.Number & " "
        End Sub
        """;

    public static TheoryData<string, string> Calls => new()
    {
        { "Dim f(1 To 3) As T\nf(2).L = 7\nEr3 f(2), f, r\nr = r & f(2).L", "0 0 0" },
        { "Dim f(1 To 3) As Long\nf(2) = 7\nEr4 f(2), f, r\nr = r & f(2)", "0 0 0" },
        { "Dim f(1 To 3) As Variant\nf(1) = 7: f(2) = 8\nFor Each v In f\nErase f\nE\nr = r & TypeName(v) & \" \"\nNext", "10 Integer 10 Integer 10 Empty " },
        { "Dim f(1 To 3) As Variant\nf(2) = 7\nEr5 f(2), f, r\nr = r & TypeName(f(2))", "0 Empty Empty" },
        { "Dim g As OF1\ng.F(2).L = 7\nEr6 g.F(2).L, g, r\nr = r & g.F(2).L", "0 0 0" },
        { "ReDim qA(1 To 2)\nReDim qA(1).I(1 To 2)\nEr7 qA(1).I(2).L, r\nr = r & UBound(qA) & UBound(qA(1).I)", "10 10 22" },
    };

    private const string Before = """
        Dim a() As T, b() As T, v As Variant, n As Long, o As OT, c() As CT, e As Long, r As String, lg() As Long
        ReDim a(1 To 3)
        a(2).L = 7
        """;

    [Theory]
    [MemberData(nameof(Elements))]
    public Task An_element_it_is_on_keeps_the_array_as_it_is(string body, string expected) => Check(ElementsCode, body, expected);

    [Theory]
    [MemberData(nameof(Shapes))]
    public Task The_array_stays_held_until_its_End_With_or_the_end_of_the_procedure(string body, string expected) => Check(ShapesCode, body, expected);

    [Theory]
    [MemberData(nameof(Fixed))]
    public Task A_fixed_array_can_be_erased_under_it(string body, string expected) => Check(FixedCode, body, expected);

    [Theory]
    [MemberData(nameof(Calls))]
    public Task A_call_that_has_an_element_holds_it_the_same_way(string body, string expected) => Check(CallsCode, body, expected);

    private async Task Check(string types, string body, string expected)
    {
        var lines = string.Join("\n", body.Split('\n').Select(line => line == "E" ? "r = r & Err.Number & \" \": Err.Clear" : line));
        await Run(types + "\nFunction Go() As String\n" + Before + "\nOn Error Resume Next\n" + lines + "\nGo = r\nEnd Function\nSub Main()\nDebug.Print Go()\nEnd Sub\nMain");
        AssertDebugLog([expected]);
    }

    // Written with the module's or the project's name in front it's the same array (measured, #8455).
    [Theory]
    [InlineData("With a(2)\nTouch .L\nEnd With\nSay a(2).L", "t10 9")]
    [InlineData("With Module1.a(2)\nTouch .L\nEnd With\nSay a(2).L", "t10 9")]
    [InlineData("With Project1.a(2)\nTouch .L\nEnd With\nSay a(2).L", "t10 9")]
    [InlineData("With Project1.Module1.a(2)\nTouch .L\nEnd With\nSay a(2).L", "t10 9")]
    [InlineData("With a(2)\nReDim a(1 To 5)\nSay \"e\" & Err.Number & \" \" & .L\nEnd With\nReDim a(1 To 4)\nSay \"e\" & Err.Number", "e10 7 e10")]
    [InlineData("With Module1.a(2)\nReDim a(1 To 5)\nSay \"e\" & Err.Number & \" \" & .L\nEnd With\nReDim a(1 To 4)\nSay \"e\" & Err.Number", "e10 7 e10")]
    [InlineData("With Project1.Module1.a(2)\nReDim a(1 To 5)\nSay \"e\" & Err.Number & \" \" & .L\nEnd With\nReDim a(1 To 4)\nSay \"e\" & Err.Number", "e10 7 e10")]
    [InlineData("Touch a(2).L\nSay a(2).L", "t10 9")]
    [InlineData("Touch Module1.a(2).L\nSay a(2).L", "t10 9")]
    [InlineData("With r.A(1)\nReDim r.A(5)\nSay \"e\" & Err.Number\nEnd With", "e10")]
    [InlineData("With Module1.r.A(1)\nReDim r.A(5)\nSay \"e\" & Err.Number\nEnd With", "e10")]
    [InlineData("With Module1.r.A(1)\nTouchR .L\nEnd With\nSay r.A(1).L", "t10 9")]
    [InlineData("With Module1.r\nReDim r.A(5)\nSay \"e\" & Err.Number\nEnd With", "e0")]
    [InlineData("With Module1.a(2)\nWith .I\nTouch .L\nEnd With\nEnd With\nSay a(2).I.L", "t10 9")]
    [InlineData("With Module1.a(9)\nx = 1\nEnd With\nSay \"e\" & Err.Number", "e9")]
    [InlineData("With Module1.a(2)\n.L = 8\nEnd With\nSay a(2).L", "8")]
    [InlineData("With Module1.va(1)\nReDim va(5)\nSay \"e\" & Err.Number\nEnd With", "e10")]
    public async Task An_array_with_its_modules_name_is_held_too(string lines, string expected)
    {
        await Run("Public Type TI\nL As Long\nEnd Type\nPublic Type T1\nL As Long\nI As TI\nEnd Type\nPublic Type R1\nA() As T1\nEnd Type\nPublic a() As T1, r As R1, said As String, va() As Variant\n"
            + "Public Sub Say(ByVal s As String)\nsaid = said & \" \" & s\nEnd Sub\n"
            + "Private Sub Touch(x As Long)\nOn Error Resume Next\nReDim a(1 To 5)\nSay \"t\" & Err.Number\nx = 9\nEnd Sub\nPrivate Sub TouchR(x As Long)\nOn Error Resume Next\nReDim r.A(5)\nSay \"t\" & Err.Number\nx = 9\nEnd Sub\n"
            + $"Private Sub Test()\nDim x As Long\nOn Error Resume Next\nReDim a(1 To 3): a(2).L = 7: a(2).I.L = 6: ReDim r.A(3): r.A(1).L = 5: ReDim va(3): Set va(1) = New Collection\n{lines}\nEnd Sub\nTest\nDebug.Print Mid$(said, 2)");
        AssertDebugLog([expected]);
    }

    // docs/vb6-fidelity-oracle/a-control-given-to-a-byref-parameter.md and arrays-copy-wherever-vb6-stores-one.md
    [Theory]
    [InlineData("Dim f(1, 1) As K1", "Set f(i, j) = New K1: f(i, j).Id = i & j", "Erase f", "T00 T10 T01 T11 ")]
    [InlineData("Dim f(1, 1) As H1", "Set f(i, j).O = New K1: f(i, j).O.Id = i & j", "Erase f", "T00 T10 T01 T11 ")]
    [InlineData("Dim f As H2", "Set f.A(i, j) = New K1: f.A(i, j).Id = i & j", "Erase f.A", "T00 T10 T01 T11 ")]
    [InlineData("Dim f(1, 1) As Variant", "Set f(i, j) = New K1: f(i, j).Id = i & j", "Erase f", "T00 T10 T01 T11 ")]
    public async Task Erase_of_a_fixed_array_lets_go_of_its_objects_first_subscript_fastest(string array, string fill, string erase, string expected)
    {
        await RunClasses($"""
            Public said As String
            Private Type H1
                O As K1
            End Type
            Private Type H2
                A(1, 1) As K1
            End Type
            Sub Go()
                {array}, i As Long, j As Long
                For i = 0 To 1: For j = 0 To 1
                {fill}
                Next j, i
                {erase}
                said = said & "after"
            End Sub
            Go
            Debug.Print said
            """, ("K1", "Public Id As String" + "\n" + "Private Sub Class_Terminate()" + "\n" + "said = said & " + '"' + "T" + '"' + " & Id & " + '"' + " " + '"' + "\n" + "End Sub"));

        AssertDebugLog([expected + "after"]);
    }
}
