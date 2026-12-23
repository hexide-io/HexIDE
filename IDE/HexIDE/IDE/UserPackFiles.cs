using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HexIDE.IO;
using Serilog;

namespace HexIDE.IDE;

/// <summary>
/// The theme, keymap and translation files in the user's own folders. They are often someone else's, unpacked there, and an
/// archive can carry a link that names any place, another computer included. So one that is a link is never opened, as a
/// profile bundle's files never are (#7804). The folder itself may be a link: that's where the user keeps them.
/// </summary>
internal static class UserPackFiles
{
    /// <summary>The <c>.json</c> files in <paramref name="directory"/>, by name, without its links or any file that can't be
    /// told from one, each of which is logged. Throws as <see cref="Directory.GetFiles(string)"/> does.</summary>
    public static List<string> List(string directory) => List(directory, Links.IsLink);

    /// <summary><see cref="List(string)"/>, with the question of what is a link given, so that a test can make it fail.</summary>
    internal static List<string> List(string directory, Func<FolderEntries.Entry, bool> isLink)
    {
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var files = new List<string>();
        foreach (var entry in FolderEntries.List(directory).OrderBy(entry => entry.Path, StringComparer.Ordinal))
        {
            if (!entry.Path.EndsWith(".json", comparison))
                continue;
            try
            {
                if (isLink(entry))
                    Log.Warning("{File} is a link, so it isn't read. Copy the file itself there instead", entry.Path);
                else if (!entry.IsDirectory)
                    files.Add(entry.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Windows opens a marked file, such as a cloud placeholder, to ask. One that can't be opened mustn't hide the rest.
                Log.Warning(ex, "{File} can't be checked for being a link, so it isn't read", entry.Path);
            }
        }
        return files;
    }

    /// <summary>Opens a file <see cref="List"/> gave, which can have become a link since.</summary>
    /// <exception cref="IOException">It is a link now, or can't be read.</exception>
    public static FileStream OpenRead(string path) =>
        Links.IsLink(path) ? throw new IOException($"'{path}' is a link, so it isn't read.") : File.OpenRead(path);
}
