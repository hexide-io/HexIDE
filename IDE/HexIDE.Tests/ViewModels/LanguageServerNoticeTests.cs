using System.ComponentModel;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tools.LanguageServers;

namespace HexIDE.Tests.ViewModels;

/// <summary>The status bar names a language server that couldn't start, for the file in front and only for it (#8539).</summary>
public sealed class LanguageServerNoticeTests : IDisposable
{
    private readonly ILanguageConnectionRegistry _registry = Substitute.For<ILanguageConnectionRegistry>();
    private readonly IDocumentDockService _documents = Substitute.For<IDocumentDockService>();
    private readonly LocalizationService _localization = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hexide-notice-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _shown = [];
    private readonly List<IDisposable> _made = [];

    public LanguageServerNoticeTests() => _localization.Apply("en");

    public void Dispose()
    {
        foreach (var one in _made) one.Dispose();
        _localization.Apply("en");
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static LanguageServerConnection Server(string id, LanguageConnectionState state, int priority = 0,
        LanguageConnectionKind kind = LanguageConnectionKind.LanguageServer) =>
        new(id, id, kind, state, [".md"], "markdown", null, LanguageConnectionTransport.Stdio, null, priority);

    private LanguageServerNotice Notice(params LanguageServerConnection[] servers)
    {
        _registry.Connections.Returns(servers);
        return new LanguageServerNotice(_registry, _documents, _localization, _shown.Add);
    }

    private void InFront(string file)
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, file);
        File.WriteAllText(path, "text");
        var editor = new RelatedDocumentEditorViewModel(Substitute.For<ILspClient>(), Substitute.For<IWindowManager>(),
            _localization, Substitute.For<ISettingsService>(), editors: null)
            .Initialize(new RelatedDocumentDefinition(new ProjectDefinition(VBProjectType.EXE, "Project1"), file, path));
        _made.Add(editor);
        _documents.ActiveDocument.Returns(editor);
        _documents.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(_documents,
            new PropertyChangedEventArgs(nameof(IDocumentDockService.ActiveDocument)));
    }

    private void Now(params LanguageServerConnection[] servers)
    {
        _registry.Connections.Returns(servers);
        _registry.ConnectionsChanged += Raise.Event<EventHandler>(_registry, EventArgs.Empty);
    }

    [AvaloniaFact]
    public void AServerForTheFileInFront_IsNamed_AndAClickAsksForItsCard()
    {
        InFront("README.md");
        var notice = Notice(Server("rumdl", LanguageConnectionState.NotStarted));
        notice.IsShown.Should().BeFalse();

        Now(Server("rumdl", LanguageConnectionState.Failed));

        notice.IsShown.Should().BeTrue();
        notice.Text.Should().Be("rumdl couldn't start");
        notice.ShowServerCommand.Execute(null);
        _shown.Should().Equal("rumdl");
    }

    [AvaloniaFact]
    public void ItGoes_WhenAnotherKindOfFileIsInFront_AndComesBackWithTheFile()
    {
        InFront("README.MD");
        var notice = Notice(Server("rumdl", LanguageConnectionState.Failed));
        notice.IsShown.Should().BeTrue("an extension is the same in capitals");

        InFront("notes.txt");
        notice.IsShown.Should().BeFalse();
        notice.Text.Should().BeEmpty();

        InFront("CHANGES.md");
        notice.IsShown.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData(LanguageConnectionState.NotStarted)]
    [InlineData(LanguageConnectionState.Starting)]
    [InlineData(LanguageConnectionState.Running)]
    [InlineData(LanguageConnectionState.Stopped)]
    public void ItGoes_WhenTheServerHasAnyOtherState(LanguageConnectionState state)
    {
        InFront("README.md");
        var notice = Notice(Server("rumdl", LanguageConnectionState.Failed));
        notice.IsShown.Should().BeTrue();

        Now(Server("rumdl", state));

        notice.IsShown.Should().BeFalse();
        notice.ShowServerCommand.Execute(null);
        _shown.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void OfSeveralThatFailed_TheOneHexIdeWouldAskFirstIsNamed()
    {
        InFront("README.md");

        Notice(Server("a", LanguageConnectionState.Failed, 1), Server("b", LanguageConnectionState.Failed, 5),
            Server("c", LanguageConnectionState.Running, 9)).Text.Should().Be("b couldn't start");
    }

    [AvaloniaFact]
    public void ItFollowsTheLanguage_AndSaysNothingWithNoFileOpen()
    {
        var notice = Notice(Server("rumdl", LanguageConnectionState.Failed));
        notice.IsShown.Should().BeFalse("no file is open that it could help with");
        InFront("README.md");
        var told = 0;
        notice.PropertyChanged += (_, e) => told += e.PropertyName == nameof(notice.Text) ? 1 : 0;

        _localization.Apply("de");

        told.Should().Be(1);
        notice.Text.Should().Be("rumdl konnte nicht starten");
    }

    [AvaloniaFact]
    public void ADebugAdapterIsNoLanguageServer()
    {
        InFront("README.md");

        Notice(Server("adapter", LanguageConnectionState.Failed, kind: LanguageConnectionKind.DebugAdapter)).IsShown.Should().BeFalse();
    }
}
