using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HexIDE.IO;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Making;

internal static class ProjectOutputPath
{
    // A .vbp may override the output name:  ExeName32="MyApp.exe"  (value may be unquoted).
    private static readonly Regex ExeName32Regex = new(
        @"^\s*ExeName32\s*=\s*""?([^""\r\n]+?)""?\s*$",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The field that fails the file-name check, and what it holds, or null when the check passes (#5622).
    /// <c>ExeName32</c> names the program. Without it the <c>.vbp</c> file names the program, and the guard
    /// still checks the project's <c>Name</c> (#6647). A <c>Name</c> that Windows keeps for a device passes, since it names no
    /// file and VB6 makes such a project; a <c>.vbp</c> file so named doesn't (#5629).
    /// </summary>
    /// <remarks>
    /// <c>ExeName32</c> is taken as a file name only. <c>VB6.EXE /make</c> accepts a path there when it builds in place,
    /// <c>..\x.exe</c> landing beside the project's folder, and keeps only the file name under <c>/outdir</c> (measured,
    /// SP6, #5622). HexIDE refuses one rather than write a program, and then start it, where the project points. The
    /// folder is <c>Path32</c>'s to name, relative or absolute, as VB6 allows.
    /// </remarks>
    internal static (string Field, string Value)? RefusedName(ProjectDefinition project) =>
        ResolveOutputExeName(project) is { } name
            ? ConfinedPath.IsFileName(name) ? null : ("ExeName32", name)
            // The "_" keeps a device's name from being read as one, and changes nothing else IsFileName looks at.
            : !ConfinedPath.IsFileName("_" + project.Name + OutputExtension(project.ProjectType)) ? ("Name", project.Name)
            : project.AbsolutePath is { } file && !ConfinedPath.IsFileName(NamedAfter(file, project)) ? (".vbp", Path.GetFileName(file))
            : null;

    private static string NamedAfter(string projectFile, ProjectDefinition project) =>
        Path.GetFileNameWithoutExtension(projectFile) + OutputExtension(project.ProjectType);

    /// <summary>
    /// The build's output path. With <c>ExeName32</c>, the file goes beside the project or in the folder <c>Path32</c> names.
    /// Without it, the <c>.vbp</c> file's stem with the type's extension goes beside the project. Ask <see cref="RefusedName"/>
    /// first. This throws if the output name fails confinement.
    /// </summary>
    internal static string OutputExePath(ProjectDefinition project)
    {
        var directory = Path.GetDirectoryName(project.AbsolutePath!)!;
        var name = ResolveOutputExeName(project);
        if (name is not null)
        {
            // Read the quoted path exactly as the serializer does, then resolve on the host filesystem.
            foreach (var raw in project.UnknownPreSectionLines.Select(line => line.Item2)
                         .Concat((project.ExtensionTail ?? "").ReplaceLineEndings("\n").Split('\n')))
            {
                if (Vb6ProjectPaths.ItemLineFile(raw) is not { } file
                    || !file.Key.Equals(Vb6ProjectPaths.MakePathKey, StringComparison.OrdinalIgnoreCase))
                    continue;
                var folder = Vb6ProjectPaths.ToHostPath(raw.Substring(file.Start, file.Length));
                directory = Path.Combine(directory, folder);
                break;
            }
        }
        var fileName = name ?? NamedAfter(project.AbsolutePath!, project);
        return ConfinedPath.Join(directory, fileName)
               ?? throw new InvalidOperationException(
                   $"{project.Name}'s program would be written outside {directory}: \"{fileName}\" isn't a file name.");
    }

    // VB6 SP6 /make agrees in native code and p-code (oracle PRs #6650 and #6802).
    private static string OutputExtension(VBProjectType type) => type switch
    {
        VBProjectType.OleDll => ".dll",
        VBProjectType.Control => ".ocx",
        _ => ".exe",
    };

    // A .vbp may specify ExeName32="Foo.exe". Otherwise VB6 names the output after the .vbp file (#6647).
    // ExeName32 is a top-level .vbp key, preserved verbatim among the unparsed
    // lines (and, defensively, scanned in the preserved section tail too).
    private static string? ResolveOutputExeName(ProjectDefinition project)
    {
        foreach (var (_, raw) in project.UnknownPreSectionLines)
        {
            var m = ExeName32Regex.Match(raw);
            if (m.Success && m.Groups[1].Value.Trim() is { Length: > 0 } name)
                return name;
        }
        if (project.ExtensionTail is { } tail)
        {
            var m = ExeName32Regex.Match(tail);
            if (m.Success && m.Groups[1].Value.Trim() is { Length: > 0 } name)
                return name;
        }
        return null;
    }

}
