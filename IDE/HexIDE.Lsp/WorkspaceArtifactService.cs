using HexIDE.Conversations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace HexIDE.Lsp;

/// <summary>Owns all writes; providers only produce content. A changed file relinquishes ownership.</summary>
public sealed class WorkspaceArtifactService : IWorkspaceArtifactService, IDisposable
{
    public event Action<string, int>? FileChanged;
    public event Action? ConfigurationProblemsChanged;

    private readonly IWorkspaceArtifactWorkspace _workspace;
    // For the test that the composition makes artefacts only for projects a server may be told about (#7484).
    internal IWorkspaceArtifactWorkspace Workspace => _workspace;
    private readonly IWorkspaceArtifactProviderRegistry _providers;
    private readonly IWorkspaceArtifactConsent _consent;
    private readonly ILogger<WorkspaceArtifactService> _log;
    private readonly Dictionary<string, string> _hashes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LanguageServerRegistration> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _lastNote = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _pending;
    private readonly TimeProvider _timeProvider;
    internal Task PendingRegeneration { get; private set; } = Task.CompletedTask;
    private bool _disposed;
    private readonly Dictionary<string, Func<WorkspaceArtifactContext, CancellationToken, Task>> _imports = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<CancellationToken, Task>> _folderUpdates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string[]> _projectMembership = new(StringComparer.Ordinal);
    private readonly string? _stateFile;
    private readonly ConversationLog? _capture;
    private readonly IWorkspaceLibraryNames? _libraryNames;
    internal Action<Stream, byte[]> WriteContent { get; set; } = (stream, bytes) => stream.Write(bytes);

    /// <summary>Larger than any artefact a provider has reason to write, so a file over it is never HexIDE's.</summary>
    internal const long MaxArtifactLength = 8 * 1024 * 1024;

    public WorkspaceArtifactService(IWorkspaceArtifactWorkspace workspace,
        IWorkspaceArtifactProviderRegistry providers, IWorkspaceArtifactConsent consent,
        ILogger<WorkspaceArtifactService> log, string? stateFile = null, ConversationLog? capture = null,
        IWorkspaceLibraryNames? libraryNames = null, TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _workspace = workspace;
        _providers = providers;
        _consent = consent;
        _log = log;
        _stateFile = stateFile;
        _capture = capture;
        _libraryNames = libraryNames;
        try
        {
            if (stateFile is not null && File.Exists(stateFile))
                foreach (var pair in JsonSerializer.Deserialize(File.ReadAllBytes(stateFile),
                    ArtifactOwnershipJsonContext.Default.DictionaryStringString) ?? [])
                    _hashes[pair.Key] = pair.Value;
        }
        catch (Exception ex) { _log.LogWarning(ex, "Could not read workspace artefact ownership."); }
        _workspace.ProjectChanged += OnProjectChanged;
    }

    public async Task TrackFoldersAsync(LanguageServerRegistration server, Func<CancellationToken, Task> update,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed) return;
            _active[server.Id] = server;
            _folderUpdates[server.Id] = update;
            _projectMembership[server.Id] = ProjectMembership(); // Also begins observing projects without artefacts or imports.
        }
        finally { _gate.Release(); }
    }

    public event Action<LanguageServerRegistration>? RestartRequested;

    public async Task ForgetAsync(LanguageServerRegistration server)
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed || !IsActive(server)) return;
            _active.Remove(server.Id);
            _imports.Remove(server.Id);
            _folderUpdates.Remove(server.Id);
            _projectMembership.Remove(server.Id);
            _lastNote.Remove(server.Id);
        }
        finally { _gate.Release(); }
    }

    // Under _gate. By instance, not by id: a regeneration that began before a server was taken out holds the old one.
    private bool IsActive(LanguageServerRegistration server) =>
        _active.TryGetValue(server.Id, out var active) && ReferenceEquals(active, server);

    public Task PrepareAsync(LanguageServerRegistration server, CancellationToken cancellationToken) =>
        PrepareAsync(server, null, cancellationToken);

    /// <param name="changed">Collects the server's id when a write or delete changed its file; null before a launch.</param>
    private async Task PrepareAsync(LanguageServerRegistration server, ISet<string>? changed,
        CancellationToken cancellationToken)
    {
        if (server.ProjectImport is not null && changed is not null) return;
        if (server.WorkspaceArtifactRefused)
            Note(server, "Workspace artefact declaration refused, so no file is generated: see the configuration "
                + "problems in Tools > Language Servers.");
        if (server.WorkspaceArtifact is not { } spec) return;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed) return;
            // A regeneration regenerates only the servers still here; a launch is what makes one active.
            if (changed is not null && !IsActive(server)) return;
            _active[server.Id] = server;
            foreach (var project in ProjectFolders().Select(group => group.First()))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (await WriteAsync(server, spec, project, seed: server.ProjectImport is not null)) changed?.Add(server.Id);
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "Workspace artefact for {Server} was not written; launching anyway.", server.Id);
                    Note(server, $"Workspace artefact {spec.RelativePath} not written; launching anyway: {ex.GetType().Name}.");
                }
            }
        }
        finally { _gate.Release(); }
    }

    public Task ImportAsync(LanguageServerRegistration server,
        Func<WorkspaceArtifactContext, CancellationToken, Task> import, CancellationToken cancellationToken) =>
        ImportAsync(server, import, regenerating: false, cancellationToken);

    private async Task ImportAsync(LanguageServerRegistration server,
        Func<WorkspaceArtifactContext, CancellationToken, Task> import, bool regenerating, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed) return;
            if (regenerating && !IsActive(server)) return;
            _active[server.Id] = server;
            _imports[server.Id] = import;
            foreach (var project in ProjectFolders().Select(group => group.First())) await import(project, cancellationToken);
        }
        finally { _gate.Release(); }
    }

    // One descriptor/import per resolved folder; load order decides which project survives a collision (#261).
    private IEnumerable<IGrouping<string, WorkspaceArtifactContext>> ProjectFolders() =>
        _workspace.Projects.GroupBy(project => RealFolder(project.WorkspaceRoot),
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    public IReadOnlyList<LanguageServerConfigProblem> GetConfigurationProblems(LanguageServerRegistration server)
    {
        if (server.WorkspaceArtifact is null && server.ProjectImport is null) return [];
        return ProjectFolders().Where(group => group.Skip(1).Any()).Select(group =>
        {
            var names = string.Join(", ", group.Select(project => project.Project.Name));
            var first = group.First().Project.Name;
            return new LanguageServerConfigProblem(server.Id,
                $"Projects {names} share folder {group.Key}; only {first} is written or imported.", false)
                .WithDetails("SharedProjectFolder", names, group.Key, first);
        }).ToArray();
    }

    /// <returns>Whether the file on disk changed: written new or different, or taken back.</returns>
    private async Task<bool> WriteAsync(LanguageServerRegistration server, WorkspaceArtifactSpec spec,
        WorkspaceArtifactContext project, bool seed = false)
    {
        var target = SafePath(project.WorkspaceRoot, spec.RelativePath);
        if (target is null)
        {
            _log.LogWarning("Refused workspace artefact path {Path} for {Server}.", spec.RelativePath, server.Id);
            Note(server, $"Refused workspace artefact path {spec.RelativePath}.");
            return false;
        }
        // A seed never touches a file that is there, HexIDE's or not: that is the ordinary case once a project has
        // been opened, so it is not a problem to note, and asking consent to write a file it will not write would
        // prompt on every session's first start. The atomic move below still guards the race.
        if (seed && (File.Exists(target) || Directory.Exists(target)))
            return false;
        if (!seed && !OwnsOrAbsent(target))
        {
            _log.LogInformation("Leaving existing workspace artefact {Path} alone for {Server}.", target, server.Id);
            Note(server, $"Leaving existing workspace artefact {spec.RelativePath} alone: not owned by HexIDE.");
            return false;
        }
        if (_providers.Find(spec.ProviderName) is not { } provider) return false;
        var content = provider.Produce(Reachable(project) with { Settings = spec.Settings });
        // Empty is nothing to describe too, so HexIDE never owns an empty file: see OwnsOrAbsent.
        if (string.IsNullOrEmpty(content))
            return !seed && File.Exists(target) && Relinquish(server, spec, project, target);
        var consentRoot = RealFolder(project.WorkspaceRoot);
        if (!await _consent.AllowAsync(server.Id, server.DisplayName, consentRoot, target, spec))
        {
            _log.LogInformation("Workspace artefact {Path} denied for {Server}; launching without it.", target, server.Id);
            Note(server, $"Workspace artefact {spec.RelativePath} denied; launching without it.");
            return false;
        }
        // Only now may the provider read past the snapshot. A library's name is read by loading the library, from a path
        // the project file names, so a project nobody has allowed an artefact for must never get that far. The content
        // above, made without it, only decided whether there is anything to describe.
        if (_libraryNames is not null)
        {
            content = provider.Produce(Reachable(project) with { Settings = spec.Settings, LibraryNames = _libraryNames });
            if (string.IsNullOrEmpty(content)) return false;
        }
        // Consent may have held a modal open: recheck both the links and the content before writing.
        if (SafePath(project.WorkspaceRoot, spec.RelativePath) != target)
        {
            Note(server, "Refused workspace artefact path: links changed during consent.");
            return false;
        }
        if (!seed && !OwnsOrAbsent(target))
        {
            Note(server, $"Leaving existing workspace artefact {spec.RelativePath} alone: changed during consent.");
            return false;
        }
        var bytes = Encoding.UTF8.GetBytes(content);
        if (bytes.Length > MaxArtifactLength)
        {
            Note(server, $"Workspace artefact {spec.RelativePath} not written: larger than any artefact {HexIDE.IDE.Distribution.DisplayName} writes.");
            return false;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // Deny other readers/writers while checking ownership; allow replacement on Windows.
        using var owned = !seed && File.Exists(target)
            ? new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.Delete) : null;
        if (owned is not null)
        {
            if (!_hashes.TryGetValue(target, out var previous) || owned.Length is 0 or > MaxArtifactLength
                || Convert.ToHexString(SHA256.HashData(owned)) != previous)
            {
                Note(server, $"Leaving existing workspace artefact {spec.RelativePath} alone: ownership changed.");
                return false;
            }
            owned.Position = 0;
            if (owned.Length == bytes.Length)
            {
                var existing = new byte[bytes.Length];
                owned.ReadExactly(existing);
                if (existing.AsSpan().SequenceEqual(bytes)) return false;
            }
        }
        var existed = File.Exists(target);
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, ".hexide-artifact-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                WriteContent(stream, bytes);
                stream.Flush(true);
            }
            // Windows refuses to rename over a file that still has an open handle, even one that shares delete, so
            // the ownership lock is let go only now: the race left is the replace call itself.
            var replacing = owned is not null;
            owned?.Dispose();
            // First-open bridge until RDCore re-reads the language after import (#3317): seed only an
            // absent file, atomically, and leave ownership to the importing server.
            try { File.Move(temporary, target, overwrite: replacing); }
            catch (IOException) when (seed && (File.Exists(target) || Directory.Exists(target)))
            {
                return false;
            }
        }
        finally { File.Delete(temporary); }
        if (seed)
        {
            _lastNote.Remove(server.Id);
            FileChanged?.Invoke(target, 1);
            return true;
        }
        _hashes[target] = Convert.ToHexString(SHA256.HashData(bytes));
        _lastNote.Remove(server.Id);
        SaveOwnership();
        FileChanged?.Invoke(target, existed ? 2 : 1);
        return true;
    }

    // A member's folder can have become a link to another computer since its project loaded, and a provider working out
    // where a member is follows the link: GetRelativePath expands a short name through it. So a provider is handed only the
    // members the walk keeps on this computer or the project's share. The check belongs here, with consent and the write,
    // so that a provider can't widen it, and an artefact doesn't point a server at such a member either (#6908).
    private static WorkspaceArtifactContext Reachable(WorkspaceArtifactContext project)
    {
        var files = project.Project.Files
            .Where(f => HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(f.HostPath), project.WorkspaceRoot))
            .ToArray();
        return files.Length == project.Project.Files.Count
            ? project
            : project with { Project = project.Project with { Files = files } };
    }

    /// <summary>
    /// A provider with nothing to describe takes back what HexIDE wrote, and only that: no prompt, the same confinement
    /// and the same ownership check under a lock as a replace, so a delete reaches no further than a write could.
    /// </summary>
    private bool Relinquish(LanguageServerRegistration server, WorkspaceArtifactSpec spec, WorkspaceArtifactContext project,
        string target)
    {
        // The provider ran since the path was checked, and a provider may read files: recheck the links before deleting.
        if (SafePath(project.WorkspaceRoot, spec.RelativePath) != target)
        {
            Note(server, $"Refused workspace artefact path {spec.RelativePath}.");
            return false;
        }
        if (!OwnsOrAbsent(target))
        {
            Note(server, $"Leaving existing workspace artefact {spec.RelativePath} alone: ownership changed.");
            return false;
        }
        using (var owned = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Delete))
        {
            if (!_hashes.TryGetValue(target, out var previous) || owned.Length is 0 or > MaxArtifactLength
                || Convert.ToHexString(SHA256.HashData(owned)) != previous)
            {
                Note(server, $"Leaving existing workspace artefact {spec.RelativePath} alone: ownership changed.");
                return false;
            }
            File.Delete(target);
            FileChanged?.Invoke(target, 3);
        }
        _hashes.Remove(target);
        SaveOwnership();
        _log.LogInformation("Removed workspace artefact {Path} for {Server}: its provider has nothing to describe.",
            target, server.Id);
        Note(server, $"Removed workspace artefact {spec.RelativePath}: its provider has nothing to describe.", fault: false);
        return true;
    }

    private void SaveOwnership()
    {
        if (_stateFile is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_stateFile)!);
            File.WriteAllBytes(_stateFile, JsonSerializer.SerializeToUtf8Bytes(_hashes,
                ArtifactOwnershipJsonContext.Default.DictionaryStringString));
        }
        catch (Exception ex) { _log.LogWarning(ex, "Could not save workspace artefact ownership."); }
    }

    /// <summary>
    /// Records a reason on the server's connection, once: the same reason again for the same server, with no write in
    /// between, is the same news. The launch and the regeneration a project's load sets off straight after it would
    /// otherwise each record it (#2073).
    /// </summary>
    private void Note(LanguageServerRegistration server, string reason, bool fault = true)
    {
        lock (_lastNote)
        {
            if (_lastNote.TryGetValue(server.Id, out var last) && last == reason) return;
            _lastNote[server.Id] = reason;
        }
        _capture?.Output.Append(server.Id, server.WorkspaceArtifact?.ProviderName ?? server.Id, reason);
        _capture?.Record(server.Id, ConversationDirection.Local, ConversationEntryKind.Note,
            null, null, 0, detail: reason, fault: fault);
    }

    /// <summary>
    /// Nothing there, or a file still holding HexIDE's last write, decided without reading anything HexIDE can't have
    /// written. A directory is not owned. Nor is an empty file, which is also how a FIFO or a device presents and which
    /// opening could block on, nor one larger than any artefact: either would otherwise stall every server's launch behind
    /// the gate. A candidate is hashed through a stream, never read whole.
    /// </summary>
    private bool OwnsOrAbsent(string target)
    {
        if (Directory.Exists(target)) return false;
        var file = new FileInfo(target);
        if (!file.Exists) return true;
        if (!_hashes.TryGetValue(target, out var hash) || file.Length is 0 or > MaxArtifactLength) return false;
        using var stream = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(stream)) == hash;
    }

    internal static string? SafePath(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.StartsWith('/') || relative.StartsWith('\\')
            || Path.IsPathRooted(relative) || relative.Contains(':')
            || relative.Split('/', '\\').Any(p => p.Trim() == "..")) return null;
        try
        {
            // Resolving opens each link's final target, and a downloaded project's folder can hold a link to another
            // computer at the artefact's path. So both paths are walked first, and one that leaves is refused with
            // nothing past the link touched (#6131).
            if (!MayReach(root, root)) return null;
            var realRoot = Resolve(Path.GetFullPath(root));
            var joined = Path.Combine(realRoot, relative.Replace('\\', Path.DirectorySeparatorChar));
            if (!MayReach(joined, root)) return null;
            var path = Path.GetFullPath(joined);
            var resolved = Resolve(path);
            var prefix = Path.TrimEndingDirectorySeparator(realRoot) + Path.DirectorySeparatorChar;
            return resolved.StartsWith(prefix, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ? resolved : null;
        }
        catch (Exception) { return null; }
    }

    // Whether resolving a path stays on this computer or the project's share. By text first: GetFullPath expands a short
    // name by reading through any link on the way (#6115).
    private static bool MayReach(string path, string root) =>
        HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(path), root);

    // A project's folder with its links resolved, or as written when it leads to another computer (#6131).
    private static string RealFolder(string root) =>
        MayReach(root, root) ? Resolve(Path.GetFullPath(root)) : HexIDE.IO.LocalPath.FullPath(root);

    /// <summary>
    /// The path with every link in it resolved, the links inside a link's target included. On Linux and macOS a link's
    /// final target is the path its last link names, which can itself run through a link: macOS's temporary folder is
    /// under <c>/var</c>, a link to <c>/private/var</c>. Left there, a root and a path inside it came back resolved to
    /// different depths, and the containment check refused a file inside the workspace (#1933's macOS run). Windows
    /// already answers with the canonical path; resolving the target again changes nothing there.
    /// </summary>
    internal static string Resolve(string path) => Resolve(path, 0);

    private static string Resolve(string path, int depth)
    {
        if (depth > 40) throw new IOException("Too many levels of links.");
        var current = Path.GetPathRoot(path)!;
        foreach (var part in path[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget is not null)
                current = Resolve(info.ResolveLinkTarget(true)?.FullName ?? throw new IOException("Unresolved link."),
                    depth + 1);
        }
        return current;
    }

    private void OnProjectChanged()
    {
        _pending?.Cancel();
        _pending = new CancellationTokenSource();
        PendingRegeneration = RegenerateAsync(_pending.Token);
    }

    private async Task RegenerateAsync(CancellationToken token)
    {
        // The debounce batches restarts with regeneration: several quick project changes give one of each. A restart is
        // asked for even when a later change cancels this pass, since a file already rewritten won't differ next time.
        (LanguageServerRegistration Server, Func<WorkspaceArtifactContext, CancellationToken, Task>? Import,
            Func<CancellationToken, Task>? Folders)[] servers = [];
        var changed = new HashSet<string>(StringComparer.Ordinal);
        var membershipChanged = new HashSet<string>(StringComparer.Ordinal);
        var refreshProblems = false;
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(300), _timeProvider, token);
            refreshProblems = true;
            await _gate.WaitAsync(token);
            try
            {
                servers = _active.Values.Select(server => (server, _imports.GetValueOrDefault(server.Id),
                    _folderUpdates.GetValueOrDefault(server.Id))).ToArray();
                var membership = ProjectMembership();
                foreach (var (server, _, _) in servers)
                {
                    if (_projectMembership.TryGetValue(server.Id, out var previous)
                        && !previous.SequenceEqual(membership) && server.RestartOnProjectChange)
                        membershipChanged.Add(server.Id);
                    _projectMembership[server.Id] = membership;
                }
            }
            finally { _gate.Release(); }
            foreach (var (server, import, folders) in servers)
            {
                if (folders is not null) await folders(token);
                if (server.ProjectImport is not null && import is not null)
                    await ImportAsync(server, import, regenerating: true, token);
                else await PrepareAsync(server, changed, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _log.LogWarning(ex, "Workspace artefact regeneration failed."); }
        finally
        {
            if (refreshProblems && !_disposed) ConfigurationProblemsChanged?.Invoke();
            foreach (var server in servers.Select(s => s.Server))
            {
                if (!_disposed && membershipChanged.Contains(server.Id))
                {
                    Note(server, "Project membership changed; restarting the server to load the group.", fault: false);
                    RestartRequested?.Invoke(server);
                }
                else if (changed.Contains(server.Id)) RequestRestart(server);
            }
        }
    }

    // A project's file identifies membership independently of deduplicated folders and source-list edits.
    // An unsaved project contributes its chosen root; repeated roots still count as separate projects.
    private string[] ProjectMembership() => _workspace.Projects
        .Select(project => project.Project.DefinitionPath ?? project.WorkspaceRoot)
        .Order(StringComparer.Ordinal).ToArray();

    /// <summary>
    /// Asks for a restart of a server that reads its artefact only when it starts and said so (#2072): it would otherwise
    /// keep analysing what the file listed when it launched. A stopgap until such a server re-reads the file itself.
    /// </summary>
    private void RequestRestart(LanguageServerRegistration server)
    {
        if (_disposed || server.WorkspaceArtifact is not { RestartOnChange: true } spec) return;
        _log.LogInformation("Restarting {Server}: its workspace artefact {Path} changed.", server.Id, spec.RelativePath);
        Note(server, $"Workspace artefact {spec.RelativePath} changed; restarting the server to read it.", fault: false);
        RestartRequested?.Invoke(server);
    }

    public void Dispose()
    {
        // The registry disposes the service it was given, and so may its owner: a second call finds nothing to do.
        if (_disposed) return;
        _disposed = true;
        _workspace.ProjectChanged -= OnProjectChanged;
        _pending?.Cancel();
        _pending?.Dispose();
    }
}

[JsonSerializable(typeof(Dictionary<string, string>))]
internal partial class ArtifactOwnershipJsonContext : JsonSerializerContext;
