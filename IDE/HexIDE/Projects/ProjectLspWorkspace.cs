using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.ComponentModel;
using Avalonia.Threading;
using HexIDE.Language;
using HexIDE.Runtime.ProjectElements;
using HexIDE.IDE;
using HexIDE.Lsp;

namespace HexIDE.Projects;

/// <summary>
/// Answers "where is the workspace" for the language layer, from whichever project is currently the
/// startup one.
///
/// <para>
/// An unsaved project has no root until a folder is chosen. Querying the workspace must not mint a
/// scratch path: its documents remain untitled until saved (hexide-io/HexIDE#1382).
/// </para>
///
/// <para>
/// <b>The project manager arrives as a factory, and it has to.</b> This type closes a dependency cycle —
/// <c>ProjectManager</c> needs an editor service, which builds code editors, which need the language
/// client, which needs this. Pure.DI cannot order a cycle, and it does not refuse one either: it emits the
/// singleton field <em>unguarded</em>, so whichever participant is constructed first receives
/// <see langword="null"/> for the back edge. Taking it as a factory defers the resolution past
/// construction, which is the same way <c>EditorService</c> holds its view-model factories.
/// </para>
///
/// <para>
/// This was not a hypothetical. The direct dependency compiled, passed every test, and made
/// <c>Directory</c> throw a <see cref="NullReferenceException"/> on the first document opened — which
/// <c>CodeEditorViewModel.Initialize</c> logged and swallowed, so no language server ever started and the
/// IDE simply had no language features. Only running it found that.
/// </para>
///
/// <para>
/// The manager is matched rather than dereferenced for the same reason. The factory defers the back edge
/// past construction, but the generated code still reads an unguarded field in some paths, so a null is
/// reachable in principle. This type already has a defined answer for "there is no workspace yet" —
/// <see langword="null"/> — and giving that answer costs a lazily started server nothing, where throwing
/// costs every language feature in the IDE.
/// </para>
/// </summary>
public sealed class ProjectLspWorkspace(Func<IProjectManager> projectManager) : IWorkspaceArtifactWorkspace
{

    private readonly List<Action> _unsubscribe = [];
    private IProjectManager? _observed;
    private IReadOnlyList<WorkspaceArtifactContext>? _projects;
    public event Action? ProjectChanged;

    public IReadOnlyList<WorkspaceArtifactContext> Projects
    {
        get
        {
            if (_observed is null && projectManager() is { } manager)
            {
                _observed = manager;
                manager.ProjectLoaded += MembershipChanged;
                manager.ProjectUnloaded += MembershipChanged;
                Refresh(notify: false);
            }
            return _projects ?? [];
        }
    }

    private void MembershipChanged(ProjectDefinition _) => Refresh();
    private void MaterialChanged(object? sender, PropertyChangedEventArgs e)
    {
        if ((sender is ProjectDefinition && e.PropertyName != nameof(ProjectDefinition.WorkingDirectory))
            || e.PropertyName is "Name" or "AbsolutePath") Refresh();
    }

    private void Refresh(bool notify = true)
    {
        foreach (var unsubscribe in _unsubscribe) unsubscribe();
        _unsubscribe.Clear();
        var contexts = new List<WorkspaceArtifactContext>();
        foreach (var project in _observed!.LoadedProjects)
        {
            Observe(project);
            project.FormAdded += FormChanged;
            project.FormDeleted += FormChanged;
            project.ModuleAdded += ModuleChanged;
            project.ModuleDeleted += ModuleChanged;
            project.RelatedDocumentAdded += CarriedChanged;
            project.RelatedDocumentDeleted += CarriedChanged;
            _unsubscribe.Add(() =>
            {
                project.FormAdded -= FormChanged;
                project.FormDeleted -= FormChanged;
                project.ModuleAdded -= ModuleChanged;
                project.ModuleDeleted -= ModuleChanged;
                project.RelatedDocumentAdded -= CarriedChanged;
                project.RelatedDocumentDeleted -= CarriedChanged;
            });
            var root = ProjectService.ChosenFilesDirectory(project);
            if (root is null) continue;
            var files = new List<WorkspaceProjectFile>();
            var share = HexIDE.IO.LocalPath.ShareOf(root);
            void Add(INotifyPropertyChanged item, string? path, WorkspaceProjectFileKind kind)
            {
                Observe(item);
                // Expanded only where the walk keeps both on this computer or the project's share: this runs whenever a
                // member changes, a Make's temporary paths included, and a member folder that became a link to a share
                // after load was reached through GetRelativePath (#6906).
                if (path is not null)
                    files.Add(new WorkspaceProjectFile(
                        HexIDE.IO.LocalPath.RelativePathIfLocal(root, path, share).Replace('/', '\\'), path, kind));
            }
            foreach (var f in project.Forms) Add(f, f.AbsolutePath, WorkspaceProjectFileKind.Form);
            foreach (var m in project.Modules) Add(m, m.AbsolutePath,
                m.Kind switch
                {
                    ModuleKind.ClassModule => WorkspaceProjectFileKind.Class,
                    ModuleKind.UserControl => WorkspaceProjectFileKind.UserControl,
                    ModuleKind.StandardModule => WorkspaceProjectFileKind.Module,
                    _ => WorkspaceProjectFileKind.Unknown
                });
            foreach (var f in project.RelatedDocuments) Add(f, f.AbsolutePath, WorkspaceProjectFileKind.Carried);
            var references = project.References.Select(r => new WorkspaceProjectReference(r.Name ?? "",
                Guid.TryParse(r.Guid, out var guid) ? guid : null,
                Version.TryParse(r.Version, out var version) ? version.Major : null,
                Version.TryParse(r.Version, out version) ? version.Minor : null,
                r.Lcid, r.LibPath is null ? null : Vb6ProjectPaths.ToHostPath(r.LibPath))).ToArray();
            references = WithProjectReferences(project, references);
            var arguments = project.ConditionalArguments() ?? ConditionalConstants.NoArguments;
            contexts.Add(new WorkspaceArtifactContext(root,
                new WorkspaceProjectSnapshot(project.Name, project.AbsolutePath, files, references, arguments),
                // None where the file isn't a .vbp: where the type doesn't write its file, or where an add-in's writer does,
                // its text is in the add-in's format, which the server doesn't read.
                ProjectText: project is { AbsolutePath: { } path, Offers.WritesProjectFile: true, ProjectFileWriter: null }
                    ? async token => await Dispatcher.UIThread.InvokeAsync<string>(
                        () => ProjectFormats.Of(project).RenderProject(project, path), DispatcherPriority.Normal, token)
                    : null));
        }
        _projects = contexts;
        if (notify) ProjectChanged?.Invoke();
    }

    private WorkspaceProjectReference[] WithProjectReferences(ProjectDefinition project, WorkspaceProjectReference[] libraries)
    {
        if (project.AbsolutePath is not { } definition) return libraries;
        var folder = Path.GetDirectoryName(definition)!;
        var ordered = libraries.Select((reference, index) => (Position: index * 2 + 1, Reference: reference)).ToList();
        foreach (var (slot, line) in project.UnknownPreSectionLines.OrderBy(l => l.PositionHint))
        {
            var parts = line.Split('=', 2);
            if (parts.Length != 2 || !parts[0].Trim().Equals("Reference", StringComparison.OrdinalIgnoreCase)
                || !parts[1].StartsWith("*\\A", StringComparison.OrdinalIgnoreCase)) continue;
            // By text, and judged before anything expands it: the line is the project file's, and expanding a short name
            // would go through a link on the way to a network host (#6120). One that leads elsewhere names no loaded project.
            var path = HexIDE.IO.LocalPath.FullPath(Vb6ProjectPaths.ToHostPath(parts[1][3..]), folder);
            if (!HexIDE.IO.LocalPath.IsLocalOrOn(path, HexIDE.IO.LocalPath.ShareOf(folder))) continue;
            var target = _observed!.LoadedProjects.FirstOrDefault(p => p != project && p.AbsolutePath is { } candidate
                && HexIDE.IO.HostFilePath.Equals(path, candidate));
            if (target is null) continue;
            // Unknown lines sit before the known key at their slot; only library references count here.
            var before = project.KnownLineKeys.Take(slot).Count(k => k.Equals("Reference", StringComparison.OrdinalIgnoreCase));
            ordered.Add((before * 2, new WorkspaceProjectReference(target.Name) { IsProject = true }));
        }
        return ordered.OrderBy(r => r.Position).Select(r => r.Reference).ToArray();
    }

    private void Observe(INotifyPropertyChanged item)
    {
        item.PropertyChanged += MaterialChanged;
        _unsubscribe.Add(() => item.PropertyChanged -= MaterialChanged);
    }
    private void FormChanged(ProjectDefinition _, FormDefinition __) => Refresh();
    private void ModuleChanged(ProjectDefinition _, ModuleDefinition __) => Refresh();
    private void CarriedChanged(ProjectDefinition _, RelatedDocumentDefinition __) => Refresh();

    public void Dispose()
    {
        foreach (var unsubscribe in _unsubscribe) unsubscribe();
        if (_observed is not null)
        {
            _observed.ProjectLoaded -= MembershipChanged;
            _observed.ProjectUnloaded -= MembershipChanged;
        }
    }

    public string? Directory =>
        projectManager() is { StartupProject: { } project }
            ? ProjectService.ChosenFilesDirectory(project)
            : null;

    /// <summary>Chosen project folders followed by existing outside source folders.</summary>
    /// <remarks>
    /// <para>
    /// Deduplicated by full path, and <b>ordinally</b>. Two projects genuinely sharing a directory produce
    /// the same string and collapse to one entry, which is what a server wants — it should not index the
    /// same tree twice. Two differently-cased spellings of one Windows directory do not collapse, and that
    /// is the deliberate direction to err: a duplicate folder is harmless, whereas merging two folders that
    /// only look alike on a case-insensitive filesystem would drop one project's root on Linux, where the
    /// paths are genuinely distinct.
    /// </para>
    ///
    /// <para>
    /// Empty rather than null when nothing is loaded — "no folders" is a state the protocol can express,
    /// and the caller turns it into the null the wire wants.
    /// </para>
    /// </remarks>
    public IReadOnlyList<LspWorkspaceFolder> Folders
    {
        get
        {
            if (projectManager() is not { LoadedProjects: { } projects }) return [];

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var folders = new List<LspWorkspaceFolder>();
            foreach (var project in projects)
            {
                var directory = ProjectService.ChosenFilesDirectory(project);
                if (string.IsNullOrWhiteSpace(directory)) continue;

                var full = TryFullPath(directory);
                if (full is null) continue;

                if (seen.Add(full)) folders.Add(new LspWorkspaceFolder(project.Name, full));
                var sources = project.Forms.Select(f => f.AbsolutePath)
                    .Concat(project.Modules.Select(m => m.AbsolutePath));
                foreach (var source in sources)
                {
                    if (source is null) continue;
                    var written = Vb6ProjectPaths.ToHostPath(source);
                    // A member's folder can have become a link to another computer since load, and GetFullPath and
                    // File.Exists both follow it. Judge where it leads by its text first (#6908).
                    if (!HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(written, full), full)) continue;
                    var hostPath = Path.GetFullPath(written, full);
                    if (!File.Exists(hostPath)) continue;
                    var relative = Path.GetRelativePath(full, hostPath);
                    if (relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar,
                            StringComparison.Ordinal) && !Path.IsPathRooted(relative)) continue;
                    var outside = Path.GetDirectoryName(hostPath);
                    if (outside is not null && seen.Add(outside))
                        folders.Add(new LspWorkspaceFolder(Path.GetFileName(outside), outside));
                }
            }
            return folders;
        }
    }

    // A path that cannot be resolved costs that folder, not the workspace: the others are still worth
    // sending, and the one that failed was never going to root a server usefully.
    private static string? TryFullPath(string directory)
    {
        try { return Path.GetFullPath(directory); }
        catch (Exception) { return null; }
    }
}
