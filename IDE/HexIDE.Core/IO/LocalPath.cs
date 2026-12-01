using System;
using System.IO;

namespace HexIDE.IO;

/// <summary>
/// Whether a path can be opened without reaching another machine (#5920, #5932). In Core so that the project loader, a
/// group's projects, the Project Explorer and the type-library readers all ask the same question.
/// </summary>
internal static class LocalPath
{
    /// <summary>
    /// Whether a file can be opened from this path without reaching another machine: fully qualified from a drive root
    /// (<c>X:\</c>) on Windows, or from <c>/</c> elsewhere. Any other root is refused, so not a UNC path
    /// (<c>\\host\share</c> or <c>//host/share</c>), which contacts that host as it opens and hands it the user's
    /// credentials, nor a namespace path (<c>\\?\</c>, <c>\\.\</c>, <c>\??\</c>), which can name one. A link on the way is
    /// followed only as text, never opened, and must lead somewhere local too. Asked before anything touches the path,
    /// since even checking that a UNC path exists contacts its host.
    /// </summary>
    /// <remarks>
    /// An allowlist of roots rather than a list of refused prefixes (#5932): .NET takes <c>\??\UNC\host\share\x</c> as fully
    /// qualified, with that whole prefix as its root, and a list of the shapes known to be bad had let it through.
    /// </remarks>
    internal static bool IsLocal(string? path) => Follow(path, null) is { Stays: true };

    /// <summary>
    /// Whether a path leads somewhere local or onto <paramref name="share"/>, a share root such as <c>\\host\share</c> that
    /// has already been reached, following links as <see cref="IsLocal(string?)"/> does (#5946). A component on the share is
    /// asked its attributes, which touches only that share's host. A link there whose target leaves the share is refused:
    /// read through <c>\\localhost\C$</c>, Windows followed one to another host and spent 21 s on it, whatever is written.
    /// </summary>
    internal static bool IsLocalOrOn(string? path, string? share) => Follow(path, share) is { Stays: true };

    /// <summary>
    /// Where <paramref name="path"/> leads once each link on the way is followed, the one walk every question here asks
    /// (#5998): <see cref="IsLocalOrOn"/>, and a save judging whether it writes outside a project's folder. A link's target
    /// is asked nothing until it is known to be local or on <paramref name="share"/>. <c>Stays</c> is whether every step
    /// was, and <c>Path</c> is the full path with each link replaced by its target. A step that leaves ends the walk with
    /// nothing touched, and <c>Path</c> is then that target as the link wrote it, joined to the rest. A component that
    /// doesn't exist ends the walk too, with the rest kept as written. Null when the path isn't fully qualified, when a
    /// component's attributes or a link's target can't be read, or when the links run more than 40 deep, as a loop does.
    /// </summary>
    /// <param name="path">A full path.</param>
    /// <param name="share">A share root, such as <c>\\host\share</c>, that has already been reached; null for none.</param>
    internal static (string Path, bool Stays)? Follow(string? path, string? share) => Follow(path, share, 0);

    /// <summary>
    /// The share root that <paramref name="folder"/> is on, such as <c>\\host\share</c>, or null for a folder on a local
    /// drive. Opening a file from that folder has already reached the share, so a path on it may be asked about.
    /// </summary>
    internal static string? ShareOf(string? folder) =>
        folder is null ? null
        : Path.GetPathRoot(folder) is { Length: > 2 } root && root[0] is '\\' or '/' && root[1] is '\\' or '/' ? root : null;

    /// <summary>
    /// How <see cref="IsLocal(string?)"/> reads a component's attributes, the one call it makes; for tests, which record
    /// what is asked (#5932). Reading a network path's attributes is the contact, whatever comes back.
    /// </summary>
    internal static Func<string, FileAttributes> Attributes { get; set; } = File.GetAttributes;

    // A drive root on Windows. Elsewhere a single "/": POSIX leaves a path that begins with exactly two slashes to the
    // implementation, so one is refused rather than trusted to mean "/".
    private static bool HasLocalRoot(string path) =>
        OperatingSystem.IsWindows()
            ? Path.GetPathRoot(path) is { Length: 3 } root && char.IsAsciiLetter(root[0]) && root[1] == ':' && root[2] is '\\' or '/'
            : path[0] == '/' && (path.Length == 1 || path[1] != '/');

    private static (string Path, bool Stays)? Follow(string? path, string? share, int depth)
    {
        if (string.IsNullOrEmpty(path) || depth > 40 || !Path.IsPathFullyQualified(path)) return null;
        if (!HasLocalRoot(path) && !(share is not null && string.Equals(Path.GetPathRoot(path), share, StringComparison.OrdinalIgnoreCase)))
            return (path, false);
        try
        {
            var current = Path.GetPathRoot(path)!;
            var parts = path[current.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < parts.Length; i++)
            {
                current = Path.Combine(current, parts[i]);
                // A component's own attributes, which don't follow a link, and nor does reading its target: nothing past
                // a link is touched until its target is known to be local.
                FileAttributes attributes;
                try { attributes = Attributes(current); }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    return (Path.Combine([current, .. parts[(i + 1)..]]), true);
                }
                if ((attributes & FileAttributes.ReparsePoint) == 0) continue;
                FileSystemInfo link = (attributes & FileAttributes.Directory) != 0
                    ? new DirectoryInfo(current) : new FileInfo(current);
                // A reparse point that isn't a link, as a deduplicated or cloud file is, stays where it is.
                if (link.LinkTarget is not { } target) continue;
                var next = Path.GetFullPath(target, Path.GetDirectoryName(current)!);
                return Follow(Path.Combine([next, .. parts[(i + 1)..]]), share, depth + 1);
            }
            return (current, true);
        }
        catch (Exception) { return null; }
    }
}
