using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Enum array rows X1–X5 from #6400 and ByRef rows from the enum oracle
/// (docs/vb6-fidelity-oracle/enums.md, #6378), measured with VB6 SP6, native and p-code.
/// </summary>
public class EnumArraysAndByRefTests : BaseVBTestFixture
{
    private const string Declarations = """
        Public Enum MyEnum
            meA = 1
            meB = 2
        End Enum
        Public Enum EOne
            e1A = 1
        End Enum
        Public Enum ETwo
            e2A = 1
        End Enum
        Public Type TRec
            f As MyEnum
        End Type
        Public Sub P(e As MyEnum)
            e = 42
        End Sub
        Public Sub Q(n As Long)
            n = 42
        End Sub
        Public Sub R(e As EOne)
            e = 42
        End Sub
        """;

    private async Task RunMain(string body, (string Name, string Code)[]? classes = null)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv,
            $"Option Explicit\nSub Main()\n{body}\nEnd Sub\n", "Module1", [("Module2", Declarations)], classes ?? []);
        await vb.RunStartupSubMain();
    }

    [Fact]
    public async Task X1_An_enum_array_and_its_elements_have_Long_type()
    {
        await RunMain("""
            Dim a(2) As MyEnum
            Debug.Print TypeName(a(1))
            Debug.Print TypeName(a)
            Debug.Print VarType(a(1))
            """);

        AssertDebugLog(["Long", "Long()", new Vb6Value(3L)]);
    }

    [Fact]
    public async Task X2_An_enum_array_element_rounds_a_fraction_on_store()
    {
        await RunMain("""
            Dim a(2) As MyEnum
            a(1) = 2.6
            Debug.Print a(1)
            Debug.Print TypeName(a(1))
            """);

        AssertDebugLog([new Vb6Value(3L), "Long"]);
    }

    [Fact]
    public async Task X3_Redim_keeps_the_Long_element_type_and_ByRef_shares_the_element()
    {
        await RunMain("""
            Dim a() As MyEnum
            ReDim a(2)
            a(1) = 1
            Q a(1)
            Debug.Print a(1)
            Debug.Print TypeName(a)
            """);

        AssertDebugLog([new Vb6Value(42L), "Long()"]);
    }

    [Fact]
    public async Task X4_An_enum_array_element_is_shared_with_a_ByRef_parameter_of_its_enum_type()
    {
        await RunMain("""
            Dim a(2) As MyEnum
            a(1) = 1
            P a(1)
            Debug.Print a(1)
            """);

        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Fact]
    public async Task X5_An_overflowing_store_leaves_the_enum_array_element_at_zero()
    {
        await RunMain("""
            Dim a(2) As MyEnum
            On Error Resume Next
            a(1) = 3000000000#
            Debug.Print Err.Number
            Debug.Print a(1)
            """);

        AssertDebugLog([new Vb6Value(6L), new Vb6Value(0L)]);
    }

    // VB6 SP6 measurements for #6400 rows R1–R5, native and p-code (oracle PR #6412).
    [Theory]
    [InlineData("Dim a() As MyEnum\nReDim a(2) As MyEnum")] // R1
    [InlineData("ReDim a(2) As MyEnum")]                    // R2
    public async Task Redim_As_enum_creates_a_Long_array(string declarations)
    {
        await RunMain($"""
            {declarations}
            a(1) = 2.6
            Debug.Print a(1)
            Debug.Print TypeName(a)
            """);

        AssertDebugLog([new Vb6Value(3L), "Long()"]);
    }

    [Theory]
    [InlineData("Long", "MyEnum")]  // R3
    [InlineData("MyEnum", "Long")]  // R4
    [InlineData("MyEnum", "EOne")]  // R5
    public async Task Redim_As_refuses_a_changed_enum_array_type(string declaredType, string requestedType)
    {
        var run = () => RunMain($"Dim a() As {declaredType}\nReDim a(2) As {requestedType}");

        (await run.Should().ThrowAsync<VBCompileErrorException>())
            .WithMessage("*Can't change data types of array elements*");
    }

    [Theory]
    [InlineData("Dim v As Long", "Q", "v")]             // 0
    [InlineData("Dim v As Long", "P", "v")]             // 1
    [InlineData("Dim v As MyEnum", "Q", "v")]           // 2
    [InlineData("Dim v As ETwo", "R", "v")]             // 3
    [InlineData("Dim t As TRec", "Q", "t.f")]           // 6a
    [InlineData("Dim a(2) As MyEnum", "Q", "a(1)")]      // 6b
    [InlineData("Dim v As VbMsgBoxStyle", "Q", "v")]    // 7
    public async Task Enum_and_Long_arguments_are_shared_with_enum_and_Long_ByRef_parameters(
        string declaration, string procedure, string argument)
    {
        await RunMain($"{declaration}\n{argument} = 1\n{procedure} {argument}\nDebug.Print {argument}");

        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Fact]
    public async Task Row_5_An_enum_constant_keeps_its_value_when_passed_ByRef()
    {
        await RunMain("P meA\nDebug.Print meA");

        AssertDebugLog([new Vb6Value(1L)]);
    }

    [Fact]
    public async Task Row_8_A_class_method_with_an_enum_ByRef_parameter_shares_a_Long_variable()
    {
        const string classCode = """
            Public Enum CE
                ceA = 1
            End Enum
            Public Sub M(e As CE)
                e = 42
            End Sub
            """;
        await RunMain("""
            Dim o As New Class1
            Dim v As Long
            v = 1
            o.M v
            Debug.Print v
            """, [("Class1", classCode)]);

        AssertDebugLog([new Vb6Value(42L)]);
    }
}
