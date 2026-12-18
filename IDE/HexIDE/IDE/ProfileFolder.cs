using System.Collections.Generic;
using System.IO;

namespace HexIDE.IDE;

/// <summary>
/// HexIDE's profile folders, and the rule that keeps a path chosen for something else out of them (#6996, #7265). Moved
/// unchanged out of <see cref="ScriptedFileDialogs"/>, which is DEBUG-only, so that a shipped build enforces it too: the
/// printed-documents folder chosen in Options is refused inside a profile folder where a document is written (#7107, task
/// 3.6b). The automation server's answers still refuse through it, word for word.
/// </summary>
/// <remarks>
/// <see cref="RealPath"/> asks each folder along the path whether it exists, so it reaches wherever the path leads. Call it
/// only where something is about to be written there, and only for a path already known to be local: never when a setting
/// loads, Options opens or a folder is shown, since a path a settings file names would otherwise be contacted with nothing
/// written (#5998).
/// </remarks>
internal static class ProfileFolder
{
    /// <summary>What a refusal says follows from it: inside a profile folder, and when the path can't be resolved.</summary>
    internal sealed record Wording(string Inside, string Unresolved);

    /// <summary>An automation answer to a file dialog, the wording this rule was written with.</summary>
    internal static readonly Wording FileDialog = new("no tool answers a file dialog there", "it isn't armed");

    /// <summary>The printed-documents folder chosen in Options (#7107).</summary>
    internal static readonly Wording PrintedDocuments = new("no printed document is saved there", "nothing is saved there");

    /// <summary>
    /// Why an answer naming <paramref name="path"/> is refused: it reaches HexIDE's profile folder, this launch's or the
    /// person's own, which holds the settings and the consents they gave. Save As or Export answered there would let a
    /// tool write a grant the person never gave (#6996). Null when it may. Links and short names are followed, so
    /// neither reaches the folder by another spelling; a path that can't be resolved is refused, not assumed safe. A
    /// profile folder that can't be resolved is still compared, by its own spelling.
    /// </summary>
    internal static string? Refusal(string? path, Wording? wording = null) => Refusal(path, Roots, RealPath, wording);

    /// <summary><see cref="Refusal(string?, Wording?)"/> against <paramref name="roots"/>, each path resolved by
    /// <paramref name="realPath"/>; for tests.</summary>
    internal static string? Refusal(string? path, IReadOnlyList<string> roots, Func<string, string> realPath,
        Wording? wording = null)
    {
        var words = wording ?? FileDialog;
        if (string.IsNullOrWhiteSpace(path))
            return null;
        string real;
        try { real = realPath(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"'{path}' couldn't be resolved to check that it isn't in HexIDE's profile folder ({ex.Message}), so "
                   + $"{words.Unresolved}. Choose a path that exists up to its folder";
        }
        foreach (var profile in roots)
        {
            string root;
            try { root = realPath(profile); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // Skipping it would let the refusal fail open (#7265). Refusing every answer would break each dialog while it
                // can't be resolved. So it is compared as it is spelled, made full by text.
                root = HexIDE.IO.LocalPath.Comparable(profile).TrimEnd(Path.DirectorySeparatorChar);
            }
            if (string.Equals(real, root, StringComparison.OrdinalIgnoreCase)
                || real.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return $"'{path}' is in HexIDE's profile folder, {profile}, which holds the settings and the consents the "
                       + $"person gave, so {words.Inside}. Choose a path outside it";
        }
        return null;
    }

    /// <summary>The folders no answer may reach: this launch's profile, and the person's own when this launch is a
    /// session's with <c>--user-data-dir</c>.</summary>
    internal static IReadOnlyList<string> Roots => [UserDataPath.Directory, UserDataPath.PlatformDefault];

    // How many links one path may lead through before it is refused as a loop, as Linux allows.
    private const int MaxLinks = 40;

    // The path as the file system reaches it: full, short names expanded, and each link along it followed, the links in a
    // link's own target included (#7265). The path itself is made full by text first, as .NET does before it opens one.
    // Case is compared without regard to it, since Windows' and macOS's usual file systems ignore it.
    internal static string RealPath(string path)
    {
        var full = HexIDE.IO.LocalPath.Comparable(path);
        var root = Path.GetPathRoot(full) ?? "";
        var current = root;
        var rest = new Stack<string>();
        Push(rest, full[root.Length..]);
        var links = 0;
        while (rest.TryPop(out var part))
        {
            if (part == ".")
                continue;
            if (part == "..")
            {
                // Only a link's target holds one now, and it is taken from where the walk has reached, as the file system
                // takes it: the folder before it is already the real one, so its parent is too.
                current = Path.GetDirectoryName(current) ?? current;
                continue;
            }
            var next = Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
            if (!info.Exists || info.LinkTarget is not { } written)
            {
                current = next;
                continue;
            }
            if (++links > MaxLinks)
                throw new IOException($"it leads through more than {MaxLinks} links");
            // Windows reports where a link finally leads itself, with every link and mount point on the way resolved.
            // Elsewhere the target is the link's own text, walked like the rest: from the link's folder when it is relative,
            // and through each link and ".." in it, as a macOS path through /var leads through /private/var.
            var target = OperatingSystem.IsWindows()
                ? HexIDE.IO.LocalPath.Comparable(info.ResolveLinkTarget(returnFinalTarget: true)!.FullName)
                : written;
            if (!Path.IsPathRooted(target))
                Push(rest, target);
            else
            {
                current = Path.GetPathRoot(target) ?? "";
                Push(rest, target[current.Length..]);
            }
        }
        return current.TrimEnd(Path.DirectorySeparatorChar);
    }

    // Puts a path's parts on the stack so that the first comes off first.
    private static void Push(Stack<string> rest, string path)
    {
        var parts = path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        for (var i = parts.Length - 1; i >= 0; i--)
            rest.Push(parts[i]);
    }
}
