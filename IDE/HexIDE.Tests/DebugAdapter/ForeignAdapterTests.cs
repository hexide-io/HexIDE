using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using HexIDE.Conversations;
using HexIDE.Dap;
using HexIDE.Tests.LspClient;

namespace HexIDE.Tests.DebugAdapter;

public sealed class ForeignAdapterFactAttribute : FactAttribute
{
    public ForeignAdapterFactAttribute(string adapter, [CallerFilePath] string? file = null, [CallerLineNumber] int line = -1)
        : base(file, line)
    {
        if (ForeignAdapterAcquisition.Resolve(adapter).Unavailable is { } reason) Skip = reason;
    }
}

public class ForeignAdapterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("debugpy")]
    [InlineData("netcoredbg")]
    [InlineData("mock-debug")]
    public void Pinned_adapter_is_available_when_required_and_checksums_never_fail_open(string adapter)
    {
        var resolved = ForeignAdapterAcquisition.Resolve(adapter);
        resolved.ChecksumMismatch.Should().BeFalse(resolved.Unavailable);
        if (Environment.GetEnvironmentVariable("HEXIDE_REQUIRE_FOREIGN_LSP") is "1" or "true" or "yes" && !resolved.NoBuildForPlatform)
            resolved.Options.Should().NotBeNull(resolved.Unavailable);
    }

    [Fact]
    public void Netcoredbg_is_not_paired_with_a_program_it_cannot_debug()
    {
        var resolve = () => ForeignAdapterAcquisition.Asset("netcoredbg", "win-arm64");

        resolve.Should().Throw<PlatformNotSupportedException>("its only Windows build is x64, which crashes launching an Arm program");
        var intelMac = () => ForeignAdapterAcquisition.Asset("netcoredbg", "osx-x64");
        intelMac.Should().Throw<PlatformNotSupportedException>("its only macOS build is arm64 (#5564)");
    }

    [ForeignAdapterFact("debugpy")]
    public Task Debugpy_runs_a_complete_session() => Run("debugpy");

    [ForeignAdapterFact("netcoredbg")]
    public Task Netcoredbg_runs_a_complete_session() => RunWithStartupWaitRetry(
        () => Run("netcoredbg"), message => ReportRetry(message, Environment.GetEnvironmentVariable(ForeignServerReport.ReportVariable)));

    [ForeignAdapterFact("mock-debug")]
    public Task Mock_debug_runs_a_complete_session() => Run("mock-debug");

    // A retry that then passes leaves the run green, and a green run's test results are discarded. So each one also
    // goes into the foreign-server report, which CI prints on every run, as a warning annotation (#4509).
    internal static void ReportRetry(string message, string? reportPath)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(message);
        if (reportPath is { Length: > 0 })
            File.AppendAllText(reportPath,
                $"::warning title=netcoredbg startup wait (#4509)::Netcoredbg_runs_a_complete_session: {message}{Environment.NewLine}");
    }

    internal static async Task RunWithStartupWaitRetry(Func<Task> run, Action<string> output)
    {
        try { await run(); }
        catch (IOException first) when (first.Data["NetcoredbgStartupWait"] is true)
        {
            output("netcoredbg's 5 s startup wait ran out (#4509); the session runs once more");
            try { await run(); }
            catch (Exception second)
            {
                throw new IOException($"First attempt: {first.Message}\nSecond attempt: {second.Message}",
                    new AggregateException(first, second));
            }
        }
    }

    // A log that couldn't be read, or holds nothing, can't show the absence of an IfFailRet line, so it never matches.
    internal static bool IsNetcoredbgStartupWait(Exception error, IEnumerable<ConversationEnvelope> conversation, string? nativeLog) =>
        nativeLog is { Length: > 0 } &&
        error is DapRequestException { Response.Command: "configurationDone" } &&
        error.Message.Contains("0x80004005", StringComparison.Ordinal) &&
        !conversation.Any(entry => entry.Direction == ConversationDirection.Received &&
            entry.Kind == ConversationEntryKind.Notification && entry.Method == "process") &&
        !Regex.IsMatch(nativeLog, @" : 0x[0-9a-fA-F]{8}");

    [ForeignAdapterFact("netcoredbg")]
    public async Task Netcoredbg_launch_failure_includes_the_native_call_log()
    {
        var run = () => Run("netcoredbg", missingProgram: true);

        var failure = (await run.Should().ThrowAsync<Exception>()).Which;
        failure.Message.Should().MatchRegex(@"CreateProcessForLaunch[^\r\n]* : 0x[0-9a-fA-F]{8}");
        failure.Message.Should().Contain("netcoredbg log:").And.Contain("Adapter stderr tail:");
        failure.Should().BeOfType<IOException>();
        failure.InnerException.Should().BeOfType<DapRequestException>();
    }

    private static async Task Run(string adapter, bool missingProgram = false)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        var token = deadline.Token;
        var directory = Path.Combine(ForeignAdapterAcquisition.RepositoryRoot(), "artifacts", "foreign-dap", "sessions", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        await using var log = new ConversationLog();
        log.Arm(adapter, true);
        Task<DapProcessResult>? adapterEnded = null;
        var nativeLog = adapter == "netcoredbg" ? Path.Combine(directory, "netcoredbg.log") : null;
        try
        {
            var python = adapter == "debugpy";
            var mock = adapter == "mock-debug";
            var source = Path.Combine(directory, adapter switch { "debugpy" => "probe.py", "mock-debug" => "Probe.txt", _ => "Program.cs" });
            await File.WriteAllTextAsync(source, adapter switch
            {
                "debugpy" => "answer = 41\nanswer += 1\nprint(answer)\n",
                "mock-debug" => "$answer=41\nlog(stopping)\n$answer=42\nout(42)\n",
                _ => "using System;\nclass Program\n{\n    static void Main()\n    {\n        int answer = 41;\n        answer += 1;\n        Console.WriteLine(answer);\n    }\n}\n",
            }, token);
            var breakpointLine = adapter switch { "debugpy" => 2, "mock-debug" => 3, _ => 7 };
            JsonElement launch;
            if (python)
                launch = JsonSerializer.SerializeToElement(new { program = source, cwd = directory, console = "internalConsole", justMyCode = true });
            else if (mock)
                launch = JsonSerializer.SerializeToElement(new { program = source });
            else
            {
                var project = Path.Combine(directory, "Probe.csproj");
                await File.WriteAllTextAsync(project,
                    "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><DebugType>portable</DebugType><Optimize>false</Optimize></PropertyGroup></Project>", token);
                if (!missingProgram) await Build(project, directory, token);
                launch = JsonSerializer.SerializeToElement(new { program = missingProgram ? Path.Combine(directory, "missing-executable") : Path.Combine(directory, "bin", "Debug", "net11.0", "Probe.dll"), cwd = directory });
            }
            var options = ForeignAdapterAcquisition.Resolve(adapter).Options! with { WorkingDirectory = directory, Capture = new(log, adapter) };
            if (nativeLog is not null)
                options = options with { Environment = new Dictionary<string, string?>(options.Environment) { ["LOG_OUTPUT"] = nativeLog } };
            await using var session = DapSession.Start(options);
            adapterEnded = session.ProcessCompletion;
            var stoppedEvent = new TaskCompletionSource<DapSessionUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
            var terminatedEvent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var observer = Task.Run(async () =>
            {
                try
                {
                    await foreach (var update in session.Updates.ReadAllAsync(token))
                    {
                        if (update.Snapshot.State == DapSessionState.Faulted)
                            throw new IOException("Adapter session failed.", update.Snapshot.Failure);
                        if (update.Event?.Event == "stopped") stoppedEvent.TrySetResult(update);
                        if (update.Event?.Event == "terminated") terminatedEvent.TrySetResult();
                    }
                }
                catch (Exception exception)
                {
                    stoppedEvent.TrySetException(exception);
                    terminatedEvent.TrySetException(exception);
                }
            }, token);
            try
            {
                var breakpoints = await session.LaunchAsync(adapter, launch, [new(source, [breakpointLine])], token);
                breakpoints.Should().ContainSingle();
                breakpoints[0].Body!.Value.GetProperty("breakpoints").GetArrayLength().Should().Be(1, "the adapter set a breakpoint at line {0}", breakpointLine);
                var stopped = await stoppedEvent.Task.WaitAsync(token);
                var stoppedBody = stopped.Event!.Body!.Value;
                stoppedBody.GetProperty("reason").GetString().Should().Be("breakpoint");
                var threadId = stoppedBody.GetProperty("threadId").GetInt32();
                var stop = stopped.Snapshot.Stop!;
                stop.ThreadId.Should().Be(threadId);
                var threads = (await session.ThreadsAsync(stop, token)).Body!.Value.GetProperty("threads");
                threads.EnumerateArray().Should().Contain(t => t.GetProperty("id").GetInt32() == threadId);
                if (mock) threads.GetArrayLength().Should().Be(2);
                var stack = (await session.StackTraceAsync(stop, threadId, token)).Body!.Value.GetProperty("stackFrames");
                stack.GetArrayLength().Should().BeGreaterThan(0);
                var frame = stack[0];
                frame.GetProperty("line").GetInt32().Should().Be(breakpointLine);
                var stackPath = Path.GetFullPath(frame.GetProperty("source").GetProperty("path").GetString()!);
                var pathComparison = mock && OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                string.Equals(stackPath, source, pathComparison).Should().BeTrue("the adapter reported {0} for source {1}", stackPath, source);
                var scopes = (await session.ScopesAsync(stop, frame.GetProperty("id").GetInt32(), token)).Body!.Value.GetProperty("scopes");
                var locals = scopes.EnumerateArray().First(s => s.GetProperty("name").GetString()!.Contains("Locals", StringComparison.OrdinalIgnoreCase));
                var variables = (await session.VariablesAsync(stop, locals.GetProperty("variablesReference").GetInt32(), token)).Body!.Value.GetProperty("variables");
                variables.EnumerateArray().Should().Contain(v => v.GetProperty("name").GetString() == "answer" && v.GetProperty("value").GetString() == "41");
                await session.ResumeAsync(stop, "continue", threadId, token);
                await terminatedEvent.Task.WaitAsync(token);
                // mock-debug writes an unframed line and exits when the client closes stdin after the reply wait (#6222).
                await session.DisconnectAsync(token);
                session.DisconnectOutcome.Should().Be(mock ? DapDisconnectOutcome.UnansweredAfterTermination : DapDisconnectOutcome.Answered);
                var result = await session.ProcessCompletion!.WaitAsync(token);
                result.ExitCode.Should().Be(0, result.StandardErrorTail);
                result.ForcedTermination.Should().BeFalse(result.StandardErrorTail);
                result.CleanupFailure.Should().BeNull();
                await observer.WaitAsync(token);
                session.Snapshot.State.Should().Be(DapSessionState.Ended);
                await log.DrainAsync();
                AssertConversation(log, adapter, source, breakpointLine);
            }
            finally
            {
                await session.DisposeAsync();
                await observer;
                // Launch can fail before either event is awaited.
                _ = stoppedEvent.Task.Exception;
                _ = terminatedEvent.Task.Exception;
            }
        }
        catch (Exception error)
        {
            await log.DrainAsync();
            foreach (var entry in log.Snapshot(adapter))
            {
                var body = log.Body(adapter, entry.Sequence);
                TestContext.Current.TestOutputHelper?.WriteLine(body is null ? entry.Detail ?? entry.Method ?? "" : System.Text.Encoding.UTF8.GetString(body.Head));
                if (entry.AnswerSequence is { } answer && log.Body(adapter, answer) is { } reply)
                    TestContext.Current.TestOutputHelper?.WriteLine(System.Text.Encoding.UTF8.GetString(reply.Head));
            }
            var diagnostics = "";
            var startupWait = false;
            if (nativeLog is not null)
            {
                string contents;
                string? readLog = null;
                try { contents = File.Exists(nativeLog) ? readLog = await File.ReadAllTextAsync(nativeLog, Token) : "(missing)"; }
                catch (Exception readError) when (readError is IOException or UnauthorizedAccessException)
                { contents = $"(unreadable: {readError.Message})"; }
                if (contents.Length == 0) contents = "(empty)";
                startupWait = IsNetcoredbgStartupWait(error, log.Snapshot(adapter), readLog);
                TestContext.Current.TestOutputHelper?.WriteLine($"netcoredbg log:\n{contents}");
                diagnostics = $"\nnetcoredbg log:\n{string.Join("\n", contents.ReplaceLineEndings("\n").Split('\n').TakeLast(40))}";
            }
            var stderr = adapterEnded is { IsCompletedSuccessfully: true } ended
                ? $"exit code {ended.Result.ExitCode}: {ended.Result.StandardErrorTail}" : "(unavailable)";
            var failure = new IOException($"{adapter}: {error.Message}{diagnostics}\nAdapter stderr tail: {stderr}", error);
            if (startupWait) failure.Data["NetcoredbgStartupWait"] = true;
            throw failure;
        }
        finally { DeleteWhenReleased(directory); }
    }

    /// <summary>Removes a session's folder once the adapter and its program have let go of it.</summary>
    /// <remarks>
    /// They can still hold it when the session ends: every run on Windows on Arm, and now and then on x64 (#3454). The
    /// session has passed or failed by then, and a folder left in temp harms nothing, so giving up is not a failure.
    /// </remarks>
    private static void DeleteWhenReleased(string directory)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(250);
            }
        }
    }

    private static void AssertConversation(ConversationLog log, string adapter, string source, int line)
    {
        var entries = log.Snapshot(adapter);
        JsonElement Frame(long sequence)
        {
            using var document = JsonDocument.Parse(log.Body(adapter, sequence)!.Head);
            return document.RootElement.Clone();
        }
        var requests = entries.Where(e => e.Kind == ConversationEntryKind.Request && e.Direction == ConversationDirection.Sent).ToArray();
        var mock = adapter == "mock-debug";
        if (mock)
            requests.Select(e => e.Method).Should().Equal("initialize", "launch", "setBreakpoints", "setExceptionBreakpoints", "configurationDone", "threads", "stackTrace", "scopes", "variables", "continue", "disconnect");
        else
            requests.Select(e => e.Method).Should().ContainInOrder("initialize", "launch", "setBreakpoints", "configurationDone", "threads", "stackTrace", "scopes", "variables", "continue", "disconnect");
        foreach (var request in requests)
        {
            if (mock && request.Method == "disconnect")
            {
                request.Outcome.Should().Be(ConversationOutcome.Abandoned);
                request.AnswerSequence.Should().BeNull();
                continue;
            }
            request.Outcome.Should().Be(ConversationOutcome.Answered, request.Method);
            var sent = Frame(request.Sequence);
            var reply = Frame(request.AnswerSequence!.Value);
            reply.GetProperty("type").GetString().Should().Be("response");
            reply.GetProperty("request_seq").GetInt32().Should().Be(sent.GetProperty("seq").GetInt32());
            reply.GetProperty("command").GetString().Should().Be(request.Method);
            reply.GetProperty("success").GetBoolean().Should().BeTrue();
        }
        JsonElement Arguments(string method) => Frame(requests.Single(e => e.Method == method).Sequence).GetProperty("arguments");
        var initialize = Arguments("initialize");
        initialize.GetProperty("adapterID").GetString().Should().Be(adapter);
        initialize.GetProperty("linesStartAt1").GetBoolean().Should().BeTrue();
        initialize.GetProperty("pathFormat").GetString().Should().Be("path");
        var bp = Arguments("setBreakpoints");
        bp.GetProperty("source").GetProperty("path").GetString().Should().Be(source);
        bp.GetProperty("breakpoints")[0].GetProperty("line").GetInt32().Should().Be(line);
        if (mock) bp.GetProperty("lines").EnumerateArray().Select(value => value.GetInt32()).Should().Equal(line);
        Arguments("disconnect").GetProperty("terminateDebuggee").GetBoolean().Should().BeTrue();
        var initialBreakpoint = Frame(requests.Single(e => e.Method == "setBreakpoints").AnswerSequence!.Value)
            .GetProperty("body").GetProperty("breakpoints")[0];
        var events = entries.Where(e => e.Kind == ConversationEntryKind.Notification && e.Direction == ConversationDirection.Received).ToArray();
        events.Select(e => e.Method).Should().ContainInOrder("initialized", "stopped", "terminated");
        // netcoredbg initially returns a pending breakpoint; module loading verifies it by event.
        var verifiedBreakpoint = initialBreakpoint.GetProperty("verified").GetBoolean() ? initialBreakpoint
            : events.Where(e => e.Method == "breakpoint").Select(e => Frame(e.Sequence).GetProperty("body").GetProperty("breakpoint"))
                .Last(b => b.GetProperty("id").GetInt32() == initialBreakpoint.GetProperty("id").GetInt32());
        verifiedBreakpoint.GetProperty("verified").GetBoolean().Should().BeTrue();
        // mock-debug's breakpoint event can carry just the ID and verified flag.
        var verifiedLine = mock && !verifiedBreakpoint.TryGetProperty("line", out _)
            ? initialBreakpoint.GetProperty("line") : verifiedBreakpoint.GetProperty("line");
        verifiedLine.GetInt32().Should().Be(line);
        var outputEvents = events.Where(e => e.Method == "output").Select(e => Frame(e.Sequence).GetProperty("body"));
        if (mock)
        {
            var stdout = outputEvents.Single(body => body.GetProperty("category").GetString() == "stdout");
            stdout.GetProperty("output").GetString()!.ReplaceLineEndings("\n").Should().Be("42\n");
            events.Should().NotContain(e => e.Method == "exited");
            var skipped = entries.Should().ContainSingle(e => e.Kind == ConversationEntryKind.Note &&
                e.Detail == "Text outside a DAP frame was skipped.").Subject;
            skipped.Sequence.Should().BeGreaterThan(requests.Single(e => e.Method == "disconnect").Sequence);
            log.Body(adapter, skipped.Sequence)!.Head.Should().Equal(System.Text.Encoding.ASCII.GetBytes(DapConnectionTests.UnframedDisconnect));
            entries.Should().ContainSingle(e => e.Kind == ConversationEntryKind.Lifecycle &&
                e.Detail == DapSessionTests.UnansweredAfterNote && !e.Fault);
        }
        else
        {
            var output = string.Concat(outputEvents.Select(body => body.GetProperty("output").GetString()));
            output.Should().MatchRegex(@"(?<!\d)42(?!\d)", "the program printed 42, and its final line break can arrive as a later event");
            var exited = Frame(events.Single(e => e.Method == "exited").Sequence);
            exited.GetProperty("body").GetProperty("exitCode").GetInt32().Should().Be(0);
        }
        log.QueueDropped.Should().Be(0);
    }

    private static async Task Build(string project, string directory, CancellationToken token)
    {
        var info = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = directory };
        foreach (var argument in new[] { "build", project, "-c", "Debug", "--nologo", "-v:q" }) info.ArgumentList.Add(argument);
        using var process = Process.Start(info)!;
        var stdout = process.StandardOutput.ReadToEndAsync(token);
        var stderr = process.StandardError.ReadToEndAsync(token);
        try { await process.WaitForExitAsync(token); }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        process.ExitCode.Should().Be(0, (await stdout) + (await stderr));
    }
}
