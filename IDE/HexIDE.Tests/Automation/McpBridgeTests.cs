using System.Diagnostics;
using System.IO.Pipelines;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;
using HexIDE.Automation;
using HexIDE.Automation.Pipe;
using HexIDE.McpBridge;

namespace HexIDE.Tests.Automation;

/// <summary>
/// <c>HexIDE.McpBridge</c> (#6843): the relay a client launches, against a real host on a real pipe or socket. The IDE's
/// side here is a minimal MCP responder, so these pin the bridge's behaviour, not the automation tools'.
/// </summary>
public sealed class McpBridgeTests : IAsyncDisposable
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    private readonly List<AutomationHost> hosts = [];
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-bridge-" + Guid.NewGuid().ToString("N")[..8]);
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private (AutomationEndpoint Host, AutomationEndpoint Bridge) Endpoints(string session) =>
        (AutomationEndpoint.For(session, out _, directory)!, AutomationEndpoint.For(session, out _, directory)!);

    private readonly List<string> defaultLocks = [];

    /// <summary>An endpoint in the product's own socket directory, whose lock file is removed afterwards.</summary>
    private AutomationEndpoint DefaultEndpoint(string session)
    {
        var endpoint = AutomationEndpoint.For(session, out var refusal) ?? throw new InvalidOperationException(refusal);
        if (endpoint.Directory is not null)
            defaultLocks.Add(endpoint.Address + ".lock");
        return endpoint;
    }

    private AutomationHost Start(AutomationEndpoint endpoint, IAutomationConnectionHandler? handler)
    {
        var host = AutomationHost.TryStart(endpoint, () => handler, _ => { }, out var refusal, -1)
                   ?? throw new InvalidOperationException(refusal);
        hosts.Add(host);
        return host;
    }

    [Fact]
    public async Task With_no_IDE_initialize_is_answered_and_a_tool_call_says_the_session_isnt_running()
    {
        await using var client = new Client(_ => Task.FromResult<ConnectOutcome>(new ConnectOutcome.Absent()), "nobody", TimeSpan.FromSeconds(1));

        var initialized = await client.CallAsync("initialize", new JsonObject { ["protocolVersion"] = "2025-06-18", ["capabilities"] = new JsonObject() });
        var tools = await client.CallAsync("tools/list");
        var call = await client.CallAsync("tools/call", new JsonObject { ["name"] = "probe", ["arguments"] = new JsonObject() });

        initialized["result"]!["capabilities"]!["tools"]!["listChanged"]!.GetValue<bool>().Should().BeTrue();
        tools["result"]!["tools"]!.AsArray().Should().BeEmpty();
        call["result"]!["isError"]!.GetValue<bool>().Should().BeTrue();
        call["result"]!["content"]![0]!["text"]!.GetValue<string>().Should()
            .Be("HexIDE isn't running for automation session 'nobody': nothing answered within 1 s. Start the IDE with automation on, then retry.");
    }

    [Fact]
    public async Task A_refusal_is_what_the_tool_call_says()
    {
        await using var client = new Client(_ => Task.FromResult<ConnectOutcome>(new ConnectOutcome.Refused("Refused to connect: not yours.")),
            "taken", TimeSpan.FromSeconds(1));
        await client.CallAsync("initialize", new JsonObject());
        await Task.Delay(TimeSpan.FromSeconds(1.5), Cancellation);

        var call = await client.CallAsync("tools/call", new JsonObject { ["name"] = "probe" });

        call["result"]!["content"]![0]!["text"]!.GetValue<string>().Should().Be("Refused to connect: not yours.");
    }

    [Fact]
    public async Task Reaching_an_IDE_replays_initialize_announces_its_tools_and_relays_calls()
    {
        var (hostEndpoint, bridgeEndpoint) = Endpoints(AutomationHostTests.NewSession());
        var ide = new McpResponder();
        Start(hostEndpoint, ide);
        await using var client = new Client(c => Connector.ConnectAsync(bridgeEndpoint, AutomationPreamble.PreambleKind.Connect, c), bridgeEndpoint.Session,
            TimeSpan.FromSeconds(10));

        await client.CallAsync("initialize", new JsonObject { ["protocolVersion"] = "2025-06-18", ["clientInfo"] = new JsonObject { ["name"] = "test" } });
        var announced = await client.NextNotificationAsync();
        var tools = await client.CallAsync("tools/list");
        var call = await client.CallAsync("tools/call", new JsonObject { ["name"] = "probe", ["arguments"] = new JsonObject() });

        announced.Should().Be("notifications/tools/list_changed");
        ide.ReplayedClientName.Should().Be("test", "the client's own initialize reached the IDE");
        tools["result"]!["tools"]![0]!["name"]!.GetValue<string>().Should().Be("probe");
        call["result"]!["content"]![0]!["text"]!.GetValue<string>().Should().Be("probe answered");
    }

    [Fact]
    public async Task An_IDE_that_closes_mid_call_is_reported_as_such_and_the_client_stays_connected()
    {
        var (hostEndpoint, bridgeEndpoint) = Endpoints(AutomationHostTests.NewSession());
        Start(hostEndpoint, new McpResponder { CloseOnCall = true });
        await using var client = new Client(c => Connector.ConnectAsync(bridgeEndpoint, AutomationPreamble.PreambleKind.Connect, c), bridgeEndpoint.Session,
            TimeSpan.FromSeconds(10));
        await client.CallAsync("initialize", new JsonObject());
        await client.NextNotificationAsync();

        var call = await client.CallAsync("tools/call", new JsonObject { ["name"] = "probe" });
        var ping = await client.CallAsync("ping");

        call["result"]!["isError"]!.GetValue<bool>().Should().BeTrue();
        call["result"]!["content"]![0]!["text"]!.GetValue<string>().Should().StartWith(
            $"HexIDE closed the connection for automation session '{bridgeEndpoint.Session}' while 'tools/call' was running");
        ping["result"].Should().NotBeNull("the client's own connection to the bridge is untouched");
    }

    [Fact]
    public async Task The_connector_says_when_the_IDE_has_no_automation_addin()
    {
        var (hostEndpoint, bridgeEndpoint) = Endpoints(AutomationHostTests.NewSession());
        Start(hostEndpoint, handler: null);

        var outcome = await Connector.ConnectAsync(bridgeEndpoint, AutomationPreamble.PreambleKind.Connect, Cancellation);

        outcome.Should().BeOfType<ConnectOutcome.Refused>().Which.Message.Should()
            .Be("The automation add-in isn't installed or isn't serving in this IDE.");
    }

    public static bool IsUnix => !OperatingSystem.IsWindows();

    public static bool IsUnixNotRoot => !OperatingSystem.IsWindows() && UnixPeer.EffectiveUserId() != 0;

    private static string RefusedByOwner(AutomationEndpoint endpoint) =>
        $"Refused to connect to automation session '{endpoint.Session}': its pipe belongs to another user account";

    // "Permission denied" on connect means the pipe is somebody else's, and the bridge must say so. Under WSL a squatter's
    // socket at .NET's default mode was reported as "not running" (design §2), which is the ambiguity these rows close.

    [Fact(Skip = "Windows named pipes only", SkipUnless = nameof(IsWindows))]
    public async Task A_pipe_whose_descriptor_leaves_this_user_out_is_a_refusal_not_an_absent_IDE()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var (_, bridgeEndpoint) = Endpoints(AutomationHostTests.NewSession());
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        await using var squatter = NamedPipeServerStreamAcl.Create(bridgeEndpoint.Address, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous, 0, 0, security);

        var outcome = await Connector.ConnectAsync(bridgeEndpoint, AutomationPreamble.PreambleKind.Connect, Cancellation);

        outcome.Should().BeOfType<ConnectOutcome.Refused>().Which.Message.Should().StartWith(RefusedByOwner(bridgeEndpoint));
    }

    [Fact(Skip = "Windows named pipes; needs an elevated test process to give the pipe another owner",
        SkipUnless = nameof(IsElevatedWindows))]
    public async Task A_pipe_another_account_owns_is_a_refusal_even_though_it_would_let_this_user_in()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var (_, bridgeEndpoint) = Endpoints(AutomationHostTests.NewSession());
        // A squatter's pipe: anyone may open it, but its owner isn't this token's default owner, the SID the current-user
        // check compares. An elevated token may name either its user or Administrators as an owner, and its default is one
        // of the two, so the other stands in for another account.
        using var identity = WindowsIdentity.GetCurrent();
        var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var security = new PipeSecurity();
        security.SetOwner(identity.Owner == administrators ? identity.User! : administrators);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        await using var squatter = NamedPipeServerStreamAcl.Create(bridgeEndpoint.Address, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous, 0, 0, security);

        var outcome = await Connector.ConnectAsync(bridgeEndpoint, AutomationPreamble.PreambleKind.Connect, Cancellation);

        outcome.Should().BeOfType<ConnectOutcome.Refused>().Which.Message.Should().StartWith(RefusedByOwner(bridgeEndpoint));
    }

    [Fact(Skip = "Windows named pipes only", SkipUnless = nameof(IsWindows))]
    public async Task A_pipe_that_never_reads_the_preamble_is_a_refusal_within_the_preamble_timeout()
    {
        if (!OperatingSystem.IsWindows())
            return;
        // No buffer, and nothing ever reads: the preamble's write can't complete. Before the handshake was bounded, this
        // hung a CI run for 40 minutes.
        var (_, bridgeEndpoint) = Endpoints(AutomationHostTests.NewSession());
        await using var silent = new NamedPipeServerStream(bridgeEndpoint.Address, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly, 0, 0);
        var clock = Stopwatch.StartNew();

        var outcome = await Connector.ConnectAsync(bridgeEndpoint, AutomationPreamble.PreambleKind.Connect, Cancellation);

        outcome.Should().BeOfType<ConnectOutcome.Refused>().Which.Message.Should()
            .StartWith($"Something holds automation session '{bridgeEndpoint.Session}' but didn't answer");
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    public async Task A_socket_that_never_answers_the_preamble_is_a_refusal_within_the_preamble_timeout()
    {
        if (OperatingSystem.IsWindows())
            return;
        var (_, bridgeEndpoint) = Endpoints(AutomationHostTests.NewSession());
        Directory.CreateDirectory(directory);
        using var silent = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        silent.Bind(new UnixDomainSocketEndPoint(bridgeEndpoint.Address));
        silent.Listen();
        var clock = Stopwatch.StartNew();

        var outcome = await Connector.ConnectAsync(bridgeEndpoint, AutomationPreamble.PreambleKind.Connect, Cancellation);

        outcome.Should().BeOfType<ConnectOutcome.Refused>().Which.Message.Should()
            .StartWith($"Something holds automation session '{bridgeEndpoint.Session}' but didn't answer");
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    public async Task A_socket_served_as_another_user_is_a_refusal_and_never_reaches_the_preamble()
    {
        if (OperatingSystem.IsWindows())
            return;
        // The bridge expecting another user stands in for a squatter's socket: the peer it finds runs as someone else.
        var (hostEndpoint, bridgeEndpoint) = Endpoints(AutomationHostTests.NewSession());
        var host = Start(hostEndpoint, handler: null);

        var outcome = await Connector.ConnectAsync(bridgeEndpoint, AutomationPreamble.PreambleKind.Health, Cancellation,
            expectedUserId: UnixPeer.EffectiveUserId() + 1);

        outcome.Should().BeOfType<ConnectOutcome.Refused>().Which.Message.Should().StartWith(RefusedByOwner(bridgeEndpoint));
        host.ConnectionsServed.Should().Be(0);
    }

    [Fact(Skip = "Unix sockets, as a user other than root", SkipUnless = nameof(IsUnixNotRoot))]
    public async Task A_socket_this_user_cant_open_is_a_refusal_not_an_absent_IDE()
    {
        if (OperatingSystem.IsWindows())
            return;
        var (_, bridgeEndpoint) = Endpoints(AutomationHostTests.NewSession());
        Directory.CreateDirectory(directory);
        using var squatter = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        squatter.Bind(new UnixDomainSocketEndPoint(bridgeEndpoint.Address));
        squatter.Listen();
        File.SetUnixFileMode(bridgeEndpoint.Address, UnixFileMode.None);

        var outcome = await Connector.ConnectAsync(bridgeEndpoint, AutomationPreamble.PreambleKind.Connect, Cancellation);

        outcome.Should().BeOfType<ConnectOutcome.Refused>().Which.Message.Should().StartWith(RefusedByOwner(bridgeEndpoint));
    }

    [Fact]
    public async Task Health_from_the_bridge_executable_names_the_IDE_or_says_none_answered()
    {
        // The executable finds the socket where the product puts it, so this host uses the default directory too.
        var hostEndpoint = DefaultEndpoint(AutomationHostTests.NewSession());
        Start(hostEndpoint, handler: null);

        var (served, output, _) = await RunBridgeAsync("--health", "--session", hostEndpoint.Session);
        var (absent, _, error) = await RunBridgeAsync("--health", "--session", AutomationHostTests.NewSession());

        served.Should().Be(0);
        output.Trim().Should().Be($"pid={Environment.ProcessId} session={hostEndpoint.Session} serving=no");
        absent.Should().Be(1);
        error.Should().Contain("HexIDE isn't running for automation session");
    }

    [Theory]
    [InlineData("--wait", "0")]
    [InlineData("--wait", "61")]
    [InlineData("--frobnicate")]
    [InlineData("--session", "Bad Name")]
    public async Task The_bridge_refuses_a_command_line_it_cant_read_with_exit_2(params string[] args)
    {
        var (code, _, error) = await RunBridgeAsync(args);

        code.Should().Be(2);
        error.Should().NotBeEmpty();
    }

    [Fact(Skip = "Windows integrity levels; needs an elevated test process", SkipUnless = nameof(IsElevatedWindows))]
    public async Task A_medium_integrity_client_is_refused_by_an_elevated_IDE_and_an_elevated_one_connects()
    {
        var hostEndpoint = DefaultEndpoint(AutomationHostTests.NewSession());
        Start(hostEndpoint, handler: null);

        var (elevated, _, _) = await RunBridgeAsync("--health", "--session", hostEndpoint.Session);
        var (medium, output) = await RunBridgeAtMediumIntegrityAsync("--health", "--session", hostEndpoint.Session);

        elevated.Should().Be(0, "a client at the IDE's own integrity level connects");
        medium.Should().Be(1, $"the pipe's High label refuses a Medium client; it said: {output}");
        output.Should().Contain("Refused to connect to automation session");
    }

    public static bool IsElevatedWindows => OperatingSystem.IsWindows() && WindowsAutomationPipe.IntegritySid() == "S-1-16-12288";

    private static string BridgeExecutable =>
        Path.Join(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "HexIDE.McpBridge.exe" : "HexIDE.McpBridge");

    private static async Task<(int Code, string Output, string Error)> RunBridgeAsync(params string[] args)
    {
        using var process = Process.Start(new ProcessStartInfo(BridgeExecutable, args)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
        })!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(Cancellation);
        var error = process.StandardError.ReadToEndAsync(Cancellation);
        await process.WaitForExitAsync(Cancellation).WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
        return (process.ExitCode, await output, await error);
    }

    /// <summary>
    /// Runs the bridge in a process whose token carries the Medium integrity label, through Windows PowerShell, which every
    /// Windows has: a duplicate of this process's token, relabelled, given to CreateProcessWithTokenW. Its output goes to a
    /// file, since a process started that way gets no pipe from here.
    /// </summary>
    private async Task<(int Code, string Output)> RunBridgeAtMediumIntegrityAsync(params string[] args)
    {
        Directory.CreateDirectory(directory);
        var outFile = Path.Join(directory, "medium.txt");
        var script = Path.Join(directory, "medium.ps1");
        var command = $"\"{BridgeExecutable}\" {string.Join(' ', args.Select(a => $"\"{a}\""))}";
        await File.WriteAllTextAsync(script, MediumScript, Cancellation);
        using var powershell = Process.Start(new ProcessStartInfo("powershell.exe",
            ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-CommandLine", $"cmd.exe /c \"{command} > \"{outFile}\" 2>&1\""])
        {
            UseShellExecute = false, RedirectStandardOutput = true,
        })!;
        var code = (await powershell.StandardOutput.ReadToEndAsync(Cancellation)).Trim();
        await powershell.WaitForExitAsync(Cancellation);
        return (int.Parse(code.Split('\n')[^1].Trim(), System.Globalization.CultureInfo.InvariantCulture),
            File.Exists(outFile) ? await File.ReadAllTextAsync(outFile, Cancellation) : "");
    }

    private const string MediumScript = """
        param([string]$CommandLine)
        Add-Type -TypeDefinition @'
        using System;
        using System.Runtime.InteropServices;
        public static class Medium
        {
            [StructLayout(LayoutKind.Sequential)] struct Label { public IntPtr Sid; public uint Attributes; }
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct StartupInfo
            {
                public int cb; public string r, d, t; public int x, y, w, h, cx, cy, f, flags; public short show, r2; public IntPtr r3, i, o, e;
            }
            [StructLayout(LayoutKind.Sequential)] struct ProcessInformation { public IntPtr process, thread; public int pid, tid; }
            [DllImport("advapi32", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, uint a, out IntPtr t);
            [DllImport("advapi32", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr t, uint a, IntPtr s, int l, int k, out IntPtr d);
            [DllImport("advapi32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool ConvertStringSidToSid(string s, out IntPtr p);
            [DllImport("advapi32", SetLastError = true)] static extern bool SetTokenInformation(IntPtr t, int c, ref Label l, int n);
            [DllImport("advapi32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcessWithTokenW(IntPtr t, int f, string a, string c, int g, IntPtr e, string d, ref StartupInfo s, out ProcessInformation p);
            [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
            [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
            [DllImport("kernel32")] static extern bool GetExitCodeProcess(IntPtr h, out int c);
            public static int Run(string commandLine)
            {
                IntPtr token, copy, sid;
                if (!OpenProcessToken(GetCurrentProcess(), 0x2 | 0x8 | 0x80 | 0x1, out token)) return -1;
                if (!DuplicateTokenEx(token, 0x2000000, IntPtr.Zero, 2, 1, out copy)) return -2;
                if (!ConvertStringSidToSid("S-1-16-8192", out sid)) return -3;
                var label = new Label { Sid = sid, Attributes = 0x20 };
                if (!SetTokenInformation(copy, 25, ref label, Marshal.SizeOf(label) + 12)) return -4;
                var si = new StartupInfo { cb = Marshal.SizeOf(typeof(StartupInfo)) };
                ProcessInformation pi;
                if (!CreateProcessWithTokenW(copy, 0, null, commandLine, 0x08000000, IntPtr.Zero, null, ref si, out pi)) return -5;
                WaitForSingleObject(pi.process, 60000);
                int code; GetExitCodeProcess(pi.process, out code);
                return code;
            }
        }
        '@
        [Medium]::Run($CommandLine)
        """;

    public async ValueTask DisposeAsync()
    {
        foreach (var host in hosts)
            await host.DisposeAsync();
        foreach (var lockFile in defaultLocks)
            File.Delete(lockFile);
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }

    /// <summary>An MCP client on the bridge's stdio, in process.</summary>
    private sealed class Client : IAsyncDisposable
    {
        private readonly Pipe toBridge = new();
        private readonly Pipe fromBridge = new();
        private readonly StreamWriter writer;
        private readonly StreamReader reader;
        private readonly Task running;
        private readonly Queue<JsonObject> notifications = new();
        private int nextId;

        internal Client(Func<CancellationToken, Task<ConnectOutcome>> connect, string session, TimeSpan wait)
        {
            writer = new StreamWriter(toBridge.Writer.AsStream(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            reader = new StreamReader(fromBridge.Reader.AsStream(), new UTF8Encoding(false));
            var relay = new Relay(connect, new StreamReader(toBridge.Reader.AsStream(), new UTF8Encoding(false)), fromBridge.Writer.AsStream(),
                session, wait) { RetryInterval = TimeSpan.FromMilliseconds(100) };
            running = Task.Run(() => relay.RunAsync(CancellationToken.None));
        }

        internal async Task<JsonObject> CallAsync(string method, JsonObject? parameters = null)
        {
            var id = ++nextId;
            var request = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method };
            if (parameters is not null)
                request["params"] = parameters;
            await writer.WriteLineAsync(request.ToJsonString());
            while (true)
            {
                var message = await ReadAsync();
                if (message["id"] is { } got && got.GetValueKind() == System.Text.Json.JsonValueKind.Number && got.GetValue<int>() == id)
                    return message;
                if (message["method"] is not null)
                    notifications.Enqueue(message);
            }
        }

        internal async Task<string> NextNotificationAsync()
        {
            if (notifications.TryDequeue(out var queued))
                return queued["method"]!.GetValue<string>();
            while (true)
            {
                var message = await ReadAsync();
                if (message["method"] is { } method && message["id"] is null)
                    return method.GetValue<string>();
            }
        }

        private async Task<JsonObject> ReadAsync()
        {
            var line = await reader.ReadLineAsync(Cancellation).AsTask().WaitAsync(TimeSpan.FromSeconds(30), Cancellation)
                       ?? throw new EndOfStreamException("The bridge closed its output.");
            return JsonNode.Parse(line)!.AsObject();
        }

        public async ValueTask DisposeAsync()
        {
            await toBridge.Writer.CompleteAsync();
            await running.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    /// <summary>The IDE's side, cut down: answers initialize, lists one tool, and answers a call to it.</summary>
    private sealed class McpResponder : IAutomationConnectionHandler
    {
        internal bool CloseOnCall { get; init; }
        internal string? ReplayedClientName { get; private set; }

        public async Task ServeAsync(Stream connection, CancellationToken stop)
        {
            using var reader = new StreamReader(connection, new UTF8Encoding(false), leaveOpen: true);
            while (await reader.ReadLineAsync(stop) is { } line)
            {
                var message = JsonNode.Parse(line)!.AsObject();
                var id = message["id"]?.DeepClone();
                JsonNode? result = message["method"]?.GetValue<string>() switch
                {
                    "initialize" => Initialize(message),
                    "tools/list" => new JsonObject { ["tools"] = new JsonArray(new JsonObject { ["name"] = "probe", ["inputSchema"] = new JsonObject { ["type"] = "object" } }) },
                    "tools/call" when CloseOnCall => null,
                    "tools/call" => new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "probe answered" }) },
                    _ => new JsonObject(),
                };
                if (message["method"]?.GetValue<string>() == "tools/call" && CloseOnCall)
                {
                    connection.Dispose();
                    return;
                }
                if (id is null)
                    continue;
                var reply = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
                await connection.WriteAsync(Encoding.UTF8.GetBytes(reply.ToJsonString() + "\n"), stop);
                await connection.FlushAsync(stop);
            }
        }

        private JsonObject Initialize(JsonObject message)
        {
            ReplayedClientName = message["params"]?["clientInfo"]?["name"]?.GetValue<string>();
            return new JsonObject
            {
                ["protocolVersion"] = message["params"]?["protocolVersion"]?.DeepClone() ?? "2025-06-18",
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                ["serverInfo"] = new JsonObject { ["name"] = "responder", ["version"] = "0" },
            };
        }
    }
}
