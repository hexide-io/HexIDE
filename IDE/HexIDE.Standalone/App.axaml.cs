
using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Shared;

namespace HexIDE.Standalone;

public partial class App : Application
{
    private StandaloneRun? runner;

    public override void Initialize()
    {
        // The user's regional settings, as the IDE takes them (#777). This host pins no culture of its own, so the
        // thread's culture would give the same answer today; set explicitly, so the two hosts cannot drift apart.
        VbLocale.Default = System.Globalization.CultureInfo.CurrentCulture;
        HexIDE.Automation.WaylandToolTips.Initialize();
        AvaloniaXamlLoader.Load(this);
        ShowAsProgram(Program.Project, Environment.ProcessPath, OperatingSystem.IsMacOS());
    }

    /// <summary>
    /// Gives a Mac's menu bar the program's own title, <c>App.Title</c> as it starts, where it said "Avalonia Application" and offered
    /// "About Avalonia" (#8665). A VB6 program has its own About, in its own menu. One without a title goes by its file's name.
    /// </summary>
    public void ShowAsProgram(ProjectDefinition? project, string? program, bool isMacOS)
    {
        if (!isMacOS)
            return;
        Name = project is not null && AppInfo.FromProject(project).Title is { Length: > 0 } title ? title : NameOf(program);
        MacAppMenu.Set(this);
    }

    // Only .exe comes off: a program made elsewhere has no extension, and its name can hold a dot.
    private static string NameOf(string? program)
    {
        var name = program is null ? "" : Program.ShownName(program);
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    internal static string ErrorString(string key)
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("HexIDE.Standalone.ErrorStrings.json")!;
        using var pack = System.Text.Json.JsonDocument.Parse(stream);
        return pack.RootElement.GetProperty("strings").GetProperty(key).GetString()!;
    }

    /// <summary>The window that says why a program didn't start, named for the program, as its own message boxes are (#8319).</summary>
    public static Window StartErrorWindow(string error, string? program)
    {
        var box = new MessageBox { Text = error, Icon = MessageBoxIcon.Error, Buttons = MessageBoxButtons.Ok };
        var window = new Window
        {
            Title = NameOf(program),
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://HexIDE.Runtime/form.ico"))),
            Content = box,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false
        };
        box.AcceptRequest += _ => window.Close();
        return window;
    }

    private static Task ShowFatalError(Window window)
    {
        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show();
        return closed.Task;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Task? run = null;
            if (Program.Project != null)
            {
                // End exits the program, with code 0, as the exe vb6.exe makes does (#775). Posted, because End is
                // reached in the middle of a walk on this thread.
                BasicInterpreter.EndReached += _ => Dispatcher.UIThread.Post(() => desktop.Shutdown(0));
                // The program ends when its last form unloads, and Sub Main has returned where it starts there (#822). Not
                // through MainWindow: the lifetime would show a MainWindow as it starts, and the form is shown only once its
                // Load has run, which a MsgBox in Load can delay.
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                try
                {
                    // Every form with no Icon line uses the shared neutral window icon (#4187); own Icon and (None) stay as saved (#1594).
                    VBLoader.DefaultFormIcon = new WindowIcon(AssetLoader.Open(new Uri("avares://HexIDE.Runtime/form.ico")));
                    runner = new StandaloneRun(Program.Project, ShowFatalError, () => Environment.Exit(Environment.ExitCode), ErrorString)
                    {
                        CommandLine = Program.CommandLine
                    };
                    desktop.Exit += (_, _) => runner.Dispose();
                    // Windows shutting down or signing out, and Quit on a Mac. Shutdown(0) below doesn't raise it.
                    desktop.ShutdownRequested += (_, e) => e.Cancel |= !runner.MayEndNow();
                    run = runner.Run(default);
                    run.ContinueWith(_ => Dispatcher.UIThread.Post(() =>
                    {
                        if (!runner.IsReporting)
                            desktop.Shutdown(0);
                    }));
                }
                catch (Exception e)
                {
                    // A start that never became a run: no startup object, no usable Main, or a syntax error in a module.
                    Program.Error = e.Message;
                    run = null;
                }
            }
            if (run is null)
            {
                desktop.MainWindow = StartErrorWindow(Program.Error ?? "Unknown error", Environment.ProcessPath);
            }
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            throw new NotImplementedException();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
