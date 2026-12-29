using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The shapes of a Property Let and Set (#7580): an index left out or named, a ParamArray before the value, an interface's own default member, and
/// an accessor that is Private or Friend. Measured on VB6 SP6, native and p-code:
/// docs/vb6-fidelity-oracle/indexed-property-get-let-and-set-on-a-class.md and property-setters-with-a-left-out-index-or-a-paramarray.md.
/// </summary>
public class PropertySetterShapesTests : BaseVBTestFixture
{
    private const string InterfaceGet = """
        Public Property Get V() As Variant
        Attribute V.VB_UserMemId = 0
        End Property
        """;

    private const string InterfaceLet = """
        Public Property Let V(ByVal v As Variant)
        End Property
        """;

    private const string ImplementationGet = """
        Private Property Get IFoo_V() As Variant
            IFoo_V = "iget"
        End Property
        Public Property Get Own() As Variant
        Attribute Own.VB_UserMemId = 0
            Own = "own"
        End Property
        Public Property Let Own(ByVal v As Variant)
            Debug.Print "OwnLet" & TypeName(v) & v
        End Property
        """;

    private const string ImplementationLet = """
        Private Property Let IFoo_V(ByVal v As Variant)
            Debug.Print "ILet" & TypeName(v) & v
        End Property
        """;

    [Theory]
    [InlineData("f = 5", "ILetInteger5")]
    [InlineData("f = \"a\"", "ILetStringa")]
    [InlineData("v = f\nDebug.Print TypeName(v) & \" \" & v", "String iget")]
    [InlineData("f = f & \"!\"", "ILetStringiget!")]
    [InlineData("Let f = 5", "ILetInteger5")]
    [InlineData("c = 5", "OwnLetInteger5")]
    [InlineData("f = c", "ILetC1own")]
    public async Task InterfaceDefault(string statement, string expected)
    {
        await RunInterface(statement);
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("f = k1", true)]
    [InlineData("f = 5", false)]
    [InlineData("v = f", false)]
    public async Task InterfaceDefaultRequiresADefault(string statement, bool hasDefault)
    {
        await RunInterface($"On Error Resume Next\n{statement}\nDebug.Print CStr(Err.Number)", hasDefault);
        AssertDebugLog(["438"]);
    }

    [Fact]
    public async Task InterfaceDefaultGetWithoutLet()
    {
        var run = () => RunInterface("f = 5", writable: false);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Invalid use of property");
        AssertDebugLog([]);
    }

    private Task RunInterface(string statement, bool hasDefault = true, bool writable = true)
    {
        var declaration = hasDefault ? InterfaceGet : InterfaceGet.Replace("Attribute V.VB_UserMemId = 0", "");
        return RunClasses($$"""
            Dim f As IFoo, c As New C1, k1 As New NoDefault, o As Object, v As Variant
            Set f = c
            {{statement}}
            """, ("IFoo", declaration + (writable ? "\n" + InterfaceLet : "")),
            ("C1", "Implements IFoo\n" + ImplementationGet + (writable ? "\n" + ImplementationLet : "")),
            ("NoDefault", "Public x As Long"));
    }

    private const string Indexed = """
        Public Property Get O2(ByVal a, Optional ByVal b = 7) As Variant
        End Property
        Public Property Let O2(ByVal a, Optional ByVal b = 7, ByVal v)
            Debug.Print "let" & a & "," & b & "=" & v
        End Property
        Public Property Set O2(ByVal a, Optional ByVal b = 7, ByVal v As Object)
            Debug.Print "set" & a & "," & b & "=" & TypeName(v)
        End Property
        Public Property Let OV(Optional ByVal a, Optional ByVal b, ByVal v)
            Debug.Print "let" & IsMissing(a) & IsMissing(b) & v
        End Property
        Public Property Get S1(Optional ByVal a = 9) As Object
            Debug.Print "get" & a
        End Property
        Public Property Set S1(Optional ByVal a = 9, ByVal v As Object)
            Debug.Print "set" & a & "=" & TypeName(v)
        End Property
        """;

    public static TheoryData<string, string, string> OptionalIndexes => ForBothBindings(
        ("k.O2(1) = 5", "let1,7=5"),
        ("k.O2(1, 2) = 5", "let1,2=5"),
        ("Set k.O2(1) = c", "set1,7=C1"),
        ("Set k.O2(1, 2) = c", "set1,2=C1"),
        ("k.OV = 5", "letTrueTrue5"),
        ("k.OV(1) = 5", "letFalseTrue5"),
        ("k.OV(1, 2) = 5", "letFalseFalse5"),
        ("k.OV(, 2) = 5", "letTrueFalse5"),
        ("Set k.S1 = c", "set9=C1"),
        ("Set k.S1(3) = c", "set3=C1"),
        ("Set o = k.S1", "get9"),
        ("Set o = k.S1(3)", "get3"));

    [Theory]
    [MemberData(nameof(OptionalIndexes))]
    public async Task ClassOptionalIndex(string type, string statement, string expected)
    {
        await RunClass(type, statement, Indexed);
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("k.O2 = 5", "Argument not optional")]
    [InlineData("k.O2(1, 2, 3) = 5", "Wrong number of arguments or invalid property assignment")]
    public async Task ClassOptionalIndexEarlyError(string statement, string message)
    {
        var run = () => RunClass("C1", "On Error Resume Next\n" + statement, Indexed);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain(message);
        AssertDebugLog([]);
    }

    [Theory]
    [InlineData("k.O2 = 5", "449", "Argument not optional")]
    [InlineData("k.O2(1, 2, 3) = 5", "450", "Wrong number of arguments or invalid property assignment")]
    public async Task ClassOptionalIndexLateError(string statement, string code, string description)
    {
        await RunClass("Object", Trap(statement), Indexed);
        AssertDebugLog([code, description]);
    }

    private const string PrivateSetters = """
        Public Property Get PG() As Variant
        End Property
        Private Property Let PG(ByVal v As Variant)
            Debug.Print "private Let"
        End Property
        Public Property Get PS() As Object
        End Property
        Private Property Set PS(ByVal v As Object)
            Debug.Print "private Set"
        End Property
        """;

    [Theory]
    [InlineData("k.PG = 5")]
    [InlineData("Set k.PS = c")]
    public async Task ClassPrivateSetterEarlyError(string statement)
    {
        var run = () => RunClass("C1", "On Error Resume Next\n" + statement, PrivateSetters);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Method or data member not found");
        AssertDebugLog([]);
    }

    [Theory]
    [InlineData("k.PG = 5", "451", "Property let procedure not defined and property get procedure did not return an object")]
    [InlineData("k.PG = c", "451", "Property let procedure not defined and property get procedure did not return an object")]
    [InlineData("Set k.PS = c", "450", "Wrong number of arguments or invalid property assignment")]
    public async Task ClassPrivateSetterLateError(string statement, string code, string description)
    {
        await RunClass("Object", Trap(statement), PrivateSetters);
        AssertDebugLog([code, description]);
    }

    [Fact]
    public async Task ClassParamArrayGet()
    {
        await RunClass("C1", "v = k.P(1, 2)", """
            Public Property Get P(ParamArray a()) As Variant
                Debug.Print CStr(UBound(a))
            End Property
            """);
        AssertDebugLog(["1"]);
    }

    [Fact]
    public async Task ClassParamArrayLet()
    {
        await RunClass("C1", "k.P(1, 2) = 5", """
            Public Property Let P(ParamArray a(), ByVal v)
                Debug.Print CStr(UBound(a)) & ":" & a(0) & "," & a(1) & "=" & v
            End Property
            """);
        AssertDebugLog(["1:1,2=5"]);
    }

    [Fact]
    public async Task ClassParamArrayAfterTheValueIsAnInvalidDeclaration()
    {
        var run = () => RunClass("C1", "Debug.Print \"ran\"", """
            Public Property Let P(ByVal v, ParamArray a())
            End Property
            """);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Syntax error");
        AssertDebugLog([]);
    }

    private const string ModuleProperties = """
        Public Property Get IX(ByVal i) As Object
            Debug.Print "ixget" & i
            Set IX = New NoDefault
        End Property
        Public Property Set IX(ByVal i, ByVal v As Object)
            Debug.Print "ixset" & i & TypeName(v)
        End Property
        Public Property Get I2(ByVal i, Optional ByVal j = 4) As Object
        End Property
        Public Property Set I2(ByVal i, Optional ByVal j = 4, ByVal v As Object)
            Debug.Print "i2set" & i & "," & j & TypeName(v)
        End Property
        Public Property Get MG() As Variant
        End Property
        Private Property Let MG(ByVal v As Variant)
            Debug.Print "private Let"
        End Property
        Public Property Get MS() As Object
        End Property
        Private Property Set MS(ByVal v As Object)
            Debug.Print "private Set"
        End Property
        """;

    [Theory]
    [InlineData("Set IX(1) = c", "ixset1C1")]
    [InlineData("Set M2.IX(2) = c", "ixset2C1")]
    [InlineData("Set o = IX(3)", "ixget3")]
    [InlineData("Set I2(1) = c", "i2set1,4C1")]
    [InlineData("Set I2(1, 2) = c", "i2set1,2C1")]
    [InlineData("Set IX(1) = Nothing", "ixset1Nothing")]
    public async Task ModuleIndexedSet(string statement, string expected)
    {
        await RunModule(statement);
        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task ModuleIndexedLetThroughGetterWithoutDefault()
    {
        await RunModule(Trap("IX(1) = 5"));
        AssertDebugLog(["ixget1", "438", "Object doesn't support this property or method"]);
    }

    [Fact]
    public async Task ModuleIndexedSetRequiresAnIndex()
    {
        var run = () => RunModule("Set IX = c");
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Argument not optional");
        AssertDebugLog([]);
    }

    [Theory]
    [InlineData("MG = 5", "Variable not defined")]
    [InlineData("M2.MG = 5", "Method or data member not found")]
    [InlineData("Set MS = c", "Variable not defined")]
    public async Task ModulePrivateSetterIsHidden(string statement, string message)
    {
        var run = () => RunModule("Option Explicit\n" + statement, PrivateSetters.Replace("PG", "MG").Replace("PS", "MS"));
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain(message);
        AssertDebugLog([]);
    }

    // Without Option Explicit, the name is a variable of the code's own.
    [Theory]
    [InlineData("MG = 5\nDebug.Print CStr(MG)", "5")]
    [InlineData("Set MS = c\nDebug.Print TypeName(MS)", "C1")]
    public async Task ModulePrivateSetterLeavesTheNameToAVariable(string statement, string expected)
    {
        await RunModule(statement, PrivateSetters.Replace("PG", "MG").Replace("PS", "MS"));
        AssertDebugLog([expected]);
    }

    private Task RunModule(string statement, string module = ModuleProperties)
    {
        var option = statement.StartsWith("Option Explicit\n") ? "Option Explicit\n" : "";
        return RunModulesAndClasses(option + "Dim c As New C1, o As Object\n" + statement[option.Length..], [("M2", module)], [("C1", ""), ("NoDefault", "")]);
    }

    private const string NamedIndexes = """
        Public Property Get Two(ByVal a, Optional ByVal b = 7) As Variant
            Debug.Print "get" & a & "," & b
        End Property
        Public Property Let Two(ByVal a, Optional ByVal b = 7, ByVal v)
            Debug.Print "let" & a & "," & b & "=" & v
        End Property
        Public Property Set Two(ByVal a, Optional ByVal b = 7, ByVal v As Object)
            Debug.Print "set" & a & "," & b & "=" & TypeName(v)
        End Property
        """;

    public static TheoryData<string, string, string> NamedIndexCases => ForBothBindings(
        ("k.Two(a:=1, b:=2) = 5", "let1,2=5"),
        ("k.Two(b:=2, a:=1) = 5", "let1,2=5"),
        ("k.Two(a:=1) = 5", "let1,7=5"),
        ("Set k.Two(b:=2, a:=1) = c", "set1,2=C1"),
        ("v = k.Two(b:=2, a:=1)", "get1,2"));

    [Theory]
    [MemberData(nameof(NamedIndexCases))]
    public async Task ClassNamedIndex(string type, string statement, string expected)
    {
        await RunClass(type, statement, NamedIndexes);
        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task ClassNamedIndexEarlyError()
    {
        var run = () => RunClass("C1", "On Error Resume Next\nk.Two(zz:=1) = 5", NamedIndexes);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Named argument not found");
        AssertDebugLog([]);
    }

    [Fact]
    public async Task ClassNamedIndexLateError()
    {
        await RunClass("Object", Trap("k.Two(zz:=1) = 5"), NamedIndexes);
        AssertDebugLog(["448", "Named argument not found"]);
    }

    [Theory]
    [InlineData("C1")]
    [InlineData("Object")]
    public async Task ClassParamArraySet(string type)
    {
        await RunClass(type, "Set k.PA(1, 2) = c", """
            Public Property Set PA(ParamArray a(), ByVal v As Object)
                Debug.Print CStr(UBound(a)) & ":" & a(0) & "," & a(1) & "=" & TypeName(v)
            End Property
            """);
        AssertDebugLog(["1:1,2=C1"]);
    }

    private const string FriendAccessors = """
        Friend Property Get Fr() As Variant
            Debug.Print "get"
        End Property
        Friend Property Let Fr(ByVal v As Variant)
            Debug.Print "let" & v
        End Property
        Friend Property Set FrS(ByVal v As Object)
            Debug.Print "set" & TypeName(v)
        End Property
        """;

    [Theory]
    [InlineData("k.Fr = 5", "let5")]
    [InlineData("Set k.FrS = c", "setC1")]
    [InlineData("v = k.Fr", "get")]
    public async Task FriendEarlyAccess(string statement, string expected)
    {
        await RunClass("C1", statement, FriendAccessors);
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("k.Fr = 5")]
    [InlineData("Set k.FrS = c")]
    [InlineData("v = k.Fr")]
    public async Task FriendLateAccess(string statement)
    {
        await RunClass("Object", Trap(statement), FriendAccessors);
        AssertDebugLog(["438", "Object doesn't support this property or method"]);
    }

    // Where the reference lives: a record's field, an array's element and a module's variable hand the setter the object, a class's field its own
    // default member's value, "own".
    [Theory]
    [InlineData("h.f", "C1")]
    [InlineData("a(0)", "C1")]
    [InlineData("d(1)", "C1")]
    [InlineData("gf", "C1")]
    [InlineData("M2.gf", "C1")]
    [InlineData("k.F", "String")]
    public async Task InterfaceDefaultByWhereTheReferenceLives(string place, string given)
    {
        await RunModulesAndClasses($$"""
            Private Type Holder
                f As IFoo
            End Type
            Dim h As Holder, a(0) As IFoo, d() As IFoo, k As New Keeper, c As New C1
            ReDim d(1)
            Set {{place}} = c
            {{place}} = c
            {{place}} = 5
            Debug.Print TypeName({{place}})
            Debug.Print "" & {{place}}
            """, [("M2", "Public gf As IFoo")],
            [("IFoo", InterfaceGet + "\n" + InterfaceLet), ("C1", "Implements IFoo\n" + ImplementationGet + "\n" + ImplementationLet), ("Keeper", "Public F As IFoo")]);
        AssertDebugLog([$"ILet{given}own", "ILetInteger5", "C1", "iget"]);
    }

    // The class has a default member, the interface none: 438, and the reference stays.
    [Theory]
    [InlineData("f = 5")]
    [InlineData("a(0) = 5")]
    [InlineData("v = f")]
    [InlineData("v = f & \"!\"")]
    [InlineData("v = a(0)")]
    public async Task InterfaceWithoutADefaultHasNoValue(string statement)
    {
        await RunClasses($$"""
            Dim f As IBar, a(0) As IBar, c As New C1, v As Variant
            Set f = c: Set a(0) = c
            On Error Resume Next
            {{statement}}
            Debug.Print CStr(Err.Number) & " " & TypeName(f) & " " & TypeName(a(0))
            """, ("IBar", "Public Sub Go()\nEnd Sub"), ("C1", "Implements IBar\nPrivate Sub IBar_Go()\nEnd Sub\nPublic Property Get Own()\nAttribute Own.VB_UserMemId = 0\nOwn = \"own\"\nEnd Property"));
        AssertDebugLog(["438 C1 C1"]);
    }

    // The interface has only a Get. The class's extra Let isn't the interface's.
    [Fact]
    public async Task InterfacePropertyWithoutALetIgnoresTheClasssOwn()
    {
        await RunClasses("""
            Dim c As New C1, x As IRd
            Set x = c
            On Error Resume Next
            x.V = 7
            Debug.Print CStr(Err.Number)
            """, ("IRd", "Public Property Get V() As Variant\nEnd Property"), ("C1", """
            Implements IRd
            Private Property Get IRd_V() As Variant
                IRd_V = 1
            End Property
            Private Property Let IRd_V(ByVal v As Variant)
                Debug.Print "extra Let"
            End Property
            """));
        AssertDebugLog(["424"]);
    }

    // The interface's member is a public variable, so the class has a Let and a Set for it. The class's own default has no Let.
    [Theory]
    [InlineData("f = 5", "Let Integer")]
    [InlineData("f = c", "Let C1")]
    [InlineData("f = plain", "Let NoDefault")]
    [InlineData("f = (c)", "Let String")]
    [InlineData("a(0) = c", "Let C1")]
    [InlineData("h.f = c", "Let C1")]
    [InlineData("k.F = c", "Let String")]
    [InlineData("f.V = 5", "Let Integer")]
    [InlineData("Set f.V = c", "Set C1")]
    [InlineData("Debug.Print f.V", "iget")]
    [InlineData("Debug.Print f & \"!\"", "iget!")]
    [InlineData("i = c: Debug.Print TypeName(i.V)", "String")]
    [InlineData("i = plain: Debug.Print TypeName(i.V)", "Empty")]
    [InlineData("Made() = 5", "Let Integer")]
    [InlineData("Made() = c", "Let C1")]
    [InlineData("Made = plain", "Let NoDefault")]
    [InlineData("k.Got = 5", "Let Integer")]
    [InlineData("k.Got = c", "Let C1")]
    [InlineData("k.Made() = c", "Let C1")]
    [InlineData("Set o = k: o.Got = c", "Let C1")]
    [InlineData("Debug.Print Made() & \"!\"", "iget!")]
    public async Task InterfaceWhoseDefaultIsAPublicVariable(string statement, string expected)
    {
        await RunClasses($$"""
            Private Type Holder
                f As IFoo
            End Type
            Public Function Made() As IFoo
            Set Made = f
            End Function
            Dim h As Holder, a(0) As IFoo, k As New Keeper, c As New C1, plain As New NoDefault, f As IFoo, i As New IFoo, o As Object
            Set f = c: Set a(0) = c: Set h.f = c: Set k.F = c
            On Error Resume Next
            {{statement}}
            """, ("IFoo", "Public V As Variant\nAttribute V.VB_VarUserMemId = 0"), ("Keeper", "Public F As IFoo\nPublic Property Get Got() As IFoo\nSet Got = F\nEnd Property\nPublic Function Made() As IFoo\nSet Made = F\nEnd Function"), ("NoDefault", "Public x As Long"), ("C1", """
            Implements IFoo
            Private Property Get IFoo_V() As Variant
                IFoo_V = "iget"
            End Property
            Private Property Let IFoo_V(q As Variant)
                Debug.Print "Let " & TypeName(q)
            End Property
            Private Property Set IFoo_V(q As Variant)
                Debug.Print "Set " & TypeName(q)
            End Property
            Public Property Get Own() As Variant
            Attribute Own.VB_UserMemId = 0
                Own = "own"
            End Property
            """));
        AssertDebugLog([expected]);
    }

    // The interface's default has only a Get, and the class has a Let of that name besides.
    [Fact]
    public async Task InterfaceDefaultWithoutALetIgnoresTheClasssOwn()
    {
        var run = () => RunClasses("Dim f As IFoo, c As New C1\nSet f = c\nOn Error Resume Next\nf = 5", ("IFoo", InterfaceGet), ("C1", "Implements IFoo\n" + ImplementationGet + "\n" + ImplementationLet));
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Invalid use of property");
        AssertDebugLog([]);
    }

    // With an index too, the interface's default member counts, and not the class's own.
    [Theory]
    [InlineData("bare", "x(1) = 5", "", "438")]
    [InlineData("bare", "Debug.Print x(1)", "", "438")]
    [InlineData("bare", "x(1) = h", "", "438")]
    [InlineData("bare", "Set x(1) = h", "", "438")]
    [InlineData("function", "x(1) = 5", "fn 1", "424")]
    [InlineData("function", "Debug.Print x(1)", "fn 1|made", "0")]
    [InlineData("function", "x(1) = h", "fn 1", "424")]
    [InlineData("function", "Set x(1) = h", "fn 1", "424")]
    [InlineData("property", "x(1) = 5", "let 1Integer", "0")]
    [InlineData("property", "Debug.Print x(1)", "get 1|item", "0")]
    [InlineData("property", "x(1) = h", "let 1HasValue", "0")]
    [InlineData("property", "Set x(1) = h", "get 1", "424")]
    public async Task InterfaceDefaultWithAnIndex(string kind, string statement, string ran, string error)
    {
        var (declared, implemented) = kind switch
        {
            "bare" => ("Public Sub Go()\nEnd Sub", "Private Sub IX_Go()\nEnd Sub"),
            "function" => ("Public Function Fn(ByVal i As Long) As Variant\nAttribute Fn.VB_UserMemId = 0\nEnd Function",
                "Private Function IX_Fn(ByVal i As Long) As Variant\nDebug.Print \"fn \" & i\nIX_Fn = \"made\"\nEnd Function"),
            _ => ("Public Property Get Item(ByVal i As Long) As Variant\nAttribute Item.VB_UserMemId = 0\nEnd Property\nPublic Property Let Item(ByVal i As Long, ByVal q As Variant)\nEnd Property",
                "Private Property Get IX_Item(ByVal i As Long) As Variant\nDebug.Print \"get \" & i\nIX_Item = \"item\"\nEnd Property\n"
                + "Private Property Let IX_Item(ByVal i As Long, ByVal q As Variant)\nDebug.Print \"let \" & i & TypeName(q)\nEnd Property"),
        };
        await RunClasses($"Dim x As IX, h As New HasValue\nSet x = New C1\nOn Error Resume Next\n{statement}\nDebug.Print CStr(Err.Number)",
            ("IX", declared), ("C1", "Implements IX\n" + implemented + "\n" + OwnIndexed), ("HasValue", HasValue));
        AssertDebugLog([.. ran.Split('|', StringSplitOptions.RemoveEmptyEntries), error]);
    }

    private const string OwnIndexed = """
        Public Property Get Own(Optional ByVal i As Long = 3) As Variant
        Attribute Own.VB_UserMemId = 0
            Debug.Print "own get"
            Own = "own"
        End Property
        Public Property Let Own(Optional ByVal i As Long = 3, ByVal q As Variant)
            Debug.Print "own let"
        End Property
        """;

    private const string HasValue = "Public Property Get Value() As Long\nAttribute Value.VB_UserMemId = 0\nDebug.Print \"read\"\nValue = 7\nEnd Property";

    // An interface without a default member, held by a class that has one. Asking about it needs no value.
    [Theory]
    [InlineData("r = (x)", "438", "none")]
    [InlineData("TakeV (x)", "438", "none")]
    [InlineData("TakeS (x)", "438", "none")]
    [InlineData("TakeS x", "438", "none")]
    [InlineData("w.F = 5", "438", "none")]
    [InlineData("r = w.F", "438", "none")]
    [InlineData("r = x & \"\"", "438", "none")]
    [InlineData("r = (x = 5)", "438", "none")]
    [InlineData("r = -x", "438", "none")]
    [InlineData("r = IsEmpty(x)", "0", "False")]
    [InlineData("r = IsNull(x)", "0", "False")]
    [InlineData("r = IsNumeric(x)", "0", "False")]
    [InlineData("r = IsDate(x)", "0", "False")]
    [InlineData("r = IsArray(x)", "0", "False")]
    [InlineData("r = IsError(x)", "0", "False")]
    [InlineData("r = IsObject(x)", "0", "True")]
    [InlineData("r = VarType(x)", "0", "9")]
    [InlineData("r = VarType(f)", "0", "2")]
    [InlineData("r = IsNumeric(f)", "0", "True")]
    [InlineData("r = (f)", "0", "12")]
    public async Task InterfaceWithoutADefaultWhereAValueIsWanted(string statement, string error, string shown)
    {
        await RunClasses($"""
            Private Type Rec
                F As IX
            End Type
            Private Sub TakeV(ByVal v As Variant)
            Debug.Print "taken"
            End Sub
            Private Sub TakeS(ByVal v As String)
            Debug.Print "taken"
            End Sub
            Dim x As IX, f As IFoo, w As Rec, c As New C1, r As Variant
            Set x = c: Set f = c: Set w.F = c
            r = "none"
            On Error Resume Next
            {statement}
            Debug.Print CStr(Err.Number)
            Debug.Print CStr(r)
            """, ("IX", "Public Sub Go()\nEnd Sub"), ("IFoo", "Public Property Get V() As Variant\nAttribute V.VB_UserMemId = 0\nEnd Property"),
            ("C1", "Implements IX\nImplements IFoo\nPrivate Sub IX_Go()\nEnd Sub\nPrivate Property Get IFoo_V() As Variant\nIFoo_V = 12\nEnd Property\n" + OwnIndexed));
        AssertDebugLog([error, shown]);
    }

    // A Collection's item is read-only wherever the Collection is kept, and the value isn't read.
    [Theory]
    [InlineData("c(1)", "424", "424")]
    [InlineData("ca(0)(1)", "424", "424")]
    [InlineData("o(1)", "451", "438")]
    [InlineData("oa(0)(1)", "451", "438")]
    [InlineData("v(1)", "438", "438")]
    [InlineData("va(0)(1)", "438", "438")]
    [InlineData("va(0)(9)", "438", "438")]
    [InlineData("Made()(1)", "438", "438")]
    public async Task ACollectionsItem(string item, string let, string set)
    {
        await RunClasses($"""
            Private Function Made() As Variant
            Set Made = c
            End Function
            Dim c As New Collection, ca(1) As Collection, o As Object, oa(1) As Object, v As Variant, va(1) As Variant, h As New HasValue, n As New NoDefault
            c.Add 1
            Set ca(0) = c: Set o = c: Set oa(0) = c: Set v = c: Set va(0) = c
            On Error Resume Next
            {item} = 5: Debug.Print CStr(Err.Number): Err.Clear
            {item} = n: Debug.Print CStr(Err.Number): Err.Clear
            {item} = h: Debug.Print CStr(Err.Number): Err.Clear
            Set {item} = h: Debug.Print CStr(Err.Number): Err.Clear
            Debug.Print CStr(c(1))
            """, ("HasValue", HasValue), ("NoDefault", "Public x As Long"));
        AssertDebugLog([let, let, let, set, "1"]);
    }

    [Fact]
    public async Task ACollectionsItemThroughAParamArray()
    {
        await RunClasses("Private Sub Fill(ParamArray a())\nOn Error Resume Next\na(0)(1) = 5\nDebug.Print CStr(Err.Number)\nEnd Sub\nDim c As New Collection\nc.Add 1\nFill c\nDebug.Print CStr(c(1))");
        AssertDebugLog(["438", "1"]);
    }

    // Late-bound, the object itself goes to a default Let, whatever indexes that has.
    [Theory]
    [InlineData("Optional ByVal i As Long = 4, ", "o = h", "Let HasValue 4", "0")]
    [InlineData("Optional ByVal i As Long = 4, ", "o = n", "Let NoDefault 4", "0")]
    [InlineData("Optional ByVal i As Long = 4, ", "d = h", "Let HasValue 4", "0")]
    [InlineData("ByVal i As Long, ", "o = h", "", "449")]
    [InlineData("ByVal i As Long, ", "o = n", "", "449")]
    public async Task ADefaultLetWithAnIndexTakesTheObject(string index, string statement, string ran, string error)
    {
        await RunClasses($"Dim o As Object, d As New D1, h As New HasValue, n As New NoDefault\nSet o = d\nOn Error Resume Next\n{statement}\nDebug.Print CStr(Err.Number)",
            ("HasValue", HasValue), ("NoDefault", "Public x As Long"), ("D1", $"""
            Public Property Get V({index[..^2]}) As Variant
            Attribute V.VB_UserMemId = 0
            End Property
            Public Property Let V({index}ByVal q As Variant)
                Debug.Print "Let " & TypeName(q) & " " & i
            End Property
            """));
        AssertDebugLog([.. ran.Split('|', StringSplitOptions.RemoveEmptyEntries), error]);
    }

    // No argument may be named where there's a ParamArray.
    [Theory]
    [InlineData("k.PF(k:=\"p\") = 5")]
    [InlineData("v = k.PG(k:=\"p\")")]
    [InlineData("k.PS k:=\"p\"")]
    public async Task ANameBesideAParamArray(string statement)
    {
        const string members = """
            Public Property Let PF(ByVal k As String, ParamArray a(), ByVal v As Variant)
                Debug.Print "ran"
            End Property
            Public Property Get PG(ByVal k As String, ParamArray a()) As Variant
                Debug.Print "ran"
            End Property
            Public Sub PS(ByVal k As String, ParamArray a())
                Debug.Print "ran"
            End Sub
            """;
        await RunClass("Object", Trap(statement), members);
        AssertDebugLog(["446", "Object doesn't support named arguments"]);
        var run = () => RunClass("C1", statement, members);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Argument in ParamArray may not be named");
        AssertDebugLog(["446", "Object doesn't support named arguments"]);
    }

    // With an index and no module's name, a Private Let or Set of another module isn't there, and the Get doesn't run instead.
    [Theory]
    [InlineData("MI(1) = 5")]
    [InlineData("Set MI(1) = c")]
    public async Task ModulePrivateSetterWithAnIndex(string statement)
    {
        var run = () => RunModule(statement, """
            Public Property Get MI(ByVal i As Long) As Object
                Debug.Print "ran"
            End Property
            Private Property Let MI(ByVal i As Long, ByVal v As Variant)
            End Property
            Private Property Set MI(ByVal i As Long, ByVal v As Object)
            End Property
            """);
        (await run.Should().ThrowAsync<VBSubOrFunctionNotDefinedException>()).Which.Message.Should().Contain("Sub or Function not defined");
        AssertDebugLog([]);
    }

    private const string Side = """

        Public Function Side() As Long
            Debug.Print "Side"
            Side = 1
        End Function
        """;

    // A required index left out by name: early-bound nothing runs, and late-bound the arguments do.
    [Fact]
    public async Task ARequiredIndexLeftOutByName()
    {
        await RunClass("Object", Trap("k.Two(b:=c.Side()) = 5"), NamedIndexes + Side);
        AssertDebugLog(["Side", "450", "Wrong number of arguments or invalid property assignment"]);
        debug.Clear();
        var run = () => RunClass("C1", "On Error Resume Next\nk.Two(b:=c.Side()) = 5", NamedIndexes + Side);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Argument not optional");
        AssertDebugLog([]);
    }

    private const string Many = """
        Public Property Let PL(ParamArray a(), ByVal v)
            Dim i As Long, s As String
            For i = LBound(a) To UBound(a)
                If IsMissing(a(i)) Then s = s & "-" Else s = s & a(i)
            Next
            Debug.Print "let" & UBound(a) & s & "=" & v
            If UBound(a) >= 0 Then a(0) = "changed"
            If UBound(a) >= 1 Then If Not IsMissing(a(1)) Then a(1) = "changed too"
        End Property
        Public Property Let PF(ByVal k As String, ParamArray a(), ByVal v)
            Debug.Print "let" & k & UBound(a) & "=" & v
        End Property
        Public Property Let J(Optional ByVal k As Long = 7, Optional ByVal m As String = "m", ByVal v As Variant)
            Debug.Print "let" & k & m & "=" & TypeName(v)
        End Property
        """;

    // The same in a class, late-bound, in a module by its name and bare, in a With and through CallByName.
    public static TheoryData<string, string, string> ManyRows => [.. new[] { "k.", "o.", "M2.", "", "." }.SelectMany(lead => new[]
    {
        ("PL(1, 2) = 5", "let112=5"), ("PL = 5", "let-1=5"), ("PL() = 5", "let-1=5"), ("PL(1, , 3) = 5", "let21-3=5"), ("PF(\"p\") = 5", "letp-1=5"), ("PF(\"p\", 1, 2) = 5", "letp1=5"),
        ("J = 5", "let7m=Integer"), ("J(2) = 5", "let2m=Integer"), ("J(, \"n\") = 5", "let7n=Integer"), ("J = c", "let7m=NoDefault"), ("J(m:=\"n\") = 5", "let7n=Integer"),
    }.Select(row => new TheoryDataRow<string, string, string>(lead, row.Item1, row.Item2)))];

    [Theory]
    [MemberData(nameof(ManyRows))]
    public async Task EveryWayToReachASetterFillsWhatIsLeftOut(string lead, string statement, string expected)
    {
        await RunMany(lead == "." ? $"With k\n.{statement}\nEnd With" : lead + statement);
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("CallByName k, \"PL\", VbLet, 1, 2, 5", "let112=5")]
    [InlineData("CallByName k, \"PL\", VbLet, 5", "let-1=5")]
    [InlineData("CallByName k, \"J\", VbLet, 5", "let7m=Integer")]
    public async Task CallByNameFillsWhatIsLeftOut(string statement, string expected)
    {
        await RunMany(statement);
        AssertDebugLog([expected]);
    }

    // A ParamArray before the value shares the caller's variables, as one at the end does.
    [Fact]
    public async Task AParamArrayBeforeTheValueSharesTheCallersVariable()
    {
        await RunMany("Dim r As Variant, s As Variant\nr = 1\ns = 2\nk.PL(r, s) = 5\nDebug.Print r\nDebug.Print s\nr = 1\nk.PL((r)) = 5\nDebug.Print CStr(r)");
        AssertDebugLog(["let112=5", "changed", "changed too", "let01=5", "1"]);
    }

    private Task RunMany(string statement) => RunModulesAndClasses("Dim k As New K1, o As Object, c As New NoDefault\nSet o = k\n" + statement,
        [("M2", Many)], [("K1", Many), ("NoDefault", "")]);

    // Inside the class, only the bare name reaches a Private accessor.
    [Fact]
    public async Task APrivateSetterInItsOwnClass()
    {
        await RunClass("C1", "k.Inside", PrivateSetters + "\nPublic Sub Inside()\nPG = 5\nSet PS = Me\nEnd Sub");
        AssertDebugLog(["private Let", "private Set"]);
        debug.Clear();
        var run = () => RunClass("C1", "k.Inside", PrivateSetters + "\nPublic Sub Inside()\nOn Error Resume Next\nMe.PG = 5\nEnd Sub");
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Method or data member not found");
        AssertDebugLog([]);
    }

    private Task RunClass(string type, string statement, string properties) => RunClasses($$"""
        Dim c As New C1, k As {{type}}, v As Variant, o As Object
        Set k = c
        {{statement}}
        """, ("C1", properties));

    private static TheoryData<string, string, string> ForBothBindings(params (string Statement, string Expected)[] cases)
    {
        var rows = new TheoryData<string, string, string>();
        foreach (var (statement, expected) in cases)
        {
            rows.Add("C1", statement, expected);
            rows.Add("Object", statement, expected);
        }
        return rows;
    }

    private static string Trap(string statement) => $"On Error Resume Next\n{statement}\nDebug.Print CStr(Err.Number)\nDebug.Print Err.Description";
}
