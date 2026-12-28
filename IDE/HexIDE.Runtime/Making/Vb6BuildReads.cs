using System.Text.RegularExpressions;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Projects;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Making;

/// <summary>
/// The files on another computer that <c>VB6.EXE /make</c> opens for a project (#7806). VB6 opens what the project file names
/// whether or not HexIDE did, and Windows offers the computer it's on the person's sign-in as it connects.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which lines VB6 opens is measured</b> (docs/vb6-fidelity-oracle/which-paths-in-a-project-vb6-opens.md): every member, and
/// <c>Designer=</c>, <c>RelatedDoc=</c>, <c>ResFile32=</c> and a form's binary citations; a <c>Reference=</c> or <c>Object=</c>
/// path when its library isn't registered; and <c>CompatibleEXE32=</c> unless <c>CompatibleMode</c> is 0. Whether a library is
/// registered isn't asked, so its path always counts.
/// </para>
/// <para>
/// <b>A key this doesn't know counts too,</b> where its value names another computer outright. Only the ones known to name nothing
/// VB6 opens are left out.
/// </para>
/// <para>
/// Every path is judged as the load judges a member (<see cref="ProjectLoader.MayOpenMember"/>), which touches nothing past the
/// step that leaves this computer. A path to the share the project itself is on is the project's own.
/// </para>
/// </remarks>
internal static partial class Vb6BuildReads
{
    // Code, which HexIDE refuses to load from another computer, so a build of it isn't offered either.
    private static readonly HashSet<string> CodeKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        Vb6ProjectPaths.FormKey, Vb6ProjectPaths.ModuleKey, Vb6ProjectPaths.ClassKey, Vb6ProjectPaths.UserControlKey,
        Vb6ProjectPaths.PropertyPageKey, Vb6ProjectPaths.UserDocumentKey,
    };

    private const string ReferenceKey = "Reference";
    private const string ObjectKey = "Object";
    private const string CompatibleExe = "CompatibleEXE32";
    private const string CompatibleMode = "CompatibleMode";

    // Lines whose value is text, or a path /make doesn't open (measured for HelpFile, IconForm and the two that say where the
    // program goes), or is asked about on its own: the compiler's switches (Vb6BuildSwitches) and the program's folder.
    private static readonly HashSet<string> NotOpened = new(StringComparer.OrdinalIgnoreCase)
    {
        "Type", "Name", "Title", "Startup", "Description", "Command32", "CondComp", "HelpFile", "IconForm", "ExeName32",
        Vb6ProjectPaths.MakePathKey, "LinkSwitches", "C2Switches", "VersionComments", "VersionCompanyName",
        "VersionFileDescription", "VersionLegalCopyright", "VersionLegalTrademarks", "VersionProductName",
    };

    // `Picture = "Form1.frx":0000`, and with the `$` VB6 writes before some.
    [GeneratedRegex("=[ \t]*\\$?\"(?<path>[^\"\r\n]+)\"[ \t]*:[ \t]*[0-9A-F]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Citation();

    // Where a form's code starts. The last one in the file, so a line that only looks like it hides nothing after it.
    [GeneratedRegex("^[ \t]*Attribute[ \t]+VB_Name[ \t]*=",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.RightToLeft)]
    private static partial Regex CodeStart();

    /// <summary>What a build of <paramref name="projectFile"/> would open on another computer, each by its full path, no link
    /// followed.</summary>
    /// <param name="driveType">How a drive's type is read; for tests.</param>
    internal static ToolchainReads Elsewhere(string projectFile, Func<string, DriveType>? driveType = null)
    {
        var full = LocalPath.FullPath(projectFile);
        var found = new Found(Path.GetDirectoryName(full) ?? full, driveType ?? (root => new DriveInfo(root).DriveType));
        var lines = Text(full).Split(['\r', '\n'])
            .Select(line => line.Split('=', 2))
            .Where(line => line.Length == 2)
            .Select(line => (Key: line[0].Trim(), Value: line[1].Trim()))
            .ToList();
        var modes = lines.Where(line => Is(line.Key, CompatibleMode)).Select(line => Unquoted(line.Value)).ToList();

        foreach (var (key, value) in lines)
        {
            if (CodeKeys.Contains(key))
            {
                foreach (var written in PathsIn(key, Unquoted(value)))
                    if (!found.Leaves(written, code: true))
                        Cited(found, written);
            }
            else if (Is(key, Vb6ProjectPaths.DesignerKey))
            {
                var written = Unquoted(value);
                // VB6 opens the .DCA beside a designer with it.
                if (!found.Leaves(written) && !found.Leaves(Beside(written, ".dca")))
                    Cited(found, written);
            }
            else if (Is(key, Vb6ProjectPaths.RelatedDocKey) || Is(key, Vb6ProjectPaths.ResFileKey))
                found.Leaves(Unquoted(value));
            else if (Is(key, CompatibleExe))
            {
                if (modes.Count == 0 || modes.Any(mode => mode != "0"))
                    found.Leaves(Unquoted(value));
            }
            else if (Is(key, ReferenceKey) || Is(key, ObjectKey))
            {
                // `*\G{id}#version#lcid#path#name`, and `{id}#version#lcid; path`. `*\A` and a path names another project, which /make
                // doesn't open: it has no such place, and its one part doesn't start with a computer's name.
                var parts = value.Split(Is(key, ReferenceKey) ? '#' : ';');
                var path = Is(key, ReferenceKey) ? 3 : 1;
                for (var i = 0; i < parts.Length; i++)
                    if (i != path || !found.Leaves(Unquoted(parts[i])))
                        found.AddNamedOutright(parts[i]);
            }
            else if (!NotOpened.Contains(key))
                found.AddNamedOutright(value);
        }
        return new ToolchainReads(found.Code, found.Files);
    }

    // The paths a member line can name, as the load reads them: `Name; path` on a Module or Class line. On any other a ";" may end a
    // name or be the file name's own, so both readings count, but for a whole value holding a drive's colon past a drive's place.
    private static IEnumerable<string> PathsIn(string key, string value)
    {
        var semicolon = value.IndexOf(';');
        var after = semicolon < 0 ? "" : Unquoted(value[(semicolon + 1)..]);
        if (after.Length > 0)
        {
            yield return after;
            if (Is(key, Vb6ProjectPaths.ModuleKey) || Is(key, Vb6ProjectPaths.ClassKey) || value.LastIndexOf(':') > 1)
                yield break;
        }
        yield return value;
    }

    // The binary files a form's or a control's own file cites, which VB6 opens with it. The file is on this computer, or on the
    // project's own share: Leaves judged it.
    private static void Cited(Found found, string member)
    {
        if (Vb6ProjectPaths.ResolveMemberPath(found.Folder, member) is not { } path || !File.Exists(path))
            return;
        var text = Text(path);
        var designer = CodeStart().Match(text) is { Success: true } code ? text[..code.Index] : text;
        var folder = Path.GetDirectoryName(LocalPath.FullPath(path)) ?? found.Folder;
        foreach (Match citation in Citation().Matches(designer))
            found.Leaves(citation.Groups["path"].Value, from: folder);
    }

    // As VB6 reads it, in the file's own code page: a character's second byte can be a backslash's.
    private static string Text(string path)
    {
        var bytes = File.ReadAllBytes(path);
        return Vb6TextFile.Decode(bytes, Vb6TextFile.DetectEncoding(bytes, Vb6TextEncoding.Ansi));
    }

    private static bool Is(string key, string other) => key.Equals(other, StringComparison.OrdinalIgnoreCase);

    private static string Unquoted(string value) => value.Trim(' ', '\t', '"');

    // By text: a path in a VB6 file is a Windows path on every host.
    private static string Beside(string written, string extension)
    {
        var dot = written.LastIndexOf('.');
        return (dot > written.LastIndexOfAny(['\\', '/']) ? written[..dot] : written) + extension;
    }

    /// <summary>What was found so far, for a project in <paramref name="folder"/>.</summary>
    private sealed class Found(string folder, Func<string, DriveType> driveType)
    {
        internal string Folder => folder;
        internal List<string> Code { get; } = [];
        internal List<string> Files { get; } = [];

        /// <summary>
        /// Whether HexIDE wouldn't open <paramref name="written"/>, as a load judges a member: it leads to another computer, or is a
        /// device or a file stream. Adds it when so.
        /// </summary>
        /// <param name="code">Whether it's the project's code.</param>
        /// <param name="from">The folder it's relative to, when that isn't the project's.</param>
        internal bool Leaves(string written, bool code = false, string? from = null)
        {
            if (written.Length == 0)
                return false;
            string? resolved;
            try
            {
                resolved = Vb6ProjectPaths.ResolveMemberPath(from ?? folder, written);
                // No path on this host, so nothing here can open it: a drive letter's anywhere but on Windows.
                if (resolved is null && !NamesOutright(written) && !OperatingSystem.IsWindows())
                    return false;
                if (resolved is not null && ProjectLoader.MayOpenMember(written, resolved, folder, driveType))
                    return false;
                resolved = NamesOutright(written) || resolved is null ? Vb6ProjectPaths.ToHostPath(written) : LocalPath.FullPath(resolved);
            }
            catch (ArgumentException)
            {
                resolved = written; // text no path can be, such as one holding a NUL
            }
            Add(code ? Code : Files, resolved);
            return true;
        }

        /// <summary>Adds each part of <paramref name="value"/> that names another computer in its own text.</summary>
        internal void AddNamedOutright(string value)
        {
            foreach (var part in value.Split([';', '#', ',', '"']).Select(Unquoted))
                if (NamesOutright(part))
                    Add(Files, Vb6ProjectPaths.ToHostPath(part));
        }

        private static bool NamesOutright(string path) => path.Length >= 2 && path[0] is '\\' or '/' && path[1] is '\\' or '/';

        private static void Add(List<string> to, string path)
        {
            if (!to.Contains(path, HostFilePath.Comparer))
                to.Add(path);
        }
    }
}
