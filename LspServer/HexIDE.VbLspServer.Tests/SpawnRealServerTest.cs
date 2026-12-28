// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors
// The seam CI never tests: spawn the REAL server process and drive it over REAL stdio (exactly as the
// IDE's StdioProcessLspTransport does), proving the exe boots, frames LSP correctly, and publishes
// diagnostics. Converts the packaging / ordering / cadence risks from silent to loud.

using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using StreamJsonRpc;

namespace HexIDE.VbLspServer.Tests;

public class SpawnRealServerTest
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Spawned_server_boots_over_stdio_and_publishes_a_diagnostic()
    {
        var (fileName, arguments) = ResolveServer();

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            }
        };
        process.ErrorDataReceived += static (_, _) => { }; // drain stderr so the child never blocks
        process.Start();
        process.BeginErrorReadLine();

        var diagTarget = new DiagTarget();
        var handler = new LspMessageHandler(
            process.StandardInput.BaseStream,
            process.StandardOutput.BaseStream,
            new SystemTextJsonFormatter());
        using var rpc = new JsonRpc(handler);
        rpc.AddLocalRpcTarget(diagTarget);
        rpc.StartListening();

        try
        {
            var init = await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { processId = (int?)null, rootUri = (string?)null, capabilities = new { } }, TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);

            // The only check that the SHIPPED binary advertises anything. The in-process smoke test asserts
            // the payload in detail; this one exists because the client resolves its server by probing the
            // output directory and four parents, so a stale exe left in one of them would be found and
            // would answer `capabilities: {}` — after which a capability-gating client goes silently dark.
            // A spot-check of the load-bearing entries is enough to tell a current binary from an old one.
            var caps = init.GetProperty("capabilities");
            caps.GetProperty("textDocumentSync").GetProperty("change").GetInt32().Should().Be(1);
            caps.GetProperty("hoverProvider").GetBoolean().Should().BeTrue();
            caps.GetProperty("experimental").GetProperty("vbBuiltinSymbols").GetBoolean().Should().BeTrue();

            await rpc.NotifyWithParameterObjectAsync("initialized", new { });

            // A module with a syntax error (the undeclared-var check is default-off in the live path);
            // '@@' is an invalid token, so the real server must publish a syntax diagnostic over stdio.
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new
            {
                textDocument = new
                {
                    uri = "vb6://module/Spawned",
                    languageId = "vb6",
                    version = 1,
                    text = "Sub Test()\n    @@\nEnd Sub\n",
                }
            });

            var pub = await diagTarget.Channel.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Timeout, TestContext.Current.CancellationToken);
            pub.GetProperty("uri").GetString().Should().Be("vb6://module/Spawned");
            pub.GetProperty("diagnostics").EnumerateArray().Should()
                .Contain(d => d.GetProperty("severity").GetInt32() == 1, "a syntax error is published");

            await rpc.InvokeWithParameterObjectAsync<object?>("shutdown", null, TestContext.Current.CancellationToken)
                .WaitAsync(Timeout, TestContext.Current.CancellationToken);
            await rpc.NotifyWithParameterObjectAsync("exit", null);
        }
        finally
        {
            rpc.Dispose();
            try { if (!process.WaitForExit(2000)) process.Kill(); } catch { /* already gone */ }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Clean_exit_ends_the_process_with_empty_stderr(bool closeInput)
    {
        await AssertExitAsync(clean: true, closeInput);
    }

    [Fact]
    public async Task Clean_exit_can_flush_input_after_rpc_disconnects()
    {
        await AssertExitAsync(clean: true, closeInput: false, flushAfterDisconnect: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exit_without_shutdown_ends_the_process_with_code_1(bool closeInput)
    {
        await AssertExitAsync(clean: false, closeInput, sendExit: true);
    }

    [Fact]
    public async Task Input_closed_without_exit_still_reports_the_read_fault()
    {
        await AssertExitAsync(clean: false, closeInput: true);
    }

    [Theory]
    [InlineData("brand-logs")]
    [InlineData("brand logs with spaces")]
    public async Task Log_root_argument_places_the_real_servers_log_under_the_hosts_root(string folder)
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-lsp-" + Guid.NewGuid().ToString("N"), folder);
        try
        {
            await AssertExitAsync(clean: true, closeInput: false, logRoot: directory);
            var logs = Directory.GetFiles(Path.Combine(directory, "lsp"), "lsp-*.log");
            logs.Should().ContainSingle();
            var contents = await File.ReadAllTextAsync(logs[0], TestContext.Current.CancellationToken);
            contents.Should().Contain("HexIDE VB6 LSP server (MIT shell) starting")
                .And.Contain("HexIDE VB6 LSP server exiting");
        }
        finally
        {
            if (Directory.Exists(Path.GetDirectoryName(directory)))
                Directory.Delete(Path.GetDirectoryName(directory)!, true);
        }
    }

    private static async Task AssertExitAsync(bool clean, bool closeInput, bool sendExit = false, string? logRoot = null,
        bool flushAfterDisconnect = false)
    {
        var (fileName, arguments) = ResolveServer();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            }
        };
        if (logRoot is not null)
        {
            process.StartInfo.Arguments += $" --log-root \"{logRoot}\"";
            process.StartInfo.Environment["XDG_DATA_HOME"] = Path.Combine(Path.GetDirectoryName(logRoot)!, "stock-data");
        }
        process.Start();
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        // The test owns stdin so JSON-RPC teardown cannot close it during the final wire write.
        using var input = process.StandardInput.BaseStream;
        using var rpc = new JsonRpc(new LspMessageHandler(
            new LeftOpen(input), process.StandardOutput.BaseStream, new SystemTextJsonFormatter()));
        rpc.StartListening();
        try
        {
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize",
                new { processId = (int?)null, rootUri = (string?)null, capabilities = new { } },
                TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);
            if (clean)
            {
                var response = await rpc.InvokeWithCancellationAsync<JsonElement>("shutdown", [],
                    TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);
                response.ValueKind.Should().Be(JsonValueKind.Null);
            }
            if (clean || sendExit)
            {
                // Flush the final wire frame before closing the byte stream.
                var exit = "{\"jsonrpc\":\"2.0\",\"method\":\"exit\"}"u8.ToArray();
                var header = System.Text.Encoding.ASCII.GetBytes($"Content-Length: {exit.Length}\r\n\r\n");
                await input.WriteAsync(header, TestContext.Current.CancellationToken);
                await input.WriteAsync(exit, TestContext.Current.CancellationToken);
                if (flushAfterDisconnect)
                {
                    // Force the server exit and JSON-RPC teardown to finish before the flush (#5829).
                    await process.WaitForExitAsync(TestContext.Current.CancellationToken)
                        .WaitAsync(Timeout, TestContext.Current.CancellationToken);
                    await rpc.Completion.WaitAsync(Timeout, TestContext.Current.CancellationToken);
                }
                await input.FlushAsync(TestContext.Current.CancellationToken);
            }
            if (closeInput)
                input.Close();

            await process.WaitForExitAsync(TestContext.Current.CancellationToken)
                .WaitAsync(Timeout, TestContext.Current.CancellationToken);
            var error = await stderr.WaitAsync(Timeout, TestContext.Current.CancellationToken);
            if (clean)
            {
                process.ExitCode.Should().Be(0);
                error.Should().BeEmpty("shutdown followed by exit is an ordinary stop (#2956)");
            }
            else if (sendExit)
            {
                process.ExitCode.Should().Be(1, "exit without an answered shutdown is abnormal (#3007)");
                error.Should().BeEmpty();
            }
            else
                error.Should().Contain("Stream closed before all data could be read");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
                await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            }
        }
    }

    // The handler closes the streams it was given, and this one stays open for the test.
    private sealed class LeftOpen(Stream inner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.WriteAsync(buffer, cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private sealed class DiagTarget
    {
        public Channel<JsonElement> Channel { get; } = System.Threading.Channels.Channel.CreateUnbounded<JsonElement>();

        [JsonRpcMethod("textDocument/publishDiagnostics", UseSingleObjectParameterDeserialization = true)]
        public void Publish(JsonElement diagnostics) => Channel.Writer.TryWrite(diagnostics);
    }

    /// <summary>Prefer the built apphost exe (the real integration path); fall back to `dotnet &lt;dll&gt;`.</summary>
    private static (string FileName, string Arguments) ResolveServer()
    {
        var baseDir = AppContext.BaseDirectory;
        var exeName = OperatingSystem.IsWindows() ? "HexIDE.VbLspServer.exe" : "HexIDE.VbLspServer";
        var exe = Path.Combine(baseDir, exeName);
        if (File.Exists(exe))
            return (exe, "");

        var dll = Path.Combine(baseDir, "HexIDE.VbLspServer.dll");
        File.Exists(dll).Should().BeTrue($"the server build output should be next to the test assembly ({baseDir})");
        return ("dotnet", $"\"{dll}\"");
    }
}
