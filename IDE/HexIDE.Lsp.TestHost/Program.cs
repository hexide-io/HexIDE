using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using HexIDE.Lsp;
using Microsoft.Extensions.Logging.Abstractions;
using StreamJsonRpc;

namespace HexIDE.Lsp.TestHost;

// Separate owner and server processes let the test kill the owner without running any disposal code.
public static class Program
{
    public static async Task Main(string[] args)
    {
        if (args[0] == "recording-server")
        {
            await RecordingServerAsync(args[1], args.Length > 2 && args[2] == "unanswered",
                args.Length > 2 && args[2] == "documents");
            return;
        }
        if (args[0] == "dispose-server")
        {
            Stream input = Console.OpenStandardInput();
            if (args.Length > 2)
            {
                var pipe = new NamedPipeClientStream(".", args[2], PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync();
                input = pipe;
            }
            Console.Error.WriteLine("dispose-ready");
            await input.CopyToAsync(Stream.Null);
            if (args[1] == "hang") await Task.Delay(TimeSpan.FromMinutes(1));
            Environment.Exit(37);
            return;
        }
        if (args[0] == "exit")
        {
            Environment.Exit(int.Parse(args[1]));
            return;
        }
        if (args[0] == "echo")
        {
            await Console.OpenStandardInput().CopyToAsync(Console.OpenStandardOutput());
            return;
        }
        if (args[0] == "launch-probe")
        {
            // LaunchConfigurationTests: what a configured launch handed this process, written where the test reads it,
            // all at once, so the test never reads half of it.
            var output = Environment.GetEnvironmentVariable("HEXIDE_LAUNCH_OUTPUT")!;
            string[] received =
            [
                Environment.GetEnvironmentVariable("HEXIDE_LAUNCH_PROBE") ?? "",
                Environment.GetEnvironmentVariable("PATH") ?? "",
                .. args.Skip(1).Select(argument => "[" + argument + "]"),
            ];
            await File.WriteAllLinesAsync(output + ".tmp", received);
            File.Move(output + ".tmp", output);
            return;
        }
        if (args[0] == "start")
        {
            // ToolStartTests: starts a server by the name it's given, as HexIDE does from whatever folder it's in, and says
            // why it couldn't. A test can't do this itself: a process has one current folder, and the tests share theirs.
            var launch = new NamedPipeLaunch(args[2], "");
            await using ILspTransport starts = args[1] switch
            {
                "stdio" => new StdioProcessLspTransport(new LspServerInfo(args[2], "", ""), NullLogger<StdioProcessLspTransport>.Instance),
                "pipe" => new NamedPipeLspTransport($"hexide-{Guid.NewGuid():N}"[..19], NamedPipeRole.Connect,
                    NullLogger<NamedPipeLspTransport>.Instance, launch, connectTimeout: TimeSpan.FromSeconds(3)),
                _ => new TcpLspTransport("tcp://127.0.0.1:0", TcpRole.Listen, NullLogger<TcpLspTransport>.Instance, launch,
                    connectTimeout: TimeSpan.FromSeconds(3)),
            };
            await starts.ConnectAsync(new SystemTextJsonFormatter());
            Console.WriteLine(starts.LastFailure ?? "started");
            return;
        }
        if (args[0] == "websocket")
        {
            // LocalServerProxyTests: dials an address with the proxy its environment names. .NET reads that once in a process.
            await using var dials = new WebSocketLspTransport(args[1], NullLogger<WebSocketLspTransport>.Instance);
            await dials.ConnectAsync(new SystemTextJsonFormatter());
            Console.WriteLine(dials.LastFailure ?? "connected");
            return;
        }
        if (args[0] == "teardown-probe")
        {
            // NamedPipeShutdownTests: a server still bringing up. It says it is running, waits for the test to start
            // teardown, and exits that many milliseconds later, leaving a marker only if nothing killed it first.
            // NamedPipeProcessNoticeTests also gives it an exit code to report.
            await File.WriteAllTextAsync(args[1], "ready");
            while (!File.Exists(args[2])) await Task.Delay(20);
            await Task.Delay(int.Parse(args[4]));
            await File.WriteAllTextAsync(args[3] + ".tmp", "done");
            File.Move(args[3] + ".tmp", args[3]);
            Environment.ExitCode = args.Length > 5 ? int.Parse(args[5]) : 0;
            return;
        }
        if (args[0] == "clean-server")
        {
            using var child = Process.Start(StartInfo(args[1], args[2]))!;
            while (!File.Exists(args[2])) await Task.Delay(20);
            Console.WriteLine(child.Id);
            await Console.In.ReadLineAsync();
            Environment.Exit(37);
            return;
        }
        using var termination = (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            && args[0] is "server" or "child"
            ? PosixSignalRegistration.Create(PosixSignal.SIGTERM, context => context.Cancel = true)
            : null;
        if (args[0] is "child" or "terminable-child")
        {
            if (args.Length > 1) await File.WriteAllTextAsync(args[1], "ready");
            await Task.Delay(TimeSpan.FromMinutes(1));
            return;
        }

        if (args[0] == "server")
        {
            // Wait for the test before spawning, so the descendant is created after job assignment.
            while (!File.Exists(args[2])) await Task.Delay(20);
            using var child = Process.Start(StartInfo("child"))!;
            await File.WriteAllTextAsync(args[1] + ".tmp", $"{Environment.ProcessId} {child.Id}");
            File.Move(args[1] + ".tmp", args[1]);
            if (args.Length > 3)
            {
                using var pipe = new NamedPipeClientStream(".", args[3], PipeDirection.InOut);
                await pipe.ConnectAsync();
                await Task.Delay(TimeSpan.FromMinutes(1));
            }
            else await Task.Delay(TimeSpan.FromMinutes(1));
            return;
        }

        var server = StartInfo("server", args[1], args[2]);
        ILspTransport transport;
        if (args[0] == "pipe")
        {
            var pipeName = $"h406-{Guid.NewGuid():N}"[..19];
            server.ArgumentList.Add(pipeName);
            transport = new NamedPipeLspTransport(pipeName, NamedPipeRole.Listen,
                NullLogger<NamedPipeLspTransport>.Instance,
                new NamedPipeLaunch(server.FileName, "", ArgumentList: server.ArgumentList.ToArray()));
        }
        else transport = new StdioProcessLspTransport(
            new LspServerInfo(server.FileName, "", "") { ArgumentList = server.ArgumentList.ToArray() },
            NullLogger<StdioProcessLspTransport>.Instance);

        var connecting = transport.ConnectAsync(new SystemTextJsonFormatter());
        // Pipe startup waits for the server; stdio returns after starting and assigning it.
        // Either way the server waits for this gate before creating its own child.
        if (args[0] != "pipe") await connecting;
        await File.WriteAllTextAsync(args[2], "start");
        await connecting;
        while (!File.Exists(args[1])) await Task.Delay(20);
        Console.WriteLine("ready");
        await Task.Delay(TimeSpan.FromMinutes(1));
        GC.KeepAlive(transport);
    }

    // "documents" advertises full text sync and answers each didOpen and didChange with one diagnostic, so a live check
    // can see a restarted server given the open documents and the editor showing its diagnostics again (#4646).
    private static async Task RecordingServerAsync(string file, bool unanswered, bool documents = false)
    {
        var input = Console.OpenStandardInput();
        var output = Console.OpenStandardOutput();
        while (true)
        {
            var header = new StringBuilder();
            var one = new byte[1];
            while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                if (await input.ReadAsync(one) == 0) return;
                header.Append((char)one[0]);
            }
            var length = int.Parse(header.ToString().Split("\r\n")[0].Split(':')[1]);
            var body = new byte[length];
            await input.ReadExactlyAsync(body);
            using var message = JsonDocument.Parse(body);
            var root = message.RootElement;
            if (!root.TryGetProperty("method", out var methodElement)) continue;
            var method = methodElement.GetString();
            await File.AppendAllTextAsync(file, method + Environment.NewLine);
            if (method == "exit") return;
            if (documents && method is "textDocument/didOpen" or "textDocument/didChange")
            {
                var uri = root.GetProperty("params").GetProperty("textDocument").GetProperty("uri").GetString();
                var note = JsonSerializer.Serialize(new
                {
                    jsonrpc = "2.0",
                    method = "textDocument/publishDiagnostics",
                    @params = new
                    {
                        uri,
                        diagnostics = new[]
                        {
                            new
                            {
                                range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 1 } },
                                severity = 2, source = "stand-in", message = $"Stand-in diagnostic (#4646), process {Environment.ProcessId}"
                            }
                        }
                    }
                });
                var bytes = Encoding.UTF8.GetBytes(note);
                await output.WriteAsync(Encoding.ASCII.GetBytes($"Content-Length: {bytes.Length}\r\n\r\n"));
                await output.WriteAsync(bytes);
                await output.FlushAsync();
            }
            if (!root.TryGetProperty("id", out var id) || (method == "shutdown" && unanswered)) continue;
            // Delay the reply so a fire-and-forget exit reliably loses the graceful handshake.
            if (method == "shutdown") await Task.Delay(150);
            var result = method != "initialize" ? "null"
                : documents ? "{\"capabilities\":{\"textDocumentSync\":1}}" : "{\"capabilities\":{}}";
            var reply = Encoding.UTF8.GetBytes($"{{\"jsonrpc\":\"2.0\",\"id\":{id.GetRawText()},\"result\":{result}}}");
            await output.WriteAsync(Encoding.ASCII.GetBytes($"Content-Length: {reply.Length}\r\n\r\n"));
            await output.WriteAsync(reply);
            await output.FlushAsync();
        }
    }

    private static ProcessStartInfo StartInfo(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(typeof(Program).Assembly.Location);
        foreach (var argument in args) start.ArgumentList.Add(argument);
        return start;
    }
}
