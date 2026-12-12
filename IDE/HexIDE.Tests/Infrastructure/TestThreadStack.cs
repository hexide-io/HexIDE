using System.Runtime.CompilerServices;
using HexIDE.IDE;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// How much stack VB code gets on the current thread before Error 28, measured rather than read: the bytes a recursion
/// can take before <see cref="RuntimeHelpers.TryEnsureSufficientExecutionStack"/> refuses, which is the probe the
/// interpreter's Error 28 uses (#6034).
/// </summary>
/// <remarks>
/// Each level takes a <see cref="Step"/> of its own, so the result is a lower bound: it leaves out each frame's own few
/// hundred bytes, what the thread used before the call, and the headroom the probe keeps.
/// </remarks>
internal static class TestThreadStack
{
    private const int Step = 16 * 1024;

    /// <summary>
    /// The stack <c>IDE/Directory.Build.props</c> gives a 32-bit test host's threads, which can't each reserve the UI
    /// thread's 64 MiB in 2 GiB of address space (#6878).
    /// </summary>
    public const long ThirtyTwoBitBytes = 16L * 1024 * 1024;

    /// <summary>
    /// The least the test projects' threads may have, less 2 MiB for what's left out: the IDE's UI thread, or in a
    /// 32-bit process <see cref="ThirtyTwoBitBytes"/>.
    /// </summary>
    public static long ProductBytes => (Environment.Is64BitProcess ? UiThread.StackBytes : ThirtyTwoBitBytes) - 2L * 1024 * 1024;

    public static long UsableBytes() => (long)Levels(0) * Step;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Levels(int level)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            return level;
        Span<byte> step = stackalloc byte[Step];
        step.Fill(1);
        // Read after the call, so the step stays on the stack and the call can't become a jump.
        return Levels(level + 1) + step[Step - 1] - 1;
    }
}

/// <summary>
/// The test projects give every thread the IDE's UI-thread stack, through <c>System.Threading.DefaultStackSize</c> in
/// <c>IDE/Directory.Build.props</c> (#6034). Without it a pool thread had 1.5 MiB on Windows and 8 MiB on Linux, and a
/// program that runs in the IDE raised Error 28 in a Windows test alone. This fails if the setting stops reaching them.
/// In a 32-bit process the setting is 16 MiB, so this checks for that instead (#6878).
/// </summary>
public class TestThreadStackTests
{
    [Fact]
    public async Task A_pool_thread_has_the_IDE_s_UI_thread_stack()
    {
        var bytes = await Task.Run(TestThreadStack.UsableBytes, TestContext.Current.CancellationToken);
        bytes.Should().BeGreaterThanOrEqualTo(TestThreadStack.ProductBytes,
            "programs in the IDE run on a {0}-byte stack, and the tests run them on pool threads", UiThread.StackBytes);
    }
}
