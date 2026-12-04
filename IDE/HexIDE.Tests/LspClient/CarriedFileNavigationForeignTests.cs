using Avalonia;
using Avalonia.Controls;
using Avalonia.Themes.Simple;
using Avalonia.Threading;
using AvaloniaEdit;
using HexIDE.Conversations;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.ProjectElements;
using Microsoft.Extensions.Logging;

namespace HexIDE.Tests.LspClient;

public class CarriedFileNavigationForeignTests
{
    [ForeignServerFact("cpp")]
    public Task ClangdDefinitionMovesCaretToFunctionInCarriedFile() =>
        HeadlessDispatch.RunAsync(() => RunClangdDefinitionAsync(linked: false), TestContext.Current.CancellationToken);

    // clangd answers with the file's real path. Opened through a linked folder, as macOS's temporary folders are
    // (/var links to /private/var), the answer names another spelling of the same file (#6334). This runs that case
    // on every platform, rather than on macOS alone.
    [ForeignServerFact("cpp")]
    public Task ClangdDefinitionMovesCaretInAFileOpenedThroughALinkedFolder() =>
        HeadlessDispatch.RunAsync(() => RunClangdDefinitionAsync(linked: true), TestContext.Current.CancellationToken);

    private static async Task RunClangdDefinitionAsync(bool linked)
    {
        var token = TestContext.Current.CancellationToken;
        var real = Path.Combine(Path.GetTempPath(), "hexide-carried-clangd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(real);
        var directory = real;
        if (linked)
        {
            directory = real + "-link";
            Directory.CreateSymbolicLink(directory, real);
        }
        try
        {
            using var logging = LoggerFactory.Create(_ => { });
            var server = ForeignServer.Cpp;
            await using var capture = new ConversationLog();
            var transport = new StdioProcessLspTransport(new LspServerInfo(server.Find()!, server.LaunchArguments, directory),
                logging.CreateLogger<StdioProcessLspTransport>());
            await using var client = new VBLspClient(transport, logging.CreateLogger<VBLspClient>(), server.LanguageId, capture: capture, connectionId: "cpp");
            await client.StartAsync(token);
            await capture.DrainAsync();
            client.IsRunning.Should().BeTrue(string.Join(" | ", capture.Snapshot("cpp").Select(entry => $"{entry.Kind}: {entry.Detail}")));

            var path = Path.Combine(directory, "carried.cpp");
            var uri = LspDocumentUri.ForFile(path);
            const string source = "int twice(int n);\nint main() { return twice(21); }\nint twice(int n) { return n * 2; }\n";
            File.WriteAllText(path, source);
            var parsed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            client.DiagnosticsPublished += (_, p) => { if (p.Uri == uri) parsed.TrySetResult(true); };
            var settings = Substitute.For<ISettingsService>();
            settings.TabWidth.Returns(4);
            using var model = new RelatedDocumentEditorViewModel(client, Substitute.For<IWindowManager>(),
                Substitute.For<ILocalizationService>(), settings, editors: null).Initialize(new RelatedDocumentDefinition(
                    new ProjectDefinition(VBProjectType.EXE, "P"), "carried.cpp", path));
            await ForeignServerWait.ForDiagnostics(parsed.Task, capture, "cpp", TimeSpan.FromSeconds(30));

            var view = new RelatedDocumentEditorView { DataContext = model };
            var window = new Window { Content = view, Width = 800, Height = 600 };
            var theme = new SimpleTheme();
            var styles = Application.Current!.Styles;
            styles.Add(theme);
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                var editor = view.FindControl<TextEditor>("TextEditor")!;
                editor.CaretOffset = source.IndexOf("twice(21)", StringComparison.Ordinal);
                var command = ApplicationCommands.GoToDefinitionCommand;
                command.CanExecute(null, editor).Should().BeTrue();
                command.Execute(null, editor);
                var deadline = System.Diagnostics.Stopwatch.StartNew();
                while (editor.TextArea.Caret.Line == 2 && deadline.Elapsed < TimeSpan.FromSeconds(30))
                    await Task.Delay(10, token);

                editor.TextArea.Caret.Line.Should().Be(3);
                editor.TextArea.Caret.Column.Should().Be(5);
            }
            finally
            {
                window.Close();
                styles.Remove(theme);
            }
        }
        finally
        {
            if (linked) Directory.Delete(directory);
            Directory.Delete(real, true);
        }
    }
}
