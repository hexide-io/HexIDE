using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HexIDE.Runtime.Making;

/// <summary>
/// A made program's <c>App.PrevInstance</c> (#8695): whether the same file was already running when this process started. A
/// copy in another folder or under another name is another program, whatever its title. On Windows only the same session
/// counts, and there a copy that runs as administrator does too. Measured in
/// docs/vb6-fidelity-oracle/the-app-object--and-the-difference-between-f5-and-a-compiled-exe.md.
/// </summary>
internal static partial class PreviousInstance
{
    /// <summary>One running process: its file, its Windows session (0 elsewhere), and when it started.</summary>
    internal readonly record struct Instance(string? Path, int Session, DateTime Started, int Id)
    {
        /// <summary>
        /// Whether this is an earlier run of the program <paramref name="other"/> is. Two that start together both look before
        /// either is up, and only the later one has a previous instance.
        /// </summary>
        internal bool Precedes(Instance other) =>
            Path is not null && string.Equals(Path, other.Path,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            && Session == other.Session
            && (Started < other.Started || Started == other.Started && Id < other.Id);
    }

    /// <summary>
    /// Asked once, as the program starts, since VB6's answer stays True after the first one has ended. False where the system
    /// won't list its processes: a program that ends itself for no reason is worse than one that runs twice.
    /// </summary>
    internal static bool Exists()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            return Of(self) is { } program && Exists(program, self.ProcessName);
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            return false;
        }
    }

    internal static bool Exists(Instance program, string processName)
    {
        var found = false;
        foreach (var process in Process.GetProcessesByName(processName))
            using (process)
                found = found || Of(process) is { } other && other.Precedes(program);
        return found;
    }

    /// <summary>What there is to know of a process, or null when it has just ended or is somebody else's.</summary>
    internal static Instance? Of(Process process)
    {
        try
        {
            return OperatingSystem.IsWindows()
                ? new Instance(WindowsPath(process.Id), process.SessionId, process.StartTime, process.Id)
                : new Instance(process.MainModule?.FileName, 0, process.StartTime, process.Id);
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            return null;
        }
    }

    private static bool IsUnreadable(Exception e) =>
        e is Win32Exception or InvalidOperationException or NotSupportedException or IOException or UnauthorizedAccessException;

    // Process.MainModule reads the other process's memory, which Windows refuses a plain user when the first copy runs as
    // administrator. This right is given for any process of the same person.
    private static string? WindowsPath(int id)
    {
        const uint queryLimitedInformation = 0x1000;
        using var process = OpenProcess(queryLimitedInformation, false, id);
        if (process.IsInvalid)
            return null;
        var path = new char[short.MaxValue + 1];
        var length = path.Length;
        return QueryFullProcessImageName(process, 0, path, ref length) ? new string(path, 0, length) : null;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(SafeProcessHandle process, uint flags,
        [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2)] char[] path, ref int length);
}
