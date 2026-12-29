using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using HexIDE.Conversations;
using HexIDE.Dap;
using HexIDE.Lsp;
using HexIDE.Localization;

namespace HexIDE.Debugging;

public sealed record ExternalVariable(string Name, string Value, string Type, int Reference);
// Immediate receives Output events separately; automation also needs their text in its reply.
public sealed record ExternalEvaluation(string Text, bool Expired = false, string? Error = null, string PrintedOutput = "");

/// <summary>One external run. Public state and events belong to the UI thread; wire reads never block it.</summary>
public sealed partial class ExternalDebugService(ConversationLog capture, ILocalizationService? localization = null, IBreakpointService? breakpoints = null)
{
    /// <summary>What a launch file's start asks (#1209). None in a service made without one, which only a test makes, and then no
    /// launch file starts through <see cref="StartFromFileAsync"/>.</summary>
    internal IDebugLaunchGate? Gate { get; init; }

    private DapSession? session;
    private CancellationTokenSource? cancellation;
    private Task? stopping;
    private long endStarted;
    private bool resumePending;
    // The program was to stop where its code begins, and hasn't stopped yet (#8927).
    private bool awaitsFirstStop;
    private long inspectionVersion;
    private long selectionVersion;
    public bool HasSessionResult { get; private set; }
    internal void ClearSessionResult() => HasSessionResult = false;
    public bool IsActive { get; private set; }
    public bool IsBusy { get; private set; }
    public bool IsEvaluating { get; private set; }
    public bool CanEvaluate => IsActive && !IsEvaluating && !IsBusy && Stop is { } stop &&
        IsCurrent(stop) && SelectedFrame is not null;
    public DapSessionState State { get; private set; } = DapSessionState.Ended;
    internal string? SessionFaultMessage => session?.Snapshot.Failure?.Message;

    /// <summary>Where the session itself is stopped, which <see cref="Stop"/> follows once the UI thread gets to it.</summary>
    internal DapStop? SessionStop => session?.Snapshot.Stop;
    public DapStop? Stop { get; private set; }
    public int? ThreadId { get; private set; }
    public IReadOnlyList<JsonElement> Frames { get; private set; } = [];
    public JsonElement? SelectedFrame { get; private set; }
    public IReadOnlyList<ExternalVariable> Variables { get; private set; } = [];
    public LanguageServerConnection? Connection { get; private set; }
    public event Action? Changed;
    public event Action<string>? Output;

    /// <summary>
    /// <see cref="Output"/> has the session's first line about something that was asked of the debugger and isn't happening. Nobody
    /// would look for it there, so it's time to show Immediate.
    /// </summary>
    public event Action? Noticed;
    private bool noticed;

    private void SayIgnored(string line)
    {
        Output?.Invoke(line + "\n");
        if (noticed) return;
        noticed = true;
        Noticed?.Invoke();
    }

    public event Action<string>? Failed;

    internal Action<DapSession>? BeforeStartupThreads { get; set; }

    public bool IsCurrent(DapStop stop) => session?.IsCurrent(stop) == true;
    public long WatchVersion => inspectionVersion;

    public bool SupportsSetNextStatement => session?.Supports("supportsGotoTargetsRequest") == true;

    public bool CanEvaluateHover => CanEvaluate && session?.Supports("supportsEvaluateForHovers") == true;

    /// <summary>Returns no tip when the selected inspection has changed or the adapter refuses the name.</summary>
    public async Task<string?> EvaluateHoverAsync(string expression, CancellationToken token = default)
    {
        if (!CanEvaluateHover || session is not { } current || Stop is not { } stop || SelectedFrame is not { } frame)
            return null;
        var version = inspectionVersion;
        var selection = selectionVersion;
        bool IsSelected() => session == current && current.IsCurrent(stop) &&
            version == inspectionVersion && selection == selectionVersion && CanEvaluateHover;
        try
        {
            var reply = await current.EvaluateHoverAsync(stop, frame.GetProperty("id").GetInt32(), expression, token);
            if (token.IsCancellationRequested || !IsSelected())
                return null;
            return reply.Body!.Value.GetProperty("result").GetString();
        }
        catch (DapRequestException) { return null; }
        catch (InvalidOperationException) when (!IsSelected()) { return null; }
    }

    public async Task<ExternalVariable> EvaluateWatchAsync(DapStop stop, int frameId, string expression)
    {
        var current = session ?? throw new InvalidOperationException("No external debug session.");
        var version = selectionVersion;
        bool IsSelected() => session == current && current.IsCurrent(stop) && selectionVersion == version &&
            SelectedFrame?.GetProperty("id").GetInt32() == frameId;
        if (!IsSelected() || !CanEvaluate) throw new InvalidOperationException("No stopped external frame is available for evaluation.");
        var reply = await current.EvaluateWatchAsync(stop, frameId, expression);
        if (!IsSelected()) throw new InvalidOperationException("This watch belongs to an expired frame.");
        var body = reply.Body!.Value;
        return new(expression, body.GetProperty("result").GetString() ?? "",
            body.TryGetProperty("type", out var type) ? type.GetString() ?? "" : "",
            body.GetProperty("variablesReference").GetInt32());
    }

    public (string Uri, int Line)? CurrentLocation => Stop is not null && Frames.Count > 0 ? Location(Frames[0]) : null;
    public (string Uri, int Line)? SelectedLocation => SelectedFrame is { } frame ? Location(frame) : null;

    internal static (string Uri, int Line)? Location(JsonElement frame)
    {
        if (!frame.TryGetProperty("source", out var source) || source.ValueKind != JsonValueKind.Object ||
            !source.TryGetProperty("path", out var path) || path.ValueKind != JsonValueKind.String ||
            !frame.TryGetProperty("line", out var line) || line.ValueKind != JsonValueKind.Number ||
            !line.TryGetInt32(out var number) || number < 1)
            return null;
        try
        {
            var file = path.GetString();
            // The adapter names this path, from a program's debug information, so it is made full as a breakpoint's is:
            // by text, its short names expanded only where that stays on this computer (#6131).
            return file is not null && System.IO.Path.IsPathFullyQualified(file)
                ? (new Uri(Key(file)).AbsoluteUri, number) : null;
        }
        catch (ArgumentException) { return null; }
        catch (UriFormatException) { return null; }
    }

    private void ClearInspection()
    {
        ++inspectionVersion;
        ++selectionVersion;
        SelectedFrame = null;
        Frames = [];
        Variables = [];
    }

    /// <summary>
    /// Starts a session from the launch file the person picked, once <see cref="Gate"/> has let it (#1209). The file is read
    /// once, and what is started is what was asked about. A start that is declined leaves nothing behind: no session was ever
    /// active. A file that can't be read asks nothing, and its start fails and is reported, as it always was.
    /// </summary>
    /// <param name="configurationFile">The launch file.</param>
    /// <param name="proceed">Asked once the start is allowed, since the question can be up for a long time: false drops it, as when
    /// a program was started in the meantime.</param>
    public async Task StartFromFileAsync(string configurationFile, Func<bool>? proceed = null)
    {
        if (IsActive) return;
        if (Gate is not { } asks)
            throw new InvalidOperationException("A launch file starts nothing without the question before it.");
        Task<DapLaunchConfiguration> read = DapLaunchConfiguration.ReadAsync(configurationFile);
        await Task.WhenAny(read);
        if (read.IsCompletedSuccessfully && !await asks.MayStartAsync(configurationFile, read.Result))
            return;
        if (proceed is not null && !proceed())
            return;
        await StartAsync(_ => read, abandonOnEnd: false);
    }

    /// <summary>
    /// Starts a launch file with no question. For the tests of what a session does once it has started: nothing in the IDE calls
    /// it, which <c>DebugLaunchGateTests</c> checks. The file's read heeds its token, so it is waited for: End lets it finish
    /// closing the file rather than leave it open.
    /// </summary>
    internal Task StartUnaskedAsync(string configurationFile) =>
        StartAsync(token => DapLaunchConfiguration.ReadAsync(configurationFile, token), abandonOnEnd: false);

    /// <summary>
    /// Starts a session from a configuration made when the session starts, such as an add-in's for the project: made
    /// under the session's own cancellation, and no longer waited for once the session is ended, so End ends the start
    /// even if the maker never looks at its token. Everything after is a file's start: one session at a time, the
    /// saved gutter marks merged, conditions refused. It asks nothing about the command: letting the add-in load is what
    /// agreed to what it starts (#1209).
    /// </summary>
    public Task StartAsync(Func<CancellationToken, Task<DapLaunchConfiguration>> configure) =>
        StartAsync(configure, abandonOnEnd: true);

    private async Task StartAsync(Func<CancellationToken, Task<DapLaunchConfiguration>> configure, bool abandonOnEnd,
        ContributedDebugLaunch? launch = null, bool stopsAtStart = false)
    {
        if (IsActive) return;
        awaitsFirstStop = stopsAtStart;
        // Before the configuration is asked for, so a launch taken out from then on ends this session (#3198).
        startedBy = launch;
        startRefused = false;
        HasSessionResult = true;
        IsActive = true;
        AppliesSavedEditsOnResume = false;
        State = DapSessionState.Starting;
        stopping = null;
        Connection = null;
        ResetBreakpoints();
        cancellation = new();
        Changed?.Invoke();
        Task? reader = null;
        var reportExit = false;
        try
        {
            // A made configuration is waited for under the cancellation, not only told it: a maker that ignores the token
            // would otherwise hold the start, and End, which returns once it has cancelled, would leave it active for good.
            var making = configure(cancellation.Token);
            if (abandonOnEnd)
            {
                // A maker End stopped waiting for can still fail later, and nothing would then see it: it is logged, as
                // it is an add-in's code. One that fails while it is waited for fails the start and is reported there.
                var abandoned = cancellation.Token;
                _ = making.ContinueWith(made =>
                {
                    if (abandoned.IsCancellationRequested)
                        Serilog.Log.Warning(made.Exception, "A debug launch's configuration failed after its start was ended");
                }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            }
            var configuration = abandonOnEnd ? await making.WaitAsync(cancellation.Token) : await making;
            cancellation.Token.ThrowIfCancellationRequested();
            AppliesSavedEditsOnResume = configuration.AppliesSavedEditsOnResume;
            var id = "dap-" + Guid.NewGuid().ToString("N");
            Connection = new(id, configuration.AdapterId, LanguageConnectionKind.DebugAdapter, LanguageConnectionState.Starting,
                [], "", null, Endpoint: configuration.Executable, StateSince: DateTimeOffset.UtcNow);
            session = DapSession.Start(configuration.ProcessOptions(new(capture, id)));
            var current = session;
            var sources = InitializeBreakpoints(configuration.Breakpoints);
            reader = ReadAsync(current);
            exceptionFilters = configuration.ExceptionFilters;
            var trapping = errorTrapping;
            var replies = await current.LaunchAsync(configuration.AdapterId, configuration.Launch, sources, cancellation.Token,
                FiltersFor(trapping));
            for (var index = 0; index < replies.Count; index++)
                ApplyBreakpointReply(breakpointSources[sources[index].Path], sources[index].Lines, replies[index]);
            breakpointsReady = true;
            NoticeIgnoredConditions();
            Connection = Connection with { Capabilities = current.Capabilities };
            if (current.Snapshot.State is DapSessionState.Running or DapSessionState.Stopped)
            {
                FollowErrorTrapping(current, trapping);
                BeforeStartupThreads?.Invoke(current);
                try
                {
                    var threads = await current.ThreadsAsync(cancellation.Token);
                    if (threads.Body!.Value.GetProperty("threads").GetArrayLength() > 0)
                        ThreadId ??= threads.Body.Value.GetProperty("threads")[0].GetProperty("id").GetInt32();
                }
                catch (Exception) when (!cancellation.IsCancellationRequested)
                {
                    // The program may have ended meanwhile, with its end still behind output not yet read. So read all that came
                    // before the answer, and only then ask whether it has (#7683). A program still running did fail to start.
                    try { await current.WaitForDeliveryAsync(); }
                    catch (IOException) { await current.Completion; }
                    if (current.Snapshot.State != DapSessionState.Ended) throw;
                }
            }
            Changed?.Invoke();
            await current.Completion;
            await reader;
            if (current.Snapshot.Failure is { } failure) throw failure;
            reportExit = true;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        // Ended while a request of the start was still on its way, by the person or by the program, so whatever became of that
        // request is not a failure (#8355).
        catch (Exception) when (cancellation.IsCancellationRequested && session?.Snapshot.State == DapSessionState.Ended) { }
        catch (Exception) when (startRefused) { } // Said already, as the launch was taken out.
        catch (DapBreakpointConditionException exception)
        {
            State = DapSessionState.Faulted;
            var strings = localization ?? new LocalizationService();
            // Every option is supported now (#4143): only a value that isn't a string is refused.
            Failed?.Invoke(string.Format(strings.GetString("Str.Debug.External.BreakpointOptionNotText"),
                exception.Option, exception.File, exception.Entry));
        }
        catch (Exception exception)
        {
            State = DapSessionState.Faulted;
            Failed?.Invoke(exception.Message);
        }
        finally
        {
            // End owns disconnect and disposal. Cancelling startup must not close its pending disconnect.
            if (stopping is { } ending) await ending;
            if (session is { } owned) await owned.DisposeAsync();
            if (reader is not null) { try { await reader; } catch (Exception exception) { Failed?.Invoke(exception.Message); } }
            if ((reportExit || stopping is not null) && session?.ProcessCompletion is { } completion)
            {
                var result = await completion;
                if (result.ExitCode is not (null or 0) || result.ForcedTermination || result.CleanupFailure is not null)
                {
                    Serilog.Log.Warning("Debug adapter {Adapter} exit: {ExitCode}; forced: {Forced}; {CleanupFailure}\n{StandardError}",
                        Connection!.DisplayName, result.ExitCode, result.ForcedTermination, result.CleanupFailure, result.StandardErrorTail);
                    if (stopping is not null && result.ForcedTermination)
                    {
                        var strings = localization ?? new LocalizationService();
                        Failed?.Invoke(string.Format(strings.GetString("Str.Debug.External.EndTimeout"),
                            Connection!.DisplayName, Math.Round(Stopwatch.GetElapsedTime(endStarted).TotalSeconds)));
                    }
                    else
                        Failed?.Invoke($"Debug adapter exit: {result.ExitCode}; forced: {result.ForcedTermination}; {result.CleanupFailure}");
                    if (!string.IsNullOrEmpty(result.StandardErrorTail)) Output?.Invoke(result.StandardErrorTail + "\n");
                }
            }
            session = null;
            cancellation.Dispose();
            cancellation = null;
            IsActive = IsBusy = IsEvaluating = resumePending = AppliesSavedEditsOnResume = IsAskingBeforeResume = false;
            Stop = null;
            Error = null;
            exceptionFilters = null;
            filtersSent = null;
            filtersReady = false;
            noticed = false;
            ThreadId = null;
            ClearInspection();
            ResetBreakpoints();
            if (startRefused) State = DapSessionState.Faulted;
            startedBy = null;
            if (State != DapSessionState.Faulted) State = DapSessionState.Ended;
            UpdateConnection();
            Changed?.Invoke();
        }
    }

    private async Task ReadAsync(DapSession current)
    {
        try { await ReadUpdatesAsync(current); }
        catch
        {
            await current.DisposeAsync();
            throw;
        }
    }

    private async Task ReadUpdatesAsync(DapSession current)
    {
        while (await current.Updates.WaitToReadAsync())
        {
            var batch = new List<DapSessionUpdate>();
            while (current.Updates.TryRead(out var update)) batch.Add(update);
            // Start Run To Cursor's clean-up ahead of the stop's dispatch. Never await its DAP reply:
            // backpressure can hold that reply behind the events this reader must continue draining.
            foreach (var update in batch)
                if (update.Event?.DeliveryBarrier is null &&
                    (update.Event?.Event is "stopped" or "terminated" ||
                     update.Snapshot.State is DapSessionState.Ended or DapSessionState.Faulted))
                {
                    var restore = update.Event?.Event == "stopped";
                    await Dispatcher.UIThread.InvokeAsync(() => { _ = RemoveCursorBreakpointAsync(current, restore); });
                }
            // Capture only immutable protocol data across this dispatch.
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (session != current) return;
                var text = new StringBuilder();
                var hasOutput = false;
                for (var index = 0; index < batch.Count; index++)
                {
                    var update = batch[index];
                    if (update.Event?.DeliveryBarrier is { } delivered)
                    {
                        // Wire events and session publications stay ordered under backpressure. All
                        // earlier updates have now reached the UI, even if evaluate replied first.
                        // Acknowledge only: this reader must never await a DAP response (#4249).
                        delivered.TrySetResult();
                        continue;
                    }
                    var selectedId = update.Event?.Event == "invalidated"
                        ? SelectedFrame?.GetProperty("id").GetInt32() : null;
                    State = update.Snapshot.State;
                    var refusedResume = resumePending && State == DapSessionState.Stopped && update.Event is null;
                    if (update.Snapshot.ResumePending)
                    {
                        // Keep completed inspection visible until execution is confirmed; pending replies are stale.
                        if (!resumePending) { ++inspectionVersion; ++selectionVersion; }
                    }
                    else
                    {
                        if (Stop != update.Snapshot.Stop && !refusedResume) ClearInspection();
                        Stop = update.Snapshot.Stop;
                        ForgetPassedError();
                        if (Stop is not null) awaitsFirstStop = false;
                    }
                    resumePending = update.Snapshot.ResumePending;
                    if (Stop?.ThreadId is { } thread) ThreadId = thread;
                    // The protocol's telemetry category is not for the user (#8330).
                    if (update.Event?.Event == "output" && update.Event.Body is { } body && body.TryGetProperty("output", out var output)
                        && !(body.TryGetProperty("category", out var category) && category.ValueKind == JsonValueKind.String
                            && category.ValueEquals("telemetry")))
                    {
                        text.Append(output.GetString() ?? "");
                        hasOutput = true;
                    }
                    if (hasOutput && (index + 1 == batch.Count || batch[index + 1].Event?.Event != "output"))
                    {
                        Output?.Invoke(text.ToString());
                        text.Clear();
                        hasOutput = false;
                    }
                    if (update.Event?.Event == "breakpoint" && update.Event.Body is { } breakpointEvent)
                        ApplyBreakpointEvent(breakpointEvent);
                    if (Stop is null) ClearInspection();
                    UpdateConnection();
                    Changed?.Invoke();
                    if (Stop is { } stop)
                    {
                        if (update.Event?.Event is "stopped" or "invalidated" || refusedResume && Frames.Count == 0)
                        {
                            inspecting = InspectAsync(current, stop, selectedId);
                            if (update.Event?.Event == "stopped" && stop.Reason == "exception")
                                _ = ReportErrorAsync(current, stop);
                        }
                        else if (refusedResume && Variables.Count == 0 && SelectedFrame is { } frame)
                            _ = RefreshSelectedFrameAsync(current, stop, frame.GetProperty("id").GetInt32());
                    }
                    if (update.Event?.Event == "terminated")
                    {
                        // Whoever pressed F8 would otherwise see a program come and go, with nothing to tell why.
                        if (awaitsFirstStop && stopping is null)
                        {
                            var strings = localization ?? new LocalizationService();
                            SayIgnored(string.Format(strings.GetString("Str.Debug.External.DidNotStop"), DebuggerName(strings)));
                        }
                        awaitsFirstStop = false;
                        _ = StopAsync();
                    }
                }
            });
        }
    }

    private async Task InspectAsync(DapSession current, DapStop stop, int? selectedId = null)
    {
        try
        {
            var thread = stop.ThreadId;
            if (thread is null)
                thread = (await current.ThreadsAsync(stop)).Body!.Value.GetProperty("threads")[0].GetProperty("id").GetInt32();
            var stack = await current.StackTraceAsync(stop, thread.Value);
            var frames = stack.Body!.Value.GetProperty("stackFrames").EnumerateArray().ToArray();
            if (session != current || !current.IsCurrent(stop)) return;
            ThreadId = thread;
            Frames = frames;
            if (frames.Length > 0)
            {
                var selected = frames.FirstOrDefault(frame => frame.GetProperty("id").GetInt32() == selectedId);
                await SelectFrameAsync(stop, (selected.ValueKind == JsonValueKind.Object ? selected : frames[0])
                    .GetProperty("id").GetInt32());
            }
            else Changed?.Invoke();
        }
        catch (Exception exception)
        {
            Serilog.Log.Debug(exception, "External debug frame inspection failed.");
            if (session == current && current.IsCurrent(stop)) Failed?.Invoke(exception.Message);
        }
    }

    /// <summary>
    /// Whether <see cref="SelectFrameAsync"/> would take <paramref name="frameId"/> of <paramref name="stop"/>: a frame of
    /// the stop the session is at now. False for a row of a stop it has moved on from, which it declines.
    /// </summary>
    public bool CanSelectFrame(DapStop stop, int frameId) =>
        session is { } current && current.IsCurrent(stop) && Stop == stop
        && Frames.Any(item => item.GetProperty("id").GetInt32() == frameId);

    public async Task SelectFrameAsync(DapStop stop, int frameId)
    {
        if (session is not { } current || !current.IsCurrent(stop) || Stop != stop) return;
        var frame = Frames.FirstOrDefault(item => item.GetProperty("id").GetInt32() == frameId);
        if (frame.ValueKind != JsonValueKind.Object ||
            SelectedFrame is { } selected && selected.GetProperty("id").GetInt32() == frameId) return;
        ++selectionVersion;
        SelectedFrame = frame;
        await RefreshSelectedFrameAsync(current, stop, frameId);
    }

    private async Task RefreshSelectedFrameAsync(DapSession current, DapStop stop, int frameId)
    {
        var version = ++inspectionVersion;
        Variables = [];
        Changed?.Invoke();
        bool IsSelected() => session == current && current.IsCurrent(stop) && inspectionVersion == version;
        try
        {
            var variables = new List<ExternalVariable>();
            var scopes = await current.ScopesAsync(stop, frameId);
            if (!IsSelected()) return;
            foreach (var scope in scopes.Body!.Value.GetProperty("scopes").EnumerateArray())
            {
                if (scope.TryGetProperty("expensive", out var expensive) && expensive.ValueKind == JsonValueKind.True) continue;
                variables.AddRange(await LoadVariablesAsync(stop, scope.GetProperty("variablesReference").GetInt32()));
                if (!IsSelected()) return;
            }
            Variables = variables;
            Changed?.Invoke();
        }
        catch (Exception exception)
        {
            if (IsSelected()) Failed?.Invoke(exception.Message);
        }
    }

    public async Task<ExternalEvaluation> EvaluateAsync(string expression)
    {
        if (!CanEvaluate || session is not { } current || Stop is not { } stop || SelectedFrame is not { } frame)
            throw new InvalidOperationException("No stopped external frame is available for evaluation.");
        var version = selectionVersion;
        var frameId = frame.GetProperty("id").GetInt32();
        var printed = new StringBuilder();
        void CollectOutput(string text) { if (session == current) printed.Append(text); }
        Output += CollectOutput;
        IsEvaluating = true;
        Changed?.Invoke();
        bool IsSelected() => session == current && current.IsCurrent(stop) && selectionVersion == version;
        try
        {
            string text;
            string? error = null;
            try
            {
                var reply = await current.EvaluateAsync(stop, frameId, expression);
                text = reply.Body?.GetProperty("result").GetString() ?? "";
            }
            catch (Exception exception)
            {
                text = error = exception.Message;
            }
            try
            {
                if (session == current && current.Snapshot.State is not (DapSessionState.Ended or DapSessionState.Faulted))
                    await current.WaitForDeliveryAsync();
            }
            catch (System.IO.IOException) when (!IsSelected()) { }
            // REPL statements can mutate variables even when they ultimately fail. Refresh whichever
            // frame is now selected, but never publish the old reply as that frame's evaluation.
            if (session == current && current.IsCurrent(stop) && SelectedFrame is { } selected)
                await RefreshSelectedFrameAsync(current, stop, selected.GetProperty("id").GetInt32());
            return IsSelected() ? new(text, Error: error, PrintedOutput: printed.ToString()) : new("", Expired: true);
        }
        finally
        {
            Output -= CollectOutput;
            if (session == current) { IsEvaluating = false; Changed?.Invoke(); }
        }
    }

    public async Task<IReadOnlyList<ExternalVariable>> LoadVariablesAsync(DapStop stop, int reference)
    {
        var current = session ?? throw new InvalidOperationException("No external debug session.");
        var reply = await current.VariablesAsync(stop, reference);
        return reply.Body!.Value.GetProperty("variables").EnumerateArray().Select(variable => new ExternalVariable(
            variable.GetProperty("name").GetString() ?? "", variable.GetProperty("value").GetString() ?? "",
            variable.TryGetProperty("type", out var type) ? type.GetString() ?? "" : "",
            variable.GetProperty("variablesReference").GetInt32())).ToArray();
    }

    public async Task CommandAsync(string command)
    {
        if (session is not { } current || IsBusy || ThreadId is not { } thread) return;
        IsBusy = true;
        Changed?.Invoke();
        ResumePass? pass = null;
        var sent = false;
        try
        {
            if (command == "pause") await current.PauseAsync(thread);
            else if (Stop is { } stop && (pass = await BeforeResumeAsync(current, stop)) is not null)
            {
                sent = true;
                await current.ResumeAsync(stop, command, thread);
                pass.Answered(true);
            }
        }
        catch (Exception exception) { ReportResumeFailure(pass, sent, exception.Message); }
        finally { if (session == current) { IsBusy = false; Changed?.Invoke(); } }
    }

    public async Task SetNextStatementAsync(string uri, int line)
    {
        if (!SupportsSetNextStatement || session is not { } current || IsBusy || Stop is not { } stop ||
            ThreadId is not { } thread || !Uri.TryCreate(uri, UriKind.Absolute, out var source) || !source.IsFile) return;
        IsBusy = true;
        Changed?.Invoke();
        ResumePass? pass = null;
        var sent = false;
        try
        {
            if ((pass = await BeforeResumeAsync(current, stop)) is null) return;
            sent = true;
            await current.SetNextStatementAsync(stop, source.LocalPath, line, thread);
            pass.Answered(true);
        }
        catch (Exception exception) { ReportResumeFailure(pass, sent, exception.Message); }
        finally { if (session == current) { IsBusy = false; Changed?.Invoke(); } }
    }

    public Task StopAsync() => stopping ??= StopCoreAsync();

    private async Task StopCoreAsync()
    {
        // The add-in making the launch is given this token, and what its own callbacks on it throw comes out here (#7890).
        try { cancellation?.Cancel(); }
        catch (AggregateException ex) { Serilog.Log.Warning(ex, "ExternalDebugService: a callback on the launch's cancellation failed"); }
        if (session is not { } current) return;
        await RemoveCursorBreakpointAsync(current);
        endStarted = Stopwatch.GetTimestamp();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await current.DisconnectAsync(deadline.Token);
        }
        catch (OperationCanceledException exception) when (deadline.IsCancellationRequested)
        {
            if (current.DisconnectOutcome is null)
                Serilog.Log.Warning(exception, "Debug adapter did not answer End before the disconnect deadline.");
        }
        catch (Exception exception)
        {
            Serilog.Log.Warning(exception, "Debug adapter disconnect failed while ending the session.");
        }
        finally
        {
            switch (current.DisconnectOutcome)
            {
                case DapDisconnectOutcome.UnansweredAfterTermination:
                    Serilog.Log.Information("Debug adapter {Adapter} did not answer disconnect; its input was closed.",
                        Connection!.DisplayName);
                    break;
                case DapDisconnectOutcome.UnansweredBeforeTermination:
                    Serilog.Log.Warning("Debug adapter {Adapter} did not answer disconnect; its input was closed, and the debuggee's end was not confirmed.",
                        Connection!.DisplayName);
                    break;
            }
            await current.DisposeAsync();
        }
    }

    private void UpdateConnection()
    {
        if (Connection is null) return;
        var state = State switch
        {
            DapSessionState.Starting => LanguageConnectionState.Starting,
            DapSessionState.Faulted => LanguageConnectionState.Failed,
            DapSessionState.Ended => LanguageConnectionState.Stopped,
            _ => LanguageConnectionState.Running,
        };
        Connection = Connection with { State = state, StateSince = Connection.State == state ? Connection.StateSince : DateTimeOffset.UtcNow };
    }
}
