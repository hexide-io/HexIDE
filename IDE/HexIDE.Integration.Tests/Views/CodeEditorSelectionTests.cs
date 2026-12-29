using HexIDE.Runtime.Serialization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using HexIDE.Addins;
using HexIDE.Bookmarks;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

public class CodeEditorSelectionTests : IDisposable
{
    private readonly ILspClient _lspClient = Substitute.For<ILspClient>();
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        GC.SuppressFinalize(this);
    }

    private CodeEditorViewModel MakeViewModel()
    {
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe<CreateOrNavigateToSubEvent>(
            Arg.Any<Action<CreateOrNavigateToSubEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(
            Arg.Any<Action<ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<FormUnloadedEvent>(
            Arg.Any<Action<FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<DocumentSavedEvent>(
            Arg.Any<Action<DocumentSavedEvent>>()).Returns(Substitute.For<IDisposable>());

        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.Document.CodeSuffix").Returns("Code");

        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);

        _lspClient.IsRunning.Returns(true);
        _lspClient.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<DocumentSymbol>());

        return new CodeEditorViewModel(
            Substitute.For<IWindowManager>(),
            Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(),
            eventBus,
            _lspClient,
            settings,
            Substitute.For<IStatusBarService>(),
            Substitute.For<IBookmarkService>(),
            Substitute.For<HexIDE.Debugging.IBreakpointService>(),
            Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<HexIDE.Debugging.IRunScope>(),
            localization);
    }

    private static ModuleDefinition AModule(string code = "Sub Main()\r\nEnd Sub\r\n", ProjectDefinition? project = null, string name = "Module1",
        ModuleKind kind = ModuleKind.StandardModule)
    {
        project ??= new ProjectDefinition(VBProjectType.EXE, "P");
        var module = new ModuleDefinition(project, name, kind);
        module.UpdateCode(code);
        project.AddModule(module);
        return module;
    }

    /// <summary>Puts the view in a real visual tree — which is what raises the attach the wiring hangs off.</summary>
    private CodeEditorView Show(CodeEditorViewModel vm)
    {
        var window = new Window { Width = 1200, Height = 800 };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var view = new CodeEditorView { DataContext = vm };
        window.Content = view;
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    [AvaloniaFact]
    public void BreakpointContextItemUsesTheSharedCommandAndGesture()
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        using var vm = MakeViewModel().Initialize(AModule());
        var view = Show(vm);
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        var flyout = (MenuFlyout)editor.ContextFlyout!;
        try
        {
            editor.TextArea.Focus();
            flyout.ShowAt(editor);
            Dispatcher.UIThread.RunJobs();
            var item = flyout.Items.OfType<MenuItem>()
                .Single(i => Equals(i.Header, localization.GetString("Str.CodeEditor.Context.ToggleBreakpoint")));

            item.Command.Should().BeSameAs(ApplicationCommands.ToggleBreakpointCommand);
            item.InputGesture.Should().Be(ApplicationCommands.ToggleBreakpointCommand.Gestures.FirstOrDefault());
        }
        finally { flyout.Hide(); }
    }

    [AvaloniaFact]
    public void FormatSelectionHasACapabilityGatedCommandBesideFormatDocument()
    {
        using var vm = MakeViewModel().Initialize(AModule());
        var view = Show(vm);
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        var items = ((MenuFlyout)editor.ContextFlyout!).Items.OfType<MenuItem>().ToList();
        var document = items.FindIndex(i => ReferenceEquals(i.Command, ApplicationCommands.FormatDocumentCommand));
        document.Should().BeGreaterThanOrEqualTo(0);
        items[document + 1].Command.Should().NotBeNull();
        ((Avalonia.Labs.Input.RoutedCommand)items[document + 1].Command!).Name.Should().Be("FormatSelectionCommand");
        items[document + 1].Command!.CanExecute(null).Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(8)]
    public async System.Threading.Tasks.Task FormatSelectionSendsRangeAndAppliesGuardedEditsAsOneUndoStep(int tabWidth)
    {
        using var vm = MakeViewModel().Initialize(AModule());
        var view = Show(vm);
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        vm.Settings.TabWidth.Returns(tabWidth);
        var declaration = vm.Document.GetLineByOffset(vm.Document.Text.IndexOf("Sub Main", StringComparison.Ordinal));
        vm.Document.Insert(declaration.EndOffset, "\r\nAttribute Main.VB_Description = \"keep\"");
        var before = vm.Document.Text;
        var offset = before.IndexOf("Sub Main", StringComparison.Ordinal);
        editor.Select(offset, "Sub Main()".Length);
        var start = vm.Document.GetLocation(offset);
        var endLine = vm.Document.GetLocation(before.IndexOf("End Sub", StringComparison.Ordinal)).Line - 1;
        var range = new HexIDE.Lsp.Messages.Range(new Position(start.Line - 1, 0),
            new Position(start.Line - 1, 10));
        _lspClient.SupportsRangeFormatting(Arg.Any<string>()).Returns(true);
        _lspClient.RequestRangeFormattingAsync(Arg.Any<string>(), range, new FormattingOptions(tabWidth, true), Arg.Any<CancellationToken>())
            .Returns([new TextEdit(new HexIDE.Lsp.Messages.Range(new Position(start.Line - 1, 0),
                new Position(start.Line - 1, 10)), "Sub MAIN()"),
                new TextEdit(new HexIDE.Lsp.Messages.Range(new Position(endLine, 0),
                    new Position(endLine, 7)), "End SUB"),
                new TextEdit(new HexIDE.Lsp.Messages.Range(new Position(start.Line, 0),
                    new Position(start.Line, 9)), "FORBIDDEN"),
                new TextEdit(new HexIDE.Lsp.Messages.Range(new Position(0, 0), new Position(0, 0)), "' forbidden\r\n")]);
        vm.Document.UndoStack.ClearAll();

        var format = typeof(CodeEditorView).GetMethod("FormatSelectionAsync",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        format.Should().NotBeNull();
        await (System.Threading.Tasks.Task)format!.Invoke(view, null)!;

        await _lspClient.Received(1).RequestRangeFormattingAsync(vm.GetDocumentUriPublic(), range,
            new FormattingOptions(tabWidth, true), Arg.Any<CancellationToken>());
        vm.Document.Text.Should().Be(before.Replace("Sub Main()", "Sub MAIN()").Replace("End Sub", "End SUB"));
        vm.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before);
        vm.Document.UndoStack.CanUndo.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(false, 0, false)]
    [InlineData(true, 0, false)]
    [InlineData(false, 3, false)]
    [InlineData(true, 3, true)]
    public void FormatSelectionCommandRequiresSelectionAndRangeProvider(bool provider, int length, bool expected)
    {
        using var vm = MakeViewModel().Initialize(AModule());
        var view = Show(vm);
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        _lspClient.SupportsRangeFormatting(Arg.Any<string>()).Returns(provider);
        editor.Select(vm.Document.Text.IndexOf("Sub Main", StringComparison.Ordinal), length);
        var field = typeof(ApplicationCommands).GetField("FormatSelectionCommand");
        field.Should().NotBeNull();
        var command = (Avalonia.Labs.Input.RoutedCommand)field!.GetValue(null)!;
        command.CanExecute(null, editor).Should().Be(expected);
    }

    [AvaloniaFact]
    public async System.Threading.Tasks.Task FormatSelectionRequeriesWhenServerCapabilitiesChange()
    {
        using var vm = MakeViewModel().Initialize(AModule());
        var view = Show(vm);
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.Focus();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.SystemIdle);
        var field = typeof(ApplicationCommands).GetField("FormatSelectionCommand");
        field.Should().NotBeNull();
        var command = (System.Windows.Input.ICommand)field!.GetValue(null)!;
        var requeries = 0;
        EventHandler handler = (_, _) => ++requeries;
        command.CanExecuteChanged += handler;
        try
        {
            _lspClient.StateChanged += Raise.EventWith(_lspClient, EventArgs.Empty);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.SystemIdle);
            requeries.Should().BeGreaterThan(0);
            requeries = 0;
            vm.SelectionStart = vm.Document.Text.IndexOf("Sub Main", StringComparison.Ordinal);
            vm.SelectionLength = 3;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.SystemIdle);
            requeries.Should().BeGreaterThan(0);
        }
        finally { command.CanExecuteChanged -= handler; }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ServerSelectionPlacedBeforeTheViewAttachesIsShown(bool carried)
    {
        using BaseEditorWindowViewModel vm = carried
            ? new RelatedDocumentEditorViewModel(_lspClient, Substitute.For<IWindowManager>(),
                Substitute.For<ILocalizationService>(), Substitute.For<HexIDE.IDE.ISettingsService>(), editors: null)
            : MakeViewModel().Initialize(AModule());
        var searchable = (ISearchableDocument)vm;
        searchable.Document.Text = "first line\nsecond line\n";
        searchable.CaretOffset = 11;
        searchable.SelectionStart = 11;
        searchable.SelectionLength = 6;
        UserControl view = carried ? new RelatedDocumentEditorView() : new CodeEditorView();
        view.DataContext = vm;
        var window = new Window { Width = 1200, Height = 800, Content = view };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.SelectionStart.Should().Be(11);
        editor.SelectionLength.Should().Be(6);
        editor.SelectedText.Should().Be("second");
    }

    // The file is reloaded, or a Replace All runs over the project, while its tab is hidden. Showing the tab again ended HexIDE (#8746).
    // One letter selected near the end is enough, and how most people would meet it.
    public static TheoryData<string, ModuleKind, bool, bool, string> HiddenSelections()
    {
        var rows = new TheoryData<string, ModuleKind, bool, bool, string>();
        foreach (var selected in new[] { "last letter", "everything", "last four lines", "box" })
            foreach (var kind in new[] { ModuleKind.StandardModule, ModuleKind.ClassModule })
                foreach (var sameView in new[] { false, true })
                    foreach (var pane in new[] { "", "upper", "lower" })
                        rows.Add(selected, kind, sameView, kind == ModuleKind.ClassModule, pane);
        return rows;
    }

    [AvaloniaTheory]
    [MemberData(nameof(HiddenSelections))]
    public async System.Threading.Tasks.Task ASelectionThatNoLongerFitsIsDroppedWhenItsTabIsShownAgain(
        string selected, ModuleKind kind, bool sameView, bool replaceAll, string pane)
    {
        using var vm = MakeViewModel().Initialize(AModule("Sub Main()\r\n    needle = needle\r\n    needle = 1\r\nEnd Sub\r\n", kind: kind));
        var view = Show(vm);
        if (pane != "") view.ToggleSplit();
        Dispatcher.UIThread.RunJobs();
        TextEditor Pane(CodeEditorView shown) => pane == "lower"
            ? shown.GetVisualDescendants().OfType<CodeEditorView>().Single().FindControl<TextEditor>("TextEditor")!
            : shown.FindControl<TextEditor>("TextEditor")!;
        var editor = Pane(view);
        editor.TextArea.Focus();
        var end = editor.Document.TextLength;
        var fourUp = editor.Document.GetLineByNumber(editor.Document.LineCount - 4);
        if (selected == "box")
            editor.TextArea.Selection = new AvaloniaEdit.Editing.RectangleSelection(editor.TextArea,
                new AvaloniaEdit.TextViewPosition(fourUp.LineNumber, 1), new AvaloniaEdit.TextViewPosition(fourUp.LineNumber + 3, 5));
        else if (selected == "last letter") editor.Select(end - 1, 1);
        else if (selected == "everything") editor.SelectAll();
        else editor.Select(fourUp.Offset, end - fourUp.Offset);
        vm.SelectionLength.Should().Be(editor.SelectionLength).And.BeGreaterThan(0);

        await Hide(vm, replaceAll);
        var text = vm.Document.Text;
        view = ShowAgain(vm, sameView ? view : null);
        editor = Pane(view);

        vm.SelectionLength.Should().Be(0, "Replace, Print and Format Selection go by it");
        vm.SelectionStart.Should().BeInRange(0, text.Length);
        editor.TextArea.Focus();
        editor.SelectionLength.Should().Be(0);
        editor.CaretOffset = text.IndexOf("End Sub", StringComparison.Ordinal);
        editor.TextArea.PerformTextInput("x");
        vm.Document.Text.Should().Be(text.Replace("End Sub", "xEnd Sub"), "the key replaces nothing");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATabShownAgainWithNothingLeftButItsHeaderSelectsNothing(bool sameView)
    {
        using var vm = MakeViewModel().Initialize(AModule());
        var view = Show(vm);
        view.FindControl<TextEditor>("TextEditor")!.SelectAll();
        _windows.Single().Content = null;
        Dispatcher.UIThread.RunJobs();

        vm.ReloadFrom(vm.Document.Text[..vm.Document.Text.IndexOf("Sub Main", StringComparison.Ordinal)], "");

        ShowAgain(vm, sameView ? view : null).FindControl<TextEditor>("TextEditor")!.SelectionLength.Should().Be(0);
        vm.SelectionLength.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async System.Threading.Tasks.Task ASelectionThatStillFitsStaysWhenItsTabIsShownAgain(bool replaceAll, bool sameView)
    {
        using var vm = MakeViewModel().Initialize(AModule("Sub Main()\r\n    needle = needle\r\nEnd Sub\r\n"));
        var view = Show(vm);
        var start = vm.Document.Text.IndexOf("Main", StringComparison.Ordinal);
        view.FindControl<TextEditor>("TextEditor")!.Select(start, 4);

        await Hide(vm, replaceAll);
        var editor = ShowAgain(vm, sameView ? view : null).FindControl<TextEditor>("TextEditor")!;

        editor.SelectedText.Should().Be("Main");
        (vm.SelectionStart, vm.SelectionLength).Should().Be((start, 4));
    }

    // A line more above it, and the old place covers other text, which the next key would replace (#8771).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASelectionWhoseTextHasMovedIsDroppedWhenItsTabIsShownAgain(bool sameView)
    {
        using var vm = MakeViewModel().Initialize(AModule("Sub Main()\r\n    first = 1\r\n    second = 2\r\nEnd Sub\r\n"));
        var view = Show(vm);
        view.FindControl<TextEditor>("TextEditor")!.Select(vm.Document.Text.IndexOf("second", StringComparison.Ordinal), 6);
        _windows.Single().Content = null;
        Dispatcher.UIThread.RunJobs();
        var body = vm.Document.Text.IndexOf("Sub Main", StringComparison.Ordinal);

        vm.ReloadFrom(vm.Document.Text[..body], "Sub Main()\r\n    zeroth = 0\r\n    first = 1\r\n    second = 2\r\nEnd Sub\r\n");
        var text = vm.Document.Text;
        var editor = ShowAgain(vm, sameView ? view : null).FindControl<TextEditor>("TextEditor")!;

        (vm.SelectionLength, editor.SelectionLength).Should().Be((0, 0));
        editor.CaretOffset = text.IndexOf("End Sub", StringComparison.Ordinal);
        editor.TextArea.PerformTextInput("x");
        vm.Document.Text.Should().Be(text.Replace("End Sub", "xEnd Sub"), "the key replaces nothing");
    }

    // A box in a new view would be an ordinary selection, over all the text between its corners (#8771).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABoxStaysABoxOrGoesWhenItsTabIsShownAgain(bool sameView)
    {
        using var vm = MakeViewModel().Initialize(AModule("Sub Main()\r\n    first = 1\r\n    second = 2\r\nEnd Sub\r\n"));
        var view = Show(vm);
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        var line = editor.Document.GetLineByOffset(vm.Document.Text.IndexOf("first", StringComparison.Ordinal)).LineNumber;
        editor.TextArea.Selection = new AvaloniaEdit.Editing.RectangleSelection(editor.TextArea,
            new AvaloniaEdit.TextViewPosition(line, 5), new AvaloniaEdit.TextViewPosition(line + 1, 8));
        vm.IsRectangularSelection.Should().BeTrue();
        _windows.Single().Content = null;
        Dispatcher.UIThread.RunJobs();

        editor = ShowAgain(vm, sameView ? view : null).FindControl<TextEditor>("TextEditor")!;

        vm.IsRectangularSelection.Should().Be(sameView);
        (editor.TextArea.Selection is AvaloniaEdit.Editing.RectangleSelection).Should().Be(sameView);
        (vm.SelectionLength > 0).Should().Be(sameView);
        (editor.SelectionLength > 0).Should().Be(sameView);
    }

    private async System.Threading.Tasks.Task Hide(CodeEditorViewModel vm, bool replaceAll)
    {
        _windows.Single().Content = null;
        Dispatcher.UIThread.RunJobs();
        var before = vm.Document.TextLength;
        if (replaceAll)
        {
            var project = vm.ModuleDefinition!.Owner;
            using var other = MakeViewModel().Initialize(AModule("Sub Other()\r\nEnd Sub\r\n", project, "Other"));
            var docks = Substitute.For<IDocumentDockService>();
            docks.OpenDocuments.Returns([other, vm]);
            docks.ActiveDocument.Returns(other);
            var projects = Substitute.For<IProjectManager>();
            projects.LoadedProjects.Returns([project]);
            var localization = Substitute.For<ILocalizationService>();
            localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
            var find = new FindReplaceViewModel(Substitute.For<IWindowManager>(), docks, localization,
                new FindProjectDocuments(docks, projects, Substitute.For<IEditorService>(), () => project))
            { SearchText = "needle", ReplaceText = "n", Scope = FindScope.CurrentProject };
            await find.ReplaceAllAsync();
        }
        else
        {
            var body = vm.Document.Text.IndexOf("Sub Main", StringComparison.Ordinal);
            vm.ReloadFrom(vm.Document.Text[..body], "Sub Main()\r\nEnd Sub\r\n");
        }
        vm.Document.TextLength.Should().BeLessThan(before);
    }

    private CodeEditorView ShowAgain(CodeEditorViewModel vm, CodeEditorView? view)
    {
        view ??= new CodeEditorView { DataContext = vm };
        _windows.Single().Content = view;
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    [AvaloniaFact]
    public void EditorSelectionKeepsViewModelAndAddinInStep()
    {
        using var vm = MakeViewModel();
        vm.Initialize(AModule());
        var view = Show(vm);
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        var start = vm.Document.Text.IndexOf("Sub Main", StringComparison.Ordinal);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(vm);
        var addin = new AddinEditorService(dock, Substitute.For<IEditorService>(),
            Substitute.For<IProjectManager>());

        foreach (var length in new[] { 3, 8, 0 })
        {
            editor.Select(start, length);
            vm.SelectionStart.Should().Be(start);
            vm.SelectionLength.Should().Be(length);
            addin.GetSelection()!.SelectedText.Should().Be(vm.Document.GetText(start, length));
        }

        vm.SelectionStart = start + 4;
        vm.SelectionLength = 4;
        editor.SelectionStart.Should().Be(start + 4);
        editor.SelectionLength.Should().Be(4);
    }

    [AvaloniaFact]
    public async System.Threading.Tasks.Task SelectedTextFindUsesTheEditorSelectionOnly()
    {
        using var vm = MakeViewModel();
        var module = AModule();
        module.UpdateCode("Sub Main()\r\nDebug.Print \"beta\"\r\nDebug.Print \"beta\"\r\nEnd Sub\r\n");
        vm.Initialize(module);
        var view = Show(vm);
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        var start = vm.Document.Text.IndexOf("Debug.Print", StringComparison.Ordinal);
        editor.Select(start, "Debug.Print \"beta\"".Length);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(vm);
        var find = new FindReplaceViewModel(Substitute.For<IWindowManager>(), dock,
            Substitute.For<ILocalizationService>())
        {
            Scope = FindScope.SelectedText,
            SearchText = "beta"
        };

        await find.FindNextAsync();
        vm.SelectionStart.Should().Be(start + 13);
        vm.SelectionLength.Should().Be(4);
        await find.FindNextAsync();
        vm.SelectionStart.Should().Be(start + 13);
        editor.SelectedText.Should().Be("beta");
    }

    // With everything selected, Find moved the start and kept the old length, which threw in the view: all the code stayed
    // selected, and the next letter replaced it (#8577).
    [AvaloniaTheory]
    [InlineData("alpha", FindDirection.Down, false)]
    [InlineData("beta", FindDirection.Down, false)]
    [InlineData("omega", FindDirection.Down, false)]
    [InlineData("alpha", FindDirection.Up, false)]
    [InlineData("beta", FindDirection.Up, false)]
    [InlineData("omega", FindDirection.Up, false)]
    [InlineData("alpha", FindDirection.Down, true)]
    [InlineData("beta", FindDirection.Down, true)]
    [InlineData("omega", FindDirection.Down, true)]
    [InlineData("alpha", FindDirection.Up, true)]
    [InlineData("beta", FindDirection.Up, true)]
    [InlineData("omega", FindDirection.Up, true)]
    public async System.Threading.Tasks.Task Find_and_Replace_after_Select_All_select_the_match(string text, FindDirection direction, bool replace)
    {
        using var vm = MakeViewModel();
        var module = AModule();
        module.UpdateCode("' alpha\r\nSub Main()\r\n    ' beta\r\nEnd Sub\r\n' omega");
        vm.Initialize(module);
        var editor = Show(vm).FindControl<TextEditor>("TextEditor")!;
        editor.TextArea.Focus();
        // The key the IDE binds here: Ctrl+A, or Cmd+A on a Mac, where a headless run still names Ctrl as the command key.
        var selectAll = HexIDE.ApplicationCommands.SelectAllCommand.Gestures[0];
        editor.TextArea.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = selectAll.Key, KeyModifiers = selectAll.KeyModifiers });
        Dispatcher.UIThread.RunJobs();
        editor.SelectionLength.Should().BeGreaterThan(module.Code.Length - 1);
        // Upwards, the caret at the top, as when the code is selected from its end: the search goes round only as far as the caret.
        if (direction == FindDirection.Up) editor.CaretOffset = 0;
        editor.SelectionLength.Should().BeGreaterThan(module.Code.Length - 1);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(vm);
        // The search starts where the selection ends, so it asks whether to go on from the other end.
        var windows = Substitute.For<IWindowManager>();
        windows.MessageBox(default!).ReturnsForAnyArgs(MessageBoxResult.Yes);
        var find = new FindReplaceViewModel(windows, dock, Substitute.For<ILocalizationService>())
        {
            Scope = FindScope.CurrentModule, SearchText = text, ReplaceText = "x", Direction = direction, ShowReplace = replace,
        };
        var whole = vm.Document.Text;

        await (replace ? find.ReplaceOneAsync() : find.FindNextAsync());

        editor.SelectedText.Should().Be(text);
        (vm.SelectionStart, vm.SelectionLength).Should().Be((editor.SelectionStart, editor.SelectionLength));
        vm.Document.Text.Should().Be(whole, "the first press only finds");
        if (replace) await find.ReplaceOneAsync();
        else editor.TextArea.PerformTextInput("x");
        vm.Document.Text.Should().Be(whole.Replace(text, "x"));
    }

    // Any selection longer than what's left below the match.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async System.Threading.Tasks.Task Find_after_a_long_selection_selects_a_match_near_the_end(bool backwards)
    {
        using var vm = MakeViewModel();
        var module = AModule();
        module.UpdateCode("Sub Main()\r\n    Debug.Print 1\r\n    Debug.Print 2\r\nEnd Sub\r\n' omega");
        vm.Initialize(module);
        var editor = Show(vm).FindControl<TextEditor>("TextEditor")!;
        var from = vm.Document.Text.IndexOf("Sub Main", StringComparison.Ordinal);
        editor.Select(from, vm.Document.Text.IndexOf("End Sub", StringComparison.Ordinal) - from);
        if (backwards) editor.CaretOffset = from;
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(vm);
        var find = new FindReplaceViewModel(Substitute.For<IWindowManager>(), dock, Substitute.For<ILocalizationService>())
            { Scope = FindScope.CurrentModule, SearchText = "omega" };

        await find.FindNextAsync();

        editor.SelectedText.Should().Be("omega");
    }

}
