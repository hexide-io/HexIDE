using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>Erase w(1)</c> and, in a ParamArray, <c>Erase p(0)</c>: the array that a Variant element holds. VB6 SP6, native and p-code:
/// docs/vb6-fidelity-oracle/erase-of-an-array-in-an-element.md.
/// </summary>
public class EraseOfAnElementTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("Erase w(1)", "w(1)", "error 9")]
    [InlineData("Erase w(0), w(1)", "w(1)", "error 9")]
    [InlineData("Erase w(1)(1)", "w(1)(1)", "error 9")]
    [InlineData("Erase w(1)(1)", "w(1)", "0-1")]
    [InlineData("Erase r.Held(1)", "r.Held(1)", "error 9")]
    [InlineData("Erase Module2.theirs(1)", "Module2.theirs(1)", "error 9")]
    [InlineData("Clear v", "v", "error 9")]
    [InlineData("Clear r.V", "r.V", "error 9")]
    [InlineData("Clear w(1)", "w(1)", "error 9")]
    [InlineData("ClearTwice v", "v", "error 9")]
    [InlineData("ClearBoth v, v", "v", "error 9")]
    [InlineData("ClearAndFill w(1)", "w(1)", "0-0")]
    [InlineData("Erase w(1)(0)", "w(1)", "error 13 0-1")]
    [InlineData("Erase w(2)", "w(1)", "error 13 0-1")]
    [InlineData("Clear 5", "v", "error 13 0-1")]
    [InlineData("Clear w(2)", "v", "error 13 0-1")]
    [InlineData("Clear New Collection", "v", "error 13 0-1")]
    [InlineData("ClearInside v", "v", "error 13 0-1")]
    [InlineData("Erase w(9)", "v", "error 9 0-1")]
    [InlineData("Erase w(1)()", "w(1)", "error 9 0-1")]
    [InlineData("Erase Module2.longs()", "Module2.longs", "error 9")]
    [InlineData("Erase v()", "v", "error 9 0-1")]
    [InlineData("Erase r.V()", "r.V", "error 9 0-1")]
    public async Task What_it_leaves(string statement, string place, string expected)
    {
        await RunModules(Declarations + $"""
            Dim w(2) As Variant, r As Rec, v As Variant
            w(0) = Array(1): w(1) = Array(3, Array(4, 5)): r.V = Array(1, 2): v = Array(1, 2): r.Held(1) = Array(1, 2): Module2.theirs(1) = Array(1, 2): ReDim Module2.longs(3)
            On Error Resume Next
            {statement}
            Debug.Print IIf(Err.Number, "error " & Err.Number & " ", "") & Shown({place})
            """, ("Module2", "Public theirs(2) As Variant, longs() As Long"));
        AssertDebugLog([expected]);
    }

    // The last one goes first, and its index is worked out when its turn comes. What's before the one that fails is left.
    [Theory]
    [InlineData("Erase a, b", "b0 a0 a1 0")]
    [InlineData("Erase a, fixed, w(0), a", "a0 a1 w0 f0 0")]
    [InlineData("Erase a, a", "a0 a1 0")]
    [InlineData("Erase w(Ix(0)), w(Ix(1))", "Ix1 w1 Ix0 w0 0")]
    [InlineData("Erase w(Ix(0)), w(Ix(9)), w(Ix(1))", "Ix1 w1 Ix9 9")]
    [InlineData("Erase a, w(3), b", "b0 13")]
    public async Task From_last_to_first(string statement, string expected)
    {
        await RunModulesAndClasses("""
            Private Function Named(ByVal name As String) As Loud
                Set Named = New Loud
                Named.Name = name
            End Function
            Private Function Ix(ByVal n As Long) As Long
                said = said & "Ix" & n & " "
                Ix = n
            End Function

            """ + $"""
            Dim a() As Object, b() As Object, fixed(1) As Object, w(3) As Variant
            ReDim a(1): ReDim b(1)
            Set a(0) = Named("a0"): Set a(1) = Named("a1"): Set b(0) = Named("b0"): Set fixed(0) = Named("f0")
            w(0) = Array(Named("w0")): w(1) = Array(Named("w1"))
            On Error Resume Next
            {statement}
            Debug.Print said & Err.Number
            """, [("Module2", "Public said As String")],
            [("Loud", "Public Name As String\nPrivate Sub Class_Terminate()\nsaid = said & Name & \" \"\nEnd Sub")]);
        AssertDebugLog([expected]);
    }

    // What a call gives is a copy, so nothing happens to it, without an error.
    [Fact]
    public async Task An_array_that_a_call_gives()
    {
        await RunModulesAndClasses("""
            Private Function F(ByVal i As Long) As Variant
                F = Array(1, 2)
            End Function
            Dim c As New Collection, k As New Keeper
            c.Add Array(1, 2)
            On Error Resume Next
            Erase c(1), c.Item(1), k.Kept(1), F(1)
            Debug.Print Err.Number & " " & UBound(c(1)) & " " & UBound(k.Kept(1))
            """, [], [("Keeper", """
                Private held As Variant
                Public Property Get Kept(ByVal i As Long) As Variant
                    If IsEmpty(held) Then held = Array(1, 2)
                    Kept = held
                End Property
                """)]);
        AssertDebugLog(["0 1 1"]);
    }

    // An array of another module's making keeps its own kind, and an object that only the array held goes with it.
    [Fact]
    public async Task The_objects_in_it_go()
    {
        await RunModulesAndClasses("""
            Dim w(1) As Variant, numbers(1) As Long
            w(1) = Array(New Loud, 2)
            Erase w(1)
            Debug.Print "after"
            w(0) = numbers
            Erase w(0)
            Debug.Print TypeName(w(0)) & " " & numbers(1)
            """, [], [("Loud", "Private Sub Class_Terminate()\nDebug.Print \"gone\"\nEnd Sub")]);
        AssertDebugLog(["gone", "after", "Long() 0"]);
    }

    private const string Declarations = """
        Private Type Rec
            V As Variant
            Held(1) As Variant
        End Type
        Private Function Shown(x As Variant) As String
            On Error Resume Next
            Shown = LBound(x) & "-" & UBound(x)
            If Err.Number Then Shown = "error " & Err.Number
        End Function
        Private Sub Clear(ParamArray p() As Variant)
            Erase p(0)
        End Sub
        Private Sub ClearTwice(ParamArray p() As Variant)
            Erase p(0)
            Erase p(0)
        End Sub
        Private Sub ClearBoth(ParamArray p() As Variant)
            Erase p(0), p(1)
        End Sub
        Private Sub ClearInside(ParamArray p() As Variant)
            Erase p(0)(1)
        End Sub
        Private Sub ClearAndFill(ParamArray p() As Variant)
            Erase p(0)
            p(0) = Array(6)
        End Sub

        """;
}
