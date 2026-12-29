using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Net;

namespace HexIDE.Runtime.Tests;

/// <summary>A program's connections, without a program (#6394). What a program sees of them is in WinsockTests.</summary>
public class ProgramConnectionsTests
{
    // A slip in the value ends on the safe side.
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("true", true)]
    [InlineData("false", true)]
    [InlineData("00", true)]
    [InlineData(" ", true)]
    public void The_variable_takes_connections_away_unless_it_is_0(string? value, bool off) => ProgramConnections.AreOff(value).Should().Be(off);

    // Shell starts a program with the environment this one has, so the variable reaches it.
    [Fact]
    public async Task It_reaches_a_program_that_a_program_starts()
    {
        var file = Path.Combine(HexIDE.Tests.Infrastructure.TestRunDirectory.Root, "no-connections.txt");
        var script = Path.ChangeExtension(file, OperatingSystem.IsWindows() ? ".cmd" : ".sh");
        await File.WriteAllTextAsync(script, OperatingSystem.IsWindows() ? $"@echo %{ProgramConnections.OffVariable}%.>\"{file}\"\r\n"
            : $"#!/bin/sh\necho \"${ProgramConnections.OffVariable}.\" > '{file}'\n", TestContext.Current.CancellationToken);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        await new BasicInterpreter(Substitute.For<IBasicStandardLibrary>(), new ModuleExecutionContext(), new ExecutionEnvironment(),
            $"Dim id\nid = Shell(\"\"\"{script}\"\"\", 0)\n").Execute();

        for (var i = 0; i < 600 && !(File.Exists(file) && new FileInfo(file).Length > 0); i++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        (await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).Trim().Should().Be("1.");
    }

    /// <summary>
    /// Every place in the runtime and the runner that can reach the network, by name. A program's connections all start in one of them, so that
    /// one switch and one end cover them, and nothing there waits for others to connect.
    /// </summary>
    [Fact]
    public void Only_one_file_can_reach_the_network()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root!.FullName, "LspServer")))
            root = root.Parent;
        var reaches = new Regex(@"new\s+Socket\s*\(|\bTcpClient\b|\bUdpClient\b|\bTcpListener\b|\bHttpListener\b|\bHttpClient\b|\bWebRequest\b|\bWebClient\b|\bNetworkStream\b|\bDns\s*\.|\bPing\s*\(|\bClientWebSocket\b");
        var found = new[] { "HexIDE.Runtime", "HexIDE.Standalone" }
            .SelectMany(project => Directory.GetFiles(Path.Combine(root.FullName, "IDE", project), "*.cs", SearchOption.AllDirectories))
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
            .SelectMany(path => File.ReadLines(path).Where(line => !line.TrimStart().StartsWith("//") && reaches.IsMatch(line)).Select(line => Path.GetFileName(path)))
            .Distinct();
        found.Should().Equal("ProgramConnections.cs");
        var text = File.ReadAllText(Path.Combine(root.FullName, "IDE", "HexIDE.Runtime", "Net", "ProgramConnections.cs"));
        text.Should().NotMatchRegex(@"\.\s*(Listen|Accept\w*)\s*\(").And.NotContain("ReuseAddress");
        Regex.Count(text, @"new\s+Socket\s*\(").Should().Be(1);

        // And one place begins a connection or looks up a name: the control's Connect, which only a program's code can call.
        var control = File.ReadAllText(Path.Combine(root.FullName, "IDE", "HexIDE.Runtime", "BuiltinControls", "VBWinsock.cs"));
        Regex.Count(control, @"onnections\.Begin\(").Should().Be(1);
        Regex.Count(control, @"\.FindAsync\(").Should().Be(1);
        Directory.GetFiles(Path.Combine(root.FullName, "IDE", "HexIDE.Runtime"), "*.cs", SearchOption.AllDirectories)
            .Where(path => Regex.IsMatch(File.ReadAllText(path), @"onnections\.Begin\(|\.FindAsync\(")).Select(Path.GetFileName)
            .Should().Equal("VBWinsock.cs");
    }

    [Fact]
    public async Task What_was_sent_arrives_although_it_closes_with_something_unread()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connections = new ProgramConnections { AreOn = true };
        var connection = connections.Begin(0);
        var accepting = listener.AcceptSocketAsync(TestContext.Current.CancellationToken);
        await connection.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        using var other = await accepting;
        await other.SendAsync(new byte[10_000]);   // few enough to come in one go, since what comes after the close cuts it off
        await connection.ArrivalAsync();
        var waits = connection.ArrivalAsync();
        connection.Queue([1, 2, 3]);
        connection.SendNow().Should().Be(3);
        connections.End();
        connection.IsClosed.Should().BeTrue();
        await waits.ContinueWith(_ => { }, TaskScheduler.Default);
        var got = new byte[9];
        (await other.ReceiveAsync(got)).Should().Be(3);
        (await other.ReceiveAsync(got)).Should().Be(0, "it ended, and wasn't reset");
        connections.Invoking(all => all.Begin(0)).Should().Throw<SocketException>("the run is over");
    }

    // .NET sets SO_REUSEADDR by itself on Linux and macOS, unless it isn't told that the socket is TCP. Then a port that another connection goes
    // out from looked free, and on macOS one that a program waits at on 127.0.0.1 too. On Windows that one looks free unless the socket asks for
    // the port alone.
    [Theory]
    [InlineData("a listener")]
    [InlineData("a connection that goes out from it")]
    public async Task A_port_in_use_is_refused(string by)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var connections = new ProgramConnections { AreOn = true };
        var taken = port;
        if (by == "a connection that goes out from it")
        {
            var first = connections.Begin(0);
            await first.ConnectAsync(IPAddress.Loopback, port);
            taken = first.LocalPort;
        }

        connections.Invoking(all => all.Begin(taken)).Should().Throw<SocketException>().Which.SocketErrorCode.Should().Be(SocketError.AddressAlreadyInUse);
        connections.End();
    }

    [Fact]
    public async Task Many_small_pieces_are_kept_as_a_few()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connection = new ProgramConnections { AreOn = true }.Begin(0);
        var accepting = listener.AcceptSocketAsync(TestContext.Current.CancellationToken);
        await connection.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        using var other = await accepting;
        other.NoDelay = true;
        for (var i = 0; i < 5000; i++)
        {
            other.Send([(byte)i]);
            // A Mac can tell of an arrival with nothing left to take, and the control waits on then too.
            while (connection.Waiting <= i)
            {
                await connection.ArrivalAsync();
                connection.TakeArrived().Should().NotBe(ProgramConnection.Taken.End);
            }
        }
        connection.PieceCount.Should().BeLessThanOrEqualTo(3);
        connection.Peek(10).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        connection.Drop(4999);
        connection.Peek(10).Should().Equal(unchecked((byte)4999));
        connection.Close();
    }

    [Theory]
    [InlineData("http://example")]
    [InlineData("a b")]
    [InlineData("::1")]
    [InlineData("a\0b")]
    [InlineData(null)] // 300 letters
    public async Task What_cant_be_a_name_isnt_asked_about(string? host)
    {
        var connection = new ProgramConnections { AreOn = true, FindHost = (_, _) => throw new InvalidOperationException("asked") }.Begin(0);
        (await connection.Awaiting(each => each.FindAsync(host ?? new string('a', 300))).Should().ThrowAsync<SocketException>())
            .Which.SocketErrorCode.Should().Be(SocketError.HostNotFound);
        connection.Close();
    }

    // The system's own lookup, for names that some systems refuse in their own way.
    [Theory]
    [InlineData("a..b.invalid")]
    [InlineData("\u00e9\ud800.invalid")]
    public async Task An_odd_name_is_an_error_a_program_can_hear(string host)
    {
        var connection = new ProgramConnections { AreOn = true }.Begin(0);
        await connection.Awaiting(each => each.FindAsync(host)).Should().ThrowAsync<SocketException>();
        connection.Close();
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("example", false)]
    [InlineData("::1", false)]
    [InlineData("", false)]
    public void An_address_is_one_without_asking(string host, bool address) => (ProgramConnection.AddressIn(host) is not null).Should().Be(address);
}
