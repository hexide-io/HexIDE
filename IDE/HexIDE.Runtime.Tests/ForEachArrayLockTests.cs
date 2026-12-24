namespace HexIDE.Runtime.Tests;

/// <summary>Array locking measured in #1460 (en-GB, native and p-code); release is the loop's lifetime requirement.</summary>
public class ForEachArrayLockTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("ReDim a(6)", "Long", 2)]
    [InlineData("ReDim Preserve a(5)", "Long", 2)]
    [InlineData("Erase a", "Variant", 1)]
    public async Task Mutation_raises_10_and_keeps_bounds(string mutation, string type, int upper)
    {
        await Run($"""
            Dim a() As {type}, x As Variant
            ReDim a({upper})
            On Error Resume Next
            For Each x In a
                {mutation}
                Exit For
            Next
            Debug.Print CStr(Err.Number)
            Debug.Print CStr(LBound(a)) & ":" & CStr(UBound(a))
            """);
        AssertDebugLog(["10", $"0:{upper}"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Exit For")]
    [InlineData("GoTo done")]
    public async Task Leaving_loop_releases_array(string leave)
    {
        await Run($"""
            Dim a() As Long, x As Variant
            ReDim a(2)
            For Each x In a
                {leave}
            Next
            done:
            On Error Resume Next
            ReDim a(6)
            Debug.Print CStr(Err.Number) & ":" & CStr(UBound(a))
            """);
        AssertDebugLog(["0:6"]);
    }

    [Theory]
    [InlineData("Sub", "Exit Sub")]
    [InlineData("Function", "Exit Function")]
    [InlineData("Sub", "Err.Raise 5")]
    public async Task Leaving_procedure_releases_array(string kind, string leave)
    {
        await Run($"""
            Dim a() As Long
            Private {kind} Walk()
                Dim x As Variant
                For Each x In a
                    {leave}
                Next
            End {kind}
            ReDim a(2)
            On Error Resume Next
            Walk
            Err.Clear
            ReDim a(6)
            Debug.Print CStr(Err.Number) & ":" & CStr(UBound(a))
            """);
        AssertDebugLog(["0:6"]);
    }

    // Assignment rows measured in VB6 SP6, native and p-code, in https://github.com/hexide-io/HexIDE/issues/7998.
    [Theory]
    [InlineData("", "a = b")]
    [InlineData("For Each y In a: Next", "a = b")]
    [InlineData("", "Give a, b")]
    public async Task Assigning_locked_array_raises_10_and_keeps_bounds_and_elements(string beforeAssignment, string assignment)
    {
        await Run($"""
            Private Sub Give(ByRef p() As Long, ByRef w() As Long)
                p = w
            End Sub

            Dim a() As Long, b() As Long, x As Variant, y As Variant
            ReDim a(1 To 2)
            ReDim b(1 To 3)
            a(1) = 1
            a(2) = 2
            b(1) = 7
            On Error Resume Next
            For Each x In a
                {beforeAssignment}
                {assignment}
                Debug.Print CStr(Err.Number) & ":" & CStr(x)
                Err.Clear
            Next
            On Error GoTo 0
            Debug.Print CStr(LBound(a)) & ":" & CStr(UBound(a))
            Debug.Print CStr(a(1)) & ":" & CStr(a(2))
            """);
        AssertDebugLog(["10:1", "10:2", "1:2", "1:2"]);
    }

    [Theory]
    [InlineData("v = Array(7)")]
    [InlineData("v = 5")]
    [InlineData("v = Empty")]
    [InlineData("Set v = Nothing")]
    public async Task Replacing_locked_variant_array_raises_10_and_keeps_elements(string assignment)
    {
        await Run($"""
            Dim v As Variant, x As Variant
            v = Array(1, 2)
            On Error Resume Next
            For Each x In v
                {assignment}
                Debug.Print CStr(Err.Number) & ":" & CStr(x)
                Err.Clear
            Next
            On Error GoTo 0
            If IsArray(v) Then
                For Each x In v
                    Debug.Print CStr(x)
                Next
            End If
            """);
        AssertDebugLog(["10:1", "10:2", "1", "2"]);
    }

    [Fact]
    public async Task Called_procedure_cannot_replace_locked_module_array()
    {
        await Run("""
            Private a() As Long
            Private Sub ReplaceArray()
                Dim b() As Long
                ReDim b(1 To 3)
                b(1) = 7
                a = b
            End Sub

            Dim x As Variant
            ReDim a(1 To 2)
            a(1) = 1
            a(2) = 2
            On Error Resume Next
            For Each x In a
                ReplaceArray
                Debug.Print CStr(Err.Number) & ":" & CStr(x)
                Err.Clear
            Next
            On Error GoTo 0
            Debug.Print CStr(LBound(a)) & ":" & CStr(UBound(a))
            Debug.Print CStr(a(1)) & ":" & CStr(a(2))
            """);
        AssertDebugLog(["10:1", "10:2", "1:2", "1:2"]);
    }

    [Theory]
    [InlineData("r.D = b", "10", "1:2")]
    [InlineData("r = r2", "0", "7:8")]
    public async Task Array_field_is_locked_during_enumeration(string assignment, string error, string elements)
    {
        await Run($"""
            Private Type Record
                D() As Long
            End Type

            Dim r As Record, r2 As Record, b() As Long, x As Variant
            ReDim r.D(1)
            ReDim r2.D(1)
            ReDim b(1)
            r.D(0) = 1
            r.D(1) = 2
            r2.D(0) = 7
            r2.D(1) = 8
            b(0) = 9
            b(1) = 10
            On Error Resume Next
            For Each x In r.D
                {assignment}
                Debug.Print CStr(Err.Number)
                Exit For
            Next
            On Error GoTo 0
            Debug.Print CStr(r.D(0)) & ":" & CStr(r.D(1))
            """);
        AssertDebugLog([error, elements]);
    }

    [Fact]
    public async Task Array_element_store_is_visible_to_next_iteration()
    {
        await Run("""
            Dim a() As Long, x As Variant
            ReDim a(1)
            a(0) = 1
            a(1) = 2
            For Each x In a
                Debug.Print CStr(x)
                a(1) = 5
            Next
            Debug.Print CStr(a(1))
            """);
        AssertDebugLog(["1", "5", "5"]);
    }

    [Fact]
    public async Task Variant_array_element_can_be_written_and_read_inside_loop()
    {
        await Run("""
            Dim v As Variant, x As Variant
            v = Array(1, 2)
            For Each x In v
                v(0) = 5
                Debug.Print CStr(x) & ":" & CStr(v(0))
            Next
            """);
        AssertDebugLog(["1:5", "2:5"]);
    }

    [Fact]
    public async Task Loop_variable_can_be_assigned_without_changing_array()
    {
        await Run("""
            Dim a() As Long, x As Variant
            ReDim a(1)
            a(0) = 1
            a(1) = 2
            For Each x In a
                Debug.Print CStr(x)
                x = 9
                Debug.Print CStr(x)
            Next
            Debug.Print CStr(a(0)) & ":" & CStr(a(1))
            """);
        AssertDebugLog(["1", "9", "2", "9", "1:2"]);
    }

    [Theory]
    [InlineData("c = b", "c", "7")]
    [InlineData("b = a", "b", "1")]
    public async Task Copying_into_another_array_is_allowed(string assignment, string target, string first)
    {
        await Run($"""
            Dim a() As Long, b() As Long, c() As Long, x As Variant
            ReDim a(1)
            ReDim b(0)
            a(0) = 1
            b(0) = 7
            For Each x In a
                {assignment}
                Debug.Print CStr({target}(0))
            Next
            """);
        AssertDebugLog([first, first]);
    }

    [Theory]
    [InlineData("a = b", "", "")]
    [InlineData("", "", "a = b")]
    [InlineData("", "Exit For", "a = b")]
    public async Task Assignment_works_outside_loop(string before, string leave, string after)
    {
        await Run($"""
            Dim a() As Long, b() As Long, x As Variant
            ReDim a(0)
            ReDim b(1)
            b(1) = 7
            {before}
            For Each x In a
                {leave}
            Next
            {after}
            Debug.Print CStr(UBound(a)) & ":" & CStr(a(1))
            """);
        AssertDebugLog(["1:7"]);
    }

    [Theory]
    [InlineData("Exit Sub", "0")]
    [InlineData("Err.Raise 5", "5")]
    public async Task Assignment_works_after_procedure_leaves_loop(string leave, string error)
    {
        await Run($"""
            Private a() As Long
            Private Sub Walk()
                Dim x As Variant
                For Each x In a
                    {leave}
                Next
            End Sub

            Dim b() As Long
            ReDim a(0)
            ReDim b(1)
            b(1) = 7
            On Error Resume Next
            Walk
            Debug.Print CStr(Err.Number)
            On Error GoTo 0
            a = b
            Debug.Print CStr(UBound(a)) & ":" & CStr(a(1))
            """);
        AssertDebugLog([error, "1:7"]);
    }
}
