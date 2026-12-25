using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Simple;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Platform;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.Corpus;

internal sealed record DeferredProcedure(string Module, string Member, int DeclarationLine, int? ErrorLine, string Message);

internal sealed partial record SmokeStage(string Status, string? Detail = null)
{
    public IReadOnlyList<DeferredProcedure>? Deferred { get; init; }
    public SmokeStage? MadeProgram { get; init; }

    /// <summary>
    /// Where the error in <see cref="Detail"/> stopped the program, as <c>module Module1, procedure Main, line 4</c>, or
    /// <c>not known</c> (#6609). Null when no error was reported. Its own field, so <see cref="Detail"/> reads as it did.
    /// </summary>
    public string? At { get; init; }

    /// <summary>
    /// Whether the startup form's own window had opened when the run ended by itself: at an error or at its end. Null for a program
    /// that starts at Sub Main, one whose startup form is an MDI child, which has no window of its own, and a run that was stopped.
    /// </summary>
    public bool? StartupFormShown { get; init; }

    public bool Failed => Status is "crashed" or "ran with deferrals";

    public static SmokeStage FromException(Exception exception, IReadOnlySet<string>? declared = null,
        IReadOnlySet<string>? libraries = null) =>
        (exception is NotImplementedException
        // Two evidence projects under corpus/member-attributes keep a Public Const in a class, which vb6.exe's
        // IDE saves and its compiler refuses (#3335, #3350). Refusing them is the right answer, not a crash.
        || exception is VBCompileErrorException && exception.Message.Contains(PrePass.PublicMemberOfObjectModule)
        // Calls to visible Declares now give the NotImplementedException refusal (#7132). NeonAurora's Form_Load makes
        // one, which the longer startup watch of #4774 reaches. A same-named Declare outside the caller's scope can
        // still give "Sub or Function not defined" and reach the existing name-based classification.
        || exception is VBSubOrFunctionNotDefinedException && declared is not null
            && NotDefinedName().Match(exception.Message) is { Success: true } name && declared.Contains(name.Groups[1].Value)
        // Off Windows the same call raises 53, "File not found: " plus its Lib string, as VBA on a Mac does (#4820).
        // Untrapped, it ends the program there too. Only a library the project itself declares counts: a 53 from
        // Open, or one naming any other file, is still a crash.
        || exception is VBRunTimeException { Error.ErrNo: 53 } missing && libraries is not null
            && missing.Error.Description.StartsWith(MissingLibrary, StringComparison.Ordinal)
            && libraries.Contains(missing.Error.Description[MissingLibrary.Length..])
        ? new SmokeStage("refused", exception.Message) : new SmokeStage("crashed", exception.ToString()))
            with { At = ErrorPlace.Describe(exception) };

    private const string MissingLibrary = "File not found: ";

    /// <summary>The procedures a project's code Declares from a DLL, by name, whatever their case (#4774).</summary>
    public static IReadOnlySet<string> DeclaredProcedures(IEnumerable<string> code) => code
        .SelectMany(text => DeclareStatement().Matches(text).Select(match => match.Groups[1].Value))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The Lib strings a project's code Declares, as written (#4820). One on a continuation line below its
    /// Declare is missed, so its 53 reads as a crash rather than passing unnoticed.</summary>
    public static IReadOnlySet<string> DeclaredLibraries(IEnumerable<string> code) => code
        .SelectMany(text => DeclareStatement().Matches(text).Where(match => match.Groups[2].Success)
            .Select(match => match.Groups[2].Value.Replace("\"\"", "\"")))
        .ToHashSet(StringComparer.Ordinal);

    [System.Text.RegularExpressions.GeneratedRegex(@"Sub or Function not defined \(([^()]+)\)")]
    private static partial System.Text.RegularExpressions.Regex NotDefinedName();

    [System.Text.RegularExpressions.GeneratedRegex(
        @"^[ \t]*(?:(?:Public|Private)[ \t]+)?Declare[ \t]+(?:PtrSafe[ \t]+)?(?:Sub|Function)[ \t]+([A-Za-z][A-Za-z0-9_]*)"
        + @"(?:[$%&!#@^]?[ \t]+Lib[ \t]+""((?:[^""]|"""")*)"")?",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline)]
    private static partial System.Text.RegularExpressions.Regex DeclareStatement();
}

internal sealed class SmokeStageRecorder(string output)
{
    private readonly object gate = new();
    private bool recorded;

    public void Record(SmokeStage stage)
    {
        lock (gate)
        {
            if (recorded) return; // The first fault wins; later reports describe its aftermath (#3019).
            AtomicFileWriter.WriteAllText(output, JsonSerializer.Serialize(stage));
            recorded = true;
        }
    }
}

internal static class ProjectSmokeRunner
{
    internal const int StartupSeconds = 3;
    internal const int ShowSeconds = 30;
    internal const int TimerSeconds = 30;

    internal static Action<Process> KillWorker { get; set; } = static process =>
    {
        if (!process.HasExited)
            process.Kill(entireProcessTree: true);
    };

    internal static Action<string> DeleteMarker { get; set; } = File.Delete;

    // The worker's marker files beside the result, each written once (#4774): the startup is a form; its window opened; a
    // Timer armed; a Timer event finished; Sub Main entered (#4863).
    internal const string StartupFormMarker = ".form";
    internal const string LoadedMarker = ".loaded";
    internal const string ShownMarker = ".shown";
    internal const string ArmedMarker = ".armed";
    internal const string TickedMarker = ".ticked";
    internal const string MainMarker = ".main";
    internal const string DeferredMarker = ".deferred";

    internal sealed class PreparationBudget
    {
        private TimeSpan? entered;

        public string? Timeout(bool started, TimeSpan elapsed)
        {
            if (started) entered ??= elapsed;
            if (entered is { } began)
                return elapsed - began >= TimeSpan.FromSeconds(60)
                    ? "Startup worker did not become ready within 60 seconds of entering the worker." : null;
            // Host startup is separate from project preparation, but must still be bounded (#2934).
            return elapsed >= TimeSpan.FromSeconds(300)
                ? "Test host did not enter the startup worker within 300 seconds." : null;
        }
    }

    internal static async Task<SmokeStage> ReadResult(string result, Func<string, string>? read = null)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try { return JsonSerializer.Deserialize<SmokeStage>((read ?? File.ReadAllText)(result))!; }
            catch (IOException) when (clock.Elapsed < TimeSpan.FromSeconds(2))
            {
                await Task.Delay(20, CancellationToken.None);
            }
        }
    }

    public static async Task<SmokeStage> RunCorpus(string project, int startupSeconds, int showSeconds, int timerSeconds)
    {
        var run = await Run(project, startupSeconds, showSeconds, timerSeconds);
        if (run.Deferred is not { Count: > 0 })
            return run;
        var made = await Run(project, startupSeconds, showSeconds, timerSeconds, madeProgram: true);
        return run with { MadeProgram = made };
    }

    // A separate process bounds even a synchronous infinite loop in a startup event.
    public static async Task<SmokeStage> Run(string project, int startupSeconds = StartupSeconds, int showSeconds = ShowSeconds,
        int timerSeconds = TimerSeconds, int preparationDelayMilliseconds = 0, int cleanupSeconds = 10, bool madeProgram = false)
    {
        var result = project + (madeProgram ? ".made" : "") + ".smoke-result.json";
        var ready = result + ".ready";
        var started = result + ".started";
        var form = result + StartupFormMarker;
        var loaded = result + LoadedMarker;
        var shown = result + ShownMarker;
        var armed = result + ArmedMarker;
        var ticked = result + TickedMarker;
        var main = result + MainMarker;
        var deferredMarker = result + DeferredMarker;
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(project)!
        };
        start.ArgumentList.Add(typeof(ProjectSmokeWorker).Assembly.Location);
        start.ArgumentList.Add("-method");
        start.ArgumentList.Add($"{typeof(ProjectSmokeWorker).FullName}.{nameof(ProjectSmokeWorker.Startup_worker)}");
        start.Environment["HEXIDE_SMOKE_PROJECT"] = project;
        start.Environment["HEXIDE_SMOKE_RESULT"] = result;
        start.Environment["HEXIDE_SMOKE_MADE_PROGRAM"] = madeProgram ? "1" : "0";
        start.Environment["HEXIDE_SMOKE_PREPARATION_DELAY"] = preparationDelayMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var process = Process.Start(start)!;
        using var standardOutput = process.StandardOutput;
        using var standardError = process.StandardError;
        using var cleanupDeadline = new CancellationTokenSource();
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var output = Task.WhenAll(ReadOutput(standardOutput, stdout, cleanupDeadline.Token),
            ReadOutput(standardError, stderr, cleanupDeadline.Token));
        var cleanupNotes = new List<string>();
        IReadOnlyList<DeferredProcedure>? deferred = null;
        SmokeStage? stage;
        try
        {
            stage = await Watch();
        }
        finally
        {
            try
            {
                try { KillWorker(process); }
                catch (InvalidOperationException) when (process.HasExited) { }
                catch (Exception exception)
                {
                    cleanupNotes.Add($"Could not end all processes in the worker's process tree. {exception.Message}");
                }

                cleanupDeadline.CancelAfter(TimeSpan.FromSeconds(cleanupSeconds));
                try
                {
                    await Task.WhenAll(process.WaitForExitAsync(cleanupDeadline.Token), output).WaitAsync(cleanupDeadline.Token);
                }
                catch (OperationCanceledException) when (cleanupDeadline.IsCancellationRequested)
                {
                    if (!process.HasExited)
                        cleanupNotes.Add($"The worker was still running after {cleanupSeconds} seconds of cleanup.");
                    if (!output.IsCompletedSuccessfully)
                        cleanupNotes.Add($"The worker's output was still open after {cleanupSeconds} seconds of cleanup.");
                    // A read left running ends when its reader is disposed below, perhaps with an exception: observe it, so
                    // it isn't left as one more faulted task nothing reads (#4833).
                    _ = output.ContinueWith(static task => _ = task.Exception, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                }
                catch (Exception exception)
                {
                    cleanupNotes.Add($"Could not finish waiting for the worker. {exception.Message}");
                }

                // A Windows read handle can prevent the worker's atomic replace while it is still running.
                if (process.HasExited && File.Exists(deferredMarker))
                    deferred = JsonSerializer.Deserialize<DeferredProcedure[]>(HexIDE.IO.RegularFile.ReadAllText(deferredMarker));
            }
            finally
            {
                var retryBudget = TimeSpan.FromSeconds(2);
                var retryDelay = TimeSpan.FromMilliseconds(20);
                var deleteClock = Stopwatch.StartNew();
                foreach (var marker in new[] { result, ready, started, form, loaded, shown, armed, ticked, main, deferredMarker })
                {
                    while (true)
                    {
                        try
                        {
                            DeleteMarker(marker);
                            break;
                        }
                        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                        {
                            if (deleteClock.Elapsed + retryDelay < retryBudget)
                            {
                                await Task.Delay(retryDelay, CancellationToken.None);
                                if (deleteClock.Elapsed < retryBudget)
                                    continue;
                            }
                            cleanupNotes.Add($"Could not delete {Path.GetFileName(marker)}. {exception.Message}");
                            break;
                        }
                    }
                }
            }
        }

        if (stage is null)
        {
            var capturedOut = CapturedOutput(stdout);
            var capturedError = CapturedOutput(stderr);
            stage = new("crashed", $"Startup worker exited {process.ExitCode}: "
                + (capturedOut.Length == 0 && capturedError.Length == 0
                    ? "no output was read." : capturedOut + "\n" + capturedError));
        }
        if (deferred is { Count: > 0 })
        {
            stage = stage with { Deferred = deferred };
            if (stage.Status != "crashed")
                stage = stage with
                {
                    Status = "ran with deferrals",
                    Detail = stage.Status + (string.IsNullOrEmpty(stage.Detail) ? "" : "; " + stage.Detail)
                };
        }
        if (cleanupNotes.Count == 0)
            return stage;
        if (!string.IsNullOrEmpty(stage.Detail))
            cleanupNotes.Insert(0, stage.Detail);
        return stage with { Detail = string.Join(" ", cleanupNotes) };

        async Task<SmokeStage?> Watch()
        {
            var clock = Stopwatch.StartNew();
            var budget = new PreparationBudget();
            while (!process.HasExited && !File.Exists(ready) && !File.Exists(result))
            {
                if (budget.Timeout(File.Exists(started), clock.Elapsed) is { } timeout)
                    return new("crashed", timeout);
                await Task.Delay(20, CancellationToken.None);
            }
            clock.Restart();
            bool Ended() => process.HasExited || File.Exists(result);
            // A startup form is watched from when its window opens. Building it and running its Load can take longer
            // than the window on a cold runner, and a Timer that Load sets going arms only then (#4774). A Load that
            // never ends is given up on at showSeconds, and reported as did not show (#6532).
            // #6803 reports that timeout as still loading when the worker has yet to mark the end of startup.
            if (File.Exists(form))
            {
                while (!Ended() && !File.Exists(shown) && clock.Elapsed < TimeSpan.FromSeconds(showSeconds))
                    await Task.Delay(20, CancellationToken.None);
                if (File.Exists(shown))
                    clock.Restart();
                else if (!Ended())
                {
                    var loadFinished = File.Exists(loaded);
                    return new(loadFinished ? "did not show" : "still loading", Watched(loadFinished));
                }
            }
            else
            {
                // Parsing, the pre-pass and module declarations do not spend Sub Main's window (#4863).
                while (!Ended() && !File.Exists(main) && clock.Elapsed < TimeSpan.FromSeconds(showSeconds))
                    await Task.Delay(20, CancellationToken.None);
                if (File.Exists(main))
                    clock.Restart();
                else if (!Ended())
                    return new("Sub Main did not start", Watched());
            }
            while (!Ended() && clock.Elapsed < TimeSpan.FromSeconds(startupSeconds))
                await Task.Delay(20, CancellationToken.None);
            // An armed Timer is waited for until one of its events has finished, so an error in its handler is seen
            // whenever its first tick comes, not only when it comes inside the window (#4774).
            if (!Ended() && File.Exists(armed))
            {
                while (!Ended() && !File.Exists(ticked) && clock.Elapsed < TimeSpan.FromSeconds(timerSeconds))
                    await Task.Delay(20, CancellationToken.None);
                if (!Ended() && !File.Exists(ticked))
                    return new("timer did not fire", Watched());
            }
            if (File.Exists(result))
                return await ReadResult(result);
            // An exit without a result is a crash. Its detail uses the output collected during the bounded cleanup.
            return process.HasExited ? null : new("ran to the time limit", Watched());

            // What the waits saw, so a run that reached its limit says how far startup got.
            string? Watched(bool? loadFinished = null)
            {
                var seen = new[]
                {
                    !File.Exists(form) ? null : loadFinished switch
                    {
                        true => $"the startup form did not show within {showSeconds} seconds",
                        false => $"the startup form was still loading after {showSeconds} seconds: "
                            + "its declarations, Initialize or Load hadn't finished",
                        null => "the startup form showed"
                    },
                    File.Exists(form) ? null : File.Exists(main) ? "Sub Main started"
                        : $"Sub Main did not start within {showSeconds} seconds",
                    File.Exists(armed) ? "a Timer armed" : null,
                    File.Exists(armed) && !File.Exists(ticked)
                        ? $"none of its events finished within {timerSeconds} seconds of the form showing" : null,
                    File.Exists(ticked) ? "a Timer event finished" : null,
                }.OfType<string>().ToArray();
                return seen.Length == 0 ? null : string.Join("; ", seen) + ".";
            }
        }

        // Keep the chunks read so far even when a surviving process prevents EOF.
        static async Task ReadOutput(StreamReader reader, StringBuilder captured, CancellationToken token)
        {
            var buffer = new char[4096];
            int count;
            while ((count = await reader.ReadAsync(buffer, token)) != 0)
                lock (captured)
                    captured.Append(buffer, 0, count);
        }

        static string CapturedOutput(StringBuilder captured)
        {
            lock (captured)
                return captured.ToString();
        }
    }
}

/// <summary>
/// The runner's worker runs a corpus startup only in a process the runner started with
/// <c>HEXIDE_SMOKE_PROJECT</c> set, returning at once and passing everywhere else.
/// A project that compiles this file discovers its own copy, and that project's runner starts that copy.
/// </summary>
public class ProjectSmokeWorker
{
    [AvaloniaFact]
    public async Task Startup_worker()
    {
        var path = Environment.GetEnvironmentVariable("HEXIDE_SMOKE_PROJECT");
        if (path is null) return; // Only the isolated invocation runs a corpus startup.
        var output = Environment.GetEnvironmentVariable("HEXIDE_SMOKE_RESULT")!;
        var madeProgram = Environment.GetEnvironmentVariable("HEXIDE_SMOKE_MADE_PROGRAM") == "1";
        File.WriteAllText(output + ".started", "started");
        // Match the Standalone host's theme and runtime control resources.
        Application.Current!.Styles.Add(new SimpleTheme());
        VBLoader.DefaultFormIcon = new WindowIcon(AssetLoader.Open(new Uri("avares://HexIDE.Runtime/form.ico")));
        foreach (var dictionary in new[] { "SystemColors.axaml", "VBLabel.axaml", "Resources.axaml" })
            Application.Current.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://HexIDE.Standalone/"))
            {
                Source = new Uri("avares://HexIDE.Runtime/BuiltinControls/" + dictionary)
            });
        var recorder = new SmokeStageRecorder(output);
        // Judged here and not from the markers: any form's window writes the shown one, and it can come after the error.
        bool? startupShown = null;
        var startupName = "";
        void Record(SmokeStage stage) => recorder.Record(stage with { StartupFormShown = startupShown });
        IReadOnlySet<string> declared = new HashSet<string>();
        IReadOnlySet<string> libraries = new HashSet<string>();
        void Fault(VBWindowContext _, Exception exception) => Record(SmokeStage.FromException(exception, declared, libraries));
        void RuntimeFault(VBWindowContext context, VBRunTimeException exception) => Fault(context, exception);
        void CompileFault(VBWindowContext context, VBCompileErrorException exception) => Fault(context, exception);
        VBWindowContext.Faulted += Fault;
        VBWindowContext.RunTimeError += RuntimeFault;
        VBWindowContext.CompileError += CompileFault;
        // Each marker once, for the runner's waits (#4774).
        var marked = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        void Mark(string marker)
        {
            if (marked.TryAdd(marker, true))
                File.WriteAllText(output + marker, marker);
        }
        // A Timer with no handler for its event raises nothing that could finish, so it isn't waited for.
        void Armed(VBTimer timer)
        {
            if (ControlEvents.Handlers(timer, timer.FindLogicalAncestorOfType<IModuleExecutionRoot>(),
                    TimerComponentClass.TimerEvent.Name).Any(handler => handler.Root.Handles(handler.Name)))
                Mark(ProjectSmokeRunner.ArmedMarker);
        }
        void Ticked(VBWindowContext _) => Mark(ProjectSmokeRunner.TickedMarker);
        void FormFinished(VBWindowContext _) => Mark(ProjectSmokeRunner.LoadedMarker);
        void MainStarted() => Mark(ProjectSmokeRunner.MainMarker);
        var deferred = new List<DeferredProcedure>();
        void ProcedureDeferred(string module, string member, int declarationLine, int? errorLine, string message)
        {
            deferred.Add(new(module, member, declarationLine, errorLine, message));
            AtomicFileWriter.WriteAllText(output + ProjectSmokeRunner.DeferredMarker, JsonSerializer.Serialize(deferred));
        }
        BasicInterpreter.StartupSubMainStarted += MainStarted;
        BasicInterpreter.ProcedureDeferred += ProcedureDeferred;
        VBWindowContext.StartupFormFinished += FormFinished;
        VBTimer.Armed += Armed;
        VBWindowContext.TimerEventFinished += Ticked;
        using var dialogs = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            if (window is VBFormRuntime form)
            {
                Mark(ProjectSmokeRunner.ShownMarker);
                if (startupShown is false && startupName.Equals(form.Context.FormDefinition?.Name, StringComparison.OrdinalIgnoreCase))
                    startupShown = true;
            }
            Dispatcher.UIThread.Post(() =>
            {
                var button = window.Content switch
                {
                    MessageBox box => box.GetLogicalDescendants().OfType<Button>().FirstOrDefault(),
                    InputBox box => box.FindControl<Button>("PART_Ok"),
                    _ => null
                };
                button?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }, DispatcherPriority.Background);
        });
        try
        {
            var project = (await new ProjectLoader().LoadAsync(path, new Sink())).Project;
            var code = project.Modules.Select(module => module.Code).Concat(project.Forms.Select(form => form.Code)).ToList();
            declared = SmokeStage.DeclaredProcedures(code);
            libraries = SmokeStage.DeclaredLibraries(code);
            if (!project.StartsAtSubMain && project.StartupForm is null
                && project.StartupFormName is null or "(None)")
                throw new NotImplementedException("Project has no startup path to run.");
            if (!project.StartsAtSubMain)
                Mark(ProjectSmokeRunner.StartupFormMarker);
            if (!project.StartsAtSubMain && project.StartupForm is { } startup && !HexIDE.Runtime.AvaloniaInterop.MenuMembers.IsMdiChild(startup))
                (startupShown, startupName) = (false, startup.Name);
            File.WriteAllText(output + ".ready", "ready");
            if (int.TryParse(Environment.GetEnvironmentVariable("HEXIDE_SMOKE_PREPARATION_DELAY"), out var delay))
                Thread.Sleep(delay); // Stand in for a cold parse, after ready (#4863); test worker only.
            var token = TestContext.Current.CancellationToken;
            if (madeProgram)
            {
                // This is the entry point used by HexIDE.Standalone.App.
                await VBLoader.RunMadeProgram(project, token, out _);
            }
            else
                await VBLoader.RunAtF5ForCorpus(project, token, out _);
            Record(new("ran to completion"));
        }
        catch (Exception exception)
        {
            Record(SmokeStage.FromException(exception, declared, libraries));
        }
        finally
        {
            VBWindowContext.Faulted -= Fault;
            VBWindowContext.RunTimeError -= RuntimeFault;
            VBWindowContext.CompileError -= CompileFault;
            BasicInterpreter.StartupSubMainStarted -= MainStarted;
            BasicInterpreter.ProcedureDeferred -= ProcedureDeferred;
            VBWindowContext.StartupFormFinished -= FormFinished;
            VBTimer.Armed -= Armed;
            VBWindowContext.TimerEventFinished -= Ticked;
        }
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }
}
