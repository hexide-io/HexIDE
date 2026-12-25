using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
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

    private readonly object watchersLock = new();
    private readonly Dictionary<string, (FileSystemWatcher Watcher, int RefCount)> watchers =
        new(HostFilePath.Comparer);
    private readonly Dictionary<ProjectDefinition, HashSet<string>> projectDirectories = new();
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

        coalescer = new ChangeCoalescer(clock);
        dirtyDetector = new DirtyDetector(baselineStore, projectService, () => windowManager.IsNativeDialogOpen
            || EditUnderWay((Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows ?? []));
        reloader = new FileReloader(projectService, eventBus, statusBar, localization, headerRefresher);
        isToBeReloaded = target => (target.Form ?? (object?)target.Module) is { } member && projectService.IsToBeReloaded(member);
        conflictGate = new ConflictGate(windowManager, ReloadConflictsAsync, KeepConflictsAsync) { IsAnswered = isToBeReloaded };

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

    /// <summary>
    /// Whether an edit can be half done, where neither the model nor the undo list has it yet: one in a dialog, such as the
    /// Menu Editor, which applies it on OK, or a property's text that was typed and not entered (#8548).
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
        lock (watchersLock)
        {
            if (!projectDirectories.Remove(project, out var directories))
                return;
            foreach (var dir in directories)
                ReleaseDirectory(dir);
        }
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
        // Do NOT drop the baseline here: an atomic write (File.Move with replace) can surface as a
        // transient Deleted of the target immediately followed by its re-creation, and eagerly dropping
        // the baseline would defeat self-write suppression. Route it through the coalescer — the batch
        // processor drops the baseline only if the file is still gone once the burst settles.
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

    private static bool IsSourceFile(string path)
    {
        var ext = Path.GetExtension(path);
        return SourceExtensions.Contains(ext) || CompanionExtensions.Contains(ext);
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
        var changedOwners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changedCarried = new HashSet<string>(HostFilePath.Comparer);
        foreach (var path in batch)
        {
            // Its editor reads it, and knows the bytes it last read or wrote. One that's locked or gone is its to judge too.
            if (carriedPaths.Contains(path))
                changedCarried.Add(path);
            if (!IsSourceFile(path) || Path.GetDirectoryName(path) is { } folder && carriedOnlyFolders.Contains(folder))
                continue;   // nothing else in such a folder is HexIDE's to read
            if (!TryReadAllBytes(path, out var bytes))
            {
                // Only a path the watcher may read is asked whether it's still there. A watcher keeps the folder it
                // opened, so after that folder is swapped for a link to another computer its events name paths through
                // the link, and File.Exists on one had Windows connect to the host (#7147).
                if (!ExistsHere(path))
                    baselineStore.Remove(path);
                continue;
            }
            if (baselineStore.Matches(path, bytes))
                continue; // the IDE's own write, or an mtime-only touch
            changedOwners.Add(ToOwnerSourcePath(path));
        }

        if (changedOwners.Count == 0 && changedCarried.Count == 0)
            return;

        Dispatcher.UIThread.Post(async () =>
        {
            try { await ProcessChangedOwnersAsync(changedOwners, changedCarried); }
            catch (Exception ex) { Log.Warning(ex, "FileWatcher: UI batch processing failed"); }
        });
    }

    private async Task ProcessChangedOwnersAsync(HashSet<string> owners, HashSet<string> carried)
    {
        var conflicts = new List<WatchedFileTarget>();
        foreach (var owner in owners)
        {
            if (disposed)
                return;
            try
            {
                var target = LocateTarget(owner);
                // One whose reload was chosen as a save asked is left alone. If that comes to nothing, the next save asks (#8538).
                if (target is null || isToBeReloaded(target))
                    continue;

                switch (dirtyDetector.Classify(target))
                {
                    case ReloadDecision.CleanReload:
                        await reloader.ReloadAsync(target);
                        break;
                    case ReloadDecision.Conflict:
                        conflicts.Add(target);
                        break;
                    default:
                        Log.Debug("FileWatcher: skipping {Path} (Indeterminate)", owner);
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "FileWatcher: failed to reload {Path}", owner);
            }
        }

        // Each editor goes on by itself until it and its file agree. Those that have to ask have done so by the time Enqueue shows.
        foreach (var path in carried)
            foreach (var editor in CarriedEditorsOf(path).ToArray())
                _ = FollowAsync(path, editor);
        if (conflicts.Count > 0)
            conflictGate.Enqueue(conflicts);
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
    }

    internal Task KeepConflictsAsync(IReadOnlyList<WatchedFileTarget> targets)
    {
        // Keep the in-memory edits; adopt the new disk content as the baseline so this same change won't
        // re-prompt (a later, distinct external change will).
        foreach (var t in targets)
        {
            RecordBaselineFromDisk(t.SourcePath);
            // Judged as the read is: the folder can have become a link while the conflict dialog was open (#7147).
            if (CompanionOf(t.SourcePath) is { } companion && ExistsHere(companion))
                RecordBaselineFromDisk(companion);
        }
        return Task.CompletedTask;
    }

    private void RecordBaselineFromDisk(string path)
    {
        if (TryReadAllBytes(path, out var bytes))
            baselineStore.Record(path, bytes);
    }

    private static string? CompanionOf(string sourcePath) =>
        Path.GetExtension(sourcePath).ToLowerInvariant() switch
        {
            ".frm" => Path.ChangeExtension(sourcePath, ".frx"),
            ".ctl" => Path.ChangeExtension(sourcePath, ".ctx"),
            ".pag" => Path.ChangeExtension(sourcePath, ".pgx"),
            _ => null,
        };

    private WatchedFileTarget? LocateTarget(string sourcePath)
    {
        FormDefinition? form = null;
        ModuleDefinition? module = null;
        foreach (var project in projectManager.LoadedProjects)
        {
            var share = project.AbsolutePath is { } own ? LocalPath.ShareOf(Path.GetDirectoryName(LocalPath.FullPath(own))) : null;
            foreach (var f in project.Forms)
            {
                if (PathsEqual(f.AbsolutePath, sourcePath, share)) { form = f; break; }
            }
            if (form is not null)
                break;
            foreach (var m in project.Modules)
            {
                if (PathsEqual(m.AbsolutePath, sourcePath, share)) { module = m; break; }
            }
            if (module is not null)
                break;
        }
        if (form is null && module is null)
            return null;

        return WatchedFileTarget.For(sourcePath, form, module, dock.OpenDocuments);
    }

    private static string ToOwnerSourcePath(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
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
