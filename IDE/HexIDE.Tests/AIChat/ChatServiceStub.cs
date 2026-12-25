using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HexIDE.Tests.AIChat;

/// <summary>Answers each request with one word, holds it open, or refuses it; and keeps what it was sent.</summary>
internal sealed class ChatServiceStub : HttpMessageHandler
{
    public List<JsonObject> Bodies { get; } = [];
    public List<string> Hosts { get; } = [];

    /// <summary>When set, a request waits for this before it's answered.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public bool Fail { get; set; }

    /// <summary>When set, a held request that is stopped ends with a broken connection instead of a cancellation.</summary>
    public bool BreakWhenStopped { get; set; }

    /// <summary>Completes when the first request has arrived.</summary>
    public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The conversation in the last request, without the system message.</summary>
    public IEnumerable<string> Said() => Bodies[^1]["messages"]!.AsArray()
        .Where(m => m!["role"]!.GetValue<string>() != "system").Select(m => m!["content"]!.GetValue<string>());

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Bodies.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject());
        Hosts.Add(request.RequestUri!.Authority);
        Asked.TrySetResult();
        try { if (Hold is { } hold) await hold.Task.WaitAsync(cancellationToken); }
        catch (OperationCanceledException) when (BreakWhenStopped) { throw new IOException("The connection broke."); }
        if (Fail) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("data: " + JsonSerializer.Serialize(
                new { choices = new[] { new { index = 0, delta = new { content = "answer" } } } }) + "\n\ndata: [DONE]\n\n")
        };
    }
}
