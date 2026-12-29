using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HexIDE.IO;

namespace HexIDE.Addins;

/// <summary>
/// Whether two paths name one add-in package folder (#6048), by how the add-ins folder itself treats case (#6094). Where it
/// tells <c>A</c> from <c>a</c> they are two packages, and neither one's status or choice is the other's. Where it doesn't, a
/// choice saved under another spelling must still apply: a disabled add-in coming back on would be worse than the mix-up
/// this prevents.
/// </summary>
/// <remarks>
/// Only the package folder's own name goes by the add-ins folder it lies in, since the program's and the person's can be on drives
/// that treat case differently (#8605). What's above it goes by the system's usual rule, so a HexIDE started by another spelling of
/// its path on Windows still finds its choices.
/// </remarks>
internal sealed class PackageFolderComparer : IEqualityComparer<string>
{
    private static readonly StringComparer Usual = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    // How each add-ins folder compares the names in it.
    private readonly Dictionary<string, StringComparer> names = new(Usual);

    private PackageFolderComparer()
    {
    }

    public static PackageFolderComparer For(params string[] addinsDirectories)
    {
        var comparer = new PackageFolderComparer();
        foreach (var directory in addinsDirectories)
            comparer.names[Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory))] = TellsCaseApart(directory) switch
            {
                true => StringComparer.Ordinal,
                false => StringComparer.OrdinalIgnoreCase,
                null => Usual,
            };
        return comparer;
    }

    public bool Equals(string? x, string? y) =>
        x is null || y is null
            ? x is null && y is null
            : Path.GetDirectoryName(x) is var folder && Usual.Equals(folder, Path.GetDirectoryName(y))
              && NamesIn(folder).Equals(Path.GetFileName(x), Path.GetFileName(y));

    // The same for two names that differ only in case, whichever folder they're in.
    public int GetHashCode(string path) => StringComparer.OrdinalIgnoreCase.GetHashCode(Path.GetFileName(path));

    private StringComparer NamesIn(string? folder) => folder is not null && names.TryGetValue(folder, out var own) ? own : Usual;

    /// <summary>
    /// Whether <paramref name="directory"/> tells names apart by case alone, or null when nothing in it can say. It asks for a
    /// folder that's there under a name with one letter's case changed, so it writes nothing: HexIDE may not be able to write
    /// where it's installed.
    /// </summary>
    internal static bool? TellsCaseApart(string directory)
    {
        try
        {
            var present = Directory.GetDirectories(directory).Select(folder => Path.GetFileName(folder)).ToHashSet(StringComparer.Ordinal);
            foreach (var name in present)
            {
                // An ASCII letter, whose case every file system that ignores case ignores.
                var letter = name.AsSpan().IndexOfAnyInRange('a', 'z') is var lower and >= 0 ? lower : name.AsSpan().IndexOfAnyInRange('A', 'Z');
                if (letter < 0)
                    continue;
                var other = string.Concat(name.AsSpan(0, letter), ((char)(name[letter] ^ 0x20)).ToString(), name.AsSpan(letter + 1));
                return present.Contains(other) || !Exists(Path.Join(directory, other));
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The entry's own attributes, so a package folder that is a link is never followed, to another computer say.
    private static bool Exists(string path)
    {
        try
        {
            LocalPath.OwnAttributes(path);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }
}
