using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A reference to an object through an interface stays one wherever it's put (#7865), measured on VB6 SP6, native and p-code alike: the two sections
/// "An interface reference held in ..." and "An interface in a field ..." of implements-and-interface-typed-variables.md.
/// </summary>
public class InterfaceReferenceTests : BaseVBTestFixture
{
    private const string Interface = """
        Public Property Get V() As Integer
        End Property
        Public Property Get Only() As Integer
        End Property
        """;

    private const string Implementer = """
        Implements IGet
        Private Property Get IGet_V() As Integer
            IGet_V = 11
        End Property
        Private Property Get IGet_Only() As Integer
            IGet_Only = 33
        End Property
        Public Property Get V() As Integer
            V = 22
        End Property
        Public Property Get Own() As Integer
            Own = 44
        End Property
        Private Sub Class_Terminate()
            Terminated = Terminated + 1
        End Sub
        """;

    private const string Declarations = """
        Private Type Slots
            O As Object
            V As Variant
        End Type
        Public Terminated As Long

        Private Function ObjectResult(ByVal q As IGet) As Object
            Set ObjectResult = q
        End Function

        Private Function VariantResult(ByVal q As IGet) As Variant
            Set VariantResult = q
        End Function

        Private Function ObjectValue(ByVal q As Object) As Integer
            ObjectValue = q.V
        End Function

        Private Function VariantValue(ByVal q As Variant) As Integer
            VariantValue = q.V
        End Function

        Private Function ObjectRefValue(ByRef q As Object) As Integer
            ObjectRefValue = q.V
        End Function

        Private Function ClassValue(ByVal q As Class1) As Integer
            ClassValue = q.V
        End Function

        Private Function InterfaceValue(ByVal q As IGet) As Integer
            InterfaceValue = q.V
        End Function

        Private Function ParamArrayValue(ParamArray q() As Variant) As Integer
            ParamArrayValue = q(0).V
        End Function
        """;

    private Task RunReferences(string body) => RunClasses($"""
        {Declarations}

        Dim k As Class1, x As IGet
        Set k = New Class1
        Set x = k
        {body}
        """, ("IGet", Interface), ("Class1", Implementer));

    private const string ObjectSlot = "Dim o As Object : Set o = x";
    private const string VariantSlot = "Dim v As Variant : Set v = x";
    private const string ObjectArray = "Dim a(0) As Object : Set a(0) = x";
    private const string VariantArray = "Dim a(0) As Variant : Set a(0) = x";
    private const string ObjectField = "Dim t As Slots : Set t.O = x";
    private const string VariantField = "Dim t As Slots : Set t.V = x";
    private const string Collection = "Dim co As New Collection : co.Add x";

    [Theory]
    [InlineData(ObjectSlot, "o.V", 11)]
    [InlineData(ObjectSlot, "o.Own", 0, 438)]
    [InlineData(ObjectSlot, "o.Only", 33)]
    [InlineData(VariantSlot, "v.V", 11)]
    [InlineData(VariantSlot, "v.Own", 0, 438)]
    [InlineData(VariantSlot, "v.Only", 33)]
    [InlineData(ObjectArray, "a(0).V", 11)]
    [InlineData(ObjectArray, "a(0).Own", 0, 438)]
    [InlineData(ObjectArray, "a(0).Only", 33)]
    [InlineData(VariantArray, "a(0).V", 11)]
    [InlineData(VariantArray, "a(0).Own", 0, 438)]
    [InlineData(VariantArray, "a(0).Only", 33)]
    [InlineData(ObjectField, "t.O.V", 11)]
    [InlineData(ObjectField, "t.O.Own", 0, 438)]
    [InlineData(ObjectField, "t.O.Only", 33)]
    [InlineData(VariantField, "t.V.V", 11)]
    [InlineData(VariantField, "t.V.Own", 0, 438)]
    [InlineData(VariantField, "t.V.Only", 33)]
    [InlineData(Collection, "co(1).V", 11)]
    [InlineData(Collection, "co(1).Own", 0, 438)]
    [InlineData("", "ObjectResult(x).V", 11)]
    [InlineData("", "ObjectResult(x).Own", 0, 438)]
    [InlineData("", "VariantResult(x).V", 11)]
    [InlineData("", "VariantResult(x).Own", 0, 438)]
    [InlineData("", "ObjectValue(x)", 11)]
    [InlineData("", "VariantValue(x)", 11)]
    [InlineData(ObjectSlot, "ObjectRefValue(o)", 11)]
    [InlineData("", """CallByName(x, "V", VbGet)""", 11)]
    [InlineData("", """CallByName(x, "Own", VbGet)""", 0, 438)]
    [InlineData("", """CallByName(x, "Only", VbGet)""", 33)]
    [InlineData("Dim a As Variant : a = Array(x, k)", "a(0).V", 11)]
    [InlineData("Dim o As Object : Set o = IIf(True, x, k)", "o.V", 11)]
    [InlineData(ObjectSlot + " : Dim o2 As Object : Set o2 = o", "o2.V", 11)]
    [InlineData(VariantSlot + " : Dim o2 As Object : Set o2 = v", "o2.V", 11)]
    [InlineData(ObjectSlot + " : Dim k2 As Class1 : Set k2 = o", "k2.V", 22)]
    [InlineData(ObjectSlot + " : Dim k2 As Class1 : Set k2 = o : Dim o2 As Object : Set o2 = k2", "o2.V", 22)]
    [InlineData("Dim o2 As Object : Set o2 = k : Dim x2 As IGet : Set x2 = o2", "x2.V", 11)]
    [InlineData(ObjectSlot, "ClassValue(o)", 22)]
    [InlineData("Dim o As Object : Set o = k", "InterfaceValue(o)", 11)]
    [InlineData("Dim a(0) As Class1 : Set a(0) = x", "a(0).V", 22)]
    [InlineData("", "ObjectValue((x))", 0, 438)]
    [InlineData("", "ParamArrayValue(x)", 11)]
    public async Task MemberLookupUsesTheCarriedInterface(string setup, string expression, int value, int error = 0)
    {
        await RunReferences($"""
            {setup}
            On Error Resume Next
            Dim actual As Integer
            actual = {expression}
            Debug.Print Err.Number
            Debug.Print actual
            """);
        AssertDebugLog([new Vb6Value((long)error), value]);
    }

    [Theory]
    [InlineData("TypeName(o)", "Class1")]
    [InlineData("o Is k", "True")]
    [InlineData("o Is x", "True")]
    [InlineData("TypeOf o Is Class1", "True")]
    [InlineData("TypeOf o Is IGet", "True")]
    public async Task IdentityAndTypeQueriesUseTheObject(string expression, string expected)
    {
        await RunReferences($"""
            {ObjectSlot}
            Debug.Print CStr({expression})
            """);
        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task WithKeepsTheInterface()
    {
        await RunReferences($"""
            {ObjectSlot}
            With o
                Debug.Print .V
            End With
            """);
        AssertDebugLog([11]);
    }

    [Fact]
    public async Task CollectionItemsKeepTheirOwnViews()
    {
        await RunReferences($"""
            {Collection}
            co.Add k
            Debug.Print co(1).V
            Debug.Print co(2).V
            """);
        AssertDebugLog([11, 22]);
    }

    [Theory]
    [InlineData("Object")]
    [InlineData("Variant")]
    public async Task ForEachKeepsEachCollectionItemsView(string type)
    {
        await RunReferences($"""
            {Collection}
            co.Add k
            Dim item As {type}
            For Each item In co
                Debug.Print item.V
            Next
            """);
        AssertDebugLog([11, 22]);
    }

    [Theory]
    [InlineData(ObjectSlot, "Set o = Nothing")]
    [InlineData(VariantSlot, "Set v = Nothing")]
    [InlineData(ObjectArray, "Set a(0) = Nothing")]
    [InlineData(VariantArray, "Set a(0) = Nothing")]
    [InlineData(ObjectField, "Set t.O = Nothing")]
    [InlineData(VariantField, "Set t.V = Nothing")]
    [InlineData(Collection, "co.Remove 1")]
    [InlineData("Dim o As Object : Set o = ObjectResult(x)", "Set o = Nothing")]
    [InlineData("Dim v As Variant : Set v = VariantResult(x)", "Set v = Nothing")]
    [InlineData("Dim a As Variant : a = Array(x, k)", "Erase a")]
    [InlineData("Dim o As Object : Set o = IIf(True, x, k)", "Set o = Nothing")]
    public async Task LastReferenceStillTerminatesTheObjectOnce(string hold, string release)
    {
        await RunReferences($"""
            {hold}
            Set x = Nothing
            Set k = Nothing
            Debug.Print Terminated
            {release}
            Debug.Print Terminated
            """);
        AssertDebugLog([new Vb6Value(0L), new Vb6Value(1L)]);
    }

    [Theory]
    [InlineData("ByVal q As Object")]
    [InlineData("ByVal q As Variant")]
    [InlineData("ParamArray q() As Variant")]
    public async Task AParameterKeepsTheObjectAliveUntilTheCallReturns(string parameter)
    {
        await RunClasses($"""
            Public Terminated As Long
            Private k As Class1, x As IGet

            Private Sub Hold({parameter})
                Set x = Nothing
                Set k = Nothing
                Debug.Print Terminated
            End Sub

            Set k = New Class1
            Set x = k
            Hold {(parameter.StartsWith("ParamArray", StringComparison.Ordinal) ? "GetView()" : "x")}
            Debug.Print Terminated

            Private Function GetView() As IGet
                Set GetView = x
            End Function
            """, ("IGet", Interface), ("Class1", Implementer));
        AssertDebugLog([new Vb6Value(0L), new Vb6Value(1L)]);
    }

    [Fact]
    public async Task EventArgumentUsesTheSameObjectParameterBinding()
    {
        await RunClasses($"""
            {Declarations}
            Dim source As Emitter, sink As Listener, x As IGet
            Set source = New Emitter
            Set sink = New Listener
            sink.Listen source
            Set x = New Class1
            source.Send x
            Set x = Nothing
            Debug.Print Terminated
            sink.Clear
            Debug.Print Terminated
            """, ("IGet", Interface), ("Class1", Implementer), ("Emitter", """
            Public Event Carry(ByVal value As Object)
            Public Sub Send(ByVal value As IGet)
                RaiseEvent Carry(value)
            End Sub
            """), ("Listener", """
            Private WithEvents source As Emitter
            Private held As Object
            Public Sub Listen(ByVal emitter As Emitter)
                Set source = emitter
            End Sub
            Private Sub source_Carry(ByVal value As Object)
                Debug.Print value.V
                Set held = value
            End Sub
            Public Sub Clear()
                Set held = Nothing
            End Sub
            """));
        AssertDebugLog([11, new Vb6Value(0L), new Vb6Value(1L)]);
    }

    [Fact]
    public async Task LateBoundLetUsesTheCarriedInterfacesDefault()
    {
        await RunClasses("""
            Dim x As IFoo, o As Object
            Set x = New C1
            Set o = x
            o = 5
            """, ("IFoo", """
            Public Property Get V() As Variant
            Attribute V.VB_UserMemId = 0
            End Property
            Public Property Let V(ByVal value As Variant)
            End Property
            """), ("C1", """
            Implements IFoo
            Private Property Get IFoo_V() As Variant
                IFoo_V = "iget"
            End Property
            Private Property Let IFoo_V(ByVal value As Variant)
                Debug.Print "ILet" & TypeName(value) & CStr(value)
            End Property
            Public Property Get Own() As Variant
            Attribute Own.VB_UserMemId = 0
                Own = "own"
            End Property
            Public Property Let Own(ByVal value As Variant)
                Debug.Print "OwnLet" & TypeName(value) & CStr(value)
            End Property
            """));
        AssertDebugLog(["ILetInteger5"]);
    }

    private const string WithDefault = """
        Public Property Get V() As Variant
        Attribute V.VB_UserMemId = 0
        End Property
        Public Property Let V(ByVal x As Variant)
        End Property
        """;

    private const string WithoutDefault = """
        Public Property Get V() As Variant
        End Property
        Public Property Let V(ByVal x As Variant)
        End Property
        """;

    private const string Hidden = """
        Public Property Get V() As Long
        End Property
        Private Function Secret() As Long
        End Function
        """;

    private const string C1 = """
        Implements IFoo
        Implements IBar
        Implements IGet
        Public Property Get Own() As Variant
        Attribute Own.VB_UserMemId = 0
            Own = "own"
        End Property
        Public Property Let Own(ByVal x As Variant)
            Debug.Print "OwnLet"
        End Property
        Private Property Get IFoo_V() As Variant
            IFoo_V = "iget"
        End Property
        Private Property Let IFoo_V(ByVal x As Variant)
            Debug.Print "IFooLet " & TypeName(x)
        End Property
        Private Property Get IBar_V() As Variant
        End Property
        Private Property Let IBar_V(ByVal x As Variant)
            Debug.Print "IBarLet"
        End Property
        Public Property Get V() As Long
            V = 22
        End Property
        Private Property Get IGet_V() As Long
            IGet_V = 11
        End Property
        Private Function IGet_Secret() As Long
            IGet_Secret = 99
        End Function
        Private Sub Class_Terminate()
            Debug.Print "ends"
        End Sub
        """;

    private const string OnlyGet = """
        Public Property Get V() As Variant
        End Property
        """;

    private const string ExtraLet = """
        Implements IRd
        Private Property Get IRd_V() As Variant
            IRd_V = 1
        End Property
        Private Property Let IRd_V(ByVal x As Variant)
            Debug.Print "the extra Let ran"
        End Property
        """;

    private Task RunWithDefaults(string body) => RunClasses($$"""
        Private Sub ByV(ByVal o As Object, ByVal y As IFoo)
            Set o = y: o = 5: Debug.Print o & ""
        End Sub
        Private Sub ByR(ByRef o As Object, ByVal y As IFoo)
            Set o = y: o = 5: Debug.Print o & ""
        End Sub
        Private Sub Opt(ByVal y As IFoo, Optional ByVal o As Object)
            Set o = y: o = 5: Debug.Print o & ""
        End Sub
        Private Sub Vrt(ByVal v As Variant, ByVal y As IFoo)
            Set v = y: Debug.Print v & ""
        End Sub
        Private Function GetK(ByVal arg As IGet) As C1
            Set GetK = arg
            Debug.Print "inside " & GetK.V
            Show GetK
        End Function
        Private Function GetO(ByVal arg As IGet) As Object
            Set GetO = arg
            Show GetO
        End Function
        Private Sub Show(ParamArray q())
            Dim i As Long
            For i = 0 To UBound(q)
                Debug.Print "given " & q(i).V
            Next
        End Sub

        Dim c As C1, y As IFoo, b As IBar, g As IGet, o As Object
        Set c = New C1: Set y = c: Set b = c: Set g = c
        {{body}}
        On Error GoTo 0
        Debug.Print "done"
        Set c = Nothing: Set y = Nothing: Set b = Nothing: Set g = Nothing: Set o = Nothing
        """, ("IFoo", WithDefault), ("IBar", WithoutDefault), ("IGet", Hidden), ("C1", C1), ("IRd", OnlyGet), ("CX", ExtraLet));

    [Theory]
    [InlineData("ByV Nothing, y", "IFooLet Integer", "iget")]
    [InlineData("ByR o, y", "IFooLet Integer", "iget")]
    [InlineData("Opt y", "IFooLet Integer", "iget")]
    [InlineData("Vrt 1, y", "iget")]
    [InlineData("Set o = y: o = 5: Debug.Print o & @@", "IFooLet Integer", "iget")]
    // Without a default member of its own the interface has none, whatever the class has. The reference stays.
    [InlineData("On Error Resume Next: Set o = b: o = 5: Debug.Print CStr(Err.Number) & TypeName(o)", "438C1")]
    [InlineData("On Error Resume Next: Dim a(0) As Object: Set a(0) = b: a(0) = 5: Debug.Print CStr(Err.Number) & TypeName(a(0)): Erase a", "438C1")]
    [InlineData("On Error Resume Next: Set o = b: Debug.Print o & @@: Debug.Print CStr(Err.Number)", "438")]
    // A Function's result is what it's declared as, and so is its name inside it.
    [InlineData("Debug.Print CStr(GetK(g).V)", "inside 22", "given 22", "22")]
    [InlineData("Set o = GetK(g): Debug.Print CStr(o.V)", "inside 22", "given 22", "22")]
    [InlineData("Set o = GetO(g): Debug.Print CStr(o.V)", "given 11", "11")]
    [InlineData("Show g, c", "given 11", "given 22")]
    [InlineData("Set o = g: Debug.Print CStr(o.Secret): Debug.Print CStr(CallByName(g, @Secret@, VbMethod))", "99", "99")]
    [InlineData("On Error Resume Next: Set o = g: Debug.Print o.IGet_Secret: Debug.Print CStr(Err.Number): Err.Clear: Debug.Print o.Own: Debug.Print CStr(Err.Number)", "438", "438")]
    [InlineData("Dim a() As Object, w As Variant: ReDim a(0): Set a(0) = g: w = a: Debug.Print CStr(w(0).V): Erase a: w = Empty", "11")]
    [InlineData("Dim a() As IGet, w As Variant, a2() As Object: ReDim a(0): Set a(0) = c: w = a: a2 = w: Debug.Print w(0).V & @ @ & a2(0).V: Erase a: Erase a2: w = Empty", "11 11")]
    [InlineData("Dim a() As C1, w As Variant, a2() As Object: ReDim a(0): Set a(0) = c: w = a: a2 = w: Debug.Print w(0).V & @ @ & a2(0).V: Erase a: Erase a2: w = Empty", "22 22")]
    public async Task What_an_interface_reference_reaches_from_everywhere(string body, params string[] expected)
    {
        await RunWithDefaults(body.Replace('@', '"'));
        AssertDebugLog([.. expected, "done", "ends"]);
    }

    // The interface has only a Get. The class's extra Let isn't the interface's, and never runs.
    [Theory]
    [InlineData("o.V = 7", 451)]
    [InlineData("CallByName x, @V@, VbLet, 8", 451)]
    [InlineData("x.V = 7", 424)]
    [InlineData("Set o.V = o", 450)]
    public async Task An_interfaces_Get_alone_takes_no_value(string statement, int error)
    {
        await RunClasses($"""
            Dim x As IRd, o As Object
            Set x = New CX: Set o = x
            On Error Resume Next
            {statement.Replace('@', '"')}
            Debug.Print CStr(Err.Number)
            """, ("IRd", OnlyGet), ("CX", ExtraLet));
        AssertDebugLog([error.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
    }
}
