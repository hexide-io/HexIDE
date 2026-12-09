using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Interpreter-advanced Phase 4.1 — class <c>Property Get/Let/Set</c>. Access kind selects the accessor: a read
/// (<c>= x.P</c>) dispatches Get, a value-assign (<c>x.P = v</c>) dispatches Let, an object-assign
/// (<c>Set x.P = o</c>) dispatches Set — the same instance-env + <c>Me</c> dispatch as methods. The Let/Set
/// value coerces to the accessor parameter's declared type.
/// </summary>
public class PropertyTests : BaseVBTestFixture
{
    // Measured on vb6.exe SP6, native and p-code: https://github.com/hexide-io/HexIDE/issues/177
    // (oracle PR #4042). Index arguments precede the assigned value.
    private const string IndexedItem = """
        Private m(5) As Variant
        Public Property Get Item(ByVal i As Long) As Variant
            If IsObject(m(i)) Then
                Set Item = m(i)
            Else
                Item = m(i)
            End If
        End Property
        Public Property Let Item(ByVal i As Long, ByVal v As Variant)
            m(i) = v
        End Property
        Public Property Set Item(ByVal i As Long, ByVal v As Object)
            Set m(i) = v
        End Property
        """;

    // VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/issues/6616 (oracle PR #6629).
    private const string OptionalIndexedItem = """
        Public Property Let Item(Optional ByVal i As Long = 7, ByVal v As Long)
            Debug.Print i
            Debug.Print v
        End Property
        """;

    private const string OptionalIndexedItemWithGetter = OptionalIndexedItem + "\n" + """
        Public Property Get Item(Optional ByVal i As Long = 7) As Long
            Item = i
        End Property
        """;

    private const string OptionalVariantIndexedItemWithGetter = """
        Public Property Get Item2(Optional i As Variant) As Long
            Debug.Print IsMissing(i)
        End Property
        Public Property Let Item2(Optional i As Variant, ByVal v As Long)
            Debug.Print IsMissing(i)
        End Property
        """;

    [Theory]
    [InlineData("o.Item = 5", 7)]
    [InlineData("o.Item(2) = 5", 2)]
    [InlineData("x.Item = 5", 7)]
    [InlineData("x.Item(2) = 5", 2)]
    public async Task IndexedPropertyLet_BindsOptionalIndex(string statement, long expectedIndex)
    {
        await RunClasses($$"""
            Dim o As New CItem
            Dim x As Object
            Set x = o
            {{statement}}
            """, ("CItem", OptionalIndexedItem));
        AssertDebugLog([new Vb6Value(expectedIndex), new Vb6Value(5L)]);
    }

    [Fact]
    public async Task CallByNameLet_BindsOptionalIndex()
    {
        await RunClasses("""
            Dim o As New CItem
            Dim x As Object
            Set x = o
            CallByName x, "Item", VbLet, 5
            """, ("CItem", OptionalIndexedItem));
        AssertDebugLog([new Vb6Value(7L), new Vb6Value(5L)]);
    }

    [Theory]
    [InlineData("o.Item2 = 5", true)]
    [InlineData("o.Item2(2) = 5", false)]
    public async Task IndexedPropertyLet_OmittedVariantIndexIsMissing(string statement, bool missing)
    {
        await RunClasses("Dim o As New CItem\n" + statement, ("CItem", """
            Public Property Let Item2(Optional i As Variant, ByVal v As Long)
                Debug.Print IsMissing(i)
                Debug.Print v
            End Property
            """));
        AssertDebugLog([missing, new Vb6Value(5L)]);
    }

    [Theory]
    [InlineData("Set o.Obj = Nothing", 7)]
    [InlineData("Set o.Obj(2) = Nothing", 2)]
    public async Task IndexedPropertySet_BindsOptionalIndex(string statement, long expectedIndex)
    {
        await RunClasses("Dim o As New CItem\n" + statement, ("CItem", """
            Public Property Set Obj(Optional ByVal i As Long = 7, ByVal v As Object)
                Debug.Print i
                Debug.Print v Is Nothing
            End Property
            """));
        AssertDebugLog([new Vb6Value(expectedIndex), true]);
    }

    [Fact]
    public async Task IndexedPropertyLet_OmittedRequiredIndexKeepsExistingError()
    {
        var run = () => RunClasses("Dim o As New CItem\no.R = 5", ("CItem", """
            Public Property Let R(ByVal i As Long, ByVal v As Long)
                Debug.Print i
                Debug.Print v
            End Property
            """));
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Argument not optional: 'v'");
        AssertDebugLog([]);
    }

    [Theory]
    [InlineData("Let", "ByVal i As Long, Optional ByVal j As Long = 7", "o.Item(1, 2) = 5", "Long")]
    [InlineData("Set", "ByVal i As Long, Optional ByVal j As Long = 7", "Set o.Item(1, 2) = Nothing", "Object")]
    [InlineData("Let", "ParamArray i() As Variant", "o.Item(2) = 5", "Long")]
    [InlineData("Set", "ParamArray i() As Variant", "Set o.Item(2) = Nothing", "Object")]
    public async Task IndexedPropertyStore_OtherOptionalOrParamArrayShapesStillRefuse(
        string accessor, string indices, string statement, string valueType)
    {
        var run = () => RunClasses("Dim o As New CItem\n" + statement, ("CItem", $$"""
            Public Property {{accessor}} Item({{indices}}, ByVal v As {{valueType}})
            End Property
            """));
        (await run.Should().ThrowAsync<NotImplementedException>())
            .WithMessage($"This indexed Property {accessor} assignment is not implemented (#177)");
    }

    // VB6 SP6 /make, late-bound rows in native code and p-code: https://github.com/hexide-io/HexIDE/issues/6633
    // (oracle PR #6645).
    [Theory]
    [InlineData("o.Item(2) = 5")]
    [InlineData("x.Item(2) = 5")]
    [InlineData("CallByName x, \"Item\", VbLet, 2, 5")]
    public async Task IndexedPropertyLet_WithMatchingGetBindsSuppliedIndex(string statement)
    {
        await RunItemAccess(statement, OptionalIndexedItemWithGetter);
        AssertDebugLog([new Vb6Value(2L), new Vb6Value(5L)]);
    }

    [Theory]
    [InlineData("o.Item = 5")]
    [InlineData("x.Item = 5")]
    [InlineData("CallByName x, \"Item\", VbLet, 5")]
    public async Task IndexedPropertyLet_WithMatchingGetBindsOmittedIndex(string statement)
    {
        await RunItemAccess(statement, OptionalIndexedItemWithGetter);
        AssertDebugLog([new Vb6Value(7L), new Vb6Value(5L)]);
    }

    [Theory]
    [InlineData("o.Item", 7)]
    [InlineData("x.Item", 7)]
    [InlineData("CallByName(x, \"Item\", VbGet)", 7)]
    [InlineData("o.Item(2)", 2)]
    [InlineData("x.Item(2)", 2)]
    public async Task IndexedPropertyGet_WithMatchingLetBindsItsOwnIndex(string expression, long expectedIndex)
    {
        await RunItemAccess($"Dim k As Long\nk = {expression}\nDebug.Print k", OptionalIndexedItemWithGetter);
        AssertDebugLog([new Vb6Value(expectedIndex)]);
    }

    [Theory]
    [InlineData("o.Item2 = 5", true)]
    [InlineData("x.Item2 = 5", true)]
    [InlineData("o.Item2(3) = 5", false)]
    public async Task IndexedPropertyLet_WithMatchingGetBindsVariantIndex(string statement, bool missing)
    {
        await RunItemAccess(statement, OptionalVariantIndexedItemWithGetter);
        AssertDebugLog([missing]);
    }

    [Fact]
    public async Task IndexedPropertyGet_WithMatchingLetSeesMissingVariantIndex()
    {
        await RunItemAccess("Dim k As Long\nk = x.Item2", OptionalVariantIndexedItemWithGetter);
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("Optional ByVal i As Long = 3", "Optional ByVal i As Long = 7", "o.Item = 5", 7)]
    [InlineData("Optional ByVal i As Long", "Optional ByVal i As Long = 7", "o.Item = 5", 7)]
    [InlineData("ByVal i As Long", "Optional ByVal i As Long = 7", "o.Item = 5", 7)]
    [InlineData("ByVal i As Long", "Optional ByVal i As Long = 7", "o.Item(2) = 5", 2)]
    [InlineData("Optional ByVal i As Long = 7", "ByVal i As Long", "o.Item(2) = 5", 2)]
    public async Task IndexedPropertyLet_BindsItsOwnIndexWhenGetDiffers(
        string getIndex, string letIndex, string statement, long expectedIndex)
    {
        await RunItemAccess(statement, ItemWithAccessors(getIndex, letIndex));
        AssertDebugLog([new Vb6Value(expectedIndex)]);
    }

    [Fact]
    public async Task IndexedPropertyGet_UsesItsOwnDefaultWhenLetDiffers()
    {
        await RunItemAccess("Dim k As Long\nk = o.Item\nDebug.Print k",
            ItemWithAccessors("Optional ByVal i As Long = 3", "Optional ByVal i As Long = 7"));
        AssertDebugLog([new Vb6Value(3L)]);
    }

    [Theory]
    [InlineData("Optional ByVal i As Long = 7", "ByVal i As Long", "o.Item = 5", "v")]
    [InlineData("ByVal i As Long", "Optional ByVal i As Long = 7", "Dim k As Long\nk = o.Item", "i")]
    public async Task IndexedPropertyAccess_OmittedRequiredIndexKeepsExistingError(
        string getIndex, string letIndex, string statement, string missingParameter)
    {
        var run = () => RunItemAccess(statement, ItemWithAccessors(getIndex, letIndex));
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should()
            .Contain($"Argument not optional: '{missingParameter}'");
        AssertDebugLog([]);
    }

    [Fact]
    public async Task IndexedPropertySet_WithMatchingGetKeepsExistingRefusals()
    {
        // #6633 leaves this unmeasured pair on HexIDE's existing paths.
        const string accessors = """
            Public Property Get Obj(Optional ByVal i As Long = 7) As Object
            End Property
            Public Property Set Obj(Optional ByVal i As Long = 7, ByVal v As Object)
                Debug.Print i
            End Property
            """;
        var withIndex = () => RunClasses("Dim o As New CItem\nSet o.Obj(2) = Nothing", ("CItem", accessors));
        (await withIndex.Should().ThrowAsync<NotImplementedException>())
            .WithMessage("This indexed Property Set assignment is not implemented (#177)");

        var withoutIndex = () => RunClasses("Dim o As New CItem\nSet o.Obj = Nothing", ("CItem", accessors));
        (await withoutIndex.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should()
            .Contain("Argument not optional: 'v'");
        AssertDebugLog([]);
    }

    private Task RunItemAccess(string statement, string accessors) => RunClasses($$"""
        Dim o As New CItem
        Dim x As Object
        Set x = o
        {{statement}}
        """, ("CItem", accessors));

    private static string ItemWithAccessors(string getIndex, string letIndex) => $$"""
        Public Property Get Item({{getIndex}}) As Long
            Item = i
        End Property
        Public Property Let Item({{letIndex}}, ByVal v As Long)
            Debug.Print i
        End Property
        """;

    [Theory]
    [InlineData("CItem")]
    [InlineData("Object")]
    public async Task IndexedPropertyLet_PassesIndexBeforeValue(string declaration)
    {
        var code = declaration == "CItem"
            ? "o.Item(1) = 42\nDebug.Print o.Item(1)\nDebug.Print TypeName(o.Item(1))"
            : "o.Item(3) = \"late\"\nDebug.Print o.Item(3)";
        await RunClasses($"Dim o As {declaration}\nSet o = New CItem\n{code}\n", ("CItem", IndexedItem));
        if (declaration == "CItem")
            AssertDebugLog([42, "Integer"]);
        else
            AssertDebugLog(["late"]);
    }

    [Fact]
    public async Task IndexedPropertySet_PreservesReference()
    {
        await RunClasses("""
            Dim o As New CItem
            Dim o2 As New CItem
            Set o.Item(2) = o2
            Debug.Print TypeName(o.Item(2))
            Debug.Print o.Item(2) Is o2
            """, ("CItem", IndexedItem));
        AssertDebugLog(["CItem", true]);
    }

    [Fact]
    public async Task IndexedPropertyLet_ThroughWithTarget()
    {
        await RunClasses("""
            Dim o As New CItem
            With o
                .Item(1) = 5
                Debug.Print .Item(1)
            End With
            """, ("CItem", IndexedItem));
        AssertDebugLog([5]);
    }

    [Fact]
    public async Task PropertyGetLet_RoundTrip()
    {
        await RunClasses(
            "Dim t As Thermostat\nSet t = New Thermostat\nt.Target = 21\nDebug.Print t.Target\n",
            ("Thermostat",
                "Private mTarget As Integer\n" +
                "Public Property Get Target() As Integer\nTarget = mTarget\nEnd Property\n" +
                "Public Property Let Target(ByVal v As Integer)\nmTarget = v\nEnd Property\n"));
        AssertDebugLog([21]);
    }

    [Fact]
    public async Task PropertyGet_ReadOnly_ComputesFromFields()
    {
        // A Get with no matching Let is read-only; it can compute from private fields.
        await RunClasses(
            "Dim r As Rect\nSet r = New Rect\nr.W = 4\nr.H = 5\nDebug.Print r.Area\n",
            ("Rect",
                "Private mW As Integer\nPrivate mH As Integer\n" +
                "Public Property Get Area() As Integer\nArea = mW * mH\nEnd Property\n" +
                "Public Property Let W(ByVal v As Integer)\nmW = v\nEnd Property\n" +
                "Public Property Let H(ByVal v As Integer)\nmH = v\nEnd Property\n"));
        AssertDebugLog([20]);
    }

    [Fact]
    public async Task PropertyLet_CoercesToParameterType()
    {
        // The assigned value coerces to the Let parameter's declared type (ByVal … As Integer): 3.9 -> 4
        // (truncation would give 3), reusing the pinned ByVal-param coercion.
        await RunClasses(
            "Dim c As Counter\nSet c = New Counter\nc.N = 3.9\nDebug.Print c.N\n",
            ("Counter",
                "Private mN As Integer\n" +
                "Public Property Get N() As Integer\nN = mN\nEnd Property\n" +
                "Public Property Let N(ByVal v As Integer)\nmN = v\nEnd Property\n"));
        AssertDebugLog([4]);
    }

    [Fact]
    public async Task PropertySet_StoresObjectReference()
    {
        // `Set obj.P = other` dispatches Property Set; a later Get returns the same reference.
        await RunClasses(
            "Dim a As Holder\nDim b As Node\nSet a = New Holder\nSet b = New Node\n" +
            "Set a.Item = b\nDebug.Print (a.Item Is b)\n",
            ("Holder",
                "Private mItem As Node\n" +
                "Public Property Get Item() As Node\nSet Item = mItem\nEnd Property\n" +
                "Public Property Set Item(o As Node)\nSet mItem = o\nEnd Property\n"),
            ("Node", "Public Val As Integer\n"));
        AssertDebugLog([true]);
    }

    [Fact]
    public async Task PropertyLet_ThroughWithTarget()
    {
        await RunClasses(
            "Dim t As Thermostat\nSet t = New Thermostat\nWith t\n.Target = 19\nDebug.Print .Target\nEnd With\n",
            ("Thermostat",
                "Private mTarget As Integer\n" +
                "Public Property Get Target() As Integer\nTarget = mTarget\nEnd Property\n" +
                "Public Property Let Target(ByVal v As Integer)\nmTarget = v\nEnd Property\n"));
        AssertDebugLog([19]);
    }

    [Fact]
    public async Task Property_TwoInstancesAreIndependent()
    {
        await RunClasses(
            "Dim a As Box\nDim b As Box\nSet a = New Box\nSet b = New Box\n" +
            "a.V = 1\nb.V = 2\nDebug.Print a.V\nDebug.Print b.V\n",
            ("Box",
                "Private mV As Integer\n" +
                "Public Property Get V() As Integer\nV = mV\nEnd Property\n" +
                "Public Property Let V(ByVal x As Integer)\nmV = x\nEnd Property\n"));
        AssertDebugLog([1, 2]);
    }
}
