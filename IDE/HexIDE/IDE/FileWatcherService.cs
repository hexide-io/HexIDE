using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using HexIDE.Automation;
using HexIDE.Controls;
using HexIDE.Forms.ViewModels;
using HexIDE.Events;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;
using Serilog;

namespace HexIDE.IDE;

/// <summary>
/// Watches the directories of loaded projects for external changes to component files
/// (<c>.frm/.ctl/.pag/.bas/.cls</c> and their binary companions), and to the carried files open in an editor, and
/// reloads them. A clean file reloads silently, and one with unsaved edits is asked about.
/// A project's members are watched whatever their extension, with the companion an add-in's format names for each form (#8931).
/// <para>
/// FileSystemWatcher callbacks (background threads) only feed the <see cref="ChangeCoalescer"/>. A polling
/// timer drains coalesced batches, reads/compares against the <see cref="IFileBaselineStore"/> to drop the
/// IDE's own writes and mtime-only touches, then marshals the model/view refresh to the UI thread.
/// </para>
/// </summary>
public sealed class FileWatcherService : IFileWatcherService
{
    private const int PollIntervalMs = 100;

    private static readonly HashSet<string> SourceExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".frm", ".ctl", ".pag", ".bas", ".cls" };
    private static readonly HashSet<string> CompanionExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".frx", ".ctx", ".pgx" };

    private readonly IProjectManager projectManager;
    private readonly IDocumentDockService dock;
    private readonly IProjectRunnerService projectRunner;
    private readonly ISettingsService settings;
    private readonly IFileBaselineStore baselineStore;
    private readonly IProjectService projectService;
    private readonly IDisposable savedSubscription;
    private readonly IDisposable openedSubscription;
    private readonly IDisposable closedSubscription;

    // The carried files open in an editor, as the watchers name them. Replaced whole on the UI thread, and read on theirs. By
    // the host's rule for case: on Linux README.md and readme.md are two files, each with its own edit to lose.
    private volatile HashSet<string> carriedPaths = new(HostFilePath.Comparer);

    // The folders watched for one of those alone, with no file of a project's own in them. The same way.
    private volatile HashSet<string> carriedOnlyFolders = new(HostFilePath.Comparer);

    private readonly ChangeCoalescer coalescer;

    /// <summary>
    /// Whether a change the watchers reported is still waiting to be processed. Tests wait for this to clear: on macOS a
    /// write made just before a watch starts can still reach it a few milliseconds later (#3650, #4573).
    /// </summary>
    internal bool HasPendingChanges => coalescer.HasPending;

    /// <summary>The folders being watched, for tests (#6906).</summary>
    internal IReadOnlyCollection<string> WatchedDirectories
    {
        get { lock (watchersLock) return watchers.Keys.ToArray(); }
    }

    // How often in a row each open carried file couldn't be read. On the UI thread only.
    private const int MostUnreadLooks = 25;
    private readonly Dictionary<string, int> unreadLooks = new(HostFilePath.Comparer);

    private readonly DirtyDetector dirtyDetector;
    private readonly FileReloader reloader;
    private readonly ConflictGate conflictGate;
    private readonly Func<WatchedFileTarget, bool> isToBeReloaded;
    private readonly Func<bool> editUnderWay;

    // Whether changes wait for an edit that can be half done. Only the UI thread can tell when that's over.
    private volatile bool waitsForEdit;

    // The hash of what a file held when the question about it opened, where that was closed with neither choice made, by path.
    // The same bytes don't bring the question back. The baseline stays as it was, so the file's next save asks (#8635).
    private readonly ConcurrentDictionary<string, string> undecided = new(StringComparer.OrdinalIgnoreCase);

    private readonly object watchersLock = new();
    private readonly Dictionary<string, (FileSystemWatcher Watcher, int RefCount)> watchers =
        new(HostFilePath.Comparer);
    private readonly Dictionary<ProjectDefinition, HashSet<string>> projectDirectories = new();

    // Each loaded project's member files, and the companions an add-in's format names for them, by path as a watcher reports it,
    // with the member's own file. Replaced whole on the UI thread, and read by the watchers' threads.
    private volatile Dictionary<string, string> members = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Timers.Timer timer;
    private volatile bool disposed;

    public FileWatcherService(
        IProjectManager projectManager,
        IDocumentDockService dock,
        IProjectRunnerService projectRunner,
        ISettingsService settings,
        IFileBaselineStore baselineStore,
        IProjectService projectService,
        IEventBus eventBus,
        IWindowManager windowManager,
        IStatusBarService statusBar,
        ILocalizationService localization,
        IClock clock,
        IHeaderRefresher headerRefresher)
    {
        this.projectManager = projectManager;
        this.dock = dock;
        this.projectRunner = projectRunner;
        this.settings = settings;
        this.baselineStore = baselineStore;
        this.projectService = projectService;

        coalescer = new ChangeCoalescer(clock);
        dirtyDetector = new DirtyDetector(baselineStore, projectService);
        editUnderWay = () => windowManager.IsNativeDialogOpen || EditUnderWay(OpenWindows())
            || dock.OpenDocuments.OfType<FormEditViewModel>().Any(designer => designer.IsDragging);
        reloader = new FileReloader(projectService, eventBus, statusBar, localization, headerRefresher);
        isToBeReloaded = target => (target.Form ?? (object?)target.Module) is { } member && projectService.IsToBeReloaded(member);
        conflictGate = new ConflictGate(windowManager, ReloadConflictsAsync, KeepConflictsAsync)
        {
            IsAnswered = target => isToBeReloaded(target) || HoldsWhatIsKnown(target),
            Asking = RememberWhatIsAsked,
            LeftUndecided = LeaveUndecided,
            HasMoreToSay = () => namesWaiting.Count > 0,
            SayIt = SettleNames,
        };

        projectManager.ProjectLoaded += OnProjectLoaded;
        projectManager.ProjectUnloaded += OnProjectUnloaded;
        settings.PropertyChanged += OnSettingsChanged;
        savedSubscription = eventBus.Subscribe<DocumentSavedEvent>(e =>
        {
            if ((e.Module?.Owner ?? e.Form?.Owner) is { } project)
                AttachProject(project);
        });
        // A carried file is followed from when it's opened: with no editor on it, HexIDE holds nothing of it to go stale.
        openedSubscription = eventBus.Subscribe<FileOpenedEvent>(_ =>
        {
            if (dock.OpenDocuments.LastOrDefault() is not RelatedDocumentEditorViewModel { RelatedDocument: { } carried })
                return;
            carried.PropertyChanged -= OnPathChanged;   // it may have been open before
            carried.PropertyChanged += OnPathChanged;
            AttachProject(carried.Owner);
        });
        // And until its last editor closes, when its folder may have nothing else to watch for.
        closedSubscription = eventBus.Subscribe<FileClosedEvent>(_ =>
        {
            if (carriedPaths.Count > CarriedPathsNow().Count)
                foreach (var project in projectManager.LoadedProjects.ToArray())
                    AttachProject(project);
        });

        timer = new System.Timers.Timer(PollIntervalMs) { AutoReset = false };
        timer.Elapsed += OnTimerElapsed;

        foreach (var project in projectManager.LoadedProjects)
            OnProjectLoaded(project);

        timer.Start();
    }

    /// <summary>The IDE's windows. A test has no desktop lifetime to ask.</summary>
    internal Func<IReadOnlyList<Window>> OpenWindows { get; init; } =
        () => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows ?? [];

    /// <summary>
    /// Whether an edit can be half done, where neither the model nor the undo list has it yet: one in a dialog, such as the
    /// Menu Editor, which applies it on OK, or a property's text that was typed and not entered (#8548). A reload then would
    /// drop it without a question, so a change waits until it's done (#8579).
    /// </summary>
    internal static bool EditUnderWay(IReadOnlyList<Window> windows) => OpenDialogs.Among(windows).Count > 0
        || windows.Any(window => window.FocusManager?.GetFocusedElement() is TextBox typing && PropertyBox.MayHoldTyped(typing));

    // ── Watcher attach / detach ─────────────────────────────────

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ISettingsService.ReloadFilesChangedOutsideIde))
            return;
        if (settings.ReloadFilesChangedOutsideIde)
            AttachAll();
        else
            DetachAll();
    }

    private void OnProjectLoaded(ProjectDefinition project)
    {
        if (projectDirectories.ContainsKey(project))
            return;
        projectDirectories.Add(project, new HashSet<string>(HostFilePath.Comparer));
        project.PropertyChanged += OnPathChanged;
        project.FormAdded += OnFormAdded;
        project.FormDeleted += OnFormDeleted;
        project.ModuleAdded += OnModuleAdded;
        project.ModuleDeleted += OnModuleDeleted;
        foreach (var form in project.Forms)
            form.PropertyChanged += OnPathChanged;
        foreach (var module in project.Modules)
            module.PropertyChanged += OnPathChanged;
        AttachProject(project);
    }

    private void OnProjectUnloaded(ProjectDefinition project)
    {
        project.PropertyChanged -= OnPathChanged;
        project.FormAdded -= OnFormAdded;
        project.FormDeleted -= OnFormDeleted;
        project.ModuleAdded -= OnModuleAdded;
        project.ModuleDeleted -= OnModuleDeleted;
        foreach (var form in project.Forms)
            form.PropertyChanged -= OnPathChanged;
        foreach (var module in project.Modules)
            module.PropertyChanged -= OnPathChanged;
        undecided.Clear();
        lock (watchersLock)
        {
            if (!projectDirectories.Remove(project, out var directories))
                return;
            foreach (var dir in directories)
                ReleaseDirectory(dir);
        }
        FindMembers();
    }

    private void OnPathChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ProjectDefinition.AbsolutePath))
            return;
        var project = sender switch
        {
            ProjectDefinition p => p,
            FormDefinition f => f.Owner,
            ModuleDefinition m => m.Owner,
            RelatedDocumentDefinition d => d.Owner,
            _ => null,
        };
        if (project is not null)
            AttachProject(project);
    }

    private void OnFormAdded(ProjectDefinition project, FormDefinition form)
    {
        form.PropertyChanged += OnPathChanged;
        AttachProject(project);
    }

    private void OnFormDeleted(ProjectDefinition project, FormDefinition form)
    {
        form.PropertyChanged -= OnPathChanged;
        AttachProject(project);
    }

    private void OnModuleAdded(ProjectDefinition project, ModuleDefinition module)
    {
        module.PropertyChanged += OnPathChanged;
        AttachProject(project);
    }

    private void OnModuleDeleted(ProjectDefinition project, ModuleDefinition module)
    {
        module.PropertyChanged -= OnPathChanged;
        AttachProject(project);
    }

    private void AttachAll()
    {
        foreach (var project in projectManager.LoadedProjects)
            AttachProject(project);
    }

    private void AttachProject(ProjectDefinition project)
    {
        if (!settings.ReloadFilesChangedOutsideIde)
            return;
        FindMembers();
        // Each folder is judged by the walk before anything asks about it (#6906). A member's folder that became a link to a
        // share after the project loaded passed the load-time refusal, and asking whether it exists, or watching it,
        // contacted that host on the next save. A project opened from a share still watches folders on that share.
        var share = ShareOf(project);
        var projectFolder = DirectoryOf(project.AbsolutePath, share);
        carriedPaths = CarriedPathsNow();
        carriedOnlyFolders = carriedPaths.Select(Path.GetDirectoryName).OfType<string>()
            .Except(projectManager.LoadedProjects.SelectMany(SourceFoldersOf), HostFilePath.Comparer).ToHashSet(HostFilePath.Comparer);
        var desired = SourceFoldersOf(project)
            .Concat(CarriedEditors().Where(editor => editor.RelatedDocument!.Owner == project)
                .Select(editor => DirectoryOf(editor.RelatedDocument!.AbsolutePath, share)).OfType<string>())
            .Where(dir => ProjectPathReach.MayRead(dir, projectFolder) && Directory.Exists(dir))
            .ToHashSet(HostFilePath.Comparer);
        lock (watchersLock)
        {
            if (!projectDirectories.TryGetValue(project, out var attached))
                return;
            foreach (var dir in attached.Except(desired).ToArray())
            {
                ReleaseDirectory(dir);
                attached.Remove(dir);
            }
            foreach (var dir in desired.Except(attached))
            {
                if (watchers.TryGetValue(dir, out var entry))
                    watchers[dir] = (entry.Watcher, entry.RefCount + 1);
                else
                {
                    try
                    {
                        watchers[dir] = (CreateWatcher(dir), 1);
                        Log.Information("FileWatcher: watching {Dir}", dir);
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "FileWatcher: failed to watch {Dir}", dir);
                        continue;
                    }
                }
                attached.Add(dir);
            }
        }
    }

    private static IEnumerable<string> SourceFoldersOf(ProjectDefinition project)
    {
        var share = ShareOf(project);
        return project.Forms.Select(f => f.AbsolutePath)
            .Concat(project.Modules.Select(m => m.AbsolutePath))
            .Append(project.AbsolutePath)
            .Select(path => DirectoryOf(path, share)).OfType<string>();
    }

    private void FindMembers()
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var project in projectDirectories.Keys)
        {
            var share = ShareOf(project);
            foreach (var form in project.Forms)
                Add(form.AbsolutePath, hasDesigner: true);
            foreach (var module in project.Modules)
                Add(module.AbsolutePath, module.FormPart is not null);

            void Add(string? path, bool hasDesigner)
            {
                if (path is null || AsReported(path) is not { } file)
                    return;
                found[file] = file;
                // Beside the form, and none of the project's own files: the format's wrapper has judged it (ContributedFormFormat).
                if (hasDesigner && project.FormFormat?.CompanionPath(path) is { } named && AsReported(named) is { } companion)
                    found.TryAdd(companion, file);
            }

            string? AsReported(string path) => DirectoryOf(path, share) is { } directory ? Path.Join(directory, Path.GetFileName(path)) : null;
        }
        members = found;
    }

    private void ReleaseDirectory(string dir)
    {
        var entry = watchers[dir];
        if (entry.RefCount > 1)
            watchers[dir] = (entry.Watcher, entry.RefCount - 1);
        else
        {
            DisposeWatcher(entry.Watcher);
            watchers.Remove(dir);
        }
    }

    private void DetachAll()
    {
        undecided.Clear();   // what happens to a file from now on goes unseen
        lock (watchersLock)
        {
            foreach (var (watcher, _) in watchers.Values)
                DisposeWatcher(watcher);
            watchers.Clear();
            foreach (var directories in projectDirectories.Values)
                directories.Clear();
        }
    }

    private FileSystemWatcher CreateWatcher(string dir)
    {
        var watcher = new FileSystemWatcher(dir)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
        };
        watcher.Changed += OnFsChanged;
        watcher.Created += OnFsChanged;
        watcher.Renamed += OnFsRenamed;
        watcher.Deleted += OnFsDeleted;
        watcher.Error += OnFsError;
        watcher.EnableRaisingEvents = true;
        return watcher;
    }

    private static void DisposeWatcher(FileSystemWatcher watcher)
    {
        try
        {
            watcher.EnableRaisingEvents = false;
            watcher.Dispose();
        }
        catch { /* best-effort */ }
    }

    // Full, with short names expanded as GetFullPath expanded them, but only where the walk keeps the path on this computer
    // or the project's share: GetFullPath expands a short name through any link on the way, and reached a host before the
    // walk could judge the folder (#6906).
    private static string? DirectoryOf(string? path, string? share)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        try { return Path.GetDirectoryName(LocalPath.ExpandedIfLocal(LocalPath.FullPath(path), share)); }
        catch { return null; }
    }

    private static string? ShareOf(ProjectDefinition project) =>
        project.AbsolutePath is { } own ? LocalPath.ShareOf(Path.GetDirectoryName(LocalPath.FullPath(own))) : null;

    private IEnumerable<RelatedDocumentEditorViewModel> CarriedEditors() =>
        dock.OpenDocuments.OfType<RelatedDocumentEditorViewModel>().Where(editor => editor.RelatedDocument is not null);

    private HashSet<string> CarriedPathsNow() =>
        CarriedEditors().Select(editor => FileOf(editor.RelatedDocument!)).OfType<string>().ToHashSet(HostFilePath.Comparer);

    // As the watcher of its folder names it.
    private static string? FileOf(RelatedDocumentDefinition carried)
    {
        if (string.IsNullOrEmpty(carried.AbsolutePath))
            return null;
        try { return LocalPath.ExpandedIfLocal(LocalPath.FullPath(carried.AbsolutePath), ShareOf(carried.Owner)); }
        catch { return null; }
    }

    // ── FileSystemWatcher callbacks (background threads) ─────────

    private void OnFsChanged(object? sender, FileSystemEventArgs e)
    {
        if (IsLive(sender) && IsWatchedFile(e.FullPath))
            coalescer.Notify(e.FullPath);
    }

    private void OnFsRenamed(object? sender, RenamedEventArgs e)
    {
        if (!IsLive(sender))
            return;
        // The old name is judged once things settle, as in OnFsDeleted. Many editors save by renaming the old file away and
        // putting the new one in its place, and with the baseline dropped at once nothing knew that it had changed (#8538).
        if (IsWatchedFile(e.OldFullPath))
            coalescer.Notify(e.OldFullPath);
        if (IsWatchedFile(e.FullPath))
            coalescer.Notify(e.FullPath);
    }

    private void OnFsDeleted(object? sender, FileSystemEventArgs e)
    {
        // An atomic write (File.Move with replace) can surface as a transient Deleted of the target immediately
        // followed by its re-creation, so it's judged once the burst settles, as any other change is.
        if (IsLive(sender) && IsWatchedFile(e.FullPath))
            coalescer.Notify(e.FullPath);
    }

    /// <summary>
    /// Whether <paramref name="sender"/> is a watcher this service still holds. A released watcher can still raise
    /// an event already in flight: on macOS the FSEvents stream stops asynchronously, so a write just after a
    /// project unloads or moves arrived from the watcher it had let go of (#476, seen on macOS CI).
    /// </summary>
    private bool IsLive(object? sender)
    {
        lock (watchersLock)
            return watchers.Values.Any(entry => ReferenceEquals(entry.Watcher, sender));
    }

    private void OnFsError(object? sender, ErrorEventArgs e) =>
        Log.Warning(e.GetException(), "FileWatcher: watcher error");

    private bool IsWatchedFile(string path) => IsSourceFile(path) || carriedPaths.Contains(path);

    private bool IsSourceFile(string path)
    {
        var ext = Path.GetExtension(path);
        return SourceExtensions.Contains(ext) || CompanionExtensions.Contains(ext) || members.ContainsKey(path);
    }

    // ── Polling / batch processing ──────────────────────────────

    private void OnTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        try
        {
            if (disposed || !settings.ReloadFilesChangedOutsideIde)
                return;
            // Don't reload code/forms underneath a running interpreter — leave the batch pending; it
            // drains once the run ends.
            if (projectRunner.IsRunning)
                return;
            if (waitsForEdit)
            {
                Dispatcher.UIThread.Post(() => waitsForEdit = editUnderWay());
                return;
            }
            if (coalescer.TryDrain(out var batch))
                ProcessBatch(batch);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "FileWatcher: error draining change batch");
        }
        finally
        {
            if (!disposed)
            {
                try { timer.Start(); }
                catch (ObjectDisposedException) { /* racing dispose */ }
            }
        }
    }

    internal void ProcessBatch(IReadOnlyCollection<string> batch)
    {
        var changed = new List<string>();
        var changedOwners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changedCarried = new HashSet<string>(HostFilePath.Comparer);
        foreach (var path in batch)
        {
            // Its editor reads it, and knows the bytes it last read or wrote. One that's locked or gone is its to judge too.
            if (carriedPaths.Contains(path))
                changedCarried.Add(path);
            if (!IsSourceFile(path) || Path.GetDirectoryName(path) is { } folder && carriedOnlyFolders.Contains(folder))
                continue;   // nothing else in such a folder is HexIDE's to read
            // One that's gone isn't forgotten: it can come back, as when git switches branches, and only what it held says
            // whether it has changed since (#8595).
            if (!TryReadAllBytes(path, out var bytes))
            {
                // Only a path the watcher may read is asked whether it's still there. A watcher keeps the folder it
                // opened, so after that folder is swapped for a link to another computer its events name paths through
                // the link, and File.Exists on one had Windows connect to the host (#7147).
                if (undecided.ContainsKey(path) && !ExistsHere(path))
                    undecided.TryRemove(path, out _);
                continue;
            }
            if (undecided.TryGetValue(path, out var left) && left != FileHasher.Hash(bytes))
                undecided.TryRemove(path, out _);
            if (baselineStore.Matches(path, bytes))
                continue; // the IDE's own write, or an mtime-only touch
            changed.Add(path);
            changedOwners.Add(ToOwnerSourcePath(path));
        }

        if (changedOwners.Count == 0 && changedCarried.Count == 0 && unfinished is null)
            return;

        Dispatcher.UIThread.Post(async () =>
        {
            try { await ProcessChangedOwnersAsync(changedOwners, changed, changedCarried); }
            catch (Exception ex) { Log.Warning(ex, "FileWatcher: UI batch processing failed"); }
        });
    }

    // What a batch had found when an edit began that can be half done. Its files are judged again then, but one that a copy has been
    // read from by now is no change any more, and would never bring up the other copies' question (#8741). A module's new name
    // waits as well, since a file still to be read can set it free (#8587).
    private sealed record Unfinished(List<WatchedFileTarget> Conflicts, List<ModuleDefinition> ReadAgain);
    private volatile Unfinished? unfinished;

    private async Task ProcessChangedOwnersAsync(HashSet<string> owners, List<string> changed, HashSet<string> carried)
    {
        var found = unfinished ?? new Unfinished([], []);
        unfinished = null;
        foreach (var owner in owners)
        {
            if (disposed)
                return;
            try
            {
                if (await TakeChange(owner, found))
                    continue;
                // The whole batch is judged again then. What was reloaded by now holds what HexIDE knows, and is dropped.
                unfinished = found;
                LookAfterTheEdit(changed.Concat(carried));
                return;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "FileWatcher: failed to reload {Path}", owner);
            }
        }

        try { await TakeNamesSetFree(found.ReadAgain); }
        finally
        {
            // Each editor goes on by itself until it and its file agree. Those that have to ask have done so by the time Enqueue shows.
            if (carried.Count > 0 && editUnderWay())
                LookAfterTheEdit(carried);   // its question would come up in the middle of that
            else
                foreach (var path in carried)
                    foreach (var editor in CarriedEditorsOf(path).ToArray())
                        _ = FollowAsync(path, editor);
            conflictGate.Enqueue(found.Conflicts);
        }
    }

    private void LookAfterTheEdit(IEnumerable<string> paths)
    {
        foreach (var path in paths)
            coalescer.Notify(path);
        waitsForEdit = true;
    }

    // Modules that were read again and couldn't take the names in their files. The answer to a question can still set one free, so
    // the gate has it said after the last of them (#8587).
    private readonly HashSet<ModuleDefinition> namesWaiting = [];

    private async Task TakeNamesSetFree(IEnumerable<ModuleDefinition> readAgain)
    {
        namesWaiting.UnionWith(readAgain);
        namesWaiting.IntersectWith(await projectService.TakeNamesSetFree(namesWaiting.ToArray()));
    }

    private Task SettleNames()
    {
        var waiting = namesWaiting.ToArray();
        namesWaiting.Clear();
        return projectService.SettleNames(waiting);
    }

    /// <summary>
    /// Reads a changed file again into every project's copy that has nothing unsaved, and adds the others to what's
    /// <paramref name="found"/>. False, with nothing read, where it has to wait for an edit that can be half done.
    /// </summary>
    private async Task<bool> TakeChange(string sourcePath, Unfinished found)
    {
        // One whose reload was chosen as a save asked is left alone. If that comes to nothing, the next save asks (#8538).
        var targets = LocateTargets(sourcePath).Where(target => !isToBeReloaded(target)).ToList();
        if (targets.Count > 0 && editUnderWay())
            return false;
        // Seen before any copy is read again, which makes the file's new version the known one.
        var toAsk = targets.Where(WasKeptBack).ToHashSet();
        foreach (var target in targets)
        {
            try
            {
                // An edit that began while the copy before was read could be lost in this one.
                switch (toAsk.Contains(target) || target != targets[0] && editUnderWay() ? ReloadDecision.Conflict : dirtyDetector.Classify(target))
                {
                    case ReloadDecision.CleanReload:
                        await reloader.ReloadAsync(target);
                        if (target.Module is { } module) found.ReadAgain.Add(module);
                        break;
                    case ReloadDecision.Conflict:
                        if (!HoldsWhatIsKnown(target))
                            found.Conflicts.Add(target);
                        break;
                    default:
                        Log.Debug("FileWatcher: skipping {Path} (Indeterminate)", sourcePath);
                        break;
                }
            }
            // One copy that can't be read again leaves the other projects' to be.
            catch (Exception ex) { Log.Warning(ex, "FileWatcher: failed to reload {Path}", sourcePath); }
        }
        return true;
    }

    private IEnumerable<RelatedDocumentEditorViewModel> CarriedEditorsOf(string path) =>
        CarriedEditors().Where(editor => HostFilePath.Comparer.Equals(FileOf(editor.RelatedDocument!), path));

    // An open carried file changed. Its editor takes that, or asks (#8288).
    private async Task FollowAsync(string path, RelatedDocumentEditorViewModel editor)
    {
        if (disposed || editor.IsAgreeingWithDisk)
            return;
        try
        {
            if (await editor.AgreeWithDiskAsync(conflictGate.AskAsync) == RelatedDocumentEditorViewModel.DiskAgreement.Taken)
                reloader.Announce(path, editor.RelatedDocument!.Name);
            unreadLooks.Remove(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LookLater(path, ex);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "FileWatcher: failed to reload {Path}", path);
        }
    }

    // A program that writes a file can keep it locked past its last change, and nothing is reported when it lets go. So it's looked at
    // again for a while. A save looks for itself, so a change that stays unread is still asked about before it's written over.
    private void LookLater(string path, Exception why)
    {
        var looks = unreadLooks.GetValueOrDefault(path) + 1;
        if (looks > MostUnreadLooks)
        {
            unreadLooks.Remove(path);
            Log.Warning(why, "FileWatcher: gave up reading {Path}", path);
            return;
        }
        unreadLooks[path] = looks;
        coalescer.Notify(path);
    }

    // ── Conflict resolution (invoked by the ConflictGate after the user chooses) ─────────

    private async Task ReloadConflictsAsync(IReadOnlyList<WatchedFileTarget> targets)
    {
        foreach (var t in targets)
        {
            try
            {
                await reloader.ReloadAsync(t); // discard edits, re-read disk, refresh views, update baseline
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "FileWatcher: reload-all failed for {Path}", t.SourcePath);
            }
        }
        await TakeNamesSetFree(targets.Select(target => target.Module).OfType<ModuleDefinition>());
    }

    // What the files held when the conflict dialog opened. The answer is about that, and not about what one of them holds by
    // the time it's given: a change in between is asked about next, by the watcher or by a save.
    private readonly List<(string Path, byte[] Bytes, string? Known)> asked = [];
    private readonly List<(WatchedFileTarget Copy, FileVersion? ReadFrom)> askedAbout = [];

    internal void RememberWhatIsAsked(IReadOnlyList<WatchedFileTarget> targets)
    {
        asked.Clear();
        askedAbout.Clear();
        askedAbout.AddRange(targets.Where(target => target.SharingProject is not null).Select(target => (target, VersionOf(target))));
        foreach (var path in targets.SelectMany(FilesOf).Distinct(StringComparer.Ordinal))
            if (TryReadAllBytes(path, out var bytes))
                asked.Add((path, bytes, baselineStore.TryGet(path)?.Hash));
    }

    // The companion is judged as the read is: its folder can have become a link since the project was opened (#7147).
    private IEnumerable<string> FilesOf(WatchedFileTarget target) =>
        CompanionOf(target.SourcePath) is { } companion && ExistsHere(companion) ? [target.SourcePath, companion] : [target.SourcePath];

    internal Task KeepConflictsAsync(IReadOnlyList<WatchedFileTarget> targets)
    {
        // Keep the in-memory edits, and take the version that was asked about as the baseline, so it isn't asked about again.
        // Where another project's copy has been read from a newer version meanwhile, that one stays the known one (#8741).
        foreach (var (path, bytes, before) in asked)
            if (baselineStore.TryGet(path)?.Hash == before)
                baselineStore.Record(path, bytes);
        CopiesAreAnswered();
        return Task.CompletedTask;
    }

    // Neither choice was made, so the baseline stays, and only the question about this version doesn't come back by itself.
    private void LeaveUndecided()
    {
        foreach (var (path, bytes, _) in asked)
            undecided[path] = FileHasher.Hash(bytes);
        CopiesAreAnswered();
    }

    // For a shared file, what's known goes by the path, and can come from another project's copy. So there each copy has the
    // version its question was about, whether the answer was Keep or neither. The copy still counts as read from the version
    // before, so a save asks before it writes over this one. Once it has been read again or saved, the answer is spent (#8741).
    private void CopiesAreAnswered()
    {
        foreach (var (copy, readFrom) in askedAbout)
            answers.AddOrUpdate(MemberOf(copy), new Answer(readFrom,
                new FileVersion(HashAsked(copy.SourcePath), HashAsked(CompanionOf(copy.SourcePath)))));
        asked.Clear();
        askedAbout.Clear();

        string? HashAsked(string? path) =>
            asked.Where(file => file.Path == path).Select(file => FileHasher.Hash(file.Bytes)).FirstOrDefault();
    }

    private sealed record FileVersion(string? File, string? Companion);
    private sealed record Answer(FileVersion? ReadFrom, FileVersion About);
    private readonly ConditionalWeakTable<object, Answer> answers = new();

    // One that waited for its question can hold what the question before it was about, or what a save has written since.
    private bool HoldsWhatIsKnown(WatchedFileTarget target)
    {
        if (target.SharingProject is null)
            return FilesOf(target).All(path => TryReadAllBytes(path, out var bytes)
                && (baselineStore.Matches(path, bytes) || (undecided.TryGetValue(path, out var left) && left == FileHasher.Hash(bytes))));
        var now = new FileVersion(HashNow(target.SourcePath), HashNow(CompanionOf(target.SourcePath)));
        var readFrom = VersionOf(target);
        return now.File is not null
            && (readFrom == now || answers.TryGetValue(MemberOf(target), out var answer) && answer == new Answer(readFrom, now));

        static string? HashNow(string? path) =>
            path is not null && TryReadAllBytes(path, out var bytes) ? FileHasher.Hash(bytes) : null;
    }

    private static object MemberOf(WatchedFileTarget target) => (object?)target.Form ?? target.Module!;

    private FileVersion? VersionOf(WatchedFileTarget target) =>
        projectService.VersionReadFrom(MemberOf(target)) is var (file, companion) ? new FileVersion(file, companion) : null;

    /// <summary>
    /// Whether a copy was left behind when another project's was saved, by No to updating it. Its text is in no file any more, so
    /// it's asked about, though it counts as saved.
    /// </summary>
    private bool WasKeptBack(WatchedFileTarget target) => target.SharingProject is not null && VersionOf(target) is { } version
        && version != new FileVersion(baselineStore.TryGet(target.SourcePath)?.Hash,
            CompanionOf(target.SourcePath) is { } companion ? baselineStore.TryGet(companion)?.Hash : null);

    private string? CompanionOf(string sourcePath)
    {
        foreach (var (file, member) in members)
            // A file that two projects spell differently is no companion of itself.
            if (!string.Equals(file, member, StringComparison.OrdinalIgnoreCase) && string.Equals(member, sourcePath, StringComparison.OrdinalIgnoreCase))
                return file;
        return Path.GetExtension(sourcePath).ToLowerInvariant() switch
        {
            ".frm" => Path.ChangeExtension(sourcePath, ".frx"),
            ".ctl" => Path.ChangeExtension(sourcePath, ".ctx"),
            ".pag" => Path.ChangeExtension(sourcePath, ".pgx"),
            _ => null,
        };
    }

    // Every loaded copy of the file: each project that lists it has its own (#2756, #8741).
    private List<WatchedFileTarget> LocateTargets(string sourcePath)
    {
        var copies = new List<(ProjectDefinition Project, FormDefinition? Form, ModuleDefinition? Module)>();
        foreach (var project in projectManager.LoadedProjects)
        {
            var share = project.AbsolutePath is { } own ? LocalPath.ShareOf(Path.GetDirectoryName(LocalPath.FullPath(own))) : null;
            copies.AddRange(project.Forms.Where(form => PathsEqual(form.AbsolutePath, sourcePath, share))
                .Select(form => (project, (FormDefinition?)form, (ModuleDefinition?)null)));
            copies.AddRange(project.Modules.Where(module => PathsEqual(module.AbsolutePath, sourcePath, share))
                .Select(module => (project, (FormDefinition?)null, (ModuleDefinition?)module)));
        }
        return [.. copies.Select(copy => WatchedFileTarget.For(sourcePath, copy.Form, copy.Module, dock.OpenDocuments) with
        {
            SharingProject = copies.Count > 1 ? copy.Project.Name : null,
        })];
    }

    private string ToOwnerSourcePath(string path) =>
        members.TryGetValue(path, out var member) ? member : Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".frx" => Path.ChangeExtension(path, ".frm"),
            ".ctx" => Path.ChangeExtension(path, ".ctl"),
            ".pgx" => Path.ChangeExtension(path, ".pag"),
            _ => path,
        };

    // Each made full by text, and expanded only where the walk keeps it on this computer or the project's share
    // (LocalPath.Comparable). GetFullPath expanded every member's short names through any link on the way, so an outside
    // change to one file of a project contacted the host that another member's folder had become a link to (#6906).
    private static bool PathsEqual(string? a, string? b, string? share)
    {
        if (a is null || b is null)
            return false;
        try { return string.Equals(LocalPath.Comparable(a, share), LocalPath.Comparable(b, share), StringComparison.OrdinalIgnoreCase); }
        catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }

    /// <summary>How the watcher reads a changed file; for tests, which record what is read (#5946).</summary>
    internal static Func<string, byte[]> ReadBytes { get; set; } = RegularFile.ReadAllBytes;

    private static bool MayReadHere(string path)
    {
        var full = HexIDE.IO.LocalPath.FullPath(path);
        return HexIDE.IO.ProjectPathReach.MayRead(full, Path.GetDirectoryName(full));
    }

    private static bool ExistsHere(string path) =>
        HexIDE.IO.ProjectPathReach.Exists(path, Path.GetDirectoryName(HexIDE.IO.LocalPath.FullPath(path)));

    internal static bool TryReadAllBytes(string path, out byte[] bytes)
    {
        // A changed file in a project's folder can be a link, a companion's included, and reading one to a share has
        // Windows connect to the host (#5946). One that leads elsewhere is left unread, as a file that couldn't be read.
        // The watcher reports only paths inside folders it watches, so a path's own folder names the share being watched,
        // and a file on that share, which watching has already reached, is read as before.
        if (!MayReadHere(path))
        {
            bytes = [];
            return false;
        }
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                bytes = ReadBytes(path);
                return true;
            }
            catch (FileNotFoundException) { break; }
            catch (DirectoryNotFoundException) { break; }
            catch (IOException) { Thread.Sleep(50); }            // file mid-write / briefly locked
            catch (UnauthorizedAccessException) { Thread.Sleep(50); }
        }
        bytes = Array.Empty<byte>();
        return false;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        projectManager.ProjectLoaded -= OnProjectLoaded;
        projectManager.ProjectUnloaded -= OnProjectUnloaded;
        settings.PropertyChanged -= OnSettingsChanged;
        savedSubscription.Dispose();
        openedSubscription.Dispose();
        closedSubscription.Dispose();
        try { timer.Stop(); timer.Dispose(); } catch { /* best-effort */ }
        foreach (var project in projectDirectories.Keys.ToArray())
            OnProjectUnloaded(project);
        DetachAll();
    }
}
