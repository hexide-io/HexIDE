using Avalonia.Threading;
using AwesomeAssertions.Execution;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Tools.Diagnostics;
using Microsoft.Extensions.Logging;
using LspRange = HexIDE.Lsp.Messages.Range;

namespace HexIDE.Tests.ViewModels;

public class DiagnosticsToolViewModelTests
{
    private const string Uri = "untitled:P/Module1.bas";
    private readonly IDocumentDockService dock = Substitute.For<IDocumentDockService>();
    private readonly IEditorService editors = Substitute.For<IEditorService>();

    private DiagnosticsToolViewModel View(LspClientRegistry registry) => new(registry, registry, dock, editors,
        Substitute.For<ILocalizationService>());

    private static Diagnostic Say(DiagnosticSeverity severity, string message = "problem") =>
        new(new LspRange(new Position(2, 3), new Position(2, 6)), message, severity);

    private static LspClientRegistry Registry() => new([], Substitute.For<ILogger<LspClientRegistry>>());

    [AvaloniaFact]
    public async Task CountsIncludeHiddenSeveritiesAndTrackReplacementAndWithdrawal()
    {
        await using var registry = Registry();
        await registry.InjectDiagnosticsAsync(Uri, [Say(DiagnosticSeverity.Error), Say(DiagnosticSeverity.Warning),
            Say(DiagnosticSeverity.Information), Say(DiagnosticSeverity.Hint)], "server");
        var vm = View(registry);
        vm.Errors = false;
        new[] { vm.ErrorCount, vm.WarningCount, vm.InformationCount, vm.HintCount }.Should().Equal(1, 1, 1, 1);
        await registry.InjectDiagnosticsAsync(Uri, [Say(DiagnosticSeverity.Warning), Say(DiagnosticSeverity.Warning)], "server");
        Dispatcher.UIThread.RunJobs();
        vm.ErrorCount.Should().Be(0);
        vm.WarningCount.Should().Be(2);
        vm.InformationCount.Should().Be(0);
        vm.HintCount.Should().Be(0);
        await registry.ClearDiagnosticsFromAsync("server");
        Dispatcher.UIThread.RunJobs();
        vm.WarningCount.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(new[] { 1 })]
    [InlineData(new[] { 1, 2 })]
    public async Task UnnecessaryHintsAreNeitherListedNorCounted(int[] tags)
    {
        await using var registry = Registry();
        var vm = View(registry);
        await registry.InjectDiagnosticsAsync(Uri, [Say(DiagnosticSeverity.Hint) with { Tags = tags }], "server");
        Dispatcher.UIThread.RunJobs();

        using var assertions = new AssertionScope();
        vm.Rows.Should().BeEmpty();
        vm.HintCount.Should().Be(0);
        vm.Hints = false;
        vm.Rows.Should().BeEmpty();
        vm.HintCount.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(DiagnosticSeverity.Hint, new[] { 2 }, 0, 0, 1)]
    [InlineData(DiagnosticSeverity.Hint, null, 0, 0, 1)]
    [InlineData(DiagnosticSeverity.Warning, new[] { 1 }, 0, 1, 0)]
    [InlineData(null, new[] { 1 }, 1, 0, 0)]
    public async Task OtherDiagnosticsAreListedAndCounted(DiagnosticSeverity? severity, int[]? tags,
        int errors, int warnings, int hints)
    {
        await using var registry = Registry();
        var diagnostic = Say(DiagnosticSeverity.Error) with { Severity = severity, Tags = tags };
        await registry.InjectDiagnosticsAsync(Uri, [diagnostic], "server");
        var vm = View(registry);

        vm.Rows.Should().ContainSingle().Which.Diagnostic.Should().BeEquivalentTo(diagnostic);
        new[] { vm.ErrorCount, vm.WarningCount, vm.HintCount }.Should().Equal(errors, warnings, hints);
    }

    [AvaloniaTheory]
    [InlineData("file:///project/source.bas", "Module1", "Module1")]
    [InlineData("file:///project/read%20me.md", "read me.md", "read me.md")]
    [InlineData("file:///outside/other%20file.txt", null, "other file.txt")]
    public async Task DocumentCellsShowNamesAndKeepTheNavigationUri(string uri, string? member, string expected)
    {
        await using var registry = Registry();
        editors.DocumentNameForUri(uri).Returns(member);
        await registry.InjectDiagnosticsAsync(uri, [Say(DiagnosticSeverity.Error)], "server");
        var row = View(registry).Rows.Single();
        row.Document.Should().Be(expected);
        row.Uri.Should().Be(uri);
    }

    [AvaloniaTheory]
    [InlineData(DiagnosticSeverity.Error, "Error")]
    [InlineData(DiagnosticSeverity.Warning, "Warning")]
    [InlineData(DiagnosticSeverity.Information, "Information")]
    [InlineData(DiagnosticSeverity.Hint, "Hint")]
    public async Task SeverityCellsUseTheirOwnSingularKeys(DiagnosticSeverity severity, string name)
    {
        await using var registry = Registry();
        await registry.InjectDiagnosticsAsync(Uri, [Say(severity)], "server");
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.Tool.Diagnostics.Severity." + name).Returns(name);
        var vm = new DiagnosticsToolViewModel(registry, registry, dock, editors, localization);
        vm.Rows.Single().SeverityText.Should().Be(name);
    }

    [AvaloniaFact]
    public void RowsUseTheConfiguredServerNameAndThePanelHasARegisteredView()
    {
        var registry = Substitute.For<ILanguageConnectionRegistry>();
        registry.Diagnostics.Returns([new OwnedDiagnostic(Uri, "id", Say(DiagnosticSeverity.Error))]);
        registry.Connections.Returns([new LanguageServerConnection("id", "Configured server",
            LanguageConnectionKind.LanguageServer, LanguageConnectionState.Running, [], "vb6", null)]);
        var vm = new DiagnosticsToolViewModel(registry, Substitute.For<ILspClient>(), dock, editors,
            Substitute.For<ILocalizationService>());
        vm.Rows.Should().ContainSingle().Which.Server.Should().Be("Configured server");
        new ViewLocator().Build(vm).Should().BeOfType<DiagnosticsToolView>();
    }

    [AvaloniaFact]
    public async Task OpeningThePanelIncludesPreviouslyReportedUnopenedDocumentsAndTheirOwners()
    {
        await using var registry = Registry();
        await registry.InjectDiagnosticsAsync(Uri, [Say(DiagnosticSeverity.Error)], "first");
        await registry.InjectDiagnosticsAsync(Uri, [Say(DiagnosticSeverity.Warning)], "second");
        var vm = View(registry);
        vm.Rows.Select(r => r.Server).Should().Equal("first", "second");
        vm.Rows.Should().OnlyContain(r => r.Uri == Uri && r.Line == 3);
    }

    [AvaloniaTheory]
    [InlineData(DiagnosticSeverity.Error)]
    [InlineData(DiagnosticSeverity.Warning)]
    [InlineData(DiagnosticSeverity.Information)]
    [InlineData(DiagnosticSeverity.Hint)]
    public async Task EachSeverityCanBeFiltered(DiagnosticSeverity severity)
    {
        await using var registry = Registry();
        await registry.InjectDiagnosticsAsync(Uri, [Say(severity)], "server");
        var vm = View(registry);
        vm.Rows.Should().ContainSingle();
        switch (severity)
        {
            case DiagnosticSeverity.Error: vm.Errors = false; break;
            case DiagnosticSeverity.Warning: vm.Warnings = false; break;
            case DiagnosticSeverity.Information: vm.Information = false; break;
            case DiagnosticSeverity.Hint: vm.Hints = false; break;
        }
        vm.Rows.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task LiveReplacementAndWithdrawalUpdateAnAlreadyOpenPanel()
    {
        await using var registry = Registry();
        var vm = View(registry);
        await registry.InjectDiagnosticsAsync(Uri, [Say(DiagnosticSeverity.Hint)], "server");
        Dispatcher.UIThread.RunJobs();
        vm.Rows.Should().ContainSingle().Which.Severity.Should().Be(DiagnosticSeverity.Hint);
        await registry.InjectDiagnosticsAsync(Uri, [Say(DiagnosticSeverity.Error, "replacement")], "server");
        Dispatcher.UIThread.RunJobs();
        vm.Rows.Should().ContainSingle().Which.Message.Should().Be("replacement");
        await registry.ClearDiagnosticsFromAsync("server");
        Dispatcher.UIThread.RunJobs();
        vm.Rows.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task NavigationUsesTheSelectedRowsDocumentAndOneBasedPosition()
    {
        await using var registry = Registry();
        await registry.InjectDiagnosticsAsync(Uri, [Say(DiagnosticSeverity.Error)], "server");
        var vm = View(registry);
        vm.SelectedRow = vm.Rows.Single();
        vm.NavigateSelected();
        editors.Received().NavigateTo(Uri, 3, 4);
    }

    [AvaloniaFact]
    public async Task CurrentDocumentFilterFollowsEditorChangesAndSurvivesPanelFocus()
    {
        await using var registry = Registry();
        using var first = new RelatedDocumentEditorViewModel(registry, Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(), Substitute.For<HexIDE.IDE.ISettingsService>(), editors: null);
        // The filter also covers carried files, whose URI is independent of a VB6 document identity.
        var path = Path.GetFullPath("diagnostics-1991.md");
        var related = new HexIDE.Runtime.ProjectElements.RelatedDocumentDefinition(TestHelpers.CreateProject("P"), "diagnostics-1991.md", path);
        first.Initialize(related);
        dock.ActiveDocument.Returns(first);
        await registry.InjectDiagnosticsAsync(LspDocumentUri.ForFile(path), [Say(DiagnosticSeverity.Error)], "server");
        var otherPath = Path.GetFullPath("other-diagnostics-1991.md");
        await registry.InjectDiagnosticsAsync(LspDocumentUri.ForFile(otherPath), [Say(DiagnosticSeverity.Warning)], "server");
        var vm = View(registry);
        vm.CurrentDocumentOnly = true;
        vm.Rows.Should().ContainSingle().Which.Uri.Should().Be(LspDocumentUri.ForFile(path));
        vm.ErrorCount.Should().Be(1);
        vm.WarningCount.Should().Be(0);
        dock.ActiveDocument.Returns((BaseEditorWindowViewModel?)null);
        vm.Refresh();
        vm.Rows.Should().ContainSingle();
        using var other = new RelatedDocumentEditorViewModel(registry, Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(), Substitute.For<HexIDE.IDE.ISettingsService>(), editors: null);
        other.Initialize(new HexIDE.Runtime.ProjectElements.RelatedDocumentDefinition(related.Owner, "other.md", otherPath));
        dock.ActiveDocument.Returns(other);
        dock.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(dock, new PropertyChangedEventArgs(nameof(IDocumentDockService.ActiveDocument)));
        vm.Rows.Should().ContainSingle().Which.Uri.Should().Be(LspDocumentUri.ForFile(otherPath));
        vm.ErrorCount.Should().Be(0);
        vm.WarningCount.Should().Be(1);
        vm.CurrentDocumentOnly = false;
        vm.Rows.Should().HaveCount(2);
    }
}
