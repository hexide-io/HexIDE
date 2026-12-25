using System.Net.Http;
using HexIDE.Addins;
using HexIDE.AIChat;
using HexIDE.AIChat.Views;

namespace HexIDE.Tests.AIChat;

/// <summary>
/// Apply asks before it replaces a file (hexide-io/HexIDE#8342), New leaves the old conversation behind (#8343), and a
/// message that wasn't answered goes back in the box (#8344).
/// </summary>
public sealed class ChatApplyAndNewTests : IDisposable
{
    private const string Before = "Option Explicit\r\nPrivate Sub Form_Load()\r\nEnd Sub\r\n";
    private const string Block = "Private Sub cmdAdd_Click()\nEnd Sub";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly IHexIdeHost _host = Substitute.For<IHexIdeHost>();
    private readonly IEditorAccess _editor = Substitute.For<IEditorAccess>();
    private readonly ChatServiceStub _service = new();

    public ChatApplyAndNewTests()
    {
        Directory.CreateDirectory(_directory);
        WriteSettings("""{"baseUrl":"http://localhost/v1"}""");
        _host.Editor.Returns(_editor);
        _editor.GetActiveDocument().Returns(Form1(Before));
        FileIs(Before);
        _editor.TrySetContent(default!, default!, default).ReturnsForAnyArgs(new AddinEditResult(true));
    }

    public void Dispose()
    {
        _service.Dispose();
        Directory.Delete(_directory, true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static AddinDocument Form1(string content) =>
        new("Form1", @"C:\p\Form1.frm", content, AddinDocumentKind.Form, "Orders");

    private void FileIs(string content) =>
        _editor.TryGetDocument("Form1", "Orders").Returns(new AddinDocumentResult(Form1(content)));

    private void WriteSettings(string json) => File.WriteAllText(Path.Combine(_directory, "chat-settings.json"), json);

    private ChatViewModel Chat() => new(_host, _directory, new ChatClient(new HttpClient(_service, false)));

    private static async Task Say(ChatViewModel chat, string text)
    {
        chat.InputText = text;
        await chat.SendAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    private static ChatMessageViewModel[] Questions(ChatViewModel chat) => chat.Messages.Where(m => m.IsApproval).ToArray();

    private static async Task<ChatMessageViewModel> Question(ChatViewModel chat, int count = 1)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (Questions(chat).Length < count) await Task.Delay(10, timeout.Token);
        return Questions(chat)[count - 1];
    }

    private string[] KeptFiles() => Directory.GetFiles(_directory, "chat-history-*.json");

    // ── Apply ────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task Apply_AsksFirst_NamingTheFile_AndWritesNothingUntilAYes()
    {
        new HexIDE.Localization.LocalizationService().Apply("en");
        var chat = Chat();

        var apply = chat.ApplyToActiveFileAsync(Block);

        var question = Questions(chat).Should().ContainSingle().Subject;
        question.IsAwaitingDecision.Should().BeTrue();
        question.RawContent.Should().Contain("entire contents").And.Contain("Form1");
        question.IsSecurityPrompt.Should().BeTrue("automation never answers it for the person");
        _ = _editor.DidNotReceiveWithAnyArgs().TrySetContent(default!, default!, default);

        question.Approve();
        await apply.WaitAsync(TimeSpan.FromSeconds(30), Token);

        _ = _editor.Received(1).TrySetContent("Form1", Block, "Orders");
        chat.Messages.Last().RawContent.Should().Be("Applied to Form1.");
    }

    [AvaloniaFact]
    public async Task Apply_AfterANo_WritesNothing_AndTellsTheAssistant()
    {
        var chat = Chat();
        var apply = chat.ApplyToActiveFileAsync(Block);

        Questions(chat).Single().Reject();
        await apply.WaitAsync(TimeSpan.FromSeconds(30), Token);

        _ = _editor.DidNotReceiveWithAnyArgs().TrySetContent(default!, default!, default);
        var note = chat.SessionLog.Should().ContainSingle().Subject;
        note.FromIde.Should().BeTrue();
        note.Content.Should().Contain("Form1 (project Orders)").And.Contain("said no").And.Contain("nothing was written");
    }

    [AvaloniaFact]
    public async Task Apply_WritesToTheFileItNamed_WhicheverTabIsInFrontByThen()
    {
        var chat = Chat();
        var apply = chat.ApplyToActiveFileAsync(Block);
        _editor.GetActiveDocument().Returns(new AddinDocument("Module1", @"C:\p\Module1.bas", "", AddinDocumentKind.Module, "Orders"));

        Questions(chat).Single().Approve();
        await apply.WaitAsync(TimeSpan.FromSeconds(30), Token);

        _ = _editor.Received(1).TrySetContent("Form1", Block, "Orders");
        _ = _editor.DidNotReceive().TrySetContent("Module1", Arg.Any<string>(), Arg.Any<string>());
    }

    [AvaloniaFact]
    public async Task Apply_AsksAgain_WhenTheFileChangedWhileTheQuestionWaited()
    {
        var chat = Chat();
        var apply = chat.ApplyToActiveFileAsync(Block);
        FileIs(Before + "' typed meanwhile\r\n");

        Questions(chat).Single().Approve();
        var second = await Question(chat, 2);
        _ = _editor.DidNotReceiveWithAnyArgs().TrySetContent(default!, default!, default);

        second.Approve();
        await apply.WaitAsync(TimeSpan.FromSeconds(30), Token);
        _ = _editor.Received(1).TrySetContent("Form1", Block, "Orders");
        Questions(chat).Should().HaveCount(2, "the text the second question was about is still there");
    }

    [AvaloniaFact]
    public async Task Apply_ToAFileThatIsGoneByTheAnswer_SaysSo()
    {
        const string gone = "No form or module named 'Form1' in any loaded project.";
        var chat = Chat();
        var apply = chat.ApplyToActiveFileAsync(Block);
        _editor.TryGetDocument("Form1", "Orders").Returns(new AddinDocumentResult(null, gone));

        Questions(chat).Single().Approve();
        await apply.WaitAsync(TimeSpan.FromSeconds(30), Token);

        _ = _editor.DidNotReceiveWithAnyArgs().TrySetContent(default!, default!, default);
        chat.Messages.Last().IsError.Should().BeTrue();
        chat.SessionLog.Last().Content.Should().Contain(gone);
    }

    [AvaloniaFact]
    public async Task Apply_ClickedAgainWhileItsQuestionWaits_AsksOnce_AndCanBeAskedLater()
    {
        var chat = Chat();
        var apply = chat.ApplyToActiveFileAsync(Block);
        await chat.ApplyToActiveFileAsync(Block);
        Questions(chat).Should().ContainSingle();

        Questions(chat).Single().Reject();
        await apply.WaitAsync(TimeSpan.FromSeconds(30), Token);
        apply = chat.ApplyToActiveFileAsync(Block);

        Questions(chat).Should().HaveCount(2);
        Questions(chat).Last().Approve();
        await apply.WaitAsync(TimeSpan.FromSeconds(30), Token);
        _ = _editor.Received(1).TrySetContent("Form1", Block, "Orders");
    }

    // ── New ──────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task New_SendsNothingOfTheOldConversation_AndKeepsItInAFileOfItsOwn()
    {
        var chat = Chat();
        await Say(chat, "remember swordfish");

        await chat.NewChatAsync();
        chat.Messages.Should().BeEmpty();
        chat.SessionLog.Should().BeEmpty();
        await Say(chat, "hello");

        _service.Said().Should().Equal("hello");
        File.ReadAllText(KeptFiles().Should().ContainSingle().Subject).Should().Contain("swordfish");
    }

    [AvaloniaFact]
    public async Task New_LeavesTheOldConversationOutOfTheNextStart()
    {
        var chat = Chat();
        await Say(chat, "remember swordfish");
        await chat.NewChatAsync();

        Chat().Messages.Should().BeEmpty("nothing was said since");

        await Say(chat, "hello");
        var next = Chat();
        next.SessionLog.Should().NotContain(m => m.Content.Contains("swordfish"));
        await Say(next, "again");
        _service.Said().Should().Equal("hello", "answer", "again");
    }

    [AvaloniaFact]
    public async Task New_ForgetsTheSummaryOfEarlierConversation()
    {
        File.WriteAllText(Path.Combine(_directory, "chat-history.json"),
            """{"compactionSummary":"we spoke of swordfish","log":[{"role":"user","content":"earlier"}]}""");
        var chat = Chat();
        await Say(chat, "first");
        _service.Bodies[^1].ToJsonString().Should().Contain("swordfish", "the summary goes with the conversation it's of");

        await chat.NewChatAsync();
        await Say(chat, "hello");

        _service.Bodies[^1].ToJsonString().Should().NotContain("swordfish");
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task New_StopsAReplyOrASummaryOnItsWay_AndNothingOfItLandsInTheNewConversation(bool summary, bool breaks)
    {
        _service.BreakWhenStopped = breaks;
        if (summary)
        {
            WriteSettings("""{"baseUrl":"http://localhost/v1","maxTurnsBeforeCompaction":2}""");
            var session = new ChatSession();
            for (var i = 0; i < 6; i++) session.Add(new ConversationMessage("user", "earlier"));
            session.SaveTo(Path.Combine(_directory, "chat-history.json"));
        }
        _service.Hold = new TaskCompletionSource();
        var chat = Chat();
        chat.InputText = "remember swordfish";
        var send = chat.SendAsync();
        await _service.Asked.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        await chat.NewChatAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);

        send.IsCompleted.Should().BeTrue("New waits for the reply it stopped");
        chat.IsResponding.Should().BeFalse();
        chat.Messages.Should().BeEmpty();
        chat.SessionLog.Should().BeEmpty();
        chat.InputText.Should().BeEmpty("the old question isn't put back for the new conversation");
        File.ReadAllText(KeptFiles().Should().ContainSingle().Subject).Should().Contain("swordfish");

        _service.Hold = null;
        await Say(chat, "hello");
        _service.Said().Should().Equal("hello");
    }

    [AvaloniaFact]
    public async Task New_WhileApplyAsks_WritesNothing_AndSaysNothingInTheNewConversation()
    {
        var chat = Chat();
        await Say(chat, "first");
        var apply = chat.ApplyToActiveFileAsync(Block);

        await chat.NewChatAsync();
        await apply.WaitAsync(TimeSpan.FromSeconds(30), Token);

        _ = _editor.DidNotReceiveWithAnyArgs().TrySetContent(default!, default!, default);
        chat.Messages.Should().BeEmpty();
        chat.SessionLog.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task New_InAnEmptyConversation_LeavesNoFileBehind()
    {
        var chat = Chat();
        await chat.NewChatAsync();
        KeptFiles().Should().BeEmpty();
    }

    // ── settings, and a message that wasn't answered ─────────────────────────

    [AvaloniaFact]
    public async Task Send_ReadsTheSettingsWrittenSinceThePanelOpened()
    {
        WriteSettings("""{"baseUrl":"http://localhost/v1","modelId":"before"}""");
        var chat = Chat();
        WriteSettings("""{"baseUrl":"http://localhost/v1","modelId":"after"}""");

        await Say(chat, "hello");

        _service.Bodies[^1]["model"]!.GetValue<string>().Should().Be("after");
    }

    [AvaloniaFact]
    public async Task AFailedSend_PutsTheMessageBackInTheBox_AndSendingItAgainSaysItOnce()
    {
        _service.Fail = true;
        var chat = Chat();

        await Say(chat, "why does it stop?");

        chat.InputText.Should().Be("why does it stop?");
        chat.Messages.Last().IsError.Should().BeTrue();
        chat.Messages.Should().NotContain(m => m.IsUser);
        chat.SessionLog.Should().BeEmpty();

        _service.Fail = false;
        await chat.SendAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);
        _service.Said().Should().Equal("why does it stop?");
        chat.InputText.Should().BeEmpty();
    }
}
