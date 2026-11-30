using System;
using System.IO;
using System.Threading.Tasks;

namespace HexIDE.Tests.Corpus;

public class ProjectSmokeServiceTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("hexide-smoke-service-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task The_real_project_service_opens_and_saves_an_unchanged_project()
    {
        var path = Path.Join(root, "Test.vbp");
        File.WriteAllText(path, "Type=Exe\r\nName=\"Test\"\r\n");
        var opened = false;
        var result = await ProjectSmokeHarness.Check(root, path, async copied =>
        {
            var save = await ProjectSmokeService.Open(copied);
            opened = true;
            return save;
        });
        opened.Should().BeTrue();
        result.Crash.Should().BeNull();
        result.Opened.Should().BeTrue();
        result.Save.Should().Be("identical");
        result.Failed.Should().BeFalse();
    }

    // A member in a sibling folder, a common VB6 layout, resolves inside the copied corpus root, so the save runs there.
    // Only the project's own directory counted before, and the project was refused unsaved (#5845).
    [Fact]
    public async Task A_member_in_a_sibling_folder_is_saved_in_the_copy()
    {
        var path = Write(Path.Join("App", "App.vbp"), "Type=Exe\r\nModule=Util; ..\\Shared\\Util.bas\r\nName=\"App\"\r\n");
        Write(Path.Join("Shared", "Util.bas"), "Attribute VB_Name = \"Util\"\r\nOption Explicit\r\n");
        var before = Originals();

        var result = await ProjectSmokeHarness.Check(root, path, ProjectSmokeService.OpenInCopy);

        result.Crash.Should().BeNull();
        result.Opened.Should().BeTrue();
        result.Save.Should().Be("identical", string.Join(", ", result.Differences));
        Originals().Should().BeEquivalentTo(before);
    }

    // The copy's boundary is still a boundary: a member that resolves outside it isn't a copy, so saving would write
    // someone's file. The harness makes the copy directly in the temp folder, so from App\App.vbp there, ..\..\<name>
    // leaves it for a folder this test makes, which stands in for any file outside.
    [Fact]
    public async Task A_member_outside_the_copied_corpus_root_is_still_refused()
    {
        var name = "hexide-5845-" + Guid.NewGuid().ToString("N");
        var outside = Path.Join(Path.GetTempPath(), name);
        Directory.CreateDirectory(outside);
        try
        {
            var module = Path.Join(outside, "Util.bas");
            File.WriteAllText(module, "Attribute VB_Name = \"Util\"\r\nOption Explicit\r\n");
            var bytes = File.ReadAllBytes(module);
            var path = Write(Path.Join("Corpus", "App", "App.vbp"), $"Type=Exe\r\nModule=Util; ..\\..\\{name}\\Util.bas\r\nName=\"App\"\r\n");
            var before = Originals();

            var result = await ProjectSmokeHarness.Check(Path.Join(root, "Corpus"), path, ProjectSmokeService.OpenInCopy);

            result.Crash.Should().BeNull();
            result.Save.Should().StartWith("refused: member is outside the copied corpus root: ");
            File.ReadAllBytes(module).Should().Equal(bytes);
            Originals().Should().BeEquivalentTo(before);
        }
        finally { Directory.Delete(outside, true); }
    }

    private string Write(string relative, string text)
    {
        var path = Path.Join(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private System.Collections.Generic.Dictionary<string, byte[]> Originals() =>
        System.Linq.Enumerable.ToDictionary(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories),
            file => Path.GetRelativePath(root, file), File.ReadAllBytes);
}
