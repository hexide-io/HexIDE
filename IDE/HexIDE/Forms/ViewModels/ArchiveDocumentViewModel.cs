using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AvaloniaEdit.Document;
using HexIDE.Language;
using HexIDE.Lsp;
using HexIDE.Controls;
using HexIDE.Localization;
using HexIDE.TwinBasic;
using HexIDE.Projects;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Forms.ViewModels;

public partial class ArchiveDocumentViewModel : BaseEditorWindowViewModel, ISearchableDocument
{
    private readonly ILocalizationService localization;
    // Its #If reader is the one registered for the entry's language (#5403): a twinBASIC container's sources are twinbasic.
    private readonly ILanguageEditing languageEditing;
    private readonly Action onEditingChanged;
    private string? buildType;
    private string? languageId;
    // Whether its #If branches are greyed: a .twin entry whose text could be read.
    private bool greysIfs;
    private readonly ILspClient? lspClient;
    private LspDocumentSession? session;
    public IReadOnlyList<LspMarker> Markers { get; private set; } = [];
    public event Action<IReadOnlyList<LspMarker>>? MarkersChanged;
    public string DocumentUri => Entry.DocumentUri;
    public ContainerEntry Entry { get; private set; }
    [Notify] private TextDocument document = new();
    [Notify] private string notice = "";
    [Notify] private string metadata = "";
    [Notify] private int caretOffset;
    [Notify] private int selectionStart;
    [Notify] private int selectionLength;
    // The lines a .twin entry's #If leaves out as twinBASIC compiles it at 32-bit (#1691), less any it can't decide.
    [Notify] private IReadOnlyList<LineRange> inactiveLines = [];
    public override object? Icon => null;
    protected override string ComputeTitle() => Entry.Name;
    private ArchiveProjectService? projects;
    private string savedText = "";
    internal bool Saving { get; private set; }
    private bool editableSource;
    public bool IsReadOnlyDocument => Saving || !CanHoldUnsavedChanges;
    public override bool CanHoldUnsavedChanges => projects != null && editableSource;
    internal void EnableSaving(ArchiveProjectService service)
    {
        projects = service;
        Notice = IsReadOnlyDocument ? Notice : "";
        OnPropertyChanged(nameof(IsReadOnlyDocument));
    }
    internal void SetSaving(bool value)
    {
        Saving = value;
        if (CanHoldUnsavedChanges) Notice = "";
        OnPropertyChanged(nameof(IsReadOnlyDocument));
    }
    internal Task<bool> SaveAsync() => projects?.Save(this) ?? Task.FromResult(false);
    internal Task<bool> ConfirmCloseAsync() => projects?.ConfirmClose(this) ?? Task.FromResult(!IsModified);
    public bool IsReadOnlyRegion(int offset, int length) => false;
    public Func<int, int, bool> SnapshotReadOnlyRegions() => (_, _) => IsReadOnlyDocument;

    public ArchiveDocumentViewModel(ContainerEntry entry, ILocalizationService localization,
        ILanguageEditing languageEditing, string? buildType = null, ILspClient? lspClient = null, string? languageId = null)
    {
        this.lspClient = lspClient;
        this.localization = localization;
        this.languageEditing = languageEditing;
        Entry = entry;
        Update(entry, buildType, languageId);
        // Raised where a registration arrives or goes, on any thread, which the UI thread may be waiting on: so this
        // only posts, and the lines are read again inside the posted job.
        var uiThread = Avalonia.Threading.Dispatcher.UIThread;
        onEditingChanged = () => uiThread.Post(RefreshInactiveLines);
        languageEditing.Changed += onEditingChanged;
    }

    public ArchiveDocumentViewModel(ArchiveProjectEntry entry, ILocalizationService localization,
        ILanguageEditing languageEditing, string? buildType = null, ILspClient? lspClient = null, string? languageId = null)
        : this(ContainerEntry.FromArchive(entry), localization, languageEditing, buildType, lspClient, languageId) { }

    /// <param name="entry">The entry, from the project's latest snapshot.</param>
    /// <param name="buildType">The project's build type from its Settings, which <c>TWINBASIC_BUILD_TYPE</c> holds; null when
    /// the project names none, and conditions on it are then left ungreyed.</param>
    public void Update(ContainerEntry entry, string? buildType = null, string? languageId = null)
    {
        session?.Dispose();
        session = null;
        Markers = [];
        MarkersChanged?.Invoke(Markers);
        this.buildType = buildType;
        this.languageId = languageId;
        Entry = entry;
        var preview = entry.ReadText();
        editableSource = entry.Identity.ContainerPath.EndsWith(".twinproj", StringComparison.OrdinalIgnoreCase)
            && entry.Archive is ArchiveProjectDocument && entry.Name.EndsWith(".twin", StringComparison.OrdinalIgnoreCase)
            && preview?.Status == ArchiveTextStatus.Available;
        OnPropertyChanged(nameof(IsReadOnlyDocument));
        OnPropertyChanged(nameof(CanHoldUnsavedChanges));
        var buffer = new TextDocument(preview?.Text ?? "");
        buffer.UndoStack.ClearAll();
        // Protect programmatic edits as well as keyboard, paste and Replace operations.
        buffer.Changing += (_, _) =>
        {
            if (IsReadOnlyDocument) throw new InvalidOperationException("Archive documents are read-only.");
        };
        savedText = buffer.Text;
        buffer.TextChanged += (_, _) =>
        {
            IsModified = buffer.Text != savedText;
            InactiveLines = InactiveLinesOf(buffer.Text, this.buildType);
        };
        IsModified = false;
        Document = buffer;
        CaretOffset = SelectionStart = SelectionLength = 0;
        Notice = localization.GetString("Str.Archive.ReadOnly") + " " +
            (preview is null || preview.Status == ArchiveTextStatus.Available ? "" :
                // The path is the project author's text, so a character that would hide or reorder it shows as its code.
                (entry.Archive as ArchiveProjectDocument)?.LinkedPath is { } path
                    ? string.Format(localization.GetString("Str.Archive.Linked"), CodeTrust.Whole(path))
                    : localization.GetString("Str.Archive." + preview.Status));
        if (!IsReadOnlyDocument) Notice = "";
        if (entry.NoticeKey is { } noticeKey) Notice = localization.GetString(noticeKey);
        Metadata = entry.Archive is { } archive ? string.Format(localization.GetString("Str.Archive.Metadata"),
            entry.Identity.ContainerPath, string.Join(" / ", entry.Identity.Segments),
            archive.Source.Category, archive.Source.Flags, archive.Source.Revision,
            (archive as ArchiveProjectDocument)?.File.Content.Length ?? 0) : "";
        greysIfs = entry.Archive != null && preview?.Status == ArchiveTextStatus.Available
            && entry.Name.EndsWith(".twin", StringComparison.OrdinalIgnoreCase);
        InactiveLines = greysIfs ? InactiveLinesOf(preview!.Text!, buildType) : [];
        Title = ComputeTitle();
        if (lspClient != null && preview?.Status == ArchiveTextStatus.Available)
        {
            session = new LspDocumentSession(lspClient, Document, DocumentUri, isProjectMember: entry.Source != null, languageId: languageId);
            session.MarkersChanged += markers =>
            {
                Markers = markers;
                MarkersChanged?.Invoke(markers);
            };
            session.Start();
        }
    }

    internal ArchiveDocumentViewModel Reopen()
    {
        var reopened = new ArchiveDocumentViewModel(Entry, localization, languageEditing, buildType, lspClient, languageId);
        if (projects != null) reopened.EnableSaving(projects);
        reopened.CaretOffset = Math.Clamp(CaretOffset, 0, reopened.Document.TextLength);
        return reopened;
    }

    public override void Dispose()
    {
        languageEditing.Changed -= onEditingChanged;
        session?.Dispose();
        session = null;
        base.Dispose();
    }

    // The entry's language gained or lost its registered #If reader (#5403): grey what the reader now says, as an edit would.
    private void RefreshInactiveLines()
    {
        if (greysIfs) InactiveLines = InactiveLinesOf(Document.Text, buildType);
    }

    private IReadOnlyList<LineRange> InactiveLinesOf(string text, string? buildType) =>
        languageEditing.ConditionalCodeFor(languageId).InactiveLines(text, new ConditionalConstants(ConditionalConstants.NoArguments)
        {
            BuiltIns = TwinBasicCompilationConstants.BuiltIns(win64: false, build: null, buildType),
            CallsReadZero = true,
            NullIsUndetermined = true,
        });

}
