using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HexIDE.Projects;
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
    /// What a line of a project's file with each key names: true for a file VB6 compiles into the program, or links into it.
    /// Every key HexIDE knows is here, and a test fails for one that isn't, so a new key can't go unasked about in silence.
    /// </summary>
    internal static IReadOnlyDictionary<string, bool> Compiled { get; } = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
    {
        [Vb6ProjectPaths.FormKey] = true,
        [Vb6ProjectPaths.ModuleKey] = true,
        [Vb6ProjectPaths.ClassKey] = true,
        [Vb6ProjectPaths.UserControlKey] = true,
        [Vb6ProjectPaths.PropertyPageKey] = true,
        [Vb6ProjectPaths.UserDocumentKey] = true,
        [Vb6ProjectPaths.DesignerKey] = true,
        // Resources rather than code, but linked in, and a resource can be a manifest, which chooses what the program loads.
        [Vb6ProjectPaths.ResFileKey] = true,

        // Only carried: a build opens it and compiles nothing from it.
        [Vb6ProjectPaths.RelatedDocKey] = false,
        // Where the program goes, which NetworkOutputConsent asks about.
        [Vb6ProjectPaths.MakePathKey] = false,
        // Libraries, found by their registered ids. Neither line's path is judged yet (#7607).
        ["Reference"] = false,
        ["Object"] = false,

        // Values, which name no file that is compiled.
        ["Type"] = false,
        ["Name"] = false,
        ["Title"] = false,
        ["Startup"] = false,
        ["Description"] = false,
        ["HelpContextID"] = false,
        ["HelpFile"] = false,
        ["Command32"] = false,
        ["ExeName32"] = false,
        [ProjectDefinition.ConditionalArgumentsKey] = false,
        ["VersionComments"] = false,
        ["VersionCompanyName"] = false,
        ["VersionFileDescription"] = false,
        ["VersionLegalCopyright"] = false,
        ["VersionLegalTrademarks"] = false,
    };

    /// <summary>
    /// The files that a program reading <paramref name="project"/>'s own file compiles and HexIDE didn't load: what its kept
    /// lines name. VB6 is one such program, and a debug adapter or a language server can be another. Each is given as the line
    /// wrote it, with where that leads from the project's folder.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>By text alone: nothing has judged these paths,</b> so whoever asks about one runs the walk first
    /// (<see cref="ProjectPathReach.MayOpen"/>). A line is kept when it names a designer, a UserDocument or a resource file,
    /// which HexIDE doesn't model, or a member it couldn't load or refused. A <c>Module=</c> line naming a file that
    /// isn't VB6 source by its extension is one too: HexIDE carries that as a document, and VB6 compiles it.
    /// </para>
    /// <para>
    /// The lines after the first section header aren't read, since VB6 reads no keys there (measured).
    /// </para>
    /// </remarks>
    internal static IEnumerable<RefusedPath> KeptBy(ProjectDefinition project)
    {
        var folder = project.ItemLinesDirectory ?? (project.AbsolutePath is { } own ? Path.GetDirectoryName(own) : null);
        if (folder is null)
            yield break;
        var lines = project.PreservedItemLines
            .Concat(project.RelatedDocuments.Select(document => document.OriginalItemLine).OfType<string>())
            .Concat(project.UnknownPreSectionLines.Select(line => line.RawLine));
        foreach (var line in lines)
        {
            var parts = line.Split('=', 2);
            if (parts.Length < 2 || !Compiled.TryGetValue(parts[0].Trim(), out var compiled) || !compiled)
                continue;
            var value = parts[1].Trim().Trim('"');
            // The path follows "Name;" on some lines. On the rest a ";" can be the file name's own, so both readings are given.
            var after = value.IndexOf(';') + 1;
            foreach (var written in after > 0 ? new[] { value[after..].Trim(), value } : [value])
                if (written.Length > 0)
                    yield return RefusedPath.Of(written, Vb6ProjectPaths.ResolveMemberPath(folder, written) ?? written);
        }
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
