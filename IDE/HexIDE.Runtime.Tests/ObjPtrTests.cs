using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Relations measured with vb6.exe SP6, native and p-code: #2622, with measuring PRs #2624 and #2628.
// These numbers are identities, so no test pins an address.
public class ObjPtrTests : BaseVBTestFixture
{
    // #7577, SP6 native and p-code: docs/vb6-fidelity-oracle/objptr-strptr-and-varptr-by-their-relations.md.
    [Theory]
    [InlineData("Byte")]
    [InlineData("Long")]
    [InlineData("Double")]
    [InlineData("Currency")]
    [InlineData("Boolean")]
    [InlineData("Date")]
    public async Task Typed_non_objects_raise_type_mismatch(string type)
    {
        await Run($"Dim v As {type}\nOn Error Resume Next\nDim p As Long\np = ObjPtr(v)\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value(13L)]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("v = 5&")]
    [InlineData("v = Null")]
    public async Task Measured_non_object_Variants_raise_object_required(string assign)
    {
        await Run($"Dim v As Variant\n{assign}\nOn Error Resume Next\nDim p As Long\np = ObjPtr(v)\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value(424L)]);
    }

    // An undeclared variable reads as Empty from its first use (#171, #1505).
    [Fact]
    public async Task ObjPtr_of_an_implicit_Variant_raises_object_required_on_first_use()
    {
        await Run("Dim p As Long: On Error Resume Next: p = ObjPtr(unknownName): Debug.Print Err.Number");
        AssertDebugLog([new Vb6Value(424L)]);
    }

    [Fact]
    public async Task Variant_holding_Nothing_has_zero_identity()
    {
        await Run("Dim v As Variant: Set v = Nothing: Debug.Print ObjPtr(v) = 0");
        AssertDebugLog([true]);
    }

    [Fact]
    public async Task Variant_holding_a_Collection_shares_its_identity()
    {
        await Run("Dim c As New Collection, v As Variant: Set v = c: Debug.Print ObjPtr(v) <> 0 And ObjPtr(v) = ObjPtr(c)");
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("Debug.Print ObjPtr(Nothing) = 0")]
    [InlineData("Dim o As Object: Debug.Print ObjPtr(o) = 0")]
    [InlineData("Dim o As Object: Set o = Nothing: Debug.Print ObjPtr(o) = 0")]
    public async Task Nothing_has_zero_identity(string code)
    {
        await Run(code);
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("Debug.Print ObjPtr(c) <> 0")]
    [InlineData("Debug.Print ObjPtr(o) = ObjPtr(c)")]
    [InlineData("Debug.Print ObjPtr(c) <> ObjPtr(d)")]
    public async Task Live_objects_have_distinct_identities_shared_by_aliases(string assertion)
    {
        await RunClasses("""
            Dim c As Class1, d As Class1, o As Object
            Set c = New Class1
            Set d = New Class1
            Set o = c
            """ + Environment.NewLine + assertion, ("Class1", "Public Name As String"));
        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("Nothing")]
    [InlineData("c")]
    public async Task Result_is_a_Long(string operand)
    {
        await Run("""
            Dim c As Collection
            Set c = New Collection
            """ + Environment.NewLine + $"Debug.Print TypeName(ObjPtr({operand}))");
        AssertDebugLog(["Long"]);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("\"a\"")]
    public async Task Measured_non_objects_raise_runtime_type_mismatch(string operand)
    {
        await Run("""
            On Error Resume Next
            Dim p As Long
            """ + Environment.NewLine + $"p = ObjPtr({operand})" + Environment.NewLine + "Debug.Print Err.Number");
        AssertDebugLog([new Vb6Value(13L)]);
    }

    [Theory]
    [InlineData("ObjPtr(Null)")]
    [InlineData("ObjPtr(Empty)")]
    [InlineData("ObjPtr(True)")]
    [InlineData("ObjPtr(5&)")]
    [InlineData("ObjPtr(1#)")]
    [InlineData("ObjPtr(Array(1))")]
    public async Task Unmeasured_shapes_are_explicitly_refused(string call)
    {
        Func<Task> run = () => Run("Debug.Print " + call);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*unmeasured*#7708*");
    }
}
