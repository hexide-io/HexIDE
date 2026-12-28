namespace HexIDE.Runtime.Tests;

/// <summary>
/// A store into the variable whose array a For Each is walking: 10, and the array stays, whichever way the store is written. An array
/// reached through an object is a copy, so a store there works (#7998). Each row is VB6's own log, SP6, native and p-code alike,
/// 2026-12-24: the error and the loop's variable each time round, <c>gone a</c> where an object made for the store went, and what's
/// left.
/// </summary>
public class ForEachArrayStoreTests : BaseVBTestFixture
{
    public static TheoryData<string, string, string> Stores => new()
    {
        { "v", "OverR v", "10 x 1; 10 x 2; after: Variant() 1 0" },
        { "v", "Erase v", "10 x 1; 10 x 2; after: Variant() 1 0" },
        { "v", "ReDim v(1)", "10 x 1; 10 x 2; after: Variant() 1 0" },
        { "v", "v = Array(MadeK(\"a\"))", "gone a; 10 x 1; gone a; 10 x 2; after: Variant() 1 0" },
        { "v", "For Each v In oa: Next", "10 x 1; 10 x 2; after: Variant() 1 0" },
        { "v", "v = v", "10 x 1; 10 x 2; after: Variant() 1 0" },
        { "h.V", "Set h.V = MadeK(\"a\")", "0 x 1; gone a; 0 x 2" },
        { "h.V", "h.V = Array(MadeK(\"a\"))", "0 x 1; gone a; 0 x 2" },
        { "h.V", "h = Array(MadeK(\"a\"))", "0 x 1; gone a; 0 x 2" },
        { "g", "Module1.g = Array(MadeK(\"a\"))", "gone a; 10 x 1; gone a; 10 x 2; after: Variant() 1 0" },
        { "o.V", "o.V = 5", "0 x 1; 0 x 2" },
        { "o.V", "Set o.V = MadeK(\"a\")", "0 x 1; gone a; 0 x 2" },
        { "v", "v = \"x\"", "10 x 1; 10 x 2; after: Variant() 1 0" },
        { "v", "v = Null", "10 x 1; 10 x 2; after: Variant() 1 0" },
        { "a", "a = b", "10 x 1; 10 x 2; after: Long() 1 0" },
        { "v", "x = 5", "0 x 5; 0 x 5; after: Variant() 1 0" },
    };

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task A_store_while_the_array_is_walked(string walked, string statement, string expected) =>
        (await Walk(walked, statement)).Should().Be(expected);

    // VB6 loses the object that a bare Set can't store, and it goes as the program ends. Here it goes at once.
    [Theory]
    [InlineData("v", "Set v = MadeK(\"a\")")]
    [InlineData("g", "Set Module1.g = MadeK(\"a\")")]
    public async Task An_object_that_a_refused_Set_was_given_goes(string walked, string statement) =>
        (await Walk(walked, statement)).Should().Be("gone a; 10 x 1; gone a; 10 x 2; after: Variant() 1 0");

    private async Task<string> Walk(string walked, string statement)
    {
        await RunClasses($$"""
            Public g As Variant
            Private Type R
                V As Variant
            End Type
            Function MadeK(ByVal t As String) As K
                Set MadeK = New K: MadeK.Tag = t
            End Function
            Sub Over(ParamArray p() As Variant)
                p(0) = 5
            End Sub
            Sub OverR(p As Variant)
                p = 5
            End Sub
            Sub Probe()
                Dim x As Variant, v As Variant, r As R, h As New Holder, o As Object, va(1) As Variant, a() As Long, b() As Long, oa(1) As K, k As Long
                v = Array(1, 2): r.V = Array(1, 2): h.V = Array(1, 2): g = Array(1, 2): va(0) = Array(1, 2): Set o = h
                ReDim a(1): a(0) = 1: a(1) = 2: ReDim b(2): Set oa(0) = MadeK("e0"): Set oa(1) = MadeK("e1")
                On Error Resume Next
                For Each x In {{walked}}
                    k = k + 1: If k > 4 Then Exit For
                    Err.Clear
                    {{statement}}
                    Debug.Print Err.Number & " x " & x
                Next
                Err.Clear
                {{(walked is "h.V" or "o.V" ? "" : $"Debug.Print \"after: \" & TypeName({walked}) & \" \" & {walked}(0) & \" \" & Err.Number")}}
                h.V = Empty
            End Sub
            Probe

            """,
            ("K", "Public Tag As String\nPrivate Sub Class_Terminate()\n    Debug.Print \"gone \" & Tag\nEnd Sub\n"),
            ("Holder", "Public V As Variant\nAttribute V.VB_VarUserMemId = 0\n"));
        var lines = debug.Select(line => line.Value?.ToString()).Where(line => line is not ("gone e0" or "gone e1")).ToList();
        // The last one a field holds goes as the field is emptied.
        if (walked is "h.V" or "o.V" && lines[^1] == "gone a") lines.RemoveAt(lines.Count - 1);
        return string.Join("; ", lines);
    }

    // The same through With, a module's name and a member that gives a copy, and in a class's own code, where the bare name is the
    // array itself and Me.V is a copy.
    public static TheoryData<string, string, string, string> Names => new()
    {
        { "h", ".V", ".V = 5", "0 x 1; 0 x 2" },
        { "h", ".V", "h.V = 5", "0 x 1; 0 x 2" },
        { "h", "h.V", ".V = 5", "0 x 1; 0 x 2" },
        { "h", ".V", "Set .V = MadeK(\"a\")", "0 x 1; gone a; 0 x 2" },
        { "o", ".V", ".V = 5", "0 x 1; 0 x 2" },
        { "o", ".V", "o.V = 5", "0 x 1; 0 x 2" },
        { "h.Me1", ".V", ".V = 5", "0 x 1; 0 x 2" },
        { "", "h.Me1.V", "h.V = 5", "0 x 1; 0 x 2" },
        { "", "h.P", "h.V = 5", "0 x 1; 0 x 2" },
        { "", "h.F()", "h.V = 5", "0 x 1; 0 x 2" },
        { "", "Module1.g", "Module1.g = 5", "10 x 1; 10 x 2" },
        { "", "Module1.g", "g = 5", "10 x 1; 10 x 2" },
        { "", "g", "Module1.g = 5", "10 x 1; 10 x 2" },
        { "", "h.L", "h.Redo", "0 x 1; 0 x 2" },
        { "", "c(1)", "c.Remove 1", "0 x 1; 5 x 2" },
        { "", "ha(0).V", "ha(0).V = 5", "0 x 1; 0 x 2" },
    };

    [Theory]
    [MemberData(nameof(Names))]
    public async Task What_a_name_walks(string with, string walked, string statement, string expected)
    {
        await RunClasses($$"""
            Public g As Variant
            Private Type R
                V As Variant
            End Type
            Private Type Outer
                N As R
            End Type
            Public mr As R
            Function MadeK(ByVal t As String) As K
                Set MadeK = New K: MadeK.Tag = t
            End Function
            Sub Probe()
                Dim x As Variant, r As R, h As New Holder, o As Object, va(1) As Variant, ra(1) As R, nr As Outer, c As New Collection, ha(1) As New Holder, k As Long
                r.V = Array(1, 2): h.V = Array(1, 2): g = Array(1, 2): mr.V = Array(1, 2): va(0) = Array(1, 2): ra(0).V = Array(1, 2): nr.N.V = Array(1, 2): ha(0).V = Array(1, 2): Set o = h: c.Add Array(1, 2): h.Fill
                On Error Resume Next
                {{(with == "" ? "" : "With " + with)}}
                For Each x In {{walked}}
                    k = k + 1: If k > 4 Then Exit For
                    Err.Clear
                    {{statement}}
                    Debug.Print Err.Number & " x " & x
                Next
                {{(with == "" ? "" : "End With")}}
                Debug.Print "end"
            End Sub
            Probe

            """, Tagged, ("Holder", HolderCode));
        string.Join("; ", debug.Select(line => line.Value?.ToString()).TakeWhile(line => line != "end")).Should().Be(expected);
    }

    public static TheoryData<string, string, string> OwnNames => new()
    {
        { "V", "V = 5", "10 x 1; 10 x 2" },
        { "V", "Me.V = 5", "10 x 1; 10 x 2" },
        { "Me.V", "V = 5", "0 x 1; 0 x 2" },
        { "Me.V", "Me.V = 5", "0 x 1; 0 x 2" },
        { "mL", "ReDim mL(3)", "10 x 1; 10 x 2" },
        { "mL", "Erase mL", "10 x 1; 10 x 2" },
    };

    [Theory]
    [MemberData(nameof(OwnNames))]
    public async Task What_a_classs_own_name_walks(string walked, string statement, string expected)
    {
        await RunClasses("""
            Dim h As New Holder
            h.Own

            """, ("Holder", HolderCode + $$"""
            Public Sub Own()
                Dim x As Variant, k As Long
                V = Array(1, 2): Fill
                On Error Resume Next
                For Each x In {{walked}}
                    k = k + 1: If k > 4 Then Exit For
                    Err.Clear
                    {{statement}}
                    Debug.Print Err.Number & " x " & x
                Next
            End Sub

            """));
        string.Join("; ", debug.Select(line => line.Value?.ToString())).Should().Be(expected);
    }

    // The copy is a real one: nothing that's done to the object's own array shows in the loop.
    [Theory]
    [InlineData("h.V", "h.Poke", "1; 2")]
    [InlineData("h.V", "h.Wipe", "1; 2")]
    [InlineData("h.V", "h.V = Empty", "1; 2")]
    [InlineData("h.V", "h.Again", "1; 2")]
    [InlineData("h.P", "h.Poke", "1; 2")]
    [InlineData("h.L", "h.PokeL", "1; 2")]
    [InlineData("h.L", "h.Wipe", "1; 2")]
    [InlineData("v", "v(1) = 99", "1; 99")]
    public async Task What_the_loop_reads(string walked, string statement, string expected)
    {
        await RunClasses($$"""
            Dim h As New Holder, v As Variant, x As Variant
            v = Array(1, 2): h.V = Array(1, 2): h.Fill
            For Each x In {{walked}}
                Debug.Print x
                {{statement}}
            Next

            """, ("Holder", HolderCode));
        string.Join("; ", debug.Select(line => line.Value?.ToString())).Should().Be(expected);
    }

    // The loop variable of an inner For Each is refused the object, and nothing of it is kept.
    [Fact]
    public async Task An_object_that_the_loop_variable_was_refused_goes()
    {
        await RunClasses("""
            Sub Probe()
                Dim x As Variant, v As Variant, oa(1) As K
                v = Array(1)
                Set oa(0) = New K: oa(0).Tag = "e0": Set oa(1) = New K: oa(1).Tag = "e1"
                On Error Resume Next
                For Each x In v
                    For Each v In oa: Next
                    Set oa(0) = Nothing: Set oa(1) = Nothing
                    Debug.Print "dropped"
                Next
            End Sub
            Probe

            """, Tagged);
        string.Join("; ", debug.Select(line => line.Value?.ToString())).Should().Be("gone e0; gone e1; dropped");
    }

    // An object in a module's variable is still an object.
    [Fact]
    public async Task An_object_that_a_module_holds_gives_a_copy()
    {
        await RunClasses("""
            Public mh As New Holder
            Dim x As Variant
            mh.V = Array(1, 2)
            For Each x In Module1.mh.V
                mh.V = 5
                Debug.Print x
            Next

            """, ("Holder", HolderCode));
        string.Join(" ", debug.Select(line => line.Value?.ToString())).Should().Be("1 2");
    }

    private static readonly (string, string) Tagged =
        ("K", "Public Tag As String\nPrivate Sub Class_Terminate()\n    Debug.Print \"gone \" & Tag\nEnd Sub\n");

    private const string HolderCode = """
        Public V As Variant
        Private mL() As Long
        Public Sub Fill()
            ReDim mL(1): mL(0) = 1: mL(1) = 2
        End Sub
        Public Sub Redo()
            ReDim mL(3)
        End Sub
        Public Sub Poke()
            V(1) = 99
        End Sub
        Public Sub PokeL()
            mL(1) = 99
        End Sub
        Public Sub Wipe()
            Erase V: Erase mL
        End Sub
        Public Sub Again()
            ReDim V(5)
        End Sub
        Public Property Get L() As Long()
            L = mL
        End Property
        Public Property Get P() As Variant
            P = V
        End Property
        Public Function F() As Variant
            F = V
        End Function
        Public Property Get Me1() As Holder
            Set Me1 = Me
        End Property

        """;
}
