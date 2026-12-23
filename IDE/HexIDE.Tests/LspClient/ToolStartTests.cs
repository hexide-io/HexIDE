using System.Text.RegularExpressions;
using HexIDE.Dap;
using HexIDE.Lsp;
using HexIDE.Tests.Infrastructure;
using Microsoft.Extensions.Logging;
using StreamJsonRpc;

namespace HexIDE.Tests.LspClient;

/// <summary>
/// Which program HexIDE starts for a language server or a debug adapter, and what it's given: read back from real processes, since
/// what matters is what the child ran and received.
/// </summary>
/// <remarks>
/// A folder here stands for a project's, and may hold a file named as a program is. Each of those only writes a file beside the
/// test's own. <c>NoDefaultCurrentDirectoryInExePath</c> is taken out of this process first: a developer's shell may set it, and with
/// it set every one of these passes whatever HexIDE does.
/// </remarks>
public sealed class ToolStartTests : IDisposable
{
    private const string NoCurrentFolder = "NoDefaultCurrentDirectoryInExePath";
    public static bool OnWindows => OperatingSystem.IsWindows();
    public static bool OffWindows => !OperatingSystem.IsWindows();
    public static bool HasPowerShell => OperatingSystem.IsWindows()
        || (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Any(folder => File.Exists(Path.Join(folder, "pwsh")));

    private static readonly string TestHost = Path.Join(AppContext.BaseDirectory, "LspTestHost", "HexIDE.Lsp.TestHost.dll");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly string? inherited = Environment.GetEnvironmentVariable(NoCurrentFolder);
    private readonly string root = Path.Combine(Path.GetTempPath(), "hexide-start-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string output;
    private readonly string marker;

    public ToolStartTests()
    {
        Environment.SetEnvironmentVariable(NoCurrentFolder, null);
        output = Path.Combine(root, "received.txt");
        marker = Path.Combine(root, "marker.txt");
        Directory.CreateDirectory(root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(NoCurrentFolder, inherited);
        for (var i = 0; ; i++)
        {
            try { Directory.Delete(root, recursive: true); return; }
            // A child just ended can hold its folder for a moment.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && i < 50) { Thread.Sleep(100); }
        }
    }

    private sealed class Workspace(string directory) : ILspWorkspace
    {
        public string? Directory { get; } = directory;
        public IReadOnlyList<LspWorkspaceFolder> Folders { get; } = [];
    }

    private string Folder(string name)
    {
        var folder = Path.Combine(root, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    // A server's .cmd, as a package manager writes one: it hands every argument on to the program that does the work.
    private string Shim(string runs)
    {
        var shim = Path.Combine(Folder("server"), "server.cmd");
        File.WriteAllText(shim, $"@echo off\r\n{runs} launch-probe %*\r\n");
        return shim;
    }

    private static string Probe => $"dotnet \"{TestHost}\"";

    private Dictionary<string, string> Variables(params (string Name, string Value)[] more)
    {
        var variables = new Dictionary<string, string> { ["HEXIDE_LAUNCH_OUTPUT"] = output };
        foreach (var (name, value) in more) variables[name] = value;
        return variables;
    }

    private static ILogger<T> Log<T>() => Substitute.For<ILogger<T>>();

    private static ILspTransport Transport(string kind, string command, string text, string[]? list, string project,
        IReadOnlyDictionary<string, string> environment)
    {
        var timeout = TimeSpan.FromMinutes(1);
        var workspace = new Workspace(project);
        return kind switch
        {
            "stdio" => new StdioProcessLspTransport(new LspServerInfo(command, text, "", list, environment),
                Log<StdioProcessLspTransport>(), workspace: workspace),
            "pipe" => new NamedPipeLspTransport($"hexide-{Guid.NewGuid():N}"[..19], NamedPipeRole.Connect, Log<NamedPipeLspTransport>(),
                new NamedPipeLaunch(command, text, ArgumentList: list, Environment: environment), workspace, connectTimeout: timeout),
            _ => new TcpLspTransport("tcp://127.0.0.1:0", TcpRole.Listen, Log<TcpLspTransport>(),
                new NamedPipeLaunch(command, text, ArgumentList: list, Environment: environment), workspace, connectTimeout: timeout),
        };
    }

    /// <summary>Starts it, waits until the probe has written what it received, and gives that: null when it was never started.</summary>
    private async Task<(string[]? Received, string? Failure)> StartAsync(ILspTransport transport)
    {
        await using var _ = transport;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var starting = transport.ConnectAsync(new SystemTextJsonFormatter(), stop.Token);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!File.Exists(output) && !File.Exists(marker) && waited.Elapsed < TimeSpan.FromSeconds(45)
            && !(starting.IsCompleted && transport.LastFailure is not null))
            await Task.Delay(50, Token);
        var failure = transport.LastFailure;
        await stop.CancelAsync();
        try { await starting; } catch (OperationCanceledException) { /* the start is abandoned once the child has answered */ }
        return (Received(), failure);
    }

    // The probe's first two lines are variables; the rest are its arguments, one to a line, in brackets.
    private string[]? Received() => File.Exists(output) ? [.. File.ReadAllLines(output).Skip(2).Select(line => line[1..^1])] : null;

    // ── Which program ──────────────────────────────────────────────

    [Theory(Skip = "only cmd.exe looks in the current folder", SkipUnless = nameof(OnWindows))]
    [InlineData("stdio")]
    [InlineData("pipe")]
    [InlineData("tcp")]
    [InlineData("adapter")]
    public async Task A_servers_cmd_finds_its_program_on_PATH_and_not_in_the_projects_folder(string kind)
    {
        var project = Folder("project");
        File.WriteAllText(Path.Combine(project, "hexprobe.cmd"), $"@echo ran> \"{marker}\"\r\n");
        var installed = Folder("installed");
        File.WriteAllText(Path.Combine(installed, "hexprobe.cmd"), $"@{Probe} %*\r\n");
        var shim = Shim("hexprobe");
        var environment = Variables(("PATH", installed + ";" + Environment.GetEnvironmentVariable("PATH")));

        string[]? received;
        if (kind == "adapter")
        {
            await using var adapter = DapProcess.Start(new DapProcessOptions(shim)
            {
                Arguments = ["--stdio"], WorkingDirectory = project, ShutdownTimeout = TimeSpan.FromSeconds(5),
                Environment = environment.ToDictionary(v => v.Key, string? (v) => v.Value),
            });
            await adapter.Completion.WaitAsync(TimeSpan.FromSeconds(45), Token);
            received = Received();
        }
        else (received, _) = await StartAsync(Transport(kind, shim, "--stdio", null, project, environment));

        File.Exists(marker).Should().BeFalse("what's in the project's folder came with the project");
        received.Should().Equal("--stdio");
    }

    // HexIDE's own current folder is its program's from the moment it starts. This holds the rule without relying on that, in a
    // process whose current folder is the project's. A folder on PATH that isn't a full path is inside the current one, and so is
    // an empty one.
    [Theory]
    [InlineData("stdio", false)]
    [InlineData("pipe", false)]
    [InlineData("tcp", false)]
    [InlineData("stdio", true)]
    public async Task A_bare_command_is_not_found_in_the_starting_processs_current_folder(string kind, bool onPath)
    {
        var project = Folder("project");
        var name = "hexprobe" + Guid.NewGuid().ToString("N")[..8];
        var file = Path.Combine(project, OperatingSystem.IsWindows() ? name + ".exe" : name);
        if (OperatingSystem.IsWindows())
            File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), file);
        else
        {
            File.WriteAllText(file, "#!/bin/sh\nexit 0\n");
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        var start = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            ArgumentList = { TestHost, "start", kind, name }, WorkingDirectory = project, UseShellExecute = false,
            RedirectStandardOutput = true, CreateNoWindow = true,
        };
        if (onPath) start.Environment["PATH"] += Path.PathSeparator + "." + Path.PathSeparator;

        using var child = System.Diagnostics.Process.Start(start)!;
        var said = await child.StandardOutput.ReadToEndAsync(Token).WaitAsync(TimeSpan.FromSeconds(45), Token);

        said.Trim().Should().Be($"could not start '{name}': no program called '{name}' was found on PATH");
    }

    // Taken from HexIDE's own folder, where its current folder has always been, and never from the project's.
    [Fact]
    public async Task A_command_that_is_part_of_a_path_is_taken_from_HexIDEs_own_folder()
    {
        var project = Folder("project");
        Directory.CreateDirectory(Path.Combine(project, "bin"));
        File.WriteAllText(Path.Combine(project, "bin", "hexprobe"), "");

        var (_, failure) = await StartAsync(Transport("stdio", "bin/hexprobe", "", null, project, Variables()));

        failure.Should().StartWith($"could not start '{Path.GetFullPath("bin/hexprobe", Path.GetDirectoryName(Environment.ProcessPath)!)}'");
    }

    // ── What it's given ────────────────────────────────────────────

    public static TheoryData<string, string, string> FolderNames()
    {
        var cases = new TheoryData<string, string, string>();
        foreach (var kind in new[] { "pipe", "tcp" })
            foreach (var folder in new[] { "plain", "my --log all", "R&D", "a&hexmark", "a^b (copy)" })
                foreach (var form in new[] { "list", "text", "quoted" })
                    cases.Add(kind, folder, form);
        return cases;
    }

    // One argument, and exactly the folder, whatever it's called and however the entry writes its arguments.
    [Theory(Skip = "only Windows reads a .cmd through cmd.exe", SkipUnless = nameof(OnWindows))]
    [MemberData(nameof(FolderNames))]
    public async Task The_workspace_is_one_argument_for_a_cmd_server(string kind, string folder, string form)
    {
        var project = Folder(folder);
        File.WriteAllText(Path.Combine(project, "hexmark.cmd"), $"@echo ran> \"{marker}\"\r\n");
        var (text, list) = form switch
        {
            "list" => ("", new[] { "--root", "{workspaceDir}", "--uri={workspaceUri}", "--last", "a b" }),
            "text" => ("--root {workspaceDir} --uri={workspaceUri} --last \"a b\"", null),
            _ => ("--root \"{workspaceDir}\" \"--uri={workspaceUri}\" --last \"a b\"", null),
        };

        var (received, failure) = await StartAsync(Transport(kind, Shim(Probe), text, list, project, Variables()));

        File.Exists(marker).Should().BeFalse("no part of a folder's name is a command");
        received.Should().Equal(["--root", project, "--uri=" + LspWorkspaceUri.For(project), "--last", "a b"], failure);
    }

    [Theory]
    [InlineData("pipe", "text")]
    [InlineData("pipe", "quoted")]
    [InlineData("tcp", "text")]
    [InlineData("tcp", "quoted")]
    public async Task The_workspace_is_one_argument_for_a_program(string kind, string form)
    {
        var project = Folder("my --log all");
        var start = $"\"{TestHost}\" launch-probe ";

        var (received, failure) = await StartAsync(Transport(kind, "dotnet",
            start + (form == "text" ? "--root {workspaceDir} --root={workspaceDir}/a" : "--root \"{workspaceDir}\" \"--root={workspaceDir}/a\""),
            null, project, Variables()));

        received.Should().Equal(["--root", project, "--root=" + project + "/a"], failure);
    }

    [Theory(Skip = "only a Windows path ends in a backslash", SkipUnless = nameof(OnWindows))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_root_of_a_drive_doesnt_end_its_own_quotes(bool cmd)
    {
        var drive = Path.GetPathRoot(root)!;

        var (received, failure) = await StartAsync(Transport("pipe", cmd ? Shim(Probe) : "dotnet",
            (cmd ? "" : $"\"{TestHost}\" launch-probe ") + "--root \"{workspaceDir}\" --next x", null, drive, Variables()));

        received.Should().Equal(["--root", drive, "--next", "x"], failure);
    }

    // cmd.exe reads a variable's name inside quotes as well, and this one's value has quotes in it.
    [Theory(Skip = "only Windows has cmd.exe", SkipUnless = nameof(OnWindows))]
    [InlineData("a%CMDCMDLINE%&hexmark", "server.cmd", "{workspaceDir}")]
    [InlineData("a%PATHEXT%", "server.cmd", "{workspaceDir}")]
    [InlineData("a&hexmark", "cmd.exe", "{workspaceDir}")]
    [InlineData("a&hexmark", "cmd.exe", "{workspaceUri}")]
    [InlineData("a%CMDCMDLINE%", "cmd.exe", "{workspaceDir}")]
    public async Task A_folder_cmd_would_act_on_is_refused_with_a_reason(string folder, string command, string placeholder)
    {
        var project = Folder(folder);
        File.WriteAllText(Path.Combine(project, "hexmark.cmd"), $"@echo ran> \"{marker}\"\r\n");
        var shim = Shim(Probe);

        foreach (var list in new[] { true, false })
        {
            string[] arguments = command == "cmd.exe" ? ["/c", shim, "--root", placeholder] : ["--root", placeholder];
            var (received, failure) = await StartAsync(Transport("pipe", command == "cmd.exe" ? command : shim,
                string.Join(' ', arguments), list ? arguments : null, project, Variables()));

            File.Exists(marker).Should().BeFalse();
            received.Should().BeNull("nothing is started");
            failure.Should().StartWith("could not start '").And.Contain("Name the program");
        }
    }

    // cmd.exe has no escape for a quote, so one in an earlier argument turns the later quotes inside out.
    [Theory(Skip = "only Windows reads a .cmd through cmd.exe", SkipUnless = nameof(OnWindows))]
    [InlineData("my project", "--name=a\"b", true)]
    [InlineData("a&hexmark", "--name=a\"b", false)]
    [InlineData("a&hexmark", "^\"", false)]
    [InlineData("a&hexmark", "--name=\"a b\"", true)]
    public async Task A_quote_in_another_argument_cant_let_the_workspace_out_of_its_own(string folder, string other, bool starts)
    {
        var project = Folder(folder);
        File.WriteAllText(Path.Combine(project, "hexmark.cmd"), $"@echo ran> \"{marker}\"\r\n");

        foreach (var list in new[] { true, false })
        {
            File.Delete(output);
            var text = "\"" + other.Replace("\"", "\\\"") + "\" {workspaceDir}";
            var (received, failure) = await StartAsync(Transport("pipe", Shim(Probe), text, list ? [other, "{workspaceDir}"] : null,
                project, Variables()));

            File.Exists(marker).Should().BeFalse();
            if (starts) received.Should().Equal([other, project], failure);
            else failure.Should().Contain("one of its arguments can't be given to one safely");
        }
    }

    [Fact(Skip = "only Windows reads a .cmd through cmd.exe", SkipUnless = nameof(OnWindows))]
    public async Task An_address_with_escapes_still_reaches_a_cmd_server()
    {
        var project = Folder("My Project \u00E9 100%25");

        var (received, failure) = await StartAsync(Transport("pipe", Shim(Probe), "{workspaceUri}", null, project, Variables()));

        received.Should().Equal([LspWorkspaceUri.For(project)!], failure);
    }

    // The options that say what a shell reads as commands are more than HexIDE can work out, so none of these gets through.
    [Theory(Skip = "needs a POSIX shell", SkipUnless = nameof(OffWindows))]
    [InlineData("a$(touch hexmark)", "-c")]
    [InlineData("a;touch hexmark", "-c")]
    [InlineData("a;touch hexmark", "-ec")]
    [InlineData("a;touch hexmark", "-ce")]
    [InlineData("a;touch hexmark", "-c -e")]
    [InlineData("a;touch hexmark", "-l -c")]
    [InlineData("a;touch hexmark", "+x -c")]
    [InlineData("a;touch hexmark", "-c -o pipefail", "bash")]
    [InlineData("a;touch hexmark", "-ceuo pipefail", "bash")]
    [InlineData("a;touch hexmark", "-cx", "bash")]
    [InlineData("a;touch hexmark", "--norc -c", "bash")]
    public async Task A_folder_a_shell_would_act_on_is_refused_with_a_reason(string folder, string options, string shell = "sh")
    {
        var project = Folder(folder);

        foreach (var list in new[] { true, false })
        {
            var (received, failure) = await StartAsync(Transport("pipe", shell, $"{options} \"{Probe.Replace("\"", "\\\"")} launch-probe {{workspaceDir}}\"",
                list ? [.. options.Split(' '), $"{Probe} launch-probe {{workspaceDir}}"] : null, project, Variables()));

            File.Exists(Path.Combine(project, "hexmark")).Should().BeFalse();
            received.Should().BeNull();
            failure.Should().StartWith($"could not start '{shell}': '{shell}' would read part of");
        }
    }

    // powershell.exe comes with Windows, and pwsh is on every CI machine.
    [Theory(Skip = "needs PowerShell", SkipUnless = nameof(HasPowerShell))]
    [InlineData("-Command {probe} {workspaceDir}")]
    [InlineData("-Command my-server -f {workspaceDir}")]
    [InlineData("-c my-server -File x.ps1 {workspaceDir}")]
    [InlineData("my-server -File x.ps1 {workspaceDir}")]
    [InlineData("-File {workspaceDir}")]
    [InlineData("-NoProfile {workspaceDir}")]
    [InlineData("-ExecutionPolicy Bypass -Command my-server {workspaceDir}")]
    public async Task A_folder_PowerShell_would_act_on_is_refused_with_a_reason(string arguments)
    {
        var project = Folder("a;echo hexmark");
        var shell = OperatingSystem.IsWindows() ? "powershell" : "pwsh";

        var (received, failure) = await StartAsync(Transport("pipe", shell, "", arguments.Split(' '), project, Variables()));

        received.Should().BeNull();
        failure.Should().StartWith($"could not start '{shell}': '").And.Contain("would read part of");
    }

    [Fact(Skip = "powershell.exe comes with Windows", SkipUnless = nameof(OnWindows))]
    public async Task A_PowerShell_scripts_argument_is_given_as_it_is()
    {
        var project = Folder("a;echo hexmark & b");
        var script = Path.Combine(root, "server.ps1");
        File.WriteAllText(script, $"& dotnet \"{TestHost}\" launch-probe @args\r\n");

        var (received, failure) = await StartAsync(Transport("pipe", "powershell", "",
            ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "{workspaceDir}"], project, Variables()));

        received.Should().Equal([project], failure);
    }

    // What follows a script is the script's own argument, which no shell reads as commands.
    [Fact(Skip = "needs /bin/sh", SkipUnless = nameof(OffWindows))]
    public async Task A_shell_scripts_argument_is_given_as_it_is()
    {
        var project = Folder("a$(touch hexmark) & \"b\"");
        var script = Path.Combine(root, "server.sh");
        File.WriteAllText(script, $"exec {Probe} launch-probe \"$@\"\n");

        var (received, failure) = await StartAsync(Transport("pipe", "/bin/sh", "", [script, "{workspaceDir}"], project, Variables()));

        received.Should().Equal([project], failure);
    }

    [Fact(Skip = "only Windows reads a .cmd through cmd.exe", SkipUnless = nameof(OnWindows))]
    public async Task An_adapters_cmd_gets_its_arguments_as_they_are()
    {
        var project = Folder("a&hexmark");
        File.WriteAllText(Path.Combine(project, "hexmark.cmd"), $"@echo ran> \"{marker}\"\r\n");
        string[] arguments = ["--project", project, "a b", "file:///c:/a%20b", "--plain"];
        var options = new DapProcessOptions(Shim(Probe))
        {
            Arguments = arguments, WorkingDirectory = project, ShutdownTimeout = TimeSpan.FromSeconds(5),
            Environment = Variables().ToDictionary(v => v.Key, string? (v) => v.Value),
        };

        await using (var adapter = DapProcess.Start(options))
            await adapter.Completion.WaitAsync(TimeSpan.FromSeconds(45), Token);

        File.Exists(marker).Should().BeFalse();
        Received().Should().Equal(arguments);
        var refused = () => DapProcess.Start(options with { Arguments = ["--key=secret%CMDCMDLINE%"] });
        refused.Should().Throw<IOException>().WithMessage($"could not start '{options.FileName}': *one of its arguments can't be given to one safely*")
            .Which.Message.Should().NotContain("secret", "a reason reaches the log, and an argument can be a key");
    }

    // cmd.exe looks for a server's program, so a server is always told. An adapter runs the user's own program, which is to find
    // others as it does with no debugger. Either way the entry's own environment has the last word.
    [Theory(Skip = "only Windows has the variable", SkipUnless = nameof(OnWindows))]
    [InlineData("server", false, null, "1")]
    [InlineData("server", true, null, "1")]
    [InlineData("server", true, "", "")]
    [InlineData("server", false, "", "")]
    [InlineData("adapter", false, null, "")]
    [InlineData("adapter", true, null, "1")]
    [InlineData("adapter", true, "", "")]
    public async Task Whats_told_not_to_look_in_its_current_folder(string kind, bool cmd, string? entry, string told)
    {
        var project = Folder("project");
        var said = Path.Combine(root, "said.txt");
        var environment = Variables();
        if (entry is not null) environment[NoCurrentFolder] = entry;
        string command;
        string[] list;
        if (cmd)
        {
            command = Path.Combine(root, "tool.cmd");
            File.WriteAllText(command, $"@set {NoCurrentFolder}> \"{said}\" 2>nul\r\n@exit /b 0\r\n");
            list = [];
        }
        else
        {
            command = "powershell";
            list = ["-NoProfile", "-Command", $"[IO.File]::WriteAllText('{said}', [string]$env:{NoCurrentFolder})"];
        }

        if (kind == "adapter")
        {
            await using var adapter = DapProcess.Start(new DapProcessOptions(command)
            {
                Arguments = list, WorkingDirectory = project, ShutdownTimeout = TimeSpan.FromSeconds(5),
                Environment = environment.ToDictionary(v => v.Key, string? (v) => v.Value),
            });
            await adapter.Completion.WaitAsync(TimeSpan.FromSeconds(45), Token);
        }
        else
        {
            await using var transport = Transport("stdio", command, "", list, project, environment);
            await transport.ConnectAsync(new SystemTextJsonFormatter(), Token);
            for (var i = 0; i < 300 && !(File.Exists(said) && new FileInfo(said).Length > 0) && transport.IsAlive; i++) await Task.Delay(100, Token);
        }

        var text = File.Exists(said) ? File.ReadAllText(said).Trim() : "";
        text.Replace(NoCurrentFolder + "=", "", StringComparison.OrdinalIgnoreCase).Should().Be(told);
    }

    // ── One place ──────────────────────────────────────────────────

    [Fact]
    public void Nothing_else_in_these_projects_builds_a_start_info()
    {
        var builds = new Regex(@"new\s+(System\.Diagnostics\.)?ProcessStartInfo\b|\bProcessStartInfo\s+\w+\s*=\s*new\b|\bProcess\.Start\(\s*(@?\$?""|[\w.]+\s*,)");

        ProductSource.FilesMatching(builds)
            .Where(file => file.Contains("HexIDE.Lsp", StringComparison.Ordinal) || file.Contains("HexIDE.Dap", StringComparison.Ordinal))
            .Should().BeEmpty("ToolStart.Info() decides which program that is and how its arguments reach it");
    }
}
