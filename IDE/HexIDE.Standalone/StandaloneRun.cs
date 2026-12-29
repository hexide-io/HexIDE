using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using HexIDE.IDE;
using HexIDE.Runtime;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;

namespace HexIDE.Standalone;

/// <summary>The made program's fatal-error boundary, shared by startup and subsequent events (#757).</summary>
public sealed class StandaloneRun : IDisposable
{
    // A made program follows compiled VB6: its caller's handler catches a class's error
    // (docs/vb6-fidelity-oracle/an-unhandled-run-time-error.md, c1), regardless of the engine default.
    private readonly DebugController controller = new()
    {
        CanBreak = false,
        ErrorTrapping = ErrorTrapping.BreakOnUnhandledErrors
    };
    private readonly ProjectDefinition project;
    private readonly Action exit;
    private readonly Func<Window, Task> show;
    private readonly Func<string, string> text;

    private VBProgram? program;

    public bool IsReporting { get; private set; }

    /// <summary>
    /// The system wants the program to end: whether it may at once. If not, its forms are being asked, and it ends itself once
    /// none has refused (#8606). One that's showing the error it ended on has nothing left to ask.
    /// </summary>
    public bool MayEndNow() => IsReporting || program?.MayEndNow(HoldForUnload) != false;

    /// <summary>
    /// Whether the system waits for forms that have only Unload code. The first answer is always no, and the program ends itself once
    /// that code has run. Windows then goes on by itself. macOS calls the whole logout off at the first no (Apple's guide, "The Life
    /// Cycle of a Daemon"; not tried), so there only a form that may refuse holds it.
    /// </summary>
    public bool HoldForUnload { get; init; } = !OperatingSystem.IsMacOS();

    /// <summary>A made program's own command line, its <c>Command$</c>, or null to keep the project's Command32 (#6391).</summary>
    public string? CommandLine { get; init; }

    public StandaloneRun(ProjectDefinition project, Func<Window, Task> show, Action exit, Func<string, string> text)
    {
        this.project = project;
        this.show = show;
        this.exit = exit;
        this.text = text;
        controller.HaltHost = async error =>
        {
            await Report(error);
            return false;
        };
        VBWindowContext.RunTimeError += OnRuntimeError;
        VBWindowContext.CompileError += OnCompileError;
        VBWindowContext.Faulted += OnFault;
    }

    public async Task Run(CancellationToken token)
    {
        try
        {
            await VBLoader.RunMadeProgram(project, token, out _, controller, CommandLine, waitForForms: true,
                prepared => program = prepared);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await Report(e);
        }
    }

    private void OnRuntimeError(VBWindowContext context, VBRunTimeException e) => OnError(context, e);
    private void OnCompileError(VBWindowContext context, VBCompileErrorException e) => OnError(context, e);
    private void OnFault(VBWindowContext context, Exception e) => OnError(context, e);

    private void OnError(VBWindowContext context, Exception e)
    {
        if (ReferenceEquals(context.Program?.Interpreter.DebugController, controller))
            _ = Report(e);
    }

    private async Task Report(Exception error)
    {
        if (IsReporting)
            return;
        IsReporting = true;
        // Set the abort gate before showing the box: newcomers cannot run, and unwinding fires no Terminate.
        controller.Stop();
        // The exit after the box goes past every step that would close its files, and somebody may want the log while it's up. Its
        // connections end here as well.
        CloseAtEnd(byError: true);
        var message = error switch
        {
            VBRunTimeException or VBCompileErrorException => error.Message,
            // A control HexIDE leaves out by design isn't framed as something to come (#7025).
            ExcludedControlRefusal => string.Format(text("Str.ProjectRunner.NotRunByDesign"), error.Message),
            NotImplementedException => string.Format(text("Str.ProjectRunner.NotImplementedYet"), error.Message),
            _ => new VBRunTimeException(VBStandardError.InternalError).Message
                 + $"\n\n{error.GetType().FullName}: {error.Message}"
        };
        var box = new MessageBox { Text = message, Buttons = MessageBoxButtons.Ok, Icon = MessageBoxIcon.Warning };
        var window = new Window
        {
            Title = project.Name,
            Content = box,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false
        };
        box.AcceptRequest += _ => window.Close();
        await show(window);
        // The process exit deliberately bypasses Avalonia's window closing and the program's unload lifecycle.
        exit();
    }

    /// <summary>
    /// The process is ending. One the system ends with nothing to ask gets here with its run still going, so the files and
    /// connections it has open close here, or the last of what it printed to them never reaches the disk.
    /// </summary>
    public void Dispose()
    {
        VBWindowContext.RunTimeError -= OnRuntimeError;
        VBWindowContext.CompileError -= OnCompileError;
        VBWindowContext.Faulted -= OnFault;
        controller.Stop();
        CloseAtEnd();
    }

    private void CloseAtEnd(bool byError = false)
    {
        try
        {
            program?.Interpreter.BuiltIns.CloseAtEnd(byError);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The disk refused the last of what the program printed. It's over, so there's no handler of its own to tell.
        }
    }
}
