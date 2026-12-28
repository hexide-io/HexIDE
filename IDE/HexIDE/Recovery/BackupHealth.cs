using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace HexIDE.Recovery;

/// <summary>
/// Whether this run's unsaved work is being backed up, and if it isn't, why: what the status bar shows (hexide-io/HexIDE#8591).
/// </summary>
internal sealed class BackupHealth
{
    // The writer finds one out on its own thread, and a capture on the UI thread.
    private readonly Lock gate = new();
    private string? kind;
    private string? problem;

    /// <summary>The IDE's own.</summary>
    internal static BackupHealth Current { get; } = new();

    /// <summary>Why unsaved work isn't backed up, in the system's words, or null while it is or nothing is unsaved.</summary>
    internal string? Problem => Volatile.Read(ref problem);

    /// <summary>Raised when <see cref="Problem"/> changes, on whatever thread found out.</summary>
    internal event Action? Changed;

    /// <summary>Records how the last try went, null for well, and says whether that is news.</summary>
    /// <remarks>
    /// One that the system refused is judged by its kind, since its words name the file: every write has a temporary name of its
    /// own, so on a full disk no two messages are the same. The name is left out of what is shown.
    /// </remarks>
    internal bool Report(Exception? error)
    {
        var found = error is null ? null : error.GetType().FullName + error.HResult
            + (error is IOException or UnauthorizedAccessException ? "" : error.Message);
        lock (gate)
        {
            if (kind == found)
                return false;
            kind = found;
            Volatile.Write(ref problem, error is null ? null : TemporaryName.Replace(error.Message, ""));
        }
        Changed?.Invoke();
        return true;
    }

    // What AtomicFileWriter puts after the name of the file it writes.
    private static readonly Regex TemporaryName = new(@"\.[0-9a-f]{32}\.tmp", RegexOptions.CultureInvariant);
}
