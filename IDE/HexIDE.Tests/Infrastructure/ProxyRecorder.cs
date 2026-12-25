using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// A proxy on this machine that forwards nothing: it keeps the first line of every request, and answers each with
/// <paramref name="answer"/>. So a test can say what was sent to a proxy without using the machine's own.
/// </summary>
internal sealed class ProxyRecorder : IWebProxy, IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly List<string> _requests = [];
    private readonly string _answer;

    public ProxyRecorder(string answer = "HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n")
    {
        _answer = answer;
        _listener.Start();
        _ = ServeAsync();
    }

    public Uri Address => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}");

    /// <summary>
    /// The first line of each request so far that names <paramref name="host"/>. The test runner's own telemetry goes through the
    /// process's proxy too, so a test asks only about an address of its own.
    /// </summary>
    public IReadOnlyList<string> RequestsFor(string host)
    {
        lock (_requests) return [.. _requests.Where(request => request.Contains(host, StringComparison.Ordinal))];
    }

    public ICredentials? Credentials { get; set; }

    public Uri GetProxy(Uri destination) => Address;

    /// <summary>Never: what isn't to go to a proxy must be kept from it by whoever sends it.</summary>
    public bool IsBypassed(Uri host) => false;

    private async Task ServeAsync()
    {
        try
        {
            while (true)
            {
                using var connection = await _listener.AcceptTcpClientAsync();
                using var reader = new StreamReader(connection.GetStream(), Encoding.ASCII, leaveOpen: true);
                if (await reader.ReadLineAsync() is not { } request) continue;
                // Kept before it's answered, so it's there by the time the sender hears back.
                lock (_requests) _requests.Add(request);
                // The whole request is read before the answer, so that closing the connection resets nothing.
                var body = 0;
                while (await reader.ReadLineAsync() is { Length: > 0 } header)
                    if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) body = int.Parse(header[15..]);
                if (body > 0) await reader.ReadBlockAsync(new char[body]);
                await connection.GetStream().WriteAsync(Encoding.ASCII.GetBytes(_answer));
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or IOException or OperationCanceledException)
        {
            // Closed, by the test ending.
        }
    }

    public void Dispose() => _listener.Dispose();
}
