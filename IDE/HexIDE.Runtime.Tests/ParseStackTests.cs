using System.Threading;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <see cref="ParseStack"/> parses on a thread with a 64 MiB stack. A 32-bit process can't hold many of those at once in
/// its 2 GiB of address space, so it caps them (#6878), and a 64-bit process doesn't.
/// </summary>
public class ParseStackTests
{
    [Fact]
    public void Only_a_32_bit_process_caps_the_parse_threads() =>
        ParseStack.MaxThreadsAtOnce.Should().Be(Environment.Is64BitProcess ? int.MaxValue : 4);

    [Fact]
    public void Parses_from_many_threads_at_once_stay_within_the_cap()
    {
        const int callers = 8;
        int running = 0, most = 0;
        var go = new ManualResetEventSlim();
        // The callers only wait and call: a small stack each, so they don't take the address space a 32-bit host needs.
        var threads = new List<Thread>();
        try
        {
            for (var i = 0; i < callers; i++)
            {
                var caller = new Thread(() =>
                {
                    go.Wait();
                    ParseStack.Run(() =>
                    {
                        InterlockedMax(ref most, Interlocked.Increment(ref running));
                        Thread.Sleep(50);
                        Interlocked.Decrement(ref running);
                        return 0;
                    });
                }, 256 * 1024) { IsBackground = true };
                caller.Start();
                threads.Add(caller);
            }
        }
        finally
        {
            go.Set();
            threads.ForEach(t => t.Join());
        }

        most.Should().BeLessThanOrEqualTo(ParseStack.MaxThreadsAtOnce);
        most.Should().BeGreaterThan(0);
    }

    [Fact]
    public void A_parse_inside_a_parse_runs_on_the_same_thread()
    {
        var (outer, inner) = ParseStack.Run(() =>
            (Environment.CurrentManagedThreadId, ParseStack.Run(() => Environment.CurrentManagedThreadId)));

        inner.Should().Be(outer, "a nested parse that waited for a slot of its own could wait for ever");
    }

    [Fact]
    public void A_parse_s_exception_reaches_its_caller()
    {
        var parse = () => ParseStack.Run<int>(() => throw new InvalidOperationException("from the parse thread"));

        parse.Should().Throw<InvalidOperationException>().WithMessage("from the parse thread");
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen) { }
    }
}
