using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Projects;

/// <summary>
/// What a language server not HexIDE's own may be told about, answered from the projects loaded and the code-trust answers
/// given this session (#7484, #6907). A project holding files from outside this computer, or naming a member its load refused,
/// is held until a code-trust answer clears it: its folders and documents, and any folder holding or inside them, are told
/// to no such server, nor is the path each refused member or group project names, or any folder holding it (#7632).
/// <see cref="CodeTrust.ReachEvidence"/> is the rule itself, which a provider's prepare-on-open step calls too (#6448).
/// </summary>
/// <remarks>
/// <para>
/// <b>Cached, because it is asked on every request.</b> Every notice and request about a document asks whether it may be told,
/// and reading a project's evidence reads each code file's download mark. So each project's evidence is read once, and again
/// once anything it depends on has changed: anything code trust holds, allows or was answered
/// (<see cref="CodeTrust.EvidenceVersion"/>), the workspace's projects, a refusal recorded on a loaded project, or the group.
/// The cache is checked against all of these as it is read, so a reader that hears of a change before this does still gets
/// the new answer.
/// </para>
/// <para>
/// <b>A held project's documents are held by what they are, not only by where they are.</b> A module added and not yet
/// saved has an <c>untitled:</c> name and no folder, and it is still the held project's.
/// </para>
/// <para>
/// <b><see cref="Changed"/> is raised once for each change</b>, after the cache is dropped: for each answer, for each
/// change the workspace reports, and once for whatever came to be held since the UI thread last ran, wherever it was found
/// (#7906). <see cref="ReachWorkspace"/> forwards it alone, so whatever reads the told workspace on a
/// change reads it once, and fresh.
/// </para>
/// <para>
/// <b>Paths are compared without case on every platform here</b> (<see cref="Spelling"/>), unlike elsewhere in HexIDE. A Mac's
/// volumes mostly ignore case, so a held folder written in another case is the same folder. Where they are two folders, one
/// is held that needn't be, which is the safe mistake.
/// </para>
/// <para>
/// <b>One question per project at a time.</b> Two servers claiming one document, or two documents of one project opening
/// together, wait for the same answer rather than asking twice. A question already up, such as code trust's own before a run,
/// leaves a server held without counting as a No.
/// </para>
/// </remarks>
public sealed class LanguageServerReach : ILanguageServerReach
{
    // How two paths or names are told apart for this gate: see the remarks.
    private static readonly StringComparer Spelling = StringComparer.OrdinalIgnoreCase;

    private readonly Func<IProjectManager?> projects;
    private readonly CodeTrust trust;
    private readonly ILocalizationService localization;
    private readonly IWorkspaceArtifactWorkspace? workspace;
    private readonly Lock gate = new();
    private readonly Dictionary<ProjectDefinition, Task<bool?>> asking = new(ReferenceEqualityComparer.Instance);
    private IProjectManager? observed;
    private ProjectGroupDefinition? observedGroup;
    private int noted;
    private Snapshot? snapshot;

    /// <param name="workspace">
    /// The IDE's workspace, whose <see cref="IWorkspaceArtifactWorkspace.ProjectChanged"/> this re-raises as <see cref="Changed"/>.
    /// With none, a project loading or unloading is heard from <paramref name="projects"/> instead.
    /// </param>
    public LanguageServerReach(Func<IProjectManager?> projects, CodeTrust trust, ILocalizationService localization,
        IWorkspaceArtifactWorkspace? workspace = null)
    {
        this.projects = projects;
        this.trust = trust;
        this.localization = localization;
        this.workspace = workspace;
        trust.Answered += Invalidate;
        trust.HoldsMore += Note;
        // The workspace reports a project loading or unloading as well as a change to one, so with it there is nothing more
        // to hear from the project manager.
        if (workspace is not null)
            workspace.ProjectChanged += Invalidate;
    }

    public event Action? Changed;

    public string HeldReason => localization.GetString("Str.Lsp.WaitingForTrust");

    public bool MayTell(string uriOrPath) => Relating(Current().Held, uriOrPath).Count == 0;

    public async Task<bool> AskAsync(string serverName, string uriOrPath, CancellationToken cancellationToken = default)
    {
        foreach (var held in Relating(Current().Held, uriOrPath))
        {
            // A No holds for the session: the project isn't asked again until something new waits on it.
            if (trust.NotTold(held.Evidence))
                return false;
            Task<bool?> answer;
            lock (gate)
            {
                if (!asking.TryGetValue(held.Project, out answer!))
                {
                    answer = Dispatcher.UIThread.InvokeAsync(
                        () => trust.AskBeforeTellingAsync(serverName, held.Project.Name, held.Evidence));
                    asking[held.Project] = answer;
                    _ = answer.ContinueWith(_ => { lock (gate) asking.Remove(held.Project); }, TaskScheduler.Default);
                }
            }
            // The answer has already dropped the cache and said so, through CodeTrust.Answered.
            if (await answer.WaitAsync(cancellationToken) != true)
                return false;
        }
        return true;
    }

    private void Invalidate()
    {
        lock (gate)
            snapshot = null;
        Changed?.Invoke();
    }

    // Something came to be held, perhaps under code trust's lock, a watcher's, or in the middle of working out an answer. So
    // it is only noted here and said from the UI thread's queue. Until then the cache's key keeps the answer right.
    private void Note()
    {
        if (Interlocked.Exchange(ref noted, 1) == 1)
            return;
        Dispatcher.UIThread.Post(() =>
        {
            Volatile.Write(ref noted, 0);
            Invalidate();
        });
    }

    // A group is opened after its projects are, so what its file refused comes to hold projects already told about (#7906).
    private void ManagerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName != nameof(IProjectManager.CurrentGroup))
            return;
        ObserveGroup(observed?.CurrentGroup);
        Note();
    }

    private void ObserveGroup(ProjectGroupDefinition? group)
    {
        if (ReferenceEquals(observedGroup, group))
            return;
        if (observedGroup is not null)
            observedGroup.PropertyChanged -= GroupChanged;
        observedGroup = group;
        if (group is not null)
            group.PropertyChanged += GroupChanged;
    }

    private void GroupChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(ProjectGroupDefinition.RefusedProjects))
            Note();
    }

    private void Observe(IProjectManager manager)
    {
        if (ReferenceEquals(observed, manager))
            return;
        if (observed is not null)
        {
            observed.ProjectLoaded -= ProjectChanged;
            observed.ProjectUnloaded -= ProjectChanged;
            observed.PropertyChanged -= ManagerChanged;
        }
        observed = manager;
        manager.PropertyChanged += ManagerChanged;
        ObserveGroup(manager.CurrentGroup);
        if (workspace is null)
        {
            manager.ProjectLoaded += ProjectChanged;
            manager.ProjectUnloaded += ProjectChanged;
        }
    }

    private void ProjectChanged(ProjectDefinition _) => Invalidate();

    private Snapshot Current()
    {
        var manager = projects();
        var loaded = manager?.LoadedProjects ?? [];
        // The workspace replaces its list of projects whenever one loads, unloads or changes, before it tells anyone. So the
        // list itself says whether the cache is current, whichever reader hears of the change first. It also starts the
        // workspace watching, which it does only once something has asked it for its projects.
        // Taken before the evidence is read, which can itself find a mark: the answer then counts as out of date and is worked
        // out once more, rather than being kept past a change made meanwhile.
        var key = new Key(manager?.CurrentGroup, manager?.CurrentGroup?.RefusedProjects.Count ?? 0,
            loaded.Sum(project => project.RefusedMembers.Count), loaded.Count, workspace?.Projects, trust.EvidenceVersion);
        lock (gate)
        {
            if (snapshot is { } known && known.Key == key)
                return known;
        }
        if (manager is not null)
            Observe(manager);
        var held = new List<Held>();
        foreach (var project in loaded)
        {
            var evidence = trust.ReachEvidence(project, key.Group);
            if (evidence.Count > 0)
                held.Add(new Held(project, evidence, PlacesOf(project, key.Group), MembersOf(project), DocumentsOf(project),
                    RefusedOf(evidence)));
        }
        var fresh = new Snapshot(held, key);
        lock (gate)
            snapshot = fresh;
        return fresh;
    }

    // The names the editor gives the project's documents as it opens them, an unsaved one's untitled: name included.
    private static IReadOnlySet<string> DocumentsOf(ProjectDefinition project)
    {
        // Its own comparer, which also takes one name written with and without escapes as the same, and ignores the case of an
        // unsaved one. A saved one written in another case is found by its path.
        var documents = new HashSet<string>(LspDocumentUri.Comparer);
        foreach (var form in project.Forms)
            documents.Add(DocumentWireName.For(form));
        foreach (var module in project.Modules)
            documents.Add(DocumentWireName.For(module));
        foreach (var path in new[] { project.AbsolutePath }.Concat(project.RelatedDocuments.Select(document => document.AbsolutePath)))
            if (path is { Length: > 0 })
                documents.Add(LspDocumentUri.ForFile(path));
        return documents;
    }

    // Where a server told about the project could read it: its chosen folder, each member's folder, and the group file's.
    private static IReadOnlyList<string> PlacesOf(ProjectDefinition project, ProjectGroupDefinition? group)
    {
        var places = new List<string>();
        if (ProjectService.ChosenFilesDirectory(project) is { Length: > 0 } chosen)
            places.Add(Full(chosen));
        foreach (var member in MembersOf(project))
            if (Path.GetDirectoryName(member) is { Length: > 0 } folder)
                places.Add(folder);
        if (group is { RefusedProjects.Count: > 0, AbsolutePath: { } groupFile } && Path.GetDirectoryName(Full(groupFile)) is { } groupFolder)
            places.Add(groupFolder);
        return places.Distinct(Spelling).ToList();
    }

    private static IReadOnlySet<string> MembersOf(ProjectDefinition project)
    {
        var members = new HashSet<string>(Spelling);
        foreach (var path in new[] { project.AbsolutePath }
                     .Concat(project.Forms.Select(form => form.AbsolutePath))
                     .Concat(project.Modules.Select(module => module.AbsolutePath))
                     .Concat(project.RelatedDocuments.Select(document => document.AbsolutePath)))
            if (path is { Length: > 0 })
                members.Add(Full(path));
        return members;
    }

    // Each refused path still waiting on an answer, a member's or the group's (#7632). It leads somewhere the project never
    // loaded, so it's in none of the project's places. Made full by text alone and never expanded, since nothing is read from
    // where a refused path points (#6120). That resolves `..` and folds separators, so this holds more spellings than the
    // answer's key covers and never fewer: the key keeps each spelling apart (#7618).
    private static IReadOnlyList<string> RefusedOf(IReadOnlyList<UntrustedFile> evidence) =>
        evidence.Where(file => file.Origin == CodeOrigin.Refused).Select(file => FullByText(file.Path) ?? file.Path).ToList();

    // The held projects a document or path relates to. A path that is, holds or is below any project's refused path is judged
    // by its text alone, against every project: expanding it reads each component's attributes where it holds a "~", which
    // would read where the refused path points, such as a device or a file stream (#6120, #7658). Any other path is expanded
    // as before, so a short name still finds a place written long.
    private static IReadOnlyList<Held> Relating(IReadOnlyList<Held> held, string uriOrPath)
    {
        var text = held.Any(h => h.Refused.Count > 0) ? PathOf(uriOrPath, FullByText) : null;
        var byText = text is not null && held.Any(h => RelatesToRefused(h, text));
        return held.Where(h => Relates(h, uriOrPath, byText ? FullByText : Full)).ToList();
    }

    // A document is held when it is one of a held project's; a path, or a file a URI names, when it is a member, or is, holds
    // or is inside one of its places, or when it is, holds or is below a refused path.
    private static bool Relates(Held held, string uriOrPath, Func<string, string?> full) =>
        held.Documents.Contains(uriOrPath)
        || (PathOf(uriOrPath, full) is { } path
            && (held.Members.Contains(path)
                || held.Places.Any(place => Same(place, path) || Inside(path, place) || Inside(place, path))
                || RelatesToRefused(held, path)))
        || (held.Refused.Count > 0 && PathOf(uriOrPath, FullByText) is { } text && RelatesToRefused(held, text));

    // Asked with both the expanded path and the path by text, so a short name matches a refused path written either way,
    // short or long. Only a refused path written short and told about long isn't matched: that would need reading it. A path
    // below a refused one is held by that alone (#7713): judged by its text, it could miss a place written long.
    private static bool RelatesToRefused(Held held, string path) =>
        held.Refused.Any(refused => Same(refused, path) || Inside(refused, path) || Inside(path, refused));

    private static bool Same(string a, string b) => Spelling.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'));

    private static bool Inside(string path, string folder)
    {
        var prefix = folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    // A document's URI, or a folder's path, as a full host path made full by full; null for a URI that names no file.
    private static string? PathOf(string uriOrPath, Func<string, string?> full)
    {
        if (Uri.TryCreate(uriOrPath, UriKind.Absolute, out var uri) && !Path.IsPathFullyQualified(uriOrPath))
            return uri.IsFile ? full(uri.LocalPath) : null;
        return Path.IsPathFullyQualified(uriOrPath) ? full(uriOrPath) : null;
    }

    // Made full and expanded as a document's file: name is (LspDocumentUri.ForFile), so a place matches the documents in it
    // whichever spelling, a short name or a long one, it was reached by. Expanded only where it stays on this computer (#6906).
    // A device or a file stream, and anything below one, is kept as written and only the folders before it are expanded, since
    // expanding it would read it: a server can ask about one by a spelling no refused path has (#7713).
    private static string Full(string path)
    {
        var full = HexIDE.IO.LocalPath.FullPath(path);
        if (HexIDE.IO.ProjectPathReach.Of(full) is not (HexIDE.IO.ProjectPathReach.Refusal.Device or HexIDE.IO.ProjectPathReach.Refusal.Stream))
            return HexIDE.IO.LocalPath.ExpandedIfLocal(full);
        var folders = Path.GetPathRoot(full)!;
        var names = full[folders.Length..].Split(Path.DirectorySeparatorChar);
        var ordinary = names.TakeWhile(name => !name.Contains(':') && HexIDE.IO.ProjectPathReach.Of(name) == HexIDE.IO.ProjectPathReach.Refusal.None).ToArray();
        return Path.Join([HexIDE.IO.LocalPath.ExpandedIfLocal(Path.Join([folders, .. ordinary])), .. names[ordinary.Length..]]);
    }

    // Made full by text alone (LocalPath.FullPath), or null where GetFullPath refuses the text, as it does a NUL.
    private static string? FullByText(string path)
    {
        try
        {
            return HexIDE.IO.LocalPath.FullPath(path);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private sealed record Held(ProjectDefinition Project, IReadOnlyList<UntrustedFile> Evidence, IReadOnlyList<string> Places,
        IReadOnlySet<string> Members, IReadOnlySet<string> Documents, IReadOnlyList<string> Refused);

    private sealed record Key(ProjectGroupDefinition? Group, int RefusedInGroup, int RefusedInProjects, int Loaded,
        IReadOnlyList<WorkspaceArtifactContext>? Projects, int Evidence);

    private sealed record Snapshot(IReadOnlyList<Held> Held, Key Key);
}
