// Prototype for #3658: a stdio MCP server that a client launches, relaying to the IDE over a current-user-only pipe.
// The bridge owns the client's session: it answers initialize itself, so the IDE behind it can start late, stop and
// restart without the client seeing a transport error. On each (re)connection it replays the client's initialize to
// the IDE, then tells the client the tool list changed. Not product code.
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;

var pipeName = Arg("--pipe") ?? "hexide-proto";
// Errors name the session, never the pipe: a pipe name carries the OS user name, and errors land in client transcripts.
var session = Arg("--session") ?? "default";
string? refusal = null;
var waitSeconds = int.Parse(Arg("--wait") ?? "5");
var logPath = Arg("--log");
var stdout = Console.OpenStandardOutput();
var stdoutLock = new object();
var stateLock = new SemaphoreSlim(1, 1);
var pending = new ConcurrentDictionary<string, string>();
JsonNode? clientInitParams = null;
var initialized = false;
StreamWriter? toServer = null;
var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var connections = 0;
var initCounter = 0;
var replayWaiters = new ConcurrentDictionary<string, TaskCompletionSource>();

string? Arg(string name) => args.SkipWhile(a => a != name).Skip(1).FirstOrDefault();

void Log(string s)
{
    var line = $"[bridge {Environment.ProcessId} {DateTime.UtcNow:HH:mm:ss.fff}] {s}";
    if (logPath is not null) lock (stdoutLock) File.AppendAllText(logPath, line + Environment.NewLine);
}

void ToClient(JsonNode message)
{
    var bytes = Encoding.UTF8.GetBytes(message.ToJsonString() + "\n");
    lock (stdoutLock) { stdout.Write(bytes); stdout.Flush(); }
    Log($"-> client {Describe(message)}");
}

string Describe(JsonNode m) =>
    $"{m["method"]?.GetValue<string>() ?? (m["error"] is not null ? "error" : "result")} id={m["id"]?.ToJsonString() ?? "-"}" +
    (m["error"]?["message"] is { } e ? $" ({e})" : "");

JsonNode Error(JsonNode? id, string text) => new JsonObject
{
    ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(),
    ["error"] = new JsonObject { ["code"] = -32000, ["message"] = text },
};

// Keep trying to reach the IDE. Each success replays the handshake and announces a changed tool list.
async Task ConnectLoop()
{
    while (true)
    {
        if (toServer is null && clientInitParams is not null)
        {
            var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.ConnectAsync(500);
                connections++;
                Log($"connected to pipe '{pipeName}' (connection {connections})");
                var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                var reader = new StreamReader(pipe, new UTF8Encoding(false));
                _ = Task.Run(() => ReadServer(reader, pipe));
                var id = $"bridge-init-{++initCounter}";
                var replay = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                replayWaiters[id] = replay;
                await writer.WriteLineAsync(new JsonObject
                {
                    ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = "initialize", ["params"] = clientInitParams.DeepClone(),
                }.ToJsonString());
                await replay.Task.WaitAsync(TimeSpan.FromSeconds(10));
                await writer.WriteLineAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
                toServer = writer;
                connected.TrySetResult();
                ToClient(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/tools/list_changed" });
            }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
            {
                await pipe.DisposeAsync();
                refusal = e is UnauthorizedAccessException ? e.Message : null;
                if (refusal is not null) Log($"refused by pipe '{pipeName}': {e.Message}");
            }
        }
        await Task.Delay(1000);
    }
}

async Task ReadServer(StreamReader reader, Stream pipe)
{
    try
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            var message = JsonNode.Parse(line)!;
            var id = message["id"]?.ToJsonString();
            if (message["id"] is JsonValue v && v.TryGetValue<string>(out var s) && replayWaiters.TryRemove(s, out var waiter))
            {
                Log($"<- server replayed initialize answered: {message["result"]?["protocolVersion"]}");
                waiter.TrySetResult();
                continue;
            }
            if (id is not null && message["method"] is null) pending.TryRemove(id, out _);
            Log($"<- server {Describe(message)}");
            ToClient(message);
        }
    }
    catch (IOException) { }
    Log("pipe closed by the IDE");
    toServer = null;
    connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    foreach (var (id, method) in pending.ToArray())
    {
        pending.TryRemove(id, out _);
        ToClient(Error(JsonNode.Parse(id), $"HexIDE closed the connection while '{method}' was running: the IDE exited or restarted. Retry once it is back."));
    }
    await pipe.DisposeAsync();
}

_ = Task.Run(ConnectLoop);
var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
while (await stdin.ReadLineAsync() is { } line)
{
    var message = JsonNode.Parse(line)!;
    var method = message["method"]?.GetValue<string>();
    var id = message["id"];
    Log($"<- client {Describe(message)}");
    if (method == "initialize")
    {
        clientInitParams = message["params"]?.DeepClone() ?? new JsonObject();
        ToClient(new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = id!.DeepClone(),
            ["result"] = new JsonObject
            {
                ["protocolVersion"] = clientInitParams["protocolVersion"]?.DeepClone() ?? "2025-06-18",
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = true } },
                ["serverInfo"] = new JsonObject { ["name"] = "hexide-bridge-proto", ["version"] = "0.1" },
            },
        });
        continue;
    }
    if (method == "notifications/initialized") { initialized = true; continue; }
    if (method == "ping") { ToClient(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id!.DeepClone(), ["result"] = new JsonObject() }); continue; }
    var writer = toServer;
    if (writer is null && id is not null)
    {
        if (method == "tools/list")
        {
            ToClient(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = new JsonObject { ["tools"] = new JsonArray() } });
            continue;
        }
        var ready = connected.Task;
        if (await Task.WhenAny(ready, Task.Delay(TimeSpan.FromSeconds(waitSeconds))) != ready || toServer is null)
        {
            ToClient(Error(id, refusal is not null
                ? $"Refused to connect: the automation pipe for session '{session}' belongs to another user account, so it isn't your HexIDE. ({refusal})"
                : $"HexIDE isn't running for session '{session}': nothing answered within {waitSeconds} s. Start the IDE with automation on, then retry."));
            continue;
        }
        writer = toServer;
    }
    if (writer is null) continue;
    if (id is not null && method is not null) pending[id.ToJsonString()] = method;
    await writer.WriteLineAsync(line);
}
Log("client closed stdin; exiting");
