using HexIDE.IDE;
using HexIDE.Runtime.Making;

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
}
