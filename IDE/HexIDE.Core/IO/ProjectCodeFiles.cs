using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IO;

/// <summary>
/// The files that hold a project's code, and which of them came from outside this computer (#1121). The IDE's
/// <c>CodeTrust</c> asks about them before a run, and <c>HexIDE.Standalone</c> refuses a run of a project's sources that
/// holds any, unless it is given <c>--allow-downloaded</c> (#7015).
/// </summary>
public static class ProjectCodeFiles
{
    /// <summary>
    /// The project's own file, then each form's and each module's, as full paths that compare as text. A member's path is
    /// expanded only where the walk keeps it local (<see cref="LocalPath.Comparable"/>).
    /// </summary>
    public static IEnumerable<string> Of(ProjectDefinition project)
    {
        if (project.AbsolutePath is { } own)
            yield return LocalPath.Comparable(own);
        foreach (var form in project.Forms)
            if (form.AbsolutePath is { } path)
                yield return LocalPath.Comparable(path);
        foreach (var module in project.Modules)
            if (module.AbsolutePath is { } path)
                yield return LocalPath.Comparable(path);
    }

    /// <summary>
    /// The files of <paramref name="project"/>'s code that came from outside this computer, each once, in project order.
    /// A file the walk wouldn't read from the project's folder (#6906) is taken as marked without being read, since
    /// evidence that can't be read is not taken as its absence.
    /// </summary>
    public static IReadOnlyList<string> Downloaded(ProjectDefinition project, Func<string, bool> isDownloaded) =>
        Downloaded(Of(project), project.AbsolutePath, isDownloaded);

    /// <summary>
    /// The file a project is packed in, by the same rule, when it came from outside this computer (#7951). Asked before it's
    /// unpacked: what comes out of it carries no mark of its own.
    /// </summary>
    public static IReadOnlyList<string> Downloaded(string archive, Func<string, bool> isDownloaded) =>
        Downloaded([LocalPath.Comparable(archive)], archive, isDownloaded);

    private static IReadOnlyList<string> Downloaded(IEnumerable<string> files, string? owner, Func<string, bool> isDownloaded)
    {
        var folder = owner is null ? null : Path.GetDirectoryName(LocalPath.Comparable(owner));
        var found = new List<string>();
        foreach (var path in files)
            if (!found.Any(file => HostFilePath.Comparer.Equals(file, path))
                && (!ProjectPathReach.MayRead(path, folder) || isDownloaded(path)))
                found.Add(path);
        return found;
    }
}
