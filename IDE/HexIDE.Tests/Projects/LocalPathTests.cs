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

    public static bool LinksOnWindows => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    // Off Windows, File.GetAttributes on a link stats its target too, and a target on an automounted network path is
    // contacted (#7175, measured). OwnAttributes reads the link instead and asks the attributes seam nothing about it; a
    // path that isn't a link is asked as before, and a missing one throws as before.
    [Fact(Skip = "Windows reads a link's own attributes without following it", SkipUnless = nameof(NotOnWindows))]
    public void A_link_is_read_as_a_link_without_its_attributes_being_asked()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7175-");
        var attributesOf = LocalPath.Attributes;
        var asked = new List<string>();
        try
        {
            var target = Directory.CreateDirectory(Path.Combine(dir, "target")).FullName;
            var link = Path.Combine(dir, "link");
            Directory.CreateSymbolicLink(link, target);
            var missing = Path.Combine(dir, "missing");
            LocalPath.Attributes = path =>
            {
                asked.Add(path);
                return attributesOf(path);
            };

            LocalPath.OwnAttributes(link).Should().Be(FileAttributes.ReparsePoint);
            LocalPath.OwnAttributes(target).Should().HaveFlag(FileAttributes.Directory);
            FluentActions.Invoking(() => LocalPath.OwnAttributes(missing)).Should().Throw<FileNotFoundException>();
            asked.Should().Equal(target, missing);
        }
        finally
        {
            LocalPath.Attributes = attributesOf;
            Directory.Delete(dir, true);
        }
    }

    // A name ending in a separator names what a link leads to: reading "link/" walks through the link to its target, and a
    // target under an automounted /net path was contacted (#7189, measured). The link is read by its name without them,
    // and a folder or the root named with one is asked as given.
    [Fact(Skip = "Windows reads a link's own attributes without following it", SkipUnless = nameof(NotOnWindows))]
    public void A_link_named_with_a_trailing_separator_is_read_as_a_link()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7189-");
        var attributesOf = LocalPath.Attributes;
        var asked = new List<string>();
        try
        {
            var target = Directory.CreateDirectory(Path.Combine(dir, "target")).FullName;
            var link = Path.Combine(dir, "link");
            Directory.CreateSymbolicLink(link, target);
            LocalPath.Attributes = path =>
            {
                asked.Add(path);
                return attributesOf(path);
            };

            LocalPath.OwnAttributes(link + "/").Should().Be(FileAttributes.ReparsePoint);
            LocalPath.OwnAttributes(link + "//").Should().Be(FileAttributes.ReparsePoint);
            LocalPath.OwnAttributes(target + "/").Should().HaveFlag(FileAttributes.Directory);
            LocalPath.OwnAttributes("/").Should().HaveFlag(FileAttributes.Directory);
            asked.Should().Equal(target + "/", "/");
        }
        finally
        {
            LocalPath.Attributes = attributesOf;
            Directory.Delete(dir, true);
        }
    }

    // Windows reads a link's own attributes without following it, so it is asked exactly as before (#7175).
    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(LinksOnWindows))]
    public void On_Windows_a_links_attributes_are_asked_as_before()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7175-");
        var attributesOf = LocalPath.Attributes;
        var asked = new List<string>();
        try
        {
            var target = Directory.CreateDirectory(Path.Combine(dir, "target")).FullName;
            var link = Path.Combine(dir, "link");
            Directory.CreateSymbolicLink(link, target);
            LocalPath.Attributes = path =>
            {
                asked.Add(path);
                return attributesOf(path);
            };

            LocalPath.OwnAttributes(link).Should().HaveFlag(FileAttributes.ReparsePoint);
            asked.Should().Equal(link);
        }
        finally
        {
            LocalPath.Attributes = attributesOf;
            Directory.Delete(dir, true);
        }
    }
}
