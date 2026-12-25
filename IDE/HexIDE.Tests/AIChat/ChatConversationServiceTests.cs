using System.Net.Http;
using System.Text.Json;
using HexIDE.Addins;
using HexIDE.AIChat;
using HexIDE.AIChat.Views;

namespace HexIDE.Tests.AIChat;

/// <summary>A conversation belongs to the service it was held with (hexide-io/HexIDE#8343).</summary>
public sealed class ChatConversationServiceTests : IDisposable
{
    private const string A = "https://a.example/v1";
    private const string B = "https://b.example/v1";
    private const string Local = "http://localhost:11434/v1";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly ChatServiceStub _service = new();

    public ChatConversationServiceTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        _service.Dispose();
        Directory.Delete(_directory, true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private string HistoryPath => Path.Combine(_directory, "chat-history.json");

    private void Use(string address, string model = "m", int maxTurns = 100) =>
        File.WriteAllText(Path.Combine(_directory, "chat-settings.json"), JsonSerializer.Serialize(
            new ChatSettings { BaseUrl = address, ApiKey = "key", ModelId = model, MaxTurnsBeforeCompaction = maxTurns }));

    private ChatViewModel Chat() =>
        new(Substitute.For<IHexIdeHost>(), _directory, new ChatClient(new HttpClient(_service, false)));

    /// <summary>Says <paramref name="text"/>, answering the question about sending to a service with Send.</summary>
    private static async Task Say(ChatViewModel chat, string text)
    {
        chat.InputText = text;
        await chat.SendAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);
        if (chat.Messages.FirstOrDefault(m => m.IsEgressConfirmation && m.IsAwaitingDecision) is { } question)
            await chat.ConfirmEgressAsync(question).WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    private string[] KeptFiles() => Directory.GetFiles(_directory, "chat-history-*.json").Order().ToArray();

    [AvaloniaTheory]
    [InlineData(A, B)]
    [InlineData(Local, A)]
    [InlineData(A, "https://a.example:8443/v1")]
    [InlineData(Local, "https://localhost.example/v1")]
    [InlineData(Local, "https://192.168.1.20/v1")]
    public async Task AnotherService_StartsANewConversation_WithTheOldOneKept(string first, string second)
    {
        Use(first);
        var chat = Chat();
        await Say(chat, "one");
        Use(second);

        await Say(chat, "two");

        _service.Hosts[^1].Should().Be(new Uri(second).Authority);
        _service.Said().Should().Equal("two");
        chat.Messages.Where(m => m.IsUser).Select(m => m.RawContent).Should().Equal("two");
        chat.InputText.Should().BeEmpty();
        File.ReadAllText(KeptFiles().Should().ContainSingle().Subject).Should().Contain("one").And.NotContain("two");
    }

    [AvaloniaTheory]
    [InlineData(A, Local)]
    [InlineData(Local, "http://127.0.0.2:8080/v1")]
    [InlineData(Local, "http://[::1]:8080/v1")]
    [InlineData(A, "https://A.EXAMPLE:443/v2")]
    public async Task ThisMachine_OrTheSameService_KeepsTheConversation(string first, string second)
    {
        Use(first);
        var chat = Chat();
        await Say(chat, "one");
        Use(second, model: "another model");

        await Say(chat, "two");

        _service.Said().Should().Equal("one", "answer", "two");
        KeptFiles().Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheRecordFollowsTheLastServiceUsed(bool restartBetween)
    {
        var chat = Chat();
        async Task SayTo(string address, string text)
        {
            Use(address);
            if (restartBetween) chat = Chat();
            await Say(chat, text);
        }

        await SayTo(A, "one");
        await SayTo(Local, "two");
        _service.Said().Should().Equal("one", "answer", "two");

        await SayTo(A, "three");
        _service.Said().Should().Equal("three");

        await SayTo(A, "four");
        _service.Said().Should().Equal("three", "answer", "four");
        KeptFiles().Should().ContainSingle();
    }

    [AvaloniaTheory]
    [InlineData("""{"log":[{"role":"user","content":"one"}]}""")]
    [InlineData("""{"service":"","log":[{"role":"user","content":"one"}]}""")]
    [InlineData("""{"service":"a.example","log":[{"role":"user","content":"one"}]}""")]
    [InlineData("""{"service":7,"log":[{"role":"user","content":"one"}]}""")]
    [InlineData("""{"compactionSummary":"one","log":[]}""")]
    [InlineData("""{"service":"https://a.example:443","log":[{"role":"user","content":"one"}""")]
    public async Task AHistoryThatNamesNoServiceItKnows_IsAnotherServices(string history)
    {
        File.WriteAllText(HistoryPath, history);
        Use(A);

        await Say(Chat(), "two");

        _service.Bodies.Should().ContainSingle().Which.ToJsonString().Should().NotContain("\"one\"");
        _service.Said().Should().Equal("two");
    }

    [AvaloniaFact]
    public async Task AHistoryThatNamesNoService_GoesOnWithThisMachine()
    {
        File.WriteAllText(HistoryPath, """{"log":[{"role":"user","content":"one"}]}""");
        Use(Local);

        await Say(Chat(), "two");

        _service.Said().Should().Equal("one", "two");
    }

    [AvaloniaFact]
    public async Task AnotherService_IsNotAskedToSummariseTheOldConversation()
    {
        Use(Local);
        var chat = Chat();
        for (var i = 0; i < 4; i++) await Say(chat, "one");
        _service.Bodies.Clear();
        Use(A, maxTurns: 2);

        await Say(chat, "two");

        _service.Bodies.Should().ContainSingle().Which.ToJsonString().Should().NotContain("\"one\"");
        _service.Said().Should().Equal("two");
    }

    [AvaloniaFact]
    public async Task ANoteAboutTheOldConversation_StaysWithIt()
    {
        Use(Local);
        var host = Substitute.For<IHexIdeHost>();
        var file = new AddinDocument("Form1", "Form1.frm", "text", AddinDocumentKind.Form);
        host.Editor.GetActiveDocument().Returns(file);
        var chat = new ChatViewModel(host, _directory, new ChatClient(new HttpClient(_service, false)));
        await Say(chat, "one");
        var apply = chat.ApplyToActiveFileAsync("block");
        chat.Messages.Single(m => m.IsApproval).Reject();
        await apply.WaitAsync(TimeSpan.FromSeconds(30), Token);
        // One whose question is still open when the conversation ends.
        var open = chat.ApplyToActiveFileAsync("another block");
        Use(A);

        await Say(chat, "two");
        await open.WaitAsync(TimeSpan.FromSeconds(30), Token);

        _service.Said().Should().Equal("two");
        chat.SessionLog.Should().NotContain(m => m.FromIde);
        File.ReadAllText(KeptFiles().Single()).Should().Contain("Form1");
    }

    [AvaloniaFact]
    public async Task AnAnswerOnItsWay_StaysWithTheServiceItCameFrom()
    {
        Use(Local);
        _service.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var chat = Chat();
        chat.InputText = "one";
        var send = chat.SendAsync();
        await _service.Asked.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Use(A);
        chat.ReloadSettings();
        _service.Hold.SetResult();
        _service.Hold = null;
        await send.WaitAsync(TimeSpan.FromSeconds(30), Token);
        chat.SessionLog.Select(m => m.Content).Should().Equal("one", "answer");

        await Say(chat, "two");

        _service.Hosts.Should().Equal("localhost:11434", "a.example");
        _service.Said().Should().Equal("two");
        File.ReadAllText(KeptFiles().Single()).Should().Contain("one").And.Contain("answer");
    }

    [AvaloniaFact]
    public async Task ANoToTheQuestionAboutSending_LeavesTheConversationAsItWas()
    {
        Use(Local);
        var chat = Chat();
        await Say(chat, "one");
        Use(A);
        chat.InputText = "two";
        await chat.SendAsync();
        chat.DeclineEgress(chat.Messages.Single(m => m.IsEgressConfirmation && m.IsAwaitingDecision));
        Use(Local);

        await chat.SendAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);

        _service.Hosts.Should().Equal("localhost:11434", "localhost:11434");
        _service.Said().Should().Equal("one", "answer", "two");
        KeptFiles().Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("a.example/v1")]
    [InlineData("http://a.example/v1")]
    public async Task AnAddressThatCantBeUsed_SendsNothing_AndChangesNothing(string address)
    {
        Use(Local);
        var chat = Chat();
        await Say(chat, "one");
        Use(address);

        await Say(chat, "two");

        _service.Bodies.Should().ContainSingle();
        chat.Messages.Last().IsError.Should().BeTrue();
        chat.InputText.Should().Be("two");
        chat.SessionLog.Select(m => m.Content).Should().Equal("one", "answer");
        KeptFiles().Should().BeEmpty();
    }
}
