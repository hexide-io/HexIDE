using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

public class LocalPathTests
{
    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    public static bool LinksOffWindows => NotOnWindows && SymbolicLinks.RunTests;

    [Fact(Skip = "Needs symbolic links and a backslash in a directory name off Windows", SkipUnless = nameof(LinksOffWindows))]
    public void A_link_beyond_a_folder_with_a_backslash_is_followed()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-6170-");
        try
        {
            var folder = Path.Combine(dir, @"a\b");
            var original = Directory.CreateDirectory(Path.Combine(folder, "orig")).FullName;
            var form = Path.Combine(original, "Form1.frm");
            File.WriteAllText(form, "");
            var link = Path.Combine(folder, "link");
            Directory.CreateSymbolicLink(link, original);

            LocalPath.Follow(Path.Combine(link, "Form1.frm"), null).Should().Be((form, true));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact(Skip = "Needs a backslash in a directory name off Windows", SkipUnless = nameof(NotOnWindows))]
    public void A_missing_path_keeps_the_backslash_in_its_folder_name()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-6170-");
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(dir, @"a\b")).FullName;
            var path = Path.Combine(folder, "none", "x.frm");

            LocalPath.Follow(path, null).Should().Be((path, true));
        }
        finally { Directory.Delete(dir, true); }
    }
}
