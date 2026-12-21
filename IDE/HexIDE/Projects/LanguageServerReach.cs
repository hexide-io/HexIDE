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
/// and reading a project's evidence reads each code file's download mark. So each project's evidence is read once, again
/// after an answer, a project loading or unloading, a change to its members, or a change to the group.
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
    private readonly ProjectLspWorkspace? workspace;
    private readonly Lock gate = new();
    private readonly Dictionary<ProjectDefinition, Task<bool?>> asking = new(ReferenceEqualityComparer.Instance);
    private IProjectManager? observed;
    private Snapshot? snapshot;

    public LanguageServerReach(Func<IProjectManager?> projects, CodeTrust trust, ILocalizationService localization,
        ProjectLspWorkspace? workspace = null)
    {
        this.projects = projects;
        this.trust = trust;
        this.localization = localization;
        this.workspace = workspace;
        trust.Answered += Invalidate;
        if (workspace is not null)
            workspace.ProjectChanged += Invalidate;
    }

    public event Action? Changed;

    public string HeldReason => localization.GetString("Str.Lsp.WaitingForTrust");

    public bool MayTell(string uriOrPath) =>
        PathOf(uriOrPath) is not { } path || !Current().Held.Any(held => Relates(held, path));

    public async Task<bool> AskAsync(string serverName, string uriOrPath, CancellationToken cancellationToken = default)
    {
        if (PathOf(uriOrPath) is not { } path)
            return true;
        foreach (var held in Current().Held.Where(held => Relates(held, path)).ToList())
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
            if (await answer.WaitAsync(cancellationToken) != true)
                return false;
        }
        Invalidate();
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
        manager.ProjectLoaded += ProjectChanged;
        manager.ProjectUnloaded += ProjectChanged;
        // The workspace hears a project's members change only once something has asked it for its projects.
        _ = workspace?.Projects;
    }

    private void ProjectChanged(ProjectDefinition _) => Invalidate();

    private Snapshot Current()
    {
        var manager = projects();
        var group = manager?.CurrentGroup;
        var refusedInGroup = group?.RefusedProjects.Count ?? 0;
        lock (gate)
        {
            if (snapshot is { } known && ReferenceEquals(known.Group, group) && known.RefusedInGroup == refusedInGroup)
                return known;
        }
        if (manager is not null)
            Observe(manager);
        var held = new List<Held>();
        foreach (var project in manager?.LoadedProjects ?? [])
        {
            var evidence = trust.ReachEvidence(project, group);
            if (evidence.Count > 0)
                held.Add(new Held(project, evidence, PlacesOf(project, group), MembersOf(project)));
        }
        var fresh = new Snapshot(held, group, refusedInGroup);
        lock (gate)
            snapshot = fresh;
        return fresh;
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

    // A path is held when it is a held project's member, or is, holds or is inside one of its places.
    private static bool Relates(Held held, string path) =>
        held.Members.Contains(path) || held.Places.Any(place => Same(place, path) || Inside(path, place) || Inside(place, path));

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

    private static string Full(string path) => HexIDE.IO.LocalPath.FullPath(path);

    private sealed record Held(ProjectDefinition Project, IReadOnlyList<UntrustedFile> Evidence, IReadOnlyList<string> Places,
        IReadOnlySet<string> Members);

    private sealed record Snapshot(IReadOnlyList<Held> Held, ProjectGroupDefinition? Group, int RefusedInGroup);
}
