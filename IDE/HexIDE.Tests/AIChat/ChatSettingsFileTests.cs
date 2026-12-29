using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using HexIDE.Addins;
using HexIDE.AIChat;
using HexIDE.AIChat.Views;

namespace HexIDE.Tests.AIChat;

/// <summary>
/// A settings file that can't be used stops a send and says why (hexide-io/HexIDE#8344), a key goes to the service it's
/// for, and a redirect is an error.
/// </summary>
public sealed class ChatSettingsFileTests : IDisposable
{
    private static readonly string[] Variables = ["HEXIDE_AI_API_KEY", "ANTHROPIC_API_KEY", "OPENAI_API_KEY"];

    private readonly string?[] _before = Variables.Select(Environment.GetEnvironmentVariable).ToArray();
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly ChatServiceStub _service = new();

    public ChatSettingsFileTests()
    {
        Directory.CreateDirectory(_directory);
        foreach (var name in Variables) Environment.SetEnvironmentVariable(name, null);
    }

    public void Dispose()
    {
        for (var i = 0; i < Variables.Length; i++) Environment.SetEnvironmentVariable(Variables[i], _before[i]);
        _service.Dispose();
        Directory.Delete(_directory, true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void WriteSettings(string text) => File.WriteAllText(Path.Combine(_directory, "chat-settings.json"), text);

    private static async Task Say(ChatViewModel chat, string text)
    {
        chat.InputText = text;
        await chat.SendAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    // The defaults' service has a key and was agreed to, so nothing but the file's problem stands in the way.
    [AvaloniaTheory]
    [InlineData("{\n  \"baseUrl\": \"http://localhost/v1\"\n  \"modelId\": \"m\"\n}", "line 3")]
    [InlineData("{\n  \"baseUrl\": \"http://localhost/v1\",\n  \"apiKey\": tsecret-key\n}", "line 3")]
    [InlineData("{\n  \"baseUrl\": \"http://localhost/v1\",\n  \"apiKey\": 'tsecret-key'\n}", "line 3")]
    [InlineData("{\n  \"apiKey\": \"tsecret-key\",\n  \"maxTokens\": \"tsecret-key\"\n}", "line 3")]
    [InlineData("{", "line 1")]
    [InlineData("", "line 1")]
    [InlineData("null", "no settings")]
    [InlineData("{ \"baseurl\": \"http://localhost/v1\", \"apiKey\": \"tsecret-key\" }", "'baseurl'")]
    [InlineData("{ \"$schema\": \"s\", \"base_url\": \"http://localhost/v1\", \"apiKey\": \"tsecret-key\" }", "'base_url'")]
    public async Task AFileThatCantBeUsed_SendsNothing_AndSaysWhere_WithoutQuotingIt(string file, string where)
    {
        new HexIDE.Localization.LocalizationService().Apply("en");
        Environment.SetEnvironmentVariable("HEXIDE_AI_API_KEY", "key");
        File.WriteAllText(Path.Combine(_directory, ChatViewModel.EgressConfirmedFileName), ChatViewModel.EgressKeyFor(new ChatSettings().BaseUrl));
        WriteSettings(file);
        using var client = new ChatClient(new HttpClient(_service, false));
        var chat = new ChatViewModel(Substitute.For<IHexIdeHost>(), _directory, client);

        await Say(chat, "hello");

        _service.Bodies.Should().BeEmpty();
        chat.InputText.Should().Be("hello");
        var said = chat.Messages.Should().ContainSingle().Subject;
        said.IsError.Should().BeTrue();
        said.RawContent.Should().Contain("chat-settings.json").And.Contain(where).And.NotContain("tsecret");

        WriteSettings("""{"baseUrl":"http://localhost/v1"}""");
        await chat.SendAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);
        _service.Said().Should().Equal(["hello"], "the file is read again on the next send");
    }

    [Fact]
    public void EveryNameAVersionHasUsed_AndANameStartingWithADollar_IsAccepted()
    {
        WriteSettings("""
            {
              "$schema": "https://example.com/schema.json",
              "baseUrl": "https://a.example/v1", "apiKey": "k", "modelId": "m", "maxTurnsBeforeCompaction": 3,
              "maxTokens": 4, "workspaceId": "w", "thinking": { "anything": true }, "effort": "high"
            }
            """);

        var settings = ChatSettings.Load(_directory);

        settings.Problem.Should().BeNull();
        (settings.BaseUrl, settings.ModelId, settings.MaxTokens, settings.Effort).Should().Be(("https://a.example/v1", "m", 4, "high"));
    }

    [Fact]
    public void NoFileAtAll_IsTheDefaults()
    {
        var settings = ChatSettings.Load(_directory);
        settings.Problem.Should().BeNull();
        settings.BaseUrl.Should().Be("https://api.anthropic.com/v1");
    }

    // A provider's own variable is often set for another program. The key in it is that provider's, so it goes there only.
    [Theory]
    [InlineData("https://api.anthropic.com/v1", "anthropic")]
    [InlineData("https://API.ANTHROPIC.COM:443/v1", "anthropic")]
    [InlineData("https://api.openai.com/v1", "openai")]
    [InlineData("https://api.openai.com.example.net/v1", "file")]
    [InlineData("https://api.openai.com@other.example/v1", "file")]
    [InlineData("https://user@api.openai.com/v1", "file")]
    [InlineData("https://api.openai.com./v1", "file")]
    [InlineData("https://api.openai.com:8443/v1", "file")]
    [InlineData("http://api.openai.com/v1", "file")]
    [InlineData("https://other.example/api.anthropic.com", "file")]
    [InlineData("http://localhost:11434/v1", "file")]
    [InlineData("api.openai.com", "file")]
    public void AProvidersOwnVariable_IsForThatProviderOnly(string address, string expected)
    {
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "anthropic");
        Environment.SetEnvironmentVariable("OPENAI_API_KEY", "openai");
        var settings = new ChatSettings { BaseUrl = address, ApiKey = "file" };

        settings.ResolveApiKey().Should().Be(expected);
        settings.ApiKeyIsFromPlaintextFile().Should().Be(expected == "file");

        Environment.SetEnvironmentVariable("HEXIDE_AI_API_KEY", " hexide ");
        settings.ResolveApiKey().Should().Be("hexide", "HexIDE's own variable is for whichever service is set");
        settings.ApiKeyIsFromPlaintextFile().Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(301)]
    [InlineData(307)]
    [InlineData(308)]
    public async Task ARedirect_IsAnError_AndNothingGoesToTheOtherHost(int status)
    {
        new HexIDE.Localization.LocalizationService().Apply("en");
        using var set = new TcpListener(IPAddress.Loopback, 0);
        using var other = new TcpListener(IPAddress.Loopback, 0);
        set.Start();
        other.Start();
        WriteSettings($$"""{"baseUrl":"http://127.0.0.1:{{((IPEndPoint)set.LocalEndpoint).Port}}/v1"}""");
        var chat = new ChatViewModel(Substitute.For<IHexIdeHost>(), _directory);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        chat.InputText = "hello";
        var send = chat.SendAsync();
        using (var connection = await set.AcceptTcpClientAsync(timeout.Token))
        {
            var stream = connection.GetStream();
            var length = 0;
            var line = new StringBuilder();
            // The whole request is read first, headers and body, so that closing the connection resets nothing.
            for (var one = new byte[1]; ;)
            {
                await stream.ReadExactlyAsync(one, timeout.Token);
                if (one[0] != '\n') { line.Append((char)one[0]); continue; }
                var header = line.ToString().TrimEnd('\r');
                line.Clear();
                if (header.Length == 0) break;
                if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(header[15..]);
            }
            await stream.ReadExactlyAsync(new byte[length], timeout.Token);
            await stream.WriteAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {status} Elsewhere\r\nLocation: http://127.0.0.1:{((IPEndPoint)other.LocalEndpoint).Port}/v1\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), timeout.Token);
            await Task.WhenAny(send, Task.Delay(TimeSpan.FromSeconds(5), timeout.Token));
        }

        other.Pending().Should().BeFalse();
        send.IsCompleted.Should().BeTrue();
        chat.Messages.Last().IsError.Should().BeTrue();
        chat.Messages.Last().RawContent.Should().Be(
            "The service has moved, and AI Chat doesn't follow it to another address. Put the new address in baseUrl in chat-settings.json.");
        chat.InputText.Should().Be("hello");
    }
}
