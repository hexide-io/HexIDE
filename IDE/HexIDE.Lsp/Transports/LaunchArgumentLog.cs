using System.Diagnostics;
using HexIDE.Shared;

namespace HexIDE.Lsp;

/// <summary>
/// How a launched server's arguments reach the log (#7652): their count at Information, and the arguments themselves
/// at Debug only.
/// </summary>
/// <remarks>
/// A server can be given a key on its command line, and nothing can tell a key from any other argument. A rule that
/// looks for <c>--api-key</c> misses <c>-k</c>, <c>token=</c> and a bare positional value. The IDE's log is kept at
/// Information unless <c>HEXIDE_LOG_LEVEL</c> says otherwise (<c>LoggingSetup.GetMinimumLevel</c>), and it is what people
/// attach to a bug report, so the arguments stay below it. Someone diagnosing a start can raise the level.
/// </remarks>
internal static class LaunchArgumentLog
{
    /// <summary>How many arguments the process gets.</summary>
    internal static int Count(ProcessStartInfo startInfo) =>
        startInfo.ArgumentList.Count > 0 ? startInfo.ArgumentList.Count : Count(startInfo.Arguments);

    /// <summary>The arguments as one line, for the Debug log.</summary>
    internal static string Text(ProcessStartInfo startInfo) =>
        startInfo.ArgumentList.Count > 0
            ? string.Join(" ", startInfo.ArgumentList.Select(a => a.Length == 0 || a.Any(char.IsWhiteSpace) ? $"\"{a}\"" : a))
            : startInfo.Arguments;

    /// <summary>How many arguments one command-line string holds.</summary>
    internal static int Count(string? arguments) => ToolStart.Split(arguments).Count;
}
