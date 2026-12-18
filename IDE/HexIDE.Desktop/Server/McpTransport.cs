using ModelContextProtocol.AspNetCore;

namespace HexIDE.Desktop.Server;

/// <summary>
/// How the automation server speaks Streamable HTTP. Kept apart from <see cref="IdeServer"/> so a test can
/// build a server with exactly this configuration and restart it under a real client (McpRestartTests).
/// </summary>
internal static class McpTransport
{
    /// <summary>
    /// Stateless: no <c>Mcp-Session-Id</c> and no GET stream, so a relaunch leaves an attached client nothing
    /// that has gone stale.
    /// </summary>
    /// <remarks>
    /// <para>The SDK's 1.x default was stateful, and the documented rebuild loop relaunches the IDE every iteration.
    /// Stateful, a relaunched IDE answers an attached client's next request with 404 "Session not found". Neither
    /// of the official SDK clients recovers from that: C# 1.3.0 expires its session, and the TypeScript client has
    /// no handling for it. Claude Code also holds the GET stream a stateful server offers, and a shutdown within a
    /// few minutes of a connect made it close the transport and give up until <c>/mcp</c>. McpRestartTests has
    /// both.</para>
    /// <para><b>Why stateless, rather than stateful with the GET stream refused.</b> That alternative would silence
    /// the shutdown but keep the 404, which only a client with recovery of its own, such as Claude Code, survives.
    /// And the protocol has dropped sessions anyway: revision 2026-07-28 removes <c>Mcp-Session-Id</c> and the GET
    /// stream, and the SDK's 2.x line is stateless by default (#764). Keep legacy clients stateless too.</para>
    /// <para><b>What this gives up.</b> A stateless server cannot send anything the client did not ask for: no
    /// <c>tools/list_changed</c> or other notification outside a call, and no sampling, elicitation or roots
    /// request. Nor can a client cancel a call by notification: <c>notifications/cancelled</c> arrives as a POST of
    /// its own, which builds a fresh server with nothing in flight, so it cancels nothing. Aborting the call's own
    /// request still cancels it. The tools use none of these, and the one long wait a caller might cancel,
    /// <c>hover</c>'s dwell, is capped at ten seconds. A change that needs one of them has to revisit this setting
    /// rather than find the feature silently missing.</para>
    /// <para>After a relaunch, an attached client receives <c>notifications/tools/list_changed</c> on its next
    /// call's response, until the IDE's own session lists the tools (#7324). The capability stays unset because
    /// SDK 2.4.0 drops it on a stateless server. Measured on 2026-12-17, Claude Code 2.1.346 listed again on the
    /// notice and one session on 2.1.334 kept its list. A tool description already loaded in a session still reads
    /// as first loaded (see <c>docs/mcp-gaps/open/a-tools-schema-once-loaded-in-a-session-stays-stale-after.md</c>).</para>
    /// </remarks>
    public static void Configure(HttpServerTransportOptions options)
    {
        options.Stateless = true;
    }
}
