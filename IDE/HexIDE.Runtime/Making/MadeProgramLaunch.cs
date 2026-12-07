using System.IO.Compression;
using System.Runtime.InteropServices;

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
    /// first: the single file the release ships, or the runner's own assembly under its Debug apphost or <c>dotnet</c>.
    /// Anything else is a made program, so one whose archive is missing or broken still runs nothing its arguments name.
    /// A program made under the runner's own name has its archive beside it, so it's a made program too.
    /// </summary>
    internal static bool IsRunner(string? programName, string? processPath) =>
        string.Equals(Path.GetFileNameWithoutExtension(programName), RunnerName, StringComparison.OrdinalIgnoreCase)
        && !(processPath is not null && HoldsProject(ArchiveOf(processPath)));

    /// <summary>The archive a made program's project is in: beside the program and named for it.</summary>
    internal static string ArchiveOf(string program) =>
        Path.Join(Path.GetDirectoryName(program), Path.ChangeExtension(Path.GetFileNameWithoutExtension(program), "dll"));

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
