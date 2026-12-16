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
