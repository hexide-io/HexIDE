using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A variable handed to a default member as its index, which the member takes ByRef unless it says otherwise (#8357).
/// VB6 SP6, native code and p-code, 2026-12-24:
/// docs/vb6-fidelity-oracle/a-variable-handed-to-a-default-member-as-its-index.md, whose classes these are.
/// </summary>
public class DefaultMemberIndexByRefTests : BaseVBTestFixture
{
    private const string Bag = """
        Public Kept As Variant
        Public Property Get Item(x As Variant) As Variant
        Attribute Item.VB_UserMemId = 0
            x = x + 1
            Item = x
        End Property
        Public Property Let Item(x As Variant, ByVal v As Variant)
            x = x + 10
            Kept = v
        End Property
        Public Property Set Item(x As Variant, ByVal v As Variant)
            x = x + 20
            Set Kept = v
        End Property

        """;

    private const string Num = """
        Public Property Get Item(n As Long) As Variant
        Attribute Item.VB_UserMemId = 0
            n = n + 1
            Item = n
        End Property
        Public Property Let Item(n As Long, ByVal v As Variant)
            n = n + 10
        End Property

        """;

    private const string Hold = """
        Private b As New Bag
        Public Property Get Held() As Bag
            Set Held = b
        End Property
        Public Function Give(k As Variant) As Bag
            k = k + 100
            Set Give = b
        End Function

        """;

    private const string Two = """
        Public Kept As Variant
        Public Property Get Item(Optional x As Variant = 5, Optional y As Variant = 6) As Variant
        Attribute Item.VB_UserMemId = 0
            x = 3
            Kept = IsMissing(y)
        End Property
        Public Property Let Item(Optional x As Variant = 5, Optional y As Variant = 6, ByVal v As Variant)
            x = 3
            Kept = IsMissing(y)
        End Property

        """;

    private const string Makers = """
        Type Rec
            b As Bag
            n As Integer
        End Type
        Function MakeBag() As Bag
            Set MakeBag = New Bag
        End Function
        Function MakeNum() As Num
            Set MakeNum = New Num
        End Function
        Function MakeTwo() As Two
            Static made As New Two
            Set MakeTwo = made
        End Function

        """;

    private Task Probe(string code) => RunClasses(Makers + code, ("Bag", Bag), ("Num", Num), ("Hold", Hold), ("Two", Two));

    [Theory]
    [InlineData("r = b.Item(v)", "v", "2")]
    [InlineData("r = b(v)", "v", "2")]
    [InlineData("r = o(v)", "v", "2")]
    [InlineData("r = MakeBag()(v)", "v", "2")]
    [InlineData("r = bags(0)(v)", "v", "2")]
    [InlineData("r = u.b(v)", "v", "2")]
    [InlineData("r = c(1)(v)", "v", "2")]
    [InlineData("r = h.Held(v)", "v", "2")]
    [InlineData("r = h.Give(v)(v)", "v", "102")]
    [InlineData("r = oh.Held(v)", "v", "2")]
    [InlineData("b.Item(v) = 5", "v", "11")]
    [InlineData("b(v) = 5", "v", "11")]
    [InlineData("o(v) = 5", "v", "11")]
    [InlineData("MakeBag()(v) = 5", "v", "11")]
    [InlineData("bags(0)(v) = 5", "v", "11")]
    [InlineData("u.b(v) = 5", "v", "11")]
    [InlineData("c(1)(v) = 5", "v", "11")]
    [InlineData("oh.Held(v) = 5", "v", "11")]
    [InlineData("Set b.Item(v) = b", "v", "21")]
    [InlineData("r = b(i)", "i", "2")]
    [InlineData("r = MakeBag()(i)", "i", "2")]
    [InlineData("b(i) = 5", "i", "11")]
    [InlineData("o(i) = 5", "i", "11")]
    [InlineData("r = o(i)", "i", "2")]
    [InlineData("r = b(a(1))", "a(1)", "2")]
    [InlineData("r = MakeBag()(a(1))", "a(1)", "2")]
    [InlineData("b(a(1)) = 5", "a(1)", "11")]
    [InlineData("o(a(1)) = 5", "a(1)", "11")]
    [InlineData("MakeBag()(a(1)) = 5", "a(1)", "11")]
    [InlineData("r = b(u.n)", "u.n", "2")]
    [InlineData("r = MakeBag()(u.n)", "u.n", "2")]
    [InlineData("b(u.n) = 5", "u.n", "11")]
    [InlineData("o(u.n) = 5", "u.n", "11")]
    [InlineData("r = b((v))", "v", "1")]
    [InlineData("r = MakeBag()((v))", "v", "1")]
    [InlineData("b((v)) = 5", "v", "1")]
    [InlineData("o((v)) = 5", "v", "1")]
    [InlineData("r = m.Item(g)", "g", "2")]
    [InlineData("r = m(g)", "g", "2")]
    [InlineData("r = MakeNum()(g)", "g", "2")]
    [InlineData("m.Item(g) = 5", "g", "11")]
    [InlineData("m(g) = 5", "g", "11")]
    [InlineData("MakeNum()(g) = 5", "g", "11")]
    [InlineData("r = om(g)", "g", "2")]
    [InlineData("om(g) = 5", "g", "11")]
    [InlineData("b(v) = v", "v", "11", "1")]
    [InlineData("b(v) = b(v)", "v", "12", "2")]
    [InlineData("b.Item(v) = v", "v", "11", "1")]
    [InlineData("b(v) = v + 1", "v", "11", "2")]
    public async Task The_index_is_written_back_as_through_the_members_name(string statement, string variable, string after,
        string? kept = null)
    {
        await Probe($"""
            Dim b As New Bag, h As New Hold, m As New Num, v As Variant, r As Variant, i As Integer, g As Long
            Dim o As Object, oh As Object, om As Object, u As Rec, bags(1) As Bag, a(2) As Variant, c As New Collection
            Set o = b
            Set oh = h
            Set om = m
            Set u.b = b
            Set bags(0) = b
            c.Add b
            {variable} = 1
            {statement}
            Debug.Print CStr({variable})
            Debug.Print CStr({(kept is null ? "\"\"" : "b.Kept")})
            """);
        AssertDebugLog([new Vb6Value(after), new Vb6Value(kept ?? "")]);
    }

    // The first use of an As New variable is what makes its object, and it's asked for after the index.
    [Fact]
    public async Task The_first_use_of_an_As_New_variable_writes_the_index_back_too()
    {
        await Probe("""
            Dim b As New Bag, v As Variant
            v = 1
            b(v) = 5
            Debug.Print CStr(v)
            """);
        AssertDebugLog([new Vb6Value("11")]);
    }

    // Both indexes are one variable, so the member writes the first and finds the second supplied.
    [Theory]
    [InlineData("r = t.Item(v, v)")]
    [InlineData("r = t(v, v)")]
    [InlineData("r = ot(v, v)")]
    [InlineData("r = MakeTwo()(v, v)")]
    [InlineData("t(v, v) = 5")]
    [InlineData("ot(v, v) = 5")]
    [InlineData("MakeTwo()(v, v) = 5")]
    public async Task An_omitted_argument_given_twice_is_one_variable(string statement)
    {
        await Probe($"""
            Sub Omit(Optional v As Variant)
                Dim t As Two, ot As Object, r As Variant
                Set t = MakeTwo()
                Set ot = t
                {statement}
                Debug.Print t.Kept
                Debug.Print IsMissing(v)
            End Sub
            Omit
            """);
        AssertDebugLog([new Vb6Value(false), new Vb6Value(false)]);
    }

    // The same through a class's own variable, where the index goes on to what it holds (#8369).
    [Fact]
    public async Task An_index_through_a_member_keeps_its_blank_and_writes_back()
    {
        await RunClasses("""
            Dim h As New Owner, v As Variant, r As Variant
            Set h.B = New Bag
            v = 1
            r = h.B(v, 2)
            Debug.Print CStr(v)
            r = h.B(, 2)
            Debug.Print CStr(r)
            """, ("Owner", "Public B As Bag"), ("Bag", """
            Public Property Get Item(Optional a As Variant = 4, Optional b As Variant = 5) As Variant
            Attribute Item.VB_UserMemId = 0
                If IsMissing(a) Then Item = "missing" Else Item = a
                a = 9
            End Property
            """));

        AssertDebugLog([new Vb6Value("9"), new Vb6Value("4")]);
    }
}
