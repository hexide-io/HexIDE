using System.Diagnostics;
using System.IO;

namespace HexIDE.Tests.Infrastructure;

internal sealed class UnixFifo(string path) : IAsyncDisposable
{
    private Task? pending;

    internal static async Task<UnixFifo> Create(string path)
    {
        File.Delete(path);
        using var process = Process.Start("mkfifo", [path])!;
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        process.ExitCode.Should().Be(0);
        return new UnixFifo(path);
    }

    internal async Task Run(Func<Task> read)
    {
        pending = Task.Run(read, TestContext.Current.CancellationToken);
        await pending.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        // #5974 measured a read/write open releasing a reader blocked in open without blocking cleanup itself.
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite)) { }
        try
        {
            if (pending is not null)
            {
                // Cleanup must observe the released worker even if the test was cancelled or timed out.
#pragma warning disable xUnit1051
                try { await pending.WaitAsync(TimeSpan.FromSeconds(10)); }
#pragma warning restore xUnit1051
                catch (Exception) when (pending.IsCompleted) { }
            }
        }
        finally { File.Delete(path); }
    }
}
