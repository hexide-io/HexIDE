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
        if (args is not ([_, _] or [_, _, "--command", _]))
            return Report(3, "load: usage: HexIDE.Standalone --headless <project.vbp> [--command <text>]");

        var projectPath = args[1];
        var sink = new LoadErrorSink();
        ProjectDefinition project;
        try
        {
            projectPath = Path.GetFullPath(projectPath);
            project = new ProjectLoader().LoadAsync(projectPath, sink).GetAwaiter().GetResult().Project;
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
        if (!project.StartsAtSubMain)
            return project.StartupFormName is { Length: > 0 } startup && !startup.Equals("(None)", StringComparison.OrdinalIgnoreCase)
                ? Report(4, $"window: startup form {startup}")
                : Report(2, $"compile: {BasicInterpreter.NoStartupObject}");

        try
        {
            return UiThread.Run(() => RunProject(project, args.Length == 4 ? args[3] : null));
        }
        catch (Exception e)
        {
            return Report(e);
        }
    }

    private static int RunProject(ProjectDefinition project, string? commandLine)
    {
        AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true })
            .SetupWithoutStarting();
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

    private static int Report(Exception error) => error switch
    {
        VBRunTimeException runtime => Report(1, FormattableString.Invariant($"run-time {runtime.Error.ErrNo}: {runtime.Error.Description}")),
        VBCompileErrorException compile => Report(2, $"compile: {WithoutHeading(compile.Message)}"),
        _ => Report(5, $"internal: {error.GetType().Name}: {error.Message}")
    };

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
    }
}
