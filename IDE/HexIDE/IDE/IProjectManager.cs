using System;
using System.Collections.Generic;
using System.ComponentModel;
using HexIDE.Addins;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

public interface IProjectManager : INotifyPropertyChanged
{
    public IReadOnlyList<ProjectDefinition> LoadedProjects { get; }
    public event Action<ProjectDefinition>? ProjectLoaded;
    public event Action<ProjectDefinition>? ProjectUnloaded;

    public event Action? ReloadStarted;
    public event Action? ReloadFinished;
    /// <summary>Bounds an unload/open operation, including cancellation or failure, for consumers preserving UI state.</summary>
    /// <param name="inPlace">What's open is opened again from its files, which nobody asked another window for (<see cref="ReopensInPlace"/>).</param>
    IDisposable BeginReload(bool inPlace = false);

    /// <summary>Whether the reload that's going on puts back what was open, so the keyboard stays where it was (#8586).</summary>
    bool ReopensInPlace { get; }

    public ProjectDefinition? StartupProject { get; set; }
    public ProjectGroupDefinition? CurrentGroup { get; set; }

    /// <summary>
    /// Makes a project from <paramref name="projectTemplate"/> and adds it. With a <paramref name="format"/>, the template
    /// makes it for that format (#3411 slice 2.4f-2); <paramref name="beforeAdd"/> runs between the two.
    /// </summary>
    public ProjectDefinition NewProject(IAddinProjectTemplate projectTemplate, string name, Action<ProjectDefinition>? beforeAdd = null,
        IProjectFileFormat? format = null);
    void AddProject(ProjectDefinition project);
    void UnloadAllProjects();
    void UnloadProject(ProjectDefinition projectManager);

    /// <summary>
    /// Keeps a project's place while it's unloaded and opened again from its file, as Reload does (#4009). The project
    /// opened next from the same path goes back to the same position, and is the startup project again if it was, and the
    /// group isn't dropped meanwhile. If none is opened before the returned handle is disposed, it ends as an unload does.
    /// </summary>
    IDisposable HoldPlace(ProjectDefinition project);
}