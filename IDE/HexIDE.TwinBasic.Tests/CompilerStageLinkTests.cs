using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.TwinBasic.Tests;

/// <summary>
/// The compiler's staging folder is removed only after its own attributes are read, a link read as a link (#7189). Off
/// Windows, asking whether a link exists, or reading its attributes with <see cref="File.GetAttributes(string)"/>, stats
/// its target as well, and a target under an automounted network path is contacted.
/// </summary>
[Collection<LocalPathSeamCollection>]
public sealed class CompilerStageLinkTests
{
    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;

    // A folder of its own is read through the attributes seam and removed. Any link in its place is refused, a dangling one
    // and one to a file included, which asking whether the folder existed used to pass over; and off Windows the link is
    // never read through the seam, whose read would stat its target.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    [InlineData("folder")]
    [InlineData("link to a folder")]
    [InlineData("link to a file")]
    [InlineData("dangling link")]
    public void The_staging_folder_is_read_as_a_link_before_anything_else(string kind)
    {
        var stage = Path.Combine(Path.GetTempPath(), "hexide-compiler-" + Guid.NewGuid().ToString("N"));
        var away = ResolvedTemp.CreateDirectory("hexide-7189-away-");
        var file = Path.Combine(away, "file");
        File.WriteAllText(file, "kept");
        switch (kind)
        {
            case "folder": File.WriteAllText(Path.Combine(Directory.CreateDirectory(stage).FullName, "staged"), ""); break;
            case "link to a folder": Directory.CreateSymbolicLink(stage, away); break;
            case "link to a file": File.CreateSymbolicLink(stage, file); break;
            default: File.CreateSymbolicLink(stage, Path.Combine(away, "nothing")); break;
        }
        var attributesOf = LocalPath.Attributes;
        var asked = new List<string>();
        try
        {
            LocalPath.Attributes = path =>
            {
                asked.Add(path);
                return attributesOf(path);
            };

            if (kind == "folder")
            {
                CompilerProjectPreparation.DeleteStage(stage);
                Directory.Exists(stage).Should().BeFalse();
                asked.Should().Contain(stage, "the folder's own attributes are read through the seam");
            }
            else
            {
                FluentActions.Invoking(() => CompilerProjectPreparation.DeleteStage(stage)).Should().ThrowExactly<IOException>()
                    .WithMessage("The owned compiler staging folder was replaced by a link.");
                File.ReadAllText(file).Should().Be("kept");
                if (!OperatingSystem.IsWindows())
                    asked.Should().NotContain(stage, "reading the link's attributes would stat its target");
            }
        }
        finally
        {
            LocalPath.Attributes = attributesOf;
            if (kind == "folder") { if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true); }
            else if (kind == "link to a folder" && OperatingSystem.IsWindows()) Directory.Delete(stage);
            else File.Delete(stage);
            Directory.Delete(away, recursive: true);
        }
    }
}
