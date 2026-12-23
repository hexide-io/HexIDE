using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Where the arrays the library makes start, against the module's <c>Option Base</c> (#7999). Measured on vb6.exe SP6,
/// native, p-code and the IDE agreeing.
/// </summary>
public class ArrayOptionBaseTests : BaseVBTestFixture
{
    private const string Bounds =
        """
        Public Function B(ByVal v As Variant) As String
            B = LBound(v) & " To " & UBound(v)
        End Function

        """;

    [Theory]
    [InlineData("Array(1, 2)", "1 To 2", "0 To 1")]
    [InlineData("Array()", "1 To 0", "0 To -1")]
    [InlineData("Array(Array(1), 2)", "1 To 2", "0 To 1")]
    [InlineData("VBA.Array(1, 2)", "0 To 1", "0 To 1")]
    [InlineData("VBA.Array()", "0 To -1", "0 To -1")]
    [InlineData("Split(\"a,b\", \",\")", "0 To 1", "0 To 1")]
    [InlineData("Split(\"\", \",\")", "0 To -1", "0 To -1")]
    [InlineData("Filter(Array(\"a\", \"b\"), \"a\")", "0 To 0", "0 To 0")]
    [InlineData("Filter(Array(\"a\", \"b\"), \"z\")", "0 To -1", "0 To -1")]
    public async Task Only_a_bare_Array_follows_Option_Base(string expression, string base1, string base0)
    {
        await Run("Option Base 1\n" + Bounds + $"Debug.Print B({expression})\n");
        await Run(Bounds + $"Debug.Print B({expression})\n");
        AssertDebugLog([base1, base0]);
    }

    [Theory]
    [InlineData("Option Base 1\n", "1 To 1")]
    [InlineData("", "0 To 0")]
    public async Task An_array_inside_one_starts_where_it_does(string option, string expected)
    {
        await Run(option + Bounds + "Dim a\na = Array(Array(1), 2)\nDebug.Print B(a(LBound(a)))\n");
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("P(1, 2)", "0 To 1")]
    [InlineData("P(1)", "0 To 0")]
    [InlineData("P()", "0 To -1")]
    public async Task A_ParamArray_starts_at_0_under_Option_Base_1(string call, string expected)
    {
        await Run("Option Base 1\nFunction P(ParamArray a()) As String\n    P = LBound(a) & \" To \" & UBound(a)\nEnd Function\n"
            + $"Debug.Print {call}\n");
        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task Each_element_is_at_the_index_the_bounds_say()
    {
        await Run("Option Base 1\nDim a\na = Array(\"x\", \"y\")\nDebug.Print a(1) & a(2)\n"
            + "On Error Resume Next\nDebug.Print a(0)\nDebug.Print Err.Number\n"
            + "a(2) = \"z\"\nDebug.Print Join(a, \"\")\n");
        AssertDebugLog(["xy", new Vb6Value(9L), "xz"]);
    }

    [Theory]
    [InlineData("Option Base 1\n", "", "1 To 2", "0 To 1")]
    [InlineData("", "Option Base 1\n", "0 To 1", "1 To 2")]
    public async Task An_array_keeps_the_bounds_of_the_module_that_made_it(string mine, string theirs, string made, string returned)
    {
        await RunModules(
            mine + Bounds + "Sub Main()\n    Debug.Print B(Array(1, 2))\n    Debug.Print B(Theirs())\nEnd Sub\nMain\n",
            ("Module2", theirs + "Public Function Theirs()\n    Theirs = Array(1, 2)\nEnd Function\n"));
        AssertDebugLog([made, returned]);
    }
}
