using System.Runtime.InteropServices;
using HexIDE.Bookmarks;
using HexIDE.Conversations;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter.ConditionalCompilation;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.ViewModels;

public class CodeEditorViewModelTests : IDisposable
{
    private readonly IWindowManager _windowManager = Substitute.For<IWindowManager>();
    private readonly IEditorService _editorService = Substitute.For<IEditorService>();
    private readonly IProjectService _projectService = Substitute.For<IProjectService>();
    private readonly IEventBus _eventBus = Substitute.For<IEventBus>();
    private readonly ILspClient _lspClient = Substitute.For<ILspClient>();
    private readonly ISettingsService _settingsService = Substitute.For<ISettingsService>();
    private readonly IStatusBarService _statusBarService = Substitute.For<IStatusBarService>();
    private readonly IBookmarkService _bookmarkService = Substitute.For<IBookmarkService>();
    private readonly HexIDE.Debugging.IBreakpointService _breakpointService = Substitute.For<HexIDE.Debugging.IBreakpointService>();
    private readonly HexIDE.Runtime.Debugging.IDebugController _debugController = Substitute.For<HexIDE.Runtime.Debugging.IDebugController>();
    private readonly HexIDE.Debugging.IRunScope _runScope = Substitute.For<HexIDE.Debugging.IRunScope>();
    private readonly ILocalizationService _localization = Substitute.For<ILocalizationService>();
    private CodeEditorViewModel? _sut;
    private readonly HexIDE.Tools.RecentEditHistory recentEdits = new(new EventBus());

    public CodeEditorViewModelTests()
    {
        _localization.GetString("Str.Document.CodeSuffix").Returns("Code");

        _eventBus.Subscribe<CreateOrNavigateToSubEvent>(Arg.Any<Action<CreateOrNavigateToSubEvent>>())
            .Returns(Substitute.For<IDisposable>());
        _eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>())
            .Returns(Substitute.For<IDisposable>());
        _eventBus.Subscribe<FormUnloadedEvent>(Arg.Any<Action<FormUnloadedEvent>>())
            .Returns(Substitute.For<IDisposable>());
    }

    private CodeEditorViewModel CreateSut(ILanguageEditing? editing = null, ExternalDebugService? externalDebugger = null)
    {
        _sut = new CodeEditorViewModel(
            _windowManager, _editorService, _projectService, _eventBus, _lspClient, _settingsService, _statusBarService, _bookmarkService, _breakpointService, _debugController, _runScope, _localization, externalDebugger: externalDebugger, recentEditHistory: recentEdits, languageEditing: editing);
        return _sut;
    }

    private CodeEditorViewModel CreateConditionalEditor(InterpreterConditionalCode? reader = null)
    {
        var editing = Substitute.For<ILanguageEditing>();
        editing.ConditionalCodeFor(DocumentLanguage.Vb6).Returns(reader ?? new InterpreterConditionalCode());
        return CreateSut(editing);
    }

    public void Dispose()
    {
        _sut?.Dispose();
    }

    private const string BreakpointProbe = "Sub Main()\n    Dim x As Long\nEnd Sub";

    [Vb6Format]
    [AvaloniaFact]
    public async Task ToggleBreakpointShowsTheEngineRefusal()
    {
        var module = TestHelpers.CreateModule();
        module.UpdateCode(BreakpointProbe);
        var vm = CreateSut().Initialize(module);
        var line = vm.CodeWindowText.HeaderLineCount + 2;
        const string message = "Breakpoint not allowed on this line";
        _localization.GetString("Str.CodeEditor.Msg.BreakpointNotAllowed").Returns(message);
        _runScope.RefusesBreakpoint(module.Owner, vm.Document.Text, line).Returns(true);

        vm.ToggleBreakpoint(line).Should().BeFalse();

        _breakpointService.DidNotReceiveWithAnyArgs().Toggle(default!, default);
        await _windowManager.Received(1).MessageBox(message, null, MessageBoxButtons.Ok);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ToggleBreakpointRemovesAHeldBreakpointWithoutAskingTheEngine()
    {
        var module = TestHelpers.CreateModule();
        module.UpdateCode(BreakpointProbe);
        var vm = CreateSut().Initialize(module);
        var line = vm.CodeWindowText.HeaderLineCount + 2;
        _breakpointService.IsBreakpoint(vm.Identity, line).Returns(true);
        _runScope.RefusesBreakpoint(module.Owner, vm.Document.Text, line).Returns(true);

        vm.ToggleBreakpoint(line).Should().BeTrue();

        _breakpointService.Received(1).Toggle(vm.Identity, line);
        _runScope.DidNotReceiveWithAnyArgs().RefusesBreakpoint(default!, default!, default);
        await _windowManager.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ToggleBreakpointDuringExternalDebuggingDoesNotAskTheRunScope()
    {
        var directory = Directory.CreateTempSubdirectory("hexide-breakpoint-");
        await using var log = new ConversationLog(armEveryConnection: true);
        var external = new ExternalDebugService(log);
        var run = external.StartUnaskedAsync(await DebugAdapter.ExternalDebugServiceTests.Configuration(directory.FullName, "breakpoints"));
        try
        {
            await DebugAdapter.ExternalDebugServiceTests.WaitFor(external, () => external.CanEditBreakpoints);
            var module = TestHelpers.CreateModule();
            module.AbsolutePath = Path.Combine(directory.FullName, "Module1.bas");
            module.UpdateCode(BreakpointProbe);
            var vm = CreateSut(externalDebugger: external).Initialize(module);
            var line = vm.CodeWindowText.HeaderLineCount + 2;
            _runScope.RefusesBreakpoint(module.Owner, vm.Document.Text, line).Returns(true);

            vm.ToggleBreakpoint(line).Should().BeTrue();

            external.GetBreakpoints(vm.GetDocumentUriPublic()).Should().ContainSingle(row => row.RequestedLine == line);
            _runScope.DidNotReceiveWithAnyArgs().RefusesBreakpoint(default!, default!, default);
            await _windowManager.DidNotReceiveWithAnyArgs().MessageBox(default!);
        }
        finally
        {
            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            directory.Delete(true);
        }
    }

    // Measured in VB6 SP6: docs/vb6-fidelity-oracle/the-object-and-procedure-boxes-follow-the-caret.md.
    private const string CaretProbe = "Option Explicit\nDim m As Long\n\nPrivate Sub Command1_Click()\n    m = 1\nEnd Sub\n\nPrivate Sub Foo()\n    m = 2\nEnd Sub\n\n' comment above Form_Load\nPrivate Sub Form_Load()\n    m = 3\nEnd Sub";

    private async Task<CodeEditorViewModel> CaretProbeEditor(bool refresh = true)
    {
        var form = new FormDefinition(TestHelpers.CreateProject(),
            [new(HexIDE.Runtime.Components.FormComponentClass.Instance, "Form1"),
             new(HexIDE.Runtime.Components.CommandButtonComponentClass.Instance, "Command1")], CaretProbe);
        var editor = CreateSut().Initialize(form);
        var first = editor.Document.GetLineByOffset(editor.Document.Text.IndexOf("Option Explicit", StringComparison.Ordinal)).LineNumber - 1;
        DocumentSymbol Symbol(string name, int start, int end)
        {
            var range = new HexIDE.Lsp.Messages.Range(new Position(first + start - 1, 0), new Position(first + end - 1, 7));
            var selection = new HexIDE.Lsp.Messages.Range(range.Start, range.Start);
            return new(name, SymbolKind.Method, range, selection);
        }
        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [Symbol("Command1_Click", 4, 6), Symbol("Foo", 8, 10), Symbol("Form_Load", 13, 15)]);
        if (refresh)
        {
            await editor.RefreshSymbolsAsync();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
        return editor;
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(1, "(General)", "(Declarations)")]
    [InlineData(2, "(General)", "(Declarations)")]
    [InlineData(3, "Command1", "Click")]
    [InlineData(4, "Command1", "Click")]
    [InlineData(5, "Command1", "Click")]
    [InlineData(6, "Command1", "Click")]
    [InlineData(7, "(General)", "Foo")]
    [InlineData(8, "(General)", "Foo")]
    [InlineData(9, "(General)", "Foo")]
    [InlineData(10, "(General)", "Foo")]
    [InlineData(11, "Form", "Load")]
    [InlineData(12, "Form", "Load")]
    [InlineData(13, "Form", "Load")]
    [InlineData(14, "Form", "Load")]
    [InlineData(15, "Form", "Load")]
    public async Task CaretSelectsOracleProcedureWithoutSideEffects(int line, string obj, string procedure)
    {
        var editor = await CaretProbeEditor();
        var before = editor.Document.Text;
        var first = editor.Document.GetLineByOffset(before.IndexOf("Option Explicit", StringComparison.Ordinal)).LineNumber;
        var offset = editor.Document.GetLineByNumber(first + line - 1).Offset;
        var focus = 0;
        editor.FocusWindowRequest += () => focus++;

        editor.CaretOffset = offset;

        editor.SelectedObject.Should().Be(obj);
        editor.SelectedProcedure.Should().Be(procedure);
        editor.CaretOffset.Should().Be(offset);
        editor.Document.Text.Should().Be(before);
        focus.Should().Be(0);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task CaretSelectionUpdatesWhenSymbolsArrive()
    {
        var editor = await CaretProbeEditor(refresh: false);
        editor.CaretOffset = editor.Document.Text.IndexOf("m = 1", StringComparison.Ordinal);
        var before = editor.Document.Text;
        var offset = editor.CaretOffset;
        var focus = 0;
        editor.FocusWindowRequest += () => focus++;

        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        editor.SelectedObject.Should().Be("Command1");
        editor.SelectedProcedure.Should().Be("Click");
        editor.CaretOffset.Should().Be(offset);
        editor.Document.Text.Should().Be(before);
        focus.Should().Be(0);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task CaretMovingAwayAllowsPickingEarlierHandlerAgain()
    {
        var editor = await CaretProbeEditor();
        editor.SelectedObject = "Command1";
        editor.SelectedProcedure = "Click";
        editor.CaretOffset = editor.Document.Text.IndexOf("m = 2", StringComparison.Ordinal);
        editor.SelectedObject = "Command1";
        editor.SelectedProcedure = "Click";

        editor.CaretOffset.Should().Be(editor.Document.GetLineByOffset(
            editor.Document.Text.IndexOf("Private Sub Command1_Click", StringComparison.Ordinal)).EndOffset);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task CaretInBasSelectsGeneralProcedure()
    {
        var module = TestHelpers.CreateModule();
        module.UpdateCode("Option Explicit\nPrivate Sub Foo()\n    Beep\nEnd Sub");
        var editor = CreateSut().Initialize(module);
        var line = editor.Document.GetLineByOffset(editor.Document.Text.IndexOf("Private Sub", StringComparison.Ordinal)).LineNumber - 1;
        var range = new HexIDE.Lsp.Messages.Range(new Position(line, 0), new Position(line + 2, 7));
        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol("Foo", SymbolKind.Method, range, range)]);
        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        editor.CaretOffset = editor.Document.Text.IndexOf("Beep", StringComparison.Ordinal);

        editor.SelectedObject.Should().Be("(General)");
        editor.SelectedProcedure.Should().Be("Foo");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Command1_Name_Click", null, SymbolKind.Method, "Command1_Name", "Click")]
    [InlineData("Command1_NotAnEvent", null, SymbolKind.Method, "(General)", "Command1_NotAnEvent")]
    [InlineData("Value", "Property Let", SymbolKind.Property, "(General)", "Value [PropertyLet]")]
    public async Task CaretSelectsTheListedEntry(string name, string? detail, SymbolKind kind, string obj, string procedure)
    {
        var form = new FormDefinition(TestHelpers.CreateProject(),
            [new(HexIDE.Runtime.Components.FormComponentClass.Instance, "Form1"),
             new(HexIDE.Runtime.Components.CommandButtonComponentClass.Instance, "Command1"),
             new(HexIDE.Runtime.Components.CommandButtonComponentClass.Instance, "Command1_Name")], "Option Explicit\n");
        var editor = CreateSut().Initialize(form);
        editor.Document.Text = "Option Explicit\nPrivate Sub " + name + "()\n    Beep\nEnd Sub";
        var range = new HexIDE.Lsp.Messages.Range(new Position(1, 0), new Position(3, 7));
        var outer = new HexIDE.Lsp.Messages.Range(new Position(0, 0), new Position(3, 7));
        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol("Outer", SymbolKind.Method, outer, outer, Children:
                [new(name, kind, range, range, Detail: detail)])]);
        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        editor.CaretOffset = editor.Document.Text.IndexOf("Beep", StringComparison.Ordinal);

        editor.SelectedObject.Should().Be(obj);
        editor.SelectedProcedure.Should().Be(procedure);
        editor.ProcedureNames.Should().Contain(procedure);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WatchProceduresUseTextBeforeSymbolsArrive(bool open)
    {
        var module = TestHelpers.CreateModule();
        module.Owner.AddModule(module);
        module.UpdateCode("Sub Saved()\nEnd Sub");
        var dock = Substitute.For<IDocumentDockService>();
        if (open)
        {
            var editor = CreateSut().Initialize(module);
            editor.Document.Text = "Sub Current()\nEnd Sub";
            editor.CaretOffset = 0;
            editor.OutlineSymbols.Should().BeEmpty();
            dock.ActiveDocument.Returns(editor);
            dock.OpenDocuments.Returns(new BaseEditorWindowViewModel[] { editor });
        }
        else dock.OpenDocuments.Returns(Array.Empty<BaseEditorWindowViewModel>());
        var projects = Substitute.For<IProjectManager>();
        projects.StartupProject.Returns(module.Owner);
        projects.LoadedProjects.Returns(new[] { module.Owner });
        var result = await new HexIDE.Tools.WatchDialogContextSource(dock, projects, InBoxRegistry.LanguageEditing()).ReadAsync("(All Procedures)");
        result.Modules.Single().Procedures.Should().Equal(open ? "Current" : "Saved");
        await _lspClient.DidNotReceive().RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task WatchListsEachAccessorApartAndSortsTheList()
    {
        var module = TestHelpers.CreateModule();
        module.Owner.AddModule(module);
        var editor = CreateSut().Initialize(module);
        _lspClient.IsRunning.Returns(true);
        var range = new HexIDE.Lsp.Messages.Range(new Position(0, 0), new Position(1, 0));
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            new[] { "Get", "Let", "Set" }.Select(accessor => new DocumentSymbol($"Value ({accessor})", SymbolKind.Property, range, range))
                .Append(new DocumentSymbol("Bump", SymbolKind.Method, range, range)).ToArray());
        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(editor);
        dock.OpenDocuments.Returns(new BaseEditorWindowViewModel[] { editor });
        var result = await new HexIDE.Tools.WatchDialogContextSource(dock, Substitute.For<IProjectManager>(), InBoxRegistry.LanguageEditing()).ReadAsync("(All Procedures)");
        // As VB6 lists them: each accessor apart as `Value(Get)`, and sorted, so a Sub declared last comes first (#4401).
        result.Modules.Single().Procedures.Should().Equal("Bump", "Value(Get)", "Value(Let)", "Value(Set)");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GeneralProceduresExcludeDesignerControlsFromNestedSymbols(bool controlArray)
    {
        // RDCore's designer members share Property kind with accessors (#4526).
        var root = new HexIDE.Runtime.Components.ComponentInstance(
            HexIDE.Runtime.Components.FormComponentClass.Instance, "Form1");
        var shape = new HexIDE.Runtime.Components.ComponentInstance(
            HexIDE.Runtime.Components.ShapeComponentClass.Instance, "Shape1");
        if (controlArray)
            shape.UnknownRawProperties.Add(new HexIDE.Runtime.Components.ComponentInstance.UnknownRawProperty("Index", ["      Index = 0"]));
        var components = new List<HexIDE.Runtime.Components.ComponentInstance> { root, shape };
        if (controlArray)
        {
            var second = new HexIDE.Runtime.Components.ComponentInstance(
                HexIDE.Runtime.Components.ShapeComponentClass.Instance, "Shape1");
            second.UnknownRawProperties.Add(new HexIDE.Runtime.Components.ComponentInstance.UnknownRawProperty("Index", ["      Index = 1"]));
            components.Add(second);
        }
        var form = new FormDefinition(TestHelpers.CreateProject(), components, "");
        var editor = CreateSut().Initialize(form);
        var range = new HexIDE.Lsp.Messages.Range(new Position(18, 0), new Position(22, 28));
        var empty = new HexIDE.Lsp.Messages.Range(new Position(0, 0), new Position(0, 0));
        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol("Form1", SymbolKind.Class, range, range, Children:
            [
                new("Shape1", SymbolKind.Property, empty, empty),
                new("Bump", SymbolKind.Method, range, range),
                new("Form_Load", SymbolKind.Method, range, range),
                new("Form", SymbolKind.Method, range, range),
                new("Value", SymbolKind.Property, range, range),
                new("ZeroWidth", SymbolKind.Function, empty, empty)
            ])]);

        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        editor.SelectedObject.Should().Be("(General)");
        editor.ObjectNames.Should().NotContain("Shape1");
        editor.ProcedureNames.Should().Equal("(Declarations)", "Bump", "Form", "Form_Load", "Value", "ZeroWidth");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData(ModuleKind.StandardModule)]
    [InlineData(ModuleKind.ClassModule)]
    public async Task GeneralProceduresKeepFlatSymbols(ModuleKind? kind)
    {
        var vm = CreateSut();
        var editor = kind is { } moduleKind
            ? vm.Initialize(TestHelpers.CreateModule(kind: moduleKind))
            : vm.Initialize(TestHelpers.CreateForm());
        var range = new HexIDE.Lsp.Messages.Range(new Position(0, 0), new Position(1, 0));
        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol("Bump", SymbolKind.Method, range, range),
             new DocumentSymbol("Value (Get)", SymbolKind.Property, range, range),
             new DocumentSymbol("Value (Let)", SymbolKind.Property, range, range),
             new DocumentSymbol("Value (Set)", SymbolKind.Property, range, range)]);

        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        editor.ProcedureNames.Should().Equal("(Declarations)", "Bump", "Value [PropertyGet]", "Value [PropertyLet]", "Value [PropertySet]");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task GeneralProceduresDistinguishRdcoreAccessorsAndKeepSelection()
    {
        var editor = CreateSut().Initialize(TestHelpers.CreateModule());
        editor.Document.Text = "Get\nLet\nSet\n";
        _lspClient.IsRunning.Returns(true);
        var symbols = new[] { "Get", "Let", "Set" }.Select((accessor, line) =>
        {
            var range = new HexIDE.Lsp.Messages.Range(new Position(line, 0), new Position(line + 1, 0));
            return new DocumentSymbol("Value", SymbolKind.Property, range, range, Detail: "Property " + accessor);
        }).ToArray();
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(symbols);

        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        editor.ProcedureNames.Should().Equal("(Declarations)", "Value [PropertyGet]", "Value [PropertyLet]", "Value [PropertySet]");
        editor.SelectedProcedure = "Value [PropertyLet]";
        editor.CaretOffset.Should().Be(editor.Document.GetLineByNumber(2).Offset);

        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        editor.SelectedProcedure.Should().Be("Value [PropertyLet]");
        editor.SelectedProcedure = null;
        editor.SelectedProcedure = "Value [PropertySet]";
        editor.CaretOffset.Should().Be(editor.Document.GetLineByNumber(3).Offset);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(SymbolKind.Property, "Value", "pRoPeRtY lEt", "Value [PropertyLet]")]
    [InlineData(SymbolKind.Property, "Value (Set)", "Property Get", "Value (Set) [PropertyGet]")]
    [InlineData(SymbolKind.Property, "Value (Let)", "Other", "Value [PropertyLet]")]
    [InlineData(SymbolKind.Property, "Value", "Other", "Value")]
    [InlineData(SymbolKind.Method, "Value (Get)", "Property Get", "Value (Get)")]
    public async Task GeneralProcedureTextUsesOnlyPropertyAccessorMetadata(
        SymbolKind kind, string name, string detail, string expected)
    {
        var editor = CreateSut().Initialize(TestHelpers.CreateModule());
        var range = new HexIDE.Lsp.Messages.Range(new Position(0, 0), new Position(1, 0));
        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol(name, kind, range, range, Detail: detail)]);
        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        editor.ProcedureNames.Should().Equal("(Declarations)", expected);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task DuplicateProcedureTextNavigatesToFirstSymbol()
    {
        var editor = CreateSut().Initialize(TestHelpers.CreateModule());
        editor.Document.Text = "First\nSecond\nThird\n";
        var first = new HexIDE.Lsp.Messages.Range(new Position(1, 0), new Position(2, 0));
        var second = new HexIDE.Lsp.Messages.Range(new Position(2, 0), new Position(3, 0));
        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol("Value", SymbolKind.Property, first, first, Detail: "Property Let"),
             new DocumentSymbol("Value (Let)", SymbolKind.Property, second, second)]);
        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        editor.ProcedureNames.Should().Equal("(Declarations)", "Value [PropertyLet]");
        editor.SelectedProcedure = "Value [PropertyLet]";
        editor.CaretOffset.Should().Be(editor.Document.GetLineByNumber(2).Offset);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task GeneralProceduresMatchMeasuredVb6Order()
    {
        // Measured list and declaration order: docs/vb6-fidelity-oracle/the-procedure-boxs-entries-for-a-propertys-accessors.md
        var editor = CreateSut().Initialize(TestHelpers.CreateModule(kind: ModuleKind.ClassModule));
        var range = new HexIDE.Lsp.Messages.Range(new Position(0, 0), new Position(1, 0));
        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new("Zed", SymbolKind.Method, range, range),
             new("Value", SymbolKind.Property, range, range, Detail: "Property Get"),
             new("Value", SymbolKind.Property, range, range, Detail: "Property Let"),
             new("Value", SymbolKind.Property, range, range, Detail: "Property Set"),
             new("Alpha", SymbolKind.Function, range, range),
             new("Beta", SymbolKind.Property, range, range, Detail: "Property Get"),
             new("Gamma", SymbolKind.Property, range, range, Detail: "Property Set"),
             new("Gamma", SymbolKind.Property, range, range, Detail: "Property Let"),
             new("Gamma", SymbolKind.Property, range, range, Detail: "Property Get")]);

        await editor.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        editor.ProcedureNames.Should().Equal("(Declarations)", "Alpha", "Beta [PropertyGet]",
            "Gamma [PropertyGet]", "Gamma [PropertyLet]", "Gamma [PropertySet]",
            "Value [PropertyGet]", "Value [PropertyLet]", "Value [PropertySet]", "Zed");
    }

    [AvaloniaFact]
    public async Task PropertyChosenThroughDialogEvaluatesInItsFrame()
    {
        var module = TestHelpers.CreateModule();
        module.Owner.AddModule(module);
        module.UpdateCode("""
            Dim result As Long
            result = Value
            Property Get Value() As Long
                Dim inner As Integer
                inner = 49
                Stop
                Value = inner
            End Property
            Property Let Value(ByVal n As Long)
            End Property
            """);
        var projects = Substitute.For<IProjectManager>();
        projects.StartupProject.Returns(module.Owner);
        projects.LoadedProjects.Returns(new[] { module.Owner });
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(Array.Empty<BaseEditorWindowViewModel>());
        var context = await new HexIDE.Tools.WatchDialogContextSource(dock, projects, InBoxRegistry.LanguageEditing()).ReadAsync("(All Procedures)");
        _localization.GetString("Str.Dialog.AddWatch.AllContext").Returns("(All Procedures)");
        var store = new HexIDE.Debugging.WatchService();
        var dialog = new AddWatchDialogViewModel(_localization, store, module.Name, "inner", modules: context.Modules);
        dialog.Procedures.Should().Equal("(All Procedures)", "Value(Get)", "Value(Let)");
        dialog.SelectedProcedure = dialog.Procedures[1];
        dialog.OkCommand.Execute(null);
        var debugger = new HexIDE.Runtime.Debugging.DebugController();
        var interpreter = new HexIDE.Runtime.Interpreter.BasicInterpreter(
            Substitute.For<HexIDE.Runtime.Interpreter.IBasicStandardLibrary>(),
            new HexIDE.Runtime.Interpreter.ModuleExecutionContext(),
            new HexIDE.Runtime.Interpreter.ExecutionEnvironment(), module.Code, module.Name) { DebugController = debugger };
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        debugger.Stopped += _ => stopped.TrySetResult();
        var run = interpreter.Execute();
        try
        {
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(15));
            var value = await ((HexIDE.Runtime.Debugging.IDebugController)debugger)
                .EvaluateScopedWatchAsync("inner", store.Watches.Single().Context);
            value!.Display.Should().Be("49");
            store.Watches.Single().Context.Should().Be($"{module.Name}.Value(Get)");
            debugger.GetLocals()!.WatchContext.Should().Be($"{module.Name}.Value(Get)");
            debugger.GetLocals()!.Context.Should().Be($"{module.Name}.Value", "the Locals label is unchanged");
            var other = await ((HexIDE.Runtime.Debugging.IDebugController)debugger)
                .EvaluateScopedWatchAsync("inner", $"{module.Name}.Value(Let)");
            other!.Display.Should().Be("<Out of context>");
            var spaced = await ((HexIDE.Runtime.Debugging.IDebugController)debugger)
                .EvaluateScopedWatchAsync("inner", $"{module.Name}.Value (Get)");
            spaced!.Display.Should().Be("<Out of context>");
        }
        finally { debugger.Stop(); await run; }
    }

    // #4245: each new code window starts with the project's target, for both member kinds.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(VbaBitness.None, 0)]
    [InlineData(VbaBitness.Bit32, 1)]
    [InlineData(VbaBitness.Bit64, 2)]
    public void Conditional_preview_defaults_to_project_bitness(VbaBitness bitness, int expected)
    {
        var module = TestHelpers.CreateModule();
        module.Owner.VbaBitness = bitness;
        var moduleVm = CreateConditionalEditor().Initialize(module);
        moduleVm.ConditionalTargetIndex.Should().Be(expected);
        moduleVm.Dispose();
        var form = TestHelpers.CreateForm(name: "Form1");
        form.Owner.VbaBitness = bitness;
        CreateConditionalEditor().Initialize(form).ConditionalTargetIndex.Should().Be(expected);
    }

    // #4821: the constants target takes precedence over the bitness default, for forms and modules.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(VbaBitness.None)]
    [InlineData(VbaBitness.Bit32)]
    [InlineData(VbaBitness.Bit64)]
    public void RDCore_project_defaults_to_RDCore_preview(VbaBitness bitness)
    {
        var module = TestHelpers.CreateModule();
        module.Owner.ExtensionTail = "[HexIDE]\r\nTargets=RDCore\r\n";
        module.Owner.VbaBitness = bitness;
        var moduleVm = CreateConditionalEditor().Initialize(module);
        moduleVm.ConditionalTargetIndex.Should().Be(5);
        moduleVm.Dispose();
        var form = TestHelpers.CreateForm(name: "Form1");
        form.Owner.ExtensionTail = "[HexIDE]\r\nTargets=RDCore\r\n";
        form.Owner.VbaBitness = bitness;
        CreateConditionalEditor().Initialize(form).ConditionalTargetIndex.Should().Be(5);
    }

    // #4890: RDCore.SDK PredefinedConditionalConstants.cs (Of), SDK 0.1.11-alpha.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("WINDOWS", false, "0,1,1,0,0,1,1,1")]
    [InlineData("WINDOWS", true, "0,1,1,0,0,1,1,1")]
    [InlineData("OSX", false, "0,0,1,1,0,1,1,1")]
    [InlineData("OSX", true, "0,0,0,1,0,1,1,1")]
    [InlineData("LINUX", false, "0,0,0,0,1,1,1,1")]
    [InlineData("LINUX", true, "0,0,0,0,1,1,1,1")]
    public void Editor_greying_uses_the_recorded_host_table(string host, bool windowsOnly, string row)
    {
        var module = TestHelpers.CreateModule();
        module.Owner.ExtensionTail = "[HexIDE]\r\nTargets=RDCore\r\n";
        _settingsService.RDCoreWin64OnlySetOnWindows.Returns(windowsOnly);
        var reader = new InterpreterConditionalCode();
        using var vm = CreateConditionalEditor(reader).Initialize(module);
        var constants = new ConditionalConstants(ConditionalConstants.NoArguments)
        {
            Target = vm.ConditionalTargetId,
            Win64OnlySetOnWindows = vm.ConditionalWin64OnlySetOnWindows,
        };
        var platform = OSPlatform.Create(host);
        var names = new[] { "Win16", "Win32", "Win64", "Mac", "Linux", "Is64BitEnv", "VBA6", "VBA7" };
        var values = row.Split(',');
        var condition = string.Join(" And ", names.Select((name, i) => $"({name} = {values[i]})"));
        var source = $"#If {condition} Then\nactive\n#Else\ninactive\n#End If\n";
        reader.InactiveLines(source, constants, platform, stop: TestContext.Current.CancellationToken).Should().Equal(new LineRange(4, 4));
        InterpreterConditionalCode.TargetBuiltIns(constants, platform)!.Keys.Should().BeEquivalentTo(names);
    }

    // Excel for Mac 16.115, #4821: the RDCore option leaves VBA previews unchanged.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Mac_VBA_preview_retains_its_table(bool windowsOnly)
    {
        var constants = new ConditionalConstants(ConditionalConstants.NoArguments)
        {
            Target = "vba64",
            Win64OnlySetOnWindows = windowsOnly,
        };
        var builtIns = InterpreterConditionalCode.TargetBuiltIns(constants, OSPlatform.OSX)!;
        builtIns.Keys.Should().BeEquivalentTo("Win16", "Win32", "Win64", "Mac", "VBA6", "VBA7");
        new InterpreterConditionalCode().InactiveLines(
            "#If Win32 = 0 And Win64 = 1 And Mac = 1 Then\nactive\n#Else\ninactive\n#End If",
            constants, OSPlatform.OSX, stop: TestContext.Current.CancellationToken).Should().Equal(new LineRange(4, 4));
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Mac_editor_pause_preview_follows_the_installation_setting(bool windowsOnly)
    {
        var form = TestHelpers.CreateForm();
        form.Owner.ExtensionTail = "[HexIDE]\r\nTargets=RDCore\r\n";
        _settingsService.RDCoreWin64OnlySetOnWindows.Returns(windowsOnly);
        var reader = new InterpreterConditionalCode();
        using var vm = CreateConditionalEditor(reader).Initialize(form);
        var constants = new ConditionalConstants(ConditionalConstants.NoArguments)
        {
            Target = vm.ConditionalTargetId,
            Win64OnlySetOnWindows = vm.ConditionalWin64OnlySetOnWindows,
        };
        reader.InactiveLines(
            "#If Win32 Or Win64 Then\nSleep 1\n#Else\nTimer\n#End If",
            constants, OSPlatform.OSX, stop: TestContext.Current.CancellationToken).Should().Equal(new LineRange(windowsOnly ? 2 : 4, windowsOnly ? 2 : 4));
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task AddWatchInDeclarationsDefaultsToActiveModule()
    {
        _localization.GetString("Str.Dialog.AddWatch.AllContext").Returns("(All Procedures)");
        _localization.GetString("Str.Dialog.AddWatch.AllModules").Returns("(All Modules)");
        var module = TestHelpers.CreateModule();
        module.Owner.AddModule(module);
        var editor = CreateSut().Initialize(module);
        editor.CaretOffset = editor.Document.TextLength;
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(editor);
        dock.OpenDocuments.Returns(new BaseEditorWindowViewModel[] { editor });
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(new[] { module.Owner });
        projects.StartupProject.Returns(module.Owner);
        var other = new ModuleDefinition(module.Owner, "OtherModule", ModuleKind.ClassModule);
        other.UpdateCode("Function Square() As Long\nEnd Function");
        module.Owner.AddModule(other);
        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(DocumentWireName.For(other), Arg.Any<CancellationToken>())
            .Returns([new DocumentSymbol("Square", SymbolKind.Function,
                new HexIDE.Lsp.Messages.Range(new Position(2, 0), new Position(5, 0)),
                new HexIDE.Lsp.Messages.Range(new Position(2, 9), new Position(2, 15)))]);
        _debugController.GetLocals().Returns(new HexIDE.Runtime.Debugging.DebugScope("Module1.Square", []));
        var watches = new HexIDE.Tools.WatchesToolViewModel(_localization, new HexIDE.Debugging.WatchService(), _debugController, _windowManager)
        { DialogContextSource = new HexIDE.Tools.WatchDialogContextSource(dock, projects, InBoxRegistry.LanguageEditing()) };
        await watches.OpenAddWatchDialog("modvar");
        var dialog = (AddWatchDialogViewModel)_windowManager.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == "ShowDialog").GetArguments()[0]!;
        dialog.OkCommand.Execute(null);
        watches.Service.Watches.Single().Context.Should().Be(module.Name);
        watches.Rows.Single().Context.Should().Be(module.Name);
        dialog.SelectedModule!.Name.Should().Be(module.Name);
        dialog.Procedures.Should().Equal("(All Procedures)");
        dialog.Modules.Select(m => m.Name).Should().Equal("(All Modules)", module.Name, "OtherModule");
        dialog.SelectedModule = dialog.Modules[2];
        dialog.Procedures.Should().Equal("(All Procedures)", "Square");
        dialog.SelectedProcedure = "Square";
        dialog.OkCommand.Execute(null);
        watches.Service.Watches.Last().Context.Should().Be("OtherModule.Square");
        dialog.SelectedModule = dialog.Modules[1];
        dialog.Procedures.Should().Equal("(All Procedures)");
        dialog.SelectedProcedure.Should().Be("(All Procedures)");
        // (All Modules) offers (All Procedures) alone, stores its own context, and the Context column shows it blank (#4452).
        dialog.SelectedModule = dialog.Modules[0];
        dialog.Procedures.Should().Equal("(All Procedures)");
        dialog.OkCommand.Execute(null);
        watches.Service.Watches.Last().Context.Should().Be("(All Modules)");
        watches.Rows.Single(row => row.Watch == watches.Service.Watches.Last()).Context.Should().BeEmpty();
    }

    // VB6 SP6, Add Watch and Quick Watch alike (#8397): the procedure the caret is in, its header and End line included, and not
    // the paused one. So the other procedure's local is out of context, and never shows a value of the paused one's.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("total = 7", "total", "Module1.Work", "7")]
    [InlineData("shared = n", "shared", "Module1.Other", "<Out of context>")]
    [InlineData("Sub Other(", "n", "Module1.Other", "<Out of context>")]
    [InlineData("End Sub ' Other", "n", "Module1.Other", "<Out of context>")]
    [InlineData("X = 1", "shared", "Module1.X(Get)", "<Out of context>")]
    [InlineData("Property Let", "v", "Module1.X(Let)", "<Out of context>")]
    [InlineData("' between", "shared", "Module1", "<Expression not defined in context>")]
    public async Task AWatchStartsInTheCaretsProcedureWhileAnotherIsPaused(string caret, string expression, string context, string value)
    {
        const string code = """
            Work
            Sub Work()
                Dim total As Long, shared As Long
                shared = 3
                total = 7
                Stop
            End Sub ' Work
            ' between
            Sub Other(ByVal n As Long)
                Dim shared As Long
                shared = n
            End Sub ' Other
            Property Get X() As Long
                X = 1
            End Property
            Property Let X(ByVal v As Long)
            End Property
            """;
        _localization.GetString("Str.Dialog.AddWatch.AllContext").Returns("(All Procedures)");
        _localization.GetString("Str.Dialog.AddWatch.AllModules").Returns("(All Modules)");
        var module = TestHelpers.CreateModule();
        module.Owner.AddModule(module);
        var editor = CreateSut().Initialize(module);
        editor.Document.Text = code;
        editor.CaretOffset = code.IndexOf(caret, StringComparison.Ordinal);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(editor);
        dock.OpenDocuments.Returns(new BaseEditorWindowViewModel[] { editor });
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(new[] { module.Owner });
        projects.StartupProject.Returns(module.Owner);
        var debugger = new HexIDE.Runtime.Debugging.DebugController();
        var interpreter = new HexIDE.Runtime.Interpreter.BasicInterpreter(
            Substitute.For<HexIDE.Runtime.Interpreter.IBasicStandardLibrary>(), new HexIDE.Runtime.Interpreter.ModuleExecutionContext(),
            new HexIDE.Runtime.Interpreter.ExecutionEnvironment(), code, module.Name) { DebugController = debugger };
        var watches = new HexIDE.Tools.WatchesToolViewModel(_localization, new HexIDE.Debugging.WatchService(), debugger, _windowManager)
        { DialogContextSource = new HexIDE.Tools.WatchDialogContextSource(dock, projects, InBoxRegistry.LanguageEditing()) };
        var stopped = new TaskCompletionSource();
        debugger.Stopped += _ => stopped.TrySetResult();
        var run = interpreter.Execute();
        try
        {
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            await watches.OpenAddWatchDialog(expression);
            Dialog().OkCommand.Execute(null);
            watches.Service.Watches.Single().Context.Should().Be(context);
            watches.Rows.Single().Value.Should().Be(value);

            // Edit Watch keeps the watch's own context, wherever the caret has gone since.
            editor.CaretOffset = code.IndexOf(caret == "total = 7" ? "shared = n" : "total = 7", StringComparison.Ordinal);
            watches.SelectedItem = watches.Rows.Single();
            await watches.EditSelected();
            Dialog().OkCommand.Execute(null);
            watches.Service.Watches.Single().Context.Should().Be(context);
        }
        finally { debugger.Stop(); await run; }

        AddWatchDialogViewModel Dialog() => (AddWatchDialogViewModel)_windowManager.ReceivedCalls()
            .Last(c => c.GetMethodInfo().Name == "ShowDialog").GetArguments()[0]!;
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ClosingADirtyCodeWindowKeepsItsProjectTextOnTheLanguageLayer()
    {
        var module = TestHelpers.CreateModule();
        var vm = CreateSut().Initialize(module);
        _projectService.HasUnsavedChanges(module).Returns(true);
        vm.Document.Insert(vm.Document.TextLength, "' retained");
        var uri = vm.GetDocumentUriPublic();

        vm.Dispose();

        module.Code.Should().EndWith("' retained");
        await _lspClient.DidNotReceive().CloseDocumentAsync(uri, Arg.Any<CancellationToken>());
        ProjectLspDocument.Reopened(_lspClient, vm.Identity); // release the test's project holder
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("i = 3")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Condition_dialog_uses_existing_expression_and_applies_confirmation_only(string? answer)
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateModule());
        _breakpointService.IsBreakpoint(vm.Identity, 9).Returns(true);
        _breakpointService.GetCondition(vm.Identity, 9).Returns("j = 4");
        _localization.GetString("Str.Debug.Conditions.Edit").Returns("Condition…");
        _localization.GetString("Str.Debug.Conditions.Prompt").Returns("Break only when True:");
        _windowManager.InputBox("Break only when True:", "Condition…", "j = 4").Returns(Task.FromResult(answer));
        await vm.EditBreakpointConditionAsync(9);
        await _windowManager.Received().InputBox("Break only when True:", "Condition…", "j = 4");
        vm.DescribeExternalBreakpoint(9).Should().Be("j = 4");
        if (answer is null) _breakpointService.DidNotReceive().SetCondition(vm.Identity, 9, Arg.Any<string?>());
        else _breakpointService.Received().SetCondition(vm.Identity, 9, answer);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task InlineValuesResolveAllKindsAtLineEndsAndIgnoreMissingLocals()
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateModule(name: "Module1"));
        vm.Document.Text = "    x = 1\n    title";
        _settingsService.ShowInlineValues.Returns(true);
        _debugController.State.Returns(HexIDE.Runtime.Debugging.DebugState.Paused);
        _debugController.CurrentStop.Returns(new HexIDE.Runtime.Debugging.StoppedInfo(
            HexIDE.Runtime.Debugging.StopReason.Step, "Module1", 1));
        var xValue = "7";
        _debugController.GetLocals().Returns(_ => new HexIDE.Runtime.Debugging.DebugScope("Module1.Main",
            [new("X", xValue, "Integer"), new("title", "\"hello\"", "String")]));
        _debugController.EvaluateAsync("x = 1").Returns(_ =>
        {
            xValue = "1";
            return Task.FromResult<string?>(null);
        });
        var x = new HexIDE.Lsp.Messages.Range(new(0, 4), new(0, 5));
        var title = new HexIDE.Lsp.Messages.Range(new(1, 4), new(1, 9));
        _lspClient.RequestInlineValuesAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(),
            Arg.Any<InlineValueContext>(), Arg.Any<CancellationToken>()).Returns([
                new InlineValueText(x, "given"), new InlineValueVariableLookup(x, false),
                new InlineValueVariableLookup(x, true), new InlineValueVariableLookup(x, false, "absent"),
                new InlineValueVariableLookup(title, true), new InlineValueEvaluatableExpression(x, "x = 1"),
                new InlineValueEvaluatableExpression(x), new InlineValueEvaluatableExpression(x, "bad")]);
        _debugController.EvaluateWatchAsync("x = 1").Returns(new HexIDE.Runtime.Debugging.DebugEvalResult(
            true, "False", "Boolean", false, new("x = 1", "False", "Boolean")));
        _debugController.EvaluateWatchAsync("x").Returns(new HexIDE.Runtime.Debugging.DebugEvalResult(
            true, "7", "Integer", true, new("x", "7", "Integer")));
        _debugController.EvaluateWatchAsync("bad").Returns(new HexIDE.Runtime.Debugging.DebugEvalResult(
            false, "error", "", false, new("bad", "error", "")));
        var visible = new HexIDE.Lsp.Messages.Range(new(0, 0), new(1, 9));
        var hints = await vm.RequestInlineValuesAsync(visible, TestContext.Current.CancellationToken);
        hints.Select(h => h.Text).Should().Equal(["given, x = 7, x = 1 = False", "title = \"hello\""],
            "the lookup and the evaluated x read the same, so the line shows it once");
        hints.Select(h => h.Position).Should().Equal(new Position(0, 9), new Position(1, 9));
        await _lspClient.Received(1).RequestInlineValuesAsync(vm.GetDocumentUriPublic(), visible,
            new InlineValueContext(0, new(new(0, 0), new(0, 9))), Arg.Any<CancellationToken>());
        await _debugController.DidNotReceive().EvaluateAsync(Arg.Any<string>());
        _debugController.GetLocals()!.Locals[0].Value.Should().Be("7", "a server expression must not assign to x");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false, "Module1", HexIDE.Runtime.Debugging.DebugState.Paused)]
    [InlineData(true, "Other", HexIDE.Runtime.Debugging.DebugState.Paused)]
    [InlineData(true, "Module1", HexIDE.Runtime.Debugging.DebugState.Running)]
    public async Task InlineValuesRequireTheSettingAndAPauseInThisModule(bool enabled, string module,
        HexIDE.Runtime.Debugging.DebugState state)
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateModule(name: "Module1"));
        _settingsService.ShowInlineValues.Returns(enabled);
        _debugController.State.Returns(state);
        _debugController.CurrentStop.Returns(new HexIDE.Runtime.Debugging.StoppedInfo(
            HexIDE.Runtime.Debugging.StopReason.Step, module, 1));
        (await vm.RequestInlineValuesAsync(new(new(0, 0), new(0, 1)), TestContext.Current.CancellationToken))
            .Should().BeEmpty();
        await _lspClient.DidNotReceive().RequestInlineValuesAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(),
            Arg.Any<InlineValueContext>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task InlineValueSessionRequestsOnStopsRefreshesAndScrollingAndClearsOnContinue()
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateModule(name: "Module1"));
        vm.Document.Text = "x\ny";
        _settingsService.ShowInlineValues.Returns(true);
        var stop = new HexIDE.Runtime.Debugging.StoppedInfo(HexIDE.Runtime.Debugging.StopReason.Step, "Module1", 1);
        var first = new HexIDE.Lsp.Messages.Range(new(0, 0), new(0, 1));
        var second = new HexIDE.Lsp.Messages.Range(new(1, 0), new(1, 1));
        _lspClient.RequestInlineValuesAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(),
            Arg.Any<InlineValueContext>(), Arg.Any<CancellationToken>()).Returns([new InlineValueText(first, "value")]);
        _lspClient.HandlesRefresh(Arg.Any<string>(), _lspClient).Returns(true);
        InlayHint[] shown = [];
        using var session = vm.CreateInlineValueSession(hints => shown = hints);
        session.SetVisibleRange(first);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        await _lspClient.DidNotReceive().RequestInlineValuesAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(),
            Arg.Any<InlineValueContext>(), Arg.Any<CancellationToken>());
        _debugController.State.Returns(HexIDE.Runtime.Debugging.DebugState.Paused);
        _debugController.CurrentStop.Returns(stop);
        _debugController.Stopped += Raise.Event<Action<HexIDE.Runtime.Debugging.StoppedInfo>>(stop);
        await PumpInlineValuesUntil(() => shown.Length == 1);
        var calls = _lspClient.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "RequestInlineValuesAsync");
        _lspClient.InlineValueRefreshRequested += Raise.Event<EventHandler>(_lspClient, EventArgs.Empty);
        await PumpInlineValuesUntil(() => _lspClient.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "RequestInlineValuesAsync") > calls);
        session.SetVisibleRange(second);
        await PumpInlineValuesUntil(() => _lspClient.ReceivedCalls().Any(c => c.GetMethodInfo().Name == "RequestInlineValuesAsync"
            && Equals(c.GetArguments()[1], second)));
        _debugController.State.Returns(HexIDE.Runtime.Debugging.DebugState.Running);
        _debugController.CurrentStop.Returns((HexIDE.Runtime.Debugging.StoppedInfo?)null);
        _debugController.Continued += Raise.Event<Action>();
        await PumpInlineValuesUntil(() => shown.Length == 0);
        _debugController.State.Returns(HexIDE.Runtime.Debugging.DebugState.Paused);
        _debugController.CurrentStop.Returns(stop);
        _debugController.Stopped += Raise.Event<Action<HexIDE.Runtime.Debugging.StoppedInfo>>(stop);
        await PumpInlineValuesUntil(() => shown.Length == 1);
        _settingsService.ShowInlineValues.Returns(false);
        _settingsService.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(_settingsService,
            new PropertyChangedEventArgs(nameof(ISettingsService.ShowInlineValues)));
        await PumpInlineValuesUntil(() => shown.Length == 0);
        _lspClient.ClearReceivedCalls();
        session.SetVisibleRange(first);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        await _lspClient.DidNotReceive().RequestInlineValuesAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(),
            Arg.Any<InlineValueContext>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InlineValuesDiscardRepliesAfterContinueOrANewerStop(bool newerStop)
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateModule(name: "Module1"));
        vm.Document.Text = "x\ny";
        _settingsService.ShowInlineValues.Returns(true);
        _debugController.State.Returns(HexIDE.Runtime.Debugging.DebugState.Paused);
        var stop = new HexIDE.Runtime.Debugging.StoppedInfo(HexIDE.Runtime.Debugging.StopReason.Step, "Module1", 1);
        _debugController.CurrentStop.Returns(stop);
        var pending = new TaskCompletionSource<InlineValue[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var visible = new HexIDE.Lsp.Messages.Range(new(0, 0), new(1, 1));
        var requests = 0;
        _lspClient.RequestInlineValuesAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(),
            Arg.Any<InlineValueContext>(), Arg.Any<CancellationToken>()).Returns(_ =>
                ++requests == 1 ? pending.Task : Task.FromResult<InlineValue[]>([new InlineValueText(visible, "new")]));
        InlayHint[] shown = [];
        using var session = vm.CreateInlineValueSession(hints => shown = hints);
        session.SetVisibleRange(visible);
        await PumpInlineValuesUntil(() => requests == 1);
        if (newerStop)
        {
            stop = stop with { Line = 2 };
            _debugController.CurrentStop.Returns(stop);
            _debugController.Stopped += Raise.Event<Action<HexIDE.Runtime.Debugging.StoppedInfo>>(stop);
            await PumpInlineValuesUntil(() => shown.Length > 0);
        }
        else
        {
            _debugController.State.Returns(HexIDE.Runtime.Debugging.DebugState.Stopped);
            _debugController.CurrentStop.Returns((HexIDE.Runtime.Debugging.StoppedInfo?)null);
            _debugController.Continued += Raise.Event<Action>();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
        pending.SetResult([new InlineValueText(visible, "old")]);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        shown.Select(h => h.Text).Should().Equal(newerStop ? new[] { "new" } : Array.Empty<string>());
    }

    private static async Task PumpInlineValuesUntil(Func<bool> done)
    {
        for (var attempt = 0; attempt < 1000 && !done(); attempt++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        done().Should().BeTrue();
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task InlayHintsUseTheWholeDocumentAndRespectTheToggle()
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateForm(name: "Form1"));
        var hint = new InlayHint(new Position(1, 7),
            System.Text.Json.JsonDocument.Parse("\"label\"").RootElement.Clone());
        _settingsService.ShowInlayHints.Returns(true);
        _lspClient.RequestInlayHintsAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(),
            Arg.Any<CancellationToken>()).Returns([hint]);
        (await vm.RequestInlayHintsAsync(TestContext.Current.CancellationToken)).Should().Equal(hint);
        var last = vm.Document.GetLineByNumber(vm.Document.LineCount);
        await _lspClient.Received(1).RequestInlayHintsAsync(vm.GetDocumentUriPublic(),
            new(new(0, 0), new(last.LineNumber - 1, last.Length)), Arg.Any<CancellationToken>());
        _lspClient.ClearReceivedCalls();
        _settingsService.ShowInlayHints.Returns(false);
        (await vm.RequestInlayHintsAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
        await _lspClient.DidNotReceive().RequestInlayHintsAsync(Arg.Any<string>(),
            Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Removing_a_module_closes_only_its_code_editor()
    {
        Action<ModuleUnloadedEvent>? unloaded = null;
        _eventBus.Subscribe<ModuleUnloadedEvent>(Arg.Any<Action<ModuleUnloadedEvent>>())
            .Returns(ci =>
            {
                unloaded = ci.Arg<Action<ModuleUnloadedEvent>>();
                return Substitute.For<IDisposable>();
            });
        var module = TestHelpers.CreateModule();
        var vm = CreateSut().Initialize(module);
        var closes = 0;
        vm.CloseRequest += _ => closes++;

        unloaded.Should().NotBeNull();
        unloaded!(new ModuleUnloadedEvent(TestHelpers.CreateModule()));
        closes.Should().Be(0);
        unloaded(new ModuleUnloadedEvent(module));
        closes.Should().Be(1);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void RecentEdits_RecordsModuleEditsAfterInitialization()
    {
        var module = TestHelpers.CreateModule();
        module.Owner.AddModule(module);
        var vm = CreateSut().Initialize(module);
        recentEdits.Entries.Should().BeEmpty();
        vm.Document.Insert(vm.Document.TextLength, "' edited");
        recentEdits.Entries.Should().ContainSingle();
        recentEdits.Entries[0].Document.Should().Be(DocumentIdentity.For(module));
        recentEdits.Entries[0].Line.Should().Be(vm.Document.LineCount);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void RecentEdits_RecordsFormEditsAfterInitialization()
    {
        var form = TestHelpers.CreateForm();
        form.Owner.AddForm(form);
        var vm = CreateSut().Initialize(form);
        recentEdits.Entries.Should().BeEmpty();
        vm.Document.Insert(vm.Document.TextLength, "' edited");
        recentEdits.Entries.Should().ContainSingle();
        recentEdits.Entries[0].Document.Should().Be(DocumentIdentity.For(form));
        recentEdits.Entries[0].Preview.Should().EndWith("' edited");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void ModifiedMarker_FollowsCodeEditsAndRevertWithoutRenderingModel()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        _projectService.ClearReceivedCalls();
        var original = vm.Document.Text;
        vm.Document.Insert(vm.Document.TextLength, "' edited");
        vm.IsModified.Should().BeTrue();
        _projectService.DidNotReceive().HasUnsavedChanges(form);
        vm.Document.Text = original;
        vm.IsModified.Should().BeFalse();
    }

    // Put back after a crash, or added and never saved (#8610).
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void A_window_opens_marked_where_its_document_has_unsaved_work(bool isForm, bool unsaved)
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var module = new ModuleDefinition(form.Owner, "Module1", ModuleKind.StandardModule);
        _projectService.HasUnsavedChanges(form).Returns(unsaved);
        _projectService.HasUnsavedChanges(module).Returns(unsaved);

        var vm = isForm ? CreateSut().Initialize(form) : CreateSut().Initialize(module);

        vm.IsModified.Should().Be(unsaved);
        // One that closes with unsaved work keeps its language-server session for as long as its project is open.
        _projectService.HasUnsavedChanges(form).Returns(false);
        _projectService.HasUnsavedChanges(module).Returns(false);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void ModifiedMarker_FollowsFlushAndMatchingSave()
    {
        Action<ApplyAllUnsavedChangesEvent> flush = null!;
        Action<DocumentSavedEvent> saved = null!;
        _eventBus.Subscribe(Arg.Do<Action<ApplyAllUnsavedChangesEvent>>(x => flush = x));
        _eventBus.Subscribe(Arg.Do<Action<DocumentSavedEvent>>(x => saved = x));
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        vm.Document.Insert(vm.Document.TextLength, "' edited");
        _projectService.HasUnsavedChanges(form).Returns(true);
        flush(new ApplyAllUnsavedChangesEvent());
        vm.IsModified.Should().BeTrue();
        _projectService.HasUnsavedChanges(form).Returns(false);
        saved(new DocumentSavedEvent(TestHelpers.CreateForm(name: "Other"), null));
        vm.IsModified.Should().BeTrue();
        saved(new DocumentSavedEvent(form, null));
        vm.IsModified.Should().BeFalse();
    }

    // ── Edit-while-running reset prompt (VB6-faithful E&C affordance) ──

    [AvaloniaFact]
    public async Task ConfirmResetWhileRunningAsync_OK_RequestsProjectEnd()
    {
        _windowManager.TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string>(), MessageBoxButtons.OkCancel, Arg.Any<MessageBoxIcon>())
            .Returns(MessageBoxResult.Ok);

        var reset = await CreateSut().ConfirmResetWhileRunningAsync();

        reset.Should().BeTrue();
        _eventBus.Received(1).Publish(Arg.Any<EndProjectRequestedEvent>());
    }

    [AvaloniaFact]
    public async Task ConfirmResetWhileRunningAsync_Cancel_KeepsRunning()
    {
        _windowManager.TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string>(), MessageBoxButtons.OkCancel, Arg.Any<MessageBoxIcon>())
            .Returns(MessageBoxResult.Cancel);

        var reset = await CreateSut().ConfirmResetWhileRunningAsync();

        await _windowManager.Received(1).TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.OkCancel, MessageBoxIcon.Warning);
        reset.Should().BeFalse();
        _eventBus.DidNotReceive().Publish(Arg.Any<EndProjectRequestedEvent>());
    }

    [AvaloniaFact]
    public void IsProjectRunning_ReflectsTheDebugController()
    {
        _debugController.IsSessionActive.Returns(true);
        CreateSut().IsProjectRunning.Should().BeTrue();
    }

    // ── Initialization — Form ────────────────────────────────────────

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false, "Form")]
    [InlineData(true, "UserControl")]
    public void RootEventEntry_UsesHandlerPrefix(bool userControl, string prefix)
    {
        var vm = userControl
            ? CreateSut().Initialize(CreateUserControl())
            : CreateSut().Initialize(TestHelpers.CreateForm(name: "MainForm"));

        vm.ObjectNames.Should().Equal("(General)", prefix);
        vm.SelectedObject = prefix;
        vm.ProcedureNames.Should().Contain("Click");
        vm.SelectedProcedure = "Click";
        vm.BufferBody.Should().Contain($"Private Sub {prefix}_Click()");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Load")]
    [InlineData("Resize")]
    public void FormLifecycleEntry_WritesHandler(string eventName)
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateForm(name: "MainForm"));
        vm.SelectedObject = "Form";

        vm.ProcedureNames.Should().Contain(eventName);
        vm.SelectedProcedure = eventName;
        vm.BufferBody.Should().Contain($"Private Sub Form_{eventName}()");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void FormLoadEntry_NavigatesToExistingHandler()
    {
        var form = TestHelpers.CreateForm(name: "MainForm");
        form.UpdateCode("Private Sub Form_Load()\r\nEnd Sub\r\n");
        var vm = CreateSut().Initialize(form);
        var before = vm.Document.Text;
        vm.SelectedObject = "Form";
        vm.SelectedProcedure = "Load";

        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(vm.Document.GetLineByOffset(
            before.IndexOf("Private Sub Form_Load()", StringComparison.Ordinal)).EndOffset);
        vm.ProcedureNames.Should().Contain("Load");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Form_SetsFormDefinition()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);

        vm.FormDefinition.Should().BeSameAs(form);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Form_SetsDocumentTextFromFormCode()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);

        vm.Document.Text.Should().Be(form.Code);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Form_ObjectNamesContainsGeneral()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);

        vm.ObjectNames.Should().Contain("(General)");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Form_TitleContainsFormAndProjectName()
    {
        var project = TestHelpers.CreateProject("MyProject");
        var form = TestHelpers.CreateForm(owner: project, name: "MainForm");
        var vm = CreateSut().Initialize(form);

        vm.Title.Should().Contain("MyProject");
        vm.Title.Should().Contain("MainForm");
    }

    // ── Initialization — Module ──────────────────────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_SetsModuleDefinition()
    {
        var module = TestHelpers.CreateModule(name: "Module1");
        var vm = CreateSut().Initialize(module);

        vm.ModuleDefinition.Should().BeSameAs(module);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_SetsDocumentTextToTheWholeFile()
    {
        // Renamed and retargeted rather than adjusted. It asserted buffer == Code, which was the contract
        // #273 task 3.2 exists to replace: the buffer is now the whole file, so that one line number means
        // the same thing to the editor, a language server, the interpreter and the debugger. A module
        // HexIDE created has no preserved header, so its prefix is the canonical literal.
        var module = TestHelpers.CreateModule(name: "Module1");
        var vm = CreateSut().Initialize(module);

        vm.Document.Text.Should().Be("Attribute VB_Name = \"Module1\"\r\n" + module.Code);
        vm.BufferBody.Should().Be(module.Code, "the split has to invert the composition exactly");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Form_ShowsItsDesignerHalfInFrontOfItsCode()
    {
        // The form half of the same rule. A form HexIDE created has no designer text, so nothing is put in
        // front of it -- there is no file yet for the buffer to differ from.
        var form = TestHelpers.CreateForm(name: "Form1");
        form.RecordDesignerText("VERSION 5.00\r\nBegin VB.Form Form1 \r\nEnd\r\n");
        var vm = CreateSut().Initialize(form);

        vm.Document.Text.Should().StartWith("VERSION 5.00").And.EndWith(form.Code);
        vm.BufferBody.Should().Be(form.Code);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AFormWithNoFileShowsItsCodeAlone()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);

        vm.Document.Text.Should().Be(form.Code);
        vm.BufferBody.Should().Be(form.Code);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AModuleWhoseHeaderWasNotRecognisedGetsNoPrefix()
    {
        // A headerless file records an empty header; a developer can then type a name into its code (#3757).
        // Prepending the canonical literal would show two names. Null means "never read from disk"; empty means
        // "read, and nothing was split off", and the buffer must tell them apart.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.RecordOriginalHeader("");
        module.UpdateCode("' generated\r\nAttribute VB_Name = \"Module1\"\r\nOption Explicit\r\n");

        var vm = CreateSut().Initialize(module);

        vm.Document.Text.Should().Be(module.Code);
        vm.BufferBody.Should().Be(module.Code);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_ObjectNamesContainsOnlyGeneral()
    {
        var module = TestHelpers.CreateModule(name: "Module1");
        var vm = CreateSut().Initialize(module);

        vm.ObjectNames.Should().ContainSingle()
            .Which.Should().Be("(General)");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_TitleContainsModuleAndProjectName()
    {
        var project = TestHelpers.CreateProject("MyProject");
        var module = TestHelpers.CreateModule(owner: project, name: "Utilities");
        var vm = CreateSut().Initialize(module);

        vm.Title.Should().Contain("MyProject");
        vm.Title.Should().Contain("Utilities");
    }

    // ── Undo history after a load (#673) ─────────────────────────────

    private const string SomeCode = "Private Sub Foo()\r\n    Debug.Print 1\r\nEnd Sub\r\n";

    [Vb6Format]
    [AvaloniaFact]
    public void OpeningAModuleLeavesNothingToUndo()
    {
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode(SomeCode);
        var vm = CreateSut().Initialize(module);

        vm.Document.UndoStack.CanUndo.Should().BeFalse("loading the code is not an edit the developer can undo");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void OpeningAFormLeavesNothingToUndo()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        form.UpdateCode(SomeCode);
        var vm = CreateSut().Initialize(form);

        vm.Document.UndoStack.CanUndo.Should().BeFalse("loading the code is not an edit the developer can undo");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void UndoingOneEditMoreThanWasMadeCannotEmptyTheWindow()
    {
        // The reported path: one real edit, then two Undos. The second used to undo the load itself and leave
        // the buffer empty, which the next save wrote to disk.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode(SomeCode);
        var vm = CreateSut().Initialize(module);

        vm.Document.Insert(0, "x");
        vm.Document.UndoStack.Undo();
        if (vm.Document.UndoStack.CanUndo) vm.Document.UndoStack.Undo();

        // BufferBody, not Document.Text: since #273 task 3.2 the buffer holds the whole file, so a module's
        // own `Attribute VB_Name` header sits above the code. What this test is about is that the code
        // survived, and the code is the body.
        vm.BufferBody.Should().Be(SomeCode);
        vm.Document.TextLength.Should().BeGreaterThan(0, "undoing past the load must not empty the window");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AReloadFromDiskLeavesNothingToUndo()
    {
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode(SomeCode);
        var vm = CreateSut().Initialize(module);
        vm.Document.Insert(0, "x");

        // A module has no designer prefix, so the reload is body-only. ReloadFrom takes both halves since
        // #273 task 3.2, because a form's buffer holds its designer block above the code.
        vm.ReloadFrom("", "Private Sub Bar()\r\nEnd Sub\r\n");

        vm.Document.UndoStack.CanUndo.Should().BeFalse("undoing across a reload would put back text the file no longer has");
    }

    // ── Document URI ─────────────────────────────────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public void GetDocumentUri_AFormWithNoFile_IsNamedUntitledUnderItsProject()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);

        vm.GetDocumentUriPublic().Should().Be("untitled:TestProject/Form1.frm");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void GetDocumentUri_AModuleWithNoFile_IsNamedUntitledUnderItsProject()
    {
        var module = TestHelpers.CreateModule(name: "Module1");
        var vm = CreateSut().Initialize(module);

        vm.GetDocumentUriPublic().Should().Be("untitled:TestProject/Module1.bas");
    }

    // ── LSP open on init ─────────────────────────────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Form_WhenLspRunning_CallsOpenDocument()
    {
        _lspClient.IsRunning.Returns(true);
        var form = TestHelpers.CreateForm(name: "Form1");

        CreateSut().Initialize(form);

        _lspClient.Received(1).OpenDocumentAsync(
            "untitled:TestProject/Form1.frm",
            form.Code,
            true,
            Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Form_TellsTheClientEvenWhenNoServerIsRunning()
    {
        // This used to assert the opposite, mirroring a gate in the view-model rather than a requirement.
        // The gate was a defect: the client tracks a document BEFORE checking whether a server is up, and
        // replays every tracked document after a (re)connect — so skipping the call meant a file opened
        // while the server was down was never tracked and never replayed once it came back. It also has to
        // go for lazy start to work at all: opening a document is what starts the server claiming its
        // language, so a gate on "is one running" leaves nothing to do the starting.
        _lspClient.IsRunning.Returns(false);
        var form = TestHelpers.CreateForm(name: "Form1");

        CreateSut().Initialize(form);

        _lspClient.Received(1).OpenDocumentAsync(
            "untitled:TestProject/Form1.frm", form.Code, true, Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_WhenLspRunning_CallsOpenDocument()
    {
        _lspClient.IsRunning.Returns(true);
        var module = TestHelpers.CreateModule(name: "Module1");

        CreateSut().Initialize(module);

        _lspClient.Received(1).OpenDocumentAsync(
            "untitled:TestProject/Module1.bas",
            // The whole file since #273 task 3.2 -- see the sibling assertion below.
            "Attribute VB_Name = \"Module1\"\r\n" + module.Code,
            true,
            Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_TellsTheClientEvenWhenNoServerIsRunning()
    {
        // This used to assert the opposite, mirroring a gate in the view-model rather than a requirement.
        // The gate was a defect: the client tracks a document BEFORE checking whether a server is up, and
        // replays every tracked document after a (re)connect — so skipping the call meant a file opened
        // while the server was down was never tracked and never replayed once it came back. It also has to
        // go for lazy start to work at all: opening a document is what starts the server claiming its
        // language, so a gate on "is one running" leaves nothing to do the starting.
        _lspClient.IsRunning.Returns(false);
        var module = TestHelpers.CreateModule(name: "Module1");

        CreateSut().Initialize(module);

        // The WHOLE file, which is the point of the change rather than a side effect of it: a server that
        // reads a document from disk and a server that is handed the buffer must see the same text, or the
        // positions they report do not mean the same thing.
        _lspClient.Received(1).OpenDocumentAsync(
            "untitled:TestProject/Module1.bas",
            "Attribute VB_Name = \"Module1\"\r\n" + module.Code, true, Arg.Any<CancellationToken>());
    }

    // ── Dirty detection follows the split (#273 task 3.2a) ───────────

    [Vb6Format]
    [AvaloniaFact]
    public void AnUneditedOpenDocumentIsACleanReloadRatherThanAConflict()
    {
        // THE reason 3.2a ships with 3.2 rather than after it. Once the buffer is the whole file it never
        // equals Code again, so a detector still comparing the raw buffer reports EVERY open document as
        // edited. And Conflict is not merely "skip the reload" -- it queues the ConflictGate and raises a
        // dialog, so every external change to any open file would prompt, and the silent CleanReload the
        // file-watcher capability requires would never be reached once.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);

        var detector = new DirtyDetector(new FileBaselineStore(), Substitute.For<IProjectService>());

        detector.Classify(new WatchedFileTarget("Module1.bas", null, module, vm, null))
            .Should().Be(ReloadDecision.CleanReload);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AnEditedOpenDocumentIsStillAConflict()
    {
        // The other side, and the one a careless split would break in the opposite direction: comparing
        // the wrong pair could just as easily make everything look clean, and a CleanReload over unsaved
        // work discards it silently.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);

        vm.Document.Text += "Dim x As Long\r\n";

        var detector = new DirtyDetector(new FileBaselineStore(), Substitute.For<IProjectService>());

        detector.Classify(new WatchedFileTarget("Module1.bas", null, module, vm, null))
            .Should().Be(ReloadDecision.Conflict);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void EditingTheBodyFlushesTheBodyAloneBackToTheModel()
    {
        // The composition has to be invertible or the header ends up in Code, where the interpreter
        // compiles it as VB -- and it would be written back into the file below its real header on the
        // next save, doubling it.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);

        vm.Document.Text += "Dim x As Long\r\n";
        vm.Dispose();

        module.Code.Should().Be("Option Explicit\r\nDim x As Long\r\n");
        module.Code.Should().NotContain("Attribute VB_Name");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void ReplacingTheBodyLeavesTheHeaderStanding()
    {
        // The write half of the same contract. Automation and the add-in surface both assign a bare body;
        // before ReplaceBody they assigned it straight over Document.Text, which since 3.2 would destroy
        // the header and leave the next flush splitting into the body.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);

        vm.ReplaceBody("Public Sub Main()\r\nEnd Sub\r\n");

        vm.Document.Text.Should().Be(
            "Attribute VB_Name = \"Module1\"\r\nPublic Sub Main()\r\nEnd Sub\r\n");
        vm.BufferBody.Should().Be("Public Sub Main()\r\nEnd Sub\r\n");
    }

    // -- The header is refreshed in place (#273 tasks 3.3/3.3a) -------

    [Vb6Format]
    [AvaloniaFact]
    public void ARefreshedHeaderReplacesTheHeaderAndLeavesTheBodyWhereItWas()
    {
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\nDim x As Long\r\n");
        var vm = CreateSut().Initialize(module);

        vm.RefreshPrefix("Attribute VB_Name = \"RenamedToSomethingMuchLonger\"\r\n");

        vm.Document.Text.Should().Be(
            "Attribute VB_Name = \"RenamedToSomethingMuchLonger\"\r\nOption Explicit\r\nDim x As Long\r\n");
        vm.BufferBody.Should().Be("Option Explicit\r\nDim x As Long\r\n");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void ARefreshedHeaderCarriesTheCaretWithTheLineItWasOn()
    {
        // The whole reason this replaces the header REGION rather than assigning Document.Text: a
        // whole-document assignment collapses every anchor AvaloniaEdit holds -- the caret, the selection,
        // the LSP marker segments, the folds -- and the developer's cursor jumps to the top of the file
        // every time they nudge a control in the designer.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\nDim x As Long\r\n");
        var vm = CreateSut().Initialize(module);

        var header = "Attribute VB_Name = \"Module1\"\r\n";
        vm.CaretOffset = header.Length + "Option Explicit\r\nDim x".Length;

        vm.RefreshPrefix("Attribute VB_Name = \"RenamedToSomethingMuchLonger\"\r\n");

        vm.Document.GetText(vm.CaretOffset - 5, 5).Should().Be("Dim x");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AnUnchangedHeaderIsNotWrittenAtAll()
    {
        // A committed designer change re-renders whether or not the render moved. Writing an identical
        // header anyway would put an undo entry and a didChange on the wire for every nudge.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);

        var changed = 0;
        vm.Document.TextChanged += (_, _) => changed++;

        vm.RefreshPrefix("Attribute VB_Name = \"Module1\"\r\n");

        changed.Should().Be(0);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AReloadReplacesBOTHHalvesSoTheNextFlushDoesNotCutIntoTheBody()
    {
        // The live defect 3.2 left on the reload path. FileReloader pushed the bare code section into a
        // buffer whose prefix was still the header read at open, so BufferBody split at the stale prefix's
        // length -- and when the code section is longer than the header, that silently truncates real
        // source on the next flush. It is data loss, not a display fault.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);

        module.UpdateCode("Public Sub Main()\r\n    Debug.Print 1\r\nEnd Sub\r\n");
        vm.ReloadFrom(FormCodeText.Prefix(module), module.Code);

        vm.Document.Text.Should().Be(
            "Attribute VB_Name = \"Module1\"\r\nPublic Sub Main()\r\n    Debug.Print 1\r\nEnd Sub\r\n");
        vm.BufferBody.Should().Be("Public Sub Main()\r\n    Debug.Print 1\r\nEnd Sub\r\n");

        vm.Dispose();
        module.Code.Should().Be("Public Sub Main()\r\n    Debug.Print 1\r\nEnd Sub\r\n");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AReloadThatChangesTheHeaderFollowsIt()
    {
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);

        // What a reload of a .cls looks like: the file on disk carries an attribute block the canonical
        // literal does not, and the buffer has to follow the file rather than the file it was opened from.
        module.RecordOriginalHeader(
            "Attribute VB_Name = \"Module1\"\r\nAttribute VB_Description = \"Rewritten elsewhere\"\r\n");
        vm.ReloadFrom(FormCodeText.Prefix(module), module.Code);

        vm.Document.Text.Should().StartWith(
            "Attribute VB_Name = \"Module1\"\r\nAttribute VB_Description = \"Rewritten elsewhere\"\r\n");
        vm.BufferBody.Should().Be("Option Explicit\r\n");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AReloadThatGrowsTheHeaderKeepsTheCaretInTheCode()
    {
        // Measured live before the fix: a form whose designer block gained a longer caption on disk was
        // reloaded with the caret at the start of its first line of code, and the caret came back two lines up,
        // inside the header. The marks are moved by the header's change in length; so is the caret.
        var module = TestHelpers.CreateModule(name: "Module1");
        module.UpdateCode("Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);
        vm.CaretOffset = vm.BufferPrefixLength + "Option".Length;

        module.RecordOriginalHeader(
            "Attribute VB_Name = \"Module1\"\r\nAttribute VB_Description = \"Rewritten elsewhere\"\r\n");
        vm.ReloadFrom(FormCodeText.Prefix(module), module.Code);

        vm.CaretOffset.Should().Be(vm.BufferPrefixLength + "Option".Length, "the caret is where it was in the code");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AReloadThatShrinksTheHeaderKeepsTheCaretInTheCode()
    {
        var module = TestHelpers.CreateModule(name: "Module1");
        module.RecordOriginalHeader(
            "Attribute VB_Name = \"Module1\"\r\nAttribute VB_Description = \"Long before\"\r\n");
        module.UpdateCode("Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);
        vm.CaretOffset = vm.BufferPrefixLength + "Option".Length;

        module.RecordOriginalHeader("Attribute VB_Name = \"Module1\"\r\n");
        vm.ReloadFrom(FormCodeText.Prefix(module), module.Code);

        vm.CaretOffset.Should().Be(vm.BufferPrefixLength + "Option".Length);
    }

    // ── LSP delegation ───────────────────────────────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public async Task RequestHoverAsync_DelegatesToLspClient()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        var pos = new Position(1, 5);
        var expected = new HoverResult(new MarkupContent("plaintext", "info"));
        _lspClient.RequestHoverAsync("untitled:TestProject/Form1.frm", pos, Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await vm.RequestHoverAsync(pos);

        result.Should().BeSameAs(expected);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task RequestFoldingRangesAsync_DelegatesToLspClient()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        var expected = new[] { new FoldingRange(0, 10) };
        _lspClient.RequestFoldingRangesAsync("untitled:TestProject/Form1.frm", Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await vm.RequestFoldingRangesAsync();

        result.Should().BeSameAs(expected);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task RequestCompletionAsync_DelegatesToLspClient()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        var pos = new Position(0, 0);
        var expected = new[] { new CompletionItem("Dim", CompletionItemKind.Keyword) };
        _lspClient.RequestCompletionAsync("untitled:TestProject/Form1.frm", pos, Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await vm.RequestCompletionAsync(pos);

        result.Should().BeSameAs(expected);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task RequestSignatureHelpAsync_DelegatesToLspClient()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        var pos = new Position(0, 3);
        var expected = new SignatureHelp(
            new[] { new SignatureInformation("MsgBox", "Shows a message", Array.Empty<ParameterInformation>()) }, 0, 0);
        _lspClient.RequestSignatureHelpAsync("untitled:TestProject/Form1.frm", pos, Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await vm.RequestSignatureHelpAsync(pos);

        result.Should().BeSameAs(expected);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task RequestDefinitionAsync_DelegatesToLspClient()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        var pos = new Position(2, 0);
        var expected = new[] { new Location("untitled:TestProject/Form1.frm", new Lsp.Messages.Range(new Position(0, 0), new Position(0, 5))) };
        _lspClient.RequestDefinitionAsync("untitled:TestProject/Form1.frm", pos, Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await vm.RequestDefinitionAsync(pos);

        result.Should().BeSameAs(expected);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task RequestDocumentHighlightAsync_DelegatesToLspClient()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        var pos = new Position(0, 0);
        var expected = new[]
        {
            new DocumentHighlight(new Lsp.Messages.Range(new Position(0, 0), new Position(0, 5)), 1)
        };
        _lspClient.RequestDocumentHighlightAsync("untitled:TestProject/Form1.frm", pos, Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await vm.RequestDocumentHighlightAsync(pos);

        result.Should().BeSameAs(expected);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task RequestRenameAsync_DelegatesToLspClient()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        var pos = new Position(0, 12);
        _lspClient.RequestRenameAsync("untitled:TestProject/Form1.frm", pos, "newName", Arg.Any<CancellationToken>())
            .Returns((RenameResult?)null);

        var result = await vm.RequestRenameAsync(pos, "newName");

        await _lspClient.Received(1).RequestRenameAsync(
            "untitled:TestProject/Form1.frm", pos, "newName", Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task RenameWithUnresolvedDocument_RefusesWholeAnswer(bool includesOwnDocument, bool loaded)
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateForm(name: "Form1"));
        var before = vm.Document.Text;
        var other = "file:///unloaded/Module1.bas";
        _editorService.DocumentNameForUri(other).Returns(loaded ? "Module1" : null);
        var changes = new Dictionary<string, TextEdit[]>
        {
            [other] = [new(new(new(0, 0), new(0, 0)), "NewName")],
        };
        if (includesOwnDocument)
            changes[vm.GetDocumentUriPublic()] = [new(new(new(0, 0), new(0, 0)), "NewName")];
        _localization.GetString("Str.CodeEditor.Msg.RenameDocumentRefused").Returns("Rename refused: {0}");
        _lspClient.RequestRenameAsync(vm.GetDocumentUriPublic(), Arg.Any<Position>(), "NewName", Arg.Any<CancellationToken>())
            .Returns(new RenameResult(new WorkspaceEdit(changes), null));

        var answer = await vm.RequestRenameAsync(new(0, 0), "NewName");
        var refusal = vm.ApplyRename(answer!.Edit!, "OldName");

        refusal.Should().Be("Rename refused: " + (loaded ? "Module1" : other));
        vm.Document.Text.Should().Be(before);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void RenameWithEmptyOtherEdits_AppliesOwnEditsAsOneUndoStep()
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateForm(name: "Form1"));
        var before = vm.Document.Text;
        var line = vm.Document.LineCount - 1;
        var edit = new WorkspaceEdit(new()
        {
            [vm.GetDocumentUriPublic()] = [new(new(new(line, 0), new(line, 0)), "Renamed")],
            ["file:///unloaded/Module1.bas"] = [],
        });

        vm.ApplyRename(edit, "OldName").Should().BeNull();
        vm.Document.Text.Should().Contain("Renamed");
        vm.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task RenameViewAppliesDocumentChangesWithoutChangesDictionary()
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateModule());
        var before = vm.Document.Text;
        _localization.GetString("Str.CodeEditor.Dialog.RenamePrompt").Returns("New name:");
        _localization.GetString("Str.CodeEditor.Dialog.RenameTitle").Returns("Rename");
        _windowManager.InputBox("New name:", "Rename", "Greet").Returns("Welcome");
        var line = vm.Document.LineCount - 1;
        _lspClient.RequestRenameAsync(Arg.Any<string>(), Arg.Any<Position>(), "Welcome", Arg.Any<CancellationToken>())
            .Returns(new RenameResult(new WorkspaceEdit(DocumentChanges:
                [new(new(vm.GetDocumentUriPublic(), 1), [new(new(new(line, 0), new(line, 0)), "Welcome")])]), null));

        await new HexIDE.Forms.Views.CodeEditorView().RenameSymbolAsync(vm, new(0, 0), "Greet");

        vm.Document.Text.Should().Contain("Welcome");
        vm.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("Server refuses")]
    public async Task PreparationRefusalNeverOpensThePrompt(string? reason)
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateForm(name: "Form1"));
        _lspClient.RequestPrepareRenameAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new PrepareRenameResult(false, Refusal: reason));
        await new HexIDE.Forms.Views.CodeEditorView().RenameSymbolAsync(vm, new(0, 0), "Old");
        await _windowManager.DidNotReceive().InputBox(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
        if (reason is not null) await _windowManager.Received(1).MessageBox(reason, icon: MessageBoxIcon.Information);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task PreparationRangeStartsThePrompt()
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateForm(name: "Form1"));
        vm.Document.Text = "prefix ServerName suffix";
        var expected = "ServerName";
        _localization.GetString("Str.CodeEditor.Dialog.RenamePrompt").Returns("New name:");
        _localization.GetString("Str.CodeEditor.Dialog.RenameTitle").Returns("Rename");
        _lspClient.RequestPrepareRenameAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new PrepareRenameResult(true, new(new(0, 7), new(0, 17))));
        await new HexIDE.Forms.Views.CodeEditorView().RenameSymbolAsync(vm, new(0, 0), "Old");
        await _windowManager.Received(1).InputBox("New name:", "Rename", expected);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task PreparationPlaceholderStartsThePrompt()
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateForm(name: "Form1"));
        _localization.GetString("Str.CodeEditor.Dialog.RenamePrompt").Returns("New name:");
        _localization.GetString("Str.CodeEditor.Dialog.RenameTitle").Returns("Rename");
        _lspClient.RequestPrepareRenameAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new PrepareRenameResult(true, new(new(0, 0), new(0, 4)), "From server"));
        await new HexIDE.Forms.Views.CodeEditorView().RenameSymbolAsync(vm, new(0, 0), "Old");
        await _windowManager.Received(1).InputBox("New name:", "Rename", "From server");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task RenameShowsTheServersRefusal()
    {
        var vm = CreateSut().Initialize(TestHelpers.CreateForm(name: "Form1"));
        _localization.GetString("Str.CodeEditor.Dialog.RenamePrompt").Returns("New name:");
        _localization.GetString("Str.CodeEditor.Dialog.RenameTitle").Returns("Rename");
        _windowManager.InputBox("New name:", "Rename", "Long").Returns("Foo");
        _lspClient.RequestRenameAsync(Arg.Any<string>(), Arg.Any<Position>(), "Foo", Arg.Any<CancellationToken>())
            .Returns(new RenameResult(null, "Long is a keyword"));
        var view = new HexIDE.Forms.Views.CodeEditorView();

        await view.RenameSymbolAsync(vm, new Position(0, 0), "Long");

        await _windowManager.Received(1).MessageBox("Long is a keyword", icon: MessageBoxIcon.Information);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(8)]
    public async Task RequestFormattingAsync_DelegatesToLspClient(int tabWidth)
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        _settingsService.TabWidth.Returns(tabWidth);
        var expected = Array.Empty<TextEdit>();
        _lspClient.RequestFormattingAsync("untitled:TestProject/Form1.frm", new FormattingOptions(tabWidth, true), Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await vm.RequestFormattingAsync();

        result.Should().BeSameAs(expected);
        await _lspClient.Received(1).RequestFormattingAsync("untitled:TestProject/Form1.frm",
            new FormattingOptions(tabWidth, true), Arg.Any<CancellationToken>());
    }

    // ── Dispose ──────────────────────────────────────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public void Dispose_CallsCloseDocumentAsync()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);

        vm.Dispose();
        _sut = null; // prevent double-dispose in teardown

        _lspClient.Received(1).CloseDocumentAsync("untitled:TestProject/Form1.frm", Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Dispose_UpdatesFormCodeFromDocument()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        vm.Document.Text = "Dim x As Integer";

        vm.Dispose();
        _sut = null;

        form.Code.Should().Be("Dim x As Integer");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Dispose_WritesTheBufferBackBeforeClosingTheDocument()
    {
        // Order, not just outcome. Both halves happen in one disposal block, and nothing pinned their
        // sequence until now — Dispose_CallsCloseDocumentAsync and Dispose_UpdatesFormCodeFromDocument each
        // assert only their own effect, so an inversion was invisible to the suite.
        //
        // It became inversion-prone when the language lifecycle moved into a collaborator: registering that
        // collaborator with AutoDispose from Initialize is the obvious thing to write, and it would put the
        // close FIRST, because disposables run in reverse registration order. The server would then be told
        // the document closed while the buffer it belongs to had not yet been written back.
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        vm.Document.Text = "Dim x As Integer";

        string? codeWhenClosed = null;
        _lspClient.When(c => c.CloseDocumentAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()))
            .Do(_ => codeWhenClosed = form.Code);

        vm.Dispose();
        _sut = null;

        codeWhenClosed.Should().Be(
            "Dim x As Integer",
            "the buffer must reach the definition before the language layer is told the document is gone");
    }

    // ── Announcing a save to the language layer ──────────────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public async Task ASavedModuleIsAnnouncedToItsServers()
    {
        Action<DocumentSavedEvent>? saved = null;
        _eventBus.Subscribe(Arg.Do<Action<DocumentSavedEvent>>(h => saved = h))
            .Returns(Substitute.For<IDisposable>());
        var module = TestHelpers.CreateModule(name: "Module1");
        var vm = CreateSut().Initialize(module);
        _lspClient.ClearReceivedCalls();

        saved!(new DocumentSavedEvent(null, module));

        await _lspClient.Received(1).SaveDocumentAsync("untitled:TestProject/Module1.bas", Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AModuleWhoseFileMovedIsRenamedOnTheWireWhetherItsWindowIsOpenOrClosedWithEdits(bool closed)
    {
        var moved = new List<Action<ModuleMovedEvent>>();
        _eventBus.Subscribe(Arg.Do<Action<ModuleMovedEvent>>(h => moved.Add(h))).Returns(Substitute.For<IDisposable>());
        var folder = Path.Join(Path.GetTempPath(), "hexide-moved-" + Guid.NewGuid().ToString("N"));
        var (from, to) = (Path.Join(folder, "Module1.bas"), Path.Join(folder, "src", "Module1.bas"));
        var module = TestHelpers.CreateModule(name: "Module1");
        module.AbsolutePath = from;
        var vm = CreateSut().Initialize(module);
        var before = vm.GetDocumentUriPublic();
        if (closed)
        {
            // Its project then holds the edits on the language layer, under the name the window had.
            _projectService.HasUnsavedChanges(module).Returns(true);
            vm.Document.Insert(vm.Document.TextLength, "' kept");
            vm.Dispose();
        }
        _lspClient.ClearReceivedCalls();

        module.AbsolutePath = to;
        foreach (var handler in moved.ToList()) handler(new ModuleMovedEvent(module));

        await _lspClient.Received(1).CloseDocumentForRenameAsync(before, Arg.Any<CancellationToken>());
        await _lspClient.Received(1).OpenDocumentAsync(LspDocumentUri.ForFile(to), Arg.Any<string>(), Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
        if (closed) ProjectLspDocument.Reopened(_lspClient, vm.Identity); // release the test's project holder
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task AFormWhoseFileMovedIsRenamedOnTheWire()
    {
        var moved = new List<Action<FormMovedEvent>>();
        _eventBus.Subscribe(Arg.Do<Action<FormMovedEvent>>(h => moved.Add(h))).Returns(Substitute.For<IDisposable>());
        var folder = Path.Join(Path.GetTempPath(), "hexide-moved-" + Guid.NewGuid().ToString("N"));
        var (from, to) = (Path.Join(folder, "Form1.frm"), Path.Join(folder, "src", "Form1.frm"));
        var form = TestHelpers.CreateForm(name: "Form1");
        form.AbsolutePath = from;
        var vm = CreateSut().Initialize(form);
        var before = vm.GetDocumentUriPublic();
        _lspClient.ClearReceivedCalls();

        form.AbsolutePath = to;
        foreach (var handler in moved.ToList()) handler(new FormMovedEvent(form));

        await _lspClient.Received(1).CloseDocumentForRenameAsync(before, Arg.Any<CancellationToken>());
        await _lspClient.Received(1).OpenDocumentAsync(LspDocumentUri.ForFile(to), Arg.Any<string>(), Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AFormMadeReadOnlyOutsideAReloadTellsItsCodeWindow()
    {
        var changed = new List<Action<FormReadOnlyChangedEvent>>();
        _eventBus.Subscribe(Arg.Do<Action<FormReadOnlyChangedEvent>>(h => changed.Add(h))).Returns(Substitute.For<IDisposable>());
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        form.MarkUnfaithfulToSave(UnfaithfulSaveCause.ReadByAddin, "it has gone");
        foreach (var handler in changed.ToList()) handler(new FormReadOnlyChangedEvent(form));

        vm.IsReadOnly.Should().BeTrue();
        raised.Should().Contain(nameof(vm.IsReadOnly));
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ASaveOfSomeOtherDocumentIsIgnored()
    {
        // Every editor hears every save. Without the match, saving one module would announce a save of
        // every open document to every server holding one.
        Action<DocumentSavedEvent>? saved = null;
        _eventBus.Subscribe(Arg.Do<Action<DocumentSavedEvent>>(h => saved = h))
            .Returns(Substitute.For<IDisposable>());
        var vm = CreateSut().Initialize(TestHelpers.CreateModule(name: "Module1"));
        _lspClient.ClearReceivedCalls();

        saved!(new DocumentSavedEvent(null, TestHelpers.CreateModule(name: "SomethingElse")));

        await _lspClient.DidNotReceive().SaveDocumentAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(ModuleKind.StandardModule, false)]
    [InlineData(ModuleKind.StandardModule, true)]
    [InlineData(ModuleKind.ClassModule, false)]
    [InlineData(ModuleKind.ClassModule, true)]
    [InlineData(ModuleKind.UserControl, false)]
    [InlineData(ModuleKind.UserControl, true)]
    public async Task EditorSaveUsesTheModulePath(ModuleKind kind, bool saveAs)
    {
        var module = TestHelpers.CreateModule(kind: kind);
        if (kind == ModuleKind.UserControl)
            module.UpdateFormPart(TestHelpers.CreateForm(owner: module.Owner));
        var vm = CreateSut().Initialize(module);

        if (saveAs) vm.SaveFormAs();
        else vm.SaveForm();

        await _projectService.Received(1).SaveModule(module, saveAs);
        await _projectService.DidNotReceiveWithAnyArgs().SaveForm(default!, default);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditorSaveUsesTheFormPath(bool saveAs)
    {
        var form = TestHelpers.CreateForm();
        var vm = CreateSut().Initialize(form);

        if (saveAs) vm.SaveFormAs();
        else vm.SaveForm();

        await _projectService.Received(1).SaveForm(form, saveAs);
        await _projectService.DidNotReceiveWithAnyArgs().SaveModule(default!, default);
    }

    // A save changes the lines that were edited and no others, unless Format on Save has been turned on (#8260).
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(null, 0)]
    [InlineData("""{"formatOnSave":true}""", 1)]
    public async Task ASaveAsksForFormattingOnlyWhenTheSettingsSaySo(string? settingsFile, int requests)
    {
        var folder = Directory.CreateTempSubdirectory("hexide-format-");
        try
        {
            var path = Path.Join(folder.FullName, "settings.json");
            if (settingsFile is not null)
                await File.WriteAllTextAsync(path, settingsFile, TestContext.Current.CancellationToken);
            _settingsService.FormatOnSave.Returns(new SettingsService(path).FormatOnSave);
            _settingsService.TabWidth.Returns(4);
            _lspClient.IsRunning.Returns(true);
            _lspClient.RequestFormattingAsync(Arg.Any<string>(), Arg.Any<FormattingOptions>(), Arg.Any<CancellationToken>())
                .Returns(Array.Empty<TextEdit>());
            var form = TestHelpers.CreateForm();
            var vm = CreateSut().Initialize(form);

            vm.SaveForm();
            await vm.LatestSave!;

            await _lspClient.Received(requests).RequestFormattingAsync(Arg.Any<string>(), Arg.Any<FormattingOptions>(),
                Arg.Any<CancellationToken>());
            await _projectService.Received(1).SaveForm(form, false);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task AUserControlIsAnnouncedOnceUnderItsModuleUri()
    {
        // A UserControl or PropertyPage is ONE file with two halves, and Initialize(ModuleDefinition) sets
        // both definition fields for that reason (#152), so the event names both. It is announced once,
        // under the module's URI — the same precedence GetDocumentUri applies.
        //
        // Worth saying what this does NOT prove, since an earlier version of this test claimed it did: it
        // is not a de-duplication test. One save publishes one event and this handler runs once, so
        // matching either half or preferring the module give the same answer. Mutation testing found the
        // difference unobservable, which is why the handler no longer pretends to guard against it.
        Action<DocumentSavedEvent>? saved = null;
        _eventBus.Subscribe(Arg.Do<Action<DocumentSavedEvent>>(h => saved = h))
            .Returns(Substitute.For<IDisposable>());

        var project = TestHelpers.CreateProject("P");
        var control = new ModuleDefinition(project, "UserControl1", ModuleKind.UserControl);
        var designerHalf = new HexIDE.Runtime.ProjectElements.FormDefinition(
            project,
            [new HexIDE.Runtime.Components.ComponentInstance(
                HexIDE.Runtime.Components.FormComponentClass.Instance, "UserControl1")],
            "");
        control.UpdateFormPart(designerHalf);
        CreateSut().Initialize(control);
        _lspClient.ClearReceivedCalls();

        saved!(new DocumentSavedEvent(designerHalf, control));

        await _lspClient.Received(1).SaveDocumentAsync(
            "untitled:P/UserControl1.ctl", Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Dispose_UpdatesModuleCodeFromDocument()
    {
        var module = TestHelpers.CreateModule(name: "Module1");
        var vm = CreateSut().Initialize(module);
        vm.Document.Text = "Public Sub Hello()\nEnd Sub";

        vm.Dispose();
        _sut = null;

        module.Code.Should().Be("Public Sub Hello()\nEnd Sub");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Dispose_UnsubscribesFromDiagnosticsPublished()
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        var vm = CreateSut().Initialize(form);

        vm.Dispose();
        _sut = null;

        // `Received()` before the `-=`, not a bare `-=`. Without it this line merely unsubscribes on the
        // substitute and asserts nothing, so the test could not fail — which it could not, until now.
        _lspClient.Received().DiagnosticsPublished -= Arg.Any<EventHandler<PublishDiagnosticsParams>>();
    }

    // ── A name change is announced, not assumed ──────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public async Task AFirstSaveReopensTheDocumentUnderItsFileName()
    {
        // The trigger #489 made ordinary: a document has no file until the project is saved, so a first
        // save is how nearly every document acquires one -- and a document is named by its file.
        //
        // Close THEN open, both under the right names. The protocol's guidance for a rename, and for its
        // reason: more than the name can change, so the server is told to forget and told afresh.
        Action<DocumentSavedEvent>? saved = null;
        _eventBus.Subscribe(Arg.Do<Action<DocumentSavedEvent>>(h => saved = h))
            .Returns(Substitute.For<IDisposable>());
        var module = TestHelpers.CreateModule(name: "Module1");
        CreateSut().Initialize(module);
        _lspClient.ClearReceivedCalls();

        var path = OperatingSystem.IsWindows() ? @"C:\proj\Module1.bas" : "/proj/Module1.bas";
        module.AbsolutePath = path;
        saved!(new DocumentSavedEvent(null, module));

        Received.InOrder(() =>
        {
            _lspClient.CloseDocumentForRenameAsync(
                "untitled:TestProject/Module1.bas", Arg.Any<CancellationToken>());
            _lspClient.OpenDocumentAsync(
                LspDocumentUri.ForFile(path), Arg.Any<string>(), true, Arg.Any<CancellationToken>());
        });
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task AFirstSaveOfAPathlessFormReopensItUnderItsFrmFile()
    {
        // The form half of the same rule, and it is the half that had no event to act on until #273 task
        // 2.4a: SaveProjectToDirectory's module loop announced through SaveModuleCore while its form loop
        // wrote through SerializeFormToFile and announced nothing, so a form whose path that method had
        // just repointed went on being named untitled: forever. A server then held it under a name the
        // editor no longer used, and every later change reached it under a name it had never been told
        // about -- silently, because an unknown URI is answered with an empty result rather than an error.
        //
        // Written against a form rather than a module deliberately. The two are separate Initialize
        // overloads with separate subscriptions, and this suite's module tests passed throughout the
        // period the form path was broken.
        Action<DocumentSavedEvent>? saved = null;
        _eventBus.Subscribe(Arg.Do<Action<DocumentSavedEvent>>(h => saved = h))
            .Returns(Substitute.For<IDisposable>());
        var form = TestHelpers.CreateForm(name: "Form1");
        CreateSut().Initialize(form);
        _lspClient.ClearReceivedCalls();

        var path = OperatingSystem.IsWindows() ? @"C:\proj\Form1.frm" : "/proj/Form1.frm";
        form.AbsolutePath = path;
        saved!(new DocumentSavedEvent(form, null));

        Received.InOrder(() =>
        {
            _lspClient.CloseDocumentForRenameAsync(
                "untitled:TestProject/Form1.frm", Arg.Any<CancellationToken>());
            _lspClient.OpenDocumentAsync(
                LspDocumentUri.ForFile(path), Arg.Any<string>(), true, Arg.Any<CancellationToken>());
        });
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task TheSaveIsAnnouncedUnderTheNewNameNotTheOld()
    {
        // Ordering, and it is not cosmetic: announcing the save first tells a server about a write to a
        // document it is then immediately told to forget, and the server that matters never hears that the
        // document it now holds was saved at all.
        Action<DocumentSavedEvent>? saved = null;
        _eventBus.Subscribe(Arg.Do<Action<DocumentSavedEvent>>(h => saved = h))
            .Returns(Substitute.For<IDisposable>());
        var module = TestHelpers.CreateModule(name: "Module1");
        CreateSut().Initialize(module);
        _lspClient.ClearReceivedCalls();

        var path = OperatingSystem.IsWindows() ? @"C:\proj\Module1.bas" : "/proj/Module1.bas";
        module.AbsolutePath = path;
        saved!(new DocumentSavedEvent(null, module));

        await _lspClient.Received(1).SaveDocumentAsync(
            LspDocumentUri.ForFile(path), Arg.Any<CancellationToken>());
        await _lspClient.DidNotReceive().SaveDocumentAsync(
            "untitled:TestProject/Module1.bas", Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task AnOrdinarySaveThatChangesNoNameDoesNotReopenAnything()
    {
        // Most saves change nothing about the name, and a close-and-reopen on each would throw away the
        // server's state on the file the developer is actually working in.
        Action<DocumentSavedEvent>? saved = null;
        _eventBus.Subscribe(Arg.Do<Action<DocumentSavedEvent>>(h => saved = h))
            .Returns(Substitute.For<IDisposable>());
        var module = TestHelpers.CreateModule(name: "Module1");
        module.AbsolutePath = OperatingSystem.IsWindows() ? @"C:\proj\Module1.bas" : "/proj/Module1.bas";
        CreateSut().Initialize(module);
        _lspClient.ClearReceivedCalls();

        saved!(new DocumentSavedEvent(null, module));

        await _lspClient.DidNotReceive().CloseDocumentForRenameAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _lspClient.Received(1).SaveDocumentAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void RenamingAPathlessDocumentReopensItWithNoSaveInvolved()
    {
        // A document with no file is named untitled:<Project>/<Name>, so its own rename changes what
        // servers should call it with nothing written to disk at all. After #489 that is the ordinary
        // state of a new document, not a corner case -- and no save event will ever fire to catch it.
        var module = TestHelpers.CreateModule(name: "Module1");
        CreateSut().Initialize(module);
        _lspClient.ClearReceivedCalls();

        module.Name = "Utilities";

        _lspClient.Received(1).CloseDocumentForRenameAsync(
            "untitled:TestProject/Module1.bas", Arg.Any<CancellationToken>());
        _lspClient.Received(1).OpenDocumentAsync(
            "untitled:TestProject/Utilities.bas", Arg.Any<string>(), true, Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void RenamingTheProjectReopensItsPathlessDocuments()
    {
        // The project name is half the untitled: spelling, so renaming the project renames every document
        // in it that has no file -- again with no save, and again invisibly without this.
        var project = TestHelpers.CreateProject("TestProject");
        var module = TestHelpers.CreateModule(owner: project, name: "Module1");
        project.AddModule(module);
        CreateSut().Initialize(module);
        _lspClient.ClearReceivedCalls();

        project.Name = "Renamed";

        _lspClient.Received(1).CloseDocumentForRenameAsync(
            "untitled:TestProject/Module1.bas", Arg.Any<CancellationToken>());
        _lspClient.Received(1).OpenDocumentAsync(
            "untitled:Renamed/Module1.bas", Arg.Any<string>(), true, Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public void ABuildSaysNothingAtAllAlthoughItRepointsEveryPath()
    {
        // Make EXE writes every form and module into a temporary directory, repointing each AbsolutePath
        // on the way in and restoring it in a finally -- so for the length of one build, the path a
        // document would be NAMED from is a file in TEMP that is about to be deleted.
        //
        // The wire name has to sit that out, and it does so structurally rather than by recognising a
        // temporary path: it is fixed when the document is opened and moves only when a rename or an
        // announced save says so. Nothing polls AbsolutePath, and this test is what stops one starting to
        // -- a reconcile driven off the path would rename the document into TEMP and back on every build,
        // twice, handing servers two names that never existed and discarding whatever state they held.
        //
        // The build's own silence is the other half, pinned separately: Make EXE passes announceSave:
        // false for its modules and writes its forms through SerializeFormToFile, which announces nothing
        // at all (DocumentSavedAnnouncementTests).
        var module = TestHelpers.CreateModule(name: "Module1");
        var real = OperatingSystem.IsWindows() ? @"C:\proj\Module1.bas" : "/proj/Module1.bas";
        module.AbsolutePath = real;
        CreateSut().Initialize(module);
        _lspClient.ClearReceivedCalls();

        // Composed rather than written out: this is a real filesystem path, so Path is the right tool
        // (the rule against it governs paths going into a VB6 file), and a literal one under a user
        // profile is indistinguishable to a scanner from somebody's actual machine.
        var staged = Path.Combine(Path.GetTempPath(), "hexide-make-1234", "Module1.bas");

        module.AbsolutePath = staged;   // into the build's temp directory
        module.AbsolutePath = real;     // and back, in Make EXE's finally

        _lspClient.DidNotReceive().CloseDocumentForRenameAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());
        _lspClient.DidNotReceive().OpenDocumentAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    // ── The name a request goes out under ────────────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public async Task ARequestAfterAFirstSaveStillNamesTheDocumentTheSessionOpened()
    {
        // The defect 2.5 closes, and it was silent. The session's name is fixed when it opens, but every
        // request used to be minted fresh from the identity -- which reads the path live. So from the
        // moment a document was first saved, the lifecycle notifications still said `untitled:` while
        // every request said `file:`. The bundled server answers an unknown URI with an empty array and no
        // error, so hover, completion, folding, Go To Definition, rename and formatting simply went quiet.
        //
        // Since #489 established that a document normally HAS no file until the project is saved, a first
        // save is the ordinary path into this, not a corner of it.
        var module = TestHelpers.CreateModule(name: "Module1");
        var vm = CreateSut().Initialize(module);
        _lspClient.ClearReceivedCalls();

        module.AbsolutePath = OperatingSystem.IsWindows() ? @"C:\proj\Module1.bas" : "/proj/Module1.bas";

        await vm.RequestHoverAsync(new Position(0, 0));

        await _lspClient.Received(1).RequestHoverAsync(
            "untitled:TestProject/Module1.bas", Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await _lspClient.DidNotReceive().RequestHoverAsync(
            Arg.Is<string>(u => u.StartsWith("file:")), Arg.Any<Position>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task NoRequestIsSentOnceTheSessionHasClosed()
    {
        // A request naming a document no server was told about is not a question with a wrong answer; it
        // is one nobody can be expected to answer, and asking invites exactly the silence above. Disposal
        // is the reachable way to observe it -- the editor is gone, but a pending completion task or a
        // queued symbol refresh can still arrive.
        var module = TestHelpers.CreateModule(name: "Module1");
        var vm = CreateSut().Initialize(module);
        vm.Dispose();
        _sut = null;
        _lspClient.ClearReceivedCalls();

        var hover = await vm.RequestHoverAsync(new Position(0, 0));
        var folds = await vm.RequestFoldingRangesAsync();

        hover.Should().BeNull();
        folds.Should().BeEmpty();
        await _lspClient.DidNotReceive().RequestHoverAsync(
            Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await _lspClient.DidNotReceive().RequestFoldingRangesAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ── LSP delegation with Module URI ───────────────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public async Task RequestHoverAsync_Module_UsesModuleUri()
    {
        var module = TestHelpers.CreateModule(name: "Utils");
        var vm = CreateSut().Initialize(module);
        var pos = new Position(0, 0);

        await vm.RequestHoverAsync(pos);

        await _lspClient.Received(1).RequestHoverAsync(
            "untitled:TestProject/Utils.bas", pos, Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task RequestCompletionAsync_Module_UsesModuleUri()
    {
        var module = TestHelpers.CreateModule(name: "Utils");
        var vm = CreateSut().Initialize(module);
        var pos = new Position(0, 0);

        await vm.RequestCompletionAsync(pos);

        await _lspClient.Received(1).RequestCompletionAsync(
            "untitled:TestProject/Utils.bas", pos, Arg.Any<CancellationToken>());
    }

    // ── Constructor subscribes to events ─────────────────────────────

    [AvaloniaFact]
    public void Constructor_SubscribesToCreateOrNavigateToSubEvent()
    {
        CreateSut();

        _eventBus.Received(1).Subscribe<CreateOrNavigateToSubEvent>(
            Arg.Any<Action<CreateOrNavigateToSubEvent>>());
    }

    // ── The flush must survive being published off the UI thread (#334) ──────────────

    [Vb6Format]
    [AvaloniaFact]
    public async Task ApplyAllUnsavedChanges_PublishedOffTheUiThread_StillFlushesTheEditorIntoTheModel()
    {
        // The regression this exists for is SILENT. Document.Text throws "Call from invalid thread" off
        // the UI thread; EventBus logs that and moves on; the save that published the event then writes
        // the model's PREVIOUS code with a fresh timestamp and reports success. An MCP write tool awaited
        // its save on a pool thread and did exactly that, and nothing in the result said so.
        Action<ApplyAllUnsavedChangesEvent>? flush = null;
        _eventBus.Subscribe(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>())
            .Returns(ci =>
            {
                flush = ci.Arg<Action<ApplyAllUnsavedChangesEvent>>();
                return Substitute.For<IDisposable>();
            });

        var module = TestHelpers.CreateModule(name: "Module1");
        var vm = CreateSut().Initialize(module);
        vm.Document.Text = "Sub Edited()";

        flush.Should().NotBeNull("the view model subscribes in its constructor");

        // Awaited rather than waited on: the handler marshals with Dispatcher.UIThread.Invoke, so the UI
        // thread has to keep pumping while the pool thread blocks on it. Blocking the test thread here
        // would deadlock the very mechanism under test.
        var threw = await Task.Run(() =>
        {
            try { flush!(new ApplyAllUnsavedChangesEvent()); return (Exception?)null; }
            catch (Exception ex) { return ex; }
        });

        threw.Should().BeNull("a flush from a pool thread must marshal, not throw");
        module.Code.Should().Contain("Sub Edited()",
            "an unflushed editor means the next save serializes the previous code");
    }

    [AvaloniaFact]
    public void Constructor_SubscribesToApplyAllUnsavedChangesEvent()
    {
        CreateSut();

        _eventBus.Received(1).Subscribe<ApplyAllUnsavedChangesEvent>(
            Arg.Any<Action<ApplyAllUnsavedChangesEvent>>());
    }

    [AvaloniaFact]
    public void Constructor_SubscribesToFormUnloadedEvent()
    {
        CreateSut();

        _eventBus.Received(1).Subscribe<FormUnloadedEvent>(
            Arg.Any<Action<FormUnloadedEvent>>());
    }

    // ── Initialize returns self (fluent) ─────────────────────────────

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Form_ReturnsSelf()
    {
        var form = TestHelpers.CreateForm();
        var vm = CreateSut();

        var result = vm.Initialize(form);

        result.Should().BeSameAs(vm);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_ReturnsSelf()
    {
        var module = TestHelpers.CreateModule();
        var vm = CreateSut();

        var result = vm.Initialize(module);

        result.Should().BeSameAs(vm);
    }

    // ── Read-only gate (issues #21/#22) ─────────────────────────────────────────────────────────
    // A form's code lives inside the .frm, so a form HexIDE refuses to save discards code edits too.
    // Gating only the designer would leave the more likely loss — someone typing a procedure — unprotected.

    private static FormDefinition MakeForm(bool faithful)
    {
        var form = TestHelpers.CreateForm(name: "Form1");
        // The binary cause, because that is what actually holds the six remaining corpus forms read-only now
        // that containers round-trip. The fixture used to inject the container sentence, which the loader no
        // longer produces — a synthetic string the product had stopped saying.
        if (!faithful)
            form.MarkUnfaithfulToSave(UnfaithfulSaveCause.UnreproducibleBinaryContent,
                "it references companion binary content HexIDE cannot re-emit (0 of 1 blob(s) reached the model)");
        return form;
    }

    [Vb6Format]
    [AvaloniaFact]
    public void IsReadOnly_IsTrue_ForAFormThatCannotBeSavedFaithfully()
    {
        var vm = CreateSut();
        vm.Initialize(MakeForm(faithful: false));

        vm.IsReadOnly.Should().BeTrue();
        vm.ReadOnlyReason.Should().Contain("companion binary content");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void IsReadOnly_IsFalse_ForAnOrdinaryForm()
    {
        var vm = CreateSut();
        vm.Initialize(MakeForm(faithful: true));

        vm.IsReadOnly.Should().BeFalse("the gate must be narrow — an ordinary form stays editable");
        vm.ReadOnlyReason.Should().BeNull();
    }

    [Vb6Format]
    [AvaloniaFact]
    public void IsReadOnly_IsFalse_ForAStandaloneModule()
    {
        // .bas/.cls round-trip byte-identically since #18, so they are never gated.
        var vm = CreateSut();
        vm.Initialize(new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"),
                                           "Module1", ModuleKind.StandardModule));

        vm.IsReadOnly.Should().BeFalse();
    }

    // ── #152: a UserControl is ONE file, so its editor holds BOTH halves ──────────────

    /// <summary>A UserControl module with a designer half, as ProjectService builds one on load.</summary>
    private static ModuleDefinition CreateUserControl(string code = "Option Explicit\r\n", bool faithful = true)
    {
        var project = TestHelpers.CreateProject("UCProject");
        var module = new ModuleDefinition(project, "UserControl1", ModuleKind.UserControl);
        var rootClass = UserControlRootClass.Instance;
        var formPart = FormDefinition.NewDesignerHalf(project, rootClass, module.Name, rootClass.VBTypeName);
        formPart.UpdateCode(code);
        if (!faithful)
            formPart.MarkUnfaithfulToSave(UnfaithfulSaveCause.UnreproducibleBinaryContent, "test");
        module.UpdateFormPart(formPart);
        module.UpdateCode(code);
        return module;
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_WithADesignerHalf_AdoptsIt()
    {
        // The whole of #152 in one assertion. This used to be null, so the module door and the designer
        // door built different editors over one .ctl, each flushing to its own buffer — and the two save
        // paths read different ones, so whichever the developer had NOT typed into reached disk.
        var module = CreateUserControl();
        var vm = CreateSut().Initialize(module);

        vm.ModuleDefinition.Should().BeSameAs(module);
        vm.FormDefinition.Should().BeSameAs(module.FormPart, "a UserControl's editor holds both halves");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_WithADesignerHalf_ListsItsControls()
    {
        // Not cosmetic: FindComponent returns null without a form definition, so the event dropdown stays
        // empty and double-clicking a control in the designer cannot navigate to its handler.
        var module = CreateUserControl();
        var vm = CreateSut().Initialize(module);

        vm.ObjectNames.Should().Contain("(General)");
        vm.SelectedObject.Should().Be("(General)");
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_WithoutADesignerHalf_LeavesTheFormNull()
    {
        // A .bas or .cls has no designer half, and everything downstream keys off that rather than off a
        // kind check — so this is what keeps IsReadOnly, the object combo and the save path correct for them.
        var module = TestHelpers.CreateModule(name: "Module1", kind: ModuleKind.StandardModule);
        var vm = CreateSut().Initialize(module);

        vm.FormDefinition.Should().BeNull();
        vm.ObjectNames.Should().ContainSingle().Which.Should().Be("(General)");
        vm.SelectedObject.Should().Be("(General)");
        vm.IsReadOnly.Should().BeFalse();
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Initialize_Module_WithAnUnfaithfulDesignerHalf_IsReadOnly()
    {
        // #147's other half, which falls out of #152 rather than needing its own wiring: an unfaithful
        // UserControl is refused on save, and the editor must say so rather than accept typing that will
        // never reach disk.
        var module = CreateUserControl(faithful: false);
        var vm = CreateSut().Initialize(module);

        vm.IsReadOnly.Should().BeTrue("its designer half cannot be reproduced, so the save will refuse it");
        vm.ReadOnlyReason.Should().NotBeNullOrEmpty();
    }

    [Vb6Format]
    [AvaloniaFact]
    public void FlushingAUserControlsEditor_UpdatesBothHalves()
    {
        // The divergence itself. SaveModule serializes module.Code; SerializeFormToFile serializes
        // formPart.Code. If a flush reaches only one of them the other goes to disk stale, and IsDirty —
        // which reads module.Code — does not even report the file as changed.
        Action<ApplyAllUnsavedChangesEvent>? flush = null;
        _eventBus.Subscribe(Arg.Do<Action<ApplyAllUnsavedChangesEvent>>(a => flush = a))
                 .Returns(Substitute.For<IDisposable>());

        var module = CreateUserControl(code: "Option Explicit\r\n");
        var vm = CreateSut().Initialize(module);
        vm.Document.Text = "Private Sub UserControl_Initialize()\r\nEnd Sub\r\n";

        flush.Should().NotBeNull("the editor subscribes to the flush event");
        flush!(new ApplyAllUnsavedChangesEvent());

        module.Code.Should().Contain("UserControl_Initialize", "the module half is what SaveModule writes");
        module.FormPart!.Code.Should().Contain("UserControl_Initialize",
            "the designer half is what SerializeFormToFile writes — both must carry the edit");
    }
}
