using System;
using System.Collections.Generic;
using System.Linq;
using HexIDE.Lsp;

namespace HexIDE.Projects;

/// <summary>
/// The workspace a language server not HexIDE's own is told about: the IDE's, less the projects still waiting for their
/// code-trust answer, and any folder holding one (#7484). Its root, its folders, the working directory its process starts in,
/// the files watched for it, and the projects a workspace artefact is generated or imported for all come from here.
/// </summary>
public sealed class ReachWorkspace(IWorkspaceArtifactWorkspace inner, ILanguageServerReach reach) : IWorkspaceArtifactWorkspace
{
    /// <summary>Null when the startup project's folder is held, as for a workspace with no chosen folder.</summary>
    public string? Directory => inner.Directory is { } directory && reach.MayTell(directory) ? directory : null;

    public IReadOnlyList<LspWorkspaceFolder> Folders => inner.Folders.Where(folder => reach.MayTell(folder.Directory)).ToList();

    public IReadOnlyList<WorkspaceArtifactContext> Projects =>
        inner.Projects.Where(context => reach.MayTell(context.WorkspaceRoot)
            && (context.Project.DefinitionPath is not { } definition || reach.MayTell(definition))).ToList();

    /// <summary>
    /// The reach's <see cref="ILanguageServerReach.Changed"/>, which it raises once for each change to the inner workspace and
    /// each answer, after it has caught up. Forwarding the inner workspace's own event as well would tell a reader twice, and
    /// the first time before the reach knew what had changed.
    /// </summary>
    public event Action? ProjectChanged
    {
        add => reach.Changed += value;
        remove => reach.Changed -= value;
    }
}
