using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using AvaloniaEdit;
using HexIDE.Controls;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;
using Microsoft.Extensions.Logging;
using Nerdbank.Streams;
using StreamJsonRpc;
using LspLocation = HexIDE.Lsp.Messages.Location;
using RoutedCommand = Avalonia.Labs.Input.RoutedCommand;

namespace HexIDE.Integration.Tests.Views;

public sealed class CarriedFileNavigationTests : IDisposable
{
    private readonly ILspClient client = Substitute.For<ILspClient>();
    private readonly IEditorService editors = Substitute.For<IEditorService>();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-carried-navigation-" + Guid.NewGuid().ToString("N"));
    private Window? window;
    private RelatedDocumentEditorViewModel? model;

    public CarriedFileNavigationTests()
    {
        Directory.CreateDirectory(directory);
        client.IsRunning.Returns(true);
    }

    private TextEditor Show(ILspClient? actualClient = null, string? folder = null)
    {
        var path = Path.Combine(folder ?? directory, "carried.cpp");
        File.WriteAllText(path, "word word\n  target");
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        model = new RelatedDocumentEditorViewModel(actualClient ?? client, Substitute.For<IWindowManager>(),
            Substitute.For<ILocalizationService>(), settings, () => editors).Initialize(new RelatedDocumentDefinition(
                new ProjectDefinition(VBProjectType.EXE, "P"), "carried.cpp", path));
        var view = new RelatedDocumentEditorView { DataContext = model };
        window = new Window { Content = view, Width = 900, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.TextArea.Focus();
        return editor;
    }

    [AvaloniaFact]
    public async Task HighlightsSettleAndClearOnCaretMovement()
    {
        client.SupportsCapability(Arg.Any<string>(), "documentHighlightProvider").Returns(true);
        var stale = new TaskCompletionSource<DocumentHighlight[]?>();
        var pendingToken = CancellationToken.None;
        client.RequestDocumentHighlightAsync(Arg.Any<string>(), new Position(0, 1), Arg.Any<CancellationToken>())
            .Returns(Highlights);
        client.RequestDocumentHighlightAsync(Arg.Any<string>(), new Position(0, 6), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                pendingToken = call.Arg<CancellationToken>();
                return stale.Task;
            });

        var editor = Show();
        editor.CaretOffset = 1;
        Segments(editor).Should().BeEmpty();
        await client.DidNotReceive().RequestDocumentHighlightAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await Until(() => Segments(editor).Length == 2);
        Segments(editor).Should().Equal((0, 4), (5, 9));
        await client.Received(1).RequestDocumentHighlightAsync(model!.DocumentUri!, new Position(0, 1), Arg.Any<CancellationToken>());

        editor.CaretOffset = 6;
        Segments(editor).Should().BeEmpty();
        await Until(() => pendingToken.CanBeCanceled);
        editor.CaretOffset = editor.Document.TextLength;
        pendingToken.IsCancellationRequested.Should().BeTrue();
        stale.SetResult(Highlights);
        Dispatcher.UIThread.RunJobs();
        Segments(editor).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GoToMovesCaretWithinReadOnlyFile(bool declaration)
    {
        var editor = Show();
        editor.IsReadOnly = true;
        editor.CaretOffset = 1;
        var uri = model!.DocumentUri!;
        OfferNavigation(declaration, uri, LspDocumentUri.ForFile(Path.Combine(directory, "other.cpp")));
        var command = Command(declaration);
        var menu = editor.ContextFlyout.Should().BeOfType<MenuFlyout>().Subject;
        menu.Items.OfType<MenuItem>().Should().Contain(item => ReferenceEquals(item.Command, command));
        command.CanExecute(null, editor.TextArea).Should().BeTrue();
        Command(!declaration).CanExecute(null, editor.TextArea).Should().BeFalse();

        var gesture = command.Gestures.Single(g => g.Key == Key.F12);
        var modifiers = (RawInputModifiers)gesture.KeyModifiers;
        window!.KeyPress(gesture.Key, modifiers, PhysicalKey.None, null);
        window!.KeyRelease(gesture.Key, modifiers, PhysicalKey.None, null);

        await Until(() => editor.TextArea.Caret.Line == 2);
        editor.TextArea.Caret.Column.Should().Be(3);
        editor.TextArea.IsKeyboardFocusWithin.Should().BeTrue();
        editors.ReceivedCalls().Should().BeEmpty();
    }

    // clangd names a file by its real path, so a file opened through a linked folder, as macOS's /var is, came back
    // as another document's and the caret stayed put (#6334).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GoToMovesCaretWhenTheServerNamesTheFileByItsRealPath(bool declaration)
    {
        var link = directory + "-link";
        Directory.CreateSymbolicLink(link, directory);
        try
        {
            var editor = Show(folder: link);
            editor.CaretOffset = 1;
            model!.DocumentUri.Should().Be(LspDocumentUri.ForFile(Path.Combine(link, "carried.cpp")));
            OfferNavigation(declaration, LspDocumentUri.ForFile(Path.Combine(directory, "carried.cpp")), model.DocumentUri!);
            Command(declaration).Execute(null, editor.TextArea);

            await Until(() => editor.TextArea.Caret.Line == 2);
            editor.TextArea.Caret.Column.Should().Be(3);
            editors.ReceivedCalls().Should().BeEmpty();
        }
        finally { Directory.Delete(link); }
    }

    // A location names whatever path the server chooses. Matching it through links must not touch one on another
    // machine, since Windows contacts the host to read anything there and offers it the user's credentials (#6131).
    // It goes to the editor service as written.
    [AvaloniaFact]
    public void GoToLeavesALocationOnAnotherMachineToTheEditorService()
    {
        var asked = new List<string>();
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path =>
        {
            lock (asked) asked.Add(path);
            return attributesOf(path);
        };
        try
        {
            var editor = Show();
            editor.CaretOffset = 1;
            const string target = "file://203.0.113.60/share/carried.cpp";
            OfferNavigation(false, target, model!.DocumentUri!);
            Command(false).Execute(null, editor.TextArea);
            Dispatcher.UIThread.RunJobs();

            editors.Received(1).NavigateTo(target, 2, 3);
            lock (asked) asked.Should().NotContain(path => path.Contains("203.0.113.60", StringComparison.Ordinal));
        }
        finally { HexIDE.IO.LocalPath.Attributes = attributesOf; }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void GoToDelegatesOtherFilesToEditorService(bool declaration)
    {
        var editor = Show();
        editor.CaretOffset = 1;
        var target = LspDocumentUri.ForFile(Path.Combine(directory, "other.cpp"));
        OfferNavigation(declaration, target, model!.DocumentUri!);
        var command = Command(declaration);
        command.CanExecute(null, editor.TextArea).Should().BeTrue();
        command.Execute(null, editor.TextArea);
        Dispatcher.UIThread.RunJobs();
        editors.Received(1).NavigateTo(target, 2, 3);
        editor.CaretOffset.Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScriptedServerSeesNavigationOnlyWhenAdvertised(bool advertised)
    {
        var server = new ScriptedServer(advertised);
        var (local, remote) = FullDuplexStream.CreatePair();
        using var rpc = new JsonRpc(new LspMessageHandler(remote, remote, new SystemTextJsonFormatter()), server);
        rpc.StartListening();
        var transport = Substitute.For<ILspTransport>();
        transport.IsAlive.Returns(true);
        transport.LeaveServerRunning.Returns(true);
        transport.ConnectAsync(Arg.Any<IJsonRpcMessageFormatter>(), Arg.Any<CancellationToken>())
            .Returns(c => Task.FromResult<IJsonRpcMessageHandler?>(new LspMessageHandler(local, local, c.Arg<IJsonRpcMessageFormatter>())));
        await using var actualClient = new VBLspClient(transport, Substitute.For<ILogger<VBLspClient>>(), "cpp");
        await actualClient.StartAsync(TestContext.Current.CancellationToken);
        var editor = Show(actualClient);
        try
        {
            editor.CaretOffset = 1;
            var uri = model!.DocumentUri;
            uri.Should().NotBeNull();
            if (advertised)
                await Until(() => server.Requests.Any(request => request.Method == "documentHighlight"));

            foreach (var command in new[] { Command(false), Command(true) })
            {
                command.CanExecute(null, editor.TextArea).Should().Be(advertised);
                command.Execute(null, editor.TextArea);
            }

            if (!advertised)
            {
                await Task.Delay(650, TestContext.Current.CancellationToken);
                server.Requests.Should().BeEmpty();
                return;
            }

            await Until(() => server.Requests.Count == 3);
            server.Requests.Select(request => request.Method).Should().BeEquivalentTo(
                new[] { "documentHighlight", "definition", "declaration" });
            foreach (var (_, request) in server.Requests)
            {
                request.GetProperty("textDocument").GetProperty("uri").GetString().Should().Be(uri);
                request.GetProperty("position").GetProperty("line").GetInt32().Should().Be(0);
                request.GetProperty("position").GetProperty("character").GetInt32().Should().Be(1);
            }
        }
        finally
        {
            window!.Close();
            model!.Dispose();
        }
    }

    private static DocumentHighlight[] Highlights => [new(new(new(0, 0), new(0, 4))), new(new(new(0, 5), new(0, 9)))];

    private static (int Start, int End)[] Segments(TextEditor editor) => editor.TextArea.TextView.BackgroundRenderers
        .OfType<DocumentHighlightRenderer>().SelectMany(renderer => renderer.Segments)
        .Select(segment => (segment.StartOffset, segment.EndOffset)).ToArray();

    private static RoutedCommand Command(bool declaration) =>
        declaration ? ApplicationCommands.GoToDeclarationCommand : ApplicationCommands.GoToDefinitionCommand;

    private void OfferNavigation(bool declaration, string firstUri, string secondUri)
    {
        client.SupportsCapability(model!.DocumentUri!, declaration ? "declarationProvider" : "definitionProvider").Returns(true);
        LspLocation[] locations = [new(firstUri, new(new(1, 2), new(1, 8))), new(secondUri, new(new(0, 0), new(0, 4)))];
        if (declaration)
            client.RequestDeclarationAsync(model.DocumentUri!, new Position(0, 1), Arg.Any<CancellationToken>()).Returns(locations);
        else
            client.RequestDefinitionAsync(model.DocumentUri!, new Position(0, 1), Arg.Any<CancellationToken>()).Returns(locations);
    }

    private static async Task Until(Func<bool> predicate)
    {
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (!predicate() && deadline.Elapsed < TimeSpan.FromSeconds(10))
            await Task.Delay(10, TestContext.Current.CancellationToken);
        predicate().Should().BeTrue();
    }

    private sealed class ScriptedServer(bool advertised)
    {
        public ConcurrentQueue<(string Method, JsonElement Request)> Requests { get; } = new();

        [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
        public JsonElement Initialize(JsonElement p) => JsonSerializer.SerializeToElement(new
        {
            capabilities = new { textDocumentSync = 1, documentHighlightProvider = advertised,
                definitionProvider = advertised, declarationProvider = advertised }
        });
        [JsonRpcMethod("initialized", UseSingleObjectParameterDeserialization = true)]
        public void Initialized(JsonElement p) { }
        [JsonRpcMethod("textDocument/didOpen", UseSingleObjectParameterDeserialization = true)]
        public void Open(JsonElement p) { }
        [JsonRpcMethod("textDocument/didClose", UseSingleObjectParameterDeserialization = true)]
        public void Close(JsonElement p) { }
        [JsonRpcMethod("textDocument/documentHighlight", UseSingleObjectParameterDeserialization = true)]
        public JsonElement Highlight(JsonElement p) => Record("documentHighlight", p);
        [JsonRpcMethod("textDocument/definition", UseSingleObjectParameterDeserialization = true)]
        public JsonElement Definition(JsonElement p) => Record("definition", p);
        [JsonRpcMethod("textDocument/declaration", UseSingleObjectParameterDeserialization = true)]
        public JsonElement Declaration(JsonElement p) => Record("declaration", p);

        private JsonElement Record(string method, JsonElement p)
        {
            Requests.Enqueue((method, p.Clone()));
            return JsonSerializer.SerializeToElement(Array.Empty<object>());
        }
    }

    public void Dispose()
    {
        window?.Close();
        model?.Dispose();
        Directory.Delete(directory, true);
    }
}
