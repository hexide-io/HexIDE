using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// ReDims that VB6 runs, each through a name whose slot could be taken for a scalar's (#7913). A check that refuses a ReDim of a Long
/// must let every one of these through. The rules are VB6 SP6's, in docs/vb6-fidelity-oracle/redim-and-erase-of-what-isnt-an-array.md:
/// the declaration decides, and an untyped parameter stands for the caller's variable. Most of these rows are reasoned from them.
/// </summary>
public class RedimThatVb6RunsTests : BaseVBTestFixture
{
    private Task Main(string declarations, string procedures, string body) =>
        Run($"{declarations}\n{procedures}\nSub Main()\n{body}\nEnd Sub\nMain");

    private const string Size = "Sub P(a)\nReDim a(3)\na(3) = 7\nEnd Sub\n";

    [Theory]
    // A Variant, wherever it's declared and whatever it held.
    [InlineData("", "Dim v\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("", "Dim v As Variant\nv = 5\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("", "Dim v As Variant\nv = \"x\"\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("", "Dim v As Variant\nSet v = New Collection\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("", "Dim v As Variant\nSet v = Nothing\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("", "Dim v As Variant\nv = Null\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("Dim v", "v = 5\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("Public v As Variant", "v = 5\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("Global v", "v = 5\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("DefVar V", "Dim v\nv = 5\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("", "Static v\nv = 5\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("", "v = 5\nReDim v(3)\nDebug.Print TypeName(v)")]
    [InlineData("", "Dim v As Variant\nFor Each v In Array(1)\nReDim v(3)\nDebug.Print TypeName(v)\nNext")]
    // One given to an untyped parameter.
    [InlineData("", "Dim v\nv = 5\nP v\nDebug.Print TypeName(v)")]
    [InlineData("Public v", "v = 5\nP v\nDebug.Print TypeName(v)")]
    [InlineData("", "Dim v(1)\nv(0) = 5\nP v(0)\nDebug.Print TypeName(v(0))")]
    [InlineData("Private Type T1\nv As Variant\nEnd Type", "Dim u As T1\nu.v = 5\nP u.v\nDebug.Print TypeName(u.v)")]
    [InlineData("", "Dim v As Variant\nv = Array(1, 2)\nP v(0)\nDebug.Print TypeName(v(0))")]
    // Nothing of the caller's is behind this one.
    [InlineData("", "Dim n As Long\nn = 5\nP (n)\nP 5\nDebug.Print \"Variant()\"")]
    public async Task Of_a_Variant(string declarations, string body)
    {
        await Main(declarations, Size, body);

        AssertDebugLog([new("Variant()")]);
    }

    [Theory]
    [InlineData("Sub S(ByVal a)", "S 5")]
    [InlineData("Sub S(Optional a)", "S")]
    [InlineData("Sub S(Optional a)", "S 5")]
    [InlineData("Sub S(Optional ByVal a As Variant = 5)", "S")]
    [InlineData("Sub S(ParamArray b())\nDim a\na = b(0)", "S 5")]
    [InlineData("Function S(a)", "Dim v\nv = 5\nCall S(v)")]
    public async Task Of_a_Variant_parameter(string header, string call)
    {
        await Main("", $"{header}\nReDim a(3)\nDebug.Print TypeName(a)\nEnd {header.Split(' ')[0]}", call);

        AssertDebugLog([new("Variant()")]);
    }

    // An object in a Variant, or handed straight to a Variant parameter, gives way to the array (measured, #7913).
    [Theory]
    [InlineData("(ByVal a)", "Dim v\nSet v = New Collection\nS v")]
    [InlineData("(ByVal a)", "Dim c As Collection\nSet c = New Collection\nS c")]
    [InlineData("(ByVal a As Variant)", "Dim c As Collection\nSet c = New Collection\nS c")]
    [InlineData("(Optional a)", "Dim v\nSet v = New Collection\nS v")]
    [InlineData("(Optional a)", "S New Collection")]
    [InlineData("(a)", "Dim v\nSet v = New Collection\nS v")]
    [InlineData("(a)", "Dim v(1)\nSet v(0) = New Collection\nS v(0)")]
    [InlineData("(a)", "S New Collection")]
    [InlineData("(a)", "S Nothing")]
    [InlineData("(a)", "S FO()")]
    [InlineData("(a)", "S FC()")]
    [InlineData("(a)", "S FV()")]
    [InlineData("(a)", "Dim u As T1\nSet u.v = New Collection\nS u.v")]
    [InlineData("(a)", "S PC")]
    [InlineData("(a)", "S PV")]
    [InlineData("(a)", "Dim d As New Collection\nd.Add New Collection\nS d(1)")]
    [InlineData("(a)", "Dim v\nv = Array(New Collection)\nS v(0)")]
    public async Task Of_a_Variant_parameter_that_holds_an_object(string parameters, string call)
    {
        const string functions = "Function FO() As Object\nSet FO = New Collection\nEnd Function\n"
            + "Function FC() As Collection\nSet FC = New Collection\nEnd Function\n"
            + "Function FV()\nSet FV = New Collection\nEnd Function\n"
            + "Property Get PC() As Collection\nSet PC = New Collection\nEnd Property\n"
            + "Property Get PV()\nSet PV = New Collection\nEnd Property\n";
        await Main("Private Type T1\nv As Variant\nEnd Type", $"{functions}Sub S{parameters}\nReDim a(3)\nDebug.Print TypeName(a)\nEnd Sub", call);

        AssertDebugLog([new("Variant()")]);
    }

    // A Variant holds a Type's value when a public class declares the Type. The declaration decides here as for the rest (reasoned, not
    // measured), and a name declared as the Type is refused.
    [Fact]
    public async Task Of_a_Variant_that_holds_a_Type()
    {
        await Main("Public Type T1\nn As Long\nEnd Type", "", "Dim u As T1, v\nv = u\nReDim v(3)\nDebug.Print TypeName(v)");

        AssertDebugLog([new("Variant()")]);
    }

    // Before a function returns, its own name is storage like any other's.
    [Theory]
    [InlineData("Function F() As Variant", "F = 5\nP F")]
    [InlineData("Function F()", "F = 5\nP F")]
    [InlineData("Function F()", "P F")]
    [InlineData("Function F()", "Set F = New Collection\nP F")]
    [InlineData("Property Get F() As Variant", "F = 5\nP F")]
    [InlineData("Function F()", "Dim v\nReDim v(3)\nF = v")]
    public async Task Of_a_functions_Variant_result(string header, string body)
    {
        await Main("", $"{Size}{header}\n{body}\nEnd {header.Split(' ')[0]}", "Debug.Print TypeName(F)");

        AssertDebugLog([new("Variant()")]);
    }

    // What the name holds before the ReDim is one Enum value or one Type, not an array of them.
    [Theory]
    [InlineData("Long", "F(2) = 7", "a(2)")]
    [InlineData("String", "F(2) = \"7\"", "a(2)")]
    [InlineData("Object", "Set F(2) = Nothing", "7")]
    [InlineData("E1", "F(2) = 7", "a(2)")]
    // `F(2).l = 7` here is VB6's compile error (measured, #8914).
    [InlineData("T1", "", "7 + a(2).l")]
    public async Task Of_the_array_a_function_returns(string type, string set, string read)
    {
        await Main("Private Enum E1\nA1\nEnd Enum\nPrivate Type T1\nl As Long\nEnd Type",
            $"Private Function F() As {type}()\nReDim F(3) As {type}\n{set}\nEnd Function",
            $"Dim a() As {type}\na = F()\nDebug.Print UBound(a) & \" \" & {read}");

        AssertDebugLog([new("3 7")]);
    }

    // The way to a field may call something, and calls it once.
    [Fact]
    public async Task Of_an_array_field_whose_way_there_calls_a_function()
    {
        await Main("Private Type T1\na() As Long\nEnd Type\nDim r() As T1\nDim n", "Function F()\nF = n\nn = n + 1\nEnd Function",
            "ReDim r(1)\nReDim r(F()).a(3)\nDebug.Print n & \" \" & UBound(r(0).a)");

        AssertDebugLog([new("1 3")]);
    }

    [Theory]
    [InlineData("Dim a() As Long", "ReDim a(3)")]
    [InlineData("Dim a() As Long\nReDim a(1)", "ReDim Preserve a(3)")]
    [InlineData("Dim a() As Long\nReDim a(1)", "ReDim a(3) As Long")]
    [InlineData("", "ReDim a(3) As Long")]
    [InlineData("Dim a As Variant\nReDim a(1) As Long", "ReDim Preserve a(3)")]
    public async Task Of_an_array(string dim, string statement)
    {
        await Main("Option Explicit", "", $"{dim}\n{statement}\nDebug.Print TypeName(a) & UBound(a)");

        AssertDebugLog([new("Long()3")]);
    }

    [Theory]
    [InlineData("Public V", "ReDim V(3)")]
    [InlineData("Public V As Variant", "V = 5\nReDim V(3)")]
    [InlineData("Private W\nPublic Property Get V()\nV = W\nEnd Property", "W = 5\nReDim W(3)")]
    [InlineData("Private W\nPublic Property Get V()\nV = W\nEnd Property", "W = 5\nP W")]
    public async Task Of_a_classs_own_Variant(string declarations, string body)
    {
        await RunClasses("Sub Main()\nDim k As New C1\nk.Resize\nDebug.Print TypeName(k.V)\nEnd Sub\nMain",
            ("C1", $"{declarations}\nPrivate {Size}Public Sub Resize()\n{body}\nEnd Sub"));

        AssertDebugLog([new("Variant()")]);
    }
}
