using HexIDE.IO;

namespace HexIDE.PackageFormat;

/// <summary>
/// The names a file inside a package may have: ones that mean the same file on every system HexIDE runs on, and that can't reach
/// outside the folder they're put in (A1's portable subset). In schema 1 they're ASCII only.
/// </summary>
public static class PackagePath
{
    public const int MaximumLength = 240;
    public const int MaximumDepth = 32;

    // What Windows refuses in a file name. A backslash separates folders there, and a colon names a drive or another stream.
    private const string Forbidden = "\\:*?\"<>|";

    /// <summary>What is wrong with <paramref name="path"/>, to end a sentence with, or null when a package may hold it.</summary>
    public static string? Problem(string path)
    {
        if (path.Length == 0)
            return "is empty";
        if (path.Length > MaximumLength)
            return $"is {path.Length} characters long, and the most is {MaximumLength}";
        foreach (var c in path)
        {
            if (c is < ' ' or > '~')
                return "holds a character outside ASCII, or one that isn't printed";
            if (Forbidden.Contains(c))
                return $"holds '{c}'";
        }
        var parts = path.Split('/');
        if (parts.Length > MaximumDepth)
            return $"is {parts.Length} levels deep, and the most is {MaximumDepth}";
        foreach (var part in parts)
        {
            // An empty first part is a path from the root, and an empty last one a folder.
            if (part.Length == 0)
                return "has an empty part";
            // Windows drops them, so two names would be one file there. This takes in "." and "..".
            if (part[^1] is '.' or ' ')
                return $"has the part '{part}', which ends in a dot or a space";
            if (ConfinedPath.IsDeviceName(part))
                return $"has the part '{part}', which Windows keeps for a device";
        }
        return null;
    }
}
