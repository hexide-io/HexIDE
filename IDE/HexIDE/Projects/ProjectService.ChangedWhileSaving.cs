using System.IO;
using HexIDE.Forms.ViewModels;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;
using Serilog;

namespace HexIDE.Projects;

// A file that another program writes while a save writes the ones before it (#8945). A save looks at every file first and asks about
// those that changed. Then it writes them one after the other, and each is looked at again just before it's replaced.
public partial class ProjectService
{
    // What each file about to be replaced held when the questions about it were settled, by path, and null for one that wasn't there.
    // Set only while WriteBatch writes, which awaits nothing.
    private Dictionary<string, string?>? agreed;

    /// <summary>What a save has been told so far: what each file held when its change was asked about, by path, and what is written.</summary>
    private sealed class Answers() : Dictionary<string, string?>(StringComparer.Ordinal)
    {
        public List<Destination> Saved { get; } = [];
    }

    private sealed class ChangedMeanwhile(string path) : Exception($"{path} changed while the files before it were written")
    {
        public string Path { get; } = path;
    }

    // A destination's own file, and a designer's companion. Neither where it leads to another computer than the place it's saved to: a
    // save refuses the one after this, and the other is a link, which isn't followed.
    private IEnumerable<string> FilesReplacedBy(Destination destination, IReadOnlyList<Destination> destinations)
    {
        if (NotLocal(destination, destinations))
            yield break;
        if (!destination.Chosen || MayLookAt(destination.Path))
            yield return destination.Path;
        if ((destination.Document is FormDefinition || destination.Document is ModuleDefinition module && DesignerPartOf(module) is not null)
            && CompanionPathOf(MemberProject(destination.Document), destination.Path) is { } companion
            && (destination.Chosen ? MayLookAt(companion) : CompanionReachable(companion, Path.GetDirectoryName(destination.Path))))
            yield return companion;
    }

    // A picked file that is itself a link to another computer isn't followed, as the move replaces only the link. In a folder that is
    // such a link the file itself would go, and picking it there has reached that computer already.
    private static bool MayLookAt(string picked)
    {
        try { return CompanionReachable(picked, Path.GetDirectoryName(picked)) || new FileInfo(picked).LinkTarget is null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }   // the look then says why
    }

    /// <summary>
    /// What the files of <paramref name="destinations"/> hold, their companions included. Taken before the last round of questions, so
    /// a change is seen either by a question or by <see cref="LastLook"/>. For a picked file it's what it held when it was picked, or
    /// when it was asked about, as one that another open project has too. The question gives nothing for one it may not read.
    /// </summary>
    private Dictionary<string, string?> HeldNow(IReadOnlyList<Destination> destinations, IReadOnlyDictionary<string, string?> picked,
        Answers kept)
    {
        var held = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var destination in destinations)
            foreach (var path in FilesReplacedBy(destination, destinations))
                held[path] = destination.Chosen && (kept.TryGetValue(path, out var then) && then is not null
                    || picked.TryGetValue(path, out then)) ? then : Held(path);
        return held;
    }

    private static string? Held(string path) => File.Exists(path) ? OnDisk(path) : null;

    /// <summary>
    /// The last thing before <paramref name="path"/> is replaced: whether it still holds what the save was free to replace. One that
    /// is gone, or that holds what is about to be written, loses nothing. One that can't be read ends the save with the reason, as
    /// nobody could say what would be lost.
    /// </summary>
    /// <param name="content">What is about to be written there, or null for a file about to be deleted.</param>
    /// <exception cref="ChangedMeanwhile">It holds something else, and stays as it is.</exception>
    private void LastLook(string path, byte[]? content)
    {
        if (agreed is null || !agreed.TryGetValue(path, out var then) || IsStillReplaced(path))
            return;
        var now = "";
        try
        {
            NamingTheFile(path, () => now = FileHasher.Hash(RegularFile.ReadAllBytes(path)));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // It isn't there, or is a link that leads nowhere.
            return;
        }
        if (now != then && (content is null || now != FileHasher.Hash(content)))
            throw new ChangedMeanwhile(path);
    }

    private string AlreadySaved(IReadOnlyList<Destination> saved) => string.Format(
        localization.GetString("Str.Dialog.FileConflict.AlreadySaved"), string.Join(", ", saved.Select(file => Path.GetFileName(file.Path))));

    /// <summary>The question about files changed outside HexIDE, with what this save has already written.</summary>
    private FileConflictViewModel ConflictQuestion(IReadOnlyList<Destination> saved) =>
        new() { AlreadySaved = saved.Count == 0 ? null : AlreadySaved(saved) };

    // Where no question covers the file, such as one picked in this save.
    private IOException RefusalOf(string path)
    {
        var refusal = new IOException(string.Format(localization.GetString("Str.Dialog.Save.ChangedMeanwhile"), Path.GetFileName(path)));
        Note(refusal, FailedFile, path);
        return refusal;
    }

    // A language server can yield the UI thread, so it's told once the save has stopped writing.
    private async Task AnnounceCreated(IReadOnlyList<string> created)
    {
        if (lspClient is not null)
            foreach (var uri in created)
                await lspClient().DidCreateFilesAsync([uri]);
    }

    // What follows the writing of a save's files, also where a later one of them wasn't written. A project can be closed at each await,
    // and its marks are forgotten then, so its sidecar would be written without them.
    private async Task FinishSaved(IReadOnlyList<Destination> written, IReadOnlyList<string> created, Func<Destination, bool> isStillOpen)
    {
        await AnnounceCreated(created);

        foreach (var destination in written)
            if (MemberPath(destination.Document) is not null)
                await UpdateSharedCopies(destination, isStillOpen(destination));

        foreach (var destination in written)
        {
            if (!isStillOpen(destination))
                continue;
            if (destination.Document is ProjectGroupDefinition)
                recentProjects.Add(destination.Path);
            else if (destination.Document is ProjectDefinition project)
            {
                recentProjects.Add(destination.Path);
                if (lspClient is not null)
                    await lspClient().WorkspaceChangedAsync();
                if (isStillOpen(destination))
                    await sidecar.SaveAsync(project);
            }
        }
    }
}
