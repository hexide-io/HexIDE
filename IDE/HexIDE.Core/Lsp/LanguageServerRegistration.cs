using HexIDE.Lsp.Messages;

namespace HexIDE.Lsp;

/// <summary>
/// One language server the IDE knows how to talk to.
///
/// <para>
/// The client is supplied as a factory rather than an instance because servers start lazily — on the first
/// document of a language they claim — and because each owns its own transport. A single global transport
/// choice cannot describe two servers that communicate differently, and how a server is reached is a
/// property of that server rather than of the IDE.
/// </para>
/// </summary>
/// <param name="Id">
/// Stable across restarts, and the thing anything else refers to this server by. Without one, a server can
/// only be identified by its position in a list — which cannot be named in a setting, quoted in a message,
/// or remembered between sessions. That gap is why the pick-one features could not be configured at all in
/// at least one widely-deployed editor until an identity was retrofitted.
/// </param>
/// <param name="DisplayName">For humans, in a connections view or a log line.</param>
/// <param name="Extensions">
/// The file extensions this server claims, leading dot included. Routing keys on these rather than on a
/// language name, so two servers may claim one extension without having to agree about what it is called.
/// A document is offered to every claimant, restricted to its project owner's servers when they claim it.
/// </param>
/// <param name="LanguageId">
/// What this server should be told a document is. Per-server rather than global: each server has its own
/// connection, and nothing in the protocol requires two connections be told the same thing — so one
/// server's <c>python</c> and another's <c>python3</c> can both be right about the same file.
///
/// <para>
/// It no longer routes anything on its own — #273 retired the <c>vb6://</c> scheme it used to claim — but
/// declaring <c>vb6</c> still establishes that an entry serves VB6, which is what lets it be offered a
/// project's class modules despite <c>.cls</c> belonging to another language too.
/// </para>
/// </param>
/// <param name="CreateClient">Builds the single-server client, transport and all. Called at most once.</param>
/// <param name="Priority">
/// Higher wins where exactly one server must be chosen — formatting and rename, which cannot merge two
/// answers. Equal priorities fall back to registration order, which is deterministic but accidental: it
/// varies with discovery, and discovery changes when a server is installed or removed.
/// </param>
/// <param name="Transport">
/// How this server is reached. Carried here because the choice is made once, when the registration is built
/// from configuration, and then consumed into a closure — so without it the transport is knowable at the
/// moment of construction and nowhere afterwards, including to anything wanting to report what is attached.
/// </param>
/// <param name="Endpoint">
/// The resolved destination that goes with <paramref name="Transport"/>: a command line, a URL, or a pipe
/// name and role. Null when the transport carries no meaningful address.
/// </param>
public sealed record LanguageServerRegistration(
    string Id,
    string DisplayName,
    IReadOnlyList<string> Extensions,
    string LanguageId,
    Func<ILspClient> CreateClient,
    int Priority = 0,
    LanguageConnectionTransport Transport = LanguageConnectionTransport.Stdio,
    string? Endpoint = null,
    // Appended, for the same reason the initialize parameters are.
    string Trace = LspTraceValue.Off,
    /// <summary>
    /// A file this server needs generated into the workspace before it starts, or null.
    /// </summary>
    /// <remarks>
    /// Carried on the registration rather than re-read from configuration at launch, so the launch path
    /// acts on something already checked. A declaration that failed its checks arrives here as null: the
    /// fault was reported when the file was read, and the server still starts.
    /// </remarks>
    WorkspaceArtifactSpec? WorkspaceArtifact = null,
    /// <summary>
    /// True when the entry declared an artefact that failed its checks, so none will be generated. The fault itself
    /// is a configuration problem; this lets the launch say so on the connection too, where the other reasons a file
    /// was not written are shown (#2073).
    /// </summary>
    bool WorkspaceArtifactRefused = false,
    ProjectImportSpec? ProjectImport = null,
    /// <summary>
    /// What runs before the server's process starts, every time it starts, and fails the start if it throws: an add-in's
    /// gate (#457). Null for an entry of the configuration file, which has nothing to run.
    /// </summary>
    Func<CancellationToken, Task>? BeforeLaunch = null,
    /// <summary>
    /// Who contributed this server, for the Language Servers window: an add-in's title. Null for the configuration file
    /// and the bundled server.
    /// </summary>
    string? Origin = null,
    /// <summary>Restart when projects join or leave the workspace, rather than relying on folder notifications.</summary>
    bool RestartOnProjectChange = false,
    System.Text.Json.JsonElement? Settings = null,
    /// <summary>
    /// Whether AI Chat may use this server's tools and context, and how they are approved, as its entry says (#4257). Null
    /// for a registration whose route can't offer tools at all, which no setting turns on: only
    /// <c>LanguageServerRegistrationFactory</c>, the route of the configuration file's servers, the bundled one and a
    /// consented add-in's, sets it. The person's own setting in Options wins over the entry's value, never over null.
    /// </summary>
    ServerChatToolsPolicy? ChatTools = null,
    /// <summary>The contributing add-in's manifest id; null for configuration and bundled entries.</summary>
    string? AddinId = null)
{
    /// <summary>
    /// The priority the entries HexIDE contributes itself are given — deliberately below the value an
    /// entry takes when it states none.
    ///
    /// <para>
    /// So a user who attaches a server for a language the IDE already serves wins the features that cannot
    /// merge two answers, without having to discover that a priority field exists. That is the point of
    /// making the bundled server an ordinary entry rather than a special case: being replaceable is only
    /// real if replacing it is the default outcome of attaching a replacement.
    /// </para>
    ///
    /// <para>
    /// Not <c>int.MinValue</c>. A user wanting their own server to rank <em>below</em> a bundled one must
    /// still be able to say so, and no value can be written below the floor.
    /// </para>
    /// </summary>
    public const int BundledPriority = -1000;

    /// <summary>
    /// Whether this is the server HexIDE bundles for its language, under an id a registration grant reserves (#6215). A
    /// user's own server for that language with a higher priority displaces it (#5384), and it isn't taken as the server
    /// of an add-in's own project type. Only an entry whose id a grant reserves is marked so: the configuration's, which a
    /// user may replace, or the granted owner's, since any other owner is refused the id.
    /// </summary>
    public bool Bundled { get; init; }

    /// <summary>
    /// Whether this starts HexIDE's own server, as located, with its own arguments and nothing in its environment: not just
    /// under the bundled id, which a user's entry may reuse with a command of its own (#7484). Only such a server is told
    /// about a project still waiting for its code-trust answer (<see cref="ILanguageServerReach"/>).
    /// </summary>
    /// <remarks>
    /// <c>LanguageServerRegistrationFactory</c> is its only setter, and it is a security gate: setting it anywhere else, an
    /// add-in's registration route included, needs a security review first.
    /// </remarks>
    public bool OwnServer { get; init; }
}
