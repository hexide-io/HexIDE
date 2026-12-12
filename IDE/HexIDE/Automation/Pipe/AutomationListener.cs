using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace HexIDE.Automation.Pipe;

/// <summary>One accepted client of the automation pipe, with what the operating system says about it.</summary>
/// <param name="Stream">The connection.</param>
/// <param name="ClientProcessId">The client's process ID, where the platform reports one.</param>
/// <param name="ClientUserId">The client's effective UID on Linux and macOS; <see langword="null"/> on Windows, whose pipe
/// descriptor already admits only the user.</param>
internal sealed record AutomationConnection(Stream Stream, int? ClientProcessId, uint? ClientUserId);

/// <summary>The platform's automation pipe, claimed for one session (#6843).</summary>
internal interface IAutomationListener : IDisposable
{
    /// <summary>The next client, once it has connected.</summary>
    Task<AutomationConnection> AcceptAsync(CancellationToken cancellation);
}

/// <summary>
/// Serves MCP over a connection the host has accepted and checked. It's given only to the add-in the host granted
/// automation to; <see cref="AutomationHost"/> closes the connection when the server stops.
/// </summary>
internal interface IAutomationConnectionHandler
{
    Task ServeAsync(Stream connection, CancellationToken stop);
}
