using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A UDT field passed to a ByRef parameter is passed by reference, as a variable is (#1451). The transcript is what
/// <c>vb6.exe</c> logged under en-GB, native and p-code agreeing (the oracle's "A UDT field passed ByRef"): a store through
/// the parameter lands in the field at once, converted into the field's type, so the field reads it while the procedure is
/// still running and keeps it when the procedure fails afterwards.
/// </summary>
public class ByRefFieldTests : BaseVBTestFixture
{
    // #7037, oracle PR #7042: VB6 SP6 native and p-code both log 7 for each of these paths.
    [Theory]
    [InlineData("Bump u.i", "u.i")]
    [InlineData("ReDim u.a(1) : Bump u.a(0)", "u.a(0)")]
    [InlineData("ReDim w.a(1) : Bump w.a(1)", "w.a(1)")]
    [InlineData("Bump u.f(0)", "u.f(0)")]
    [InlineData("Bump g(0).i", "g(0).i")]
    [InlineData("ReDim u.a(1)\nWith u\n    Bump .a(1)\nEnd With", "u.a(1)")]
    [InlineData("ReDim h(0).a(1) : Bump h(0).a(0)", "h(0).a(0)")]
    [InlineData("With g(1)\n    Bump .i\nEnd With", "g(1).i")]
    public async Task An_indexed_or_With_path_passed_ByRef_writes_to_the_target(string call, string target)
    {
        await Run($"""
            Private Type T1
                i As Integer
            End Type
            Private Type U2
                i As Integer
                a() As Integer
                f(1) As Integer
            End Type
            Private Type U3
                a() As Integer
            End Type
            Private u As U2
            Private g(1) As T1
            Private h(1) As U3
            Private Sub Bump(ByRef x As Integer)
                x = 7
            End Sub
            Sub Main()
                Dim w As U2
                {call}
                Debug.Print {target}
            End Sub
            Main

            """);

        AssertDebugLog([(short)7]);
    }

    // #8197, VB6 SP6 native and p-code, "An element of an array inside a Variant" in the oracle's
    // an-array-element-passed-byref.md. A Long array keeps its element's type.
    [Theory]
    [InlineData("x = Array(1, Array(2, 3)): PutS x(1)(0)", "x(1)(0)", "Integer 7")]
    [InlineData("x = Array(1, Array(2, Array(3, 4))): PutS x(1)(1)(0)", "x(1)(1)(0)", "Integer 7")]
    [InlineData("v(1) = Array(1, 2): PutS v(1)(0)", "v(1)(0)", "Integer 7")]
    [InlineData("x = Array(1, l): PutS x(1)(0)", "x(1)(0)", "Long 7")]
    [InlineData("x = Array(1, l): PutL x(1)(0)", "x(1)(0)", "Long 3")]
    [InlineData("u.V = Array(1, 2): PutS u.V(1)", "u.V(1)", "Integer 7")]
    [InlineData("au(1).V = Array(1, 2): PutS au(1).V(0)", "au(1).V(0)", "Integer 7")]
    [InlineData("With u: .V = Array(1, 2): PutS .V(1): End With", "u.V(1)", "Integer 7")]
    [InlineData("x = Array(1, Array(2, 3)): Swp x(0), x(1)(1)", "x(0)", "Integer 3")]
    [InlineData("x = Array(1, Array(2, 3)): Swp x(0), x(1)(1)", "x(1)(1)", "Integer 1")]
    public async Task An_element_of_an_array_inside_a_Variant_is_passed_by_reference(string call, string target, string expected)
    {
        await Run($"""
            Private Type T1
                V As Variant
            End Type
            Private Sub PutS(p)
                p = 7
            End Sub
            Private Sub PutL(p)
                p = 2.6
            End Sub
            Private Sub Swp(p, q)
                Dim t
                t = p: p = q: q = t
            End Sub
            Sub Main()
                Dim x, v(2), l(2) As Long, u As T1, au(2) As T1
                {call}
                Debug.Print TypeName({target}) & " " & {target}
            End Sub
            Main

            """);

        AssertDebugLog([expected]);
    }

    // #8197, the same page, "What the call locks": what a procedure given the element can't replace until it returns, and what it
    // can. Each gives the error number and what the element holds afterwards.
    [Theory]
    [InlineData("GV = 5", "Inside GV(1)(0)", "10 Integer 2")]
    [InlineData("ReDim Preserve GV(3)", "Inside GV(1)(0)", "10 Integer 2")]
    [InlineData("Erase GV", "Inside GV(1)(0)", "10 Integer 2")]
    [InlineData("GV(1) = 5", "Inside GV(1)(0)", "10 Integer 2")]
    [InlineData("Set GV(1) = New Collection", "Inside GV(1)(0)", "10 Integer 2")]
    [InlineData("GV(0) = 8: GV(1)(1) = 9", "Inside GV(1)(0)", "0 Integer 7")]
    [InlineData("Dim c: c = GV: c(1)(0) = 9", "Inside GV(1)(0)", "0 Integer 7")]
    [InlineData("GV = 5", "Inside Module1.GV(1)(0)", "10 Integer 2")]
    [InlineData("GU.V = 5", "Inside GU.V(1)(0)", "10 Integer 2")]
    [InlineData("GU.V(1) = 5", "Inside GU.V(1)(0)", "10 Integer 2")]
    [InlineData("Dim n As T1: GU = n", "Inside GU.V(1)(0)", "10 Integer 2")]
    [InlineData("", "Inside GV(1)(9)", "9 Integer 2")]
    [InlineData("", "Inside GV(0)(0)", "13 Integer 2")]
    [InlineData("", "Inside (GV(1)(0))", "0 Integer 2")]
    public async Task The_arrays_around_a_nested_element_are_locked_while_a_call_has_it(string during, string call, string expected)
    {
        await RunNested(during, $"""
            On Error Resume Next
            {call}
            Dim e As Long
            e = Err.Number
            Debug.Print e & " " & TypeName({(call.Contains("GU") ? "GU.V" : "GV")}(1)(0)) & " " & {(call.Contains("GU") ? "GU.V" : "GV")}(1)(0)
            """);

        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task The_arrays_around_a_nested_element_can_be_replaced_once_the_call_returns()
    {
        await RunNested("", """
            Inside GV(1)(0)
            GV(1) = 5
            Inside GU.V(1)(0)
            GU.V = 6
            Debug.Print GV(1) & " " & GU.V
            """);

        AssertDebugLog(["5 6"]);
    }

    [Fact]
    public async Task A_nested_elements_last_subscript_is_worked_out_first()
    {
        await RunNested("", """
            Inside GV(Od(1))(Od(0))
            Inside GU.V(Od(1))(Od(0))
            Debug.Print GV(1)(0) & " " & GU.V(1)(0)
            """);

        AssertDebugLog(["Od 0", "Od 1", "Od 0", "Od 1", "7 7"]);
    }

    // #8203, VB6 SP6 native and p-code, "Storing over an array that a Type's Variant field holds" in the oracle's
    // an-array-element-passed-byref.md. Each gives the error number, then the field's type and value.
    [Theory]
    [InlineData("GU.V = 6", "0 Integer 6")]
    [InlineData("With GU: .V = 6: End With", "0 Integer 6")]
    [InlineData("GU.V = \"x\"", "0 String x")]
    [InlineData("GU.V = Split(\"a b\"): GU.V = 6", "0 Integer 6")]
    [InlineData("GU.V = Empty", "0 Empty ")]
    [InlineData("GU.V = Null", "0 Null ")]
    [InlineData("GU.V = CVErr(5)", "0 Error")]
    [InlineData("Dim l(2) As Long: GU.V = l", "0 Long() 2")]
    [InlineData("Dim l(2) As Long: GU.V = l: GU.V = 6", "0 Integer 6")]
    [InlineData("GU.V = GU.V(0)", "0 Integer 1")]
    [InlineData("GU.V = New Collection", "450 Variant() 1")]
    [InlineData("Dim k As New K1: GU.V = k", "438 Variant() 1")]
    public async Task A_Variant_field_takes_any_value_in_place_of_an_array(string store, string expected)
    {
        await RunNested("", $"""
            On Error Resume Next
            {store}
            Dim e As Long, s
            e = Err.Number
            s = e & " " & TypeName(GU.V)
            If IsArray(GU.V) Then
                s = s & " " & UBound(GU.V)
            ElseIf Not IsError(GU.V) Then
                s = s & " " & GU.V
            End If
            Debug.Print s
            """);

        AssertDebugLog([expected]);
    }

    private Task RunNested(string during, string main) => RunClasses($"""
        Private Type T1
            V As Variant
        End Type
        Public GV
        Private GU As T1
        Private Function Od(ByVal i As Integer) As Integer
            Debug.Print "Od " & i
            Od = i
        End Function
        Private Sub Inside(p)
            {during}
            p = 7
        End Sub
        Sub Main()
            GV = Array(1, Array(2, 3))
            GU.V = Array(1, Array(2, 3))
            {main}
        End Sub
        Main

        """, ("K1", "Public S As String\n"));

    [Fact]
    public async Task A_store_through_a_ByRef_parameter_is_visible_in_its_array_field_during_the_call()
    {
        // The element aliases its storage (oracle PR #7042), as the field read during PA does in #1451.
        await Run("""
            Private Type T
                a() As Integer
            End Type
            Private u As T
            Private Sub Bump(ByRef x As Integer)
                x = 7
                Debug.Print u.a(0)
            End Sub
            Sub Main()
                ReDim u.a(1)
                Bump u.a(0)
            End Sub
            Main

            """);

        AssertDebugLog([(short)7]);
    }

    [Fact]
    public async Task A_field_passed_ByRef_is_the_field_itself()
    {
        // HexIDE copied the field into the parameter and never wrote the copy back, so every row but the ByVal and
        // parenthesised ones kept 7.
        await Run(""""
            Private Type Inner
                y As Long
            End Type
            Private Type T
                l As Long
                s As String
                v As Variant
                inner As Inner
            End Type
            Private g As T
            Private Function Show(ByVal v As Variant) As String
                Show = TypeName(v) & " [" & CStr(v) & "]"
            End Function
            Private Sub PL(x As Long)
                x = "9"
            End Sub
            Private Sub PS(x As String)
                x = x & "!"
            End Sub
            Private Sub PV(x As Variant)
                x = 12
            End Sub
            Private Sub PVS(x As Variant)
                x = "hello"
            End Sub
            Private Sub PU(x)
                Debug.Print "  PU sees " & Show(x)
                x = 2.5
            End Sub
            Private Sub PE(x As Long)
                x = 5
                Err.Raise 5
            End Sub
            Private Sub PA(x As Long)
                x = 3
                Debug.Print "  inside, g.l is " & g.l
            End Sub
            Private Sub PBV(ByVal x As Long)
                x = 99
            End Sub
            Dim u As T
            On Error Resume Next
            u.l = 7: Err.Clear: PL u.l: Debug.Print "PL u.l: " & Show(u.l) & " err " & Err.Number
            u.s = "a": Err.Clear: PS u.s: Debug.Print "PS u.s: " & Show(u.s) & " err " & Err.Number
            u.l = 7: Err.Clear: PV u.l: Debug.Print "PV u.l: " & Show(u.l) & " err " & Err.Number
            u.l = 7: Err.Clear: PVS u.l: Debug.Print "PVS u.l: " & Show(u.l) & " err " & Err.Number
            u.v = 7: Err.Clear: PVS u.v: Debug.Print "PVS u.v: " & Show(u.v) & " err " & Err.Number
            u.l = 7: Err.Clear: PU u.l: Debug.Print "PU u.l: " & Show(u.l) & " err " & Err.Number
            u.inner.y = 1: Err.Clear: PL u.inner.y: Debug.Print "PL u.inner.y: " & Show(u.inner.y) & " err " & Err.Number
            u.l = 7: Err.Clear: PE u.l: Debug.Print "PE u.l: " & Show(u.l) & " err " & Err.Number
            g.l = 1: Err.Clear: PA g.l: Debug.Print "PA g.l: " & Show(g.l) & " err " & Err.Number
            u.l = 7: Err.Clear: PBV u.l: Debug.Print "PBV u.l: " & Show(u.l) & " err " & Err.Number
            u.l = 7: Err.Clear: PL (u.l): Debug.Print "PL (u.l): " & Show(u.l) & " err " & Err.Number

            """");

        AssertDebugLog([.. """
            PL u.l: Long [9] err 0
            PS u.s: String [a!] err 0
            PV u.l: Long [12] err 0
            PVS u.l: Long [7] err 13
            PVS u.v: String [hello] err 0
              PU sees Long [7]
            PU u.l: Long [2] err 0
            PL u.inner.y: Long [9] err 0
            PE u.l: Long [5] err 5
              inside, g.l is 3
            PA g.l: Long [3] err 0
            PBV u.l: Long [7] err 0
            PL (u.l): Long [7] err 0
            """.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).Select(l => new Vb6Value(l))]);
    }

    [Fact]
    public async Task A_field_passed_on_through_a_second_ByRef_parameter_is_still_the_field()
    {
        // Measured: `PL2 u.l`, where PL2(y As Long) calls `PL y`, leaves 9.
        await Run("""
            Private Type T
                l As Long
            End Type
            Private Sub PL(x As Long)
                x = "9"
            End Sub
            Private Sub PL2(y As Long)
                PL y
            End Sub
            Dim u As T
            u.l = 7
            PL2 u.l
            Debug.Print TypeName(u.l) & " " & u.l

            """);

        AssertDebugLog([new Vb6Value("Long 9")]);
    }

    [Fact]
    public async Task A_field_passed_ByRef_reads_as_the_field_does()
    {
        // Measured: given `u.i As Integer` holding 5, `x * 7000` overflows in `PI(x As Integer)`, as it does for an Integer
        // variable, and is 35000 in a Variant or untyped parameter. A Variant field is 35000 in either. HexIDE read every one
        // as a Variant's until the parameter's slot was declared as the field is.
        await Run("""
            Private Type T
                i As Integer
                v As Variant
            End Type
            Private Sub PI(x As Integer)
                On Error Resume Next
                Dim r As Variant
                r = x * 7000
                Debug.Print "PI " & TypeName(x) & " " & r & " err " & Err.Number
            End Sub
            Private Sub PV(x As Variant)
                On Error Resume Next
                Dim r As Variant
                r = x * 7000
                Debug.Print "PV " & TypeName(x) & " " & r & " err " & Err.Number
            End Sub
            Private Sub PU(x)
                On Error Resume Next
                Dim r As Variant
                r = x * 7000
                Debug.Print "PU " & TypeName(x) & " " & r & " err " & Err.Number
            End Sub
            Dim u As T
            u.i = 5: u.v = 5
            PI u.i: Err.Clear
            PV u.i: Err.Clear
            PU u.i: Err.Clear
            PV u.v: Err.Clear
            PU u.v

            """);

        AssertDebugLog([
            new Vb6Value("PI Integer  err 6"),
            new Vb6Value("PV Integer 35000 err 0"),
            new Vb6Value("PU Integer 35000 err 0"),
            new Vb6Value("PV Integer 35000 err 0"),
            new Vb6Value("PU Integer 35000 err 0")]);
    }
}
