namespace HexIDE.Runtime.Tests;

/// <summary>
/// An object in parentheses (#8106, #8155): VB6 reads its default member there, unless it's what a call hands back in a Variant, or a
/// Variant given to a ByVal parameter (#8885). Measured in VB6 SP6, native code and p-code alike; the rows are in
/// <c>a-control-given-to-a-byref-parameter.md</c> and <c>what-parentheses-give-of-an-object.md</c>.
/// </summary>
public class ObjectInParenthesesTests : BaseVBTestFixture
{
    private const string Procedures = """
        Private Type Rec
        V As Variant
        End Type
        Function GetV() As Variant
        Set GetV = New Impl
        End Function
        Function GetN() As Variant
        Set GetN = Nothing
        End Function
        Function GetO() As Object
        Set GetO = New Impl
        End Function
        Function GetL(ByVal n As Long) As Object
        Set GetL = New Impl
        End Function
        Function GetCol() As Object
        Set GetCol = New Collection
        GetCol.Add New Impl
        End Function
        Sub Pass(ByVal a As Object)
        UV (a)
        End Sub
        Sub PassV(ByVal a)
        UV (a)
        End Sub
        Sub VV(ByVal a As Variant)
        Debug.Print TypeName(a)
        End Sub
        Sub OV(ByVal a As Object)
        Debug.Print TypeName(a)
        End Sub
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
        Dim w(1) As Variant, x As Variant, t As Rec, n As Variant, vd As Variant
        Set late = c
        Set obj = c
        Set v = c
        Set i1 = c
        col.Add obj
        Set w(1) = obj
        Set t.V = obj
        Set n = Nothing
        Set vd = d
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

    // Inside a Function, its own name is a variable of the Function's type: As Object it gives its value, and As Variant it hands its
    // object on where it's taken by value. Measured in VB6 SP6, native code and p-code alike, 2026-12-25.
    [Theory]
    [InlineData("As Object", "UV (Own)", "", "String", "", "", "438 0 91 450")]
    [InlineData("As Object", "U (Own)", "", "String", "", "", "438 0 91 450")]
    [InlineData("As Object", "Debug.Print TypeName((Own))", "", "String", "", "", "438 0 91 450")]
    [InlineData("As Object", "UV Own", "Impl", "Df", "Nothing", "Collection", "0 0 0 0")]
    [InlineData("As Variant", "UV (Own)", "Impl", "Df", "Nothing", "Collection", "0 0 0 0")]
    [InlineData("As Variant", "U (Own)", "", "String", "", "", "438 0 91 450")]
    [InlineData("As Variant", "Debug.Print TypeName((Own))", "", "String", "", "", "438 0 91 450")]
    [InlineData("As Variant", "UV Own", "Impl", "Df", "Nothing", "Collection", "0 0 0 0")]
    public async Task A_functions_own_name_is_read_as_a_variable_of_its_type(string type, string call, string plain, string withDefault,
        string nothing, string collection, string errors)
    {
        await RunClasses($$"""
            Sub U(a)
            Debug.Print TypeName(a)
            End Sub
            Sub UV(ByVal a)
            Debug.Print TypeName(a)
            End Sub
            Function Own(ByVal o As Object) {{type}}
            Set Own = o
            On Error Resume Next
            {{call}}
            Debug.Print CStr(Err.Number)
            End Function
            Sub Main()
            Dim r
            Set r = Own(New Impl)
            Set r = Own(New Df)
            Set r = Own(Nothing)
            Set r = Own(New Collection)
            End Sub
            Main
            """, ("Impl", "Public Sub M()\nEnd Sub\n"),
            ("Df", "Public Property Get V() As String\nAttribute V.VB_UserMemId = 0\nV = \"dflt\"\nEnd Property\n"));

        var number = errors.Split(' ');
        string[] printed = [plain, number[0], withDefault, number[1], nothing, number[2], collection, number[3]];
        AssertDebugLog([.. printed.Where(line => line.Length > 0)]);
    }

    // A late-bound ParamArray takes each argument as any late-bound call does: a Variant hands its object on, variable or call,
    // and an object declared As Object gives its value. Measured as above.
    [Theory]
    [InlineData("l.PA (v)", "Impl", "0")]
    [InlineData("l.PA (GetV())", "Impl", "0")]
    [InlineData("l.PA 1, (v)", "Impl", "0")]
    [InlineData("l.PA 1, (GetV())", "Impl", "0")]
    [InlineData("l.PA (o)", "", "438")]
    [InlineData("l.PA (GetO())", "", "438")]
    [InlineData("l.PA 1, (o)", "", "438")]
    [InlineData("l.PA 1, (GetO())", "", "438")]
    [InlineData("l.PA (d)", "String", "0")]
    [InlineData("l.PA (vd)", "Df", "0")]
    [InlineData("l.PA (none)", "", "91")]
    [InlineData("l.PA o", "Impl", "0")]
    public async Task A_late_bound_ParamArray_takes_what_any_late_bound_call_does(string call, string printed, string error)
    {
        await RunClasses($$"""
            Function GetV() As Variant
            Set GetV = New Impl
            End Function
            Function GetO() As Object
            Set GetO = New Impl
            End Function
            Sub Main()
            Dim l As Object, o As Object, v As Variant, d As Object, vd As Variant, none As Object
            Set l = New Late
            Set o = New Impl
            Set v = o
            Set d = New Df
            Set vd = d
            On Error Resume Next
            {{call}}
            Debug.Print CStr(Err.Number)
            End Sub
            Main
            """, ("Impl", "Public Sub M()\nEnd Sub\n"),
            ("Late", "Public Sub PA(ParamArray a())\nDebug.Print TypeName(a(UBound(a)))\nEnd Sub\n"),
            ("Df", "Public Property Get V() As String\nAttribute V.VB_UserMemId = 0\nV = \"dflt\"\nEnd Property\n"));

        AssertDebugLog(printed.Length == 0 ? [error] : [printed, error]);
    }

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
    [InlineData("U (GetO())")]
    [InlineData("UV (GetO())")]
    [InlineData("OV (GetO())")]
    [InlineData("OV (obj)")]
    [InlineData("UV (GetO)")]
    [InlineData("UV (GetL(2))")]
    [InlineData("Pass c")]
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

    // What comes in a Variant, given to a ByVal parameter. To a ByRef one it's the default member's value, so U (v) is 438 above.
    [Theory]
    [InlineData("UV (v)", "Impl")]
    [InlineData("VV (v)", "Impl")]
    [InlineData("OV (v)", "Impl")]
    [InlineData("TV (v)", "Impl")]
    [InlineData("Call UV((v))", "Impl")]
    [InlineData("For Each x In col: UV (x): Next", "Impl")]
    [InlineData("For Each x In col: OV (x): Next", "Impl")]
    [InlineData("UV (w(1))", "Impl")]
    [InlineData("TV (w(1))", "Impl")]
    [InlineData("UV (t.V)", "Impl")]
    [InlineData("OV (t.V)", "Impl")]
    [InlineData("UV (GetV())", "Impl")]
    [InlineData("OV (GetV())", "Impl")]
    [InlineData("UV (col(1))", "Impl")]
    [InlineData("OV (col.Item(1))", "Impl")]
    [InlineData("PassV c", "Impl")]
    [InlineData("UV (vd)", "Df")]
    [InlineData("VV (vd)", "Df")]
    [InlineData("UV (n)", "Nothing")]
    [InlineData("OV (GetN())", "Nothing")]
    // And a call's Variant to a ByRef parameter, untyped or As Variant.
    [InlineData("U (GetV())", "Impl")]
    [InlineData("V (GetV())", "Impl")]
    [InlineData("U (col(1))", "Impl")]
    [InlineData("V (col.Item(1))", "Impl")]
    // Reasoned, not measured: an item of a Collection that a Function As Object gives is a Variant too.
    [InlineData("UV (GetCol()(1))", "Impl")]
    [InlineData("UV (GetCol(1))", "Impl")]
    public async Task What_comes_in_a_Variant_is_given_as_it_is(string call, string printed)
    {
        await Call(call);

        debug.Select(value => value.Value).Should().Equal(printed, 0L);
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
    [InlineData("col.Add d\nU (col(2))", "Df")]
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
    [InlineData("col.Add (c)")]
    [InlineData("r = (v)")]
    [InlineData("Debug.Print CStr((c))")]
    public async Task Elsewhere_a_class_with_no_default_member_is_438(string call)
    {
        await Call(call);

        debug.Select(value => value.Value).Should().Equal(438L);
    }

    [Fact]
    public async Task Array_refuses_a_class_with_no_default_member_with_13()
    {
        await Call("r = Array((c))");

        debug.Select(value => value.Value).Should().Equal(13L);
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
