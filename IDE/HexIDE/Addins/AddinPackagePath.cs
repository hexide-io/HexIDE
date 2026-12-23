using System;
using System.IO;
using System.Linq;
using HexIDE.IDE.Profiles;
using HexIDE.IO;

namespace HexIDE.Addins;

/// <summary>
/// A file an add-in's manifest names, resolved inside the package's own folder or not at all (#6416). Verification refuses an
/// unsafe path, but developer mode loads a package that failed it, manifest and all, so whatever opens a file by a manifest's
/// name resolves it here.
/// </summary>
internal static class AddinPackagePath
{
    /// <summary>
    /// Where a package's folder leads, when it's a link to another computer or one that can't be followed, and null for any other
    /// (#7882). The folder may be a link, as a developer's is to a build's output, but opening one to another computer contacts it,
    /// at every start. Nothing on that computer is asked anything here.
    /// </summary>
    /// <remarks>
    /// The add-ins folder has been listed by now, so wherever it is has been reached already, a share included. A link from there to
    /// the same share is followed, and a folder that isn't a link is never refused. Windows only, as <see cref="LocalPath"/> is (#7190).
    /// </remarks>
    public static string? LeadsElsewhere(string packageDirectory)
    {
        var folder = LocalPath.FullPath(packageDirectory);
        if (!Links.IsLink(folder))
            return null;
        var addins = Path.GetDirectoryName(folder);
        var share = LocalPath.ShareOf(addins) ?? LocalPath.ShareOf(LocalPath.Follow(addins, null)?.Path);
        return LocalPath.Follow(folder, share) switch
        {
            { Stays: true } => null,
            { } left => left.Path,
            null => folder,
        };
    }

    /// <summary>
    /// The full path of <paramref name="named"/> in <paramref name="packageDir"/>, or null when it isn't a relative path that
    /// stays inside, or when it, or a folder on the way to it, is a link. A file that isn't there keeps its path, so opening it
    /// says so. The package's own folder may be a link: that's the folder the user installed.
    /// </summary>
    public static string? Inside(string packageDir, string named)
    {
        // Either separator, as verification reads it. A colon names a drive or a file stream.
        var relative = named.Replace('\\', '/');
        if (relative.Length == 0 || relative.StartsWith('/') || relative.Contains(':') || Path.IsPathRooted(relative))
            return null;
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(part => part != ".").ToArray();
        if (parts.Length == 0 || parts.Contains("..") || OperatingSystem.IsWindows() && parts.Any(ProfilePaths.IsDeviceName))
            return null;

        try
        {
            // By text alone, since expanding a short name goes through any link on the way (#6115).
            var root = Path.TrimEndingDirectorySeparator(LocalPath.FullPath(packageDir));
            var current = root;
            foreach (var part in parts)
            {
                current = Path.Join(current, part);
                // Windows drops a dot or a space at a name's end, so such a name isn't the one that would be opened.
                if (!string.Equals(LocalPath.FullPath(current), current, StringComparison.Ordinal))
                    return null;
                try
                {
                    if ((LocalPath.OwnAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        return null;
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    // Nothing there to be a link, nor below it.
                }
            }
            return current;
        }
        // A folder that can't be read can't be shown to be no link.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// The first file the package would load, its entry or an assembly it lists, that isn't <see cref="Inside"/> it; null when
    /// all are.
    /// </summary>
    public static string? FirstOutside(string packageDir, AddinManifest manifest) =>
        manifest.Files.Select(file => file.Path).Where(IsAssembly).Prepend(manifest.Entry)
            .FirstOrDefault(named => Inside(packageDir, named) is null);

    /// <summary>Whether a listed file is one <see cref="AddinLoadContext"/> may load as an assembly, by its extension.</summary>
    public static bool IsAssembly(string named) =>
        Path.GetExtension(named) is { } extension
        && (extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase));
}
