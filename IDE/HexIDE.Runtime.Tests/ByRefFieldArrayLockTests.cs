using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// #7944, docs/vb6-fidelity-oracle/a-udt-field-passed-byref.md, "A field of an array's element, passed ByRef, locks the array".
public class ByRefFieldArrayLockTests : BaseVBTestFixture
{
    private const string Records = """
        Private Type InnerRec
            Y As Long
        End Type
        Private Type Rec
            L As Long
            Inner As InnerRec
            A() As Long
            F(1) As Long
            B() As InnerRec
        End Type
        Private UA() As Rec

        """;

    [Theory]
    [InlineData("Touch UA(1).L", "ReDim UA(5)", "UA(1).L", "x", "10 1 1 77")]
    [InlineData("Touch UA(1).Inner.Y", "ReDim UA(5)", "UA(1).Inner.Y", "x", "10 1 1 77")]
    [InlineData("Touch UA(1).A(1)", "ReDim UA(5)", "UA(1).A(1)", "x", "10 1 1 77")]
    [InlineData("Touch UA(1).F(1)", "ReDim UA(5)", "UA(1).F(1)", "x", "10 1 1 77")]
    [InlineData("With UA(1): Touch .L: End With", "ReDim UA(5)", "UA(1).L", "x", "10 1 1 77")]
    [InlineData("Touch UA(1).L", "Erase UA", "UA(1).L", "x", "10 1 1 77")]
    [InlineData("Touch UA(1).A(1)", "ReDim UA(1).A(5)", "UA(1).A(1)", "x", "10 1 1 77")]
    [InlineData("Touch UA(1).L", "ReDim UA(1).A(5)", "UA(1).L", "x", "0 1 5 77")]
    [InlineData("Touch UA(1)", "ReDim UA(5)", "UA(1).L", "x.L", "10 1 1 77")]
    // #178, a-udt-copied-whole-and-arrays-of-a-udt.md: plain ReDim supplies fresh records with zeroed numbers.
    [InlineData("Touch (UA(1).L)", "ReDim UA(5)", "UA(1).L", "x", "0 5 0")]
    public async Task The_oracle_rows_preserve_the_bounds_and_write_where_the_path_is_locked(
        string call, string resize, string field, string parameter, string expected)
    {
        var type = parameter == "x.L" ? "Rec" : "Long";
        await Run(Records + $"""
            Private Sub Touch(ByRef x As {type})
                On Error Resume Next
                {resize}
                Debug.Print Err.Number
                {parameter} = 77
            End Sub
            Sub Main()
                ReDim UA(1)
                ReDim UA(1).A(1)
                {field} = 7
                {call}
                Debug.Print UBound(UA)
                {(call == "Touch (UA(1).L)" ? "" : "Debug.Print UBound(UA(1).A)")}
                Debug.Print {field}
            End Sub
            Main
            """);

        AssertDebugLog(expected.Split(' ').Select(value => new Vb6Value(long.Parse(value))).ToList());
    }

    [Fact]
    public async Task Every_array_on_the_way_to_a_nested_field_is_locked()
    {
        await Run(Records + """
            Private Sub Touch(ByRef x As Long)
                On Error Resume Next
                ReDim UA(1).B(5)
                Debug.Print Err.Number
                Err.Clear
                ReDim UA(5)
                Debug.Print Err.Number
                x = 77
            End Sub
            ReDim UA(1)
            ReDim UA(1).B(2)
            Touch UA(1).B(2).Y
            Debug.Print UBound(UA) & " " & UBound(UA(1).B) & " " & UA(1).B(2).Y
            """);

        AssertDebugLog([new Vb6Value(10L), new Vb6Value(10L), "1 2 77"]);
    }

    // These call-lifetime cases exercise the same lock and the oracle's successful resize after return.
    [Theory]
    [InlineData("", "0 3 77")]
    [InlineData("Exit Sub", "0 3 77")]
    [InlineData("Err.Raise 5", "5 3 77")]
    public async Task The_lock_is_released_when_the_call_ends(string exit, string expected)
    {
        await Run(Records + $"""
            Private Sub Touch(ByRef x As Long)
                On Error Resume Next
                ReDim Preserve UA(5)
                Debug.Print Err.Number & " " & UBound(UA)
                On Error GoTo 0
                x = 77
                {exit}
            End Sub
            ReDim UA(1)
            On Error Resume Next
            Touch UA(1).L
            Dim callError As Long
            callError = Err.Number
            On Error GoTo 0
            ReDim Preserve UA(3)
            Debug.Print callError & " " & UBound(UA) & " " & UA(1).L
            """);

        AssertDebugLog(["10 1", expected]);
    }

    [Fact]
    public async Task Returning_from_the_inner_call_keeps_the_outer_calls_lock()
    {
        await Run(Records + """
            Private Sub Inner(ByRef y As Long)
                y = 22
            End Sub
            Private Sub Outer(ByRef x As Long)
                Inner UA(2).L
                On Error Resume Next
                ReDim UA(5)
                Debug.Print Err.Number
                x = 77
            End Sub
            ReDim UA(2)
            Outer UA(1).L
            Debug.Print UBound(UA) & " " & UA(1).L & " " & UA(2).L
            ReDim UA(3)
            """);

        AssertDebugLog([new Vb6Value(10L), "2 77 22"]);
    }

    [Fact]
    public async Task Recursion_can_pass_on_the_same_ByRef_parameter()
    {
        await Run(Records + """
            Private Sub Recurse(ByRef x As Long, ByVal depth As Long)
                If depth > 0 Then Recurse x, depth - 1
                On Error Resume Next
                ReDim UA(5)
                Debug.Print Err.Number
                x = x + 1
            End Sub
            ReDim UA(1)
            UA(1).L = 75
            Recurse UA(1).L, 1
            Debug.Print UBound(UA) & " " & UA(1).L
            ReDim UA(3)
            """);

        AssertDebugLog([new Vb6Value(10L), new Vb6Value(10L), "1 77"]);
    }

    [Fact]
    public async Task Two_parameters_can_hold_fields_in_the_same_array()
    {
        await Run(Records + """
            Private Sub Two(ByRef x As Long, ByRef y As Long)
                On Error Resume Next
                Erase UA
                Debug.Print Err.Number
                x = 77
                y = 22
            End Sub
            ReDim UA(2)
            Two UA(1).L, UA(2).L
            Debug.Print UBound(UA) & " " & UA(1).L & " " & UA(2).L
            ReDim UA(3)
            """);

        AssertDebugLog([new Vb6Value(10L), "2 77 22"]);
    }

    [Fact]
    public async Task A_field_outside_an_array_leaves_an_unrelated_array_free()
    {
        await Run(Records + """
            Private Sub Touch(ByRef x As Long)
                ReDim UA(5)
                x = 77
            End Sub
            Dim r As Rec
            ReDim UA(1)
            Touch r.L
            Debug.Print UBound(UA) & " " & r.L
            """);

        AssertDebugLog(["5 77"]);
    }
}
