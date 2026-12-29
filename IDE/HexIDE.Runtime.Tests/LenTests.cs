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

    // VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/pull/6982 (#6947).
    private const string Types = """
        Private Type TIn
            X As Long
        End Type
        Private Type TOut
            Inner As TIn
        End Type
        """;

    private const string Class1 = """
        Public I As Integer
        Public N As Long

        Public Property Get P() As Long
            P = 123456
        End Property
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
        AssertDebugLog([new Vb6Value((int)size)]);   // an Integer, where a String's is a Long (measured, #8138)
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
        AssertDebugLog([new Vb6Value(1), new Vb6Value(5L), new Vb6Value(0L), new Vb6Value(1L), new Vb6Value(5L)]);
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
        AssertDebugLog([operand.EndsWith(".S") ? new Vb6Value(length) : new Vb6Value((int)length)]);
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
        AssertDebugLog([operand.EndsWith(".S") ? new Vb6Value(length) : new Vb6Value((int)length)]);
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
        AssertDebugLog([new Vb6Value(4)]);
    }

    [Fact]
    public async Task A_late_bound_class_field_keeps_its_text_length()
    {
        await RunClasses("Dim c As Object\nSet c = New Class1\nc.N = 9\nDebug.Print Len(c.N)\n",
            ("Class1", "Public N As Long"));
        AssertDebugLog([new Vb6Value(1L)]);
    }

    [Theory]
    [InlineData("TIn", "X")]
    [InlineData("TOut", "Inner.X")]
    public async Task A_type_field_returns_its_declared_size(string type, string field)
    {
        await Run($"""
            {Types}
            Sub Main()
                Dim t As {type}
                t.{field} = 123456
                Debug.Print Len(t.{field})
            End Sub
            Main
            """);
        AssertDebugLog([new Vb6Value(4)]);
    }

    [Fact]
    public async Task A_nested_field_of_a_module_level_type_returns_its_declared_size()
    {
        await Run($"""
            {Types}
            Private t As TOut
            Sub Main()
                t.Inner.X = 123456
                Debug.Print Len(t.Inner.X)
            End Sub
            Main
            """);
        AssertDebugLog([new Vb6Value(4)]);
    }

    [Theory]
    [InlineData("TIn", "X")]
    [InlineData("TOut", "Inner.X")]
    public async Task A_with_relative_type_field_returns_its_declared_size(string type, string field)
    {
        await Run($"""
            {Types}
            Sub Main()
                Dim t As {type}
                t.{field} = 123456
                With t
                    Debug.Print Len(.{field})
                End With
            End Sub
            Main
            """);
        AssertDebugLog([new Vb6Value(4)]);
    }

    [Theory]
    [InlineData("n", "Long", "n&", 123456, 4L)]
    [InlineData("m", "Integer", "m%", 12345, 2L)]
    public async Task A_type_character_read_returns_its_declared_size(string name, string type, string operand, int value, long size)
    {
        await Run($"Dim {name} As {type}\n{name} = {value}\nDebug.Print Len({operand})");
        AssertDebugLog([new Vb6Value((int)size)]);
    }

    [Theory]
    [InlineData("N", "k.N = 123456")]
    [InlineData("I", "k.I = 12345")]
    [InlineData("P", "")]
    public async Task A_measured_numeric_member_of_a_typed_class_requires_a_variable(string member, string assignment)
    {
        var act = async () => await RunClasses($"Dim k As New Class1\n{assignment}\nDebug.Print Len(k.{member})",
            ("Class1", Class1));
        (await act.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should()
            .Contain("Variable required - can't assign to this expression");
    }

    // VB6 SP6, native and p-code, 2026-12-14 (#7031's measurement): a field or Property Get of every other numeric type
    // is "Variable required" too. Integer's Property Get wasn't in the probe; every type that was refuses.
    [Theory]
    [InlineData("Byte", "200")]
    [InlineData("Boolean", "True")]
    [InlineData("Currency", "123456")]
    [InlineData("Date", "#1/1/2000#")]
    [InlineData("Single", "123456")]
    [InlineData("Double", "123456")]
    public async Task A_numeric_field_of_a_typed_class_requires_a_variable(string type, string value)
    {
        var act = async () => await RunClasses($"Dim k As New Class1\nk.M = {value}\nDebug.Print Len(k.M)",
            ("Class1", $"Public M As {type}"));
        (await act.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should()
            .Contain("Variable required - can't assign to this expression");
    }

    [Theory]
    [InlineData("Byte", "200")]
    [InlineData("Boolean", "True")]
    [InlineData("Currency", "123456")]
    [InlineData("Date", "#1/1/2000#")]
    [InlineData("Single", "123456")]
    [InlineData("Double", "123456")]
    [InlineData("Integer", "12345")]
    public async Task A_numeric_getter_of_a_typed_class_requires_a_variable(string type, string value)
    {
        var act = async () => await RunClasses("Dim k As New Class1\nDebug.Print Len(k.P)",
            ("Class1", $"Public Property Get P() As {type}\nP = {value}\nEnd Property"));
        (await act.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should()
            .Contain("Variable required - can't assign to this expression");
    }

    [Fact]
    public async Task A_variant_field_of_a_typed_class_keeps_its_text_length()
    {
        await RunClasses("Dim k As New Class1\nk.V = 12345\nDebug.Print Len(k.V)",
            ("Class1", "Public V As Variant"));
        AssertDebugLog([new Vb6Value(5L)]);
    }

    [Fact]
    public async Task A_string_field_of_a_typed_class_keeps_its_text_length()
    {
        await RunClasses("Dim k As New Class1\nk.S = \"abc\"\nDebug.Print Len(k.S)",
            ("Class1", "Public S As String"));
        AssertDebugLog([new Vb6Value(3L)]);
    }

    [Fact]
    public async Task A_with_relative_object_field_keeps_its_text_length()
    {
        await RunClasses("""
            Dim k As New Class1
            k.X = 123456
            With k
                Debug.Print Len(.X)
            End With
            """, ("Class1", "Public X As Long"));
        AssertDebugLog([new Vb6Value(6L)]);
    }

    // Whatever gives a Variant has its text's length, however it's written (VB6 SP6, native and p-code, #8986).
    [Theory]
    [InlineData("12345", 5L)]
    [InlineData("2.5", 3L)]
    [InlineData("True", 4L)]
    [InlineData("CByte(7)", 1L)]
    [InlineData("CCur(1.5)", 3L)]
    [InlineData("Empty", 0L)]
    public async Task A_Variant_from_a_Get_or_a_Function_has_its_texts_length(string value, long length)
    {
        string[] written = ["PV", "PT", "FV", "FV()", "M.PV", "M.FV", "M.FV()", "k.PV", "k.FV", "k.FV()", "o.PV", "o.FV()", "(PV)"];
        var members = $"Public Property Get PV()\nPV = {value}\nEnd Property\nPublic Function FV()\nFV = {value}\nEnd Function\n";
        var module = "Attribute VB_Name = \"M\"\n" + members + $"Public Property Get PT() As Variant\nPT = {value}\nEnd Property\n"
            + "Sub Main()\nDim k As New K1, o As Object\nSet o = k\n" + string.Concat(written.Select(e => $"Debug.Print Len({e})\nDebug.Print LenB({e})\n")) + "End Sub\n";

        await RunModulesAndClasses("M.Main", [("M", module)], [("K1", members)]);

        AssertDebugLog([.. written.SelectMany(_ => new[] { new Vb6Value(length), new Vb6Value(length * 2) })]);
    }

    // A Variant parameter that shares a typed variable is a Variant to Len too (VB6 SP6, native and p-code, #8986).
    [Theory]
    [InlineData("Long", "12345", 5L)]
    [InlineData("Integer", "123", 3L)]
    [InlineData("Double", "2.5", 3L)]
    [InlineData("Single", "1.25", 4L)]
    [InlineData("Boolean", "True", 4L)]
    [InlineData("Currency", "1.5", 3L)]
    [InlineData("Byte", "7", 1L)]
    [InlineData("String", "\"abcdef\"", 6L)]
    [InlineData("String * 5", "\"ab\"", 5L)]
    public async Task A_Variant_parameter_has_its_texts_length(string type, string value, long length)
    {
        await Run($"Dim n As {type}\nn = {value}\nUntyped n\nTyped n\nLeft_ n\nOn_ n\nCopied n\n"
            + "Private Sub Untyped(x)\nDebug.Print Len(x)\nDebug.Print LenB(x)\nEnd Sub\n"
            + "Private Sub Typed(x As Variant)\nUntyped x\nEnd Sub\nPrivate Sub Left_(Optional x)\nUntyped x\nEnd Sub\n"
            + "Private Sub On_(x)\nTyped x\nEnd Sub\nPrivate Sub Copied(ByVal x)\nDebug.Print Len(x)\nDebug.Print LenB(x)\nEnd Sub\n");

        AssertDebugLog([.. Enumerable.Repeat(new[] { new Vb6Value(length), new Vb6Value(length * 2) }, 5).SelectMany(pair => pair)]);
    }
}
