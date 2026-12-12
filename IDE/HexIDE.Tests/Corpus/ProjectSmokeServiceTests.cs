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

    [Fact]
    public async Task The_smoke_save_reports_a_form_normalisation_and_preserves_module_qualifiers()
    {
        var path = Write("Test.vbp", "Type=Exe\r\nForm=Form1.frm\r\nModule=Helpers; Helpers.bas\r\n"
            + "Startup=\"Form1\"\r\nName=\"Test\"\r\n");
        // A sizable form with a missing client dimension writes the default rectangle (docs/serialization-outcomes.md).
        Write("Form1.frm", "VERSION 5.00\r\nBegin VB.Form Form1\r\n   Caption = \"Form1\"\r\n"
            + "   ClientLeft = 60\r\n   ClientTop = 345\r\n   ClientWidth = 4560\r\n"
            + "End\r\nAttribute VB_Name = \"Form1\"\r\n");
        Write("Helpers.bas", "Attribute VB_Name = \"Helpers\"\r\nPublic Sub Total()\r\n"
            + "Attribute Gone.VB_Description = \"A stale qualifier\"\r\nEnd Sub\r\n");
        var before = Originals();
        var oldWriteTime = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var moduleWriteTime = oldWriteTime;

        var result = await ProjectSmokeHarness.Check(root, path, async (copied, copy) =>
        {
            var module = Path.Join(copy, "Helpers.bas");
            File.SetLastWriteTimeUtc(module, oldWriteTime);
            var save = await ProjectSmokeService.OpenInCopy(copied, copy);
            return async () =>
            {
                var refusal = await save();
                moduleWriteTime = File.GetLastWriteTimeUtc(module);
                return refusal;
            };
        });

        result.Crash.Should().BeNull();
        result.Opened.Should().BeTrue();
        result.Save.Should().Be("different");
        result.Differences.Should().Equal("Form1.frm");
        moduleWriteTime.Should().BeAfter(oldWriteTime);
        Originals().Should().BeEquivalentTo(before);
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
