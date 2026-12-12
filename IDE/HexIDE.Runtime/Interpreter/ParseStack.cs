using System.Runtime.ExceptionServices;
using System.Threading;

namespace HexIDE.Runtime.Interpreter;

// Parsing and declaration collection are synchronous; execution stays on its caller's thread (#3210).
internal static class ParseStack
{
    internal const int StackSize = 64 * 1024 * 1024;
    // #3210 measured ~2.8 KB per If (five rule frames), ~3.6 KB per parenthesis.
    // Budget the smaller per-rule cost with a 3x margin; the physical probe covers heavier rules.
    internal const int MaxRuleDepth = StackSize / (3 * 560);

    /// <summary>
    /// How many parse threads may hold their stacks at once. A 32-bit process has 2 GiB of address space, and 36 parses
    /// at once ran out of it, each reserving 64 MiB (#6878). A 64-bit process isn't limited.
    /// </summary>
    internal static readonly int MaxThreadsAtOnce = Environment.Is64BitProcess ? int.MaxValue : 4;

    private static readonly SemaphoreSlim? Slots = Environment.Is64BitProcess ? null : new SemaphoreSlim(MaxThreadsAtOnce);
    [ThreadStatic] private static bool sized;

    internal static T Run<T>(Func<T> work)
    {
        // A parse inside a parse runs on the thread it's on, so it never waits for a slot: one can't wait for another.
        if (sized)
            return work();
        Slots?.Wait();
        try
        {
            T result = default!;
            ExceptionDispatchInfo? error = null;
            var worker = new Thread(() =>
            {
                sized = true;
                try { result = work(); }
                catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
            }, StackSize) { IsBackground = true, Name = "HexIDE runtime parse" };
            worker.Start();
            worker.Join();
            error?.Throw();
            return result;
        }
        finally
        {
            Slots?.Release();
        }
    }

    internal static int RuleDepth => sized ? MaxRuleDepth : ParseDepthGuard.DefaultMaxDepth;
}
