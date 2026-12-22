using System.Diagnostics;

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

    /// <summary>
    /// How many arguments one command-line string holds, split as .NET splits <see cref="ProcessStartInfo.Arguments"/>
    /// for a child: by spaces and tabs outside double quotes, where a quote after an odd number of backslashes is a
    /// literal one.
    /// </summary>
    internal static int Count(string? arguments)
    {
        if (string.IsNullOrEmpty(arguments)) return 0;

        var count = 0;
        var i = 0;
        while (i < arguments.Length)
        {
            while (i < arguments.Length && arguments[i] is ' ' or '\t') i++;
            if (i == arguments.Length) break;

            count++;
            var quoted = false;
            while (i < arguments.Length && (quoted || arguments[i] is not (' ' or '\t')))
            {
                if (arguments[i] == '\\')
                {
                    var backslashes = 0;
                    while (i < arguments.Length && arguments[i] == '\\') { backslashes++; i++; }
                    // An odd run escapes the quote after it, which is then part of the argument.
                    if (backslashes % 2 == 1 && i < arguments.Length && arguments[i] == '"') i++;
                    continue;
                }
                if (arguments[i] == '"') quoted = !quoted;
                i++;
            }
        }
        return count;
    }
}
