using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// The figure is the whole process's memory, so nothing else may run beside it.
[CollectionDefinition(DisableParallelization = true)]
public sealed class JumpMemoryCollection;

/// <summary>A retry loop made with GoTo (#8047): a jump leaves nothing behind it, on the stack or the heap.</summary>
[Collection(typeof(JumpMemoryCollection))]
public class JumpMemoryTests : BaseVBTestFixture
{
    public static bool Enabled => Environment.GetEnvironmentVariable("HEXIDE_JUMP_MEMORY_PROBE") == "1";

    // A jump that kept its stack would run out of it long before this many.
    [Fact]
    public Task Jumping_back_many_times_reaches_the_end() => Jump(100_000);

    // Opt-in, because the figure isn't the jumps' alone. Measured 2026-12-24 (#8264): on 32-bit .NET a run can hold about 3 MB until the next one frees it,
    // as many after 62,000 jumps as after 202,000, and a loop with no GoTo did too. A smaller number of jumps had failed two batches on that.
    // On 64-bit the same two kept 10 KB apart. So this compares two long runs, in which only a jump that keeps something can differ by much.
    [Fact(Skip = "Opt-in diagnostic, to be run by itself: set HEXIDE_JUMP_MEMORY_PROBE=1", SkipUnless = nameof(Enabled))]
    public async Task Jumping_back_leaves_nothing_behind()
    {
        const int some = 62_000, many = 202_000;
        await KeptAfter(some);

        var added = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = await KeptAfter(some);
            added = Math.Min(added, await KeptAfter(many) - before);
        }

        // The smallest object a jump could keep, on the list that kept it, would be 20 bytes on 32-bit and 32 on 64-bit.
        added.Should().BeLessThan((many - some) * 16L);
    }

    private async Task<long> KeptAfter(int jumps)
    {
        await Jump(jumps);
        return GC.GetTotalMemory(forceFullCollection: true);
    }

    private async Task Jump(int jumps)
    {
        debug.Clear();
        await Run($"Sub Main()\nDim n As Long\nDo\nAgain: n = n + 1\nIf n < {jumps} Then GoTo Again\nLoop Until True\nDebug.Print CStr(n)\nEnd Sub\nMain");
        AssertDebugLog([new($"{jumps}")]);
    }
}
