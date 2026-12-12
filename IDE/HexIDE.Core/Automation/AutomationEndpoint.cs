using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace HexIDE.Automation;

/// <summary>
/// Where an IDE serves automation for one session, and where <c>HexIDE.McpBridge</c> looks for it (#6843). On Windows it
/// is a named pipe; on Linux and macOS a Unix domain socket in a directory private to the user. Its name is a short hash
/// of the user's SID or UID and the session. It carries no user name, because other local users can list
/// <c>\\.\pipe\</c>. Neither <see cref="Address"/> nor <see cref="Directory"/> belongs in a log line or an error: logs
/// go into diagnostic exports, so name the <see cref="Session"/> instead.
/// </summary>
/// <param name="Session">The session it serves, <see cref="DefaultSession"/> when none was named.</param>
/// <param name="Address">The pipe's name (without <c>\\.\pipe\</c>) on Windows, else the socket's absolute path.</param>
/// <param name="Directory">The socket's directory on Linux and macOS, else <see langword="null"/>.</param>
internal sealed record AutomationEndpoint(string Session, string Address, string? Directory)
{
    internal const string DefaultSession = "default";

    /// <summary>The longest session name accepted, so the socket path stays well inside <c>sun_path</c>.</summary>
    internal const int MaxSessionLength = 64;

    /// <summary>
    /// The longest socket path <c>sun_path</c> holds, without its terminating NUL: 104 bytes on macOS, 108 on Linux.
    /// </summary>
    internal static int MaxSocketPathBytes => OperatingSystem.IsMacOS() ? 103 : 107;

    /// <summary>
    /// The session names <c>scripts/dev-ide.ps1</c> accepts: lower case ASCII letters, digits, '.', '_' and '-', starting
    /// with a letter or digit and not ending with '.', and not a Windows device name.
    /// </summary>
    internal static bool IsValidSession(string session)
    {
        if (session.Length is 0 or > MaxSessionLength || session[^1] == '.' || !char.IsAsciiLetterLower(session[0]) && !char.IsAsciiDigit(session[0]))
            return false;
        if (!session.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '_' or '-'))
            return false;
        var stem = session.Split('.')[0];
        return stem is not ("con" or "prn" or "aux" or "nul")
               && !(stem.Length == 4 && (stem.StartsWith("com", StringComparison.Ordinal) || stem.StartsWith("lpt", StringComparison.Ordinal))
                    && char.IsAsciiDigit(stem[3]));
    }

    /// <summary>
    /// The endpoint for <paramref name="session"/>, or <see langword="null"/> with <paramref name="refusal"/> saying why
    /// there is none. The refusal names the session and the limit, never the path.
    /// </summary>
    internal static AutomationEndpoint? For(string? session, out string? refusal, string? socketDirectory = null)
    {
        var name = string.IsNullOrEmpty(session) ? DefaultSession : session;
        if (!IsValidSession(name))
        {
            refusal = $"'{name}' isn't a valid automation session name: use lower-case letters, digits, '.', '_' and '-', " +
                      $"at most {MaxSessionLength} characters.";
            return null;
        }

        if (OperatingSystem.IsWindows())
        {
            refusal = null;
            var sid = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
            return new AutomationEndpoint(name, $"hexide-mcp-{Hash(sid)}-{name}", null);
        }

        var directory = socketDirectory ?? SocketDirectory();
        if (directory is null)
        {
            refusal = $"Automation for session '{name}' has no private directory for its socket: neither XDG_RUNTIME_DIR nor HOME is set.";
            return null;
        }

        var path = Path.Combine(directory, $"{Hash(UnixPeer.EffectiveUserId().ToString(System.Globalization.CultureInfo.InvariantCulture))}-{name}");
        if (Encoding.UTF8.GetByteCount(path) > MaxSocketPathBytes)
        {
            refusal = $"Automation for session '{name}' can't start: its socket path would be longer than the " +
                      $"{MaxSocketPathBytes + 1} bytes a Unix socket address holds. Set XDG_RUNTIME_DIR to a shorter directory.";
            return null;
        }

        refusal = null;
        return new AutomationEndpoint(name, path, directory);
    }

    /// <summary>
    /// <c>$XDG_RUNTIME_DIR/hexide</c>, or <c>~/.local/state/hexide/run</c> where that isn't set or isn't absolute.
    /// </summary>
    internal static string? SocketDirectory()
    {
        var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (!string.IsNullOrEmpty(runtime) && Path.IsPathFullyQualified(runtime))
            return Path.Combine(runtime, "hexide");
        var home = Environment.GetEnvironmentVariable("HOME");
        return !string.IsNullOrEmpty(home) && Path.IsPathFullyQualified(home)
            ? Path.Combine(home, ".local", "state", "hexide", "run")
            : null;
    }

    /// <summary>The first six bytes of the identity's SHA-256, as twelve lower-case hex digits.</summary>
    internal static string Hash(string identity) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)).AsSpan(0, 6));
}
