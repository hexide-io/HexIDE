using System;
using System.IO;

namespace HexIDE.IO;

/// <summary>
/// A file a project names, joined onto the folder it must stay in (#5622): a member's file in Make's staging folder, or a
/// made program in its project's output folder. The name comes from the project, so a project from elsewhere chooses it.
/// </summary>
public static class ConfinedPath
{
    /// <summary>
    /// Whether <paramref name="name"/> is a plain file name: not empty, not <c>.</c> or <c>..</c>, not rooted, and holding
    /// no <c>\</c>, <c>/</c> or <c>:</c>, nor a Windows device's name (<see cref="IsDeviceName"/>).
    /// </summary>
    /// <remarks>
    /// A backslash is refused on every host, not only on Windows: VB6's files are Windows-native, so a project carried to
    /// Windows reads one as a separator. A colon names a drive (<c>C:x</c>) or a stream on Windows.
    /// </remarks>
    public static bool IsFileName(string? name) =>
        !string.IsNullOrEmpty(name)
        && name is not "." and not ".."
        && name.IndexOfAny(['\\', '/', ':']) < 0
        && !Path.IsPathRooted(name)
        && !IsDeviceName(name);

    /// <summary>
    /// Whether Windows may take <paramref name="name"/> for a device, whatever its extension (#5629). On Windows 10
    /// <c>NUL.bas</c> in any folder is <c>\\.\NUL</c>, so a write to it makes no file; build 26100 takes only a bare
    /// <c>NUL</c> so (both measured). Asked on every host, since a file so named here couldn't be opened there.
    /// </summary>
    internal static bool IsDeviceName(string name)
    {
        var stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal)
                || stem.StartsWith("LPT", StringComparison.Ordinal)) && "123456789¹²³".Contains(stem[3]));
    }

    /// <summary>
    /// <paramref name="fileName"/> in <paramref name="folder"/>, as a full path, or null when <paramref name="fileName"/>
    /// isn't a plain file name (<see cref="IsFileName"/>) or the full path would land anywhere but directly in the folder.
    /// </summary>
    public static string? Join(string folder, string fileName)
    {
        if (!IsFileName(fileName))
            return null;
        // By text alone: the folder and the name can both come from a project, and GetFullPath expanding a short name would
        // go through any link on the way to a network host (#6115).
        var inside = LocalPath.FullPath(folder);
        var full = LocalPath.FullPath(Path.Join(inside, fileName));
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
        // By text alone until the walk has passed them: GetFullPath expands a short name by asking the file system, which
        // goes through any link on the way and can contact a network host (#6115).
        var full = LocalPath.FullPath(path);
        var inFolder = LocalPath.FullPath(folder);
        var share = LocalPath.ShareOf(inFolder);
        if (Resolve(inFolder, share) is not { Stays: true } inside)
            return Resolve(full, share) is { } resolved ? Expanded(resolved) : full;
        if (Resolve(full, share) is not { } landing)
            return full;
        if (!landing.Stays)
            return landing.Path;
        // Both stay on this computer or on the folder's share, so expanding their short names asks nothing anywhere else.
        // Expanded, a folder and a file still compare as the same place when one was written with a short name.
        var landed = Expanded(landing);
        var within = Path.TrimEndingDirectorySeparator(Expanded(inside));
        var target = Path.TrimEndingDirectorySeparator(landed);
        return HostFilePath.Comparer.Equals(target, within)
               || target.Length > within.Length && IsSeparator(target[within.Length])
                                                && HostFilePath.Comparer.Equals(target[..within.Length], within)
            ? null
            : landed;
    }

    // This host's separators only. Elsewhere than Windows a backslash is part of a name, so /p/proj\x is a file beside
    // /p/proj, not in it (#6182).
    private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;

    // A walked path with its short names expanded once the walk has kept it local, or as written when it leaves.
    private static string Expanded((string Path, bool Stays) walked) =>
        walked.Stays ? Path.GetFullPath(walked.Path) : walked.Path;

    /// <summary>
    /// Whether <paramref name="path"/> leads outside this computer's own drives, other than onto the share
    /// <paramref name="folder"/> is on (#5998): a link on the way, or the path itself, names another computer, or a device or
    /// namespace path such as <c>\\?\</c>, <c>\??\</c> or <c>\\.\</c>. Nothing past that step is touched to find out. False
    /// for a path that can't be followed, which <see cref="Landing"/> already counts as outside, so it is asked about.
    /// </summary>
    internal static bool LeavesLocal(string folder, string path) =>
        Resolve(LocalPath.FullPath(path), LocalPath.ShareOf(LocalPath.FullPath(folder))) is { Stays: false };

    /// <summary>What <see cref="Behind"/> finds: the file to write, and whether the path leads off this computer and the share. Nothing there is touched.</summary>
    internal readonly record struct Lead(string File, bool Leaves);

    /// <summary>
    /// The file that a write to <paramref name="path"/> has to go to: where <paramref name="path"/> itself is a link, the file it leads to, since a new file put
    /// in its place would leave that one as it was and take the link away (#8756). Otherwise <paramref name="path"/>, also where only a folder on the way is a
    /// link, for a write goes through that by itself.
    /// </summary>
    /// <param name="share">As for <see cref="LocalPath.Follow"/>. A link that leaves this computer for anywhere else isn't followed, nor is one
    /// that leads nowhere or round in a circle: then it's <paramref name="path"/> too.</param>
    internal static Lead Behind(string path, string? share)
    {
        var full = LocalPath.FullPath(path);
        if (LocalPath.Follow(full, share) is not { } target)
            return new(path, Leaves: false);
        return target.Stays && Path.GetDirectoryName(full) is { } folder && LocalPath.Follow(folder, share) is { Stays: true } inside
            && !HostFilePath.Equals(target.Path, Path.Join(inside.Path, Path.GetFileName(full))) && File.Exists(target.Path)
            ? new(target.Path, Leaves: false) : new(path, !target.Stays);
    }

    /// <summary>
    /// <paramref name="full"/> with each link on the way followed, as <see cref="LocalPath.Follow"/> does, staying on this
    /// computer or on <paramref name="share"/>. Null, which <see cref="Landing"/> takes as outside, when a component's
    /// attributes or a link's target can't be read, or when the links run more than 40 deep.
    /// </summary>
    internal static (string Path, bool Stays)? Resolve(string full, string? share = null) => LocalPath.Follow(full, share);
}
