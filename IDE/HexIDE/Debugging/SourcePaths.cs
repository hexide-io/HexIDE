using System;
using System.IO;

namespace HexIDE.Debugging;

/// <summary>Matches adapter source files, including paths through linked parent directories.</summary>
public static class SourcePaths
{
    /// <param name="uri">The location a server or debug adapter named.</param>
    /// <param name="path">A document's path.</param>
    /// <param name="ownerFolder">The folder of the project the document belongs to, whose share may then be walked as its
    /// members are (<see cref="HexIDE.IO.ProjectPathReach.MayRead"/>); null for none.</param>
    public static bool SameSourcePath(string uri, string? path, string? ownerFolder = null)
    {
        if (path is null) return false;
        var actual = new Uri(uri).LocalPath;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(actual, path, comparison)) return true;
        try
        {
            // Resolving follows each link and expands each short name, which reaches another computer when a path leads to
            // one, and a member's folder can have become a link to one since its project loaded. So two spellings are
            // matched through links only while the walk keeps both on this computer or the project's share (#6908).
            return Reachable(actual) && Reachable(path) && string.Equals(Resolve(actual), Resolve(path), comparison);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }

        bool Reachable(string value) => HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(value), ownerFolder);

        // An adapter can canonicalize a linked working directory even when the source itself is not on disk.
        static string Resolve(string value)
        {
            var full = Path.GetFullPath(value);
            var parent = Path.GetDirectoryName(full);
            if (parent is null) return full;
            var resolved = Path.Combine(Resolve(parent), Path.GetFileName(full));
            FileSystemInfo info = Directory.Exists(resolved) ? new DirectoryInfo(resolved) : new FileInfo(resolved);
            var target = info.Exists ? info.ResolveLinkTarget(true) : null;
            return target is null ? resolved : Resolve(target.FullName);
        }
    }

    public static bool SameSourcePath(Uri first, Uri second) =>
        first.IsFile && second.IsFile
            ? SameSourcePath(first.AbsoluteUri, second.LocalPath)
            : string.Equals(first.OriginalString, second.OriginalString,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
