using System;
using System.IO;

namespace HexIDE.IO;

/// <summary>
/// A file a project names, joined onto the folder it must stay in (#5622): a member's file in Make's staging folder, or a
/// made program in its project's output folder. The name comes from the project, so a project from elsewhere chooses it.
/// </summary>
internal static class ConfinedPath
{
    /// <summary>
    /// Whether <paramref name="name"/> is a plain file name: not empty, not <c>.</c> or <c>..</c>, not rooted, and holding
    /// no <c>\</c>, <c>/</c> or <c>:</c>.
    /// </summary>
    /// <remarks>
    /// A backslash is refused on every host, not only on Windows: VB6's files are Windows-native, so a project carried to
    /// Windows reads one as a separator. A colon names a drive (<c>C:x</c>) or a stream on Windows.
    /// </remarks>
    internal static bool IsFileName(string? name) =>
        !string.IsNullOrEmpty(name)
        && name is not "." and not ".."
        && name.IndexOfAny(['\\', '/', ':']) < 0
        && !Path.IsPathRooted(name);

    /// <summary>
    /// <paramref name="fileName"/> in <paramref name="folder"/>, as a full path, or null when <paramref name="fileName"/>
    /// isn't a plain file name (<see cref="IsFileName"/>) or the full path would land anywhere but directly in the folder.
    /// </summary>
    internal static string? Join(string folder, string fileName)
    {
        if (!IsFileName(fileName))
            return null;
        var inside = Path.GetFullPath(folder);
        var full = Path.GetFullPath(Path.Join(inside, fileName));
        return Path.GetDirectoryName(full) is { } parent
               && HostFilePath.Comparer.Equals(Path.TrimEndingDirectorySeparator(parent), Path.TrimEndingDirectorySeparator(inside))
            ? full
            : null;
    }

    /// <summary>
    /// Whether <paramref name="path"/> lies in <paramref name="folder"/> or below it, once every link on the way to each has
    /// been followed (#5920). A junction inside the folder that leads elsewhere is outside it, since a write goes where the
    /// link leads; a folder reached through a link counts as where it leads too.
    /// </summary>
    internal static bool IsWithin(string folder, string path)
    {
        if (Resolve(Path.GetFullPath(folder)) is not { } inside || Resolve(Path.GetFullPath(path)) is not { } full)
            return false;
        inside = Path.TrimEndingDirectorySeparator(inside);
        full = Path.TrimEndingDirectorySeparator(full);
        return HostFilePath.Comparer.Equals(full, inside)
               || full.Length > inside.Length && full[inside.Length] is '\\' or '/'
                                              && HostFilePath.Comparer.Equals(full[..inside.Length], inside);
    }

    /// <summary>
    /// A full path with each link on the way replaced by what it leads to, so the path names where a write would land. Only
    /// each component's own attributes and a link's target are read, so nothing past a link is touched before its target is
    /// known. A component that doesn't exist ends the walk, and the rest is kept as written. Null, which a caller judging
    /// containment takes as outside, when a component's attributes or a link's target can't be read, or when the links run
    /// more than 40 deep, as a loop does: a gate that can't see where a path leads mustn't guess (#5920).
    /// </summary>
    internal static string? Resolve(string full, int depth = 0)
    {
        if (depth > 40)
            return null;
        var current = Path.GetPathRoot(full) ?? "";
        var parts = full[current.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            current = Path.Combine(current, parts[i]);
            FileAttributes attributes;
            try { attributes = File.GetAttributes(current); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                return Path.Combine([current, .. parts[(i + 1)..]]);
            }
            catch (Exception) { return null; }
            if ((attributes & FileAttributes.ReparsePoint) == 0)
                continue;
            FileSystemInfo link = (attributes & FileAttributes.Directory) != 0 ? new DirectoryInfo(current) : new FileInfo(current);
            string? target;
            try { target = link.LinkTarget; }
            catch (Exception) { return null; }
            // A reparse point that isn't a link, as a deduplicated or cloud file is, stays where it is.
            if (target is null)
                continue;
            var next = Path.GetFullPath(target, Path.GetDirectoryName(current) ?? current);
            return Resolve(Path.Combine([next, .. parts[(i + 1)..]]), depth + 1);
        }
        return current;
    }
}
