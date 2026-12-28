using System.Text.Json;
using HexIDE.Lsp;

namespace HexIDE.Addins;

/// <summary>
/// Answers a method a language server calls on the client, which an add-in claimed: the method's parameters as the
/// server sent them, and the result to send back. For a notification the result is not sent.
/// </summary>
/// <remarks>
/// Called on a thread-pool thread, not the UI thread, and possibly while another of the add-in's requests to the same
/// server is waiting for its answer. One that throws is answered with an error carrying its message only.
/// </remarks>
public delegate Task<JsonElement?> AddinServerMethod(JsonElement? parameters, CancellationToken cancellationToken);

/// <summary>A handler for a client-side command supplied by the contributing server.</summary>
public delegate Task AddinClientCommand(JsonElement[]? arguments, CancellationToken cancellationToken);

/// <summary>
/// A language server an add-in contributes (#457): what an <c>lsp-servers.json</c> entry holds, and what a file cannot
/// hold — a gate before the server starts, and the methods of its own the add-in and the server exchange.
/// </summary>
/// <remarks>
/// <para>
/// <b>A registration, not a client.</b> The connection is HexIDE's own, so the Protocol Inspector captures it, the
/// Language Servers window lists it and reports its problems, and it is restarted and failed as any other is. The add-in
/// talks to its server through the <see cref="IAddinServerConnection"/> it is given, which passes its messages through
/// uninterpreted.
/// </para>
/// </remarks>
/// <param name="Entry">
/// The server, exactly as an entry of <c>lsp-servers.json</c> describes one, and checked as one is. An entry of the
/// user's file with the same id wins: the contribution is not added, and a configuration problem says so.
/// </param>
public sealed record AddinLanguageServer(LanguageServerEntry Entry)
{
    /// <summary>
    /// Runs before the server's process starts, every time it starts — the first document it claims, and a restart after
    /// the workspace moves. The start waits for it, with the start's own cancellation. One that throws fails the start as a
    /// launch that fails does, with its message on the server's row. One that has not finished within
    /// <see cref="BeforeLaunchTimeout"/> fails the start too, and its token is cancelled.
    /// </summary>
    public Func<CancellationToken, Task>? BeforeLaunch { get; init; }

    /// <summary>
    /// How long the start waits for <see cref="BeforeLaunch"/>: a minute unless the add-in says otherwise. Positive and at
    /// most <see cref="MaxBeforeLaunchTimeout"/>, so a gate that never finishes cannot leave its server starting for as long
    /// as the add-in is installed; registering with any other value throws <see cref="ArgumentException"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// At the limit the start fails, with a message on the server's row that names the add-in, and the gate's token is
    /// cancelled. The gate is not stopped: it runs on until it heeds the token or ends, and a failure it ends with then
    /// is logged rather than lost.
    /// </para>
    /// <para>
    /// A server whose start failed is not started again in that session, as with any launch that fails: the next
    /// document it claims does not retry it. Set the limit for the longest the gate can reasonably take.
    /// </para>
    /// </remarks>
    public TimeSpan BeforeLaunchTimeout { get; init; } = DefaultBeforeLaunchTimeout;

    /// <summary>The wait for <see cref="BeforeLaunch"/> when the add-in names none.</summary>
    public static TimeSpan DefaultBeforeLaunchTimeout { get; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The longest <see cref="BeforeLaunchTimeout"/> can be: the longest a timer waits, just under 50 days.
    /// </summary>
    public static TimeSpan MaxBeforeLaunchTimeout { get; } = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <summary>
    /// The settings of this server that a profile may supply, each as a JSON Pointer into its settings object, such as
    /// <c>"/myserver/hints"</c>. None unless the add-in names them. They're meant for settings of taste, such as hints or
    /// formatting.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A named value goes over the one in the entry's own <c>settings</c>. It's a single value or a list of single values: an
    /// object is left out, so each setting in it needs a name of its own. Names are matched exactly, capitals included. What a
    /// profile holds beside the named ones is left out, and the log says so. The user's own settings, in Options or written for
    /// this server in <c>lsp-servers.json</c>, take the place of all of it.
    /// </para>
    /// <para>
    /// Registering with something that isn't a JSON Pointer to a setting throws <see cref="ArgumentException"/>.
    /// </para>
    /// </remarks>
    public IReadOnlyCollection<string> ProfileSettings { get; init; } = [];

    /// <summary>
    /// Runs after each start's <c>initialize</c> handshake, once <c>initialized</c> is sent: the first start, a restart
    /// after the workspace moves, and a reconnect after the server's process exits. Each is a new process, so a handshake
    /// of the add-in's own with its server belongs here. Called on a thread-pool thread with the connection it is about;
    /// nothing waits for it, and the token is cancelled when the server is taken out. One that throws is logged.
    /// </summary>
    public Func<IAddinServerConnection, CancellationToken, Task>? AfterStart { get; init; }

    /// <summary>
    /// The prefix of every method the add-in sends and claims, such as <c>"myserver/"</c>: what makes them the add-in's
    /// own. It must end with <c>/</c>, and it cannot be a namespace the Language Server Protocol itself uses. Null when
    /// the add-in exchanges no messages of its own with its server.
    /// </summary>
    public string? MessagePrefix { get; init; }

    /// <summary>
    /// The methods under <see cref="MessagePrefix"/> the server calls on the client, each with what answers it. A method
    /// the server calls that nothing claims gets <em>Method not found</em>, as any unknown method does.
    /// </summary>
    public IReadOnlyDictionary<string, AddinServerMethod> ServerMethods { get; init; } = new Dictionary<string, AddinServerMethod>();

    /// <summary>
    /// The prefix of client-side commands the add-in claims, such as <c>"myserver."</c>. It must be a name followed by
    /// <c>.</c>, without whitespace, outside the reserved <c>editor.</c>, <c>vscode.</c> and <c>hexide.</c> namespaces.
    /// </summary>
    public string? CommandPrefix { get; init; }

    /// <summary>The client-side commands under <see cref="CommandPrefix"/> that this server's add-in handles.</summary>
    public IReadOnlyDictionary<string, AddinClientCommand> ClientCommands { get; init; } = new Dictionary<string, AddinClientCommand>();
}

/// <summary>
/// The connection to a language server an add-in contributed: what sends the add-in's own messages to it. Disposing it
/// stops the server, if it is running, and removes it.
/// </summary>
public interface IAddinServerConnection : IDisposable
{
    /// <summary>Reads this server's resolved settings, or null when none exist.</summary>
    JsonElement? GetSettings();

    /// <summary>Stores this server's object in the user's settings and notifies its running server.</summary>
    /// <exception cref="ArgumentException">Settings is not a JSON object.</exception>
    /// <exception cref="ObjectDisposedException">The server has been taken out.</exception>
    Task SetSettingsAsync(JsonElement settings, CancellationToken cancellationToken = default);

    /// <summary>The id the server was registered under.</summary>
    string Id { get; }

    /// <summary>Applies a checked workspace edit while this connection's claimed command is running.</summary>
    Task<HexIDE.Lsp.Messages.ApplyWorkspaceEditResult> ApplyEditAsync(HexIDE.Lsp.Messages.WorkspaceEdit edit, CancellationToken cancellationToken);

    /// <summary>Starts a rename or shows its refusal while this connection's claimed command is running.</summary>
    /// <returns>False if the document cannot be opened or the position is out of range; otherwise true.</returns>
    /// <exception cref="InvalidOperationException">No claimed-command handler is running on this connection.</exception>
    Task<bool> StartRenameAsync(string uri, HexIDE.Lsp.Messages.Position position, CancellationToken cancellationToken = default);

    /// <summary>Opens a document and selects its zero-based LSP range while this connection's claimed command is running.</summary>
    /// <returns>False if the document cannot be opened or the range is outside it; otherwise true.</returns>
    /// <exception cref="InvalidOperationException">No claimed-command handler is running on this connection.</exception>
    Task<bool> GoToLocationAsync(string uri, HexIDE.Lsp.Messages.Range range, CancellationToken cancellationToken = default);

    /// <summary>Shows locations in Find References while this connection's claimed command is running.</summary>
    /// <exception cref="InvalidOperationException">No claimed-command handler is running on this connection.</exception>
    Task ShowReferencesAsync(IReadOnlyList<HexIDE.Lsp.Messages.Location> locations, CancellationToken cancellationToken = default);

    /// <summary>Whether the server is running now. It starts on the first document it claims, not when it is registered.</summary>
    bool IsRunning { get; }

    /// <summary>
    /// Sends a request under the registration's <see cref="AddinLanguageServer.MessagePrefix"/>, and returns the server's
    /// result, as it sent it.
    /// </summary>
    /// <param name="method">The method, under the registration's prefix.</param>
    /// <param name="parameters">The parameters, sent as they are.</param>
    /// <param name="timeout">
    /// How long to wait for the answer. Null is HexIDE's own request timeout, as its own requests have.
    /// <see cref="Timeout.InfiniteTimeSpan"/> waits until the server answers or the token is cancelled, which is what a
    /// request that waits on a person needs, such as one that runs a program that shows a dialog.
    /// </param>
    /// <param name="cancellationToken">Cancels the request, and tells the server so.</param>
    /// <exception cref="ArgumentException">The method is not under the registration's prefix.</exception>
    /// <exception cref="InvalidOperationException">The server is not running.</exception>
    /// <exception cref="TimeoutException">The server did not answer within the timeout.</exception>
    Task<JsonElement?> RequestAsync(
        string method, JsonElement? parameters = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default);

    /// <summary>Sends a notification under the registration's <see cref="AddinLanguageServer.MessagePrefix"/>.</summary>
    /// <exception cref="ArgumentException">The method is not under the registration's prefix.</exception>
    /// <exception cref="InvalidOperationException">The server is not running.</exception>
    Task NotifyAsync(string method, JsonElement? parameters = null, CancellationToken cancellationToken = default);
}

/// <summary>A contributed command failed; only its message is presented to the user.</summary>
public sealed class AddinCommandException(string message) : Exception(message);
