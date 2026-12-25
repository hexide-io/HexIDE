using System.Diagnostics;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.LspClient;

/// <summary>
/// With a proxy set, a language server on this computer is dialled directly, and one elsewhere through the proxy as before.
/// </summary>
/// <remarks>Each dial is a process of its own: .NET reads the proxy once for every WebSocket a process opens.</remarks>
public sealed class LocalServerProxyTests : IDisposable
{
    private readonly ProxyRecorder _proxy = new();

    public void Dispose() => _proxy.Dispose();

    // Port 1 has nothing listening, and a refused proxy is a failure too, so both end the dial.
    [Theory]
    [InlineData("ws://localhost:1/lsp")]
    [InlineData("ws://127.0.0.1:1/lsp")]
    [InlineData("ws://[::1]:1/lsp")]
    [InlineData("wss://localhost:1/lsp")]
    public async Task A_server_on_this_computer_is_never_dialled_through_the_proxy(string endpoint)
    {
        (await DialAsync(endpoint)).Should().StartWith($"could not connect to {endpoint}: ");

        _proxy.RequestsFor("").Should().BeEmpty();
    }

    [Fact]
    public async Task A_server_elsewhere_is_dialled_through_the_proxy()
    {
        (await DialAsync("ws://server.example:6005/lsp")).Should().StartWith("could not connect to ws://server.example:6005/lsp: ");

        _proxy.RequestsFor("").Should().Equal("CONNECT server.example:6005 HTTP/1.1");
    }

    private async Task<string> DialAsync(string endpoint)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            ArgumentList = { Path.Join(AppContext.BaseDirectory, "LspTestHost", "HexIDE.Lsp.TestHost.dll"), "websocket", endpoint },
            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
        };
        foreach (var name in start.Environment.Keys.Where(name => name.EndsWith("_proxy", StringComparison.OrdinalIgnoreCase)).ToList())
            start.Environment.Remove(name);
        start.Environment["http_proxy"] = start.Environment["https_proxy"] = _proxy.Address.ToString();

        using var child = Process.Start(start)!;
        try
        {
            return (await child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(45), TestContext.Current.CancellationToken)).Trim();
        }
        finally
        {
            if (!child.HasExited) child.Kill();
        }
    }
}
