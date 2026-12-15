using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Measured on VB6 SP6, native and p-code, in #6866 (oracle PR #6939).
public class ProjectQualifiedMemberTests : BaseVBTestFixture
{
    private const string Module2 = """
        Public Value As Long
        Public Const C As Long = 5

        Public Sub Bar(ByVal a As Long)
            Debug.Print "Bar"
            Debug.Print a
        End Sub

        Public Function Fn(ByVal n As Long) As Long
            Debug.Print "Fn"
            Debug.Print n
            Fn = 100 + n
        End Function

        Public Function Fn0() As Long
            Fn0 = 7
        End Function
        """;

    [Theory]
    [InlineData("Project1.Module2.Bar 7", "Bar", 7)]
    [InlineData("Call Project1.Module2.Bar(7)", "Bar", 7)]
    [InlineData("Project1.Module2.Fn 3", "Fn", 3)]
    [InlineData("Project1.Bar 7", "Bar", 7)]
    public async Task Project_qualified_statement_calls_the_procedure(string statement, string name, int argument)
    {
        await RunMain(statement);
        AssertDebugLog([new Vb6Value(name), new Vb6Value((long)argument)]);
    }

    [Theory]
    [InlineData("Project1.Module2.Fn(2)", 2, 102)]
    [InlineData("Project1.Fn(4)", 4, 104)]
    public async Task Project_qualified_function_returns_a_Long(string expression, int argument, int result)
    {
        await RunMain($"Dim x As Variant\nx = {expression}\nDebug.Print x\nDebug.Print TypeName(x)");
        AssertDebugLog([new Vb6Value("Fn"), new Vb6Value((long)argument), new Vb6Value((long)result), new Vb6Value("Long")]);
    }

    [Theory]
    [InlineData("Project1.Module2.Value", 9)]
    [InlineData("Project1.Module2.C", 5)]
    public async Task Project_qualified_variable_or_constant_reads_as_Long(string expression, int result)
    {
        await RunMain($"Dim x As Variant\nx = {expression}\nDebug.Print x\nDebug.Print TypeName(x)");
        AssertDebugLog([new Vb6Value((long)result), new Vb6Value("Long")]);
    }

    [Fact]
    public async Task Project_qualified_assignment_updates_the_module_variable()
    {
        await RunMain("Project1.Module2.Value = 11\nDebug.Print Module2.Value");
        AssertDebugLog([new Vb6Value(11L)]);
    }

    // #6952 measurements on VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/pull/6982
    [Theory]
    [InlineData("Project1.Value = 11", "Module2.Value", 11)]
    [InlineData("Module2.Value = 12", "Project1.Value", 12)]
    public async Task Project_name_alone_qualifies_a_public_module_variable(string assignment, string read, int result)
    {
        await RunMain($"{assignment}\nDebug.Print {read}");
        AssertDebugLog([new Vb6Value((long)result)]);
    }

    [Theory]
    [InlineData("Project1.Fn0")]
    [InlineData("Project1.Module2.Fn0")]
    public async Task Project_qualified_function_without_parentheses_returns_a_Long(string expression)
    {
        await RunMain($"Dim x As Variant\nx = {expression}\nDebug.Print x\nDebug.Print TypeName(x)");
        AssertDebugLog([new Vb6Value(7L), new Vb6Value("Long")]);
    }

    [Fact]
    public async Task Project_qualified_function_without_parentheses_can_be_an_operand()
    {
        await RunMain("Debug.Print Project1.Fn0 + 1");
        Vb6Value.TryNumericToDouble(debug.Should().ContainSingle().Which, out var result).Should().BeTrue();
        result.Should().Be(8);
    }

    [Fact]
    public async Task Project_qualified_class_name_in_As_and_New_creates_the_class()
    {
        await RunProject("""
            Sub Main()
                Dim o As Project1.Class1
                Set o = New Project1.Class1
                Debug.Print TypeName(o)
            End Sub
            """, [("Class1", "Public N As Long\n")]);
        AssertDebugLog([new Vb6Value("Class1")]);
    }

    // The project-qualified call with a With-relative argument was measured in
    // docs/vb6-fidelity-oracle/five-constructs-vb6-builds-that-hexides-grammars-refused.md (#5866).
    [Fact]
    public async Task Project_qualified_call_passes_the_With_relative_value()
    {
        await RunProject("""
            Private Type TWith
                V As Long
            End Type

            Sub Main()
                Dim t As TWith
                t.V = 7
                With t
                    Project1.Module2.Bar .V
                End With
            End Sub
            """);
        AssertDebugLog([new Vb6Value("Bar"), new Vb6Value(7L)]);
    }

    [Theory]
    [InlineData("Q.Module2.Bar 7")]
    [InlineData("Dim Project1 As Long\nProject1.Module2.Bar 7")]
    public async Task Unknown_or_shadowed_project_qualifier_does_not_call_Bar(string statement)
    {
        var error = await Record.ExceptionAsync(() => RunMain(statement));
        (error is VBCompileErrorException or VBRunTimeException).Should().BeTrue();
        debug.Should().BeEmpty();
    }

    private Task RunMain(string statement) => RunProject(
        $"Option Explicit\nSub Main()\nModule2.Value = 9\n{statement}\nEnd Sub\n");

    private Task RunProject(string code, (string Name, string Code)[]? classes = null)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv,
            code, "Module1", [("Module2", Module2)], classes);
        return vb.RunStartupSubMain();
    }
}
