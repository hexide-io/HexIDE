using System;
using System.IO;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The project file names each member relative to where it is written, and that runs on every save. A member's folder that
/// became a link to another computer after load was reached through the relative path's GetFullPath, which expands a short
/// name through the link (#6906). Both sides now expand only where the walk keeps them local, and are otherwise taken by
/// their text.
/// </summary>
/// <remarks>
/// A folder link to <c>C:\</c> stands in for the share, and the walk's attribute hook refuses <c>C:\PROGRA~1</c> as it can't
/// read a host it won't contact (PostLoadLinkReachTests in HexIDE.Tests says why). GetFullPath, which main used, expands that
/// short name through the link, so the stand-in row fails on main by its value. The expectations are a project file's text,
/// so they are written with backslashes.
/// </remarks>
[Collection<LocalPathSeamCollection>]
public sealed class MemberLineThroughLinkTests : IDisposable
{
    private const string ShortName = @"C:\PROGRA~1";

    public static bool HasShortName => OperatingSystem.IsWindows() && Directory.Exists(ShortName)
        && !string.Equals(Path.GetFullPath(ShortName), ShortName, StringComparison.OrdinalIgnoreCase);

    private const string Skip = @"Needs Windows and a short name GetFullPath expands, C:\PROGRA~1";

    private readonly Func<string, FileAttributes> attributesOf = LocalPath.Attributes;
    private string? dir;

    public void Dispose()
    {
        LocalPath.Attributes = attributesOf;
        if (dir is not null)
            try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    private static string Line(string projectPath, string member)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1") { AbsolutePath = projectPath };
        project.AddModule(new ModuleDefinition(project, "Swapped", ModuleKind.StandardModule) { AbsolutePath = member });
        return Array.Find(new ProjectSerializer().Serialize(project, projectPath).Split("\r\n"),
            line => line.StartsWith("Module=", StringComparison.Ordinal))!;
    }

    [Fact(Skip = Skip, SkipUnless = nameof(HasShortName))]
    public void A_member_through_a_link_off_this_computer_is_named_by_its_text()
    {
        dir = Path.GetFullPath(Directory.CreateTempSubdirectory("hexide-6906-").FullName);
        var folder = Directory.CreateDirectory(Path.Combine(dir, "pre~1")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(folder, "L"), @"C:\");
        LocalPath.Attributes = path => path.StartsWith(ShortName, StringComparison.OrdinalIgnoreCase)
            ? throw new IOException("stands in for a computer the walk won't contact")
            : attributesOf(path);
        var member = Path.Combine(folder, @"L\PROGRA~1\HexIDE-6906\Swapped.bas");

        Path.GetRelativePath(folder, member).Should().Contain("Program Files", "GetFullPath expands it through the link");
        Line(Path.Combine(folder, "Project1.vbp"), member).Should().Be(@"Module=Swapped; L\PROGRA~1\HexIDE-6906\Swapped.bas");
    }

    // Where both stay on this computer they expand as before, so a folder spelled short and a member spelled long are still
    // one place, and the line is the same byte for byte.
    [Fact(Skip = Skip, SkipUnless = nameof(HasShortName))]
    public void A_local_member_spelled_long_under_a_folder_spelled_short_is_named_as_before()
    {
        var longName = Path.GetFullPath(ShortName);

        Line(ShortName + @"\HexIDE-6906\Project1.vbp", longName + @"\HexIDE-6906\sub\Swapped.bas")
            .Should().Be(@"Module=Swapped; sub\Swapped.bas");
        Line(longName + @"\HexIDE-6906\Project1.vbp", ShortName + @"\HexIDE-6906\Swapped.bas")
            .Should().Be(@"Module=Swapped; Swapped.bas");
    }
}
