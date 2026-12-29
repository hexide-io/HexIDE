using HexIDE.Runtime.ProjectElements;
using HexIDE.IDE;

namespace HexIDE.Desktop.Server;

internal static class ProjectWriteSafety
{
    private const int RecoveryFilesKept = 5;

    private const string SaveProjectRoute =
        "Arming an answer for this document alone won't help. " +
        "Clear any pending answers with clear_file_dialog_answers, then arm answer_next_file_dialog once per " +
        "unsaved file in project order: forms, then modules, then the project file, and the group file if needed. Use absolute paths in an " +
        "existing directory (for --newproject-unsaved: Form1.frm, then Project1.vbp in that directory). " +
        "Invoke invoke_menu_item on the File menu's Save Project item (path 'File/Save Project1' for the " +
        "default project in English; dump_visual_tree gives the actual localized path, including the project " +
        "or group name), then retry this write.";

    public static string PickerRefusal(DocumentIdentity document) =>
        document.Project.AbsolutePath is null && document.Project.WorkingDirectory is null
            ? "cannot be saved: its project has no folder. Nothing was changed. " + SaveProjectRoute
            : ScriptedFileDialogs.PickerRefusal;

    public static string? NameRefusal(string name) =>
        name.IndexOfAny(['/', '\\', ':']) >= 0 || name is "." or ".." || Path.IsPathRooted(name)
            ? $"Refused '{name}': use a document name from get_project_info, not a rooted or relative path. Nothing was changed."
            : null;

    public static string? Prepare(DocumentIdentity document, out string note, WriteAttempt? attempt = null)
    {
        note = "";
        var path = document.AbsolutePath;
        if (path is null)
            path = ScriptedFileDialogs.NextSinglePath;
        // A cancel (including a multi-path answer) writes nothing.
        if (path is null)
            return null;
        string Refused(string reason) => reason + (document.AbsolutePath is null
            ? " The file-dialog answer is still pending; clear_file_dialog_answers discards it." : "");
        var root = document.Project.AbsolutePath is { } projectPath
            ? Path.GetDirectoryName(projectPath) : document.Project.WorkingDirectory;
        try
        {
            if (root is null)
                return Refused($"Refused '{path}': the project has no folder. Nothing was changed. " + SaveProjectRoute);
            var paths = new List<string> { path };
            if ((document.Form is not null || document.Module?.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage)
                && (document.Project.FormFormat ?? HexIDE.IDE.ProjectFormats.Of(document.Project)).CompanionPath(path) is { } companion)
                paths.Add(companion);
            foreach (var candidate in paths)
                if (Refusal(root, candidate) is { } refusal)
                    return Refused(refusal);
            var copies = new List<(string Path, string Backup)>();
            foreach (var candidate in paths)
            {
                if (!File.Exists(candidate)) continue;
                var backup = candidate + ".hexide-recovery-" + Guid.NewGuid().ToString("N");
                var created = false;
                try
                {
                    using var input = File.OpenRead(candidate);
                    using var output = HexIDE.IO.FilePermissions.CreateNew(backup, HexIDE.IO.FilePermissions.Of(input));
                    created = true;
                    input.CopyTo(output);
                    output.Flush(flushToDisk: true);
                }
                catch
                {
                    if (created) HexIDE.IO.FilePermissions.Delete(backup);
                    throw;
                }
                attempt?.Copies.Add((candidate, backup));
                copies.Add((candidate, backup));
                note = UndoNote(copies);
                if (attempt is null)
                    Prune(candidate);
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Refused($"Refused '{path}': could not protect the write: {ex.Message}. Nothing was changed." + (attempt is null ? note : attempt.FailureNote));
        }
    }

    // Every write says this, so it's one sentence, with the names alone: the copies are beside the files, whose path the reply gives
    // (#8569).
    private static string UndoNote(IReadOnlyList<(string Path, string Backup)> copies) =>
        $" To undo, copy {string.Join(" and ", copies.Select(copy => $"'{Path.GetFileName(copy.Backup)}'"))} beside "
        + $"{(copies.Count == 1 ? "it" : "them")} over {string.Join(" and ", copies.Select(copy => $"'{Path.GetFileName(copy.Path)}'"))}.";

    // Listed without asking a link in the project's folder where it leads (#7215).
    private static void Prune(string path)
    {
        foreach (var old in HexIDE.IO.RecoveryCopies.Stale(path, ".hexide-recovery-", "", RecoveryFilesKept))
            HexIDE.IO.FilePermissions.Delete(old.FullName);
    }

    internal sealed class WriteAttempt : IDisposable
    {
        internal List<(string Path, string Backup)> Copies { get; } = [];
        public bool Written { get; set; }

        public string FailureNote
        {
            get
            {
                Dispose();
                return string.Concat(Copies.Where(copy => File.Exists(copy.Backup)).Select(copy =>
                    $" Preserved the previous bytes of '{copy.Path}' at '{copy.Backup}'. To recover, copy that file back to '{copy.Path}'."));
            }
        }

        public void Dispose()
        {
            foreach (var (path, backup) in Copies)
            {
                // Tidying is best effort. It runs after the write, so a locked or unreadable file must not turn a
                // finished write into a failed call. A copy that can't be removed is kept, and FailureNote names it.
                try
                {
                    if (!File.Exists(backup)) continue;
                    // A save may throw after replacing one of the files. Keep that file's previous bytes.
                    if (!Written && File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(backup)))
                        File.Delete(backup);
                    else
                        Prune(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private static string? Refusal(string root, string path)
    {
        if (path.Replace('\\', '/').Split('/').Contains(".."))
            return $"Refused '{path}': parent traversal is not allowed. Nothing was changed.";
        // Made full, and expanded as GetFullPath expands them, only where the walk keeps both on this computer or the
        // project's share: GetFullPath expands a short name through any link on the way, so it reached the host a member's
        // folder had become a link to before the check below could refuse it (#6906).
        var share = HexIDE.IO.LocalPath.ShareOf(HexIDE.IO.LocalPath.FullPath(root));
        var expand = HexIDE.IO.LocalPath.MayExpand(root, share) && HexIDE.IO.LocalPath.MayExpand(path, share);
        var fullRoot = expand ? Path.GetFullPath(root) : HexIDE.IO.LocalPath.FullPath(root);
        var fullPath = expand ? Path.GetFullPath(path) : HexIDE.IO.LocalPath.FullPath(path);
        var relative = expand ? Path.GetRelativePath(fullRoot, fullPath) : HexIDE.IO.LocalPath.RelativePath(fullRoot, fullPath);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return $"Refused '{path}': outside project folder '{fullRoot}'. Nothing was changed.";
        // Refuse links inside the project, dangling ones included, before reading or writing anything. A link above the
        // project folder only leads to the project: macOS's /var is one, and so is a redirected Documents folder. Each
        // component is asked for its own attributes, from the project folder down, and nothing past the first link is
        // asked: asking whether the file exists went through the link to its host (#6906). A link's own attributes are read
        // through OwnAttributes, since off Windows File.GetAttributes stats a link's target as well (#7189).
        var part = fullRoot;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar))
        {
            part = Path.Combine(part, segment);
            FileAttributes attributes;
            try { attributes = HexIDE.IO.LocalPath.OwnAttributes(part); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { break; }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                return $"Refused '{path}': linked path '{part}' is not allowed. Nothing was changed.";
        }
        return null;
    }
}
