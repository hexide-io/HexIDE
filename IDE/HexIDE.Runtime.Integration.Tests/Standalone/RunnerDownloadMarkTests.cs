using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Standalone;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Runtime.Integration.Tests.Standalone;

// #7015: the windowed runner, given a project's sources, honours the download marks the IDE asks about (#1121). A made
// program, the runner under its project's name, runs its own archive and reads no option.
public sealed class RunnerDownloadMarkTests : IDisposable
{
    private readonly string directory = ResolvedTemp.CreateDirectory("hexide-runner-marks-");

    [Fact]
    public void A_made_program_reads_neither_a_project_nor_the_flag()
    {
        Program.RunnerArguments(runner: false, ["Other.vbp", Program.AllowDownloaded])
            .Should().Be(((string?)null, false));
    }

    [Theory]
    [InlineData(new[] { "Test.vbp" }, "Test.vbp", false)]
    [InlineData(new[] { "Test.vbp", "--allow-downloaded" }, "Test.vbp", true)]
    [InlineData(new[] { "--allow-downloaded", "Test.vbp" }, "Test.vbp", true)]
    [InlineData(new string[0], null, false)]
    public void The_runner_reads_its_project_and_the_flag_in_either_order(string[] args, string? given, bool allow)
    {
        Program.RunnerArguments(runner: true, args).Should().Be((given, allow));
    }

    [Fact]
    public void A_downloaded_module_is_named_with_the_flag()
    {
        var project = Load();
        var module = HexIDE.IO.LocalPath.Comparable(Path.Combine(directory, "Module1.bas"));

        var refusal = Program.RefusedAsDownloaded(project, path => path.EndsWith("Module1.bas", StringComparison.Ordinal));

        refusal.Should().Be("This project's code came from outside this computer, so it isn't run here: " + module +
            ". To run it anyway, start HexIDE.Standalone with --allow-downloaded.");
    }

    [Fact]
    public void A_project_nothing_marks_is_not_refused()
    {
        Program.RefusedAsDownloaded(Load(), _ => false).Should().BeNull();
    }

    [Fact]
    public void Every_marked_file_is_named_once_in_project_order()
    {
        var project = Load();
        var files = HexIDE.IO.ProjectCodeFiles.Downloaded(project, _ => true);

        files.Select(Path.GetFileName).Should().Equal("Test.vbp", "Module1.bas");
    }

    private ProjectDefinition Load()
    {
        var vbp = Path.Combine(directory, "Test.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nModule=Module1; Module1.bas\r\nStartup=\"Sub Main\"\r\nName=\"Test\"\r\n");
        File.WriteAllText(Path.Combine(directory, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n");
        return new ProjectLoader().LoadAsync(vbp, new Sink()).GetAwaiter().GetResult().Project;
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
