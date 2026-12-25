using System.Net;
using System.Net.WebSockets;
using HexIDE.Redaction;
using Microsoft.Extensions.Logging;
using StreamJsonRpc;

namespace HexIDE.Lsp;

/// <summary>Which side of a WebSocket connection HexIDE takes.</summary>
public enum WebSocketRole
{
    Connect,
    Listen,
}

/// <summary>
/// Network transport: speaks LSP as JSON-RPC over a WebSocket (WebSocket framing — one JSON-RPC
/// message per WebSocket message, no Content-Length headers). Used for the browser-online topology
/// and for remote desktop/mobile; on the only currently-runnable head (desktop) it is opt-in via the
/// a configuration entry declaring <c>"transport": "websocket"</c> and an endpoint.
/// </summary>
/// <remarks>
/// The WebSocket can drop without this transport observing it directly — StreamJsonRpc owns the
/// receive loop — so a drop is surfaced to the client via <c>JsonRpc.Disconnected</c>, not via
/// <see cref="Closed"/>. <see cref="CanReconnect"/> is therefore true, and the client re-establishes the connection.
/// </remarks>
public sealed class WebSocketLspTransport : ILspTransport
{
    private readonly string _endpoint;

    // The endpoint as every log line and failure names it: a user name, password or parameter value in the
    // configured address is a credential, and a failure reaches the log, the capture and the window (#7652).
    private readonly string _shown;
    private readonly ILogger<WebSocketLspTransport> _logger;
    private WebSocket? _socket;
    private HttpListener? _listener;
    private readonly WebSocketRole _role;

    public WebSocketLspTransport(string endpoint, ILogger<WebSocketLspTransport> logger,
        WebSocketRole role = WebSocketRole.Connect)
    {
        _endpoint = endpoint;
        _shown = EndpointCredentials.MaskEndpoint(endpoint);
        _role = role;
        _logger = logger;
    }

    public bool IsAlive => _socket is { State: WebSocketState.Open };

    /// <summary>
    /// A failure to connect or listen, logged with the endpoint masked (#7652). Warning carries each exception's type
    /// and its message with the endpoint's secrets scrubbed, inner ones included. The exception itself goes to Debug
    /// only: its text and its inner exceptions' text can repeat a secret, and a log is attached to bug reports.
    /// </summary>
    internal static void LogFailure(ILogger logger, string what, string shown, string endpoint, Exception ex)
    {
        var reasons = new List<string>();
        for (var e = ex; e is not null; e = e.InnerException)
            reasons.Add($"{e.GetType().Name}: {EndpointCredentials.Scrub(e.Message, endpoint)}");

        logger.LogWarning("WebSocket LSP {What} failed ({Uri}) — LSP unavailable: {Reason}",
            what, shown, string.Join(" -> ", reasons));
        logger.LogDebug(ex, "WebSocket LSP {What} failed ({Uri})", what, shown);
    }

    /// <summary>Why the last connect attempt failed, in this transport's words. See ILspTransport.</summary>
    public string? LastFailure { get; private set; }

    /// <summary>
    /// The whole process half, and the framing with it.
    /// </summary>
    /// <remarks>
    /// There is no child process here and no byte stream beneath the messages — the socket carries message
    /// boundaries itself, so there are no length headers to read even in principle. This is the transport
    /// where a record is most obviously partial, and least obviously so to a reader who is not told.
    /// </remarks>
    public string? Unobservable =>
        "This server is reached over a network socket, so it has no process here: no start, no exit code, "
        + "and no standard error. Messages are captured in full.";

    public bool CanReconnect => true;

    // A WebSocket drop is detected via JsonRpc.Disconnected (StreamJsonRpc owns the receive loop),
    // so this transport never raises Closed itself — the accessors are intentionally no-ops.
    public event EventHandler? Closed { add { } remove { } }

    // No process on this side of the socket, so there is never anything to report. Unobservable says so
    // in words the reader sees, which is the half that matters.
    public event EventHandler<TransportNotice>? Notice { add { } remove { } }

    public async Task<IJsonRpcMessageHandler?> ConnectAsync(IJsonRpcMessageFormatter formatter, CancellationToken cancellationToken = default)
    {
        _listener?.Close();
        _listener = null;
        if (!Uri.TryCreate(_endpoint, UriKind.Absolute, out var uri))
        {
            // A malformed endpoint degrades to "LSP disabled" rather than crashing IDE startup.
            _logger.LogWarning("Invalid WebSocket LSP endpoint '{Endpoint}' — LSP unavailable.", _shown);
            LastFailure = $"'{_shown}' is not a valid absolute URL";
            return null;
        }

        // Drop any previous socket (reconnect) so the server side observes the close and frees up,
        // rather than leaking a half-open connection.
        var previous = Interlocked.Exchange(ref _socket, null);
        if (previous is not null)
        {
            try { previous.Abort(); } catch { /* ignore */ }
            previous.Dispose();
        }

        if (_role == WebSocketRole.Listen)
            return await AcceptAsync(uri, formatter, cancellationToken);

        var socket = new ClientWebSocket();
        // A server on this computer is dialled directly: a proxy looks for the address on its own computer.
        if (uri.IsLoopback) socket.Options.Proxy = null;
        try
        {
            _logger.LogInformation("Connecting to VB LSP server over WebSocket: {Uri}", _shown);
            // Bound the connect so a wedged/unreachable endpoint fails fast (and the reconnect loop
            // can retry) instead of hanging on the ~2-minute default HTTP connect timeout.
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectCts.CancelAfter(TimeSpan.FromSeconds(10));
            await socket.ConnectAsync(uri, connectCts.Token);
        }
        catch (Exception ex)
        {
            // Graceful absence — the IDE runs with LSP features disabled (or, on reconnect, retries).
            LogFailure(_logger, "connect", _shown, _endpoint, ex);
            LastFailure = $"could not connect to {_shown}: {EndpointCredentials.Scrub(ex.Message, _endpoint)}";
            socket.Dispose();
            return null;
        }

        _socket = socket;
        // 3-arg ctor is required: the 1-/2-arg overloads default to the Newtonsoft formatter, which
        // would bypass the shared AOT-safe SystemTextJsonFormatter + LspJsonContext.
        return new WebSocketMessageHandler(socket, formatter);
    }

    private async Task<IJsonRpcMessageHandler?> AcceptAsync(
        Uri uri, IJsonRpcMessageFormatter formatter, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var listener = new HttpListener();
        _listener = listener;
        string? refused = null;
        try
        {
            if (uri.Scheme is not ("ws" or "wss"))
                throw new ArgumentException("Expected a ws:// or wss:// endpoint.");
            // Whatever dials in is taken as the language server, and a language server can edit the document. So
            // the IDE listens on this machine only, and nothing on the network can take that role.
            if (!uri.IsLoopback)
                throw new ArgumentException(
                    "a listening endpoint must be on this machine: localhost, 127.0.0.1 or [::1]. A server elsewhere " +
                    "is reached with websocketRole \"connect\".");
            var prefix = new UriBuilder(uri) { Scheme = uri.Scheme == "wss" ? "https" : "http", Port = uri.Port };
            listener.Prefixes.Add(prefix.Uri.AbsoluteUri.TrimEnd('/') + "/");
            listener.Start();
            using var cancellation = timeout.Token.Register(listener.Close);
            while (true)
            {
                var pending = listener.GetContextAsync();
                HttpListenerContext context;
                try { context = await pending.WaitAsync(timeout.Token); }
                catch
                {
                    // Closing the listener can fault the accept after its cancellable wait has ended.
                    _ = pending.ContinueWith(t => _ = t.Exception, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                    throw;
                }
                if (RefusalOf(context.Request) is not { } refusal)
                {
                    var accepted = await context.AcceptWebSocketAsync(null).WaitAsync(timeout.Token);
                    _socket = accepted.WebSocket;
                    LastFailure = null;
                    return new WebSocketMessageHandler(_socket, formatter);
                }

                // Refused and listened on, so a stray request cannot stop the real server dialling in after it.
                refused = refusal.Reason;
                _logger.LogWarning("Refused a dial on {Uri}: {Reason}", _shown, refusal.Reason);
                context.Response.StatusCode = refusal.Status;
                context.Response.Close();
            }
        }
        catch (Exception ex)
        {
            LastFailure = $"could not listen on {_shown}: {EndpointCredentials.Scrub(ex.Message, _endpoint)}" +
                          (refused is null ? "" : $" (the last dial was refused: {refused})");
            LogFailure(_logger, "listen", _shown, _endpoint, ex);
            listener.Close();
            _listener = null;
            return null;
        }
    }

    /// <summary>
    /// Why a dial is refused, or null to accept it. A browser sends <c>Origin</c> on every WebSocket handshake and
    /// a language server process sends none; WebSockets are outside the same-origin policy, so without this any page
    /// open in a browser could dial the IDE and be taken as its language server.
    /// </summary>
    private static (int Status, string Reason)? RefusalOf(HttpListenerRequest request)
    {
        if (request.RemoteEndPoint is not { } remote || !IPAddress.IsLoopback(remote.Address))
            return (403, $"it came from {request.RemoteEndPoint?.Address.ToString() ?? "an unknown address"}, not this machine");
        if (request.Headers["Origin"] is { } origin)
            return (403, $"it came from a web page ({origin}), which cannot be a language server");
        if (!request.IsWebSocketRequest)
            return (400, "it was not a WebSocket upgrade");
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        _listener?.Close();
        _listener = null;
        var socket = _socket;
        _socket = null;
        if (socket is null) return;

        // StreamJsonRpc disposes the message handler but NOT the WebSocket itself, so close it here.
        try
        {
            if (socket.State == WebSocketState.Open)
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        }
        catch { /* best effort */ }

        socket.Abort();
        socket.Dispose();
    }
}
