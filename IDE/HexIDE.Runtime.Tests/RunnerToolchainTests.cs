using HexIDE.IDE;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// HexIDE's own make as the Basic provider's first toolchain (#6812): it answers from the maker's own checks, makes only from
/// the sources the IDE wrote, and reports the program and its archive as what it wrote.
/// </summary>
public sealed class RunnerToolchainTests : IDisposable
{
    private readonly string ide = Directory.CreateTempSubdirectory("hexide-runner-toolchain-").FullName;

    public void Dispose() => Directory.Delete(ide, recursive: true);

    private RunnerToolchain Toolchain() => new(new Vb6ProjectMaker { RuntimeDirectory = ide });

    private void Runner()
    {
        var standalone = Directory.CreateDirectory(Path.Join(ide, "standalone")).FullName;
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "the runner");
    }

    [Fact]
    public void It_is_installed_only_where_the_standalone_runner_is()
    {
        Toolchain().Availability.Should().Be(ToolchainAvailability.NotInstalled, "a Debug build has none until it's published");

        Runner();

        Toolchain().Availability.Should().Be(ToolchainAvailability.Installed);
    }

    [Fact]
    public void It_runs_none_of_the_projects_code_and_starts_nothing_it_made()
    {
        IProjectToolchain toolchain = Toolchain();

        toolchain.RunsProjectCode.Should().Be(BuildRunsProjectCode.RunsNone);
        toolchain.CanStartWhatItMade.Should().BeFalse();
        toolchain.TargetArchitecture(new ProjectDefinition(VBProjectType.EXE, "P"))
            .Should().Be(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture);
    }

    [Fact]
    public async Task With_no_sources_given_it_makes_nothing()
    {
        Runner();
        var program = Path.Join(ide, "Made.exe");

        var build = () => Toolchain().BuildAsync(new ToolchainBuildRequest(
            new ProjectDefinition(VBProjectType.EXE, "P"), Path.Join(ide, "P.vbp"), program, null, _ => { }));

        await build.Should().ThrowAsync<ArgumentException>();
        File.Exists(program).Should().BeFalse();
    }

    [Fact]
    public async Task It_makes_the_runner_into_the_program_and_reports_it_and_the_archive_beside_it()
    {
        Runner();
        var sources = Directory.CreateDirectory(Path.Join(ide, "sources")).FullName;
        var projectFile = Path.Join(sources, "Made.vbp");
        File.WriteAllText(projectFile, "Type=Exe\r\n");
        var program = Path.Join(ide, "Made.exe");

        var result = await Toolchain().BuildAsync(new ToolchainBuildRequest(
            new ProjectDefinition(VBProjectType.EXE, "P"), projectFile, program, sources, _ => { }));

        result!.Succeeded.Should().BeTrue();
        result.Diagnostics.Should().BeEmpty();
        result.FilesWritten.Should().Equal(program, Path.Join(ide, "Made.dll"));
        File.ReadAllText(program).Should().Be("the runner");
        File.Exists(Path.Join(ide, "Made.dll")).Should().BeTrue();
    }
}
