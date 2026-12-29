using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using HexIDE.Addins;
using HexIDE.AIChat;
using HexIDE.AIChat.Views;
using HexIDE.Localization;

namespace HexIDE.Tests.AIChat;

/// <summary>
/// When a service won't answer, the panel says why, in the service's own words, with no key and no address in them (#8462).
/// </summary>
public sealed class ServiceErrorTests : IDisposable
{
    private const string OpenAi = "https://gateway.example/v1";
    private const string Anthropic = "https://api.anthropic.com/v1";
    // Made up, and in two parts so that a scan for real keys passes it by.
    private const string Key = "sk-" + "proj-Q7mZ2xK9vB4nT1cR8wLd";
    private const string Profiles = "C:" + @"\Users\";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public ServiceErrorTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("""{"error":{"message":"why","type":"t"}}""", "why")]
    [InlineData("""{"type":"error","error":{"type":"overloaded_error"}}""", "overloaded_error")]
    [InlineData("""{"error":"why"}""", "why")]
    [InlineData("""{"object":"error","message":"why"}""", "why")]
    [InlineData("""{"detail":"why"}""", "why")]
    [InlineData("""[{"error":{"code":400,"message":"why"}}]""", "why")]
    [InlineData("""{"detail":[{"loc":["body"],"msg":"m"}]}""", null)]
    [InlineData("""{"error":{"message":" "}}""", null)]
    [InlineData("""{"error":404}""", null)]
    [InlineData("""{"error":null}""", null)]
    [InlineData("[]", null)]
    [InlineData("\"why\"", null)]
    [InlineData("null", null)]
    public void TheReason_IsReadFromEachShapeServicesUse(string reply, string? reason) =>
        ServiceError.ReasonIn(JsonNode.Parse(reply)).Should().Be(reason);

    [Theory]
    // The key: whole, in quotes, in something longer, and as services show the one they refused.
    [InlineData("Incorrect API key provided: " + Key + ".", "Incorrect API key provided: <redacted>.")]
    [InlineData("The key '" + Key + "' is off", "The key '<redacted>' is off")]
    [InlineData("got {\"key\":\"" + Key + "\"}", "got {\"<redacted>\"}")]
    [InlineData("Authorization=Bearer:" + Key + ", refused", "<redacted>, refused")]
    [InlineData("Incorrect API key provided: sk-proj-************8wLd. Try again", "Incorrect API key provided: <redacted>. Try again")]
    [InlineData("The key ending in T1cR8wLd is off", "The key ending in <redacted> is off")]
    [InlineData("Not a key: sk-other", "Not a key: <redacted>")]
    // An address: this service's, another's, a link, and a computer on the network.
    [InlineData("See https://user:pw@docs.example/a?token=x#y.", "See <redacted>.")]
    [InlineData("No such host is known. (GATEWAY.example:443)", "No such host is known. (<redacted>)")]
    [InlineData("no route to gateway.example", "no route to <redacted>")]
    [InlineData("upstream 10.1.2.3:8080 timed out", "upstream <redacted> timed out")]
    [InlineData("upstream 10.1.2.3 timed out", "upstream <redacted> timed out")]
    [InlineData("proxy.corp:3128 said no, see billing.example/pay", "<redacted> said no, see <redacted>")]
    [InlineData("upstream [2001:db8::17]:8080 timed out", "upstream [<redacted> timed out")]
    [InlineData("connect to fe80::1%eth0 failed", "connect to <redacted> failed")]
    [InlineData("2001:db8:0:0:0:0:2:1: connection refused", "<redacted>: connection refused")]
    [InlineData("no route to ::ffff:10.1.2.3", "no route to <redacted>")]
    [InlineData("http://files/ and files:11434 are off", "<redacted> and <redacted> are off")]
    // The person's name in a path. The file stays.
    [InlineData("couldn't open " + Profiles + @"someone\models\a.gguf", "couldn't open " + Profiles + @"<redacted>\models\a.gguf")]
    [InlineData("couldn't open 'c:" + "/users/Some One/models/a.gguf'", "couldn't open 'c:" + "/users/<redacted>/models/a.gguf'")]
    [InlineData("open C:" + @"\\Users\\someone\\a.gguf: denied", "open C:" + @"\\Users\\<redacted>\\a.gguf: denied")]
    [InlineData("open /Users/someone/.ollama/models/a: no such file", "open /Users/<redacted>/.ollama/models/a: no such file")]
    [InlineData("open /home/someone/a.gguf, or /var/home/someone.", "open /home/<redacted>/a.gguf, or /var/home/<redacted>.")]
    [InlineData(Profiles + "someone isn't there", Profiles + "<redacted> isn't there")]
    // What a person needs in order to mend it stays.
    [InlineData("since 12:30:45, in std::vector and ggml::load", "since 12:30:45, in std::vector and ggml::load")]
    [InlineData(@"couldn't open D:\models\a.gguf or /usr/share/a.gguf", @"couldn't open D:\models\a.gguf or /usr/share/a.gguf")]
    [InlineData("model 'llama3:70b' not found, try pulling it first", "model 'llama3:70b' not found, try pulling it first")]
    [InlineData("messages.0.content: Field required (output_config.format)", "messages.0.content: Field required (output_config.format)")]
    [InlineData("gpt-4.1 has a limit of 128,000 tokens and/or 60 requests a minute", "gpt-4.1 has a limit of 128,000 tokens and/or 60 requests a minute")]
    // One line, and nothing in it that a person doesn't see.
    [InlineData("first\r\n\tsecond\0  third ", "first second third")]
    [InlineData("a\u202Eb\U000E0041c", "abc")]
    [InlineData(null, "")]
    [InlineData(" \n ", "")]
    public void AReason_IsShownWithoutAnyKeyOrAddress(string? text, string shown) =>
        ServiceError.Shown(text, Key, OpenAi).Should().Be(shown);

    [Theory]
    [InlineData("key", "a key is needed", "a <redacted> is needed")]
    [InlineData("", "a key is needed", "a key is needed")]
    [InlineData("  ", "a key is needed", "a key is needed")]
    public void AShortKey_IsHiddenAsAWhole_AndNoKeyHidesNothing(string key, string text, string shown) =>
        ServiceError.Shown(text, key, OpenAi).Should().Be(shown);

    [Fact]
    public void ALongReason_EndsAtAWord_AndKeepsNoPartOfAKey()
    {
        var words = ServiceError.Shown(string.Join(" ", Enumerable.Repeat("word", 200)), Key, OpenAi);
        words.Should().EndWith("word…").And.HaveLength(300);
        ServiceError.Shown(string.Concat(Enumerable.Repeat("😀", 400)), Key, OpenAi)
            .Should().EndWith("😀…");
        ServiceError.Shown(new string('x', 290) + " " + Key, Key, OpenAi).Should().NotContain(Key[..6]);
    }

    // Each pattern starts again at every character of such a word. The limit is far away: it takes a moment.
    [Theory]
    [InlineData("a", "", "<redacted>…")]
    [InlineData("/", "", "<redacted>…")]
    [InlineData(":", "", "<redacted>…")]
    [InlineData("C:/", " ", "<redacted>…")]
    [InlineData("a", "too long: ", "too long:…")]
    [InlineData(" ", "too long:", "too long:…")]
    public async Task AWordOf64Kb_DoesNotHoldThePanelUp(string part, string before, string shown)
    {
        var text = before + string.Concat(Enumerable.Repeat(part, 64 * 1024 / part.Length));
        var said = await Task.Run(() => ServiceError.Shown(text, Key, OpenAi), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        said.Should().Be(shown);
    }

    [Theory]
    [InlineData(OpenAi)]
    [InlineData(Anthropic)]
    public async Task ARefusal_CarriesItsStatus_AndTheReasonWithoutTheKey(string address)
    {
        var refused = await Refused(address, new StringContent(
            JsonSerializer.Serialize(new { error = new { message = $"Key {Key} may not use {address}/x" } })), HttpStatusCode.Forbidden);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        refused.Message.Should().Be("Key <redacted> may not use <redacted>");
    }

    [Theory]
    [InlineData("<html><title>404</title></html>", "text/html", "")]
    [InlineData("404 page not found\n", "text/plain", "404 page not found")]
    [InlineData("", "application/json", "")]
    [InlineData("{", "application/json", "")]
    public async Task ARefusalThatIsNoJson_SaysNothing_UnlessItsPlainText(string body, string type, string reason) =>
        (await Refused(OpenAi, new StringContent(body, Encoding.UTF8, type), HttpStatusCode.NotFound)).Message.Should().Be(reason);

    [Fact]
    public async Task ARefusalThatNeverEnds_IsOneWithoutAReason() =>
        (await Refused(OpenAi, new StreamContent(new Endless()), HttpStatusCode.BadGateway)).Message.Should().BeEmpty();

    [Fact]
    public async Task AnErrorInsideAReply_IsNoLongerPassedOver()
    {
        using var client = Client(HttpStatusCode.OK, () => new StringContent(
            "data: {\"choices\":[{\"delta\":{\"content\":\"part\"}}],\"error\":null}\n\n"
            + "data: [1]\n\ndata: {\"error\":{\"message\":\"Out of credit for " + Key + "\"}}\n\ndata: [DONE]\n\n"));
        var said = "";

        var ask = async () => { await foreach (var chunk in Ask(client, OpenAi)) said += chunk.ContentDelta; };

        (await ask.Should().ThrowAsync<HttpRequestException>()).Which.Message.Should().Be("Out of credit for <redacted>");
        said.Should().Be("part");
    }

    // What a person reads, in English and with everything put together.
    [AvaloniaTheory]
    [InlineData(401, """{"error":{"message":"Incorrect API key"}}""", "The service sent back an error (401): Incorrect API key")]
    [InlineData(503, "", "The service sent back an error (503) and gave no reason.")]
    [InlineData(404, """{"error":"model 'x' not found"}""",
        "The service sent back an error (404): model 'x' not found Look at baseUrl and modelId in chat-settings.json. For most services, baseUrl ends in /v1.")]
    [InlineData(301, """{"error":"moved"}""",
        "The service has moved, and AI Chat doesn't follow it to another address. Put the new address in baseUrl in chat-settings.json.")]
    public async Task ThePanelSaysWhatTheServiceSaid(int status, string body, string shown) =>
        (await SaidBy("http://localhost:11434/v1", Client((HttpStatusCode)status, () => new StringContent(body)))).Should().Be(shown);

    [AvaloniaFact]
    public async Task WhenNothingAnswersHere_ThePanelAsksWhetherTheModelRuns()
    {
        using var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        var port = ((IPEndPoint)taken.LocalEndpoint).Port;
        taken.Stop();

        (await SaidBy($"http://127.0.0.1:{port}/v1", new ChatClient())).Should().Be(
            "Nothing answered on this computer. Is the model running, and is the port in baseUrl right?");
    }

    [AvaloniaFact]
    public async Task ANameNoComputerHas_IsSaidWithoutTheName()
    {
        using var client = new ChatClient(new HttpClient(new Failing(
            new HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known. (gateway.example:443)"))));

        (await SaidBy("http://localhost:1/v1", client)).Should().Be(
            "There's no computer with the name in baseUrl, or you're offline. Look at baseUrl in chat-settings.json.");
    }

    // .NET's own words, which name the other computer.
    [AvaloniaFact]
    public async Task AnyOtherFailure_IsShownWithoutItsAddress()
    {
        using var client = new ChatClient(new HttpClient(new Failing(
            new HttpRequestException(HttpRequestError.ProxyTunnelError, "The proxy tunnel request to proxy 'http://me:pw@proxy.corp:8080/' failed."))));

        (await SaidBy("http://localhost:1/v1", client)).Should().Be("Error: The proxy tunnel request to proxy '<redacted>' failed.");
    }

    private static async Task<HttpRequestException> Refused(string address, HttpContent content, HttpStatusCode status)
    {
        using var client = Client(status, () => content);
        var ask = async () => { await foreach (var _ in Ask(client, address)) { } };
        return (await ask.Should().ThrowAsync<HttpRequestException>()).Which;
    }

    private static IAsyncEnumerable<StreamChunk> Ask(ChatClient client, string address) =>
        client.StreamAsync(address, Key, "m", [new() { ["role"] = "user", ["content"] = "hello" }], [], Token);

    private async Task<string> SaidBy(string address, ChatClient client)
    {
        var english = new LocalizationService();
        foreach (var key in new[] { "Error", "ServiceError", "ServiceErrorNoReason", "ServiceErrorNotFound", "ServiceMoved", "NothingAnswers", "NoSuchService" })
            Application.Current!.Resources["Str.AIChat." + key] = english.GetStringFrom("en", "Str.AIChat." + key);
        File.WriteAllText(Path.Combine(_directory, "chat-settings.json"), JsonSerializer.Serialize(new ChatSettings { BaseUrl = address, ModelId = "m" }));
        var chat = new ChatViewModel(Substitute.For<IHexIdeHost>(), _directory, client) { InputText = "hello" };

        await chat.SendAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);

        chat.InputText.Should().Be("hello", "a message nobody answered goes back in the box");
        var last = chat.Messages.Last();
        last.IsError.Should().BeTrue();
        return last.RawContent;
    }

    private static ChatClient Client(HttpStatusCode status, Func<HttpContent> content) => new(new HttpClient(new Answering(status, content)));

    private sealed class Answering(HttpStatusCode status, Func<HttpContent> content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = content() });
    }

    private sealed class Failing(Exception failure) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(failure);
    }

    /// <summary>A reply that begins and never goes on.</summary>
    private sealed class Endless : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
}
