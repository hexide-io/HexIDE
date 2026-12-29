using HexIDE.IDE;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Tests;

public sealed class Vb6ProjectMakerTests : IDisposable
{
    private readonly string ide = Directory.CreateTempSubdirectory("hexide-make-").FullName;

    public void Dispose() => Directory.Delete(ide, recursive: true);

    // #6973: the runner used to overwrite the archive when both had the same path.
    [Theory]
    [InlineData("Foo.dll", MakeRefusalReason.ProgramIsArchive)]
    [InlineData("Foo.DLL", MakeRefusalReason.ProgramIsArchive)]
    [InlineData("Foo.exe", null)]
    [InlineData("Foo", null)]
    public void Only_a_program_whose_path_matches_its_archive_is_refused(string name, MakeRefusalReason? reason)
    {
        var standalone = Directory.CreateDirectory(Path.Join(ide, "standalone")).FullName;
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
        var maker = new Vb6ProjectMaker { RuntimeDirectory = ide };

        (maker.Unavailable(Path.Join(ide, name))?.Reason).Should().Be(reason);
    }

    // #8772: the archive used to be written first, so a program that couldn't be replaced ran the new code at its next start. A folder
    // stands in for it here, since every system refuses to put a file in one's place.
    [Fact]
    public void A_program_that_cant_be_replaced_leaves_its_archive_as_it_was()
    {
        var program = Directory.CreateDirectory(Path.Join(ide, "Made.exe")).FullName;
        var archive = Path.Join(ide, "Made.dll");
        File.WriteAllText(archive, "the old archive");

        Making(program).Should().Throw<Exception>().Which.Should().Match(e => e is IOException || e is UnauthorizedAccessException);

        File.ReadAllText(archive).Should().Be("the old archive");
        Directory.GetFiles(ide).Should().Equal([archive], "nothing half written stays behind");
    }

    [WindowsOnlyTheory]
    [InlineData("Made.exe", false)]
    [InlineData("Made.exe", true)]
    [InlineData("Made.dll", false)]
    [InlineData("Made.dll", true)]
    public void Neither_file_changes_when_one_of_them_is_open_or_read_only(string name, bool readOnly)
    {
        var (program, archive) = (Path.Join(ide, "Made.exe"), Path.Join(ide, "Made.dll"));
        File.WriteAllText(program, "the old program");
        File.WriteAllText(archive, "the old archive");
        var held = Path.Join(ide, name);
        using (readOnly ? null : new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            File.SetAttributes(held, readOnly ? FileAttributes.ReadOnly : FileAttributes.Normal);

            Making(program).Should().Throw<Exception>().WithMessage($"*{name}*").Which.Should().Match(e => e is IOException || e is UnauthorizedAccessException);

            File.SetAttributes(held, FileAttributes.Normal);
        }

        (File.ReadAllText(program), File.ReadAllText(archive)).Should().Be(("the old program", "the old archive"));
    }

    [Fact]
    public void Both_files_are_replaced_when_they_can_be()
    {
        var (program, archive) = (Path.Join(ide, "Made.exe"), Path.Join(ide, "Made.dll"));
        File.WriteAllText(program, "the old program");
        File.WriteAllText(archive, "the old archive");

        Making(program)();

        File.ReadAllText(program).Should().Be("runner");
        using var made = System.IO.Compression.ZipFile.OpenRead(archive);
        made.Entries.Select(entry => entry.FullName).Should().Equal("Made.vbp");
    }

    private Action Making(string program)
    {
        var standalone = Directory.CreateDirectory(Path.Join(ide, "standalone")).FullName;
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "runner");
        var sources = Directory.CreateDirectory(Path.Join(ide, "sources")).FullName;
        var projectFile = Path.Join(sources, "Made.vbp");
        File.WriteAllText(projectFile, "Type=Exe\r\n");
        return () => new Vb6ProjectMaker { RuntimeDirectory = ide }.Make(new ProjectDefinition(VBProjectType.EXE, "Project1"), sources, projectFile, program);
    }
}
