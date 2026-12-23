using System;
using System.IO;

namespace HexIDE.IO;

/// <summary>
/// Whether a path can be opened without reaching another machine (#5920, #5932). In Core so that the project loader, a
/// group's projects, the Project Explorer and the type-library readers all ask the same question. The answer keeps
/// paths off other computers on Windows only, for now (#7190): see <see cref="IsLocal(string?)"/>.
/// </summary>
public static class LocalPath
{
    /// <summary>
    /// Whether a file can be opened from this path without reaching another machine: fully qualified from a drive root
    /// (<c>X:\</c>) on Windows, or from <c>/</c> elsewhere. Any other root is refused, so not a UNC path
    /// (<c>\\host\share</c> or <c>//host/share</c>), which contacts that host as it opens and hands it the user's
    /// credentials, nor a namespace path (<c>\\?\</c>, <c>\\.\</c>, <c>\??\</c>), which can name one. Nor is a drive mapped
    /// to another computer, such as Z: to <c>\\host\share</c>, which has a drive root's shape (#6001). A link on the way is
    /// followed only as text, never opened, and must lead somewhere local too. Asked before anything touches the path,
    /// since even checking that a UNC path exists contacts its host.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Windows only, for now (#7190).</b> On Linux and macOS any path from <c>/</c> counts as local, so a path into a
    /// network folder that is mounted or automounted there, such as <c>/net/host/s/x.bas</c>, passes. The walk's own
    /// lookup under an automount point is what mounts it: for both paths measured under WSL on 2026-12-15, the answer
    /// contacted the host and took 8 s. So the checks built on this one keep a project off other computers on Windows,
    /// and not yet elsewhere.
    /// </para>
    /// <para>
    /// An allowlist of roots rather than a list of refused prefixes (#5932): .NET takes <c>\??\UNC\host\share\x</c> as fully
    /// qualified, with that whole prefix as its root, and a list of the shapes known to be bad had let it through.
    /// </para>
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
    /// <param name="share">A share root, such as <c>\\host\share</c>, or a network drive's root, such as <c>Z:\</c>, that has
    /// already been reached (<see cref="ShareOf"/>); null for none.</param>
    /// <remarks>A <c>..</c> is taken from the text first, as <see cref="File"/> and Windows take it before they open anything.
    /// Taken as the walk reached it, after a link, it would step out of the link's target, and judge another file. The root is
    /// judged as it was written, before that: off Windows, making <c>//host/share</c> full leaves <c>/host/share</c>, whose
    /// root is this computer's.</remarks>
    internal static (string Path, bool Stays)? Follow(string? path, string? share)
    {
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path)) return null;
        if (LeavesAtRoot(path, share)) return (path, false);
        try { path = FullPath(path); }
        catch (Exception) { return null; } // No file can have such a name, so there is nothing to judge.
        return Follow(path, share, 0);
    }

    /// <summary>
    /// The share root that <paramref name="folder"/> is on, such as <c>\\host\share</c>, or the root of the network drive it
    /// is on, such as <c>Z:\</c> where Z: is mapped to a share (#6001); null for a folder on a local drive. Opening a file
    /// from that folder has already reached the share, so a path on it may be asked about.
    /// </summary>
    public static string? ShareOf(string? folder)
    {
        if (folder is null || Path.GetPathRoot(folder) is not { Length: > 2 } root)
            return null;
        if (root[0] is '\\' or '/' && root[1] is '\\' or '/')
            return root;
        return OperatingSystem.IsWindows() && IsDriveRoot(root) && IsOtherComputers(root) ? DriveRoot(root) : null;
    }

    /// <summary>
    /// The full path that <see cref="Path.GetFullPath(string, string)"/> gives, worked out from the text alone (#6115). On
    /// Windows, GetFullPath expands a short name such as <c>a~1</c> whenever its result holds a <c>~</c> anywhere, by asking
    /// the file system for each component's long name. That asking goes through any link on the way, and on a network path
    /// it contacts the host and offers it the user's credentials: measured, a connection to port 445 and a 21 s wait, even
    /// when the only <c>~</c> was in a folder before the link. So a path that a project file, an add-in or a link chose goes
    /// through this, not GetFullPath, until <see cref="Follow"/> has judged where it leads. A short name is left as written:
    /// the walk and the file system both read it as the entry it names. Once the walk has passed a path, GetFullPath may
    /// expand it, since everything it asks about is then on this computer or on a share already reached.
    /// </summary>
    /// <param name="path">A path, relative to <paramref name="basePath"/> unless it is fully qualified.</param>
    /// <param name="basePath">A full path that a relative <paramref name="path"/> is relative to; the process's current
    /// folder when null.</param>
    /// <returns>The full path; or, for a path relative to a drive's current folder such as <c>D:x</c> with no
    /// <paramref name="basePath"/>, the path as written. Only the process's state could place that one, and the walk refuses
    /// a path that isn't fully qualified, so every check reads it as leading nowhere it can judge.</returns>
    /// <exception cref="ArgumentException">As GetFullPath throws it.</exception>
    public static string FullPath(string path, string? basePath = null)
    {
        if (!OperatingSystem.IsWindows())
            return basePath is null ? Path.GetFullPath(path) : Path.GetFullPath(path, basePath);
        ArgumentNullException.ThrowIfNull(path);
        if (basePath is null && path.Length > 0 && !Path.IsPathFullyQualified(path))
        {
            if (Path.IsPathRooted(path) && path[0] is not ('\\' or '/'))
                return path;
            basePath = Directory.GetCurrentDirectory();
        }
        // A "~" is the one character that sends GetFullPath to the file system. While it works, each one is stood in for by
        // a character that means no more to Windows than "~" does. What reaches GetFullPath is then fully qualified, or joined
        // to a full base by text, so it reads neither the disk nor a drive's current folder.
        var standIn = StandIn(path, basePath);
        var full = basePath is null
            ? Path.GetFullPath(path.Replace('~', standIn))
            : Path.GetFullPath(path.Replace('~', standIn), basePath.Replace('~', standIn));
        return full.Replace(standIn, '~');
    }

    /// <summary>
    /// <see cref="Path.GetRelativePath"/> worked out from the text alone, as <see cref="FullPath"/> is (#6115). GetRelativePath
    /// makes both paths full with GetFullPath before it compares them.
    /// </summary>
    public static string RelativePath(string relativeTo, string path)
    {
        if (!OperatingSystem.IsWindows())
            return Path.GetRelativePath(relativeTo, path);
        var (from, to) = (FullPath(relativeTo), FullPath(path));
        var standIn = StandIn(from, to);
        return Path.GetRelativePath(from.Replace('~', standIn), to.Replace('~', standIn)).Replace(standIn, '~');
    }

    /// <summary>
    /// <see cref="Path.GetRelativePath"/> where both paths may be expanded (<see cref="MayExpand"/>), and
    /// <see cref="RelativePath"/>, by text, otherwise (#6906). Both expand or neither does: one side expanded and the other
    /// not would set two spellings of one folder against each other, and a member could come out as
    /// <c>..\..\PROGRA~1\...</c>.
    /// </summary>
    public static string RelativePathIfLocal(string relativeTo, string path, string? share = null) =>
        MayExpand(relativeTo, share) && MayExpand(path, share)
            ? Path.GetRelativePath(relativeTo, path)
            : RelativePath(relativeTo, path);

    /// <summary>
    /// Whether GetFullPath may be given <paramref name="path"/>: off Windows, or with no <c>~</c>, it reads nothing; otherwise
    /// it expands each short name by reading the file system through any link on the way, so only once the walk keeps the
    /// path on this computer or on <paramref name="share"/> (#6906).
    /// </summary>
    public static bool MayExpand(string path, string? share = null) =>
        !OperatingSystem.IsWindows() || !path.Contains('~') || Follow(FullPath(path), share) is { Stays: true };

    /// <summary>
    /// <paramref name="full"/>, a full path made by <see cref="FullPath"/>, with its short names expanded once the walk keeps
    /// it on this computer or on <paramref name="share"/>, so that two spellings of one file compare as one (#6120). A path
    /// that leads anywhere else, or that can't be followed, comes back as given: nothing past the step that left is touched.
    /// With no <c>~</c> there is nothing to expand, and nothing is touched; off Windows there are no short names.
    /// </summary>
    public static string ExpandedIfLocal(string full, string? share = null) =>
        OperatingSystem.IsWindows() && full.Contains('~') && Follow(full, share) is { Stays: true } ? Path.GetFullPath(full) : full;

    /// <summary>
    /// <paramref name="path"/> made full to compare with another, in place of GetFullPath on a path someone else chose
    /// (#6120): by text (<see cref="FullPath"/>), with its short names expanded only once the walk keeps it on this computer
    /// or on <paramref name="share"/> (<see cref="ExpandedIfLocal"/>). Compare two with <see cref="HostFilePath.Comparer"/>,
    /// not HostFilePath.Equals, which makes both full with GetFullPath again.
    /// </summary>
    /// <param name="path">The path to compare.</param>
    /// <param name="share">The share a project was opened from (<see cref="ShareOf"/> of its folder), whose paths are then
    /// expanded too, as they are when the project's own members are; null for none. Without it, two spellings of one file
    /// on that share compare as two.</param>
    internal static string Comparable(string path, string? share = null) => ExpandedIfLocal(FullPath(path), share);

    // A character from the private use area that appears in neither path, to stand in for "~" while GetFullPath works.
    private static char StandIn(string path, string? other)
    {
        for (var c = '\uE000'; c <= '\uF8FF'; c++)
            if (path.IndexOf(c) < 0 && other?.IndexOf(c) is null or < 0)
                return c;
        throw new ArgumentException("The path holds every private use character.", nameof(path));
    }

    /// <summary>
    /// How <see cref="IsLocal(string?)"/> reads a component's attributes, the one call it makes, and how
    /// <see cref="OwnAttributes"/> reads a path that isn't a link; for tests, which record what is asked (#5932, #7175).
    /// Reading a network path's attributes is the contact, whatever comes back.
    /// </summary>
    internal static Func<string, FileAttributes> Attributes { get; set; } = File.GetAttributes;

    /// <summary>
    /// A path's own attributes, never its target's, for a check that refuses a link. <see cref="File.GetAttributes(string)"/>
    /// reads a link's own attributes on Windows, but on Linux and macOS it then stats the link's target to learn whether
    /// that is a folder, and a target on an automounted network path is contacted (#7175, measured 2026-12-15). So off
    /// Windows a link is found by reading it, which doesn't follow it, and answers as a reparse point, with nothing asked of
    /// its target. Any other path's attributes are read through <see cref="Attributes"/>, which throws for a missing path
    /// as before. Windows asks exactly what it asked before. A name ending in a separator, such as <c>link/</c>, names what
    /// the link leads to, and reading it walks through the link to the target (#7189, measured), so the link is read by its
    /// name without them.
    /// </summary>
    internal static FileAttributes OwnAttributes(string path) =>
        !OperatingSystem.IsWindows() && new FileInfo(Unslashed(path)).LinkTarget is not null ? FileAttributes.ReparsePoint : Attributes(path);

    // The name without separators at its end, the root's own excepted; an empty path stays empty, to be refused as before.
    private static string Unslashed(string path) =>
        path.TrimEnd('/') is { Length: > 0 } trimmed ? trimmed : path.Length == 0 ? path : "/";

    /// <summary>
    /// How the walk asks what kind of drive a root such as <c>Z:\</c> is, before it asks anything on it (#6001); for tests,
    /// which say which letters are mapped to another computer. It reads the drive table Windows keeps for the session and
    /// asks no server: measured 2026-12-07, a letter defined onto <c>\\203.0.113.x\s</c>, as text the way subst does or as
    /// <c>\Device\Mup\203.0.113.x\s</c>, answered Network in 0 to 4 ms with no connection to that address.
    /// </summary>
    internal static Func<string, DriveType> DriveTypeOf { get; set; } = root => new DriveInfo(root).DriveType;

    // A drive root on Windows that isn't another computer's. Elsewhere a single "/": POSIX leaves a path that begins with
    // exactly two slashes to the implementation, so one is refused rather than trusted to mean "/".
    private static bool HasLocalRoot(string path) =>
        OperatingSystem.IsWindows()
            ? Path.GetPathRoot(path) is { } root && IsDriveRoot(root) && !IsOtherComputers(root)
            : path[0] == '/' && (path.Length == 1 || path[1] != '/');

    // A letter, a colon and a separator.
    private static bool IsDriveRoot(string root) =>
        root.Length == 3 && char.IsAsciiLetter(root[0]) && root[1] == ':' && root[2] is '\\' or '/';

    // A drive root in the one spelling that the drive table and the share comparison use.
    private static string DriveRoot(string root) => char.ToUpperInvariant(root[0]) + ":\\";

    // A drive whose files are another computer's (#6001). One Windows reports as Network, such as Z: mapped to \\host\share,
    // reaches that host whenever anything on it is asked, offering the signed-in account's credentials. A drive Windows can't
    // type, or whose type can't be read, is counted with them. A letter nothing is mapped to stays local, since asking a path
    // on it fails at once: measured 2026-12-07 for a letter remembered in the profile (HKCU\Network) but not reconnected,
    // which answered NoRootDirectory, and reading a path on it failed in 17 ms with no connection.
    private static bool IsOtherComputers(string root)
    {
        try { return DriveTypeOf(DriveRoot(root)) is DriveType.Network or DriveType.Unknown; }
        catch (Exception) { return true; }
    }

    // Whether a path's root is the share already reached: the same share root, or the same network drive (ShareOf).
    private static bool IsOn(string? root, string? share) =>
        root is not null && share is not null
        && (IsDriveRoot(root) && IsDriveRoot(share)
            ? char.ToUpperInvariant(root[0]) == char.ToUpperInvariant(share[0])
            : string.Equals(root, share, StringComparison.OrdinalIgnoreCase));

    // The share first: a network drive the project was opened from is asked nothing more than its files.
    private static bool LeavesAtRoot(string path, string? share) => !IsOn(Path.GetPathRoot(path), share) && !HasLocalRoot(path);

    private static (string Path, bool Stays)? Follow(string? path, string? share, int depth)
    {
        if (string.IsNullOrEmpty(path) || depth > 40 || !Path.IsPathFullyQualified(path)) return null;
        if (LeavesAtRoot(path, share)) return (path, false);
        try
        {
            var current = Path.GetPathRoot(path)!;
            var parts = path[current.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries);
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
                // By text alone: GetFullPath would expand a short name in the target by asking for each component's long
                // name, which goes through a link the walk hasn't reached yet and contacts a network host (#6115).
                var next = FullPath(target, Path.GetDirectoryName(current)!);
                return Follow(Path.Combine([next, .. parts[(i + 1)..]]), share, depth + 1);
            }
            return (current, true);
        }
        catch (Exception) { return null; }
    }
}
