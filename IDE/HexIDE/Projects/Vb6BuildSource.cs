using System.Text.RegularExpressions;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;
using Serilog;

namespace HexIDE.Projects;

/// <summary>
/// Where a build of a project in place gets the project file it builds (#749): the project's own, or a copy written beside it
/// holding the work not yet saved.
/// </summary>
public interface IVb6BuildSources
{
    /// <summary>
    /// The project file a VB6 build of <paramref name="project"/> reads. With nothing unsaved it's the project's own file,
    /// and nothing is written. Otherwise it's a copy beside it, naming each unsaved form and module in a folder beside it
    /// too, which disposing the result removes. Null when the build mustn't go ahead, which has been said already.
    /// </summary>
    /// <param name="program">Where the build puts the program, which a copy names as its own file would.</param>
    /// <param name="buildSavedFiles">
    /// Asked when <paramref name="project"/> increases its version at each build and something is unsaved, with the unsaved
    /// documents' names joined: true builds the project's own file, as before, and false builds nothing.
    /// </param>
    /// <param name="refused">
    /// Told why whenever the result is null, for what the build reports, and whether a message box saying so is about to open.
    /// </param>
    Task<Vb6BuildSource?> PrepareVb6BuildAsync(ProjectDefinition project, string program, Func<string, Task<bool>> buildSavedFiles,
        Action<string, bool> refused);

    /// <summary>
    /// Called after a build of the project's own file. VB6 writes a project with <c>AutoIncrementVer=1</c> back with the next
    /// <c>RevisionVer</c>, which the open project takes over here. It kept the old number, and its next save asked about the
    /// file and could write that number again (#8505).
    /// </summary>
    /// <param name="source">What was built, from <see cref="PrepareVb6BuildAsync"/>.</param>
    Task TakeBuiltProjectFileAsync(ProjectDefinition project, Vb6BuildSource source);
}

/// <summary>
/// The project file one VB6 build reads, from <see cref="IVb6BuildSources.PrepareVb6BuildAsync"/>. Dispose it once the build
/// is over, to remove a copy.
/// </summary>
public sealed class Vb6BuildSource : IDisposable
{
    /// <summary>What a copy's names start with, in the project's folder: <c>.hexide-vb6build-</c> and 32 hex digits.</summary>
    internal const string CopyPrefix = ".hexide-vb6build-";

    // A copy's two names, the project file and the folder beside it, and nothing else: the sweep and the removal below delete
    // only what matches, in a folder a download may have filled.
    private static readonly Regex CopyName = new(@"\A\.hexide-vb6build-[0-9a-f]{32}(?:\.vbp)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly string own;
    private readonly string? folder;
    private bool disposed;

    private Vb6BuildSource(string own, string projectFile, string? folder, IReadOnlyList<(string Copy, string Own)> members)
    {
        this.own = own;
        ProjectFile = projectFile;
        this.folder = folder;
        // vb6.exe prints a member's path as the project file spells it, apart from case (measured, oracle PR #6650).
        CopiedMembers = members.ToDictionary(member => member.Copy, member => member.Own, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The project's own file, which a build reads as it is.</summary>
    /// <param name="before">What it holds, where the build may write it back and the open project differs from it.</param>
    public static Vb6BuildSource ProjectsOwn(string projectFile, byte[]? before = null) =>
        new(projectFile, projectFile, null, []) { Before = before };

    /// <summary>What the project's own file held before the build, or null where nothing needs it.</summary>
    internal byte[]? Before { get; private init; }

    /// <summary>A copy at <paramref name="projectFile"/>, with its members' files in <paramref name="folder"/>.</summary>
    /// <param name="own">The project's own file, which the copy stands in for.</param>
    /// <param name="members">Each copied member's file, and the member's own file where it has one.</param>
    internal static Vb6BuildSource Copy(string own, string projectFile, string folder, IReadOnlyList<(string Copy, string Own)> members) =>
        new(own, projectFile, folder, members);

    /// <summary>The project file to build.</summary>
    public string ProjectFile { get; }

    /// <summary>Whether <see cref="ProjectFile"/> is a copy written for this build.</summary>
    public bool IsCopy => folder is not null;

    /// <summary>
    /// Each copied member's file, looked up without case, and the member's own file where it has one, for the toolchain to
    /// report an error in the member's own document. Empty for the project's own file.
    /// </summary>
    public IReadOnlyDictionary<string, string> CopiedMembers { get; }

    /// <summary>
    /// The toolchain's output, as it's shown, naming no file of the copy's, which is gone by then: each copied member's path
    /// is put back to the member's own, and the copied project file's to the project's. Any other file of the copy's, such as a
    /// member's that was never saved, is named without its folder.
    /// </summary>
    public string MapOutput(string output)
    {
        if (folder is null)
            return output;
        foreach (var (copy, member) in CopiedMembers)
            output = Replace(output, copy, member);
        output = Replace(output, folder + Path.DirectorySeparatorChar, "");
        output = Replace(output, ProjectFile, own);
        return Replace(output, Path.GetFileName(ProjectFile), Path.GetFileName(own));

        static string Replace(string text, string copy, string shown) => text.Replace(copy, shown, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Removes the copy, if this is one. What can't be removed now goes at a later build (<see cref="Sweep"/>).</summary>
    /// <remarks>
    /// The project's folder is judged again first, as it was before the copy was written. It can have become a link to another
    /// computer while VB6 ran, and then nothing there is asked about or deleted, and the copy stays where it is.
    /// </remarks>
    public void Dispose()
    {
        if (disposed || folder is null)
            return;
        disposed = true;
        if (Path.GetDirectoryName(ProjectFile) is not { } projectFolder
            || !LocalPath.IsLocalOrOn(projectFolder, LocalPath.ShareOf(projectFolder)))
        {
            Log.Warning("Vb6BuildSource: leaving {Copy}, since its folder now leads off this computer", ProjectFile);
            return;
        }
        Remove(ProjectFile);
        Remove(folder);
    }

    /// <summary>
    /// Removes copies an earlier build left in <paramref name="projectFolder"/>, as HexIDE closing mid-build does: no
    /// <c>finally</c> runs then, and <c>vb6.exe</c> goes on building. Only one older than <paramref name="age"/> goes, which is
    /// well over the build's limit, so another IDE's build in progress keeps its copy.
    /// </summary>
    internal static void Sweep(string projectFolder, TimeSpan age)
    {
        string[] entries;
        try
        {
            entries = Directory.GetFileSystemEntries(projectFolder, CopyPrefix + "*");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Vb6BuildSource: couldn't look for earlier build copies in {Folder}", projectFolder);
            return;
        }
        foreach (var entry in entries)
        {
            if (!CopyName.IsMatch(Path.GetFileName(entry)))
                continue;
            try
            {
                // The entry's own time: a link's, not its target's.
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(entry) < age)
                    continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            Remove(entry);
        }
    }

    // One copy's project file or folder, never through a link: a link is removed as a link, and a folder is emptied of its
    // files and of links, never recursively, so a folder in it stays, and so does the folder holding it.
    private static void Remove(string path)
    {
        try
        {
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(path);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return;
            }
            if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
            {
                RemoveEntry(path, attributes);
                return;
            }
            foreach (var entry in Directory.GetFileSystemEntries(path))
            {
                var inner = File.GetAttributes(entry);
                if ((inner & FileAttributes.Directory) != 0 && (inner & FileAttributes.ReparsePoint) == 0)
                    continue;
                RemoveEntry(entry, inner);
            }
            Directory.Delete(path, recursive: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Vb6BuildSource: couldn't remove {Path}, so a later build will", path);
        }
    }

    // A file, or a link of either kind, which removes the link and nothing it leads to.
    private static void RemoveEntry(string path, FileAttributes attributes)
    {
        if ((attributes & FileAttributes.Directory) != 0)
            Directory.Delete(path, recursive: false);
        else
        {
            // A read-only file, as VB6 can leave one. Never a link's attributes: setting them could reach its target.
            if ((attributes & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) == FileAttributes.ReadOnly)
                File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            File.Delete(path);
        }
    }
}
