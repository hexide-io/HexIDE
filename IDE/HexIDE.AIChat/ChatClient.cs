using System.Net.Http;
using System.Text.Json.Nodes;

namespace HexIDE.AIChat;

/// <summary>Selects the wire protocol without changing the conversation or credential source.</summary>
internal sealed class ChatClient : IDisposable
{
    private readonly OpenAiClient _openAi;
    private readonly AnthropicClient _anthropic;

    public ChatClient() : this(NewHttpClient()) { }

    /// <summary>
    /// A client that takes a redirect as an error: a message is for the service that was set, and for no other host.
    /// </summary>
    /// <remarks>
    /// A service on this computer is reached directly: a proxy looks for the address on its own computer. Any other service is
    /// reached as .NET would, through whatever proxy is set.
    /// </remarks>
    internal static HttpClient NewHttpClient() => new(new ServiceHandler());

    private sealed class ServiceHandler : HttpMessageHandler
    {
        private readonly HttpMessageInvoker _thisComputer = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
        private readonly HttpMessageInvoker _elsewhere = new(new HttpClientHandler { AllowAutoRedirect = false });

        // The test OpenAiClient.RequireSecureEndpoint has for an address on this computer. Keep the two alike.
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            (request.RequestUri is { IsLoopback: true } ? _thisComputer : _elsewhere).SendAsync(request, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _thisComputer.Dispose();
                _elsewhere.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal ChatClient(HttpClient http)
    {
        _openAi = new OpenAiClient(http);
        _anthropic = new AnthropicClient(http);
    }

    public void Dispose() => _openAi.Dispose();

    public IAsyncEnumerable<StreamChunk> StreamAsync(
        string baseUrl, string apiKey, string modelId, IReadOnlyList<JsonObject> messages,
        JsonArray tools, CancellationToken ct = default, ChatSettings? settings = null) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
        && uri.Host.Equals("api.anthropic.com", StringComparison.OrdinalIgnoreCase)
            ? _anthropic.StreamAsync(baseUrl, apiKey, modelId, messages, tools, settings ?? new ChatSettings(), ct)
            : _openAi.StreamAsync(baseUrl, apiKey, modelId, messages, tools, ct);
}
