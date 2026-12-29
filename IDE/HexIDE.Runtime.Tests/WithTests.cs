using HexIDE.Runtime.Interpreter;
using HexIDE.IDE;
namespace HexIDE.Runtime.Tests;

public class WithTests : BaseVBTestFixture
{
    [Fact]
    public async Task WithDebug_IsSyntaxError()
    {
        Func<Task> act = () => Run("With Debug\n.Print 1\nEnd With\n");
        await act.Should().ThrowAsync<VBCompileErrorException>().WithMessage("Compile error:*Syntax error");
    }

    [Fact]
    public async Task With_ResolvesLeadingDotMethodCall()
    {
        await RunClasses(
            "Dim c As Writer\nSet c = New Writer\nWith c\n.Emit 1\n.Emit 2\nEnd With\n",
            ("Writer", "Public Sub Emit(n As Integer)\nDebug.Print n\nEnd Sub\n"));
        AssertDebugLog([1, 2]);
    }

    [Fact]
    public async Task NestedWith_ResolvesToInnermostThenOuter()
    {
        await RunClasses(
            "Dim a As Writer\nSet a = New Writer\na.N = 10\n" +
            "Dim b As Writer\nSet b = New Writer\nb.N = 20\n" +
            "With a\n.Emit\nWith b\n.Emit\nEnd With\n.Emit\nEnd With\n",
            ("Writer", "Public N As Integer\nPublic Sub Emit()\nDebug.Print N\nEnd Sub\n"));
        AssertDebugLog([10, 20, 10]);
    }

    [Fact]
    public async Task LeadingDot_OutsideAnyWith_RaisesError91()
    {
        Func<Task> act = () => Run(".Print 1\n");
        (await act.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(91);
    }

    // VB6 SP6 /make and run, https://github.com/hexide-io/HexIDE/issues/6604.
    [Theory]
    [InlineData(".X")]
    [InlineData("i")]
    public async Task For_counter_inside_With(string counter)
    {
        await Run($"""
            Private Type Pt
                X As Long
            End Type

            Private Sub Main()
                Dim p As Pt, total As Long, i As Long
                With p
                    For {counter} = 1 To 3
                        total = total + {counter}
                    Next
                End With
                Debug.Print CStr(total)
            End Sub

            Main
            """);
        AssertDebugLog([new Vb6Value("6")]);
    }

    // VB6 SP6 native and p-code, measured in https://github.com/hexide-io/HexIDE/issues/6679 (oracle PR #6796).
    [Theory]
    [InlineData("Integer", "1 To 3", "Integer", new double[] { 1, 2, 3, 4 })]
    [InlineData("Byte", "1 To 3", "Byte", new double[] { 1, 2, 3, 4 })]
    [InlineData("Double", "0.5 To 2 Step 0.5", "Double", new double[] { 0.5, 1, 1.5, 2, 2.5 })]
    [InlineData("Single", "0.5 To 2 Step 0.5", "Single", new double[] { 0.5, 1, 1.5, 2, 2.5 })]
    [InlineData("Currency", "0.5 To 2 Step 0.5", "Currency", new double[] { 0.5, 1, 1.5, 2, 2.5 })]
    [InlineData("Date", "1 To 3", "Date", new double[] { 1, 2, 3, 4 })]
    [InlineData("Variant", "1 To 3", "Integer", new double[] { 1, 2, 3, 4 })]
    [InlineData("Variant", "1 To 2 Step 0.5", "Double", new double[] { 1, 1.5, 2, 2.5 })]
    public async Task For_counter_inside_With_uses_the_field_type(string type, string bounds, string subtype, double[] values)
    {
        await Run($"""
            Private Type Pt
                X As {type}
            End Type

            Dim p As Pt, X As Long, passes As Long
            With p
                For .X = {bounds}
                    Debug.Print TypeName(.X)
                    Debug.Print CDbl(.X)
                    passes = passes + 1
                    If passes = 6 Then Exit For
                Next
            End With
            Debug.Print TypeName(p.X)
            Debug.Print CDbl(p.X)
            """);
        AssertDebugLog(values.SelectMany(value => new Vb6Value[] { subtype, value }).ToList());
    }

    [Theory]
    [InlineData("Boolean", "0 To 1")]
    [InlineData("String", "1 To 3")]
    public async Task For_counter_inside_With_rejects_a_Boolean_or_String_field(string type, string bounds)
    {
        var run = () => Run($"""
            Private Type Pt
                X As {type}
            End Type

            Dim p As Pt
            With p
                For .X = {bounds}
                Next
            End With
            """);
        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("Compile error:*Type mismatch");
    }

    [Theory]
    [InlineData("Value")]
    [InlineData("F")]
    public async Task For_counter_inside_With_requires_a_variable(string member)
    {
        var run = () => RunClasses($"""
            Dim obj As Counter
            Set obj = New Counter
            With obj
                For .{member} = 1 To 3
                Next
            End With
            """, ("Counter", """
            Public F As Long

            Public Property Get Value() As Long
                Value = F
            End Property

            Public Property Let Value(ByVal rhs As Long)
                F = rhs
            End Property
            """));
        await run.Should().ThrowAsync<VBCompileErrorException>()
            .WithMessage("Compile error:*Variable required - can't assign to this expression");
    }

    // The p-code rows in #6679. A four-pass cap makes a loop that steps by 0 observable.
    [Theory]
    [InlineData("Long", 0, "1 To CLng(\"x\")", 13, 1, 1)]
    [InlineData("Integer", 0, "1 To CLng(\"x\")", 13, 1, 1)]
    [InlineData("Integer", 0, "40000 To 40002", 6, 1, 1)]
    [InlineData("Long", 7, "CLng(\"x\") To 3", 13, 1, 8)]
    [InlineData("Long", 0, "1 To 3 Step CLng(\"x\")", 13, 4, 0)]
    [InlineData("Byte", 0, "1 To CLng(\"x\")", 13, 4, 0)]
    [InlineData("Double", 0, "1 To CLng(\"x\")", 13, 4, 0)]
    [InlineData("Single", 0, "0.5 To CLng(\"x\")", 13, 4, 0)]
    [InlineData("Currency", 0, "0.5 To CLng(\"x\")", 13, 4, 0)]
    [InlineData("Date", 0, "1 To CLng(\"x\")", 13, 4, 0)]
    public async Task For_counter_inside_With_resumes_a_faulting_header(string type, int initial, string bounds,
        long error, int passes, int final)
    {
        await Run($"""
            Private Type Pt
                X As {type}
            End Type

            Dim p As Pt, passes As Long
            p.X = {initial}
            On Error Resume Next
            With p
                For .X = {bounds}
                    Debug.Print CDbl(.X)
                    passes = passes + 1
                    If passes = 4 Then Exit For
                Next
            End With
            Debug.Print CDbl(p.X)
            Debug.Print Err.Number
            """);
        AssertDebugLog([.. Enumerable.Repeat(new Vb6Value((double)initial), passes), new Vb6Value((double)final), new Vb6Value(error)]);
    }

    [Fact]
    public async Task For_Variant_counter_inside_With_raises_92_at_Next_after_a_header_fault()
    {
        await Run("""
            Private Type Pt
                X As Variant
            End Type

            Dim p As Pt
            On Error Resume Next
            With p
                For .X = 1 To CLng("x")
                    Debug.Print Err.Number
                    Debug.Print IsEmpty(.X)
                Next
            End With
            Debug.Print Err.Number
            Debug.Print IsEmpty(p.X)
            """);
        AssertDebugLog([new Vb6Value(13L), new Vb6Value(true), new Vb6Value(92L), new Vb6Value(true)]);
    }

    [Fact]
    public async Task For_counter_inside_With_resumes_a_faulting_header_from_a_handler()
    {
        await Run("""
            Private Type Pt
                X As Long
            End Type

            Private Sub Main()
                Dim p As Pt
                On Error GoTo Handler
                With p
                    For .X = 1 To CLng("x")
                        Debug.Print .X
                    Next
                End With
                Debug.Print p.X
                Exit Sub
            Handler:
                Debug.Print Err.Number
                Resume Next
            End Sub

            Main
            """);
        AssertDebugLog([new Vb6Value(13L), new Vb6Value(0L), new Vb6Value(1L)]);
    }

    // VB6 SP6 native and p-code, oracle PRs #6852 and #6896, in https://github.com/hexide-io/HexIDE/issues/6804.
    [Theory]
    [InlineData("X As String * 4", "")]
    [InlineData("X(1 To 3) As Long", "")]
    [InlineData("X As Class1", "Set p.X = New Class1")]
    [InlineData("X As Object", "Set p.X = New Class1")]
    [InlineData("X As Inner", "")]
    public async Task For_counter_inside_With_rejects_a_non_numeric_field(string declaration, string setup)
    {
        var run = () => RunClasses($"""
            Private Type Inner
                Y As Long
            End Type
            Private Type Pt
                {declaration}
            End Type

            Dim p As Pt
            {setup}
            On Error Resume Next
            With p
                For .X = Bound() To 3
                Next
            End With

            Private Function Bound() As Long
                Debug.Print "evaluated"
                Bound = 1
            End Function
            """, ("Class1", "Public F As Long"));
        var error = await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("Compile error:*Type mismatch");
        ErrorLocation.Of(error.Which).Should().Be(new ErrorLocation("Module1", 12));
        debug.Should().BeEmpty();
    }

    [Fact]
    public async Task For_counter_inside_With_rejects_a_Collection_property()
    {
        var run = () => Run("""
            Dim c As New Collection
            With c
                For .Count = 1 To 3
                Next
            End With
            """);
        await run.Should().ThrowAsync<VBCompileErrorException>()
            .WithMessage("Compile error:*Variable required - can't assign to this expression");
    }

    [Fact]
    public async Task For_counter_inside_nested_With_rejects_an_object_field()
    {
        var run = () => RunClasses("""
            Private Type Pt
                O As Class1
            End Type

            Dim p As Pt
            Set p.O = New Class1
            With p
                With .O
                    For .F = 1 To 3
                    Next
                End With
            End With
            """, ("Class1", "Public F As Long"));
        await run.Should().ThrowAsync<VBCompileErrorException>()
            .WithMessage("Compile error:*Variable required - can't assign to this expression");
    }

    // #6804, oracle PRs #6852 and #6896. The indexed Type also exercises the requested member-chain syntax.
    [Theory]
    [InlineData("p", ".A(1)")]
    [InlineData("p", ".Dy(2)")]
    [InlineData("p", ".In1.X")]
    [InlineData("p.Arr(2)", ".X")]
    [InlineData("p", ".Arr(2).X")]
    public async Task For_counter_inside_With_can_reach_an_element_or_nested_field(string receiver, string counter)
    {
        await Run($"""
            Private Type Inner
                X As Long
            End Type
            Private Type Pt
                A(1 To 3) As Long
                Dy() As Long
                In1 As Inner
                Arr(1 To 3) As Inner
            End Type

            Dim p As Pt
            ReDim p.Dy(1 To 3)
            With {receiver}
                For {counter} = 1 To 3
                    Debug.Print {receiver}{counter}
                Next
            End With
            Debug.Print {receiver}{counter}
            """);
        AssertDebugLog([new Vb6Value(1L), new Vb6Value(2L), new Vb6Value(3L), new Vb6Value(4L)]);
    }

    // #6804 measured the nested Long, Integer, Double and Variant rows. Byte, Single, Currency and Date
    // use the same rules as in one With (#6679); those types were not measured in a nested With.
    [Theory]
    [InlineData("Long", "1 To 3", "Long", new double[] { 1, 2, 3, 4 })]
    [InlineData("Integer", "1 To 3", "Integer", new double[] { 1, 2, 3, 4 })]
    [InlineData("Double", "0.5 To 2 Step 0.5", "Double", new double[] { 0.5, 1, 1.5, 2, 2.5 })]
    [InlineData("Variant", "1 To 3", "Integer", new double[] { 1, 2, 3, 4 })]
    [InlineData("Byte", "1 To 3", "Byte", new double[] { 1, 2, 3, 4 })]
    [InlineData("Single", "0.5 To 2 Step 0.5", "Single", new double[] { 0.5, 1, 1.5, 2, 2.5 })]
    [InlineData("Currency", "0.5 To 2 Step 0.5", "Currency", new double[] { 0.5, 1, 1.5, 2, 2.5 })]
    [InlineData("Date", "1 To 3", "Date", new double[] { 1, 2, 3, 4 })]
    public async Task For_counter_inside_nested_With_uses_the_field_type(string type, string bounds, string subtype, double[] values)
    {
        await Run($"""
            Private Type Inner
                X As {type}
            End Type
            Private Type Pt
                In1 As Inner
            End Type

            Dim p As Pt, passes As Long
            With p
                With .In1
                    For .X = {bounds}
                        Debug.Print TypeName(.X)
                        Debug.Print CDbl(.X)
                        passes = passes + 1
                        If passes = 6 Then Exit For
                    Next
                End With
            End With
            Debug.Print TypeName(p.In1.X)
            Debug.Print CDbl(p.In1.X)
            """);
        AssertDebugLog(values.SelectMany(value => new Vb6Value[] { subtype, value }).ToList());
    }

    // P-code header-fault rows from #6804 / oracle PR #6852; the cap makes a zero step observable.
    [Theory]
    [InlineData("Long", ".A(1)", false, 1, 1, 13)]
    [InlineData("Long", ".In1.X", false, 1, 1, 13)]
    [InlineData("Long", ".X", true, 1, 1, 13)]
    [InlineData("Integer", ".X", true, 1, 1, 13)]
    [InlineData("Double", ".X", true, 4, 0, 13)]
    [InlineData("Variant", ".X", true, 1, 0, 92)]
    public async Task For_counter_inside_With_resumes_a_faulting_element_or_nested_field_header(
        string type, string counter, bool nested, int passes, int final, int error)
    {
        await Run($"""
            Private Type Inner
                X As {type}
            End Type
            Private Type Pt
                A(1 To 3) As Long
                In1 As Inner
            End Type

            Dim p As Pt, passes As Long
            On Error Resume Next
            With p
                {(nested ? "With .In1" : "")}
                For {counter} = 1 To CLng("x")
                    Debug.Print Err.Number
                    Debug.Print CDbl({counter})
                    passes = passes + 1
                    If passes = 4 Then Exit For
                Next
                {(nested ? "End With" : "")}
            End With
            Debug.Print CDbl(p{(nested ? ".In1" : "")}{counter})
            Debug.Print Err.Number
            {(type == "Variant" ? "Debug.Print IsEmpty(p.In1.X)" : "")}
            """);
        List<Vb6Value> expected = [.. Enumerable.Range(0, passes)
            .SelectMany(_ => new[] { new Vb6Value(13L), new Vb6Value(0d) }), new Vb6Value((double)final), new Vb6Value((long)error)];
        if (type == "Variant")
            expected.Add(new Vb6Value(true));
        AssertDebugLog(expected);
    }

    // VB6 SP6 p-code, oracle PRs #6957 and #6959 (rounds four to six), and #6902 for the Long element.
    [Theory]
    [InlineData("A(1 To 3) As Long", ".A(1)", ".A(1)", "1 To 3", "Long", new double[] { 1, 2, 3, 4 })]
    [InlineData("A(1 To 3) As Integer", ".A(1)", ".A(1)", "1 To 3", "Integer", new double[] { 1, 2, 3, 4 })]
    [InlineData("A(1 To 3) As Byte", ".A(1)", ".A(1)", "1 To 3", "Byte", new double[] { 1, 2, 3, 4 })]
    [InlineData("A(1 To 3) As Single", ".A(1)", ".A(1)", "1 To 3", "Single", new double[] { 1, 2, 3, 4 })]
    [InlineData("A(1 To 3) As Double", ".A(1)", ".A(1)", "0.5 To 2 Step 0.5", "Double", new double[] { 0.5, 1, 1.5, 2, 2.5 })]
    [InlineData("A(1 To 3) As Currency", ".A(1)", ".A(1)", "1 To 3", "Currency", new double[] { 1, 2, 3, 4 })]
    [InlineData("A(1 To 3) As Date", ".A(1)", ".A(1)", "1 To 3", "Date", new double[] { 1, 2, 3, 4 })]
    [InlineData("A(1 To 3) As Variant", ".A(1)", ".A(1)", "1 To 3", "Integer", new double[] { 1, 2, 3, 4 })]
    [InlineData("X As Long", ".X&", ".X", "1 To 3", "Long", new double[] { 1, 2, 3, 4 })]
    [InlineData("A(1 To 3) As Long", ".A&(1)", ".A(1)", "1 To 3", "Long", new double[] { 1, 2, 3, 4 })]
    [InlineData("A(1 To 3) As Integer", ".A%(1)", ".A(1)", "1 To 3", "Integer", new double[] { 1, 2, 3, 4 })]
    public async Task For_counter_inside_With_uses_the_declared_element_type(
        string declaration, string counter, string read, string bounds, string subtype, double[] values)
    {
        await Run($"""
            Private Type Pt
                {declaration}
            End Type

            Dim p As Pt, passes As Long
            With p
                For {counter} = {bounds}
                    Debug.Print TypeName(p{read})
                    Debug.Print CDbl(p{read})
                    passes = passes + 1
                    If passes = 6 Then Exit For
                Next
            End With
            Debug.Print TypeName(p{read})
            Debug.Print CDbl(p{read})
            """);
        AssertDebugLog(values.SelectMany(value => new Vb6Value[] { subtype, value }).ToList());
    }

    // Oracle PR #6957, round four. A four-pass cap makes the Double's zero step observable.
    [Theory]
    [InlineData("Integer", "Integer", 1, 1, 13)]
    [InlineData("Double", "Double", 4, 0, 13)]
    [InlineData("Variant", "Empty", 1, 0, 92)]
    public async Task For_element_counter_resumes_a_faulting_header(string type, string subtype, int passes, int final, int error)
    {
        await Run($"""
            Private Type Pt
                A(1 To 3) As {type}
            End Type

            Dim p As Pt, passes As Long
            On Error Resume Next
            With p
                For .A(1) = 1 To CLng("x")
                    Debug.Print Err.Number
                    Debug.Print TypeName(p.A(1))
                    Debug.Print CDbl(p.A(1))
                    passes = passes + 1
                    If passes = 4 Then Exit For
                Next
            End With
            Debug.Print Err.Number
            Debug.Print TypeName(p.A(1))
            Debug.Print CDbl(p.A(1))
            """);
        AssertDebugLog([.. Enumerable.Range(0, passes).SelectMany(_ => new Vb6Value[] { new(13L), subtype, 0d }),
            new((long)error), subtype, (double)final]);
    }

    // Oracle PRs #6957 and #6959, rounds four to seven. These diagnostics precede header evaluation.
    [Theory]
    [InlineData("A(1 To 3) As String", ".A(1)", "", "Type mismatch")]
    [InlineData("A(1 To 3) As Boolean", ".A(1)", "", "Type mismatch")]
    [InlineData("A(1 To 3) As String * 4", ".A(1)", "", "Type mismatch")]
    [InlineData("A(1 To 3) As Class1", ".A(1)", "Set p.A(1) = New Class1", "Type mismatch")]
    [InlineData("A(1 To 3) As Inner", ".A(1)", "", "Type mismatch")]
    [InlineData("Vh As Variant", ".Vh(1)", "p.Vh = Array(0, 0, 0)", "Variable required - can't assign to this expression")]
    [InlineData("Col As Collection", ".Col!k", "Set p.Col = New Collection : p.Col.Add 0, \"k\"", "Variable required - can't assign to this expression")]
    [InlineData("X As Long", ".X%", "", "Type-declaration character does not match declared data type")]
    [InlineData("A(1 To 3) As Long", ".A%(1)", "", "Type-declaration character does not match declared data type")]
    [InlineData("Vh As Variant", ".Vh&", "p.Vh = Array(0, 0, 0)", "Type-declaration character does not match declared data type")]
    [InlineData("A(1 To 3) As Variant", ".A&(1)", "", "Type-declaration character does not match declared data type")]
    public async Task For_counter_inside_With_reports_the_measured_compile_error(string declaration, string counter, string setup, string message)
    {
        var run = () => RunClasses($"""
            Private Type Inner
                X As Long
            End Type
            Private Type Pt
                {declaration}
            End Type

            Private Function Bound() As Long
                Debug.Print "header evaluated"
                Bound = 1
            End Function

            Dim p As Pt
            {setup}
            On Error Resume Next
            With p
                For {counter} = Bound() To 3
                Next
            End With
            """, ("Class1", "Public X As Long"));
        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("Compile error:*" + message);
        debug.Should().BeEmpty();
    }

    // Oracle PRs #6957 and #6959, rounds four to six. P-code resolves the index at the header and every Next.
    [Theory]
    [InlineData("A(1 To 3) As Integer", ".A(Ix())", ".A(1)", "Integer")]
    [InlineData("A(1 To 3) As Double", ".A(Ix())", ".A(1)", "Double")]
    [InlineData("A(1 To 3) As Variant", ".A(Ix())", ".A(1)", "Integer")]
    [InlineData("Arr(1 To 2) As Inner", ".Arr(Ix()).X", ".Arr(1).X", "Long")]
    public async Task For_indexed_counter_evaluates_its_index_once_per_Next(string declaration, string counter, string read, string subtype)
    {
        await Run($"""
            Private Type Inner
                X As Long
            End Type
            Private Type Pt
                {declaration}
            End Type
            Private calls As Long

            Private Function Ix() As Long
                calls = calls + 1
                Ix = 1
            End Function

            Dim p As Pt, passes As Long
            With p
                For {counter} = 1 To 3
                    Debug.Print calls
                    Debug.Print TypeName(p{read})
                    Debug.Print CDbl(p{read})
                    passes = passes + 1
                    If passes = 5 Then Exit For
                Next
            End With
            Debug.Print calls
            Debug.Print TypeName(p{read})
            Debug.Print CDbl(p{read})
            """);
        AssertDebugLog(Enumerable.Range(1, 4)
            .SelectMany(value => new Vb6Value[] { new((long)value), subtype, (double)value }).ToList());
    }

    // Oracle PR #6959, round eight. Even a different variable or index on Next leaves the original counter in use.
    [Theory]
    [InlineData(".X", ".X", ".X")]
    [InlineData(".X", "p.X", ".X")]
    [InlineData(".X", "q.X", ".X")]
    [InlineData(".In1.X", ".In1.X", ".In1.X")]
    [InlineData(".In1.X", "r.X", ".In1.X")]
    [InlineData(".A(1)", ".A(1)", ".A(1)")]
    [InlineData(".A(1)", ".A(2)", ".A(1)")]
    [InlineData(".A(1)", ".A(Ix())", ".A(1)")]
    [InlineData(".X", ".X", ".In1.X", ".In1")]
    // #6920 accepts object and Variant receivers whose member cannot be checked from declarations.
    [InlineData(".X", "obj.X", ".X")]
    [InlineData(".X", "v.X", ".X")]
    public async Task Named_Next_steps_the_With_relative_counter(string counter, string next, string read, string? inner = null)
    {
        foreach (var target in inner is null ? new string?[] { null, "p" } : [inner])
        {
            debug.Clear();
            await Run(NamedNextProgram(counter, next, read, target));
            AssertDebugLog([new(1L), new(2L), new(3L), new(4L), new(0L), new(0L), new(0L), new(0L)]);
        }
    }

    // Oracle PR #6959, round eight. The declared member's owner matters even when the last name agrees.
    [Theory]
    [InlineData(".X", ".Vh")]
    [InlineData(".In1.X", ".X")]
    [InlineData(".In1.X", ".In1")]
    [InlineData(".X", "r.X")]
    [InlineData(".D", "r.D")]
    public async Task Named_Next_rejects_a_different_With_relative_member(string counter, string next)
    {
        foreach (var target in new[] { null, "p" })
        {
            var run = () => Run(NamedNextProgram(counter, next, counter, target, start: "Bound()"));
            await run.Should().ThrowAsync<VBCompileErrorException>()
                .WithMessage("Compile error:*Invalid Next control variable reference");
            debug.Should().BeEmpty();
        }
    }

    private static string NamedNextProgram(string counter, string next, string read, string? inner, string start = "1") => $"""
        Private Type Inner
            X As Long
            D As Double
        End Type
        Private Type Pt
            X As Long
            D As Double
            A(1 To 3) As Long
            In1 As Inner
            Vh As Variant
        End Type
        Private calls As Long

        Private Function Ix() As Long
            calls = calls + 1
            Ix = 1
        End Function

        Private Function Bound() As Long
            Debug.Print "header evaluated"
            Bound = 1
        End Function

        Dim p As Pt, q As Pt, r As Inner, obj As Object, v As Variant
        On Error Resume Next
        With p
            {(inner is null ? "" : $"With {inner}")}
            For {counter} = {start} To 3
                Debug.Print p{read}
            Next {next}
            {(inner is null ? "" : "End With")}
        End With
        Debug.Print p{read}
        Debug.Print p.A(2)
        Debug.Print q.X
        Debug.Print r.X
        Debug.Print calls
        """;

    // #6804, oracle PR #6902. P-code evaluates Ix once in the header and once per Next.
    [Fact]
    public async Task For_element_counter_re_evaluates_its_index_once_per_Next()
    {
        await Run("""
            Private Type Pt
                A(1 To 3) As Long
            End Type
            Private calls As Long

            Private Function Ix() As Long
                calls = calls + 1
                Ix = 1
            End Function

            Dim p As Pt
            With p
                For .A(Ix()) = 1 To 3
                    Debug.Print .A(1)
                Next
            End With
            Debug.Print p.A(1)
            Debug.Print calls
            """);
        AssertDebugLog([new Vb6Value(1L), new Vb6Value(2L), new Vb6Value(3L), new Vb6Value(4L), new Vb6Value(4L)]);
    }

    [Fact]
    public async Task For_element_counter_Next_steps_the_element_at_the_current_index()
    {
        await Run("""
            Private Type Pt
                A(1 To 3) As Long
            End Type

            Dim p As Pt, i As Long
            i = 1
            On Error Resume Next
            With p
                For .A(i) = 1 To 3
                    i = i + 1
                Next
            End With
            Debug.Print Err.Number
            Debug.Print p.A(1)
            Debug.Print p.A(2)
            Debug.Print p.A(3)
            Debug.Print i
            """);
        AssertDebugLog([new Vb6Value(9L), new Vb6Value(1L), new Vb6Value(1L), new Vb6Value(1L), new Vb6Value(4L)]);
    }

    [Fact]
    public async Task For_element_counter_with_a_faulting_index_enters_once_then_Next_faults()
    {
        await Run("""
            Private Type Pt
                A(1 To 3) As Long
            End Type

            Dim p As Pt
            On Error Resume Next
            With p
                For .A(CLng("x")) = 1 To 3
                    Debug.Print Err.Number
                    Err.Clear
                Next
            End With
            Debug.Print Err.Number
            Debug.Print p.A(1)
            """);
        AssertDebugLog([new Vb6Value(13L), new Vb6Value(13L), new Vb6Value(0L)]);
    }

    [Fact]
    public async Task With_assigns_to_the_original_UDT()
    {
        await Run("""
            Private Type Pt
                X As Long
            End Type

            Dim p As Pt
            With p
                .X = 7
            End With
            Debug.Print p.X
            """);
        AssertDebugLog([new Vb6Value(7L)]);
    }

    // Preserve HexIDE's existing adjacent output items for a Collection. #6604 measured the chain on a form.
    [Theory]
    [InlineData("!nine.Count")]
    [InlineData("!nine .Count")]
    public async Task Collection_bang_preserves_adjacent_output_items(string items)
    {
        await Run($"""
            Dim c As New Collection
            c.Add 9, "nine"
            With c
                Debug.Print {items}
            End With
            """);
        AssertDebugLog([new Vb6Value(9), new Vb6Value(1L)]);
    }

    // A With on a Variant follows it, and one on anything else stays on the object it began with. VB6 SP6, native and p-code alike:
    // docs/vb6-fidelity-oracle/what-a-with-holds.md#a-with-on-a-variant-2026-12-26-9065-make-native-and-p-code-sp6.
    [Theory]
    [InlineData("Set v = Mk(1)\nWith v\nSet v = Mk(2)\nSay .Ix\nEnd With", "2")]
    [InlineData("Set v = Mk(1)\nWith v\n.Ix = 7\nSet v = Mk(2)\n.Ix = 8\nSay v.Ix\nEnd With", "8")]
    [InlineData("Set v = Mk(1)\nWith v\nSet v = Mk(2)\nSay .Own.Ix & .Own.Own.Ix\nx = .Ix + .Ix\nSay x\nEnd With", "22 4")]
    [InlineData("Set v = Mk(1)\nWith v\nSet v = Both()\nSay .Count\nEnd With", "2")]
    [InlineData("v = 5\nWith v\nx = .Ix\nSay Err.Number\nSet v = Mk(2)\nSay .Ix\nEnd With", "424 2")]
    [InlineData("Set v = Mk(1)\nWith v\nSet v = Nothing\nx = .Ix\nSay Err.Number\nEnd With", "91")]
    [InlineData("Set v = Mk(1)\nWith v\nv = Empty\nx = .Ix\nSay Err.Number\nEnd With", "424")]
    [InlineData("Set v = Mk(1)\nSet w = v\nWith v\nSet v = Mk(2)\nWith w\nSay .Ix\nEnd With\nSay .Ix\nEnd With", "1 2")]
    [InlineData("For Each v In Both()\nWith v\nSay .Ix\nEnd With\nNext", "1 2")]
    [InlineData("Set zz = Mk(1)\nWith zz\nSet zz = Mk(2)\nSay .Ix\nEnd With", "2")]
    [InlineData("Set gv = Mk(1)\nWith gv\nSwap\nSay .Ix\nEnd With", "2")]
    [InlineData("Set gv = Mk(1)\nWith Module1.gv\nSwap\nSay .Ix\nEnd With", "2")]
    [InlineData("Set u.V = Mk(1)\nWith u.V\nSet u.V = Mk(2)\nSay .Ix\nEnd With", "2")]
    [InlineData("Set u.V = Mk(1)\nWith u\nWith .V\nSet u.V = Mk(2)\nSay .Ix\nEnd With\nEnd With", "2")]
    [InlineData("Set va(1) = Mk(1)\nx = 1\nWith va(x)\nx = 0\nSet va(1) = Mk(2)\nSay .Ix\nEnd With", "2")]
    [InlineData("Set va(0) = Mk(1)\nWith va(0)\nErase va\nx = .Ix\nSay Err.Number\nEnd With", "424")]
    [InlineData("Set v = Mk(1)\nByR v", "2")]
    [InlineData("Set v = Mk(1)\nByV v", "2")]
    [InlineData("Set v = Mk(1)\nOpt v", "2")]
    [InlineData("Set v = Mk(1)\nPar v", "2")]
    [InlineData("Set o = Mk(1)\nByR o", "2")]
    [InlineData("Set k.V = Mk(1)\nk.Swap", "2")]
    // Another object's: an object variable's, one behind an object, and what a function or an array in a Variant gave.
    [InlineData("Set o = Mk(1)\nWith o\nSet o = Mk(2)\nSay .Ix\nEnd With", "1")]
    [InlineData("Set t = Mk(1)\nWith t\nSet t = Mk(2)\nSay .Ix\nEnd With", "1")]
    [InlineData("Set u.O = Mk(1)\nWith u.O\nSet u.O = Mk(2)\nSay .Ix\nEnd With", "1")]
    [InlineData("Set k.V = Mk(1)\nWith k.V\nSet k.V = Mk(2)\nSay .Ix\nEnd With", "1")]
    [InlineData("w = Array(Mk(1))\nWith w(0)\nSet w(0) = Mk(2)\nSay .Ix\nEnd With", "1")]
    [InlineData("Set c = Both()\nWith c(1)\nc.Remove 1\nSay .Ix\nEnd With", "1")]
    [InlineData("With AsV(1)\nSet v = Mk(2)\nSay .Ix\nEnd With", "1")]
    public async Task A_With_on_a_Variant_follows_it(string lines, string expected)
    {
        await RunModulesAndClasses("Public Type Rec\nV As Variant\nO As K1\nEnd Type\nPublic said As String, gv As Variant\n"
            + "Public Sub Say(ByVal s As String)\nsaid = said & \" \" & s\nEnd Sub\nPublic Function Mk(ByVal n As Long) As K1\nSet Mk = New K1: Mk.Ix = n\nEnd Function\n"
            + "Private Function AsV(ByVal n As Long) As Variant\nSet AsV = Mk(n)\nEnd Function\nPrivate Function Both() As Collection\nSet Both = New Collection\nBoth.Add Mk(1): Both.Add Mk(2)\nEnd Function\n"
            + "Private Sub Swap()\nSet gv = Mk(2)\nEnd Sub\nPrivate Sub ByR(p As Variant)\nWith p\nSet p = Mk(2)\nSay .Ix\nEnd With\nEnd Sub\nPrivate Sub ByV(ByVal p As Variant)\nWith p\nSet p = Mk(2)\nSay .Ix\nEnd With\nEnd Sub\n"
            + "Private Sub Opt(Optional p)\nWith p\nSet p = Mk(2)\nSay .Ix\nEnd With\nEnd Sub\nPrivate Sub Par(ParamArray p())\nWith p(0)\nSet p(0) = Mk(2)\nSay .Ix\nEnd With\nEnd Sub\n"
            + $"Private Sub Test()\nDim v As Variant, w As Variant, x As Long, o As Object, t As K1, u As Rec, va(1) As Variant, c As Collection, k As New K1\nOn Error Resume Next\n{lines}\nEnd Sub\nTest\nDebug.Print Mid$(said, 2)", [],
            [("K1", "Public Ix As Long, V As Variant\nPublic Function Own() As K1\nSet Own = Me\nEnd Function\nPublic Sub Swap()\nWith V\nSet V = Mk(2)\nSay .Ix\nEnd With\nEnd Sub")]);
        AssertDebugLog([expected]);
    }

    // A handler's Resume Next goes back in, and the With is on what the Variant holds then.
    [Fact]
    public async Task It_still_follows_after_an_error_in_the_block()
    {
        await RunClasses("Sub Test()\nDim v As Variant, w As New K1\nOn Error GoTo h\nSet v = New K1: v.Ix = 1: w.Ix = 2\nWith v\nErr.Raise 5\nDebug.Print .Ix\nEnd With\nExit Sub\nh: Set v = w: Resume Next\nEnd Sub\nTest",
            ("K1", "Public Ix As Long"));
        AssertDebugLog([new Vb6Value(2L)]);
    }
}
