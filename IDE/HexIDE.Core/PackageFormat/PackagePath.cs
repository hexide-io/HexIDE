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
            if (IsShortName(part))
                return $"has the part '{part}', which on Windows can be another file's short name";
            // So a folder can't stand where one of the files that say who signed it does.
            if (parts.Length > 1 && ReferenceEquals(part, parts[0]) && PackageEnvelope.Holds(part))
                return $"is in a folder named '{part}', which is a file of the package's own";
        }
        return null;
    }

    /// <summary>The folders <paramref name="path"/> is in, outermost first, each without a closing slash.</summary>
    internal static IEnumerable<string> Folders(string path)
    {
        for (var slash = path.IndexOf('/'); slash >= 0; slash = path.IndexOf('/', slash + 1))
            yield return path[..slash];
    }

    // PACKAG~1.JSO opens package.json where the disk keeps 8.3 names, so a file of that name would be written over it.
    private static bool IsShortName(string part)
    {
        var dot = part.IndexOf('.');
        var stem = dot < 0 ? part : part[..dot];
        var tilde = stem.LastIndexOf('~');
        return tilde >= 0 && tilde < stem.Length - 1 && stem[(tilde + 1)..].All(char.IsAsciiDigit);
    }
}
