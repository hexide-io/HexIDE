using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using HexIDE.Forms.ViewModels;
using HexIDE.IO;
using HexIDE.Localization;
using Serilog;

namespace HexIDE.Recovery;

/// <summary>
/// Offers back the unsaved work of IDE runs that ended without a clean exit (hexide-io/HexIDE#499 task group 2).
/// </summary>
public interface IRecoveryOffers
{
    /// <summary>
    /// Finds the runs that ended without a clean exit, and offers the work of every project in them that was never
    /// saved, or saved only to a scratch folder. Says whether anything was restored. A saved project's work waits until
    /// that project is opened.
    /// </summary>
    Task<bool> OfferAtStartAsync();

    /// <summary>Lists every project whose work is still waiting, for File → Recover Unsaved Work.</summary>
    Task ShowPendingAsync();
}

/// <inheritdoc/>
/// <remarks>
/// <para>
/// <b>Offered where the work can be placed.</b> A project that never had a file is offered at start, since there is
/// nothing to open. A saved one is offered as it is opened, matched by its path, or by its project file once nothing is
/// left at the old path: a moved project is still found, and a copy beside the original is not. File → Recover Unsaved
/// Work lists whatever is still waiting, so nothing is stranded behind a project that is never opened again.
/// </para>
/// <para>
/// <b>Restored work comes back unsaved.</b> The project is opened from disk as usual, then each backed-up document
/// takes its backup, with every baseline left as the file on disk is. So the documents read edited, and their files
/// change only when they are saved. A document whose backup is what it already holds is left alone.
/// </para>
/// <para>
/// <b>It never replaces work that isn't saved.</b> A document with unsaved changes of its own keeps them, and the backup
/// stays listed (#8722). Those changes have no other copy, and a restore can't be undone.
/// </para>
/// <para>
/// <b>A saved project's own settings are not restored.</b> Its backed-up project file says which documents it held,
/// and a document missing since is added back. A changed startup object or reference is not re-applied. Pending
/// project-file text comes back only as a tab edit for the developer to save or discard.
/// </para>
/// </remarks>
public sealed class RecoveryOffers : IRecoveryOffers
{
    private readonly IRecoveryService recovery;
    private readonly IProjectService projects;
    private readonly IProjectManager projectManager;
    private readonly IWindowManager windowManager;
    private readonly ILocalizationService localization;
    private readonly IDocumentDockService dock;
    private readonly IFileBaselineStore baselineStore;
    private readonly IClock clock;
    private readonly ContributedProjects contributed;
    private readonly FileReloader reloader;
    private readonly IEventBus eventBus;
    private readonly IEditorService editors;
    private readonly List<Waiting> waiting = [];
    private bool detected;

    /// <summary>
    /// How an offer asks whether a backed-up file is on disk, after the walk has judged its path; for tests, which record
    /// what is asked (#7658), as <see cref="ProjectPathReach.FileExists"/> does for the walk's own question.
    /// </summary>
    internal static Func<string, bool> FileExists { get; set; } = File.Exists;

    public RecoveryOffers(IRecoveryService recovery, IProjectService projects, IProjectManager projectManager,
        IWindowManager windowManager, ILocalizationService localization, IDocumentDockService dock,
        IFileBaselineStore baselineStore, IClock clock, IEventBus eventBus, IStatusBarService statusBar,
        IHeaderRefresher headerRefresher, IEditorService editors, ContributedProjects contributed)
    {
        this.editors = editors;
        this.contributed = contributed;
        this.recovery = recovery;
        this.projects = projects;
        this.projectManager = projectManager;
        this.windowManager = windowManager;
        this.localization = localization;
        this.dock = dock;
        this.baselineStore = baselineStore;
        this.clock = clock;
        this.eventBus = eventBus;
        reloader = new FileReloader(projects, eventBus, statusBar, localization, headerRefresher);
        eventBus.Subscribe<ProjectOpenedEvent>(e => OfferForAsync(e.Project).ListenErrors());
    }

    /// <summary>The work still waiting, for a test to read.</summary>
    internal int WaitingCount => waiting.Count;

    public async Task<bool> OfferAtStartAsync()
    {
        Detect();
        var atStart = waiting.Where(w => (w.Record.Path is null || w.Record.Scratch) && CanRestore(w.Record)).ToList();

        // A scratch project counts as unsaved whatever it holds (#2678), so a killed --newproject run leaves a
        // backup even when nothing was edited. One its files on disk already hold, byte for byte, is not offered.
        foreach (var w in atStart.Where(w => w.Record.Scratch && FilesHold(w)).ToList())
        {
            Log.Information("Crash recovery dropped the backup of {Project}: its scratch files already hold it", w.Record.Name);
            Resolve(w);
            atStart.Remove(w);
        }
        if (atStart.Count == 0)
            return false;
        return await OfferAsync(atStart, opened: null) > 0;
    }

    // Whether every file w's backup holds is on disk already, as the bytes its save would write.
    private static bool FilesHold(Waiting w)
    {
        UnsavedProject backup;
        try
        {
            backup = w.Run.Read(w.Record);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        if (backup.Path is not { } projectPath)
            return false;
        var folder = FolderOf(projectPath);
        if (backup.ProjectFile is { } projectFile && !Holds(projectPath, projectFile.Text, backup.Encoding, folder)
            || backup.ProjectFileEdit is { } edit && !Holds(projectPath, edit.Text, backup.Encoding, folder)
            || backup.CarriedFiles?.Any(text => !HoldsText(text.Path, text.Content.Text, folder)) == true)
            return false;
        foreach (var document in backup.Documents)
        {
            if (document.Content is not { } content)
                continue;
            if (document.Path is not { } path || !Holds(path, content.Text, document.Encoding, folder))
                return false;
            if (content is { CompanionFileName: { } companionName, Companion: { } companion }
                && !Holds(Path.Combine(Path.GetDirectoryName(path) ?? "", companionName), companion, folder))
                return false;
        }
        return true;
    }

    // The folder a project's file is in, whose share its members may be read from.
    private static string? FolderOf(string projectPath) => Path.GetDirectoryName(LocalPath.FullPath(projectPath));

    private static bool Holds(string path, string text, Vb6TextEncoding encoding, string? folder)
    {
        byte[] bytes;
        try
        {
            bytes = Vb6TextFile.Encode(text, encoding);
        }
        catch (EncoderFallbackException)
        {
            return false; // a save would refuse it, so the file can't hold it
        }
        return Holds(path, bytes, folder);
    }

    // A file's folder can have become a link to another computer since the backup, and this is asked at start, before any
    // dialog. One that leads off this computer isn't read, and doesn't hold the backup, so the work is offered (#7737).
    private static bool Holds(string path, byte[] bytes, string? folder)
    {
        try
        {
            return MayRead(path, folder) && FileExists(path) && RegularFile.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Whether a carried file already says text, read as its editor reads it (#8296).
    private static bool HoldsText(string path, string text, string? folder)
    {
        try
        {
            return MayRead(path, folder) && FileExists(path)
                && RelatedDocumentEditorViewModel.Read(RegularFile.ReadAllBytes(path)).Text == text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool MayRead(string path, string? folder) => ProjectPathReach.MayRead(LocalPath.FullPath(path), folder);

    public async Task ShowPendingAsync()
    {
        Detect();
        if (waiting.Count == 0)
        {
            await windowManager.MessageBox(localization.GetString("Str.Dialog.Recovery.Nothing"),
                localization.GetString("Str.Dialog.Recovery.Title"), icon: MessageBoxIcon.Information);
            return;
        }
        await OfferAsync([.. waiting], opened: null);
    }

    /// <summary>Offers the work that belongs to <paramref name="project"/>, which has just been opened from its file.</summary>
    internal async Task OfferForAsync(ProjectDefinition project)
    {
        Detect();
        if (project.AbsolutePath is not { } path || waiting.Count == 0)
            return;
        var hash = baselineStore.TryGet(path)?.Hash;
        // An old path that now leads off this computer isn't asked about, so nothing says its project has gone, and this one
        // could be a copy. The work stays waiting (#7737).
        var matches = waiting.Where(w => CanRestore(w.Record) && w.Record.Path is { } old
            && (SamePath(old, path) || hash is not null && w.Record.ProjectFileHash == hash
                && MayRead(old, FolderOf(old)) && !FileExists(old))).ToList();

        // A backup that says nothing the opened project doesn't already is not offered, and goes. A tick inside a
        // load leaves one, with every document captured as unsaved and each identical to its file.
        foreach (var w in matches.Where(w => !AddsTo(project, w)).ToList())
        {
            Log.Information("Crash recovery dropped the backup of {Project}: its files on disk already hold it", w.Record.Name);
            Resolve(w);
            matches.Remove(w);
        }
        if (matches.Count > 0)
            await OfferAsync(matches, project);
    }

    // Whether restoring w into project would change anything: a document it holds differently, or one it lacks.
    private bool AddsTo(ProjectDefinition project, Waiting w)
    {
        UnsavedProject backup;
        try
        {
            backup = w.Run.Read(w.Record);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // offered, and the restore says it can't be read
        }
        // A document the project lacks can be one the load just refused, its folder having become a link to another
        // computer, and File.Exists goes through it (#7147). One that leads off this computer is left unasked, and counts
        // as absent: the restore's overlay refuses it too, so restoring wouldn't bring it back.
        var folder = project.AbsolutePath is { } own ? FolderOf(own) : null;
        return backup.ProjectFileEdit is { } edit && project.AbsolutePath is { } projectPath
            && !Holds(projectPath, edit.Text, project.TextEncoding, folder)
            || backup.CarriedFiles?.Any(text => !HoldsText(CarriedPathIn(project, backup.Path, text.Path), text.Content.Text, folder)) == true
            || backup.Documents.Any(document => Find(project, document) switch
        {
            null => document.Content is not null || document.Path is { } path && ProjectPathReach.Exists(path, folder),
            FormDefinition form => document.Content is { } content && !projects.RecoveredMatches(form, content),
            ModuleDefinition module => document.Content is { } content && !projects.RecoveredMatches(module, content),
            _ => false,
        });
    }

    /// <summary>Finds and claims the runs that ended uncleanly, once a session.</summary>
    internal void Detect()
    {
        if (detected)
            return;
        detected = true;
        if (recovery.RunFolder is not { } own || Path.GetDirectoryName(own) is not { } root)
            return;
        try
        {
            foreach (var run in PendingRun.Find(root, own, PendingRun.IsAlive, clock.UtcNow))
                foreach (var project in run.Projects)
                    waiting.Add(new Waiting(run, project));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Crash recovery could not look for unsaved work in {Root}", root);
        }
    }

    // Shows the dialog, and answers how many projects were restored from it.
    private async Task<int> OfferAsync(IReadOnlyList<Waiting> offered, ProjectDefinition? opened)
    {
        var restored = 0;
        var dialog = new RecoveryDialogViewModel(localization,
            offered.OrderByDescending(w => w.Run.SavedAt).Select(w => Describe(w, opened)),
            async item =>
            {
                if (!await RestoreAsync((Waiting)item.Key, opened))
                    return false;
                restored++;
                return true;
            },
            item => DiscardAsync((Waiting)item.Key));
        await windowManager.ShowDialog(dialog);
        return restored;
    }

    private bool CanRestore(RecoveryRun.ProjectRecord record)
    {
        if (record.Path is { } path && !record.Scratch)
            return contributed.Find(path) is not null;
        return string.IsNullOrEmpty(record.RenderedAt) || contributed.Find(record.RenderedAt)?.Type.Format is not null;
    }

    private RecoveryItemViewModel Describe(Waiting w, ProjectDefinition? opened)
    {
        var record = w.Record;
        var origin = record.Path is null || record.Scratch
            ? localization.GetString("Str.Dialog.Recovery.NeverSaved")
            : opened?.AbsolutePath is { } now && !SamePath(now, record.Path)
                ? string.Format(localization.GetString("Str.Dialog.Recovery.MovedFrom"), Path.GetDirectoryName(record.Path))
                : string.Format(localization.GetString("Str.Dialog.Recovery.From"), Path.GetDirectoryName(record.Path));
        var backedUp = string.Format(localization.GetString("Str.Dialog.Recovery.BackedUp"),
            w.Run.SavedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "");
        // With the project open, its own files are the ones a restore covers and the next save replaces, and a moved
        // project's are no longer where the backup recorded them (#7739).
        var folder = (opened?.AbsolutePath ?? record.Path) is { } own ? FolderOf(own) : null;
        var changed = record.Documents.Where(d => ChangedSince(d, opened is null ? d.Path : PathIn(opened, d.Kind, d.Name) ?? d.Path, folder))
            .Select(d => d.Name).ToList();
        if (record.ProjectFileEdit is not null && (opened?.AbsolutePath ?? record.Path) is { } projectPath
            && ChangedSince(projectPath, record.ProjectFileHash, folder))
            changed.Add(Path.GetFileName(projectPath));
        changed.AddRange((record.CarriedFiles ?? [])
            .Where(text => ChangedSince(opened is null ? text.Path : CarriedPathIn(opened, record.Path, text.Path), text.DiskHash, folder))
            .Select(text => Path.GetFileName(text.Path)));
        return new RecoveryItemViewModel(record.Name, origin, backedUp,
            changed.Count > 0
                ? string.Format(localization.GetString("Str.Dialog.Recovery.ChangedOnDisk"), string.Join(", ", changed))
                : null,
            w)
        {
            WaitingForType = CanRestore(record) ? null
                : string.Format(localization.GetString("Str.Dialog.Recovery.WaitingForType"),
                    Path.GetFileName(record.Path is not null && !record.Scratch ? record.Path : record.RenderedAt)),
        };
    }

    // A backed-up document whose file has changed on disk since the backup: restoring puts the backup in the IDE
    // over a newer file, which the next save would then replace (task 2.4).
    private static bool ChangedSince(RecoveryRun.DocumentRecord document, string? path, string? folder)
    {
        return document.File is not null && path is not null
            && (ChangedSince(path, document.DiskHash, folder) || CompanionChangedSince(document.CompanionDiskBaseline, path, folder));
    }

    private static bool CompanionChangedSince(CompanionBaseline? companion, string path, string? folder)
    {
        // The manifest names one file beside the designer.
        return companion?.FileName is { } name && name is not ("" or "." or "..")
            && Path.GetFileName(name) == name && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && Path.GetDirectoryName(path) is { Length: > 0 } directory
            && ChangedSince(Path.Join(directory, name), companion.Hash, folder);
    }

    // A backed-up file's folder can have become a link to another computer since the backup, and File.Exists follows it.
    // Judge where it leads first, and read one that leaves this computer as absent, as a missing file is (#6908).
    private static bool ChangedSince(string path, string? hash, string? folder)
    {
        if (hash is null || !ProjectPathReach.MayRead(LocalPath.FullPath(path), folder) || !FileExists(path))
            return false;
        try
        {
            return FileHasher.Hash(RegularFile.ReadAllBytes(path)) != hash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private async Task<bool> RestoreAsync(Waiting w, ProjectDefinition? opened)
    {
        var record = w.Record;
        UnsavedProject backup;
        try
        {
            backup = w.Run.Read(record);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Crash recovery could not read the backup of {Project}", record.Name);
            await Failed(record.Name);
            return false;
        }

        // Off the list before anything opens, or the opening would offer the same work again.
        waiting.Remove(w);
        var restored = false;
        var unplaced = new List<string>();
        try
        {
            if (opened is not null)
                restored = await OverlayAsync(opened, backup, unplaced);
            // A saved project's path is one the person opened and has now asked to open again, so it is opened as they left
            // it. A scratch one is HexIDE's own, so it is judged first, and restored as unsaved if it leads away (#7737).
            else if (record.Path is { } path && (!record.Scratch || MayRead(path, FolderOf(path))) && FileExists(path))
            {
                if (LoadedAt(path) is null)
                {
                    // Nobody chose this project's file here, as opening it by its own path would be: a group did, in the
                    // session that ended. Its saves are still judged against that group's folder (#6030).
                    if (backup.ListedBy is { } groupFile)
                        projects.RecoveredListing(path, groupFile);
                    await projects.OpenProject(path);
                }
                restored = LoadedAt(path) is { } loaded && await OverlayAsync(loaded, backup, unplaced);
            }
            else if (record.Path is null || record.Scratch)
            {
                if (await projects.RestoreUnsavedProject(backup, unplaced) is { } rebuilt)
                {
                    restored = true;
                    OverlayCarried(rebuilt, backup, unplaced);
                }
            }
            else
            {
                await windowManager.MessageBox(string.Format(localization.GetString("Str.Dialog.Recovery.NotFound"),
                    record.Name, Path.GetDirectoryName(record.Path)), localization.GetString("Str.Dialog.Recovery.Title"),
                    icon: MessageBoxIcon.Information);
                waiting.Add(w);
                return false;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warning(ex, "Crash recovery could not restore {Project}", record.Name);
            unplaced.Clear();
        }
        catch (OperationCanceledException)
        {
            // An open the person cancelled, as the project being open already.
        }

        if (!restored)
        {
            waiting.Add(w);
            await Failed(unplaced.Count > 0 ? string.Join(", ", unplaced) : record.Name);
            return false;
        }
        if (unplaced.Count > 0)
        {
            // The backup is the only place that has these, so it stays, for the File menu (#8639). It's off this list, though: the
            // project is open now, and a second Restore would open it again.
            Log.Warning("Crash recovery kept the backup of {Project}: {Files} found no place in it", record.Name, unplaced);
            waiting.Add(w);
            await Failed(string.Join(", ", unplaced));
            return true;
        }
        Resolve(w);
        return true;
    }

    // Puts each backed-up document into the open project, and adds back any it no longer holds, except to a contributed
    // project, whose membership is its add-in's: a document it no longer lists is left out, and the overlay isn't whole. Nor is it
    // where a document has unsaved changes, which stay. The files left out are named in unplaced.
    private async Task<bool> OverlayAsync(ProjectDefinition project, UnsavedProject backup, ICollection<string> unplaced)
    {
        // What's typed in an open window counts as unsaved too, so it's handed over first, as it is for a backup.
        eventBus.Publish(new ApplyAllUnsavedChangesEvent { OnlyWhereAhead = true });
        var folder = project.AbsolutePath is { } own ? FolderOf(own) : null;
        if (backup.ProjectFileEdit is { } edit && project.AbsolutePath is { } projectPath
            && !Holds(projectPath, edit.Text, project.TextEncoding, folder))
        {
            editors.EditProjectFile(new ProjectFileSource(project));
            var tab = dock.OpenDocuments.OfType<ProjectFileDocumentViewModel>()
                .FirstOrDefault(tab => tab.Source.Owner == project);
            if (tab is { IsReadOnlyDocument: false } && (!tab.IsModified || tab.Document.Text == edit.Text))
                tab.Document.Text = edit.Text;
            else
                unplaced.Add(edit.FileName);
        }
        OverlayCarried(project, backup, unplaced);
        // A document's folder can have become a link to another computer, which the load refused and File.Exists follows.
        // Judge where it leads first, and restore one that leaves as a missing file is restored (#6908).
        foreach (var document in backup.Documents)
        {
            var target = Find(project, document);
            if (target is null && project.Offers.ChangesMembership && document.Path is { } path
                && ProjectPathReach.MayRead(LocalPath.FullPath(path), folder) && FileExists(path))
                target = await AddExistingAsync(project, document, path);
            if (document.Content is not { } content)
                continue;
            if (target is null)
            {
                if (projects.AddRecovered(project, document) is null)
                    unplaced.Add(content.FileName);
                continue;
            }

            var form = target as FormDefinition;
            var module = target as ModuleDefinition;
            if (form is not null ? projects.RecoveredMatches(form, content) : projects.RecoveredMatches(module!, content))
                continue;
            if (form is not null ? projects.HasUnsavedWork(form) : projects.HasUnsavedWork(module!))
            {
                unplaced.Add(content.FileName);
                continue;
            }
            var replaced = false;
            await reloader.ReplaceAsync(
                WatchedFileTarget.For(form?.AbsolutePath ?? module?.AbsolutePath ?? document.Name, form, module, dock.OpenDocuments),
                () => Task.FromResult(replaced = form is not null
                    ? projects.ApplyRecovered(form, document)
                    : projects.ApplyRecovered(module!, document)),
                announce: false);
            if (!replaced)
                unplaced.Add(content.FileName);
        }
        return unplaced.Count == 0;
    }

    // Puts each carried file's text back in its editor, as unsaved typing. A file the project no longer carries, or can't read,
    // has no editor to put it in, so it's named in unplaced and the backup stays (#8296).
    private void OverlayCarried(ProjectDefinition project, UnsavedProject backup, ICollection<string> unplaced)
    {
        var folder = project.AbsolutePath is { } own ? FolderOf(own) : null;
        foreach (var text in backup.CarriedFiles ?? [])
        {
            var path = CarriedPathIn(project, backup.Path, text.Path);
            if (HoldsText(path, text.Content.Text, folder))
                continue;
            var carried = project.RelatedDocuments.FirstOrDefault(document => document.AbsolutePath is { } at && SamePath(at, path));
            if (carried is not null)
                editors.EditRelatedDocument(carried);
            if (carried is not null && dock.OpenDocuments.OfType<RelatedDocumentEditorViewModel>()
                    .FirstOrDefault(tab => tab.RelatedDocument == carried) is { LoadError: null } tab)
                tab.Document.Text = text.Content.Text;
            else
                unplaced.Add(Path.GetFileName(path));
        }
    }

    // Where a carried file is now: with its project, when it was in the project's folder and the project has moved.
    private static string CarriedPathIn(ProjectDefinition project, string? projectWas, string path)
    {
        if (projectWas is null || project.AbsolutePath is not { } projectNow || SamePath(projectWas, projectNow)
            || FolderOf(projectWas) is not { } was || FolderOf(projectNow) is not { } now)
            return path;
        var full = LocalPath.FullPath(path);
        was = Path.TrimEndingDirectorySeparator(was) + Path.DirectorySeparatorChar;
        return full.StartsWith(was, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? Path.Join(now, full[was.Length..]) : path;
    }

    private async Task<object?> AddExistingAsync(ProjectDefinition project, UnsavedDocument document, string path)
    {
        if (document.Kind == "Form")
            return (await projects.AddExistingForm(project, path)).Document;
        return Enum.TryParse<ModuleKind>(document.Kind, out var kind)
            ? (await projects.AddExistingModule(project, path, kind)).Document
            : null;
    }

    private static object? Find(ProjectDefinition project, UnsavedDocument document) => Find(project, document.Kind, document.Name);

    private static object? Find(ProjectDefinition project, string kind, string name) =>
        kind == "Form"
            ? project.Forms.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
            : project.Modules.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)
                && m.Kind.ToString() == kind);

    private static string? PathIn(ProjectDefinition project, string kind, string name) => Find(project, kind, name) switch
    {
        FormDefinition form => form.AbsolutePath,
        ModuleDefinition module => module.AbsolutePath,
        _ => null,
    };

    private async Task<bool> DiscardAsync(Waiting w)
    {
        var answer = await windowManager.MessageBox(
            string.Format(localization.GetString("Str.Dialog.Recovery.DiscardConfirm"), w.Record.Name),
            localization.GetString("Str.Dialog.Recovery.Title"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (answer != MessageBoxResult.Yes)
            return false;
        Resolve(w);
        return true;
    }

    private void Resolve(Waiting w)
    {
        waiting.Remove(w);
        try
        {
            w.Run.Resolve(w.Record);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Crash recovery could not update {Folder} after {Project} was dealt with", w.Run.Folder, w.Record.Name);
        }
    }

    private Task Failed(string project) => windowManager.MessageBox(
        string.Format(localization.GetString("Str.Dialog.Recovery.Failed"), project),
        localization.GetString("Str.Dialog.Recovery.Title"), icon: MessageBoxIcon.Warning);

    private ProjectDefinition? LoadedAt(string path) =>
        projectManager.LoadedProjects.FirstOrDefault(p => p.AbsolutePath is { } loaded && SamePath(loaded, path));

    // Compared as each is written, with a short name expanded only where the path stays on this computer or its own share:
    // GetFullPath expands one by asking the file system through any link on the way (#6115, #7737).
    internal static bool SamePath(string a, string b) => string.Equals(Comparable(a), Comparable(b),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static string Comparable(string path) => LocalPath.Comparable(path, LocalPath.ShareOf(FolderOf(path)));

    private sealed record Waiting(PendingRun Run, RecoveryRun.ProjectRecord Record);
}
