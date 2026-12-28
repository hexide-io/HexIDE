using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Where <c>Mid</c>, <c>LSet</c> and <c>RSet</c> write (#8404): every kind of variable, element and field that VB6 lets them, what each is
/// left holding, the error, and the ones VB6 won't compile. The answers are vb6.exe's (SP6), p-code, from
/// docs/vb6-fidelity-oracle/where-mid-lset-and-rset-write.md. Native code gives the same but for the order LSet and RSet call things in.
/// </summary>
public class TextTargetStatementTests : BaseVBTestFixture
{
    private const string Module = """
Public Type UZ
t As String
sa(0 To 2) As String
End Type
Public Type UT
t As String
v As Variant
n As Integer
fx As String * 5
fa(0 To 2) As String * 5
sa(0 To 2) As String
z As UZ
End Type
Public G As String
Public GA(0 To 2) As String
Public Const KC = "abcdef"
Public tr As String
Public Function I(ByVal n As Long) As Long
tr = tr & n
I = n
End Function
Public Function T(ByVal n As String) As String
tr = tr & n
T = n
End Function
Public Function FS() As String
FS = "abcdef"
End Function
Public Sub PMid(s As String)
Mid(s, 2, 2) = "XY"
End Sub
Public Sub PLSet(s As String)
LSet s = "xy"
End Sub
Public Sub PVMid(v As Variant)
Mid(v, 2, 2) = "XY"
End Sub
Public Sub PVLSet(v As Variant)
LSet v = "xy"
End Sub
Public Sub PAMid(a() As String)
Mid(a(1), 2, 2) = "XY"
End Sub
Public Sub PALSet(a() As String)
LSet a(1) = "xy"
End Sub
Public Sub PUMid(u As UT)
Mid(u.t, 2, 2) = "XY"
RSet u.z.sa(1) = "xy"
End Sub
Public Function FMid() As String
FMid = "abcdef"
Mid(FMid, 2, 2) = "XY"
End Function
Public Function FLSet() As String
FLSet = "abcdef"
LSet FLSet = "xy"
End Function

""";

    private const string Setup = """
Dim s As String, sa(0 To 2) As String, da() As String, va(0 To 2) As Variant, v As Variant, vs As Variant, u As UT, ua(0 To 2) As UT, fx As String * 5
Dim fa(0 To 2) As String * 5, ia(0 To 2) As Integer, n As Integer, l As Long, d As Double, dt As Date, b As Boolean, by As Byte, cu As Currency, sg As Single
Dim k As Class1, o As Object, col As Collection, e As Variant, dv() As Variant, two(0 To 1, 0 To 1) As String, st As String
ReDim da(0 To 2): ReDim dv(0 To 2): Set k = New Class1: Set o = k: Set col = New Collection: tr = ""
s = "abcdef": sa(1) = "abcdef": da(1) = "abcdef": va(1) = "abcdef": v = Array("q", "abcdef"): vs = da: u.t = "abcdef": u.v = "abcdef": u.n = 12345: u.fx = "abcde": u.fa(1) = "abcde": u.sa(1) = "abcdef"
u.z.t = "abcdef": u.z.sa(1) = "abcdef": ua(1) = u: fx = "abcde": fa(1) = "abcde": ia(1) = 12345: n = 12345: l = 1234567: d = 12345.5: dt = #1/2/2003#: b = True: by = 123: cu = 12345.5: sg = 1234.5
k.F = "abcdef": col.Add "abcdef": G = "abcdef": GA(1) = "abcdef": e = Empty: dv(1) = "abcdef": two(1, 1) = "abcdef"

""";

    // A class of the project, for the targets that go through an object.
    private const string Box = "Public F As String\nPublic Property Get P() As String\nEnd Property\n";

    private Task RunRow(string statement, string then) =>
        RunClasses(Module + Setup + statement + "\n" + then + "\n", ("Class1", Box));

    [Theory]
    [InlineData("Mid$(s, 3) = \"WXYZQ\"", "s", 0, "abWXYZ")]
    [InlineData("RSet s = \"xy\"", "s", 0, "    xy")]
    [InlineData("Mid(sa(1), 2, 2) = \"XYZ\"", "sa(1)", 0, "aXYdef")]
    [InlineData("LSet sa(1) = \"xy\"", "sa(1)", 0, "xy    ")]
    [InlineData("Mid$(da(1), 3) = \"WXYZQ\"", "da(1)", 0, "abWXYZ")]
    [InlineData("RSet da(1) = \"xy\"", "da(1)", 0, "    xy")]
    [InlineData("Mid(va(1), 2, 2) = \"XYZ\"", "va(1)", 0, "aXYdef")]
    [InlineData("LSet va(1) = \"xy\"", "va(1)", 0, "xy    ")]
    [InlineData("Mid$(v(1), 3) = \"WXYZQ\"", "v(1)", 0, "abWXYZ")]
    [InlineData("RSet v(1) = \"xy\"", "v(1)", 0, "    xy")]
    [InlineData("Mid(vs(1), 2, 2) = \"XYZ\"", "vs(1)", 0, "aXYdef")]
    [InlineData("LSet vs(1) = \"xy\"", "vs(1)", 0, "xy    ")]
    [InlineData("Mid$(dv(1), 3) = \"WXYZQ\"", "dv(1)", 0, "abWXYZ")]
    [InlineData("RSet dv(1) = \"xy\"", "dv(1)", 0, "    xy")]
    [InlineData("Mid(two(1, 1), 2, 2) = \"XYZ\"", "two(1, 1)", 0, "aXYdef")]
    [InlineData("LSet two(1, 1) = \"xy\"", "two(1, 1)", 0, "xy    ")]
    [InlineData("Mid$(u.t, 3) = \"WXYZQ\"", "u.t", 0, "abWXYZ")]
    [InlineData("RSet u.t = \"xy\"", "u.t", 0, "    xy")]
    [InlineData("Mid(u.v, 2, 2) = \"XYZ\"", "u.v", 0, "aXYdef")]
    [InlineData("LSet u.v = \"xy\"", "u.v", 0, "xy    ")]
    [InlineData("Mid$(u.fx, 3) = \"WXYZQ\"", "u.fx", 0, "abWXY")]
    [InlineData("RSet u.fx = \"xy\"", "u.fx", 0, "   xy")]
    [InlineData("Mid(u.sa(1), 2, 2) = \"XYZ\"", "u.sa(1)", 0, "aXYdef")]
    [InlineData("LSet u.sa(1) = \"xy\"", "u.sa(1)", 0, "xy    ")]
    [InlineData("Mid$(u.fa(1), 3) = \"WXYZQ\"", "u.fa(1)", 0, "abWXY")]
    [InlineData("RSet u.fa(1) = \"xy\"", "u.fa(1)", 0, "   xy")]
    [InlineData("Mid(u.z.t, 2, 2) = \"XYZ\"", "u.z.t", 0, "aXYdef")]
    [InlineData("LSet u.z.t = \"xy\"", "u.z.t", 0, "xy    ")]
    [InlineData("Mid$(u.z.sa(1), 3) = \"WXYZQ\"", "u.z.sa(1)", 0, "abWXYZ")]
    [InlineData("RSet u.z.sa(1) = \"xy\"", "u.z.sa(1)", 0, "    xy")]
    [InlineData("Mid(ua(1).t, 2, 2) = \"XYZ\"", "ua(1).t", 0, "aXYdef")]
    [InlineData("LSet ua(1).t = \"xy\"", "ua(1).t", 0, "xy    ")]
    [InlineData("Mid$(ua(1).sa(1), 3) = \"WXYZQ\"", "ua(1).sa(1)", 0, "abWXYZ")]
    [InlineData("RSet ua(1).sa(1) = \"xy\"", "ua(1).sa(1)", 0, "    xy")]
    [InlineData("Mid(ua(1).z.sa(1), 2, 2) = \"XYZ\"", "ua(1).z.sa(1)", 0, "aXYdef")]
    [InlineData("LSet ua(1).z.sa(1) = \"xy\"", "ua(1).z.sa(1)", 0, "xy    ")]
    [InlineData("Mid$(fx, 3) = \"WXYZQ\"", "fx", 0, "abWXY")]
    [InlineData("RSet fx = \"xy\"", "fx", 0, "   xy")]
    [InlineData("Mid(fa(1), 2, 2) = \"XYZ\"", "fa(1)", 0, "aXYde")]
    [InlineData("LSet fa(1) = \"xy\"", "fa(1)", 0, "xy   ")]
    [InlineData("Mid$(G, 3) = \"WXYZQ\"", "G", 0, "abWXYZ")]
    [InlineData("RSet G = \"xy\"", "G", 0, "    xy")]
    [InlineData("Mid(Module1.G, 2, 2) = \"XYZ\"", "Module1.G", 0, "aXYdef")]
    [InlineData("LSet Module1.G = \"xy\"", "Module1.G", 0, "xy    ")]
    [InlineData("Mid$(GA(1), 3) = \"WXYZQ\"", "GA(1)", 0, "abWXYZ")]
    [InlineData("RSet GA(1) = \"xy\"", "GA(1)", 0, "    xy")]
    [InlineData("Mid(Module1.GA(1), 2, 2) = \"XYZ\"", "Module1.GA(1)", 0, "aXYdef")]
    [InlineData("LSet Module1.GA(1) = \"xy\"", "Module1.GA(1)", 0, "xy    ")]
    [InlineData("Mid(e, 2, 2) = \"XYZ\"", "e", 5, "")]
    [InlineData("Mid$(e, 3) = \"WXYZQ\"", "e", 5, "")]
    [InlineData("LSet e = \"xy\"", "e", 0, "")]
    [InlineData("RSet e = \"xy\"", "e", 0, "")]
    [InlineData("Mid(v, 2, 2) = \"XYZ\"", "\"array\"", 13, "array")]
    [InlineData("Mid$(v, 3) = \"WXYZQ\"", "\"array\"", 13, "array")]
    [InlineData("LSet v = \"xy\"", "\"array\"", 13, "array")]
    [InlineData("RSet v = \"xy\"", "\"array\"", 13, "array")]
    [InlineData("Mid(sa(9), 2, 2) = \"XYZ\"", "\"-\"", 9, "-")]
    [InlineData("Mid$(sa(9), 3) = \"WXYZQ\"", "\"-\"", 9, "-")]
    [InlineData("LSet sa(9) = \"xy\"", "\"-\"", 9, "-")]
    [InlineData("RSet sa(9) = \"xy\"", "\"-\"", 9, "-")]
    [InlineData("Mid(da(9), 2, 2) = \"XYZ\"", "\"-\"", 9, "-")]
    [InlineData("Mid$(da(9), 3) = \"WXYZQ\"", "\"-\"", 9, "-")]
    [InlineData("LSet da(9) = \"xy\"", "\"-\"", 9, "-")]
    [InlineData("RSet da(9) = \"xy\"", "\"-\"", 9, "-")]
    [InlineData("Mid(sa(1), 9) = \"X\"", "sa(1)", 5, "abcdef")]
    [InlineData("Mid(sa(1), 0) = \"X\"", "sa(1)", 5, "abcdef")]
    [InlineData("Mid(sa(1), 2, -1) = \"X\"", "sa(1)", 5, "abcdef")]
    [InlineData("Mid(sa(1), 2, 0) = \"X\"", "sa(1)", 0, "abcdef")]
    [InlineData("Mid(sa(1), 2) = Null", "sa(1)", 94, "abcdef")]
    [InlineData("Mid(sa(1), 2) = \"\"", "sa(1)", 0, "abcdef")]
    [InlineData("MidB(sa(1), 3, 2) = \"X\"", "sa(1)", 0, "aXcdef")]
    [InlineData("MidB$(sa(1), 3) = \"XY\"", "sa(1)", 0, "aXYdef")]
    [InlineData("Mid(sa(1), 2.5, \"2\") = 789", "sa(1)", 0, "a78def")]
    [InlineData("LSet sa(1) = Null", "sa(1)", 94, "abcdef")]
    [InlineData("LSet sa(1) = 12.5", "sa(1)", 0, "12.5  ")]
    [InlineData("RSet sa(1) = True", "sa(1)", 0, "  True")]
    [InlineData("LSet sa(1) = #1/2/2003#", "sa(1)", 0, "02/01/")]
    [InlineData("LSet sa(1) = 70000", "sa(1)", 0, "70000 ")]
    [InlineData("RSet sa(1) = Empty", "sa(1)", 0, "      ")]
    [InlineData("LSet sa(1) = \"123456789\"", "sa(1)", 0, "123456")]
    [InlineData("RSet sa(1) = \"123456789\"", "sa(1)", 0, "123456")]
    [InlineData("LSet sa(1) = by", "sa(1)", 0, "123   ")]
    [InlineData("RSet sa(1) = sg", "sa(1)", 0, "1234.5")]
    [InlineData("LSet sa(1) = CDec(\"1.50\")", "sa(1)", 0, "1.5   ")]
    [InlineData("Mid(va(1), 9) = \"X\"", "va(1)", 5, "abcdef")]
    [InlineData("Mid(va(1), 2) = Null", "va(1)", 94, "abcdef")]
    [InlineData("LSet va(1) = Null", "va(1)", 94, "abcdef")]
    [InlineData("LSet va(1) = 12.5", "va(1)", 0, "12.5  ")]
    [InlineData("LSet va(1) = by", "va(1)", 0, "123   ")]
    [InlineData("Mid(u.fx, 9) = \"X\"", "u.fx", 5, "abcde")]
    [InlineData("Mid(u.fx, 0) = \"X\"", "u.fx", 5, "abcde")]
    [InlineData("Mid(u.fx, 2, -1) = \"X\"", "u.fx", 5, "abcde")]
    [InlineData("Mid(u.fx, 2, 0) = \"X\"", "u.fx", 0, "abcde")]
    [InlineData("Mid(u.fx, 2) = Null", "u.fx", 94, "abcde")]
    [InlineData("Mid(u.fx, 2) = \"\"", "u.fx", 0, "abcde")]
    [InlineData("MidB(u.fx, 3, 2) = \"X\"", "u.fx", 0, "aXcde")]
    [InlineData("MidB$(u.fx, 3) = \"XY\"", "u.fx", 0, "aXYde")]
    [InlineData("Mid(u.fx, 2.5, \"2\") = 789", "u.fx", 0, "a78de")]
    [InlineData("LSet u.fx = Null", "u.fx", 94, "abcde")]
    [InlineData("LSet u.fx = 12.5", "u.fx", 0, "12.5 ")]
    [InlineData("RSet u.fx = True", "u.fx", 0, " True")]
    [InlineData("LSet u.fx = #1/2/2003#", "u.fx", 0, "02/01")]
    [InlineData("LSet u.fx = 70000", "u.fx", 0, "70000")]
    [InlineData("RSet u.fx = Empty", "u.fx", 0, "     ")]
    [InlineData("LSet u.fx = \"123456789\"", "u.fx", 0, "12345")]
    [InlineData("RSet u.fx = \"123456789\"", "u.fx", 0, "12345")]
    [InlineData("LSet u.fx = by", "u.fx", 0, "123  ")]
    [InlineData("RSet u.fx = sg", "u.fx", 0, "1234.")]
    [InlineData("LSet u.fx = CDec(\"1.50\")", "u.fx", 0, "1.5  ")]
    [InlineData("Mid(ua(1).z.sa(1), 9) = \"X\"", "ua(1).z.sa(1)", 5, "abcdef")]
    [InlineData("Mid(ua(1).z.sa(1), 2) = Null", "ua(1).z.sa(1)", 94, "abcdef")]
    [InlineData("Mid(ua(1).z.sa(1), 2.5, \"2\") = 789", "ua(1).z.sa(1)", 0, "a78def")]
    [InlineData("LSet ua(1).z.sa(1) = Null", "ua(1).z.sa(1)", 94, "abcdef")]
    [InlineData("LSet ua(1).z.sa(1) = #1/2/2003#", "ua(1).z.sa(1)", 0, "02/01/")]
    [InlineData("LSet sa(1) = k", "sa(1)", 438, "abcdef")]
    [InlineData("LSet sa(1) = o", "sa(1)", 438, "abcdef")]
    [InlineData("LSet sa(1) = v", "sa(1)", 13, "abcdef")]
    [InlineData("LSet sa(1) = CVErr(5)", "sa(1)", 13, "abcdef")]
    [InlineData("Mid(sa(1), 2) = k", "sa(1)", 438, "abcdef")]
    [InlineData("Mid(sa(1), 2) = v", "sa(1)", 13, "abcdef")]
    [InlineData("Mid(sa(1), 2) = CVErr(5)", "sa(1)", 13, "abcdef")]
    [InlineData("With u\nMid(.t, 2, 2) = \"XY\"\nMid(.z.sa(1), 2, 2) = \"XY\"\nLSet .sa(1) = \"xy\"\nRSet .z.t = \"xy\"\nEnd With", "u.t & \",\" & u.z.sa(1) & \",\" & u.sa(1) & \",\" & u.z.t", 0, "aXYdef,aXYdef,xy    ,    xy")]
    [InlineData("With ua(1)\nMid(.t, 2, 2) = \"XY\"\nLSet .fx = \"xy\"\nRSet .fa(1) = \"xy\"\nEnd With", "ua(1).t & \",\" & ua(1).fx & \",\" & ua(1).fa(1)", 0, "aXYdef,xy   ,   xy")]
    [InlineData("PMid s", "s", 0, "aXYdef")]
    [InlineData("PMid sa(1)", "sa(1)", 0, "aXYdef")]
    [InlineData("PMid u.t", "u.t", 0, "aXYdef")]
    [InlineData("PLSet u.z.sa(1)", "u.z.sa(1)", 0, "xy    ")]
    [InlineData("PVMid s", "s", 0, "aXYdef")]
    [InlineData("PVMid n", "n", 13, "12345")]
    [InlineData("PVLSet n", "n", 0, "12345")]
    [InlineData("PVMid va(1)", "va(1)", 0, "aXYdef")]
    [InlineData("PVLSet sa(1)", "sa(1)", 0, "xy    ")]
    [InlineData("PVLSet l", "l", 0, "1234567")]
    [InlineData("PAMid sa", "sa(1)", 0, "aXYdef")]
    [InlineData("PALSet da", "da(1)", 0, "xy    ")]
    [InlineData("PUMid u", "u.t & u.z.sa(1)", 0, "aXYdef    xy")]
    [InlineData("PUMid ua(1)", "ua(1).t & ua(1).z.sa(1)", 0, "aXYdef    xy")]
    [InlineData("r = FMid()", "FMid()", 0, "aXYdef")]
    [InlineData("r = FLSet()", "FLSet()", 0, "xy    ")]
    [InlineData("Mid(sa(I(1)), I(2), I(3)) = T(\"4\")", "tr", 0, "1234")]
    [InlineData("Mid(s, I(2), I(3)) = T(\"4\")", "tr", 0, "234")]
    [InlineData("LSet sa(I(1)) = T(\"2\")", "tr", 0, "21")]
    [InlineData("Mid(sa(9), I(2), I(3)) = T(\"4\")", "tr", 9, "")]
    [InlineData("LSet sa(9) = T(\"2\")", "tr", 9, "2")]
    [InlineData("Mid(sa(1), I(0), I(3)) = T(\"4\")", "tr", 5, "034")]
    [InlineData("Mid(sa(1), 1 / 0, I(3)) = T(\"4\")", "tr & Err.Number", 11, "0")]
    [InlineData("LSet two(I(1), I(0)) = T(\"2\")", "tr", 0, "210")]
    [InlineData("va(1) = 12345\nMid(va(1), 2, 1) = \"9\"", "va(1)", 0, "19345")]
    [InlineData("va(1) = 12345\nLSet va(1) = \"9\"", "va(1)", 0, "9    ")]
    [InlineData("va(1) = Null\nMid(va(1), 1, 1) = \"9\"", "va(1)", 94, "Null")]
    [InlineData("va(1) = Null\nLSet va(1) = \"9\"", "va(1)", 94, "Null")]
    [InlineData("va(1) = Empty\nLSet va(1) = \"9\"", "va(1)", 0, "")]
    [InlineData("va(1) = Empty\nMid(va(1), 1) = \"9\"", "va(1)", 5, "")]
    [InlineData("v = Null\nLSet v = \"9\"", "v", 94, "Null")]
    [InlineData("v = Empty\nLSet v = \"9\"", "v", 0, "")]
    [InlineData("v = 1.5\nLSet v = \"9\"", "v", 0, "9  ")]
    [InlineData("v = True\nRSet v = \"9\"", "v", 0, "   9")]
    [InlineData("v = #1/2/2003#\nLSet v = \"9\"", "v", 0, "9         ")]
    [InlineData("Set v = k\nLSet v = \"9\"", "TypeName(v)", 438, "Class1")]
    [InlineData("Set v = Nothing\nLSet v = \"9\"", "TypeName(v)", 91, "Nothing")]
    [InlineData("Set v = k\nMid(v, 1) = \"9\"", "TypeName(v)", 438, "Class1")]
    [InlineData("v = CVErr(5)\nLSet v = \"9\"", "CStr(v)", 13, "Error 5")]
    [InlineData("v = CDec(\"1.50\")\nLSet v = \"9\"", "v", 0, "9  ")]
    [InlineData("v = 70000\nLSet v = \"9\"", "v", 0, "9    ")]
    [InlineData("v = by\nLSet v = \"9\"", "v", 0, "9  ")]
    [InlineData("ReDim da(0 To 0)\nErase da\nMid(da(1), 1) = \"x\"", "\"-\"", 9, "-")]
    [InlineData("Erase da\nLSet da(1) = \"x\"", "\"-\"", 9, "-")]
    [InlineData("u.t = \"\"\nLSet u.t = \"abc\"", "u.t", 0, "")]
    [InlineData("sa(1) = \"\"\nMid(sa(1), 1) = \"x\"", "sa(1)", 5, "")]
    [InlineData("LSet ua(0) = ua(1)", "ua(0).t", 0, "abcdef")]
    [InlineData("LSet u.z = ua(1).z", "u.z.t", 0, "abcdef")]
    [InlineData("Mid(sa(1), 1) = Mid(sa(1), 2)", "sa(1)", 0, "bcdeff")]
    [InlineData("LSet sa(1) = Mid$(sa(1), 3)", "sa(1)", 0, "cdef  ")]
    public async Task The_target_is_written_as_VB6_writes_it(string statement, string shown, int error, string text)
    {
        // VB6 was measured on an en-GB machine, and some rows write a date.
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await RunRow("On Error Resume Next\n" + statement,
            $"er = Err.Number\nOn Error GoTo 0\nIf IsNull({shown}) Then Debug.Print er & \" Null\" Else Debug.Print er & \" \" & {shown}");

        AssertDebugLog([new Vb6Value($"{error} {text}")]);
    }

    // VB6's compile error of that text, which here ends the program as the statement runs.
    [Theory]
    [InlineData("Mid(n, 2, 2) = \"XYZ\"", "Type mismatch")]
    [InlineData("LSet n = \"xy\"", "LSet allowed only on strings and user-defined types")]
    [InlineData("RSet n = \"xy\"", "RSet allowed only on strings")]
    [InlineData("Mid(cu, 2, 2) = \"XYZ\"", "Type mismatch")]
    [InlineData("LSet ia(1) = \"xy\"", "LSet allowed only on strings and user-defined types")]
    [InlineData("RSet ia(1) = \"xy\"", "RSet allowed only on strings")]
    [InlineData("LSet u.n = \"xy\"", "LSet allowed only on strings and user-defined types")]
    [InlineData("Mid(KC, 2, 2) = \"XYZ\"", "Variable required - can't assign to this expression")]
    [InlineData("LSet KC = \"xy\"", "Variable required - can't assign to this expression")]
    [InlineData("Mid(FS, 2, 2) = \"XYZ\"", "Variable required - can't assign to this expression")]
    [InlineData("Mid(k.F, 2, 2) = \"XYZ\"", "Variable required - can't assign to this expression")]
    [InlineData("LSet k.F = \"xy\"", "Variable required - can't assign to this expression")]
    [InlineData("RSet k.F = \"xy\"", "Variable required - can't assign to this expression")]
    [InlineData("Mid(k.P, 2, 2) = \"XYZ\"", "Variable required - can't assign to this expression")]
    [InlineData("Mid(o.F, 2, 2) = \"XYZ\"", "Variable required - can't assign to this expression")]
    [InlineData("Mid(col(1), 2, 2) = \"XYZ\"", "Variable required - can't assign to this expression")]
    [InlineData("LSet col(1) = \"xy\"", "Variable required - can't assign to this expression")]
    [InlineData("Mid(u, 2, 2) = \"XYZ\"", "Type mismatch")]
    [InlineData("LSet u = \"xy\"", "Type mismatch")]
    [InlineData("RSet u = \"xy\"", "RSet allowed only on strings")]
    [InlineData("Mid(sa, 2, 2) = \"XYZ\"", "Type mismatch")]
    [InlineData("LSet sa = \"xy\"", "LSet allowed only on strings and user-defined types")]
    [InlineData("LSet sa(1) = Nothing", "Invalid use of object")]
    [InlineData("LSet sa(1) = sa", "Type mismatch")]
    [InlineData("LSet sa(1) = u", "Type mismatch")]
    [InlineData("RSet ua(0) = ua(1)", "RSet allowed only on strings")]
    [InlineData("LSet u = \"abc\"", "Type mismatch")]
    [InlineData("Mid(s) = \"XY\"", "Syntax error")]
    [InlineData("Mid(s, 2, 2, 1) = \"XY\"", "Syntax error")]
    [InlineData("Mid(s, , 2) = \"XY\"", "Syntax error")]
    [InlineData("Mid(s, 2, ) = \"XY\"", "Syntax error")]
    public async Task What_VB6_wont_compile_is_refused_with_its_message(string statement, string message)
    {
        var run = () => RunRow("On Error Resume Next\n" + statement, "Debug.Print \"went on\"");

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain(message);
        AssertDebugLog([]);
    }

    // A Variant parameter given a number's variable shares it. Mid is refused, and LSet and RSet do nothing and say nothing.
    [Theory]
    [InlineData("n", "13 12345 0 12345 0 12345")]
    [InlineData("l", "13 1234567 0 1234567 0 1234567")]
    [InlineData("b", "13 True 0 True 0 True")]
    [InlineData("ia(1)", "13 12345 0 12345 0 12345")]
    [InlineData("s", "0 9bcdef 0 xy     0     xy")]
    [InlineData("u.t", "0 9bcdef 0 xy     0     xy")]
    [InlineData("va(1)", "0 9bcdef 0 xy     0     xy")]
    public async Task A_Variant_parameter_writes_to_the_text_it_was_given_and_no_number(string given, string expected)
    {
        await RunClasses("Dim log As String\n" + Module + """
            Sub DoMid(v As Variant)
            On Error Resume Next
            Mid(v, 1, 1) = "9"
            log = Err.Number & " " & v
            End Sub
            Sub DoLeft(v As Variant)
            On Error Resume Next
            LSet v = "xy"
            log = log & " " & Err.Number & " " & v
            End Sub
            Sub DoRight(v As Variant)
            On Error Resume Next
            RSet v = "xy"
            log = log & " " & Err.Number & " " & v
            End Sub

            """ + Setup + $"DoMid {given}\nDoLeft {given}\nDoRight {given}\nDebug.Print log\n", ("Class1", Box));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // Mid makes text of what a Variant holds before it looks at the rest.
    [Theory]
    [InlineData("Mid(v, 90) = \"x\"", "5 String 12345")]
    [InlineData("Mid(v, 1, -1) = \"x\"", "5 String 12345")]
    [InlineData("Mid(v, 1) = Null", "94 String 12345")]
    [InlineData("Mid(v, 1) = CVErr(5)", "13 String 12345")]
    [InlineData("LSet v = Null", "94 Integer 12345")]
    public async Task A_failed_Mid_leaves_a_Variants_number_as_text(string statement, string expected)
    {
        await RunRow("v = 12345\nOn Error Resume Next\n" + statement, "Debug.Print Err.Number & \" \" & TypeName(v) & \" \" & v");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // `Let Mid(...)` and `VBA.Mid(...)` are the function, and its result has nothing to assign to.
    [Theory]
    [InlineData("Let Mid(sa(1), 2) = \"XY\"")]
    [InlineData("VBA.Mid(sa(1), 2) = \"XY\"")]
    public async Task The_function_isnt_a_target(string statement)
    {
        await RunRow("On Error Resume Next\n" + statement, "Debug.Print Err.Number & \" \" & sa(1)");

        AssertDebugLog([new Vb6Value("424 abcdef")]);
    }

    // In its own class, a Public variable is a variable to them, where from outside it's a property.
    [Fact]
    public async Task A_class_writes_to_its_own_variables()
    {
        await RunClasses("Dim k As New Pad\nDebug.Print k.Go\n", ("Pad", """
            Public F As String
            Private mP As String
            Private mA(0 To 2) As String
            Public Function Go() As String
            mP = "abcdef": mA(1) = "abcdef": F = "abcdef"
            Mid(mP, 2, 2) = "XY"
            Mid(mA(1), 2, 2) = "XY"
            Mid(F, 2, 2) = "XY"
            Go = mP & "," & mA(1) & "," & F
            LSet mP = "xy"
            RSet mA(1) = "xy"
            LSet F = "xy"
            Go = Go & "," & mP & "," & mA(1) & "," & F
            End Function
            """));

        AssertDebugLog([new Vb6Value("aXYdef,aXYdef,aXYdef,xy    ,    xy,xy    ")]);
    }

    // vb6.exe's own log, native and p-code (#8404).
    [Fact]
    public async Task LSet_between_two_of_one_Type_lets_go_of_what_the_target_held()
    {
        await RunClasses("""
            Type Holder
                o As Object
                n As Integer
            End Type
            Sub Probe()
                Dim a As Holder, b As Holder
                Set a.o = New Noisy: a.o.Tag = "a"
                Set b.o = New Noisy: b.o.Tag = "b"
                a.n = 1: b.n = 2
                LSet a = b
                Debug.Print "copied, n " & a.n
                Debug.Print "tag " & a.o.Tag
                Set b.o = Nothing
                Debug.Print "b let go"
                Set a.o = Nothing
                Debug.Print "a let go"
            End Sub
            Probe
            """, ("Noisy", """
            Public Tag As String
            Private Sub Class_Terminate()
                Debug.Print "gone " & Tag
            End Sub
            """));

        debug.Select(line => line.Value).Should().Equal("gone a", "copied, n 2", "tag b", "b let go", "gone b", "a let go");
    }

    [Fact]
    public async Task LSet_of_a_Type_to_itself_keeps_its_object()
    {
        await RunClasses("""
            Type Holder
                o As Object
            End Type
            Sub Probe()
                Dim a As Holder
                Set a.o = New Noisy
                LSet a = a
                Debug.Print "kept " & TypeName(a.o)
            End Sub
            Probe
            """, ("Noisy", """
            Private Sub Class_Terminate()
                Debug.Print "gone"
            End Sub
            """));

        debug.Select(line => line.Value).Should().Equal("kept Noisy", "gone");
    }
}
