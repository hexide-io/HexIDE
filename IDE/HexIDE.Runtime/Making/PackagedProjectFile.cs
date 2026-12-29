using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Projects;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Making;

/// <summary>
/// The project file in a made program's archive, and the resource file it names: what the program reads of the project's own
/// file, and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <b>A list of what stays, not of what goes.</b> The project's own file is written for VB6 and the IDE, and much of it is
/// for them alone, such as where to put the program. A line that isn't listed here is left out, one nobody has thought of
/// included. So a key a running program starts to read has to be added here too. <c>PackagedProjectFileTests</c> compares what
/// a program is told from the project's file and from this one, and fails until it is.
/// </para>
/// <para>
/// <b>Each line is cut down to what the program reads of it:</b> a library's identity, and that there is a help file. Every
/// file the package holds is beside its project file, so a line names one by its file name alone.
/// </para>
/// </remarks>
internal static class PackagedProjectFile
{
    // What the loader, AppInfo.FromProject and conditional compilation read as it was written.
    private static readonly HashSet<string> KeptWhole = new(StringComparer.OrdinalIgnoreCase)
    {
        SerializedProject.TypeKey, SerializedProject.StartupKey, SerializedProject.NameKey,
        "Title", "MajorVer", "MinorVer", "RevisionVer",
        "VersionCompanyName", "VersionFileDescription", "VersionLegalCopyright", "VersionLegalTrademarks", "VersionComments",
        ProjectDefinition.ConditionalArgumentsKey,
    };

    private static readonly HashSet<string> Members = new(StringComparer.OrdinalIgnoreCase)
    {
        Vb6ProjectPaths.FormKey, Vb6ProjectPaths.ModuleKey, Vb6ProjectPaths.ClassKey, Vb6ProjectPaths.UserControlKey,
        Vb6ProjectPaths.PropertyPageKey,
    };

    /// <summary>
    /// The bytes of the resource file <paramref name="project"/> names, or null when it names none. The same file F5 reads,
    /// after the same checks (<see cref="Win32Resources.PathFor"/>).
    /// </summary>
    /// <remarks>Its bytes go into the package as they are, so a program finds in them what F5 did.</remarks>
    /// <exception cref="InvalidOperationException">It names one that can't be read, so the program would run without it.</exception>
    internal static byte[]? ReadResourceFile(ProjectDefinition project)
    {
        if (string.IsNullOrWhiteSpace(project.PreSectionValue(Vb6ProjectPaths.ResFileKey)))
            return null;
        if (Win32Resources.PathFor(project) is not { } path)
            throw new InvalidOperationException(
                $"The resource file {project.Name} names isn't one it may read, so it can't go into the program. "
                + "The line that starts with ResFile32 in the project's .vbp names it.");
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // The Project Explorer can't take a resource file out of a project yet, so it says where the name is.
            throw new InvalidOperationException(
                $"{project.Name}'s resource file couldn't be read, so it can't go into the program. {e.Message} "
                + "Put the file back, or take out the line that starts with ResFile32 in the project's .vbp.", e);
        }
    }

    /// <summary>
    /// Writes the package's project file over <paramref name="projectFile"/>, the one the IDE wrote into
    /// <paramref name="sources"/>, and <paramref name="resources"/> beside it. The members' files are there already, as UTF-8
    /// (<see cref="Vb6ProjectMaker.EncodePackageSources"/>).
    /// </summary>
    internal static void Write(ProjectDefinition project, string sources, string projectFile, byte[]? resources)
    {
        var packed = Directory.EnumerateFiles(sources, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(sources, file)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? resourceFile = null;
        if (resources is not null)
        {
            // The program never sees this name, so it is ours: no member's file has it, and every system can write it.
            for (var i = 1; packed.Contains(resourceFile = i == 1 ? "Resources.res" : $"Resources{i}.res"); i++) { }
            AtomicFileWriter.WriteAllBytes(Path.Join(sources, resourceFile), resources);
        }
        (string File, Vb6TextEncoding Companion)[] designers = [.. project.Forms.Select(form => (form.AbsolutePath!, form.TextEncoding)),
            .. project.Modules.Where(module => module.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage).Select(module => (module.AbsolutePath!, module.TextEncoding))];
        // One that was read byte for byte has no code page, and one that was UTF-8 can't have such a text at all.
        var companions = designers.Where(designer => designer.Companion.CodePage != Vb6TextEncoding.Latin1.CodePage && designer.Companion.CodePage != 65001)
            .Select(designer => ProjectEncodingRecords.CompanionLine(Path.GetRelativePath(sources, designer.File), designer.Companion));
        Rewrite(projectFile, written => Of(written, project, packed, resourceFile, string.Concat(companions)));

        // A designer's header lists control libraries as the project file does, and is read the same way.
        foreach (var designer in designers)
            Rewrite(designer.File, WithLibrariesAlone);

        static void Rewrite(string path, Func<string, string> change)
        {
            var before = Vb6TextFile.Decode(File.ReadAllBytes(path), Vb6TextEncoding.Utf8WithBom);
            if (change(before) is var after && after != before)
                AtomicFileWriter.WriteAllBytes(path, Vb6TextFile.Encode(after, Vb6TextEncoding.Utf8WithBom));
        }
    }

    /// <summary>The package's project file, from <paramref name="written"/>, the one the IDE wrote.</summary>
    /// <param name="packed">The files in the package, by name.</param>
    /// <param name="resourceFile">The package's resource file, by name, or null when it has none.</param>
    /// <param name="companions">The lines that say which code page the companions' texts are in.</param>
    internal static string Of(string written, ProjectDefinition project, IReadOnlySet<string> packed, string? resourceFile, string companions = "")
    {
        var text = new StringBuilder();
        using var reader = new StringReader(written);
        while (reader.ReadLine() is { } line && !line.TrimStart().StartsWith('['))
            if (Kept(line, packed) is { } kept)
                text.Append(kept).Append("\r\n");
        if (resourceFile is not null)
            text.Append(Vb6ProjectPaths.ResFileKey).Append("=\"").Append(resourceFile).Append("\"\r\n");
        // A program can tell that its project names a help file, and not which.
        if (!string.IsNullOrEmpty(project.PreSectionValue("HelpFile")))
            text.Append("HelpFile=\"help\"\r\n");

        // Other tools' sections aren't the program's. Of HexIDE's own, it reads the bitness, the target, and which of its files
        // are recorded as UTF-8.
        var tail = written.Split('\n').SkipWhile(line => !line.TrimStart().StartsWith('[')).ToList();
        var section = string.Join('\n', tail);
        var recorded = packed.Where(file => ProjectEncodingRecords.Read(section, file) is not null)
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        section = ProjectEncodingRecords.Write(null, recorded, project.VbaBitness, ProjectTargets.Of(project));
        if (companions.Length > 0)
            section = (section.Length == 0 ? "[HexIDE]\r\n" : section) + companions;
        return section.Length == 0 ? text.ToString() : text.Append("\r\n").Append(section).ToString();
    }

    private static string? Kept(string line, IReadOnlySet<string> packed)
    {
        var equals = line.IndexOf('=');
        if (equals < 0)
            return null;
        var key = line[..equals].Trim();
        if (KeptWhole.Contains(key))
            return line;
        if (key.Equals("Object", StringComparison.OrdinalIgnoreCase))
            return Library(line) is { } library ? $"Object={library}; " : null;
        if (key.Equals(SerializedProject.ReferenceKey, StringComparison.OrdinalIgnoreCase))
            return Reference(line[(equals + 1)..].Trim());
        // RelatedDoc, Designer and Path32 name files too, and none of them is the program's.
        if (Vb6ProjectPaths.ItemLineFile(line) is not { } file || !Members.Contains(key))
            return null;
        if (packed.Contains(line.Substring(file.Start, file.Length)))
            return line;
        // A line the project kept for a member it couldn't load. All a program can tell is that a form is missing, which may be
        // the one it starts with, so that much stays, and names a file that isn't there.
        if (!key.Equals(Vb6ProjectPaths.FormKey, StringComparison.OrdinalIgnoreCase))
            return null;
        var missing = "missing.frm";
        while (packed.Contains(missing))
            missing = "not-" + missing;
        return $"{key}={missing}";
    }

    // *\G{GUID}#Version#LCID#LibPath#Name, read as the loader reads it. A program finds a control library by its GUID and version,
    // and the standard OLE library by its GUID alone, however either is spelled. It can tell that there is a reference it has no
    // library for, so one it could never find is still counted.
    private static string? Reference(string value)
    {
        if (value.StartsWith(@"*\G", StringComparison.OrdinalIgnoreCase))
            value = value[3..];
        var parts = value.Split('#', 5);
        if (parts.Length < 3 || !int.TryParse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
            return null;
        var guid = Guid.TryParse(parts[0], out _) ? parts[0] : Guid.Empty.ToString("B");
        return $@"{SerializedProject.ReferenceKey}=*\G{guid}#{Version(parts[1])}#0##";
    }

    // {GUID}#Version#LCID of the library an Object= line names, or null for a line that names none a program could find.
    private static string? Library(string line) =>
        ObjectReference.TryParse(line, out var library) && Guid.TryParseExact(library.Guid, "B", out _)
            ? $"{library.Guid}#{Version(library.Version)}#0" : null;

    // Both halves are hexadecimal in a type library's version. No library has any other, so one written otherwise is left empty.
    private static string Version(string written) => written.All(c => c == '.' || char.IsAsciiHexDigit(c)) ? written : "";

    /// <summary>
    /// A form's, UserControl's or property page's file with only the control libraries in its header, the lines between
    /// <c>VERSION</c> and the first <c>Begin</c>.
    /// </summary>
    internal static string WithLibrariesAlone(string designer)
    {
        var lines = designer.Split('\n');
        var begin = Array.FindIndex(lines, line => line.TrimStart().StartsWith("Begin ", StringComparison.OrdinalIgnoreCase));
        if (begin < 1)
            return designer;
        var kept = lines.Take(1).Concat(lines.Skip(1).Take(begin - 1).Select(Library).OfType<string>()
            .Select(library => $"Object = \"{library}\"; \"\"\r"));
        return string.Join('\n', kept.Concat(lines.Skip(begin)));
    }
}
