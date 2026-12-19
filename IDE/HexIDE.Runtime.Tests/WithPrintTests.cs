using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// A Print output list that starts with a With-relative chain (#6921).
public class WithPrintTests : BaseVBTestFixture
{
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

    // VB6 SP6 native and p-code measurements: https://github.com/hexide-io/HexIDE/issues/6926
    [Theory]
    [InlineData("Debug.Print.In1.X")]
    [InlineData("Debug.Print.In1.X + 0")]
    public async Task Print_reads_a_With_relative_chain_without_a_space(string statement)
    {
        await Run(NestedTypes + $"""
            Dim p As Pt
            p.In1.X = 7
            With p
                {statement}
            End With
            """);
        AssertDebugLog([new Vb6Value(7L)]);
    }

    // VB6 SP6 native and p-code measurements: https://github.com/hexide-io/HexIDE/pull/7035
    [Theory]
    [InlineData("Form1.Print.In1.X;")]
    [InlineData("Form1.Picture1.Print.In1.X;")]
    [InlineData("o.Print.In1.X;")]
    [InlineData("Me.Print.In1.X;")]
    [InlineData("Print.In1.X;")]
    public async Task Print_on_other_receivers_parses_without_a_space(string statement)
    {
        await Run(NestedTypes + $"""
            Private Sub Uncalled()
                Dim p As Pt
                Dim o As Object
                With p
                    {statement}
                End With
            End Sub

            Debug.Print "ran"
            """);
        AssertDebugLog([new Vb6Value("ran")]);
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
    // The no-space spelling was measured in https://github.com/hexide-io/HexIDE/issues/6926.
    [Theory]
    [InlineData("Debug.Print .In1.X")]
    [InlineData("Debug.Print.In1.X")]
    [InlineData("Debug.Print.In1.X + 0")]
    public async Task Print_of_a_With_relative_chain_outside_With_is_not_a_member_of_Print(string statement)
    {
        Func<Task> act = () => Run(NestedTypes + $"Dim p As Pt\n{statement}\n");
        (await act.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(91);
    }

}
