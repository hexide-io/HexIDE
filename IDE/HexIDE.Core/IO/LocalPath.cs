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
    internal static bool IsLocal(string? path) => IsWithin(path, null, 0);

    /// <summary>
    /// Whether a path leads somewhere local or onto <paramref name="share"/>, a share root such as <c>\\host\share</c> that
    /// has already been reached, following links as <see cref="IsLocal(string?)"/> does (#5946). A component on the share is
    /// asked its attributes, which touches only that share's host. A link there whose target leaves the share is refused:
    /// read through <c>\\localhost\C$</c>, Windows followed one to another host and spent 21 s on it, whatever is written.
    /// </summary>
    internal static bool IsLocalOrOn(string? path, string? share) => IsWithin(path, share, 0);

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

    private static bool IsWithin(string? path, string? share, int depth)
    {
        if (string.IsNullOrEmpty(path) || depth > 40 || !Path.IsPathFullyQualified(path)) return false;
        if (!HasLocalRoot(path) && !(share is not null && string.Equals(Path.GetPathRoot(path), share, StringComparison.OrdinalIgnoreCase)))
            return false;
        try
        {
            var current = Path.GetPathRoot(path)!;
            foreach (var part in path[current.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                // A component's own attributes, which don't follow a link, and nor does reading its target: nothing past
                // a link is touched until its target is known to be local. Exists would follow it.
                FileAttributes attributes;
                try { attributes = Attributes(current); }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return true; }
                if ((attributes & FileAttributes.ReparsePoint) == 0) continue;
                FileSystemInfo link = (attributes & FileAttributes.Directory) != 0
                    ? new DirectoryInfo(current) : new FileInfo(current);
                if (link.LinkTarget is not { } target) continue;
                var full = Path.GetFullPath(target, Path.GetDirectoryName(current)!);
                if (!IsWithin(full, share, depth + 1)) return false;
                current = full;
            }
            return true;
        }
        catch (Exception) { return false; }
    }
}
