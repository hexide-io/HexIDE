using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What a program finds through an Object or a Variant that holds a reference to an interface (#7865). The table is VB6's own log, SP6, native and p-code
/// alike (2026-12-26): "Every shape of a member, through an interface in an Object" in implements-and-interface-typed-variables.md. Each line is a
/// statement or an expression with the error's number and the value, after what the class wrote as it ran.
/// </summary>
public class InterfaceInAnObjectTests : BaseVBTestFixture
{
    [Fact]
    public async Task Every_shape_of_a_member_answers_as_in_VB6()
    {
        var expected = Log.ReplaceLineEndings("\n").Split('\n');
        var asked = expected.Where(line => line[0] != ' ').Select((line, i) =>
        {
            var at = line.LastIndexOf(": ", StringComparison.Ordinal);
            var (code, answer) = (line[..at], line[(at + 2)..]);
            var shown = code.Replace("\"", "\"\"");
            return (Name: $"Q{i}", Code: "Private Sub Q" + i + "()\nOn Error Resume Next\nFresh\nErr.Clear\n" + (answer.Contains(' ')
                ? $"Dim r As Variant\nr = \"-\": r = {code}\nDebug.Print \"{shown}: \" & Err.Number & \" \" & Shown(r)"
                : $"{code}\nDebug.Print \"{shown}: \" & Err.Number") + "\nEnd Sub\n");
        }).ToList();

        await RunClasses(Program + string.Concat(asked.Select(q => q.Code)) + "\n" + string.Join("\n", asked.Select(q => q.Name)) + "\n",
            ("IAll", All), ("IGet", "Public Property Get V() As Long\nEnd Property\n"), ("C1", Implementer));
        AssertDebugLog([.. expected]);
    }

    /// <summary>The interface has no default member, so its class's doesn't count, and the program can go on (438 measured for <c>PO((x))</c>, #7580).</summary>
    [Fact]
    public async Task A_value_of_an_interface_without_a_default_member_is_438()
    {
        await RunClasses("Dim x As IGo, o As Object, r As Variant\nSet x = New C1\nSet o = x\nOn Error Resume Next\n"
            + "r = (x)\nDebug.Print Err.Number\nErr.Clear\nr = (o)\nDebug.Print Err.Number\nErr.Clear\nr = x & \"\"\nDebug.Print Err.Number\nErr.Clear\nSet r = New C1\nDebug.Print (r)\n",
            ("IGo", "Public Sub Go()\nEnd Sub\n"), ("C1", "Implements IGo\nPrivate Sub IGo_Go()\nEnd Sub\nPublic Property Get V() As Long\nAttribute V.VB_UserMemId = 0\nV = 5\nEnd Property\n"));
        AssertDebugLog([new Vb6Value(438L), new Vb6Value(438L), new Vb6Value(438L), new Vb6Value(5L)]);
    }

    private const string Log = """
            Let N 5
        o.N = 5: 0
            Let N 6
        v.N = 6: 0
            Get R
        o.R = 5: 451
            Get R
        o.R = c: 451
        Set o.R = c: 450
            Let WO Integer
        o.WO = 5: 0
        Set o.WO = c: 450
            Let RW Integer
        o.RW = 5: 0
            Let RW C1
        o.RW = c: 0
            Set RW C1
        Set o.RW = c: 0
            Let It 3 Integer
        o.It(3) = 5: 0
            Let It 3 Integer
        o(3) = 5: 0
            Set It 3 C1
        Set o.It(3) = c: 0
            Set It 3 C1
        Set o(3) = c: 0
        o.It = 5: 449
        o = 5: 449
        o = c: 449
            DoIt 4
        o.DoIt 4: 0
        o.DoIt: 449
        o.DoIt 1, 2: 450
            DoIt 4
        Call o.DoIt(4): 0
        o.DoIt "x": 13
        o.Fn: 0
            Get R
        o.R(1) = 5: 451
        o.RW(1) = 5: 451
        o.Fn = 5: 450
        o.DoIt = 5: 450
        o.Nope = 5: 438
        Set o.Nope = c: 438
        o.Nope: 438
            DoIt 4
        v.DoIt 4: 0
        v.Nope 1: 438
            Let N 8
        CallByName o, "N", VbLet, 8: 0
            Get R
        CallByName o, "R", VbLet, 8: 451
        CallByName o, "R", VbSet, c: 450
            Let WO Integer
        CallByName o, "WO", VbLet, 8: 0
        CallByName o, "WO", VbSet, c: 450
            Set RW C1
        CallByName o, "RW", VbSet, c: 0
            Let It 2 Integer
        CallByName o, "It", VbLet, 2, 8: 0
            DoIt 8
        CallByName o, "DoIt", VbMethod, 8: 0
        CallByName o, "DoIt", VbMethod: 449
        CallByName o, "IAll_DoIt", VbMethod, 8: 438
        o.N: 0 Long [0]
        v.N: 0 Long [0]
            Get R
        o.R: 0 Integer [1]
        o.WO: 450 String [-]
        o.RW: 0 String [rw]
        o.It(3): 0 String [it3]
        o(3): 0 String [it3]
        o.It: 449 String [-]
        o & "": 449 String [-]
            DoIt 4
        o.DoIt(4): 0 Empty []
        o.DoIt: 449 String [-]
        o.Fn: 0 Long [7]
        o.Fn(3): 0 Long [3]
        o.Fn(3, 4): 450 String [-]
        o.Fn(a:=9): 0 Long [9]
        o.Obj.V: 0 Long [11]
        o.Nope: 438 String [-]
        o.IAll_N: 438 String [-]
        v.RW: 0 String [rw]
        v(3): 0 String [it3]
        v & "": 449 String [-]
        CallByName(o, "WO", VbGet): 450 String [-]
        CallByName(o, "It", VbGet, 4): 0 String [it4]
        CallByName(o, "Fn", VbMethod): 0 Long [7]
        CallByName(o, "Fn", VbMethod, 5): 0 Long [5]
        CallByName(o, "RW", VbMethod): 450 String [-]
        CallByName(o, "RW", VbGet + VbMethod): 0 String [rw]
        CallByName(o, "N", VbGet): 0 Long [0]
        TypeName(o): 0 String [C1]
        IsObject(o): 0 Boolean [True]
        RefObj(x): 0 String [rw]
        RefObj(o): 0 String [rw]
        RefVar(x): 0 String [rw]
        RefVar(v): 0 String [rw]
        RefObj(xa(0)): 0 String [rw]
        RefObj(t.x): 0 String [rw]
        RefVar(xa(0)): 0 String [rw]
        NG(g): 0 Long [11]
        VG(g): 0 Long [11]
        NG(ga(0)): 0 Long [11]
        NG(t.g): 0 Long [11]
        BackO(): 0 Long [22]
        BackV(): 0 Long [22]
        Two(): 0 String [11 rw]
        Len(o): 449 String [-]
        o = "own": 449 String [-]
        o Is x: 0 Boolean [True]
        o Is c: 0 Boolean [True]
        TypeOf o Is IGet: 0 Boolean [True]
        TypeOf o Is C1: 0 Boolean [True]
            Let RW Integer
        WithIt(): 0 String [rwit2]
        EachIt(): 0 String [ C1 C1 C1 rw own 11]
        """;

    private const string All = """
        Public N As Long
        Public Property Get R() As Variant
        End Property
        Public Property Let WO(ByVal x As Variant)
        End Property
        Public Property Get RW() As Variant
        End Property
        Public Property Let RW(ByVal x As Variant)
        End Property
        Public Property Set RW(ByVal x As Variant)
        End Property
        Public Property Get It(ByVal i As Long) As Variant
        Attribute It.VB_UserMemId = 0
        End Property
        Public Property Let It(ByVal i As Long, ByVal x As Variant)
        End Property
        Public Property Set It(ByVal i As Long, ByVal x As Variant)
        End Property
        Public Sub DoIt(ByVal a As Long)
        End Sub
        Public Function Fn(Optional ByVal a As Long = 7) As Long
        End Function
        Public Property Get Obj() As Object
        End Property
        """;

    private const string Implementer = """
        Implements IAll
        Implements IGet
        Public N As Long
        Private mN As Long
        Public Property Get V() As Long
            V = 22
        End Property
        Private Property Get IGet_V() As Long
            IGet_V = 11
        End Property
        Private Property Get IAll_N() As Long
            IAll_N = mN
        End Property
        Private Property Let IAll_N(ByVal RHS As Long)
            Debug.Print "    Let N " & RHS: mN = RHS
        End Property
        Private Property Get IAll_R() As Variant
            Debug.Print "    Get R": IAll_R = 1
        End Property
        Private Property Let IAll_R(ByVal x As Variant)
            Debug.Print "    extra Let R"
        End Property
        Private Property Set IAll_R(ByVal x As Variant)
            Debug.Print "    extra Set R"
        End Property
        Private Property Let IAll_WO(ByVal RHS As Variant)
            Debug.Print "    Let WO " & TypeName(RHS)
        End Property
        Private Property Get IAll_WO() As Variant
            Debug.Print "    extra Get WO": IAll_WO = 2
        End Property
        Private Property Get IAll_RW() As Variant
            IAll_RW = "rw"
        End Property
        Private Property Let IAll_RW(ByVal RHS As Variant)
            Debug.Print "    Let RW " & TypeName(RHS)
        End Property
        Private Property Set IAll_RW(ByVal RHS As Variant)
            Debug.Print "    Set RW " & TypeName(RHS)
        End Property
        Private Property Get IAll_It(ByVal i As Long) As Variant
            IAll_It = "it" & i
        End Property
        Private Property Let IAll_It(ByVal i As Long, ByVal RHS As Variant)
            Debug.Print "    Let It " & i & " " & TypeName(RHS)
        End Property
        Private Property Set IAll_It(ByVal i As Long, ByVal RHS As Variant)
            Debug.Print "    Set It " & i & " " & TypeName(RHS)
        End Property
        Private Sub IAll_DoIt(ByVal a As Long)
            Debug.Print "    DoIt " & a
        End Sub
        Private Function IAll_Fn(Optional ByVal a As Long = 7) As Long
            IAll_Fn = a
        End Function
        Private Property Get IAll_Obj() As Object
            Dim g As IGet
            Set g = Me: Set IAll_Obj = g
        End Property
        Public Property Get RW() As Variant
        Attribute RW.VB_UserMemId = 0
            RW = "own"
        End Property
        Public Sub DoIt()
            Debug.Print "    own DoIt"
        End Sub
        """;

    private const string Program = """
        Private Type TT
            x As IAll
            g As IGet
        End Type
        Private c As C1, x As IAll, o As Object, v As Variant, g As IGet, xa(0) As IAll, ga(0) As IGet, t As TT
        Private Function Shown(ByVal a As Variant) As String
            On Error Resume Next
            If IsObject(a) Then Shown = "object " & TypeName(a) Else Shown = TypeName(a) & " [" & a & "]"
        End Function
        Private Sub Fresh()
            Set c = New C1: Set x = c: Set o = x: Set v = x: Set g = c: Set xa(0) = c: Set ga(0) = c: Set t.x = c: Set t.g = c
        End Sub
        Private Function RefObj(q As Object) As String
            RefObj = q.RW
        End Function
        Private Function RefVar(q As Variant) As String
            RefVar = q.RW
        End Function
        Private Function NG(q As Object) As Long
            NG = q.V
        End Function
        Private Function VG(q As Variant) As Long
            VG = q.V
        End Function
        Private Sub Give(q As Object)
            Dim k As New C1
            Set q = k
        End Sub
        Private Sub GiveV(q As Variant)
            Dim k As New C1
            Set q = k
        End Sub
        Private Function BackO() As Long
            Dim a As Object
            Set a = g: Give a: BackO = a.V
        End Function
        Private Function BackV() As Long
            Dim a As Variant
            Set a = g: GiveV a: BackV = a.V
        End Function
        Private Function Two() As String
            Dim a As IAll, b As IGet, p As Object, r As Object
            Set p = x: Set b = p: Set r = b: Set a = r: Set p = a
            Two = r.V & " " & p.RW
        End Function
        Private Function WithIt() As String
            With o
                WithIt = .RW & .It(2)
                .RW = 1
            End With
        End Function
        Private Function EachIt() As String
            Dim co As New Collection, i As Object, k As Variant
            co.Add x: co.Add c: co.Add g
            For Each i In co: EachIt = EachIt & " " & TypeName(i): Next
            EachIt = EachIt & " " & co(1).RW & " " & co(2).RW & " " & co(3).V
        End Function

        """;
}
