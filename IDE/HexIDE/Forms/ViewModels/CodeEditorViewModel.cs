using System;
using System.IO;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.ComponentModel;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using AvaloniaEdit.Document;
using HexIDE.Bookmarks;
using HexIDE.Controls;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Utils;
using PropertyChanged.SourceGenerator;
using R3;
using Serilog;

namespace HexIDE.Forms.ViewModels;

public partial class CodeEditorViewModel : BaseEditorWindowViewModel, ISearchableDocument, IOutlineDocument, HexIDE.Forms.Views.IEditorNavigationQueries
{
    private readonly IWindowManager windowManager;
    private readonly HexIDE.Debugging.IRunScope runScope;
    private readonly IEditorService editorService;
    private readonly IProjectService projectService;
    private readonly IEventBus eventBus;
    private readonly ILspClient lspClient;
    private readonly ISettingsService settingsService;
    private readonly IStatusBarService statusBarService;
    private readonly IBookmarkService bookmarkService;
    private readonly HexIDE.Debugging.IBreakpointService breakpointService;
    private readonly HexIDE.Runtime.Debugging.IDebugController debugController;
    public HexIDE.Debugging.ExternalDebugService? ExternalDebugger { get; }
    private readonly ILocalizationService localization;
    protected override string ComputeTitle()
    {
        var code = localization.GetString("Str.Document.CodeSuffix");
        return moduleDefinition is not null
            ? $"{moduleDefinition.Owner.Name} - {moduleDefinition.Name} ({code})"
            : $"{formDefinition?.Owner.Name} - {formDefinition?.Name} ({code})";
    }
    public override object? Icon { get; } = HexIDE.Utils.IconFactory.Themed("Geo.Code");

    private readonly TextDocument document = new TextDocument();
    private FormDefinition? formDefinition;
    private ModuleDefinition? moduleDefinition;

    public TextDocument Document => document;

    // View recreation when switching tabs must retain the code window's split layout.
    internal (Avalonia.Controls.GridLength Top, Avalonia.Controls.GridLength Bottom)? SplitRows { get; set; }

    // Per code window, deliberately absent from project and settings serialization (#1113).
    [Notify] private int conditionalTargetIndex;

    [Notify] private int caretOffset;
    [Notify] private int selectionStart;
    [Notify] private int selectionLength;
    internal bool IsRectangularSelection { get; set; }

    public event Action? FocusWindowRequest;
    public event Action<IReadOnlyList<LspMarker>>? MarkersChanged;

    /// <summary>
    /// A language server for this document came up, or went away. Raised on the UI thread.
    /// </summary>
    /// <remarks>
    /// <b>Exists for folding, which has no other signal.</b> The view asks for folding ranges when it
    /// attaches, and on the first document of a session that is before any server has answered
    /// <c>initialize</c> — the registry then has no started claimant advertising the capability, answers
    /// with an empty set, and nothing asks again until the text changes. So a module opened and read
    /// without being typed into never folded at all (hexide-io/HexIDE#446).
    ///
    /// <para>
    /// Deliberately the server's state rather than a published diagnostic, which is what the carried-file
    /// editor keys on. A server may advertise <c>foldingRangeProvider</c> and publish nothing — it is
    /// entitled to — and on that server a publish would never arrive to hang the retry on.
    /// </para>
    /// </remarks>
    public event Action? LanguageServerStateChanged;

    /// <summary>Held so the subscription can be dropped, and so it is only ever taken once.</summary>
    private EventHandler? languageServerStateHandler;

    /// <summary>
    /// The most recent diagnostics, kept so a view attaching later can catch up.
    ///
    /// <para>
    /// <see cref="MarkersChanged"/> is a notification, not a state: a view that subscribes after the last
    /// publication sees nothing until the next one. That is not hypothetical — moving this document to
    /// another dock re-materialises the view, and neither source of diagnostics has any reason to publish
    /// again for a document that has not changed, so the squiggles would simply not come back
    /// (hexide-io/HexIDE#270).
    /// </para>
    ///
    /// <para>
    /// It matters more here than in the carried-file editor, because a second source feeds this channel:
    /// compiling with the real VB6 toolchain injects its errors through it, and a build is a much rarer
    /// event to have to wait for again than a keystroke.
    /// </para>
    /// </summary>
    public IReadOnlyList<LspMarker> Markers { get; private set; } = [];

    public IEventBus EventBus => eventBus;
    public ISettingsService Settings => settingsService;
    public IStatusBarService StatusBar => statusBarService;
    public IBookmarkService BookmarkService => bookmarkService;
    public HexIDE.Debugging.IBreakpointService BreakpointService => breakpointService;
    public HexIDE.Runtime.Debugging.IDebugController DebugController => debugController;
    public HexIDE.Tools.CallStackToolViewModel? CallStack { get; }

    /// <summary>True while the project is running OR paused in the debugger — the window in which a code edit
    /// triggers the VB6 "reset your project?" prompt (the interpreter can't hot-patch a running program). Read off
    /// the debug controller (active between its run-start Reset and its run-end Stop) rather than
    /// IProjectRunnerService, which would close a DI cycle via the editor factory.</summary>
    public bool IsProjectRunning => debugController.IsSessionActive || ExternalDebugger?.IsActive == true;

    /// <summary>
    /// Whether an edit here is taken on the next resume, so it lands without the reset prompt. For an external session, the
    /// rule is the one that decides what its resume saves (#7616): a document of a loaded project, edited while the session
    /// is stopped in a launch that applies saved edits.
    /// </summary>
    internal bool TakesEditsAtCurrentStop => ExternalDebugger?.IsActive == true
        ? ExternalDebugger.TakesEditsAtStop && OpenDocument is not null
        : debugController.State == HexIDE.Runtime.Debugging.DebugState.Paused
            && debugController.CurrentStop is { TakesEditsOnResume: true }
            && runScope.RunningProject is { } project && OpenDocument?.IsIn(project) == true;

    internal bool WritesCodeThroughAtCurrentStop =>
        (debugController.CurrentStop is { EditableLines: not null } stop && IsExecutingHere(stop.Module))
        || TakesEditsAtCurrentStop;

    /// <summary>VB6-faithful Edit-and-Continue affordance: the interpreter can't apply an edit to a running program
    /// live, so editing while running/paused pops VB6's own reset prompt. OK → request a project reset (the edit
    /// then stands); Cancel → the edit is left cancelled and the run continues. Returns true if a reset was requested.
    /// The reset goes through the event bus (ProjectRunnerService handles EndProjectRequestedEvent) to avoid a
    /// direct dependency on the runner, which would cycle.</summary>
    /// <param name="over">The visible editor window to show the prompt over. The prompt holds all desktop windows.</param>
    public async Task<bool> ConfirmResetWhileRunningAsync(Avalonia.Controls.Window? over = null)
    {
        var result = await windowManager.TaskModalMessageBox(
            localization.GetString("Str.ProjectRunner.EditWhileRunningConfirm"),
            buttons: MessageBoxButtons.OkCancel, icon: MessageBoxIcon.Warning, owner: over);
        if (result != MessageBoxResult.Ok)
            return false;
        eventBus.Publish(new EndProjectRequestedEvent());
        return true;
    }
    public FormDefinition? FormDefinition => formDefinition;
    public ModuleDefinition? ModuleDefinition => moduleDefinition;

    /// <summary>
    /// What this editor's document <em>is</em> — the key everything per-document hangs on.
    /// </summary>
    /// <remarks>
    /// Fixed when the editor is initialized and never recomputed, because the definition it names never
    /// changes: a rename, a first save or a Save As all leave the same object in place. The gutters are built
    /// from this and the F9 and Ctrl+F2 commands read the same value, which is what stops the two
    /// disagreeing after a rename (#269).
    /// </remarks>
    public DocumentIdentity Identity =>
        OpenDocument ?? throw new InvalidOperationException(
            "A code editor has no document until Initialize has been called with a form or a module.");

    /// <inheritdoc/>
    public override DocumentIdentity? OpenDocument => identity;

    private DocumentIdentity? identity;

    /// <summary>The project currently running, or null. Read live, never captured.</summary>
    public ProjectDefinition? RunningProject => runScope.RunningProject;

    internal bool IsExecutingHere(string module) =>
        identity is { } document && RunningProject is { } running && document.IsIn(running) && document.IsNamed(module);

    /// <summary>
    /// True when the underlying file cannot be written back faithfully, so a code edit would be discarded
    /// at save time.
    ///
    /// This covers a form's *code*, not just its layout: the code lives inside the .frm, so refusing to
    /// save the form discards code edits too. Gating only the designer would leave the more likely loss
    /// — someone typing a procedure — completely unprotected.
    /// </summary>
    public bool IsModuleReadOnly => moduleDefinition is { CanSaveFaithfully: false };
    public bool IsFormReadOnly => !IsModuleReadOnly && formDefinition is { CanSaveFaithfully: false };
    public bool IsReadOnly => IsModuleReadOnly || IsFormReadOnly;

    public bool IsReadOnlyDocument => IsReadOnly;

    public string? ReadOnlyReason => moduleDefinition is { CanSaveFaithfully: false } module
        ? HexIDE.Projects.ContributedProjects.ReadOnlyReason(module, localization)
        : formDefinition?.UnfaithfulSaveReason;

    public ObservableCollection<string> ObjectNames    { get; } = new();
    public ObservableCollection<string> ProcedureNames { get; } = new();

    [Notify] private string? selectedObject;
    [Notify] private string? selectedProcedure;

    private const string GeneralObject   = "(General)";
    private const string DeclarationsProc = "(Declarations)";

    private DocumentSymbol[]? _symbols;
    public IReadOnlyList<DocumentSymbol> OutlineSymbols => _symbols ?? [];
    private int symbolRefreshVersion;
    // The symbol request still waiting, and the text it was asked for, by URI and checkpoint (#4162).
    private CancellationTokenSource? symbolsRequest;
    private (string Uri, ITextSourceVersion? Checkpoint)? symbolsWaiting;

    private void CancelSymbolRequest()
    {
        if (symbolsRequest is not { } waiting) return;
        symbolsRequest = null;
        symbolsWaiting = null;
        waiting.Cancel();
        waiting.Dispose();
    }

    /// <summary>
    /// This document's conversation with the language layer, shared with the carried-file editor.
    ///
    /// <para>
    /// Created in <see cref="Initialize(FormDefinition)"/> rather than the constructor, because the URI it
    /// is named by is not knowable until a definition has been supplied: <see cref="DocumentWireName"/> works it
    /// out from the document's identity, its <c>file:</c> URI or <c>untitled:&lt;Project&gt;/&lt;Name&gt;.&lt;ext&gt;</c>,
    /// and a constructor-time session would have neither a file nor a name to give it. (The retired
    /// <c>vb6://</c> scheme would have named every such editor <c>vb6://form/untitled</c>.)
    /// </para>
    /// </summary>
    private LspDocumentSession? session;
    private bool unloading;
    private readonly HexIDE.Tools.RecentEditHistory? recentEditHistory;

    /// <summary>Whether this editor's text has diagnostics yet; see <see cref="LspDocumentSession.AwaitingDiagnostics"/>.</summary>
    public bool AwaitingDiagnostics => session?.AwaitingDiagnostics ?? false;

    /// <summary>
    /// The language this code window asks for its editing helpers (#5403): <c>vb6</c>, for every VB-family project's members,
    /// VBA's and RDCore's included, which carry no id of their own and shared one set of helpers before they were registered.
    /// </summary>
    internal const string EditingLanguage = DocumentLanguage.Vb6;

    /// <summary>
    /// What says which lines an <c>#If</c> leaves out: the helper registered for <see cref="EditingLanguage"/>, asked afresh on
    /// every call. Null where the window was made without the registry, and then nothing is greyed.
    /// </summary>
    public HexIDE.Language.IConditionalCodeReader? ConditionalCode { get; }

    /// <summary>
    /// What says where this module's parentheses are: the helper registered for <see cref="EditingLanguage"/>, asked afresh on
    /// every call. Null where the window was made without the registry, and then none is coloured.
    /// </summary>
    public HexIDE.Language.IBracketReader? Brackets { get; }

    /// <summary>Where a name is being made up in this window's language, or null with no editing helpers at all.</summary>
    public HexIDE.Language.INewNameReader? NewNames { get; }

    /// <summary>
    /// Raised on the UI thread, in a job posted when a language's helpers are registered or withdrawn, so the view reads its
    /// brackets and greying again (#5403).
    /// </summary>
    public event EventHandler? EditingChanged;

    // The project this code belongs to, whose format reads and guards it (#4053, #3411 slice 10b). Code no project owns has
    // no format, and nothing guards it.
    private ProjectDefinition? OwnerProject => moduleDefinition?.Owner ?? formDefinition?.Owner;

    private IProjectFileFormat Format => ProjectFormats.Of(OwnerProject
        ?? throw new InvalidOperationException("No project owns this code, so no project file format reads it."), moduleDefinition);

    private IReadOnlyRegionReader RegionReader => ProjectFormats.ReaderOf(OwnerProject, moduleDefinition);

    private IReadOnlyRegionRules? RegionRules => ProjectFormats.RulesOf(OwnerProject, moduleDefinition);

    private IReadOnlyRegionWriter? RegionWriter => ProjectFormats.WriterOf(OwnerProject, moduleDefinition);

    public CodeEditorViewModel(IWindowManager windowManager,
        IEditorService editorService,
        IProjectService projectService,
        IEventBus eventBus,
        ILspClient lspClient,
        ISettingsService settingsService,
        IStatusBarService statusBarService,
        IBookmarkService bookmarkService,
        HexIDE.Debugging.IBreakpointService breakpointService,
        HexIDE.Runtime.Debugging.IDebugController debugController,
        HexIDE.Debugging.IRunScope runScope,
        ILocalizationService localization,
        HexIDE.Debugging.ExternalDebugService? externalDebugger = null,
        HexIDE.Tools.CallStackToolViewModel? callStack = null,
        HexIDE.Tools.RecentEditHistory? recentEditHistory = null,
        HexIDE.Language.ILanguageEditing? languageEditing = null)
    {
        ConditionalCode = languageEditing?.ConditionalCodeFor(EditingLanguage);
        Brackets = languageEditing?.BracketsFor(EditingLanguage);
        NewNames = languageEditing?.NewNamesFor(EditingLanguage);
        if (languageEditing is not null)
        {
            // Raised where a registration arrives or goes, on any thread, which the UI thread may be waiting on: so
            // this only posts, and the view reads the helpers again inside the posted job.
            var uiThread = Avalonia.Threading.Dispatcher.UIThread;
            Action onEditingChanged = () => uiThread.Post(() => EditingChanged?.Invoke(this, EventArgs.Empty));
            languageEditing.Changed += onEditingChanged;
            AutoDispose(new ActionDisposable(() => languageEditing.Changed -= onEditingChanged));
        }
        this.recentEditHistory = recentEditHistory;
        this.windowManager = windowManager;
        this.editorService = editorService;
        this.projectService = projectService;
        this.eventBus = eventBus;
        this.lspClient = lspClient;
        this.settingsService = settingsService;
        this.bookmarkService = bookmarkService;
        this.breakpointService = breakpointService;
        this.debugController = debugController;
        ExternalDebugger = externalDebugger;
        CallStack = callStack;
        this.runScope = runScope;
        ViewObjectCommand = new DelegateCommand(ViewObject,
            () => runScope.RunningProject is null);
        this.statusBarService = statusBarService;
        this.localization = localization;
        Document.Changing += FollowMarks;
        AutoDispose(new ActionDisposable(() => Document.Changing -= FollowMarks));
        Document.TextChanged += (_, _) =>
        {
            RefreshBufferModified();
            if (((object?)moduleDefinition ?? formDefinition) is { } member)
                projectService.CodeIsNow(member, BufferBody);
            if (identity is { } document)
                runScope.RecordEdit(document, BufferBody);
            // TextChanged runs after the undo group has replayed, including any HeaderWrite that restores bufferPrefix.
            if (WritesCodeThroughAtCurrentStop)
                FlushCodeToDefinition(onlyWhereAhead: true);
        };

        // Refresh the tab title (its "(Code)" suffix is localized) when the language changes. Unsubscribe on Dispose
        // (tab close) — a raw `+=` kept every closed code-editor VM (each holding a full document buffer) reachable
        // from the singleton localization service, so none were collected and a language switch replayed on all of them.
        Action onLanguageChanged = () =>
        {
            Title = ComputeTitle();
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(ReadOnlyReason)));
        };
        localization.LanguageChanged += onLanguageChanged;
        AutoDispose(new ActionDisposable(() => localization.LanguageChanged -= onLanguageChanged));

        AutoDispose(this.eventBus.Subscribe<CreateOrNavigateToSubEvent>(e =>
        {
            if (e.Form == formDefinition)
            {
                Log.Debug("CodeEditorViewModel: Handling CreateOrNavigateToSubEvent({SubName}) in {FormName}",
                    e.Sub, formDefinition?.Name);
                var sub = e.FirstThereIs && FindComponent(e.ObjectName) is { } component && OpensItsFirstHandler(component)
                    ? FirstEventHandler(e.ObjectName, component).Offset : -1;
                if (sub == -1) sub = FindEventHandler(e.Sub);
                if (sub != -1)
                {
                    Log.Debug("CodeEditorViewModel: Found 'Sub {SubName}' at offset {Offset}, navigating", e.Sub, sub);
                    var run = HangingRegionsNow.FirstOrDefault(r => r.LineStart <= sub && sub <= r.Anchor);
                    var nextNewLineIndex = Document.IndexOf("\n", sub, Document.TextLength - sub, StringComparison.OrdinalIgnoreCase);
                    this.NavigateToOffset(run is not null ? run.Region.End : nextNewLineIndex == -1 ? sub : nextNewLineIndex + 1);
                }
                else
                {
                    Log.Debug("CodeEditorViewModel: 'Sub {SubName}' not found, creating event stub", e.Sub);
                    InsertEventHandlerStub(e.ObjectName, e.EventName);
                }
                FocusWindowRequest?.Invoke();
            }
        }));
        AutoDispose(this.eventBus.Subscribe<NavigateToDeclarationsEvent>(e =>
        {
            if (e.Form != formDefinition) return;
            SelectedObject = GeneralObject;
            SelectedProcedure = DeclarationsProc;
            NavigateToDeclarations();
        }));
        AutoDispose(this.eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(e =>
        {
            // Marshalled, because failing here is INVISIBLE and corrupting. Document.Text throws
            // "Call from invalid thread" off the UI thread, EventBus logs the exception and moves to the
            // next handler, and the save that published this event then serializes the model's previous
            // code as though the editor had been flushed. The caller is told the file was written; it was,
            // with the wrong contents. An MCP write tool did exactly this. (#334)
            //
            // Invoke rather than Post: the publisher writes the model to disk on the very next statement,
            // so a flush that has merely been queued is a flush that did not happen. Inlines when already
            // on the UI thread, which every in-app caller is.
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                FlushCodeToDefinition(e.OnlyWhereAhead);
            else
                Avalonia.Threading.Dispatcher.UIThread.Invoke(() => FlushCodeToDefinition(e.OnlyWhereAhead));
        }));
        AutoDispose(this.eventBus.Subscribe<DocumentSavedEvent>(e =>
        {
            // Matched by reference against this editor's own document, as every other event here is.
            //
            // EITHER half matches, and that is safe rather than a duplication risk. A UserControl or
            // PropertyPage is one file whose two halves are both set by Initialize(ModuleDefinition)
            // (#152), so the event names both — but a save publishes ONE event, this handler runs once,
            // and the session's URI is fixed, so both halves matching produces exactly one announcement
            // under exactly one URI. Ordering the checks to prefer the module would read as though it
            // prevented something; it prevents nothing, and mutation testing says so.

            var mine = (e.Module is not null && ReferenceEquals(e.Module, moduleDefinition))
                    || (e.Form is not null && ReferenceEquals(e.Form, formDefinition));

            if (mine)
            {
                EndTypedLine();
                RefreshModelModified();
            }

            // A save is also the commonest way a document's NAME changes: a first save gives it a file,
            // and saving a project into another directory repoints every one of them. So reconcile the
            // session's name before announcing the save, and announce the save under the new name -- the
            // other order tells a server about a write to a document it has just been told to forget.
            if (mine && session is { } open) ReconcileThenAnnounceSaveAsync(open).ListenErrors();
        }));
        // A module whose file moved with no save, as a contributed project's program reports one, is named anew all the same.
        AutoDispose(this.eventBus.Subscribe<ModuleMovedEvent>(e =>
        {
            if (moduleDefinition is not null && ReferenceEquals(e.Module, moduleDefinition)) ReconcileWireName();
        }));

        // As a reload's verdict is shown: the section provider reads it live, and this is for the banner.
        AutoDispose(this.eventBus.Subscribe<FormReadOnlyChangedEvent>(e =>
        {
            if (formDefinition is null || !ReferenceEquals(e.Designer, formDefinition)) return;
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(IsReadOnly)));
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(IsFormReadOnly)));
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(ReadOnlyReason)));
        }));
        AutoDispose(this.eventBus.Subscribe<ModuleReadOnlyChangedEvent>(e =>
        {
            if (moduleDefinition is null || !ReferenceEquals(e.Module, moduleDefinition)) return;
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(IsReadOnly)));
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(IsModuleReadOnly)));
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(ReadOnlyReason)));
        }));
        AutoDispose(this.eventBus.Subscribe<FormMovedEvent>(e =>
        {
            if (formDefinition is not null && ReferenceEquals(e.Form, formDefinition)) ReconcileWireName();
        }));

        AutoDispose(this.eventBus.Subscribe<ModuleUnloadedEvent>(e =>
        {
            if (e.Module == moduleDefinition)
            {
                unloading = true;
                RequestClose();
            }
        }));
        AutoDispose(this.eventBus.Subscribe<FormUnloadedEvent>(e =>
        {
            if (e.Form == formDefinition)
            {
                unloading = true;
                RequestClose();
            }
        }));
        AutoDispose(this.eventBus.Subscribe<ProjectUnloadedEvent>(e =>
        {
            if (e.Project == Identity.Project)
            {
                unloading = true;
                RequestClose();
            }
        }));
        AutoDispose(new ActionDisposable(() =>
        {
            LeaveLastPositionLine();
            var body = BufferBody;   // the same split as the flush above, for the same reason
            formDefinition?.UpdateCode(body);
            if (moduleDefinition is not null)
                moduleDefinition.UpdateCode(body);
            // Disposed from HERE rather than AutoDispose'd from Initialize. Dispose walks its
            // disposables in REVERSE registration order, so a session registered later would close the
            // document BEFORE the buffer above was written back to the definition.
            RefreshModelModified();
            if (session is { } closing)
                ProjectLspDocument.CloseWindow(lspClient, Identity, closing, eventBus, IsModified && !unloading);
        }));
    }

    internal void FlushCodeToDefinition(bool onlyWhereAhead)
    {
        // Split at the prefix, not the whole buffer: the model keeps holding the code section, and
        // writing the composed text back would put the designer block into Code, where the
        // interpreter compiles it as VB.
        var body = BufferBody;
        var ahead = formDefinition is { } form && !string.Equals(body, form.Code, StringComparison.Ordinal)
            || moduleDefinition is { } module && !string.Equals(body, module.Code, StringComparison.Ordinal);
        if (onlyWhereAhead && !ahead)
            return;
        formDefinition?.UpdateCode(body);
        if (moduleDefinition is not null)
            moduleDefinition.UpdateCode(body);
        RefreshModelModified();
    }

    private void FollowMarks(object? sender, DocumentChangeEventArgs change)
    {
        if (identity is not { } current ||
            (change.Offset == 0 && change.RemovalLength == Document.TextLength))
            return;

        var removed = CodeBufferText.LineBreaks(change.RemovedText.Text);
        var inserted = CodeBufferText.LineBreaks(change.InsertedText.Text);
        if (ExternalDebugger?.IsActive != true)
            breakpointService.Remap(current, line => line < 1 || line > Document.LineCount ? line :
                HexIDE.Debugging.MarkLines.Remap(line, change.Offset, change.RemovalLength, removed, inserted, ReadLine));
        bookmarkService.Remap(current, line => line < 0 || line >= Document.LineCount ? line :
            HexIDE.Debugging.MarkLines.RemapBookmark(line + 1, change.Offset, change.RemovalLength, removed, inserted, ReadLine) - 1);

        (int Begin, int Statement, int End, int Next) ReadLine(int line)
        {
            var before = Document.GetLineByNumber(line);
            var statement = before.Offset;
            while (statement < before.EndOffset && char.IsWhiteSpace(Document.GetCharAt(statement)))
                statement++;
            return (before.Offset, statement, before.EndOffset, before.Offset + before.TotalLength);
        }
    }

    private bool modelIsModified;

    private void RefreshBufferModified() => IsModified = modelIsModified ||
        !string.Equals(BufferBody, moduleDefinition?.Code ?? formDefinition?.Code ?? "", StringComparison.Ordinal);

    internal void RefreshModelModified()
    {
        modelIsModified = moduleDefinition is { } module ? projectService.HasUnsavedChanges(module)
            : formDefinition is { } form && projectService.HasUnsavedChanges(form);
        RefreshBufferModified();
    }

    /// <summary>
    /// The text this buffer carries in front of the document's code, and splits at on flush.
    /// </summary>
    /// <remarks>
    /// <b>Stored rather than recomputed, because the buffer's prefix and the model's diverge.</b> Renaming
    /// a module changes the header the model would render — <c>Attribute VB_Name = "Utilities"</c> is
    /// longer than <c>= "Mod1"</c> — while the buffer still holds the old one until something replaces
    /// both together. Splitting at the model's current length would then cut into the body.
    /// </remarks>
    private string bufferPrefix = "";

    /// <summary>
    /// Set while an undo is replaying one of the IDE's own writes — a header write or a <c>VB_Name</c> write
    /// — so the caller of <see cref="UndoRequested"/> can tell what it just undid. Reset by that caller
    /// before each pop; nothing else reads it.
    /// </summary>
    private bool ownerWriteWasUndone;

    /// <summary>
    /// The header the MODEL would show now — which is not always the one the buffer carries, and the
    /// difference is the point: after an undo the buffer holds the previous header and this holds the
    /// current one, so this is what gets put back.
    /// </summary>
    private string ModelHeader =>
        moduleDefinition is { } module ? Format.CodePrefix(module)
        : formDefinition is { } form ? Format.CodePrefix(form)
        : bufferPrefix;

    /// <summary>
    /// The half of a header write that AvaloniaEdit cannot undo for us: <see cref="bufferPrefix"/>, which
    /// says where the header ends and is not part of the document.
    /// </summary>
    /// <remarks>
    /// <b>Pushed into the same undo group as the text change, which is what makes the pair atomic.</b> The
    /// buffer is "header + code" and the split is by the prefix's LENGTH, so a text change that moves the
    /// header without moving the prefix does not merely look wrong — the next flush takes the body from the
    /// wrong offset and writes a truncated document. Measured before this existed: type <c>Dim x As Long</c>,
    /// grow the header, press Ctrl+Z, and the body came back as <c>x As Long</c>.
    ///
    /// <para>
    /// <b>Why an operation rather than bookkeeping.</b> <c>UndoStack.LastGroupDescriptor</c> looks like the
    /// way to ask "is the top of the stack the IDE's own write", and it is not: it reports the last group
    /// <em>opened</em>, an <c>Undo()</c> clears it to null even when marked groups remain below, and it is
    /// already null inside <c>Changed</c> during the replay (all measured against AvaloniaEdit 12.0.0). An
    /// operation inside the group is told when that group is undone, at any depth, whatever route the undo
    /// came in by — including the Ctrl+Y that AvaloniaEdit handles itself and HexIDE never sees.
    /// </para>
    ///
    /// <para>
    /// It is pushed BEFORE the text change, so on undo it runs after it (a group replays its operations in
    /// reverse) and on redo before it. The prefix is therefore correct at every point an observer could
    /// look, in both directions.
    /// </para>
    /// </remarks>
    private sealed class HeaderWrite(CodeEditorViewModel owner, string before, string after)
        : IUndoableOperation
    {
        public void Undo()
        {
            owner.bufferPrefix = before;
            owner.ownerWriteWasUndone = true;
        }

        public void Redo() => owner.bufferPrefix = after;
    }

    /// <summary>
    /// Marks a <c>VB_Name</c> write as the IDE's own, so <see cref="UndoRequested"/> treats it exactly as it
    /// treats a header write.
    /// </summary>
    /// <remarks>
    /// It carries no state because the write it marks needs none restored: the line is in the body, below
    /// the prefix, so the split does not move. What it is for is telling the undo loop that the entry it
    /// just popped was not an edit the developer made here.
    /// </remarks>
    private sealed class NameWrite(CodeEditorViewModel owner) : IUndoableOperation
    {
        public void Undo() => owner.ownerWriteWasUndone = true;

        public void Redo() { }
    }

    /// <summary>
    /// Marks a save's rewrite of members' attribute qualifiers as the IDE's own (#273 task 4.4), so
    /// <see cref="UndoRequested"/> treats it as it treats a header write, and puts it back afterwards.
    /// </summary>
    /// <remarks>
    /// Stateless for the reason <see cref="NameWrite"/> is: the qualifiers are in the body, so the split does not
    /// move. What it adds is <see cref="qualifierWriteWasUndone"/>, because putting the qualifiers back is not
    /// wanted after every undo of the IDE's writes, only after one that undid them.
    /// </remarks>
    private sealed class QualifierWrite(CodeEditorViewModel owner) : IUndoableOperation
    {
        public void Undo()
        {
            owner.ownerWriteWasUndone = true;
            owner.qualifierWriteWasUndone = true;
        }

        public void Redo() { }
    }

    /// <summary>
    /// Set while an undo replays a save's qualifier rewrite (<see cref="QualifierWrite"/>), so
    /// <see cref="UndoRequested"/> knows to rewrite them again once the developer's edit is undone. Reset by that
    /// caller before its loop; nothing else reads it.
    /// </summary>
    private bool qualifierWriteWasUndone;

    /// <summary>
    /// Makes this buffer's leading attributes and member qualifiers the ones a save just wrote into the document's
    /// code, <paramref name="written"/> (#273 task 4.4, #1661), as one of the IDE's own writes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The save decides, and this follows it.</b> A save rewrites the model's qualifiers only where VB6 would
    /// write the module: one with unsaved changes, one saved by its own Save or Save As, or one written to a file
    /// other than its own. So a buffer whose runs still name a stale member may be exactly what a project's save
    /// of an unchanged member wrote. The rewrite is therefore made here only when it turns this buffer's code into
    /// <paramref name="written"/>, which is the save having made it too. Anything else, including a buffer that
    /// somehow no longer holds what was flushed, is left alone and logged: the next flush makes the buffer win,
    /// as it always does.
    /// </para>
    /// <para>
    /// <b>Replaced span by span, rather than by assigning the body</b>, for <see cref="RefreshPrefix"/>'s reason:
    /// the caret, the selection and the folds over the rest of the buffer stay where they were. Each span is in a
    /// read-only Attribute run, which the developer can neither type into nor have the caret inside, and which a
    /// fold usually hides. The view model's own <see cref="CaretOffset"/> is moved with the text, as there.
    /// </para>
    /// </remarks>
    internal void AdoptRewrittenQualifiers(string written)
    {
        var text = Document.Text;
        var rewrites = RegionWriter?.SaveRewrites(text, bufferPrefix.Length) ?? [];
        var attributes = Format.AttributeBlock(CodeBufferText.BodyOf(text, bufferPrefix));
        var savedAttributes = Format.AttributeBlock(written);
        if (!string.Equals(attributes, savedAttributes, StringComparison.Ordinal))
            rewrites = [new TextChange(bufferPrefix.Length, attributes.Length, savedAttributes), .. rewrites];
        if (rewrites.Count == 0)
            return;
        if (!string.Equals(CodeBufferText.BodyOf(TextChanges.Apply(text, rewrites), bufferPrefix), written,
                StringComparison.Ordinal))
        {
            Log.Debug("{Document}: the save did not rewrite the attribute qualifiers this window holds, so they stand",
                identity?.Display);
            return;
        }
        WriteQualifiers(rewrites);
    }

    /// <summary>Makes <paramref name="rewrites"/>, in order of offset, as one of the IDE's own writes.</summary>
    private void WriteQualifiers(IReadOnlyList<TextChange> rewrites)
    {
        var caret = CaretOffset;
        Document.BeginUpdate();
        try
        {
            Document.UndoStack.Push(new QualifierWrite(this));
            for (var i = rewrites.Count - 1; i >= 0; i--)
                Document.Replace(rewrites[i].Offset, rewrites[i].Length, rewrites[i].Text);
        }
        finally
        {
            Document.EndUpdate();
        }

        var moved = 0;
        foreach (var rewrite in rewrites)
        {
            if (rewrite.Offset + rewrite.Length <= caret)
                moved += rewrite.Text.Length - rewrite.Length;
        }
        if (moved != 0)
            CaretOffset = Math.Clamp(caret + moved, 0, Document.TextLength);
    }

    /// <summary>
    /// The document's code, without the header the buffer shows in front of it.
    /// </summary>
    /// <remarks>
    /// <b>Every reader that wants "the code" goes through this, and every writer through
    /// <see cref="ReplaceBody"/>.</b> Since #273 task 3.2 the buffer is the whole file, so the two are no
    /// longer the same string, and a caller that assigns <c>Document.Text</c> a bare body would silently
    /// destroy the header — the next flush splits at the prefix's length and would take the first lines of
    /// the body with it.
    /// </remarks>
    public string BufferBody => CodeBufferText.BodyOf(Document.Text, bufferPrefix);

    /// <summary>Replaces the code, leaving the header the buffer shows in front of it untouched.</summary>
    public void ReplaceBody(string body) => Document.Text = bufferPrefix + body;

    /// <summary>
    /// Puts the code back to <paramref name="body"/>, under whatever header the buffer carries now: what
    /// answering Cancel to Edit-and-Continue's reset prompt does (hexide-io/HexIDE#273 task 3.13).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The code, never the whole buffer.</b> The revert used to restore a snapshot of the whole buffer taken
    /// when the prompt opened. A designer commit or a save landing while the prompt was open had by then
    /// replaced the header, and <see cref="bufferPrefix"/> with it, so the snapshot put the old header back
    /// under the new prefix. The split is by the prefix's length, so the next flush took the code from the
    /// wrong offset — the header/prefix split task 3.8 closed on every other path. Restoring only the code
    /// keeps the header the IDE wrote, and the prefix that describes it.
    /// </para>
    /// <para>
    /// <b>Only the span that differs is replaced</b>, so the caret, the selection and the folds outside the
    /// developer's edit stay where they were rather than collapsing as a whole-text assignment collapses them.
    /// The revert is an ordinary undo entry, as the snapshot assignment was before it.
    /// </para>
    /// </remarks>
    internal void RevertBodyTo(string body)
    {
        var current = BufferBody;
        if (string.Equals(current, body, StringComparison.Ordinal))
            return;

        var head = 0;
        var shorter = Math.Min(current.Length, body.Length);
        while (head < shorter && current[head] == body[head])
            head++;
        var tail = 0;
        while (tail < shorter - head && current[^(tail + 1)] == body[^(tail + 1)])
            tail++;

        Document.Replace(bufferPrefix.Length + head, current.Length - head - tail, body[head..^tail]);
    }

    /// <summary>Where the code starts in the buffer: the length of the header it was composed with.</summary>
    internal int BufferPrefixLength => bufferPrefix.Length;

    /// <summary>The buffer as every line number for this window counts it: from the top of the file.</summary>
    // Mark admission must still see a member attribute line while typing owns it (#3871).
    public CodeWindowText CodeWindowText => new(Document.Text, bufferPrefix.Length,
        typedLine is null ? ReadOnlyRegionsNow
            : RegionReader.Regions(Document.Text, bufferPrefix.Length, PrefixIsEntireHeader));

    /// <summary>
    /// True once the developer has expanded the header's fold in this window, and false again once they fold
    /// it (#273 task 3.14).
    /// </summary>
    /// <remarks>
    /// Held here rather than by the view, because the view is not the window: a dock move re-materialises the
    /// view around this view model, and the fold has to come back the way the developer left it. The view
    /// reads it when it re-creates the fold and writes it back from the fold before each re-creation.
    /// </remarks>
    internal bool HeaderFoldExpanded { get; set; }

    /// <summary>
    /// The regions hanging from a line, a VB6 member's attribute runs, that the developer has expanded in this window,
    /// by key (#273 task 4.3).
    /// </summary>
    /// <remarks>
    /// For the reason <see cref="HeaderFoldExpanded"/> is held here, and by key rather than by offset, because what
    /// it has to outlive is the fold itself: a reload, a format that rewrites a run's surroundings, or a dock move
    /// removes the fold, and the run's fold made again afterwards is folded unless its key is in this set. A key the
    /// window no longer shows is kept, so a run deleted and brought back by Undo comes back as it was left, unless
    /// another run of the same member took the key meanwhile, by an ordinal shift; and a key a shown run moves off,
    /// renamed or renumbered, goes, so a name a retype passes through is not left in the set to open some other
    /// member's run later (task 4.3 review). The view keeps both rules; design.md, "Settled while building 4.3".
    /// </remarks>
    internal HashSet<HangingRegionKey> ExpandedHangingRegions { get; } = [];

    /// <summary>
    /// Toggles a breakpoint on the 1-based <paramref name="line"/>, unless it would set one on a read-only line.
    /// </summary>
    /// <returns>False when nothing changed because the line is read-only; the status bar then says why.</returns>
    /// <remarks>
    /// The one way the code window toggles a breakpoint: F9, Debug ▸ Toggle Breakpoint and a gutter click all
    /// come here (#273 task 3.12). A breakpoint already on such a line can still be removed. The sidecar's load
    /// drops one (task 3.17), but an edit or a reload can still leave one there, because a breakpoint is a bare
    /// line number: text that moves under it, or a marked line that becomes part of the header or of a member's
    /// attribute run, puts it on a read-only line (debugger-vb6-divergences.md, D24).
    /// A refusal from the run engine also returns false and shows a dialog (#5296).
    /// </remarks>
    public bool ToggleBreakpoint(int line)
    {
        if (ExternalDebugger?.IsActive == true)
        {
            if (!ExternalDebugger.GetBreakpoints(GetDocumentUriPublic()).Any(row => row.RequestedLine == line) && RefuseMarkOn(line))
                return false;
            if (ExternalDebugger.ToggleBreakpoint(GetDocumentUriPublic(), line)) return true;
            statusBarService.SetTemporaryMessage(localization.GetString("Str.Debug.External.Unsupported"), TimeSpan.FromSeconds(6));
            return false;
        }
        if (!breakpointService.IsBreakpoint(Identity, line))
        {
            if (RefuseMarkOn(line))
                return false;
            if (OwnerProject is { } project && runScope.RefusesBreakpoint(project, CodeWindowText.Text, line))
            {
                _ = windowManager.MessageBox(localization.GetString("Str.CodeEditor.Msg.BreakpointNotAllowed"), buttons: MessageBoxButtons.Ok);
                return false;
            }
        }
        breakpointService.Toggle(Identity, line);
        return true;
    }

    public string? BreakpointCondition(int line) => ExternalDebugger?.IsActive == true
        ? ExternalDebugger.GetCondition(GetDocumentUriPublic(), line) : breakpointService.GetCondition(Identity, line);

    public bool HasBreakpoint(int line) => ExternalDebugger?.IsActive == true
        ? ExternalDebugger.GetBreakpoints(GetDocumentUriPublic()).Any(row => row.RequestedLine == line)
        : breakpointService.IsBreakpoint(Identity, line);

    public async Task EditBreakpointConditionAsync(int line)
    {
        if (!HasBreakpoint(line)) return;
        var caption = localization.GetString("Str.Debug.Conditions.Edit");
        var condition = await windowManager.InputBox(localization.GetString("Str.Debug.Conditions.Prompt"), caption, BreakpointCondition(line) ?? "");
        if (condition is null) return;
        if (ExternalDebugger?.IsActive == true)
            ExternalDebugger.SetCondition(GetDocumentUriPublic(), line, condition);
        else breakpointService.SetCondition(Identity, line, condition);
    }

    public string? DescribeExternalBreakpoint(int line)
    {
        var condition = BreakpointCondition(line);
        if (ExternalDebugger?.IsActive != true) return condition;
        var row = ExternalDebugger.GetBreakpoints(GetDocumentUriPublic()).FirstOrDefault(item => item.RequestedLine == line);
        if (row is null) return null;
        return string.Format(localization.GetString("Str.Debug.External.Breakpoint"), row.RequestedLine,
            row.Line?.ToString() ?? "—", row.Pending ? "…" : row.Verified ? "✓" : "×",
            row.Pending ? localization.GetString("Str.Debug.External.BreakpointPending") : row.Message)
            + (condition is null ? "" : "\n" + condition);
    }

    /// <summary>
    /// Toggles a bookmark on the 1-based <paramref name="line"/>, unless it would set one on a read-only line.
    /// </summary>
    /// <returns>False when nothing changed because the line is read-only; the status bar then says why.</returns>
    /// <remarks>
    /// Ctrl+F2 and a click in the bookmark gutter both come here. Taken 1-based like every other line number the
    /// window gives out; the store's own 0-based numbering is converted here and nowhere else.
    /// </remarks>
    public bool ToggleBookmark(int line)
    {
        if (!bookmarkService.IsBookmarked(Identity, line - 1) && RefuseMarkOn(line))
            return false;
        bookmarkService.Toggle(Identity, line - 1);
        return true;
    }

    /// <summary>
    /// True, after telling the developer why, when the 1-based <paramref name="line"/> may not take a new mark.
    /// </summary>
    /// <remarks>
    /// A read-only line never executes, so a breakpoint there is never hit; and a folded header is one visible
    /// line standing for many, so a click on it would mark whichever of them it happened to map to, out of
    /// sight. The click maps to the fold's first line, which is the header's, so the fold needs no case of its
    /// own. The test is membership, not <see cref="IsReadOnlyRegion"/>: that one also refuses the line break
    /// a member's attribute run hangs from, which would put every described declaration out of reach.
    /// </remarks>
    private bool RefuseMarkOn(int line)
    {
        if (!CodeWindowText.IsReadOnlyLine(line))
            return false;
        statusBarService.SetTemporaryMessage(
            string.Format(localization.GetString("Str.CodeEditor.Msg.NoMarkOnReadOnlyText"), line),
            TimeSpan.FromSeconds(6));
        return true;
    }

    /// <summary>
    /// Replaces the header the buffer shows in front of the code with a freshly-rendered one, leaving the
    /// code untouched. Does nothing when the two are the same string.
    /// </summary>
    /// <remarks>
    /// <b>Replaces the REGION, rather than assigning <see cref="Document"/>.Text.</b> A whole-document
    /// assignment collapses every anchor AvaloniaEdit holds over the buffer -- the caret, the selection,
    /// the folding sections a server sent -- so the developer's cursor would jump to the top of the file on
    /// every nudge of a control in the designer. Replacing the first <c>bufferPrefix.Length</c> characters
    /// moves everything below it by the difference instead, which is what actually happened.
    ///
    /// <para>
    /// Diagnostic underlines, text colouring and document highlights use anchored segments too (#512),
    /// so a header replacement moves them with the code before the server answers again.
    /// </para>
    ///
    /// <para>
    /// The region is taken by the prefix's LENGTH, exactly as <see cref="BufferBody"/> splits, so the two
    /// cannot disagree about where the header ends. Since #273 task 3.7 the header is read-only to the
    /// developer, but a writer that does not ask the read-only sections can still change it (#701), and a header
    /// changed that way makes both wrong together rather than one of them silently.
    /// </para>
    ///
    /// <para>
    /// The view-model's own <see cref="CaretOffset"/> is moved with the text. The editor control moves its
    /// real caret itself on a document replace, but nothing pushes that back while the replace is in
    /// flight, and a document with no view attached has only this copy.
    /// </para>
    /// </remarks>
    internal void RefreshPrefix(string newPrefix)
    {
        if (string.Equals(newPrefix, bufferPrefix, StringComparison.Ordinal))
            return;

        // Clamped because a writer that does not ask the read-only sections (#701) can still delete the header,
        // leaving a document shorter than the prefix it is supposed to start with, and Replace would throw.
        var replaced = Math.Min(bufferPrefix.Length, Document.TextLength);
        var caret = CaretOffset;
        var before = bufferPrefix;

        // One undo group holding two things: the prefix change and the text change. Every write to this
        // document is recorded -- AvaloniaEdit has no unrecorded path, and NOT recording one would be worse
        // than recording it, because an undo entry holds an absolute offset and an unrecorded change above
        // it makes it replay against the wrong text.
        Document.UndoStack.StartUndoGroup();
        try
        {
            Document.UndoStack.Push(new HeaderWrite(this, before, newPrefix));
            bufferPrefix = newPrefix;
            Document.Replace(0, replaced, newPrefix);
        }
        finally
        {
            Document.UndoStack.EndUndoGroup();
        }

        if (caret >= replaced)
            CaretOffset = Math.Clamp(caret + newPrefix.Length - replaced, 0, Document.TextLength);
    }

    /// <summary>
    /// Makes the <c>Attribute VB_Name</c> line in the buffer's code say <paramref name="name"/>. Does
    /// nothing when it already does, or when the code carries no such line.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>For a form, a UserControl and a PropertyPage the line is in the body, not the header</b> — their
    /// code section opens with the leading <c>Attribute</c> run, which is why the prefix stops at the
    /// designer block's <c>End</c>. So this replaces one line below the prefix and leaves
    /// <see cref="bufferPrefix"/> alone. A <c>.bas</c> or <c>.cls</c> keeps its <c>VB_Name</c> in the
    /// header, where <see cref="RefreshPrefix"/> puts it. A headerless module may instead have a name
    /// typed into its body; that line follows a rename too (#3757).
    /// </para>
    /// <para>
    /// <b>Recorded, and marked as the IDE's own</b>, for the reasons <see cref="RefreshPrefix"/> gives: an
    /// unrecorded change above an undo entry makes that entry replay against the wrong text, and the mark is
    /// what stops Ctrl+Z in this window undoing a rename the developer made in the Properties window.
    /// </para>
    /// </remarks>
    internal void RetargetVbName(string name)
    {
        if (RegionWriter?.NameRewrite(Document.Text, bufferPrefix.Length, name,
                moduleDefinition is { } module && Format.PrefixCarriesName(module)) is not { } change)
            return;
        var (offset, length, line) = change;
        var caret = CaretOffset;

        Document.UndoStack.StartUndoGroup();
        try
        {
            Document.UndoStack.Push(new NameWrite(this));
            Document.Replace(offset, length, line);
        }
        finally
        {
            Document.UndoStack.EndUndoGroup();
        }

        if (caret >= offset + length)
            CaretOffset = Math.Clamp(caret + line.Length - length, 0, Document.TextLength);
        else if (caret > offset)
            CaretOffset = Math.Min(caret, offset + line.Length);
    }

    /// <summary>
    /// Puts back everything the IDE owns in this buffer: the header, and the name the code section gives; and,
    /// when <paramref name="qualifiers"/> is set, the qualifiers a save wrote into members' attribute runs.
    /// </summary>
    /// <remarks>
    /// <b>The qualifiers only after an undo that undid a save's rewrite of them</b> (#273 task 4.4). Undoing one
    /// puts back the qualifiers the buffer held before that save, which a file it wrote no longer holds, so a
    /// Ctrl+Z with no code edit before it, across a save of a form changed only in its designer, would otherwise
    /// leave the window holding a description's old name under its member. They are rewritten from the text as
    /// it now stands, so after an undo that also took back a rename the rewrite finds nothing to do: the
    /// declaration and its run name the old name together. Not after every undo of the IDE's writes, which would
    /// rewrite a stale loaded qualifier that no save had rewritten, and change a document by itself.
    /// </remarks>
    private void ReassertOwnedText(bool qualifiers = false)
    {
        RefreshPrefix(ModelHeader);
        if (identity is { Name: { Length: > 0 } name })
            RetargetVbName(name);
        if (qualifiers && RegionWriter?.SaveRewrites(Document.Text, bufferPrefix.Length) is { Count: > 0 } rewrites)
            WriteQualifiers(rewrites);
    }

    /// <summary>
    /// Undo in the code window: undoes the developer's last code edit, and never a designer change.
    /// </summary>
    /// <param name="popOne">
    /// Pops one undo entry. Supplied by the view as <c>TextEditor.Undo()</c> so the editor control still
    /// does its own caret and selection work; a test supplies <c>Document.UndoStack.Undo</c>.
    /// </param>
    /// <remarks>
    /// <b>A designer change reaches this window as a header write, and a header write is not an edit the
    /// developer made here.</b> The capability is explicit: a committed designer change shall not be
    /// undoable from the code window, shall not block the code window's undo of an earlier code edit, and
    /// shall not make that earlier edit undo the wrong text. Those three pull against each other, and this
    /// loop is what satisfies all of them: pop the IDE's own writes until an ordinary edit comes off with
    /// them, then put back what the IDE owns — the current header, since task 3.5 the <c>VB_Name</c> a
    /// rename wrote below it, and since task 4.4 the attribute qualifiers a save rewrote, when one was undone.
    ///
    /// <para>
    /// <b>Why the header goes back rather than the write simply being skipped.</b> An undo entry holds an
    /// absolute offset. The developer's edit was recorded against a document with the OLD header, so it can
    /// only replay correctly once that header is back — which is why the header write is undone first
    /// rather than stepped over. Re-applying afterwards leaves the window showing the form as it now is.
    /// </para>
    ///
    /// <para>
    /// <b>The cost is the redo stack</b>, which the re-application clears: a code edit undone across a
    /// designer change cannot be redone. That is a real loss, stated in the changelog rather than left to be
    /// found. It is smaller than either alternative — clearing the history destroys the undo the developer
    /// still wants, and stopping at the header write blocks undo altogether.
    /// </para>
    ///
    /// <para>
    /// The loop terminates: each turn pops an entry, and it stops at the first that is not a header write.
    /// A window holding nothing but designer changes undoes them all and puts the header back, which is the
    /// honest answer — there is no code edit in it to undo.
    /// </para>
    /// </remarks>
    internal void UndoRequested(Action popOne)
    {
        if (RefuseWholeFileWrite()) return;
        var undidOwnerWrite = false;
        qualifierWriteWasUndone = false;
        while (Document.UndoStack.CanUndo)
        {
            ownerWriteWasUndone = false;
            popOne();
            if (!ownerWriteWasUndone)
                break;
            undidOwnerWrite = true;
        }

        // Only when one was actually undone. Doing it unconditionally would push an entry and clear the
        // redo stack on every ordinary undo, which is the one thing an undo must not do. Both halves go back,
        // not only the header: a rename writes the VB_Name line in the same entry, and putting back the
        // header alone would leave the code section naming the form as it was before the rename, with
        // nothing afterwards that would ever repair it.
        if (undidOwnerWrite)
            ReassertOwnedText(qualifiers: qualifierWriteWasUndone);
    }

    internal bool ConditionalWin64OnlySetOnWindows => Settings.RDCoreWin64OnlySetOnWindows;

    // The provider's ids, in the order the code window shows them. The twinBASIC entries supply their own constants.
    private static readonly string?[] ConditionalTargetIds = [null, "vba32", "vba64", null, null, "rdcore"];

    internal string? ConditionalTargetId => ConditionalTargetIndex >= 0 && ConditionalTargetIndex < ConditionalTargetIds.Length
        ? ConditionalTargetIds[ConditionalTargetIndex] : null;

    private int ConditionalTargetFor(ProjectDefinition project) =>
        Math.Max(0, Array.IndexOf(ConditionalTargetIds, ConditionalCode?.DefaultTarget(project)));

    public CodeEditorViewModel Initialize(FormDefinition formElement)
    {
        this.formDefinition = formElement;
        ConditionalTargetIndex = ConditionalTargetFor(formElement.Owner);
        this.identity = DocumentIdentity.For(formElement);
        // Both subscriptions also reconcile the wire name. A document with no file is named
        // untitled:<Project>/<Name>, so BOTH its own rename and its project's change what servers should
        // call it, with no save involved at all -- and after #489 that is the ordinary state of a new
        // document rather than a corner case. A document that HAS a file is unaffected: its name is its
        // path, RenameAsync compares before acting, and a no-op rename costs one comparison.
        AutoDispose(formElement.ObservePropertyChanged(x => x.Name)
            .Subscribe(_ => { Title = ComputeTitle(); ReconcileWireName(); }));
        AutoDispose(formElement.Owner.ObservePropertyChanged(x => x.Name)
            .Subscribe(_ => { Title = ComputeTitle(); ReconcileWireName(); RefreshModelModified(); }));
        // The whole file, not the code section (#273 task 3.2). One line number now means the same
        // thing to the editor, a language server, the interpreter and the debugger.
        bufferPrefix = Format.CodePrefix(formElement);
        Document.Text = bufferPrefix + formElement.Code;
        ClearUndoHistoryAfterLoad();
        PlaceCaretBelowHeader();
        // It can have unsaved work already: put back after a crash, or never saved (#8610).
        RefreshModelModified();

        InitializeObjectNames();

        OpenToLanguageLayer();
        if (recentEditHistory is not null) AutoDispose(recentEditHistory.Track(identity, Document));

        Title = ComputeTitle();
        return this;
    }

    public CodeEditorViewModel Initialize(ModuleDefinition moduleElement)
    {
        this.moduleDefinition = moduleElement;
        ConditionalTargetIndex = ConditionalTargetFor(moduleElement.Owner);
        // BOTH halves, because a UserControl or PropertyPage HAS both and they are one file.
        //
        // This used to set only the module, while the designer's View Code went through
        // Initialize(FormDefinition) and set only the form part. Two tabs could then stand open over one
        // .ctl, each flushing to its own buffer — and the two save paths read different ones (SaveModule
        // serializes module.Code, SerializeFormToFile serializes formPart.Code). Code typed in one tab was
        // written by neither the other's save nor reported by IsDirty, which reads module.Code. It went
        // silently missing. (#152)
        //
        // Null for a .bas or .cls, which have no designer half — so everything downstream that tests
        // formDefinition stays correct for them without a kind check.
        this.formDefinition = moduleElement.FormPart;
        this.identity = DocumentIdentity.For(moduleElement);
        // Both subscriptions also reconcile the wire name. A document with no file is named
        // untitled:<Project>/<Name>, so BOTH its own rename and its project's change what servers should
        // call it, with no save involved at all -- and after #489 that is the ordinary state of a new
        // document rather than a corner case. A document that HAS a file is unaffected: its name is its
        // path, RenameAsync compares before acting, and a no-op rename costs one comparison.
        AutoDispose(moduleElement.ObservePropertyChanged(x => x.Name)
            .Subscribe(_ => { Title = ComputeTitle(); ReconcileWireName(); }));
        AutoDispose(moduleElement.Owner.ObservePropertyChanged(x => x.Name)
            .Subscribe(_ => { Title = ComputeTitle(); ReconcileWireName(); RefreshModelModified(); }));
        // As above. For a .ctl/.pag the prefix comes from the FormPart's designer half, and the body is
        // the MODULE's code -- which is the pairing the save path writes for those kinds too.
        bufferPrefix = Format.CodePrefix(moduleElement);
        Document.Text = bufferPrefix + moduleElement.Code;
        ClearUndoHistoryAfterLoad();
        PlaceCaretBelowHeader();
        RefreshModelModified();

        // A module with a designer half lists its controls like a form's editor does; one without falls
        // back to "(General)" alone, which is what this used to hardcode.
        InitializeObjectNames();

        OpenToLanguageLayer();
        if (recentEditHistory is not null) AutoDispose(recentEditHistory.Track(identity, Document));

        Title = ComputeTitle();
        return this;
    }

    /// <summary>
    /// Discards the undo entry the initial load leaves behind.
    /// </summary>
    /// <remarks>
    /// Loading the document is a <c>Document.Text</c> assignment, and AvaloniaEdit records every one — so
    /// without this the first Ctrl+Z in a freshly opened code window empties the buffer to nothing
    /// (measured, and a defect in its own right). It also matters to <see cref="UndoRequested"/>, which
    /// pops one entry past the header writes on the assumption that it is something the developer typed.
    /// </remarks>
    private void ClearUndoHistoryAfterLoad() => Document.UndoStack.ClearAll();

    /// <summary>
    /// Opens the window with its caret on the first line that can be typed on, below the header (#1518).
    /// </summary>
    /// <remarks>
    /// Offset 0 is the header's first line, which only the IDE changes, so a window opened there refused the first
    /// keystroke and showed nothing. VB6 shows no header, and its View Code puts the caret in the code. Set as the
    /// document loads, before there is a view, so a place asked for afterwards, by navigation or a breakpoint, moves it
    /// as before.
    /// </remarks>
    private void PlaceCaretBelowHeader() => CaretOffset = PastReadOnlyRegion(0);

    /// <summary>
    /// Hands this document to the language layer.
    ///
    /// <para>
    /// Called from <c>Initialize</c>, after the definition is assigned and after <c>Document.Text</c> is
    /// loaded, and from nowhere else. Both are load-bearing: the URI is not knowable before the first, and
    /// starting before the second would open the document with an empty buffer <em>and</em> turn the load
    /// assignment itself into a spurious change notification, because the session hooks
    /// <c>TextChanged</c> as it starts.
    /// </para>
    /// </summary>
    private void OpenToLanguageLayer()
    {
        // GetDocumentUri(), not a form-or-module expression written out again: a UserControl or
        // PropertyPage sets BOTH definition fields (#152) and the module must win. One rule, one place.
        // isProjectMember: true -- this window opens forms, modules, classes, UserControls and
        // PropertyPages, and every one of them is a member. That is what gates a `.cls` away from a LaTeX
        // server claiming the same extension (#279); the carried-file editor states the opposite.
        session = new LspDocumentSession(
            lspClient, Document, DocumentWireName.For(Identity), isProjectMember: true,
            ownerAddinId: Identity.Project.ContributedBy);

        // Forwarded into this class's own event rather than re-exposed as a pass-through. The view
        // subscribes once when it attaches and never replays, so a subscription that landed on the session
        // object instead would die with it — silently, and permanently blank.
        session.MarkersChanged += markers =>
        {
            Markers = markers;
            MarkersChanged?.Invoke(markers);
        };

        // The same piggyback as before: a fresh diagnostic set means the server has evidently just re-read
        // the document, which is the cheapest signal that its symbols are worth asking for again.
        session.DiagnosticsApplied += () => _ = RefreshSymbolsAsync();

        session.ChangeSent += () => analysis?.RefreshLenses();
        session.Start();
        ProjectLspDocument.Reopened(lspClient, Identity);

        if (languageServerStateHandler is null)
        {
            // Posted rather than raised inline: this arrives on whichever thread the connection is
            // running on, and every subscriber is a view. The dispatcher is taken here, on the UI thread: asked
            // for on the connection's thread while a headless test's setup has it cleared, Dispatcher.UIThread
            // makes that thread the UI thread (#2530).
            var uiThread = Avalonia.Threading.Dispatcher.UIThread;
            languageServerStateHandler = (_, _) =>
                uiThread.Post(() =>
                {
                    analysis?.Invalidate();
                    LanguageServerStateChanged?.Invoke();
                });
            lspClient.StateChanged += languageServerStateHandler;
            AutoDispose(new ActionDisposable(() =>
            {
                if (languageServerStateHandler is { } handler) lspClient.StateChanged -= handler;
            }));
        }
    }

    /// <summary>
    /// Replaces the whole buffer -- header and code both -- after the file watcher reloaded the underlying
    /// file from disk. Preserves the caret position best-effort. The <c>Document.Text</c> assignment raises
    /// <c>TextChanged</c>, which debounces a didChange to the LSP server so diagnostics refresh — no
    /// explicit LSP call is needed. Must be called on the UI thread.
    /// </summary>
    /// <remarks>
    /// <b>Both halves, and the prefix with them.</b> This took the code section alone and assigned it over
    /// a buffer whose prefix was still the header read when the document was opened. Since task 3.2 of
    /// hexide-io/HexIDE#273 the buffer is the whole file, so that dropped the header from the window and —
    /// because <see cref="BufferBody"/> then split at the stale prefix's length — the next flush cut the
    /// first line or two off the reloaded code and wrote the remainder back as the document. Silent data
    /// loss, and only on a file whose code section is longer than its header, which is most of them.
    ///
    /// <para>
    /// Unlike <see cref="RefreshPrefix"/> this does assign <c>Document.Text</c>, because the body changed
    /// too: there is no region to replace and no anchor below the change to preserve.
    /// </para>
    ///
    /// <para>
    /// <b>The caret is kept where it was in the code, as the marks are</b>, by moving it with the prefix's
    /// change in length. Put back at its old offset, a caret in the code landed in the header whenever the
    /// reload made the header longer -- two lines up from the first line of code, measured on a form whose
    /// designer block gained a longer caption -- and the editor unfolds a fold the caret moves into, so the
    /// header opened as though the developer had expanded it (#273 task 3.14). A caret that was in the header
    /// is left at its offset, clamped, since nothing says where the same text now is.
    /// </para>
    /// </remarks>
    internal void ReloadFrom(string newPrefix, string newBody)
    {
        EndTypedLine();
        var whole = newPrefix + newBody;
        var oldPrefixLength = bufferPrefix.Length;
        bufferPrefix = newPrefix;

        // The reload has already adopted the file's fidelity verdict into the same FormDefinition, so nothing
        // the framework watches changed. Raised before the early return below: an external fix to a form's
        // designer block can flip the verdict while leaving the code byte-identical. The section provider
        // reads the verdict live; this is for the banner (#475).
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(IsReadOnly)));
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(IsFormReadOnly)));
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(ReadOnlyReason)));
        // The tab's marker follows the model just replaced: clean after a reload from disk, edited after crash
        // recovery restores unsaved work into it (#499).
        RefreshModelModified();

        if (string.Equals(Document.Text, whole, StringComparison.Ordinal))
            return;
        var caret = CaretOffset;
        Document.Text = whole;
        if (caret >= oldPrefixLength)
            caret += newPrefix.Length - oldPrefixLength;
        CaretOffset = Math.Clamp(caret, 0, Document.TextLength);

        // The history is discarded, because what it describes is gone: every entry holds an absolute offset
        // into a document that has just been replaced wholesale from disk, and undoing back across the
        // reload would put content the file no longer has back into the buffer (#673). The designer half of
        // the same reload already does exactly this (FormEditViewModel.ReloadFromModel clears its own stack),
        // so the two halves of a reloaded document now agree rather than one of them keeping a history the
        // other threw away.
        Document.UndoStack.ClearAll();
    }

    // The selected text as it was when a view last let go of it. A selection placed since then, by a search or a server, is as it was asked for.
    private string? hiddenSelection;

    private void OnSelectionStartChanged() => hiddenSelection = null;
    private void OnSelectionLengthChanged() => hiddenSelection = null;

    /// <summary>A view of this document goes: remembers the text that is selected.</summary>
    internal void RememberSelection() =>
        hiddenSelection = SelectionLength > 0 && SelectionStart + SelectionLength <= Document.TextLength
            ? Document.GetText(SelectionStart, SelectionLength) : null;

    /// <summary>Forgets a selection that no longer covers the text that was selected, or that runs past the end.</summary>
    /// <remarks>No view keeps the selection in step while the tab is hidden, and a reload or a Replace All can change the text then.
    /// Dropped, not shortened or moved: it would cover text nobody selected, and the next key would replace it (#8746, #8771).</remarks>
    /// <param name="lostBox">A box was selected, and the view that shows the document now is a new one, without it. As an ordinary
    /// selection it would cover all the text between its corners.</param>
    internal void DropChangedSelection(bool lostBox)
    {
        var selected = hiddenSelection;
        hiddenSelection = null;
        if (!lostBox && SelectionStart + SelectionLength <= Document.TextLength
            && (selected is null || Document.GetText(SelectionStart, SelectionLength) == selected)) return;
        SelectionLength = 0;
        SelectionStart = CaretOffset = Math.Clamp(CaretOffset, 0, Document.TextLength);
        IsRectangularSelection = false;
    }

    private bool refreshingObjectNames;

    private void InitializeObjectNames()
    {
        PopulateObjectNames();
        if (formDefinition is { } form)
            AutoDispose(form.ObservePropertyChanged(x => x.Components, pushCurrentValueOnSubscribe: false)
                .Subscribe(_ => PopulateObjectNames()));
    }

    private void PopulateObjectNames()
    {
        if (formDefinition is null)
        {
            ObjectNames.Clear();
            ObjectNames.Add(GeneralObject);
            // Selected before the early return, not after the loop: a .bas or .cls has no designer half and
            // takes that return, and it still needs "(General)" selected rather than left null.
            SelectedObject = GeneralObject;
            return;
        }

        var rootType = formDefinition.Components.FirstOrDefault()?.VBTypeName;
        var isFormOrUserControl = rootType is "VB.Form" or "VB.UserControl";
        var omitLineAndShape = isFormOrUserControl || rootType == "VB.PropertyPage";
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var componentNames = new List<string>();
        foreach (var component in formDefinition.Components)
        {
            // VB6 SP6's Form Object box leaves out Line and Shape (#6283).
            if (omitLineAndShape && component.VBTypeName is "VB.Line" or "VB.Shape") continue;
            var name = ReferenceEquals(component, formDefinition.Components[0]) && RootEventPrefix is { } prefix
                ? prefix
                : component.GetPropertyOrDefault(VBProperties.NameProperty);
            if (name is { Length: > 0 } && names.Add(name))
                componentNames.Add(name);
        }

        // VB6 SP6's Form Object box sorts Form among its controls, after (General) (#6321).
        IEnumerable<string> orderedNames = isFormOrUserControl ? componentNames.Order(StringComparer.InvariantCultureIgnoreCase) : componentNames;
        var updated = orderedNames.Prepend(GeneralObject).ToArray();
        var current = SelectedObject;
        refreshingObjectNames = true;
        try
        {
            if (!ObjectNames.SequenceEqual(updated))
            {
                ObjectNames.Clear();
                foreach (var name in updated)
                    ObjectNames.Add(name);
            }

            SelectedObject = updated.FirstOrDefault(name => string.Equals(name, current, StringComparison.OrdinalIgnoreCase))
                ?? GeneralObject;
            RefreshProcedureNames();
        }
        finally { refreshingObjectNames = false; }
    }

    /// <summary>
    /// Brings the session's name back into agreement with the document, then tells servers it was saved.
    /// </summary>
    /// <remarks>
    /// Compared against <c>DocumentWireName.For(Identity)</c> rather than against anything on the event.
    /// The event matches EITHER half of a UserControl, and the code window's Save repoints the form part's
    /// path alone (#474) while the identity and the project file both use the module's — so reading the
    /// path off the event would re-open a UserControl under the wrong name, and only sometimes.
    /// </remarks>
    /// <summary>
    /// Re-announces this document under its current name, if that has changed. Does nothing otherwise.
    /// </summary>
    private void ReconcileWireName()
    {
        if (session is { } open) open.RenameAsync(DocumentWireName.For(Identity)).ListenErrors();
    }

    private async Task ReconcileThenAnnounceSaveAsync(LspDocumentSession open)
    {
        await open.RenameAsync(DocumentWireName.For(Identity));
        await open.NotifySavedAsync();
    }

    /// <summary>
    /// Cancels any pending debounce and immediately syncs the current document text to the LSP server.
    /// Call this before requests that depend on the server having up-to-date source (e.g. signatureHelp).
    /// </summary>
    internal Task FlushDocumentAsync(CancellationToken ct = default)
        => session?.FlushAsync(ct) ?? Task.CompletedTask;

    public async Task<DocumentSymbol[]> RequestSearchSymbolsAsync()
    {
        await FlushDocumentAsync();
        return LiveDocumentUri is { } uri ? await lspClient.RequestDocumentSymbolsAsync(uri) : [];
    }

    Task IOutlineDocument.RefreshSymbolsAsync() => RefreshSymbolsAsync();
    void IOutlineDocument.NavigateToSymbol(DocumentSymbol symbol) => NavigateToSymbol(symbol);

    internal async Task RefreshSymbolsAsync()
    {
        if (!lspClient.IsRunning || LiveDocumentUri is not { } uri)
        {
            ++symbolRefreshVersion;
            CancelSymbolRequest();
            _symbols = [];
            OnPropertyChanged(nameof(OutlineSymbols));
            return;
        }
        // Every diagnostics publish, from any server, refreshes, so with two servers publishing for one edit the
        // highest-priority one was asked for the same symbols two or three times over, each a second or more in a large
        // module, and only the last answer was used (#4162). A request for this text that is still waiting answers this
        // refresh too; one for older text is cancelled, so the server stops working on it. Once an answer is in, a later
        // publish asks again, as before: a fresh diagnostic set is still the sign the server has re-read the document.
        var checkpoint = Document.Version;
        if (symbolsWaiting is { } waiting && waiting.Uri == uri && ReferenceEquals(waiting.Checkpoint, checkpoint)) return;
        var version = ++symbolRefreshVersion;
        CancelSymbolRequest();
        var request = symbolsRequest = new CancellationTokenSource();
        symbolsWaiting = (uri, checkpoint);
        var text = Document.Text;
        DocumentSymbol[] symbols;
        try
        {
            await FlushDocumentAsync(request.Token);
            symbols = await lspClient.RequestDocumentSymbolsAsync(uri, request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { return; }
        finally
        {
            if (ReferenceEquals(symbolsRequest, request))
            {
                symbolsWaiting = null;
                symbolsRequest = null;
                request.Dispose();
            }
        }
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (version != symbolRefreshVersion || LiveDocumentUri != uri || text != Document.Text) return;
            _symbols = symbols;
            OnPropertyChanged(nameof(OutlineSymbols));
            // Event names come from the component, not symbols. Rebuilding that bound list reselects the
            // handler and moves a new stub's caret from its body to its declaration (#1865).
            if (SelectedObject == GeneralObject || SelectedObject is null)
                RefreshProcedureNames();
            SyncCombosToCaret();
        });
    }

    internal void NavigateToSymbol(DocumentSymbol symbol)
    {
        if (symbol.Kind == SymbolKind.Property && formDefinition is { } form && FindComponent(symbol.Name) is { } control)
        {
            editorService.EditForm(form, control);
            return;
        }
        if (symbol.Range.Start == symbol.Range.End) return;
        var position = symbol.SelectionRange.Start;
        if (position.Line < 0 || position.Line >= Document.LineCount) return;
        var line = Document.GetLineByNumber(position.Line + 1);
        this.NavigateToOffset(Math.Clamp(line.Offset + Math.Max(0, position.Character), line.Offset, line.EndOffset));
        FocusWindowRequest?.Invoke();
    }

    private int? lastPositionEditedLine;

    internal void LastPositionTextEntered(string text)
    {
        if (text.Length > 0 && !text.Contains('\r') && !text.Contains('\n'))
            lastPositionEditedLine = Document.GetLineByOffset(Math.Clamp(CaretOffset, 0, Document.TextLength)).LineNumber;
    }

    internal void RecordLastPosition()
    {
        if (identity is { } document && !unloading)
            eventBus.Publish(new LastPositionRecordedEvent(document,
                Document.GetLineByOffset(Math.Clamp(CaretOffset, 0, Document.TextLength)).LineNumber));
    }

    internal void LeaveLastPositionLine()
    {
        if (lastPositionEditedLine is not { } line) return;
        lastPositionEditedLine = null;
        if (identity is { } document && !unloading)
            eventBus.Publish(new LastPositionRecordedEvent(document, line));
    }

    private void OnCaretOffsetChanged()
    {
        if (lastPositionEditedLine is { } line &&
            Document.GetLineByOffset(Math.Clamp(CaretOffset, 0, Document.TextLength)).LineNumber != line)
            LeaveLastPositionLine();
        SyncCombosToCaret();
    }

    private bool syncingFromCaret;

    private void SyncCombosToCaret()
    {
        if (syncingFromCaret || _symbols is not { Length: > 0 } || ObjectNames.Count == 0) return;
        var line = Document.GetLineByOffset(Math.Clamp(CaretOffset, 0, Document.TextLength)).LineNumber - 1;
        var procedures = FlattenedSymbols()
            .Where(s => s.Kind is SymbolKind.Method or SymbolKind.Function ||
                (s.Kind is SymbolKind.Property && FindComponent(s.Name) is null))
            .OrderBy(s => s.Range.Start.Line).ToArray();
        static int LastLine(DocumentSymbol symbol) => symbol.Range.End.Character == 0 &&
            symbol.Range.End.Line > symbol.Range.Start.Line ? symbol.Range.End.Line - 1 : symbol.Range.End.Line;
        var symbol = procedures.Where(s => s.Range.Start.Line <= line && LastLine(s) >= line)
            .OrderByDescending(s => s.Range.Start.Line).ThenBy(LastLine).FirstOrDefault();
        if (symbol is null)
        {
            var next = procedures.FirstOrDefault(s => s.Range.Start.Line > line);
            // Trailing lines were not measured for #936; leave their selection alone.
            if (next is null && procedures.Length > 0) return;
            if (next is not null)
            {
                var onlyBlankOrComment = true;
                for (var i = line; i < next.Range.Start.Line && i < Document.LineCount; i++)
                {
                    var text = Document.GetText(Document.GetLineByNumber(i + 1)).TrimStart();
                    if (text.Length == 0 || text.StartsWith("'", StringComparison.Ordinal) ||
                        (text.StartsWith("Rem", StringComparison.OrdinalIgnoreCase) &&
                         (text.Length == 3 || char.IsWhiteSpace(text[3])))) continue;
                    onlyBlankOrComment = false;
                    break;
                }
                // VB6 gives the blank/comment run above a procedure to that procedure (oracle #936).
                if (onlyBlankOrComment) symbol = next;
            }
        }

        var obj = GeneralObject;
        var procedure = symbol is null ? DeclarationsProc : ProcedureEntry(symbol).Text;
        if (symbol is not null)
        {
            foreach (var name in ObjectNames.Where(n => n != GeneralObject).OrderByDescending(n => n.Length))
            {
                if (!symbol.Name.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase)) continue;
                var eventName = symbol.Name[(name.Length + 1)..];
                var ev = FindComponent(name)?.BaseClass.Events.FirstOrDefault(e =>
                    string.Equals(e.Name, eventName, StringComparison.OrdinalIgnoreCase));
                if (ev is null) continue;
                obj = name;
                procedure = ev.Name;
                break;
            }
        }
        syncingFromCaret = true;
        try
        {
            if (SelectedObject != obj) SelectedObject = obj;
            if (SelectedProcedure != procedure) SelectedProcedure = procedure;
        }
        finally { syncingFromCaret = false; }
    }

    private bool refreshingProcedureNames;
    private readonly Dictionary<string, DocumentSymbol> procedureSymbols = new();

    private void RefreshProcedureNames()
    {
        refreshingProcedureNames = true;
        try
        {
            var current = SelectedProcedure;
            ProcedureNames.Clear();
            procedureSymbols.Clear();

            if (SelectedObject == GeneralObject || SelectedObject is null)
            {
                ProcedureNames.Add(DeclarationsProc);
                // A form's controls can arrive as Property symbols too (RDCore, #4526); they belong in the Object
                // box. A procedure keeps its place even if it shares a component's name, such as "Form".
                var entries = FlattenedSymbols()
                    .Where(s => s.Kind is SymbolKind.Method or SymbolKind.Function ||
                        (s.Kind is SymbolKind.Property && FindComponent(s.Name) is null))
                    .Select(s => (Symbol: s, Entry: ProcedureEntry(s)))
                    .OrderBy(x => x.Entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(x => x.Entry.Accessor);
                foreach (var (symbol, entry) in entries)
                    if (procedureSymbols.TryAdd(entry.Text, symbol))
                        ProcedureNames.Add(entry.Text);
            }
            else
            {
                // Show events for the selected form/control
                var component = FindComponent(SelectedObject);
                if (component is not null)
                    foreach (var ev in component.BaseClass.Events)
                        ProcedureNames.Add(ev.Name);
            }

            SelectedProcedure = (current is not null && ProcedureNames.IndexOf(current) >= 0) ? current : null;
        }
        finally { refreshingProcedureNames = false; }
    }

    private static (string Name, string Text, int Accessor) ProcedureEntry(DocumentSymbol symbol)
    {
        if (symbol.Kind == SymbolKind.Property)
        {
            var accessors = new[] { "Get", "Let", "Set" };
            for (var i = 0; i < accessors.Length; i++)
                if (string.Equals(symbol.Detail, "Property " + accessors[i], StringComparison.OrdinalIgnoreCase))
                    return (symbol.Name, $"{symbol.Name} [Property{accessors[i]}]", i);
            for (var i = 0; i < accessors.Length; i++)
            {
                var suffix = $" ({accessors[i]})";
                if (symbol.Name.EndsWith(suffix, StringComparison.Ordinal))
                {
                    var name = symbol.Name[..^suffix.Length];
                    return (name, $"{name} [Property{accessors[i]}]", i);
                }
            }
        }
        return (symbol.Name, symbol.Name, 0);
    }

    private string? RootEventPrefix =>
        formDefinition?.Components.FirstOrDefault()?.BaseClass is { } rootClass && rootClass.PinnedRole() == ComponentRole.Form
            ? rootClass.Name
            : null;

    private ComponentInstance? FindComponent(string name)
    {
        if (formDefinition is null) return null;
        if (string.Equals(name, RootEventPrefix, StringComparison.OrdinalIgnoreCase))
            return formDefinition.Components[0];
        return formDefinition.Components
            .Where(c => string.Equals(c.GetPropertyOrDefault(VBProperties.NameProperty), name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(PropertyText.ArrayIndexOf)
            .FirstOrDefault();
    }

    private void OnSelectedObjectChanged(string? oldValue, string? newValue)
    {
        // Clearing and restoring the bound list can change selection without the developer choosing an object.
        if (refreshingObjectNames) return;
        RefreshProcedureNames();
        if (syncingFromCaret || newValue is null || newValue == GeneralObject ||
            FindComponent(newValue) is not { } component || !OpensItsFirstHandler(component)) return;

        var (eventName, handler) = FirstEventHandler(newValue, component);
        eventName ??= component.BaseClass.DesignerDoubleClickEvent;
        if (eventName is null) return;

        // Keep the user's selection during this caret move. The current symbols can predate the stub (#6261).
        syncingFromCaret = true;
        try
        {
            // The rebuilt list can retain the preceding object's event name (#6261). Handle the choice even then.
            refreshingProcedureNames = true;
            try { SelectedProcedure = eventName; }
            finally { refreshingProcedureNames = false; }

            if (handler >= 0)
            {
                this.NavigateToOffset(Document.GetLineByOffset(handler).EndOffset);
                FocusWindowRequest?.Invoke();
            }
            else
            {
                InsertEventHandlerStub(newValue, eventName);
            }
        }
        finally { syncingFromCaret = false; }
    }

    /// <summary>
    /// Every symbol the server reported, nesting included.
    /// </summary>
    /// <remarks>
    /// <c>textDocument/documentSymbol</c> answers with a tree, and servers differ on how deep they make it.
    /// The bundled VB6 server returns procedures at the top level; a server that reports the module as one
    /// symbol containing its procedures is equally conformant, and reading only the top level of that
    /// answer yields a procedure dropdown with the module's name in it and nothing else.
    /// </remarks>
    private IEnumerable<DocumentSymbol> FlattenedSymbols() =>
        _symbols is null ? [] : _symbols.SelectMany(s => s.Flatten());

    /// <summary>
    /// The name this document's LIVE session is known by, or null when no session is open.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Read off the session, not minted per request.</b> It used to call
    /// <c>DocumentWireName.For(Identity)</c> on every request, which reads the path live — so from the
    /// moment a document was first saved, every lifecycle notification still said <c>untitled:</c> while
    /// every request said <c>file:</c>. The bundled server answers an unknown URI with an empty array and
    /// no error, so hover, completion, folding, Go To Definition, rename and formatting simply went quiet,
    /// and the procedure dropdown emptied on the next diagnostics tick. Nothing logged, nothing thrown.
    /// </para>
    /// <para>
    /// Null when nothing is open, and the callers below answer emptily rather than asking. A request naming
    /// a document no server was told about is not a question with a wrong answer; it is a question nobody
    /// can be expected to have an answer to, and sending it invites exactly the silence above.
    /// </para>
    /// <para>
    /// Make EXE is why this must not be recomputed even when a session IS open: it repoints every
    /// document's path into a temporary folder and puts it back afterwards, so a name derived from the path
    /// mid-build would name a document the server never opened, twice.
    /// </para>
    /// </remarks>
    internal string? LiveDocumentUri => session is { IsOpen: true } open ? open.Uri : null;

    public void SaveForm() => StartSave(() => SaveDocumentAsync(false));
    public void SaveModule() => StartSave(() => projectService.SaveModule(moduleDefinition!, false));

    private Task SaveDocumentAsync(bool saveAs) => moduleDefinition != null
        ? projectService.SaveModule(moduleDefinition, saveAs)
        : projectService.SaveForm(formDefinition!, saveAs);

    internal Task? LatestSave { get; private set; }

    private void StartSave(Func<Task> saveAction)
    {
        var task = LatestSave = SaveWithFormattingAsync(saveAction);
#if DEBUG
        HexIDE.Automation.UiSaveFeedback.Started(task);
#endif
        task.ListenErrors();
    }

    private async Task SaveWithFormattingAsync(Func<Task> saveAction)
    {
        if (settingsService.FormatOnSave)
            await ApplyFormattingToDocumentAsync();
        await saveAction();
    }

    /// <summary>
    /// Requests formatting from the LSP server and applies edits to the document.
    /// Called automatically before save (keyword casing + indentation).
    /// </summary>
    private async Task ApplyFormattingToDocumentAsync()
    {
        if (!lspClient.IsRunning) return;
        try
        {
            await FlushDocumentAsync();
            var edits = await RequestFormattingAsync();
            if (edits.Length == 0) return;

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ApplyFormatting(edits));
        }
        catch (Exception ex)
        {
            Log.Debug("[save-format] {ErrorMessage}", ex.Message);
        }
    }

    /// <summary>
    /// Applies a server's formatting answer: the lines it changes, less any in a read-only region, as one
    /// undo step. Format on Save and Format Document both come through here.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Never applied as sent</b> (#273 phase 3, the formatting row of the writer policy). The bundled
    /// server used to answer with one edit replacing the whole document and re-indenting every designer line
    /// to column zero. Applied as sent, that rewrote the header. The body is split off by the header's LENGTH,
    /// so a shorter header also cut into the code: measured on a VB6-authored form, Format on Save lost the
    /// whole attribute block and sixteen lines below it. Since task 3.10 the bundled server sends one edit per
    /// run of changed lines and leaves protected lines out, but another server need not. So the answer is
    /// applied to a copy, reduced to the lines it actually changes, and anything touching the header or a
    /// member's attribute run is dropped. A kept whole-line deletion of a complete logical declaration then
    /// takes its run with it (#1890).
    /// </para>
    /// <para>
    /// Lines are compared without their terminators, so a server answering in <c>\n</c> for a
    /// <c>\r\n</c> buffer does not rewrite every line. The lines that are written keep the buffer's own
    /// terminator.
    /// </para>
    /// </remarks>
    /// <returns>What was applied and what was left out, for the callers that want to say so.</returns>
    internal Reduction ApplyFormatting(IReadOnlyList<TextEdit> edits)
    {
        if (RefuseWholeFileWrite()) return new Reduction([], 0);
        var before = Document.Text;
        var reduction = LineEdits.ReduceFormatting(before, Rewrite(before, edits),
            RegionsOf(before, bufferPrefix.Length), HangingRegionsNow);

        if (reduction.Changes.Count > 0)
        {
            // One undo step, applied from the end so each change's offset still holds.
            var lastFirst = new List<TextChange>(reduction.Changes);
            lastFirst.Reverse();
            ApplyAsOneStep(lastFirst);
        }

        if (reduction.DroppedLines > 0)
            Log.Information("Formatting left {Lines} line(s) of {Document} alone: they are in its header or a member's attribute lines",
                reduction.DroppedLines, identity?.Display);
        return reduction;
    }

    /// <summary>
    /// <paramref name="text"/> — which is this buffer's text — as <paramref name="edits"/> would leave it.
    /// </summary>
    /// <remarks>
    /// Positions are resolved against the live document's own line map, which is the one the server was
    /// sent. A position past the last line, which a whole-document edit often uses for its end, means the end
    /// of the text rather than an error.
    /// </remarks>
    private string Rewrite(string text, IReadOnlyList<TextEdit> edits)
    {
        var builder = new StringBuilder(text);
        foreach (var edit in Resolve(edits))
            builder.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Text);
        return builder.ToString();
    }

    /// <summary>
    /// <paramref name="edits"/> as offsets into the live buffer, last first, so each can be applied without
    /// moving the ones still to come.
    /// </summary>
    private List<TextChange> Resolve(IReadOnlyList<TextEdit> edits) => Resolve(Document, edits);

    private static List<TextChange> Resolve(TextDocument document, IReadOnlyList<TextEdit> edits)
    {
        int OffsetOf(Position position)
        {
            if (position.Line >= document.LineCount)
                return document.TextLength;
            var line = document.GetLineByNumber(position.Line + 1);
            return Math.Min(line.Offset + position.Character, line.EndOffset);
        }

        var resolved = new List<TextChange>(edits.Count);
        foreach (var edit in edits)
        {
            var start = OffsetOf(edit.Range.Start);
            resolved.Add(new TextChange(start, Math.Max(OffsetOf(edit.Range.End) - start, 0), edit.NewText));
        }
        return resolved.Select((change, index) => (change, index))
            .OrderByDescending(item => item.change.Offset)
            .ThenByDescending(item => item.index)
            .Select(item => item.change).ToList();
    }

    /// <summary>Applies changes that are already last first, as one undo step.</summary>
    private void ApplyAsOneStep(IReadOnlyList<TextChange> lastFirst)
    {
        Document.BeginUpdate();
        try
        {
            foreach (var change in lastFirst)
                Document.Replace(change.Offset, change.Length, change.Text);
        }
        finally
        {
            Document.EndUpdate();
        }
    }

    // ── The guarded write path (#273 task 3.9) ────────────────────────────────────────────────────────
    //
    // Every programmatic write into this buffer that is not the IDE's own goes through one of the members
    // below. The read-only section provider task 3.7 installs covers TYPING only; formatting, rename,
    // Replace, completion, Insert File, Enter, add-ins and automation all write the document directly and
    // never meet it. The policy for each is the design record's writer table.

    /// <summary>The read-only regions of this buffer as it stands: its header, and each member's attribute lines.</summary>
    /// <remarks>
    /// Cached against the document's version and the prefix it was composed with. The section provider asks
    /// on every keystroke, and the scan reads the whole buffer.
    /// </remarks>
    internal IReadOnlyList<TextRegion> ReadOnlyRegionsNow
    {
        get
        {
            var version = Document.Version;
            if (regionsCache is null || !ReferenceEquals(regionsCacheVersion, version)
                || regionsCachePrefixLength != bufferPrefix.Length)
            {
                regionsCache = RegionsOf(Document.Text, bufferPrefix.Length);
                regionsCacheVersion = version;
                regionsCachePrefixLength = bufferPrefix.Length;
            }
            return regionsCache;
        }
    }

    private IReadOnlyList<TextRegion> RegionsOf(string text, int prefixLength) =>
        RegionReader.Regions(TextForRegions(text, prefixLength), prefixLength, PrefixIsEntireHeader);

    /// <summary>
    /// The closing lines HexIDE added as a block was opened, each with the line that opened it. One typed by hand for that block takes its
    /// place (#8408).
    /// </summary>
    internal Dictionary<DocumentLine, DocumentLine> ClosersAdded { get; } = [];

    // Only an accepted input edit starts ownership; navigating onto a file's attributes never does (#3819).
    private DocumentLine? typedLine;
    internal event Action? RegionOwnershipChanged;

    internal void AcceptTypedEdit(int offset)
    {
        typedLine = Document.GetLineByOffset(offset);
        regionsCache = null;
        hangingCache = null;
    }

    internal void TypedCaretMoved(int offset, int selectionStart, int selectionLength)
    {
        if (typedLine is not { IsDeleted: false } line)
        {
            EndTypedLine();
            return;
        }
        if (Document.GetLineByOffset(offset) == line
            || (selectionLength > 0 && selectionStart <= line.EndOffset
                && selectionStart + selectionLength > line.Offset))
            return;
        EndTypedLine();
    }

    private void EndTypedLine()
    {
        if (typedLine is null) return;
        typedLine = null;
        regionsCache = null;
        hangingCache = null;
        RegionOwnershipChanged?.Invoke();
    }

    private string TextForRegions(string text, int prefixLength)
    {
        if (typedLine is not { IsDeleted: false } line || line.EndOffset > text.Length)
            return text;
        // Hide only a newly recognised member attribute line from the reader. The file's leading run and
        // a declaration with an existing run keep their usual protection. Offsets and line breaks stay put.
        if (!RegionReader.Regions(text, prefixLength, PrefixIsEntireHeader).Any(r => r.Anchor is not null && r.Touches(line.Offset, line.Length)))
            return text;
        return text.Remove(line.Offset, line.Length).Insert(line.Offset, new string(' ', line.Length));
    }

    private bool PrefixIsEntireHeader => moduleDefinition is { } module && Format.PrefixCarriesName(module);

    private IReadOnlyList<TextRegion>? regionsCache;
    private ITextSourceVersion? regionsCacheVersion;
    private int regionsCachePrefixLength;

    /// <summary>
    /// The read-only regions of this buffer as it stands that hang from the line above them, a VB6 member's attribute
    /// runs (<see cref="IReadOnlyRegionReader.HangingRegions"/>). Empty with no reader.
    /// </summary>
    /// <remarks>
    /// Cached as <see cref="ReadOnlyRegionsNow"/> is, the prefix's length included: a reload whose text is the
    /// buffer's own but whose split is not returns before it changes the document, so the version alone would keep
    /// regions read against the old split. The view reads it once an edit group has changed the text and once as the
    /// group begins, to keep a fold on each (#273 task 4.3), and when a step to the right lands at the end of one;
    /// never at every change of a group, which made a format of N lines N whole-buffer scans (task 4.3 review,
    /// <see cref="HangingRegionScans"/>).
    /// </remarks>
    internal IReadOnlyList<HangingRegion> HangingRegionsNow
    {
        get
        {
            var version = Document.Version;
            if (hangingCache is null || !ReferenceEquals(hangingCacheVersion, version)
                || hangingCachePrefixLength != bufferPrefix.Length)
            {
                hangingCache = RegionReader.HangingRegions(TextForRegions(Document.Text, bufferPrefix.Length), bufferPrefix.Length);
                hangingCacheVersion = version;
                hangingCachePrefixLength = bufferPrefix.Length;
                HangingRegionScans++;
            }
            return hangingCache;
        }
    }

    /// <summary>
    /// How many times <see cref="HangingRegionsNow"/> has read the whole buffer, for the tests that hold the code window
    /// to one read per edit group however many changes the group makes (#273 task 4.3 review).
    /// </summary>
    internal int HangingRegionScans { get; private set; }

    private IReadOnlyList<HangingRegion>? hangingCache;
    private ITextSourceVersion? hangingCacheVersion;
    private int hangingCachePrefixLength;

    /// <summary>
    /// The section provider the view installs on its text area (task 3.7): the regions above plus the
    /// whole-document verdict, both read live, so it never needs replacing.
    /// </summary>
    internal CodeWindowReadOnlySections ReadOnlySections =>
        readOnlySections ??= new CodeWindowReadOnlySections(Document, () => IsReadOnly, () => ReadOnlyRegionsNow,
            () => HangingRegionsNow, RegionReader);

    private CodeWindowReadOnlySections? readOnlySections;

    /// <inheritdoc/>
    public bool IsReadOnlyRegion(int offset, int length) =>
        ReadOnlyRegions.Changes(ReadOnlyRegionsNow, offset, length);

    /// <summary>
    /// Whether a keystroke's write at this span is refused: the whole file is held read-only
    /// (<see cref="IsReadOnly"/>), or the span changes a read-only region. This is the question the section
    /// provider answers for AvaloniaEdit's own typing, asked by the window's keys that write the document
    /// themselves (Enter's auto-close and auto-indent, a completion's commit), so the banner's "typing in this
    /// window is refused" holds for them too.
    /// </summary>
    public bool RefusesTyping(int offset, int length)
    {
        if (!IsReadOnly && !IsReadOnlyRegion(offset, length))
            return false;
        statusBarService.SetTemporaryMessage(ReadOnlyEditMessage, TimeSpan.FromSeconds(6));
        return true;
    }

    internal string ReadOnlyEditMessage => localization.GetString(IsReadOnly
        ? "Str.CodeEditor.FileNotSaved.Banner"
        : "Str.CodeEditor.Msg.TypingChangesReadOnlyText");

    /// <inheritdoc/>
    public (int Offset, int Length) WidenDeletion(int offset, int length) =>
        ReadOnlySections.WidenDeletion(offset, length);

    /// <inheritdoc/>
    public Func<int, int, bool> SnapshotReadOnlyRegions()
    {
        var regions = ReadOnlyRegionsNow;
        return (offset, length) => ReadOnlyRegions.Changes(regions, offset, length);
    }

    /// <summary>
    /// Where text meant for <paramref name="offset"/> goes instead, for a writer whose text "goes after the
    /// region": the end of the read-only region the offset falls in, or the offset itself when it falls in
    /// none.
    /// </summary>
    internal int PastReadOnlyRegion(int offset)
    {
        foreach (var region in ReadOnlyRegionsNow)
        {
            if (region.Touches(offset, 0))
                return region.End;
        }
        return offset;
    }

    /// <summary>
    /// Edit &gt; Insert File: asks for a file and puts its text in place of the selection, or after a read-only
    /// region the selection touches.
    /// </summary>
    /// <remarks>
    /// The picker is the window manager's, which is the one automation can answer
    /// (<c>answer_next_file_dialog</c>). The view used to ask the storage provider itself — the only picker in
    /// the IDE that did — so an automated run opened a real native dialog and waited for a person.
    /// </remarks>
    internal async Task InsertFileAsync(int selectionStart, int selectionLength)
    {
        if (RefuseWholeFileWrite()) return;
        var files = await windowManager.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = localization.GetString("Str.CodeEditor.Dialog.InsertFileTitle"),
            AllowMultiple = false,
        });
        if (files is not { Count: > 0 })
            return;

        var content = DocumentNewLines.Normalize(await System.IO.File.ReadAllTextAsync(files[0]), Document.Text);
        if (RefuseWholeFileWrite()) return;
        if (InsertPastReadOnlyRegion(selectionStart, selectionLength, content) is { } caret)
        {
            CaretOffset = caret;
            return;
        }
        // Keep the described declaration before its run and place the remaining file text after it (task 4.5).
        if (InsertLineBreakPastRun(selectionStart, selectionLength, content) is { } placed)
        {
            CaretOffset = placed.End;
            return;
        }
        Document.Replace(selectionStart, selectionLength, content);
        CaretOffset = selectionStart + content.Length;
    }

    /// <summary>
    /// Insert File's text, when the selection it would replace touches a read-only region: written after the
    /// region instead, on lines of its own, replacing nothing.
    /// </summary>
    /// <returns>
    /// Where the caret goes after the inserted text; or null when the selection touches no region, and the
    /// caller replaces it as usual — the selection is the developer's choice everywhere else.
    /// </returns>
    internal int? InsertPastReadOnlyRegion(int selectionStart, int selectionLength, string content)
    {
        if (!IsReadOnlyRegion(selectionStart, selectionLength))
            return null;

        var at = PastReadOnlyRegion(selectionStart);
        if (at == selectionStart)
            at = PastReadOnlyRegion(selectionStart + selectionLength);

        var newline = DocumentNewLines.Of(Document.Text);
        content = TextUtilities.NormalizeNewLines(content, newline);
        if (!content.EndsWith('\n') && !content.EndsWith('\r'))
            content += newline;
        // A region that runs to the end of a file with no final line break ends mid-line.
        if (at > 0 && Document.GetCharAt(at - 1) is not ('\n' or '\r'))
            content = newline + content;

        Document.Insert(at, content);
        return at + content.Length;
    }

    /// <summary>
    /// Writes text holding a line break that would replace <c>[offset, offset + length)</c> at the end of a line a
    /// member's run describes, keeping its declaration before the run and the remaining text after it, as one undo step
    /// (#273 task 4.5). The section provider decides where (<see cref="CodeWindowReadOnlySections.PlaceLineBreak"/>).
    /// </summary>
    /// <returns>Where the two parts went; or null when the rule does not apply, and nothing was written.</returns>
    /// <remarks>
    /// The window's line breaks all come here: Enter and Shift+Enter, a paste, Insert File and automation's
    /// <c>type_text</c>. Put where the text asked, the line break would leave the run hanging from the last line of
    /// the text, describing whatever that declares and most often nothing.
    /// </remarks>
    internal LineBreakPastRun? InsertLineBreakPastRun(int offset, int length, string text)
    {
        if (ReadOnlySections.PlaceLineBreak(offset, length, text) is not { } placed)
            return null;

        Document.BeginUpdate();
        try
        {
            // The later offset first, so the earlier one still means what it meant.
            Document.Insert(placed.TailAt, placed.Tail);
            if (placed.Length > 0 || placed.Head.Length > 0)
                Document.Replace(placed.Offset, placed.Length, placed.Head);
        }
        finally
        {
            Document.EndUpdate();
        }
        return placed;
    }

    internal string NoQuickFixMenuLabel => localization.GetString("Str.CodeEditor.Context.NoQuickFix");

    internal string NoQuickFix => localization.GetString("Str.CodeEditor.QuickFix.NoEdit");

    internal async Task<OfferedCodeAction[]> RequestCodeActionsAsync(int offset, CancellationToken ct = default)
    {
        if (LiveDocumentUri is not { } uri || ProblemsToFix(offset, out var caret) is not { Length: > 0 } diagnostics) return [];
        await FlushDocumentAsync(ct);
        return await lspClient.RequestCodeActionsAsync(uri, caret, diagnostics, ct);
    }

    /// <summary>Whether a server has a quick fix for the line of <paramref name="offset"/>, asked for the bulb and for nobody else.</summary>
    internal async Task<bool> HasQuickFixAsync(int offset, CancellationToken ct = default)
    {
        if (!MayHaveQuickFix(offset) || LiveDocumentUri is not { } uri) return false;
        var diagnostics = ProblemsToFix(offset, out var caret);
        await FlushDocumentAsync(ct);
        return await lspClient.HasQuickFixAsync(uri, caret, diagnostics, ct);
    }

    /// <summary>Whether there is anything to ask a server about for the line of <paramref name="offset"/>, which costs nothing to know.</summary>
    /// <remarks>What is known of a text that has changed since is no longer its problems. They come with the next diagnostics.</remarks>
    internal bool MayHaveQuickFix(int offset) => !IsReadOnly && LiveDocumentUri is { } uri && !AwaitingDiagnostics
        && lspClient.SupportsCapability(uri, "codeActionProvider") && ProblemsToFix(offset, out _).Length > 0;

    private Diagnostic[] ProblemsToFix(int offset, out HexIDE.Lsp.Messages.Range caret)
    {
        var location = Document.GetLocation(offset);
        var at = new Position(location.Line - 1, location.Column - 1);
        caret = new(at, at);
        return QuickFixProblems.OnLineOf(at, session?.Diagnostics ?? []);
    }

    /// <summary>The name of the list of quick fixes, without its access key.</summary>
    internal string QuickFixesCaption => HexIDE.Automation.MenuPath.StripAccessKey(localization.GetString("Str.CodeEditor.QuickFix.Title"));

    internal string NoCodeActionsMenuLabel => localization.GetString("Str.CodeEditor.NoCodeActions");

    internal async Task<OfferedCodeAction[]> RequestCodeActionsAsync(int offset, int length, string[]? only,
        CancellationToken ct = default)
    {
        if (LiveDocumentUri is not { } uri || session is null) return [];
        Position At(int at)
        {
            var location = Document.GetLocation(at);
            return new Position(location.Line - 1, location.Column - 1);
        }
        static int Compare(Position a, Position b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Character.CompareTo(b.Character);
        var range = new HexIDE.Lsp.Messages.Range(At(offset), At(offset + length));
        var diagnostics = session.Diagnostics.Where(d => length == 0
            ? Compare(d.Range.Start, range.Start) <= 0 && (Compare(range.Start, d.Range.End) < 0 || d.Range.Start == range.Start && d.Range.End == range.Start)
            : Compare(d.Range.Start, range.End) < 0 && (Compare(range.Start, d.Range.End) < 0
                || d.Range.Start == d.Range.End && d.Range.Start == range.Start)).ToArray();
        await FlushDocumentAsync(ct);
        return await lspClient.RequestCodeActionsAsync(uri, range, diagnostics, only, ct);
    }

    internal async Task<string?> ApplyCodeActionAsync(OfferedCodeAction action, CancellationToken ct = default)
    {
        if (action.DisabledReason is { } disabled) return disabled;
        if (action.Resolve is { } resolve) action = await resolve(ct);
        if (action.DisabledReason is { } resolvedReason) return resolvedReason;
        if (action.Edit is null && action.Command is null) return NoQuickFix;
        if (action.Edit is { } edit && ApplyRename(edit, "", action.DocumentFor, codeAction: true) is { } refusal) return refusal;
        if (action.Command is { } command)
        {
            if (action.Edit is { } applied)
            {
                var uris = applied.DocumentChanges is { } changes
                    ? changes.Where(c => c.TextDocument is not null).Select(c => c.TextDocument!.Uri)
                    : applied.Changes?.Keys.AsEnumerable() ?? [];
                foreach (var uri in uris.Distinct(LspDocumentUri.Comparer))
                {
                    var target = LspDocumentUri.AreSame(uri, GetDocumentUriPublic()) ? this
                        : editorService.CodeDocumentForUri(uri) is { } identity ? editorService.FindOpenCode(identity) : null;
                    if (target is not null) await target.FlushDocumentAsync(ct);
                }
            }
            if (await TryRunClientCommandAsync(command)) return null;
            if (action.CanExecute?.Invoke(command) != true || action.Execute is not { } execute)
                return string.Format(localization.GetString("Str.CodeEditor.QuickFix.UnsupportedCommand"), command.CommandName);
            try { await execute(command, ct); }
            catch (HexIDE.Addins.AddinCommandException ex) { return ex.Message; }
        }
        return null;
    }

    /// <summary>Checks every target before writing any buffer, then gives each its own undo step.</summary>
    internal string? ApplyRename(WorkspaceEdit edit, string oldName, Func<string, RenameDocumentSnapshot?>? documentFor = null, bool codeAction = false, bool takeFocus = true)
    {
        string Refuse(string uri, string key = "Str.CodeEditor.Msg.RenameDocumentRefused")
        {
            if (codeAction) key = key == "Str.CodeEditor.Msg.RenameDocumentRefused"
                ? "Str.CodeEditor.QuickFix.Refused" : "Str.CodeEditor.QuickFix.ChangedTarget";
            return string.Format(localization.GetString(key), editorService.DocumentNameForUri(uri) ?? uri);
        }

        var targets = new List<(string Uri, int? Version, TextEdit[] Edits)>();
        // documentChanges takes precedence when a server supplies both representations (LSP 3.17).
        if (edit.DocumentChanges is { } documentChanges)
        {
            foreach (var change in documentChanges)
            {
                if (change.Kind is not null || change.TextDocument is null || change.Edits is null)
                    return Refuse(change.TextDocument?.Uri ?? change.Uri ?? change.OldUri ?? change.Kind ?? "?");
                if (change.Edits.Length > 0)
                    targets.Add((change.TextDocument.Uri, change.TextDocument.Version, change.Edits));
            }
        }
        else if (edit.Changes is { } changes)
        {
            foreach (var change in changes)
                if (change.Value.Length > 0) targets.Add((change.Key, null, change.Value));
        }

        // Snapshot the server's knowledge before OpenCodeForUri starts sessions for closed windows.
        var versions = targets.Select(t => (Local: LspDocumentSession.VersionsFor(lspClient, t.Uri),
            Server: documentFor?.Invoke(t.Uri))).ToArray();
        var prepared = new List<(string Uri, DocumentIdentity Identity, List<TextChange> Changes)>();
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            var identity = LspDocumentUri.AreSame(target.Uri, GetDocumentUriPublic())
                ? Identity : editorService.CodeDocumentForUri(target.Uri);
            if (identity is null) return Refuse(target.Uri);
            var editor = identity == Identity ? this : editorService.FindOpenCode(identity);
            var module = identity.Module;
            var form = module is not null ? module.FormPart : identity.Form;
            if (module is { CanSaveFaithfully: false } || form is { CanSaveFaithfully: false }) return Refuse(target.Uri);
            // The target's own project decides its prefix and its regions, and it needn't be this window's (#4053).
            var targetFormat = ProjectFormats.Of(identity.Project, module);
            var targetReader = ProjectFormats.ReaderOf(identity.Project, module);
            var targetRules = ProjectFormats.RulesOf(identity.Project, module);
            var prefix = editor?.bufferPrefix ?? (module is not null ? targetFormat.CodePrefix(module) : targetFormat.CodePrefix(form!));
            var document = editor?.Document ?? new TextDocument(prefix + (module?.Code ?? form!.Code));
            var (local, server) = versions[i];
            if (codeAction && server is not null && server.Text != document.Text)
                return Refuse(target.Uri, "Str.CodeEditor.Msg.RenameStaleVersion");
            var sent = documentFor is null ? local?.Sent : server?.Version;
            if (target.Version is { } version && sent is { } lastSent)
            {
                if (version != lastSent || (local is { } known && known.Current != known.Sent)
                    || (server is not null && server.Text != document.Text))
                    return Refuse(target.Uri, "Str.CodeEditor.Msg.RenameStaleVersion");
            }
            else if (target.Version is null && server is not null)
            {
                if (server.VersionChanged || server.Text != document.Text || (local is { } known && known.Current != known.Sent))
                    return Refuse(target.Uri, "Str.CodeEditor.Msg.RenameStaleVersion");
            }
            else
            {
                editor?.RefreshModelModified();
                var modified = editor?.IsModified ?? (module is not null
                    ? projectService.HasUnsavedChanges(module) : projectService.HasUnsavedChanges(form!));
                if (modified) return Refuse(target.Uri, "Str.CodeEditor.Msg.RenameUnsavedChanges");
            }

            var wasSent = documentFor is null ? local is not null : server is not null;
            // Opening its window sends it, and then the server's places are for HexIDE's text.
            string RefusePlace() => wasSent || editor is not null ? Refuse(target.Uri)
                : string.Format(localization.GetString("Str.CodeEditor.Msg.ClosedInAnotherEncoding"), editorService.DocumentNameForUri(target.Uri) ?? target.Uri);

            // Duplicate aliases and malformed ranges cannot be allowed to turn a checked answer into
            // a partial write. Resolve otherwise clamps positions, which is useful for other writers.
            if (prepared.Any(p => p.Identity == identity)) return Refuse(target.Uri);
            foreach (var textEdit in target.Edits)
            {
                bool Valid(Position p) => p.Line >= 0 && p.Line < document.LineCount
                    && p.Character >= 0 && p.Character <= document.GetLineByNumber(p.Line + 1).Length;
                if (textEdit.NewText is null || !Valid(textEdit.Range.Start) || !Valid(textEdit.Range.End)
                    || textEdit.Range.End.Line < textEdit.Range.Start.Line
                    || (textEdit.Range.End.Line == textEdit.Range.Start.Line
                        && textEdit.Range.End.Character < textEdit.Range.Start.Character)) return RefusePlace();
            }
            var resolved = Resolve(document, target.Edits);
            for (var j = 1; j < resolved.Count; j++)
                if (resolved[j].Offset + resolved[j].Length > resolved[j - 1].Offset) return Refuse(target.Uri);
            if (resolved.Any(c => ReadOnlyRegions.Changes(targetReader.Regions(document.Text, prefix.Length,
                    module is not null && targetFormat.PrefixCarriesName(module)), c.Offset, c.Length)
                && (codeAction || targetRules?.RenameMayWrite(document.Text, prefix.Length, resolved, c) != true)))
                return Refuse(target.Uri);
            if (!wasSent && resolved.Any(change => UnsentText.CanBeMeantForAnotherPlace(document, change, oldName))) return RefusePlace();
            prepared.Add((target.Uri, identity, resolved));
        }

        var caret = CaretOffset;
        var sourceChanges = prepared.FirstOrDefault(p => p.Identity == Identity).Changes;
        if (sourceChanges is not null)
        {
            var shift = 0;
            foreach (var change in sourceChanges.OrderBy(c => c.Offset))
            {
                if (caret < change.Offset) break;
                if (caret <= change.Offset + change.Length)
                {
                    caret = change.Offset + shift + Math.Min(caret - change.Offset, change.Text.Length);
                    shift = 0;
                    break;
                }
                shift += change.Text.Length - change.Length;
            }
            caret += shift;
        }
        foreach (var target in prepared)
            (target.Identity == Identity ? this : takeFocus ? editorService.OpenCodeForUri(target.Uri)!
                : editorService.OpenCodeForUri(target.Uri, false)!).ApplyAsOneStep(target.Changes);
        if (prepared.Count > 0 && takeFocus) editorService.OpenCodeForUri(GetDocumentUriPublic());
        CaretOffset = Math.Clamp(caret, 0, Document.TextLength);
        if (prepared.Count > 0 && !codeAction)
            statusBarService.SetTemporaryMessage(string.Format(localization.GetString("Str.CodeEditor.Msg.RenamedInModules"),
                prepared.Count), TimeSpan.FromSeconds(5));
        return null;
    }

    /// <summary>
    /// Applies a server's rename, or refuses it as a whole when it would change a read-only region.
    /// </summary>
    /// <param name="edits">The server's edits to this document.</param>
    /// <param name="oldName">The name being renamed, which a member's own attribute lines are allowed to follow.</param>
    /// <returns>Null when applied; otherwise the reason, in words for the developer.</returns>
    /// <remarks>
    /// <para>
    /// <b>Refused rather than clipped</b>, unlike formatting. A rename is one change to one name: applied in
    /// part, it leaves the name meaning two things. And the refusal is not rare, because the bundled server's
    /// rename is lexical and whole-word over the buffer — with a designer block in it, renaming a local
    /// called <c>Caption</c>, <c>Top</c> or <c>Index</c>, or a control's name, would otherwise rewrite the
    /// form's layout. A control is renamed in the Properties window, as in VB6.
    /// </para>
    /// <para>
    /// <b>The one write into a region it allows</b> is a member's qualifier in its own attribute lines, when the
    /// same answer renames that member (<see cref="IReadOnlyRegionRules.RenameMayWrite"/>): <c>Attribute Total.VB_Description</c>
    /// follows <c>Total</c> becoming <c>GrandTotal</c>. Nothing depends on a server sending it, since the next
    /// save of the document rewrites those qualifiers anyway (#273 task 4.4), but a server that does is right to.
    /// </para>
    /// </remarks>
    internal string? ApplyRename(IReadOnlyList<TextEdit> edits, string oldName)
    {
        var changes = Resolve(edits);

        foreach (var refused in changes)
        {
            if (!ReadOnlyRegions.Changes(RegionsOf(Document.Text, bufferPrefix.Length), refused.Offset, refused.Length)
                || RegionRules?.RenameMayWrite(Document.Text, bufferPrefix.Length, changes, refused) == true)
                continue;
            Log.Information("Refused a rename of {Name} in {Document}: an edit at offset {Offset} is in a read-only region",
                oldName, identity?.Display, refused.Offset);
            return localization.GetString("Str.CodeEditor.Msg.RenameChangesReadOnlyText");
        }

        ApplyAsOneStep(changes);
        return null;
    }

    /// <summary>
    /// Why <paramref name="newName"/> cannot be the new name of a rename, or null when it may be: refused before
    /// the request is sent (#273 task 4.4), so a server is never asked to write it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The rule names are chosen by everywhere else</b> (<see cref="ProjectNaming.IsValidName"/>): a letter, then
    /// letters, digits and underscores. Each refusal it makes is measured or certain. A leading or lone
    /// underscore and a bracketed name were measured illegal against <c>vb6.exe</c> (the oracle's
    /// <c>continuation-vs-identifier</c> and "VB6 has no bracket-escaped identifiers"), and a leading digit, a
    /// space, a <c>.</c> or a type-declaration character cannot be part of a name at all.
    /// </para>
    /// <para>
    /// <b>Then the six words VB6 was measured to refuse though they have a name's shape</b>
    /// (<see cref="ProjectNaming.IsReservedWord"/>): <c>Rem</c>, <c>Empty</c>, <c>New</c>, <c>Nothing</c>,
    /// <c>Me</c> and <c>Attribute</c>. Each has a message of its own, because the shape rule's says what a name
    /// is made of, and these are made of exactly that. Renamed to <c>Rem</c>, <c>Function Total</c> would no
    /// longer compile, and a body line <c>Rem = mSum</c> would turn into a comment, in VB6 and in the interpreter
    /// alike.
    /// </para>
    /// <para>
    /// <b>What it does not refuse, because nothing measured says to</b>: any other keyword, a name past any
    /// length, and a letter outside ASCII, which VB6 may accept in its code page.
    /// </para>
    /// </remarks>
    internal string? NewNameRefusal(string newName) =>
        !ProjectNaming.IsValidName(newName)
            ? string.Format(localization.GetString("Str.Naming.Msg.NotAVb6Name"), newName)
            : ProjectNaming.IsReservedWord(newName)
                ? string.Format(localization.GetString("Str.Naming.Msg.ReservedWord"), newName)
                : null;

    /// <summary>
    /// Why <paramref name="word"/> cannot be renamed from <paramref name="offset"/>, or null when it can.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A name in the header or in a member's attribute lines is not the developer's to rename there: a control
    /// is renamed in the Properties window, and a member from its declaration, which its attribute lines then
    /// follow.
    /// </para>
    /// <para>
    /// Nor is a name the designer block declares, wherever the caret is. Its declaration is in the header, so
    /// a rename that keeps off the header renames the code's references and not the control, and the code no
    /// longer compiles. Before a server kept off the header this was refused anyway, because its answer
    /// reached the header; now it has to be refused on purpose.
    /// </para>
    /// <para>
    /// Asked before the name prompt rather than left to the server's answer, because a server keeping to the
    /// language-server rule answers both with nothing at all (hexide-io/HexIDE#273 task 3.10), and nothing is
    /// indistinguishable from a rename that found no occurrences.
    /// </para>
    /// </remarks>
    internal string? RenameRefusalAt(int offset, string word) =>
        IsReadOnlyRegion(offset, 0) || RegionRules?.HeaderDeclares(Document.Text, bufferPrefix.Length, word) == true
            ? localization.GetString("Str.CodeEditor.Msg.RenameChangesReadOnlyText")
            : null;

    /// <summary>
    /// Replaces this document's content through <see cref="ContentReplacementRules"/>: the rule add-in
    /// <c>SetContent</c> and automation <c>set_file_content</c> share. Refused when the file is held read-only
    /// as a whole or the replacement rule refuses it.
    /// </summary>
    public ContentReplacement ReplaceContent(string incoming)
    {
        if (IsReadOnly)
            return new ContentReplacement(null, ReadOnlyWriteRefusal, HeaderKept: false);

        var result = ContentReplacementRules.Replace(Document.Text, bufferPrefix,
            DocumentNewLines.Normalize(incoming, Document.Text), RegionReader, RegionRules);
        if (result.NewText is { } text)
            Document.Text = text;
        return result;
    }

    /// <summary>
    /// Applies edits an add-in computed against this buffer, or refuses them all when the file is held
    /// read-only as a whole or any would change a read-only region.
    /// </summary>
    /// <param name="edits">The edits, as offsets in this buffer.</param>
    /// <param name="describe">
    /// How the refusal names the edit at an index, in the caller's own terms. Without it the edit is named by the
    /// 1-based line and column its offset falls at, counted from the top of the file.
    /// </param>
    /// <returns>Null when applied; otherwise why not, naming the refused edit or the members the result would change.</returns>
    internal string? ApplyEdits(IReadOnlyList<TextChange> edits, Func<int, string>? describe = null)
    {
        if (IsReadOnly)
            return ReadOnlyWriteRefusal;

        var regions = ReadOnlyRegionsNow;
        for (var i = 0; i < edits.Count; i++)
        {
            var edit = edits[i];
            if (ReadOnlyRegions.Changes(regions, edit.Offset, edit.Length))
            {
                var at = Document.GetLocation(edit.Offset);
                return $"{describe?.Invoke(i) ?? $"The edit at line {at.Line}, column {at.Column}"} would change "
                       + WhatAnEditChanges(regions, edit) + ", which only the IDE changes. Nothing was changed.";
            }
        }

        // An edit putting a line break at the end of a described line would leave the member's run hanging from
        // the edit's last line, which mostly declares nothing (#273 task 4.5). The window moves such a line break
        // past the run; an add-in's range is the add-in's own choice of place, so it is refused instead.
        for (var i = 0; i < edits.Count; i++)
        {
            var edit = edits[i];
            if (edit.Text.AsSpan().IndexOfAny('\r', '\n') >= 0
                && ReadOnlySections.RunHangingFrom(edit.Offset + edit.Length) is { } run)
            {
                var at = Document.GetLocation(edit.Offset);
                return $"{describe?.Invoke(i) ?? $"The edit at line {at.Line}, column {at.Column}"} "
                       + $"would put a line break in the line above {DescribeRegions([run.Region])} or in that line's trailing comment, "
                       + "parting the line from the read-only text below it. Insert new lines after that read-only text instead. Nothing was changed.";
            }
        }

        var lastFirst = new List<TextChange>();
        foreach (var edit in edits)
        {
            var span = edit.Text.Length == 0 ? WidenDeletion(edit.Offset, edit.Length) : (edit.Offset, edit.Length);
            lastFirst.Add(new TextChange(span.Item1, span.Item2, edit.Text));
        }
        lastFirst.Sort((a, b) => b.Offset.CompareTo(a.Offset));
        for (var i = 1; i < lastFirst.Count; i++)
        {
            var edit = lastFirst[i];
            if (edit.Offset + edit.Length > lastFirst[i - 1].Offset
                && ReadOnlyRegions.Changes(regions, edit.Offset, edit.Length))
            {
                var at = Document.GetLocation(edit.Offset);
                return $"The edit at line {at.Line}, column {at.Column} would change "
                       + WhatAnEditChanges(regions, edit) + ", which only the IDE changes. Nothing was changed.";
            }
        }
        var after = Document.Text;
        foreach (var edit in lastFirst)
            after = after.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Text);
        if (RegionRules?.RangeEditRefusal(Document.Text, after, bufferPrefix.Length) is { } refusal)
            return $"Edits refused: {refusal}. Nothing was changed.";

        ApplyAsOneStep(lastFirst);
        return null;
    }

    private string WhatAnEditChanges(IReadOnlyList<TextRegion> regions, TextChange edit) =>
        DescribeRegions(regions.Where(r => r.Changes(edit.Offset, edit.Length)).ToList());

    /// <summary>The format's phrase for the regions reached by an edit or caret.</summary>
    internal string DescribeRegions(IReadOnlyList<TextRegion> regions, string? text = null) =>
        (regions.Count == 0 ? null : RegionRules?.DescribeRegions(text ?? Document.Text, bufferPrefix.Length, regions))
        ?? "read-only text";

    /// <summary>The English refusal returned to programs for a file the IDE cannot save faithfully.</summary>
    internal static string ReadOnlyWriteRefusal =>
        $"This file will not be saved: {Distribution.DisplayName} cannot yet reproduce it faithfully, so saving it would change it. "
        + "Its code is part of the file, so no change to it is accepted. Nothing was changed.";

    /// <summary>Refuses a programmatic write before it can change text or consume undo history.</summary>
    internal bool RefuseWholeFileWrite()
    {
        if (!IsReadOnly) return false;
        ShowRefusalAsync(localization.GetString("Str.CodeEditor.FileNotSaved.Banner")).ListenErrors();
        return true;
    }

    /// <summary>Shows a refusal from one of the guarded writers to the developer.</summary>
    internal Task ShowRefusalAsync(string message) =>
        windowManager.MessageBox(message, icon: MessageBoxIcon.Information);

    public Task<HoverResult?> RequestHoverAsync(Position position, CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestHoverAsync(uri, position, ct) : Task.FromResult<HoverResult?>(null);

    public async Task<InlayHint[]> RequestInlayHintsAsync(CancellationToken ct = default)
    {
        if (!Settings.ShowInlayHints || LiveDocumentUri is not { } uri) return [];
        await FlushDocumentAsync(ct);
        var last = Document.GetLineByNumber(Document.LineCount);
        return await lspClient.RequestInlayHintsAsync(uri,
            new(new Position(0, 0), new Position(last.LineNumber - 1, last.Length)), ct);
    }
    public Task<SemanticTokenResult?> RequestSemanticTokensAsync(CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestSemanticTokensAsync(uri, ct) : Task.FromResult<SemanticTokenResult?>(null);

    internal async Task<DocumentLink[]> RequestDocumentLinksAsync(CancellationToken ct = default)
    {
        if (LiveDocumentUri is not { } uri) return [];
        await FlushDocumentAsync(ct);
        return await lspClient.RequestDocumentLinksAsync(uri, ct) ?? [];
    }

    internal Task FollowDocumentLinkAsync(string target) => editorService.FollowDocumentLinkAsync(target);

    public Task<FoldingRange[]> RequestFoldingRangesAsync(CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestFoldingRangesAsync(uri, ct) : Task.FromResult<FoldingRange[]>([]);

    Task HexIDE.Forms.Views.IEditorDocumentQueries.FlushDocumentAsync(CancellationToken ct) => FlushDocumentAsync(ct);
    string? HexIDE.Forms.Views.IEditorDocumentQueries.DocumentUri => LiveDocumentUri;
    string? HexIDE.Forms.Views.IEditorNavigationQueries.NavigationDocumentUri => GetDocumentUriPublic();
    public IReadOnlyList<string> SignatureHelpTriggerCharacters => LiveDocumentUri is { } uri
        ? lspClient.SignatureHelpTriggerCharacters(uri) : [];

    public IReadOnlyList<string> CompletionTriggerCharacters => LiveDocumentUri is { } uri
        ? lspClient.CompletionTriggerCharacters(uri) : [];

    public Task<CompletionItem[]> RequestCompletionForTriggerAsync(
        Position position, string triggerCharacter, CancellationToken ct = default) =>
        LiveDocumentUri is { } uri
            ? lspClient.RequestCompletionForTriggerAsync(uri, position, triggerCharacter, ct)
            : Task.FromResult<CompletionItem[]>([]);

    public Task<CompletionItem[]> RequestCompletionAsync(Position position, CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestCompletionAsync(uri, position, ct) : Task.FromResult<CompletionItem[]>([]);

    Task<CompletionItem?> HexIDE.Forms.Views.IEditorDocumentQueries.ResolveCompletionItemAsync(
        CompletionItem item, CancellationToken ct) => lspClient.ResolveCompletionItemAsync(item, ct);

    public Task<SignatureHelp?> RequestSignatureHelpAsync(Position position, CancellationToken ct = default, string? triggerCharacter = null)
        => LiveDocumentUri is { } uri ? lspClient.RequestSignatureHelpAsync(uri, position, ct, triggerCharacter) : Task.FromResult<SignatureHelp?>(null);

    private CodeEditorAnalysis? analysis;
    internal CodeEditorAnalysis Analysis
    {
        get
        {
            if (analysis is null)
            {
                analysis = new CodeEditorAnalysis(this, lspClient);
                AutoDispose(analysis);
            }
            return analysis;
        }
    }

    internal CodeLensSession CreateCodeLensSession() => Analysis.Lenses;

    internal async Task RunCodeLensAsync(Command command)
    {
        try
        {
            if (!await TryRunClientCommandAsync(command))
                await lspClient.ExecuteCodeLensCommandAsync(command);
        }
        catch (HexIDE.Addins.AddinCommandException ex)
        {
            statusBarService.SetTemporaryMessage(ex.Message, TimeSpan.FromSeconds(10));
        }
    }

    private async Task<bool> TryRunClientCommandAsync(Command command)
    {
        if (command.CommandName is "editor.action.rename")
        {
            try
            {
                if (command.Arguments is not { Length: >= 2 } args) return false;
                var uri = args[0].GetString();
                if (uri is null) return false;
                var position = new Position(args[1].GetProperty("line").GetInt32(), args[1].GetProperty("character").GetInt32());
                return await CodeEditorClientActions.StartRenameAsync(editorService, this, uri, position);
            }
            catch (Exception error) when (error is System.Text.Json.JsonException or InvalidOperationException
                or KeyNotFoundException or FormatException)
            {
                Log.Warning(error, "Invalid rename client command arguments");
                return false;
            }
        }
        if (command.CommandName is "editor.action.showReferences")
        {
            if (command.Arguments is not { Length: >= 3 } arguments
                || arguments[2].ValueKind != System.Text.Json.JsonValueKind.Array) return true;
            try
            {
                var locations = arguments[2].EnumerateArray().Select(item =>
                {
                    var range = item.GetProperty("range");
                    Position ReadPosition(string name)
                    {
                        var p = range.GetProperty(name);
                        return new Position(p.GetProperty("line").GetInt32(), p.GetProperty("character").GetInt32());
                    }
                    return new Location(item.GetProperty("uri").GetString()!,
                        new HexIDE.Lsp.Messages.Range(ReadPosition("start"), ReadPosition("end")));
                }).ToArray();
                CodeEditorClientActions.ShowReferences(eventBus, locations);
            }
            catch (Exception error) when (error is System.Text.Json.JsonException or InvalidOperationException
                or KeyNotFoundException or FormatException)
            {
                Log.Warning(error, "Invalid show-references code lens arguments");
            }
            return true;
        }
        return false;
    }

    internal async Task<bool> StartRenameAtAsync(Position position)
    {
        if (position.Line < 0 || position.Line >= Document.LineCount
            || position.Character < 0 || position.Character > Document.GetLineByNumber(position.Line + 1).Length) return false;
        var offset = Document.GetOffset(position.Line + 1, position.Character + 1);
        this.NavigateToOffset(offset);
        if (WordAt(Document, offset) is not { } name) return true;
        if (RenameRefusalAt(offset, name) is { } refusal) await ShowRefusalAsync(refusal);
        else await RenameSymbolAsync(position, name);
        return true;
    }

    public bool CanShowCallHierarchy => LiveDocumentUri is { } uri && lspClient.SupportsCallHierarchy(uri);

    public async Task ShowCallHierarchyAsync(Position position)
    {
        if (!CanShowCallHierarchy) return;
        await FlushDocumentAsync();
        if (LiveDocumentUri is { } uri) eventBus.Publish(new CallHierarchyEvent(uri, position));
    }

    public bool CanShowTypeHierarchy => LiveDocumentUri is { } uri && lspClient.SupportsTypeHierarchy(uri);

    public async Task ShowTypeHierarchyAsync(Position position)
    {
        if (!CanShowTypeHierarchy) return;
        await FlushDocumentAsync();
        if (LiveDocumentUri is { } uri) eventBus.Publish(new TypeHierarchyEvent(uri, position));
    }

    public async Task FindReferencesAsync(Position position)
    {
        await FlushDocumentAsync();
        if (LiveDocumentUri is { } uri)
            eventBus.Publish(new FindReferencesEvent(uri, position));
    }

    public Task<Location[]?> RequestDefinitionAsync(Position position, CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestDefinitionAsync(uri, position, ct) : Task.FromResult<Location[]?>(null);

    public bool CanGoToImplementation() => LiveDocumentUri is { } uri && lspClient.SupportsCapability(uri, "implementationProvider");
    public bool CanGoToTypeDefinition() => LiveDocumentUri is { } uri && lspClient.SupportsCapability(uri, "typeDefinitionProvider");

    public Task<Location[]?> RequestImplementationAsync(Position position, CancellationToken ct = default) =>
        LiveDocumentUri is { } uri ? lspClient.RequestImplementationAsync(uri, position, ct) : Task.FromResult<Location[]?>(null);

    public Task<Location[]?> RequestTypeDefinitionAsync(Position position, CancellationToken ct = default) =>
        LiveDocumentUri is { } uri ? lspClient.RequestTypeDefinitionAsync(uri, position, ct) : Task.FromResult<Location[]?>(null);

    public void ShowNavigationLocations(Location[] locations) => eventBus.Publish(new NavigationLocationsEvent(locations));

    public Task<Location[]?> RequestDeclarationAsync(Position position, CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestDeclarationAsync(uri, position, ct) : Task.FromResult<Location[]?>(null);

    internal bool CanLinkedEdit => LiveDocumentUri is { } uri && lspClient.SupportsCapability(uri, "linkedEditingRangeProvider");

    internal async Task<LinkedEditingRanges?> RequestLinkedEditingRangesAsync(Position position, CancellationToken ct)
    {
        await FlushDocumentAsync(ct);
        ct.ThrowIfCancellationRequested();
        return LiveDocumentUri is { } uri ? await lspClient.RequestLinkedEditingRangesAsync(uri, position, ct) : null;
    }

    public Task<DocumentHighlight[]?> RequestDocumentHighlightAsync(Position position, CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestDocumentHighlightAsync(uri, position, ct) : Task.FromResult<DocumentHighlight[]?>(null);

    public Task<PrepareRenameResult?> RequestPrepareRenameAsync(Position position, CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestPrepareRenameAsync(uri, position, ct) : Task.FromResult<PrepareRenameResult?>(null);

    public Task<RenameResult?> RequestRenameAsync(Position position, string newName, CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestRenameAsync(uri, position, newName, ct) : Task.FromResult<RenameResult?>(null);

    internal static string? WordAt(TextDocument doc, int offset)
    {
        if (offset < 0 || offset > doc.TextLength) return null;

        int start = offset;
        while (start > 0 && IsVbIdentifierChar(doc.GetCharAt(start - 1)))
            start--;

        int end = offset;
        while (end < doc.TextLength && IsVbIdentifierChar(doc.GetCharAt(end)))
            end++;

        return start < end ? doc.GetText(start, end - start) : null;

        static bool IsVbIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_';
    }

    internal async Task RenameSymbolAsync(Position position, string oldName)
    {
        try
        {
            await FlushDocumentAsync();
            var preparation = await RequestPrepareRenameAsync(position);
            if (preparation is { Allowed: false })
            {
                if (preparation.Refusal is { } reason) await ShowRefusalAsync(reason);
                return;
            }
            var promptText = oldName;
            if (preparation?.Placeholder is { } placeholder) promptText = placeholder;
            else if (preparation?.Range is { } range)
            {
                var start = Document.GetOffset(range.Start.Line + 1, range.Start.Character + 1);
                var end = Document.GetOffset(range.End.Line + 1, range.End.Character + 1);
                promptText = Document.GetText(start, end - start);
            }
            var newName = await ShowRenameInputBoxAsync(promptText);
            if (newName is null || newName == oldName) return;
            // Before the request, so no server is asked to write a name VB6 would refuse (#273 task 4.4). An empty
            // answer is refused with the rest rather than taken for Cancel, which answers null.
            if (NewNameRefusal(newName) is { } notAName)
            {
                await ShowRefusalAsync(notAName);
                return;
            }

            await FlushDocumentAsync();
            var result = await RequestRenameAsync(position, newName);
            if (result?.Refusal is { } serverRefusal)
            {
                await ShowRefusalAsync(serverRefusal);
                return;
            }
            var edit = result?.Edit;

            if (edit is null) return;

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (ApplyRename(edit, oldName, result?.DocumentFor) is { } refusal)
                    _ = ShowRefusalAsync(refusal);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Debug("[rename] {ErrorMessage}", ex.Message);
        }
    }

    public Task<string?> ShowRenameInputBoxAsync(string defaultText)
        => windowManager.InputBox(localization.GetString("Str.CodeEditor.Dialog.RenamePrompt"),
            localization.GetString("Str.CodeEditor.Dialog.RenameTitle"), defaultText);

    public bool SupportsSelectionRanges => LiveDocumentUri is { } uri && lspClient.SupportsSelectionRanges(uri);

    public Task<SelectionRange[]> RequestSelectionRangesAsync(Position[] positions) =>
        LiveDocumentUri is { } uri ? lspClient.RequestSelectionRangesAsync(uri, positions) : Task.FromResult<SelectionRange[]>([]);

    internal bool SupportsOnTypeFormatting(string trigger) => !IsReadOnly && LiveDocumentUri is { } uri
        && lspClient.SupportsOnTypeFormatting(uri, trigger);

    internal async Task<TextEdit[]?> RequestOnTypeFormattingAsync(Position position, string trigger)
    {
        var version = Document.Version;
        var originalUri = LiveDocumentUri;
        await FlushDocumentAsync();
        return ReferenceEquals(version, Document.Version) && LiveDocumentUri == originalUri && LiveDocumentUri is { } uri
            ? await lspClient.RequestOnTypeFormattingAsync(uri, position, trigger, new FormattingOptions(Settings.TabWidth, true))
            : [];
    }

    internal int ApplyOnTypeFormatting(IReadOnlyList<TextEdit> edits, int caret)
    {
        if (IsReadOnly) return caret;
        var before = Document.Text;
        var normalized = edits.Select(edit => new TextEdit(edit.Range,
            DocumentNewLines.Normalize(edit.NewText, before))).ToArray();
        var changes = Resolve(normalized);
        var proposed = Rewrite(before, normalized);
        var reduction = ApplyFormatting(normalized);
        if (Document.Text != proposed)
        {
            // Protected lines or declaration runs changed the answer. Map only through what was actually kept,
            // trimming unchanged line text so an indentation edit does not move the caret past the whole line.
            changes = [];
            foreach (var change in reduction.Changes)
            {
                var old = before.AsSpan(change.Offset, change.Length);
                var replacement = change.Text.AsSpan();
                var prefix = 0;
                while (prefix < old.Length && prefix < replacement.Length && old[prefix] == replacement[prefix])
                    prefix++;
                var suffix = 0;
                while (suffix < old.Length - prefix && suffix < replacement.Length - prefix
                    && old[old.Length - suffix - 1] == replacement[replacement.Length - suffix - 1])
                    suffix++;
                changes.Add(new TextChange(change.Offset + prefix, change.Length - prefix - suffix,
                    change.Text.Substring(prefix, change.Text.Length - prefix - suffix)));
            }
        }
        var mapped = caret;
        var stoppedAtLineBreak = false;
        // Walk in server order at each offset, so a closer inserted after indentation cannot carry the caret.
        foreach (var change in changes.AsEnumerable().Reverse().OrderBy(change => change.Offset))
        {
            if (change.Offset > caret || (stoppedAtLineBreak && change.Offset == caret))
                continue;
            if (change.Offset + change.Length < caret)
            {
                mapped += change.Text.Length - change.Length;
                continue;
            }

            var lineBreaks = 0;
            for (var i = change.Offset; i < caret; i++)
            {
                if (before[i] == '\r')
                {
                    lineBreaks++;
                    if (i + 1 < caret && before[i + 1] == '\n') i++;
                }
                else if (before[i] == '\n') lineBreaks++;
            }
            var target = change.Text.Length;
            for (var i = 0; i < change.Text.Length; i++)
            {
                if (change.Text[i] != '\r' && change.Text[i] != '\n') continue;
                if (lineBreaks-- == 0)
                {
                    target = i;
                    stoppedAtLineBreak = true;
                    break;
                }
                if (change.Text[i] == '\r' && i + 1 < change.Text.Length && change.Text[i + 1] == '\n') i++;
            }
            mapped += target - (caret - change.Offset);
        }
        return Math.Clamp(mapped, 0, Document.TextLength);
    }

    public bool CanFormatSelection => !IsReadOnly && SelectionLength > 0 && LiveDocumentUri is { } uri
        && lspClient.SupportsRangeFormatting(uri);

    public Task<TextEdit[]> RequestRangeFormattingAsync(HexIDE.Lsp.Messages.Range range, CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestRangeFormattingAsync(uri, range,
            new FormattingOptions(Settings.TabWidth, true), ct) : Task.FromResult<TextEdit[]>([]);

    public Task<TextEdit[]> RequestFormattingAsync(CancellationToken ct = default)
        => LiveDocumentUri is { } uri ? lspClient.RequestFormattingAsync(uri, new FormattingOptions(Settings.TabWidth, true), ct) : Task.FromResult<TextEdit[]>([]);

    /// <summary>
    /// Exposes the document URI for cross-file definition navigation and for the rename edit lookup.
    /// </summary>
    /// <remarks>
    /// Falls back to what a session WOULD be opened under when none is open, because both callers are
    /// comparing a server's answer against "this document" and a null would read as "not this one" —
    /// which, for a reply that can only have been about this document, is the wrong answer rather than a
    /// cautious one. The requests themselves are gated; a comparison is not a request.
    /// </remarks>
    public string GetDocumentUriPublic() => LiveDocumentUri ?? DocumentWireName.For(Identity);

    /// <summary>
    /// Opens the document a server's <c>Location</c> names and puts the caret on it.
    /// </summary>
    /// <remarks>
    /// <b>This used to be a no-op, justified by a comment about the BUNDLED server.</b> It said the server
    /// "currently only returns symbols from the same file" — true of ours, and a statement about one
    /// backend rather than about the protocol. A foreign server that answers properly stops it being true
    /// without anything here changing, and the failure is silent: the definition is found, returned, and
    /// dropped.
    /// </remarks>
    public void NavigateToUri(string uri, int line, int col)
    {
        // Line and column arrive one-based from the caller, which has already converted from the
        // protocol's zero-based Position.
        if (!editorService.NavigateTo(uri, line, col))
            Log.Debug("[definition] Nothing loaded answers to {Uri}", uri);
    }

    internal void NavigateToDefinitionUri(string uri, int line, int column)
    {
        var origin = Document.GetLineByOffset(Math.Clamp(CaretOffset, 0, Document.TextLength)).LineNumber;
        if (editorService.NavigateTo(uri, line, column) && identity is { } document && !unloading)
            eventBus.Publish(new LastPositionRecordedEvent(document, origin));
    }

    // A hover's file link opens a document the project already holds, and nothing else: a server's link is not the
    // user choosing a file, the same rule #2908 applies to showDocument. Anything else is logged and left alone.
    internal Avalonia.Controls.Control DiagnosticContent(LspMarker marker) => DiagnosticContentView.Render(marker, editorService);

    internal void OpenHoverFile(Uri uri)
    {
        if (!uri.IsFile) return;
        if (!editorService.NavigateTo(uri.AbsoluteUri, 1, 1))
            Log.Debug("[hover] A file link names nothing the project holds, so it was not opened: {Uri}", uri);
    }

    private void OnSelectedProcedureChanged(string? oldValue, string? newValue)
    {
        // Clear and reselection update the bound ComboBox synchronously; restoring its item is not a choice (#4480).
        if (refreshingProcedureNames || syncingFromCaret || newValue is null) return;
        if (newValue == DeclarationsProc)
        {
            NavigateToDeclarations();
            return;
        }

        if (SelectedObject == GeneralObject || SelectedObject is null)
        {
            if (!procedureSymbols.TryGetValue(newValue, out var sym)) return;
            var line = sym.SelectionRange.Start.Line + 1;
            if (line >= 1 && line <= Document.LineCount)
                this.NavigateToOffset(Document.GetLineByNumber(line).Offset);
        }
        else
        {
            // Event handler: find or generate Sub ObjectName_EventName(...)
            var handlerName = $"{SelectedObject}_{newValue}";
            var idx = FindEventHandler(handlerName);
            if (idx >= 0)
            {
                var line = Document.GetLineByOffset(idx);
                this.NavigateToOffset(line.EndOffset);
            }
            else
            {
                InsertEventHandlerStub(SelectedObject, newValue);
            }
        }

        FocusWindowRequest?.Invoke();
    }

    private void NavigateToDeclarations()
    {
        this.NavigateToOffset(PastReadOnlyRegion(0));
        FocusWindowRequest?.Invoke();
    }

    /// <summary>Whether VB6 was seen to open this object's first event procedure when it's chosen (#6261).</summary>
    private bool OpensItsFirstHandler(ComponentInstance component) =>
        formDefinition?.Components.FirstOrDefault() is { } root
        // VB6's ListView Object box choice was measured for a single control (#6261).
        && (component.VBTypeName.StartsWith("VB.", StringComparison.OrdinalIgnoreCase)
            || component.VBTypeName == "MSComctlLib.ListView" && !component.IsControlArrayElement)
        && (root.VBTypeName is "VB.Form" or "VB.UserControl" or "VB.PropertyPage"
            || root.VBTypeName == "VB.MDIForm" && ReferenceEquals(component, root));

    /// <summary>The first of an object's event procedures by event name, or a null name and -1 when it has none.</summary>
    private (string? EventName, int Offset) FirstEventHandler(string objectName, ComponentInstance component)
    {
        foreach (var ev in component.BaseClass.Events.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            var handler = FindEventHandler($"{objectName}_{ev.Name}");
            if (handler >= 0) return (ev.Name, handler);
        }
        return (null, -1);
    }

    private int FindEventHandler(string handlerName)
    {
        var searchText = $"Sub {handlerName}";
        var start = CodeWindowText.LeadingRegion?.End ?? 0;
        while (start < Document.TextLength)
        {
            var match = Document.IndexOf(searchText, start, Document.TextLength - start, StringComparison.OrdinalIgnoreCase);
            if (match < 0) break;
            var end = match + searchText.Length;
            if (!IsReadOnlyRegion(match, searchText.Length) && IsEventHandlerDeclaration(match, end))
                return match;
            start = end;
        }
        return -1;
    }

    private bool IsEventHandlerDeclaration(int subOffset, int nameEnd)
    {
        var line = Document.GetLineByOffset(subOffset);
        return (nameEnd == line.EndOffset ||
                (nameEnd < line.EndOffset && Document.GetCharAt(nameEnd) is '(' or ' ' or '\t')) &&
            EventHandlerDeclarationPrefix().IsMatch(Document.GetText(line.Offset, subOffset - line.Offset));
    }

    [GeneratedRegex(@"^\s*(?:(?:Private|Public|Friend)\s+)?(?:Static\s+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EventHandlerDeclarationPrefix();

    private void InsertEventHandlerStub(string objectName, string eventName)
    {
        if (RefuseWholeFileWrite()) return;
        var component = FindComponent(objectName);
        EventClass? ev = null;
        if (component is not null)
            foreach (var e in component.BaseClass.Events)
                if (e.Name == eventName) { ev = e; break; }

        var handlerName = $"{objectName}_{eventName}";
        var sb = new StringBuilder();
        sb.Append($"Private Sub {handlerName}(");
        var element = component?.IsControlArrayElement == true;
        if (element) sb.Append("Index As Integer");
        if (ev is not null)
        {
            for (int i = 0; i < ev.Arguments.Length; i++)
            {
                if (i > 0 || element) sb.Append(", ");
                if (ev.Arguments[i].PassedByValue) sb.Append("ByVal ");
                sb.Append($"{ev.Arguments[i].DefaultName} As {ev.Arguments[i].Type}");
            }
        }
        sb.Append(")\n");

        // The shape a double-click gives, with the caret on the blank line inside (#1532).
        var text = Document.Text;
        var lineBreak = DocumentNewLines.Of(text);
        var beginCode = TextUtilities.NormalizeNewLines(sb.ToString(), lineBreak);
        var endCode = TextUtilities.NormalizeNewLines("\nEnd Sub\n", lineBreak);
        var offset = FindEventStubInsertionOffset(handlerName);
        if (offset < text.Length)
        {
            endCode += lineBreak;
        }
        else
        {
            var separator = text.Length == 0 || text.EndsWith('\n') || text.EndsWith('\r') ? "" : lineBreak;
            var lastLine = Document.GetLineByNumber(Document.LineCount);
            if (lastLine.Length == 0 && lastLine.PreviousLine is { } previous)
                lastLine = previous;
            if (PastReadOnlyRegion(0) < text.Length &&
                !(text + separator).EndsWith(lineBreak + lineBreak, StringComparison.Ordinal) &&
                !IsEventStubComment(lastLine))
                separator += lineBreak;
            beginCode = separator + beginCode;
        }

        // The server's symbols predate the stub, so the boxes can't follow the caret through them: a stub written
        // above a handler lands on lines they still give that handler, and the boxes showed it, or (General) (#6468).
        // They show the stub's own object and event instead, and follow the caret again once the server has the stub.
        var wasSyncing = syncingFromCaret;
        syncingFromCaret = true;
        Document.UndoStack.StartUndoGroup();
        try
        {
            Document.Insert(offset, beginCode + endCode);
            CaretOffset = offset + beginCode.Length;
            if (ObjectNames.FirstOrDefault(n => string.Equals(n, objectName, StringComparison.OrdinalIgnoreCase)) is { } shown)
            {
                if (SelectedObject != shown) SelectedObject = shown;
                if (ProcedureNames.Contains(eventName) && SelectedProcedure != eventName) SelectedProcedure = eventName;
            }
        }
        finally
        {
            Document.UndoStack.EndUndoGroup();
            syncingFromCaret = wasSyncing;
        }
        FocusWindowRequest?.Invoke();
    }

    private int FindEventStubInsertionOffset(string handlerName)
    {
        var eventNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in ObjectNames)
        {
            if (entry == GeneralObject || FindComponent(entry) is not { } component) continue;
            foreach (var ev in component.BaseClass.Events)
                eventNames.Add($"{entry}_{ev.Name}");
        }

        var start = CodeWindowText.LeadingRegion?.End ?? 0;
        foreach (var line in Document.Lines)
        {
            if (line.Offset < start) continue;
            const string sub = "Sub ";
            var subOffset = Document.IndexOf(sub, line.Offset, line.Length, StringComparison.OrdinalIgnoreCase);
            if (subOffset < 0) continue;
            var nameStart = subOffset + sub.Length;
            var name = Document.GetText(nameStart, line.EndOffset - nameStart);
            var nameLength = name.AsSpan().IndexOfAny('(', ' ', '\t');
            if (nameLength >= 0) name = name[..nameLength];
            var nameEnd = nameStart + name.Length;
            // #6320 measured placement with ordinary names. The Object box's comparer (#6332)
            // also orders whole handler names here; case and other punctuation went unmeasured.
            if (!eventNames.Contains(name) || StringComparer.InvariantCultureIgnoreCase.Compare(name, handlerName) <= 0 ||
                IsReadOnlyRegion(subOffset, nameEnd - subOffset) || !IsEventHandlerDeclaration(subOffset, nameEnd))
                continue;

            var insertionLine = line;
            while (insertionLine.PreviousLine is { } previous && previous.Offset >= start &&
                !IsReadOnlyRegion(previous.Offset, previous.Length) && IsEventStubComment(previous))
                insertionLine = previous;
            return insertionLine.Offset;
        }
        return Document.TextLength;
    }

    // #6320 measured apostrophe comments. Keep the existing placement after Rem.
    private bool IsEventStubComment(DocumentLine line) => Document.GetText(line).TrimStart().StartsWith('\'');

    public void SaveFormAs() => StartSave(() => SaveDocumentAsync(true));

    public void ViewCode() => editorService.EditCode(formDefinition);

    public DelegateCommand ViewObjectCommand { get; }

    public void ViewObject() => editorService.EditForm(formDefinition);

    public async Task AddProcedure()
    {
        if (RefuseWholeFileWrite()) return;
        var vm = new AddProcedureViewModel(localization);
        if (!await windowManager.ShowDialog(vm))
            return;

        var code = vm.GenerateCode();
        InsertAtEnd(code.beginCode, code.endCode);
    }

    /// <summary>
    /// Adds a procedure at the end of the code, as VB6 adds one, and puts the caret between <paramref name="beginCode"/>
    /// and <paramref name="endCode"/>.
    /// </summary>
    /// <remarks>
    /// Measured in VB6's IDE (#1532): a procedure goes straight after the header when there is no code below it, and
    /// otherwise one blank line below the code. Its line breaks are the file's, as a paste's are: the generators write
    /// <c>\n</c>. This used to put <c>\n\n</c> in front of whatever the file ended with, so a form's CRLF file took two
    /// bare line feeds and a procedure in LF.
    /// </remarks>
    private void InsertAtEnd(string beginCode, string endCode)
    {
        if (RefuseWholeFileWrite()) return;
        var lineBreak = DocumentNewLines.Of(Document.Text);
        beginCode = TextUtilities.NormalizeNewLines(beginCode, lineBreak);
        endCode = TextUtilities.NormalizeNewLines(endCode, lineBreak);

        var text = Document.Text;
        var separator = text.Length == 0 || text.EndsWith('\n') || text.EndsWith('\r') ? "" : lineBreak;
        var hasCode = PastReadOnlyRegion(0) < text.Length;
        if (hasCode && !(text + separator).EndsWith(lineBreak + lineBreak, StringComparison.Ordinal))
            separator += lineBreak;
        Document.UndoStack.StartUndoGroup();
        try
        {
            Document.Insert(Document.TextLength, separator);
            Document.Insert(Document.TextLength, beginCode);
            var offset = Document.TextLength;
            Document.Insert(Document.TextLength, endCode);
            CaretOffset = offset;
        }
        finally
        {
            Document.UndoStack.EndUndoGroup();
        }
        FocusWindowRequest?.Invoke();
    }
}
