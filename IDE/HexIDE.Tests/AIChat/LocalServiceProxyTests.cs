using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using HexIDE.AIChat;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.AIChat;

/// <summary>
/// With a proxy set, a model on this computer is reached directly, and any other service through the proxy as before. Both of AI
/// Chat's clients are tried as the app makes them, with a proxy of the test's own in place of the machine's.
/// </summary>
public sealed class LocalServiceProxyTests : IDisposable
{
    private readonly IWebProxy _before = HttpClient.DefaultProxy;
    private ProxyRecorder _proxy = new();

    public LocalServiceProxyTests() => HttpClient.DefaultProxy = _proxy;

    public void Dispose()
    {
        HttpClient.DefaultProxy = _before;
        _proxy.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject[] Hello => [new() { ["role"] = "user", ["content"] = "hello" }];

    private static async Task<string> Ask(IAsyncEnumerable<StreamChunk> reply)
    {
        var said = "";
        await foreach (var chunk in reply) said += chunk.ContentDelta;
        return said;
    }

    // Nothing listens at the address, so a message that isn't sent to the proxy is a refused connection.
    [Theory]
    [InlineData("http://localhost")]
    [InlineData("http://127.0.0.1")]
    [InlineData("http://[::1]")]
    [InlineData("https://localhost")]
    public async Task AModelOnThisComputer_IsNeverReachedThroughTheProxy(string address)
    {
        using var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        var port = ((IPEndPoint)taken.LocalEndpoint).Port;
        taken.Stop();
        using var chat = new ChatClient();

        await FluentActions.Awaiting(() => Ask(chat.StreamAsync($"{address}:{port}/v1", "key", "model", Hello, [], Token)))
            .Should().ThrowAsync<HttpRequestException>();

        _proxy.RequestsFor($":{port}").Should().BeEmpty();
    }

    [Fact]
    public async Task AModelOnThisComputer_Answers()
    {
        using var model = new ProxyRecorder("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n" +
            "data: {\"choices\":[{\"index\":0,\"delta\":{\"content\":\"answer\"}}]}\n\ndata: [DONE]\n\n");
        using var chat = new ChatClient();
        using var alone = new OpenAiClient();

        (await Ask(chat.StreamAsync(model.Address + "v1", "key", "model", Hello, [], Token))).Should().Be("answer");
        (await Ask(alone.StreamAsync(model.Address + "v1", "key", "model", Hello, [], Token))).Should().Be("answer");

        model.RequestsFor("/v1").Should().Equal("POST /v1/chat/completions HTTP/1.1", "POST /v1/chat/completions HTTP/1.1");
        _proxy.RequestsFor(model.Address.Authority).Should().BeEmpty();
    }

    [Fact]
    public async Task AnyOtherService_GoesThroughTheProxy()
    {
        using var chat = new ChatClient();

        await FluentActions.Awaiting(() => Ask(chat.StreamAsync("https://service.example/v1", "key", "model", Hello, [], Token)))
            .Should().ThrowAsync<HttpRequestException>();

        _proxy.RequestsFor(".example").Should().Equal("CONNECT service.example:443 HTTP/1.1");
    }

    // ChatSettingsFileTests has a redirect from an address on this computer.
    [Fact]
    public async Task ARedirectThroughTheProxy_IsNotFollowed()
    {
        _proxy.Dispose();
        HttpClient.DefaultProxy = _proxy = new ProxyRecorder(
            "HTTP/1.1 307 Temporary Redirect\r\nLocation: http://other.example/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        using var http = ChatClient.NewHttpClient();

        using var answer = await http.PostAsync("http://service.example/v1", new StringContent("hello", Encoding.UTF8), Token);

        answer.StatusCode.Should().Be(HttpStatusCode.TemporaryRedirect);
        _proxy.RequestsFor(".example").Should().Equal("POST http://service.example/v1 HTTP/1.1");
    }
}
