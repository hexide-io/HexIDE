using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 native and p-code measurements (2026-12-22): https://github.com/hexide-io/HexIDE/issues/7884
public class IndexedForTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("Dim k(2) As Integer", "k(1)", "k(1)")]
    [InlineData("Dim k(2) As Integer", "k(1)", "")]
    [InlineData("ReDim k(2) As Integer", "k(1)", "k(1)")]
    [InlineData("Dim k(2) As Variant", "k(1)", "k(1)")]
    [InlineData("Dim k(2) As Integer", "k%(1)", "k%(1)")]
    [InlineData("Dim k(2) As Integer, j As Integer", "k(1)", "k(2)")]
    [InlineData("Dim k(2) As Integer, j As Integer", "k(1)", "k(j)")]
    [InlineData("Dim k(2) As Integer", "k(1)", "k(0 + 1)")]
    public async Task Counts_in_the_header_element(string declaration, string counter, string next)
    {
        await Run($"""
            Count
            Sub Count()
                {declaration}
                For {counter} = 1 To 3
                    Debug.Print k(1)
                Next {next}
                Debug.Print CInt(k(0)), k(1), CInt(k(2))
            End Sub
            """);
        AssertIntegers(1, 2, 3, 0, 4, 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Counts_in_a_module_array_or_a_ByRef_array_parameter(bool byRef)
    {
        await Run($"""
            Private k(2) As Integer
            Count{(byRef ? " k" : "")}
            Debug.Print k(0), k(1), k(2)
            Sub Count({(byRef ? "ByRef k() As Integer" : "")})
                For k(1) = 1 To 3
                    Debug.Print k(1)
                Next k(1)
            End Sub
            """);
        AssertIntegers(1, 2, 3, 0, 4, 0);
    }

    [Fact]
    public async Task Counts_in_a_two_dimensional_array()
    {
        await Run("""
            Dim k(2, 2) As Integer
            For k(1, 2) = 1 To 3
                Debug.Print k(1, 2)
            Next k(1, 2)
            Debug.Print k(0, 2), k(1, 2), k(2, 2)
            """);
        AssertIntegers(1, 2, 3, 0, 4, 0);
    }

    [Fact]
    public async Task A_Double_element_takes_a_fractional_step()
    {
        await Run("""
            Dim k(2) As Double
            For k(1) = 1 To 2 Step 0.5
                Debug.Print k(1)
            Next
            Debug.Print k(1)
            """);
        AssertDebugLog([new(1d), new(1.5d), new(2d), new(2.5d)]);
    }

    [Fact]
    public async Task Next_reads_the_element_back_after_the_body_writes_it()
    {
        await Run("""
            Dim k(2) As Integer
            For k(1) = 1 To 3
                Debug.Print k(1)
                k(1) = k(1) + 1
            Next
            Debug.Print k(1)
            """);
        AssertIntegers(1, 3, 5);
    }

    [Theory]
    [InlineData("")]
    [InlineData("k(i)")]
    public async Task Next_steps_the_element_named_by_the_current_index(string next)
    {
        await Run($"""
            Dim k(2) As Integer, i As Integer
            i = 1
            For k(i) = 1 To 3
                Debug.Print k(i)
                i = 2
            Next {next}
            Debug.Print k(0), k(1), k(2)
            """);
        AssertIntegers(1, 1, 2, 3, 0, 1, 4);
    }

    // P-code evaluates the header index four times. Native code evaluates it eleven times.
    [Theory]
    [InlineData("")]
    [InlineData("k(ZqF())")]
    public async Task Only_the_header_and_each_Next_evaluate_the_index(string next)
    {
        await Run($"""
            Dim calls As Integer, k(2) As Integer
            For k(ZqF()) = 1 To 3
                Debug.Print k(1)
            Next {next}
            Debug.Print k(1), calls
            Function ZqF() As Integer
                calls = calls + 1
                ZqF = 1
            End Function
            """);
        AssertIntegers(1, 2, 3, 4, 4);
    }

    [Theory]
    [InlineData("Dim k(2) As Integer, m(2) As Integer\nFor k(1) = 1 To 3\nNext m(1)",
        "Invalid Next control variable reference")]
    [InlineData("Dim k(2) As Integer\nFor k(0) = 1 To 3\nFor k(1) = 1 To 3\nNext\nNext",
        "For control variable already in use")]
    [InlineData("Dim v As Variant\nv = Array(0, 0, 0)\nFor v(1) = 1 To 3\nNext",
        "Variable required - can't assign to this expression")]
    [InlineData("Dim k(2) As String\nFor k(1) = 1 To 3\nNext", "Type mismatch")]
    public async Task Invalid_counters_raise_the_measured_compile_error(string source, string message)
    {
        var run = () => Run(source);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().EndWith(message);
    }

    [Fact]
    public async Task A_bad_header_index_transfers_control_without_running_the_body()
    {
        await Run("""
            Dim k(2) As Integer
            On Error GoTo bad
            For k(5) = 1 To 3
                Debug.Print "body"
            Next
            Exit Sub
            bad:
            Debug.Print Err.Number
            """);
        AssertDebugLog([new(9L)]);
    }

    [Fact]
    public async Task Resume_Next_runs_the_body_once_and_Next_raises_subscript_out_of_range_again()
    {
        await Run("""
            Dim k(2) As Integer
            On Error Resume Next
            For k(5) = 1 To 3
                Debug.Print Err.Number
                Err.Clear
            Next
            Debug.Print Err.Number
            """);
        AssertDebugLog([new(9L), new(9L)]);
    }

    // #7884 applies the Next retry rule already pinned for plain counters by #7845.
    [Fact]
    public async Task Resume_after_a_raised_Next_retries_the_index_without_repeating_the_body()
    {
        await Run("""
            Dim k(2) As Integer, i As Integer
            i = 1
            On Error GoTo bad
            For k(i) = 1 To 3
                Debug.Print k(1)
                If k(1) = 2 Then i = 5
            Next
            Debug.Print k(1)
            Exit Sub
            bad:
            Debug.Print Err.Number
            i = 1
            Resume
            """);
        AssertDebugLog([new(1), new(2), new(9L), new(3), new(4)]);
    }

    [Fact]
    public async Task An_indexed_counter_can_use_a_With_relative_limit()
    {
        await Run("""
            Private Type Holder
                N As Integer
            End Type
            Dim h As Holder, k(2) As Integer
            h.N = 3
            With h
                For k(1) = 1 To .N
                    Debug.Print k(1)
                Next k(1)
            End With
            Debug.Print k(1)
            """);
        AssertIntegers(1, 2, 3, 4);
    }

    [Theory]
    [InlineData("c.K(1)", "")]
    [InlineData("c.K(1)", "c.K(1)")]
    [InlineData("a(1).N", "")]
    [InlineData("a(1).N", "a(1).N")]
    [InlineData("a(1).K(2)", "")]
    [InlineData("a(1).K(2)", "a(1).K(2)")]
    public async Task Counts_in_an_indexed_Type_field_path(string counter, string next)
    {
        await Run($"""
            Private Type Holder
                N As Integer
                K(2) As Integer
            End Type
            Dim c As Holder, a(2) As Holder
            For {counter} = 1 To 3
                Debug.Print {counter}
            Next {next}
            Debug.Print {counter}
            """);
        AssertIntegers(1, 2, 3, 4);
    }

    // #7884, 2026-12-23 p-code: the handler's Resume retries Next with the uninitialised loop state.
    [Theory]
    [InlineData("", 1)]
    [InlineData("k(1) = 10", 11)]
    public async Task Resume_after_a_failed_header_and_Next_retries_only_Next(string setElement, int result)
    {
        await Run($"""
            Dim i As Integer, k(2) As Integer
            i = 5
            On Error Resume Next
            For k(i) = 1 To 3
                Debug.Print "body"
                On Error GoTo fixit
            Next
            Debug.Print k(1)
            Exit Sub
            fixit:
            Debug.Print "handler"
            i = 1
            {setElement}
            Resume
            """);
        AssertDebugLog([new("body"), new("handler"), new(result)]);
    }

    [Fact]
    public async Task The_body_can_repair_the_header_index_under_Resume_Next()
    {
        await Run("""
            Dim i As Integer, k(2) As Integer
            i = 5
            On Error Resume Next
            For k(i) = 1 To 3
                Debug.Print "body"
                i = 1
            Next
            Debug.Print k(1), Err.Number
            """);
        AssertDebugLog([new("body"), new(1), new(9L)]);
    }

    [Fact]
    public async Task A_String_array_counter_reports_type_mismatch_before_checking_its_index()
    {
        var run = () => Run("""
            Dim z(2) As String
            On Error Resume Next
            For z(5) = 1 To 3
            Next
            """);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().EndWith("Type mismatch");
    }

    [Fact]
    public async Task A_list_in_a_one_line_If_ends_at_its_Else()
    {
        await Run("""
            Dim k(2) As Integer, i As Integer
            If True Then For i = 1 To 2: For k(1) = 1 To 2: Debug.Print i * 10 + k(1): Next k(1), i Else: Debug.Print 2
            """);
        AssertDebugLog([11, 12, 21, 22]);
    }

    [Theory]
    [InlineData("i", "k(1)", "k(1), i")]
    [InlineData("k(1)", "i", "i, k(1)")]
    [InlineData("m(0)", "k(1)", "k(1), m(0)")]
    [InlineData("i", "k(1)", "k(2), i")]
    [InlineData("i", "n(1, 2)", "n(1, 2), i")]
    public async Task One_Next_can_close_two_loops_with_array_counters(string outer, string inner, string next)
    {
        await Run($"""
            Dim i As Integer, k(2) As Integer, m(2) As Integer, n(2, 2) As Integer
            For {outer} = 1 To 2
                For {inner} = 1 To 2
                    Debug.Print CStr({outer}) & CStr({inner})
                Next {next}
            """);
        AssertDebugLog([new("11"), new("12"), new("21"), new("22")]);
    }

    private void AssertIntegers(params int[] values) => AssertDebugLog(values.Select(n => new Vb6Value(n)).ToList());
}
