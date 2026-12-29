using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Labs.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Highlighting;
using HexIDE.Bookmarks;
using HexIDE.Controls;
using HexIDE.Debugging;
using HexIDE.Forms.ViewModels;
using HexIDE.Lsp.Messages;
using HexIDE.Language;
using HexIDE.Runtime.Debugging;
using HexIDE.Shared;
using HexIDE.Themes;
using HexIDE.Tools.ObjectBrowser;
using HexIDE.Utils;
using R3;
using Serilog;

namespace HexIDE.Forms.Views;

public partial class CodeEditorView : UserControl
{
    private IDisposable? sub;
    private CodeLensDisplay? codeLenses;
    private LspTextMarkerService? _markerService;
    private EditorDocumentLinks? _documentLinks;
    private LspDiagnosticsColorizer? _colorizer;
    private BracketDepthColorizer? _bracketDepthColorizer;
    private ReadOnlyRegionColorizer? _readOnlyColorizer;
    private ReadOnlyRegionLinks? _readOnlyLinks;
    private ReadOnlyRegionRedraw? _readOnlyRedraw;
    private IDisposable? _readOnlyTextSub;
    private CancellationTokenSource? _hoverCts;
    private BookmarkMargin? _bookmarkMargin;
    private Point _lastHoverPoint;
    private FoldingManager? _foldingManager;
    private StickyScrollController? _stickyScroll;
    private CancellationTokenSource? _foldCts;
    private SemanticTokensColorizer? _semanticColorizer;
    private int _semanticVersion;
    // Retained as an observation point for the existing completion tests. The component owns the window.
    private CompletionWindow? _completionWindow;
    private int _onTypeGeneration;
    internal Task PendingOnTypeFormatting { get; private set; } = Task.CompletedTask;
    internal Task PendingDocumentLinks => _documentLinks?.PendingRequest ?? Task.CompletedTask;
    private EditorLanguageFeatures? _languageFeatures;

    /// <summary>
    /// The editor's pending completion, parameter-info and on-type formatting work, through showing or applying the
    /// answer. Typing tools wait after each key before reading back; null means there is nothing to wait for.
    /// </summary>
    internal static Task? PendingKeyRequestsOf(TextEditor editor) =>
        Avalonia.LogicalTree.LogicalExtensions.FindLogicalAncestorOfType<CodeEditorView>(editor) is { } view
        && ReferenceEquals(view.TextEditor, editor)
        && !((view._languageFeatures?.PendingRequests.IsCompleted ?? true) && view.PendingOnTypeFormatting.IsCompleted)
            ? Task.WhenAll(view._languageFeatures?.PendingRequests ?? Task.CompletedTask, view.PendingOnTypeFormatting)
            : Avalonia.LogicalTree.LogicalExtensions.FindLogicalAncestorOfType<RelatedDocumentEditorView>(editor)?.PendingLanguageRequests;

    /// <summary>
    /// The completion list and parameter info open over <paramref name="editor"/>, the list first, for the automation
    /// surface (#942). Both are popups parented only logically, to the window, so neither the visual walk nor the routes
    /// to a control's menus and flyouts reaches them, and a list that was open read as none. Both can be open at once,
    /// as typing an argument opens a list under the call's parameter info, and then both are returned (#942 review).
    /// Active snippet choice pickers use the same route (#2670).
    /// </summary>
    internal static IReadOnlyList<Avalonia.Controls.Primitives.Popup> OpenPopupsOf(TextEditor editor) =>
        Avalonia.LogicalTree.LogicalExtensions.FindLogicalAncestorOfType<CodeEditorView>(editor) is { } view && ReferenceEquals(view.TextEditor, editor)
            ? view._languageFeatures?.OpenPopups ?? []
            : Avalonia.LogicalTree.LogicalExtensions.FindLogicalAncestorOfType<RelatedDocumentEditorView>(editor)?.OpenLanguagePopups ?? [];
    private LinkedEditingController? _linkedEditing;
    private HexIDE.Debugging.BreakpointMargin? _breakpointMargin;
    private HexIDE.Debugging.CurrentLineRenderer? _currentLineRenderer;
    private IndentGuideRenderer? _indentGuideRenderer;
    private HexIDE.Tools.CallStackToolViewModel? _callStack;
    private Action? _onFrameShown;
    private HexIDE.Runtime.Debugging.IDebugController? _debugController;
    private Action<ResumeRefusal>? _onResumeRefused;
    private HexIDE.Debugging.ExternalDebugService? _externalDebugger;
    private Action? _onExternalDebugChanged;
    private Action<HexIDE.Runtime.Debugging.StoppedInfo>? _onDebugStopped;
    private Action? _onDebugContinued;
    private InlayHintRenderer? _inlayHintRenderer;
    private InlineValueSession? _inlineValues;
    private System.ComponentModel.PropertyChangedEventHandler? _inlaySettingsChanged;
    private int _inlayRevision;
    private System.ComponentModel.PropertyChangedEventHandler? _vmSelectionSync;
    private EventHandler? _editorSelectionSync;
    private bool _syncingSelection;
    private bool _resetPromptOpen;
    private bool IsResetPromptOpen => (_splitOwner ?? this)._resetPromptOpen;
    // The primary pane owns the anchors shared by both views of the document.
    private (TextAnchor First, TextAnchor Last, bool LineCountMayChange)? _editableLines;
    private string? _preEditBody;       // the code as it stood before the first edit while running (for Cancel→revert)
    private bool _resetPromptArmed;     // developer input is being handled; the next change it makes asks to reset
    private TextDocument? _watchedDocument;
    private int _preEditCaret;
    private Action? _onPaletteChanged;
    private PropertyChangedEventHandler? _fontSettingsChanged;

    public DelegateCommand Undo { get; }
    public DelegateCommand Redo { get; }
    public DelegateCommand DeleteLine { get; }
    public DelegateCommand Copy { get; }
    public DelegateCommand Cut { get; }
    public DelegateCommand Delete { get; }
    public DelegateCommand Paste { get; }
    public DelegateCommand PasteAsComment { get; }
    public DelegateCommand Find { get; }
    public DelegateCommand Replace { get; }
    public DelegateCommand SelectAll { get; }

    private readonly CodeEditorView? _splitOwner;
    private CodeEditorView? _secondPane;
    private CodeEditorView? _activePane;
    // Only the focused pane exchanges navigation with the shared view model, and only while it's on the screen. As a run lays the
    // panes out again, Dock shows extra views of the code for a moment. They stay on the document, where their carets go on moving
    // with the text, and what they wrote back sent the caret of the view being typed in to where it was as the run started (#8517).
    private bool IsActivePane => this.IsAttachedToVisualTree()
                                 && ((_splitOwner ?? this)._activePane is null ||
                                     ReferenceEquals((_splitOwner ?? this)._activePane, this));

    /// <summary>
    /// The text area navigation moves: the pane that last had focus, or the only one. Whatever gives this window keyboard
    /// focus gives it here, or the pane that moved and the pane being typed in are different ones (#3618).
    /// </summary>
    internal AvaloniaEdit.Editing.TextArea ActiveTextArea => ((_splitOwner ?? this)._activePane ?? this).TextEditor.TextArea;

    public CodeEditorView() : this(null) { }

    private CodeEditorView(CodeEditorView? splitOwner)
    {
        _splitOwner = splitOwner;
        ExpandSelection = new DelegateCommand(() => { _ = ExpandSelectionAsync(); }, CanChangeSelection);
        ShrinkSelection = new DelegateCommand(ShrinkSelectionCore, CanChangeSelection);

        // Through the view model, because a designer change reaches this window as a header write and a
        // header write is not an edit the developer made here (#273 task 3.8). TextEditor.Undo is still
        // what pops each entry -- it is AvaloniaEdit's own command route and does the caret and selection
        // work that Document.UndoStack.Undo alone does not -- so the view supplies the mechanism and the
        // view model decides how many times to use it.
        Undo = new DelegateCommand(
            () =>
            {
                if (DataContext is CodeEditorViewModel vm)
                    vm.UndoRequested(() => ReplayUndo(redo: false));
                else
                    ReplayUndo(redo: false);
            },
            () => TextEditor?.CanUndo ?? false);
        Redo = new DelegateCommand(() => ReplayUndo(redo: true), () =>
            TextEditor?.CanRedo ?? false);
        DeleteLine = new DelegateCommand(() =>
        {
            if (RefuseProtectedLineDeletion()) return;
            using var input = TrackTypedEdits();
            ArmResetPrompt();
            if (!DeleteLinesWithTheirRuns())
                AvaloniaEditCommands.DeleteLine.Execute(null, TextEditor.TextArea);
        }, () => true);
        Copy = new DelegateCommand(() => TextEditor.Copy(), () => true);
        // Cut, Delete and Paste are where their keys arrive, not OnEditorKeyDown: each key is bound to its command,
        // which takes it before the text area sees it. So each command asks about resetting a run itself, for the
        // key, the Edit menu, the context menu and the toolbar alike (#273 task 3.13).
        // A cut or a delete of a described line takes its attribute run with it, onto the clipboard too, so each
        // widens the selection first (#273 task 4.5a); a cut with nothing selected takes the caret's line.
        Cut = new DelegateCommand(() =>
        {
            if (TextEditor.TextArea.Selection.IsEmpty && TextEditor.Options.CutCopyWholeLine
                && RefuseProtectedLineDeletion()) return;
            using var input = TrackTypedEdits();
            WidenSelectionForDeletion(wholeLineWhenEmpty: TextEditor.Options.CutCopyWholeLine);
            AskBeforeClipboardEdit(paste: false);
            WithTheFoldsUnderItsBoxOpen(TextEditor.TextArea, () =>
            {
                if (!CutAroundReadOnlyText()) TextEditor.Cut();
            });
        }, () => true);
        Delete = new DelegateCommand(() =>
        {
            using var input = TrackTypedEdits();
            ArmResetPrompt();
            WidenSelectionForDeletion(wholeLineWhenEmpty: false);
            WithTheFoldsUnderItsBoxOpen(TextEditor.TextArea, () =>
            {
                if (TextEditor.TextArea.Selection.IsEmpty)
                    EditingCommands.Delete.Execute(null, TextEditor.TextArea);
                else
                    TextEditor.Delete();
            });
        }, () => true);
        // A paste at the end of a described line is the window's own, so a line break in it can go past the run
        // (task 4.5); the library's paste puts the text wherever the caret is, and only the text says whether it may.
        // A paste over a box is the window's own too, written as typing over it is, because the library's hangs (#1251).
        Paste = new DelegateCommand(() =>
        {
            AskBeforeClipboardEdit(paste: true);
            if (BoxToWriteOver(TextEditor.TextArea) is not null)
                _ = PasteOverBoxAsync();
            else
                _ = PasteAtTheEndOfADescribedLineAsync();
        }, () => true);
        PasteAsComment = new DelegateCommand(() => { _ = PasteAsCommentAsync(); }, () => true);
        SelectAll = new DelegateCommand(() => TextEditor.SelectAll(), () => true);
        Find = new DelegateCommand(() =>
        {
            // Handled by MainView command binding — this is a fallback
        }, () => true);
        Replace = new DelegateCommand(() =>
        {
            // Handled by MainView command binding — this is a fallback
        }, () => true);

        InitializeComponent();
        ObjectCombo.AddHandler(KeyDownEvent, OnNavigationComboKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ProcedureCombo.AddHandler(KeyDownEvent, OnNavigationComboKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ObjectCombo.AddHandler(PointerWheelChangedEvent, OnNavigationComboWheel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ProcedureCombo.AddHandler(PointerWheelChangedEvent, OnNavigationComboWheel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        InstallReadOnlySections();
        // Commands explicitly addressed to the code window use the same pane-local route as keys and menus.
        AddHandler(CommandManager.CanExecuteEvent, (_, args) =>
        {
            if (!ReferenceEquals(args.Source, this) || args.Command is not Avalonia.Labs.Input.RoutedCommand command) return;
            args.CanExecute = command.CanExecute(args.Parameter, ActiveTextArea);
            args.Handled = true;
        });
        AddHandler(CommandManager.ExecutedEvent, (_, args) =>
        {
            if (!ReferenceEquals(args.Source, this) || args.Command is not Avalonia.Labs.Input.RoutedCommand command) return;
            command.Execute(args.Parameter, ActiveTextArea);
            args.Handled = true;
        });
        TextEditor.TextArea.GotFocus += (_, _) =>
        {
            (_splitOwner ?? this)._activePane = this;
            OnCaretPositionChanged(this, EventArgs.Empty);
            _editorSelectionSync?.Invoke(this, EventArgs.Empty);
        };
        // Keep TextEditor.Redo's routed handler, but let only the keymap supply its gesture (#513).
        var bindings = TextEditor.TextArea.DefaultInputHandler.CommandBindings;
        foreach (var binding in bindings.Where(binding => binding.Command == AvaloniaEdit.ApplicationCommands.Redo).ToArray())
        {
            bindings.Remove(binding);
            TextEditor.TextArea.CommandBindings.Add(binding);
        }

        // One Find surface, the region-aware dialog (#273 task 3.11). AvaloniaEdit installs its own search
        // panel on every editor when the template is applied, and its Replace All writes straight to the
        // document, header included. MainView claims Ctrl+F and Ctrl+H first while a searchable document is
        // active, but not when that command cannot run or when MainView is not in the route, so the panel
        // is removed rather than left to a gesture race. The event follows OnApplyTemplate, where it is made.
        TextEditor.TemplateApplied += (_, _) => TextEditor.SearchPanel?.Uninstall();
        RightClickCaret.Attach(TextEditor);

        TextEditor.TextChanged += TextChanged;
        TextEditor.TextChanged += OnTextChangedForFolding;

        TextEditor.TextArea.Caret.PositionChanged += OnCaretPositionChanged;
        TextEditor.TextArea.SelectionChanged += (_, _) => ResetSelectionChain();
        TextEditor.TextArea.SelectionChanged += (_, _) => ClearACollapsedSelection();
    }

    /// <summary>
    /// Makes a selection with nothing left in it no selection at all (#8301). Redoing a deletion leaves one: the text goes
    /// and the selection stays, because AvaloniaEdit keeps the columns it was made with. It then asks what of the selection
    /// may be replaced, is told nothing, and drops whatever is typed or pasted, and a Backspace or Delete with it.
    /// </summary>
    private void ClearACollapsedSelection()
    {
        var area = TextEditor.TextArea;
        if (area.Selection is not RectangleSelection and { IsEmpty: false, Length: 0 })
            area.ClearSelection();
    }

    /// <summary>
    /// Puts the caret after the file's header when all that's selected is the header, or its end (#8301). Select All does
    /// that in a module with no code. The header stays, and what's typed or pasted goes in after it, as it does when there's
    /// code to select as well.
    /// </summary>
    private void StepPastASelectedHeader()
    {
        if (DataContext is not CodeEditorViewModel vm || EditedSpan() is not var (offset, length) || length == 0)
            return;
        var end = offset + length;
        // The header is the one region that hangs from nothing above it.
        if (!vm.ReadOnlyRegionsNow.Any(region => region.Anchor is null && region.Start <= offset && region.End == end)
            || !TextEditor.TextArea.ReadOnlySectionProvider.CanInsert(end))
            return;
        TextEditor.TextArea.ClearSelection();
        TextEditor.CaretOffset = end;
    }

    private static void OnNavigationComboKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not ComboBox { IsDropDownOpen: false } combo || e.KeyModifiers != KeyModifiers.None
            || e.Key is not (Key.Down or Key.Up)) return;

        // VB6 SP6 opens the list on Down and ignores Up. Avalonia would commit each step as a choice (#6298).
        if (e.Key == Key.Down)
            combo.IsDropDownOpen = true;
        e.Handled = true;
    }

    private static void OnNavigationComboWheel(object? sender, PointerWheelEventArgs e)
    {
        // VB6 SP6 keeps the choice under vertical wheel notches while the list is closed (#6298).
        if (sender is ComboBox { IsDropDownOpen: false } && e.Delta.Y != 0)
            e.Handled = true;
    }

    private void ReplayUndo(bool redo)
    {
        if (DataContext is CodeEditorViewModel vm && vm.RefuseWholeFileWrite()) return;
        var owner = _splitOwner ?? this;
        if (owner._secondPane is null)
        {
            if (redo) TextEditor.Redo();
            else TextEditor.Undo();
            return;
        }

        // AvaloniaEdit's shared history restores both text areas' private caret snapshots.
        // Follow the passive pane through the actual text changes, then replace those snapshots
        // after playback. The invoking pane follows the edit even when the other pane made it.
        var passive = ReferenceEquals(owner, this) ? owner._secondPane.TextEditor : owner.TextEditor;
        var document = TextEditor.Document;
        var caret = passive.CaretOffset;
        var selection = passive.TextArea.Selection;
        int? destination = null;
        // This copy of its selection is moved along by hand, so its box has to be let go by hand too (#8598).
        void Changing(object? sender, DocumentChangeEventArgs change)
        {
            if (selection is RectangleSelection box && MeetsAClosedFold(passive.TextArea, box, change))
                selection = Selection.Create(passive.TextArea, caret, caret);
        }
        void Changed(object? sender, DocumentChangeEventArgs change)
        {
            caret = change.GetNewOffset(caret);
            selection = selection.UpdateOnDocumentChange(change);
            destination = change.Offset + change.InsertionLength;
        }
        document.Changing += Changing;
        document.Changed += Changed;
        try
        {
            if (redo) TextEditor.Redo();
            else TextEditor.Undo();
        }
        finally
        {
            document.Changing -= Changing;
            document.Changed -= Changed;
            passive.CaretOffset = caret;
            passive.TextArea.Selection = selection;
        }
        if (destination is { } offset)
        {
            TextEditor.TextArea.ClearSelection();
            TextEditor.CaretOffset = offset;
            TextEditor.TextArea.Caret.BringCaretToView();
        }
    }

    public void ToggleSplit()
    {
        if (_splitOwner is not null)
        {
            _splitOwner.ToggleSplit();
            return;
        }
        if (_secondPane is null)
        {
            _activePane ??= this;
            _secondPane = new CodeEditorView(this) { DataContext = DataContext };
            Grid.SetRow(_secondPane, 2);
            SplitHost.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
            SplitHost.RowDefinitions[1].Height = new GridLength(5);
            SplitHost.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
            var splitter = new GridSplitter
            {
                ResizeDirection = GridResizeDirection.Rows,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
            };
            splitter.AddHandler(PointerReleasedEvent, (_, _) =>
                (_activePane ?? this).TextEditor.TextArea.Focus(),
                Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
            Grid.SetRow(splitter, 1);
            SplitHost.Children.Add(splitter);
            SplitHost.Children.Add(_secondPane);
        }
        else
        {
            SplitHost.Children.Remove(_secondPane);
            SplitHost.Children.RemoveAt(1);
            _secondPane.DataContext = null;
            _secondPane = null;
            if (DataContext is CodeEditorViewModel vm) vm.SplitRows = null;
            _activePane = this;
            SplitHost.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
            SplitHost.RowDefinitions[1].Height = new GridLength(0);
            SplitHost.RowDefinitions[2].Height = new GridLength(0);
            TextEditor.TextArea.Focus();
            OnCaretPositionChanged(this, EventArgs.Empty);
            _editorSelectionSync?.Invoke(this, EventArgs.Empty);
        }
    }

    private void TextChanged(object? sender, EventArgs e)
    {
        CommandManager.InvalidateRequerySuggested();
    }

    public void Indent()
    {
        if (RefuseProtectedIndent()) return;
        ArmResetPrompt();
        ((HexIDE.Controls.TextEditing.TextArea)TextEditor.TextArea).Indent(backwards: false);
    }

    public void Outdent()
    {
        if (CompletionSnippet.GoBackAField(TextEditor.TextArea)) return;
        if (RefuseProtectedIndent()) return;
        ArmResetPrompt();
        ((HexIDE.Controls.TextEditing.TextArea)TextEditor.TextArea).Indent(backwards: true);
    }

    public void TriggerCompletion() => _languageFeatures?.TriggerCompletion();

    public void CompleteWord() => _languageFeatures?.TriggerCompletion(completeWord: true);

    public void TriggerSignatureHelp() => _languageFeatures?.TriggerSignatureHelp();

    public async Task InsertFile()
    {
        if (DataContext is CodeEditorViewModel vm)
            await vm.InsertFileAsync(TextEditor.SelectionStart, TextEditor.SelectionLength);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ResetSelectionChain();
        InstallReadOnlySections();
    }

    /// <summary>
    /// Both read-only gates in one provider (#273 task 3.7), installed with the view model rather than on
    /// attach, so a view is never typable before it is shown. Never bind <c>TextEditor.IsReadOnly</c>:
    /// setting it replaces this provider outright, and the region rules go with it.
    /// </summary>
    private void InstallReadOnlySections()
    {
        // DataContext can arrive by inheritance before InitializeComponent; the constructor installs it then.
        if (TextEditor is not null && DataContext is CodeEditorViewModel vm)
            TextEditor.TextArea.ReadOnlySectionProvider = vm.ReadOnlySections;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is CodeEditorViewModel shown)
            shown.DropChangedSelection(lostBox: IsActivePane && shown.IsRectangularSelection && TextEditor.TextArea.Selection is not RectangleSelection);
        if (_splitOwner is null && _secondPane is null && DataContext is CodeEditorViewModel { SplitRows: { } rows })
        {
            ToggleSplit();
            SplitHost.RowDefinitions[0].Height = rows.Top;
            SplitHost.RowDefinitions[2].Height = rows.Bottom;
        }
        sub?.Dispose();
        sub = null;
        if (DataContext is CodeEditorViewModel vm)
        {
            sub = vm.ObservePropertyChanged(x => x.CaretOffset)
                .Subscribe(offset =>
                {
                    if (!IsActivePane) return;
                    var caret = Math.Clamp(offset, 0, TextEditor.Document.TextLength);
                    if (TextEditor.CaretOffset != caret)
                    {
                        // A caret navigated into a fold is opened onto, or it would sit unseen, or be moved off a
                        // folded member run's end, where it was put (#700 review).
                        if (_foldingManager is { } folds)
                            foreach (var fold in folds.GetFoldingsContaining(caret))
                                if (fold.IsFolded && fold.StartOffset < caret && caret <= fold.EndOffset)
                                    fold.IsFolded = false;
                        TextEditor.CaretOffset = caret;
                        // Navigation can arrive while this editor is already active. Moving the
                        // caret alone does not reveal an offscreen caller or next statement.
                        TextEditor.ScrollToLine(TextEditor.TextArea.Caret.Line);
                    }
                    // A clamp may leave the caret where it already was, so no PositionChanged event writes it back.
                    if (vm.CaretOffset != TextEditor.CaretOffset)
                        vm.CaretOffset = TextEditor.CaretOffset;
                });
            // A view made for a caret already placed, as navigating to a document not yet open places it, scrolls to
            // it once it has been laid out: before then there is nothing to scroll, and ScrollToLine does nothing.
            if (IsActivePane && vm.CaretOffset > 0)
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (IsActivePane && DataContext == vm)
                        TextEditor.ScrollToLine(TextEditor.TextArea.Caret.Line);
                }, Avalonia.Threading.DispatcherPriority.Loaded);

            // Sync selection from ViewModel → TextEditor. Stored in a field so it can be removed on detach — a
            // Dock document-move re-materialises the view against the SAME persistent VM, so an unremoved handler
            // would accumulate on the VM and fire redundantly on every later selection change.
            _vmSelectionSync = (_, args) =>
            {
                if (IsActivePane && !_syncingSelection && args.PropertyName is nameof(CodeEditorViewModel.SelectionStart) or nameof(CodeEditorViewModel.SelectionLength))
                {
                    if (TextEditor.SelectionStart != vm.SelectionStart ||
                        TextEditor.SelectionLength != vm.SelectionLength)
                    {
                        _syncingSelection = true;
                        try
                        {
                            TextEditor.Select(vm.SelectionStart, vm.SelectionLength);
                            vm.IsRectangularSelection = false;
                            if (vm.SelectionLength > 0)
                                TextEditor.TextArea.Caret.BringCaretToView();
                        }
                        finally { _syncingSelection = false; }
                    }
                }
            };
            vm.PropertyChanged += _vmSelectionSync;
            // Navigation can place a selection before the dock creates this view.
            if (vm.SelectionLength > 0)
                _vmSelectionSync(vm, new PropertyChangedEventArgs(nameof(CodeEditorViewModel.SelectionLength)));
            // A view shown again still has its own, even one just dropped. A box can be left with no width, and would type on each of its lines.
            else if (IsActivePane)
                TextEditor.TextArea.ClearSelection();
            _editorSelectionSync = (_, _) =>
            {
                CommandManager.InvalidateRequerySuggested();
                if (_syncingSelection || !IsActivePane) return;
                _syncingSelection = true;
                try
                {
                    vm.SelectionStart = TextEditor.SelectionStart;
                    vm.SelectionLength = TextEditor.SelectionLength;
                    vm.IsRectangularSelection = TextEditor.TextArea.Selection is RectangleSelection;
                }
                finally { _syncingSelection = false; }
                if (!_selectingTypedLine) CheckTypedLine(vm);
            };
            TextEditor.TextArea.SelectionChanged += _editorSelectionSync;

            vm.FocusWindowRequest += VmOnFocusWindowRequest;

            // Edit-and-Continue's prompt opens on the document's own Changing event, armed by input (see
            // ArmResetPrompt), and the header fold's state is read there before a change can remove the fold.
            // Kept so detach removes both from the same document: the view model, and with it the document,
            // outlives a dock move that re-materialises this view.
            _watchedDocument = vm.Document;
            _watchedDocument.Changed += OnDocumentChangedForTypedLine;
            vm.RegionOwnershipChanged += OnRegionOwnershipChanged;
            _watchedDocument.Changing += OnDocumentChangingForResetPrompt;
            _watchedDocument.UpdateStarted += OnDocumentUpdateStartedForFolding;
            _watchedDocument.Changing += OnDocumentChangingForFolding;
            _watchedDocument.Changing += OnDocumentChangingForBox;

            codeLenses = new CodeLensDisplay(TextEditor, CodeLensLayer, vm.CreateCodeLensSession(),
                command => vm.RunCodeLensAsync(command).ListenErrors());

            AttachQuickFixBulb(vm);

            _inlayHintRenderer = new InlayHintRenderer(TextEditor);
            TextEditor.TextArea.TextView.ElementGenerators.Add(_inlayHintRenderer);
            _inlineValues = vm.CreateInlineValueSession(hints => _inlayHintRenderer?.SetInlineValues(hints));
            TextEditor.TextArea.TextView.VisualLinesChanged += OnInlineValueViewportChanged;
            TextEditor.TextArea.TextView.ScrollOffsetChanged += OnInlineValueViewportChanged;
            OnInlineValueViewportChanged(this, EventArgs.Empty);
            _inlaySettingsChanged = (_, e) =>
            {
                if (e.PropertyName == nameof(vm.Settings.RDCoreWin64OnlySetOnWindows))
                    ScheduleConditionalCompilation(null, EventArgs.Empty);
                if (e.PropertyName != nameof(vm.Settings.ShowInlayHints)) return;
                ScheduleFolding(vm);
            };
            vm.Settings.PropertyChanged += _inlaySettingsChanged;
            vm.Analysis.Refreshed += OnAnalysisRefreshed;
            _documentLinks = new EditorDocumentLinks(TextEditor, vm.Analysis.Links, vm.FollowDocumentLinkAsync,
                DismissHover, position => _languageFeatures?.Hover?.ConfigurePlacement(position));
            vm.EditingChanged += OnEditingChanged;
            // Attach LSP text marker service (squiggles) and diagnostics colorizer (red text)
            _markerService = new LspTextMarkerService(TextEditor);
            TextEditor.TextArea.TextView.BackgroundRenderers.Add(_markerService);

            if (vm.Brackets is { } brackets)
            {
                _bracketDepthColorizer = new BracketDepthColorizer(TextEditor, this, vm.Settings, brackets);
                TextEditor.TextArea.TextView.LineTransformers.Add(_bracketDepthColorizer);
            }

            // The header and each member's Attribute lines in the theme's read-only colour (#273 task 3.15).
            // Added before the diagnostics colorizer, so an error inside one still shows red; AvaloniaEdit
            // keeps its own syntax colorizer ahead of both, so the grey replaces the syntax colours there.
            _readOnlyColorizer = new ReadOnlyRegionColorizer(() => vm.ReadOnlyRegionsNow);
            TextEditor.TextArea.TextView.LineTransformers.Add(_readOnlyColorizer);
            _readOnlyTextSub = ReadOnlyText.Follow(this, OnReadOnlyTextChanged);
            // An address inside a region would be drawn as a link, over the grey; ahead of the link generators,
            // this claims it as plain text. The folding generator goes ahead of it when installed below.
            _readOnlyLinks = new ReadOnlyRegionLinks(() => vm.ReadOnlyRegionsNow, TextEditor.TextArea.TextView);
            TextEditor.TextArea.TextView.ElementGenerators.Insert(0, _readOnlyLinks);
            // Both read the regions as each line is built, and AvaloniaEdit rebuilds only the lines an edit touches,
            // while a member's run turns into an orphan or out of one by an edit to the line above it (task 4.1).
            _readOnlyRedraw = new ReadOnlyRegionRedraw(vm.Document, TextEditor.TextArea.TextView, () => vm.ReadOnlyRegionsNow);

            InstallConditionalCompilation();

            _colorizer = new LspDiagnosticsColorizer(TextEditor.TextArea.TextView);
            TextEditor.TextArea.TextView.LineTransformers.Add(_colorizer);
            vm.MarkersChanged += OnMarkersChanged;
            vm.LanguageServerStateChanged += OnLanguageServerStateChanged;

            // Caught up rather than waiting for the next publication. A dock move detaches this view and
            // re-materialises it around fresh renderers holding nothing, and neither the language server
            // nor the VB6 toolchain has any reason to publish again for a document that has not changed —
            // so without this the squiggles vanish on a dock move and stay gone until the next edit or
            // rebuild. (#270)
            OnMarkersChanged(vm.Markers);

            _indentGuideRenderer = new IndentGuideRenderer(TextEditor, vm.Settings);
            TextEditor.TextArea.TextView.BackgroundRenderers.Add(_indentGuideRenderer);

            _languageFeatures = new EditorLanguageFeatures(TextEditor.TextArea, vm,
                new CodeWindowCompletionRules(this, vm), DismissHover, window => _completionWindow = window, handleInput: false);
            _languageFeatures.AttachHighlights(TextEditor);
            _linkedEditing = new LinkedEditingController(TextEditor, vm.Settings, () => IsActivePane && vm.CanLinkedEdit,
                vm.RequestLinkedEditingRangesAsync, (offset, length) => vm.IsReadOnly || vm.IsReadOnlyRegion(offset, length));

            // Code folding. The header's fold and each member's attribute run's are the window's own and are in
            // place before anything is drawn; a server's folds join them when the server answers, if one ever does.
            _foldingManager = FoldingManager.Install(TextEditor.TextArea);
            TextEditor.TextArea.Caret.PositionChanged += KeepCaretOffFoldedRunsEnd;
            _stickyScroll = new StickyScrollController(StickyHeaders, TextEditor, vm.Settings,
                () => _foldingManager?.AllFoldings.Where(f =>
                    !ReferenceEquals(f.Tag, HeaderFoldTag) && !ReferenceEquals(f.Tag, RunFoldTag)) ?? []);
            ApplyFolds(vm, []);
            _semanticColorizer = new SemanticTokensColorizer();
            TextEditor.TextArea.TextView.LineTransformers.Insert(
                TextEditor.TextArea.TextView.LineTransformers.IndexOf(_readOnlyColorizer), _semanticColorizer);
            _ = RequestSemanticTokensAsync(vm, CancellationToken.None);
            _ = RequestFoldingsAsync(vm, CancellationToken.None);

            // Bookmark gutter margin
            _bookmarkMargin = new BookmarkMargin(vm.BookmarkService, vm.Identity, vm.ToggleBookmark);
            TextEditor.TextArea.LeftMargins.Insert(0, _bookmarkMargin);

            // Debugger: breakpoint gutter (red dots, click-to-toggle) + the amber current-statement bar.
            _breakpointMargin = new HexIDE.Debugging.BreakpointMargin(vm.BreakpointService, vm.Identity, vm.ToggleBreakpoint,
                () => vm.ExternalDebugger?.IsActive == true,
                () => vm.ExternalDebugger?.GetBreakpoints(vm.GetDocumentUriPublic()) ?? [], vm.DescribeExternalBreakpoint,
                vm.BreakpointCondition, vm.EditBreakpointConditionAsync, vm.HasBreakpoint);
            TextEditor.TextArea.LeftMargins.Insert(0, _breakpointMargin);
            _currentLineRenderer = new HexIDE.Debugging.CurrentLineRenderer(TextEditor);
            TextEditor.TextArea.TextView.BackgroundRenderers.Insert(0, _currentLineRenderer);

            _debugController = vm.DebugController;
            _externalDebugger = vm.ExternalDebugger;
            if (_externalDebugger is not null)
            {
                int? displayedExecutionLine = null;
                Action? onExternalDebugChanged = null;
                onExternalDebugChanged = () =>
                {
                    // Re-docking can detach and re-attach us during this event's invocation. Only this
                    // attachment's callback may touch the view, even if the old delegate is still queued.
                    if (!ReferenceEquals(_onExternalDebugChanged, onExternalDebugChanged)) return;
                    _hoverCts?.Cancel();
                    _hoverCts?.Dispose();
                    _hoverCts = null;
                    CloseTip();
                    _breakpointMargin?.RefreshExternal();
                    int? line = null;
                    if (_externalDebugger.CurrentLocation is { } location)
                    {
                        if (HexIDE.Debugging.SourcePaths.SameSourcePath(new Uri(location.Uri), new Uri(vm.GetDocumentUriPublic())))
                            line = location.Line;
                    }
                    _currentLineRenderer?.SetLine(line);
                    if (IsActivePane && line != displayedExecutionLine && line is > 0 && line <= TextEditor.Document.LineCount)
                        TextEditor.ScrollToLine(line.Value);
                    displayedExecutionLine = line;
                };
                _onExternalDebugChanged = onExternalDebugChanged;
                _externalDebugger.Changed += _onExternalDebugChanged;
                _onExternalDebugChanged();
            }
            // A value tip is about the statement it was opened at, so it goes when the program moves (#8411), and when a line in
            // the Immediate window can have changed the value. A step raises no Continued, only the next Stopped.
            _onDebugStopped = info =>
            {
                DismissHover();
                ShowCurrentStatement(vm, info);
            };
            _onDebugContinued = () =>
            {
                DismissHover();
                _editableLines = null;
                _currentLineRenderer?.SetLine(null);
            };
            _debugController.Stopped += _onDebugStopped;
            _debugController.Continued += _onDebugContinued;
            _debugController.ValuesChanged += DismissHover;
            if (_splitOwner is null)
            {
                _onResumeRefused = _ =>
                {
                    if (_debugController.CurrentStop is { TakesEditsOnResume: false } current && vm.IsExecutingHere(current.Module))
                        TrackEditableLines(current.EditableLines);
                };
                _debugController.ResumeRefused += _onResumeRefused;
            }
            // If the interpreter is already paused (this tab was opened by the Stopped bridge after the break),
            // show the current statement immediately rather than waiting for the next event.
            if (_debugController.CurrentStop is { } stop)
                ShowCurrentStatement(vm, stop);

            _callStack = vm.CallStack;
            if (_callStack is not null)
            {
                _onFrameShown = () =>
                {
                    var frame = _callStack.ShownFrame;
                    var here = frame?.Module is { } module && vm.RunningProject is { } running
                        && vm.Identity.IsIn(running) && vm.Identity.IsNamed(module);
                    _breakpointMargin?.SetCallSite(here && frame!.IsCaller ? frame.Line : null);
                    if (IsActivePane && here && frame!.Line > 0 && frame.Line <= TextEditor.Document.LineCount)
                    {
                        vm.NavigateToOffset(TextEditor.Document.GetLineByNumber(frame.Line).Offset);
                        TextEditor.ScrollToLine(frame.Line);
                    }
                };
                _callStack.FrameShown += _onFrameShown;
                _onFrameShown();
            }

            // Hover tooltip
            TextEditor.PointerMoved += OnPointerMoved;
            TextEditor.PointerExited += OnPointerExited;

            _languageFeatures.AttachHover(TextEditor, () => _markerService?.Markers ?? [], vm.DiagnosticContent, uri =>
            {
                if (uri.IsFile) vm.OpenHoverFile(uri);
                // As a document link goes: the label is the server's, so its address is shown and asked about (#7807).
                else if (uri.Scheme is "http" or "https")
                {
                    _languageFeatures?.Hover?.Dismiss(); // or the tip could cover the question
                    vm.FollowDocumentLinkAsync(uri.AbsoluteUri).ListenErrors();
                }
            }, () => _hoverCts?.Cancel(), handlePointer: false);

            // IntelliSense completion
            TextEditor.TextArea.TextEntered  += OnTextEntered;
            TextEditor.TextArea.TextEntering += OnTextEntering;
            // Use Tunnel routing so we intercept Enter BEFORE AvaloniaEdit's
            // TextArea.OnKeyDown inserts a default newline.
            TextEditor.TextArea.AddHandler(KeyDownEvent, OnEditorKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            TextEditor.TextArea.AddHandler(KeyUpEvent, OnEditorKeyUp, handledEventsToo: true);
            // And once the text area has handled a key, or something has taken it first: on the editor, an ancestor
            // of the text area, so it runs after the library's own handling whatever order its handlers were added
            // in (#273 task 4.3 review).
            TextEditor.AddHandler(KeyDownEvent, OnEditorKeyHandled, Avalonia.Interactivity.RoutingStrategies.Bubble,
                handledEventsToo: true);

            TextEditor.SyntaxHighlighting = SyntaxHighlightingTheme.Definition;

            // On a theme switch SyntaxHighlightingTheme has already retinted the shared definition by
            // the time this fires — but AvaloniaEdit baked the old brushes into the visual lines it
            // built, so Redraw() is what clears that cache and re-runs the colorizer. This is what
            // makes ALREADY-OPEN editors recolour live instead of only on restart.
            _onPaletteChanged = () => TextEditor.TextArea.TextView.Redraw();
            SyntaxHighlightingTheme.PaletteChanged += _onPaletteChanged;

            void ApplyFont()
            {
                TextEditor.FontFamily = CodeFont.Of(string.IsNullOrWhiteSpace(vm.Settings.EditorFontFamily) ? SettingsDefaults.EditorFontFamily : vm.Settings.EditorFontFamily);
                TextEditor.FontSize = vm.Settings.EditorFontSize > 0 ? vm.Settings.EditorFontSize : SettingsDefaults.EditorFontSize;
                Minimap.Attach(TextEditor, SyntaxHighlightingTheme.Definition);
                foreach (var header in StickyHeaders.Children.OfType<Button>())
                {
                    header.FontFamily = TextEditor.FontFamily;
                    header.FontSize = TextEditor.FontSize;
                }
            }
            ApplyFont();
            _fontSettingsChanged = (_, e) =>
            {
                if (e.PropertyName is nameof(ISettingsService.EditorFontFamily) or nameof(ISettingsService.EditorFontSize)) ApplyFont();
            };
            vm.Settings.PropertyChanged += _fontSettingsChanged;

            // Apply tab width from settings
            TextEditor.Options.IndentationSize = vm.Settings.TabWidth;
            TextEditor.Options.ConvertTabsToSpaces = true;
            TextEditor.Options.AllowToggleOverstrikeMode = true;

            // Push initial cursor position to status bar
            var caret = TextEditor.TextArea.Caret;
            if (IsActivePane)
            {
                vm.StatusBar.Line = caret.Line;
                vm.StatusBar.Column = caret.Column;
                vm.StatusBar.InsertMode = !TextEditor.TextArea.OverstrikeMode;
            }
        }
    }

    // Paint (and reveal) the amber current-statement bar when the interpreter breaks in THIS document; clear it
    // when the break is elsewhere. Lines are 1-based (matching the runtime and the breakpoint store). Invoked on
    // the UI thread — the controller raises Stopped from the interpreter's own (UI-thread) execution.
    /// <summary>
    /// Shows or clears the amber current-statement bar for a pause the interpreter has just reported.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The controller names a module and nothing else, which is right on its own terms — a run is one
    /// project and its gate knows nothing of the IDE's documents. So the decision is made here, against the
    /// document's identity: it has to be <em>in the running project</em> as well as answer to that name.
    /// A group whose two projects each hold a <c>Module1</c> would otherwise light the bar in both editors,
    /// one of which is not executing anything.
    /// </para>
    /// <para>
    /// The name is read off the definition at this moment rather than captured when the view attached. A
    /// captured one stops matching the moment the document is renamed, and the bar then never appears
    /// again in that editor.
    /// </para>
    /// </remarks>
    private void ShowCurrentStatement(CodeEditorViewModel vm, StoppedInfo stop)
    {
        var executingHere = vm.IsExecutingHere(stop.Module);
        if (_splitOwner is null)
            TrackEditableLines(executingHere ? stop.EditableLines : null);
        if (_currentLineRenderer is null)
            return;

        if (!executingHere)
        {
            _currentLineRenderer.SetLine(null);
            return;
        }
        var line = stop.Line;
        _currentLineRenderer.SetLine(line);
        if (IsActivePane && line >= 1 && line <= TextEditor.Document.LineCount)
        {
            var docLine = TextEditor.Document.GetLineByNumber(line);
            vm.NavigateToOffset(docLine.Offset);
            TextEditor.ScrollToLine(line);
        }
    }

    private void TrackEditableLines(EditableLineRange? range)
    {
        _editableLines = null;
        var document = TextEditor.Document;
        if (range is not { First: > 0 } lines || lines.Last < lines.First || lines.Last > document.LineCount)
            return;

        var first = document.CreateAnchor(document.GetLineByNumber(lines.First).Offset);
        first.MovementType = AnchorMovementType.BeforeInsertion;
        var last = document.CreateAnchor(document.GetLineByNumber(lines.Last).EndOffset);
        last.MovementType = AnchorMovementType.AfterInsertion;
        _editableLines = (first, last, lines.LineCountMayChange);
    }

    private void OnMarkersChanged(IReadOnlyList<LspMarker> markers)
    {
        _markerService?.SetMarkers(markers);
        _colorizer?.SetMarkers(markers);
        _quickFixBulb?.LookAgain();
    }

    private void VmOnFocusWindowRequest()
    {
        if (!IsActivePane) return;
        TextEditor.Focus();
        TextEditor.ScrollToLine(TextEditor.TextArea.Caret.Line);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_splitOwner is null && DataContext is CodeEditorViewModel owner)
            owner.SplitRows = _secondPane is null ? null :
                (SplitHost.RowDefinitions[0].Height, SplitHost.RowDefinitions[2].Height);
        (DataContext as CodeEditorViewModel)?.RememberSelection();
        base.OnDetachedFromVisualTree(e);
        if (_editorSelectionSync is not null)
        {
            TextEditor.TextArea.SelectionChanged -= _editorSelectionSync;
            _editorSelectionSync = null;
        }
        codeLenses?.Dispose();
        codeLenses = null;
        Minimap.Detach();
        _indentGuideRenderer?.Dispose();
        _indentGuideRenderer = null;
        _stickyScroll?.Dispose();
        _stickyScroll = null;

        // PaletteChanged is a static event: a Dock document-move re-materialises this view, so an
        // unremoved handler leaks it for the process lifetime and fires a stale redraw per theme
        // switch. Same hazard _vmSelectionSync below is guarded against.
        if (_onPaletteChanged is not null)
        {
            SyntaxHighlightingTheme.PaletteChanged -= _onPaletteChanged;
            _onPaletteChanged = null;
        }

        if (DataContext is CodeEditorViewModel vm)
        {
            vm.RegionOwnershipChanged -= OnRegionOwnershipChanged;
            vm.FocusWindowRequest -= VmOnFocusWindowRequest;
            vm.MarkersChanged -= OnMarkersChanged;
            if (_watchedDocument is not null)
            {
                _watchedDocument.Changed -= OnDocumentChangedForTypedLine;
                _watchedDocument.Changing -= OnDocumentChangingForResetPrompt;
                _watchedDocument.UpdateStarted -= OnDocumentUpdateStartedForFolding;
                _watchedDocument.Changing -= OnDocumentChangingForFolding;
                _watchedDocument.Changing -= OnDocumentChangingForBox;
                _watchedDocument = null;
            }
            vm.LanguageServerStateChanged -= OnLanguageServerStateChanged;
            vm.Analysis.Refreshed -= OnAnalysisRefreshed;
            _documentLinks?.Dispose();
            _documentLinks = null;
            vm.EditingChanged -= OnEditingChanged;
            if (_fontSettingsChanged is not null) vm.Settings.PropertyChanged -= _fontSettingsChanged;
            _fontSettingsChanged = null;
            if (_inlaySettingsChanged is not null)
                vm.Settings.PropertyChanged -= _inlaySettingsChanged;
            _inlaySettingsChanged = null;
            if (_vmSelectionSync is not null)
            {
                vm.PropertyChanged -= _vmSelectionSync;
                _vmSelectionSync = null;
            }

            // Clear status bar cursor info when this editor detaches
            vm.StatusBar.Line = null;
            vm.StatusBar.Column = null;
        }

        TextEditor.TextArea.TextView.VisualLinesChanged -= OnInlineValueViewportChanged;
        TextEditor.TextArea.TextView.ScrollOffsetChanged -= OnInlineValueViewportChanged;
        DetachQuickFixBulb();
        _inlineValues?.Dispose();
        _inlineValues = null;
        ++_inlayRevision;
        if (_inlayHintRenderer is not null)
        {
            TextEditor.TextArea.TextView.ElementGenerators.Remove(_inlayHintRenderer);
            _inlayHintRenderer = null;
        }
        if (_markerService is not null)
        {
            TextEditor.TextArea.TextView.BackgroundRenderers.Remove(_markerService);
            _markerService = null;
        }

        if (_colorizer is not null)
        {
            TextEditor.TextArea.TextView.LineTransformers.Remove(_colorizer);
            _colorizer = null;
        }

        RemoveConditionalCompilation();

        _readOnlyTextSub?.Dispose();
        _readOnlyTextSub = null;
        if (_bracketDepthColorizer is not null)
        {
            TextEditor.TextArea.TextView.LineTransformers.Remove(_bracketDepthColorizer);
            _bracketDepthColorizer.Dispose();
            _bracketDepthColorizer = null;
        }

        if (_readOnlyColorizer is not null)
        {
            TextEditor.TextArea.TextView.LineTransformers.Remove(_readOnlyColorizer);
            _readOnlyColorizer = null;
        }
        if (_readOnlyLinks is not null)
        {
            TextEditor.TextArea.TextView.ElementGenerators.Remove(_readOnlyLinks);
            _readOnlyLinks = null;
        }
        _readOnlyRedraw?.Dispose();
        _readOnlyRedraw = null;

        if (_foldingManager is not null)
        {
            // The view model outlives this view across a dock move, and the folds come back the way they are now.
            if (DataContext is CodeEditorViewModel foldOwner)
                ObserveOwnFolds(foldOwner);
            TextEditor.TextArea.Caret.PositionChanged -= KeepCaretOffFoldedRunsEnd;
            FoldingManager.Uninstall(_foldingManager);
            _foldingManager = null;
            _runKeys.Clear();
        }

        if (_bookmarkMargin is not null)
        {
            TextEditor.TextArea.LeftMargins.Remove(_bookmarkMargin);
            _bookmarkMargin = null;
        }

        if (_breakpointMargin is not null)
        {
            TextEditor.TextArea.LeftMargins.Remove(_breakpointMargin);
            _breakpointMargin = null;
        }

        if (_currentLineRenderer is not null)
        {
            TextEditor.TextArea.TextView.BackgroundRenderers.Remove(_currentLineRenderer);
            _currentLineRenderer = null;
        }

        if (_callStack is not null && _onFrameShown is not null) _callStack.FrameShown -= _onFrameShown;
        _callStack = null;
        _onFrameShown = null;

        if (_debugController is not null)
        {
            if (_externalDebugger is not null && _onExternalDebugChanged is not null)
                _externalDebugger.Changed -= _onExternalDebugChanged;
            _externalDebugger = null;
            _onExternalDebugChanged = null;
            if (_onDebugStopped is not null) _debugController.Stopped -= _onDebugStopped;
            if (_onDebugContinued is not null) _debugController.Continued -= _onDebugContinued;
            _debugController.ValuesChanged -= DismissHover;
            if (_onResumeRefused is not null) _debugController.ResumeRefused -= _onResumeRefused;
            _debugController = null;
            _onDebugStopped = null;
            _onDebugContinued = null;
            _onResumeRefused = null;
            _editableLines = null;
        }

        _foldCts?.Cancel();
        _foldCts?.Dispose();
        _foldCts = null;
        _semanticVersion++;
        if (_semanticColorizer is not null)
            TextEditor.TextArea.TextView.LineTransformers.Remove(_semanticColorizer);
        _semanticColorizer = null;

        TextEditor.PointerMoved -= OnPointerMoved;
        TextEditor.PointerExited -= OnPointerExited;
        TextEditor.TextArea.TextEntered  -= OnTextEntered;
        TextEditor.TextArea.TextEntering -= OnTextEntering;
        TextEditor.TextArea.RemoveHandler(KeyDownEvent, OnEditorKeyDown);
        TextEditor.TextArea.RemoveHandler(KeyUpEvent, OnEditorKeyUp);
        TextEditor.RemoveHandler(KeyDownEvent, OnEditorKeyHandled);
        _stepRightFrom = -1;
        _onTypeGeneration++;
        _hoverCts?.Cancel();
        _hoverCts?.Dispose();
        _hoverCts = null;
        CloseTip();

        _languageFeatures?.Dispose();
        _languageFeatures = null;

        _linkedEditing?.Dispose();
        _linkedEditing = null;

        sub?.Dispose();
        sub = null;
    }

    private void OnCaretPositionChanged(object? sender, EventArgs e)
    {
        ResetSelectionChain();
        CommandManager.InvalidateRequerySuggested();
        if (IsActivePane && DataContext is CodeEditorViewModel vm)
        {
            vm.CaretOffset = TextEditor.CaretOffset;
            if (!_selectingTypedLine) CheckTypedLine(vm);
            // Clearing a selection can raise SelectionChanged before the caret moves to its new start.
            if (TextEditor.TextArea.Selection.IsEmpty)
                _editorSelectionSync?.Invoke(sender, e);

            var caret = TextEditor.TextArea.Caret;
            vm.StatusBar.Line = caret.Line;
            vm.StatusBar.Column = caret.Column;
            vm.StatusBar.InsertMode = !TextEditor.TextArea.OverstrikeMode;
        }
    }

    private void OnTextChangedForFolding(object? sender, EventArgs e)
    {
        ResetSelectionChain();
        // Binding the document before attach is covered by the initial folding request on attach.
        if (_foldingManager is null || DataContext is not CodeEditorViewModel vm) return;
        // Not left to the debounced request below: a reload removes every fold, and the header would show
        // expanded for half a second, or for good were the request to fail. A member's run is the same, and one
        // an edit turns into an orphan has to lose its fold now rather than when a server next answers (task 4.3).
        if (!OwnFoldsAreCurrent(vm))
            ApplyFolds(vm, null);
        _semanticVersion++;
        if (_semanticColorizer is { } semantic)
        {
            semantic.Tokens = [];
            TextEditor.TextArea.TextView.Redraw();
        }
        ScheduleFolding(vm);
    }

    /// <summary>
    /// Greys the read-only regions, and labels folds, in the theme's colour as it stands: on attach and on every
    /// change of theme, including one between two dark packs that no variant change announces.
    /// </summary>
    private void OnReadOnlyTextChanged(IBrush? brush)
    {
        if (_readOnlyColorizer is null) return;
        _readOnlyColorizer.Brush = brush;
        if (_inlayHintRenderer is not null)
        {
            _inlayHintRenderer.Brush = brush;
        }
        TextEditor.TextArea.TextView.Redraw();
    }

    /// <summary>Marks the folding section that is the header's, among the ones a server's answer creates.</summary>
    private static readonly object HeaderFoldTag = new();

    /// <summary>Marks a folding section as a member's attribute run's (#273 task 4.3).</summary>
    /// <remarks>
    /// It carries no key. Which run a section is the fold of is read from where it is, against the runs as the text
    /// stands, because an edit to the declaration a run describes can change its key without moving its fold: a name
    /// retyped on the line, or a property's other accessor gaining a run above it. A key kept on the tag would only
    /// ever be read where the offsets no longer match, just after a change or part-way through an edit group, and by
    /// then the state has been recorded at an earlier change, under the key the run had then.
    /// </remarks>
    private static readonly object RunFoldTag = new();

    /// <summary>
    /// Applies the window's own folds and a server's together: the header's fold, folded unless the developer
    /// expanded it in this window (#273 task 3.14), and the fold of each member's attribute run, folded unless the
    /// developer expanded that run (task 4.3).
    /// </summary>
    /// <param name="server">The server's folds, or null to keep the ones shown.</param>
    /// <remarks>
    /// <para>
    /// <b>The window sets the fold's state itself, every time.</b> The folding manager cannot be left to keep
    /// it. It honours <see cref="NewFolding.DefaultClosed"/> only in its first update. It unfolds every section
    /// it removes, and it removes them all on a reload and the header's on a rewrite covering the whole fold.
    /// And a server fold listed first that starts where the header does took the header's section, leaving the
    /// header's fold new and expanded. Measured headlessly on AvaloniaEdit 12.0.0, 2026-10-02; that it pairs
    /// folds with sections by start offset alone is read from its source, and agrees.
    /// <see cref="Vb6FoldingAdapter.Merge"/> drops such a fold.
    /// </para>
    /// <para>
    /// <b>Whether the developer expanded it is read from the fold before every re-creation</b>, because the
    /// folding manager raises nothing when a fold is toggled. So it is read here, before the document
    /// changes and before the view detaches. An expansion the editor makes itself, when the caret moves into
    /// the folded header, is read as the developer's too, which is why nothing the IDE does on its own may put
    /// the caret there.
    /// </para>
    /// <para>
    /// <b>A run's section the manager paired keeps its live state</b>; only one it made new takes the state
    /// remembered for the run's key. A section still paired with a run is
    /// the very fold the developer is looking at, whose key an edit to the declaration may just have changed. A new
    /// section is also made expanded when the caret is inside it or at its end, as it is when a developer types a
    /// run in under its declaration: folded, the line being typed would vanish under the caret.
    /// </para>
    /// <para>
    /// <b>None of the window's own folds is carried forward as a server's.</b> When no server answer is given, the
    /// server's folds already shown are kept, which are the sections not tagged as the window's. A run that has
    /// stopped describing its member keeps its tag until this application drops it, so its fold goes with it.
    /// </para>
    /// </remarks>
    private void ApplyFolds(CodeEditorViewModel vm, IReadOnlyList<NewFolding>? server)
    {
        if (_foldingManager is not { } manager) return;
        ObserveOwnFolds(vm);

        var shown = new List<NewFolding>();
        var runSections = new Dictionary<FoldingSection, bool>();
        foreach (var section in manager.AllFoldings)
        {
            if (ReferenceEquals(section.Tag, RunFoldTag))
                runSections[section] = section.IsFolded;
            else if (server is null && !ReferenceEquals(section.Tag, HeaderFoldTag))
                shown.Add(new NewFolding(section.StartOffset, section.EndOffset) { Name = section.Title });
        }

        var previousHeader = HeaderSection();
        var header = Vb6FoldingAdapter.Header(vm.Document, vm.ReadOnlyRegionsNow);
        var freshHeader = previousHeader is null || header is null
                          || previousHeader.StartOffset != header.StartOffset || previousHeader.EndOffset != header.EndOffset;
        var runs = vm.HangingRegionsNow;
        var own = Vb6FoldingAdapter.HangingRegions(runs);
        if (header is not null)
            own.Insert(0, header);
        Vb6FoldingAdapter.Update(manager, Vb6FoldingAdapter.Merge(own, server ?? shown));
        foreach (var section in manager.AllFoldings)
        {
            if (ReferenceEquals(section.Tag, RunFoldTag) || ReferenceEquals(section.Tag, HeaderFoldTag))
                section.Tag = null;
        }

        // The header's section is the one at its offsets. The manager kept the old one if it still starts at the
        // top of the file; other folds can share its start, so the end must match too. A new
        // one is left open over a caret inside it, as navigating to a header line in a document not yet open puts it
        // there before the folds exist, which would fold it away under the caret (#700 review).
        var caret = TextEditor.TextArea.Caret.Offset;
        if (header is not null)
        {
            foreach (var section in manager.GetFoldingsAt(header.StartOffset))
            {
                if (section.EndOffset != header.EndOffset) continue;
                section.Tag = HeaderFoldTag;
                section.IsFolded = !vm.HeaderFoldExpanded
                                   && !(freshHeader && section.StartOffset < caret && caret <= section.EndOffset);
            }
        }

        foreach (var run in runs)
        {
            if (RunSection(run) is not { } section) continue;
            if (runSections.TryGetValue(section, out var folded))
                section.IsFolded = folded;
            else
            {
                var caretInside = section.StartOffset < caret && caret <= section.EndOffset;
                section.IsFolded = !caretInside && !vm.ExpandedHangingRegions.Contains(run.Key);
            }
            section.Tag = RunFoldTag;
        }
    }

    /// <summary>
    /// Records on the view model whether the header's fold and each run's are expanded, while they are still shown.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A run's state is recorded under the key of the run whose fold the section is where it now stands. One that
    /// matches no run is passed over. That happens only after a change that moved the run and not yet its fold, as
    /// the window re-makes its folds after it, and the group's first <c>Changing</c> recorded the state while the
    /// section still matched. Nothing the developer does can change it in between.
    /// </para>
    /// <para>
    /// <b>A key a section has moved off is dropped</b> (task 4.3 review): the run it is the fold of was renamed,
    /// or renumbered by a run of the same member added or removed above it, so the key is its old one, and kept it
    /// would open whatever run takes that key next. Retyping <c>Go</c> as <c>Gap</c> key by key left <c>GO</c>,
    /// <c>G</c> and <c>GA</c> expanded, and a property's Let gaining a run above its Get's opened as the Get's did.
    /// Every key left is dropped before any is recorded, so two runs that trade keys in one group each keep their
    /// own state. A key no section moved off, a deleted run's, is kept for Undo.
    /// </para>
    /// </remarks>
    private void ObserveOwnFolds(CodeEditorViewModel vm)
    {
        if (HeaderSection() is { } header)
            vm.HeaderFoldExpanded = !header.IsFolded;
        if (_foldingManager is null) return;

        var runs = vm.HangingRegionsNow;
        var matched = new List<(FoldingSection Section, HangingRegionKey Key)>();
        var keys = new Dictionary<FoldingSection, HangingRegionKey>();
        foreach (var section in _foldingManager.AllFoldings)
        {
            if (!ReferenceEquals(section.Tag, RunFoldTag)) continue;
            if (RunOf(runs, section)?.Key is { } key)
            {
                matched.Add((section, key));
                keys[section] = key;
            }
            // Passed over, and its key kept: the next observation that finds it matching compares with this one.
            else if (_runKeys.TryGetValue(section, out var was))
                keys[section] = was;
        }

        foreach (var (section, key) in matched)
        {
            if (_runKeys.TryGetValue(section, out var was) && was != key)
                vm.ExpandedHangingRegions.Remove(was);
        }
        foreach (var (section, key) in matched)
        {
            if (section.IsFolded)
                vm.ExpandedHangingRegions.Remove(key);
            else
                vm.ExpandedHangingRegions.Add(key);
        }

        // Rebuilt from the sections the manager holds. One it has removed never comes back to be compared, so keeping
        // it would change nothing but the size of the map.
        _runKeys.Clear();
        foreach (var (section, key) in keys)
            _runKeys[section] = key;
    }

    /// <summary>
    /// The key each run section of this view was last seen under (task 4.3 review), so that
    /// <see cref="ObserveOwnFolds"/> can tell a key a run has moved off from one a deleted run left.
    /// </summary>
    /// <remarks>
    /// The view's, not the view model's: a section is this view's folding manager's, and a dock move makes them all
    /// anew. A run whose first sighting by a new view is after its rename keeps its old key in the set, which is the
    /// state before this was added.
    /// </remarks>
    private readonly Dictionary<FoldingSection, HangingRegionKey> _runKeys = [];

    /// <summary>The header's folding section, or null when none is shown.</summary>
    private FoldingSection? HeaderSection()
    {
        if (_foldingManager is null) return null;
        foreach (var section in _foldingManager.GetFoldingsAt(0))
        {
            if (ReferenceEquals(section.Tag, HeaderFoldTag))
                return section;
        }
        return null;
    }

    /// <summary>The folding section at <paramref name="run"/>'s fold's offsets, whoever made it, or null.</summary>
    private FoldingSection? RunSection(HangingRegion run)
    {
        if (_foldingManager is null) return null;
        foreach (var section in _foldingManager.GetFoldingsAt(run.Anchor))
        {
            if (section.EndOffset == run.LastContentEnd)
                return section;
        }
        return null;
    }

    /// <summary>The hanging region whose fold is at <paramref name="section"/>'s offsets, or null.</summary>
    private static HangingRegion? RunOf(IReadOnlyList<HangingRegion> runs, FoldingSection section)
    {
        foreach (var run in runs)
        {
            if (run.Anchor == section.StartOffset && run.LastContentEnd == section.EndOffset)
                return run;
        }
        return null;
    }

    /// <summary>
    /// True when every fold of the window's own is shown where it belongs, and no other: the header's, and one for
    /// each run that describes a member.
    /// </summary>
    private bool OwnFoldsAreCurrent(CodeEditorViewModel vm)
    {
        if (_foldingManager is null) return true;
        var header = Vb6FoldingAdapter.Header(vm.Document, vm.ReadOnlyRegionsNow);
        var headerSection = HeaderSection();
        var headerIsCurrent = header is null
            ? headerSection is null
            : headerSection is not null && headerSection.StartOffset == header.StartOffset
              && headerSection.EndOffset == header.EndOffset;
        if (!headerIsCurrent) return false;

        var runs = vm.HangingRegionsNow;
        var shown = 0;
        foreach (var section in _foldingManager.AllFoldings)
        {
            if (!ReferenceEquals(section.Tag, RunFoldTag)) continue;
            if (RunOf(runs, section) is null) return false;
            shown++;
        }
        return shown == runs.Count;
    }

    /// <summary>
    /// Records the state of the window's own folds before an edit group's first change, which may remove them: a
    /// whole-document assignment removes every fold, and the folding manager unfolds each one it removes.
    /// </summary>
    /// <remarks>
    /// <b>Once per group, not at every change</b> (task 4.3 review). Reading the runs is a scan of the whole buffer,
    /// cached per version, and every change makes a new version, so recording at each <c>Changing</c> cost one scan
    /// per change: a format applies one change per line it rewrites, all in one group, and measured headlessly 8000
    /// line edits of a 165,230-character module took 99 seconds. A later change in the group would find the states
    /// the first found, since nothing the developer does runs between two changes of one group; all that can differ
    /// is the key a section is under, which the next observation reads: before the folds are re-made, or at the next
    /// group or the detach when they are still current.
    /// AvaloniaEdit raises <c>UpdateStarted</c> once per group, a bare <c>Replace</c> and an Undo included, since
    /// each opens a group of its own.
    /// </remarks>
    private void OnDocumentChangingForFolding(object? sender, DocumentChangeEventArgs e)
    {
        if (_foldsObservedThisGroup || DataContext is not CodeEditorViewModel vm) return;
        _foldsObservedThisGroup = true;
        ObserveOwnFolds(vm);
    }

    private void OnDocumentUpdateStartedForFolding(object? sender, EventArgs e) => _foldsObservedThisGroup = false;

    /// <summary>True once this edit group's first change has recorded the folds; see <see cref="OnDocumentChangingForFolding"/>.</summary>
    private bool _foldsObservedThisGroup;

    /// <summary>
    /// The caret's offset when a key that steps right went down, while that key is handled, or -1 (#273 task 4.3).
    /// Set by <see cref="OnEditorKeyDown"/>, ahead of the key's own handling, and cleared by
    /// <see cref="OnEditorKeyHandled"/> after it.
    /// </summary>
    /// <remarks>
    /// Its life is the key's and not until the caret next moves, which is what it first was (task 4.3 review): a
    /// step that moves nothing, because something took the key before the text area did, raises no caret move, and
    /// the next landing at the end of a folded run, whatever made it, went past the run as the step would have.
    /// </remarks>
    private int _stepRightFrom = -1;

    /// <summary>
    /// The caret-navigation commands that step to the right, by character or by word, moving the caret or extending
    /// the selection (task 4.3 review).
    /// </summary>
    /// <remarks>
    /// A step is told by the command its key runs and not by the key, because the keymap is the platform's: macOS
    /// binds Cmd+Right to the end of the line and Cmd+Shift+Right to selecting there, End and Shift+End and not steps,
    /// and told by the key, both went past the run from the declaration's end, where End stays put. Alt+Right is a word
    /// step there and nothing on Windows. The box-selection steps are left out: a rectangular selection moves the caret
    /// in virtual space, and none of them was measured against a folded run.
    /// </remarks>
    private static readonly HashSet<System.Windows.Input.ICommand> RightSteps =
    [
        EditingCommands.MoveRightByCharacter, EditingCommands.SelectRightByCharacter,
        EditingCommands.MoveRightByWord, EditingCommands.SelectRightByWord,
    ];

    /// <summary>
    /// True when <paramref name="e"/> is a key the text area's caret navigation runs a step to the right for, as it
    /// would choose: by the first of its key bindings whose gesture the key matches.
    /// </summary>
    private bool StepsRight(KeyEventArgs e)
    {
        foreach (var binding in TextEditor.TextArea.DefaultInputHandler.CaretNavigation.KeyBindings)
        {
            if (binding.Gesture?.Matches(e) == true)
                return binding.Command is { } command && RightSteps.Contains(command);
        }
        return false;
    }

    /// <summary>True while <see cref="KeepCaretOffFoldedRunsEnd"/> is placing the caret itself.</summary>
    /// <remarks>
    /// Defensive (task 4.3 review): the move it guards puts the caret at a run's anchor or at the start of
    /// the line after the run, and neither is ever the end of a run's fold, so the nested call would do nothing anyway.
    /// </remarks>
    private bool _placingCaret;

    /// <summary>
    /// Keeps the caret off the stop after a collapsed run's box, which is inside the run (#273 task 4.3): it goes to
    /// the box's other side, the end of the declaration, or past the run to the next line when a Right key moved it
    /// there from the declaration's end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A collapsed run gives its row two caret stops</b>, before the box and after it, and the second is the end
    /// of the run's last line (MidLineFoldBehaviourTests): where End, a click past the row's end, Up from a longer
    /// line below, Left and Ctrl+Left from the line after the run, and Right and Ctrl+Right from the declaration's end
    /// all put it. There, typing and Enter would be refused for no reason the developer can see, and F9 and the
    /// status bar would name the run's last line, which is not on screen. Moved to the box's first side, every
    /// one of them sees the end of the declaration the developer sees.
    /// </para>
    /// <para>
    /// <b>Except a step to the right from that end</b>, which would otherwise never get past the run: moved back to
    /// where it came from, Right would do nothing at all. The step is told apart by its key's command and not by where
    /// the caret came from, because End and a click land from the declaration's end exactly as Right does, and the
    /// position carries nothing to tell a click from a step. Runs from the caret's own <c>PositionChanged</c>, which
    /// AvaloniaEdit raises while it moves the caret and before it makes a selection from it, so Shift+Right selects to
    /// where the caret is put here.
    /// </para>
    /// <para>
    /// <b>Two of its checks are defensive</b> (task 4.3 review). The caret rests in a folded run's
    /// section only at one of its ends, because the folding manager, whose handler is installed with it and so runs
    /// before this one, unfolds a section the caret moves strictly inside; at the start there is nothing to do. And
    /// a step reaches the end of a folded run only from its anchor: Right from anywhere before it stops short, and a
    /// word step from inside the declaration's last token stops at the anchor, measured. The anchor is compared all
    /// the same, against a keymap whose step does otherwise.
    /// </para>
    /// </remarks>
    private void KeepCaretOffFoldedRunsEnd(object? sender, EventArgs e)
    {
        var stepFrom = _stepRightFrom;
        if (_placingCaret || _foldingManager is null || DataContext is not CodeEditorViewModel vm) return;

        var caret = TextEditor.TextArea.Caret.Offset;
        foreach (var section in _foldingManager.GetFoldingsContaining(caret))
        {
            if (!ReferenceEquals(section.Tag, RunFoldTag) || !section.IsFolded || section.EndOffset != caret) continue;
            var target = section.StartOffset;
            if (stepFrom == section.StartOffset && RunOf(vm.HangingRegionsNow, section) is { } run && run.Region.End > caret)
                target = run.Region.End;
            _placingCaret = true;
            try
            {
                TextEditor.TextArea.Caret.Offset = target;
            }
            finally
            {
                _placingCaret = false;
            }
            return;
        }
    }

    /// <summary>
    /// Asks again now that a server has come up.
    /// </summary>
    /// <remarks>
    /// The request made when this view attached ran before any server had answered <c>initialize</c>, so
    /// the registry had no claimant to ask and returned nothing — and a document nobody types into never
    /// got a second chance (hexide-io/HexIDE#446). Every later transition re-asks too, which is what a
    /// reconnect or a server replaced in configuration needs, and costs one request that the scheduler
    /// below already coalesces.
    /// </remarks>
    private void OnLanguageServerStateChanged()
    {
        _documentLinks?.Refresh();
        ResetSelectionChain();
        ExpandSelection.RaiseCanExecutedChanged();
        ShrinkSelection.RaiseCanExecutedChanged();
        CommandManager.InvalidateRequerySuggested();
        _semanticVersion++;
        if (DataContext is CodeEditorViewModel vm)
        {
            codeLenses?.Dispose();
            codeLenses = new CodeLensDisplay(TextEditor, CodeLensLayer, vm.CreateCodeLensSession(),
                command => vm.RunCodeLensAsync(command).ListenErrors());
            ScheduleFolding(vm);
        }
    }

    // A language's helpers were registered or withdrawn (#5403). This runs in the job the view model posted, so the brackets
    // and greying are read again here, on the UI thread, and never where the registration changed.
    private void OnEditingChanged(object? sender, EventArgs args)
    {
        _bracketDepthColorizer?.Invalidate();
        RefreshConditionalCompilation();
    }

    private void OnAnalysisRefreshed(object? sender, EventArgs args)
    {
        _documentLinks?.Refresh();
        if (DataContext is not CodeEditorViewModel vm) return;
        ++_semanticVersion;
        if (_semanticColorizer is not null) _semanticColorizer.Tokens = [];
        TextEditor.TextArea.TextView.Redraw();
        ScheduleFolding(vm);
    }

    private void ScheduleFolding(CodeEditorViewModel vm)
    {
        ++_inlayRevision;
        _inlayHintRenderer?.SetHints([]);
        _foldCts?.Cancel();
        _foldCts?.Dispose();
        _foldCts = new CancellationTokenSource();
        _ = FoldAfterDelayAsync(vm, _foldCts.Token);
    }

    private async Task FoldAfterDelayAsync(CodeEditorViewModel vm, CancellationToken token)
    {
        try
        {
            await Task.Delay(500, token);
            token.ThrowIfCancellationRequested();
            var session = vm.CreateCodeLensSession();
            if (codeLenses?.Session != session)
            {
                codeLenses?.Dispose();
                codeLenses = new CodeLensDisplay(TextEditor, CodeLensLayer, session,
                    command => vm.RunCodeLensAsync(command).ListenErrors());
            }
            await Task.WhenAll(RequestFoldingsAsync(vm, token), RequestSemanticTokensAsync(vm, token));
        }
        catch (OperationCanceledException) { }
    }

    private async Task RequestSemanticTokensAsync(CodeEditorViewModel vm, CancellationToken token)
    {
        var version = _semanticVersion;
        var colorizer = _semanticColorizer;
        if (colorizer is null) return;
        try
        {
            var result = await vm.Analysis.Tokens(token);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested || version != _semanticVersion
                    || !ReferenceEquals(colorizer, _semanticColorizer) || !ReferenceEquals(DataContext, vm)) return;
                colorizer.Tokens = SemanticTokensColorizer.Decode(vm.Document, result);
                TextEditor.TextArea.TextView.Redraw();
            });
        }
        catch (OperationCanceledException) { }
    }

    private async Task RequestFoldingsAsync(CodeEditorViewModel vm, CancellationToken token)
    {
        var manager = _foldingManager;
        if (manager is null) return;
        _ = RequestInlayHintsAsync(vm, token);
        try
        {
            var ranges = await vm.Analysis.Folds(token);
            if (token.IsCancellationRequested) return;
            var doc = TextEditor.Document;
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested || !ReferenceEquals(manager, _foldingManager)) return;
                ApplyFolds(vm, Vb6FoldingAdapter.FromServer(doc, ranges));
                _stickyScroll?.Refresh();
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Debug("[folding] {ErrorMessage}", ex.Message);
        }
    }

    private void OnInlineValueViewportChanged(object? sender, EventArgs args)
    {
        var view = TextEditor.TextArea.TextView;
        if (_inlineValues is null || !view.VisualLinesValid || view.VisualLines.Count == 0) return;
        var visible = view.VisualLines.Where(line => line.VisualTop + line.Height >= view.ScrollOffset.Y
            && line.VisualTop <= view.ScrollOffset.Y + view.Bounds.Height).ToArray();
        if (visible.Length == 0) return;
        var first = visible[0].FirstDocumentLine;
        var last = visible[^1].LastDocumentLine;
        _inlineValues.SetVisibleRange(new(new(first.LineNumber - 1, 0), new(last.LineNumber - 1, last.Length)));
    }

    private async Task RequestInlayHintsAsync(CodeEditorViewModel vm, CancellationToken token)
    {
        var revision = _inlayRevision;
        var renderer = _inlayHintRenderer;
        try
        {
            var hints = await vm.Analysis.Hints(token);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested || revision != _inlayRevision || !ReferenceEquals(renderer, _inlayHintRenderer) || DataContext != vm) return;
                _inlayHintRenderer?.SetHints(vm.Settings.ShowInlayHints ? hints : []);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Debug("[inlay hints] {ErrorMessage}", ex.Message); }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        var point = e.GetPosition(TextEditor.TextArea.TextView);

        // Ignore sub-pixel jitter — only reset when the pointer moves > 4px
        var dx = Math.Abs(point.X - _lastHoverPoint.X);
        var dy = Math.Abs(point.Y - _lastHoverPoint.Y);
        if (_hoverCts != null && dx < 4 && dy < 4) return;

        _lastHoverPoint = point;
        _hoverCts?.Cancel();
        _hoverCts?.Dispose();
        _hoverCts = new CancellationTokenSource();
        var token = _hoverCts.Token;

        if (ToolTip.GetTip(TextEditor) is not ToolTip) CloseTip();

        // GetPosition expects document coordinates, while pointer events are relative to the viewport.
        var tvPos = TextEditor.TextArea.TextView.GetPosition(point + TextEditor.TextArea.TextView.ScrollOffset);
        if (tvPos is { } hovered)
            _languageFeatures?.Hover?.ConfigurePlacement(new Position(hovered.Line - 1, hovered.Column - 1));
        switch (CurrentRoute(tvPos is not null))
        {
            case HoverRoute.NotOverText:
                return;
            case HoverRoute.ExternalDataTip:
                if (_externalDebugger!.CanEvaluateHover)
                {
                    var word = WordAt(TextEditor.Document.GetOffset(tvPos!.Value.Line, tvPos.Value.Column));
                    if (!string.IsNullOrEmpty(word)) _ = ShowExternalDataTipAsync(word, token);
                }
                return;
            // Break-mode Auto Data Tip: hovering an identifier while the debugger is Paused shows its LIVE value
            // (evaluated against the paused frame), taking precedence over LSP quick-info — VB6's Auto Data Tips.
            case HoverRoute.DataTip:
                _ = ShowDataTipAsync(TextEditor.Document.GetOffset(tvPos!.Value.Line, tvPos.Value.Column), token);
                return;
        }

        var lspPos = new Position(tvPos!.Value.Line - 1, tvPos.Value.Column - 1);
        if (DataContext is not CodeEditorViewModel vm) return;

        // Quick info, or with Auto Quick Info off only a diagnostic at the point: the delay reads the setting itself.
        _ = HoverAfterDelayAsync(vm, lspPos, token);
    }

    /// <summary>Which tip a pointer resting on the text asks for.</summary>
    /// <remarks>
    /// One decision, read by the pointer handler that acts on it and by the automation's <c>hover</c>, which reports it
    /// when no tip opened (#2574). A reply that worked the route out again for itself could disagree with what the editor
    /// did, which is the ambiguity the report exists to remove.
    /// </remarks>
    internal enum HoverRoute
    {
        /// <summary>The point is past the last line, so nothing is asked.</summary>
        NotOverText,

        /// <summary>An external debugger has the program stopped: its evaluate is asked for the word, when it evaluates for hovers.</summary>
        ExternalDataTip,

        /// <summary>The interpreter is paused: the word is evaluated for an Auto Data Tip, and no language server is asked.</summary>
        DataTip,

        /// <summary>The language servers are asked for quick info after the dwell.</summary>
        QuickInfo,

        /// <summary>Auto Quick Info is off, so only a diagnostic at the point can open a tip.</summary>
        QuickInfoOff,
    }

    /// <summary>The route for a point, from what decides it. Pure, so the order of the checks is testable.</summary>
    internal static HoverRoute RouteFor(bool overText, bool externalStop, bool paused, bool autoQuickInfo) =>
        !overText ? HoverRoute.NotOverText
        : externalStop ? HoverRoute.ExternalDataTip
        : paused ? HoverRoute.DataTip
        : autoQuickInfo ? HoverRoute.QuickInfo
        : HoverRoute.QuickInfoOff;

    private HoverRoute CurrentRoute(bool overText) => RouteFor(
        overText,
        _externalDebugger is { Stop: not null, SelectedFrame: not null },
        _debugController is { State: HexIDE.Runtime.Debugging.DebugState.Paused },
        (DataContext as CodeEditorViewModel)?.Settings.AutoQuickInfo ?? SettingsDefaults.AutoQuickInfo);

    /// <summary>What a hover at a point asked for: the route, the 1-based line and column, the word there, and the document's URI.</summary>
    /// <param name="ExternalEvaluates">For <see cref="HoverRoute.ExternalDataTip"/>, whether the debugger evaluates for hovers at all.</param>
    internal readonly record struct HoverRouteAt(
        HoverRoute Route, int? Line, int? Column, string? Word, string? DocumentUri, bool ExternalEvaluates);

    /// <summary>
    /// The route a hover took at <paramref name="point"/> on <paramref name="receiver"/>, or null when the receiver is not
    /// in a code window. For the automation's <c>hover</c> (#2574); call on the UI thread.
    /// </summary>
    internal static HoverRouteAt? RouteUnder(Control receiver, Point point)
    {
        var view = receiver as CodeEditorView
            ?? Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<CodeEditorView>(receiver);
        if (view is null) return null;
        var textView = view.TextEditor.TextArea.TextView;
        if (receiver.TranslatePoint(point, textView) is not { } local) return null;
        var position = textView.GetPosition(local + textView.ScrollOffset);
        var uri = (view.DataContext as CodeEditorViewModel)?.LiveDocumentUri;
        var route = view.CurrentRoute(position is not null);
        if (position is not { } at)
            return new HoverRouteAt(route, null, null, null, uri, false);
        var word = view.WordAt(view.TextEditor.Document.GetOffset(at.Line, at.Column));
        return new HoverRouteAt(route, at.Line, at.Column, string.IsNullOrEmpty(word) ? null : word, uri,
            view._externalDebugger?.CanEvaluateHover == true);
    }

    private async Task ShowExternalDataTipAsync(string word, CancellationToken token)
    {
        try
        {
            await Task.Delay(400, token);
            if (_externalDebugger is not { } debugger || token.IsCancellationRequested) return;
            var value = await debugger.EvaluateHoverAsync(word, token);
            if (token.IsCancellationRequested) return;
            if (value is null) { CloseTip(); return; }
            ToolTip.SetTip(TextEditor, $"{word} = {ValueText.OneLine(value, ValueText.LongestTip)}");
            ToolTip.SetIsOpen(TextEditor, true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Debug("[external datatip] {ErrorMessage}", ex.Message); }
    }

    // Evaluate the hovered identifier against the paused frame and show "identifier = value" as a data tip. Uses the
    // TYPED eval so only a genuine, in-scope value (Ok) produces a tip — a keyword or out-of-scope name yields no
    // tip rather than an error string. No-ops the moment the walk resumes (State re-checked after the delay/eval).
    private async Task ShowDataTipAsync(int offset, CancellationToken token)
    {
        try
        {
            await Task.Delay(400, token);   // match the quick-info dwell so tips don't flicker as the pointer sweeps
            var word = WordAt(offset);
            if (string.IsNullOrEmpty(word) || _debugController is not { State: HexIDE.Runtime.Debugging.DebugState.Paused } dc)
                return;

            var result = await dc.EvaluateWatchAsync(word);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                var tip = token.IsCancellationRequested ? null : DataTipText(word, result);
                if (tip is null)
                {
                    CloseTip();
                    return;
                }
                ToolTip.SetTip(TextEditor, tip);
                ToolTip.SetIsOpen(TextEditor, true);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Debug("[datatip] {ErrorMessage}", ex.Message);
        }
    }

    /// <summary>The data-tip text for a hovered identifier, or <c>null</c> to show NO tip. A tip appears only for a
    /// genuinely resolved, in-scope value (<see cref="HexIDE.Runtime.Debugging.DebugEvalResult.Ok"/>) — a keyword,
    /// an out-of-scope name, or an evaluation error yields no tip rather than an error string in the editor. Pure +
    /// internal so the show/suppress decision is unit-testable without a live view.</summary>
    internal static string? DataTipText(string? word, HexIDE.Runtime.Debugging.DebugEvalResult? result)
        => string.IsNullOrEmpty(word) || result is not { Ok: true } r ? null
            : $"{word} = {ValueText.OneLine(r.Display, ValueText.LongestTip)}";

    /// <summary>Closes the editor's tip and clears its text.</summary>
    /// <remarks>
    /// Clearing matters as much as closing. <c>SetIsOpen(false)</c> leaves <c>ToolTip.Tip</c> attached, so
    /// the control keeps advertising the LAST identifier's value long after that tip has gone — and this
    /// tip is dynamic, rebuilt per hover, unlike the static tips the property is designed for. Anything
    /// that reads the property then attributes the previous word's value to whatever is hovered now: the
    /// `hover` MCP tool reported "declared tip: total = 42" over `Debug.Print`, which is a wrong answer
    /// rather than a missing one. A real pointer can hit the same window, since ToolTipService may show
    /// what is attached before the replacement evaluation returns.
    /// </remarks>
    private void CloseTip()
    {
        ToolTip.SetIsOpen(TextEditor, false);
        ToolTip.SetTip(TextEditor, null);
    }

    private void DismissHover()
    {
        _hoverCts?.Cancel();
        _hoverCts?.Dispose();
        _hoverCts = null;
        CloseTip();
    }

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        // Forgotten, not just cancelled: a pointer coming back to the same point is a new hover, not jitter in the last one,
        // which the move handler took it for, so it opened no tip (#1265 review).
        _hoverCts?.Cancel();
        _hoverCts?.Dispose();
        _hoverCts = null;
        if (ToolTip.GetTip(TextEditor) is ToolTip richTip)
            _ = CloseRichTipAfterExitAsync(richTip);
        else CloseTip();
    }

    private Task CloseRichTipAfterExitAsync(ToolTip tip)
        => _languageFeatures?.Hover?.CloseRichTipAfterExitAsync(tip) ?? Task.CompletedTask;

    public void TriggerQuickInfo()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        var caret = TextEditor.TextArea.Caret.Position;
        var lspPos = new Position(caret.Line - 1, caret.Column - 1);
        _hoverCts?.Cancel();
        _hoverCts?.Dispose();
        _hoverCts = new CancellationTokenSource();
        _ = ShowHoverAsync(vm, lspPos, _hoverCts.Token);
    }

    public void ToggleFold()
    {
        if (_foldingManager is null) return;
        var caret = TextEditor.TextArea.Caret;
        var line = TextEditor.Document.GetLineByNumber(caret.Line);
        FoldingSection? target = null;
        foreach (var section in _foldingManager.AllFoldings)
        {
            if (!(section.StartOffset <= caret.Offset && caret.Offset <= section.EndOffset) &&
                !(line.Offset <= section.StartOffset && section.StartOffset <= line.EndOffset)) continue;
            if (target is null || section.StartOffset > target.StartOffset ||
                (section.StartOffset == target.StartOffset && section.EndOffset < target.EndOffset))
                target = section;
        }
        if (target is null) return;
        if (!target.IsFolded && target.StartOffset < caret.Offset && caret.Offset < target.EndOffset)
            caret.Offset = target.StartOffset;
        target.IsFolded = !target.IsFolded;
    }

    // ── Bookmarks ─────────────────────────────────────────────────────────────

    public void ToggleBookmark()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        vm.ToggleBookmark(TextEditor.TextArea.Caret.Line);
    }

    public void NextBookmark()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        int current = TextEditor.TextArea.Caret.Line - 1;
        var target = vm.BookmarkService.NextBookmark(vm.Identity, current);
        if (target.HasValue)
            JumpToBookmarkLine(target.Value);
    }

    public void PreviousBookmark()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        int current = TextEditor.TextArea.Caret.Line - 1;
        var target = vm.BookmarkService.PreviousBookmark(vm.Identity, current);
        if (target.HasValue)
            JumpToBookmarkLine(target.Value);
    }

    public void ClearAllBookmarks()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        vm.BookmarkService.ClearAll(vm.Identity);
    }

    private void JumpToBookmarkLine(int line)
    {
        int oneBased = line + 1;
        if (oneBased < 1 || oneBased > TextEditor.Document.LineCount) return;
        var docLine = TextEditor.Document.GetLineByNumber(oneBased);
        TextEditor.Select(docLine.Offset, 0);
        TextEditor.ScrollToLine(oneBased);
        TextEditor.Focus();
    }

    private Task HoverAfterDelayAsync(CodeEditorViewModel vm, Position pos, CancellationToken token)
        => _languageFeatures?.Hover?.ShowAfterDelayAsync(pos, token, () => vm.Settings.AutoQuickInfo) ?? Task.CompletedTask;

    private Task ShowHoverAsync(CodeEditorViewModel vm, Position pos, CancellationToken token, bool requestQuickInfo = true)
        => _languageFeatures?.Hover?.ShowAsync(pos, token, requestQuickInfo) ?? Task.CompletedTask;

    protected override Size MeasureOverride(Size availableSize)
    {
        var desiredSize = base.MeasureOverride(availableSize);

        return new Size(Math.Clamp(700, desiredSize.Width, availableSize.Width),
            Math.Clamp(380, desiredSize.Height, availableSize.Height));
    }

    // ── IntelliSense completion ──────────────────────────────────────────────

    private bool _lastPositionTextChanged;
    private bool _completionSpacePending;
    private bool _refusedCompletionSpace;

    private void OnTextEntering(object? sender, TextInputEventArgs e)
    {
        if ((_completionSpacePending || _refusedCompletionSpace) && e.Text == " ")
        {
            _refusedCompletionSpace = false;
            e.Handled = true;
            return;
        }
        _lastPositionTextChanged = false;
        if (e.Text is { Length: > 0 }) ArmTypedEdit();
        if (e.Text is { Length: > 0 })
            DismissHover();

        // Editing while the project is running/paused can't be hot-patched. Let the edit land (VB6 shows it), and
        // pop VB6's reset prompt — OK keeps the edit + resets the project, Cancel reverts it (see ShowResetPromptAsync).
        // Armed, not raised: whether the text lands is decided after this, by the read-only section provider.
        if (e.Text is { Length: > 0 })
            ArmResetPrompt();
        // Over a box selection the editor writes on each of its lines; written here so a fold on them cannot hang it.
        if (e.Text is { } boxed && BoxToWriteOver(TextEditor.TextArea) is { } box)
        {
            WriteOverBox(TextEditor.TextArea, box, boxed);
            e.Handled = true;
            _completionWindow?.Close();
            return;
        }
        if (e.Text is { Length: > 0 })
            StepPastASelectedHeader();
        if (e.Text is { Length: > 0 } && DataContext is CodeEditorViewModel owner
            && EditedSpan() is { } span && !ClipboardEditWouldWrite(paste: true)
            && owner.RefusesTyping(span.Offset, span.Length))
        {
            e.Handled = true;
            _completionWindow?.Close();
            return;
        }
        // Shift+Enter, and any other input that types a line break, at the end of a described line (#273 task 4.5).
        // Taken here because AvaloniaEdit raises this before it writes and writes nothing once it is handled.
        if (e.Text is { } typed && PlaceTypedLineBreakPastRun(typed))
        {
            e.Handled = true;
            _completionWindow?.Close();
            return;
        }
        _languageFeatures?.OnTextEntering(sender, e);
    }

    // The box a letter or a paste goes over: one with text in it, or what a write left of one, which is as wide as nothing and stands on
    // several lines still.
    internal static RectangleSelection? BoxToWriteOver(TextArea area) =>
        area.Selection is RectangleSelection box && (!box.IsEmpty || box.Segments.Skip(1).Any()) ? box : null;

    /// <summary>
    /// Writes <paramref name="text"/> over a box selection as the editor's own typing does, on each of its lines, or each line of a text
    /// of several on one of them.
    /// </summary>
    internal static void WriteOverBox(TextArea area, RectangleSelection box, string text) => WithTheFoldsUnderItsBoxOpen(area, () =>
    {
        // None of the text's lines is meant for a line of the box that isn't written to, or it would be lost there (#8632).
        if (area.ReadOnlySectionProvider is not CodeWindowReadOnlySections { SparesHangingLines: true } sections
            || text.AsSpan().IndexOfAny('\r', '\n') < 0)
        {
            box.ReplaceSelectionWithText(text);
            return;
        }
        var newLine = TextUtilities.GetNewLineFromDocument(area.Document, area.Caret.Line);
        var lines = new Queue<string>(text.ReplaceLineEndings("\n").Split('\n'));
        var placed = new List<string>();
        TextAnchor? lastWritten = null;
        foreach (var line in box.Segments)
        {
            var spared = sections.IsHangingLine(line.StartOffset);
            if (!spared)
            {
                lastWritten = area.Document.CreateAnchor(line.EndOffset);
                lastWritten.MovementType = AnchorMovementType.AfterInsertion;
            }
            if (lines.Count > 0)
                placed.Add(spared ? "" : lines.Dequeue());
        }
        using (area.Document.RunUpdate())
        {
            box.ReplaceSelectionWithText(string.Join(newLine, placed));
            // The lines that are left over go behind the last one, as the editor puts them. It would take the box's last line, which may
            // be one that isn't written to. At the end of a described declaration they go past its attribute lines, as from the caret.
            if (lines.Count > 0 && newLine + string.Join(newLine, lines) is var rest
                && (area.DataContext as CodeEditorViewModel)?.InsertLineBreakPastRun(lastWritten!.Offset, 0, rest) is null)
                area.Document.Insert(lastWritten!.Offset, rest);
        }
    });

    private static IEnumerable<FoldingSection> ClosedFolds(TextArea area) =>
        (area.TextView.GetService(typeof(FoldingManager)) as FoldingManager)?.AllFoldings.Where(f => f.IsFolded) ?? [];

    // The closed folds under a box and below it, for a write by the box itself: that moves the text below, and while the box is
    // rebuilt a fold there still has its old place, which threw (#8598).
    private static IEnumerable<FoldingSection> ClosedFoldsFrom(TextArea area, RectangleSelection box)
    {
        var first = area.Document.GetLineByOffset(box.SurroundingSegment.Offset).Offset;
        return ClosedFolds(area).Where(f => f.EndOffset >= first);
    }

    // There's a closed fold on the box's lines, or one where the change takes the box. Text removed up to the box's lines joins
    // them: a reload replaces everything, and so moves any box onto the folded header. And the box is rebuilt before the folds
    // have moved with the text, so those it passes on the way count as well.
    private static bool MeetsAClosedFold(TextArea area, RectangleSelection box, DocumentChangeEventArgs change)
    {
        var (document, span) = (area.Document, box.SurroundingSegment);
        var (from, to) = (document.GetLineByOffset(span.Offset).Offset, document.GetLineByOffset(span.EndOffset).EndOffset);
        var removedTo = change.Offset + change.RemovalLength;
        if (change.Offset <= to)
        {
            if (removedTo >= from) (from, to) = (Math.Min(from, change.Offset), Math.Max(to, removedTo));
            var moved = change.InsertionLength - change.RemovalLength;
            (from, to) = (from + Math.Min(moved, 0), to + Math.Max(moved, 0));
        }
        var first = document.GetLineByOffset(Math.Max(from, 0)).Offset;
        var last = document.GetLineByOffset(Math.Min(to, document.TextLength)).EndOffset;
        return ClosedFolds(area).Any(f => f.StartOffset <= last && f.EndOffset >= first);
    }

    /// <summary>
    /// Leaves only the caret of a box selection that meets a closed fold, before the text changes under it (#8598).
    /// AvaloniaEdit rebuilds a box after every change, and there that loops for ever or throws, whoever made the change: undo,
    /// the other half of a split window, a new header or a reload. The box's own writing never gets here with a fold closed,
    /// because <see cref="WriteOverBox"/> and <see cref="WithTheFoldsUnderItsBoxOpen"/> open them first.
    /// </summary>
    private void OnDocumentChangingForBox(object? sender, DocumentChangeEventArgs change)
    {
        if (TextEditor.TextArea is { Selection: RectangleSelection box } area && MeetsAClosedFold(area, box, change))
            area.ClearSelection();
    }

    /// <summary>
    /// Runs a write to the lines under a box selection with the closed folds there and below open, and closes them after it. AvaloniaEdit
    /// rebuilds the box as each line changes, which loops for ever in the text view's height tree when a folded section starts on the
    /// box's lines, as a member's Attribute run folded under its declaration does (#1040 review). The box stays, for the next key, over
    /// the lines that show: AvaloniaEdit rebuilt it with the folded ones in it. Without a box it runs the write and nothing else.
    /// </summary>
    /// <remarks>
    /// <b>A box over code leaves a member's Attribute lines alone, those that show too</b> (#8632). The first letter over a column of
    /// <c>Public</c> leaves no declaration, so nothing folds or protects the lines under it, and "Private" would go into them from its
    /// second letter on.
    /// </remarks>
    internal static void WithTheFoldsUnderItsBoxOpen(TextArea area, Action write)
    {
        if (area.Selection is not RectangleSelection box)
        {
            write();
            return;
        }
        var opened = ClosedFoldsFrom(area, box).ToList();
        // Which runs the person has open is written down as a change begins, and by then these are open too.
        var asWished = (area.DataContext as CodeEditorViewModel)?.ExpandedHangingRegions;
        if (area.DataContext is CodeEditorViewModel vm)
            area.FindAncestorOfType<CodeEditorView>()?.ObserveOwnFolds(vm);
        var wished = asWished?.ToHashSet();
        foreach (var fold in opened)
            fold.IsFolded = false;
        var sections = area.ReadOnlySectionProvider as CodeWindowReadOnlySections;
        if (sections is not null)
            sections.SparesHangingLines = box.Segments.Any(line => !sections.IsHangingLine(line.StartOffset));
        try
        {
            write();
        }
        finally
        {
            if (sections is not null)
                sections.SparesHangingLines = false;
            // Nobody but this opened them. One whose declaration the write broke is folded again once there is one.
            asWished?.RemoveWhere(run => !wished!.Contains(run));
            if (opened.Count > 0)
            {
                // A fold the write took away is no longer the manager's to fold.
                var kept = (area.TextView.GetService(typeof(FoldingManager)) as FoldingManager)?.AllFoldings.ToHashSet();
                foreach (var fold in opened.Where(f => kept?.Contains(f) == true))
                    fold.IsFolded = true;
                if (area.Selection is RectangleSelection after)
                {
                    var shown = after.StartSelectionOrSetEndpoint(after.StartPosition, after.EndPosition);
                    // Equal to the one it replaces, by its corners, so setting it alone would change nothing.
                    area.ClearSelection();
                    area.Selection = shown;
                }
            }
        }
    }

    // VB6-faithful Edit-and-Continue affordance: the interpreter can't apply an edit to a running program, so a code
    // edit while running/paused pops VB6's "This action will reset your project" prompt. The edit is NOT cancelled
    // (VB6 lets it appear), and a "Cancel" answer reverts every edit made while the prompt was open.
    //
    // Two steps, because the input handlers run BEFORE anything decides whether the key writes (#273 task 3.13).
    // The read-only section provider refuses typing in the header after TextEntering, and the Enter handler refuses
    // a line break there after this view's KeyDown; asking from the input handlers asked the developer to reset a
    // run for a keystroke that wrote nothing. So input only ARMS the prompt, for as long as that input is being
    // handled, and the prompt opens on the document's own Changing event, which fires only when an edit lands, and
    // before it is applied, which is when the code is captured. A change nobody armed for is the IDE's own: a
    // header refresh, a reload. It never asks, which the code-editor capability requires of a designer change.
    private void ArmResetPrompt()
    {
        ArmTypedEdit();
        if (IsResetPromptOpen || DataContext is not CodeEditorViewModel vm || !vm.IsProjectRunning)
            return;
        _resetPromptArmed = true;
        // Disarmed once this input has been handled. The edit it makes, if it makes one, is applied before then:
        // AvaloniaEdit writes typed text and edit keys synchronously inside the event that delivered them.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _resetPromptArmed = false);
    }

    private bool _typedEditArmed;
    private bool _selectingTypedLine;
    private int _typedEditTicket;

    private IDisposable TrackTypedEdits()
    {
        ArmTypedEdit();
        return new ActionDisposable(() => _typedEditArmed = false);
    }

    private void ArmTypedEdit()
    {
        _typedEditArmed = true;
        var ticket = ++_typedEditTicket;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_typedEditTicket == ticket) _typedEditArmed = false;
        });
    }

    private void OnDocumentChangedForTypedLine(object? sender, DocumentChangeEventArgs e)
    {
        if (!IsActivePane || DataContext is not CodeEditorViewModel vm) return;
        if (_typedEditArmed)
        {
            _lastPositionTextChanged = true;
            vm.AcceptTypedEdit(e.Offset + e.InsertionLength);
        }
    }

    private void CheckTypedLine(CodeEditorViewModel vm) =>
        vm.TypedCaretMoved(TextEditor.CaretOffset, TextEditor.SelectionStart, TextEditor.SelectionLength);

    private void OnRegionOwnershipChanged()
    {
        TextEditor.TextArea.TextView.Redraw();
        if (DataContext is CodeEditorViewModel vm) ScheduleFolding(vm);
    }

    private void OnDocumentChangingForResetPrompt(object? sender, DocumentChangeEventArgs e)
    {
        if (!_resetPromptArmed)
            return;
        // One key can make several changes. Leave the arm set until a change needs the prompt.
        if (CanEditWithoutReset(e.Offset, e.RemovalLength, e.RemovedText.Text, e.InsertedText.Text))
            return;
        _resetPromptArmed = false;
        StartResetPrompt();
    }

    private bool CanEditWithoutReset(int offset, int length, string removed, string inserted) =>
        IsWithinEditableLines(offset, length, out var mayChangeLineCount)
        && (mayChangeLineCount || CodeBufferText.LineBreaks(removed) == CodeBufferText.LineBreaks(inserted));

    private bool IsWithinEditableLines(int offset, int length, out bool mayChangeLineCount)
    {
        var editable = (_splitOwner ?? this)._editableLines;
        mayChangeLineCount = editable?.LineCountMayChange == true;
        return _debugController is { State: DebugState.Paused, CurrentStop.EditableLines: not null }
            && editable is { First.IsDeleted: false, Last.IsDeleted: false } lines
            && offset >= lines.First.Offset && offset + length <= lines.Last.Offset;
    }

    /// <summary>
    /// Opens the prompt now, capturing the code as it stands, which must be before the edit it asks about lands.
    /// </summary>
    private void StartResetPrompt()
    {
        if (IsResetPromptOpen || DataContext is not CodeEditorViewModel vm || !vm.IsProjectRunning || vm.TakesEditsAtCurrentStop)
            return;
        BeginResetPrompt();
        _preEditBody = vm.BufferBody;
        // Kept relative to the code, like the code itself: the header can change length before the answer comes.
        _preEditCaret = TextEditor.CaretOffset - vm.BufferPrefixLength;
        _ = ShowResetPromptAsync(vm);
    }

    private CodeEditorView BeginResetPrompt()
    {
        var owner = _splitOwner ?? this;
        owner._resetPromptOpen = true;
        owner._languageFeatures?.CloseCompletionAndChoices();
        owner._secondPane?._languageFeatures?.CloseCompletionAndChoices();
        return owner;
    }

    private bool TryDeferCompletion(CodeEditorViewModel vm, TextDocument document, IReadOnlyList<CompletionEdit> edits,
        int mainOffset, Key key, Func<int, bool> apply)
    {
        if (IsResetPromptOpen || !vm.IsProjectRunning || vm.TakesEditsAtCurrentStop)
            return false;
        var keyText = key switch { Key.Return => "\n", Key.Space => " ", _ => null };
        var mirrors = CompletionMirrors(edits).ToArray();
        if ((keyText is null || CanEditWithoutReset(mainOffset, 0, "", keyText))
            && !edits.Any(NeedsReset) && !mirrors.Any(NeedsReset))
            return false;

        ApplyCompletionAfterResetAsync(vm, document, key, apply, linked: mirrors.Length > 0).ListenErrors();
        return true;

        bool NeedsReset(CompletionEdit edit) => (edit.Length != 0 || edit.Text.Length != 0 || edit.RemovedText is { Length: > 0 })
            && !CanEditWithoutReset(edit.Offset, edit.Length, edit.RemovedText ?? document.GetText(edit.Offset, edit.Length), edit.Text);
    }

    private IEnumerable<CompletionEdit> CompletionMirrors(IReadOnlyList<CompletionEdit> edits)
    {
        var owner = _splitOwner ?? this;
        // A snippet in either pane still links fields in the shared document. Server links only copy from the active pane.
        var mirrors = CompletionSnippet.CompletionMirrors(owner.TextEditor.TextArea, edits);
        if (owner._secondPane is { } second)
            mirrors = mirrors.Concat(CompletionSnippet.CompletionMirrors(second.TextEditor.TextArea, edits));
        return mirrors.Concat((owner._activePane ?? owner)._linkedEditing?.CompletionMirrors(edits) ?? []);
    }

    private async Task ApplyCompletionAfterResetAsync(CodeEditorViewModel vm, TextDocument document, Key key, Func<int, bool> apply, bool linked)
    {
        var body = vm.BufferBody;
        var version = document.Version;
        var prefix = vm.BufferPrefixLength;
        // OK clears the stop before the edit lands. Keep the definition in sync if that stop was taking code edits.
        var updatesDefinition = vm.WritesCodeThroughAtCurrentStop;
        var owner = BeginResetPrompt();
        // Some input paths deliver the space as a separate TextInput even when KeyDown was handled.
        _completionSpacePending = key == Key.Space;
        try
        {
            var reset = await vm.ConfirmResetWhileRunningAsync(
                TopLevel.GetTopLevel(this) is Window { IsVisible: true, WindowState: not WindowState.Minimized } window ? window : null);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                _completionSpacePending = false;
                if (!reset)
                {
                    owner._languageFeatures?.EndSnippet();
                    owner._secondPane?._languageFeatures?.EndSnippet();
                    return;
                }
                if (DataContext != vm || TextEditor.Document != document || vm.BufferBody != body)
                    return;
                // A header refresh ends the links between fields. The person agreed to all of them changing, not to one of them.
                if (linked && document.Version.CompareAge(version) != 0)
                    return;

                using var input = TrackTypedEdits();
                // Only the header can move the accepted ranges. Keep the popup gate held through the write (#7678),
                // so a snippet starts its fields without showing a choice picker over the reset.
                if (!apply(vm.BufferPrefixLength - prefix))
                    return;
                var area = TextEditor.TextArea;
                if (key == Key.Return)
                    area.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Return });
                else if (key == Key.Space)
                    area.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = " " });
                if (updatesDefinition)
                    vm.FlushCodeToDefinition(onlyWhereAhead: true);
            });
        }
        finally
        {
            _completionSpacePending = false;
            owner._resetPromptOpen = false;
        }
    }

    /// <summary>
    /// Opens the prompt before a paste or a cut, when it would write anything.
    /// </summary>
    /// <remarks>
    /// These two cannot be armed like the other edits: they read or write the clipboard, which is asynchronous,
    /// so the edit lands after the command that asked for it has returned and the arm is gone. So whether they
    /// will write is decided before they run, by the same section provider AvaloniaEdit will consult. Measured
    /// before this existed: a paste into code while a run was paused landed with no prompt at all, by every
    /// route, because the command binding took the key before the handler that asked.
    /// </remarks>
    private void AskBeforeClipboardEdit(bool paste)
    {
        if (paste)
            StepPastASelectedHeader();
        ArmTypedEdit();
        if (!ClipboardEditWouldWrite(paste))
            return;

        var area = TextEditor.TextArea;
        var selection = area.Selection.SurroundingSegment;
        var wholeLine = !paste && selection is not { Length: > 0 }
            ? area.Document.GetLineByOffset(area.Caret.Offset)
            : null;
        var offset = wholeLine?.Offset ?? selection?.Offset ?? area.Caret.Offset;
        var length = wholeLine?.TotalLength ?? selection?.Length ?? 0;
        if (IsWithinEditableLines(offset, length, out var mayChangeLineCount)
            && (mayChangeLineCount
                || !paste && CodeBufferText.LineBreaks(area.Document.GetText(offset, length)) == 0))
            return;
        StartResetPrompt();
    }

    /// <summary>
    /// Whether a paste or a cut about to run would write anything, judged by the section provider that will
    /// judge it. A cut with nothing selected takes the caret's whole line.
    /// </summary>
    private bool ClipboardEditWouldWrite(bool paste)
    {
        var area = TextEditor.TextArea;
        var provider = area.ReadOnlySectionProvider;
        var selection = area.Selection.SurroundingSegment;
        if (paste && selection is not { Length: > 0 })
            return provider.CanInsert(area.Caret.Offset);

        ISegment span = selection is { Length: > 0 }
            ? selection
            : area.Document.GetLineByOffset(area.Caret.Offset);
        return provider.GetDeletableSegments(span).Any();
    }

    private async Task ShowResetPromptAsync(CodeEditorViewModel vm)
    {
        var owner = _splitOwner ?? this;
        var anchors = owner._editableLines;
        var range = anchors is { First.IsDeleted: false, Last.IsDeleted: false } lines
            ? new EditableLineRange(lines.First.Line, lines.Last.Line, lines.LineCountMayChange)
            : (EditableLineRange?)null;
        try
        {
            // Over a minimized window, an owned window does not show, and the prompt could not be answered.
            var reset = await vm.ConfirmResetWhileRunningAsync(
                TopLevel.GetTopLevel(this) is Window { IsVisible: true, WindowState: not WindowState.Minimized } window ? window : null);
            // Cancel → undo every edit made since the prompt opened, back to the pre-edit code. OK → keep the edit
            // (the run reset was already requested), matching VB6. The code alone goes back, never the whole
            // buffer: the header may have been rewritten while the prompt was open (see RevertBodyTo).
            if (!reset && _preEditBody is { } body)
            {
                // A snippet's linked fields would answer the revert by rewriting the code it restores (#7678). It may have been
                // in use before the prompt, in either pane, or have started with the edit that opened it. After an OK the edit
                // stands, so the snippet does too.
                owner._languageFeatures?.EndSnippet();
                owner._secondPane?._languageFeatures?.EndSnippet();
                vm.RevertBodyTo(body);
                if (owner._editableLines == anchors && range is not null)
                    owner.TrackEditableLines(range);
                TextEditor.CaretOffset = System.Math.Clamp(
                    vm.BufferPrefixLength + _preEditCaret, 0, TextEditor.Document.TextLength);
            }
        }
        finally
        {
            owner._resetPromptOpen = false;
            _preEditBody = null;
        }
    }

    // Follow the library's editing keys; an arm costs nothing unless a document change lands.
    // Clipboard keys have their asynchronous path below. Undo/Redo remain unmeasured (#710).
    private bool IsDocumentEditKey(KeyEventArgs e)
    {
        // AvaloniaEdit handles Tab in the text area's key-down handler.
        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None)
            return true;

        foreach (var binding in TextEditor.TextArea.DefaultInputHandler.Editing.KeyBindings)
        {
            if (binding.Gesture?.Matches(e) == true)
                return binding.Command != AvaloniaEdit.ApplicationCommands.Undo
                    && binding.Command != AvaloniaEdit.ApplicationCommands.Redo;
        }
        return AvaloniaEditCommands.DeleteLine.Gesture?.Matches(e) == true
            || AvaloniaEditCommands.IndentSelection.Gesture?.Matches(e) == true;
    }

    /// <summary>
    /// True when <paramref name="e"/> is the text area's own Paste, false when it is its own Cut, and null for any
    /// other key: by the first of its editing bindings the key matches, as <see cref="DeletesTheSelection"/> tells
    /// a deletion.
    /// </summary>
    /// <remarks>
    /// The platform places these keys, Ctrl+V and Ctrl+X on Windows and Linux and Cmd on macOS. This used to match
    /// Ctrl alone, so on macOS a paste or a cut by the library's own key wrote into a running program's code with no
    /// prompt: CI's macOS run found it, in <c>ResetPromptTests</c> (#273).
    /// </remarks>
    private bool? ClipboardEditOf(KeyEventArgs e)
    {
        foreach (var binding in TextEditor.TextArea.DefaultInputHandler.Editing.KeyBindings)
        {
            if (binding.Gesture?.Matches(e) != true)
                continue;
            if (binding.Command == AvaloniaEdit.ApplicationCommands.Paste)
                return true;
            return binding.Command == AvaloniaEdit.ApplicationCommands.Cut ? false : null;
        }
        return null;
    }

    private void OnTextEntered(object? sender, TextInputEventArgs e)
    {
        _typedEditArmed = false;
        if (e.Text is not { Length: > 0 }) return;
        if (_lastPositionTextChanged && DataContext is CodeEditorViewModel edited) edited.LastPositionTextEntered(e.Text);
        if (DataContext is CodeEditorViewModel owner && owner.SupportsOnTypeFormatting(e.Text))
            PendingOnTypeFormatting = FormatTypedCharacterAsync(owner, e.Text);
        _languageFeatures?.OnTextEntered(sender, e);
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        _refusedCompletionSpace = false;
        if ((AvaloniaEditCommands.DeleteLine.Gesture?.Matches(e) == true && RefuseProtectedLineDeletion())
            || (e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift && RefuseProtectedIndent()))
        {
            e.Handled = true;
            return;
        }
        _selectingTypedLine = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        // Ahead of AvaloniaEdit's own handling, which moves the caret: a step to the right from the end of a
        // declaration whose run is folded goes past the run, where End or a click landing on the same stop do not
        // (KeepCaretOffFoldedRunsEnd, #273 task 4.3). A step is a key the caret navigation steps right for, whatever
        // key the platform puts it on, and it lasts until OnEditorKeyHandled, after the key has been handled.
        _stepRightFrom = StepsRight(e) ? TextEditor.CaretOffset : -1;

        // Editing while the project is running/paused → VB6 reset prompt (see ArmResetPrompt). Covers the
        // library editing keys that reach the text area; printable chars go via
        // OnTextEntering, and Delete, Paste and Cut via the commands their keys are bound to.
        // The edit is allowed to proceed (VB6 lets it land); Cancel reverts it, OK keeps it + resets the project.
        // The keymap's Paste and Cut keys normally never get here, because the code window's command bindings take
        // them; this is for a key the keymap leaves on AvaloniaEdit's own Paste or Cut, wherever the platform puts it.
        if (ClipboardEditOf(e) is { } paste)
            AskBeforeClipboardEdit(paste);
        else if (IsDocumentEditKey(e))
            ArmResetPrompt();
        // A key that deletes the selection, ahead of the library that deletes it: a deletion of a described line
        // takes the line's attribute run with it (#273 task 4.5a). Delete itself is the Delete command's, which does
        // the same. Ctrl+D, the library's Delete Line, is taken over only when it would leave a run behind.
        if (DeletesTheSelection(e))
            WidenSelectionForDeletion(wholeLineWhenEmpty: false);
        else if (AvaloniaEditCommands.DeleteLine.Gesture?.Matches(e) == true && DeleteLinesWithTheirRuns())
        {
            e.Handled = true;
            return;
        }
        _languageFeatures?.OnKeyDown(sender, e);
        if (e.Handled) return;
        // Backspace and the like delete on each line of a box, also of one that a write has left without width (#8632).
        if (TextEditor.TextArea.Selection is RectangleSelection && DeletionOf(e) is { } deletion)
        {
            WithTheFoldsUnderItsBoxOpen(TextEditor.TextArea, () => deletion.Execute(null, TextEditor.TextArea));
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Return && e.KeyModifiers == KeyModifiers.None)
            StepPastASelectedHeader();
        if (e.Key == Key.Return && e.KeyModifiers == KeyModifiers.None
            && DataContext is CodeEditorViewModel owner && owner.SupportsOnTypeFormatting("\n"))
        {
            e.Handled = true;
            var (offset, length) = EditedSpan() ?? (TextEditor.CaretOffset, 0);
            if (owner.RefusesTyping(offset, length)) return;
            var doc = TextEditor.Document;
            var line = doc.GetLineByOffset(offset);
            var indent = VbAutoCloseProvider.GetIndentation(doc.GetText(line.Offset, line.Length));
            var newline = DocumentNewLines.Of(doc.Text);
            string? fallbackIndent = null;
            var before = doc.Version;
            using (doc.RunUpdate())
            {
                if (TextEditor.TextArea.Selection is RectangleSelection { IsEmpty: false } box)
                {
                    WriteOverBox(TextEditor.TextArea, box, string.Empty);
                    TextEditor.TextArea.ClearSelection();
                    (offset, length) = EditedSpan() ?? (TextEditor.CaretOffset, 0);
                }
                fallbackIndent = EnterFallbackIndent(owner, offset, length);
                if (owner.InsertLineBreakPastRun(offset, length, "\n" + indent) is { } placed)
                {
                    TextEditor.TextArea.ClearSelection();
                    TextEditor.CaretOffset = placed.End;
                }
                else
                {
                    TextEditor.TextArea.Selection.ReplaceSelectionWithText(newline + indent);
                }
            }
            if (!ReferenceEquals(before, doc.Version))
                PendingOnTypeFormatting = FormatTypedCharacterAsync(owner, "\n", fallbackIndent);
            return;
        }
        // Enter = auto-close block + auto-indent
        if (e.Key == Key.Return && e.KeyModifiers == KeyModifiers.None)
        {
            // Over a selection, Enter writes over it, as typing does and as Shift+Enter did (#1040): the selection goes,
            // and the line break goes where it was, as one change. Typing is not a deletion, so a described line's run is
            // not taken with it. A selection reaching a region only the IDE may change takes nothing, as typing there does.
            var newline = DocumentNewLines.Of(TextEditor.Document.Text);
            using (TextEditor.Document.RunUpdate())
            {
                var removed = false;
                // A box's text goes first, each line's as the read-only sections allow, and Enter is then the caret's.
                // The editor's own would write the line break over the box as a paste of two lines, one to a line.
                if (TextEditor.TextArea.Selection is RectangleSelection { IsEmpty: false } box)
                {
                    WriteOverBox(TextEditor.TextArea, box, string.Empty);
                    TextEditor.TextArea.ClearSelection();
                    removed = true;
                }
                if (EditedSpan() is var (offset, length) && length > 0)
                {
                    var vm = DataContext as CodeEditorViewModel;
                    if (vm is not null && vm.RefusesTyping(offset, length))
                    {
                        e.Handled = true;
                        return;
                    }
                    // At the end of a described line the break goes after the run, as Shift+Enter's does: placed with
                    // the span it replaces in hand, since taking the selection first would leave the run under nothing.
                    // A selection within one line that leaves code before it leaves the line its run hangs from, so it
                    // goes first and Enter is then the caret's, re-casing the line and closing its block as at its end.
                    var line = TextEditor.Document.GetLineByOffset(offset);
                    var keepsLine = offset + length <= line.EndOffset
                                    && !string.IsNullOrWhiteSpace(TextEditor.Document.GetText(line.Offset, offset - line.Offset));
                    var indent = VbAutoCloseProvider.GetIndentation(TextEditor.Document.GetText(line.Offset, line.Length));
                    if (!keepsLine && vm?.InsertLineBreakPastRun(offset, length, "\n" + indent) is { } placed)
                    {
                        // The replaced text's selection would otherwise carry over onto the line break.
                        TextEditor.TextArea.ClearSelection();
                        TextEditor.TextArea.Caret.Offset = placed.End;
                        e.Handled = true;
                        return;
                    }
                    TextEditor.TextArea.Selection.ReplaceSelectionWithText(string.Empty);
                    removed = true;
                }
                if (HandleEnterAutoClose(newline))
                    e.Handled = true;
                else if (removed)
                {
                    // Auto-close failed: the line break still goes in this change, not as the editor's second one.
                    TextEditor.Document.Insert(TextEditor.CaretOffset, newline);
                    e.Handled = true;
                }
            }
        }
    }

    private void OnEditorKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space)
            _refusedCompletionSpace = false;
    }

    private string EnterFallbackIndent(CodeEditorViewModel vm, int offset, int length)
    {
        var doc = TextEditor.Document;
        var line = doc.GetLineByOffset(offset);
        var endLine = doc.GetLineByOffset(offset + length);
        var prefix = doc.GetText(line.Offset, offset - line.Offset);
        var suffix = doc.GetText(offset + length, endLine.EndOffset - offset - length);
        var text = prefix + suffix;
        var indent = VbAutoCloseProvider.GetIndentation(text);
        var run = vm.ReadOnlySections.RunHangingFrom(offset);
        if (!string.IsNullOrWhiteSpace(suffix)
            || (run is null && VbAutoCloseProvider.IsContinuationLine(text))) return indent;

        var lastLine = run is null ? endLine.LineNumber : doc.GetLineByOffset(run.LastContentEnd).LineNumber;
        return UnclosedBlock(doc, line.LineNumber, run, lastLine, text).Closer is not null
            ? VbAutoCloseProvider.GetBodyIndent(indent, TextEditor.Options.IndentationSize) : indent;
    }

    /// <summary>
    /// The first line of the logical line that ends on <paramref name="lineNumber"/>, and the closer that logical line
    /// opens when nothing past <paramref name="lastLine"/> supplies it (null when it opens no block or its closer is
    /// there). Plain Enter's rule; the on-type fallback (#4057) asks this same method, so the two cannot drift.
    /// <paramref name="lineText"/>, when given, stands in for line <paramref name="lineNumber"/>'s own text.
    /// </summary>
    private static (int StartLine, string? Closer) UnclosedBlock(TextDocument doc, int lineNumber, HangingRegion? run,
        int lastLine, string? lineText = null)
    {
        // The first physical line of the logical line (for continuations).
        var startLine = run is null ? lineNumber : doc.GetLineByOffset(run.LineStart).LineNumber;
        if (run is null)
            while (startLine > 1)
            {
                var previous = doc.GetLineByNumber(startLine - 1);
                if (!VbAutoCloseProvider.IsContinuationLine(doc.GetText(previous.Offset, previous.Length))) break;
                startLine--;
            }

        // Nothing above its first line is offered, so for a described line the looser rule cannot walk back past
        // where 4.1's reader starts it.
        var logicalLine = VbAutoCloseProvider.AssembleLogicalLine(index =>
        {
            if (index + 1 < startLine) return string.Empty;
            if (index + 1 == lineNumber && lineText is not null) return lineText;
            var physical = doc.GetLineByNumber(index + 1); // index is 0-based, the document 1-based
            return doc.GetText(physical.Offset, physical.Length);
        }, lineNumber - 1);

        var closer = VbAutoCloseProvider.GetClosingStatement(logicalLine);
        Log.Debug("[auto-close] Logical line: '{LogicalLine}', closer: {Closer}", logicalLine, closer ?? "(null)");
        string Physical(int index)
        {
            var line = doc.GetLineByNumber(index + 1);
            return doc.GetText(line.Offset, line.Length);
        }
        var open = closer is not null && (MatchingCloser(doc, lastLine, closer) is not { } match
            || VbAutoCloseProvider.ClosesABlockAround(closer, Physical, doc.LineCount, startLine - 1, match - 1));
        return (startLine, open ? closer : null);
    }

    private async Task FormatTypedCharacterAsync(CodeEditorViewModel vm, string trigger, string? fallbackIndent = null)
    {
        var generation = ++_onTypeGeneration;
        var doc = TextEditor.Document;
        var version = doc.Version;
        var uri = vm.LiveDocumentUri;
        var location = doc.GetLocation(TextEditor.CaretOffset);
        // TextEntered can run inside AvaloniaEdit's update. Let that typing group close before continuing it.
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
        if (generation != _onTypeGeneration || !ReferenceEquals(version, doc.Version)) return;
        var group = doc.UndoStack.LastGroupDescriptor;
        try
        {
            var edits = await vm.RequestOnTypeFormattingAsync(new Position(location.Line - 1, location.Column - 1), trigger);
            if (generation != _onTypeGeneration || DataContext != vm || TextEditor.Document != doc
                || vm.LiveDocumentUri != uri || !ReferenceEquals(version, doc.Version)
                || !doc.UndoStack.CanUndo || !ReferenceEquals(group, doc.UndoStack.LastGroupDescriptor)) return;

            if (edits is null && trigger == "\n" && fallbackIndent is not null)
            {
                var line = doc.GetLineByNumber(location.Line);
                if (doc.GetText(line.Offset, location.Column - 1) == fallbackIndent) return;
                edits = [new TextEdit(new(new(location.Line - 1, 0),
                    new(location.Line - 1, location.Column - 1)), fallbackIndent)];
            }
            if (edits is not { Length: > 0 }) return;

            // No group spans an await: typing, undo and unrelated edits stay usable while the server answers.
            doc.UndoStack.StartContinuedUndoGroup();
            try
            {
                TextEditor.CaretOffset = vm.ApplyOnTypeFormatting(edits, TextEditor.CaretOffset);
            }
            finally
            {
                doc.UndoStack.EndUndoGroup();
            }
        }
        catch (Exception ex)
        {
            Log.Debug("[onTypeFormatting] {ErrorMessage}", ex.Message);
        }
    }

    /// <summary>
    /// Ends the step <see cref="OnEditorKeyDown"/> noted, once the key has been handled, whoever handled it (#273 task
    /// 4.3 review).
    /// </summary>
    private void OnEditorKeyHandled(object? sender, KeyEventArgs e)
    {
        _stepRightFrom = -1;
        _typedEditArmed = false;
        _selectingTypedLine = false;
        if (DataContext is CodeEditorViewModel owner) CheckTypedLine(owner);
        if (e.Key == Key.Insert && DataContext is CodeEditorViewModel vm)
            vm.StatusBar.InsertMode = !TextEditor.TextArea.OverstrikeMode;
    }

    /// <summary>
    /// Handles Enter key press: if the current logical line is a VB6 block opener,
    /// inserts the closing statement and positions the cursor between them.
    /// Otherwise, inserts a newline with auto-indent (matching current line).
    /// </summary>
    /// <returns>True if the event was handled.</returns>
    /// <remarks>
    /// <b>At the end of a described line the line break goes after the run</b> (#273 task 4.5), as a line of its own
    /// in the document's newline, and the closer is looked for past the run, all as one undo step with the
    /// declaration's re-casing. Put at the caret, the line break would leave the run hanging from an empty line,
    /// describing nothing. The declaration is read as 4.1's reader reads it, from <see cref="HangingRegion.LineStart"/>:
    /// its continuation rule, an underscore after whitespace, and not <see cref="VbAutoCloseProvider.IsContinuationLine"/>'s
    /// looser one, which would take a declaration ending in a name like <c>Total_</c> for one continuing into the run,
    /// and break the line at the caret.
    /// </remarks>
    private bool HandleEnterAutoClose(string newline)
    {
        try
        {
            var doc = TextEditor.Document;
            var caret = TextEditor.TextArea.Caret;
            var caretOffset = caret.Offset;

            // Enter inside the header or a member's attribute lines writes nothing (#273 task 3.9), and nor
            // does Enter anywhere in a file held read-only as a whole, whose banner says typing is refused. It
            // is taken here, ahead of AvaloniaEdit's own Enter, so no read-only section provider would ever see
            // it; and there is no "after the region" a line break could sensibly go to instead.
            var vm = DataContext as CodeEditorViewModel;
            if (vm is not null && vm.RefusesTyping(caretOffset, 0))
                return true;

            // The run hanging from the line the caret ends, when it ends one, with only whitespace after the caret.
            var run = vm?.ReadOnlySections.RunHangingFrom(caretOffset);

            var currentLineNumber = doc.GetLineByOffset(caretOffset).LineNumber;
            var currentDocLine = doc.GetLineByNumber(currentLineNumber);
            var currentLineText = doc.GetText(currentDocLine.Offset, currentDocLine.Length);

            Log.Debug("[auto-close] Line {LineNumber}: '{LineText}', caretOffset={Offset}, lineEnd={EndOffset}",
                currentLineNumber, currentLineText, caretOffset, currentDocLine.EndOffset);

            // A comment's remaining text follows the run, with ordinary mid-line indentation and no closer (#1037).
            if (vm is not null && run is not null && caretOffset < run.Anchor
                && vm.ReadOnlySections.CommentStart(run) < run.Anchor
                && vm.InsertLineBreakPastRun(caretOffset, 0,
                    "\n" + VbAutoCloseProvider.GetIndentation(currentLineText)) is { } commentSplit)
            {
                caret.Offset = commentSplit.End;
                return true;
            }

            // If caret is not at end of line content (ignoring trailing whitespace),
            // just do basic auto-indent — don't auto-close mid-line
            var textAfterCaret = doc.GetText(caretOffset, currentDocLine.EndOffset - caretOffset);
            if (textAfterCaret.Trim().Length > 0)
            {
                Log.Debug("[auto-close] Caret not at end of line, text after: '{TextAfter}'", textAfterCaret);
                InsertNewlineWithIndent(doc, caretOffset, currentLineText, newline);
                return true;
            }

            // If the line ends with _ (continuation), just auto-indent (no case-correct yet). Never a described
            // line: the reader ended its logical line there, or no run would hang from it.
            if (run is null && VbAutoCloseProvider.IsContinuationLine(currentLineText))
            {
                Log.Debug("[auto-close] Continuation line, auto-indent only");
                InsertNewlineWithIndent(doc, caretOffset, currentLineText, newline);
                return true;
            }

            // A run is folded into the line it describes as the developer sees it, so the closer is looked for after it.
            var lastLineBefore = run is null ? currentLineNumber : doc.GetLineByOffset(run.LastContentEnd).LineNumber;
            var (startLineNumber, closer) = UnclosedBlock(doc, currentLineNumber, run, lastLineBefore);

            // Keyword-normalize the committed physical lines + insert closer (single undo)
            doc.BeginUpdate();
            try
            {
                // 1. Case-correct all physical lines of the committed logical line
                var offsetAdjustment = 0;
                for (var lineNum = startLineNumber; lineNum <= currentLineNumber; lineNum++)
                {
                    var dl = doc.GetLineByNumber(lineNum);
                    // A committed line inside a region keeps its casing: re-casing it is a rewrite of text
                    // only the IDE may change, and the insert rule does not cover rewriting a line.
                    if (vm is not null && vm.IsReadOnlyRegion(dl.Offset, dl.Length))
                        continue;
                    var lineText = doc.GetText(dl.Offset, dl.Length);
                    var normalized = VbKeywordNormalizer.NormalizeLine(lineText);
                    if (normalized is not null)
                    {
                        doc.Replace(dl.Offset, dl.Length, normalized);
                        offsetAdjustment += normalized.Length - lineText.Length;
                    }
                }

                // Recalculate caret offset after normalization (line lengths may change)
                var adjustedCaretOffset = caretOffset + offsetAdjustment;

                var updatedLine = doc.GetLineByNumber(currentLineNumber);
                var updatedLineText = doc.GetText(updatedLine.Offset, updatedLine.Length);
                var indent = VbAutoCloseProvider.GetIndentation(updatedLineText);

                // The developer closed the block by hand, as VB6 has them do, so the line HexIDE added for it goes (#8408).
                var closed = run is null && vm is not null ? BlocksClosedBy(vm, updatedLine) : null;
                while (closed is { } by && AddedCloserBelow(vm!, updatedLine, by.Closer, by.Openers) is { } added)
                {
                    var place = VbAutoCloseProvider.GetIndentation(doc.GetText(added.Offset, added.Length));
                    doc.Remove(updatedLine.EndOffset, added.EndOffset - updatedLine.EndOffset);
                    doc.Replace(updatedLine.Offset, indent.Length, place);
                    adjustedCaretOffset += place.Length - indent.Length;
                    indent = place;
                }
                var bodyIndent = VbAutoCloseProvider.GetBodyIndent(indent, TextEditor.Options.IndentationSize);
                var addCloser = closer is not null;
                var insertText = addCloser ? newline + bodyIndent + newline + indent + closer : newline + indent;

                // After the run: the provider places it, writing each line break as the described line's own. The
                // caret goes to the end of the new line, or to the body line between the declaration and the closer.
                if (run is not null && vm?.InsertLineBreakPastRun(adjustedCaretOffset, 0, insertText) is { } placed)
                {
                    var lineBreak = placed.Tail.StartsWith("\r\n", StringComparison.Ordinal) ? 2 : 1;
                    caret.Offset = addCloser ? placed.TailStart + lineBreak + bodyIndent.Length : placed.End;
                    if (addCloser) vm.ClosersAdded[doc.GetLineByOffset(placed.End)] = updatedLine;
                    return true;
                }

                if (!addCloser)
                {
                    // No closer to insert — just newline + auto-indent
                    doc.Insert(adjustedCaretOffset, insertText);
                    caret.Offset = adjustedCaretOffset + insertText.Length;
                }
                else
                {
                    // Insert closer
                    Log.Debug("[auto-close] Inserting closer: indent='{Indent}', insertText='{InsertText}'",
                        indent, insertText.Replace("\n", "\\n"));

                    doc.Insert(adjustedCaretOffset, insertText);
                    caret.Offset = adjustedCaretOffset + newline.Length + bodyIndent.Length;
                    if (vm is not null) vm.ClosersAdded[doc.GetLineByOffset(adjustedCaretOffset + insertText.Length)] = updatedLine;
                }
            }
            finally
            {
                doc.EndUpdate();
            }

            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[auto-close] Error in HandleEnterAutoClose");
            return false;
        }
    }

    /// <summary>
    /// The lines that open the blocks <paramref name="typed"/> closes, and what closes each. Null where it closes none, and where HexIDE
    /// added it: Enter on that one closes nothing by hand.
    /// </summary>
    private static (string Closer, DocumentLine[] Openers)? BlocksClosedBy(CodeEditorViewModel vm, DocumentLine typed)
    {
        foreach (var gone in vm.ClosersAdded.Keys.Where(line => line.IsDeleted).ToArray())
            vm.ClosersAdded.Remove(gone);
        if (vm.ClosersAdded.Count == 0 || vm.ClosersAdded.ContainsKey(typed))
            return null;
        var doc = vm.Document;
        string Line(int index)
        {
            var line = doc.GetLineByNumber(index + 1);
            return doc.GetText(line.Offset, line.Length);
        }
        return VbAutoCloseProvider.OpenersClosedBy(Line, typed.LineNumber - 1) is { } closed
            ? (closed.Closer, [.. closed.Openers.Select(index => doc.GetLineByNumber(index + 1))]) : null;
    }

    /// <summary>
    /// The line below <paramref name="typed"/>, where HexIDE added it for one of <paramref name="openers"/>, and it's still just
    /// <paramref name="closer"/>.
    /// </summary>
    private static DocumentLine? AddedCloserBelow(CodeEditorViewModel vm, DocumentLine typed, string closer, DocumentLine[] openers) =>
        typed.NextLine is { } below && vm.ClosersAdded.TryGetValue(below, out var opener) && openers.Contains(opener)
            && vm.Document.GetText(below.Offset, below.Length).Trim() == closer ? below : null;

    private void InsertNewlineWithIndent(TextDocument doc, int caretOffset, string currentLineText, string newline)
    {
        var indent = VbAutoCloseProvider.GetIndentation(currentLineText);
        var insertText = newline + indent;
        doc.Insert(caretOffset, insertText);
        TextEditor.TextArea.Caret.Offset = caretOffset + insertText.Length;
    }

    /// <summary>
    /// Looks past the body for a closer, counting nested blocks of the same kind, and gives its line.
    /// A different procedure cannot supply the missing closer.
    /// </summary>
    private static int? MatchingCloser(TextDocument doc, int currentLineNumber, string closer)
    {
        string CodeOn(DocumentLine line)
        {
            var text = doc.GetText(line.Offset, line.Length);
            return text[..ReadOnlyRegions.CommentStartOn(text, 0, text.Length)];
        }

        var closingPattern = new Regex(@"^\s*" + Regex.Escape(closer).Replace("\\ ", @"\s+") + @"\b",
            RegexOptions.IgnoreCase);
        var procedureEnd = new Regex(@"^\s*End\s+(Sub|Function|Property)\b", RegexOptions.IgnoreCase);
        var insideProcedure = false;
        for (var i = currentLineNumber; i > 0; i--)
        {
            var line = doc.GetLineByNumber(i);
            var text = CodeOn(line);
            if (procedureEnd.IsMatch(text))
                break;
            if (VbAutoCloseProvider.GetClosingStatement(text) is "End Sub" or "End Function" or "End Property")
            {
                insideProcedure = true;
                break;
            }
        }

        var depth = 1;
        for (var i = currentLineNumber + 1; i <= doc.LineCount; i++)
        {
            var line = doc.GetLineByNumber(i);
            var text = CodeOn(line);
            while (VbAutoCloseProvider.IsContinuationLine(text) && i < doc.LineCount)
            {
                line = doc.GetLineByNumber(++i);
                text = text.TrimEnd()[..^1] + " " + CodeOn(line).TrimStart();
            }

            if (closingPattern.IsMatch(text))
            {
                if (--depth == 0)
                    return i;
                continue;
            }

            var nestedCloser = VbAutoCloseProvider.GetClosingStatement(text);
            if ((insideProcedure || closer != "#End If")
                && (nestedCloser is "End Sub" or "End Function" or "End Property" || procedureEnd.IsMatch(text)))
                return null;
            if (nestedCloser == closer)
                depth++;
        }
        return null;
    }

    // ── A member's run follows its line (#273 tasks 4.5 and 4.5a) ─────────────────────────────────────────

    /// <summary>
    /// The selection, or the caret as an empty one: where an edit made with the keyboard starts and how much it
    /// replaces. Null for a rectangular selection, which the library writes line by line and these rules leave to it, but
    /// what a write leaves of one on a single line is the caret.
    /// </summary>
    private (int Offset, int Length)? EditedSpan()
    {
        var area = TextEditor.TextArea;
        if (BoxToWriteOver(area) is not null)
            return null;
        if (area.Selection.IsEmpty)
            return (area.Caret.Offset, 0);
        var selected = area.Selection.SurroundingSegment;
        return (selected.Offset, selected.Length);
    }

    private bool CutAroundReadOnlyText()
    {
        var area = TextEditor.TextArea;
        if (area.Selection.IsEmpty) return false;
        var selected = area.Selection.Segments.ToArray();
        var text = string.Concat(selected.SelectMany(area.ReadOnlySectionProvider.GetDeletableSegments)
            .Select(area.Document.GetText));
        if (text.Length == selected.Sum(segment => segment.Length)) return false;

        // The library copies the whole selection before carving the deletion around protected text (#3892).
        if (text.Length == 0)
        {
            if (DataContext is CodeEditorViewModel vm && area.Selection.SurroundingSegment is { } span)
                vm.RefusesTyping(span.Offset, span.Length);
        }
        else if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            _ = clipboard.SetTextAsync(text);
            TextEditor.Delete();
        }
        return true;
    }

    /// <summary>
    /// Widens the selection over the attribute run of every described line whose whole text deleting it would remove,
    /// so the library deletes the run with its line, as one change and one undo step, and a cut puts both on the
    /// clipboard (task 4.5a). With nothing selected, a whole-line cut's line is what is widened.
    /// </summary>
    /// <remarks>
    /// Here, before the library asks the provider, because the provider can only narrow what it is asked about:
    /// AvaloniaEdit throws on a segment outside the span. The selection is left as it was when nothing is widened.
    /// That only keeps it from being replaced by an equal one: the library deletes the same text either way, and its
    /// whole-line cut of an empty selection copies the same line as a cut of that line selected (equivalent under
    /// mutation, #273 task 4.5a review).
    /// </remarks>
    private void WidenSelectionForDeletion(bool wholeLineWhenEmpty)
    {
        if (DataContext is not CodeEditorViewModel vm || EditedSpan() is not var (offset, length))
            return;
        var area = TextEditor.TextArea;
        if (length == 0)
        {
            if (!wholeLineWhenEmpty)
                return;
            var line = area.Document.GetLineByOffset(offset);
            (offset, length) = (line.Offset, line.TotalLength);
        }
        var (start, taken) = vm.ReadOnlySections.WidenDeletion(offset, length);
        var end = start + taken;
        // A selection that starts in protected text, as Ctrl+A's does in the header, would leave the caret in front of that text,
        // where nothing typed goes in. So it starts where the deletion does (#8291).
        if (vm.ReadOnlySections.GetDeletableSegments(new SimpleSegment(start, taken)).FirstOrDefault() is { } first)
            start = first.Offset;
        if (start != offset || taken != length)
            area.Selection = Selection.Create(area, start, end);
    }

    /// <summary>
    /// The library's commands that delete a selection when there is one, which the keys reaching the text area run:
    /// Backspace, and Delete or Backspace by word. Delete alone is the code window's Delete command.
    /// </summary>
    private static readonly HashSet<System.Windows.Input.ICommand> SelectionDeletes =
    [
        EditingCommands.Backspace, EditingCommands.Delete,
        EditingCommands.DeletePreviousWord, EditingCommands.DeleteNextWord,
    ];

    /// <summary>
    /// True when <paramref name="e"/> is a key the text area deletes the selection for, by the first of its editing
    /// bindings the key matches, as <see cref="StepsRight"/> tells a step; false with nothing selected.
    /// </summary>
    private bool DeletesTheSelection(KeyEventArgs e) => !TextEditor.TextArea.Selection.IsEmpty && DeletionOf(e) is not null;

    private AvaloniaEdit.RoutedCommand? DeletionOf(KeyEventArgs e)
    {
        foreach (var binding in TextEditor.TextArea.DefaultInputHandler.Editing.KeyBindings)
        {
            if (binding.Gesture?.Matches(e) == true)
                return binding.Command is AvaloniaEdit.RoutedCommand command && SelectionDeletes.Contains(command) ? command : null;
        }
        return null;
    }

    // Refuse before AvaloniaEdit starts an update: even its optional caret undo action clears Redo (#3880).
    private bool RefuseProtectedLineDeletion()
    {
        if (DataContext is not CodeEditorViewModel vm) return false;
        var area = TextEditor.TextArea;
        var (first, last) = SelectedLines();
        var from = area.Document.GetLineByNumber(first).Offset;
        var end = area.Document.GetLineByNumber(last);
        var span = vm.ReadOnlySections.WidenDeletion(from, end.Offset + end.TotalLength - from);
        return !vm.ReadOnlySections.GetDeletableSegments(new SimpleSegment(span.Offset, span.Length)).Any()
            && vm.RefusesTyping(from, end.Offset + end.TotalLength - from);
    }

    private (int First, int Last) SelectedLines()
    {
        var area = TextEditor.TextArea;
        return area.Selection.IsEmpty
            ? (area.Caret.Line, area.Caret.Line)
            : (Math.Min(area.Selection.StartPosition.Line, area.Selection.EndPosition.Line),
               Math.Max(area.Selection.StartPosition.Line, area.Selection.EndPosition.Line));
    }

    private bool RefuseProtectedIndent()
    {
        if (DataContext is not CodeEditorViewModel vm) return false;
        var area = TextEditor.TextArea;
        var (first, last) = SelectedLines();
        if (!area.Selection.IsEmpty && last > first
            && area.Selection.SurroundingSegment.EndOffset == area.Document.GetLineByNumber(last).Offset)
            last--;
        for (var i = first; i <= last; i++)
            if (vm.ReadOnlySections.CanInsert(area.Document.GetLineByNumber(i).Offset)) return false;
        var from = area.Document.GetLineByNumber(first).Offset;
        return vm.RefusesTyping(from, area.Document.GetLineByNumber(last).EndOffset - from);
    }

    /// <summary>
    /// Ctrl+D, the library's Delete Line, when the lines it would delete include a described line: it deletes them
    /// with that line's run instead, as one change. False, with nothing done, when no run would be left behind, so
    /// the library's own deletes the lines as before.
    /// </summary>
    /// <remarks>
    /// Its own, because the library's computes the lines from the selection's two ends, and a selection widened to
    /// the line after the run would delete that line too.
    /// </remarks>
    private bool DeleteLinesWithTheirRuns()
    {
        var area = TextEditor.TextArea;
        if (DataContext is not CodeEditorViewModel vm || area.Selection is RectangleSelection)
            return false;
        var (first, last) = area.Selection.Length == 0
            ? (area.Caret.Line, area.Caret.Line)
            : (Math.Min(area.Selection.StartPosition.Line, area.Selection.EndPosition.Line),
               Math.Max(area.Selection.StartPosition.Line, area.Selection.EndPosition.Line));
        var from = area.Document.GetLineByNumber(first).Offset;
        var lastLine = area.Document.GetLineByNumber(last);
        var length = lastLine.Offset + lastLine.TotalLength - from;
        var widened = vm.ReadOnlySections.WidenDeletion(from, length);
        if (widened.Length == length)
            return false;

        area.Selection = Selection.Create(area, widened.Offset, widened.Offset + widened.Length);
        TextEditor.Delete();
        return true;
    }

    /// <summary>True when what a paste would replace ends where a member's run hangs (task 4.5).</summary>
    private bool SelectionEndsWhereARunHangs() =>
        DataContext is CodeEditorViewModel vm && EditedSpan() is var (offset, length)
        && vm.ReadOnlySections.RunHangingFrom(offset + length) is not null;

    /// <summary>
    /// A paste at the end of a described line: the clipboard's text up to its first line break where the caret is,
    /// and the rest after the run, as one undo step (task 4.5). Text with no line break is pasted where it was asked.
    /// </summary>
    /// <remarks>
    /// The text is made what the library's paste makes it, with tabs as spaces when the editor converts them, and the
    /// selection is read again once the clipboard has answered, since the developer may have moved on.
    /// </remarks>
    private async Task PasteAtTheEndOfADescribedLineAsync()
    {
        var text = await ClipboardTextAsync();
        if (string.IsNullOrEmpty(text) || DataContext is not CodeEditorViewModel vm)
            return;

        using var input = TrackTypedEdits();
        var area = TextEditor.TextArea;
        if (area.Options.ConvertTabsToSpaces)
            text = text.Replace("\t", new string(' ', area.Options.IndentationSize));
        if (EditedSpan() is var (offset, length) && vm.InsertLineBreakPastRun(offset, length, text) is { } placed)
        {
            area.ClearSelection();
            // The split write ends on the head; ownership belongs to the pasted tail (#3871).
            vm.AcceptTypedEdit(placed.End);
            ApplyFolds(vm, null);
            area.Caret.Offset = placed.End;
        }
        else
        {
            area.Selection.ReplaceSelectionWithText(
                TextUtilities.NormalizeNewLines(text, TextUtilities.GetNewLineFromDocument(area.Document, area.Caret.Line)));
        }
        area.Caret.BringCaretToView();
    }

    /// <summary>
    /// A paste over a box selection, written by <see cref="WriteOverBox"/> as typing over the box is: the library's paste
    /// replaces the box with the folds on its lines closed, and a folded run there hangs it (#1251).
    /// </summary>
    /// <remarks>
    /// The text is made what the library's paste makes it, in the module's newline and with tabs as spaces when the
    /// editor converts them. The selection is read again once the clipboard has answered, and one that is no longer a
    /// box is written over as the library's paste would write it.
    /// </remarks>
    private async Task PasteOverBoxAsync()
    {
        var text = await ClipboardTextAsync();
        if (string.IsNullOrEmpty(text))
            return;

        using var input = TrackTypedEdits();
        var area = TextEditor.TextArea;
        text = TextUtilities.NormalizeNewLines(text, TextUtilities.GetNewLineFromDocument(area.Document, area.Caret.Line));
        if (area.Options.ConvertTabsToSpaces)
            text = text.Replace("\t", new string(' ', area.Options.IndentationSize));
        if (BoxToWriteOver(area) is { } box)
            WriteOverBox(area, box, text);
        else
            area.Selection.ReplaceSelectionWithText(text);
        area.Caret.BringCaretToView();
    }

    private async Task PasteAsCommentAsync()
    {
        var text = await ClipboardTextAsync();
        if (string.IsNullOrEmpty(text))
            return;
        AskBeforeClipboardEdit(paste: true);
        InsertAsComment(text);
    }

    internal void InsertAsComment(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;
        var area = TextEditor.TextArea;
        var line = area.Document.GetLineByOffset(TextEditor.SelectionStart);
        var prefix = area.Document.GetText(line.Offset, TextEditor.SelectionStart - line.Offset);
        var indentation = new string(prefix.TakeWhile(c => c is ' ' or '\t').ToArray());
        var newline = TextUtilities.GetNewLineFromDocument(area.Document, line.LineNumber);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var continuationIndent = BoxToWriteOver(area) is not null ? "" : indentation;
        var commented = "'" + string.Join(newline + continuationIndent + "'", lines);
        if (EditedSpan() is var (selectionOffset, selectionLength)
            && selectionOffset + selectionLength < area.Document.GetLineByOffset(selectionOffset + selectionLength).EndOffset)
            commented += newline + indentation;
        using (area.Document.RunUpdate())
        {
            if (BoxToWriteOver(area) is { } box)
                WriteOverBox(area, box, commented);
            else if (DataContext is CodeEditorViewModel vm
                && EditedSpan() is var (offset, length)
                && vm.InsertLineBreakPastRun(offset, length, commented) is { } placed)
            {
                area.ClearSelection();
                area.Caret.Offset = placed.End;
            }
            else
                area.Selection.ReplaceSelectionWithText(commented);
        }
        area.Caret.BringCaretToView();
    }

    /// <summary>The clipboard's text, or null when there is none or it cannot be read.</summary>
    private async Task<string?> ClipboardTextAsync()
    {
        try
        {
            return TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;
        }
        catch (Exception ex)
        {
            Log.Debug("[paste] {ErrorMessage}", ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Writes typed text holding a line break past the run when it lands at the end of a described line (task 4.5):
    /// Shift+Enter, and Enter when the window's own handling of it has failed, both of which the library types.
    /// </summary>
    /// <returns>True when it was written here, and the library must write nothing.</returns>
    /// <remarks>
    /// A line break alone is a key's, and the library indents the line it makes like the line above it. The line
    /// above the new one is the declaration's last physical line, as the developer sees it, so the new line takes
    /// that line's indent, which is what it would take with no run there: for a continued declaration, the
    /// continuation's and not the first line's (#273 task 4.5 review).
    /// </remarks>
    private bool PlaceTypedLineBreakPastRun(string typed)
    {
        if (typed.AsSpan().IndexOfAny('\r', '\n') < 0 || DataContext is not CodeEditorViewModel vm
            || EditedSpan() is not var (offset, length)
            || vm.ReadOnlySections.RunHangingFrom(offset + length) is not { } run)
            return false;

        if (typed is "\n" or "\r" or "\r\n")
        {
            var declaration = TextEditor.Document.GetLineByOffset(run.Anchor);
            typed += VbAutoCloseProvider.GetIndentation(TextEditor.Document.GetText(declaration));
        }
        if (vm.InsertLineBreakPastRun(offset, length, typed) is not { } placed)
            return false;

        var area = TextEditor.TextArea;
        area.ClearSelection();
        area.Caret.Offset = placed.End;
        area.Caret.BringCaretToView();
        return true;
    }

    private sealed class CodeWindowCompletionRules(CodeEditorView view, CodeEditorViewModel vm) : IEditorCompletionRules
    {
        public bool IsCompletionBlocked() => view.IsResetPromptOpen;
        public bool TryDeferCompletion(TextDocument document, IReadOnlyList<CompletionEdit> edits, int mainOffset,
            Key key, Func<int, bool> apply) => view.TryDeferCompletion(vm, document, edits, mainOffset, key, apply);
        public bool OnCompletionRefused(Key key)
        {
            if (!view.IsResetPromptOpen && (!vm.IsProjectRunning || vm.TakesEditsAtCurrentStop)) return false;
            view._refusedCompletionSpace = key == Key.Space;
            return true;
        }
        public bool MayOpenCompletion() => !IsCompletionBlocked() && vm.Settings.AutoListMembers && !view.CaretIsInFreeText();
        public bool LettersOpenCompletion => vm.Settings.ListMembersAsYouType;
        public bool LettersSelect => false;
        public bool IgnoresCase => true;
        public bool IsNewName(int offset, string? item)
        {
            if (vm.NewNames is not { } names) return false;
            var source = view.TextEditor.Document.Text;
            var end = offset;
            while (end < source.Length && (char.IsLetterOrDigit(source[end]) || source[end] == '_')) end++;
            return names.IsNewName(item is null ? source : string.Concat(source.AsSpan(0, offset), item, source.AsSpan(end)), offset);
        }
        public bool RefusesTyping(int offset, int length) => vm.RefusesTyping(offset, length);
        public bool Commits(Key key) => key is Key.Return or Key.Tab or Key.Space;
        public bool HandlesReturn => false;
        public bool CompletionAtWordStart => true;
        public IReadOnlyList<string>? FixedSignatureTriggers => ["(", ","];
    }

    private bool CaretIsInFreeText()
    {
        return HexIDE.Language.VbFreeText.ContainsCaret(TextEditor.Document.Text, TextEditor.CaretOffset);
    }

    internal static void FillCompletionList(CompletionWindow window, CompletionItem[] items,
        Func<int, int, bool> refusesTyping, Func<string?>? documentUri = null) =>
        EditorLanguageFeatures.FillCompletionList(window, items, refusesTyping, documentUri);

    // ── Document highlights ───────────────────────────────────────────────────

    // ── Go to definition (F12) and declaration (Ctrl+F12) ─────────────────────

    private void CanShowCallHierarchy(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = DataContext is CodeEditorViewModel { CanShowCallHierarchy: true };
        e.Handled = true;
    }

    private void CallHierarchyExecuted(object? sender, Avalonia.Labs.Input.ExecutedRoutedEventArgs e)
    {
        if (DataContext is CodeEditorViewModel vm)
            vm.ShowCallHierarchyAsync(new Position(TextEditor.TextArea.Caret.Line - 1,
                TextEditor.TextArea.Caret.Column - 1)).ListenErrors();
    }

    private void CanShowTypeHierarchy(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = DataContext is CodeEditorViewModel { CanShowTypeHierarchy: true };
        e.Handled = true;
    }

    private void TypeHierarchyExecuted(object? sender, Avalonia.Labs.Input.ExecutedRoutedEventArgs e)
    {
        if (DataContext is CodeEditorViewModel vm)
            vm.ShowTypeHierarchyAsync(new Position(TextEditor.TextArea.Caret.Line - 1,
                TextEditor.TextArea.Caret.Column - 1)).ListenErrors();
    }

    private void CanRunCodeLens(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = codeLenses?.CommandsOnLine(TextEditor.TextArea.Caret.Line).Length > 0;
        e.Handled = true;
    }

    public void RunCodeLens()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        var commands = codeLenses?.CommandsOnLine(TextEditor.TextArea.Caret.Line) ?? [];
        if (commands.Length == 1) vm.RunCodeLensAsync(commands[0]).ListenErrors();
        else if (commands.Length > 1)
        {
            var menu = new ContextMenu();
            foreach (var command in commands)
            {
                var item = new MenuItem { Header = command.Title };
                item.Click += (_, _) => vm.RunCodeLensAsync(command).ListenErrors();
                menu.Items.Add(item);
            }
            var originalMenu = TextEditor.ContextMenu;
            TextEditor.ContextMenu = menu;
            menu.Closed += (_, _) => TextEditor.ContextMenu = originalMenu;
            menu.Open(TextEditor);
        }
    }

    public void FindReferences()
    {
        if (DataContext is CodeEditorViewModel vm)
            vm.FindReferencesAsync(new Position(TextEditor.TextArea.Caret.Line - 1,
                TextEditor.TextArea.Caret.Column - 1)).ListenErrors();
    }

    public void GoToDefinition()
    {
        if (_languageFeatures is { } features && DataContext is CodeEditorViewModel vm)
            _ = features.GoToDefinitionAsync(TextEditor, vm.NavigateToDefinitionUri, vm.RecordLastPosition);
    }

    public void GoToImplementation() => GoTo("implementation", (vm, p, ct) => vm.RequestImplementationAsync(p, ct));
    public void GoToTypeDefinition() => GoTo("typeDefinition", (vm, p, ct) => vm.RequestTypeDefinitionAsync(p, ct));

    private void CanGoToImplementation(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = DataContext is CodeEditorViewModel vm && vm.CanGoToImplementation();
        e.Handled = true;
    }

    private void CanGoToTypeDefinition(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = DataContext is CodeEditorViewModel vm && vm.CanGoToTypeDefinition();
        e.Handled = true;
    }

    /// <summary>
    /// Where the symbol is DECLARED, which is a different question from where it is defined.
    /// </summary>
    /// <remarks>
    /// Shares everything below with go-to-definition because the answer has the same shape -- a list of
    /// locations -- and only the request differs. A server that does not distinguish them simply never
    /// advertises <c>declarationProvider</c>, so this quietly does nothing rather than duplicating F12.
    /// </remarks>
    public void GoToDeclaration()
    {
        if (_languageFeatures is { } features && DataContext is CodeEditorViewModel vm)
            _ = features.GoToDeclarationAsync(TextEditor, vm.NavigateToUri);
    }

    private void GoTo(string what, Func<CodeEditorViewModel, Position, CancellationToken, Task<HexIDE.Lsp.Messages.Location[]?>> request)
    {
        if (_languageFeatures is { } features && DataContext is CodeEditorViewModel vm)
            _ = features.GoToLocationAsync(TextEditor, what, (position, ct) => request(vm, position, ct),
                vm.NavigateToUri, showLocations: vm.ShowNavigationLocations);
    }

    private async void OnQuickFixesOpened(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (ReferenceEquals(e.Source, QuickFixesMenu)) await LoadQuickFixesAsync();
    }

    internal async Task LoadQuickFixesAsync()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        QuickFixesMenu.Items.Clear();
        // Keep a child while the request is pending so this remains a submenu.
        QuickFixesMenu.Items.Add(new MenuItem { Header = vm.NoQuickFixMenuLabel, IsEnabled = false });
        try
        {
            var actions = await vm.RequestCodeActionsAsync(TextEditor.CaretOffset);
            if (!ReferenceEquals(DataContext, vm)) return;
            QuickFixesMenu.Items.Clear();
            foreach (var group in actions.GroupBy(a => a.Server))
            {
                var server = new MenuItem { Header = group.First().ServerDisplayName ?? group.Key };
                foreach (var action in group) server.Items.Add(CodeActionMenu.Item(vm, action));
                QuickFixesMenu.Items.Add(server);
            }
            if (actions.Length == 0)
                QuickFixesMenu.Items.Add(new MenuItem { Header = vm.NoQuickFixMenuLabel, IsEnabled = false });
        }
        catch (Exception ex)
        {
            QuickFixesMenu.Items.Clear();
            QuickFixesMenu.Items.Add(new MenuItem { Header = ex.Message, IsEnabled = false });
        }
    }

    private async void OnCodeActionsOpened(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is MenuItem menu && ReferenceEquals(e.Source, menu) && DataContext is CodeEditorViewModel vm)
            await LoadCodeActionsAsync(menu, vm, ReferenceEquals(menu, SourceActionsMenu) ? "source" : "refactor");
    }

    internal static async Task LoadCodeActionsAsync(MenuItem menu, CodeEditorViewModel vm, string kind)
    {
        menu.Items.Clear();
        menu.Items.Add(new MenuItem { Header = vm.NoCodeActionsMenuLabel, IsEnabled = false });
        try
        {
            var actions = await vm.RequestCodeActionsAsync(vm.SelectionLength > 0 ? vm.SelectionStart : vm.CaretOffset,
                vm.SelectionLength, [kind]);
            menu.Items.Clear();
            // Asked with `only`, so an action without a kind is one the server filtered for this menu: RDCore, for one,
            // sends every action with the first kind the client declares, which here is "" (#4256).
            var filtered = actions.Where(a => a.Kind == kind || a.Kind?.StartsWith(kind + ".", StringComparison.Ordinal) == true
                || string.IsNullOrEmpty(a.Kind) && !a.IsQuickFix);
            // As Quick Fixes lays out: server, then the actions it sent, titled as sent. A kind is an identifier
            // ("refactor.extract.method"), not a label, and the server's title already says what the action does.
            {
                foreach (var group in filtered.GroupBy(a => a.Server))
                {
                    var server = new MenuItem { Header = group.First().ServerDisplayName ?? group.Key };
                    foreach (var action in group) server.Items.Add(CodeActionMenu.Item(vm, action));
                    menu.Items.Add(server);
                }
            }
            if (menu.Items.Count == 0)
                menu.Items.Add(new MenuItem { Header = vm.NoCodeActionsMenuLabel, IsEnabled = false });
        }
        catch (Exception ex)
        {
            menu.Items.Clear();
            menu.Items.Add(new MenuItem { Header = ex.Message, IsEnabled = false });
        }
    }

    // ── Rename symbol (F2) ────────────────────────────────────────────────────

    public void RenameSymbol()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        var caret = TextEditor.TextArea.Caret.Position;
        var lspPos = new Position(caret.Line - 1, caret.Column - 1);

        // Extract the word under cursor for the default text
        var oldName = GetWordUnderCaret();
        if (string.IsNullOrEmpty(oldName)) return;

        if (vm.RenameRefusalAt(TextEditor.CaretOffset, oldName) is { } refusal)
        {
            _ = vm.ShowRefusalAsync(refusal);
            return;
        }

        _ = RenameSymbolAsync(vm, lspPos, oldName);
    }

    private string? GetWordUnderCaret() => WordAt(TextEditor.CaretOffset);

    // The debugger's own commands are in the way until a program has stopped.
    private void OnMenuOpening(object? sender, EventArgs e)
    {
        var stopped = _debugController?.State == HexIDE.Runtime.Debugging.DebugState.Paused || _externalDebugger?.Stop is not null;
        foreach (var item in new[] { QuickWatchItem, RunToCursorItem, SetNextStatementItem, ShowNextStatementItem })
            item.IsVisible = stopped;
    }

    // The VB6 identifier (letters / digits / underscore) spanning a document offset, or null if the offset isn't on
    // one. Shared by Rename (caret offset) and the break-mode data tip (pointer offset).
    private string? WordAt(int offset) => CodeEditorViewModel.WordAt(TextEditor.Document, offset);

    internal Task RenameSymbolAsync(CodeEditorViewModel vm, Position position, string oldName)
        => vm.RenameSymbolAsync(position, oldName);

    private void CanFormatSelection(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = DataContext is CodeEditorViewModel { CanFormatSelection: true };
        e.Handled = true;
    }

    private void FormatSelectionExecuted(object? sender, Avalonia.Labs.Input.ExecutedRoutedEventArgs e) => _ = FormatSelectionAsync();

    internal Task FormatSelectionAsync()
        => DataContext is CodeEditorViewModel { CanFormatSelection: true } vm && _languageFeatures is { } features
            ? features.FormatAsync(true, edits => vm.ApplyFormatting(edits), () => false) : Task.CompletedTask;

    public void FormatDocument()
    {
        if (DataContext is CodeEditorViewModel vm && _languageFeatures is { } features)
            _ = features.FormatAsync(false, edits => vm.ApplyFormatting(edits), () => false);
    }
}
