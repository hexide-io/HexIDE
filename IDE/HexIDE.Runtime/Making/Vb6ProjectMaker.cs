using System.IO.Compression;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Making;

/// <summary>
/// What answers File > Make's questions for VB6's projects, which the Basic provider registers with their type (#3411 slice
/// 2.8, #5621), and makes HexIDE's own program of one.
/// </summary>
/// <remarks>
/// <para>
/// <b>HexIDE's own make</b> makes the provider's standalone runner into the program: the runner, renamed, beside an archive
/// holding the project's sources, re-encoded as UTF-8 so the program reads the same text on any host code page (#731), its
/// resource file, and what the program reads of its project file (<see cref="PackagedProjectFile"/>).
/// The runner is one self-contained file per platform, in <c>standalone/</c> beside the IDE (#1971). File > Make reaches it
/// through the provider's first toolchain, <see cref="RunnerToolchain"/> (#6812).
/// </para>
/// <para>
/// <b>The provider's toolchains are registered on their own</b> (#6812): <see cref="RunnerToolchain"/>, then VB6's own,
/// <see cref="Vb6Toolchain"/>, for Make with VB6 and Run > Start with VB6.
/// </para>
/// <para>
/// Moved from the IDE's <c>ProjectService</c>, which keeps the picker, the refusals and writing the sources.
/// </para>
/// </remarks>
internal sealed class Vb6ProjectMaker : IProjectMaker
{
    /// <summary>VB6's project type, as the IDE registers it and its projects carry it.</summary>
    internal const string Vb6ProjectTypeId = "hexide.vb6";

    /// <summary>The folder the runner is found in: the IDE's own, whatever the current directory is (#1947).</summary>
    internal string RuntimeDirectory { get; init; } = AppContext.BaseDirectory;

    /// <summary>
    /// The runner a made program is, in <c>standalone/</c>: one self-contained single-file executable per platform
    /// (#1971). Null where none is built.
    /// </summary>
    internal static string? StandaloneRunnerName() =>
        OperatingSystem.IsWindows() ? "HexIDE.Standalone.exe"
        : OperatingSystem.IsMacOS() || OperatingSystem.IsLinux() ? "HexIDE.Standalone"
        : null;

    public MakeRefusal? RefusedProgramType(ProjectDefinition project) =>
        project.ProjectType is VBProjectType.OleDll or VBProjectType.Control
            ? new MakeRefusal(MakeRefusalReason.NoProgram)
            : null;

    public (string Field, string Value)? RefusedProgramName(ProjectDefinition project) => ProjectOutputPath.RefusedName(project);

    public string ProgramPath(ProjectDefinition project) => ProjectOutputPath.OutputExePath(project);

    public MakeRefusal? Unavailable(string program)
    {
        // The archive path changes only the extension, so comparing the paths catches a program named with .dll.
        // Ignore case on every host for case-insensitive file systems, even where Linux could write both names.
        if (string.Equals(MadeProgramLaunch.ArchiveOf(program), program, StringComparison.OrdinalIgnoreCase))
            return new MakeRefusal(MakeRefusalReason.ProgramIsArchive);

        return RunnerUnavailable();
    }

    /// <summary>
    /// Why this machine has no runner to make a program of, whatever the program: none is built for this platform, or none
    /// is in <c>standalone/</c> beside the IDE. Null when it has one. <see cref="RunnerToolchain"/> answers from this too.
    /// </summary>
    internal MakeRefusal? RunnerUnavailable()
    {
        if (StandaloneRunnerName() is not { } runnerName)
            return new MakeRefusal(MakeRefusalReason.UnsupportedPlatform);

        var folder = Path.Join(RuntimeDirectory, "standalone");
        // A Debug build has none until HexIDE.Standalone is published into it.
        return File.Exists(Path.Join(folder, runnerName))
            ? null
            : new MakeRefusal(MakeRefusalReason.RuntimeNotFound, folder, runnerName);
    }

    // The picker only confirms the executable; the interpreter's archive is a separate output (#2504).
    public IReadOnlyList<string> WrittenBeside(string program) => [MadeProgramLaunch.ArchiveOf(program)];

    public void Make(ProjectDefinition project, string sources, string projectFile, string program)
    {
        var runner = StandaloneRunnerName() is { } runnerName ? Path.Join(RuntimeDirectory, "standalone", runnerName) : null;
        if (runner is null || !File.Exists(runner))
            throw new InvalidOperationException("The standalone runner isn't there to make a program of.");

        // Before anything is written, so that a program already there stays as it was when this one can't be made.
        var resources = PackagedProjectFile.ReadResourceFile(project);
        EncodePackageSources(project, projectFile);
        PackagedProjectFile.Write(project, sources, projectFile, resources);

        using var archive = new MemoryStream();
        ZipFile.CreateFromDirectory(sources, archive);
        // This is not a .dll file, but it will look better :wink: :wink:
        var beside = WrittenBeside(program)[0];

        // Both are looked at before either is replaced: half of a new program is worse than none. Windows won't replace one that's
        // running, and the archive used to be written by then, so the old program ran the new code at its next start (#8772).
        ThrowIfFixed(program);
        ThrowIfFixed(beside);

        // The program is the runner, renamed, beside its project archive. The runner is one self-contained file holding .NET,
        // its own assemblies and the native libraries, so nothing else goes with it (#1971). It used to be the runner's
        // apphost and three native libraries, which ran only while the runner was compiled AOT; since #30 the apphost has
        // needed HexIDE.Standalone.dll beside it, and no made program started.
        // It goes first, since a fault it meets after all then leaves the old archive with it.
        AtomicFileWriter.Copy(runner, program);
        AtomicFileWriter.WriteAllBytes(beside, archive.ToArray());
    }

    // Throws, naming the file, when Windows wouldn't let it be replaced: it's running, read-only, or not this user's to write.
    // Elsewhere what counts is the folder, and a program that's running can be replaced.
    private static void ThrowIfFixed(string file)
    {
        if (OperatingSystem.IsWindows() && File.Exists(file))
            new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose();
    }

    // Only the disposable copies: a made program must read the same text on any host code page (#731).
    internal static void EncodePackageSources(ProjectDefinition project, string projectFile)
    {
        foreach (var form in project.Forms)
            Convert(form.AbsolutePath!, form.TextEncoding);
        foreach (var module in project.Modules)
            Convert(module.AbsolutePath!, module.TextEncoding);
        Convert(projectFile, project.TextEncoding);

        static void Convert(string path, Vb6TextEncoding encoding)
        {
            var text = Vb6TextFile.Decode(File.ReadAllBytes(path), encoding);
            AtomicFileWriter.WriteAllBytes(path, Vb6TextFile.Encode(text, Vb6TextEncoding.Utf8WithBom));
        }
    }
}
