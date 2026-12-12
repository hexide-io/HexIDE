using System.Globalization;
using HexIDE.Automation;

namespace HexIDE.McpBridge;

/// <summary>
/// <c>HexIDE.McpBridge [--session &lt;name&gt;] [--wait &lt;seconds&gt;]</c>: a stdio MCP server that relays to the
/// session's running HexIDE. <c>--health</c> instead asks the IDE who it is and exits: 0 when it answered, 1 when it
/// didn't, 2 for a command line it couldn't read (#6843).
/// </summary>
internal static class Program
{
    private const string Usage =
        "Usage: HexIDE.McpBridge [--session <name>] [--wait <seconds>]\n" +
        "       HexIDE.McpBridge --health [--session <name>]\n" +
        "Relays an MCP client on stdin and stdout to a running HexIDE's automation, for the named session\n" +
        "(\"default\" when none is named). --wait is how long a tool call waits for an IDE to appear, 1 to 60\n" +
        "seconds (5 by default). --health prints the IDE's process ID, its session, and whether its automation\n" +
        "add-in is serving, then exits 0, or exits 1 when no IDE answered.\n";

    private static async Task<int> Main(string[] args)
    {
        if (!TryParse(args, out var session, out var health, out var wait, out var problem))
        {
            await Console.Error.WriteAsync(problem + "\n" + Usage).ConfigureAwait(false);
            return problem.Length == 0 ? 0 : 2;
        }

        if (AutomationEndpoint.For(session, out var refusal) is not { } endpoint)
        {
            await Console.Error.WriteLineAsync(refusal).ConfigureAwait(false);
            return 2;
        }

        if (health)
            return await HealthAsync(endpoint).ConfigureAwait(false);

        var relay = new Relay(cancellation => Connector.ConnectAsync(endpoint, AutomationPreamble.PreambleKind.Connect, cancellation),
            new StreamReader(Console.OpenStandardInput(), new System.Text.UTF8Encoding(false)), Console.OpenStandardOutput(),
            endpoint.Session, wait);
        await relay.RunAsync(CancellationToken.None).ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> HealthAsync(AutomationEndpoint endpoint)
    {
        switch (await Connector.ConnectAsync(endpoint, AutomationPreamble.PreambleKind.Health, CancellationToken.None).ConfigureAwait(false))
        {
            case ConnectOutcome.Connected { Stream: var stream, Reply: var reply }:
                await stream.DisposeAsync().ConfigureAwait(false);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"pid={reply.ProcessId} session={reply.Session} serving={(reply.Serving ? "yes" : "no")}"));
                return 0;
            case ConnectOutcome.Refused { Message: var message }:
                await Console.Error.WriteLineAsync(message).ConfigureAwait(false);
                return 1;
            default:
                await Console.Error.WriteLineAsync($"HexIDE isn't running for automation session '{endpoint.Session}'.").ConfigureAwait(false);
                return 1;
        }
    }

    /// <summary>Reads the command line. An empty <paramref name="problem"/> with a false return means help was asked for.</summary>
    internal static bool TryParse(string[] args, out string? session, out bool health, out TimeSpan wait, out string problem)
    {
        session = null;
        health = false;
        wait = TimeSpan.FromSeconds(5);
        problem = "";
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--session" when i + 1 < args.Length:
                    session = args[++i];
                    break;
                case "--wait" when i + 1 < args.Length:
                    if (!int.TryParse(args[++i], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds is < 1 or > 60)
                    {
                        problem = $"--wait takes a whole number of seconds from 1 to 60, not '{args[i]}'.";
                        return false;
                    }
                    wait = TimeSpan.FromSeconds(seconds);
                    break;
                case "--health":
                    health = true;
                    break;
                case "--help" or "-h" or "/?":
                    return false;
                default:
                    problem = $"'{args[i]}' isn't an option HexIDE.McpBridge takes.";
                    return false;
            }
        }
        return true;
    }
}
