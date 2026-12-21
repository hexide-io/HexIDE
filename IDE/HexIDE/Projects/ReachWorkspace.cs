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

    public event Action? ProjectChanged
    {
        add
        {
            inner.ProjectChanged += value;
            reach.Changed += value;
        }
        remove
        {
            inner.ProjectChanged -= value;
            reach.Changed -= value;
        }
    }
}
