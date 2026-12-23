using Microsoft.Extensions.Logging;

using HexIDE.Lsp.Messages;

using HexIDE.Conversations;
using HexIDE.Redaction;

namespace HexIDE.Lsp;

/// <summary>
/// Turns configuration entries into the registrations the router understands, each with the transport its
/// entry names.
///
/// <para>
/// Its own class rather than a few lines in the dependency-injection setup: this is where an entry's
/// transport is chosen and a client is built, which is logic, and a wiring table is a poor place to keep
/// logic that wants tests.
/// </para>
///
/// <para>
/// <b>Every transport is built per start, never once.</b> A transport is single-use — a spawned process
/// that exits is not respawned, a socket that closes is closed — and a client is rebuilt whenever the
/// workspace moves. Handing out one instance would give the second client a disposed transport.
/// </para>
/// </summary>
public sealed class LanguageServerRegistrationFactory(
    ILoggerFactory loggerFactory,
    ILspWorkspace? workspace = null,
    ConversationLog? capture = null,
    IWorkspaceArtifactProviderRegistry? artifactProviders = null,
    ConversationRedactor? workspaceNames = null,
    Func<string>? locale = null,
    HexIDE.IDE.ISettingsService? settings = null,
    Func<string, ShowDocumentParams, CancellationToken, Task<bool>>? showDocument = null,
    Func<string, ShowMessageRequestParams, CancellationToken, Task<MessageActionItem?>>? showMessageRequest = null,
    Func<WorkspaceEdit, Func<string, RenameDocumentSnapshot?>, CancellationToken, Task<string?>>? applyEdit = null)
{
    // The workspace HexIDE's own server is told, for the composition's test (#7484).
    internal ILspWorkspace? Workspace => workspace;

    /// <summary>
    /// The ids registration grants reserve for the servers HexIDE bundles (#6215). A registration for one of them is
    /// <see cref="LanguageServerRegistration.Bundled"/>. Empty unless the composition supplies them.
    /// </summary>
    public IReadOnlySet<string> BundledIds { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Whether an entry starts HexIDE's own server as located (<see cref="LanguageServerDefaults.IsOwnServer"/>). Null treats
    /// none as its own.
    /// </summary>
    public Func<LanguageServerEntry, bool>? IsOwnServer { get; init; }

    /// <summary>
    /// The workspace every server but HexIDE's own is told about: one that leaves out the projects still waiting for their
    /// code-trust answer (#7484). Null gives every server the same workspace.
    /// </summary>
    public ILspWorkspace? ExternalWorkspace { get; init; }

    /// <summary>
    /// The registrations for these entries, skipping the ones that are switched off.
    ///
    /// <para>
    /// A disabled entry produces nothing at all rather than a registration that refuses to start: the
    /// router would otherwise carry a connection whose only purpose is to say no, and every "is anything
    /// claiming this file" answer would have to special-case it.
    /// </para>
    /// </summary>
    /// <param name="connectionIdPrefix">Put before each id in the protocol capture, so a trial launch (#1209) records apart
    /// from the live connection of the same id. The registration's own <c>Id</c> is unchanged.</param>
    /// <param name="includeDisabled">Also build switched-off entries, for a trial a person asked for by name.</param>
    public IReadOnlyList<LanguageServerRegistration> Create(IReadOnlyList<LanguageServerEntry> entries,
        string connectionIdPrefix = "", bool includeDisabled = false)
    {
        var registrations = new List<LanguageServerRegistration>();

        foreach (var entry in entries)
        {
            if (entry.Enabled == false && !includeDisabled || entry.Id is not { } id) continue;
            var own = IsOwnServer?.Invoke(entry) == true;
            // Its root, folders, watched files and the working directory its process starts in all come from here, so a
            // server not HexIDE's own is told only about the projects it may be (#7484).
            var told = own ? workspace : ExternalWorkspace ?? workspace;
            if (TransportFor(entry, told) is not { } transport) continue;

            var languageId = entry.LanguageId ?? "";

            // An unreadable level is not a reason to refuse the server. It is reported by the loader and
            // falls back to off here, because "your trace setting is misspelled" and "your language server
            // will not start" are wildly different costs for the same typo.
            var trace = LspTraceValue.Normalise(entry.Trace) ?? LspTraceValue.Off;

            registrations.Add(new LanguageServerRegistration(
                Id: id,
                DisplayName: string.IsNullOrWhiteSpace(entry.DisplayName) ? id : entry.DisplayName,
                Extensions: entry.Extensions ?? [],
                LanguageId: languageId,
                CreateClient: () => new VBLspClient(
                    transport.Create(), loggerFactory.CreateLogger<VBLspClient>(), languageId, told,
                    trace: trace,
                    // The id, not the language: two servers can serve one language, and a record that
                    // could not tell them apart would be worse than no record.
                    capture: capture, connectionId: connectionIdPrefix + id, workspaceNames: workspaceNames, locale: locale, settings: settings, showDocument: showDocument is null ? null :
                        (request, token) => showDocument(string.IsNullOrWhiteSpace(entry.DisplayName) ? id : entry.DisplayName, request, token),
                    showMessageRequest: showMessageRequest is null ? null :
                        (request, token) => showMessageRequest(string.IsNullOrWhiteSpace(entry.DisplayName) ? id : entry.DisplayName, request, token),
                    applyEdit: applyEdit, initializationOptions: entry.InitializationOptions, serverSettings: entry.Settings),
                Priority: entry.Priority ?? 0,
                Transport: transport.Kind,
                Endpoint: transport.Endpoint,
                Trace: trace,
                // Null for a declaration that failed its checks, which the loader has already
                // reported. Re-read here rather than passed along so both readings apply one set
                // of rules; see WorkspaceArtifactSpecReader.
                WorkspaceArtifact: WorkspaceArtifactSpecReader.TryRead(
                    id, entry.WorkspaceArtifact, artifactProviders, out var artifact, out _)
                        ? artifact
                        : null,
                WorkspaceArtifactRefused: entry.WorkspaceArtifact is not null && artifact is null,
                ProjectImport: ProjectImportSpecReader.TryRead(id, entry.ProjectImport, out var import, out _) ? import : null,
                RestartOnProjectChange: entry.RestartOnProjectChange == true, Settings: entry.Settings?.Clone(),
                // The configuration file's servers, HexIDE's own and a consented add-in's all come through here, which is
                // what lets them offer AI Chat tools (#4257). A value the loader reported as unreadable asks before every
                // call: a misspelled setting about approval errs towards asking.
                ChatTools: ServerChatToolsSetting.Parse(entry.ChatTools) ?? ServerChatToolsPolicy.AskEveryCall)
            {
                // By the grants' reserved ids, not by any one name: an owner without the grant is refused the id before its
                // entry reaches here (#6215).
                Bundled = BundledIds.Contains(id),
                OwnServer = own,
            });
        }

        return registrations;
    }

    /// <summary>
    /// How to reach this entry's server, or null when it names no transport this build understands.
    ///
    /// <para>
    /// Returns a factory rather than a transport for the reason in the class summary. Null should not
    /// normally be reachable — the loader rejects an entry whose transport is unknown or whose required
    /// field is missing — but it is not this class's place to assume the loader ran.
    /// </para>
    /// </summary>
    /// <summary>
    /// A transport factory together with what it is — the kind, and the address it resolved to.
    /// </summary>
    /// <remarks>
    /// One method returns all three deliberately. The obvious alternative is a second switch that describes
    /// what the first one built, and two switches over the same input drift: a transport added to one and
    /// forgotten in the other yields a working connection that reports itself as something else, which is
    /// worse than reporting nothing.
    /// </remarks>
    private sealed record TransportChoice(
        Func<ILspTransport> Create, LanguageConnectionTransport Kind, string? Endpoint);

    private TransportChoice? TransportFor(LanguageServerEntry entry, ILspWorkspace? told)
    {
        if (TransportFactoryFor(entry, told) is not { } create) return null;

        return entry.Transport?.Trim().ToLowerInvariant() switch
        {
            // The configured command and arguments are the first thing needed when a server does not
            // start. Array arguments retain their boundaries in the display.
            "stdio" => new TransportChoice(create, LanguageConnectionTransport.Stdio,
                string.Join(' ', new[] { entry.Command?.Trim(), entry.Arguments?.ToString() }
                    .Where(part => !string.IsNullOrWhiteSpace(part)))),

            "tcp" => new TransportChoice(create, LanguageConnectionTransport.Tcp,
                $"{entry.Endpoint?.Trim()} ({(string.Equals(entry.TcpRole?.Trim(), "listen", StringComparison.OrdinalIgnoreCase) ? "listen" : "connect")})"),

            // Masked here, where it becomes something to show: the window's row reads it, and so does whatever reads the row
            // (#7917). The transport has the address as typed.
            "websocket" => new TransportChoice(create, LanguageConnectionTransport.WebSocket,
                entry.Endpoint is { } endpoint ? EndpointCredentials.MaskEndpoint(endpoint.Trim()) : null),

            // The role belongs with the name: connecting to a pipe and owning one fail in opposite ways,
            // and "nothing dialled in" reads identically to "nothing was listening" without it.
            "pipe" => new TransportChoice(create, LanguageConnectionTransport.Pipe,
                string.Equals(entry.PipeRole?.Trim(), "listen", StringComparison.OrdinalIgnoreCase)
                    ? $"{entry.PipeName?.Trim()} (listen)"
                    : $"{entry.PipeName?.Trim()} (connect)"),

            _ => null,
        };
    }

    /// <summary>
    /// How to start the server behind a pipe entry, or null when the entry connects to one that is
    /// already running.
    /// </summary>
    /// <remarks>
    /// <c>{pipe}</c> in the arguments is substituted with the agreed pipe name by the transport, which is
    /// what makes this usable at all: a server that is told which pipe to create cannot be given a fixed
    /// command line.
    ///
    /// <para>
    /// Note the consequence for reconnection: a launched transport reports <c>CanReconnect == false</c>,
    /// because HexIDE owns the process. If it dies, retrying the same pipe would wait for a server nobody
    /// is going to start.
    /// </para>
    /// </remarks>
    private static NamedPipeLaunch? LaunchFor(LanguageServerEntry entry) =>
        string.IsNullOrWhiteSpace(entry.Command)
            ? null
            : new NamedPipeLaunch(
                entry.Command!.Trim(),
                entry.Arguments?.Text?.Trim() ?? "",
                // Empty means "inherit", which for a server whose own file discovery is relative to its
                // working directory is rarely what anyone wants — but it is the caller's call, not ours.
                string.IsNullOrWhiteSpace(entry.WorkingDirectory) ? null : entry.WorkingDirectory.Trim(),
                entry.Arguments?.List, entry.Environment);

    private Func<ILspTransport>? TransportFactoryFor(LanguageServerEntry entry, ILspWorkspace? told) =>
        entry.Transport?.Trim().ToLowerInvariant() switch
        {
            "stdio" when !string.IsNullOrWhiteSpace(entry.Command) => () => new StdioProcessLspTransport(
                new LspServerInfo(
                    entry.Command!.Trim(),
                    entry.Arguments?.Text?.Trim() ?? "",
                    // Empty, not the current directory: the transport then asks the workspace, so a server
                    // launched lazily runs in whatever project is open by then rather than wherever the IDE
                    // happened to start.
                    entry.WorkingDirectory?.Trim() ?? "",
                    entry.Arguments?.List, entry.Environment),
                loggerFactory.CreateLogger<StdioProcessLspTransport>(),
                told,
                serverId: entry.Id),

            "tcp" when !string.IsNullOrWhiteSpace(entry.Endpoint) => () => new TcpLspTransport(
                entry.Endpoint!.Trim(),
                string.Equals(entry.TcpRole?.Trim(), "listen", StringComparison.OrdinalIgnoreCase)
                    ? TcpRole.Listen : TcpRole.Connect,
                loggerFactory.CreateLogger<TcpLspTransport>(), LaunchFor(entry), told),

            "websocket" when !string.IsNullOrWhiteSpace(entry.Endpoint) => () => new WebSocketLspTransport(
                entry.Endpoint!.Trim(), loggerFactory.CreateLogger<WebSocketLspTransport>(),
                string.Equals(entry.WebSocketRole?.Trim(), "listen", StringComparison.OrdinalIgnoreCase)
                    ? WebSocketRole.Listen : WebSocketRole.Connect),

            "pipe" when !string.IsNullOrWhiteSpace(entry.PipeName) => () => new NamedPipeLspTransport(
                entry.PipeName!.Trim(),
                // Connect by default: a server already running that owns the pipe is the ordinary case, and
                // listening means the IDE owns the endpoint and waits, which hangs if nothing dials in.
                string.Equals(entry.PipeRole?.Trim(), "listen", StringComparison.OrdinalIgnoreCase)
                    ? NamedPipeRole.Listen
                    : NamedPipeRole.Connect,
                loggerFactory.CreateLogger<NamedPipeLspTransport>(),
                // The transport has always accepted this and nothing ever passed one, so from
                // configuration the pipe arm could only ever CONNECT — a server reached this way had to be
                // started by hand, outside the IDE, before the IDE would find it. A command makes the
                // entry self-contained; without one the behaviour is exactly as before.
                LaunchFor(entry),
                // The workspace, which the stdio arm has always had and this one never did. Without it a
                // pipe entry needing the workspace on its command line could only hard-code one absolute
                // path, so it served exactly one project on exactly one machine.
                told),

            _ => null,
        };
}
