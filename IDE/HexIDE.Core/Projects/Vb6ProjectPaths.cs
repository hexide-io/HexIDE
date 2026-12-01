using System;
using System.IO;

namespace HexIDE.Projects;

internal static class Vb6ProjectPaths
{
    public const string FormKey = "Form";
    public const string ModuleKey = "Module";
    public const string ClassKey = "Class";
    public const string UserControlKey = "UserControl";
    public const string PropertyPageKey = "PropertyPage";
    public const string UserDocumentKey = "UserDocument";
    public const string RelatedDocKey = "RelatedDoc";

    // Keys HexIDE does not model, kept as unknown lines, whose value is a path VB6's Save As names from the new folder.
    public const string DesignerKey = "Designer";
    public const string ResFileKey = "ResFile32";
    public const string MakePathKey = "Path32";

    // ── A VB6 path is a Windows path, on every host ───────────────────────────────────────────────────
    //
    // A .vbp is a Windows-native format: every path inside one is backslash-separated, whatever machine
    // reads it. System.IO.Path is therefore the WRONG tool for these strings — it answers about the HOST
    // filesystem. On Linux a backslash is an ordinary filename character, so
    // Path.GetFileName("docs\README.md") hands back the whole string and a related document ends up named
    // after its own directory. The mirror image bites on write: Path.GetRelativePath yields
    // "docs/README.md" there, which then goes into a file that has to say "docs\README.md".
    //
    // Both directions are silent — a wrong value that still looks like a path — and both are invisible on
    // a Windows dev machine. Only the Linux CI job catches them, which is exactly how this arrived.

    private static readonly char[] PathSeparators = ['\\', '/'];

    /// <summary>
    /// The last segment of a path as it appears inside a project file. Forward slashes count as separators
    /// too: a hand-edited or tool-generated .vbp can carry them, and VB6 itself accepts them.
    /// </summary>
    public static string FileNameOf(string projectFilePath)
    {
        var cut = projectFilePath.LastIndexOfAny(PathSeparators);
        return cut < 0 ? projectFilePath : projectFilePath[(cut + 1)..];
    }

    /// <summary>
    /// The last segment of a path inside a project file, with its extension removed. Matches
    /// <c>Path.GetFileNameWithoutExtension</c>'s treatment of a leading dot — <c>.gitignore</c> is a name,
    /// not an extension.
    /// </summary>
    public static string FileNameWithoutExtensionOf(string projectFilePath)
    {
        var name = FileNameOf(projectFilePath);
        var dot = name.LastIndexOf('.');
        return dot <= 0 ? name : name[..dot];
    }

    /// <summary>
    /// Rewrites a path read out of a project file into the host's separator, for FILESYSTEM RESOLUTION
    /// only. The raw value is still what gets written back, so .vbp fidelity is unaffected.
    /// </summary>
    public static string ToHostPath(string projectFilePath) =>
        projectFilePath.Replace('\\', System.IO.Path.DirectorySeparatorChar)
                       .Replace('/', System.IO.Path.DirectorySeparatorChar);

    /// <summary>
    /// Whether a path a project file wrote names a root rather than a place under the project folder: a leading
    /// separator, a drive path, and on Windows a drive-relative path such as <c>C:Util.bas</c>. Off Windows a letter
    /// and a colon not followed by a separator is an ordinary file name, which HexIDE itself can write (#6005), while
    /// <c>C:\x</c> stays rooted there so that a folder named <c>C:</c> inside the project never supplies it.
    /// </summary>
    internal static bool IsRootedWritten(string written) =>
        written.Length > 0 && (written[0] is '\\' or '/'
            || (written.Length >= 2 && written[1] == ':' && (OperatingSystem.IsWindows() || IsDrivePath(written))));

    internal static string? ResolveMemberPath(string projectDirectory, string written)
    {
        if (written.Length >= 2 && char.IsAsciiLetter(written[0]) && written[1] == ':' && IsRootedWritten(written))
            return OperatingSystem.IsWindows() && IsDrivePath(written) ? ToHostPath(written) : null;
        if (IsRootRelative(written))
        {
            // #5896: reasoned, not measured against vb6.exe. Use the project's root, never the process's current drive.
            return Path.Join(FolderRoot(projectDirectory), ToHostPath(written[1..]));
        }
        // Two leading separators stay joined: the reach gate judges their written text before any lookup.
        return Path.Join(projectDirectory, ToHostPath(written));
    }

    internal static bool IsOtherNetworkDrive(string resolved, string projectDirectory, Func<string, DriveType> driveType)
    {
        if (!OperatingSystem.IsWindows() || !IsDrivePath(resolved))
            return false;
        var root = Path.GetPathRoot(resolved)!;
        // #5896: reasoned, not measured. DriveType reads the local mapping, without contacting its server.
        return !string.Equals(root, FolderRoot(projectDirectory), StringComparison.OrdinalIgnoreCase)
            && driveType(root) == DriveType.Network;
    }

    /// <summary>
    /// A root-relative path (<c>\Shared\Util.bas</c>) written again for a project file moving from
    /// <paramref name="fromDirectory"/> to <paramref name="toDirectory"/>. Where the two folders' roots differ, a drive or a
    /// share, the old root is written in front, so the line still names the same file (#6005). Written unchanged, it would
    /// name a file under the new root, and open that one silently if it exists. Qualified with a share, it is refused at
    /// the next open, as every network path a project names is, which the developer sees.
    /// </summary>
    internal static string QualifyRootRelativePath(string written, string fromDirectory, string toDirectory)
    {
        // TrimEnd, not Path.TrimEndingDirectorySeparator, which keeps a root's own separator and would write "C:\\x".
        if (IsRootRelative(written)
            && FolderRoot(fromDirectory)?.TrimEnd('\\', '/') is { Length: > 0 } fromRoot
            && FolderRoot(toDirectory)?.TrimEnd('\\', '/') is { } toRoot
            && !string.Equals(fromRoot, toRoot,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            return fromRoot + written;
        return written;
    }

    private static string? FolderRoot(string directory) =>
        Path.GetPathRoot(Path.GetFullPath(directory.Length == 0 ? "." : directory));

    private static bool IsDrivePath(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0])
        && path[1] == ':' && path[2] is '\\' or '/';

    private static bool IsRootRelative(string path) => path.Length > 0 && path[0] is '\\' or '/'
        && (path.Length == 1 || path[1] is not ('\\' or '/'));

    /// <summary>
    /// Rewrites a host-computed relative path into the separator a .vbp must carry. Applied to everything
    /// emitted into a project file, so a project saved on a non-Windows host is still a valid VB6 project
    /// rather than one only HexIDE can read back.
    /// </summary>
    public static string ToProjectFilePath(string hostRelativePath) =>
        hostRelativePath.Replace(System.IO.Path.DirectorySeparatorChar, '\\')
                        .Replace(System.IO.Path.AltDirectorySeparatorChar, '\\');

    /// <summary>
    /// Where the path a project-file line names sits in the line: after <c>Name;</c> on a <c>Module=</c> or
    /// <c>Class=</c> line, inside the quotes on <c>ResFile32=</c> and <c>Path32=</c>, the whole value on the bare-path
    /// keys. Null for a key whose path does not follow the project file, and for a line whose path is empty.
    /// </summary>
    /// <remarks>
    /// <c>HelpFile=</c> names a path too, but VB6's Save As writes it as it was typed (measured, #1406), so it is not one
    /// of these.
    /// </remarks>
    public static (string Key, int Start, int Length)? ItemLineFile(string line)
    {
        var eq = line.IndexOf('=');
        if (eq < 0)
            return null;
        var key = line[..eq].Trim();
        var start = eq + 1;
        if (key.Equals(ModuleKey, StringComparison.OrdinalIgnoreCase)
            || key.Equals(ClassKey, StringComparison.OrdinalIgnoreCase))
        {
            var semi = line.IndexOf(';', start);
            if (semi >= 0)
                start = semi + 1;
        }
        else if (!key.Equals(FormKey, StringComparison.OrdinalIgnoreCase)
                 && !key.Equals(UserControlKey, StringComparison.OrdinalIgnoreCase)
                 && !key.Equals(PropertyPageKey, StringComparison.OrdinalIgnoreCase)
                 && !key.Equals(UserDocumentKey, StringComparison.OrdinalIgnoreCase)
                 && !key.Equals(RelatedDocKey, StringComparison.OrdinalIgnoreCase)
                 && !key.Equals(DesignerKey, StringComparison.OrdinalIgnoreCase)
                 && !key.Equals(ResFileKey, StringComparison.OrdinalIgnoreCase)
                 && !key.Equals(MakePathKey, StringComparison.OrdinalIgnoreCase))
            return null;

        var end = line.Length;
        while (start < end && char.IsWhiteSpace(line[start]))
            start++;
        while (end > start && char.IsWhiteSpace(line[end - 1]))
            end--;
        if (key.Equals(ResFileKey, StringComparison.OrdinalIgnoreCase) || key.Equals(MakePathKey, StringComparison.OrdinalIgnoreCase))
        {
            // Quoted, as VB6 writes both. A value without its quotes is left as it is.
            if (end - start < 2 || line[start] != '"' || line[end - 1] != '"')
                return null;
            start++;
            end--;
        }
        return end > start ? (key, start, end - start) : null;
    }

    /// <summary>The <c>Startup=</c> value naming <c>Sub Main</c> rather than a form. VB6's own spelling,
    /// with the space and that casing; matched case-insensitively on read since the value is a name.</summary>
    public const string SubMainStartup = "Sub Main";
}
