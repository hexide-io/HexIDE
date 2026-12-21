using System;
using System.Collections.Generic;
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
/// to no such server. <see cref="CodeTrust.ReachEvidence"/> is the rule itself, which a provider's prepare-on-open step
/// calls too (#6448).
/// </summary>
/// <remarks>
/// <para>
/// <b>Cached, because it is asked on every request.</b> Every notice and request about a document asks whether it may be told,
/// and reading a project's evidence reads each code file's download mark. So each project's evidence is read once, and again
/// once anything it depends on has changed: an answer, the workspace's projects, a refusal recorded on a loaded project, or
/// the group. The cache is checked against all of these as it is read, so a reader that hears of a change before this does
/// still gets the new answer.
/// </para>
/// <para>
/// <b>A held project's documents are held by what they are, not only by where they are.</b> A module added and not yet
/// saved has an <c>untitled:</c> name and no folder, and it is still the held project's.
/// </para>
/// <para>
/// <b><see cref="Changed"/> is raised once for each change</b>, after the cache is dropped: for each answer, and for each
/// change the workspace reports. <see cref="ReachWorkspace"/> forwards it alone, so whatever reads the told workspace on a
/// change reads it once, and fresh.
/// </para>
/// <para>
/// <b>One question per project at a time.</b> Two servers claiming one document, or two documents of one project opening
/// together, wait for the same answer rather than asking twice. A question already up, such as code trust's own before a run,
/// leaves a server held without counting as a No.
/// </para>
/// </remarks>
public sealed class LanguageServerReach : ILanguageServerReach
{
    private readonly Func<IProjectManager?> projects;
    private readonly CodeTrust trust;
    private readonly ILocalizationService localization;
    private readonly IWorkspaceArtifactWorkspace? workspace;
    private readonly Lock gate = new();
    private readonly Dictionary<ProjectDefinition, Task<bool?>> asking = new(ReferenceEqualityComparer.Instance);
    private IProjectManager? observed;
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
        // The workspace reports a project loading or unloading as well as a change to one, so with it there is nothing more
        // to hear from the project manager.
        if (workspace is not null)
            workspace.ProjectChanged += Invalidate;
    }

    public event Action? Changed;

    public string HeldReason => localization.GetString("Str.Lsp.WaitingForTrust");

    public bool MayTell(string uriOrPath) => !Current().Held.Any(held => Relates(held, uriOrPath));

    public async Task<bool> AskAsync(string serverName, string uriOrPath, CancellationToken cancellationToken = default)
    {
        foreach (var held in Current().Held.Where(held => Relates(held, uriOrPath)).ToList())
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

    private void Observe(IProjectManager manager)
    {
        if (ReferenceEquals(observed, manager))
            return;
        if (observed is not null)
        {
            observed.ProjectLoaded -= ProjectChanged;
            observed.ProjectUnloaded -= ProjectChanged;
        }
        observed = manager;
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
        var key = new Key(manager?.CurrentGroup, manager?.CurrentGroup?.RefusedProjects.Count ?? 0,
            loaded.Sum(project => project.RefusedMembers.Count), loaded.Count, workspace?.Projects);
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
                held.Add(new Held(project, evidence, PlacesOf(project, key.Group), MembersOf(project), DocumentsOf(project)));
        }
        var fresh = new Snapshot(held, key);
        lock (gate)
            snapshot = fresh;
        return fresh;
    }

    // The names the editor gives the project's documents as it opens them, an unsaved one's untitled: name included.
    private static IReadOnlySet<string> DocumentsOf(ProjectDefinition project)
    {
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
        return places.Distinct(HexIDE.IO.HostFilePath.Comparer).ToList();
    }

    private static IReadOnlySet<string> MembersOf(ProjectDefinition project)
    {
        var members = new HashSet<string>(HexIDE.IO.HostFilePath.Comparer);
        foreach (var path in new[] { project.AbsolutePath }
                     .Concat(project.Forms.Select(form => form.AbsolutePath))
                     .Concat(project.Modules.Select(module => module.AbsolutePath))
                     .Concat(project.RelatedDocuments.Select(document => document.AbsolutePath)))
            if (path is { Length: > 0 })
                members.Add(Full(path));
        return members;
    }

    // A document is held when it is one of a held project's; a path, or a file a URI names, when it is a member or is, holds
    // or is inside one of its places.
    private static bool Relates(Held held, string uriOrPath) =>
        held.Documents.Contains(uriOrPath)
        || (PathOf(uriOrPath) is { } path
            && (held.Members.Contains(path)
                || held.Places.Any(place => Same(place, path) || Inside(path, place) || Inside(place, path))));

    private static bool Same(string a, string b) => HexIDE.IO.HostFilePath.Comparer.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'));

    private static bool Inside(string path, string folder)
    {
        var prefix = folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    // A document's URI, or a folder's path, as a full host path by its text alone; null for a URI that names no file.
    private static string? PathOf(string uriOrPath)
    {
        if (Uri.TryCreate(uriOrPath, UriKind.Absolute, out var uri) && !Path.IsPathFullyQualified(uriOrPath))
            return uri.IsFile ? Full(uri.LocalPath) : null;
        return Path.IsPathFullyQualified(uriOrPath) ? Full(uriOrPath) : null;
    }

    // Made full and expanded as a document's file: name is (LspDocumentUri.ForFile), so a place matches the documents in it
    // whichever spelling, a short name or a long one, it was reached by. Expanded only where it stays on this computer (#6906).
    private static string Full(string path) => HexIDE.IO.LocalPath.ExpandedIfLocal(HexIDE.IO.LocalPath.FullPath(path));

    private sealed record Held(ProjectDefinition Project, IReadOnlyList<UntrustedFile> Evidence, IReadOnlyList<string> Places,
        IReadOnlySet<string> Members, IReadOnlySet<string> Documents);

    private sealed record Key(ProjectGroupDefinition? Group, int RefusedInGroup, int RefusedInProjects, int Loaded,
        IReadOnlyList<WorkspaceArtifactContext>? Projects);

    private sealed record Snapshot(IReadOnlyList<Held> Held, Key Key);
}
