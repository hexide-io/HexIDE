using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Highlighting;
using Avalonia;
using HexIDE.Controls;
using HexIDE.Forms.ViewModels;
using HexIDE.Themes;
using HexIDE.Utils;
using Serilog;

namespace HexIDE.Forms.Views;

public partial class RelatedDocumentEditorView : UserControl
{
    private EditorLanguageFeatures? _languageFeatures;
    private EditorDocumentLinks? _documentLinks;
    private HexIDE.Debugging.ExternalStopMark? _stopMark;
    private void RefreshLinks(object? sender, EventArgs args) => _documentLinks?.Refresh();
    internal Task? PendingLanguageRequests => _languageFeatures?.PendingRequests is { IsCompleted: false } pending
        ? pending : null;
    internal IReadOnlyList<Avalonia.Controls.Primitives.Popup> OpenLanguagePopups => _languageFeatures?.OpenPopups ?? [];
    public void TriggerCompletion() => _languageFeatures?.TriggerCompletion();
    public void TriggerSignatureHelp() => _languageFeatures?.TriggerSignatureHelp();

    private void CanFormatDocument(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = DataContext is RelatedDocumentEditorViewModel { CanFormatDocument: true };
        e.Handled = true;
    }

    private void CanFormatSelection(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = DataContext is RelatedDocumentEditorViewModel { CanFormatSelection: true };
        e.Handled = true;
    }

    private void FormatDocumentExecuted(object? sender, Avalonia.Labs.Input.ExecutedRoutedEventArgs e) => Format(false);
    private void FormatSelectionExecuted(object? sender, Avalonia.Labs.Input.ExecutedRoutedEventArgs e) => Format(true);
    private void Format(bool selection)
    {
        if (_languageFeatures is { } features && _foldingEditor is { } editor && DataContext is RelatedDocumentEditorViewModel vm)
            _ = features.FormatAsync(selection, vm.ApplyFormatting, () => vm.RefuseFormatting(editor.IsReadOnly));
    }

    private void CanGoToDefinition(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = _languageFeatures is not null && DataContext is RelatedDocumentEditorViewModel { CanGoToDefinition: true };
        e.Handled = true;
    }

    private void CanGoToDeclaration(object? sender, Avalonia.Labs.Input.CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = _languageFeatures is not null && DataContext is RelatedDocumentEditorViewModel { CanGoToDeclaration: true };
        e.Handled = true;
    }

    private void GoToDefinitionExecuted(object? sender, Avalonia.Labs.Input.ExecutedRoutedEventArgs e)
    {
        if (_languageFeatures is { } features && _foldingEditor is { } editor && DataContext is RelatedDocumentEditorViewModel vm)
            _ = features.GoToDefinitionAsync(editor, vm.NavigateToUri);
    }

    private void GoToDeclarationExecuted(object? sender, Avalonia.Labs.Input.ExecutedRoutedEventArgs e)
    {
        if (_languageFeatures is { } features && _foldingEditor is { } editor && DataContext is RelatedDocumentEditorViewModel vm)
            _ = features.GoToDeclarationAsync(editor, vm.NavigateToUri);
    }

    private sealed class CarriedFileCompletionRules(RelatedDocumentEditorViewModel vm) : IEditorCompletionRules
    {
        public bool MayOpenCompletion() => vm.Settings.AutoListMembers && vm.LoadError is null;
        public bool LettersOpenCompletion => vm.Settings.ListMembersAsYouType;
        public bool LettersSelect => true;
        // Many of these servers find an item by some of its letters in order, as push_back by pb.
        public bool Fits(string item, string word)
        {
            var found = 0;
            foreach (var letter in item)
                if (found < word.Length && char.ToUpperInvariant(letter) == char.ToUpperInvariant(word[found])) found++;
            return found == word.Length;
        }
        public bool RefusesTyping(int offset, int length) => vm.LoadError is not null;
        public bool Commits(Avalonia.Input.Key key) => key is Avalonia.Input.Key.Return or Avalonia.Input.Key.Tab;
        public bool HandlesReturn => true;
        public bool CompletionAtWordStart => false;
        public IReadOnlyList<string>? FixedSignatureTriggers => null;
    }

    private Action? _onPaletteChanged;
    private LspTextMarkerService? _markerService;
    private FoldingManager? _foldingManager;
    private TextEditor? _foldingEditor;
    private CancellationTokenSource? _foldCts;
    private EventHandler? _onTextChangedForFolding;
    private IDisposable? _foldLabelSub;
    private LspDiagnosticsColorizer? _colorizer;
    private System.ComponentModel.PropertyChangedEventHandler? _vmCaretSync;
    private EventHandler? _caretMoved;
    private EventHandler? _selectionChanged;
    private bool _syncingSelection;
    private System.ComponentModel.PropertyChangedEventHandler? _tabWidthChanged;
    private ISettingsService? _tabWidthSettings;

    public RelatedDocumentEditorView()
    {
        InitializeComponent();
        PlainEditorCommands.Bind(this.FindControl<TextEditor>("TextEditor")!);
        DataContextChanged += (_, _) => ApplyHighlighting();
        RightClickCaret.Attach(this.FindControl<AvaloniaEdit.TextEditor>("TextEditor")!);

        // A theme switch re-tints the shared definition, but AvaloniaEdit has already baked the old
        // brushes into the visual lines it built — Redraw is what clears that cache. Same reason the VB6
        // editor subscribes, and it is what makes an ALREADY-OPEN document recolour rather than needing
        // to be closed and reopened.
        AttachedToVisualTree += (_, _) =>
        {
            _onPaletteChanged = () => this.FindControl<TextEditor>("TextEditor")?.TextArea.TextView.Redraw();
            SyntaxHighlightingTheme.PaletteChanged += _onPaletteChanged;
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (_onPaletteChanged is not null)
                SyntaxHighlightingTheme.PaletteChanged -= _onPaletteChanged;
            _onPaletteChanged = null;
        };
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Draws whatever language server claims this file — the last step of giving a carried file language
    /// support at all.
    ///
    /// <para>
    /// The same two renderers the VB6 editor uses, deliberately: a diagnostic should look the same
    /// wherever it appears, and the colorizer already limits its red text to errors, so a linter's
    /// warnings on prose stay squiggles rather than turning a paragraph red.
    /// </para>
    /// </summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        var editor = this.FindControl<TextEditor>("TextEditor");
        if (editor is null || DataContext is not RelatedDocumentEditorViewModel vm) return;

        _markerService = new LspTextMarkerService(editor);
        editor.TextArea.TextView.BackgroundRenderers.Add(_markerService);
        _colorizer = new LspDiagnosticsColorizer(editor.TextArea.TextView);
        editor.TextArea.TextView.LineTransformers.Add(_colorizer);
        vm.MarkersChanged += OnMarkersChanged;

        // Caught up rather than waiting for the next publish. Moving this document to another dock
        // detaches and re-materialises the view, and a server has no reason to re-publish for a document
        // that has not changed — so without this the squiggles would vanish on a dock move and stay gone.
        OnMarkersChanged(vm.Markers);

        AttachCaretSync(editor, vm);
        PlainEditorCommands.IndentAsTheTextDoes(editor, vm.Settings.TabWidth);
        _tabWidthChanged = (_, e) =>
        {
            if (e.PropertyName == nameof(ISettingsService.TabWidth))
                PlainEditorCommands.IndentAsTheTextDoes(editor, vm.Settings.TabWidth);
        };
        vm.Settings.PropertyChanged += _tabWidthChanged;
        _tabWidthSettings = vm.Settings;
        _documentLinks = new EditorDocumentLinks(editor, vm.RequestDocumentLinksAsync, vm.FollowDocumentLinkAsync,
            () => _languageFeatures?.Hover?.Dismiss(), position => _languageFeatures?.Hover?.ConfigurePlacement(position));
        vm.LinksRefreshed += RefreshLinks;
        _languageFeatures = new EditorLanguageFeatures(editor.TextArea, vm, new CarriedFileCompletionRules(vm));
        _languageFeatures.AttachHighlights(editor);
        _languageFeatures.AttachHover(editor, () => vm.Markers, marker => new TextBlock { Text = marker.Message }, uri =>
        {
            // As a document link goes: the label is the server's, so its address is shown and asked about (#7807).
            if (uri.Scheme is not ("http" or "https")) return;
            _languageFeatures?.Hover?.Dismiss(); // or the tip could cover the question
            vm.FollowDocumentLinkAsync(uri.AbsoluteUri).ListenErrors();
        });

        // Folding, on the same terms as the VB6 editor. A carried file's URI is a real file: one, so an
        // attached server can answer for it; the registry decides whether any server may.
        _foldingManager = FoldingManager.Install(editor.TextArea);
        // Fold labels in the theme's read-only colour, which is one brush for every editor, and repainted here when
        // that colour changes. A switch between the shipped packs also changes this editor's text colour, which
        // repaints it anyway; a pack differing from another in the read-only colour alone would not.
        _foldLabelSub = ReadOnlyText.Follow(this, _ => editor.TextArea.TextView.Redraw());
        _onTextChangedForFolding = (_, _) => ScheduleFolding(editor, vm);
        editor.TextChanged += _onTextChangedForFolding;
        _foldingEditor = editor;
        ScheduleFolding(editor, vm);
        if (vm.ExternalDebugger is { } debugger)
            _stopMark = new(editor, debugger, () => vm.RelatedDocument?.AbsolutePath,
                vm.RelatedDocument?.Owner.AbsolutePath is { } projectFile ? Path.GetDirectoryName(projectFile) : null, line =>
                {
                    OpenFoldsOver(editor.Document.GetLineByNumber(line).Offset);
                    editor.ScrollToLine(line);
                });
    }

    /// <summary>
    /// Requests folding ranges after a short settle, replacing any request already in flight.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The delay is not cosmetic and it is not only debouncing. A server starts on the first document of
    /// a language it claims, which is this document — so at the moment this view attaches, the server it
    /// needs is still starting and there is nobody to ask. Asking once on attach reliably returns nothing.
    /// </para>
    /// <para>
    /// Re-running on every change is what recovers from that, and is the same discipline the VB6 editor
    /// uses: whatever the first attempt missed, the next keystroke asks for again.
    /// </para>
    /// </remarks>
    /// <summary>
    /// Asks again once a publish proves the server is up.
    /// </summary>
    /// <remarks>
    /// The settle below is a guess at how long a server takes to start, and for a carried file the server
    /// is started BY this document - so the guess is against a process launch and an <c>initialize</c>,
    /// which a node- or JVM-hosted server routinely outruns. The common carried file is a README somebody
    /// opens to read and never types into, and for that document a missed first attempt is the whole
    /// session. A published diagnostic is proof the server started, initialized and read the file, so it
    /// is a better signal than any timeout.
    /// </remarks>
    private void RefoldOnFirstPublish()
    {
        if (_foldingEditor is not { } editor || DataContext is not RelatedDocumentEditorViewModel vm) return;
        ScheduleFolding(editor, vm);
    }

    private void ScheduleFolding(TextEditor editor, RelatedDocumentEditorViewModel vm)
    {
        _foldCts?.Cancel();
        _foldCts?.Dispose();
        _foldCts = new CancellationTokenSource();
        _ = FoldAfterDelayAsync(editor, vm, _foldCts.Token);
    }

    private async Task FoldAfterDelayAsync(TextEditor editor, RelatedDocumentEditorViewModel vm, CancellationToken token)
    {
        try
        {
            await Task.Delay(500, token);
            await RequestFoldingsAsync(editor, vm, token);
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// Asks for folding ranges once the document is in place and applies whatever comes back.
    /// </summary>
    /// <remarks>
    /// Failure is silent by design: a server that does not fold, or one that has not finished starting,
    /// costs this document its chevrons and nothing else. The VB6 editor makes the same trade.
    /// </remarks>
    private async Task RequestFoldingsAsync(TextEditor editor, RelatedDocumentEditorViewModel vm, CancellationToken token)
    {
        if (_foldingManager is null) return;

        try
        {
            var ranges = await vm.RequestFoldingRangesAsync(token);
            if (token.IsCancellationRequested) return;

            // An empty answer is applied rather than skipped, which is what clears folds that no longer
            // fold anything - deleting the last procedure should take its chevron with it. The VB6
            // editor does the same, and a guard here would freeze the last good set in place.

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                // Re-checked inside the post: a dock move can detach this view between the await and here,
                // and Apply against an uninstalled manager throws.
                if (token.IsCancellationRequested || _foldingManager is null) return;
                Vb6FoldingAdapter.Apply(_foldingManager, editor.Document, ranges);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Debug(ex, "Folding ranges were not applied for the carried document.");
        }
    }

    /// <summary>
    /// Two-way caret and selection, which is what makes Find visible in this editor rather than merely
    /// successful.
    ///
    /// <para>
    /// Both halves are load-bearing. Outbound (view model → editor) is how a match gets highlighted and
    /// scrolled into view; inbound (editor → view model) is how the NEXT Find Next starts from where the
    /// user actually is rather than from the top of the file every time.
    /// </para>
    ///
    /// <para>
    /// Handlers are kept in fields so they can be removed on detach: a Dock document-move re-materialises
    /// this view against the SAME persistent view model, so an unremoved handler would accumulate on it —
    /// the defect the VB6 editor's own selection sync already carries a note about.
    /// </para>
    /// </summary>
    private void AttachCaretSync(TextEditor editor, RelatedDocumentEditorViewModel vm)
    {
        _vmCaretSync = (_, args) =>
        {
            if (_syncingSelection) return;
            switch (args.PropertyName)
            {
                case nameof(RelatedDocumentEditorViewModel.SelectionStart):
                case nameof(RelatedDocumentEditorViewModel.SelectionLength):
                    // Clamped rather than trusted. A cross-document search writes SelectionStart and
                    // SelectionLength one at a time, so this runs once on a half-applied pair whose start
                    // belongs to the new match and whose length still belongs to the old one — and
                    // TextEditor.Select throws on a range that runs past the end of the document.
                    var start = Math.Clamp(vm.SelectionStart, 0, editor.Document.TextLength);
                    var length = Math.Clamp(vm.SelectionLength, 0, editor.Document.TextLength - start);
                    if (editor.SelectionStart != start || editor.SelectionLength != length)
                    {
                        _syncingSelection = true;
                        try { editor.Select(start, length); }
                        finally { _syncingSelection = false; }
                        if (length > 0)
                            editor.TextArea.Caret.BringCaretToView();
                    }
                    break;

                case nameof(RelatedDocumentEditorViewModel.CaretOffset):
                    var caret = Math.Clamp(vm.CaretOffset, 0, editor.Document.TextLength);
                    if (editor.CaretOffset != caret)
                        MoveCaret(editor, caret);
                    break;
            }
        };
        vm.PropertyChanged += _vmCaretSync;

        // A view made for a caret already placed, as open_file places one in a carried file it opens (#2403), takes it
        // once laid out, and scrolls to it, as the code window does: the document arrives by binding, and moving the caret
        // before it has would be lost.
        var placed = vm.CaretOffset;
        if (placed > 0 || vm.SelectionLength > 0)
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DataContext != vm) return;
                MoveCaret(editor, Math.Clamp(placed, 0, editor.Document.TextLength));
                if (vm.SelectionLength > 0)
                    _vmCaretSync?.Invoke(vm, new System.ComponentModel.PropertyChangedEventArgs(
                        nameof(RelatedDocumentEditorViewModel.SelectionLength)));
            }, Avalonia.Threading.DispatcherPriority.Loaded);

        _caretMoved = (_, _) => vm.CaretOffset = editor.CaretOffset;
        editor.TextArea.Caret.PositionChanged += _caretMoved;
        _selectionChanged = (_, _) =>
        {
            if (_syncingSelection) return;
            _syncingSelection = true;
            try
            {
                vm.SelectionStart = editor.SelectionStart;
                vm.SelectionLength = editor.SelectionLength;
            }
            finally { _syncingSelection = false; }
        };
        editor.TextArea.SelectionChanged += _selectionChanged;
    }

    /// <summary>
    /// Puts the caret at <paramref name="caret"/> as the code window does (#2403): a fold over it is opened, or it would
    /// sit unseen, and the editor scrolls to it, since navigation can arrive while this editor is already active.
    /// </summary>
    private void MoveCaret(TextEditor editor, int caret)
    {
        OpenFoldsOver(caret);
        editor.CaretOffset = caret;
        editor.ScrollToLine(editor.TextArea.Caret.Line);
    }

    private void OpenFoldsOver(int offset)
    {
        if (_foldingManager is not { } folds) return;
        foreach (var fold in folds.GetFoldingsContaining(offset))
            if (fold.IsFolded && fold.StartOffset < offset && offset <= fold.EndOffset)
                fold.IsFolded = false;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _stopMark?.Dispose();
        _stopMark = null;
        _documentLinks?.Dispose();
        _documentLinks = null;
        if (DataContext is RelatedDocumentEditorViewModel linksOwner) linksOwner.LinksRefreshed -= RefreshLinks;
        _languageFeatures?.Dispose();
        _languageFeatures = null;
        if (_tabWidthSettings is not null) _tabWidthSettings.PropertyChanged -= _tabWidthChanged;
        _tabWidthSettings = null;
        _tabWidthChanged = null;
        _foldCts?.Cancel();
        _foldCts?.Dispose();
        _foldCts = null;

        if (_onTextChangedForFolding is not null)
        {
            // Null-checked rather than forgiven: detach can run after the template is gone, and the
            // handler being non-null says nothing about the control still being findable.
            var foldingEditor = this.FindControl<TextEditor>("TextEditor");
            if (foldingEditor is not null) foldingEditor.TextChanged -= _onTextChangedForFolding;
            _onTextChangedForFolding = null;
        }

        _foldLabelSub?.Dispose();
        _foldLabelSub = null;

        if (_foldingManager is not null)
        {
            FoldingManager.Uninstall(_foldingManager);
            _foldingManager = null;
        }

        _foldingEditor = null;

        base.OnDetachedFromVisualTree(e);

        if (DataContext is RelatedDocumentEditorViewModel vm)
        {
            vm.MarkersChanged -= OnMarkersChanged;
            if (_vmCaretSync is not null) vm.PropertyChanged -= _vmCaretSync;
        }

        // Removed from the renderer lists too, not merely dropped. The view is re-attachable, and a
        // second attach would otherwise stack another pair on top of the first — every diagnostic drawn
        // twice, and the stale set never cleared.
        var editor = this.FindControl<TextEditor>("TextEditor");
        if (editor is not null)
        {
            if (_markerService is not null) editor.TextArea.TextView.BackgroundRenderers.Remove(_markerService);
            if (_colorizer is not null) editor.TextArea.TextView.LineTransformers.Remove(_colorizer);
            if (_caretMoved is not null) editor.TextArea.Caret.PositionChanged -= _caretMoved;
            if (_selectionChanged is not null) editor.TextArea.SelectionChanged -= _selectionChanged;
        }

        _markerService = null;
        _colorizer = null;
        _vmCaretSync = null;
        _caretMoved = null;
        _selectionChanged = null;
    }

    private void OnMarkersChanged(IReadOnlyList<LspMarker> markers)
    {
        _markerService?.SetMarkers(markers);
        _colorizer?.SetMarkers(markers);

        // A publish means a server started, initialized and read this document - which is the one thing
        // the folding request needs and the one thing the settle below can only guess at.
        RefoldOnFirstPublish();
    }

    /// <summary>
    /// Chooses the highlighting from the document's own extension.
    ///
    /// <para>
    /// The VB6 editor sets <c>SyntaxHighlighting</c> to one fixed definition unconditionally, which is
    /// right when every document it can open is VB6 source and wrong the moment one is not — a Markdown
    /// file rendered with VB6 colouring looks broken in a way that reads as a bug in the file.
    /// </para>
    ///
    /// <para>
    /// Resolution is by extension through AvaloniaEdit's own registry, so it covers whatever that ships
    /// rather than a list maintained here. No match means no highlighting, which is the correct answer for
    /// a plain text file and not a failure.
    /// </para>
    /// </summary>
    private void ApplyHighlighting()
    {
        var editor = this.FindControl<TextEditor>("TextEditor");
        if (editor is null) return;

        var path = (DataContext as RelatedDocumentEditorViewModel)?.RelatedDocument?.AbsolutePath;
        var extension = path is null ? null : Path.GetExtension(path);
        if (string.IsNullOrEmpty(extension))
        {
            editor.SyntaxHighlighting = null;
            return;
        }

        try
        {
            var definition = HighlightingManager.Instance.GetDefinitionByExtension(extension);
            // Bundled definitions hardcode a light palette, so they are unreadable on a dark background
            // until adopted — the same defect the VB6 definition had before it was given a dark palette.
            SyntaxHighlightingTheme.Adopt(definition);
            editor.SyntaxHighlighting = definition;
        }
        catch (Exception ex)
        {
            // Colouring is a nicety; never let a missing or malformed definition stop the file opening.
            Log.Debug(ex, "No syntax highlighting for extension {Extension}", extension);
            editor.SyntaxHighlighting = null;
        }
    }
}
