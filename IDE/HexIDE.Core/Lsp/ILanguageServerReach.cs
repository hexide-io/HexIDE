namespace HexIDE.Lsp;

/// <summary>
/// What a language server HexIDE didn't build may be told about: a project's folders and documents wait for the project's
/// code-trust answer when it holds files from outside this computer, or names a member its load refused for naming another
/// computer, a device or a file stream (#7484, #6907).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the rule is about telling, not only starting.</b> A server given a folder or a document can read the files there
/// itself, and follow the paths they name with the person's credentials. A start is one way a server is given them. A
/// running server is also told about a project that joins the workspace, about its documents as they open, and about the
/// files that change in its folders.
/// </para>
/// <para>
/// The language layer has no project model, so it asks by path. The IDE answers from its projects and the code-trust
/// answers given this session. HexIDE's own server, as its located binary, is not asked about: it reads a project file only
/// to find a document's conditional-compilation arguments, and never opens the members it names.
/// </para>
/// </remarks>
public interface ILanguageServerReach
{
    /// <summary>
    /// Whether such a server may be told about <paramref name="uriOrPath"/>, a document's URI or a folder's path: false while
    /// it is in, holds or is a member of a project still waiting for its answer, or one whose answer was No.
    /// </summary>
    bool MayTell(string uriOrPath);

    /// <summary>
    /// Asks the person, once for each project <paramref name="uriOrPath"/> belongs to that is still waiting, whether
    /// <paramref name="serverName"/> may start for it. True when every such project may now be told about. A project whose
    /// answer this session was No isn't asked again, and false is returned without asking while another trust question is up.
    /// </summary>
    Task<bool> AskAsync(string serverName, string uriOrPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Raised when an answer, or the projects loaded, may have changed what <see cref="MayTell"/> answers. It is the only way a
    /// Yes from <see cref="AskAsync"/> reaches the servers that waited on it, so an answer that clears anything raises it.
    /// </summary>
    event Action? Changed;

    /// <summary>Why a server is held back, as the Language Servers window shows it beside one that hasn't started.</summary>
    string HeldReason { get; }
}
