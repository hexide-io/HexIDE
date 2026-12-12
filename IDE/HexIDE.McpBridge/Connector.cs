using System.IO.Pipes;
using System.Net.Sockets;
using HexIDE.Automation;

namespace HexIDE.McpBridge;

/// <summary>What came of one attempt to reach the session's IDE.</summary>
internal abstract record ConnectOutcome
{
    /// <summary>The IDE answered and took the connection. <see cref="Reply"/> is what it said.</summary>
    internal sealed record Connected(Stream Stream, AutomationPreamble.Reply Reply) : ConnectOutcome;

    /// <summary>Nothing answered for the session.</summary>
    internal sealed record Absent : ConnectOutcome;

    /// <summary>Something answered but wouldn't serve this client, in words the client can be shown.</summary>
    internal sealed record Refused(string Message) : ConnectOutcome;
}

/// <summary>
/// Opens the session's automation pipe the way the IDE requires, and exchanges the preamble (#6843). Every message names
/// the session, never the pipe or socket path: the name carries a hash of the user's identity, and these messages end up
/// in client transcripts.
/// </summary>
internal static class Connector
{
    /// <param name="expectedUserId">On Linux and macOS, the user the IDE's end must run as: this process's effective
    /// user, except in a test that stands in for another user's socket.</param>
    internal static async Task<ConnectOutcome> ConnectAsync(AutomationEndpoint endpoint, AutomationPreamble.PreambleKind kind,
        CancellationToken cancellation, uint? expectedUserId = null)
    {
        Stream stream;
        if (OperatingSystem.IsWindows())
        {
            // CurrentUserOnly refuses a pipe whose owner isn't this user: a squatter can hold the name but not pose as the IDE.
            var pipe = new NamedPipeClientStream(".", endpoint.Address, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.ConnectAsync(500, cancellation).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is TimeoutException or IOException)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                return new ConnectOutcome.Absent();
            }
            catch (UnauthorizedAccessException)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                return new ConnectOutcome.Refused(RefusedByOwner(endpoint));
            }
            stream = pipe;
        }
        else
        {
            if (UnixPeer.Status(endpoint.Address) is { Kind: UnixPeer.FileKind.Missing })
                return new ConnectOutcome.Absent();
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpoint.Address), cancellation).ConfigureAwait(false);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AccessDenied)
            {
                // A directory or socket this user can't open belongs to someone else: a refusal, not an absent IDE.
                socket.Dispose();
                return new ConnectOutcome.Refused(RefusedByOwner(endpoint));
            }
            catch (SocketException)
            {
                socket.Dispose();
                return new ConnectOutcome.Absent();
            }

            if (UnixPeer.Read(socket) is not { } peer || peer.UserId != (expectedUserId ?? UnixPeer.EffectiveUserId()))
            {
                socket.Dispose();
                return new ConnectOutcome.Refused(RefusedByOwner(endpoint));
            }
            stream = new NetworkStream(socket, ownsSocket: true);
        }

        try
        {
            await stream.WriteAsync(AutomationPreamble.Format(new AutomationPreamble.Request(kind, endpoint.Session)), cancellation)
                .ConfigureAwait(false);
            await stream.FlushAsync(cancellation).ConfigureAwait(false);
            var line = await AutomationPreamble.ReadLineAsync(stream, cancellation).ConfigureAwait(false);
            if (line is null || AutomationPreamble.ParseReply(line) is not { } reply)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
                return new ConnectOutcome.Refused(
                    $"Something answered for automation session '{endpoint.Session}' but not with HexIDE's automation preamble. " +
                    "It may be a different version of HexIDE from this bridge.");
            }
            if (kind == AutomationPreamble.PreambleKind.Connect && !reply.Serving)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
                return new ConnectOutcome.Refused(reply.Refusal ??
                    $"HexIDE (process {reply.ProcessId}) is running for session '{endpoint.Session}', but its automation add-in isn't serving.");
            }
            return new ConnectOutcome.Connected(stream, reply);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            return new ConnectOutcome.Absent();
        }
    }

    private static string RefusedByOwner(AutomationEndpoint endpoint) =>
        $"Refused to connect to automation session '{endpoint.Session}': its pipe belongs to another user account, " +
        "or the IDE runs elevated and this process doesn't. Either way it isn't an IDE this process may drive.";
}
