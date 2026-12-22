using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Native and p-code relations measured in #2622; measuring PRs #2624 and #2628.
public class PointerIdentityTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("Debug.Print StrPtr(vbNullString) = 0")]
    [InlineData("Dim s As String: Debug.Print StrPtr(s) = 0")]
    [InlineData("Dim s As String: s = \"\": Debug.Print StrPtr(s) <> 0")]
    [InlineData("Dim s As String, t As String: s = \"abc\": t = s: Debug.Print StrPtr(s) <> StrPtr(t)")]
    [InlineData("Dim s As String: s = \"abc\": Debug.Print StrPtr(s) = StrPtr(s)")]
    [InlineData("Dim x As Long: Debug.Print VarPtr(x) <> 0")]
    [InlineData("Dim x As Long: Debug.Print VarPtr(x) = VarPtr(x)")]
    [InlineData("Dim x As Long, y As Long: Debug.Print VarPtr(x) <> VarPtr(y)")]
    [InlineData("Dim s As String: s = \"abc\": Debug.Print VarPtr(s) <> StrPtr(s)")]
    [InlineData("Debug.Print StrPtr(5) <> 0")]
    [InlineData("Debug.Print VarPtr(5) <> 0")]
    public async Task Measured_identity_relation(string code)
    {
        await Run(code);
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("Long", 4)]
    [InlineData("Integer", 2)]
    [InlineData("Currency", 8)]
    [InlineData("Variant", 16)]
    // #7577, SP6 native and p-code: docs/vb6-fidelity-oracle/objptr-strptr-and-varptr-by-their-relations.md.
    [InlineData("Byte", 1)]
    [InlineData("Boolean", 2)]
    [InlineData("Single", 4)]
    [InlineData("Double", 8)]
    [InlineData("Date", 8)]
    [InlineData("String", 4)]
    [InlineData("Object", 4)]
    [InlineData("Collection", 4)]
    public async Task Array_elements_have_measured_steps(string type, int step)
    {
        await Run($"Dim a(1) As {type}: Debug.Print VarPtr(a(1)) - VarPtr(a(0)) = {step}");
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("StrPtr")]
    [InlineData("VarPtr")]
    public async Task Result_is_Long(string function)
    {
        await Run($"Debug.Print TypeName({function}(5))");
        AssertDebugLog(["Long"]);
    }

    [Theory]
    [InlineData("ByRef", "VarPtr", "=")]
    [InlineData("ByVal", "VarPtr", "<>")]
    [InlineData("ByRef", "StrPtr", "=")]
    [InlineData("ByVal", "StrPtr", "<>")]
    public async Task Parameters_preserve_or_copy_identity(string passing, string function, string comparison)
    {
        await Run($"""
            Dim s As String
            s = "abc"
            Check s, {function}(s)
            Sub Check({passing} text As String, ByVal caller As Long)
                Debug.Print {function}(text) {comparison} caller
            End Sub
            """);
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("ByRef", "=")]
    [InlineData("ByVal", "<>")]
    public async Task Array_element_parameter_identity(string passing, string comparison)
    {
        await Run($"""
            Dim a(1) As Long
            Check a(1), VarPtr(a(1))
            Sub Check({passing} x As Long, ByVal caller As Long)
                Debug.Print VarPtr(x) {comparison} caller
            End Sub
            """);
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("ObjPtr()", 449L)]
    [InlineData("StrPtr()", 449L)]
    [InlineData("VarPtr()", 449L)]
    [InlineData("ObjPtr(c, c)", 450L)]
    [InlineData("StrPtr(s, s)", 450L)]
    [InlineData("VarPtr(x, x)", 450L)]
    [InlineData("StrPtr(a)", 13L)]
    [InlineData("VarPtr(a)", 13L)]
    public async Task Measured_call_errors_are_raised_at_runtime(string call, long error)
    {
        await Run($"""
            Dim c As New Collection, s As String, x As Long, a() As Long, p As Long
            On Error Resume Next
            p = {call}
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(error)]);
    }

    [Theory]
    [InlineData("5&")]
    [InlineData("5.5")]
    [InlineData("True")]
    [InlineData("d")]
    [InlineData("c")]
    [InlineData("n")]
    public async Task StrPtr_converts_measured_scalars(string operand)
    {
        await Run($"Dim d As Date, c As Currency, n As Long\nDebug.Print StrPtr({operand}) <> 0");
        AssertDebugLog([true]);
    }

    // VB6 measurements in oracle PR #7716.
    [Theory]
    [InlineData("CDate(5)", "<>")]
    [InlineData("a(0)", "<>")]
    [InlineData("vbNullString", "=")]
    public async Task StrPtr_of_measured_expressions(string operand, string comparison)
    {
        await Run($"Dim a(1) As Long: Debug.Print StrPtr({operand}) {comparison} 0");
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("Null", 94L)]
    [InlineData("CVErr(1)", 13L)]
    public async Task StrPtr_of_measured_invalid_values_raises_the_error(string operand, long error)
    {
        await Run($"Dim p As Long: On Error Resume Next: p = StrPtr({operand}): Debug.Print Err.Number");
        AssertDebugLog([new Vb6Value(error)]);
    }

    [Fact]
    public async Task StrPtr_of_Nothing_reports_invalid_use_of_object()
    {
        Func<Task> run = () => Run("Debug.Print StrPtr(Nothing)");
        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*Invalid use of object");
    }

    // An undeclared variable reads as Empty from its first use (#171, #1505).
    [Fact]
    public async Task StrPtr_of_an_implicit_Variant_is_nonzero_on_first_use()
    {
        await Run("Debug.Print StrPtr(unknownName) <> 0");
        AssertDebugLog([true]);
    }

    // VB6 measurements in oracle PR #7716.
    [Theory]
    [InlineData("Byte", "")]
    [InlineData("Byte", "1")]
    [InlineData("Integer", "")]
    [InlineData("Integer", "1")]
    [InlineData("String", "")]
    [InlineData("String", "1")]
    public async Task VarPtr_of_a_whole_array_raises_type_mismatch(string type, string bound)
    {
        await Run($"Dim a({bound}) As {type}, p As Long: On Error Resume Next: p = VarPtr(a): Debug.Print Err.Number");
        AssertDebugLog([new Vb6Value(13L)]);
    }

    [Fact]
    public async Task VarPtr_of_a_Variant_holding_an_array_names_the_Variant_slot()
    {
        await Run("Dim v As Variant, p As Long: p = VarPtr(v): v = Array(1): Debug.Print p <> 0 And p = VarPtr(v)");
        AssertDebugLog([true]);
    }

    // #2622's ByRef relation also applies across a whole-record assignment (#7577 round 2).
    [Theory]
    [InlineData("")]
    [InlineData("p = VarPtr(rec)")]
    public async Task ByRef_field_keeps_its_identity_after_whole_record_assignment(string beforeCall)
    {
        await RunProgram($"""
            Private Type T
                a As Integer
                b As Long
            End Type
            Private rec As T, other As T
            Sub Main()
                Dim p As Long
                {beforeCall}
                Check rec.b
            End Sub
            Sub Check(ByRef x As Long)
                rec = other
                Debug.Print VarPtr(x) = VarPtr(rec.b)
            End Sub
            """);
        AssertDebugLog([true]);
    }

    // #7577 round 2 reproduces round one's synthetic identity exhaustion after repeated local Type allocations.
    private const string LargeRecordLoop = """
        Private Type LargeRecord
            value As Long
            text As String * 30000
        End Type
        Sub Main()
            Dim i As Long
            For i = 1 To 36001
                Measure
            Next
            Dim m As LargeRecord
            Debug.Print VarPtr(m) <> 0
        End Sub
        Sub Measure()
            Dim m As LargeRecord, p As Long
            p = VarPtr(m)
        End Sub
        """;

    [Fact]
    public async Task Local_record_pointer_ranges_are_reclaimed_between_calls()
    {
        await RunProgram(LargeRecordLoop);
        AssertDebugLog([true]);
    }

    [Fact]
    public async Task A_later_program_can_take_a_record_pointer_after_the_loop()
    {
        var firstRun = await Record.ExceptionAsync(() => RunProgram(LargeRecordLoop));
        await RunProgram("""
            Private Type LargeRecord
                value As Long
                text As String * 30000
            End Type
            Sub Main()
                Dim m As LargeRecord
                Debug.Print VarPtr(m) <> 0
            End Sub
            """);
        firstRun.Should().BeNull();
        AssertDebugLog([true, true]);
    }

    [Fact]
    public async Task A_full_allocator_does_not_affect_a_new_program()
    {
        // Fill one run's reserved identity space without making gigabytes of VB values.
        var previousRun = new ModuleExecutionContext();
        previousRun.State.Pointers.Allocate(int.MaxValue);
        await Run("Dim n As Long: Debug.Print VarPtr(n) <> 0");
        AssertDebugLog([true]);
    }

    private Task RunProgram(string code) => new BasicInterpreter(new MockStdLib(debug),
        new ModuleExecutionContext(), new ExecutionEnvironment(), code).RunStartupSubMain();

    // #7577 measured the sum only for a declared Long; a Variant parameter has its own declared view.
    [Theory]
    [InlineData("Long")]
    [InlineData("Variant")]
    public async Task VarPtr_of_a_Variant_parameter_sum_still_refuses(string callerType)
    {
        Func<Task> run = () => Run($"""
            Dim n As {callerType}
            n = 5&
            Check n
            Sub Check(ByRef v As Variant)
                Debug.Print VarPtr(v + 1)
            End Sub
            """);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*VarPtr temporary*");
    }

    [Fact]
    public async Task StrPtr_of_a_Variant_string_preserves_its_own_buffer()
    {
        await Run("""
            Dim s As String, v As Variant
            s = "abc"
            v = s
            Debug.Print StrPtr(v) <> 0 And StrPtr(v) = StrPtr(v) And StrPtr(v) <> StrPtr(s)
            """);
        AssertDebugLog([true]);
    }

    [Fact]
    public async Task StrPtr_of_an_Empty_Variant_is_nonzero()
    {
        await Run("Dim v As Variant: Debug.Print StrPtr(v) <> 0");
        AssertDebugLog([true]);
    }

    [Fact]
    public async Task StrPtr_of_a_Null_Variant_raises_94()
    {
        await Run("Dim v As Variant, p As Long: v = Null: On Error Resume Next: p = StrPtr(v): Debug.Print Err.Number");
        AssertDebugLog([new Vb6Value(94L)]);
    }

    [Fact]
    public async Task StrPtr_of_a_fixed_length_string_is_stable_and_nonzero()
    {
        await Run("Dim s As String * 5: Debug.Print StrPtr(s) <> 0 And StrPtr(s) = StrPtr(s)");
        AssertDebugLog([true]);
    }

    [Fact]
    public async Task Type_array_elements_step_by_the_padded_size()
    {
        await Run("""
            Type T
                a As Integer
                b As Long
            End Type
            Dim a(1) As T
            Debug.Print VarPtr(a(1)) - VarPtr(a(0)) = 8
            """);
        AssertDebugLog([true]);
    }

    [Fact]
    // 4 in native code; HexIDE follows p-code (oracle PR #7716).
    public async Task Local_fixed_length_string_array_elements_are_eight_bytes_apart()
    {
        await Run("""
            Measure
            Sub Measure()
                Dim a(1) As String * 3
                Debug.Print VarPtr(a(1)) - VarPtr(a(0)) = 8
            End Sub
            """);
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("Dim m(1, 2) As Long", "m(1, 0)", "m(0, 0)", 4)]
    [InlineData("Dim m(1, 2) As Long", "m(0, 1)", "m(0, 0)", 8)]
    [InlineData("Dim m(1, 1, 1) As Integer", "m(0, 0, 1)", "m(0, 0, 0)", 8)]
    public async Task Multidimensional_arrays_vary_the_first_subscript_fastest(string declaration,
        string element, string first, int step)
    {
        await Run($"{declaration}\nDebug.Print VarPtr({element}) - VarPtr({first}) = {step}");
        AssertDebugLog([true]);
    }

    [Fact]
    public async Task ParamArray_elements_have_Variant_spacing_and_their_own_identity()
    {
        await Run("""
            Dim x As Long, y As Long
            Measure VarPtr(x), x, y
            Sub Measure(ByVal caller As Long, ParamArray a() As Variant)
                Debug.Print VarPtr(a(1)) - VarPtr(a(0)) = 16 And VarPtr(a(0)) <> caller
            End Sub
            """);
        AssertDebugLog([true]);
    }

    private const string MeasuredRecord = """
        Type T
            a As Integer
            b As Long
            c As Byte
            d As Double
            s As String * 3
            g As Integer
        End Type
        Dim t As T
        """;

    [Theory]
    [InlineData("VarPtr(t) = VarPtr(t.a)")]
    [InlineData("VarPtr(t.b) - VarPtr(t.a) = 4")]
    [InlineData("VarPtr(t.c) - VarPtr(t.a) = 8")]
    [InlineData("VarPtr(t.d) - VarPtr(t.a) = 12")]
    [InlineData("VarPtr(t.g) - VarPtr(t.a) = 26")]
    [InlineData("Len(t) = 20")]
    [InlineData("LenB(t) = 28")]
    public async Task Type_storage_preserves_the_measured_layout(string relation)
    {
        await Run(MeasuredRecord + Environment.NewLine + $"Debug.Print {relation}");
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("5", "")]
    [InlineData("lg + 1", " And p <> VarPtr(lg)")]
    public async Task Measured_temporaries_have_stable_nonzero_identities(string operand, string distinct)
    {
        await Run($"""
            Dim lg As Long, p As Long
            p = VarPtr({operand})
            Debug.Print p <> 0 And p = VarPtr({operand}){distinct}
            """);
        AssertDebugLog([true]);
    }

    // Two in one statement are alive at once; read apart, they share an address (oracle PRs #7682 and #7716).
    [Fact]
    public async Task Long_temporaries_alive_at_once_have_different_identities()
    {
        await Run("""
            Dim lg As Long, i As Long, p As Long, q As Long
            For i = 1 To 2
                Debug.Print VarPtr(lg + 1) = VarPtr(lg + 1)
            Next
            p = VarPtr(lg + 1)
            q = VarPtr(lg + 1)
            Debug.Print p = q
            """);
        AssertDebugLog([false, false, true]);
    }

    [Theory]
    [InlineData("VarPtr(Null)")]
    [InlineData("VarPtr(True)")]
    [InlineData("VarPtr(5&)")]
    [InlineData("VarPtr(1, 2, 3)")]
    public async Task Unmeasured_shapes_are_refused(string call)
    {
        Func<Task> run = () => Run("Debug.Print " + call);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7708*");
    }

    [Fact]
    public async Task A_fixed_string_field_still_refuses()
    {
        Func<Task> run = () => Run(MeasuredRecord + Environment.NewLine + "Debug.Print VarPtr(t.s)");
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*fixed-string Type field*#7708*");
    }

    [Fact]
    public async Task A_field_of_an_array_element_still_refuses()
    {
        Func<Task> run = () => Run("""
            Type T
                x As Integer
                y As Long
            End Type
            Dim a(1) As T
            Debug.Print VarPtr(a(0).x)
            """);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("VarPtr of this target is unmeasured (#7708)");
    }
}
