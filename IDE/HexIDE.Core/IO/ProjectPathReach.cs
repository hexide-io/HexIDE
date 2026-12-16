using System;

namespace HexIDE.IO;

/// <summary>
/// What a path that a project or group file names may reach when HexIDE opens it (#5920). A downloaded file chooses these
/// paths, so three shapes are refused on their text alone, before anything touches them: even asking whether a network
/// path exists contacts its host, and Windows offers that host the user's credentials as it connects.
/// </summary>
/// <remarks>
/// The text is judged as the file wrote it, with either separator. Another computer is refused on every host: VB6's files
/// are Windows-native, and a project carried to Windows reads them as Windows does. A device or a stream is refused only on
/// Windows, where they are one: elsewhere <c>aux.c</c> and <c>Notes:1.txt</c> are ordinary names, and refusing them
/// protects nothing while it breaks real projects (#5959). A drive-relative path (<c>C:x.vbp</c>) is none of these: it is
/// local, and is left to the caller.
/// </remarks>
public static class ProjectPathReach
{
    /// <summary>Why a path is refused, or <see cref="None"/>.</summary>
    internal enum Refusal
    {
        None,

        /// <summary>Another computer, or the device namespace: two leading separators, as <c>\\host\share</c>,
        /// <c>\\?\</c> and <c>\\.\</c> begin.</summary>
        Network,

        /// <summary>On Windows, a device, as <c>CON</c>, <c>NUL</c> or <c>COM1</c>, in any component, with or without an
        /// extension.</summary>
        Device,

        /// <summary>On Windows, a file's alternate data stream: a <c>:</c> anywhere but a drive letter's.</summary>
        Stream,
    }

    // Windows' reserved names, the superscript COM and LPT ports included. Matched without case.
    private static readonly string[] Devices =
    [
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    ];

    /// <summary>Why <paramref name="path"/>, as a project or group file wrote it, may not be opened, or
    /// <see cref="Refusal.None"/>.</summary>
    internal static Refusal Of(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return Refusal.None;
        if (path.Length >= 2 && IsSeparator(path[0]) && IsSeparator(path[1]))
            return Refusal.Network;
        if (!OperatingSystem.IsWindows())
            return Refusal.None;
        for (var i = 0; i < path.Length; i++)
            if (path[i] == ':' && !(i == 1 && char.IsAsciiLetter(path[0])))
                return Refusal.Stream;
        foreach (var component in path.Split(['\\', '/']))
        {
            // Windows reads a device in the part before the first dot, with trailing spaces ignored: "nul .txt" is NUL.
            var dot = component.IndexOf('.');
            var name = (dot < 0 ? component : component[..dot]).TrimEnd(' ');
            if (Array.Exists(Devices, device => device.Equals(name, StringComparison.OrdinalIgnoreCase)))
                return Refusal.Device;
        }
        return Refusal.None;
    }

    /// <summary>
    /// Whether a file a project or group file names may be opened: not refused on its text (<see cref="Of"/>), and
    /// resolved somewhere local, a link on the way included (<see cref="LocalPath.IsLocal(string?)"/>), or else on the
    /// network share that <paramref name="ownerFolder"/>, the folder of the file that names it, is on: opening that file
    /// already reached the share. Nothing but that share is touched (see <see cref="MayRead"/>).
    /// </summary>
    /// <param name="written">The path as the file wrote it.</param>
    /// <param name="resolved">The full path it resolves to on this host.</param>
    /// <param name="ownerFolder">The folder of the project or group file that names it.</param>
    public static bool MayOpen(string written, string resolved, string ownerFolder) =>
        Of(written) == Refusal.None && MayRead(resolved, ownerFolder);

    /// <summary>
    /// Whether a file found beside a project's own, such as a form's companion binary, may be read (#5946): it resolves
    /// somewhere local, or lies on the share <paramref name="ownerFolder"/> was opened from, which has already been reached.
    /// The second half of <see cref="MayOpen"/>, for a path no project file wrote.
    /// </summary>
    /// <remarks>
    /// A path on that share is walked as a local one is, so a link there whose target leaves it is refused. Through #5929
    /// and #5943 the share was judged by the path's text alone, and a link on it to another host passed (#5946).
    /// </remarks>
    public static bool MayRead(string resolved, string? ownerFolder) =>
        LocalPath.IsLocalOrOn(resolved, LocalPath.ShareOf(ownerFolder));

    /// <summary>
    /// Whether a project's file is there, asked only of a path <see cref="MayRead"/> allows (#7147). One that leads to
    /// another computer counts as absent and is never asked: <see cref="File.Exists(string)"/> goes through every link on
    /// the way, so a member's folder swapped for a link to a share after load had Windows connect to the host.
    /// </summary>
    /// <param name="path">The file, as the project holds it.</param>
    /// <param name="ownerFolder">The folder of the project or group file that names it, as for <see cref="MayRead"/>.</param>
    internal static bool Exists(string path, string? ownerFolder) =>
        MayRead(LocalPath.FullPath(path), ownerFolder) && FileExists(path);

    /// <summary>How <see cref="Exists"/> asks whether a file is there; for tests, which record what is asked (#7147).</summary>
    internal static Func<string, bool> FileExists { get; set; } = File.Exists;

    private static bool IsSeparator(char c) => c is '\\' or '/';
}
