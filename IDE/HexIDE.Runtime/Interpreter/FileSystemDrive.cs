using System.IO;

namespace HexIDE.Runtime.Interpreter;

internal readonly record struct FileSystemDrive(char Letter, string Root, string Label = "")
{
    internal string DisplayName => Label.Length == 0
        ? $"{char.ToLowerInvariant(Letter)}:"
        : $"{char.ToLowerInvariant(Letter)}: [{Label}]";

    internal static IReadOnlyList<FileSystemDrive> Enumerate()
    {
        if (!OperatingSystem.IsWindows())
            return [];
        return DriveInfo.GetDrives().OrderBy(drive => drive.Name, StringComparer.OrdinalIgnoreCase)
            .Select(drive => new FileSystemDrive(char.ToUpperInvariant(drive.Name[0]), drive.Name, VolumeLabel(drive)))
            .ToArray();
    }

    private static string VolumeLabel(DriveInfo drive)
    {
        try
        {
            return drive.VolumeLabel;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    internal static int IndexOfDirectory(IReadOnlyList<FileSystemDrive> drives, string directory)
    {
        var best = -1;
        for (var i = 0; i < drives.Count; i++)
        {
            var root = Path.TrimEndingDirectorySeparator(drives[i].Root);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if ((directory.Equals(root, comparison) || directory.StartsWith(Path.EndsInDirectorySeparator(root)
                    ? root : root + Path.DirectorySeparatorChar, comparison))
                && (best < 0 || drives[i].Root.Length > drives[best].Root.Length))
                best = i;
        }
        return best;
    }

    internal static int IndexOfLetter(IReadOnlyList<FileSystemDrive> drives, char? letter)
    {
        for (var i = 0; i < drives.Count; i++)
            if (drives[i].Letter == letter)
                return i;
        return -1;
    }

    // A bare letter with colon, including the text read from Drive, names that drive's current folder (#164).
    internal static string? ResolveCurrentDirectory(VbFiles files, string value)
    {
        if (value.Length < 2 || value[1] != ':' || !char.IsAsciiLetter(value[0])
            || value.Length > 2 && !(value.AsSpan(2).StartsWith(" [", StringComparison.Ordinal) && value.EndsWith(']')))
            return null;

        var letter = char.ToUpperInvariant(value[0]);
        var drives = files.FileSystemDrives;
        var index = IndexOfLetter(drives, letter);
        if (index < 0)
            return null;
        var directory = files.DirectoryOnDrive(drives[index]);
        // Preserve the letter as the caller supplied it. Test roots can be ordinary folders.
        return OperatingSystem.IsWindows() && directory.Length > 1 && directory[1] == ':'
            && char.ToUpperInvariant(directory[0]) == letter ? value[0] + directory[1..] : directory;
    }
}
