using System;
using System.Collections.Generic;
using System.IO;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Serialization;

public class GroupSerializer
{
    /// <param name="pathOf">
    /// Where a project will be when this text is written, for a caller checking a save before it moves
    /// anything; null for a project staying where it is. Without it, each project is named where it is now.
    /// </param>
    public string Serialize(string groupPath, IReadOnlyList<ProjectDefinition> projects,
        ProjectDefinition? startupProject, IReadOnlyList<string>? unknownLines = null,
        Func<object, string?>? pathOf = null)
    {
        string? PathOf(ProjectDefinition project) => pathOf?.Invoke(project) ?? project.AbsolutePath;

        var dir = Path.GetDirectoryName(groupPath)!;
        var w = new StringWriter { NewLine = "\r\n" };
        // No-startup output is unmeasured; retain its existing header until it is (#579).
        w.WriteLine(startupProject is null ? "VBGROUP 5.00" : "VBGROUP 5.0");
        var wroteStartup = false;
        foreach (var p in projects)
            if (PathOf(p) is { } projectPath)
            {
                if (!projectPath.EndsWith(".vbp", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("A VB6 project group can list only .vbp projects.", nameof(projects));
                var startup = ReferenceEquals(p, startupProject);
                wroteStartup |= startup;
                w.WriteLine($"{(startup ? "StartupProject" : "Project")}={SerializedProject.ToProjectFilePath(Path.GetRelativePath(dir, projectPath))}");
            }
        if (unknownLines != null)
            foreach (var line in unknownLines)
                // A project the group named but wasn't opened is kept as its line (#5920). A group has one startup line and
                // the reader keeps only the last, so beside a loaded startup project a kept one is written as a project.
                w.WriteLine(wroteStartup && line.StartsWith("StartupProject=", StringComparison.OrdinalIgnoreCase)
                    ? "Project=" + line["StartupProject=".Length..]
                    : line);
        return w.ToString();
    }
}
