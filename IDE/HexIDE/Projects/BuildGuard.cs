using Serilog;

namespace HexIDE.Projects;

/// <summary>
/// One build at a time in this IDE, whichever way it builds. File > Make, Make With and Make Project Group build a packaged
/// copy; Make with VB6, Start with VB6 and make and start build in place (#7482). A build holds the guard from its start
/// until it ends, and one that starts its program holds it until the program has started and been recorded.
/// </summary>
/// <remarks>
/// While a build that starts its program ran, a Make of another project aimed at that program's path could write over it.
/// The build then started that program, and recorded it as its own last run, which exempts it from the replace question
/// (#7549). Each kind of build had its own guard, or none, so neither saw the other.
/// </remarks>
public sealed class BuildGuard
{
    private int held;

    /// <summary>Whether a build holds the guard.</summary>
    public bool IsHeld => Volatile.Read(ref held) != 0;

    /// <summary>Raised when a build takes the guard and when it lets it go, so commands that build can requery.</summary>
    public event Action? Changed;

    /// <summary>Takes the guard, or returns false if a build holds it. A caller that took it lets it go with <see cref="Exit"/>.</summary>
    internal bool TryEnter()
    {
        if (Interlocked.CompareExchange(ref held, 1, 0) != 0)
            return false;
        Announce();
        return true;
    }

    internal void Exit()
    {
        Volatile.Write(ref held, 0);
        Announce();
    }

    /// <summary>Runs <paramref name="build"/> holding the guard, or returns what <paramref name="refused"/> gives if a build holds it.</summary>
    internal async Task<T> RunAsync<T>(Func<Task<T>> build, Func<T> refused)
    {
        if (!TryEnter())
            return refused();
        try
        {
            return await build();
        }
        finally
        {
            Exit();
        }
    }

    // A handler that throws must not leave the guard taken, or no build could start again until the IDE restarts.
    private void Announce()
    {
        try
        {
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "BuildGuard: a Changed handler threw");
        }
    }
}
