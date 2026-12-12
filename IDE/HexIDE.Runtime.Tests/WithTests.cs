using HexIDE.Runtime.Interpreter;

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

    // VB6 SP6, native code and p-code: each shape builds inside With, and a PictureBox's Print of the chain prints
    // the width of `7&` (#6921).
    private const string NestedTypes = """
        Private Type Inner
            X As Long
        End Type
        Private Type Pt
            In1 As Inner
            Arr(1 To 2) As Inner
        End Type

        """;

    [Theory]
    [InlineData("Debug.Print .In1.X")]
    [InlineData("Debug.Print .In1.X + 0")]
    [InlineData("Debug.Print .Arr(2).X")]
    public async Task Print_reads_a_With_relative_chain_after_the_space(string statement)
    {
        await Run(NestedTypes + $"""
            Dim p As Pt
            p.In1.X = 7
            p.Arr(2).X = 7
            With p
                {statement}
            End With
            """);
        AssertDebugLog([new Vb6Value(7L)]);
    }

    [Fact]
    public async Task Print_reads_two_With_relative_chains_as_two_items()
    {
        await Run(NestedTypes + """
            Dim p As Pt
            p.In1.X = 7
            p.Arr(2).X = 8
            With p
                Debug.Print .In1.X; .Arr(2).X
            End With
            """);
        AssertDebugLog([new Vb6Value(7L), new Vb6Value(8L)]);
    }

    // VB6 refuses this as "Invalid or unqualified reference" before running; here the leading dot raises 91 as it runs.
    [Fact]
    public async Task Print_of_a_With_relative_chain_outside_With_is_not_a_member_of_Print()
    {
        Func<Task> act = () => Run(NestedTypes + "Dim p As Pt\nDebug.Print .In1.X\n");
        (await act.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(91);
    }

    // The shapes still awaiting measurement are tracked by https://github.com/hexide-io/HexIDE/issues/6804.
    [Theory]
    [InlineData("X As String * 4")]
    [InlineData("X(0 To 2) As Long")]
    [InlineData("X As Object")]
    [InlineData("X As Inner")]
    public async Task For_counter_inside_With_refuses_unmeasured_field_types(string declaration)
    {
        var run = () => Run($"""
            Private Type Inner
                Y As Long
            End Type
            Private Type Pt
                {declaration}
            End Type

            Dim p As Pt
            With p
                For .X = 1 To 3
                Next
            End With
            """);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#6804*");
    }

    [Fact]
    public async Task For_counter_inside_With_refuses_an_unmeasured_object_type()
    {
        var run = () => Run("""
            Dim c As New Collection
            With c
                For .Count = 1 To 3
                Next
            End With
            """);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#6804*");
    }

    [Theory]
    [InlineData("Integer", "1 To 3")]
    [InlineData("Long", "1 To CLng(\"x\")")]
    public async Task For_counter_inside_nested_With_keeps_its_refusal(string type, string bounds)
    {
        var run = () => Run($"""
            Private Type Pt
                X As {type}
            End Type

            Dim p As Pt, q As Pt
            On Error Resume Next
            With p
                With q
                    For .X = {bounds}
                    Next
                End With
            End With
            """);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#6804*");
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
}
