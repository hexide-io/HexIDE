using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using AvaloniaEdit.Document;
using HexIDE.Controls;
using HexIDE.Forms.Views;
using HexIDE.IO;
using HexIDE.Lsp;
using HexIDE.Localization;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;
using PropertyChanged.SourceGenerator;
using Serilog;

namespace HexIDE.Forms.ViewModels;

/// <summary>
/// A plain text editor for a file the project carries but does not compile.
///
/// <para>
/// <b>Deliberately not a third branch in <see cref="CodeEditorViewModel"/>.</b> That class carries a
/// <c>FormDefinition?</c> and a <c>ModuleDefinition?</c> as sibling nullable fields, and roughly eight
/// consumers re-derive which kind they are looking at from those two. A third would multiply that, in a
/// class where the save path is <em>already</em> wrong for the second kind
/// (hexide-io/HexIDE#244) — adding to a tangle is not the way to deliver a README.
/// </para>
///
/// <para>
/// It is also a genuinely different job. There is no designer half, no procedure dropdowns, no VB6
/// language server, no breakpoints, no faithfulness gate, no companion binary. Text in, text out. Keeping
/// that honest keeps the polyglot direction a small class rather than a growing conditional.
/// </para>
/// </summary>
public partial class RelatedDocumentEditorViewModel(ILspClient lspClient, IWindowManager windowManager,
    ILocalizationService localization, ISettingsService settings, Func<IEditorService>? editors,
    HexIDE.Debugging.ExternalDebugService? externalDebugger = null)
    : BaseEditorWindowViewModel, ISearchableDocument, IOutlineDocument, IEditorNavigationQueries
{
    internal event EventHandler? LinksRefreshed;

    internal Task FollowDocumentLinkAsync(string target) => editors?.Invoke().FollowDocumentLinkAsync(target) ?? Task.CompletedTask;
    private readonly DocumentLinkAnalysis links = new();
    internal Task<DocumentLink[]> RequestDocumentLinksAsync(CancellationToken ct) => links.GetAsync(Document,
        DocumentUri, async token =>
        {
            await FlushDocumentAsync(token);
            return DocumentUri is { } uri ? await lspClient.RequestDocumentLinksAsync(uri, token) ?? [] : [];
        }, ct);

    internal ISettingsService Settings => settings;
    internal HexIDE.Debugging.ExternalDebugService? ExternalDebugger => externalDebugger;
    internal ILspClient LanguageClient => lspClient;
    public string? DocumentUri => session is { IsOpen: true } open ? open.Uri : null;

    /// <summary>Whether this editor's text has diagnostics yet; see <see cref="LspDocumentSession.AwaitingDiagnostics"/>.</summary>
    internal bool AwaitingDiagnostics => session?.AwaitingDiagnostics ?? false;

    public Task FlushDocumentAsync(CancellationToken ct = default) =>
        session is { IsOpen: true } open ? open.FlushAsync(ct) : Task.CompletedTask;
    public IReadOnlyList<string> CompletionTriggerCharacters => DocumentUri is { } uri
        ? lspClient.CompletionTriggerCharacters(uri) : [];
    public IReadOnlyList<string> SignatureHelpTriggerCharacters => DocumentUri is { } uri
        ? lspClient.SignatureHelpTriggerCharacters(uri) : [];
    public Task<CompletionItem[]> RequestCompletionAsync(Position position, CancellationToken ct = default) =>
        DocumentUri is { } uri && lspClient.SupportsCapability(uri, "completionProvider")
            ? lspClient.RequestCompletionAsync(uri, position, ct) : Task.FromResult<CompletionItem[]>([]);
    public Task<CompletionItem[]> RequestCompletionForTriggerAsync(Position position, string triggerCharacter,
        CancellationToken ct = default) =>
        DocumentUri is { } uri && lspClient.SupportsCapability(uri, "completionProvider")
            ? lspClient.RequestCompletionForTriggerAsync(uri, position, triggerCharacter, ct) : Task.FromResult<CompletionItem[]>([]);
    Task<CompletionItem?> HexIDE.Forms.Views.IEditorDocumentQueries.ResolveCompletionItemAsync(
        CompletionItem item, CancellationToken ct) => lspClient.ResolveCompletionItemAsync(item, ct);

    public Task<SignatureHelp?> RequestSignatureHelpAsync(Position position, CancellationToken ct = default,
        string? triggerCharacter = null) =>
        DocumentUri is { } uri && lspClient.SupportsCapability(uri, "signatureHelpProvider")
            ? lspClient.RequestSignatureHelpAsync(uri, position, ct, triggerCharacter) : Task.FromResult<SignatureHelp?>(null);

    public async Task<HoverResult?> RequestHoverAsync(Position position, CancellationToken ct = default)
    {
        if (session is not { IsOpen: true } open || !lspClient.SupportsCapability(open.Uri, "hoverProvider")) return null;
        await open.FlushAsync(ct);
        return await lspClient.RequestHoverAsync(open.Uri, position, ct);
    }
    public bool CanFormatDocument => DocumentUri is { } uri && lspClient.SupportsCapability(uri, "documentFormattingProvider");
    public bool CanFormatSelection => SelectionLength > 0 && DocumentUri is { } uri && lspClient.SupportsRangeFormatting(uri);
    // As the file indents (#8327), so formatting doesn't turn a file's tabs into spaces, or its two spaces into four.
    private FormattingOptions Formatting =>
        TextIndentation.Of(Document, settings.TabWidth) is { } own ? new(own.Size, own.Spaces) : new(settings.TabWidth, true);
    public Task<TextEdit[]> RequestFormattingAsync(CancellationToken ct = default) =>
        CanFormatDocument && DocumentUri is { } uri
            ? lspClient.RequestFormattingAsync(uri, Formatting with { InsertFinalNewline = EndsWithALineEnd ? true : null }, ct)
            : Task.FromResult<TextEdit[]>([]);
    // A server may drop the file's last line end unless it's asked to have one: the JSON server does (#8339).
    private bool EndsWithALineEnd => Document is { TextLength: > 0 } text && text.GetCharAt(text.TextLength - 1) is '\n' or '\r';
    public Task<TextEdit[]> RequestRangeFormattingAsync(HexIDE.Lsp.Messages.Range range, CancellationToken ct = default) =>
        DocumentUri is { } uri && lspClient.SupportsRangeFormatting(uri)
            ? lspClient.RequestRangeFormattingAsync(uri, range, Formatting, ct) : Task.FromResult<TextEdit[]>([]);

    private string? GetCapableDocumentUri(string capability) =>
        DocumentUri is { } uri && lspClient.SupportsCapability(uri, capability) ? uri : null;

    internal bool CanGoToDefinition => GetCapableDocumentUri("definitionProvider") is not null;
    internal bool CanGoToDeclaration => GetCapableDocumentUri("declarationProvider") is not null;

    Task<Location[]?> IEditorNavigationQueries.RequestDefinitionAsync(Position position, CancellationToken ct) =>
        GetCapableDocumentUri("definitionProvider") is { } uri
            ? lspClient.RequestDefinitionAsync(uri, position, ct) : Task.FromResult<Location[]?>(null);

    Task<Location[]?> IEditorNavigationQueries.RequestDeclarationAsync(Position position, CancellationToken ct) =>
        GetCapableDocumentUri("declarationProvider") is { } uri
            ? lspClient.RequestDeclarationAsync(uri, position, ct) : Task.FromResult<Location[]?>(null);

    async Task<DocumentHighlight[]?> IEditorNavigationQueries.RequestDocumentHighlightAsync(Position position, CancellationToken ct)
    {
        if (GetCapableDocumentUri("documentHighlightProvider") is not { } uri) return null;
        await FlushDocumentAsync(ct);
        ct.ThrowIfCancellationRequested();
        return await lspClient.RequestDocumentHighlightAsync(uri, position, ct);
    }

    internal void NavigateToUri(string uri, int line, int column) => editors?.Invoke().NavigateTo(uri, line, column);

    internal bool RefuseFormatting(bool readOnly)
    {
        if (!readOnly && LoadError is null) return false;
        _ = windowManager.MessageBox(LoadError ?? localization.GetString("Str.CodeEditor.Msg.TypingChangesReadOnlyText"),
            icon: MessageBoxIcon.Warning);
        return true;
    }

    internal void ApplyFormatting(IReadOnlyList<TextEdit> edits)
    {
        if (RefuseFormatting(false)) return;
        var resolved = edits.Select((edit, index) =>
        {
            var start = Document.GetOffset(edit.Range.Start.Line + 1, edit.Range.Start.Character + 1);
            var end = Document.GetOffset(edit.Range.End.Line + 1, edit.Range.End.Character + 1);
            return (Start: start, Length: end - start, edit.NewText, Index: index);
        }).OrderByDescending(edit => edit.Start).ThenByDescending(edit => edit.Index).ToArray();
        using (Document.RunUpdate())
            foreach (var edit in resolved) Document.Replace(edit.Start, edit.Length, edit.NewText);
    }

    public IReadOnlyList<DocumentSymbol> OutlineSymbols { get; private set; } = [];
    public event Action? LanguageServerStateChanged;
    private int symbolRefreshVersion;

    async Task IOutlineDocument.RefreshSymbolsAsync()
    {
        if (session is not { } open) return;
        var version = ++symbolRefreshVersion;
        var text = Document.Text;
        await open.FlushAsync();
        var symbols = await lspClient.RequestDocumentSymbolsAsync(open.Uri);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (version != symbolRefreshVersion || session != open || text != Document.Text) return;
            OutlineSymbols = symbols;
            OnPropertyChanged(nameof(OutlineSymbols));
        });
    }

    void IOutlineDocument.NavigateToSymbol(DocumentSymbol symbol)
    {
        if (symbol.Range.Start == symbol.Range.End) return;
        var position = symbol.SelectionRange.Start;
        if (position.Line < 0 || position.Line >= Document.LineCount) return;
        var line = Document.GetLineByNumber(position.Line + 1);
        CaretOffset = Math.Clamp(line.Offset + Math.Max(0, position.Character), line.Offset, line.EndOffset);
    }

    private RelatedDocumentDefinition? document;
    private Vb6TextEncoding encoding = Vb6TextEncoding.Utf8;

    // The text the file was last seen to hold, or was given by a save. Null once an edit was kept over another version of the file:
    // nothing that's here is in it then.
    private string? savedText = string.Empty;

    /// <summary>
    /// This document's conversation with the language layer, once it has one.
    ///
    /// <para>
    /// A field rather than a local because the save path needs it. No event is involved, unlike the VB6
    /// documents: nothing but this editor's own Save ever writes a carried file.
    /// </para>
    /// </summary>
    private LspDocumentSession? session;

    /// <summary>Diagnostics for this document, as offsets into the buffer. The view draws these.</summary>
    public event Action<IReadOnlyList<LspMarker>>? MarkersChanged;

    /// <summary>
    /// The most recent diagnostics, kept so a view attaching later can catch up.
    ///
    /// <para>
    /// Needed because <see cref="MarkersChanged"/> is a notification, not a state: a view that subscribes
    /// after the last publish sees nothing until the next one. That is not hypothetical — moving this
    /// document to another dock re-materialises the view, and the server has no reason to re-publish for a
    /// document that has not changed, so the squiggles would simply not come back.
    /// </para>
    /// </summary>
    public IReadOnlyList<LspMarker> Markers { get; private set; } = [];

    /// <summary>The buffer the editor binds to.</summary>
    public TextDocument Document { get; } = new();

    /// <summary>
    /// Caret and selection, mirrored to and from the view — the rest of <see cref="ISearchableDocument"/>.
    ///
    /// <para>
    /// The VB6 code editor has carried these since it was written, for the navigation its own features
    /// need. This editor had no reason to until Find could reach it, which is why it did not have them and
    /// why Find silently refused a file it was perfectly able to search (hexide-io/HexIDE#363).
    /// </para>
    /// </summary>
    [Notify] private int caretOffset;

    [Notify] private int selectionStart;

    [Notify] private int selectionLength;

    private void OnSelectionLengthChanged() => Avalonia.Labs.Input.CommandManager.InvalidateRequerySuggested();

    public RelatedDocumentDefinition? RelatedDocument => document;

    public override object? Icon => null;

    [Notify] private bool isDirty;

    private void OnIsDirtyChanged() => IsModified = IsDirty;

    /// <summary>True when the file could not be read — the editor opens empty and read-only rather than lying.</summary>
    [Notify] private string? loadError;

    protected override string ComputeTitle() =>
        document is null ? "" : $"{document.Owner.Name} - {document.Name}";

    /// <summary>A carried file's text, and the encoding a save writes it back in.</summary>
    internal static (string Text, Vb6TextEncoding Encoding) Read(byte[] bytes)
    {
        var marked = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var encoding = Vb6TextEncoding.Utf8 with { Utf8Bom = marked };
        try
        {
            return (Vb6TextFile.Decode(bytes, encoding), encoding);
        }
        catch (DecoderFallbackException)
        {
            // Latin-1 maps each byte back to itself, including bytes UTF-8 cannot read.
            encoding = Vb6TextEncoding.Latin1 with { Utf8Bom = marked };
            return (Vb6TextFile.Decode(bytes, encoding), encoding);
        }
    }

    /// <summary>What crash recovery keeps of this editor (#8296), or null when it holds nothing unsaved.</summary>
    internal HexIDE.Recovery.UnsavedText? UnsavedText() =>
        IsDirty && LoadError is null && document?.AbsolutePath is { } path
            ? new(path, new HexIDE.Recovery.UnsavedFile(Path.GetFileName(path), Document.Text), diskHash)
            : null;

    /// <summary>
    /// Puts back what crash recovery kept (#8296), with the version of the file it was typed over: the file can have changed after the
    /// crash, and a save asks before it writes over that (#8288). A backup that names no version counts as typed over the file as it is.
    /// </summary>
    internal void Restore(string text, string? typedOver)
    {
        Document.Text = text;
        diskHash = typedOver ?? diskHash;
    }

    public RelatedDocumentEditorViewModel Initialize(RelatedDocumentDefinition relatedDocument)
    {
        AutoDispose(links);
        document = relatedDocument;

        // Judged before it's asked about: the document's folder can have become a link to another computer since the
        // project loaded, and File.Exists goes through it (#7147). Only restoring a session's tabs judged it before.
        var folder = ProjectFolder(relatedDocument);
        if (relatedDocument.AbsolutePath is { } path && ProjectPathReach.Exists(path, folder))
        {
            try
            {
                var bytes = RegularFile.ReadAllBytes(path);
                (savedText, encoding) = Read(bytes);
                diskHash = HexIDE.IDE.FileHasher.Hash(bytes);
            }
            catch (Exception ex)
            {
                // A file we cannot read opens empty with the reason shown. Failing the open outright would
                // make one unreadable note stop the developer seeing the rest of the project.
                Log.Error(ex, "Could not read related document {Path}", path);
                LoadError = ex.Message;
            }
        }
        else if (relatedDocument.AbsolutePath is { } unread)
        {
            // Said as the load says it of a member it refuses, which this document would have been had it been a link then.
            LoadError = ProjectPathReach.MayRead(LocalPath.FullPath(unread), folder)
                ? "File not found."
                : string.Format(localization.GetString("Str.ContributedProject.MemberRefused"), unread);
        }

        Document.Text = savedText;
        // Not an edit: Ctrl+Z took it back and left the file empty (#8559).
        Document.UndoStack.ClearAll();
        Document.TextChanged += (_, _) =>
        {
            givenUp = null;
            SeeWhetherTheKeptIsUndone();
            CompareWithSaved();
        };
        OpenToLanguageLayer();
        Title = ComputeTitle();
        return this;
    }

    /// <summary>
    /// Hands this document to the language layer, if there is a document to hand over.
    ///
    /// <para>
    /// This is the point of the whole change. A carried file is the one thing HexIDE opens that it has no
    /// opinion about — no grammar, no interpreter, no designer — so it is exactly the file a server
    /// attached by configuration exists to serve, and until now it was the one editor that never spoke to
    /// the language layer at all.
    /// </para>
    ///
    /// <para>
    /// Identified by its <c>file:</c> URI, as every document with a file now is. Routing keys on the extension,
    /// and that is the entire basis on which a server claims this file. It is also a real file on disk, which a
    /// server may want to read itself. This used to be contrasted with the <c>vb6://</c> scheme the IDE's own
    /// documents rode, which carried no extension; hexide-io/HexIDE#273 retired it, and a project member with
    /// no file is named <c>untitled:&lt;Project&gt;/&lt;Name&gt;.&lt;ext&gt;</c>. A carried file never takes
    /// that name: one with no path is not opened to the language layer at all (below).
    /// </para>
    /// </summary>
    private void OpenToLanguageLayer()
    {
        // Nothing to name it by. An unsaved project's documents have no path yet (#260), and inventing one
        // would have a server index a file that is not there.
        if (document?.AbsolutePath is not { Length: > 0 } path) return;

        // A file that could not be read opens empty and read-only rather than lying about its content.
        // Offering that empty buffer would have a server publish diagnostics about a document nobody has,
        // drawn over a banner that says the file could not be read.
        if (LoadError is not null) return;

        // isProjectMember: false -- a carried file is an ordinary file the project happens to reference,
        // so it goes wherever its extension leads. A carried `.cls` reaching a LaTeX server is correct, and
        // is the case that stops the #279 gate being written as "anything the project names".
        session = AutoDispose(new LspDocumentSession(
            lspClient, Document, LspDocumentUri.ForFile(path), isProjectMember: false));
        session.MarkersChanged += markers =>
        {
            Markers = markers;
            MarkersChanged?.Invoke(markers);
        };
        // Taken here, on the UI thread: StateChanged arrives on the connection's thread, and asking Dispatcher.UIThread
        // there while a headless test's setup has it cleared makes that thread the UI thread (#2530).
        var uiThread = Avalonia.Threading.Dispatcher.UIThread;
        EventHandler stateChanged = (_, _) => uiThread.Post(() =>
        {
            links.Invalidate();
            LinksRefreshed?.Invoke(this, EventArgs.Empty);
            LanguageServerStateChanged?.Invoke();
            Avalonia.Labs.Input.CommandManager.InvalidateRequerySuggested();
        });
        lspClient.StateChanged += stateChanged;
        AutoDispose(new ActionDisposable(() => lspClient.StateChanged -= stateChanged));
        var linkRefresh = new EditorAnalysisRefresh(lspClient, () => DocumentUri, token =>
        {
            links.Invalidate();
            LinksRefreshed?.Invoke(this, EventArgs.Empty);
            return RequestDocumentLinksAsync(token);
        });
        AutoDispose(linkRefresh);
        session.Start();
    }

    public async Task<DocumentSymbol[]> RequestSearchSymbolsAsync()
    {
        if (session is not { IsOpen: true } open) return [];
        await open.FlushAsync();
        return await lspClient.RequestDocumentSymbolsAsync(open.Uri);
    }

    /// <summary>
    /// Folding ranges for this document, from whichever attached server serves it.
    /// </summary>
    /// <remarks>
    /// A carried file is the one document kind in this IDE with a real <c>file:</c> URI, so it is the
    /// one an ordinary language server can answer structural questions about without knowing anything
    /// about VB6. It already receives diagnostics and hover on that basis; folding was simply never
    /// wired, and the registry does all the work of deciding who — if anyone — may answer.
    /// </remarks>
    public Task<FoldingRange[]> RequestFoldingRangesAsync(CancellationToken ct = default)
        => session is { IsOpen: true } open
            ? lspClient.RequestFoldingRangesAsync(open.Uri, ct)
            : Task.FromResult<FoldingRange[]>([]);

    /// <summary>
    /// Writes the buffer back. Bound to Save, unlike the VB6 code editor — where the only Save binding
    /// routes to the form path and silently does nothing for a module (#244). Where it can't, it says why, as closing does.
    /// </summary>
    public void Save() => SaveBeforeClosingAsync().ListenErrors();

    /// <summary>
    /// Asked before every write, with the document and its path: whether it may be written there (#6002). The editor
    /// service sets it to <see cref="HexIDE.Projects.IProjectService.MayWriteCarriedFile"/> as it opens the editor, which is the only place
    /// a carried file's editor is opened, so a carried file outside its project's folder asks as a member does. A false
    /// writes nothing and leaves the edit unsaved; the gate has said why. With none set, nothing decides whether the file
    /// may be written there, so Save writes nothing either, leaves the edit unsaved, and says why (#6015).
    /// </summary>
    internal Func<RelatedDocumentDefinition, string, Task<bool>>? WriteGate { get; set; }

    /// <summary>
    /// The folder of HexIDE's own that keeps the versions a save replaces. The file's folder is the person's, and shows in their source
    /// control (#9021). Null keeps them beside the file, and so does a save that finds this folder closed or its disk full.
    /// </summary>
    internal string? RecoveryRoot { get; set; }

    public async Task SaveAsync()
    {
        if (document is not { AbsolutePath: { } first } || LoadError is not null || !IsDirty) return;

        // Encode before touching the file: an edit the original encoding cannot hold must not lose bytes.
        await EncodeAsync(Document.Text);

        // After the encoding, so nothing is asked about a write that couldn't happen. With no gate, nothing has judged
        // where the file leads, so it isn't written (#6015).
        if (WriteGate is not { } gate)
        {
            Log.Warning("Did not save {Path}: its editor has no write gate, so nothing decides whether it may be written there",
                first);
            await windowManager.MessageBox(
                string.Format(localization.GetString("Str.Dialog.CarriedFile.NoWriteGate"), document.Name),
                HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            return;
        }
        // Either question can be up for as long as the developer likes, and the tab can close or its file move meanwhile. So after one,
        // where the save would land and what's there are both judged again, until neither has anything to ask (#8288).
        string path, text;
        byte[] bytes;
        string? share;
        ConfinedPath.Lead lead;
        for (var refused = false; ; refused = true)
        {
            var asked = false;
            DiskAgreement agreement;
            do
            {
                if (closed || document.AbsolutePath is not { } now) return;
                // Where it's a link, the file it leads to is written (#8756). That's noted before the gate judges it, so one that leads elsewhere by the time
                // it's written goes to the gate again.
                share = LocalPath.ShareOf(Path.GetDirectoryName(LocalPath.FullPath(now)));
                lead = ConfinedPath.Behind(now, share);
                if (!await gate(document, now)) return;
                path = now;
                agreement = await AgreeBeforeSavingAsync();
                if (agreement is not (DiskAgreement.Agreed or DiskAgreement.AgreedAfterAsking)) return;
                asked |= agreement is DiskAgreement.AgreedAfterAsking;
            } while (agreement is DiskAgreement.AgreedAfterAsking || document.AbsolutePath != path);

            // Nothing waits from here to the write. What's saved is what's here now, as the language server is told, in the encoding
            // the file has now. That can be nothing, where an edit was undone meanwhile.
            if (!IsDirty) return;
            text = Document.Text;
            bytes = await EncodeAsync(text);

            // Another program can still write the file before the new text is in its place. That's a change like any other, so it's
            // looked at like one (#8413).
            WriteAccess.ThrowIfDenied(path);
            if (ConfinedPath.Behind(path, share) == lead && AtomicFileWriter.WriteRecoverableBytes(lead.File, bytes, RecoveryFolder.For(RecoveryRoot, path),
                found => HexIDE.IDE.FileHasher.Hash(found) == diskHash && ConfinedPath.Behind(path, share) == lead,
                why => Log.Warning(why, "Kept the earlier version of {Path} beside it, as HexIDE's own folder couldn't take it", path))) break;

            // Refused again with nothing to ask, the look and the writer don't see the same file, and wouldn't the next time either.
            if (refused && !asked)
                throw new IOException(string.Format(localization.GetString("Str.Archive.SaveChanged"), document.Name));
        }

        savedText = text;
        (readFrom, kept) = (null, null);
        diskHash = HexIDE.IDE.FileHasher.Hash(bytes);
        givenUp = null;
        IsDirty = false;
        Log.Debug("Saved related document {Path}", path);

        // After the bytes are on disk, not before: a server that re-reads the file on being told must find
        // what was written, and one that is handed the text should be handed what was written too.
        if (session is { } open) await open.NotifySavedAsync();
    }

    // Says why before it throws, where the file's encoding can't hold the text. Otherwise it has finished when it returns.
    private async Task<byte[]> EncodeAsync(string text)
    {
        try
        {
            return Vb6TextFile.EncodeDocument(document!.Name, text, encoding);
        }
        catch (SourceEncodingRefusal refusal)
        {
            Log.Warning("Cannot save {Document} in code page {CodePage}: it holds {CodePoint}",
                refusal.Document, refusal.CodePage, refusal.CodePoint);
            await windowManager.MessageBox(
                string.Format(localization.GetString("Str.Dialog.SourceEncoding.NothingWritten"),
                    refusal.Document, refusal.CodePage, refusal.Character, refusal.CodePoint,
                    refusal.Line.Length > 0 ? refusal.Line : refusal.Character),
                HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
    }

    /// <summary>
    /// Whether this tab may close: at once with nothing unsaved, else as the save prompt is answered. False keeps the tab
    /// and its text, on Cancel and where the save didn't happen (#8285). This editor holds the only copy of an edit, where a
    /// module's stays in its project once its window has closed.
    /// </summary>
    internal async Task<bool> ConfirmCloseAsync()
    {
        if (!IsDirty) return true;
        var changed = new SaveChangesViewModel();
        changed.Add(this);
        changed.SelectedFiles.Add(changed.ChangedFiles[0]);
        if (!await windowManager.ShowDialog(changed)) return false;
        return !changed.SaveChanges || changed.SelectedFiles.Count == 0 || await SaveBeforeClosingAsync();
    }

    /// <summary>
    /// Saves, for a close or by hand, and says why where it can't: closing would lose the text, and a save that only logged it
    /// looked done. True once nothing is left unsaved.
    /// </summary>
    internal async Task<bool> SaveBeforeClosingAsync()
    {
        try
        {
            await SaveAsync();
        }
        catch (SourceEncodingRefusal)
        {
            // SaveAsync has said why.
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Could not save {Document}", document?.Name);
            if (IsDirty)
                await windowManager.MessageBox(document?.Name + "\n\n" + ex.Message, HexIDE.IDE.Distribution.DisplayName,
                    MessageBoxButtons.Ok, MessageBoxIcon.Warning);
        }
        return !IsDirty;
    }
}
