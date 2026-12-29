using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using HexIDE.Controls;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Tools.ObjectBrowser;
using Serilog;
using LspLocation = HexIDE.Lsp.Messages.Location;

namespace HexIDE.Forms.Views;

public interface IEditorDocumentQueries
{
    Task FlushDocumentAsync(CancellationToken ct = default);
    Task<CompletionItem[]> RequestCompletionAsync(Position position, CancellationToken ct = default);
    Task<CompletionItem?> ResolveCompletionItemAsync(CompletionItem item, CancellationToken ct);
    Task<CompletionItem[]> RequestCompletionForTriggerAsync(Position position, string triggerCharacter, CancellationToken ct = default);
    IReadOnlyList<string> CompletionTriggerCharacters { get; }
    Task<SignatureHelp?> RequestSignatureHelpAsync(Position position, CancellationToken ct = default, string? triggerCharacter = null);
    IReadOnlyList<string> SignatureHelpTriggerCharacters { get; }
    string? DocumentUri { get; }
    Task<HoverResult?> RequestHoverAsync(Position position, CancellationToken ct = default);
    Task<TextEdit[]> RequestFormattingAsync(CancellationToken ct = default);
    Task<TextEdit[]> RequestRangeFormattingAsync(HexIDE.Lsp.Messages.Range range, CancellationToken ct = default);
}

internal interface IEditorNavigationQueries : IEditorDocumentQueries
{
    string? NavigationDocumentUri => DocumentUri;
    Task<DocumentHighlight[]?> RequestDocumentHighlightAsync(Position position, CancellationToken ct);
    Task<LspLocation[]?> RequestDefinitionAsync(Position position, CancellationToken ct);
    Task<LspLocation[]?> RequestDeclarationAsync(Position position, CancellationToken ct);
}

internal interface IEditorCompletionRules
{
    bool IsCompletionBlocked() => false;
    bool TryDeferCompletion(TextDocument document, IReadOnlyList<CompletionEdit> edits, int mainOffset,
        Key key, Func<int, bool> apply) => false;
    /// <summary>
    /// An item was refused, and <paramref name="key"/> accepted it. True takes the key with it. That's for where the key would go on to
    /// ask about a reset by itself. Otherwise what was typed stays typed.
    /// </summary>
    bool OnCompletionRefused(Key key) => false;
    bool MayOpenCompletion();
    bool LettersOpenCompletion { get; }
    bool LettersSelect { get; }
    /// <summary>Whether two spellings that differ only in case are one name.</summary>
    bool IgnoresCase => false;
    /// <summary>Whether the word that begins there is a name being made up, or would be with <paramref name="item"/> in its place (#8707).</summary>
    bool IsNewName(int offset, string? item = null) => false;
    /// <summary>Whether <paramref name="word"/> can lead to <paramref name="item"/>. A list that a letter opened goes when it leads to none (#8707).</summary>
    bool Fits(string item, string word) => item.StartsWith(word, StringComparison.OrdinalIgnoreCase);
    bool RefusesTyping(int offset, int length);
    bool Commits(Key key);
    bool HandlesReturn { get; }
    bool CompletionAtWordStart { get; }
    IReadOnlyList<string>? FixedSignatureTriggers { get; }
}

internal readonly record struct CompletionEdit(int Offset, int Length, string Text, string? RemovedText = null);

/// <summary>Language-server interactions attached to one text area, with editor-specific editing rules.</summary>
internal sealed class EditorLanguageFeatures : IDisposable
{
    internal EditorHoverFeatures? Hover { get; private set; }
    private readonly CancellationTokenSource lifetime = new();
    private readonly TextArea area;
    private readonly IEditorNavigationQueries queries;
    private readonly IEditorCompletionRules rules;
    private readonly Action? dismissHover;
    private readonly Action<CompletionWindow?>? completionChanged;
    private CompletionWindow? _completionWindow;
    private ICompletionData? _outlinedItem;
    private bool _selectCompletionMatch;
    // A letter opened the list, or asked for the one that's on its way. Nobody asked for it, so it goes when the word is finished.
    private bool _openedByLetter;
    // Where the word begins that the list, open or on its way, was asked for.
    private int _completionStart;
    private OverloadInsightWindow? _insightWindow;
    private CancellationTokenSource? _completionCts;
    private CancellationTokenSource? _signatureCts;
    private DocumentHighlightRenderer? _highlightRenderer;
    private CancellationTokenSource? _highlightCts;
    private Task _completionShown = Task.CompletedTask;
    private Task _signatureShown = Task.CompletedTask;
    internal Task PendingRequests => Task.WhenAll(_completionShown, _signatureShown);
    internal IReadOnlyList<Avalonia.Controls.Primitives.Popup> OpenPopups =>
        new Avalonia.Controls.Primitives.Popup?[] { _completionWindow, _insightWindow }
            .Concat(CompletionSnippet.OpenChoiceWindows(area)).Where(p => p is { IsOpen: true }).Select(p => p!).ToList();

    public EditorLanguageFeatures(TextArea area, IEditorNavigationQueries queries, IEditorCompletionRules rules,
        Action? dismissHover = null, Action<CompletionWindow?>? completionChanged = null, bool handleInput = true)
    {
        this.area = area;
        this.queries = queries;
        this.rules = rules;
        this.dismissHover = dismissHover;
        this.completionChanged = completionChanged;
        if (handleInput)
        {
            area.TextEntering += OnTextEntering;
            area.TextEntered += OnTextEntered;
            area.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        }
    }

    public void AttachHover(AvaloniaEdit.TextEditor editor, Func<IReadOnlyList<HexIDE.Controls.LspMarker>> markers,
        Func<HexIDE.Controls.LspMarker, Control>? diagnosticContent, Action<Uri> openUri,
        Action? cancelHover = null, bool handlePointer = true)
    {
        Hover?.Dispose();
        Hover = new EditorHoverFeatures(editor, queries, markers, diagnosticContent, openUri, cancelHover, handlePointer);
    }

    public async Task FormatAsync(bool selection, Action<IReadOnlyList<TextEdit>> apply, Func<bool> refuse)
    {
        if (refuse()) return;
        var document = area.Document;
        var before = document.Text;
        var start = document.GetLocation(selection ? area.Selection.SurroundingSegment.Offset : 0);
        var end = document.GetLocation(selection ? area.Selection.SurroundingSegment.EndOffset : 0);
        var range = new HexIDE.Lsp.Messages.Range(new(start.Line - 1, start.Column - 1), new(end.Line - 1, end.Column - 1));
        var token = lifetime.Token;
        try
        {
            await queries.FlushDocumentAsync(token);
            var edits = selection ? await queries.RequestRangeFormattingAsync(range, token) : await queries.RequestFormattingAsync(token);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!token.IsCancellationRequested && ReferenceEquals(area.Document, document) && document.Text == before
                    && edits.Length > 0 && !refuse()) apply(edits);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Debug("[formatting] {ErrorMessage}", ex.Message); }
    }

    public void AttachHighlights(TextEditor editor)
    {
        // Document highlights (background renderer, behind squiggles)
        _highlightRenderer = new DocumentHighlightRenderer(editor);
        area.TextView.BackgroundRenderers.Insert(0, _highlightRenderer);
        area.Caret.PositionChanged += OnCaretMovedForHighlight;
    }

    private void OnCaretMovedForHighlight(object? sender, EventArgs e)
    {
        _highlightRenderer?.Clear();

        _highlightCts?.Cancel();
        _highlightCts?.Dispose();
        _highlightCts = new CancellationTokenSource();
        var token = _highlightCts.Token;

        var caret = area.Caret.Position;
        var lspPos = new Position(caret.Line - 1, caret.Column - 1);
        _ = RequestHighlightsAsync(lspPos, token);
    }

    private async Task RequestHighlightsAsync(Position position, CancellationToken token)
    {
        try
        {
            await Task.Delay(500, token);
            if (token.IsCancellationRequested) return;

            var highlights = await queries.RequestDocumentHighlightAsync(position, token);
            if (token.IsCancellationRequested || highlights is null || highlights.Length == 0) return;

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested || _highlightRenderer is null) return;
                var doc = area.Document;
                var segments = new List<(int, int)>();
                foreach (var h in highlights)
                {
                    var startLine = doc.GetLineByNumber(h.Range.Start.Line + 1);
                    var endLine   = doc.GetLineByNumber(h.Range.End.Line + 1);
                    int start = startLine.Offset + h.Range.Start.Character;
                    int end   = endLine.Offset   + h.Range.End.Character;
                    if (start >= 0 && end <= doc.TextLength && start <= end)
                        segments.Add((start, end));
                }
                _highlightRenderer.SetHighlights(segments);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Debug("[highlight] {ErrorMessage}", ex.Message);
        }
    }

    public Task GoToDefinitionAsync(TextEditor editor, Action<string, int, int> navigate, Action? recordLastPosition = null)
        => GoToLocationAsync(editor, "definition", queries.RequestDefinitionAsync, navigate, recordLastPosition);

    public Task GoToDeclarationAsync(TextEditor editor, Action<string, int, int> navigate)
        => GoToLocationAsync(editor, "declaration", queries.RequestDeclarationAsync, navigate);

    public async Task GoToLocationAsync(TextEditor editor, string what,
        Func<Position, CancellationToken, Task<LspLocation[]?>> request, Action<string, int, int> navigate,
        Action? recordLastPosition = null, Action<LspLocation[]>? showLocations = null)
    {
        var caret = area.Caret.Position;
        var position = new Position(caret.Line - 1, caret.Column - 1);
        var token = lifetime.Token;
        try
        {
            await queries.FlushDocumentAsync(token);
            token.ThrowIfCancellationRequested();
            var locations = await request(position, token);

            if (locations is not { Length: > 0 })
                return;

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested) return;
                if (locations.Length > 1 && showLocations is not null)
                {
                    showLocations(locations);
                    return;
                }

                var loc = locations[0];
                var target = CodeEditorClientActions.EditorLocation(loc.Range.Start);
                var targetLine = target.Line;
                var targetCol = target.Column - 1;

                // AreSame, not ==. A server may normalise the URI it echoes — a lower-cased drive letter
                // is the measured case (#236) — and an ordinal compare then reads "same file" as "some
                // other file", quietly sending this through the cross-file branch instead. #236's fix
                // reached the diagnostics path and never reached this one.
                if (IsThisDocument(loc.Uri, queries.NavigationDocumentUri))
                {
                    // Same file — move caret directly
                    if (targetLine >= 1 && targetLine <= editor.Document.LineCount)
                    {
                        var lineObj = editor.Document.GetLineByNumber(targetLine);
                        var offset = Math.Min(lineObj.Offset + targetCol, lineObj.EndOffset);
                        if (offset != editor.CaretOffset) recordLastPosition?.Invoke();
                        editor.Select(offset, 0);
                        editor.ScrollToLine(targetLine);
                        editor.Focus();
                    }
                }
                else
                {
                    // Cross-file: ask the VM to navigate (uses IEditorService)
                    navigate(loc.Uri, targetLine, targetCol + 1);
                }
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Debug("[{What}] {ErrorMessage}", what, ex.Message);
        }
    }

    // A server may also name the file through its real path. clangd resolves links, so a file opened as
    // /var/folders/... on macOS, where /var links to /private/var, comes back as /private/var/folders/...,
    // and AreSame alone sent that through the cross-file branch (#6334). So both paths are followed through
    // links, only here, on a navigation, since it reads the disk. A location names whatever path the server
    // chooses, so the walk is LocalPath.Follow's, which touches nothing past a step that leaves this computer.
    private static bool IsThisDocument(string location, string? document)
    {
        if (LspDocumentUri.AreSame(location, document)) return true;
        if (document is null
            || !Uri.TryCreate(location, UriKind.Absolute, out var target) || !target.IsFile
            || !Uri.TryCreate(document, UriKind.Absolute, out var open) || !open.IsFile)
            return false;
        return RealPath(target.LocalPath) is { } found && RealPath(open.LocalPath) is { } own
            && HexIDE.IO.HostFilePath.Comparer.Equals(found, own);

        // A path that isn't fully qualified isn't followed. Off Windows, a URI naming another machine reads as
        // \\host\share\..., which would otherwise be taken as a file in the current folder.
        static string? RealPath(string path)
        {
            if (!Path.IsPathFullyQualified(path)) return null;
            try
            {
                return HexIDE.IO.LocalPath.Follow(HexIDE.IO.LocalPath.FullPath(path), null) is { Stays: true } followed
                    ? HexIDE.IO.LocalPath.ExpandedIfLocal(followed.Path)
                    : null;
            }
            catch (ArgumentException) { return null; }
        }
    }

    public void CloseCompletion()
    {
        _completionCts?.Cancel();
        _completionWindow?.Close();
    }

    /// <summary>
    /// Ends the snippet being filled in, if there is one: its field navigation, its linked fields and its choice picker.
    /// </summary>
    public void EndSnippet() => CompletionSnippet.Deactivate(area);

    public void CloseCompletionAndChoices()
    {
        CloseCompletion();
        foreach (var window in CompletionSnippet.OpenChoiceWindows(area).ToArray())
            window.Close();
    }

    public void OnTextEntering(object? sender, TextInputEventArgs e)
    {
        if (e.Text is not { Length: > 0 }) return;
        Hover?.Dismiss();
        entering = e;
        var ch = e.Text[0];
        if (!char.IsLetterOrDigit(ch) && ch != '_') CloseCompletion();
    }

    // What's being typed at the moment, for a list to tell it from a paste.
    private TextInputEventArgs? entering;

    public void OnTextEntered(object? sender, TextInputEventArgs e)
    {
        entering = null;
        if (e.Text is not { Length: > 0 }) return;
        var ch = e.Text[0];
        if (char.IsLetter(ch))
        {
            if (rules.LettersOpenCompletion || RefreshesCompletion) TriggerCompletion(typedLetter: true);
        }
        else if (queries.CompletionTriggerCharacters.Contains(e.Text)) TriggerCompletion(e.Text);
        if ((rules.FixedSignatureTriggers ?? queries.SignatureHelpTriggerCharacters).Contains(e.Text))
            TriggerSignatureHelp(e.Text);
        if (rules.FixedSignatureTriggers is not null && ch == ')') CloseInsightWindowIfBalanced();
    }

    public void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!rules.MayOpenCompletion()) CloseCompletion();
        // VB6 (#8290): Home and End close the list and move the caret, with Shift and Ctrl too. The list's own handler takes
        // them to its first and last item, which Enter then put in place of the word just typed.
        if (e.Key is Key.Home or Key.End) CloseCompletion();
        // An open list takes Esc itself, behind this, and nothing under it hears that one: a snippet goes on, and parameter info stays. Here a list is still on
        // its way, and it would open all the same (#8317).
        if (e.Key == Key.Escape && _completionWindow is null) CloseCompletion();
        // Shift+Enter does what Enter does, as in VB6 (measured, #8317).
        if (e.KeyModifiers != KeyModifiers.None && (e.Key, e.KeyModifiers) != (Key.Return, KeyModifiers.Shift)) return;
        if (e.Key == Key.Return && CompletionSnippet.OpenChoiceWindows(area).FirstOrDefault() is { } choice)
        {
            choice.CompletionList.RequestInsertion(e);
            e.Handled = true;
            return;
        }
        // VB6 (#3056): with an item outlined and nothing selected, the first arrow selects the outlined item. Without
        // this, the list's own handler steps from no selection to the top of the list.
        if (e.Key is Key.Down or Key.Up && _completionWindow is { } open && open.CompletionList.SelectedItem is null
            && _outlinedItem is { } outlined)
        {
            open.CompletionList.SelectedItem = outlined;
            open.CompletionList.ScrollIntoView(outlined);
            e.Handled = true;
            return;
        }
        if (_completionWindow is not { } completion || !rules.Commits(e.Key)) return;
        if (e.Key == Key.Tab && completion.CompletionList.SelectedItem is null)
        {
            if (TakenByTab(completion) is not { } taken)
            {
                completion.Close();
                return;
            }
            completion.CompletionList.SelectedItem = taken;
        }
        // Enter on a finished word is a new line, also where the editor's Enter takes an item without one (#8317).
        if (e.Key == Key.Return && rules.HandlesReturn && IsWhole(completion.CompletionList.SelectedItem))
        {
            completion.Close();
            return;
        }
        var hasSelection = completion.CompletionList.SelectedItem is not null;
        if (hasSelection) completion.CompletionList.RequestInsertion(e);
        else completion.Close();
        if (e.Key == Key.Tab || (e.Key == Key.Return && rules.HandlesReturn && hasSelection)) e.Handled = true;
    }

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        Hover?.Dispose();
        Hover = null;
        area.Caret.PositionChanged -= OnCaretMovedForHighlight;
        _highlightCts?.Cancel();
        _highlightCts?.Dispose();
        if (_highlightRenderer is not null)
        {
            area.TextView.BackgroundRenderers.Remove(_highlightRenderer);
            _highlightRenderer = null;
        }
        area.TextEntering -= OnTextEntering;
        area.TextEntered -= OnTextEntered;
        area.RemoveHandler(Avalonia.Input.InputElement.KeyDownEvent, OnKeyDown);
        CloseCompletion();
        _completionCts?.Dispose();
        _signatureCts?.Cancel();
        _signatureCts?.Dispose();
        _insightWindow?.Close();
        CompletionSnippet.Deactivate(area);
    }

    // A letter of another word goes on with no list, neither with one on its way (#9095).
    private bool RefreshesCompletion => (_completionWindow is not null
            || (!_completionShown.IsCompleted && _completionCts is { IsCancellationRequested: false }))
        && CompletionWord(area).Start == _completionStart;

    public void TriggerCompletion(string? triggerCharacter = null, bool completeWord = false, bool typedLetter = false)
    {
        if (!rules.MayOpenCompletion())
        {
            _completionCts?.Cancel();
            _completionWindow?.Close();
            return;
        }

        // Letters refresh an existing list (or its pending request) without changing how it was opened.
        var refreshesCompletion = RefreshesCompletion;
        _openedByLetter = typedLetter && (!refreshesCompletion || _openedByLetter);
        _selectCompletionMatch = !_openedByLetter || rules.LettersSelect;

        _completionCts?.Cancel();
        _completionCts?.Dispose();
        _completionCts = new CancellationTokenSource();
        var token = _completionCts.Token;

        var (start, _) = CompletionWord(area);
        _completionStart = start;
        if (_openedByLetter && rules.IsNewName(start))
        {
            CloseCompletion();
            return;
        }
        var location = area.Document.GetLocation(rules.CompletionAtWordStart ? start : area.Caret.Offset);
        var lspPos = new Position(location.Line - 1, location.Column - 1);
        _completionShown = ShowCompletionAsync(lspPos, start, token, triggerCharacter, completeWord, _selectCompletionMatch, _openedByLetter);
    }

    private async Task ShowCompletionAsync(Position position, int wordStart, CancellationToken token,
        string? triggerCharacter, bool completeWord, bool selectMatch, bool openedByLetter)
    {
        try
        {
            // The document change is debounced 300ms, but completion needs the current source.
            await queries.FlushDocumentAsync(token);
            if (token.IsCancellationRequested) return;

            var items = triggerCharacter is null
                ? await queries.RequestCompletionAsync(position, token)
                : await queries.RequestCompletionForTriggerAsync(position, triggerCharacter, token);
            if (token.IsCancellationRequested || items.Length == 0) return;

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested || !rules.MayOpenCompletion()) return;
                // The caret has gone on to another word or line meanwhile, and the list was for the one it left (#8317).
                if (CompletionWord(area).Start != wordStart) return;

                // If a window is already open, close it first. It goes to make room, so the request that replaces it stands.
                var replaced = _completionWindow;
                _completionWindow = null;
                replaced?.Close();
                if (openedByLetter && !IsOfUse(Sorted(items, rules.RefusesTyping, requestPosition: position, rules: rules).ToList(), items)) return;

                Hover?.Dismiss();
                dismissHover?.Invoke();

                if (completeWord)
                {
                    var (start, end) = CompletionWord(area);
                    var typed = Typed(area);
                    var matches = Sorted(items, rules.RefusesTyping, () => queries.DocumentUri, position, rules.IsCompletionBlocked, rules)
                        .Where(data => typed(data) is var word && word.Any(char.IsLetterOrDigit) && data.Text.StartsWith(word, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (matches.Length == 1)
                    {
                        matches[0].Complete(area, new TextSegment { StartOffset = start, Length = end - start }, EventArgs.Empty);
                        return;
                    }
                }
                var window = _completionWindow = new CompletionWindow(area);
                TakeWhatIsClicked(window);
                completionChanged?.Invoke(window);
                FillCompletionList(window, items, rules.RefusesTyping, () => queries.DocumentUri, position,
                    selectMatch ? null : item => _outlinedItem = item, rules.IsCompletionBlocked, rules);
                ResolveSelectedCompletion(window);
                OutlineWhatTabTakes(window);
                if (openedByLetter) area.Caret.PositionChanged += CloseWhenOfNoUse;
                var document = area.Document;
                document.Changed += CloseWhenNotTyped;

                window.Closed += (_, _) =>
                {
                    area.Caret.PositionChanged -= CloseWhenOfNoUse;
                    document.Changed -= CloseWhenNotTyped;
                    _outlinedItem = null;
                    completionChanged?.Invoke(null);
                    if (!ReferenceEquals(_completionWindow, window)) return;
                    // Somebody closed it, with Esc or by going elsewhere, so the one that a letter has asked for since doesn't open either (#8317).
                    _completionWindow = null;
                    _completionCts?.Cancel();
                };
                window.Show();

                // A digit, an underscore and Backspace can finish a word too, and ask for no new list.
                void CloseWhenOfNoUse(object? sender, EventArgs e)
                {
                    if (!IsOfUse(window.CompletionList.CompletionData, items)) window.Close();
                }

                // A paste, a drop or an undo beside the list. It would stretch itself over the new text, and Enter put an item in place of all of it.
                void CloseWhenNotTyped(object? sender, DocumentChangeEventArgs e)
                {
                    if (e.InsertionLength > 0 && entering is not { Handled: false }) window.Close();
                }
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Debug("[completion] {ErrorMessage}", ex.Message);
        }
    }

    /// <summary>Whether a list that a letter opened has something for the word at the caret: an item it can lead to, and not that very word (#8317, #8707).</summary>
    private bool IsOfUse(IList<ICompletionData> list, CompletionItem[] items)
    {
        var typed = Typed(area);
        if (!list.Any(data => typed(data) is { Length: > 0 } word && rules.Fits(data.Text, word)))
            return false;
        var match = SelectionFor(list, typed, items, rules.IgnoresCase);
        // `Private c` can still become Const, but not Call, which Tab would take (#8707).
        return match is null || !IsWhole(match) && !rules.IsNewName(CompletionWord(area).Start, match.Text);
    }

    /// <summary>
    /// What has been typed is this item already, and taking the item would change nothing (#8317). A snippet with fields, and an item that writes something
    /// elsewhere too, such as an import, still has something to give. Many servers mark every item a snippet.
    /// </summary>
    private bool IsWhole(ICompletionData? data) =>
        data is VbCompletionData { Item: { AdditionalTextEdits: null or { Length: 0 } } item }
        && string.Equals(item.TextEdit?.NewText ?? item.InsertText ?? item.Label, Typed(area)(data),
            rules.IgnoresCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>
    /// What has been typed of an item: the word around the caret, and what stands before it from where the item's own range begins, as the <c>background-</c> of a
    /// CSS name. A server's text to look for is the one for that range.
    /// </summary>
    private static Func<ICompletionData, string> Typed(TextArea area)
    {
        var (start, end) = CompletionWord(area);
        var line = area.Document.GetLineByOffset(start);
        var texts = new Dictionary<int, string>();
        return data =>
        {
            var from = data is VbCompletionData { Item.TextEdit: { } edit, AskedAt: { } asked } && (edit.Range ?? edit.Insert) is { Start: { } first }
                && first.Line == asked.Line && first.Line == line.LineNumber - 1 && first.Character >= 0 ? Math.Min(line.Offset + first.Character, start) : start;
            if (!texts.TryGetValue(from, out var text))
                texts[from] = text = area.Document.GetText(from, end - from);
            return text;
        };
    }

    private static IEnumerable<ICompletionData> Sorted(CompletionItem[] items, Func<int, int, bool> refusesTyping, Func<string?>? documentUri = null,
        Position? requestPosition = null, Func<bool>? isCompletionBlocked = null, IEditorCompletionRules? rules = null) =>
        // In a language whose names have no case, VB6's order: alphabetical as in a dictionary, whatever the case (measured, #9087). A server's own sortText is taken as it is.
        items.OrderBy(item => item.SortText ?? item.Label, rules?.IgnoresCase == true && items.All(item => item.SortText is null)
                ? StringComparer.CurrentCultureIgnoreCase : StringComparer.Ordinal)
            .Select(item => new VbCompletionData(item, refusesTyping, documentUri, requestPosition, isCompletionBlocked, rules));

    /// <summary>
    /// The item that Tab puts in while none is selected: the outlined one, or the first in a list opened by a dot or Ctrl+Space, as VB6's is. Typing a letter
    /// opens a list VB6 doesn't, so a word that matches nothing in it is the person's own. Outside VB it's the first that has the word's letters.
    /// </summary>
    private ICompletionData? TakenByTab(CompletionWindow window)
    {
        if (_outlinedItem is not null || !_selectCompletionMatch)
            return _outlinedItem;
        var typed = Typed(area);
        return window.CompletionList.CompletionData.FirstOrDefault(data => !rules.LettersSelect || rules.Fits(data.Text, typed(data)));
    }

    /// <summary>Has a click or a tap on an item take it. By itself the library takes the selected one at any press in the list, the scroll bar's too.</summary>
    private static void TakeWhatIsClicked(CompletionWindow window)
    {
        window.CompletionList.CompletionAcceptAction = CompletionAcceptAction.DoubleTapped;
        window.Opened += (_, _) => window.CompletionList.ListBox?.AddHandler(InputElement.TappedEvent, (sender, e) =>
        {
            if ((e.Source as Avalonia.Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { } clicked
                || ((ListBox)sender!).ItemFromContainer(clicked) is not ICompletionData item) return;
            window.CompletionList.SelectedItem = item;
            window.CompletionList.RequestInsertion(e);
        });
    }

    /// <summary>Draws a dotted outline around that item, as VB6 does, until one is selected (#9086).</summary>
    private void OutlineWhatTabTakes(CompletionWindow window)
    {
        window.Opened += (_, _) =>
        {
            if (window.CompletionList.ListBox is not { } list) return;
            void Mark(Control item)
            {
                var outlined = list.SelectedItem is null && list.ItemFromContainer(item) is { } data && ReferenceEquals(data, TakenByTab(window));
                AdornerLayer.SetAdorner(item, !outlined ? null : new Avalonia.Controls.Shapes.Rectangle
                {
                    [!Avalonia.Controls.Shapes.Shape.StrokeProperty] = item[!TemplatedControl.ForegroundProperty],
                    StrokeThickness = 1,
                    StrokeDashArray = [1, 1],
                    IsHitTestVisible = false,
                });
            }
            void MarkAll()
            {
                foreach (var item in list.GetRealizedContainers().ToArray()) Mark(item);
            }
            void Moved(object? sender, EventArgs e) => MarkAll();
            list.ContainerPrepared += (_, e) => Mark(e.Container);
            list.SelectionChanged += (_, _) => MarkAll();
            area.Caret.PositionChanged += Moved;
            window.Closed += (_, _) => area.Caret.PositionChanged -= Moved;
            MarkAll();
        };
    }

    private void ResolveSelectedCompletion(CompletionWindow window)
    {
        var list = window.CompletionList;
        VbCompletionData? selected = null;
        var requested = new HashSet<VbCompletionData>();
        CancellationTokenSource? request = null;

        async void SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            var item = list.SelectedItem as VbCompletionData;
            if (ReferenceEquals(item, selected)) return;
            selected = item;
            CancelResolve();
            if (item is null || !requested.Add(item)) return;

            request = new CancellationTokenSource();
            var token = request.Token;
            try
            {
                var resolved = await queries.ResolveCompletionItemAsync(item.Item, token);
                if (resolved is null || token.IsCancellationRequested) return;
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested || !window.IsOpen || !ReferenceEquals(list.SelectedItem, item))
                        return;
                    item.SetResolvedDescription(resolved);
                    // AvaloniaEdit reads Description on selection changes. Refresh the existing tooltip
                    // through that handler without clearing or moving the actual selection.
                    var empty = Array.Empty<object>();
                    list.RaiseEvent(new SelectionChangedEventArgs(SelectingItemsControl.SelectionChangedEvent, empty, empty));
                }, DispatcherPriority.Normal);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Log.Debug("[completion resolve] {ErrorMessage}", ex.Message);
            }
            finally
            {
                // Moving on cancels the request, so an item passed over on the way down the list is asked again when
                // it is selected again. Only an answer, or a server's refusal, counts as its one resolve.
                if (token.IsCancellationRequested) requested.Remove(item);
            }
        }

        void CancelResolve()
        {
            request?.Cancel();
            request?.Dispose();
            request = null;
        }

        list.SelectionChanged += SelectionChanged;
        window.Closed += (_, _) =>
        {
            list.SelectionChanged -= SelectionChanged;
            CancelResolve();
        };
    }

    /// <summary>
    /// The item the word around the caret selects, ignoring case: one the whole word matches, ahead of an earlier one it
    /// only starts (#3613), and otherwise the first it starts. Within each, a preselected item comes first. An empty or
    /// unmatched word selects nothing. Where case tells names apart, the one that's spelt like the word comes before all others (#8317).
    /// </summary>
    /// <remarks>
    /// Ordinal order lists <c>Xor</c> before <c>x</c>, so a first-prefix rule turned a typed, declared <c>x</c> into
    /// <c>Xor</c> on Space. In any case-insensitive alphabetical list a whole-word match sorts ahead of every longer
    /// item it starts, so this agrees with a sorted member list; which of several longer items wins is left as it was.
    /// </remarks>
    internal static ICompletionData? SelectionFor(IEnumerable<ICompletionData> list, string word, CompletionItem[] items, bool ignoresCase = true) =>
        SelectionFor(list, _ => word, items, ignoresCase);

    private static ICompletionData? SelectionFor(IEnumerable<ICompletionData> list, Func<ICompletionData, string> typed, CompletionItem[] items, bool ignoresCase)
    {
        list = list.Where(data => typed(data).Length > 0).ToList();
        if (!ignoresCase && list.FirstOrDefault(data => data.Text == typed(data)) is { } spelt) return spelt;
        bool Preselected(ICompletionData data) =>
            items.Any(item => item.Preselect == true && (item.FilterText ?? item.Label) == data.Text);
        var whole = list.Where(data => string.Equals(data.Text, typed(data), StringComparison.OrdinalIgnoreCase)).ToList();
        if (whole.Count > 0) return whole.FirstOrDefault(Preselected) ?? whole[0];
        var starts = list.Where(data => data.Text.StartsWith(typed(data), StringComparison.OrdinalIgnoreCase)).ToList();
        return starts.FirstOrDefault(Preselected) ?? starts.FirstOrDefault();
    }

    internal static void FillCompletionList(CompletionWindow window, CompletionItem[] items,
        Func<int, int, bool> refusesTyping, Func<string?>? documentUri = null, Position? requestPosition = null,
        Action<ICompletionData?>? outlineMatch = null, Func<bool>? isCompletionBlocked = null,
        IEditorCompletionRules? rules = null)
    {
        var area = window.TextArea;
        var (start, end) = CompletionWord(area);
        window.StartOffset = start;
        window.EndOffset = end;
        window.CloseWhenCaretAtBeginning = false;
        window.CompletionList.IsFiltering = false;
        foreach (var item in Sorted(items, refusesTyping, documentUri, requestPosition, isCompletionBlocked, rules))
            window.CompletionList.CompletionData.Add(item);

        var closed = false;
        void SelectWord(object? sender, EventArgs e)
        {
            // The caret's event that has shut the list comes here all the same, and what it outlined would stand on for the next one.
            if (closed) return;
            var match = SelectionFor(window.CompletionList.CompletionData, Typed(area), items, rules?.IgnoresCase ?? true);
            outlineMatch?.Invoke(match);
            window.CompletionList.SelectedItem = outlineMatch is null ? match : null;
            if (match is not null)
                window.CompletionList.ScrollIntoView(match);
        }
        // Run after the popup's caret handler, which matches only the text before the caret.
        window.Opened += (_, _) =>
        {
            area.Caret.PositionChanged += SelectWord;
            SelectWord(null, EventArgs.Empty);
        };
        window.Closed += (_, _) =>
        {
            closed = true;
            area.Caret.PositionChanged -= SelectWord;
        };
    }

    internal static (int Start, int End) CompletionWord(AvaloniaEdit.Editing.TextArea area)
    {
        var start = area.Caret.Offset;
        var end = start;
        while (start > 0 && IsWord(area.Document.GetCharAt(start - 1))) start--;
        while (end < area.Document.TextLength && IsWord(area.Document.GetCharAt(end))) end++;
        return (start, end);

        static bool IsWord(char ch) => char.IsLetterOrDigit(ch) || ch == '_';
    }

    // ── Signature help ───────────────────────────────────────────────────────

    public void TriggerSignatureHelp(string? triggerCharacter = null)
    {

        _signatureCts?.Cancel();
        _signatureCts?.Dispose();
        _signatureCts = new CancellationTokenSource();
        var token = _signatureCts.Token;

        var caret = area.Caret.Position;
        var lspPos = new Position(caret.Line - 1, caret.Column - 1);
        _signatureShown = ShowSignatureHelpAsync(lspPos, token, triggerCharacter);
    }

    private void CloseInsightWindowIfBalanced()
    {
        // Count parens from start of current line to caret; if depth == 0, no open call
        var doc = area.Document;
        var caret = area.Caret;
        var lineObj = doc.GetLineByNumber(caret.Line);
        var lineText = doc.GetText(lineObj.Offset, caret.Offset - lineObj.Offset);
        int depth = 0;
        foreach (var c in lineText)
        {
            if (c == '(') depth++;
            else if (c == ')') depth--;
        }
        if (depth <= 0)
            _insightWindow?.Close();
    }

    private async Task ShowSignatureHelpAsync(Position position, CancellationToken token, string? triggerCharacter)
    {
        try
        {
            // The document change is debounced 300ms, but the server needs the current source
            // to scan for the call context. Flush immediately before the signatureHelp request.
            await queries.FlushDocumentAsync(token);
            if (token.IsCancellationRequested) return;

            var help = await queries.RequestSignatureHelpAsync(position, token, triggerCharacter);
            if (token.IsCancellationRequested) return;

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested) return;

                if (help is null || help.Signatures.Length == 0)
                {
                    _insightWindow?.Close();
                    return;
                }

                Hover?.Dismiss();
                dismissHover?.Invoke();
                _insightWindow?.Close();
                var provider = new VbSignatureProvider(help);
                _insightWindow = new OverloadInsightWindow(area)
                {
                    Provider = provider
                };
                _insightWindow.Closed += (_, _) => _insightWindow = null;
                _insightWindow.Show();
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Debug("[signatureHelp] {ErrorMessage}", ex.Message);
        }
    }

}

/// <summary>Wraps an LSP <see cref="CompletionItem"/> as AvaloniaEdit <see cref="ICompletionData"/>.</summary>
/// <param name="item">The server's completion item.</param>
/// <param name="isReadOnlyRegion">
/// Whether a span of the buffer is one only the IDE may write. A completion commit writes the document
/// directly, so the read-only section provider never sees it (#273 task 3.9).
/// </param>
/// <param name="requestPosition">
/// Where the server was asked, which its ranges are relative to: the word start in the code window (#3340), the caret
/// in the carried-file editor. Null applies every range as sent.
/// </param>
/// <param name="isCompletionBlocked">Whether a completion commit or snippet choice is currently blocked.</param>
/// <param name="rules">Whether this editor defers an otherwise valid completion until a reset is confirmed.</param>
internal sealed class VbCompletionData(CompletionItem item, Func<int, int, bool> isReadOnlyRegion,
    Func<string?>? documentUri = null, Position? requestPosition = null, Func<bool>? isCompletionBlocked = null,
    IEditorCompletionRules? rules = null) : ICompletionData
{
    public string Text => item.FilterText ?? item.Label;
    public object Content => KindGlyph is { } glyph
        ? new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 6,
            Children = { new TextBlock { Text = glyph }, new TextBlock { Text = item.Label } }
        }
        : item.Label;

    private string? KindGlyph => item.Kind switch
    {
        CompletionItemKind.Method or CompletionItemKind.Function or CompletionItemKind.Constructor
            or CompletionItemKind.Operator => OBMemberViewModel.GlyphFor(OBMemberKind.Method),
        CompletionItemKind.Field or CompletionItemKind.Variable or CompletionItemKind.Property
            => OBMemberViewModel.GlyphFor(OBMemberKind.Property),
        CompletionItemKind.Constant or CompletionItemKind.Value => OBMemberViewModel.GlyphFor(OBMemberKind.Constant),
        CompletionItemKind.EnumMember => OBMemberViewModel.GlyphFor(OBMemberKind.EnumMember),
        CompletionItemKind.Event => OBMemberViewModel.GlyphFor(OBMemberKind.Event),
        CompletionItemKind.Module => OBClassViewModel.GlyphFor(OBClassKind.Module),
        CompletionItemKind.Class or CompletionItemKind.Interface or CompletionItemKind.Struct
            => OBClassViewModel.GlyphFor(OBClassKind.ClassModule),
        CompletionItemKind.Enum => OBClassViewModel.GlyphFor(OBClassKind.Enum),
        _ => null
    };

    // What an item reads as to the automation surface, whose ListBoxItem holds this object rather than the text: an item
    // was named by its position alone, and selecting one by its text found none (#942 review).
    public override string ToString() => item.Label;
    private string? _resolvedDescription;

    internal CompletionItem Item => item;
    internal Position? AskedAt => requestPosition;
    internal void SetResolvedDescription(CompletionItem resolved) => _resolvedDescription = FormatDescription(resolved);

    public object? Description => _resolvedDescription ?? FormatDescription(item);

    private static string? FormatDescription(CompletionItem value) => value.Documentation is { } documentation
        ? string.IsNullOrEmpty(value.Detail) ? documentation.Value : value.Detail + "\n\n" + documentation.Value
        : value.Detail;
    public double Priority => 0;
    public IImage? Image => null;

    public void Complete(AvaloniaEdit.Editing.TextArea textArea, ISegment completionSegment, EventArgs e)
    {
        var acceptingKey = e as KeyEventArgs;
        if (!TryComplete(textArea, completionSegment, acceptingKey) && acceptingKey is not null
            && rules?.OnCompletionRefused(acceptingKey.Key) == true)
            acceptingKey.Handled = true;
    }

    private bool TryComplete(TextArea textArea, ISegment completionSegment, KeyEventArgs? acceptingKey)
    {
        if (isCompletionBlocked?.Invoke() == true) return false;
        var document = textArea.Document;
        var mainOffset = completionSegment.Offset;
        var mainLength = completionSegment.Length;
        var mainText = item.InsertText ?? item.Label;
        if (item.TextEdit is { } main)
        {
            var range = main.Range;
            if (main.Insert is { } insert && main.Replace is { } replace)
            {
                if (range is not null || insert.Start != replace.Start || insert.Start.Line != insert.End.Line
                    || replace.Start.Line != replace.End.Line || insert.End.Character > replace.End.Character
                    || !Resolve(new TextEdit(replace, main.NewText), out _, out _))
                    return false;
                range = insert;
            }
            else if (main.Insert is not null || main.Replace is not null) return false;
            range = ReachCaret(range);
            if (range is null || !Resolve(new TextEdit(range, main.NewText), out mainOffset, out mainLength))
                return false;
            mainText = main.NewText;
        }

        string? indentation = null;
        if (item.InsertTextMode == 2)
        {
            var line = document.GetLineByOffset(textArea.Caret.Offset);
            var beforeCaret = document.GetText(line.Offset, textArea.Caret.Offset - line.Offset);
            indentation = new string(beforeCaret.TakeWhile(c => c is ' ' or '\t').ToArray());
        }
        var snippet = item.InsertTextFormat == 2
            ? CompletionSnippet.Parse(mainText, CompletionSnippet.Variables(textArea, documentUri?.Invoke()), indentation) : null;
        if (item.InsertTextFormat == 2 && snippet is null)
            return false;
        if (snippet is null && indentation is not null)
            mainText = new CompletionSnippet(mainText, []).AdjustIndentation(indentation).Text;
        mainText = snippet?.Text ?? mainText;
        var edits = new List<CompletionEdit> { new(mainOffset, mainLength, mainText) };
        foreach (var edit in item.AdditionalTextEdits ?? [])
        {
            if (!Resolve(edit, out var offset, out var length))
                return false;
            edits.Add(new(offset, length, edit.NewText));
        }

        // All ranges refer to the original buffer. Refuse the whole item before writing any part of it.
        edits.Sort((left, right) => left.Offset.CompareTo(right.Offset));
        for (var i = 0; i < edits.Count; i++)
        {
            var edit = edits[i];
            if (isReadOnlyRegion(edit.Offset, edit.Length)
                || (i > 0 && (edits[i - 1].Offset + edits[i - 1].Length > edit.Offset
                              || edits[i - 1].Offset == edit.Offset)))
                return false;
        }

        if (rules?.TryDeferCompletion(document, edits, mainOffset, acceptingKey?.Key ?? Key.None, Apply) == true)
        {
            if (acceptingKey is not null) acceptingKey.Handled = true;
            return true;
        }
        return Apply(0);

        bool Apply(int prefixChange)
        {
            if (edits.Any(edit => isReadOnlyRegion(edit.Offset + prefixChange, edit.Length)))
                return false;
            var caret = mainOffset + prefixChange + mainText.Length;
            using (document.RunUpdate())
            {
                foreach (var edit in edits.AsEnumerable().Reverse())
                {
                    document.Replace(edit.Offset + prefixChange, edit.Length, edit.Text);
                    if (edit.Offset < mainOffset)
                        caret += edit.Text.Length - edit.Length;
                }
            }
            textArea.ClearSelection();
            textArea.Caret.Offset = caret;
            snippet?.Activate(textArea, caret - mainText.Length, isCompletionBlocked);
            return true;
        }

        // A server computes its ranges for the position it was asked at, and the caret has moved on by the word typed between
        // there and here. An insert range stops at the request position, so applied as sent it put the item in front of
        // that word instead of over it: `x` became `x x` and `tot` became `totaltot` with RDCore (#4189). A range on the
        // caret's line that starts at or before the request position and ends between it and the caret, where only the
        // word's own characters lie, is taken on to the caret, as a client does for text typed since a request. Anything
        // else is applied as sent.
        HexIDE.Lsp.Messages.Range? ReachCaret(HexIDE.Lsp.Messages.Range? range)
        {
            if (requestPosition is not { } request || range is not { Start: { } start, End: { } end }) return range;
            var caret = document.GetLocation(textArea.Caret.Offset);
            var at = new Position(caret.Line - 1, caret.Column - 1);
            var wordStart = document.GetLocation(EditorLanguageFeatures.CompletionWord(textArea).Start).Column - 1;
            if (start.Line != request.Line || end.Line != request.Line || at.Line != request.Line
                || start.Character > request.Character || request.Character < wordStart
                || end.Character < request.Character || end.Character >= at.Character)
                return range;
            return range with { End = at };
        }

        bool Resolve(TextEdit edit, out int offset, out int length)
        {
            offset = length = 0;
            if (edit.Range is not { Start: { } start, End: { } end }
                || start.Line < 0 || end.Line < start.Line || end.Line >= document.LineCount
                || start.Character < 0 || end.Character < 0)
                return false;
            var first = document.GetLineByNumber(start.Line + 1);
            var last = document.GetLineByNumber(end.Line + 1);
            if (start.Character > first.Length || end.Character > last.Length)
                return false;
            offset = first.Offset + start.Character;
            length = last.Offset + end.Character - offset;
            return length >= 0;
        }
    }
}

/// <summary>
/// Implements <see cref="IOverloadProvider"/> over an LSP <see cref="SignatureHelp"/> response
/// for display in AvaloniaEdit's <see cref="OverloadInsightWindow"/>.
/// </summary>
internal sealed class VbSignatureProvider : IOverloadProvider
{
    private readonly SignatureHelp _help;
    private int _selectedIndex;

    public VbSignatureProvider(SignatureHelp help)
    {
        _help = help;
        _selectedIndex = help.ActiveSignature ?? 0;
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            _selectedIndex = Math.Clamp(value, 0, _help.Signatures.Length - 1);
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(SelectedIndex)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CurrentHeader)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CurrentContent)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CurrentIndexText)));
        }
    }

    public int Count => _help.Signatures.Length;

    public string CurrentIndexText => $"{_selectedIndex + 1} of {_help.Signatures.Length}";

    public object? CurrentHeader
    {
        get
        {
            var sig = _help.Signatures[_selectedIndex];
            var activeParam = _help.ActiveParameter ?? 0;

            if (sig.Parameters is null || sig.Parameters.Length == 0 || activeParam >= sig.Parameters.Length)
                return sig.Label;

            var label = sig.Label;
            if (sig.Parameters[activeParam].Label.RangeIn(label) is not { } range) return label;
            return new TextBlock
            {
                Inlines =
                [
                    new Run(label[..range.Start]),
                    new Run(label.Substring(range.Start, range.Length)) { FontWeight = FontWeight.Bold },
                    new Run(label[(range.Start + range.Length)..])
                ]
            };
        }
    }

    public object? CurrentContent
    {
        get
        {
            var sig = _help.Signatures[_selectedIndex];
            var activeParam = _help.ActiveParameter ?? 0;
            if (sig.Parameters is not null && activeParam < sig.Parameters.Length)
            {
                var p = sig.Parameters[activeParam];
                if (p.Documentation is not null)
                    return $"{p.Label.TextIn(sig.Label)}: {p.Documentation}";
                return p.Label.TextIn(sig.Label);
            }
            return sig.Documentation;
        }
    }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}
