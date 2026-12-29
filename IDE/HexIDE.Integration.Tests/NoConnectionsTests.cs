using HexIDE.Runtime.Net;

namespace HexIDE.Integration.Tests;

public class NoConnectionsTests
{
    [Fact]
    public void A_program_run_by_a_test_gets_no_connection()
    {
        var connections = new ProgramConnections();
        connections.AreOn.Should().BeFalse();
        var connection = connections.Begin(0);
        connection.Handle.Should().Be(-1, "no socket was made");
        connection.Close();
    }

    // The variable stands before the first program can start, in every suite that runs programs.
    [Fact]
    public void Every_suite_that_can_run_a_program_turns_connections_off()
    {
        var root = Path.Combine(Root(), "IDE");
        var suites = Directory.GetFiles(root, "*.Tests.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(path => File.ReadAllText(path) is var text && (text.Contains("HexIDE.Runtime.csproj") || text.Contains(@"\HexIDE\HexIDE.csproj")))
            .ToList();
        suites.Should().HaveCountGreaterThanOrEqualTo(4);
        suites.Where(path => !File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "NoConnections.cs")) && !File.ReadAllText(path).Contains("NoConnections.cs"))
            .Should().BeEmpty();
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder!.FullName, "LspServer")))
            folder = folder.Parent;
        return folder.FullName;
    }
}
