using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using HexIDE.Shared;

namespace HexIDE.Lsp;

internal static partial class LaunchedServerGuard
{
    // Reserve the final 500 ms of Unix disposal's two-second deadline for termination and reaping.
    public static TimeSpan ExitTimeout => TimeSpan.FromSeconds(
        OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() ? 1.5 : 2);

    public static TimeSpan ReapTimeout(Stopwatch disposal) =>
        OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()
            ? TimeSpan.FromMilliseconds(Math.Max(0, 2000 - disposal.Elapsed.TotalMilliseconds))
            : TimeSpan.FromSeconds(2);

    // Raised for each server process a transport starts. Nothing in the IDE listens. The Integration suite's
    // LanguageServerLeakGuard does, and fails the run on any still running at the end (#2530).
    internal static event Action<Process>? Started;

    internal static void NoteStarted(Process process) => Started?.Invoke(process);

    public static void Wrap(ProcessStartInfo start)
    {
        if (!(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())) return;

        var server = start.FileName;
        // Preserve immediate launch failures (and their diagnostics) rather than reporting a guard
        // that started successfully for a server that cannot be executed.
        // ToolStart has made it a full path.
        if (!File.Exists(server)) throw new Win32Exception(2, $"Language server '{server}' was not found.");
        if (Access(server, 1) != 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Language server '{server}' is not executable.");
        var guard = Path.Join(AppContext.BaseDirectory, "HexIDE.LspGuard");
        var prefix = new List<string>();
        const UnixFileMode execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        if (File.Exists(guard) && (File.GetUnixFileMode(guard) & execute) != 0)
            start.FileName = guard;
        else
        {
            start.FileName = ToolStart.Find("dotnet");
            prefix.Add(guard + ".dll");
        }
        prefix.Add("--");
        prefix.Add(server);
        if (start.ArgumentList.Count > 0)
        {
            for (var i = 0; i < prefix.Count; i++) start.ArgumentList.Insert(i, prefix[i]);
        }
        else
            start.Arguments = string.Join(' ', prefix.Select(ToolStart.Quoted)) + " " + start.Arguments;
    }

    public static void Kill(Process process)
    {
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            // The protocol grace period has elapsed: end the guard and its group together.
            // Before setpgid completes there is no such group; fall back to the process tree then.
            if (SendSignal(-process.Id, 9) == 0)
            {
                // During descendant cleanup the guard has left that group.
                try { process.Kill(); } catch (InvalidOperationException) { /* already gone */ }
                return;
            }
        }
        process.Kill(entireProcessTree: true);
    }

    [LibraryImport("libc", EntryPoint = "access", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Access(string path, int mode);

    [LibraryImport("libc", EntryPoint = "kill")]
    private static partial int SendSignal(int pid, int signal);
}
