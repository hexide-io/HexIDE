using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Making;

/// <summary>
/// Whose arguments the standalone runner's are (#6391). A made program is the runner under its project's name, beside its
/// project's archive (<see cref="Vb6ProjectMaker.Make"/>), and every argument it's given is its own, as a made VB6 EXE's
/// are. None is an option of the runner's, and none is a project to run in place of its own: that let a made program run
/// whatever project its first argument named, so one registered for a document type ran a crafted document as code.
/// Only the runner under its own name reads options.
/// </summary>
internal static partial class MadeProgramLaunch
{
    /// <summary>The runner's own name, as Make finds it in <c>standalone/</c> and the release ships it.</summary>
    internal const string RunnerName = "HexIDE.Standalone";

    /// <summary>
    /// Whether this process is the runner under its own name, which reads options, rather than a made program, which reads
    /// none. <paramref name="programName"/> is the program as .NET names it, <see cref="Environment.GetCommandLineArgs"/>'s
    /// first: the single file the release ships (<c>HexIDE.Standalone.exe</c> on Windows, <c>HexIDE.Standalone</c> with no
    /// extension elsewhere), or the runner's own assembly under its Debug apphost or <c>dotnet</c>. Whoever starts the
    /// process can choose that name, and so can already run what they like. Anything else is a made program, so one whose
    /// archive is missing or broken still runs nothing its arguments name. A program made under the runner's own name has
    /// its archive beside it, so it's a made program too.
    /// </summary>
    internal static bool IsRunner(string? programName, string? processPath) =>
        IsRunnerName(Path.GetFileName(programName))
        && !(processPath is not null && HoldsProject(ArchiveOf(processPath)));

    // Only .exe and .dll come off: the name is dotted, so taking whatever follows its last dot would leave HexIDE (#6391).
    private static bool IsRunnerName(string? name)
    {
        if (name is null)
            return false;
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        return string.Equals(name, RunnerName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The archive Make writes a program's project into, beside the program: its name with <c>.dll</c> for <c>.exe</c>.
    /// Not the name without its extension changed again, which made <c>My.App.exe</c>'s archive <c>My.dll</c> (#6450).
    /// </summary>
    internal static string ArchiveOf(string program) => Path.ChangeExtension(program, "dll");

    // A made program's archive holds the project named for it, which is what the runner loads from it. The runner's own
    // assembly, beside its Debug apphost under the same name, is no archive at all.
    private static bool HoldsProject(string archive)
    {
        if (!File.Exists(archive))
            return false;
        try
        {
            using var zip = ZipFile.OpenRead(archive);
            var project = Path.ChangeExtension(Path.GetFileNameWithoutExtension(archive), "vbp");
            foreach (var entry in zip.Entries)
                if (string.Equals(entry.FullName, project, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed record MadeProgram(string Folder, bool HasPreviousInstance);

    // Kept here, and not on the project, whose type is the IDE's and is every add-in's to see.
    private static readonly ConditionalWeakTable<ProjectDefinition, MadeProgram> Programs = new();

    /// <summary>
    /// Says that <paramref name="project"/> was unpacked from a made program's archive in <paramref name="folder"/>, which is
    /// the folder the program is in and so its <c>App.Path</c> (#8525). Said before the project runs, since a form's file
    /// lists ask for the folder as they're made. The project's own files are still the unpacked ones.
    /// </summary>
    /// <param name="hasPreviousInstance">The program's <c>App.PrevInstance</c>, as <see cref="PreviousInstance"/> found it.</param>
    internal static void SetProgramFolder(ProjectDefinition project, string folder, bool hasPreviousInstance = false) =>
        Programs.AddOrUpdate(project, new MadeProgram(folder, hasPreviousInstance));

    /// <summary>The folder of the made program <paramref name="project"/> was unpacked from, or null for any other project.</summary>
    internal static string? ProgramFolderOf(ProjectDefinition project) =>
        Programs.TryGetValue(project, out var program) ? program.Folder : null;

    /// <summary>Whether <paramref name="project"/> is a made program's, started while the same program was running.</summary>
    internal static bool HasPreviousInstance(ProjectDefinition project) =>
        Programs.TryGetValue(project, out var program) && program.HasPreviousInstance;

    /// <summary>
    /// A made program's <c>Command$</c>: its own command line after its name, and never the project's <c>Command32</c>,
    /// which is what the IDE's run gives. Measured in #6446: a made EXE run with no arguments reads an empty string.
    /// </summary>
    /// <param name="args">The arguments as .NET split them, used where there is no raw command line to read.</param>
    internal static string CommandLine(IReadOnlyList<string> args) =>
        OperatingSystem.IsWindows() ? AfterProgramName(Marshal.PtrToStringUni(GetCommandLineW()) ?? "") : Joined(args);

    /// <summary>
    /// The raw command line after the program's name. Only the spaces before the first argument go: trailing spaces, inner
    /// spaces and quotes stay as typed (measured, #6446). Not <see cref="Environment.CommandLine"/>, which .NET rebuilds
    /// from the split arguments: given <c>x  </c> and <c>a   b</c> it reads <c>x</c> and <c>a b</c> (measured on .NET 10,
    /// #6391). The name is skipped as the C runtime finds WinMain's command line: it runs to the first space outside
    /// quotes, and every character up to a space after it goes. That tabs go too is reasoned from that rule, not measured.
    /// </summary>
    internal static string AfterProgramName(string raw)
    {
        var i = 0;
        var quoted = false;
        while (i < raw.Length && (raw[i] > ' ' || quoted))
        {
            if (raw[i] == '"')
                quoted = !quoted;
            i++;
        }
        while (i < raw.Length && raw[i] <= ' ')
            i++;
        return raw[i..];
    }

    /// <summary>
    /// The command line where there is no raw one to read, on Linux and macOS. VB6 has no build there to measure, so this is
    /// HexIDE's choice: the arguments joined with one space, any that is empty or holds a space or tab in double quotes, so
    /// a program that splits <c>Command$</c> at quotes, as VB6 programs often do, gets the arguments it was given.
    /// </summary>
    internal static string Joined(IReadOnlyList<string> args)
    {
        var parts = new List<string>(args.Count);
        foreach (var arg in args)
            parts.Add(arg.Length == 0 || arg.Contains(' ') || arg.Contains('\t') ? $"\"{arg}\"" : arg);
        return string.Join(' ', parts);
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCommandLineW();
}
