using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Automation;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Choosing an event in the Procedure box writes its stub and moves the caret into it before the language server has
/// seen the stub. The boxes followed the caret through the server's previous symbols, which placed it in the handler the
/// stub was inserted above, or in none, and the boxes then showed that handler or (General). Where that handler was
/// another object's, the box was rebuilt mid-choice and the choice threw "Index was out of range" (#6468).
/// </summary>
public class ProcedureBoxChoiceTests : IDisposable
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private readonly List<Window> windows = [];
    private readonly List<CodeEditorViewModel> made = [];
    private readonly ILspClient lsp = Substitute.For<ILspClient>();
    private DocumentSymbol[] symbols = [];

    public ProcedureBoxChoiceTests()
    {
        lsp.IsRunning.Returns(true);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ => symbols);
        lsp.RequestFoldingRangesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<FoldingRange>());
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<CompletionItem>());
    }

    public void Dispose()
    {
        foreach (var w in windows) w.Close();
        foreach (var vm in made) vm.Dispose();
        GC.SuppressFinalize(this);
    }

    // Each Sub as a server reports it: from its declaration line to the end of its End Sub line, 0-based.
    private static DocumentSymbol[] SymbolsOf(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var found = new List<DocumentSymbol>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith("Private Sub ", StringComparison.Ordinal)) continue;
            var name = lines[i]["Private Sub ".Length..lines[i].IndexOf('(')];
            var end = Array.FindIndex(lines, i, l => l.StartsWith("End Sub", StringComparison.Ordinal));
            var range = new HexIDE.Lsp.Messages.Range(new Position(i, 0), new Position(end, 7));
            found.Add(new DocumentSymbol(name, SymbolKind.Method, range, range));
        }
        return [.. found];
    }

    private (CodeEditorViewModel Vm, CodeEditorView View) Show(string control, string code, IEventBus? eventBus = null)
    {
        eventBus ??= new EventBus();
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            "VERSION 5.00\r\nBegin VB.Form Form1\r\n" + control + "End\r\nAttribute VB_Name = \"Form1\"\r\n" + code,
            new NullSink())!;
        var vm = new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            eventBus, lsp, settings, Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), Substitute.For<ILocalizationService>()).Initialize(form);
        made.Add(vm);
        var window = new Window { Width = 1200, Height = 800 };
        windows.Add(window);
        window.Show();
        var view = new CodeEditorView { DataContext = vm };
        window.Content = view;
        Dispatcher.UIThread.RunJobs();
        return (vm, view);
    }

    // Text1_Change goes above Text1_KeyUp (#6320), so the caret lands on lines the previous symbols give to KeyUp.
    [AvaloniaFact]
    public async Task A_stub_written_above_a_handler_keeps_the_chosen_event_in_the_Procedure_box()
    {
        var (vm, view) = Show("   Begin VB.TextBox Text1\r\n   End\r\n",
            "Option Explicit\r\n\r\nPrivate Sub Text1_KeyUp(KeyCode As Integer, Shift As Integer)\r\n    Debug.Print KeyCode\r\nEnd Sub\r\n");
        symbols = SymbolsOf(vm.Document.Text);
        await vm.RefreshSymbolsAsync();
        Dispatcher.UIThread.RunJobs();
        var objects = view.FindControl<ComboBox>("ObjectCombo")!;
        var procedures = view.FindControl<ComboBox>("ProcedureCombo")!;
        UiAutomationDriver.Interact(objects, "select", "Text1").Success.Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        vm.SelectedProcedure.Should().Be("KeyUp");

        var chosen = UiAutomationDriver.Interact(procedures, "select", "Change");
        Dispatcher.UIThread.RunJobs();

        chosen.Success.Should().BeTrue(chosen.Error);
        vm.Document.Text.Should().Contain("Private Sub Text1_Change()");
        vm.SelectedObject.Should().Be("Text1");
        vm.SelectedProcedure.Should().Be("Change");
        procedures.SelectedItem.Should().Be("Change");
        var body = vm.Document.Text.IndexOf("Private Sub Text1_Change()\r\n", StringComparison.Ordinal)
            + "Private Sub Text1_Change()\r\n".Length;
        vm.CaretOffset.Should().Be(body);

        // Once the server has the stub, the boxes still agree with the caret.
        symbols = SymbolsOf(vm.Document.Text);
        await vm.RefreshSymbolsAsync();
        Dispatcher.UIThread.RunJobs();
        vm.SelectedObject.Should().Be("Text1");
        vm.SelectedProcedure.Should().Be("Change");
    }

    // A designer double-click on Text1 writes the same stub through the event bus (#1532).
    [AvaloniaFact]
    public async Task A_double_click_stub_written_above_a_handler_shows_its_own_event()
    {
        var bus = new EventBus();
        var (vm, view) = Show("   Begin VB.TextBox Text1\r\n   End\r\n",
            "Option Explicit\r\n\r\nPrivate Sub Text1_KeyUp(KeyCode As Integer, Shift As Integer)\r\n    Debug.Print KeyCode\r\nEnd Sub\r\n", bus);
        symbols = SymbolsOf(vm.Document.Text);
        await vm.RefreshSymbolsAsync();
        Dispatcher.UIThread.RunJobs();

        bus.Publish(new CreateOrNavigateToSubEvent(vm.FormDefinition!, "Text1_Change", "Text1", "Change"));
        Dispatcher.UIThread.RunJobs();

        vm.Document.Text.Should().Contain("Private Sub Text1_Change()");
        vm.SelectedObject.Should().Be("Text1");
        vm.SelectedProcedure.Should().Be("Change");
        view.FindControl<ComboBox>("ProcedureCombo")!.SelectedItem.Should().Be("Change");
    }

    // Form_Unload goes on lines the previous symbols give Text1_Change. Following the caret there switched the boxes to
    // Text1 and rebuilt the Procedure box with its shorter list while the box was still choosing Unload, and the
    // choice threw "Index was out of range" (#6468).
    [AvaloniaFact]
    public async Task Choosing_an_event_late_in_a_long_list_does_not_throw_when_the_stub_lands_in_another_objects_handler()
    {
        var (vm, view) = Show("   Begin VB.TextBox Text1\r\n   End\r\n",
            "Option Explicit\r\n\r\nPrivate Sub Form_Load()\r\nEnd Sub\r\n\r\nPrivate Sub Text1_Change()\r\n    Debug.Print 1\r\n    Debug.Print 2\r\nEnd Sub\r\n");
        symbols = SymbolsOf(vm.Document.Text);
        await vm.RefreshSymbolsAsync();
        Dispatcher.UIThread.RunJobs();
        var objects = view.FindControl<ComboBox>("ObjectCombo")!;
        var procedures = view.FindControl<ComboBox>("ProcedureCombo")!;
        UiAutomationDriver.Interact(objects, "select", "Form").Success.Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        vm.SelectedProcedure.Should().Be("Load");

        var chosen = UiAutomationDriver.Interact(procedures, "select", "Unload");
        Dispatcher.UIThread.RunJobs();

        chosen.Success.Should().BeTrue(chosen.Error);
        vm.Document.Text.Should().Contain("Private Sub Form_Unload(Cancel As Integer)");
        vm.SelectedObject.Should().Be("Form");
        vm.SelectedProcedure.Should().Be("Unload");
        procedures.SelectedItem.Should().Be("Unload");
    }
}
