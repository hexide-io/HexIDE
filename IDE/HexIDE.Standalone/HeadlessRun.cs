using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Platform;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Standalone;

internal static class HeadlessRun
{
    internal static int Run(string[] args)
    {
        if (Options(args) is not { } options)
            return Report(3, "load: usage: HexIDE.Standalone --headless <project.vbp> [--command <text>] [--allow-downloaded]");
        var (commandLine, allowDownloaded) = options;

        var projectPath = args[1];
        var sink = new LoadErrorSink();
        ProjectDefinition project;
        try
        {
            projectPath = Program.FullPath(projectPath);
            project = new ProjectLoader { IsForRun = true }.LoadAsync(projectPath, sink).GetAwaiter().GetResult().Project;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Report(3, $"load: file not found: {projectPath}");
        }
        catch (Exception e)
        {
            return Report(3, $"load: {e.Message}");
        }

        if (sink.Error is { } loadError)
            return Report(3, $"load: {loadError}");
        // Before anything of the program's runs, startup form included: the IDE would ask about these files, and a headless
        // run can't ask (#7015).
        if (!allowDownloaded)
        {
            var downloaded = HexIDE.IO.ProjectCodeFiles.Downloaded(project, HexIDE.IO.DownloadMark.IsDownloaded);
            if (downloaded.Count > 0)
                return Report(6, $"trust: code from outside this computer: {string.Join(", ", downloaded)}; "
                    + $"run with {Program.AllowDownloaded} to run it anyway");
        }
        if (!project.StartsAtSubMain)
            return project.StartupFormName is { Length: > 0 } startup && !startup.Equals("(None)", StringComparison.OrdinalIgnoreCase)
                ? Report(4, $"window: startup form {startup}")
                : Report(new VBCompileErrorException(BasicInterpreter.NoStartupObject));

        try
        {
            return UiThread.Run(() => RunProject(project, commandLine));
        }
        catch (Exception e)
        {
            return Report(e);
        }
    }

    // `--headless <project.vbp>`, then `--command <text>` and `--allow-downloaded`, each at most once, in either order. Null
    // for anything else.
    private static (string? CommandLine, bool AllowDownloaded)? Options(string[] args)
    {
        if (args is not ["--headless", _, ..])
            return null;
        string? commandLine = null;
        var allowDownloaded = false;
        for (var i = 2; i < args.Length; i++)
        {
            if (args[i] == "--command" && commandLine is null && i + 1 < args.Length)
                commandLine = args[++i];
            else if (args[i] == Program.AllowDownloaded && !allowDownloaded)
                allowDownloaded = true;
            else
                return null;
        }
        return (commandLine, allowDownloaded);
    }

    private static int RunProject(ProjectDefinition project, string? commandLine)
    {
        // Avalonia's stand-in for drawing reads every picture as one pixel (#8123), so it's only for a machine where Skia doesn't load.
        // That's Linux without libfontconfig1, and this mode is for machines with nothing on them. Asked of the loader: a SkiaSharp
        // object that failed to construct ends the process when it's finalized.
        var draws = System.Runtime.InteropServices.NativeLibrary.TryLoad("libSkiaSharp", typeof(SkiaSharp.SKBitmap).Assembly, null, out _);
        PanelPicture.SkiaMissing = !draws;
        // This run's stderr holds only how the program ended, so there is no log to write to.
        if (draws) HexIDE.Startup.OwnHarfBuzz.LoadFirst(null);
        var app = AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = !draws });
        (draws ? app.UseSkia() : app).SetupWithoutStarting();
        VBLoader.DefaultFormIcon = new WindowIcon(AssetLoader.Open(new Uri("avares://HexIDE.Runtime/form.ico")));
        var controller = new DebugController
        {
            CanBreak = false,
            ErrorTrapping = ErrorTrapping.BreakOnUnhandledErrors
        };

        // These events belong to the only program in this process. Exit at the event so a dialog never waits
        // for an answer and a fatal error in a form event cannot resume the caller.
        VBWindowContext.RunTimeError += (_, error) => Environment.Exit(Report(error));
        VBWindowContext.CompileError += (_, error) => Environment.Exit(Report(error));
        VBWindowContext.Faulted += (_, error) => Environment.Exit(Report(error));
        BasicInterpreter.EndReached += _ => Environment.Exit(0);
        using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            var what = window.Content switch
            {
                MessageBox => "MsgBox",
                InputBox => "InputBox",
                _ when window is VBFormRuntime form => form.Context.FormDefinition?.Name ?? "form",
                _ => window.GetType().Name
            };
            Environment.Exit(Report(4, $"window: {what}"));
        });

        var frame = new DispatcherFrame();
        var exitCode = 0;
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                await VBLoader.RunMadeProgram(project, default, out _, controller, commandLine, waitForForms: false);
            }
            catch (Exception e)
            {
                exitCode = Report(e);
            }
            finally
            {
                frame.Continue = false;
            }
        });
        Dispatcher.UIThread.PushFrame(frame);
        return exitCode;
    }

    // What stopped the program, then where, on a line of its own (#6609).
    private static int Report(Exception error)
    {
        var exitCode = error switch
        {
            VBRunTimeException runtime => Report(1, FormattableString.Invariant($"run-time {runtime.Error.ErrNo}: {runtime.Error.Description}")),
            VBCompileErrorException compile => Report(2, $"compile: {WithoutHeading(compile.Message)}"),
            _ => Report(5, $"internal: {error.GetType().Name}: {error.Message}")
        };
        return Report(exitCode, "at: " + ErrorPlace.Describe(error));
    }

    // A compile error's message starts with the heading VB6's box shows; the line keeps what follows it, when it's there.
    private static string WithoutHeading(string message)
    {
        const string heading = "Compile error:\n\n";
        return message.StartsWith(heading, StringComparison.Ordinal) ? message[heading.Length..] : message;
    }

    private static int Report(int exitCode, string diagnostic)
    {
        Console.Error.WriteLine(diagnostic.ReplaceLineEndings(" "));
        Console.Error.Flush();
        return exitCode;
    }

    private sealed class LoadErrorSink : IDeserializeErrorSink
    {
        internal string? Error { get; private set; }

        public void LogError(string error) => Error ??= error;

        public void LogError(string key, string fallback, params object[] arguments)
        {
            var message = string.Format(fallback, arguments);
            if (key is RepeatedControlNames.OmittedDiagnostic or RepeatedControlNames.RetainedDiagnostic)
                Console.Error.WriteLine($"load warning: {message.ReplaceLineEndings(" ")}");
            else
                LogError(message);
        }
    }
}
