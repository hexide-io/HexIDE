using System.IO.Compression;
using HexIDE.Runtime.Making;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Whose arguments the standalone runner's are, and what a made program's <c>Command$</c> is (#6391). A made program used
/// to take its first argument as the project to run, so given another project's path it ran that project's code instead of
/// its own, and given any other argument it never started.
/// </summary>
public sealed class MadeProgramLaunchTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("hexide-launch-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
    }

    // #6446's rows: the raw command line a made VB6 EXE was started with, and the Command$ it read. <exe> stands for the
    // EXE's full path.
    [Theory]
    [InlineData("<exe>", "")]
    [InlineData("<exe> abc", "abc")]
    [InlineData("<exe> \"a b\"", "\"a b\"")]
    [InlineData("\"<exe>\"    x  ", "x  ")]
    [InlineData("\"<exe>\"     y", "y")]
    [InlineData("\"<exe>\"  a   b", "a   b")]
    public void A_made_programs_command_line_is_everything_after_its_name(string raw, string command) =>
        MadeProgramLaunch.AfterProgramName(raw.Replace("<exe>", @"C:\Programs\Made.exe")).Should().Be(command);

    [Theory]
    [InlineData("\"C:\\My Programs\\Made.exe\" abc", "abc")]
    [InlineData("\"C:\\My Programs\\Made.exe\"", "")]
    public void A_quoted_name_runs_to_its_closing_quote_whatever_spaces_it_holds(string raw, string command) =>
        MadeProgramLaunch.AfterProgramName(raw).Should().Be(command);

    [Fact]
    public void An_argument_that_looks_like_the_runners_option_is_the_programs_own() =>
        MadeProgramLaunch.AfterProgramName("\"C:\\Programs\\Made.exe\" --headless other.vbp")
            .Should().Be("--headless other.vbp");

    // Linux and macOS have no raw command line: HexIDE's choice there, with no VB6 to measure.
    [Theory]
    [InlineData(new string[0], "")]
    [InlineData(new[] { "abc" }, "abc")]
    [InlineData(new[] { "a b", "c" }, "\"a b\" c")]
    [InlineData(new[] { "", "x" }, "\"\" x")]
    public void Where_there_is_no_raw_command_line_the_arguments_are_joined_and_quoted(string[] args, string command) =>
        MadeProgramLaunch.Joined(args).Should().Be(command);

    [Fact]
    public void The_runner_under_its_own_name_reads_options()
    {
        // The single file the release ships, with no extension on Linux and macOS, and nothing beside it. Its name is dotted,
        // so only .exe and .dll may come off it.
        foreach (var shipped in new[] { "HexIDE.Standalone.exe", "HexIDE.Standalone" })
            MadeProgramLaunch.IsRunner(Path.Join(dir, shipped), Path.Join(dir, shipped)).Should().BeTrue(shipped);
        // Under the Debug apphost, .NET names the runner's own assembly, which sits where a made program's archive would.
        var apphost = Path.Join(dir, "HexIDE.Standalone.exe");
        var assembly = Path.Join(dir, "HexIDE.Standalone.dll");
        File.WriteAllBytes(assembly, [0x4D, 0x5A, 0x90, 0x00]);
        MadeProgramLaunch.IsRunner(assembly, apphost).Should().BeTrue();
        // Under the dotnet host, the process is dotnet itself.
        MadeProgramLaunch.IsRunner(assembly, Path.Join(dir, "dotnet")).Should().BeTrue();
    }

    [Theory]
    [InlineData("Made.exe")]
    [InlineData("Made")]
    [InlineData("HexIDE")]
    [InlineData("HexIDE.Standalone.exe.exe")]
    public void A_made_program_reads_no_options_even_with_its_archive_missing(string name)
    {
        var program = Path.Join(dir, name);
        MadeProgramLaunch.IsRunner(program, program).Should().BeFalse();
    }

    [Fact]
    public void A_made_program_with_its_archive_reads_no_options()
    {
        var program = Path.Join(dir, "Made.exe");
        MakeArchive("Made.dll", "Made.vbp");
        MadeProgramLaunch.IsRunner(program, program).Should().BeFalse();
    }

    // Laid out as Make lays it out: the archive is the program's name with .dll for .exe (Vb6ProjectMaker.WrittenBeside),
    // and the project in it is that name, less .exe, with its extension changed (ProjectService.MakeProject).
    [Fact]
    public void A_program_made_under_the_runners_name_is_still_a_made_program()
    {
        var program = Path.Join(dir, "HexIDE.Standalone.exe");
        MakeArchive("HexIDE.Standalone.dll", "HexIDE.vbp");
        MadeProgramLaunch.IsRunner(program, program).Should().BeFalse();
    }

    [Fact]
    public void An_archive_without_the_project_named_for_it_leaves_the_runner_the_runner()
    {
        var runner = Path.Join(dir, "HexIDE.Standalone.exe");
        MakeArchive("HexIDE.Standalone.dll", "Other.vbp");
        MadeProgramLaunch.IsRunner(runner, runner).Should().BeTrue();
    }

    // #6450: the runner looked for My.App.exe's archive as My.dll, where Make had written My.App.dll.
    [Theory]
    [InlineData("Made.exe", "Made.dll")]
    [InlineData("My.App.exe", "My.App.dll")]
    public void A_made_programs_archive_is_where_Make_writes_it(string program, string archive)
    {
        MadeProgramLaunch.ArchiveOf(Path.Join(dir, program)).Should().Be(Path.Join(dir, archive));
        new Vb6ProjectMaker().WrittenBeside(Path.Join(dir, program)).Should().Equal(Path.Join(dir, archive));
    }

    private void MakeArchive(string name, string entry)
    {
        using var zip = ZipFile.Open(Path.Join(dir, name), ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
        writer.Write("Type=Exe\r\n");
    }
}
