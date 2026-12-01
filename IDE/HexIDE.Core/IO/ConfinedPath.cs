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
    internal static bool IsWithin(string folder, string path) => Landing(folder, path) is null;

    /// <summary>
    /// Where a write to <paramref name="path"/> would land when that is outside <paramref name="folder"/>, or null when it
    /// lands inside: the full path with its links followed (<see cref="LocalPath.Follow"/>). Links are followed only while
    /// they stay on this computer or on the share the folder is on (#5998). A link to anywhere else is outside, and the
    /// path given is its target as written, untouched: asking a network path's attributes contacts that computer and
    /// offers it the user's credentials. A path that can't be followed is outside too, and is given as written, since a
    /// gate that can't see where a path leads mustn't guess (#5920).
    /// </summary>
    internal static string? Landing(string folder, string path)
    {
        var full = Path.GetFullPath(path);
        var share = LocalPath.ShareOf(Path.GetFullPath(folder));
        if (Resolve(Path.GetFullPath(folder), share) is not { Stays: true } inside)
            return Resolve(full, share)?.Path ?? full;
        if (Resolve(full, share) is not { } landing)
            return full;
        if (!landing.Stays)
            return landing.Path;
        var within = Path.TrimEndingDirectorySeparator(inside.Path);
        var target = Path.TrimEndingDirectorySeparator(landing.Path);
        return HostFilePath.Comparer.Equals(target, within)
               || target.Length > within.Length && target[within.Length] is '\\' or '/'
                                                && HostFilePath.Comparer.Equals(target[..within.Length], within)
            ? null
            : landing.Path;
    }

    /// <summary>
    /// Whether <paramref name="path"/> leads outside this computer's own drives, other than onto the share
    /// <paramref name="folder"/> is on (#5998): a link on the way, or the path itself, names another computer, or a device or
    /// namespace path such as <c>\\?\</c>, <c>\??\</c> or <c>\\.\</c>. Nothing past that step is touched to find out. False
    /// for a path that can't be followed, which <see cref="Landing"/> already counts as outside, so it is asked about.
    /// </summary>
    internal static bool LeavesLocal(string folder, string path) =>
        Resolve(Path.GetFullPath(path), LocalPath.ShareOf(Path.GetFullPath(folder))) is { Stays: false };

    /// <summary>
    /// <paramref name="full"/> with each link on the way followed, as <see cref="LocalPath.Follow"/> does, staying on this
    /// computer or on <paramref name="share"/>. Null, which <see cref="Landing"/> takes as outside, when a component's
    /// attributes or a link's target can't be read, or when the links run more than 40 deep.
    /// </summary>
    internal static (string Path, bool Stays)? Resolve(string full, string? share = null) => LocalPath.Follow(full, share);
}
