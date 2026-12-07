using System;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Tools;

public partial class PreservedItemViewModel : ObservableObject, IProjectFileNode
{
    public ProjectViewModel Project { get; }
    public string Line { get; }
    public string Name { get; }
    public string? AbsolutePath { get; }

    /// <summary>
    /// Whether the file isn't there for this project. A path this project may not reach (#5920) counts as missing and is
    /// never touched: the line comes from the project file, so a downloaded one could name <c>\\host\share\x.bas</c>, and
    /// asking whether that exists has Windows connect to the host, offering it the signed-in account's credentials.
    /// </summary>
    public bool IsMissing => AbsolutePath != null && (!mayTouch || !FileExists(AbsolutePath));

    /// <summary>How <see cref="IsMissing"/> asks whether a file exists; for tests, which record what is asked (#5920).</summary>
    internal static Func<string, bool> FileExists { get; set; } = File.Exists;

    private readonly bool mayTouch;
    public bool IsUnsupported { get; }
    public string AccessibleName => Line;

    [Notify] private bool isExpanded;
    [Notify] private string? locationCaption;

    public PreservedItemViewModel(ProjectViewModel project, string line)
    {
        Project = project;
        Line = line;
        var eq = line.IndexOf('=');
        var kind = eq < 0 ? "" : line[..eq].Trim();
        var value = eq < 0 ? line : line[(eq + 1)..].Trim();
        var semi = kind.Equals(Vb6ProjectPaths.FormKey, StringComparison.OrdinalIgnoreCase) ? -1 : value.IndexOf(';');
        var path = semi < 0 ? value : value[(semi + 1)..].Trim();
        Name = semi < 0 ? Vb6ProjectPaths.FileNameOf(path) : value[..semi].Trim();
        IsUnsupported = kind.Equals(Vb6ProjectPaths.UserDocumentKey, StringComparison.OrdinalIgnoreCase);
        var directory = project.Definition.ItemLinesDirectory
            ?? (project.Definition.AbsolutePath is { } vbp ? Path.GetDirectoryName(vbp) : null);
        if (directory != null && path.Length > 0)
        {
            var hostPath = Vb6ProjectPaths.ToHostPath(path);
            // By text alone: GetFullPath expanding a short name would go through any link on the way to a network host
            // (#6115). Judged on the text first, then where it resolves, links followed as text: neither touches a network path.
            // A path on the share or network drive the project was opened from may be touched, as its members are; one on
            // any other network drive may not (#6001).
            var folder = HexIDE.IO.LocalPath.FullPath(directory);
            AbsolutePath = HexIDE.IO.LocalPath.FullPath(hostPath, folder);
            mayTouch = HexIDE.IO.ProjectPathReach.MayOpen(path, AbsolutePath, folder);
        }
    }
}
