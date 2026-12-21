using System.Text.Json.Serialization;
using HexIDE.Conversations;
using HexIDE.Lsp;

namespace HexIDE.Desktop.Server;

/// <summary>The registry's view of which language servers are configured and why they may be quiet (#7608).</summary>
internal static class LspCaptureServerNote
{
    private const string CaptureStateHint = "get_lsp_capture_state lists every configured language server.";

    // The registry passes a failed server over when a document opens (LspClientRegistry.EnsureStartedAsync), and a
    // person's restart from the window starts it again (RestartAsync).
    private const string FailedHint = "A server that failed is not started again by opening a document; "
                                      + "the Language & Debug Servers window can restart it.";

    internal static LspCaptureServerRow[] Rows(IEnumerable<LanguageServerConnection> connections) =>
        [.. connections.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => new LspCaptureServerRow(
            c.Id, c.DisplayName, c.Extensions, c.State.ToString(), c.Attempt?.Steps.LastOrDefault()?.Detail))];

    internal static string? Describe(IReadOnlyList<LspCaptureServerRow> servers, CaptureEmptyReason reason,
        string? connectionId)
    {
        if (reason == CaptureEmptyReason.NoConnections)
        {
            var details = servers.Select(s => (Server: s, Why: Why(s))).Where(s => s.Why is not null)
                .Select(s => $"'{s.Server.Id}' is {s.Server.State}. {s.Why}").ToArray();
            return details.Length == 0 ? null
                : "The capture has no language-server connections, so there is nothing recorded. "
                  + "Nothing needs arming for envelopes to be recorded.\n"
                  + string.Join("\n", details) + "\n" + CaptureStateHint;
        }

        if (reason == CaptureEmptyReason.NoSuchConnection
            && servers.FirstOrDefault(s => string.Equals(s.Id, connectionId, StringComparison.Ordinal)) is { } server)
        {
            var why = Why(server) ?? (server.State == nameof(LanguageConnectionState.NotStarted)
                ? $"It starts on the first document of a language it claims ({string.Join(", ", server.Extensions)})."
                : "The Language & Debug Servers window shows its steps.");
            return $"The language server '{server.Id}' is configured and has no connection in the capture. "
                 + $"Its state is {server.State}.\n{why}\n" + CaptureStateHint;
        }

        return null;
    }

    /// <summary>The last step's detail, and for a failed server how it can start again; null when there is neither.</summary>
    private static string? Why(LspCaptureServerRow server)
    {
        var detail = string.IsNullOrWhiteSpace(server.Detail) ? null : server.Detail;
        if (server.State != nameof(LanguageConnectionState.Failed)) return detail;
        return detail is null ? FailedHint : detail + "\n" + FailedHint;
    }
}

internal record LspCaptureServerRow(
    string Id,
    string DisplayName,
    IReadOnlyList<string> Extensions,
    string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Detail);
