using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class LenTests : BaseVBTestFixture
{
    // VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/issues/6940 (oracle PR #6939).
    private const string Module2 = """
        Public Value As Long
        Public D As Double
        Public S As String
        Public Arr(1 To 2) As Long
        Public Type TT
            X As Long
            S As String
        End Type
        """;

    [Theory]
    [InlineData("Integer", "5", 2)]
    [InlineData("Long", "5", 4)]
    [InlineData("Single", "5", 4)]
    [InlineData("Double", "5", 8)]
    [InlineData("Currency", "5", 8)]
    [InlineData("Date", "#1/1/2000#", 8)]
    [InlineData("Boolean", "True", 2)]
    public async Task A_typed_variable_returns_its_byte_size(string type, string value, long size)
    {
        await Run($"Dim x As {type}\nx = {value}\nDebug.Print Len(x)\n");
        AssertDebugLog([new Vb6Value(size)]);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("i + 0")]
    [InlineData("1 / 3")]
    [InlineData("CSng(1) / 3")]
    public async Task A_numeric_expression_requires_a_variable(string expression)
    {
        var act = async () => await Run($"Dim i As Integer\nDebug.Print Len({expression})\n");
        (await act.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should()
            .Contain("Variable required - can't assign to this expression");
    }

    [Fact]
    public async Task Strings_and_Variants_keep_their_text_lengths()
    {
        await Run("Dim b As Byte, s As String, v As Variant\nb = 5\ns = \"12345\"\nDebug.Print Len(b)\nDebug.Print Len(s)\nDebug.Print Len(v)\nv = 5\nDebug.Print Len(v)\nv = 12345\nDebug.Print Len(v)\n");
        AssertDebugLog([new Vb6Value(1L), new Vb6Value(5L), new Vb6Value(0L), new Vb6Value(1L), new Vb6Value(5L)]);
    }

    [Theory]
    [InlineData("Module2.Value", 4L)]
    [InlineData("Project1.Module2.Value", 4L)]
    [InlineData("Module2.D", 8L)]
    [InlineData("Module2.Arr(1)", 4L)]
    [InlineData("Module2.S", 3L)]
    public async Task Module_qualified_operands_use_their_declared_type(string operand, long length)
    {
        await RunModules($"""
            Module2.Value = 9
            Module2.Arr(1) = 9
            Module2.S = "abc"
            Debug.Print Len({operand})
            """, ("Module2", Module2));
        AssertDebugLog([new Vb6Value(length)]);
    }

    [Theory]
    [InlineData("t.X", 4L)]
    [InlineData("t.S", 2L)]
    [InlineData("a(1)", 8L)]
    [InlineData("(n)", 4L)]
    public async Task Local_operands_use_their_declared_type(string operand, long length)
    {
        await RunModules($"""
            Dim t As TT, a(1 To 2) As Double, n As Long
            t.X = 9
            t.S = "ab"
            a(1) = 9
            n = 9
            Debug.Print Len({operand})
            """, ("Module2", Module2));
        AssertDebugLog([new Vb6Value(length)]);
    }

    [Fact]
    public async Task A_field_of_a_module_level_type_uses_its_declared_type()
    {
        await RunModules("""
            Private t As TT
            Sub Main()
                t.X = 9
                Debug.Print Len(t.X)
            End Sub
            Main
            """, ("Module2", Module2));
        AssertDebugLog([new Vb6Value(4L)]);
    }

    [Fact]
    public async Task A_late_bound_class_field_keeps_its_text_length()
    {
        await RunClasses("Dim c As Object\nSet c = New Class1\nc.N = 9\nDebug.Print Len(c.N)\n",
            ("Class1", "Public N As Long"));
        AssertDebugLog([new Vb6Value(1L)]);
    }

    [Fact]
    public async Task A_field_of_a_typed_class_requires_a_variable()
    {
        var act = async () => await RunClasses("Dim k As New Class1\nk.N = 9\nDebug.Print Len(k.N)\n",
            ("Class1", "Public N As Long"));
        (await act.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should()
            .Contain("Variable required - can't assign to this expression");
    }
}
