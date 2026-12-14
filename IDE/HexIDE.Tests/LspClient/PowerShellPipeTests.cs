using System.Text.Json;
using HexIDE.Conversations;
using HexIDE.Lsp;
using Microsoft.Extensions.Logging;

namespace HexIDE.Tests.LspClient;

public class PowerShellPipeTests : IAsyncDisposable
{
    private const string Id = "powershell";
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("hexide-pses-");
    private readonly string _pipeName = ForeignServer.PowerShellPipeName();
    private readonly ConversationLog _capture = new();
    private readonly ILoggerFactory _logging = LoggerFactory.Create(_ => { });

    [ForeignServerFact(Id)]
    public async Task InitializeTravelsThroughTheNamedPipeInTheSessionFile()
    {
        var token = TestContext.Current.CancellationToken;
        await using var client = CreateClient();
        await client.StartAsync(token);
        var reply = await InitializeReplyAsync();
        reply.GetProperty("serverInfo").GetProperty("name").GetString().Should().Be("pwsh");

        await using var file = File.OpenRead(Path.Combine(_directory.FullName, "session.json"));
        using var session = await JsonDocument.ParseAsync(file, cancellationToken: token);
        var details = session.RootElement;
        details.GetProperty("status").GetString().Should().Be("started");
        details.GetProperty("languageServiceTransport").GetString().Should().Be("NamedPipe");
        var endpoint = OperatingSystem.IsWindows() ? $@"\\.\pipe\{_pipeName}"
            : Path.Combine(Path.GetTempPath(), $"CoreFxPipe_{_pipeName}");
        details.GetProperty("languageServicePipeName").GetString().Should().Be(endpoint);
    }

    [ForeignServerFact(Id)]
    public async Task OmniSharpAsksForAndReceivesTheSavedText()
    {
        var token = TestContext.Current.CancellationToken;
        await using var client = CreateClient();
        await client.StartAsync(token);

        // Of the pinned peers, only PSES requested the text on save in the initialize reply (#6949).
        var reply = await InitializeReplyAsync();
        reply.GetProperty("capabilities").GetProperty("textDocumentSync")
            .GetProperty("save").GetProperty("includeText").GetBoolean().Should().BeTrue();

        var path = Path.Combine(_directory.FullName, "script.ps1");
        var uri = LspDocumentUri.ForFile(path);
        const string saved = "# edited script";
        await client.OpenDocumentAsync(uri, "# original script", token);
        await client.ChangeDocumentAsync(uri, 2, saved, token);
        await File.WriteAllTextAsync(path, saved, token);
        await client.SaveDocumentAsync(uri, token);
        await _capture.DrainAsync();
        var notification = Frame(Sent("textDocument/didSave").Sequence).GetProperty("params");
        notification.GetProperty("textDocument").GetProperty("uri").GetString().Should().Be(uri);
        notification.GetProperty("text").GetString().Should().Be(saved);
    }

    private VBLspClient CreateClient()
    {
        _capture.Arm(Id, true);
        var transport = ForeignServer.CreatePowerShellPipe(_directory.FullName, _pipeName, _logging);
        return new VBLspClient(transport, _logging.CreateLogger<VBLspClient>(),
            ForeignServer.PowerShell.LanguageId, capture: _capture, connectionId: Id);
    }

    private async Task<JsonElement> InitializeReplyAsync()
    {
        await _capture.DrainAsync();
        var initialize = Sent("initialize");
        initialize.Outcome.Should().Be(ConversationOutcome.Answered,
            "the pipe must carry the initialize reply: {0}",
            string.Join(" | ", _capture.Snapshot(Id).Select(e => e.Detail).Where(d => d is not null)));
        initialize.AnswerSequence.Should().NotBeNull();
        var response = Frame(initialize.AnswerSequence!.Value);
        response.GetProperty("id").GetRawText().Should().Be(
            Frame(initialize.Sequence).GetProperty("id").GetRawText());
        return response.GetProperty("result");
    }

    private ConversationEnvelope Sent(string method) => _capture.Snapshot(Id)
        .Should().ContainSingle(e => e.Method == method && e.Direction == ConversationDirection.Sent,
            "the pipe conversation is {0}",
            string.Join(" | ", _capture.Snapshot(Id).Select(e => $"{e.Kind} {e.Method} {e.Detail}"))).Subject;

    private JsonElement Frame(long sequence)
    {
        var body = _capture.Body(Id, sequence);
        body.Should().NotBeNull();
        body!.IsTruncated.Should().BeFalse();
        using var json = JsonDocument.Parse(body.Head);
        return json.RootElement.Clone();
    }

    public async ValueTask DisposeAsync()
    {
        await _capture.DisposeAsync();
        _logging.Dispose();
        _directory.Delete(recursive: true);
    }
}
