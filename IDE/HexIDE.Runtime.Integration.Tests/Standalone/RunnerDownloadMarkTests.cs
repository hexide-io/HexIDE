using System.IO.Compression;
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

    // The archive isn't one here, so unpacking it would throw: the refusal comes before anything opens it.
    [Fact]
    public void A_downloaded_archive_is_refused_before_it_is_unpacked()
    {
        var archive = Path.Combine(directory, "Test.dll");
        File.WriteAllText(archive, "not an archive");
        var asked = new List<string>();

        var (project, error) = Program.Load(archive, allowDownloaded: false, program: null, path => { asked.Add(path); return true; });

        project.Should().BeNull();
        error.Should().Be("This project's code came from outside this computer, so it isn't run here: " + HexIDE.IO.LocalPath.Comparable(archive) +
            ". To run it anyway, start HexIDE.Standalone with --allow-downloaded.");
        asked.Should().Equal(HexIDE.IO.LocalPath.Comparable(archive));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void An_archive_nothing_marks_or_the_caller_allows_is_loaded(bool marked, bool allowed)
    {
        var (project, error) = Program.Load(Pack("Test.dll"), allowed, program: null, _ => marked);

        error.Should().BeNull();
        project!.Modules.Should().ContainSingle().Which.Name.Should().Be("Module1");
    }

    // A made program is the user's own executable, and Windows asks about a downloaded one as it starts (#7015).
    [Fact]
    public void A_made_program_loads_its_own_marked_archive_and_asks_about_nothing()
    {
        Pack("Made.dll", "Made.vbp");

        var (project, error) = Program.Load(given: null, allowDownloaded: false, Path.Combine(directory, "Made.exe"),
            path => throw new InvalidOperationException("asked about " + path));

        error.Should().BeNull();
        project!.Modules.Should().ContainSingle();
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    // The mark's reader throws, so a file it's asked about would fail here: the link is judged by its text.
    [Fact(Skip = "only Windows is kept from following a link to another computer (#7190)", SkipUnless = nameof(OnWindows))]
    public void An_archive_that_leads_to_another_computer_is_refused_without_being_read()
    {
        var link = Path.Combine(directory, "Test.dll");
        File.CreateSymbolicLink(link, @"\\203.0.113.228\s\Test.dll");

        var (project, error) = Program.Load(link, allowDownloaded: false, program: null, path => throw new InvalidOperationException("read " + path));

        project.Should().BeNull();
        error.Should().Contain("came from outside this computer").And.Contain("Test.dll");
    }

    private string Pack(string archive, string project = "Test.vbp")
    {
        Load();
        var path = Path.Combine(directory, archive);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        zip.CreateEntryFromFile(Path.Combine(directory, "Test.vbp"), project);
        zip.CreateEntryFromFile(Path.Combine(directory, "Module1.bas"), "Module1.bas");
        return path;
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
