using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

public interface IEditorService
{
    void SaveOpenDocuments(ProjectDefinition project);
    void RestoreOpenDocuments(ProjectDefinition project);

    /// <summary>Forgets where the carets stood in the projects closed last, which are kept to open one again (#8586).</summary>
    void ForgetPlaces();

    void EditForm(FormDefinition? form);
    void EditForm(FormDefinition? form, HexIDE.Runtime.Components.ComponentInstance component);
    void EditCode(FormDefinition? form);
    void EditCode(ModuleDefinition? module);

    /// <summary>Opens a file the project carries but does not compile, in the plain-text editor.</summary>
    void EditRelatedDocument(RelatedDocumentDefinition? relatedDocument);
    void EditProject(ProjectDefinition? project);
    void EditProjectFile(ProjectFileSource source);

    /// <summary>The loaded member name for a URI, or null when nothing loaded answers.</summary>
    string? DocumentNameForUri(string uri);

    /// <summary>Opens a loaded code member by URI, or returns null when none answers.</summary>
    Forms.ViewModels.CodeEditorViewModel? OpenCodeForUri(string uri);

    /// <summary>Opens a loaded code member, optionally preserving the active tab and focus.</summary>
    Forms.ViewModels.CodeEditorViewModel? OpenCodeForUri(string uri, bool takeFocus);

    /// <summary>Finds a loaded code member without opening or activating a window.</summary>
    DocumentIdentity? CodeDocumentForUri(string uri);

    /// <summary>Finds an existing code window without activating it.</summary>
    Forms.ViewModels.CodeEditorViewModel? FindOpenCode(DocumentIdentity document);

    void RestoreCaret(DocumentIdentity document, int offset);
    void RestoreCaret(RelatedDocumentDefinition document, int offset);

    /// <summary>
    /// Opens whatever document a URI names and puts the caret at a position in it. False when nothing
    /// loaded answers to that URI.
    /// </summary>
    /// <remarks>
    /// <b>This is the inbound half of go-to-definition, and it is a whole half.</b> A language server
    /// answers with a <c>Location</c> — a URI and a range — and that URI may name a document the editor
    /// never opened and the server was never told about. Without a way back from a URI to a document,
    /// every cross-file answer a server gives is unusable, however correct it is.
    ///
    /// <para>
    /// <paramref name="line"/> and <paramref name="column"/> are ONE-BASED, matching AvaloniaEdit, not
    /// the protocol's zero-based <c>Position</c>. Converting at the call site keeps this method usable by
    /// callers that have nothing to do with LSP.
    /// </para>
    /// </remarks>
    bool NavigateTo(string uri, int line, int column);

    /// <summary>Opens a loaded member with the server-requested range and focus; refuses external URIs.</summary>
    string? ApplyWorkspaceEdit(HexIDE.Lsp.Messages.WorkspaceEdit edit, System.Func<string, HexIDE.Lsp.RenameDocumentSnapshot?> documentFor);

    /// <summary>Follows a server link through loaded-document navigation or the external-document gate.</summary>
    System.Threading.Tasks.Task FollowDocumentLinkAsync(string target);

    bool ShowDocument(HexIDE.Lsp.Messages.ShowDocumentParams request);
}
