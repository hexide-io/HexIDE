using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;

namespace HexIDE.McpBridge;

/// <summary>
/// Relays an MCP client's stdio to the session's IDE, and keeps the client's session through the IDE starting late,
/// stopping and restarting (#6843; design §2).
/// <list type="bullet">
/// <item>The relay answers <c>initialize</c> itself, so a client connects whether or not an IDE is running.</item>
/// <item>On each connection to an IDE it replays the client's <c>initialize</c> there, then tells the client
/// <c>notifications/tools/list_changed</c>, so tools a rebuild added are listed again without reconnecting the
/// client.</item>
/// <item>A call it can't deliver comes back as a tool error saying why: no IDE answered, the pipe belongs to someone else,
/// or the IDE closed the connection mid-call. It never ends the client's connection for those.</item>
/// </list>
/// Measured against a prototype with Claude Code 2.1.339 as the client (the change's measurement folder).
/// </summary>
internal sealed class Relay
{
    private readonly Func<CancellationToken, Task<ConnectOutcome>> connect;
    private readonly TextReader clientIn;
    private readonly Stream clientOut;
    private readonly string session;
    private readonly TimeSpan wait;
    private readonly SemaphoreSlim clientWrite = new(1, 1);
    private readonly ConcurrentDictionary<string, (JsonNode? Id, string Method)> pending = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonNode>> replays = new();
    private TaskCompletionSource connected = NewSignal();
    private JsonNode? clientInitialize;
    private Stream? ide;
    private string? lastRefusal;
    private int replayCount;

    internal Relay(Func<CancellationToken, Task<ConnectOutcome>> connect, TextReader clientIn, Stream clientOut, string session,
        TimeSpan wait)
    {
        this.connect = connect;
        this.clientIn = clientIn;
        this.clientOut = clientOut;
        this.session = session;
        this.wait = wait;
    }

    /// <summary>How long a reconnect waits between attempts.</summary>
    internal TimeSpan RetryInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Runs until the client closes its input.</summary>
    internal async Task RunAsync(CancellationToken cancellation)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var reconnecting = Task.Run(() => ConnectLoopAsync(stop.Token), stop.Token);
        try
        {
            while (await clientIn.ReadLineAsync(cancellation).ConfigureAwait(false) is { } line)
            {
                if (line.Length == 0)
                    continue;
                JsonNode? message;
                try
                {
                    message = JsonNode.Parse(line);
                }
                catch (System.Text.Json.JsonException)
                {
                    await ToClientAsync(Error(null, -32700, "The bridge couldn't parse that message as JSON.")).ConfigureAwait(false);
                    continue;
                }
                if (message is JsonObject request)
                    await FromClientAsync(request, line, cancellation).ConfigureAwait(false);
            }
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            if (ide is { } open)
                await open.DisposeAsync().ConfigureAwait(false);
            try
            {
                await reconnecting.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private async Task FromClientAsync(JsonObject message, string line, CancellationToken cancellation)
    {
        var method = message["method"]?.GetValue<string>();
        var id = message["id"];
        switch (method)
        {
            case "initialize" when id is not null:
                clientInitialize = message["params"]?.DeepClone() ?? new JsonObject();
                await ToClientAsync(Result(id, new JsonObject
                {
                    ["protocolVersion"] = clientInitialize["protocolVersion"]?.DeepClone() ?? "2025-06-18",
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = true } },
                    ["serverInfo"] = new JsonObject
                    {
                        ["name"] = "hexide-bridge",
                        ["version"] = typeof(Relay).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0",
                    },
                })).ConfigureAwait(false);
                return;
            case "notifications/initialized":
                return;
            case "ping" when id is not null:
                await ToClientAsync(Result(id, new JsonObject())).ConfigureAwait(false);
                return;
        }

        var target = ide;
        if (target is null && id is not null)
        {
            if (method == "tools/list")
            {
                // No IDE yet: no tools. The client is told when an IDE's tools arrive.
                await ToClientAsync(Result(id, new JsonObject { ["tools"] = new JsonArray() })).ConfigureAwait(false);
                return;
            }
            var ready = connected.Task;
            if (await Task.WhenAny(ready, Task.Delay(wait, cancellation)).ConfigureAwait(false) != ready || ide is null)
            {
                await ToClientAsync(Undeliverable(id, method, lastRefusal ??
                    $"HexIDE isn't running for automation session '{session}': nothing answered within {wait.TotalSeconds:0} s. " +
                    "Start the IDE with automation on, then retry.")).ConfigureAwait(false);
                return;
            }
            target = ide;
        }
        if (target is null)
            return; // a notification with no IDE to hear it

        if (id is not null && method is not null)
            pending[id.ToJsonString()] = (id.DeepClone(), method);
        try
        {
            await target.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), cancellation).ConfigureAwait(false);
            await target.FlushAsync(cancellation).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // The reader sees the same loss and answers what's pending.
        }
    }

    private async Task ConnectLoopAsync(CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            if (ide is null && clientInitialize is not null)
            {
                switch (await connect(cancellation).ConfigureAwait(false))
                {
                    case ConnectOutcome.Connected { Stream: var stream }:
                        if (await HandshakeAsync(stream, cancellation).ConfigureAwait(false))
                        {
                            lastRefusal = null;
                            ide = stream;
                            connected.TrySetResult();
                            await ToClientAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/tools/list_changed" })
                                .ConfigureAwait(false);
                        }
                        else
                            await stream.DisposeAsync().ConfigureAwait(false);
                        break;
                    case ConnectOutcome.Refused { Message: var message }:
                        lastRefusal = message;
                        break;
                    default:
                        lastRefusal = null;
                        break;
                }
            }
            await Task.Delay(RetryInterval, cancellation).ConfigureAwait(false);
        }
    }

    /// <summary>Replays the client's <c>initialize</c> to a newly reached IDE, and starts reading what it sends.</summary>
    private async Task<bool> HandshakeAsync(Stream stream, CancellationToken cancellation)
    {
        var replayId = $"bridge-initialize-{Interlocked.Increment(ref replayCount)}";
        var answered = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        replays[replayId] = answered;
        _ = Task.Run(() => ReadIdeAsync(stream, cancellation), CancellationToken.None);
        try
        {
            await WriteLineAsync(stream, new JsonObject
            {
                ["jsonrpc"] = "2.0", ["id"] = replayId, ["method"] = "initialize", ["params"] = clientInitialize!.DeepClone(),
            }, cancellation).ConfigureAwait(false);
            await answered.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellation).ConfigureAwait(false);
            await WriteLineAsync(stream, new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }, cancellation)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or TimeoutException)
        {
            return false;
        }
        finally
        {
            replays.TryRemove(replayId, out _);
        }
    }

    private async Task ReadIdeAsync(Stream stream, CancellationToken cancellation)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false), leaveOpen: true);
        try
        {
            while (await reader.ReadLineAsync(cancellation).ConfigureAwait(false) is { } line)
            {
                JsonNode? message;
                try
                {
                    message = JsonNode.Parse(line);
                }
                catch (System.Text.Json.JsonException)
                {
                    continue;
                }
                if (message is not JsonObject reply)
                    continue;
                if (reply["id"] is JsonValue value && value.TryGetValue<string>(out var text) && replays.TryRemove(text, out var waiter))
                {
                    waiter.TrySetResult(reply);
                    continue;
                }
                if (reply["id"] is { } id && reply["method"] is null)
                    pending.TryRemove(id.ToJsonString(), out _);
                await ToClientAsync(reply).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
        }

        if (ReferenceEquals(ide, stream))
        {
            ide = null;
            connected = NewSignal();
        }
        await stream.DisposeAsync().ConfigureAwait(false);
        if (cancellation.IsCancellationRequested)
            return;
        foreach (var (key, (id, method)) in pending.ToArray())
        {
            if (pending.TryRemove(key, out _))
                await ToClientAsync(Undeliverable(id, method,
                    $"HexIDE closed the connection for automation session '{session}' while '{method}' was running: the IDE " +
                    "exited or restarted. Retry once it's back.")).ConfigureAwait(false);
        }
    }

    /// <summary>A tool call gets a tool error the client shows as the call's result; any other request a JSON-RPC error.</summary>
    private static JsonObject Undeliverable(JsonNode? id, string? method, string text) => method == "tools/call"
        ? Result(id, new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
            ["isError"] = true,
        })
        : Error(id, -32000, text);

    private static JsonObject Result(JsonNode? id, JsonNode result) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["result"] = result };

    private static JsonObject Error(JsonNode? id, int code, string text) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["error"] = new JsonObject { ["code"] = code, ["message"] = text } };

    private async Task ToClientAsync(JsonNode message)
    {
        var bytes = Encoding.UTF8.GetBytes(message.ToJsonString() + "\n");
        await clientWrite.WaitAsync().ConfigureAwait(false);
        try
        {
            await clientOut.WriteAsync(bytes).ConfigureAwait(false);
            await clientOut.FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            clientWrite.Release();
        }
    }

    private static async Task WriteLineAsync(Stream stream, JsonNode message, CancellationToken cancellation)
    {
        await stream.WriteAsync(Encoding.UTF8.GetBytes(message.ToJsonString() + "\n"), cancellation).ConfigureAwait(false);
        await stream.FlushAsync(cancellation).ConfigureAwait(false);
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
