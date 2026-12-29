using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HexIDE.IO;

/// <summary>Lexical file path identity on this host; does not resolve symbolic links.</summary>
public static class HostFilePath
{
    /// <summary>The case rule for paths already normalized with <see cref="Path.GetFullPath(string)"/>.</summary>
    public static StringComparer Comparer { get; } =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static bool Equals(string left, string right, bool? ignoreCase = null) =>
        (ignoreCase switch
        {
            true => StringComparer.OrdinalIgnoreCase,
            false => StringComparer.Ordinal,
            null => Comparer,
        }).Equals(Path.GetFullPath(left), Path.GetFullPath(right));

    /// <summary>
    /// Whether two paths, each made by <see cref="LocalPath.Comparable"/>, name one file. Where they differ only in capitals and the system tells those apart, the disk decides:
    /// a Mac's usually ignores them, and so does a Windows drive seen from Linux. A disk is asked only where both paths stay on this computer, and only about
    /// names that are there.
    /// </summary>
    internal static bool IsOneFile(string one, string other)
    {
        if (Comparer.Equals(one, other))
            return true;
        return string.Equals(one, other, StringComparison.OrdinalIgnoreCase)
               && LocalPath.Follow(one, null) is { Stays: true } && LocalPath.Follow(other, null) is { Stays: true } && NamesOneEntry(one, other);
    }

    /// <summary>Compares as <see cref="IsOneFile"/> does.</summary>
    internal static IEqualityComparer<string> OneFile { get; } =
        EqualityComparer<string>.Create((one, other) => one is null || other is null ? one == other : IsOneFile(one, other), StringComparer.OrdinalIgnoreCase.GetHashCode);

    // Both names are there, and each folder on the way has only the one entry that either could be.
    private static bool NamesOneEntry(string one, string other)
    {
        try
        {
            while (one != other)
            {
                if (!Path.Exists(one) || !Path.Exists(other)
                    || Path.GetDirectoryName(one) is not { } folder || Path.GetDirectoryName(other) is not { } otherFolder)
                    return false;
                var name = Path.GetFileName(one);
                if (name != Path.GetFileName(other) && Directory.EnumerateFileSystemEntries(folder)
                        .Where(entry => name.Equals(Path.GetFileName(entry), StringComparison.OrdinalIgnoreCase)).Take(2).Count() != 1)
                    return false;
                (one, other) = (folder, otherFolder);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
