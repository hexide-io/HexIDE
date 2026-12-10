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
