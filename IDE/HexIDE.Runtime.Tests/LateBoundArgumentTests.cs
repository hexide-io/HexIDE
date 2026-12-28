using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The wrong arguments given through an object variable (#8230). VB6 finds them wrong as the call runs, and raises an error that
/// On Error traps, where an early-bound call doesn't compile. Each log is VB6's own, measured on SP6, native and p-code alike, on
/// 2026-12-23, and the same through <c>As Object</c> and a Variant.
/// </summary>
public class LateBoundArgumentTests : BaseVBTestFixture
{
    private const string Holder = """
        Public Fld As Long
        Public Arr As Variant
        Public Obj As Object
        Public Sub S0()
            Debug.Print "    in S0"
        End Sub
        Public Sub S1(ByVal a As Variant)
            Debug.Print "    in S1 " & a
        End Sub
        Public Sub S2(ByVal a As Variant, Optional ByVal b As Variant)
            Debug.Print "    in S2 " & a & " " & IsMissing(b)
        End Sub
        Public Sub SP(ByVal a As Variant, ParamArray r() As Variant)
            Debug.Print "    in SP " & a & " " & UBound(r)
        End Sub
        Public Function F0() As Long
            Debug.Print "    in F0": F0 = 7
        End Function
        Public Function F0V() As Variant
            Debug.Print "    in F0V": F0V = Array(4, 5, 6)
        End Function
        Public Function F0N() As Variant
            Debug.Print "    in F0N": F0N = 7
        End Function
        Public Function F0O() As Collection
            Debug.Print "    in F0O": Set F0O = New Collection: F0O.Add 9
        End Function
        Public Function F1(ByVal a As Long) As Long
            Debug.Print "    in F1 " & a: F1 = a
        End Function
        Public Property Get P0() As Long
            Debug.Print "    in P0": P0 = 3
        End Property
        Public Property Let P0(ByVal v As Long)
            Debug.Print "    in Let P0 " & v
        End Property
        Public Property Get P1(ByVal i As Long) As Long
            Debug.Print "    in P1 " & i: P1 = i
        End Property
        Public Property Let P1(ByVal i As Long, ByVal v As Long)
            Debug.Print "    in Let P1 " & i & " " & v
        End Property
        Public Property Set PS(ByVal v As Object)
            Debug.Print "    in Set PS"
        End Property
        Public Property Get RO() As Long
            RO = 1
        End Property
        """;

    public static TheoryData<string, string> Calls => new()
    {
        { "h.S0 1", "450 Empty" },
        { "h.S0", "in S0; 0 Empty" },
        { "h.S1", "449 Empty" },
        { "h.S1 1, 2", "450 Empty" },
        { "h.S1 1", "in S1 1; 0 Empty" },
        { "h.S2", "449 Empty" },
        { "h.S2 1, 2, 3", "450 Empty" },
        { "h.S2 , 2", "13 Empty" },
        { "h.S1 a:=1", "in S1 1; 0 Empty" },
        { "h.S1 z:=1", "448 Empty" },
        { "h.S1 1, a:=2", "450 Empty" },
        { "h.S2 b:=1", "450 Empty" },
        { "h.S2 1, 2, z:=3", "448 Empty" },
        { "h.S2 1, z:=3", "448 Empty" },
        { "h.SP", "449 Empty" },
        { "h.SP 1, 2, 3", "in SP 1 1; 0 Empty" },
        { "h.SP 1, r:=2", "446 Empty" },
        { "v = h.F0(1)", "in F0; 451 Empty" },
        { "v = h.F0V(1)", "in F0V; 451 Empty" },
        { "v = h.F0V(1, 2)", "in F0V; 451 Empty" },
        { "v = h.F0N(1)", "in F0N; 451 Empty" },
        { "v = h.F0O(1)", "in F0O; 0 Integer 9" },
        { "v = h.F1", "449 Empty" },
        { "v = h.F1()", "449 Empty" },
        { "v = h.F1(1, 2)", "450 Empty" },
        { "v = h.F1(z:=1)", "448 Empty" },
        { "h.F1 1, 2", "450 Empty" },
        { "h.F1", "449 Empty" },
        { "h.F0 1", "450 Empty" },
        { "v = h.P0(1)", "in P0; 451 Empty" },
        { "v = h.P1", "449 Empty" },
        { "v = h.P1(1, 2)", "450 Empty" },
        { "h.P0(1) = 2", "in P0; 451 Empty" },
        { "h.P1 = 2", "449 Empty" },
        { "h.P1(1, 2) = 3", "450 Empty" },
        { "h.P1(1) = 3", "in Let P1 1 3; 0 Empty" },
        { "Set h.PS(1) = h", "450 Empty" },
        { "h.PS = 5", "450 Empty" },
        { "h.RO = 1", "451 Empty" },
        { "Set h.P0 = h", "450 Empty" },
        { "v = h.Fld(1)", "451 Empty" },
        { "h.Fld(1) = 2", "451 Empty" },
        { "v = h.Fld()", "0 Long 0" },
        { "v = h.Arr(1)", "451 Empty" },
        { "v = h.Arr(1, 2)", "451 Empty" },
        { "h.Arr(1) = 5", "451 Empty" },
        { "h.Fld 1", "438 Empty" },
        { "v = h.S0", "in S0; 0 Empty" },
        { "v = h.S1(1)", "in S1 1; 0 Empty" },
        { "h.S1 Boom(), 2", "boom; 450 Empty" },
        { "h.S1 1, Boom()", "boom; 450 Empty" },
        { "v = h(1)", "438 Empty" },
        { "h.Obj 1", "438 Empty" },
        { "v = h.Obj(1)", "438 Empty" },
        { "CallByName h, \"S1\", VbMethod", "449 Empty" },
        { "CallByName h, \"S1\", VbMethod, 1, 2", "450 Empty" },
        { "CallByName h, \"S0\", VbMethod, 1", "450 Empty" },
        { "v = CallByName(h, \"P1\", VbGet)", "449 Empty" },
    };

    [Theory]
    [MemberData(nameof(Calls))]
    public async Task A_call_through_an_object_variable(string call, string expected)
    {
        foreach (var type in new[] { "Object", "Variant" })
        {
            debug.Clear();
            await RunModulesAndClasses($"""
                Dim h As {type}, v As Variant
                Set h = New Holder
                h.Arr = Array(1, 2, 3)
                On Error Resume Next
                {call}
                Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & IIf(IsArray(v) Or IsObject(v), "", v)
                Function Boom() As Variant
                    Debug.Print "boom": Boom = 1
                End Function
                """, [], [("Holder", Holder)]);
            string.Join("; ", debug.Select(line => line.Value?.ToString()?.Trim())).Should().Be(expected, "through As {0}", type);
        }
    }

    // An index given to a field, a Function or a Get that takes none: to the object it holds, or refused. "h" is As Object, "e" As
    // Holder.
    private const string Keeper = """
        Public Obj As Object
        Public Col As Collection
        Public V As Variant
        Public Function FO() As Object
            Debug.Print "    in FO": Set FO = Obj
        End Function
        Public Function FV() As Variant
            Debug.Print "    in FV": If IsObject(V) Then Set FV = V Else FV = V
        End Function
        Public Property Get PO() As Object
            Debug.Print "    in PO": Set PO = Obj
        End Property
        Public Property Let PO(ByVal x As Object)
            Debug.Print "    in Let PO"
        End Property
        """;

    public static TheoryData<string, string, string> Indexes => new()
    {
        { "nothing", "v = h.Obj(1)", "438 Empty" },
        { "nothing", "v = h.Col(1)", "438 Empty" },
        { "nothing", "v = h.V(1)", "451 Empty" },
        { "nothing", "v = h.FO(1)", "in FO; 438 Empty" },
        { "nothing", "v = h.FV(1)", "in FV; 451 Empty" },
        { "nothing", "v = h.PO(1)", "in PO; 438 Empty" },
        { "nothing", "v = h.Obj(1, 2)", "438 Empty" },
        { "nothing", "v = h.Obj(7)", "438 Empty" },
        { "nothing", "h.Obj(1) = 5", "438 Empty" },
        { "nothing", "h.PO(1) = 5", "in PO; in PO; 438 Empty" },
        { "nothing", "v = h.FO()", "in FO; 91 Empty" },
        { "nothing", "v = e.Obj(1)", "91 Empty" },
        { "nothing", "v = e.FO(1)", "in FO; 91 Empty" },
        { "collection", "v = h.Obj(1)", "0 Integer 9" },
        { "collection", "v = h.Col(1)", "0 Integer 9" },
        { "collection", "v = h.V(1)", "0 Integer 9" },
        { "collection", "v = h.FO(1)", "in FO; 0 Integer 9" },
        { "collection", "v = h.FV(1)", "in FV; 0 Integer 9" },
        { "collection", "v = h.PO(1)", "in PO; 0 Integer 9" },
        { "collection", "v = h.Obj(1, 2)", "450 Empty" },
        { "collection", "v = h.Obj(7)", "9 Empty" },
        { "collection", "h.Obj(1) = 5", "451 Empty" },
        { "collection", "h.PO(1) = 5", "in PO; in PO; 451 Empty" },
        { "collection", "v = h.FO()", "in FO; 450 Empty" },
        { "collection", "v = e.Obj(1)", "0 Integer 9" },
        { "collection", "v = e.FO(1)", "in FO; 0 Integer 9" },
        { "class without a default", "v = h.Obj(1)", "438 Empty" },
        { "class without a default", "v = h.V(1)", "438 Empty" },
        { "class without a default", "v = h.FO(1)", "in FO; 438 Empty" },
        { "class without a default", "v = h.FV(1)", "in FV; 438 Empty" },
        { "class without a default", "v = h.PO(1)", "in PO; 438 Empty" },
        { "class without a default", "v = h.Obj(1, 2)", "438 Empty" },
        { "class without a default", "v = h.Obj(7)", "438 Empty" },
        { "class without a default", "h.Obj(1) = 5", "438 Empty" },
        { "class without a default", "h.PO(1) = 5", "in PO; in PO; 438 Empty" },
        { "class without a default", "v = h.FO()", "in FO; 438 Empty" },
        { "class without a default", "v = e.Obj(1)", "438 Empty" },
        { "class without a default", "v = e.FO(1)", "in FO; 438 Empty" },
    };

    [Theory]
    [MemberData(nameof(Indexes))]
    public async Task An_index_for_what_a_member_holds(string holds, string call, string expected)
    {
        var set = holds switch
        {
            "collection" => "Dim c As New Collection: c.Add 9: c.Add 8: Set e.Obj = c: Set e.Col = c: Set e.V = c",
            "class without a default" => "Set e.Obj = New K: Set e.V = New K",
            _ => "",
        };
        await RunModulesAndClasses($"""
            Dim h As Object, e As New Holder, v As Variant
            {set}
            Set h = e
            On Error Resume Next
            {call}
            Debug.Print Err.Number & " " & TypeName(v) & IIf(IsObject(v), "", " " & v)
            """, [], [("Holder", Keeper), ("K", "Public X As Long")]);
        string.Join("; ", debug.Select(line => line.Value?.ToString()?.Trim())).Should().Be(expected);
    }

    // Named arguments: late-bound, each is evaluated in the order written before anything is refused. "e" is As Holder, where an index
    // may be named too.
    private const string Named = """
        Public Sub S1(ByVal a As Variant)
            Debug.Print "    in S1 " & a
        End Sub
        Public Sub S2(ByVal a As Variant, Optional ByVal b As Variant)
            Debug.Print "    in S2 " & a & " " & IsMissing(b)
        End Sub
        Public Sub SP(ByVal a As Variant, ParamArray r() As Variant)
            Debug.Print "    in SP " & a
        End Sub
        Public Function F0() As Long
            Debug.Print "    in F0": F0 = 7
        End Function
        Public Property Get P0() As Long
            Debug.Print "    in P0": P0 = 3
        End Property
        Public Property Get P1(ByVal i As Long) As Long
            Debug.Print "    in P1 " & i: P1 = i
        End Property
        Public Property Let P1(ByVal i As Long, ByVal v As Long)
            Debug.Print "    in Let P1 " & i & " " & v
        End Property
        Public Property Get P2(ByVal i As Long, ByVal j As Long) As Long
            P2 = i * 10 + j
        End Property
        Public Property Let P2(ByVal i As Long, ByVal j As Long, ByVal v As Long)
            Debug.Print "    in Let P2 " & i & " " & j & " " & v
        End Property
        Public Property Set PS(ByVal i As Long, ByVal v As Object)
            Debug.Print "    in Set PS " & i
        End Property
        """;

    public static TheoryData<string, string> NamedCalls => new()
    {
        { "h.S1 z:=Boom(1)", "boom 1; 448 Empty" },
        { "h.S1 Boom(1), a:=Boom(2)", "boom 1; boom 2; 450 Empty" },
        { "h.S2 b:=Boom(1)", "boom 1; 450 Empty" },
        { "h.S2 Boom(1), z:=Boom(2)", "boom 1; boom 2; 448 Empty" },
        { "h.SP Boom(1), r:=Boom(2)", "boom 1; boom 2; 446 Empty" },
        { "h.S1 Boom(1), z:=Boom(2)", "boom 1; boom 2; 448 Empty" },
        { "h.S2 b:=Boom(1), a:=Boom(2)", "boom 1; boom 2; in S2 2 False; 0 Empty" },
        { "h.S1", "449 Empty" },
        { "h.S2 Boom(1), Boom(2), Boom(3)", "boom 1; boom 2; boom 3; 450 Empty" },
        { "v = h.F0(zz:=Boom(1))", "boom 1; 448 Empty" },
        { "v = h.P0(zz:=Boom(1))", "boom 1; 448 Empty" },
        { "v = h.F0(Boom(1))", "boom 1; in F0; 451 Empty" },
        { "h.F0 Boom(1)", "boom 1; 450 Empty" },
        { "h.P1(i:=2) = 5", "in Let P1 2 5; 0 Empty" },
        { "h.P1(z:=2) = 5", "448 Empty" },
        { "h.P2(j:=1, i:=2) = 5", "in Let P2 2 1 5; 0 Empty" },
        { "h.P2(2, j:=1) = 5", "in Let P2 2 1 5; 0 Empty" },
        { "h.P2(i:=2) = 5", "449 Empty" },
        { "v = h.P1(i:=2)", "in P1 2; 0 Long 2" },
        { "v = h.P2(j:=1, i:=2)", "0 Long 21" },
        { "Set h.PS(i:=2) = h", "in Set PS 2; 0 Empty" },
        { "e.P1(i:=2) = 5", "in Let P1 2 5; 0 Empty" },
        { "e.P2(j:=1, i:=2) = 5", "in Let P2 2 1 5; 0 Empty" },
        { "Set e.PS(i:=2) = h", "in Set PS 2; 0 Empty" },
        { "v = e.P2(j:=1, i:=2)", "0 Long 21" },
    };

    [Theory]
    [MemberData(nameof(NamedCalls))]
    public async Task A_call_with_named_arguments(string call, string expected)
    {
        await RunModulesAndClasses($"""
            Dim h As Object, e As Holder, v As Variant
            Set e = New Holder: Set h = e
            On Error Resume Next
            {call}
            Debug.Print Err.Number & " " & TypeName(v) & " " & v
            Function Boom(ByVal n As Long) As Variant
                Debug.Print "boom " & n: Boom = n
            End Function
            """, [], [("Holder", Named)]);
        string.Join("; ", debug.Select(line => line.Value?.ToString()?.Trim())).Should().Be(expected);
    }
}
