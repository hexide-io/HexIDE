using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary><c>If Not Not a Then</c>, the test for an array without elements (#8865). VB6 SP6, native and p-code alike, 2026-12-25:
/// docs/vb6-fidelity-oracle/not-on-an-array.md.</summary>
public class NotOnAnArrayTests : BaseVBTestFixture
{
    // What the five lines say of an array without elements, and of one with.
    private const string Empty = "False True True True True", Filled = "True False False False True";

    [Theory]
    [InlineData("Dim a() As Long", "", Empty)]
    [InlineData("Dim a() As Long", "ReDim a(3)", Filled)]
    [InlineData("Dim a() As Long", "ReDim a(3): Erase a", Empty)]
    [InlineData("Dim a() As Byte", "ReDim a(0)", Filled)]
    [InlineData("Dim a() As Boolean", "ReDim a(0)", Filled)]
    [InlineData("Dim a() As Double", "ReDim a(0)", Filled)]
    [InlineData("Dim a() As String", "", Empty)]
    [InlineData("Dim a() As String", "ReDim a(1)", Filled)]
    [InlineData("Dim a() As Variant", "", Empty)]
    [InlineData("Dim a() As Variant", "ReDim a(1)", Filled)]
    [InlineData("Dim a() As Object", "", Empty)]
    [InlineData("Dim a() As Object", "ReDim a(1)", Filled)]
    [InlineData("Dim a() As Rec", "", Empty)]
    [InlineData("Dim a() As Rec", "ReDim a(1)", Filled)]
    [InlineData("Dim a() As Long", "ReDim a(1, 2)", Filled)]
    [InlineData("Dim a(3) As Long", "", Filled)]
    [InlineData("Dim a(3) As Long", "Erase a", Filled)]
    public async Task Not_tells_whether_an_array_has_elements(string declare, string fill, string expected)
    {
        await Run($"""
            Private Type Rec
                N As Long
            End Type
            Go
            Sub Go()
                {declare}
                Dim r As String
                {fill}
                If Not Not a Then r = "True" Else r = "False"
                r = r & " " & ((Not Not a) = 0) & " " & ((Not a) = -1) & " " & ((Not a) = True)
                If Not a Then r = r & " True" Else r = r & " False"
                Debug.Print r
                Debug.Print TypeName(Not a) & " " & (CLng(Not Not a) = 0)
            End Sub
            """);

        AssertDebugLog([new Vb6Value(expected), new Vb6Value(expected == Empty ? "Long True" : "Long False")]);
    }

    [Fact]
    public async Task An_array_in_a_Variant_is_a_type_mismatch()
    {
        await Run("""
            Go
            Sub Go()
                Dim a(1) As Long, v As Variant, r As Variant
                If Not Not v Then Debug.Print "filled" Else Debug.Print "empty"
                v = a
                On Error Resume Next
                r = Not v
                Debug.Print CStr(Err.Number)
            End Sub
            """);

        AssertDebugLog([new Vb6Value("empty"), new Vb6Value("13")]);
    }
}
