using HexIDE.IDE;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace HexIDE.Runtime.ProjectElements;

public class ProjectGroupDefinition : INotifyPropertyChanged
{
    /// <summary>Source encoding retained through saves and path changes.</summary>
    public Vb6TextEncoding TextEncoding { get; set; } = Vb6TextEncoding.Source;

    private string name;
    private string? absolutePath;

    public ProjectGroupDefinition(string name)
    {
        this.name = name;
    }

    public string Name
    {
        get => name;
        set => SetField(ref name, value);
    }

    public string? AbsolutePath
    {
        get => absolutePath;
        set => SetField(ref absolutePath, value);
    }

    // Unknown lines from the .vbg file, preserved verbatim for round-trip fidelity.
    public List<string> UnknownLines { get; } = [];

    /// <summary>
    /// The projects the group's file names that its opening refused, as the file wrote them: each named another computer, a
    /// device or a file stream (#5920). A language server reading the group's file itself could reach them (#7484).
    /// Append-only, since a security gate reads it.
    /// </summary>
    public IReadOnlyList<RefusedPath> RefusedProjects => refusedProjectsView ??= refusedProjects.AsReadOnly();

    /// <summary>Records a project the group's opening refused, as its file wrote it and where that leads, joined by text alone.</summary>
    public void RecordRefusedProject(string written, string where)
    {
        refusedProjects.Add(new RefusedPath(written, where));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RefusedProjects)));
    }

    private readonly List<RefusedPath> refusedProjects = [];
    private System.Collections.ObjectModel.ReadOnlyCollection<RefusedPath>? refusedProjectsView;

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
