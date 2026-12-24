using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// ReDim and Erase of a name that isn't an array (#7913). ReDim of a Long ran, and left 0 in it. VB6 SP6's answers, native and
/// p-code, are in docs/vb6-fidelity-oracle/redim-and-erase-of-what-isnt-an-array.md. A row that isn't there is reasoned from its two
/// rules: the declaration decides, and an untyped parameter stands for the caller's variable. What must go on running is in
/// <see cref="RedimThatVb6RunsTests"/>.
/// </summary>
public class RedimOfAScalarTests : BaseVBTestFixture
{
    private Task Main(string body, string declarations = "", string procedures = "") =>
        Run($"{declarations}\n{procedures}\nSub Main()\n{body}\nEnd Sub\nMain");

    [Theory]
    [InlineData("Byte")]
    [InlineData("Integer")]
    [InlineData("Long")]
    [InlineData("Single")]
    [InlineData("Double")]
    [InlineData("Currency")]
    [InlineData("Date")]
    [InlineData("Boolean")]
    [InlineData("String")]
    [InlineData("String * 5")]
    [InlineData("Object")]
    [InlineData("Collection")]
    [InlineData("New Collection")]
    [InlineData("E1")]
    [InlineData("T1")]
    public async Task ReDim_of_a_name_declared_as_anything_but_a_Variant_is_refused(string type)
    {
        var run = () => Main($"Dim n As {type}\nDebug.Print \"before\"\nReDim n(3)\nDebug.Print \"after\"",
            "Enum E1\nA1\nEnd Enum\nPrivate Type T1\nl As Long\nEnd Type");

        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*Expected array*");
        AssertDebugLog([new("before")]);
    }

    [Theory]
    [InlineData("Dim n As Long", "", "", "ReDim n(3) As Long")]
    [InlineData("Dim n As Long", "", "", "ReDim n&(3)")]
    [InlineData("Dim n As Long", "", "", "ReDim Preserve n(3)")]
    [InlineData("Static n As Long", "", "", "ReDim n(3)")]
    [InlineData("", "Dim n As Long", "", "ReDim n(3)")]
    [InlineData("", "", "Sub P(ByVal n As Long)\nReDim n(3)\nEnd Sub", "P 5")]
    [InlineData("", "", "Sub P(n As Long)\nReDim n(3)\nEnd Sub", "P 5")]
    [InlineData("", "", "Sub P(n As Object)\nReDim n(3)\nEnd Sub", "P Nothing")]
    [InlineData("", "DefLng N", "Sub P(ByVal n)\nReDim n(3)\nEnd Sub", "P 5")]
    [InlineData("", "", "Function F() As Long\nReDim F(3)\nEnd Function", "Debug.Print F()")]
    [InlineData("Dim u As T1", "Private Type T1\nl As Long\nEnd Type", "", "ReDim u.l(3)")]
    [InlineData("Dim u As T1", "Private Type T1\no As Object\nEnd Type", "", "ReDim u.o(3)")]
    [InlineData("Dim u As T1", "Private Type T1\no As New Collection\nEnd Type", "", "ReDim u.o(3)")]
    [InlineData("Dim n As New Collection", "", "", "Erase n")]
    [InlineData("Dim n As Long", "", "", "Erase n")]
    [InlineData("Dim n As String", "", "", "Erase n")]
    [InlineData("Dim n As Object", "", "", "Erase n")]
    [InlineData("", "", "Sub P(n As Long)\nErase n\nEnd Sub", "P 5")]
    [InlineData("", "", "Sub P(n As Object)\nErase n\nEnd Sub", "P Nothing")]
    public async Task However_it_is_declared_or_written(string dim, string declarations, string procedures, string statement)
    {
        var run = () => Main($"{dim}\n{statement}\nDebug.Print \"after\"", declarations, procedures);

        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*Expected array*");
        AssertDebugLog([]);
    }

    // An untyped parameter is a Variant, so this is an error as the statement runs, and the caller's variable is left alone.
    [Theory]
    [InlineData("Dim n As Long\nn = 5", "ReDim a(3)", "13 Long", "Long5")]
    [InlineData("Dim n As String\nn = \"x\"", "ReDim a(3)", "13 String", "Stringx")]
    [InlineData("Dim n As Long\nn = 5", "Erase a", "13 Long", "Long5")]
    [InlineData("Dim n As Collection", "ReDim a(3)", "13 Nothing", null)]
    public async Task Through_an_untyped_parameter_the_callers_value_stays(string dim, string statement, string inside, string? after)
    {
        await Main($"{dim}\nP n\nDebug.Print TypeName(n){(after is null ? "" : " & n")}",
            procedures: $"Sub P(a)\nOn Error Resume Next\n{statement}\nDebug.Print Err.Number & \" \" & TypeName(a)\nEnd Sub");

        AssertDebugLog([new(inside), new(after ?? "Nothing")]);
    }

    // A Type's field and an array's element keep their type through an untyped parameter as a variable does (measured).
    [Theory]
    [InlineData("Dim u As T1\nSet u.c = New Collection", "u.c", "Collection")]
    [InlineData("Dim u As T1", "u.c", "Nothing")]
    [InlineData("Dim e(1) As Collection\nSet e(0) = New Collection", "e(0)", "Collection")]
    [InlineData("Dim e(1) As Object\nSet e(0) = New Collection", "e(0)", "Collection")]
    public async Task A_typed_field_or_element_stays_so_through_an_untyped_parameter(string dim, string given, string after)
    {
        await Main($"{dim}\nOn Error Resume Next\nP {given}\nDebug.Print Err.Number & TypeName({given})",
            "Private Type T1\nc As Collection\nEnd Type", "Sub P(a)\nReDim a(3)\nEnd Sub");

        AssertDebugLog([new("13" + after)]);
    }

    [Fact]
    public async Task An_object_that_is_Nothing_stays_so_through_an_untyped_parameter()
    {
        await Main("Dim n As Object\nP n\nDebug.Print TypeName(n)",
            procedures: "Sub P(a)\nOn Error Resume Next\nReDim a(3)\nDebug.Print Err.Number & \" \" & TypeName(a)\nEnd Sub");

        AssertDebugLog([new("13 Nothing"), new("Nothing")]);
    }

    [Theory]
    [InlineData("Dim n", "ReDim n(3)", "Variant()3")]
    [InlineData("Dim n As Variant\nn = 5", "ReDim n(3)", "Variant()3")]
    [InlineData("Dim n As Variant\nn = #1/2/2003#", "ReDim n(3)", "Variant()3")]
    [InlineData("Dim n As Variant\nSet n = New Collection", "ReDim n(3)", "Variant()3")]
    [InlineData("Dim n As Variant\nn = 5", "ReDim n(3) As Long", "Long()3")]
    [InlineData("", "ReDim n(3)", "Variant()3")]
    [InlineData("Dim n() As Long", "ReDim n(3)", "Long()3")]
    public async Task A_Variant_an_array_and_a_new_name_go_on_working(string dim, string statement, string expected)
    {
        await Main($"{dim}\n{statement}\nDebug.Print TypeName(n) & UBound(n)", "Option Explicit");

        AssertDebugLog([new(expected)]);
    }

    // The way to a field may call something, and calls it once.
    [Fact]
    public async Task Of_a_field_whose_way_there_calls_a_function()
    {
        var run = () => Main("ReDim r(1)\nReDim r(F()).a(3)", "Private Type T1\na As Long\nEnd Type\nDim r() As T1", "Function F()\nDebug.Print \"F\"\nEnd Function");

        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*Expected array*");
        AssertDebugLog([new("F")]);
    }

    [Fact]
    public async Task Erase_of_a_Variant_that_holds_no_array_can_be_trapped()
    {
        await Main("Dim n As Variant\nOn Error Resume Next\nErase n\nDebug.Print Err.Number & \" \" & TypeName(n)");

        AssertDebugLog([new("13 Empty")]);
    }
}
