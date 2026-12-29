using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Avalonia;
using HexIDE.Startup;
using Avalonia.Media.Fonts;
using HexIDE.IDE;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using Classic.CommonControls;

namespace HexIDE.Standalone;

public class Program
{
    /// <summary>The project the made program runs, every form and module of it, or null where it couldn't be loaded.</summary>
    public static ProjectDefinition? Project;
    public static string? Error;
    /// <summary>A made program's own command line, its <c>Command$</c>, or null for the runner, which keeps the project's Command32 (#6391).</summary>
    internal static string? CommandLine;

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // A made program is this runner under its project's name, and every argument it's given is its own (#6391): none is
        // an option, and none is a project to run in place of its own. Only the runner under its own name reads them.
        var runner = MadeProgramLaunch.IsRunner(Environment.GetCommandLineArgs()[0], Environment.ProcessPath);
        if (runner)
        {
            if (args.Length >= 2 && args[0] == "--check")
            {
                Environment.Exit(RunCheck(args[1]));
            }

            if (args is ["--headless", ..])
            {
                Environment.Exit(HeadlessRun.Run(args));
            }
        }
        else
        {
            CommandLine = MadeProgramLaunch.CommandLine(args);
        }

        try
        {
            // The runner under its own name may be given a project's sources to run. Those honour the download marks the
            // IDE asks about, unless the caller says it knows what it runs (#7015). A made program runs its own archive,
            // which is the user's own executable, and reads no option at all.
            var (given, allowDownloaded) = RunnerArguments(runner, args);
            (Project, Error) = Load(given, allowDownloaded, Environment.ProcessPath, runner: runner,
                hasPreviousInstance: !runner && PreviousInstance.Exists());
            if (given is not null && Project is { } project && !allowDownloaded
                && RefusedAsDownloaded(project) is { } refusal)
            {
                Project = null;
                Error = refusal;
            }
        }
        catch (Exception e)
        {
            Error = e.Message;
        }

        // The made program's VB code runs on the UI thread, so it gets the IDE's stack rather than the
        // launcher's, which is 1.5 MiB on Windows (#3228).
        Environment.ExitCode = DisplayBackend.Run(
            DisplayBackend.Select(null, Environment.GetEnvironmentVariable("HEXIDE_PLATFORM")),
            () =>
            {
                BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
                return 0;
            },
            reason => string.Format(App.ErrorString("Str.Standalone.WaylandUnavailableEnvironment"), reason),
            _ => { });
    }

    private sealed class ConsoleLogSink : Serilog.Core.ILogEventSink
    {
        public void Emit(Serilog.Events.LogEvent logEvent) =>
            Console.Error.WriteLine(logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static int RunCheck(string projectPath)
        => CheckMembers(projectPath, File.Exists, root => new DriveInfo(root).DriveType);

    private static int CheckMembers(string projectPath, Func<string, bool> fileExists, Func<string, DriveType> driveType)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (!fileExists(projectPath))
        {
            Console.WriteLine($"Error: file not found: {projectPath}");
            return 1;
        }

        Console.WriteLine($"Checking: {projectPath}");
        Console.WriteLine();

        var projectDeserializer = new ProjectDeserializer();
        var formDeserializer = new FormDeserializer();
        var serializedProject = projectDeserializer.Deserialize(Vb6TextFile.ReadDocument(File.ReadAllBytes(projectPath)).Text, new NullErrorSink());
        var projectDir = Path.GetDirectoryName(projectPath)!;

        Console.WriteLine($"Project: {serializedProject.Name ?? "(unnamed)"} ({serializedProject.ProjectType})");
        Console.WriteLine($"  Startup: {serializedProject.StartupFormName ?? "(none)"}");

        var projectDefinition = new ProjectDefinition(serializedProject.ProjectType, serializedProject.Name ?? "Unnamed");

        // Forms
        int formsOk = 0, formsFailed = 0, formsMissing = 0, formsRefused = 0;
        var unknownTypes = new Dictionary<string, int>();
        Console.WriteLine();
        Console.WriteLine($"Forms ({serializedProject.RelativeFormPaths.Count}):");

        foreach (var relativePath in serializedProject.RelativeFormPaths)
        {
            var absolutePath = ProjectLoader.ResolveMember(projectDir, relativePath);
            var fileName = SerializedProject.FileNameOf(relativePath);

            if (absolutePath is not null
                && !ProjectLoader.MayOpenMember(relativePath, absolutePath, projectDir, driveType))
            {
                Console.WriteLine($"  [REFUSED] {fileName}");
                formsRefused++;
                continue;
            }

            if (absolutePath is null || !fileExists(absolutePath))
            {
                Console.WriteLine($"  [MISS] {fileName} (file not found)");
                formsMissing++;
                continue;
            }

            var sink = new CollectingErrorSink();
            var (source, encoding, byteForByte) = Vb6TextFile.ReadDocument(File.ReadAllBytes(absolutePath));
            var form = formDeserializer.Deserialize(projectDefinition, source, sink, frxBlobs: null, extraComponents: null,
                normalizeTabIndexes: true, companionEncoding: FormDeserializer.CompanionTextEncoding(encoding, byteForByte));

            if (sink.Errors.Count == 0 && form != null)
            {
                Console.WriteLine($"  [OK]   {fileName} ({form.Components.Count} controls)");
                formsOk++;
            }
            else
            {
                Console.WriteLine($"  [FAIL] {fileName}");
                formsFailed++;
                foreach (var error in sink.Errors)
                {
                    Console.WriteLine($"           {error}");
                    if (error.StartsWith("Class ") && error.Contains(" of control "))
                    {
                        var typeName = error["Class ".Length..error.IndexOf(" of control ")];
                        unknownTypes[typeName] = unknownTypes.GetValueOrDefault(typeName) + 1;
                    }
                }
            }
        }

        // Modules
        int modulesOk = 0, modulesMissing = 0, modulesRefused = 0;
        Console.WriteLine();
        Console.WriteLine($"Modules ({serializedProject.RelativeModulePaths.Count}):");

        foreach (var (_, relativePath, _) in serializedProject.RelativeModulePaths)
        {
            var absolutePath = ProjectLoader.ResolveMember(projectDir, relativePath);
            var fileName = SerializedProject.FileNameOf(relativePath);

            if (absolutePath is not null
                && !ProjectLoader.MayOpenMember(relativePath, absolutePath, projectDir, driveType))
            {
                Console.WriteLine($"  [REFUSED] {fileName}");
                modulesRefused++;
                continue;
            }

            if (absolutePath is null || !fileExists(absolutePath))
            {
                Console.WriteLine($"  [MISS] {fileName} (file not found)");
                modulesMissing++;
            }
            else
            {
                Console.WriteLine($"  [OK]   {fileName}");
                modulesOk++;
            }
        }

        // Summary
        Console.WriteLine();
        Console.WriteLine("Summary:");
        Console.WriteLine($"  Forms:   {formsOk} OK, {formsFailed} failed, {formsMissing} missing, {formsRefused} refused");
        Console.WriteLine($"  Modules: {modulesOk} OK, {modulesMissing} missing, {modulesRefused} refused");

        if (unknownTypes.Count > 0)
        {
            var typeList = string.Join(", ", unknownTypes.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} (×{kv.Value})"));
            Console.WriteLine($"  Unknown control types: {typeList}");
        }

        var exitCode = (formsFailed > 0 || formsMissing > 0 || modulesMissing > 0 || formsRefused > 0 || modulesRefused > 0) ? 1 : 0;
        Console.WriteLine($"Exit code: {exitCode}");
        return exitCode;
    }

    /// <summary>The option that lets the runner run a project's sources that came from outside this computer (#7015).</summary>
    public const string AllowDownloaded = "--allow-downloaded";

    /// <summary>
    /// The project the runner is given to run, and whether it may run code that came from outside this computer. A made
    /// program reads neither: every argument it's given is its own (#6391), and it runs its own archive.
    /// </summary>
    public static (string? Given, bool AllowDownloaded) RunnerArguments(bool runner, string[] args) =>
        runner ? (args.FirstOrDefault(arg => arg != AllowDownloaded), args.Contains(AllowDownloaded)) : (null, false);

    /// <summary>
    /// Why a project's sources given to the runner aren't run, or null when they may be: any file of their code that came
    /// from outside this computer, which the IDE would ask about (#1121, #7015). The runner can't ask, so it refuses.
    /// </summary>
    public static string? RefusedAsDownloaded(ProjectDefinition project, Func<string, bool>? isDownloaded = null) =>
        Refusal(HexIDE.IO.ProjectCodeFiles.Downloaded(project, isDownloaded ?? HexIDE.IO.DownloadMark.IsDownloaded));

    private static string? Refusal(IReadOnlyList<string> files)
    {
        return files.Count == 0
            ? null
            : string.Format(System.Globalization.CultureInfo.InvariantCulture,
                App.ErrorString("Str.Standalone.DownloadedCodeRefused"), string.Join(", ", files));
    }

    /// <summary>
    /// The project the runner is given, or with none, the archive beside <paramref name="program"/> and named for it: a made
    /// program's own. Or why there's none to run.
    /// </summary>
    /// <remarks>
    /// An archive the runner is given is asked about before it's unpacked or even looked for (#7951): the files unpacked from
    /// it have no mark, and one that leads to another computer isn't contacted. A made program's own archive is never asked
    /// about, as its marks are the system's to act on when it starts the program.
    /// </remarks>
    /// <param name="runner">Whether this is the runner under its own name, which has no archive to miss when it's given nothing.</param>
    /// <param name="hasPreviousInstance">Whether this made program was running already when it was started (#8695).</param>
    public static (ProjectDefinition? Project, string? Error) Load(string? given, bool allowDownloaded, string? program,
        Func<string, bool>? isDownloaded = null, bool runner = false, bool hasPreviousInstance = false)
    {
        var projectPath = given ?? (program is null ? null : MadeProgramLaunch.ArchiveOf(program));
        // This is not a .dll file, but it will look better :wink: :wink:
        var packed = string.Equals(Path.GetExtension(projectPath), ".dll", StringComparison.OrdinalIgnoreCase);
        if (packed && given is not null && !allowDownloaded
            && Refusal(HexIDE.IO.ProjectCodeFiles.Downloaded(given, isDownloaded ?? HexIDE.IO.DownloadMark.IsDownloaded)) is { } refusal)
            return (null, refusal);
        if (projectPath == null || !File.Exists(projectPath))
            return (null, given is null && !runner && program is not null
                // VB6's made program was one file, so its .exe is what people copy (#8319).
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    App.ErrorString("Str.MakeProject.FilesApart"), ShownName(program), ShownName(projectPath!))
                : $"Couldn't find any project in {projectPath}");

        projectPath = FullPath(projectPath);
        // The archive is beside its program, so its folder is the program's. Read before the project's path becomes the
        // unpacked copy's.
        var programFolder = packed ? Path.GetDirectoryName(projectPath) : null;
        if (packed)
        {
            var tempPath = Directory.CreateTempSubdirectory("hexide-program-").FullName;
            var actualProjectPath = Path.Join(tempPath,
                Path.ChangeExtension(Path.GetFileNameWithoutExtension(projectPath), "vbp"));
            var isWhole = true;
            try { ZipFile.ExtractToDirectory(projectPath, tempPath); }
            catch (InvalidDataException) { isWhole = false; }
            // Both files can be renamed together. The project inside keeps the name that they were made with (#8648).
            if (isWhole && !File.Exists(actualProjectPath) && Directory.GetFiles(tempPath, "*.vbp") is [var only])
                actualProjectPath = only;

            // A copy or a download that broke off (#8648). Whoever starts a made program may never have heard of an archive.
            if (!isWhole || !File.Exists(actualProjectPath))
            {
                try { Directory.Delete(tempPath, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                return (null, given is null && program is not null
                    ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        App.ErrorString("Str.MakeProject.FileDamaged"), ShownName(program), ShownName(projectPath))
                    : $"{projectPath} is not a valid project");
            }

            projectPath = actualProjectPath;
        }

        // The IDE's own loader, so the made program has every form and module F5 had, read in the same code page (#1062).
        // It used to read the forms alone, into a list the run never saw, and no module at all.
        ProjectDefinition project;
        try
        {
            project = new ProjectLoader { IsForRun = true }.LoadAsync(projectPath, new NullErrorSink()).GetAwaiter().GetResult().Project;
        }
        catch (HexIDE.IDE.UnreadableProjectFileException unreadable)
        {
            return (null, unreadable.Message);
        }
        if (programFolder is not null)
            MadeProgramLaunch.SetProgramFolder(project, programFolder, hasPreviousInstance);
        if (!project.StartsAtSubMain && project.StartupForm == null)
            return (null, project.StartupFormName is { } missing
                ? $"No startup form found: {missing}"
                : HexIDE.Runtime.Interpreter.BasicInterpreter.NoStartupObject);
        return (project, null);
    }

    /// <summary>
    /// The full path of a project the runner is given. App.Path comes from it, and VB6's is always a full one, however the
    /// program was started. As it came, <c>Book.vbp</c> gave none at all, so the program read and wrote in the drive's root
    /// (#8804). A short name stays as it was typed, as in VB6
    /// (docs/vb6-fidelity-oracle/app-path-and-exename-under-f5-and-in-the-made-exe.md).
    /// </summary>
    public static string FullPath(string path)
    {
        var full = HexIDE.IO.LocalPath.FullPath(path);
        // "D:Book.vbp" is in drive D's current folder, which only the system knows.
        return Path.IsPathFullyQualified(full) ? full : Path.GetFullPath(full);
    }

    /// <summary>
    /// A file's name, fit to show in a message. Anyone can rename a program, so a control character or a line break reads as a
    /// space, and a character that shows nothing or reverses the text is left out, as in the names the IDE's questions show.
    /// </summary>
    internal static string ShownName(string path)
    {
        var shown = new System.Text.StringBuilder();
        foreach (var (rune, hidden) in HexIDE.Shared.HiddenText.Read(Path.GetFileName(path)))
        {
            if (System.Text.Rune.IsControl(rune) || System.Text.Rune.IsWhiteSpace(rune))
                shown.Append(' ');
            else if (!hidden)
                shown.Append(rune.ToString());
        }
        return shown.ToString();
    }

    private class NullErrorSink : IDeserializeErrorSink
    {
        public void LogError(string error)
        {
        }
    }

    private class CollectingErrorSink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = new();
        public void LogError(string error) => Errors.Add(error);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => BuildAvaloniaApp(null);

    internal static AppBuilder BuildAvaloniaApp(Func<string>? readDefaultFontFamily)
        => AppBuilder.Configure<App>()
            .UseDisplayBackend(logger: new Serilog.LoggerConfiguration()
                .WriteTo.Sink(new ConsoleLogSink()).CreateLogger(), readDefaultFontFamily: readDefaultFontFamily)
            .UseMessageBoxSounds()
            .LogToTrace();
            // No bundled font: the non-redistributable MS Sans Serif was removed. VB6 form text falls
            // back via VBFont.ToFontFamily (Liberation Sans, then the platform sans-serif).
}