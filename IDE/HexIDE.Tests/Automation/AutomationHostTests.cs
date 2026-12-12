using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using HexIDE.Automation;
using HexIDE.Automation.Pipe;

namespace HexIDE.Tests.Automation;

/// <summary>
/// The IDE's end of the automation pipe (#6843), over real named pipes and Unix sockets. Each test claims a session of
/// its own, so they never meet another IDE's pipe.
/// </summary>
public sealed class AutomationHostTests : IAsyncDisposable
{
    public static bool IsWindows => OperatingSystem.IsWindows();
    public static bool IsUnix => !OperatingSystem.IsWindows();

    private readonly List<AutomationHost> hosts = [];
    private readonly ConcurrentQueue<string> log = new();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-auto-" + Guid.NewGuid().ToString("N")[..8]);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    internal static string NewSession() => "t-" + Guid.NewGuid().ToString("N")[..12];

    private AutomationEndpoint Endpoint(string session) =>
        AutomationEndpoint.For(session, out var refusal, directory) ?? throw new InvalidOperationException(refusal);

    /// <summary>Starts a host that refuses no process as its own, since every client here is this test process.</summary>
    private AutomationHost Start(AutomationEndpoint endpoint, IAutomationConnectionHandler? handler = null, bool refuseThisProcess = false)
    {
        var host = AutomationHost.TryStart(endpoint, () => handler, log.Enqueue, out var refusal,
                       refuseThisProcess ? null : -1)
                   ?? throw new InvalidOperationException(refusal);
        hosts.Add(host);
        return host;
    }

    internal static async Task<Stream> OpenAsync(AutomationEndpoint endpoint)
    {
        if (OperatingSystem.IsWindows())
        {
            var pipe = new NamedPipeClientStream(".", endpoint.Address, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(5000, Cancellation);
            return pipe;
        }
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpoint.Address), Cancellation);
        return new NetworkStream(socket, ownsSocket: true);
    }

    /// <summary>Sends a preamble and reads the reply; <see langword="null"/> when the host closed without one.</summary>
    internal static async Task<AutomationPreamble.Reply?> AskAsync(Stream stream, AutomationPreamble.PreambleKind kind, string session)
    {
        try
        {
            await stream.WriteAsync(AutomationPreamble.Format(new AutomationPreamble.Request(kind, session)), Cancellation);
            await stream.FlushAsync(Cancellation);
        }
        catch (IOException)
        {
            // The host had already closed the connection: a refusal without a reply.
            return null;
        }
        try
        {
            var line = await AutomationPreamble.ReadLineAsync(stream, Cancellation, timeout: TimeSpan.FromSeconds(10));
            return line is null ? null : AutomationPreamble.ParseReply(line);
        }
        catch (IOException)
        {
            // On Linux a read after the host closed reports a reset rather than the end of the stream.
            return null;
        }
    }

    /// <summary>
    /// Leaves a socket file at <paramref name="path"/> with nothing listening, as an IDE killed with SIGKILL does. .NET
    /// removes a socket's file when the socket is disposed, so it's bound elsewhere and renamed into place first. The
    /// other name is short: macOS's per-user temporary directory leaves little of sun_path's 104 bytes to spare.
    /// </summary>
    internal static void LeaveStaleSocket(string path)
    {
        var bound = Path.Join(Path.GetDirectoryName(path), "b");
        using (var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
        {
            socket.Bind(new UnixDomainSocketEndPoint(bound));
            File.Move(bound, path);
        }
        UnixPeer.Status(path)!.Value.Kind.Should().Be(UnixPeer.FileKind.Socket, "the stale socket's file stays behind");
    }

    /// <summary>Reads until the other end closes, or the deadline, and says whether it closed.</summary>
    private static async Task<bool> ClosedWithinAsync(Stream stream, TimeSpan deadline)
    {
        var buffer = new byte[64];
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        timer.CancelAfter(deadline);
        try
        {
            while (await stream.ReadAsync(buffer, timer.Token) > 0)
            {
            }
            return true;
        }
        catch (IOException)
        {
            return true;
        }
        catch (OperationCanceledException) when (!Cancellation.IsCancellationRequested)
        {
            return false;
        }
    }

    [Fact]
    public async Task Health_answers_with_the_IDEs_process_session_and_whether_automation_serves()
    {
        var endpoint = Endpoint(NewSession());
        Start(endpoint);
        await using var client = await OpenAsync(endpoint);

        var reply = await AskAsync(client, AutomationPreamble.PreambleKind.Health, endpoint.Session);

        reply.Should().Be(new AutomationPreamble.Reply(Environment.ProcessId, endpoint.Session, false, null));
    }

    [Fact]
    public async Task A_connection_with_no_granted_addin_is_refused_with_the_reason()
    {
        var endpoint = Endpoint(NewSession());
        Start(endpoint);
        await using var client = await OpenAsync(endpoint);

        var reply = await AskAsync(client, AutomationPreamble.PreambleKind.Connect, endpoint.Session);

        reply!.Serving.Should().BeFalse();
        reply.Refusal.Should().Be("The automation add-in isn't installed or isn't serving in this IDE.");
        (await ClosedWithinAsync(client, TimeSpan.FromSeconds(5))).Should().BeTrue();
    }

    [Fact]
    public async Task A_connection_goes_to_the_granted_handler_after_the_preamble()
    {
        var endpoint = Endpoint(NewSession());
        var host = Start(endpoint, new EchoHandler());
        await using var client = await OpenAsync(endpoint);

        var reply = await AskAsync(client, AutomationPreamble.PreambleKind.Connect, endpoint.Session);
        await client.WriteAsync("hello\n"u8.ToArray(), Cancellation);
        await client.FlushAsync(Cancellation);
        var echoed = await AutomationPreamble.ReadLineAsync(client, Cancellation, timeout: TimeSpan.FromSeconds(10));

        reply.Should().Be(new AutomationPreamble.Reply(Environment.ProcessId, endpoint.Session, true, null));
        Encoding.UTF8.GetString(echoed!).Should().Be("hello");
        host.ConnectionsServed.Should().Be(1);
    }

    [Fact]
    public async Task A_second_claim_on_the_same_session_fails_loudly()
    {
        var endpoint = Endpoint(NewSession());
        Start(endpoint);

        var second = AutomationHost.TryStart(endpoint, () => null, log.Enqueue, out var refusal, -1);

        second.Should().BeNull();
        refusal.Should().Be($"Automation for session '{endpoint.Session}' didn't start: another process already serves that session.");
        log.Should().Contain(refusal!);
        await using var client = await OpenAsync(endpoint);
        (await AskAsync(client, AutomationPreamble.PreambleKind.Health, endpoint.Session)).Should().NotBeNull(
            "the first claim keeps serving");
    }

    [Fact]
    public async Task A_connection_from_the_IDEs_own_process_is_closed_without_a_reply()
    {
        var endpoint = Endpoint(NewSession());
        Start(endpoint, new EchoHandler(), refuseThisProcess: true);
        await using var client = await OpenAsync(endpoint);

        (await AskAsync(client, AutomationPreamble.PreambleKind.Connect, endpoint.Session)).Should().BeNull();
        log.Should().Contain($"Automation for session '{endpoint.Session}' refused a connection from the IDE's own process.");
    }

    [Fact(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    public async Task A_peer_running_as_another_user_is_closed_without_a_reply()
    {
        if (OperatingSystem.IsWindows())
            return;
        // A host that serves only another user stands in for this test process connecting as a stranger, which a single
        // account can't do: the peer's UID, read from the socket, doesn't match.
        var endpoint = Endpoint(NewSession());
        var handler = new EchoHandler();
        var host = AutomationHost.TryStart(endpoint, () => handler, log.Enqueue, out var refusal, -1,
                       ownUserId: UnixPeer.EffectiveUserId() + 1)
                   ?? throw new InvalidOperationException(refusal);
        hosts.Add(host);
        await using var client = await OpenAsync(endpoint);

        (await AskAsync(client, AutomationPreamble.PreambleKind.Connect, endpoint.Session)).Should().BeNull();
        host.ConnectionsServed.Should().Be(0);
        log.Should().Contain($"Automation for session '{endpoint.Session}' refused a connection from another user, or one whose user it couldn't read.");
    }

    [Fact]
    public async Task A_client_stalled_mid_preamble_delays_no_other_and_is_closed_after_the_timeout()
    {
        var endpoint = Endpoint(NewSession());
        Start(endpoint);
        await using var stalled = await OpenAsync(endpoint);
        await stalled.WriteAsync("{\"protocol\":\"hexide-"u8.ToArray(), Cancellation);
        await stalled.FlushAsync(Cancellation);

        var clock = Stopwatch.StartNew();
        await using (var second = await OpenAsync(endpoint))
            (await AskAsync(second, AutomationPreamble.PreambleKind.Health, endpoint.Session)).Should().NotBeNull();
        clock.Elapsed.Should().BeLessThan(AutomationPreamble.Timeout, "the second client didn't wait for the first");

        (await ClosedWithinAsync(stalled, AutomationPreamble.Timeout + TimeSpan.FromSeconds(5))).Should().BeTrue();
        log.Should().Contain($"Automation for session '{endpoint.Session}' closed a connection that didn't open with an automation preamble.");
    }

    [Fact]
    public async Task A_first_line_that_isnt_a_preamble_is_closed_without_a_reply()
    {
        var endpoint = Endpoint(NewSession());
        Start(endpoint, new EchoHandler());
        await using var client = await OpenAsync(endpoint);

        await client.WriteAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}\n"u8.ToArray(), Cancellation);
        await client.FlushAsync(Cancellation);

        (await ClosedWithinAsync(client, TimeSpan.FromSeconds(5))).Should().BeTrue();
    }

    [Fact]
    public async Task A_request_for_another_session_is_refused_naming_this_one()
    {
        var endpoint = Endpoint(NewSession());
        Start(endpoint, new EchoHandler());
        await using var client = await OpenAsync(endpoint);

        var reply = await AskAsync(client, AutomationPreamble.PreambleKind.Connect, "other-session");

        reply!.Serving.Should().BeFalse();
        reply.Refusal.Should().Be($"This IDE serves automation session '{endpoint.Session}', not 'other-session'.");
    }

    [Fact]
    public async Task Stop_closes_the_connections_it_handed_over_whatever_the_handler_does()
    {
        var endpoint = Endpoint(NewSession());
        var host = Start(endpoint, new StubbornHandler());
        await using var client = await OpenAsync(endpoint);
        (await AskAsync(client, AutomationPreamble.PreambleKind.Connect, endpoint.Session))!.Serving.Should().BeTrue();

        await host.DisposeAsync();

        (await ClosedWithinAsync(client, TimeSpan.FromSeconds(10))).Should().BeTrue();
        log.Should().Contain($"Automation stopped for session '{endpoint.Session}'.");
    }

    [Fact]
    public async Task After_Stop_the_session_can_be_claimed_again()
    {
        var endpoint = Endpoint(NewSession());
        await Start(endpoint).DisposeAsync();

        var again = Start(endpoint);

        again.Session.Should().Be(endpoint.Session);
    }

    [Fact]
    public async Task Logs_name_the_session_and_never_the_pipe_or_socket()
    {
        var endpoint = Endpoint(NewSession());
        var host = Start(endpoint, new EchoHandler(), refuseThisProcess: true);
        AutomationHost.TryStart(endpoint, () => null, log.Enqueue, out _, -1).Should().BeNull();
        await using (var client = await OpenAsync(endpoint))
            await AskAsync(client, AutomationPreamble.PreambleKind.Health, endpoint.Session);
        await host.DisposeAsync();

        log.Should().HaveCountGreaterThan(2).And.AllSatisfy(line =>
        {
            line.Should().Contain($"'{endpoint.Session}'");
            line.Should().NotContain(Path.GetFileName(endpoint.Address));
            line.Should().NotContain(directory);
        });
    }

    [Fact(Skip = "Windows named pipes only", SkipUnless = nameof(IsWindows))]
    public void The_Windows_pipe_carries_a_mandatory_label_at_this_process_integrity_level()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var pipe = WindowsAutomationPipe.Claim(Endpoint(NewSession()).Address, out var taken)!;
        try
        {
            taken.Should().BeFalse();
            var level = WindowsAutomationPipe.IntegritySid() switch
            {
                "S-1-16-4096" => "LW",
                "S-1-16-8192" => "ME",
                "S-1-16-12288" => "HI",
                "S-1-16-16384" => "SI",
                var other => other,
            };

            // Windows adds AI, SE_SACL_AUTO_INHERITED, to the SACL it reports back.
            pipe.Label().Should().MatchRegex($@"^S:(AI)?\(ML;;NWNR;;;{level}\)$");
        }
        finally
        {
            pipe.Dispose();
        }
    }

    [Fact(Skip = "Windows named pipes only", SkipUnless = nameof(IsWindows))]
    public async Task A_client_through_the_SMB_redirector_is_refused()
    {
        var endpoint = Endpoint(NewSession());
        Start(endpoint);

        var remote = new NamedPipeClientStream("127.0.0.1", endpoint.Address, PipeDirection.InOut);
        var connecting = () => remote.ConnectAsync(5000, Cancellation);

        await connecting.Should().ThrowAsync<UnauthorizedAccessException>(
            "PIPE_REJECT_REMOTE_CLIENTS refuses \\\\127.0.0.1\\pipe\\ as it would another machine");
        await remote.DisposeAsync();
        await using var local = await OpenAsync(endpoint);
        (await AskAsync(local, AutomationPreamble.PreambleKind.Health, endpoint.Session)).Should().NotBeNull("a local client is let in");
    }

    [Fact(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    public void The_socket_is_0600_in_a_0700_directory_with_a_0600_lock_beside_it()
    {
        if (OperatingSystem.IsWindows())
            return;
        var endpoint = Endpoint(NewSession());
        Start(endpoint);

        File.GetUnixFileMode(directory).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(endpoint.Address).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.GetUnixFileMode(endpoint.Address + ".lock").Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Fact(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    public async Task A_stale_socket_with_no_holder_is_replaced()
    {
        if (OperatingSystem.IsWindows())
            return;
        var endpoint = Endpoint(NewSession());
        UnixAutomationSocket.EnsurePrivateDirectory(directory).Should().BeTrue();
        LeaveStaleSocket(endpoint.Address);

        Start(endpoint);

        await using var client = await OpenAsync(endpoint);
        (await AskAsync(client, AutomationPreamble.PreambleKind.Health, endpoint.Session)).Should().NotBeNull();
    }

    [Fact(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    public async Task A_holder_killed_with_SIGKILL_leaves_the_session_free_to_claim()
    {
        if (OperatingSystem.IsWindows())
            return;
        var endpoint = Endpoint(NewSession());
        UnixAutomationSocket.EnsurePrivateDirectory(directory).Should().BeTrue();
        LeaveStaleSocket(endpoint.Address);
        // Perl's flock is flock(2), the lock .NET takes for FileShare.None, and Perl ships on Linux and macOS alike, where
        // Linux's flock command doesn't.
        const string HoldTheLock = "use Fcntl qw(:flock); open(my $f, '>>', $ARGV[0]) or die $!; flock($f, LOCK_EX) or die $!; sleep 60";
        using var holder = Process.Start(new ProcessStartInfo("perl", ["-e", HoldTheLock, endpoint.Address + ".lock"])
            { UseShellExecute = false })!;
        var held = Stopwatch.StartNew();
        while (AutomationHost.TryStart(endpoint, () => null, log.Enqueue, out _, -1) is { } early)
        {
            await early.DisposeAsync();
            held.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "Perl should have taken the lock by now");
            await Task.Delay(50, Cancellation);
        }

        holder.Kill(entireProcessTree: true); // SIGKILL
        await holder.WaitForExitAsync(Cancellation);

        Start(endpoint);
        await using var client = await OpenAsync(endpoint);
        (await AskAsync(client, AutomationPreamble.PreambleKind.Health, endpoint.Session)).Should().NotBeNull();
    }

    [Theory(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    [InlineData("")]
    [InlineData(".lock")]
    public void A_symbolic_link_at_the_socket_or_lock_path_is_refused_and_left_alone(string suffix)
    {
        if (OperatingSystem.IsWindows())
            return;
        var endpoint = Endpoint(NewSession());
        UnixAutomationSocket.EnsurePrivateDirectory(directory).Should().BeTrue();
        var target = Path.Combine(directory, "target");
        File.WriteAllText(target, "keep");
        File.CreateSymbolicLink(endpoint.Address + suffix, target);

        AutomationHost.TryStart(endpoint, () => null, log.Enqueue, out var refusal, -1).Should().BeNull();

        refusal.Should().Contain($"session '{endpoint.Session}'").And.Contain("something other than this user's socket");
        UnixPeer.Status(endpoint.Address + suffix)!.Value.Kind.Should().Be(UnixPeer.FileKind.SymbolicLink);
        File.ReadAllText(target).Should().Be("keep");
    }

    [Fact(Skip = "Needs a 0700 directory another user owns, as root's home is on Linux", SkipUnless = nameof(HasForeignPrivateDirectory))]
    public void A_socket_directory_another_user_owns_is_refused_even_with_mode_0700()
    {
        if (OperatingSystem.IsWindows())
            return;
        // Only the owner check can refuse it: the mode is right, the owner isn't this user.
        UnixAutomationSocket.EnsurePrivateDirectory(ForeignPrivateDirectory!).Should().BeFalse();
        UnixPeer.Status(ForeignPrivateDirectory!)!.Value.Kind.Should().Be(UnixPeer.FileKind.Directory, "the directory is left alone");
    }

    /// <summary>
    /// A directory of mode 0700 that another user owns, which a test can't make without root: root's home on Linux. On macOS
    /// <c>/var/root</c> is 0750, so there's none and the test above skips.
    /// </summary>
    public static string? ForeignPrivateDirectory =>
        !OperatingSystem.IsWindows() && UnixPeer.EffectiveUserId() != 0
        && UnixPeer.Status("/root") is { Kind: UnixPeer.FileKind.Directory, Permissions: 0x1C0 } root && root.UserId != UnixPeer.EffectiveUserId()
            ? "/root"
            : null;

    public static bool HasForeignPrivateDirectory => ForeignPrivateDirectory is not null;

    [Fact(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    public void A_socket_directory_that_isnt_private_is_refused_not_repaired()
    {
        if (OperatingSystem.IsWindows())
            return;
        Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                                             | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                                        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        var endpoint = Endpoint(NewSession());

        AutomationHost.TryStart(endpoint, () => null, log.Enqueue, out var refusal, -1).Should().BeNull();

        refusal.Should().Contain("isn't private to this user");
        File.GetUnixFileMode(directory).Should().HaveFlag(UnixFileMode.GroupRead, "the directory is left as it was");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var host in hosts)
            await host.DisposeAsync();
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }

    /// <summary>Echoes each line back until the client goes.</summary>
    internal sealed class EchoHandler : IAutomationConnectionHandler
    {
        public async Task ServeAsync(Stream connection, CancellationToken stop)
        {
            while (await AutomationPreamble.ReadLineAsync(connection, stop, maxBytes: 65536, timeout: TimeSpan.FromMinutes(1)) is { } line)
            {
                await connection.WriteAsync((byte[])[.. line, (byte)'\n'], stop);
                await connection.FlushAsync(stop);
            }
        }
    }

    /// <summary>Never finishes and ignores Stop, as a hung add-in might.</summary>
    private sealed class StubbornHandler : IAutomationConnectionHandler
    {
        public Task ServeAsync(Stream connection, CancellationToken stop) => Task.Delay(Timeout.Infinite, CancellationToken.None);
    }
}
