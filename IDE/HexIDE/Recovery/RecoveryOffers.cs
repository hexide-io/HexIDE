using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using HexIDE.Forms.ViewModels;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Runtime.Serialization;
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
        if (backup.ProjectFileEdit is { } edit && project.AbsolutePath is { } projectPath
            && !Holds(projectPath, edit.Text, project.TextEncoding, folder))
            return true;
        if (backup.CarriedFiles?.Any(text => !HoldsText(PlaceNow(text.Path, backup.Path, project)!, text.Content.Text, folder)) == true)
            return true;
        var documents = DocumentsNow(project, backup);
        var held = Match(project, documents.Select(Backed.Of));
        foreach (var (document, target) in documents.Zip(held))
        {
            if (target switch
                {
                    null => document.Content is not null || document.Path is { } path && ProjectPathReach.Exists(path, folder),
                    FormDefinition form => document.Content is { } content && !projects.RecoveredMatches(form, content),
                    ModuleDefinition module => document.Content is { } content ? !projects.RecoveredMatches(module, content) : HasAnOlderName(module, document, project, backup),
                    _ => false,
                })
                return true;
        }
        // One saved over the file of a member that had been taken out is there already, and so is its old self.
        return RemovedBefore(project, backup, held).Exists(member => documents.Exists(document => IsInTheWayOf(member, document, folder)));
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
            w.Run.SavedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "");
        // With the project open, its own files are the ones a restore covers and the next save replaces, and a moved
        // project's are no longer where the backup recorded them (#7739).
        var folder = (opened?.AbsolutePath ?? record.Path) is { } own ? FolderOf(own) : null;
        var places = record.Documents.Select(d => d.Path);
        if (opened is not null)
        {
            var backed = record.Documents.Select(d => new Backed(d.Kind, d.Name, PlaceNow(d.Path, record.Path, opened))).ToList();
            places = backed.Zip(Match(opened, backed), (document, member) => PathOf(member) ?? document.Path);
        }
        var changed = record.Documents.Zip(places).Where(pair => ChangedSince(pair.First, pair.Second, folder))
            .Select(pair => pair.First.Name).ToList();
        if (record.ProjectFileEdit is not null && (opened?.AbsolutePath ?? record.Path) is { } projectPath
            && ChangedSince(projectPath, record.ProjectFileEditBase ?? record.ProjectFileHash, folder))
            changed.Add(Path.GetFileName(projectPath));
        changed.AddRange((record.CarriedFiles ?? [])
            .Where(text => ChangedSince(opened is null ? text.Path : PlaceNow(text.Path, record.Path, opened)!, text.DiskHash, folder))
            .Select(text => Path.GetFileName(text.Path)));
        return new RecoveryItemViewModel(record.Name, origin, backedUp,
            changed.Count > 0
                ? string.Format(localization.GetString("Str.Dialog.Recovery.ChangedOnDisk"), string.Join(", ", changed))
                : null,
            w)
        {
            Holds = Holding(record) is { Length: > 0 } names ? string.Format(localization.GetString("Str.Dialog.Recovery.Holds"), names) : null,
            WaitingForType = CanRestore(record) ? null
                : string.Format(localization.GetString("Str.Dialog.Recovery.WaitingForType"),
                    Path.GetFileName(record.Path is not null && !record.Scratch ? record.Path : record.RenderedAt)),
        };
    }

    // The names of the documents with unsaved work, which is what tells two backups of one project apart (#8734).
    private string Holding(RecoveryRun.ProjectRecord record)
    {
        const int shown = 8;
        var names = record.Documents.Where(document => document.File is not null).Select(document => document.Name).ToList();
        if (record.ProjectFileEdit is { } edit)
            names.Add(Path.GetFileName(edit));
        names.AddRange((record.CarriedFiles ?? []).Select(text => Path.GetFileName(text.Path)));
        return names.Count <= shown + 1 ? string.Join(", ", names)
            : string.Join(", ", names.Take(shown).Append(string.Format(localization.GetString("Str.Dialog.SaveOutside.More"), names.Count - shown)));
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

        // The code of a program that runs or is stopped doesn't change under it without the question typing asks (#8991). It comes
        // before anything else, so Cancel leaves the work in the list.
        if ((opened ?? (record.Path is { } file ? LoadedAt(file) : null)) is { } target && AddsTo(target, w)
            && !await projects.EndProgramToChange(target))
            return false;

        // Off the list before anything opens, or the opening would offer the same work again.
        waiting.Remove(w);
        var into = opened;
        var restored = false;
        var unplaced = new List<string>();
        var inTheWay = new List<string>();
        try
        {
            if (opened is not null)
                restored = await OverlayAsync(opened, backup, unplaced, inTheWay);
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
                into = LoadedAt(path);
                restored = into is not null && await OverlayAsync(into, backup, unplaced, inTheWay);
            }
            else if (record.Path is null || record.Scratch)
            {
                if (await projects.RestoreUnsavedProject(backup, unplaced) is { } rebuilt)
                {
                    (restored, into) = (true, rebuilt);
                    OverlayCarried(rebuilt, backup, unplaced, inTheWay);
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
            inTheWay.Clear();
        }
        catch (OperationCanceledException)
        {
            // An open the person cancelled, as the project being open already.
        }

        if (!restored)
        {
            waiting.Add(w);
            await Failed(unplaced.Count + inTheWay.Count > 0 ? string.Join(", ", unplaced) : record.Name, string.Join(", ", inTheWay));
            return false;
        }
        if (unplaced.Count + inTheWay.Count > 0)
        {
            // The backup is the only place that has these, so it stays, for the File menu (#8639). It's off this list, though: the
            // project is open now, and a second Restore would open it again.
            Log.Warning("Crash recovery kept the backup of {Project}: {Files} found no place in it", record.Name, unplaced.Concat(inTheWay));
            waiting.Add(w);
            await Failed(string.Join(", ", unplaced), string.Join(", ", inTheWay));
            return true;
        }
        // Not before this run has a copy of its own. What's restored can end HexIDE again, as a form that can't be drawn does as soon as it's
        // opened, and the next backup is up to five seconds away. Without that copy the old one stays, for the File menu.
        if (await recovery.BackUpNowAsync(into!))
            Resolve(w);
        else
        {
            Log.Warning("Crash recovery kept the backup of {Project}: what was restored from it couldn't be backed up again yet", record.Name);
            waiting.Add(w);
        }
        return true;
    }

    // Puts each backed-up document into the open project, and adds back any it no longer holds, except to a contributed
    // project, whose membership is its add-in's: a document it no longer lists is left out, and the overlay isn't whole. Nor is it
    // where a document has unsaved changes, which stay. Those are named in inTheWay, since the developer can save them and try
    // again (#8728), and the other files left out in unplaced.
    //
    // It reads every file first, then works out what can go where, and only then changes anything. From the first change on,
    // nothing waits or asks: nobody can type or answer in the middle of it, and it's never left half done.
    private async Task<bool> OverlayAsync(ProjectDefinition project, UnsavedProject backup, ICollection<string> unplaced,
        ICollection<string> inTheWay)
    {
        var folder = project.AbsolutePath is { } own ? FolderOf(own) : null;
        var documents = DocumentsNow(project, backup);
        var files = await ReadFilesAsync();

        // What's typed in an open window counts as unsaved too, so it's handed over first, as it is for a backup.
        eventBus.Publish(new ApplyAllUnsavedChangesEvent { OnlyWhereAhead = true });
        // Matched again, since reading let the project change.
        var held = Match(project, documents.Select(Backed.Of));
        var gone = RemovedBefore(project, backup, held);
        var places = new List<Place>();
        var settled = new List<Place>();
        for (var i = 0; i < documents.Count; i++)
        {
            var (document, match, read) = (documents[i], held[i], held[i] is null ? files[i] : new FileRead(false));
            if (match is not null && (document.Content is { } text ? Matches(match, text) : !HasAnOlderName(match, document, project, backup)))
            {
                var name = match is FormDefinition form ? form.Name : ((ModuleDefinition)match).Name;
                settled.Add(new Place(document, match, null, name, document.Content?.FileName ?? Path.GetFileName(document.Path!)));
                continue;
            }
            if (match is null && document.Content is null && !read.IsThere)
                continue;
            var member = match ?? read.Moved?.Definition;
            var place = new Place(document, member, read.File, document.Content is null && read.File is { } file ? file.Name : document.Name,
                document.Content?.FileName ?? Path.GetFileName(document.Path!));
            // Text whose own file isn't a form or module any more comes back with no file. One that can't be read just now waits.
            var canGo = (read.Moved is null || read.File is not null && gone.Contains(read.Moved)) && !read.Failed
                && (document.Content is not null || read.File is not null || match is not null)
                && (member is null ? project.Offers.ChangesMembership : !HasWork(member)) && projects.CanReadRecovered(project, document);
            if (canGo)
                places.Add(place);
            else if (member is not null && HasWork(member))
                // Its own file, which is the one to save, and not one it was saved as since.
                inTheWay.Add(PathOf(member) is { } memberFile ? Path.GetFileName(memberFile) : place.FileName);
            else
                unplaced.Add(place.FileName);
        }
        // Never taken out for another one: this is the only member there is of a document whose other file couldn't be used.
        gone.RemoveAll(member => files.Exists(read => read.Moved == member));

        // Two members can't have one name: VB6 refuses a project like that. Those about to be put in place give up theirs, and one
        // that had been taken out of the project goes. Any other keeps its own, and then what needs that name waits: one with
        // unsaved work, one that holds its backup already, and one that waits itself (#8570, #8722).
        while (places.Find(place => !CanHaveItsName(place)) is { } stuck)
        {
            places.Remove(stuck);
            unplaced.Add(stuck.FileName);
        }

        if (backup.ProjectFileEdit is { } edit && project.AbsolutePath is { } projectPath
            && !Holds(projectPath, edit.Text, project.TextEncoding, folder))
        {
            editors.EditProjectFile(new ProjectFileSource(project));
            var tab = dock.OpenDocuments.OfType<ProjectFileDocumentViewModel>()
                .FirstOrDefault(tab => tab.Source.Owner == project);
            if (tab is { IsReadOnlyDocument: false } && (!tab.IsModified || tab.Document.Text == edit.Text))
                tab.Restore(edit.Text, backup.ProjectFileEditBase ?? backup.ProjectFileHash);
            else
                (tab is { IsReadOnlyDocument: false } ? inTheWay : unplaced).Add(edit.FileName);
        }
        OverlayCarried(project, backup, unplaced, inTheWay);
        // One that had been taken out goes where a document in the backup has its name, or is what became of it.
        foreach (var (member, place) in gone.Where(member => !GivesUpItsName(member) && !HasWork(member.Definition))
            .Select(member => (member, settled.Concat(places).FirstOrDefault(place => IsInTheWayOf(member, place.Document, folder) || member.IsNamed(place.Name))))
            .Where(pair => pair.Item2 is not null).ToList())
        {
            var starts = member.Form is { } old && project.StartupForm == old;
            projects.TakeOut(member);
            if (starts && place!.Member is FormDefinition now)
                project.StartupForm = now;
        }
        // The ones it holds go first, since one of them can still have the name of one to add. A UserControl goes before the forms that can
        // hold it under a new name.
        foreach (var place in places.OrderBy(place => place.Member is null).ThenBy(place => place.Document.Kind != nameof(ModuleKind.UserControl)))
        {
            if (!await PutAsync(place))
                unplaced.Add(place.FileName);
        }
        // The project file names its startup form, and the form can have another name since (#8864). A project file that somebody
        // changed since the crash says what they want.
        if (backup.Startup is { } starting && IsAsBackedUp(project, backup))
        {
            // No form can have that name.
            if (starting == Vb6ProjectPaths.SubMainStartup)
                project.StartsAtSubMain = true;
            else if (settled.Concat(places).FirstOrDefault(place => place.Member is FormDefinition
                && string.Equals(place.Document.Name, starting, StringComparison.OrdinalIgnoreCase))?.Member is FormDefinition starter)
                project.StartupForm = starter;
        }
        // What was worked out above rules this out. Should it happen all the same, the restore isn't called done.
        foreach (var place in places.Concat(settled).Where(place => Holders(place).Count > 0 && !unplaced.Contains(place.FileName)))
            unplaced.Add(place.FileName);
        return unplaced.Count + inTheWay.Count == 0;

        async Task<List<FileRead>> ReadFilesAsync()
        {
            var matches = Match(project, documents.Select(Backed.Of));
            var removed = RemovedBefore(project, backup, matches);
            var reads = new List<FileRead>();
            foreach (var (document, match) in documents.Zip(matches))
            {
                // A document's folder can have become a link to another computer, which the load refused and File.Exists follows.
                // Judge where it leads first, and restore one that leaves as a missing file is restored (#6908).
                if (match is not null || !project.Offers.ChangesMembership || document.Path is not { } path
                    || !ProjectPathReach.MayRead(LocalPath.FullPath(path), folder) || !FileExists(path))
                {
                    reads.Add(new FileRead(false));
                    continue;
                }
                // Saved as another file since the project was. The member it was goes over to that file, and so keeps its place in
                // the project and stays its startup form (#8688).
                var moved = removed.Find(member => Became(member, document, folder));
                if (moved is not null)
                    removed.Remove(moved);
                try
                {
                    reads.Add(new FileRead(true, moved, moved is null
                        ? await projects.ReadUnlistedFile(project, document)
                        : await projects.ReadMovedFile(moved, document)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Warning(ex, "Crash recovery could not read {Path}", path);
                    reads.Add(new FileRead(true, moved, Failed: true));
                }
            }
            return reads;
        }

        bool Matches(object member, UnsavedFile content) => member is FormDefinition form
            ? projects.RecoveredMatches(form, content) : projects.RecoveredMatches((ModuleDefinition)member, content);

        bool HasWork(object member) => member is FormDefinition form
            ? projects.HasUnsavedWork(form) : projects.HasUnsavedWork((ModuleDefinition)member);

        bool CanHaveItsName(Place place) =>
            !places.Exists(other => other != place && string.Equals(other.Name, place.Name, StringComparison.OrdinalIgnoreCase))
            && Holders(place).TrueForAll(holder => GivesUpItsName(holder) || gone.Contains(holder) && !HasWork(holder.Definition));

        bool GivesUpItsName(DocumentIdentity member) => places.Exists(place => place.Member == member.Definition);

        // The other members that have the name now.
        List<DocumentIdentity> Holders(Place place) => DocumentLookup.DocumentsOf(project)
            .Where(member => member.IsNamed(place.Name) && member.Definition != place.Member).ToList();

        // Awaits only what is done already.
        async Task<bool> PutAsync(Place place)
        {
            var isNew = place.Member is null;
            if (isNew)
            {
                place.Member = place.File is { } unlisted ? unlisted.Put() : projects.AddRecovered(project, place.Document);
                if (place.Member is null || place.File is null)
                    return place.Member is not null;
            }
            var form = place.Member as FormDefinition;
            var module = place.Member as ModuleDefinition;
            var put = true;
            await reloader.ReplaceAsync(
                WatchedFileTarget.For(form?.AbsolutePath ?? module?.AbsolutePath ?? place.Document.Name, form, module, dock.OpenDocuments),
                () =>
                {
                    if (!isNew)
                        place.File?.Put();
                    if (place.Document.Content is { } content && !Matches(place.Member!, content))
                        put = form is not null ? projects.ApplyRecovered(form, place.Document) : projects.ApplyRecovered(module!, place.Document);
                    else if (module is not null)
                        module.Name = place.Name;
                    return Task.FromResult(put);
                },
                announce: false);
            return put;
        }
    }

    // Puts each carried file's text back in its editor, as unsaved typing (#8296). One that was added after the project was last saved is
    // added again (#9020). One the project no longer carries, or can't read, has no editor to put it in, and is named in unplaced. One
    // whose editor holds other unsaved text keeps that (#8722), and is named in inTheWay.
    private void OverlayCarried(ProjectDefinition project, UnsavedProject backup, ICollection<string> unplaced, ICollection<string> inTheWay)
    {
        var folder = project.AbsolutePath is { } own ? FolderOf(own) : null;
        foreach (var text in backup.CarriedFiles ?? [])
        {
            var path = PlaceNow(text.Path, backup.Path, project)!;
            if (HoldsText(path, text.Content.Text, folder))
                continue;
            var carried = project.RelatedDocuments.FirstOrDefault(document => document.AbsolutePath is { } at && SamePath(at, path));
            // Every file in the backup was the project's at the crash. A project file that somebody changed since says what they want, and
            // one that lists it as a form or module can't have it twice. Where its path leads is judged before anything asks for it (#6908).
            if (carried is null && project.Offers.ChangesMembership && IsAsBackedUp(project, backup)
                && !DocumentLookup.DocumentsOf(project).Any(member => PathOf(member.Definition) is { } at && SamePath(at, path))
                && MayRead(path, folder) && FileExists(path))
                project.AddRelatedDocument(carried = new RelatedDocumentDefinition(project, Path.GetFileName(path), path));
            if (carried is not null)
                editors.EditRelatedDocument(carried);
            var tab = carried is null ? null
                : dock.OpenDocuments.OfType<RelatedDocumentEditorViewModel>().FirstOrDefault(tab => tab.RelatedDocument == carried);
            if (tab is not { LoadError: null })
                unplaced.Add(Path.GetFileName(path));
            else if (tab.IsDirty && tab.Document.Text != text.Content.Text)
                inTheWay.Add(Path.GetFileName(path));
            else
                tab.Restore(text.Content.Text, text.DiskHash);
        }
    }

    // A module opens under the name its project file has for its file, which is an older one where another module was saved over
    // that file since. A form's name is in its file. A project file that somebody changed since has the name they gave it.
    private bool HasAnOlderName(object member, UnsavedDocument document, ProjectDefinition project, UnsavedProject backup) =>
        member is ModuleDefinition module && !string.Equals(module.Name, document.Name, StringComparison.OrdinalIgnoreCase)
        && IsAsBackedUp(project, backup);

    // Whether document is what became of member, which its project lists by the file it had before. An older build's backup doesn't
    // say which file that is, so its name has to do.
    private static bool Became(DocumentIdentity member, UnsavedDocument document, string? folder) => KindOf(member.Definition) == document.Kind
        && (document.ListedAs is { } listed ? SameFile(listed, PathOf(member.Definition)!, folder) : member.IsNamed(document.Name));

    // Two members can't have one name, and one document can't be two members.
    private static bool IsInTheWayOf(DocumentIdentity member, UnsavedDocument document, string? folder) =>
        member.IsNamed(document.Name) || Became(member, document, folder);

    // A file a restore needs: whether it's there, the member the project lists for it under another file, and what was read. None is
    // read where it isn't a form or module, and Failed says that it couldn't be read at all.
    private sealed record FileRead(bool IsThere, DocumentIdentity? Moved = null, ReadMember? File = null, bool Failed = false);

    // Where a backed-up document goes: into Member, or into the project as a new one, and the name it has there.
    private sealed class Place(UnsavedDocument document, object? member, ReadMember? file, string name, string fileName)
    {
        public UnsavedDocument Document { get; } = document;
        public object? Member { get; set; } = member;
        public ReadMember? File { get; } = file;
        public string Name { get; } = name;
        public string FileName { get; } = fileName;
    }

    // What a backed-up document is matched by, from the backup or from the run's record of it, with the place its file has now.
    private readonly record struct Backed(string Kind, string Name, string? Path)
    {
        public static Backed Of(UnsavedDocument document) => new(document.Kind, document.Name, document.Path);
    }

    // The backup's documents, each with the place its file has now, and with the project's own controls under the name the project has. A
    // restore gives back no setting of a saved project, so a new name that wasn't saved is gone with the crash (#9259).
    private static List<UnsavedDocument> DocumentsNow(ProjectDefinition project, UnsavedProject backup)
    {
        var controls = project.Modules.Where(module => module.Kind == ModuleKind.UserControl).Select(module => module.Name)
            .Concat(backup.Documents.Where(document => document.Kind == nameof(ModuleKind.UserControl)).Select(document => document.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return backup.Documents.Select(document => document with
        {
            Path = PlaceNow(document.Path, backup.Path, project),
            ListedAs = PlaceNow(document.ListedAs, backup.Path, project),
            Content = document.Content is { } content && document.Kind is "Form" or nameof(ModuleKind.UserControl) or nameof(ModuleKind.PropertyPage)
                ? content with { Text = PreservedControlText.OfProject(content.Text, backup.Name, project.Name, controls) } : document.Content,
        }).ToList();
    }

    /// <summary>
    /// Which of <paramref name="project"/>'s documents each backed-up one is, in their order, with null for one it doesn't hold.
    /// By its file, for a name can have changed since the last save, and can be another file's by now: matched by name, a renamed
    /// module came back beside its old self, and a new one went over the file of the module that had its name (#8570).
    /// </summary>
    private static object?[] Match(ProjectDefinition project, IEnumerable<Backed> documents)
    {
        var backed = documents.ToList();
        var folder = project.AbsolutePath is { } own ? FolderOf(own) : null;
        var left = project.Forms.Cast<object>().Concat(project.Modules).ToList();
        var matches = new object?[backed.Count];

        Claim((document, member) => document.Path is { } path && PathOf(member) is { } now && SameFile(path, now, folder));
        Claim((document, member) => document.Path is null && PathOf(member) is null && SameName(document, member));
        // A file moved or renamed on disk since, whose project now names it there: its name is all that's left to go by.
        Claim((document, member) => document.Path is { } path && SameName(document, member) && MayRead(path, folder) && !FileExists(path));
        return matches;

        void Claim(Func<Backed, object, bool> isIt)
        {
            for (var i = 0; i < backed.Count; i++)
            {
                if (matches[i] is not null || left.Find(member => KindOf(member) == backed[i].Kind && isIt(backed[i], member)) is not { } found)
                    continue;
                matches[i] = found;
                left.Remove(found);
            }
        }

        static bool SameName(Backed document, object member) =>
            string.Equals(document.Name, (member as FormDefinition)?.Name ?? ((ModuleDefinition)member).Name, StringComparison.OrdinalIgnoreCase);
    }

    private static string KindOf(object member) => member is ModuleDefinition module ? module.Kind.ToString() : "Form";

    private static string? PathOf(object? member) => member switch
    {
        FormDefinition form => form.AbsolutePath,
        ModuleDefinition module => module.AbsolutePath,
        _ => null,
    };

    // By text, with a short name expanded only on this computer or on the open project's own share: a path from the backup can be one
    // the load has refused.
    private static bool SameFile(string a, string b, string? folder)
    {
        var share = LocalPath.ShareOf(folder);
        return HostFilePath.Comparer.Equals(LocalPath.Comparable(a, share), LocalPath.Comparable(b, share));
    }

    // Where a backed-up file is now, when its project has moved from the path given: at the same place in the project's folder
    // (#7739). Worked out from the text alone, since asking for a relative path can ask the file system about both.
    private static string? PlaceNow(string? path, string? from, ProjectDefinition project)
    {
        if (path is null || from is null || project.AbsolutePath is not { } to || SameFile(from, to, FolderOf(to))
            || Path.GetDirectoryName(from) is not { Length: > 0 } old || Path.GetDirectoryName(to) is not { Length: > 0 } now)
            return path;
        var inside = Path.TrimEndingDirectorySeparator(old) + Path.DirectorySeparatorChar;
        return path.StartsWith(inside, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? Path.Join(now, path[inside.Length..])
            : path;
    }

    // The members that had been taken out of the project when the backup was taken, which its file on disk still lists. Only while that
    // file is the one the backup was taken over: one that has changed since can list a member somebody added to it.
    private List<DocumentIdentity> RemovedBefore(ProjectDefinition project, UnsavedProject backup, object?[] held)
    {
        if (!project.Offers.ChangesMembership || !IsAsBackedUp(project, backup))
            return [];
        return project.Forms.Where(form => form.AbsolutePath is not null && !held.Contains(form)).Select(DocumentIdentity.For)
            .Concat(project.Modules.Where(module => module.AbsolutePath is not null && !held.Contains(module)).Select(DocumentIdentity.For))
            .ToList();
    }

    // Whether the project's file is the one the backup was taken over.
    private bool IsAsBackedUp(ProjectDefinition project, UnsavedProject backup) =>
        backup.ProjectFileHash is { } hash && project.AbsolutePath is { } path && baselineStore.TryGet(path)?.Hash == hash;

    private async Task<bool> DiscardAsync(Waiting w)
    {
        var answer = await windowManager.MessageBox(
            string.Format(localization.GetString("Str.Dialog.Recovery.DiscardConfirm"), w.Record.Name),
            localization.GetString("Str.Dialog.Recovery.Title"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            layout: MessageBoxLayout.SecondButtonDefault);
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

    // Saving first helps only where unsaved changes were in the way (#8728).
    private Task Failed(string files, string inTheWay = "") => windowManager.MessageBox(
        string.Join("\n\n", new[] { ("Str.Dialog.Recovery.Unsaved", inTheWay), ("Str.Dialog.Recovery.Failed", files) }
            .Where(part => part.Item2.Length > 0).Select(part => string.Format(localization.GetString(part.Item1), part.Item2))),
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
