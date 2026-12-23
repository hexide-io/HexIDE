using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// #8045, measured in VB6 SP6 native and p-code on 2026-12-23.
public class ByRefArrayFieldTests : BaseVBTestFixture
{
    private const string Records = """
        Private Type Inner
            D() As Long
        End Type
        Private Type Rec
            D() As Long
            F(2) As Long
            N As Inner
        End Type
        Private R As Rec

        """;

    private const string Grow = """
        Sub Grow(a() As Long)
            ReDim Preserve a(2)
            a(1) = 5
        End Sub

        """;

    [Theory]
    [InlineData("R.D", "Grow R.D")]
    [InlineData("R.D", "Grow R.D()")]
    [InlineData("R.D", "Call Grow(R.D)")]
    [InlineData("R.D", "result = GrowFunction(R.D)")]
    [InlineData("R.D", "Forward R.D")]
    [InlineData("R.D", "ThroughRecord R")]
    [InlineData("R.D", "With R\n    Grow .D\nEnd With")]
    [InlineData("R.N.D", "Grow R.N.D")]
    [InlineData("U(1).D", "Grow U(1).D")]
    public async Task Grow_updates_the_fields_bounds_and_element(string field, string call)
    {
        await Run(Records + Grow + $"""
            Function GrowFunction(a() As Long) As Long
                ReDim Preserve a(2)
                a(1) = 5
            End Function
            Sub Forward(a() As Long)
                Grow a
            End Sub
            Sub ThroughRecord(x As Rec)
                Grow x.D
            End Sub
            Sub Main()
                Dim U(1) As Rec, result As Long
                ReDim {field}(1)
                {call}
                Debug.Print LBound({field}) & " " & UBound({field}) & " " & {field}(1)
            End Sub
            Main
            """);

        AssertDebugLog(["0 2 5"]);
    }

    [Theory]
    [InlineData("Grower")]
    [InlineData("Object")]
    public async Task A_class_method_shares_the_array_field(string receiverType)
    {
        await RunClasses(Records + $"""
            Sub Main()
                Dim c As {receiverType}
                Set c = New Grower
                ReDim R.D(1)
                c.Grow R.D
                Debug.Print LBound(R.D) & " " & UBound(R.D) & " " & R.D(1)
            End Sub
            Main
            """, ("Grower", "Public " + Grow));

        AssertDebugLog(["0 2 5"]);
    }

    [Theory]
    [InlineData("Module2.R.D")]
    [InlineData("Project1.R.D")]
    public async Task A_qualified_array_field_is_shared(string field)
    {
        await RunModules(Grow + $"""
            Sub Main()
                Module2.Prepare
                Grow {field}
                Debug.Print LBound({field}) & " " & UBound({field}) & " " & {field}(1)
            End Sub
            Main
            """, ("Module2", """
            Public Type Rec
                D() As Long
            End Type
            Public R As Rec
            Public Sub Prepare()
                ReDim R.D(1)
            End Sub
            """));

        AssertDebugLog(["0 2 5"]);
    }

    [Theory]
    [InlineData("R.F", "ReDim a(3)")]
    [InlineData("R.F", "ReDim Preserve a(3)")]
    [InlineData("f", "ReDim a(3)")] // #1459, fixed array variable control.
    public async Task A_fixed_array_rejects_resize_without_changing(string array, string resize)
    {
        await Run(Records + $"""
            Sub Resize(a() As Long)
                {resize}
            End Sub
            Sub Main()
                Dim f(2) As Long
                {array}(1) = 5
                On Error Resume Next
                Resize {array}
                Debug.Print Err.Number & " " & LBound({array}) & " " & UBound({array}) & " " & {array}(1)
            End Sub
            Main
            """);

        AssertDebugLog(["10 0 2 5"]);
    }

    [Theory]
    [InlineData("a(1) = 5", "0 5 0")]
    [InlineData("For i = LBound(a) To UBound(a)\n    a(i) = 5\nNext", "5 5 5")]
    public async Task Stores_through_a_fixed_array_parameter_reach_the_field(string store, string elements)
    {
        await Run(Records + $"""
            Sub Fill(a() As Long)
                Dim i As Long
                {store}
            End Sub
            Fill R.F
            Debug.Print LBound(R.F) & " " & UBound(R.F)
            Debug.Print R.F(0) & " " & R.F(1) & " " & R.F(2)
            """);

        AssertDebugLog(["0 2", elements]);
    }

    [Fact]
    public async Task Erase_through_the_parameter_frees_the_dynamic_field()
    {
        await Run(Records + """
            Sub Clear(a() As Long)
                Erase a
            End Sub
            ReDim R.D(1)
            R.D(1) = 5
            Clear R.D
            On Error Resume Next
            Debug.Print LBound(R.D)
            Debug.Print Err.Number
            Err.Clear
            Debug.Print UBound(R.D)
            Debug.Print Err.Number
            """);

        AssertDebugLog([new Vb6Value(9L), new Vb6Value(9L)]);
    }

    [Fact]
    public async Task Erase_through_the_parameter_resets_the_fixed_fields_elements()
    {
        await Run(Records + """
            Sub Clear(a() As Long)
                Erase a
            End Sub
            R.F(1) = 5
            Clear R.F
            Debug.Print LBound(R.F) & " " & UBound(R.F) & " " & R.F(1)
            """);

        AssertDebugLog(["0 2 0"]);
    }

    [Fact]
    public async Task Redim_through_the_parameter_allocates_an_undimensioned_field()
    {
        await Run(Records + """
            Sub Allocate(a() As Long)
                ReDim a(1 To 4)
                a(1) = 5
            End Sub
            Allocate R.D
            Debug.Print LBound(R.D) & " " & UBound(R.D) & " " & R.D(1)
            """);

        AssertDebugLog(["1 4 5"]);
    }

    [Theory]
    [InlineData("String", "\"abc\"", "abc")]
    [InlineData("String * 3", "\"abc\"", "abc")]
    [InlineData("Variant", "5", "5")]
    public async Task Other_array_types_share_their_elements(string type, string value, string expected)
    {
        await Run($"""
            Private Type Rec
                D(1) As {type}
            End Type
            Sub Fill(a() As {type})
                a(1) = {value}
            End Sub
            Dim R As Rec
            Fill R.D
            Debug.Print LBound(R.D) & " " & UBound(R.D) & " [" & R.D(1) & "]"
            """);

        AssertDebugLog([$"0 1 [{expected}]"]);
    }

    [Fact]
    public async Task Sorting_through_the_parameter_reorders_the_field()
    {
        await Run(Records + """
            Sub Sort(a() As Long)
                Dim i As Long, j As Long, t As Long
                For i = LBound(a) To UBound(a) - 1
                    For j = i + 1 To UBound(a)
                        If a(j) < a(i) Then
                            t = a(i)
                            a(i) = a(j)
                            a(j) = t
                        End If
                    Next
                Next
            End Sub
            ReDim R.D(2)
            R.D(0) = 3: R.D(1) = 1: R.D(2) = 2
            Sort R.D
            Debug.Print LBound(R.D) & " " & UBound(R.D)
            Debug.Print R.D(0) & " " & R.D(1) & " " & R.D(2)
            """);

        AssertDebugLog(["0 2", "1 2 3"]);
    }

    [Fact]
    public async Task Two_parameters_share_one_field()
    {
        await Run(Records + """
            Sub Two(a() As Long, b() As Long)
                a(1) = 5
                Debug.Print b(1)
            End Sub
            ReDim R.D(1)
            Two R.D, R.D
            Debug.Print LBound(R.D) & " " & UBound(R.D) & " " & R.D(1)
            """);

        AssertDebugLog([new Vb6Value(5L), "0 1 5"]);
    }

    [Theory]
    [InlineData("ReDim R.D(9)", "0 9 5")]
    [InlineData("R = Q", "1 3 5")]
    [InlineData("R.D = b", "1 4 5")]
    public async Task A_parameter_follows_the_field_after_its_array_changes(string replace, string expected)
    {
        await Run(Records + $"""
            Sub Rewrite(a() As Long)
                Dim Q As Rec, b(1 To 4) As Long
                ReDim Q.D(1 To 3)
                Q.D(1) = 7
                b(1) = 8
                {replace}
                a(1) = 5
            End Sub
            ReDim R.D(1)
            Rewrite R.D
            Debug.Print LBound(R.D) & " " & UBound(R.D) & " " & R.D(1)
            """);

        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task A_parameter_sees_when_the_field_is_erased()
    {
        await Run(Records + """
            Sub Rewrite(a() As Long)
                Erase R.D
                a(1) = 5
            End Sub
            ReDim R.D(1)
            On Error Resume Next
            Rewrite R.D
            Debug.Print Err.Number
            Err.Clear
            Debug.Print UBound(R.D)
            Debug.Print Err.Number
            """);

        AssertDebugLog([new Vb6Value(9L), new Vb6Value(9L)]);
    }

    [Fact]
    public async Task A_store_through_the_parameter_is_visible_through_the_field_during_the_call()
    {
        await Run(Records + """
            Sub Fill(a() As Long)
                a(1) = 5
                Debug.Print R.D(1)
            End Sub
            ReDim R.D(1)
            Fill R.D
            Debug.Print LBound(R.D) & " " & UBound(R.D) & " " & R.D(1)
            """);

        AssertDebugLog([new Vb6Value(5L), "0 1 5"]);
    }

    [Theory]
    [InlineData("a As Variant", "a(1) = 5", "0 1 5")]
    [InlineData("a As Variant", "ReDim Preserve a(2)", "0 2 0")]
    [InlineData("ByVal a As Variant", "ReDim Preserve a(2)\n    a(1) = 5", "0 1 0")]
    [InlineData("ParamArray a() As Variant", "a(0)(1) = 5", "0 1 5")]
    public async Task Existing_variant_parameter_behaviour_is_preserved(string parameter, string body, string expected)
    {
        await Run(Records + $"""
            Sub Change({parameter})
                {body}
            End Sub
            ReDim R.D(1)
            Change R.D
            Debug.Print LBound(R.D) & " " & UBound(R.D) & " " & R.D(1)
            """);

        AssertDebugLog([expected]);
    }

    // Found beside VB6 with 660 random sequences of stores, ReDims, Erases and record copies made during a call.
    [Theory]
    [InlineData("R.D", "ReDim a(2 To 4)", "0 2 4")]
    [InlineData("R.D()", "ReDim a(2 To 4)", "0 2 4")]
    [InlineData("R.D()", "a(1) = 5", "0 0 1")]
    [InlineData("R.F", "ReDim a(4 To 6)", "10 0 2")]
    [InlineData("R.F", "ReDim Preserve a(1)", "10 0 2")]
    public async Task A_Variant_parameter_shares_the_array_field_and_its_fixed_bounds(string argument, string change, string expected)
    {
        await Run(Records + $$"""
            Sub Change(a As Variant)
                On Error Resume Next
                {{change}}
                Debug.Print Err.Number & " " & LBound({{argument.TrimEnd('(', ')')}}) & " " & UBound({{argument.TrimEnd('(', ')')}})
            End Sub
            Sub Main()
                ReDim R.D(1)
                R.F(1) = 9
                Change {{argument}}
                Debug.Print R.D(LBound(R.D)) & R.D(UBound(R.D)) & R.F(1)
            End Sub
            Main
            """);

        AssertDebugLog([expected, change == "a(1) = 5" ? "059" : "009"]);
    }

    // An array that came through a Variant leaves the field the array it was declared as: its elements keep their type, one of
    // them passed ByRef still locks it, and both spellings still pass the field.
    [Theory]
    [InlineData("Store R.D, v")]
    [InlineData("R.D = v")]
    public async Task A_field_stored_from_a_Variant_is_still_its_declared_array(string store)
    {
        await Run($$"""
            Private Type Rec
                D() As Integer
            End Type
            Private R As Rec
            Sub Store(a() As Integer, v As Variant)
                a = v
            End Sub
            Sub Touch(n As Integer)
                On Error Resume Next
                n = 7
                ReDim R.D(2)
                Debug.Print Err.Number
            End Sub
            Sub Grow(a() As Integer, ByVal n As Long)
                ReDim Preserve a(n)
            End Sub
            Sub Main()
                Dim b(1) As Integer, v As Variant, product As Variant
                b(1) = 5
                v = b
                ReDim R.D(1)
                {{store}}
                Touch R.D(1)
                Debug.Print R.D(1) & " " & UBound(R.D)
                Grow R.D, 2
                Grow R.D(), 3
                Debug.Print UBound(R.D)
                On Error Resume Next
                product = R.D(1) * 7000
                Debug.Print Err.Number
            End Sub
            Main
            """);

        AssertDebugLog([new Vb6Value(10L), "7 1", new Vb6Value(3L), new Vb6Value(6L)]);
    }

    [Theory]
    [InlineData("R.D")]
    [InlineData("R.D()")]
    [InlineData("R.F()")]
    public async Task A_ParamArray_shares_the_array_field_with_or_without_parentheses(string argument)
    {
        await Run(Records + $"""
            Sub Change(ParamArray a() As Variant)
                a(0)(1) = 5
            End Sub
            ReDim R.D(1)
            Change {argument}
            Debug.Print {argument.TrimEnd('(', ')')}(1)
            """);

        AssertDebugLog([new Vb6Value(5L)]);
    }

    [Theory]
    [InlineData("Object", "Set a(1) = New Collection", "TypeName(R.D(1))", "Collection")]
    [InlineData("Inner", "a(1).N = 5", "R.D(1).N", "5")]
    public async Task Object_and_record_array_parameters_keep_sharing_the_field(string type, string store, string read, string expected)
    {
        await Run($"""
            Private Type Inner
                N As Long
            End Type
            Private Type Rec
                D() As {type}
            End Type
            Sub Fill(a() As {type})
                {store}
            End Sub
            Dim R As Rec
            ReDim R.D(1)
            Fill R.D
            Debug.Print LBound(R.D) & " " & UBound(R.D) & " " & {read}
            """);

        AssertDebugLog([$"0 1 {expected}"]);
    }

    [Fact]
    public async Task A_whole_record_passed_ByRef_can_still_write_its_array_field()
    {
        await Run(Records + """
            Sub Fill(x As Rec)
                x.D(1) = 5
            End Sub
            ReDim R.D(1)
            Fill R
            Debug.Print LBound(R.D) & " " & UBound(R.D) & " " & R.D(1)
            """);

        AssertDebugLog(["0 1 5"]);
    }

    [Fact]
    public async Task A_single_element_is_still_shared_and_locks_its_array()
    {
        await Run(Records + """
            Sub Fill(x As Long)
                x = 5
                On Error Resume Next
                ReDim R.D(2)
                Debug.Print Err.Number
            End Sub
            ReDim R.D(1)
            Fill R.D(1)
            Debug.Print LBound(R.D) & " " & UBound(R.D) & " " & R.D(1)
            """);

        AssertDebugLog([new Vb6Value(10L), "0 1 5"]);
    }

    [Theory]
    [InlineData("", "0 0 3")]
    [InlineData("Err.Raise 5", "5 0 3")]
    public async Task The_field_can_still_be_redimensioned_after_the_call(string body, string expected)
    {
        await Run(Records + $"""
            Sub Change(a() As Long)
                {body}
            End Sub
            ReDim R.D(1)
            On Error Resume Next
            Change R.D
            Dim callError As Long
            callError = Err.Number
            Err.Clear
            ReDim R.D(3)
            Debug.Print callError & " " & Err.Number & " " & UBound(R.D)
            """);

        AssertDebugLog([expected]);
    }

    // #8045's scope decision keeps HexIDE's copy for mismatched array types.
    [Theory]
    [InlineData("R.D")]
    [InlineData("d")]
    public async Task Nonmatching_array_types_keep_the_existing_copy_behaviour(string array)
    {
        await Run($"""
            Private Type Rec
                D(1) As Integer
            End Type
            Sub Fill(a() As Long)
                a(1) = 5
            End Sub
            Dim R As Rec, d(1) As Integer
            Fill {array}
            Debug.Print LBound({array}) & " " & UBound({array}) & " " & {array}(1)
            """);

        AssertDebugLog(["0 1 0"]);
    }
}
