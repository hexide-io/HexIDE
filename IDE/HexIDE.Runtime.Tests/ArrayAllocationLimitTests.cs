using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

[CollectionDefinition(DisableParallelization = true)]
public sealed class ArrayAllocationBudgetCollection;

/// <summary>
/// #7047: an array too big to hold raises 7 before anything is allocated. VB6's limit, its element size times the
/// count over 2,147,483,647 bytes, is reasoned from a 32-bit process's address space. The budget, half of the memory
/// the GC reports available, is HexIDE's own. The budget is process-wide, so these tests run alone.
/// </summary>
[Collection(typeof(ArrayAllocationBudgetCollection))]
public sealed class ArrayAllocationLimitTests : BaseVBTestFixture, IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("hexide-allocation-").FullName;
    private readonly long? previousBudget = VBArray.AllocationBudgetBytesOverride;

    public void Dispose()
    {
        VBArray.AllocationBudgetBytesOverride = previousBudget;
        try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    // Either side of 2,147,483,647 bytes for each size. With the budget lifted only VB6's limit can refuse, and the
    // check allocates nothing either way.
    [Theory]
    [InlineData("Byte", 2_147_483_591L, false)]
    [InlineData("Integer", 1_073_741_823L, false)]
    [InlineData("Integer", 1_073_741_824L, true)]
    [InlineData("Long", 536_870_911L, false)]
    [InlineData("Long", 536_870_912L, true)]
    [InlineData("Double", 268_435_455L, false)]
    [InlineData("Double", 268_435_456L, true)]
    [InlineData("Variant", 134_217_727L, false)]
    [InlineData("Variant", 134_217_728L, true)]
    [InlineData("String * 10", 2_000_000_000L, false)]
    public void VB6s_limit_is_its_element_size_times_the_count(string type, long elements, bool refused)
    {
        VBArray.AllocationBudgetBytesOverride = long.MaxValue;
        (Vb6Value.ValueType Type, Func<Vb6Value>? Default) element = type switch
        {
            "Byte" => (Vb6Value.ValueType.Byte, null),
            "Integer" => (Vb6Value.ValueType.Integer, null),
            "Long" => (Vb6Value.ValueType.Long, null),
            "Double" => (Vb6Value.ValueType.Double, null),
            "Variant" => (Vb6Value.ValueType.EmptyVariant, null),
            _ => (Vb6Value.ValueType.String, () => FixedLengthString.Initial(10)),
        };

        var check = () => VBArray.EnsureAllocatable(element.Type, element.Default, elements);

        if (refused)
            check.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(7);
        else
            check.Should().NotThrow();
    }

    [Fact]
    public async Task ReDim_beyond_the_budget_raises_7()
    {
        VBArray.AllocationBudgetBytesOverride = 1024 * 1024;
        await Run("Dim a() As Long\nOn Error Resume Next\nReDim a(1 To 1000000) As Long\nDebug.Print CLng(Err.Number)\n");
        AssertDebugLog([new Vb6Value(7L)]);
    }

    // #7047 round 2: include the fixed-length String's storage in the host's estimate.
    [Theory]
    [InlineData(1000, 7L)]
    [InlineData(100, 0L)]
    public async Task ReDim_counts_fixed_length_string_storage(int elements, long error)
    {
        VBArray.AllocationBudgetBytesOverride = 1024 * 1024;
        await Run($$"""
            Dim s() As String * 1000
            On Error Resume Next
            ReDim s(1 To {{elements}})
            Debug.Print CLng(Err.Number)
            """);
        AssertDebugLog([new Vb6Value(error)]);
    }

    // #7047 round 2: the Type's array field fits on its own, but 100 copies exceed the host's budget.
    [Fact]
    public async Task ReDim_counts_array_fields_in_a_type()
    {
        VBArray.AllocationBudgetBytesOverride = 1024 * 1024;
        await Run("""
            Private Type Row
                a(1 To 1000) As Long
            End Type

            Dim t() As Row
            On Error Resume Next
            ReDim t(1 To 100)
            Debug.Print CLng(Err.Number)
            """);
        AssertDebugLog([new Vb6Value(7L)]);
    }

    [Fact]
    public async Task ReDim_counts_fixed_length_strings_in_a_types_array_field()
    {
        VBArray.AllocationBudgetBytesOverride = 1024 * 1024;
        await Run("""
            Private Type Row
                a(1 To 100) As String * 1000
            End Type

            Dim t() As Row
            On Error Resume Next
            ReDim t(1 To 6)
            Debug.Print CLng(Err.Number)
            """);
        AssertDebugLog([new Vb6Value(7L)]);
    }

    [Fact]
    public void A_managed_estimate_past_long_max_raises_7()
    {
        VBArray.AllocationBudgetBytesOverride = long.MaxValue;
        // #7047 round 2: exercise the budget check without allocating the array.
        var check = () => VBArray.EnsureAllocatable(Vb6Value.ValueType.String,
            () => FixedLengthString.Initial(1000), long.MaxValue / 2000 + 1);

        check.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(7);
    }

    // The new storage is built before the old is let go, so Preserve is held to the budget too, and is left as it was.
    [Fact]
    public async Task ReDim_Preserve_beyond_the_budget_raises_7_and_keeps_the_array()
    {
        VBArray.AllocationBudgetBytesOverride = 1024 * 1024;
        await Run("""
            Dim a() As Long
            ReDim a(1 To 10)
            a(10) = 5
            On Error Resume Next
            ReDim Preserve a(1 To 1000000)
            Debug.Print CLng(Err.Number)
            Debug.Print UBound(a)
            Debug.Print a(10)
            """);
        AssertDebugLog([new Vb6Value(7L), new Vb6Value(10L), new Vb6Value(5L)]);
    }

    // A descriptor of 1,000,000 Longs in a 10-byte record. HexIDE's budget refuses it as R1's 2,147,483,647 did in
    // vb6.exe: 7, the file where it was, and the array still unallocated.
    [Fact]
    public async Task Random_Get_beyond_the_budget_raises_7_and_leaves_the_array_unallocated()
    {
        VBArray.AllocationBudgetBytesOverride = 1024 * 1024;
        var path = Path.Combine(dir, "budget.dat");
        File.WriteAllBytes(path, Convert.FromHexString("010040420F0000000000"));
        await Run($$"""
            Dim a() As Long, bound As Long
            Open "{{path}}" For Random As #1 Len = 32
            On Error Resume Next
            Get #1, 1, a
            Debug.Print CLng(Err.Number)
            Debug.Print CLng(Seek(1))
            Err.Clear
            bound = UBound(a)
            Debug.Print CLng(Err.Number)
            Close #1
            """);
        AssertDebugLog([new Vb6Value(7L), new Vb6Value(1L), new Vb6Value(9L)]);
    }

    // The same through a Variant in a Binary file, as R3 did in vb6.exe: 7, and the Variant still Empty.
    [Fact]
    public async Task Binary_Get_of_a_Variant_array_beyond_the_budget_raises_7_and_leaves_it_empty()
    {
        VBArray.AllocationBudgetBytesOverride = 1024 * 1024;
        var path = Path.Combine(dir, "budget.bin");
        File.WriteAllBytes(path, Convert.FromHexString("0320010040420F0000000000"));
        await Run($$"""
            Dim v As Variant
            Open "{{path}}" For Binary As #1
            On Error Resume Next
            Get #1, 1, v
            Debug.Print CLng(Err.Number)
            Debug.Print CLng(Seek(1))
            Debug.Print CLng(VarType(v))
            Close #1
            """);
        AssertDebugLog([new Vb6Value(7L), new Vb6Value(1L), new Vb6Value(0L)]);
    }
}
