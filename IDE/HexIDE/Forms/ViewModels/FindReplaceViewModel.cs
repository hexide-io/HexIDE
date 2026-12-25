using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Lsp.Messages;
using Avalonia.Data.Converters;
using AvaloniaEdit.Document;
using HexIDE.Utils;
using HexIDE.IDE;
using HexIDE.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Forms.ViewModels;

public static class FindDirectionConverters
{
    public static readonly IValueConverter IsUp = new DirectionConverter(FindDirection.Up);
    public static readonly IValueConverter IsDown = new DirectionConverter(FindDirection.Down);

    private class DirectionConverter(FindDirection target) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is FindDirection d && d == target;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is true ? target : AvaloniaData.UnsetValue;

        private static class AvaloniaData
        {
            public static readonly object UnsetValue = Avalonia.Data.BindingOperations.DoNothing;
        }
    }
}

/// <summary>
/// How far a search reaches.
/// </summary>
public enum FindScope
{
    CurrentModule,
    AllOpenDocuments,
    CurrentProcedure,
    CurrentProject,
    SelectedText,
    AllProjects
}

public enum FindDirection
{
    Down,
    Up
}

public partial class FindReplaceViewModel : ObservableObject, IDialog
{
    private readonly IWindowManager _windowManager;
    private readonly IDocumentDockService _documentDockService;
    private readonly ILocalizationService _localization;
    private readonly FindProjectDocuments? _projects;
    private ISearchableDocument? _boundedDocument;
    private (int start, int end)? _bounds;
    private ISearchableDocument? _selectionDocument;
    private TextAnchor? _selectionStart;
    private TextAnchor? _selectionEnd;
    private (ISearchableDocument document, int offset, int length)? _lastSelectedMatch;
    private ISearchableDocument? _searchDocument;
    private TextAnchor? _searchStart;
    private object? _scopeSearchOrigin;
    private bool _wrapped;
    private bool _busy;
    private List<ISearchableDocument>? _scopeDocuments;

    public string Title => ShowReplace
        ? _localization.GetString("Str.FindReplace.Msg.TitleReplace")
        : _localization.GetString("Str.FindReplace.Msg.TitleFind");
    public bool CanResize => false;
    public event Action<bool>? CloseRequested;
    internal event Action? FocusRequested;

    internal void RequestFocus() => FocusRequested?.Invoke();

    [Notify] private string searchText = "";
    [Notify] private string replaceText = "";
    [Notify] private bool showReplace;
    [Notify] private bool matchCase;
    [Notify] private bool wholeWordOnly;
    [Notify] private bool usePatternMatching;
    [Notify] private FindScope scope = FindScope.CurrentProject;
    [Notify] private FindDirection direction = FindDirection.Down;

    public DelegateCommand FindNextCommand { get; }
    public DelegateCommand ReplaceOneCommand { get; }
    public DelegateCommand ReplaceAllCommand { get; }
    public DelegateCommand CancelCommand { get; }

    private FindScope[] AvailableScopes => _projects?.HasGroup == true
        ? [FindScope.CurrentProcedure, FindScope.CurrentModule, FindScope.CurrentProject,
            FindScope.SelectedText, FindScope.AllOpenDocuments, FindScope.AllProjects]
        : [FindScope.CurrentProcedure, FindScope.CurrentModule, FindScope.CurrentProject,
            FindScope.SelectedText, FindScope.AllOpenDocuments];

    public string[] ScopeItems => AvailableScopes.Select(item => item switch
    {
        FindScope.CurrentProject when _projects?.CurrentProject is { } project =>
            string.Format(_localization.GetString("Str.FindReplace.Msg.ScopeCurrentProject"), project.Name),
        FindScope.CurrentProject => _localization.GetString("Str.FindReplace.Msg.ScopeCurrentProjectUnnamed"),
        _ => _localization.GetString("Str.FindReplace.Msg.Scope" + item)
    }).ToArray();

    public int SelectedScopeIndex
    {
        get => Array.IndexOf(AvailableScopes, Scope);
        set { if (value >= 0 && value < AvailableScopes.Length) Scope = AvailableScopes[value]; }
    }

    public FindReplaceViewModel(IWindowManager windowManager, IDocumentDockService documentDockService,
        ILocalizationService localization) : this(windowManager, documentDockService, localization, null) { }

    internal FindReplaceViewModel(IWindowManager windowManager, IDocumentDockService documentDockService,
        ILocalizationService localization, FindProjectDocuments? projects)
    {
        _windowManager = windowManager;
        _documentDockService = documentDockService;
        _localization = localization;
        _projects = projects;

        FindNextCommand = new DelegateCommand(() => RunAsync(ExecuteFindNext), () => SearchText.Length > 0);
        ReplaceOneCommand = new DelegateCommand(() => RunAsync(ExecuteReplaceOne), () => SearchText.Length > 0);
        ReplaceAllCommand = new DelegateCommand(() => RunAsync(ExecuteReplaceAllAsync), () => SearchText.Length > 0);
        CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(false), () => true);
    }

    internal void RefreshScopes()
    {
        if (Scope == FindScope.AllProjects && _projects?.HasGroup != true) Scope = FindScope.CurrentProject;
        OnPropertyChanged(nameof(ScopeItems));
        OnPropertyChanged(nameof(SelectedScopeIndex));
    }

    private void OnScopeChanged()
    {
        ResetSearch();
        _selectionDocument = null;
        _lastSelectedMatch = null;
        OnPropertyChanged(nameof(SelectedScopeIndex));
    }

    internal void ResetSearch()
    {
        _searchDocument = null;
        _searchStart = null;
        _scopeSearchOrigin = null;
        _wrapped = false;
    }

    private void OnDirectionChanged() => ResetSearch();
    private void OnMatchCaseChanged() => ResetSearch();
    private void OnWholeWordOnlyChanged() => ResetSearch();
    private void OnUsePatternMatchingChanged() => ResetSearch();

    internal Task FindNextAsync() => RunAsync(ExecuteFindNext);
    internal Task ReplaceAllAsync() => RunAsync(ExecuteReplaceAllAsync);
    internal Task ReplaceOneAsync() => RunAsync(ExecuteReplaceOne);

    private async Task RunAsync(Action action)
    {
        await RunAsync(() => { action(); return Task.CompletedTask; });
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            _scopeDocuments = Scope is FindScope.CurrentProject or FindScope.AllProjects
                ? _projects?.GetDocuments(Scope == FindScope.AllProjects) : null;
            _boundedDocument = GetActiveEditor();
            _bounds = null;
            if (_boundedDocument is { } active)
            {
                if (Scope == FindScope.SelectedText)
                {
                    var selectionStart = active.SelectionStart;
                    var selectionLength = active.SelectionLength;
                    if (!ReferenceEquals(_selectionDocument, active)
                        || (selectionLength > 0 && _lastSelectedMatch != (active, selectionStart, selectionLength)))
                    {
                        ResetSearch();
                        _selectionDocument = active;
                        _selectionStart = active.Document.CreateAnchor(selectionStart);
                        _selectionEnd = active.Document.CreateAnchor(selectionStart + selectionLength);
                        _selectionStart.SurviveDeletion = _selectionEnd.SurviveDeletion = true;
                        _selectionStart.MovementType = AnchorMovementType.BeforeInsertion;
                        _selectionEnd.MovementType = AnchorMovementType.AfterInsertion;
                    }
                    _bounds = (_selectionStart!.Offset, _selectionEnd!.Offset);
                }
                else if (Scope is FindScope.CurrentProcedure or FindScope.CurrentModule)
                {
                    var version = active.Document.Version;
                    var symbols = await active.RequestSearchSymbolsAsync();
                    if (!ReferenceEquals(version, active.Document.Version)
                        || !ReferenceEquals(active, _documentDockService.ActiveDocument)) return;
                    var kinds = Scope == FindScope.CurrentProcedure
                        ? new[] { SymbolKind.Method, SymbolKind.Function, SymbolKind.Property, SymbolKind.Constructor }
                        : new[] { SymbolKind.Module, SymbolKind.Namespace };
                    _bounds = symbols.SelectMany(symbol => symbol.Flatten())
                        .Where(symbol => kinds.Contains(symbol.Kind))
                        .Select(symbol => SearchBounds(active.Document, symbol))
                        .Where(range => range is { } span && span.start <= active.CaretOffset && active.CaretOffset <= span.end)
                        .OrderBy(range => range!.Value.end - range.Value.start).FirstOrDefault();
                }
            }
            await action();
        }
        finally { _busy = false; }
    }

    private static (int start, int end)? SearchBounds(TextDocument document, DocumentSymbol symbol)
    {
        var start = symbol.Range.Start;
        var end = symbol.Range.End;
        if (start.Line < 0 || end.Line < start.Line || end.Line >= document.LineCount) return null;
        var first = document.GetLineByNumber(start.Line + 1);
        var last = document.GetLineByNumber(end.Line + 1);
        if (start.Character < 0 || start.Character > first.Length || end.Character < 0 || end.Character > last.Length) return null;
        return (first.Offset + start.Character, last.Offset + end.Character);
    }

    private void OnSearchTextChanged()
    {
        ResetSearch();
        FindNextCommand.RaiseCanExecutedChanged();
        ReplaceOneCommand.RaiseCanExecutedChanged();
        ReplaceAllCommand.RaiseCanExecutedChanged();
    }

    private void OnShowReplaceChanged()
    {
        OnPropertyChanged(nameof(Title));
    }

    /// <summary>
    /// The active document, if it is one Find can search.
    /// </summary>
    /// <remarks>
    /// Asks for the <em>capability</em> rather than for <c>CodeEditorViewModel</c> by name. The old cast
    /// made "searchable" mean "VB6 code window", which refused the carried-file editor — a genuine text
    /// editor with a genuine buffer — as firmly as it refused the form designer.
    /// </remarks>
    private ISearchableDocument? GetActiveEditor()
    {
        var active = _documentDockService.ActiveDocument as ISearchableDocument;
        return _scopeDocuments is { } documents
            ? active is not null && documents.Contains(active) ? active : documents.FirstOrDefault()
            : active;
    }

    /// <summary>
    /// Says so, instead of returning.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every other way this dialog can fail already speaks — "was not found", "invalid regular
    /// expression". Only the one case that is not the user's fault was mute, and silence there is worse
    /// than useless: a user who presses Find Next on the Object Browser and sees nothing happen cannot
    /// distinguish "this surface has no text to search" from "your term is not in the file", so they
    /// blame the term (hexide-io/HexIDE#363).
    /// </para>
    /// <para>
    /// Reachable at all only because the dialog is modeless. Edit ▸ Find, Replace and F3 are disabled
    /// when nothing searchable is active — VB6's own behaviour — so the dialog cannot be <em>opened</em>
    /// here; but one already open survives a switch to another tab, and its buttons are the path this
    /// covers.
    /// </para>
    /// </remarks>
    private void ReportNothingToSearch()
    {
        _windowManager.MessageBox(
            _localization.GetString("Str.FindReplace.Msg.NothingToSearch"),
            Title,
            MessageBoxButtons.Ok,
            MessageBoxIcon.Information);
    }

    /// <summary>
    /// The other documents the current scope reaches, in the order a search should visit them: onwards
    /// from the active one and round, or backwards from it when searching Up. The active document itself
    /// is not in the list — the caller has already searched it from the caret.
    /// </summary>
    private List<ISearchableDocument> OtherDocumentsInScope(ISearchableDocument active)
    {
        if (Scope is FindScope.CurrentModule or FindScope.CurrentProcedure or FindScope.SelectedText) return [];

        var all = Scope is FindScope.CurrentProject or FindScope.AllProjects
            ? _scopeDocuments ?? []
            : _documentDockService.OpenDocuments.OfType<ISearchableDocument>().ToList();
        if (!all.Contains(active)) all.Insert(0, active);

        var index = all.IndexOf(active);
        if (index < 0) return [];

        var ordered = new List<ISearchableDocument>(Math.Max(all.Count - 1, 0));
        for (var step = 1; step < all.Count; step++)
        {
            var i = Direction == FindDirection.Down
                ? (index + step) % all.Count
                : ((index - step) % all.Count + all.Count) % all.Count;
            ordered.Add(all[i]);
        }

        return ordered;
    }

    /// <summary>
    /// Selects the next match in a multi-document scope or reports that the search has ended.
    /// </summary>
    /// <remarks>
    /// The active document is searched first and, under a multi-document scope, <b>without wrapping</b> —
    /// a wrap there would return to the top of this document before ever reaching the next one, which is
    /// how "All Open Documents" would end up meaning "current module" with extra steps. The wrap happens
    /// once, at the end, after every other document has been exhausted.
    /// </remarks>
    private async Task FindInScope(ISearchableDocument active)
    {
        var others = OtherDocumentsInScope(active);
        // Project scope rebuilds its unopened buffers on every press. The origin is the same
        // project member even if it now has a different buffer or an open editor.
        bool IsOrigin(ISearchableDocument document) =>
            ReferenceEquals(_scopeSearchOrigin, FindProjectDocuments.SearchIdentity(document));
        var origin = ReferenceEquals(_searchDocument, active)
            ? IsOrigin(active) ? active : others.Find(IsOrigin)
            : null;
        var continuing = origin is not null;
        if (origin is null)
        {
            ResetSearch();
            origin = active;
            _scopeSearchOrigin = FindProjectDocuments.SearchIdentity(active);
            RememberSearchStart(active);
        }

        bool Refused(int offset, int length) => active.IsReadOnlyRegion(offset, length)
            || (_wrapped && BeyondWrappedSearch(offset, length));
        var here = FindNext(active.Document, active.CaretOffset, active.SelectionStart, active.SelectionLength,
            allowWrap: false, Refused);
        if (here is { } foundHere)
        {
            _searchDocument = SelectMatch(active, foundHere.offset, foundHere.length);
            return;
        }

        if (!_wrapped)
        {
            foreach (var other in others)
            {
                if (ReferenceEquals(other, origin)) break;
                // Entered at the end for an upward search, so the LAST match in that document is the first
                // one an Up search meets — the same order the user would see stepping through by hand.
                var from = Direction == FindDirection.Down ? 0 : other.Document.TextLength;
                var found = FindNext(other.Document, from, 0, 0, allowWrap: false, other.IsReadOnlyRegion);
                if (found is not { } match) continue;
                _searchDocument = SelectMatch(other, match.offset, match.length);
                return;
            }

            _wrapped = true;
            var end = Direction == FindDirection.Down ? origin.Document.TextLength : 0;
            var wrapped = FindNext(origin.Document, end, 0, 0, allowWrap: true,
                (offset, length) => origin.IsReadOnlyRegion(offset, length) || BeyondWrappedSearch(offset, length));
            if (wrapped is { } foundWrapped)
            {
                _searchDocument = SelectMatch(origin, foundWrapped.offset, foundWrapped.length);
                return;
            }
        }

        await ReportSearchEndAsync(active, continuing);
    }

    private async Task FindInSelectionAsync(ISearchableDocument editor)
    {
        var continuing = ReferenceEquals(_searchDocument, editor);
        var bounds = _bounds!.Value;
        var edge = Direction == FindDirection.Down ? bounds.start : bounds.end;
        var match = FindNext(editor.Document, continuing ? editor.CaretOffset : edge, editor.SelectionStart,
            continuing ? editor.SelectionLength : 0, allowWrap: false, editor.IsReadOnlyRegion);
        if (match is { } found)
        {
            _searchDocument = SelectMatch(editor, found.offset, found.length);
            return;
        }

        var anywhere = FindNext(editor.Document, edge, 0, 0, allowWrap: false, editor.IsReadOnlyRegion);
        await ReportSearchEndAsync(editor, anywhere is not null);
    }

    /// <summary>Shows the match, bringing its document to the front first when it is not the active one.</summary>
    private ISearchableDocument? SelectMatch(ISearchableDocument target, int offset, int length)
    {
        var source = _documentDockService.ActiveDocument as CodeEditorViewModel;
        var destination = Direction == FindDirection.Down ? offset + length : offset;
        if (target is FindProjectDocuments.UnopenedDocument unopened)
        {
            if (unopened.Open() is not { } opened) return null;
            target = opened;
        }
        if (source is not null && (!ReferenceEquals(source, target) || source.CaretOffset != destination))
            source.RecordLastPosition();
        if (!ReferenceEquals(target, _documentDockService.ActiveDocument)
            && target is BaseEditorWindowViewModel window)
        {
            // Activated BEFORE the selection is written, so the view is the front tab by the time it
            // scrolls the match into view.
            _documentDockService.TryActivate<BaseEditorWindowViewModel>(d => ReferenceEquals(d, window));
        }

        // The code window follows each of these at once, so the old length goes first: past the text's end it would throw.
        target.SelectionLength = 0;
        target.SelectionStart = offset;
        target.SelectionLength = length;
        target.CaretOffset = Direction == FindDirection.Down ? offset + length : offset;
        if (Scope == FindScope.SelectedText)
            _lastSelectedMatch = (target, offset, length);
        return target;
    }

    private async Task ExecuteFindNext()
    {
        var editor = GetActiveEditor();
        if (editor is null)
        {
            ReportNothingToSearch();
            return;
        }

        // VB6 refuses a malformed pattern in one box before anything is searched (#5312; oracle,
        // find-next-where-the-next-search-starts.md). Checked once here: each document's search would report it again.
        if (UsePatternMatching && PatternError() is { } error)
        {
            _ = _windowManager.MessageBox(_localization.GetString(error),
                _localization.GetString("Str.FindReplace.Msg.TitleFind"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            return;
        }

        switch (Scope)
        {
            case FindScope.CurrentModule or FindScope.CurrentProcedure:
                await FindInRegionAsync(editor);
                break;
            case FindScope.SelectedText:
                await FindInSelectionAsync(editor);
                break;
            default:
                await FindInScope(editor);
                break;
        }
    }

    private void RememberSearchStart(ISearchableDocument editor) =>
        _searchStart = SearchAnchor(editor.Document, editor.CaretOffset, AnchorMovementType.BeforeInsertion);

    private static TextAnchor SearchAnchor(TextDocument document, int offset, AnchorMovementType movement)
    {
        var anchor = document.CreateAnchor(offset);
        anchor.SurviveDeletion = true;
        anchor.MovementType = movement;
        return anchor;
    }

    private bool BeyondWrappedSearch(int offset, int length) =>
        BeyondWrappedSearch(offset, length, _searchStart!.Offset, Direction);

    private static bool BeyondWrappedSearch(int offset, int length, int start, FindDirection direction) =>
        direction == FindDirection.Down ? offset >= start : offset + length <= start;

    private Task<MessageBoxResult> AskToWrapAsync(FindDirection direction) =>
        _windowManager.MessageBox(
            _localization.GetString(direction == FindDirection.Down
                ? "Str.FindReplace.Msg.WrapDown" : "Str.FindReplace.Msg.WrapUp"),
            buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Question);

    private async Task FindInRegionAsync(ISearchableDocument editor)
    {
        if (!ReferenceEquals(_searchDocument, editor))
        {
            ResetSearch();
            _searchDocument = editor;
            RememberSearchStart(editor);
        }
        bool Refused(int offset, int length) => editor.IsReadOnlyRegion(offset, length)
            || (_wrapped && BeyondWrappedSearch(offset, length));

        var match = FindNext(editor.Document, editor.CaretOffset, editor.SelectionStart, editor.SelectionLength,
            allowWrap: false, Refused);
        if (match is null && !_wrapped)
        {
            var answer = await AskToWrapAsync(Direction);
            if (answer != MessageBoxResult.Yes) return;
            _wrapped = true;
            var from = Direction == FindDirection.Down ? 0 : editor.Document.TextLength + 1;
            match = FindNext(editor.Document, from, 0, 0, allowWrap: false, Refused);
        }
        if (match is { } found)
        {
            SelectMatch(editor, found.offset, found.length);
            return;
        }

        var anywhere = FindNext(editor.Document,
            Direction == FindDirection.Down ? 0 : editor.Document.TextLength + 1,
            0, 0, allowWrap: false, editor.IsReadOnlyRegion);
        await ReportSearchEndAsync(editor, anywhere is not null);
    }

    private async Task ReportSearchEndAsync(ISearchableDocument editor, bool matched)
    {
        ResetSearch();
        if (matched)
            await _windowManager.MessageBox(_localization.GetString("Str.FindReplace.Msg.RegionSearched"),
                buttons: MessageBoxButtons.Ok, icon: MessageBoxIcon.Warning);
        else if (ProtectedMatchesInScope(editor) > 0)
            await _windowManager.MessageBox(
                string.Format(_localization.GetString("Str.FindReplace.Msg.ReadOnlyTextOnly"), SearchText),
                _localization.GetString("Str.FindReplace.Msg.TitleFind"), MessageBoxButtons.Ok, MessageBoxIcon.Information);
        else
            await ReportSearchTextNotFoundAsync();
    }

    private Task<MessageBoxResult> ReportSearchTextNotFoundAsync() =>
        _windowManager.MessageBox(_localization.GetString("Str.FindReplace.Msg.SearchTextNotFound"),
            buttons: MessageBoxButtons.Ok, icon: MessageBoxIcon.Warning);

    private async Task ExecuteReplaceOne()
    {
        var editor = GetActiveEditor();
        if (editor is null)
        {
            ReportNothingToSearch();
            return;
        }

        if (editor is CodeEditorViewModel code && code.RefuseWholeFileWrite()) return;

        // If current selection matches the search, replace it
        if (editor.SelectionLength > 0)
        {
            var selectedText = editor.Document.GetText(editor.SelectionStart, editor.SelectionLength);
            // Never inside the header or a member's attribute lines (#273 task 3.9): VB6 never searched the
            // header, because it was not in the code window, and a match there is text only the IDE changes.
            if (!editor.IsReadOnlyDocument && InBounds(editor.Document, editor.SelectionStart, editor.SelectionLength) && IsMatch(selectedText) && !editor.IsReadOnlyRegion(editor.SelectionStart, editor.SelectionLength))
            {
                var span = ReplaceText.Length == 0
                    ? editor.WidenDeletion(editor.SelectionStart, editor.SelectionLength)
                    : (editor.SelectionStart, editor.SelectionLength);
                editor.Document.Replace(span.Item1, span.Item2, ReplaceText);
                if (Scope == FindScope.SelectedText)
                    _bounds = (_selectionStart!.Offset, _selectionEnd!.Offset);
                else if (_bounds is { } bounds)
                    _bounds = (bounds.start, bounds.end + ReplaceText.Length - span.Item2);
                editor.CaretOffset = editor.SelectionStart + ReplaceText.Length;
                editor.SelectionLength = 0;
            }
        }

        // Find next
        await ExecuteFindNext();
    }

    private async Task ExecuteReplaceAllAsync()
    {
        var editor = GetActiveEditor();
        if (editor is null)
        {
            ReportNothingToSearch();
            return;
        }

        var documents = new List<ISearchableDocument> { editor };
        documents.AddRange(OtherDocumentsInScope(editor));
        if (documents.Count == 1)
        {
            var single = editor is FindProjectDocuments.UnopenedDocument unopened && editor.IsReadOnlyDocument
                ? unopened.Open() : editor;
            if (single is CodeEditorViewModel activeCode && activeCode.RefuseWholeFileWrite()) return;
        }

        if (Scope is FindScope.CurrentModule or FindScope.CurrentProcedure)
        {
            await ReplaceAllInRegionAsync(editor);
            return;
        }

        var leftOut = documents.Count(document => document.IsReadOnlyDocument
            && document is CodeEditorViewModel or FindProjectDocuments.UnopenedDocument
            && FindPrevious(document.Document, document.Document.TextLength, (_, _) => false) is not null);
        var writable = documents.Where(document => !document.IsReadOnlyDocument).ToList();
        var matching = writable.Where(document => FindPrevious(document.Document, document.Document.TextLength,
            document.IsReadOnlyRegion) is not null).ToList();
        if (matching.Count > 1 && await _windowManager.MessageBox(
                _localization.GetString("Str.FindReplace.Msg.ConfirmAcrossFiles"), Title,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != MessageBoxResult.Yes) return;

        var skipped = writable.Sum(ProtectedMatchesIn);
        var targets = matching.Select(document => document is FindProjectDocuments.UnopenedDocument unopened
            ? unopened.Open() : document).OfType<ISearchableDocument>().ToList();

        var count = 0;
        foreach (var target in targets)
            count += ReplaceAllIn(target);

        await ReportReplaceAllAsync(count, skipped, leftOut);
    }

    private async Task ReplaceAllInRegionAsync(ISearchableDocument editor)
    {
        ResetSearch();
        var skipped = editor.IsReadOnlyDocument ? 0 : ProtectedMatchesIn(editor);
        // VB6 asks even when nothing in the scope matches, and No with nothing replaced gives no message at all:
        // it has no "0 replacements" wording (find-next-where-the-next-search-starts.md, B2 to B6).
        var (count, wrapped) = editor.IsReadOnlyDocument ? (0, true) : await ReplaceAllWithWrapAsync(editor);
        if (count == 0 && !wrapped) return;

        await ReportReplaceAllAsync(count, skipped);
    }

    /// <returns>The replacements made, and whether the developer chose to continue from the other end.</returns>
    private async Task<(int Count, bool Wrapped)> ReplaceAllWithWrapAsync(ISearchableDocument editor)
    {
        var doc = editor.Document;
        var direction = Direction;
        // A selected match isn't replaced before the prompt: Down starts past the selection, whichever end holds the
        // caret (B5, B6). Up starts before it (C1, C3). All four rows are in find-next-where-the-next-search-starts.md.
        var offset = editor.SelectionLength == 0 ? editor.CaretOffset
            : editor.SelectionStart + (direction == FindDirection.Down ? editor.SelectionLength : 0);
        var start = SearchAnchor(doc, offset, AnchorMovementType.BeforeInsertion);
        var regionStart = _bounds is { } bounds
            ? SearchAnchor(doc, bounds.start, AnchorMovementType.BeforeInsertion) : null;
        var regionEnd = _bounds is { } span
            ? SearchAnchor(doc, span.end, AnchorMovementType.AfterInsertion) : null;

        doc.UndoStack.StartUndoGroup();
        try
        {
            var count = ReplaceAllIn(editor, (matchOffset, length) =>
                !BeyondWrappedSearch(matchOffset, length, offset, direction));
            if (await AskToWrapAsync(direction) != MessageBoxResult.Yes) return (count, false);
            if (regionStart is not null && regionEnd is not null)
                _bounds = (regionStart.Offset, regionEnd.Offset);
            var wrapStart = start.Offset;
            count += ReplaceAllIn(editor, (matchOffset, length) =>
                BeyondWrappedSearch(matchOffset, length, wrapStart, direction));
            return (count, true);
        }
        finally
        {
            doc.UndoStack.EndUndoGroup();
        }
    }

    private Task<MessageBoxResult> ReportReplaceAllAsync(int count, int skipped, int leftOut = 0)
    {
        if (count == 0 && skipped == 0 && leftOut == 0) return ReportSearchTextNotFoundAsync();

        var message = (leftOut, skipped, count) switch
        {
            (> 0, _, _) => string.Format(_localization.GetString("Str.FindReplace.Msg.ReplacementsWithFilesLeftOut"), count, leftOut),
            (_, > 0, _) => string.Format(_localization.GetString("Str.FindReplace.Msg.ReplacementsSkippingReadOnlyText"), count, skipped),
            (_, _, 1) => _localization.GetString("Str.FindReplace.Msg.RegionSearchedOneReplacement"),
            _ => string.Format(_localization.GetString("Str.FindReplace.Msg.RegionSearchedReplacements"), count)
        };
        if (leftOut > 0 && skipped > 0)
            message += Environment.NewLine + string.Format(
                _localization.GetString("Str.FindReplace.Msg.ReplacementsSkippingReadOnlyText"), count, skipped);
        // VB6's box is titled with the IDE's name, as the wrap prompt is (B1).
        return _windowManager.MessageBox(message, buttons: MessageBoxButtons.Ok, icon: MessageBoxIcon.Information);
    }

    private int ProtectedMatchesInScope(ISearchableDocument active)
    {
        var count = ProtectedMatchesIn(active);
        foreach (var other in OtherDocumentsInScope(active))
            count += ProtectedMatchesIn(other);
        return count;
    }

    private int ProtectedMatchesIn(ISearchableDocument target)
    {
        // Count before any replacement can move the regions or introduce new matches.
        Func<int, int, bool> isReadOnly = target.IsReadOnlyDocument
            ? target.IsReadOnlyRegion
            : target.SnapshotReadOnlyRegions();
        var count = 0;
        var pos = target.Document.TextLength;
        while (pos > 0)
        {
            var match = FindPrevious(target.Document, pos, (offset, length) => !isReadOnly(offset, length));
            if (match is null) break;
            count++;
            pos = match.Value.offset;
        }
        return count;
    }

    private int ReplaceAllIn(ISearchableDocument target, Func<int, int, bool>? outsidePass = null)
    {
        if (target.IsReadOnlyDocument) return 0;
        var doc = target.Document;
        var count = 0;

        doc.BeginUpdate();
        try
        {
            // Search from end to start to preserve offsets. A match inside the header or a member's attribute
            // lines is never found, so never replaced (#273 tasks 3.9 and 3.11): replacing every Command1 in a
            // form's code must not rename the control in its designer block, which only the IDE changes. The
            // regions are found once, and stay true because nothing before a replacement moves.
            var readOnly = target.SnapshotReadOnlyRegions();
            int pos = doc.TextLength;
            Func<int, int, bool> isReadOnly = outsidePass is null ? readOnly
                : (offset, length) => outsidePass(offset, length) || readOnly(offset, length);
            while (pos > 0)
            {
                var result = FindPrevious(doc, pos, isReadOnly);
                if (result is null) break;

                pos = result.Value.offset;
                var span = ReplaceText.Length == 0
                    ? target.WidenDeletion(result.Value.offset, result.Value.length)
                    : (result.Value.offset, result.Value.length);
                doc.Replace(span.Item1, span.Item2, ReplaceText);
                count++;
            }
        }
        finally
        {
            doc.EndUpdate();
        }

        return count;
    }

    /// <param name="allowWrap">
    /// Whether an unsuccessful scan may start again from the other end of this document. False while a
    /// multi-document search is still working through the other documents — see <see cref="FindInScope"/>.
    /// </param>
    /// <param name="isReadOnly">The document's read-only regions; see <see cref="Accepts"/>.</param>
    private (int offset, int length)? FindNext(TextDocument doc, int startOffset, int currentSelectionStart, int currentSelectionLength,
        bool allowWrap, Func<int, int, bool> isReadOnly)
    {
        if (SearchText.Length == 0) return null;

        if (UsePatternMatching)
            return FindNextRegex(doc, startOffset, currentSelectionStart, currentSelectionLength, allowWrap, isReadOnly);

        var comparison = MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        int searchStart;
        if (Direction == FindDirection.Down)
        {
            // Resume at the selection end, regardless of which end holds the caret.
            searchStart = startOffset;
            if (currentSelectionLength > 0)
                searchStart = Math.Min(currentSelectionStart + currentSelectionLength, doc.TextLength);

            // Search forward, skipping matches Accepts refuses
            var pos = searchStart;
            while (pos < doc.TextLength)
            {
                var idx = doc.IndexOf(SearchText, pos, doc.TextLength - pos, comparison);
                if (idx < 0) break;
                if (Accepts(doc, idx, SearchText.Length, isReadOnly))
                    return (idx, SearchText.Length);
                pos = idx + 1;
            }

            // Wrap around from start
            if (allowWrap && searchStart > 0)
            {
                pos = 0;
                while (pos < searchStart)
                {
                    var idx = doc.IndexOf(SearchText, pos, Math.Min(searchStart + SearchText.Length, doc.TextLength) - pos, comparison);
                    if (idx < 0 || idx >= searchStart) break;
                    if (Accepts(doc, idx, SearchText.Length, isReadOnly))
                        return (idx, SearchText.Length);
                    pos = idx + 1;
                }
            }
        }
        else
        {
            searchStart = startOffset - 1;
            var text = doc.Text;
            for (int i = searchStart; i >= 0; i--)
            {
                if (i + SearchText.Length > text.Length) continue;
                // With a selection, resume before it without accepting an overlapping match (#5308).
                if (currentSelectionLength > 0 && i + SearchText.Length > currentSelectionStart) continue;
                var candidate = text.Substring(i, SearchText.Length);
                if (string.Equals(candidate, SearchText, comparison) && Accepts(doc, i, SearchText.Length, isReadOnly))
                    return (i, SearchText.Length);
            }
            // Wrap around from end
            if (allowWrap)
            {
                for (int i = text.Length - SearchText.Length; i > searchStart; i--)
                {
                    var candidate = text.Substring(i, SearchText.Length);
                    if (string.Equals(candidate, SearchText, comparison) && Accepts(doc, i, SearchText.Length, isReadOnly))
                        return (i, SearchText.Length);
                }
            }
        }

        return null;
    }

    private string? PatternError()
    {
        try
        {
            FindWildcardPattern.Translate(SearchText);
            return null;
        }
        catch (ArgumentException exception)
        {
            return exception.Message;
        }
    }

    private (int offset, int length)? FindNextRegex(TextDocument doc, int startOffset, int currentSelectionStart, int currentSelectionLength,
        bool allowWrap, Func<int, int, bool> isReadOnly)
    {
        var options = RegexOptions.IgnoreCase;
        Regex regex;
        try
        {
            regex = new Regex(FindWildcardPattern.Translate(SearchText), options);
        }
        catch (ArgumentException exception)
        {
            _windowManager.MessageBox(
                _localization.GetString(exception.Message),
                _localization.GetString("Str.FindReplace.Msg.TitleFind"),
                MessageBoxButtons.Ok,
                MessageBoxIcon.Warning);
            return null;
        }

        var text = doc.Text;
        int searchFrom = Direction == FindDirection.Down
            ? (currentSelectionLength > 0 ? Math.Min(currentSelectionStart + currentSelectionLength, text.Length) : startOffset)
            : 0;

        if (Direction == FindDirection.Down)
        {
            var match = FirstAccepted(regex, text, searchFrom, doc, isReadOnly, before: text.Length + 1);
            if (match.Success)
                return (match.Index, match.Length);

            // Wrap
            if (allowWrap && searchFrom > 0)
            {
                match = FirstAccepted(regex, text, 0, doc, isReadOnly, before: searchFrom);
                if (match.Success)
                    return (match.Index, match.Length);
            }
        }
        else
        {
            // For reverse, collect every match Accepts takes and find the one before startOffset
            var matches = AcceptedMatches(regex, text, doc, isReadOnly);
            for (int i = matches.Count - 1; i >= 0; i--)
            {
                if (matches[i].Index < startOffset)
                    return (matches[i].Index, matches[i].Length);
            }
            // Wrap
            if (allowWrap)
            {
                for (int i = matches.Count - 1; i >= 0; i--)
                {
                    if (matches[i].Index >= startOffset)
                        return (matches[i].Index, matches[i].Length);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The first match at or after <paramref name="from"/> that <see cref="Accepts"/> takes and that starts
    /// before <paramref name="before"/>, or an unsuccessful match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Walked, not taken.</b> The first match may be one Accepts refuses, and the one the developer wants
    /// can still be further on. Taking only the first used to report "not found" whenever it failed Whole
    /// Word, and would do so whenever it sat in the header.
    /// </para>
    /// <para>
    /// <b>A refused match is stepped past by one character, not by its length.</b> <c>NextMatch</c> resumes
    /// at the end of the match it was given, so a refused match hides any match overlapping it. A pattern
    /// such as <c>Total*</c> first matches inside <c>Subtotal = Total + 1</c>, which Whole Word refuses.
    /// Resuming after it would miss the whole-word <c>Total</c> inside that match. The plain scan has always
    /// stepped by one, and this is the same stepping.
    /// </para>
    /// </remarks>
    private Match FirstAccepted(Regex regex, string text, int from, TextDocument doc, Func<int, int, bool> isReadOnly,
        int before)
    {
        var match = regex.Match(text, from);
        while (match.Success && match.Index < before && !Accepts(doc, match.Index, match.Length, isReadOnly))
            match = StepPast(regex, text, match);
        return match.Success && match.Index < before ? match : Match.Empty;
    }

    /// <summary>
    /// Every match <see cref="Accepts"/> takes, in order: a taken match is followed by the next that does not
    /// overlap it, and a refused one by any that starts after its first character.
    /// </summary>
    /// <remarks>See <see cref="FirstAccepted"/> for why a refused match is stepped past by one character.</remarks>
    private List<Match> AcceptedMatches(Regex regex, string text, TextDocument doc, Func<int, int, bool> isReadOnly)
    {
        var accepted = new List<Match>();
        var match = regex.Match(text, 0);
        while (match.Success)
        {
            if (Accepts(doc, match.Index, match.Length, isReadOnly))
            {
                accepted.Add(match);
                match = match.NextMatch();
            }
            else
            {
                match = StepPast(regex, text, match);
            }
        }
        return accepted;
    }

    private static Match StepPast(Regex regex, string text, Match refused) =>
        refused.Index < text.Length ? regex.Match(text, refused.Index + 1) : Match.Empty;

    private (int offset, int length)? FindPrevious(TextDocument doc, int beforeOffset, Func<int, int, bool> isReadOnly)
    {
        if (SearchText.Length == 0) return null;

        if (UsePatternMatching)
        {
            var options = RegexOptions.IgnoreCase;
            try
            {
                var regex = new Regex(FindWildcardPattern.Translate(SearchText), options);
                var matches = AcceptedMatches(regex, doc.Text, doc, isReadOnly);
                for (int i = matches.Count - 1; i >= 0; i--)
                {
                    if (matches[i].Index < beforeOffset)
                        return (matches[i].Index, matches[i].Length);
                }
            }
            catch (ArgumentException)
            {
                return null;
            }
            return null;
        }

        var comparison = MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var text = doc.Text;
        for (int i = Math.Min(beforeOffset - 1, text.Length - SearchText.Length); i >= 0; i--)
        {
            if (i + SearchText.Length > text.Length) continue;
            var candidate = text.Substring(i, SearchText.Length);
            if (string.Equals(candidate, SearchText, comparison) && Accepts(doc, i, SearchText.Length, isReadOnly))
                return (i, SearchText.Length);
        }

        return null;
    }

    /// <summary>
    /// Whether a match of the search text at <paramref name="offset"/> is one to report: a whole word when
    /// Whole Word is on, and not in a read-only region.
    /// </summary>
    /// <remarks>
    /// <b>One test at every place a match is yielded</b>: forward, backward, both wraps, plain and pattern,
    /// and Replace All's backward walk. A region is the header or a member's attribute lines (#273 task
    /// 3.11). VB6's Find never searched the header, because the header was not in its code window, and a
    /// search that stopped there now would land on text the developer cannot change, often inside a fold.
    /// A form held read-only as a whole is not a region, so Find still searches all of it.
    /// </remarks>
    private bool Accepts(TextDocument doc, int offset, int length, Func<int, int, bool> isReadOnly) =>
        InBounds(doc, offset, length) && CheckWholeWord(doc, offset, length) && !isReadOnly(offset, length);

    private bool InBounds(TextDocument doc, int offset, int length) =>
        _bounds is not { } bounds || !ReferenceEquals(doc, _boundedDocument?.Document)
        || (offset >= bounds.start && offset + length <= bounds.end);

    private bool CheckWholeWord(TextDocument doc, int offset, int length)
    {
        if (!WholeWordOnly) return true;
        var text = doc.Text;
        if (offset > 0 && char.IsLetterOrDigit(text[offset - 1])) return false;
        int end = offset + length;
        if (end < text.Length && char.IsLetterOrDigit(text[end])) return false;
        return true;
    }

    private bool IsMatch(string text)
    {
        if (UsePatternMatching)
        {
            var options = RegexOptions.IgnoreCase;
            try
            {
                return Regex.IsMatch(text, $"^{FindWildcardPattern.Translate(SearchText)}$", options);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        var comparison = MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return string.Equals(text, SearchText, comparison);
    }
}
