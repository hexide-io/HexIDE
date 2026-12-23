using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A class's members through an Object and a Variant: what a read, a store or a call finds there, and the error it raises
/// where it can't be used that way (#7910). VB6 SP6 /make, native and p-code, 2026-12-23. The two agreed on every row, and so
/// did the Object and the Variant.
/// </summary>
public class LateBoundMemberTests : BaseVBTestFixture
{
    // The first column says what P, PI, PS, Fn and F1 give back: 0 is 7, 1 a class with a default property, 2 Nothing, 3 a class
    // with no default member, 4 a class whose default property takes an index. The third is Err.Number, the fourth what ran, and
    // the fifth x, where the statement set it.
    private const string Measured = """
        0 | o.P = 5 | 451 | get P
        0 | o.PI(1) = 5 | 451 | get PI 1
        0 | o.PI = 5 | 450 |
        0 | o.P(1) = 5 | 451 | get P
        0 | o.PG = 5 | 451 | get PG
        0 | o.Fr = 5 | 438 |
        0 | x = o.Fr | 438 |
        0 | x = o.PG | 0 | get PG | Long 0
        0 | o.LO = 5 | 0 | let LO 5
        0 | x = o.LO | 450 |
        0 | x = o.SO | 450 |
        0 | o.SO = 5 | 450 |
        0 | Set o.LO = d | 450 |
        0 | Set o.SO = d | 0 | set SO
        0 | Set o.P = d | 450 |
        0 | Set o.PI(1) = d | 450 |
        0 | Set o.PS = d | 450 |
        0 | Set o.FrS = d | 438 |
        0 | o.DoIt = 5 | 450 |
        0 | Set o.DoIt = d | 450 |
        0 | x = o.DoIt | 0 | DoIt ran | Empty
        0 | o.Fn = 5 | 450 |
        0 | Set o.Fn = d | 450 |
        0 | o.F1(1) = 5 | 451 | F1 ran 1
        0 | Set o.F1(1) = d | 450 |
        0 | o.Foo = 5 | 438 |
        0 | o.Foo(1) = 5 | 438 |
        0 | Set o.Foo = d | 438 |
        0 | Set o.Foo(1) = d | 438 |
        0 | x = o.Foo | 438 |
        0 | x = o.Foo(1) | 438 |
        0 | o.Foo | 438 |
        0 | o.Foo 1 | 438 |
        0 | Call o.Foo | 438 |
        0 | Call o.Foo(1) | 438 |
        0 | o.Hidden | 438 |
        0 | Call o.Hidden | 438 |
        0 | o.Hidden = 5 | 438 |
        0 | o.Priv = 5 | 438 |
        0 | Set o.Priv = d | 438 |
        0 | x = o.Priv | 438 |
        0 | o.Priv | 438 |
        0 | o.Slots(1) = 5 | 438 |
        0 | Set o.Slots(1) = d | 438 |
        0 | x = o.Slots(1) | 438 |
        0 | x = o.Hid | 438 |
        0 | o.Hid = 5 | 438 |
        0 | o.Elsewhere = 5 | 438 |
        0 | o.Elsewhere(1) = 5 | 438 |
        0 | Set o.Elsewhere = d | 438 |
        0 | Set o.Elsewhere(1) = d | 438 |
        0 | x = o.Elsewhere | 438 |
        0 | x = o.Elsewhere(1) | 438 |
        0 | o.Elsewhere | 438 |
        0 | Call o.Elsewhere | 438 |
        0 | o.Ambig | 438 |
        0 | Call o.Ambig | 438 |
        0 | o.Ambig = 5 | 438 |
        0 | Set o.Ambig = d | 438 |
        0 | x = o.Ambig | 438 |
        0 | o.ModSub | 438 |
        0 | x = o.ModFn | 438 |
        0 | o.Pub(1) = 5 | 451 |
        0 | Set o.Pub(1) = d | 451 |
        0 | o.Pub | 438 |
        0 | o.Pub = 5 | 0 |
        0 | Set o.Pub = d | 0 |
        0 | o.PubO = 5 | 91 |
        0 | o.P | 450 |
        0 | Call o.P | 450 |
        0 | o.LO | 450 |
        1 | o.P = 5 | 0 | get P; default Let 5
        1 | o.PI(1) = 5 | 0 | get PI 1; default Let 5
        1 | o.PI = 5 | 450 |
        1 | o.P(1) = 5 | 451 | get P
        1 | Set o.P = d | 450 |
        1 | o.PS = 5 | 0 | get PS; default Let 5
        1 | o.Fn = 5 | 450 |
        1 | o.F1(1) = 5 | 0 | F1 ran 1; default Let 5
        1 | o.Fn(1) = 5 | 451 | Fn ran
        2 | o.P = 5 | 438 | get P
        2 | o.PI(1) = 5 | 438 | get PI 1; get PI 1
        2 | o.P(1) = 5 | 438 | get P; get P
        2 | o.Fn = 5 | 450 |
        3 | o.P = 5 | 438 | get P
        3 | o.P(1) = 5 | 438 | get P; get P
        3 | o.PI(1) = 5 | 438 | get PI 1; get PI 1
        3 | o.Fn = 5 | 450 |
        4 | o.P = 5 | 449 | get P
        4 | o.P(1) = 5 | 0 | get P; indexed default Let 1, 5
        4 | o.PI(1) = 5 | 449 | get PI 1
        4 | o.Fn(1) = 5 | 451 | Fn ran
        """;

    private const string C1 = """
        Public Pub As Variant
        Public PubO As Object
        Private Priv As Long
        Private Slots(3) As Long
        Private mode As Long
        Private held As Object
        Private Const Hid As Long = 4
        Public Sub Mk(ByVal m As Long, ByVal h As Object)
            mode = m
            Set held = h
        End Sub
        Private Function Gives() As Variant
            Select Case mode
            Case 0: Gives = 7
            Case 1: Set Gives = held
            Case 2: Set Gives = Nothing
            End Select
        End Function
        Public Property Get P() As Variant
            Debug.Print "get P"
            If mode = 0 Then P = 7 Else If mode = 1 Then Set P = held Else Set P = Nothing
        End Property
        Public Property Get PI(ByVal i As Long) As Variant
            Debug.Print "get PI " & i
            If mode = 0 Then PI = 7 Else If mode = 1 Then Set PI = held Else Set PI = Nothing
        End Property
        Friend Property Let Fr(ByVal v As Long)
            Priv = v
        End Property
        Friend Property Get Fr() As Long
            Fr = Priv
        End Property
        Friend Property Set FrS(ByVal v As Object)
            Debug.Print "FrS ran"
        End Property
        Public Property Get PG() As Long
            Debug.Print "get PG"
            PG = Priv
        End Property
        Private Property Let PG(ByVal v As Long)
            Priv = v
        End Property
        Public Property Get PS() As Object
            Debug.Print "get PS"
            Set PS = held
        End Property
        Private Property Set PS(ByVal v As Object)
            Debug.Print "PS ran"
        End Property
        Public Property Let LO(ByVal v As Long)
            Debug.Print "let LO " & v
        End Property
        Public Property Set SO(ByVal v As Object)
            Debug.Print "set SO"
        End Property
        Public Sub DoIt()
            Debug.Print "DoIt ran"
        End Sub
        Public Function Fn() As Variant
            Debug.Print "Fn ran"
            If mode = 0 Then Fn = 7 Else If mode = 1 Then Set Fn = held Else Set Fn = Nothing
        End Function
        Public Function F1(ByVal i As Long) As Variant
            Debug.Print "F1 ran " & i
            If mode = 0 Then F1 = 7 Else If mode = 1 Then Set F1 = held Else Set F1 = Nothing
        End Function
        Private Sub Hidden()
            Debug.Print "Hidden ran"
        End Sub
        Public Function Peek() As Long
            Peek = Priv
        End Function
        """;

    private const string ClsDef = """
        Private mV As Variant
        Public Property Get V() As Variant
        Attribute V.VB_UserMemId = 0
            V = mV
        End Property
        Public Property Let V(ByVal n As Variant)
            Debug.Print "default Let " & n
            mV = n
        End Property
        """;

    private const string ClsIdx = """
        Public Property Get V(ByVal i As Long) As Variant
        Attribute V.VB_UserMemId = 0
            V = i
        End Property
        Public Property Let V(ByVal i As Long, ByVal n As Variant)
            Debug.Print "indexed default Let " & i & ", " & n
        End Property
        """;

    private const string ClsNone = """
        Public X As Long
        """;

    private static readonly string[] Helds = ["0, Nothing", "1, New ClsDef", "2, Nothing", "1, New ClsNone", "1, New ClsIdx"];

    private Task RunWith(string declaration, string mode, string statement) => RunModulesAndClasses($"""
        Public Elsewhere As Long
        Public Ambig As Long
        Public Sub ModSub()
            Debug.Print "ModSub ran"
        End Sub
        Public Function ModFn() As Long
            Debug.Print "ModFn ran"
        End Function
        Sub Main()
            Dim c As C1, d As Object, x As Variant, o As {declaration}
            Set c = New C1
            Set d = New ClsDef
            c.Mk {Helds[int.Parse(mode)]}
            Set o = c
            x = "unset"
            On Error Resume Next
            {statement}
            Debug.Print "Err " & Err.Number
            If Not IsObject(x) Then Debug.Print TypeName(x) & " " & x
        End Sub
        Main

        """, [("Module2", "Public Ambig As Long\n")], [("C1", C1), ("ClsDef", ClsDef), ("ClsIdx", ClsIdx), ("ClsNone", ClsNone)]);

    public static TheoryData<string, string, string, string, string, string> Rows()
    {
        var data = new TheoryData<string, string, string, string, string, string>();
        foreach (var line in Measured.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var row = line.Split('|', StringSplitOptions.TrimEntries);
            foreach (var declaration in new[] { "Object", "Variant" })
                data.Add(declaration, row[0], row[1], row[2], row[3], row.Length > 4 ? row[4] : "String unset");
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task A_late_bound_member(string declaration, string mode, string statement, string error, string ran, string x)
    {
        await RunWith(declaration, mode, statement);

        AssertDebugLog([.. ran.Split("; ", StringSplitOptions.RemoveEmptyEntries).Select(line => new Vb6Value(line)),
            "Err " + error, x == "Empty" ? "Empty " : x]);
    }

    // The rows above hold only the error for these two. This is what they store.
    [Theory]
    [InlineData("o.Pub = 5", "Integer 5")]
    [InlineData("Set o.Pub = d", "ClsDef True")]
    public async Task A_Public_variable_takes_the_store(string statement, string holds)
    {
        await RunWith("Object", "0", statement
            + "\nIf IsObject(c.Pub) Then Debug.Print TypeName(c.Pub) & \" \" & (c.Pub Is d) Else Debug.Print TypeName(c.Pub) & \" \" & c.Pub");

        AssertDebugLog([holds, "Err 0", "String unset"]);
    }

    // Measured in the same program: `Call .Foo(…)` finds the With's object, as `.Foo` does. It raised 91.
    [Theory]
    [InlineData("With o: Call .Foo: End With", "438", "get P; Integer")]
    [InlineData("With o: .Foo: End With", "438", "get P; Integer")]
    [InlineData("With o: Call .Mk(1, Nothing): End With", "0", "get P; Nothing")]
    [InlineData("With c: Call .Mk(1, Nothing): End With", "0", "get P; Nothing")]
    public async Task A_Call_inside_a_With(string statement, string error, string after)
    {
        // Mk decides what P gives back, so P says whether it ran.
        await RunWith("Object", "0", statement + ": Dim e: e = Err.Number: Debug.Print TypeName(c.P): Err.Number = e");

        AssertDebugLog([.. after.Split("; ").Select(line => new Vb6Value(line)), "Err " + error, "String unset"]);
    }

    // Early-bound, VB6 finds these out as it compiles. HexIDE raises the same compile error when it reaches the statement.
    // c.Elsewhere used to reach another module's variable, and the store and the calls were 461, which On Error traps.
    [Theory]
    [InlineData("c.Foo = 1")]
    [InlineData("Set c.Foo = d")]
    [InlineData("c.Foo")]
    [InlineData("Call c.Foo")]
    [InlineData("x = c.Foo")]
    [InlineData("c.Elsewhere = 1")]
    [InlineData("Set c.Elsewhere = d")]
    [InlineData("x = c.Elsewhere")]
    [InlineData("c.Elsewhere(1) = 5")]
    [InlineData("Set c.Elsewhere(1) = d")]
    [InlineData("Set c.App = c")]
    public async Task An_early_bound_member_the_class_does_not_have_is_a_compile_error(string statement)
    {
        Func<Task> run = () => RunWith("Object", "0", statement);

        await run.Should().ThrowAsync<VBMethodOrDataMemberNotFoundException>();
        AssertDebugLog([]);
    }
}
