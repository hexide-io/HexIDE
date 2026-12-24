namespace HexIDE.Runtime.Tests;

/// <summary>
/// An object in parentheses (#8106, #8155): VB6 reads its default member there, whatever the parameter is, unless it's what a call
/// hands back in a Variant. Measured in VB6 SP6, native code and p-code alike; the rows are in
/// <c>a-control-given-to-a-byref-parameter.md</c> and <c>what-parentheses-give-of-an-object.md</c>.
/// </summary>
public class ObjectInParenthesesTests : BaseVBTestFixture
{
    private const string Procedures = """
        Sub U(a)
        Debug.Print TypeName(a)
        End Sub
        Sub UV(ByVal a)
        Debug.Print TypeName(a)
        End Sub
        Sub V(a As Variant)
        Debug.Print TypeName(a)
        End Sub
        Sub O(a As Object)
        Debug.Print TypeName(a)
        End Sub
        Sub T(a As Impl)
        Debug.Print TypeName(a)
        End Sub
        Sub TV(ByVal a As Impl)
        Debug.Print TypeName(a)
        End Sub
        Sub I(a As IHas)
        Debug.Print TypeName(a) & a.Q
        End Sub
        Sub S(a As String)
        Debug.Print a
        End Sub
        Sub PA(ParamArray a())
        Debug.Print TypeName(a(0))
        End Sub
        Sub OP(Optional a)
        Debug.Print TypeName(a)
        End Sub
        Function GetC() As Impl
        Set GetC = New Impl
        End Function
        Function GetI() As IHas
        Set GetI = New Impl
        End Function
        Function F0(a)
        F0 = "F0 " & TypeName(a)
        End Function
        Function FV()
        Set FV = New Impl
        End Function
        Sub Two(a, b)
        Debug.Print TypeName(a) & " " & TypeName(b)
        End Sub
        """;

    private Task Call(string call) => RunClasses($"""
        Public mv
        {Procedures}
        Sub Main()
        Dim c As New Impl, obj As Object, v, d As New Df, i1 As IHas, none As Object, late As Object, o1 As New DfO, r, h As New Holder, col As New Collection, nested As New Collection
        Set late = c
        Set obj = c
        Set v = c
        Set i1 = c
        On Error Resume Next
        {call}
        Debug.Print Err.Number
        End Sub
        Main
        """,
        ("IHas", "Public Function Q() As String\nEnd Function\n"),
        ("Holder", "Public V\nPublic Property Get P()\nSet P = V\nEnd Property\nPublic Property Get O() As Object\nSet O = V\nEnd Property\n"),
        ("Impl", "Implements IHas\nPublic Event E(ByVal a)\nPublic Sub M(a)\nDebug.Print TypeName(a)\nEnd Sub\nPublic Sub Fire(ByVal a As Object)\nRaiseEvent E((a))\nEnd Sub\nPublic Property Get P(a)\nP = \"P \" & TypeName(a)\nEnd Property\nPublic Property Let P(a, v)\nDebug.Print \"let \" & TypeName(a)\nEnd Property\nPrivate Function IHas_Q() As String\nIHas_Q = \" q\"\nEnd Function\n"),
        ("Df", "Public Property Get V() As String\nAttribute V.VB_UserMemId = 0\nV = \"dflt\"\nEnd Property\n"),
        ("DfO", "Public Property Get V() As Object\nAttribute V.VB_UserMemId = 0\nSet V = New Impl\nEnd Property\n"));

    [Theory]
    [InlineData("U (c)")]
    [InlineData("UV (c)")]
    [InlineData("V (c)")]
    [InlineData("O (c)")]
    [InlineData("T (c)")]
    [InlineData("TV (c)")]
    [InlineData("I (c)")]
    [InlineData("PA (c)")]
    [InlineData("OP (c)")]
    [InlineData("U (obj)")]
    [InlineData("O (v)")]
    [InlineData("I (i1)")]
    [InlineData("S (obj)")]
    [InlineData("Call T((c))")]
    [InlineData("T (GetC())")]
    [InlineData("T (New Impl)")]
    [InlineData("c.M (c)")]
    [InlineData("U a:=(c)")]
    [InlineData("Two 1, (c)")]
    [InlineData("Two b:=(c), a:=1")]
    [InlineData("r = F0((c))")]
    [InlineData("r = c.P((c))")]
    [InlineData("c.P((c)) = 1")]
    [InlineData("late.M (c)")]
    [InlineData("r = late.P((c))")]
    [InlineData("late.P((c)) = 1")]
    [InlineData("CallByName c, \"M\", VbMethod, (c)")]
    [InlineData("CallByName (c), \"M\", VbMethod, 1")]
    [InlineData("c.Fire c")]
    public async Task A_class_with_no_default_member_is_refused_at_the_call(string call)
    {
        await Call(call);

        debug.Select(v => v.Value).Should().Equal(438L);
    }

    [Theory]
    [InlineData("U (none)")]
    [InlineData("O (none)")]
    public async Task Nothing_is_error_91(string call)
    {
        await Call(call);

        debug.Select(v => v.Value).Should().Equal(91L);
    }

    [Theory]
    [InlineData("U (d)", "String")]
    [InlineData("UV (d)", "String")]
    [InlineData("S (d)", "dflt")]
    [InlineData("U (o1)", "Impl")]
    [InlineData("Two 1, (d)", "Integer String")]
    [InlineData("Debug.Print F0((d))", "F0 String")]
    [InlineData("Debug.Print c.P((d))", "P String")]
    [InlineData("c.P((d)) = 1", "let String")]
    [InlineData("late.M (d)", "String")]
    [InlineData("CallByName c, \"M\", VbMethod, (d)", "String")]
    public async Task A_class_with_a_default_member_gives_its_value(string call, string printed)
    {
        await Call(call);

        debug.Select(v => v.Value).Should().Equal(printed, 0L);
    }

    [Theory]
    [InlineData("col.Add c\nU (col(1))", "Impl")]
    [InlineData("col.Add d\nU (col(1))", "Df")]
    [InlineData("col.Add c, \"k\"\nU (col!k)", "Impl")]
    [InlineData("col.Add c\nDebug.Print TypeName((col(1)))", "Impl")]
    [InlineData("col.Add c\nSet r = (col(1))\nU r", "Impl")]
    [InlineData("U (FV())", "Impl")]
    [InlineData("Set h.V = c\nU (h.V)", "Impl")]
    [InlineData("Set h.V = c\nU (h.P)", "Impl")]
    [InlineData("Set late = h\nSet h.V = c\nU (late.O)", "Impl")]
    [InlineData("Set r = (v)\nU r", "Impl")]
    public async Task What_a_call_hands_back_in_a_Variant_is_given(string call, string printed)
    {
        await Call(call);

        debug.Select(value => value.Value).Should().Equal(printed, 0L);
    }

    [Theory]
    [InlineData("Set h.V = c\nU (h.O)")]
    [InlineData("nested.Add c\ncol.Add nested\nU (col(1)(1))")]
    [InlineData("Set mv = c\nU (Module1.mv)")]
    [InlineData("Debug.Print TypeName((c))")]
    [InlineData("r = Array((c))")]
    [InlineData("col.Add (c)")]
    [InlineData("r = (v)")]
    [InlineData("Debug.Print CStr((c))")]
    public async Task Elsewhere_a_class_with_no_default_member_is_438(string call)
    {
        await Call(call);

        debug.Select(value => value.Value).Should().Equal(438L);
    }

    // Without them the object goes in, and a Function's result has the parameter's class, or its interface.
    [Theory]
    [InlineData("Call U(c)", "Impl")]
    [InlineData("T New Impl", "Impl")]
    [InlineData("T GetC()", "Impl")]
    [InlineData("I GetC()", "Impl q")]
    [InlineData("I GetI()", "Impl q")]
    [InlineData("U d", "Df")]
    public async Task Without_parentheses_the_object_is_given(string call, string printed)
    {
        await Call(call);

        debug.Select(v => v.Value).Should().Equal(printed, 0L);
    }
}
