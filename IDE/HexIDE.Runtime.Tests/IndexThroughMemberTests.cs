using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An index that what's named doesn't take itself: <c>h.Children(1)</c>, <c>Set b(k) = x</c>, <c>h.List(2)(3) = 5</c>. Every row is VB6's
/// own answer, native code and p-code (SP6, 2026-12-24, #8052 and #8369): the error, then what the expression shows.
/// </summary>
public class IndexThroughMemberTests : BaseVBTestFixture
{
    private const string OwnClass1 = """
Public V As Variant
Public O As Object
Public C As Collection
Public K As Class1
Public N As Integer
Private mA(0 To 3) As Long
Private mV As Variant
Private mD() As String
Public Property Get PA() As Long()
PA = mA
End Property
Public Property Get PV() As Variant
PV = mV
End Property
Public Property Let PV(ByVal x As Variant)
mV = x
End Property
Public Property Get PS() As String()
PS = mD
End Property
Public Property Get Item(ByVal i As Integer) As Long
Item = mA(i)
End Property
Public Property Let Item(ByVal i As Integer, ByVal x As Long)
mA(i) = x
End Property
Public Property Get PC() As Collection
Set PC = C
End Property
Public Function FV() As Variant
FV = mV
End Function
Public Function FA() As Long()
FA = mA
End Function
Public Function FO(ByVal i As Integer) As Variant
FO = Array(i, i + 1, i + 2)
End Function
Public Function SelfRead() As String
SelfRead = V(1) & "," & Me.V(1) & "," & mV(1)
End Function
Public Sub SelfWrite()
V(1) = 77
End Sub
Public Sub MeWrite()
Me.V(1) = 78
End Sub
Private Sub Class_Initialize()
mA(0) = 5: mA(1) = 6: mA(2) = 7
ReDim mD(0 To 2): mD(1) = "d"
mV = Array("x", "y", "z")
End Sub

""";

    private const string OwnClassModule = """

Dim k As Class1, ob As Object, vv As Variant, i As Integer, two(0 To 1, 0 To 1) As Integer, ks(0 To 1) As Class1, it As Variant, s As String, c As Collection, r As Variant, er As Long
Set k = New Class1: Set ob = k: k.V = Array(10, 20, Array(1, 2, 3)): Set k.C = New Collection: k.C.Add "first": k.C.Add "second", "key": Set k.K = New Class1: k.K.V = Array(7, 8): i = 1: s = "": r = "-"
Set ks(1) = k: Set vv = k: two(1, 0) = 9: Set k.O = k.C: Set c = Nothing
r = "-"

""";

    // VB6 compiles none of these. The message is raised as the statement runs, and On Error can't trap it.
    [Theory]
    [InlineData("r = k.N(1)", "Wrong number of arguments or invalid property assignment")]
    [InlineData("r = k.PA(1)", "Wrong number of arguments or invalid property assignment")]
    [InlineData("k.N(1) = 5", "Can't assign to read-only property")]
    [InlineData("Set k.N(1) = k", "Wrong number of arguments or invalid property assignment")]
    [InlineData("k.C(1) = 5", "Wrong number of arguments or invalid property assignment")]
    [InlineData("k.K(1) = 5", "Wrong number of arguments or invalid property assignment")]
    public async Task An_index_nothing_can_take_is_refused(string statement, string message)
    {
        var run = () => RunClasses(OwnClassModule + "On Error Resume Next\n" + statement + "\n", ("Class1", OwnClass1));

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain(message);
    }

    // Reads and stores through a class's variables, properties and functions.
    [Theory]
    [InlineData("r = k.V(1)", "r", "0 20")]
    [InlineData("r = k.V(i)", "r", "0 20")]
    [InlineData("r = k.V(2)(1)", "r", "0 2")]
    [InlineData("r = k.V(9)", "r", "9 -")]
    [InlineData("r = k.V(0, 1)", "r", "9 -")]
    [InlineData("r = k.V(\"1\")", "r", "0 20")]
    [InlineData("r = k.PV(1)", "r", "0 y")]
    [InlineData("r = k.PV(9)", "r", "9 -")]
    [InlineData("r = k.PA()(1)", "r", "0 6")]
    [InlineData("r = k.PS()(1)", "r", "0 d")]
    [InlineData("r = k.Item(1)", "r", "0 6")]
    [InlineData("r = k.Item(9)", "r", "9 -")]
    [InlineData("r = k.PC(1)", "r", "0 first")]
    [InlineData("r = k.PC(\"key\")", "r", "0 second")]
    [InlineData("r = k.PC.Item(1)", "r", "0 first")]
    [InlineData("r = k.C(1)", "r", "0 first")]
    [InlineData("r = k.C(\"key\")", "r", "0 second")]
    [InlineData("r = k.C(9)", "r", "9 -")]
    [InlineData("r = k.O(1)", "r", "0 first")]
    [InlineData("r = k.O(\"key\")", "r", "0 second")]
    [InlineData("r = k.FV(1)", "r", "0 y")]
    [InlineData("r = k.FV()(1)", "r", "0 y")]
    [InlineData("r = k.FA()(1)", "r", "0 6")]
    [InlineData("r = k.FO(4)(1)", "r", "0 5")]
    [InlineData("r = k.K.V(1)", "r", "0 8")]
    [InlineData("r = k.K.V(9)", "r", "9 -")]
    [InlineData("r = k.V(1) + k.V(0)", "r", "0 30")]
    [InlineData("r = ks(1).V(1)", "r", "0 20")]
    [InlineData("r = ks(1).V(i)", "r", "0 20")]
    [InlineData("r = ks(1).V(2)(1)", "r", "0 2")]
    [InlineData("r = ks(1).V(9)", "r", "9 -")]
    [InlineData("r = ks(1).V(0, 1)", "r", "9 -")]
    [InlineData("r = ks(1).V(\"1\")", "r", "0 20")]
    [InlineData("r = ks(1).PV(1)", "r", "0 y")]
    [InlineData("r = ks(1).PV(9)", "r", "9 -")]
    [InlineData("r = ks(1).PA()(1)", "r", "0 6")]
    [InlineData("r = ks(1).PS()(1)", "r", "0 d")]
    [InlineData("r = ks(1).Item(1)", "r", "0 6")]
    [InlineData("r = ks(1).Item(9)", "r", "9 -")]
    [InlineData("r = ks(1).PC(1)", "r", "0 first")]
    [InlineData("r = ks(1).PC(\"key\")", "r", "0 second")]
    [InlineData("r = ks(1).PC.Item(1)", "r", "0 first")]
    [InlineData("r = ks(1).C(1)", "r", "0 first")]
    [InlineData("r = ks(1).C(\"key\")", "r", "0 second")]
    [InlineData("r = ks(1).C(9)", "r", "9 -")]
    [InlineData("r = ks(1).O(1)", "r", "0 first")]
    [InlineData("r = ks(1).O(\"key\")", "r", "0 second")]
    [InlineData("r = ks(1).FV(1)", "r", "0 y")]
    [InlineData("r = ks(1).FV()(1)", "r", "0 y")]
    [InlineData("r = ks(1).FA()(1)", "r", "0 6")]
    [InlineData("r = ks(1).FO(4)(1)", "r", "0 5")]
    [InlineData("r = ks(1).K.V(1)", "r", "0 8")]
    [InlineData("r = ks(1).K.V(9)", "r", "9 -")]
    [InlineData("r = ks(1).V(1) + ks(1).V(0)", "r", "0 30")]
    [InlineData("k.Item(1) = 5", "k.Item(1)", "0 5")]
    [InlineData("Set k.V(1) = k", "TypeName(k.V(1))", "0 Integer")]
    [InlineData("Set ob.V(1) = k", "TypeName(k.V(1))", "451 Integer")]
    [InlineData("With k\nr = .V(1)\nEnd With", "r", "0 20")]
    [InlineData("r = k.SelfRead()", "r", "0 20,20,y")]
    [InlineData("For Each it In k.V\ns = s & TypeName(it) & \",\"\nNext", "s", "0 Integer,Integer,Variant(),")]
    [InlineData("For Each it In k.PA\ns = s & it & \",\"\nNext", "s", "0 5,6,7,0,")]
    [InlineData("For Each it In k.C\ns = s & it & \",\"\nNext", "s", "0 first,second,")]
    [InlineData("For Each it In k.V(2)\ns = s & it & \",\"\nNext", "s", "0 1,2,3,")]
    [InlineData("r = UBound(k.V)", "r", "0 2")]
    [InlineData("r = UBound(k.V(2))", "r", "0 2")]
    [InlineData("r = UBound(k.PA)", "r", "0 3")]
    [InlineData("r = UBound(k.PA())", "r", "0 3")]
    [InlineData("r = IsArray(k.V)", "r", "0 True")]
    [InlineData("k.V = 5\nr = k.V(1)", "r", "13 -")]
    [InlineData("k.V = Empty\nr = k.V(1)", "r", "13 -")]
    [InlineData("k.V = \"abc\"\nr = k.V(1)", "r", "13 -")]
    [InlineData("k.V = Null\nr = k.V(0)", "r", "13 -")]
    [InlineData("Set k.V = Nothing\nr = k.V(1)", "r", "91 -")]
    [InlineData("Set k.V = k.C\nr = k.V(1)", "r", "0 first")]
    [InlineData("Set k.V = k.C\nr = k.V(\"key\")", "r", "0 second")]
    [InlineData("k.V = 5\nk.V(1) = 6", "k.V", "13 5")]
    [InlineData("Set k.V = k.C\nk.V(1) = 6", "\"-\"", "438 -")]
    [InlineData("Set k.C = Nothing\nr = k.C(1)", "r", "91 -")]
    [InlineData("k.V = two\nr = k.V(1, 0)", "r", "0 9")]
    [InlineData("k.V = two\nk.V(1, 0) = 4\nr = k.V(1, 0)", "r", "0 9")]
    [InlineData("Set k.V = k\nr = k.V.N", "r", "0 0")]
    [InlineData("k.V = Array(k)\nr = k.V(0).N", "r", "0 0")]
    [InlineData("k.V = Array(k)\nk.V(0).N = 6", "k.N", "0 6")]
    [InlineData("Erase k.V", "r", "0 -")]
    [InlineData("r = Join(k.PS, \"-\")", "r", "0 -d-")]
    [InlineData("r = Len(k.V(1))", "r", "0 2")]
    [InlineData("i = k.V(1)", "i", "0 20")]
    [InlineData("s = k.V(1) & \"x\"", "s", "0 20x")]
    [InlineData("If k.V(1) = 20 Then r = \"yes\"", "r", "0 yes")]
    [InlineData("r = -k.V(1)", "r", "0 -20")]
    [InlineData("r = k.V(k.V(2)(0))", "r", "0 20")]
    [InlineData("r = CallByName(k, \"V\", vbGet, 1)", "r", "451 -")]
    [InlineData("r = CallByName(k, \"Item\", vbGet, 1)", "r", "0 6")]
    public async Task A_class_of_its_own(string statement, string shown, string expected)
    {
        await RunClasses(OwnClassModule + "On Error Resume Next\n" + statement + "\ner = Err.Number: Err.Clear\nDebug.Print er & \" \" & " + shown + "\n",
            ("Class1", OwnClass1));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    private const string DefaultBag = """
Public Tr As String
Private d(0 To 5) As Variant
Public Property Get Item(x As Variant) As Variant
Attribute Item.VB_UserMemId = 0
Tr = Tr & "g"
If IsObject(d(x)) Then Set Item = d(x) Else Item = d(x)
End Property
Public Property Let Item(x As Variant, ByVal v As Variant)
Tr = Tr & "l"
d(x) = v
End Property
Public Property Set Item(x As Variant, ByVal v As Variant)
Tr = Tr & "s"
Set d(x) = v
End Property

""";

    private const string DefaultRo = """
Public Property Get Item(ByVal x As Long) As String
Attribute Item.VB_UserMemId = 0
Item = "ro" & x
End Property

""";

    private const string DefaultHold = """
Public B As Bag
Public BN As New Bag
Public R As Ro
Public O As Object
Public V As Variant
Public C As Collection
Public S As String
Public H As Hold
Private mB As Bag
Public Sub Setup(x As Bag)
Set mB = x
End Sub
Public Property Get PB() As Bag
Set PB = mB
End Property
Public Property Get PO() As Object
Set PO = mB
End Property
Public Property Get PV() As Variant
Set PV = mB
End Property
Public Function FB() As Bag
Set FB = mB
End Function
Public Function Give(k As Variant) As Bag
Set Give = mB
End Function

""";

    private const string DefaultModule = """
Type U
b As Bag
o As Object
v As Variant
h As Hold
End Type
Public mb As Bag
Function MakeBag() As Bag
Set MakeBag = mb
End Function
Function MakeO() As Object
Set MakeO = mb
End Function
Dim h As Hold, oh As Object, vh As Variant, b As Bag, ob As Object, vb As Variant, x As Bag, i As Long, t As U, bs(0 To 1) As Bag, obs(0 To 1) As Object, vs(0 To 1) As Variant, ro As Ro, c As Collection, k As Variant, r As Variant, er As Long
Set b = New Bag: Set mb = b: Set x = New Bag: Set h = New Hold: h.Setup b: Set h.B = b: Set h.O = b: Set h.V = b: Set h.BN = b: Set h.H = h: Set h.R = New Ro: Set h.C = New Collection: h.C.Add "one": Set oh = h: Set vh = h: Set ob = b: Set vb = b
Set t.b = b: Set t.o = b: Set t.v = b: Set t.h = h: Set bs(0) = b: Set obs(0) = b: Set vs(0) = b: Set ro = New Ro: Set c = New Collection: c.Add "one": b(1) = "x1": Set b(2) = x: b.Tr = "": i = 1: k = 1: h.S = "s": r = "-"
r = "-"

""";

    // An object whose default member takes the index, with a Get, a Let and a Set.
    [Theory]
    [InlineData("r = h.B(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("Set h.B(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = h.B(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = h.B(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("h.B(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = h.O(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("h.O(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set h.O(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = h.O(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = h.O(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("h.O(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = h.V(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("h.V(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set h.V(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = h.V(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = h.V(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("h.V(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = h.PB(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("h.PB(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set h.PB(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = h.PB(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = h.PB(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("h.PB(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = h.PO(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("h.PO(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set h.PO(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = h.PO(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = h.PO(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("h.PO(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = h.PV(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("h.PV(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set h.PV(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = h.PV(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = h.PV(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("h.PV(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = h.FB(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("h.FB(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set h.FB(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = h.FB(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = h.FB(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("h.FB(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = h.Give(1)(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("h.Give(1)(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set h.Give(1)(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = h.Give(1)(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = h.Give(1)(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("h.Give(1)(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("Set oh.B(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set oh.O(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set oh.V(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set oh.PB(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "450 |String")]
    [InlineData("Set oh.FB(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "450 |String")]
    [InlineData("Set vh.B(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set vh.V(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("r = b(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("b(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set b(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = b(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = b(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("b(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = ob(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("ob(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set ob(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = ob(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = ob(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("ob(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = vb(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("vb(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set vb(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = vb(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = vb(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("vb(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = t.b(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("t.b(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set t.b(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = t.b(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = t.b(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("t.b(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = t.o(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("t.o(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set t.o(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = t.o(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = t.o(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("t.o(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = t.v(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("t.v(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set t.v(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = t.v(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = t.v(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("t.v(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = bs(0)(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("bs(0)(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set bs(0)(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = bs(0)(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = bs(0)(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("bs(0)(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = MakeBag()(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("MakeBag()(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set MakeBag()(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = MakeBag()(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = MakeBag()(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("MakeBag()(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = MakeO()(i)", "r & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 x1|g|String")]
    [InlineData("MakeO()(i) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set MakeO()(i) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set r = MakeO()(2)", "TypeName(r) & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 Bag|g|String")]
    [InlineData("r = MakeO()(2)(3)", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 g|String")]
    [InlineData("MakeO()(2)(3) = 6", "x.Tr & \"|\" & b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|g|String")]
    [InlineData("r = h.R(1)", "r", "0 ro1")]
    [InlineData("r = ro(1)", "r", "0 ro1")]
    [InlineData("r = h.C(1)", "r", "0 one")]
    [InlineData("c(1) = \"z\"", "\"-\"", "424 -")]
    [InlineData("Set oh.R(1) = x", "\"-\"", "450 -")]
    [InlineData("Set h.C(1) = x", "\"-\"", "424 -")]
    [InlineData("Set oh.C(1) = x", "\"-\"", "438 -")]
    [InlineData("Set c(1) = x", "\"-\"", "424 -")]
    [InlineData("Set h.B = Nothing\nr = h.B(1)", "\"-\"", "91 -")]
    [InlineData("Set h.B = Nothing\nSet h.B(1) = x", "\"-\"", "91 -")]
    [InlineData("Set h.O = Nothing\nr = h.O(1)", "\"-\"", "91 -")]
    [InlineData("Set h.O = Nothing\nh.O(1) = 5", "\"-\"", "91 -")]
    [InlineData("Set h.O = Nothing\nSet h.O(1) = x", "\"-\"", "91 -")]
    [InlineData("Set h.V = Nothing\nr = h.V(1)", "\"-\"", "91 -")]
    [InlineData("Set h.V = Nothing\nh.V(1) = 5", "\"-\"", "91 -")]
    [InlineData("Set h.V = Nothing\nSet h.V(1) = x", "\"-\"", "91 -")]
    [InlineData("h.V = 5\nr = h.V(1)", "\"-\"", "13 -")]
    [InlineData("h.V = 5\nh.V(1) = 5", "\"-\"", "13 -")]
    [InlineData("h.V = 5\nSet h.V(1) = x", "\"-\"", "13 -")]
    [InlineData("h.V = Empty\nr = h.V(1)", "\"-\"", "13 -")]
    [InlineData("h.V = Empty\nh.V(1) = 5", "\"-\"", "13 -")]
    [InlineData("h.V = Empty\nSet h.V(1) = x", "\"-\"", "13 -")]
    [InlineData("h.V = Null\nr = h.V(1)", "\"-\"", "13 -")]
    [InlineData("h.V = Null\nh.V(1) = 5", "\"-\"", "13 -")]
    [InlineData("h.V = Null\nSet h.V(1) = x", "\"-\"", "13 -")]
    [InlineData("h.V = \"abc\"\nr = h.V(1)", "\"-\"", "13 -")]
    [InlineData("h.V = \"abc\"\nh.V(1) = 5", "\"-\"", "13 -")]
    [InlineData("h.V = \"abc\"\nSet h.V(1) = x", "\"-\"", "13 -")]
    [InlineData("Set h.C = Nothing\nr = h.C(1)", "\"-\"", "91 -")]
    [InlineData("Set h.C = Nothing\nSet h.C(1) = x", "\"-\"", "91 -")]
    [InlineData("With h.B\n.Item(1) = 5\nEnd With", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 l|Integer")]
    [InlineData("Set oh.S(1) = x", "h.S", "451 s")]
    [InlineData("r = h.B(k)", "r", "0 x1")]
    [InlineData("r = h.B(\"1\")", "r", "0 x1")]
    [InlineData("r = h.B(9)", "r", "9 -")]
    [InlineData("Set b(2) = Nothing", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|String")]
    [InlineData("Set oh.B(1) = 5", "b.Tr & \"|\" & TypeName(b.Item(1))", "424 |String")]
    [InlineData("Set b.Item(1) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set ob.Item(1) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("Set h.B.Item(1) = x", "b.Tr & \"|\" & TypeName(b.Item(1))", "0 s|Bag")]
    [InlineData("For Each k In h.C\nr = r & k\nNext", "r", "0 -one")]
    [InlineData("r = h.B.Item(1)", "r", "0 x1")]
    [InlineData("r = Len(h.B(1)) & UCase(h.B(1))", "r", "0 2X1")]
    [InlineData("r = TypeName(h.B(2)) & (h.B(2) Is x)", "r", "0 BagTrue")]
    [InlineData("If h.B(1) = \"x1\" Then r = \"y\"", "r", "0 y")]
    public async Task A_default_member(string statement, string shown, string expected)
    {
        await RunClasses(DefaultModule + "On Error Resume Next\n" + statement + "\ner = Err.Number: Err.Clear\nDebug.Print er & \" \" & " + shown + "\n",
            ("Bag", DefaultBag), ("Ro", DefaultRo), ("Hold", DefaultHold));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    private const string HeldBag = """
Private d(0 To 5) As Variant
Public Property Get Item(x As Variant) As Variant
Attribute Item.VB_UserMemId = 0
If IsObject(d(x)) Then Set Item = d(x) Else Item = d(x)
End Property
Public Property Let Item(x As Variant, ByVal v As Variant)
d(x) = v
End Property
Public Property Set Item(x As Variant, ByVal v As Variant)
Set d(x) = v
End Property

""";

    private const string HeldHold = """
Public V As Variant
Public O As Object
Public C As Collection
Public B As Bag
Public S As String
Public Property Get GV() As Variant
GV = V
End Property
Public Property Get GN() As Long
GN = 7
End Property
Public Property Get GS() As String
GS = "gs"
End Property
Public Function FV() As Variant
FV = V
End Function
Public Function FN() As Long
FN = 7
End Function
Public Function F1(ByVal a As Long) As Variant
F1 = V
End Function
Public Property Get LV() As Variant
LV = V
End Property
Public Property Let LV(ByVal x As Variant)
V = x
End Property

""";

    private const string HeldIBag = """
Public Property Get Item(ByVal x As Long) As Variant
Attribute Item.VB_UserMemId = 0
End Property
Public Property Set Item(ByVal x As Long, ByVal v As Variant)
End Property
Public Property Let Item(ByVal x As Long, ByVal v As Variant)
End Property

""";

    private const string HeldBagger = """
Implements IBag
Private d(0 To 5) As Variant
Private Property Get IBag_Item(ByVal x As Long) As Variant
If IsObject(d(x)) Then Set IBag_Item = d(x) Else IBag_Item = d(x)
End Property
Private Property Set IBag_Item(ByVal x As Long, ByVal v As Variant)
Set d(x) = v
End Property
Private Property Let IBag_Item(ByVal x As Long, ByVal v As Variant)
d(x) = v
End Property

""";

    private const string HeldModule = """
Type U
b As Bag
o As Object
v As Variant
End Type
Function MakeV() As Variant
MakeV = Array(1, 2, 3)
End Function
Sub PV(ByVal p As Variant, x As Bag)
Set p(1) = x
End Sub
Sub PR(p As Variant, x As Bag)
Set p(1) = x
End Sub
Sub PB(p As Bag, x As Bag)
Set p(1) = x
End Sub
Dim h As Hold, oh As Object, vh As Variant, b As Bag, ob As Object, vb As Variant, x As Bag, t As U, c As Collection, n As Variant, ib As IBag, im As Bagger, ab As Variant, nb As Bag, nob As Object, nvb As Variant, e As Variant, ax(0 To 2) As Variant, i As Integer, r As Variant, er As Long
Set b = New Bag: b(1) = "x1": Set x = New Bag: Set h = New Hold: h.V = Array(10, 20, Array(1, 2)): Set h.C = New Collection: h.C.Add "one": Set h.O = h.C: Set h.B = b: Set oh = h: Set vh = h: r = "-"
Set c = h.C: Set ob = c: Set vb = c: n = Array(1, Array(5, 6), b): Set im = New Bagger: Set ib = im: ab = Array(b, 2): Set nvb = Nothing: ax(1) = Array(7, 8): Set ax(2) = b: i = 1: t.v = Array(1, 2)
r = "-"

""";

    // What the member holds, and what a bare name and a Type's field hold.
    [Theory]
    [InlineData("r = h.GV(1)", "r", "0 20")]
    [InlineData("h.GV(1) = 5", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("Set h.GV(1) = x", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("r = h.GV(9)", "r", "9 -")]
    [InlineData("h.GV(9) = 5", "h.V(1) & h.V(2)(1)", "9 202")]
    [InlineData("Set h.GV(9) = x", "h.V(1) & h.V(2)(1)", "9 202")]
    [InlineData("r = h.FV(1)", "r", "0 20")]
    [InlineData("h.FV(1) = 5", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("Set h.FV(1) = x", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("r = h.FV(9)", "r", "9 -")]
    [InlineData("h.FV(9) = 5", "h.V(1) & h.V(2)(1)", "9 202")]
    [InlineData("Set h.FV(9) = x", "h.V(1) & h.V(2)(1)", "9 202")]
    [InlineData("h.F1(1) = 5", "h.V(1) & h.V(2)(1)", "424 202")]
    [InlineData("Set h.F1(1) = x", "h.V(1) & h.V(2)(1)", "424 202")]
    [InlineData("r = h.F1(1)(1)", "r", "0 20")]
    [InlineData("h.F1(1)(1) = 5", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("Set h.F1(1)(1) = x", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("r = h.LV(1)", "r", "0 20")]
    [InlineData("h.LV(1) = 5", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("Set h.LV(1) = x", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("r = h.LV(9)", "r", "9 -")]
    [InlineData("h.LV(9) = 5", "h.V(1) & h.V(2)(1)", "9 202")]
    [InlineData("Set h.LV(9) = x", "h.V(1) & h.V(2)(1)", "9 202")]
    [InlineData("r = h.V(2)(1)", "r", "0 2")]
    [InlineData("h.V(2)(1) = 5", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("Set h.V(2)(1) = x", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("r = h.V(2)(9)", "r", "9 -")]
    [InlineData("h.V(2)(9) = 5", "h.V(1) & h.V(2)(1)", "9 202")]
    [InlineData("Set h.V(2)(9) = x", "h.V(1) & h.V(2)(1)", "9 202")]
    [InlineData("h.O(1) = 5", "\"-\"", "451 -")]
    [InlineData("Set h.O(1) = x", "\"-\"", "438 -")]
    [InlineData("Set h.V = h.C\nh.V(1) = 5", "\"-\"", "438 -")]
    [InlineData("Set h.V = h.C\nSet h.V(1) = x", "\"-\"", "438 -")]
    [InlineData("Set h.V = h\nh.V(1) = 5", "\"-\"", "438 -")]
    [InlineData("Set h.V = h\nSet h.V(1) = x", "\"-\"", "438 -")]
    [InlineData("Set h.V = h\nr = h.V(1)", "r", "438 -")]
    [InlineData("Set h.O = h\nr = h.O(1)", "r", "438 -")]
    [InlineData("Set h.O = h\nh.O(1) = 5", "r", "438 -")]
    [InlineData("Set h.O = h\nSet h.O(1) = x", "r", "438 -")]
    [InlineData("Erase h.V", "TypeName(h.V) & UBound(h.V)", "0 Variant()2")]
    [InlineData("Set oh.GV(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.GV(9) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.GN(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.GS(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.FV(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.FV(9) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.FN(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.F1(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.F1(1)(1) = x", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("Set oh.LV(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.LV(9) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set oh.V(2)(1) = x", "h.V(1) & h.V(2)(1)", "451 202")]
    [InlineData("Set oh.V(2)(9) = x", "h.V(1) & h.V(2)(1)", "451 202")]
    [InlineData("Set oh.O(1) = x", "\"-\"", "438 -")]
    [InlineData("Set vh.GV(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.GV(9) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.GN(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.GS(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.FV(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.FV(9) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.FN(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.F1(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.F1(1)(1) = x", "h.V(1) & h.V(2)(1)", "0 202")]
    [InlineData("Set vh.LV(1) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.LV(9) = x", "h.V(1) & h.V(2)(1)", "450 202")]
    [InlineData("Set vh.O(1) = x", "\"-\"", "438 -")]
    [InlineData("Set c(1) = x", "\"-\"", "424 -")]
    [InlineData("Set ob(1) = x", "\"-\"", "438 -")]
    [InlineData("Set vb(1) = x", "\"-\"", "438 -")]
    [InlineData("c(1) = 5", "\"-\"", "424 -")]
    [InlineData("ob(1) = 5", "\"-\"", "451 -")]
    [InlineData("vb(1) = 5", "\"-\"", "438 -")]
    [InlineData("Set oh(1) = x", "\"-\"", "438 -")]
    [InlineData("Set vh(1) = x", "\"-\"", "438 -")]
    [InlineData("Set h(1) = x", "\"-\"", "438 -")]
    [InlineData("oh(1) = 5", "\"-\"", "438 -")]
    [InlineData("h(1) = 5", "\"-\"", "438 -")]
    [InlineData("r = h(1)", "r", "438 -")]
    [InlineData("r = oh(1)", "r", "438 -")]
    [InlineData("Set nb(1) = x", "\"-\"", "91 -")]
    [InlineData("Set nob(1) = x", "\"-\"", "91 -")]
    [InlineData("Set nvb(1) = x", "\"-\"", "91 -")]
    [InlineData("Set e(1) = x", "\"-\"", "13 -")]
    [InlineData("nb(1) = 5", "\"-\"", "91 -")]
    [InlineData("nob(1) = 5", "\"-\"", "91 -")]
    [InlineData("nvb(1) = 5", "\"-\"", "91 -")]
    [InlineData("Set n(1) = x", "TypeName(n(1))", "0 Bag")]
    [InlineData("Set n(1)(0) = x", "TypeName(n(1)(0))", "0 Bag")]
    [InlineData("Set n(1)(9) = x", "\"-\"", "9 -")]
    [InlineData("Set n(2)(1) = x", "TypeName(b(1))", "0 Bag")]
    [InlineData("Set n(0)(1) = x", "\"-\"", "13 -")]
    [InlineData("n(1)(0) = 9", "n(1)(0)", "0 9")]
    [InlineData("Set ax(1)(0) = x", "TypeName(ax(1)(0))", "0 Bag")]
    [InlineData("Set ax(2)(1) = x", "TypeName(b(1))", "0 Bag")]
    [InlineData("Set ax(0)(1) = x", "\"-\"", "13 -")]
    [InlineData("Set ab(0)(1) = x", "TypeName(b(1))", "0 Bag")]
    [InlineData("Set MakeV()(1) = x", "\"-\"", "0 -")]
    [InlineData("MakeV()(1) = 5", "\"-\"", "0 -")]
    [InlineData("Set MakeV(1) = x", "\"-\"", "0 -")]
    [InlineData("Set b(1)(1) = x", "\"-\"", "13 -")]
    [InlineData("Set b(2) = x\nSet b(2)(1) = x", "TypeName(x(1))", "0 Bag")]
    [InlineData("Set im(1) = x", "\"-\"", "438 -")]
    [InlineData("PV b, x", "TypeName(b(1))", "0 Bag")]
    [InlineData("PR b, x", "TypeName(b(1))", "0 Bag")]
    [InlineData("PB b, x", "TypeName(b(1))", "0 Bag")]
    [InlineData("PV c, x", "\"-\"", "438 -")]
    [InlineData("PV n, x", "TypeName(n(1))", "0 Variant()")]
    [InlineData("PR n, x", "TypeName(n(1))", "0 Bag")]
    [InlineData("PV 5, x", "\"-\"", "13 -")]
    [InlineData("Set t.b(1) = x", "\"-\"", "91 -")]
    [InlineData("Set t.o(1) = x", "\"-\"", "91 -")]
    [InlineData("Set t.v(1) = x", "TypeName(t.v(1))", "0 Bag")]
    [InlineData("Set t.v(9) = x", "\"-\"", "9 -")]
    [InlineData("Set t.b = b\nSet t.b(1) = x", "TypeName(b(1))", "0 Bag")]
    [InlineData("Set t.v = b\nSet t.v(1) = x", "TypeName(b(1))", "0 Bag")]
    [InlineData("Set t.v = c\nSet t.v(1) = x", "\"-\"", "438 -")]
    [InlineData("Set t.o = c\nSet t.o(1) = x", "\"-\"", "438 -")]
    [InlineData("t.v = 5\nSet t.v(1) = x", "\"-\"", "13 -")]
    [InlineData("t.v = Array(1, Array(2, 3))\nt.v(1)(0) = 5", "t.v(1)(0)", "0 5")]
    [InlineData("t.v = Array(1, Array(2, 3))\nSet t.v(1)(0) = x", "TypeName(t.v(1)(0))", "0 Bag")]
    [InlineData("With b\nSet .Item(1) = x\nEnd With", "TypeName(b(1))", "0 Bag")]
    [InlineData("Set b(1) = Nothing", "TypeName(b(1))", "0 Nothing")]
    [InlineData("Set b(\"1\") = x", "TypeName(b(1))", "0 Bag")]
    [InlineData("Set b(9) = x", "\"-\"", "9 -")]
    [InlineData("Set b(i) = b(i)", "\"-\"", "424 -")]
    [InlineData("Set b(2) = b\nSet b(1) = b(2)", "TypeName(b(1))", "0 Bag")]
    public async Task What_it_holds(string statement, string shown, string expected)
    {
        await RunClasses(HeldModule + "On Error Resume Next\n" + statement + "\ner = Err.Number: Err.Clear\nDebug.Print er & \" \" & " + shown + "\n",
            ("Bag", HeldBag), ("Hold", HeldHold), ("IBag", HeldIBag), ("Bagger", HeldBagger));

        AssertDebugLog([new Vb6Value(expected)]);
    }
}
