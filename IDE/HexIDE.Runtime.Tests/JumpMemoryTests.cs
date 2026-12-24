using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// The figure is the whole process's memory, so nothing else may run beside it: a batch's Windows on Arm job failed on its neighbours'.
[CollectionDefinition(DisableParallelization = true)]
public sealed class JumpMemoryCollection;

/// <summary>A retry loop made with GoTo (#8047): a jump leaves nothing behind it, on the stack or the heap.</summary>
[Collection(typeof(JumpMemoryCollection))]
public class JumpMemoryTests : BaseVBTestFixture
{
    [Fact]
    public async Task Jumping_back_leaves_nothing_behind()
    {
        const int few = 2_000, many = 22_000;
        await KeptAfter(few);

        // A thread left over from an earlier test may still add to one round. What a jump kept would add to every round.
        var added = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            var before = await KeptAfter(few);
            added = Math.Min(added, await KeptAfter(many) - before);
        }

        // Alone it's about 1 KB, for 20,000 more jumps. The smallest object a jump could keep, on the list that kept it, would be 640,000 bytes.
        added.Should().BeLessThan((many - few) * 20L);
    }

    private async Task<long> KeptAfter(int jumps)
    {
        debug.Clear();
        await Run($"Sub Main()\nDim n As Long\nDo\nAgain: n = n + 1\nIf n < {jumps} Then GoTo Again\nLoop Until True\nDebug.Print CStr(n)\nEnd Sub\nMain");
        AssertDebugLog([new($"{jumps}")]);
        return GC.GetTotalMemory(forceFullCollection: true);
    }
}
