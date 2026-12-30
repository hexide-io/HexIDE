using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Language;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;
using Serilog;

namespace HexIDE.Projects;

/// <summary>What <see cref="IProjectService.TakeProjectFileChange"/> made of a project file that changed on disk (#8586).</summary>
public enum ProjectFileChange
{
    /// <summary>The open project stays: nothing in the file concerns it, or it can't be read as a project.</summary>
    Left,

    /// <summary>Something is in the way, such as a running program, so it has to be tried again.</summary>
    Later,

    /// <summary>Something is unsaved, so the user has to choose between it and the file.</summary>
    Ask,

    /// <summary>The project was opened again from the file.</summary>
    Reopened,
}

public partial class ProjectService
{
    /// <summary>How long a changed project file waits for files it names that aren't there yet; shorter in tests.</summary>
    internal TimeSpan FilesToCome { get; set; } = TimeSpan.FromSeconds(3);

    private int savesUnderWay;

    // The version of a project file that the status bar has last said can't be read.
    private (string Path, string Version)? saidUnreadable;

    /// <inheritdoc/>
    public bool IsWritingFiles => builds.IsHeld || savesUnderWay > 0;

    /// <inheritdoc/>
    public async Task<ProjectFileChange> TakeProjectFileChange(ProjectDefinition project, Func<bool> busy, IReadOnlyCollection<object> keptBack)
    {
        // An add-in's project file isn't followed. A save goes on asking about it.
        if (project.ProjectFileWriter is not null || !ChecksOutsideChanges(project) || ProjectFileSource.ChosenPath(project) is not { } path)
            return ProjectFileChange.Left;

        var given = ProjectFileChange.Left;
        ReadAhead? ahead;
        try
        {
            ahead = await OnceItsFilesAreThere<ReadAhead>(() =>
            {
                given = busy() || !projectManager.LoadedProjects.Contains(project) ? ProjectFileChange.Later : ProjectFileChange.Left;
                return given == ProjectFileChange.Left && MayStillRead(path);
            }, async () =>
            {
                var read = await ReadAheadAsync(FormatOf(project), path);
                saidUnreadable = null;
                // The watcher sends a file here too that it couldn't read itself, and that one may be as HexIDE wrote it.
                return baselineStore.TryGet(path)?.Hash == FileHasher.Hash(read.Result.ProjectFileBytes) || TakeSettings(project, path, read.Result)
                    ? null : (read, StillToCome(project, path, read));
            });
        }
        catch (UnreadableProjectFileException unreadable)
        {
            Log.Information("{Path} changed on disk and can't be read, so the open project stays: {Reason}", path, unreadable.Message);
            // Written once more as it was, it isn't news.
            var version = (path, OnDisk(path));
            if (saidUnreadable != version)
                Say("Str.StatusBar.ProjectNotReloaded", path);
            saidUnreadable = version;
            return ProjectFileChange.Left;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return ProjectFileChange.Left;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Information(e, "{Path} changed on disk and can't be read, so the open project stays", path);
            Say("Str.StatusBar.ProjectNotReloaded", path);
            return ProjectFileChange.Left;
        }
        if (ahead is null)
            return given;

        // Reading took a while, and the files even longer. The project is looked at once more as the last thing before it's closed.
        var instead = ProjectFileChange.Left;
        return await ReloadProjectFile(project, new Dictionary<object, string>(), keptBack, ahead, () =>
        {
            if (busy() || !projectManager.LoadedProjects.Contains(project))
                instead = ProjectFileChange.Later;
            else
            {
                eventBus.Publish(new ApplyAllUnsavedChangesEvent());
                if (HasAnythingUnsaved(project, IsUntouchedButForNames) || keptBack.Any(member => ReferenceEquals(MemberProject(member), project)))
                    instead = ProjectFileChange.Ask;
            }
            return instead == ProjectFileChange.Left;
        }) ? ProjectFileChange.Reopened : instead;
    }

    /// <summary>
    /// Reads, and as long as files that are named there aren't on disk yet, waits for them and reads again. git writes the files one after
    /// another, and the project file isn't the last of them. After a wait everything is read once more: in those seconds a merge can have left
    /// its marks there. As long as files keep coming, or others are missing than the last time, git is still at it. What counts is what the
    /// reading didn't get: git deletes each file before it writes it anew, so one can be back by the time anybody looks.
    /// </summary>
    /// <param name="goOn">Asked before each reading. No ends it, with null.</param>
    /// <param name="read">Gives what it read and the files that are still to come, or null to end it.</param>
    /// <param name="busy">As long as it says yes, nothing is read, and the time for the files begins anew after that.</param>
    private async Task<T?> OnceItsFilesAreThere<T>(Func<bool> goOn, Func<Task<(T Read, List<(string File, string Folder)> ToCome)?>> read,
        Func<bool>? busy = null) where T : class
    {
        List<(string File, string Folder)> toCome = [];
        var last = false;
        for (var until = DateTime.UtcNow + FilesToCome; ; await Task.Delay(100))
        {
            while (busy?.Invoke() == true)
            {
                await Task.Delay(100);
                (last, until) = (false, DateTime.UtcNow + FilesToCome);
            }
            if (!goOn())
                return null;
            var before = toCome;
            T now;
            try
            {
                if (await read() is not { } got)
                    return null;
                (now, toCome) = got;
            }
            catch (Exception e) when (e is (IOException or UnauthorizedAccessException) and not (FileNotFoundException or DirectoryNotFoundException)
                && DateTime.UtcNow < until)
            {
                // Held by another program, such as git or a virus scanner, which is over in a moment.
                continue;
            }
            if (last || toCome.Count == 0)
                return now;
            if (!toCome.SequenceEqual(before))
                until = DateTime.UtcNow + FilesToCome;
            for (var left = StillMissing(); left > 0 && DateTime.UtcNow < until;)
            {
                await Task.Delay(100);
                var missing = StillMissing();
                if (missing < left)
                    until = DateTime.UtcNow + FilesToCome;
                left = missing;
            }
            if (DateTime.UtcNow >= until)
                (last, until) = (true, DateTime.UtcNow + FilesToCome);
        }

        int StillMissing() => toCome.Count(file => !ProjectPathReach.Exists(file.File, file.Folder));
    }

    /// <summary>The windows that may hold a dialog, for <see cref="BusySinceNow"/>.</summary>
    internal Func<IReadOnlyList<Avalonia.Controls.Window>> OpenWindows { get; set; } = FileWatcherService.AllWindows;

    // What a Reload that somebody chose gives way to while it waits, as the watcher's own wait does: a save, a build, a run, a dialog or a drag. Only
    // what began after it: the Reload itself can come from a save, and a program that ran before is asked about.
    private Func<bool> BusySinceNow()
    {
        var (saves, held, ran, edited) = (savesUnderWay, builds.IsHeld, IsRunning(), IsEditing());
        return () =>
        {
            // What was under way then and has ended counts from the next time on.
            (saves, held, ran, edited) = (Math.Min(saves, savesUnderWay), held && builds.IsHeld, ran && IsRunning(), edited && IsEditing());
            return savesUnderWay > saves || builds.IsHeld && !held || IsRunning() && !ran || IsEditing() && !edited;
        };

        bool IsRunning() => runner?.Invoke() is { IsRunning: true };
        bool IsEditing() => FileWatcherService.EditUnderWay(windowManager, documents, OpenWindows());
    }

    /// <inheritdoc/>
    public IReadOnlyDictionary<object, string> AsTheyAre(IEnumerable<object> members)
    {
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        return members.Distinct(ReferenceEqualityComparer.Instance).ToDictionary(member => member!, member => StateOf(member!), ReferenceEqualityComparer.Instance);
    }

    // What an unsaved text is now, to tell whether it's still what somebody was asked about. A picture is part of it.
    private string StateOf(object unsaved)
    {
        switch (unsaved)
        {
            case ProjectFileDocumentViewModel tab: return tab.Document.Text;
            case RelatedDocumentEditorViewModel carried: return carried.Document.Text;
        }
        return StateWith(unsaved, CodeOf(unsaved));
    }

    // A form's or module's with this code, as its window can be ahead of it.
    private string StateWith(object member, string code)
    {
        try
        {
            var (text, companion) = Rendered(new Destination(member, OwnPath(member) ?? MemberName(member)));
            if (CodeOf(member) is var own && own != code)
                text = CodeBufferText.DesignerHalfOf(text, own) + code;
            return FileHasher.Hash(text) + (companion is { Length: > 0 } ? FileHasher.Hash(companion) : "");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Log.Information(e, "{Member} can't be rendered, so its code alone tells whether it was edited", MemberName(member));
            return code;
        }
    }

    // What a project file names and the reading didn't get, but for what the open project lacks already.
    private static List<(string File, string Folder)> StillToCome(ProjectDefinition? open, string path, ReadAhead read)
    {
        var folder = Path.GetDirectoryName(LocalPath.FullPath(path))!;
        return [.. read.Problems.NotRead.Select(written => Vb6ProjectPaths.ResolveMemberPath(folder, written)).OfType<string>()
            .Except(open is null ? [] : MissingFiles(open), HostFilePath.Comparer).Select(file => (file, folder))];
    }

    /// <inheritdoc/>
    public async Task TakeBuiltProjectFileAsync(ProjectDefinition project, Vb6BuildSource source)
    {
        if (ProjectFileSource.ChosenPath(project) is not { } path || project.ProjectFileWriter is not null
            || !projectManager.LoadedProjects.Contains(project))
            return;
        // The folder can have become a link to another computer while VB6 ran.
        if (!MayStillRead(path) || !File.Exists(path) || !ChangedOutside(path, []))
            return;
        try
        {
            var read = await FormatOf(project).ReadProjectAsync(path, HostAnsi, null, new DeserializeErrorSink(localization));
            if (!TakeSettings(project, path, read) && source.Before is { } before)
                TakeRaisedVersion(project, path, before, read);
        }
        catch (Exception e) when (e is UnreadableProjectFileException or IOException or UnauthorizedAccessException)
        {
            Log.Information(e, "{Path} can't be read after the build, so a later save asks about it", path);
        }
    }

    /// <inheritdoc/>
    public Task<bool> ReloadProjectFile(ProjectDefinition project, IReadOnlyDictionary<object, string> givenUp, IReadOnlyCollection<object> keptBack) =>
        ReloadProjectFile(project, givenUp, keptBack, null, null);

    private async Task<bool> ReloadProjectFile(ProjectDefinition project, IReadOnlyDictionary<object, string> givenUp,
        IReadOnlyCollection<object> keptBack, ReadAhead? ahead, Func<bool>? mayClose)
    {
        if (ProjectFileSource.ChosenPath(project) is not { } path || !projectManager.LoadedProjects.Contains(project))
            return false;
        openingAgainByItself = true;
        try
        {
            var saved = await ReopenFromDisk(project, path, givenUp: givenUp, keptBack: keptBack, ahead: ahead, mayClose: mayClose);
            Log.Information("{Path} changed on disk, and the project was opened again from it", path);
            if (saved.Count > 0)
                eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString("Str.StatusBar.SavedOutsideProject"),
                    string.Join(", ", saved.Select(Path.GetFileName)))));
            else
                Say("Str.StatusBar.FileReloaded", path);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException && projectManager.LoadedProjects.Contains(project))
        {
            Log.Information(e, "{Path} changed on disk and can't be read, so the open project stays", path);
            Say("Str.StatusBar.ProjectNotReloaded", path);
            return false;
        }
        finally
        {
            openingAgainByItself = false;
        }
    }

    private void Say(string key, string path) =>
        eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString(key), Path.GetFileName(path))));

    // Whatever closing the project would ask about. A designer's list of controls can be ahead of the model.
    private bool HasAnythingUnsaved(ProjectDefinition project, Func<object, bool>? butFor = null) => IsDirty(project)
        || project.Forms.Cast<object>().Concat(project.Modules).Any(member => MemberDirty(member) && butFor?.Invoke(member) != true)
        || UnsavedCarried(project).Any() || ProjectFileTab(project) is { IsModified: true } or { Applying: true }
        || documents?.OpenDocuments.OfType<FormEditViewModel>()
            .Any(designer => ReferenceEquals(designer.FormDefinition?.Owner, project) && designer.HasComponentsNotInModel) == true;

    // The files a project's kept lines name that aren't there. Only one that opening the project may read is looked for: a project
    // file from elsewhere can name one on another computer (#5946).
    private static IEnumerable<string> MissingFiles(ProjectDefinition project)
    {
        if ((project.ItemLinesDirectory ?? Path.GetDirectoryName(project.AbsolutePath)) is not { } folder)
            return [];
        return project.PreservedItemLines.Select(KeptLinePath).OfType<string>()
            .Select(written => (Written: written, File: Vb6ProjectPaths.ResolveMemberPath(folder, written)))
            .Where(named => named.File is not null && ProjectPathReach.MayOpen(named.Written, LocalPath.FullPath(named.File), folder)
                && !File.Exists(named.File))
            .Select(named => named.File!).ToList();
    }

    // The settings lines that HexIDE itself acts on as it opens a project. Every other one it only passes through, or reads when
    // it needs it.
    private static readonly string[] SettingsInUse = ["Object", "Reference", ProjectDefinition.ConditionalArgumentsKey];

    /// <summary>
    /// Takes a project file's settings over into the open project where nothing else in it has changed, so the project stays open
    /// with everything in it. VB6 writes such a file itself as it makes a program of a project with <c>AutoIncrementVer=1</c>:
    /// the next <c>RevisionVer</c>, and the first time the settings the file lacked (measured, where-make-puts-its-output.md).
    /// Whether it did.
    /// </summary>
    private bool TakeSettings(ProjectDefinition project, string path, ProjectFileRead read)
    {
        if (IsDirty(project) || ProjectFileTab(project) is { IsModified: true } or { Applying: true })
            return false;
        var ours = project.UnknownPreSectionLines.ToList();
        var theirs = read.Project.UnknownPreSectionLines.ToList();
        if (!InUse(ours).SequenceEqual(InUse(theirs)))
            return false;
        string rendered;
        var same = false;
        Replace(theirs);
        try
        {
            read.Project.Format ??= FormatOf(project);   // which opening it would set
            rendered = RenderProjectFile(project, path);
            same = rendered == RenderProjectFile(read.Project, path);
        }
        catch (Exception e)
        {
            Log.Warning(e, "{Path} changed on disk, and can't be compared with the open project", path);
            return false;
        }
        finally
        {
            if (!same)
                Replace(ours);
        }
        if (!same)
            return false;
        renderBaselines[path] = FileHasher.Hash(rendered);
        RecordRead(path, read.ProjectFileBytes);
        Log.Information("{Path} changed on disk in its settings alone, which the open project has taken over", path);
        ProjectFileTab(project)?.Refresh();
        return true;

        void Replace(List<(int PositionHint, string RawLine)> lines)
        {
            project.UnknownPreSectionLines.Clear();
            project.UnknownPreSectionLines.AddRange(lines);
        }

        static IEnumerable<string> InUse(IEnumerable<(int PositionHint, string RawLine)> lines) => lines.Select(line => line.RawLine)
            .Where(line => SettingsInUse.Contains(line.Split('=', 2)[0].Trim(), StringComparer.OrdinalIgnoreCase));
    }

    // The project file as it is, if that's what HexIDE last read or wrote there.
    private byte[]? KnownBytes(string path)
    {
        if (!MayStillRead(path))
            return null;
        try
        {
            var bytes = RegularFile.ReadAllBytes(path);
            return baselineStore.TryGet(path)?.Hash == FileHasher.Hash(bytes) ? bytes : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private const string RaisedVersion = "RevisionVer";

    // With an unsaved change in the project itself, its lines can't be taken over as they are: the change would go. The number
    // alone is, where the build changed nothing else but to add settings. One the user has typed stays.
    private void TakeRaisedVersion(ProjectDefinition project, string path, byte[] before, ProjectFileRead read)
    {
        var (was, now) = (Lines(before), Lines(read.ProjectFileBytes));
        var added = now.Except(was).Where(line => !IsKey(line, RaisedVersion)).ToList();
        if (was.Except(now).Any(line => !IsKey(line, RaisedVersion))
            || added.Any(line => !read.Project.UnknownPreSectionLines.Any(kept => kept.RawLine.Trim() == line)
                || SettingsInUse.Any(key => IsKey(line, key))))
            return;
        var raised = read.Project.UnknownPreSectionLines.FirstOrDefault(line => IsKey(line.RawLine, RaisedVersion));
        if (raised.RawLine is null)
            return;
        var lines = project.UnknownPreSectionLines;
        var at = lines.FindIndex(line => IsKey(line.RawLine, RaisedVersion));
        if (at < 0)
            lines.Add(raised);
        else if (was.Contains(lines[at].RawLine.Trim()))
            lines[at] = (lines[at].PositionHint, raised.RawLine);
        // What the build added comes along. The file counts as known from here on, so a save writes over it without a question.
        lines.AddRange(read.Project.UnknownPreSectionLines.Where(line => added.Contains(line.RawLine.Trim())
            && !lines.Any(own => IsKey(own.RawLine, line.RawLine.Split('=', 2)[0].Trim()))).ToList());
        RecordRead(path, read.ProjectFileBytes);
        Log.Information("{Path} has a new version number from the build, which the open project has taken over", path);

        // Compared as bytes: which code page the text is in makes no difference to whether a line is the same.
        static HashSet<string> Lines(byte[] bytes) =>
            [.. System.Text.Encoding.Latin1.GetString(bytes).Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)];
        static bool IsKey(string line, string key) => line.Split('=', 2)[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a project, as it was just read from its file, has <paramref name="path"/> among its forms and modules.</summary>
    private static bool Names(ProjectDefinition onDisk, string? path)
    {
        if (path is null)
            return false;
        // By text, and expanded only where the walk keeps it local, as KeptLineNames does (#6120).
        var share = onDisk.AbsolutePath is { } own ? LocalPath.ShareOf(Path.GetDirectoryName(LocalPath.FullPath(own))) : null;
        var wanted = LocalPath.Comparable(path, share);
        return onDisk.Forms.Select(form => form.AbsolutePath).Concat(onDisk.Modules.Select(module => module.AbsolutePath)).OfType<string>()
                .Any(member => HostFilePath.Comparer.Equals(LocalPath.Comparable(member, share), wanted))
            || onDisk.PreservedItemLines.Any(line => KeptLineNames(onDisk, line, path));
    }
}
