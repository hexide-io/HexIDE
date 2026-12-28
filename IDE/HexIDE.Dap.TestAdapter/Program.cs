using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace HexIDE.Dap.TestAdapter;

// A real child process with literal protocol framing, deliberately independent of HexIDE.Dap.
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var mode = args[0];
        var startRunning = mode == "start-running";
        // Says that the program has ended when it's asked to pause, so a test decides when. The others say so as soon as it starts, while
        // HexIDE asks for its threads, and the last also goes, without waiting to be told (#8355).
        var endsAtOnce = mode is "start-ended-at-once" or "start-ended-gone";
        var startEnded = mode == "start-ended" || endsAtOnce;
        // Asked for its threads, each writes a lot of output, says the program has ended, and then refuses the request or closes
        // without answering it. The last refuses it while the program runs (#7683).
        var endAtThreads = mode is "start-end-refuse-threads" or "start-end-close" ? mode : null;
        var refuseThreads = mode == "start-refuse-threads";
        startRunning |= refuseThreads || endAtThreads is not null;
        if (startRunning || startEnded) mode = "session";
        var telemetry = mode == "exception-telemetry";
        if (telemetry) mode = "exception";
        // Refuses the launch and says the program has ended, in one write (#7683).
        var endWithRefusal = mode.StartsWith("launch-refuse-end-", StringComparison.Ordinal);
        if (endWithRefusal) mode = "launch-refuse-" + mode["launch-refuse-end-".Length..];
        // Started as an engine's adapter is, with `--dap --workspace <dir>`, the fixture takes its mode from the environment.
        if (mode == "--dap") mode = Environment.GetEnvironmentVariable("HEXIDE_DAP_FIXTURE_MODE") ?? mode;
        var holdStartupThreads = mode.EndsWith("-startup", StringComparison.Ordinal);
        if (holdStartupThreads) mode = mode[..^8];
        var vb6Environment = mode == "vb6-environment";
        var erlEnvironment = mode == "erl-environment";
        var engineEnvironment = mode == "engine-environment";
        if (erlEnvironment || vb6Environment || engineEnvironment) mode = "exception";
        if (mode == "exit") { Console.Error.Write("adapter startup failed"); return 37; }
        // A failed test must not leave an orphan alive indefinitely.
        if (mode == "child") { await Task.Delay(TimeSpan.FromMinutes(1)); return 0; }
        if (mode == "malformed")
        {
            Console.Write("Content-Length: nope\r\n\r\n");
            Console.Out.Flush();
            await Task.Delay(Timeout.Infinite);
        }
        if (mode == "flood")
        {
            Console.Error.Write(new string('x', 256 * 1024));
            Console.Error.Write("stderr-end");
            Console.Error.Flush();
        }
        if (mode is "tree" or "orphan")
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add(typeof(Program).Assembly.Location);
            start.ArgumentList.Add("child");
            using var child = Process.Start(start)!;
            await Send(new { seq = 1, type = "event", @event = "ready", body = new { childId = child.Id } });
            if (mode == "orphan") return 0;
            await Task.Delay(Timeout.Infinite);
        }
        await Send(new { seq = 1, type = "event", @event = "ready" });
        if (mode == "hang") { await Task.Delay(Timeout.Infinite); return 0; }

        using var input = Console.OpenStandardInput();
        var one = new byte[1];
        int? heldLaunch = null;
        int? heldVariables = null;
        int? heldEvaluation = null;
        string callerValue = "42";
        JsonElement? heldBreakpoints = null;
        bool heldBreakpointsOnce = false;
        bool cursorContinued = false;
        bool refusedResume = false;
        int currentLine = 6;
        while (true)
        {
            var header = new StringBuilder();
            while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                if (await input.ReadAsync(one) == 0) return 0;
                header.Append((char)one[0]);
            }
            var length = int.Parse(header.ToString()[16..].Trim(), System.Globalization.CultureInfo.InvariantCulture);
            var body = new byte[length];
            // Disposal can close stdin between the header and body. Treat that like EOF in
            // the header above, so the fixture's exit code does not depend on write timing.
            try { await input.ReadExactlyAsync(body); }
            catch (EndOfStreamException) { return 0; }
            using var request = JsonDocument.Parse(body);
            if (mode == "silent") continue;
            if (mode.StartsWith("launch-refuse-", StringComparison.Ordinal))
            {
                var command = request.RootElement.GetProperty("command").GetString();
                var sequence = request.RootElement.GetProperty("seq").GetInt32();
                if (command == "launch") { heldLaunch = sequence; continue; }
                if (command == mode["launch-refuse-".Length..])
                {
                    await Send(new { seq = 4, type = "response", request_seq = heldLaunch,
                        command = "launch", success = false, message = "fixture launch refusal" },
                        endWithRefusal ? new { seq = 5, type = "event", @event = "terminated" } : null);
                    continue; // The refused adapter never answers this configuration request.
                }
                object reply = command == "initialize"
                    ? new { supportsConfigurationDoneRequest = true, exceptionBreakpointFilters = new[] { new { filter = "all", @default = true } } }
                    : new { };
                await Send(new { seq = 2, type = "response", request_seq = sequence, command, success = true, body = reply });
                if (command == "initialize") await Send(new { seq = 3, type = "event", @event = "initialized" });
                continue;
            }
            if (mode == "entry")
            {
                await StopAtEntry(request.RootElement);
                continue;
            }
            if (mode.StartsWith("error-", StringComparison.Ordinal))
            {
                await StopOnError(mode, request.RootElement);
                continue;
            }
            if (mode is "exception" or "exception-no-terminate" or "disconnect-late-event" or "disconnect-channel-event" or "disconnect-quiet")
            {
                // A program that prints, then stops at an unhandled error. Continuing re-runs the failing line and stops
                // there again, as an engine following VBA's F5 does.
                var command = request.RootElement.GetProperty("command").GetString();
                object reply = command switch
                {
                    "initialize" => new { supportsConfigurationDoneRequest = true, supportsExceptionInfoRequest = true,
                        supportsTerminateRequest = mode == "exception" },
                    "exceptionInfo" => new { exceptionId = "VBR00011", description = "Division by zero", breakMode = "Unhandled",
                        details = new { message = "Division by zero", typeName = "Run-time error" } },
                    _ => new { },
                };
                await Send(new { seq = 30, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(),
                    command, success = true, body = reply });
                // As debugpy does, before the program has printed anything.
                if (telemetry && command == "initialize") await Send(new { seq = 34, type = "event", @event = "output",
                    body = new { category = "telemetry", output = "adapter-telemetry" } });
                if (command == "initialize") await Send(new { seq = 31, type = "event", @event = "initialized" });
                if (command == "configurationDone")
                    await Send(new { seq = 32, type = "event", @event = "output", body = new { category = "stdout",
                        output = vb6Environment ? Environment.GetEnvironmentVariable("Configuration__Workspace__Language") + "\n"
                            + Environment.GetEnvironmentVariable("Configuration__Environment__ErlAfterErrClear") + "\n"
                            : erlEnvironment ? Environment.GetEnvironmentVariable("Configuration__Environment__ErlLineNumbering") + "\n"
                            : engineEnvironment ? Environment.GetEnvironmentVariable("Configuration__Environment__ExecutionEngine") + "\n" : "before\n" } });
                if (command is "configurationDone" or "continue")
                    await Send(new { seq = 33, type = "event", @event = "stopped",
                        body = new { threadId = 1, reason = "exception", description = "Division by zero" } });
                if (command == "terminate") await Send(new { seq = 34, type = "event", @event = "terminated" });
                if (command == "disconnect" && mode == "disconnect-channel-event")
                {
                    // debugpy closes its channel on stdin EOF, so a trailing send then fails (#4580).
                    var inputEnded = input.ReadAsync(one).AsTask();
                    await Task.Delay(TimeSpan.FromMilliseconds(30));
                    if (inputEnded.IsCompleted) return 1;
                    await Send(new { seq = 35, type = "event", @event = "debugpySockets", body = new { sockets = Array.Empty<object>() } });
                    return await inputEnded == 0 ? 0 : 1;
                }
                if (command == "disconnect" && mode == "disconnect-quiet")
                {
                    return await input.ReadAsync(one) == 0 ? 0 : 1;
                }
                if (command == "disconnect" && mode == "disconnect-late-event")
                {
                    // As debugpy 1.8.22 does: it answers disconnect, then reports its sockets in one more event (#3894).
                    // The pause lets a client that closes its end on the reply do so first, as it did on CI. .NET's console
                    // stream drops a write to a closed pipe silently, so the client's capture is what shows it arrived.
                    await Task.Delay(TimeSpan.FromMilliseconds(300));
                    await Send(new { seq = 35, type = "event", @event = "debugpySockets", body = new { sockets = Array.Empty<object>() } });
                    return 0;
                }
                if (command == "disconnect") return 0;
                continue;
            }
            if (mode.StartsWith("cursor", StringComparison.Ordinal) || mode is "run-control-delayed" or "run-control" or "run-control-running" or "run-control-end" or "goto" or "goto-empty" or "goto-refuse" or "goto-targets-refuse" or "invalidated" or "event-flood" or "terminated-flood" or "session" or "frames" or "frames-delayed" or "evaluate" or "evaluate-running" or "evaluate-output" or "evaluate-refusal" or "launch-options-all" or "conditions" or "conditions-running" or "hit-conditions" or "log-points" or "locals-tree" or "breakpoints" or "breakpoints-delayed" or "breakpoints-refuse-clear" or "resume-refusal" or "disconnect-held" or "disconnect-held-stderr" or "disconnect-unframed" or "saved-edits" or "saved-edits-refuse")
            {
                var command = request.RootElement.GetProperty("command").GetString();
                if (mode == "run-control-delayed" && command == "stepIn") continue;
                if (holdStartupThreads && command == "threads")
                {
                    await Send(new { seq = 27, type = "event", @event = "output", body = new { output = "startup-pending\n" } });
                    continue;
                }
                if (mode is "disconnect-held" or "disconnect-held-stderr" && command == "disconnect")
                {
                    await Send(new { seq = 26, type = "event", @event = "output", body = new { output = "disconnect-pending\n" } });
                    if (mode == "disconnect-held-stderr") await Console.Error.WriteAsync("fixture stderr");
                    await Task.Delay(TimeSpan.FromMinutes(1));
                    return 0;
                }
                if (mode == "disconnect-unframed" && command == "disconnect")
                {
                    using var output = Console.OpenStandardOutput();
                    await output.WriteAsync("disconnectRequest suspend: undefined, terminate: true\n"u8.ToArray());
                    await output.FlushAsync();
                    continue;
                }
                if (mode == "resume-refusal" && !refusedResume && command is "continue" or "next" or "stepIn" or "stepOut")
                {
                    refusedResume = true;
                    await Send(new { seq = 24, type = "event", @event = "output", body = new { output = "resume-pending\n" } });
                    await Send(new { seq = 25, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(),
                        command, success = false, message = "fixture resume refusal" });
                    continue;
                }
                // An adapter that applies the saved sources as it resumes, as RDCore's does (#7616): what each resume would apply is
                // printed before it is answered, read from the files when the request arrives, so a save made after the request
                // was sent shows as the old text. The refusing variant refuses the first resume, as RDCore refuses an edit.
                if (mode.StartsWith("saved-edits", StringComparison.Ordinal) && command is "continue" or "next" or "stepIn" or "stepOut" or "goto")
                {
                    foreach (var file in Directory.GetFiles(Environment.CurrentDirectory, "*.bas").Order(StringComparer.Ordinal))
                    {
                        var lines = File.ReadAllLines(file).Select(line => line.Trim()).Where(line => line.Length > 0);
                        await Send(new { seq = 50, type = "event", @event = "output", body = new { output =
                            $"resume {command} read {Path.GetFileName(file)}: {string.Join(" | ", lines)}\n" } });
                    }
                    if (mode == "saved-edits-refuse" && !refusedResume)
                    {
                        refusedResume = true;
                        await Send(new { seq = 51, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(),
                            command, success = false, message = "fixture refused the edit" });
                        continue;
                    }
                    if (command != "goto")
                    {
                        currentLine = 9;
                        await Send(new { seq = 52, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(),
                            command, success = true, body = new { } });
                        await Send(new { seq = 53, type = "event", @event = "stopped",
                            body = new { threadId = 1, reason = command == "continue" ? "breakpoint" : "step" } });
                        continue;
                    }
                }
                if (command is "gotoTargets" or "goto")
                {
                    var arguments = request.RootElement.GetProperty("arguments");
                    if (command == "goto" && mode != "goto-refuse") currentLine = arguments.GetProperty("targetId").GetInt32();
                    await Send(new { seq = 40, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(),
                        command, success = !(command == "goto" && mode == "goto-refuse" || command == "gotoTargets" && mode == "goto-targets-refuse"),
                        message = "fixture goto refusal", body = new { targets = mode == "goto-empty" ? Array.Empty<object>() :
                            new object[] { new { id = arguments.TryGetProperty("line", out var line) ? line.GetInt32() : 0, label = "first" }, new { id = 99, label = "second" } } } });
                    if (command == "goto" && mode != "goto-refuse")
                        await Send(new { seq = 41, type = "event", @event = "stopped", body = new { threadId = 1, reason = "goto" } });
                    continue;
                }
                if (command == "setBreakpoints")
                {
                    var lines = request.RootElement.GetProperty("arguments").GetProperty("breakpoints").EnumerateArray()
                        .Select(item => item.GetProperty("line").GetInt32()).ToArray();
                    if (mode == "breakpoints-delayed" && lines.Contains(30) && !heldBreakpointsOnce)
                    {
                        heldBreakpointsOnce = true;
                        heldBreakpoints = request.RootElement.Clone();
                        await Send(new { seq = 20, type = "event", @event = "output", body = new { output = "breakpoints-pending\n" } });
                        continue;
                    }
                    // A slow restore after a chatty stop: the client must keep delivering events while it waits. Held 1 s:
                    // this loop answers in order, so the stop's stackTrace waits behind it, inside run_to_cursor's wait.
                    if (mode == "cursor-chatty" && cursorContinued) await Task.Delay(TimeSpan.FromSeconds(1));
                    await ReplyBreakpoints(request.RootElement, mode == "breakpoints-refuse-clear" && lines.Length == 0);
                    continue;
                }
                if (command == "evaluate")
                {
                    var arguments = request.RootElement.GetProperty("arguments");
                    var expression = arguments.GetProperty("expression").GetString();
                    var frame = arguments.GetProperty("frameId").GetInt32();
                    var context = arguments.GetProperty("context").GetString();
                    if (mode == "invalidated" && expression?.StartsWith("invalidate:", StringComparison.Ordinal) == true)
                    {
                        callerValue = "99";
                        await Send(new { seq = 30, type = "event", @event = "invalidated",
                            body = JsonSerializer.Deserialize<JsonElement>(expression[11..]) });
                    }
                    // RDCore printed text and response order: https://github.com/hexide-io/HexIDE/issues/4323.
                    if (context == "repl" && (expression is "? output" or "? both" or "? flood" || expression?.StartsWith("? output:", StringComparison.Ordinal) == true))
                    {
                        if (expression!.StartsWith("? output:", StringComparison.Ordinal))
                        {
                            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                            while (!File.Exists(expression[9..])) await Task.Delay(10, deadline.Token);
                        }
                        if (expression == "? flood")
                            for (var i = 0; i < 10_000; i++)
                                await Send(new { seq = 10, type = "event", @event = "output", body = new { output = $"line {i}\n" } });
                        else await Send(new { seq = 10, type = "event", @event = "output", body = new { output = " 84 \n" } });
                        await Send(new { seq = 11, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(),
                            command, success = true, body = new { result = expression == "? both" ? "response" : "", variablesReference = 0 } });
                        continue;
                    }
                    if (expression == "wait")
                    {
                        heldEvaluation = request.RootElement.GetProperty("seq").GetInt32();
                        await Send(new { seq = 10, type = "event", @event = "output", body = new { output = "evaluation-pending\n" } });
                        continue;
                    }
                    if (expression == "callerValue = 99" && frame == 7) callerValue = "99";
                    await Send(new { seq = 11, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(),
                        command, success = mode != "evaluate-refusal" && expression != "reject" && context is "repl" or "watch" or "hover",
                        message = "fixture refusal", body = new { result = mode == "invalidated" && expression == "value" ? callerValue : $"frame:{frame}:{expression}", type = "Long", variablesReference = expression == "aggregate" ? 8 : 0 } });
                    continue;
                }
                if (mode == "frames-delayed" && command == "variables" &&
                    request.RootElement.GetProperty("arguments").GetProperty("variablesReference").GetInt32() == 8)
                {
                    heldVariables = request.RootElement.GetProperty("seq").GetInt32();
                    await Send(new { seq = 7, type = "event", @event = "output", body = new { output = "caller-pending\n" } });
                    continue;
                }
                if (mode.StartsWith("cursor", StringComparison.Ordinal) && command == "continue") currentLine = mode == "cursor-first" ? 6 : 19;
                if (mode.StartsWith("run-control", StringComparison.Ordinal) && command is "next" or "stepIn" or "stepOut" or "pause" or "continue")
                    currentLine = 9;
                if (mode == "event-flood" && command is "stackTrace" or "continue")
                {
                    for (var i = 0; i < 10_000; i++)
                        await Send(new { seq = 100 + i, type = "event", @event = "output", body = new { output = $"line {i}\n" } });
                }
                if (command == "threads" && (refuseThreads || endAtThreads is not null))
                {
                    if (endAtThreads is not null)
                    {
                        for (var i = 0; i < 500; i++)
                            await Send(new { seq = 100 + i, type = "event", @event = "output", body = new { output = $"line {i}\n" } });
                        await Send(new { seq = 4, type = "event", @event = "terminated" });
                        if (endAtThreads == "start-end-close") return 0;
                    }
                    await Send(new { seq = 2, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(), command,
                        success = false, message = "fixture threads refusal" });
                    continue;
                }
                object reply = command switch
                {
                    "initialize" => new { supportsConfigurationDoneRequest = true, supportsGotoTargetsRequest = mode.StartsWith("goto", StringComparison.Ordinal) || mode.StartsWith("saved-edits", StringComparison.Ordinal), supportsConditionalBreakpoints = mode is "conditions" or "conditions-running" or "launch-options-all" || mode.StartsWith("cursor", StringComparison.Ordinal) || mode.StartsWith("saved-edits", StringComparison.Ordinal), supportsHitConditionalBreakpoints = mode is "hit-conditions" or "launch-options-all" or "cursor-options", supportsLogPoints = mode is "log-points" or "launch-options-all" or "cursor-options", supportsEvaluateForHovers = mode is "invalidated" or "evaluate" or "evaluate-running" },
                    "threads" => new { threads = new[] { new { id = 1, name = "Main" } } },
                    "stackTrace" when mode != "session" => new { stackFrames = new[]
                    {
                        new { id = 0, name = "Callee", line = currentLine, column = 1, source = new { path = Path.GetFullPath("Callee.bas") } },
                        new { id = 7, name = "Caller", line = mode == "invalidated" && callerValue == "99" ? 13 : 12, column = 1, source = new { path = Path.GetFullPath("Caller.bas") } },
                    } },
                    "scopes" when mode != "session" => new { scopes = new[] { new { name = "Locals", variablesReference = request.RootElement.GetProperty("arguments").GetProperty("frameId").GetInt32() + 1, expensive = false } } },
                    "variables" when mode == "locals-tree" => new { variables =
                        request.RootElement.GetProperty("arguments").GetProperty("variablesReference").GetInt32() == 1
                            ? new[] { new { name = "aggregate", value = "Object", type = "Object", variablesReference = 8 } }
                            : new[] { new { name = "self", value = "Object", type = "Object", variablesReference = 8 } } },
                    "variables" when mode != "session" => FrameVariables(request.RootElement.GetProperty("arguments").GetProperty("variablesReference").GetInt32(), callerValue),
                    "stackTrace" => new { stackFrames = new[] { new { id = 0, name = "Main", line = 6, column = 1 } } },
                    "scopes" => new { scopes = new[] { new { name = "Locals", variablesReference = 1, expensive = false } } },
                    "variables" => new { variables = new[] { new { name = "answer", value = "41", type = "Long", variablesReference = 0 } } },
                    _ => new { },
                };
                await Send(new { seq = 2, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(), command, success = true, body = reply });
                if (command == "initialize") await Send(new { seq = 3, type = "event", @event = "initialized" });
                if (mode is "cursor" or "cursor-first" or "cursor-chatty" or "cursor-options" && command == "continue")
                {
                    cursorContinued = true;
                    await Send(new { seq = 44, type = "event", @event = "stopped", body = new { threadId = 1, reason = "breakpoint" } });
                    // Output sent before the restore can be answered. Few enough never to fill the client's queue (256), so
                    // the test reads delivery order, not a race between this pipe and the client's UI thread (#4159).
                    if (mode == "cursor-chatty")
                        for (var i = 0; i < 20; i++)
                            await Send(new { seq = 45, type = "event", @event = "output", body = new { output = $"chatter {i}\n" } });
                }
                if (startEnded && command == (endsAtOnce ? "configurationDone" : "pause"))
                {
                    await Send(new { seq = 4, type = "event", @event = "terminated" });
                    if (mode == "start-ended-gone") return 0;
                }
                if (command == "configurationDone" && !startRunning && !startEnded || command == "next" || mode.StartsWith("run-control", StringComparison.Ordinal) && command is "stepIn" or "stepOut" or "pause" || mode == "run-control" && command == "continue")
                    await Send(new { seq = 4, type = "event", @event = "stopped", body = new { threadId = 1, reason = "breakpoint" } });
                if (command == "next" && mode.StartsWith("breakpoints", StringComparison.Ordinal))
                {
                    await Send(new { seq = 23, type = "event", @event = "breakpoint", body = new
                    { reason = "changed", breakpoint = new { id = 120, verified = true, line = 21, message = "now bound" } } });
                }
                if (heldBreakpoints is { } delayed && command is "next" or "disconnect")
                {
                    await ReplyBreakpoints(delayed);
                    heldBreakpoints = null;
                }
                if (command == "continue" && mode is not ("evaluate-running" or "run-control" or "run-control-running" or "cursor" or "cursor-first" or "cursor-chatty" or "cursor-options" or "conditions-running"))
                {
                    await Send(new { seq = 5, type = "event", @event = "output", body = new { output = "42\n" } });
                    await Send(new { seq = 6, type = "event", @event = "terminated" });
                }
                if (heldVariables is { } held && command is "variables" or "next" or "continue")
                {
                    await Send(new { seq = 8, type = "response", request_seq = held, command = "variables", success = true, body = FrameVariables(8) });
                    heldVariables = null;
                }
                if (heldEvaluation is { } evaluation && command is "scopes" or "next" or "continue" or "disconnect")
                {
                    await Send(new { seq = 12, type = "response", request_seq = evaluation, command = "evaluate", success = true,
                        body = new { result = "obsolete-evaluation", variablesReference = 0 } });
                    heldEvaluation = null;
                }
                if (mode == "terminated-flood" && command == "continue")
                    for (var i = 0; i < 10_000; i++)
                        await Send(new { seq = 100 + i, type = "event", @event = "output", body = new { output = $"line {i}\n" } });
                if (command == "disconnect") return 0;
                continue;
            }
            await Send(new
            {
                seq = 2, type = "response", request_seq = request.RootElement.GetProperty("seq").GetInt32(),
                command = request.RootElement.GetProperty("command").GetString(), success = true,
                body = new { arguments = args.Skip(1), cwd = Environment.CurrentDirectory,
                    environment = Environment.GetEnvironmentVariable("HEXIDE_DAP_FIXTURE_VALUE") }
            });
            if (mode == "reply-exit") return 0;
        }
    }

    private static object FrameVariables(int reference, string callerValue = "42") => new
    {
        variables = new[] { new { name = reference == 8 ? "callerValue" : "calleeValue", value = reference == 8 ? callerValue : "41", type = "Long", variablesReference = 0 } },
    };

    private static Task ReplyBreakpoints(JsonElement request, bool refuse = false) => Send(new
    {
        seq = 22, type = "response", request_seq = request.GetProperty("seq").GetInt32(), command = "setBreakpoints",
        success = !refuse, message = "cannot clear fixture breakpoints",
        body = new { breakpoints = request.GetProperty("arguments").GetProperty("breakpoints").EnumerateArray().Select(item =>
        {
            var line = item.GetProperty("line").GetInt32();
            return new { id = line + 100, line = line == 10 ? 11 : line, verified = line != 20, message = line == 20 ? "no executable statement" : "" };
        }).ToArray() }
    });

    private static bool stopsOnEntry;

    /// <summary>
    /// Prints its launch arguments, then stops at the first line if they say <c>stopOnEntry</c>, as many adapters do, and runs to its
    /// end if they don't (#8927).
    /// </summary>
    private static async Task StopAtEntry(JsonElement request)
    {
        var command = request.GetProperty("command").GetString();
        if (command == "launch")
        {
            var arguments = request.GetProperty("arguments");
            stopsOnEntry = arguments.TryGetProperty("stopOnEntry", out var stop) && stop.ValueKind == JsonValueKind.True;
            await Send(new { seq = 70, type = "event", @event = "output", body = new { output = $"launch: {arguments.GetRawText()}\n" } });
        }
        object reply = command switch
        {
            "initialize" => new { supportsConfigurationDoneRequest = true },
            "threads" => new { threads = new[] { new { id = 1, name = "Main" } } },
            "stackTrace" => new { stackFrames = new[] { new { id = 7, name = "Main", line = 3, column = 1,
                source = new { path = Path.GetFullPath("Callee.bas") } } } },
            "scopes" => new { scopes = Array.Empty<object>() },
            _ => new { },
        };
        await Send(new { seq = 71, type = "response", request_seq = request.GetProperty("seq").GetInt32(), command, success = true, body = reply });
        if (command == "initialize") await Send(new { seq = 72, type = "event", @event = "initialized" });
        if (command == "configurationDone" && stopsOnEntry)
            await Send(new { seq = 73, type = "event", @event = "stopped", body = new { threadId = 1, reason = "entry" } });
        else if (command is "configurationDone" or "continue")
            await Send(new { seq = 74, type = "event", @event = "terminated" });
    }

    private static bool errorStarted;
    private static bool invalidatedOnce;

    /// <summary>
    /// A program that stops on an error, and again on the same one at each continue, while a step gets past it (#8922). What the adapter
    /// says of the error is debugpy's for "error-stop", and for "error-stop-words" only in the stop itself. "error-stop-held" never
    /// answers exceptionInfo, "error-stop-refused" refuses it, "error-stop-silent" says nothing, and "error-stop-flood" says too much.
    /// "error-stop-passed" stops elsewhere right behind the error, and "error-stop-invalidated" throws its first answer away.
    /// "error-filters" offers exception filters, prints the ones it's given, and stays running after a continue (#8925);
    /// "error-filters-refused" refuses them once the program has started.
    /// </summary>
    private static async Task StopOnError(string mode, JsonElement request)
    {
        var command = request.GetProperty("command").GetString();
        var sequence = request.GetProperty("seq").GetInt32();
        if (command == "exceptionInfo" && mode == "error-stop-held")
        {
            await Send(new { seq = 60, type = "event", @event = "output", body = new { output = "info-pending\n" } });
            return;
        }
        if (command == "exceptionInfo" && mode == "error-stop-invalidated" && !invalidatedOnce)
        {
            invalidatedOnce = true;
            await Send(new { seq = 66, type = "event", @event = "invalidated", body = new { areas = new[] { "all" } } });
        }
        var silent = mode == "error-stop-silent";
        var filters = mode.StartsWith("error-filters", StringComparison.Ordinal);
        if (command == "setExceptionBreakpoints")
            await Send(new { seq = 65, type = "event", @event = "output", body = new { output =
                "filters: " + string.Join(",", request.GetProperty("arguments").GetProperty("filters").EnumerateArray()) + "\n" } });
        errorStarted |= command == "configurationDone";
        object reply = command switch
        {
            "initialize" when filters => new { supportsConfigurationDoneRequest = true, exceptionBreakpointFilters = new object[]
                { new { filter = "raised", label = "Raised" }, new { filter = "uncaught", label = "Uncaught", @default = true } } },
            "initialize" => new { supportsConfigurationDoneRequest = true, supportsExceptionInfoRequest = mode != "error-stop-words" && !silent },
            "threads" => new { threads = new[] { new { id = 1, name = "Main" } } },
            "stackTrace" => new { stackFrames = new[] { new { id = 7, name = "Main", line = 6, column = 1,
                source = new { path = Path.GetFullPath("Callee.bas") } } } },
            "scopes" => new { scopes = Array.Empty<object>() },
            "exceptionInfo" when mode == "error-stop-flood" => new { exceptionId = "Long\u202e", breakMode = "always",
                description = "first\r\n\r\nsecond\u0007 " + new string('x', 100_000) },
            "exceptionInfo" => new { exceptionId = "ZeroDivisionError", breakMode = "always", description = "a longer sentence",
                details = new { message = "division by zero" } },
            _ => new { },
        };
        await Send(new { seq = 61, type = "response", request_seq = sequence, command,
            success = !(command == "exceptionInfo" && mode == "error-stop-refused" ||
                command == "setExceptionBreakpoints" && mode == "error-filters-refused" && errorStarted), message = "fixture refusal", body = reply });
        if (command == "initialize") await Send(new { seq = 62, type = "event", @event = "initialized" });
        if (command == "configurationDone" || command == "continue" && !filters)
        {
            if (mode == "error-stop-passed")
                await Send(new { seq = 67, type = "event", @event = "output", body = new { output = "two stops\n" } });
            await Send(new { seq = 63, type = "event", @event = "stopped", body = silent || mode == "error-stop-invalidated"
                ? (object)new { threadId = 1, reason = "exception" }
                : new { threadId = 1, reason = "exception", text = "ZeroDivisionError", description = "division by zero" } });
        }
        if (command == "next" || command == "configurationDone" && mode == "error-stop-passed")
            await Send(new { seq = 64, type = "event", @event = "stopped", body = new { threadId = 1, reason = "step" } });
    }

    private static async Task Send(object value, object? next = null)
    {
        var output = Console.OpenStandardOutput();
        await output.WriteAsync(next is null ? Framed(value) : [.. Framed(value), .. Framed(next)]);
        await output.FlushAsync();
    }

    private static byte[] Framed(object value)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(value);
        return [.. Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n"), .. body];
    }
}
