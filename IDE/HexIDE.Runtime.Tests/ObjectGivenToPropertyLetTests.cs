namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>x.P = h</c> without <c>Set</c>, where <c>h</c> holds an object (#8946): what the Property Let gets, and the error where it gets
/// nothing. Every row is VB6's own answer, measured on SP6, native and p-code alike, on 2026-12-25. The forms' and controls' part is
/// in the Integration tests.
/// </summary>
public class ObjectGivenToPropertyLetTests : BaseVBTestFixture
{
    private const string Held = "Public Property Get Value() As Long\nAttribute Value.VB_UserMemId = 0\nValue = 5\nEnd Property\n";
    private const string Plain = "Public N As Long\n";
    private const string Loud =
        "Public Property Get Value() As Long\nAttribute Value.VB_UserMemId = 0\nDebug.Print \"default\"\nValue = 5\nEnd Property\n";

    private static string Let(string name, string type, string index = "", bool isDefault = false) =>
        $"Public Property Let {name}({index}ByVal q As {type})\n{(isDefault ? $"Attribute {name}.VB_UserMemId = 0\n" : "")}"
        + $"Debug.Print \"{name} \" & TypeName(q)\nEnd Property\n";

    private static readonly string Rec = "Public V As Variant\n"
        + Let("PVar", "Variant") + Let("PObj", "Object") + Let("PHel", "Held") + Let("PLng", "Long") + Let("Col", "Collection")
        + Let("Boo", "Boolean") + Let("Kind", "Kinds") + "Public Property Let ByR(q As Variant)\nDebug.Print \"ByR \" & TypeName(q)\nEnd Property\n"
        + Let("IVar", "Variant", "ByVal i As Long, ") + Let("IObj", "Object", "ByVal i As Long, ")
        + Let("IHel", "Held", "ByVal i As Long, ") + Let("ILng", "Long", "ByVal i As Long, ")
        + "Public Property Set OnlySet(ByVal q As Object)\nEnd Property\n"
        + "Public Sub Own(h As Held)\nMe.PVar = h: PVar = h: Me.PHel = h: PHel = h: Me.PLng = h: PLng = h\nEnd Sub\n";

    private static readonly string Hold = "Public ODVar As DVar\nPublic ODObj As DObj\nPublic OObj As Object\nPublic OVar As Variant\n"
        + "Private mG As DVar\nPublic Property Get G() As DVar\nIf mG Is Nothing Then Set mG = New DVar\nSet G = mG\nEnd Property\n"
        + "Public Function F() As DVar\nSet F = New DVar\nEnd Function\n";

    private static string Get(string name, string type, string of) =>
        $"Public Property Get {name}() As {type}\nDebug.Print \"getter\"\nSet {name} = New {of}\nEnd Property\n";

    private static readonly string Gets = Get("GOVar", "Object", "DVar") + Get("GOLng", "Object", "DLng") + Get("GVVar", "Variant", "DVar")
        + Get("GVLng", "Variant", "DLng") + Get("GCVar", "DVar", "DVar") + Get("GCLng", "DLng", "DLng") + Get("GOPla", "Object", "Plain")
        + Get("Items", "BVar", "BVar") + Get("ItemsO", "Object", "BVar");

    private static readonly (string, string)[] Classes =
    [
        ("BVar", Let("Item", "Variant", "ByVal k As Variant, ", isDefault: true)), ("BLng", Let("Item", "Long", "ByVal k As Variant, ", isDefault: true)),
        ("Gets", Gets),
        ("Held", Held), ("Plain", Plain), ("Loud", Loud), ("Rec", Rec), ("Hold", Hold),
        ("DVar", Let("Value", "Variant", isDefault: true)), ("DObj", Let("Value", "Object", isDefault: true)),
        ("DHel", Let("Value", "Held", isDefault: true)),
        ("DLng", "Public Property Get Value() As Long\nAttribute Value.VB_UserMemId = 0\nEnd Property\n" + Let("Value", "Long", isDefault: true)),
        ("IFoo", "Public Property Let PVar(ByVal q As Variant)\nEnd Property\nPublic Property Let PLng(ByVal q As Long)\nEnd Property\n"),
        ("Impl", "Implements IFoo\nPrivate Property Let IFoo_PVar(ByVal q As Variant)\nDebug.Print \"IFoo_PVar \" & TypeName(q)\nEnd Property\n"
            + "Private Property Let IFoo_PLng(ByVal q As Long)\nDebug.Print \"IFoo_PLng \" & TypeName(q)\nEnd Property\n"),
    ];

    private const string Module = """

        Enum Kinds
            kOne = 1
        End Enum
        Public X1 As DVar
        Public MA(1) As DVar
        Public MO(1) As Object
        Function Ix() As Long
            Debug.Print "index"
            Ix = 1
        End Function
        Function R() As Rec
            Debug.Print "receiver"
            Set R = New Rec
        End Function
        Function RO() As Object
            Debug.Print "receiver"
            Set RO = New Rec
        End Function
        Function V() As Loud
            Debug.Print "value"
            Set V = New Loud
        End Function
        """;

    // `x` is As Rec and `o` As Object, holding the same. `h` holds a Held, whose default member is 5; `p` and `op` a Plain, which has
    // none; `n` and `vn` are Nothing.
    private const string Setup = """
        Dim h As Held, p As Plain, op As Object, n As Held, vn As Variant, x As Rec, o As Object, none As Rec, onone As Object
        Dim w As Hold, wo As Object, i As IFoo, c As New Collection, a(1) As DVar, l(1) As DLng, objects(1) As Held
        Dim eVar As DVar, eObj As DObj, eHel As DHel, eLng As DLng, dNone As DVar, d As Object, dl As Object
        Dim vh As Variant, oh As Object, b As BVar, bo As Object, bv As Variant, bl As BLng, g As New Gets, go As Object, ao(3) As Object, av(1) As Variant
        Set h = New Held: Set p = New Plain: Set op = p: Set vn = Nothing: Set x = New Rec: Set o = x
        Set w = New Hold: Set wo = w: Set i = New Impl: c.Add h: Set a(1) = New DVar: Set l(1) = New DLng: Set objects(0) = h
        Set eVar = New DVar: Set eObj = New DObj: Set eHel = New DHel: Set eLng = New DLng: Set d = eVar: Set dl = eLng
        Set vh = h: Set oh = h: Set b = New BVar: Set bo = b: Set bv = b: Set bl = New BLng: Set go = g: Set ao(1) = New DVar: Set ao(2) = p: Set av(1) = eVar
        Set MA(1) = New DVar: Set MO(1) = New DVar
        Set w.ODVar = New DVar: Set w.ODObj = New DObj: Set w.OObj = New DVar: Set w.OVar = New DVar: Set X1 = New DVar

        """;

    [Theory]
    // The parameter's type decides, early-bound and through an object variable.
    [InlineData("x.PVar = h", "PVar Held; 0")]
    [InlineData("x.PObj = h", "PObj Held; 0")]
    [InlineData("x.PHel = h", "PHel Held; 0")]
    [InlineData("x.PLng = h", "PLng Long; 0")]
    [InlineData("o.PVar = h", "PVar Held; 0")]
    [InlineData("o.PObj = h", "PObj Held; 0")]
    [InlineData("o.PHel = h", "PHel Held; 0")]
    [InlineData("o.PLng = h", "PLng Long; 0")]
    [InlineData("Let x.PVar = h", "PVar Held; 0")]
    [InlineData("x.ByR = h", "ByR Held; 0")]
    [InlineData("x.Boo = h", "Boo Boolean; 0")]
    [InlineData("o.Boo = h", "Boo Boolean; 0")]
    [InlineData("x.Kind = h", "Kind Long; 0")]
    [InlineData("o.Kind = h", "Kind Long; 0")]
    [InlineData("x.PVar = objects(0)", "PVar Held; 0")]
    [InlineData("x.PVar = c(1)", "PVar Held; 0")]
    // An object without a default member.
    [InlineData("x.PVar = p", "PVar Plain; 0")]
    [InlineData("x.PObj = p", "PObj Plain; 0")]
    [InlineData("x.PLng = p", "438")]
    [InlineData("x.PLng = op", "438")]
    [InlineData("x.PHel = op", "13")]
    [InlineData("o.PVar = p", "PVar Plain; 0")]
    [InlineData("o.PHel = p", "13")]
    [InlineData("o.PLng = p", "13")]
    // A Collection.
    [InlineData("x.PVar = c", "PVar Collection; 0")]
    [InlineData("o.PVar = c", "PVar Collection; 0")]
    [InlineData("x.Col = c", "Col Collection; 0")]
    [InlineData("o.Col = c", "Col Collection; 0")]
    [InlineData("o.Col = h", "13")]
    // In parentheses only what a Variant holds is handed over.
    [InlineData("x.PVar = (oh)", "PVar Long; 0")]
    [InlineData("x.PVar = (op)", "438")]
    [InlineData("x.PVar = (vh)", "PVar Held; 0")]
    [InlineData("x.IVar(1) = (vh)", "IVar Held; 0")]
    [InlineData("o.PVar = (vh)", "PVar Held; 0")]
    // Nothing is handed over as well.
    [InlineData("x.PVar = n", "PVar Nothing; 0")]
    [InlineData("x.PObj = n", "PObj Nothing; 0")]
    [InlineData("x.PHel = n", "PHel Nothing; 0")]
    [InlineData("x.PLng = n", "91")]
    [InlineData("o.PVar = n", "PVar Nothing; 0")]
    [InlineData("o.PHel = n", "PHel Nothing; 0")]
    [InlineData("o.PLng = n", "13")]
    [InlineData("x.PVar = vn", "PVar Nothing; 0")]
    [InlineData("x.PHel = vn", "PHel Nothing; 0")]
    [InlineData("x.PLng = vn", "91")]
    // With an index.
    [InlineData("x.IVar(1) = h", "IVar Held; 0")]
    [InlineData("x.IObj(1) = h", "IObj Held; 0")]
    [InlineData("x.IHel(1) = h", "IHel Held; 0")]
    [InlineData("x.ILng(1) = h", "ILng Long; 0")]
    [InlineData("o.IVar(1) = h", "IVar Held; 0")]
    [InlineData("o.IObj(1) = h", "IObj Held; 0")]
    [InlineData("o.IHel(1) = h", "IHel Held; 0")]
    [InlineData("o.ILng(1) = h", "ILng Long; 0")]
    // In With, from the class's own code, by name, and through an interface.
    [InlineData("With x: .PVar = h: .PHel = h: .PLng = h: End With", "PVar Held; PHel Held; PLng Long; 0")]
    [InlineData("x.Own h", "PVar Held; PVar Held; PHel Held; PHel Held; PLng Long; PLng Long; 0")]
    [InlineData("CallByName x, \"PVar\", VbLet, h", "PVar Held; 0")]
    [InlineData("CallByName x, \"PLng\", VbLet, h", "PLng Long; 0")]
    [InlineData("i.PVar = h", "IFoo_PVar Held; 0")]
    [InlineData("i.PLng = h", "IFoo_PLng Long; 0")]
    // A default property.
    [InlineData("eVar = h", "Value Held; 0")]
    [InlineData("eObj = h", "Value Held; 0")]
    [InlineData("eHel = h", "Value Held; 0")]
    [InlineData("d = h", "Value Held; 0")]
    [InlineData("eLng = h", "Value Long; 0")]
    [InlineData("eLng = op", "438")]
    [InlineData("eVar = n", "Value Nothing; 0")]
    [InlineData("dNone = h", "91")]
    // One held by an array's element or a module's variable, or returned by a Property Get. A class's Public field is different.
    [InlineData("a(1) = h", "Value Held; 0")]
    [InlineData("l(1) = h", "Value Long; 0")]
    [InlineData("X1 = h", "Value Held; 0")]
    [InlineData("w.G = h", "Value Held; 0")]
    [InlineData("wo.G = h", "Value Held; 0")]
    [InlineData("w.ODVar = h", "Value Long; 0")]
    [InlineData("wo.ODVar = h", "Value Long; 0")]
    [InlineData("w.OObj = h", "Value Long; 0")]
    [InlineData("w.OVar = h: Debug.Print TypeName(w.OVar)", "Long; 0")]
    [InlineData("w.ODObj = h", "13")]
    [InlineData("w.ODObj = 5", "13")]
    [InlineData("ao(1) = h", "Value Held; 0")]
    [InlineData("ao(Ix() + 1) = V()", "value; index; 438")]
    [InlineData("ao(Ix() - 1) = V()", "value; index; 91")]
    [InlineData("av(1) = h: Debug.Print TypeName(av(1))", "Long; 0")]
    [InlineData("g.GOVar = V()", "value; getter; Value Loud; 0")]
    [InlineData("go.GOVar = V()", "value; getter; Value Loud; 0")]
    [InlineData("g.GOLng = V()", "value; getter; default; Value Long; 0")]
    [InlineData("go.GOLng = V()", "value; getter; default; Value Long; 0")]
    [InlineData("g.GVVar = V()", "value; getter; Value Loud; 0")]
    [InlineData("go.GVLng = V()", "value; getter; default; Value Long; 0")]
    [InlineData("g.GCVar = V()", "value; getter; Value Loud; 0")]
    [InlineData("g.GCLng = V()", "value; default; getter; Value Long; 0")]
    [InlineData("go.GCLng = V()", "value; getter; default; Value Long; 0")]
    [InlineData("g.GOPla = V()", "value; getter; 438")]
    [InlineData("g.GOLng = p", "getter; 13")]
    // A default property with an index, as a class of the program's own that stands for a list has.
    [InlineData("b(\"k\") = h", "Item Held; 0")]
    [InlineData("bo(\"k\") = h", "Item Held; 0")]
    [InlineData("bv(\"k\") = h", "Item Held; 0")]
    [InlineData("b(1) = p", "Item Plain; 0")]
    [InlineData("bl(1) = h", "Item Long; 0")]
    [InlineData("b(Ix()) = V()", "value; index; Item Loud; 0")]
    [InlineData("bl(Ix()) = V()", "value; default; index; Item Long; 0")]
    [InlineData("g.Items(1) = h", "getter; Item Held; 0")]
    [InlineData("go.Items(1) = h", "getter; Item Held; 0")]
    [InlineData("g.ItemsO(1) = h", "getter; Item Held; 0")]
    [InlineData("go.ItemsO(1) = h", "getter; Item Held; 0")]
    // Late-bound, what has no value for a plain parameter is 13.
    [InlineData("o.PLng = c", "13")]
    [InlineData("o.ILng(1) = p", "13")]
    [InlineData("dl = p", "13")]
    [InlineData("dl = n", "13")]
    [InlineData("dl = c", "13")]
    [InlineData("dl = V()", "value; default; Value Long; 0")]
    [InlineData("op = V()", "value; 438")]
    [InlineData("p = V()", "value; 438")]
    [InlineData("With o: .PLng = p: End With", "13")]
    [InlineData("RO().PLng = V()", "value; receiver; default; PLng Long; 0")]
    // The order, as p-code: the value, the receiver, and the default member only where it's wanted.
    [InlineData("R().PVar = V()", "value; receiver; PVar Loud; 0")]
    [InlineData("R().PLng = V()", "value; default; receiver; PLng Long; 0")]
    [InlineData("RO().PVar = V()", "value; receiver; PVar Loud; 0")]
    [InlineData("none.PVar = V()", "value; 91")]
    [InlineData("none.PLng = V()", "value; default; 91")]
    [InlineData("onone.PVar = V()", "value; 91")]
    [InlineData("onone.PLng = V()", "value; 91")]
    [InlineData("onone.PLng = p", "91")]
    [InlineData("x.V = V(): Debug.Print TypeName(x.V)", "value; default; Long; 0")]
    // No Let to give it to.
    [InlineData("o.OnlySet = h", "450")]
    [InlineData("o.NoSuch = p", "438")]
    public async Task What_the_property_gets(string statement, string expected)
    {
        await RunModulesAndClasses(Setup + $"On Error Resume Next\n{statement}\nDebug.Print Err.Number\n" + Module, [], Classes);
        string.Join("; ", Logged()).Should().Be(expected);
    }

    private IEnumerable<string?> Logged() => debug.Select(line => line.Value?.ToString()?.TrimEnd());

    // The object is the property's to keep, and goes when it lets go.
    [Fact]
    public async Task An_object_it_keeps_lives_as_long_as_that()
    {
        await RunModulesAndClasses("""
            Dim k As New Keeper
            k.Item = Make()
            Debug.Print "kept"
            k.Item = Make()
            Debug.Print "replaced"
            Set k = Nothing
            Debug.Print "end"
            Function Make() As Mortal
                Set Make = New Mortal
            End Function
            """, [], [("Mortal", "Private Sub Class_Terminate()\nDebug.Print \"gone\"\nEnd Sub\n"),
                ("Keeper", "Private m As Mortal\nPublic Property Let Item(ByVal q As Mortal)\nSet m = q\nEnd Property\n")]);
        Logged().Should().Equal("kept", "gone", "replaced", "gone", "end");
    }
}
