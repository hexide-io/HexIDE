using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A path a project, an add-in or a link chose is made full by its text alone until the walk has judged it (#6115). On
/// Windows, <see cref="Path.GetFullPath(string)"/> expands a short name such as <c>a~1</c> by asking the file system for
/// each component's long name, which goes through a link on the way and contacts a network host. A <c>~</c> anywhere in the
/// path is enough, in the project's own folder name included. Only the TCP watcher on 203.0.113.0/24 shows a contact (#6115
/// has the measurements): these tests pin the text, and what the walk returns.
/// </summary>
public class ShortNameReachTests
{
    private const string ShortName = @"C:\PROGRA~1";

    public static bool OnWindows => OperatingSystem.IsWindows();

    public static bool LinksOnWindows => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    // A real short name on this machine, which GetFullPath expands: C:\PROGRA~1 wherever 8.3 names are on.
    public static bool HasShortName => OperatingSystem.IsWindows() && Directory.Exists(ShortName)
        && !string.Equals(Path.GetFullPath(ShortName), ShortName, StringComparison.OrdinalIgnoreCase);

    [Theory(Skip = "Windows paths", SkipUnless = nameof(OnWindows))]
    [InlineData(@"..\b~1\.\c", @"C:\x~2\y", @"C:\x~2\b~1\c")]
    [InlineData(@"\z~1", @"C:\a\b", @"C:\z~1")]
    [InlineData(@"D:q~1", @"C:\a", @"D:\q~1")]
    [InlineData(@"C:q~1", @"C:\a", @"C:\a\q~1")]
    [InlineData(@"x~1", @"\\server\share\dir", @"\\server\share\dir\x~1")]
    [InlineData(@"..\..\..\x~1", @"\\server\share\dir", @"\\server\share\x~1")]
    [InlineData(@"C:\a~1\..\b~1", @"C:\ignored", @"C:\b~1")]
    [InlineData(@"C:/a~1/b", @"C:\ignored", @"C:\a~1\b")]
    [InlineData(@"b~1.", @"C:\a", @"C:\a\b~1")]
    [InlineData(@"lnk2\x~1", @"C:\p", @"C:\p\lnk2\x~1")]
    public void A_path_is_made_full_by_its_text_with_each_short_name_kept(string path, string basePath, string expected)
    {
        LocalPath.FullPath(path, basePath).Should().Be(expected);
    }

    // With no "~" there is nothing to expand, and the full path is exactly GetFullPath's.
    [Theory(Skip = "Windows paths", SkipUnless = nameof(OnWindows))]
    [InlineData(@"..\b\.\c", @"C:\x\y")]
    [InlineData(@"\z", @"C:\a\b")]
    [InlineData(@"D:q", @"C:\a")]
    [InlineData(@"x", @"\\server\share\dir")]
    [InlineData(@"C:/a/../b/", @"C:\ignored")]
    [InlineData(@"b. ", @"C:\a")]
    [InlineData(@"\\?\C:\a\..\b", @"C:\ignored")]
    public void With_no_short_name_the_full_path_is_GetFullPaths(string path, string basePath)
    {
        LocalPath.FullPath(path, basePath).Should().Be(Path.GetFullPath(path, basePath));
    }

    // Only the process's state could place it, and GetFullPath would expand a "~" in that drive's current folder. As written,
    // it isn't fully qualified, so the walk refuses it, and a save reads it as outside its folder rather than throwing.
    [WindowsOnlyFact]
    public void A_path_relative_to_a_drives_current_folder_comes_back_as_written_and_is_refused()
    {
        LocalPath.FullPath(@"D:x~1").Should().Be(@"D:x~1");
        LocalPath.Follow(LocalPath.FullPath(@"D:x~1"), null).Should().BeNull();
        ConfinedPath.IsWithin(@"D:\p", @"D:x~1").Should().BeFalse();
    }

    [Theory(Skip = "Windows paths", SkipUnless = nameof(OnWindows))]
    [InlineData(@"C:\p~1\q", @"C:\p~1\q\r~1\s", @"r~1\s")]
    [InlineData(@"C:\a", @"C:\b~1", @"..\b~1")]
    [InlineData(@"C:\a~1", @"D:\b~1", @"D:\b~1")]
    public void A_relative_path_is_worked_out_by_its_text_with_each_short_name_kept(string relativeTo, string path, string expected)
    {
        LocalPath.RelativePath(relativeTo, path).Should().Be(expected);
    }

    // The row GetFullPath itself fails: it expands the short name, by asking the file system.
    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void A_real_short_name_is_kept_where_GetFullPath_expands_it()
    {
        var path = ShortName + @"\HexIDE-6115\Form1.frm";

        Path.GetFullPath(path).Should().NotBe(path, "this machine has the short name, which GetFullPath expands");
        LocalPath.FullPath(path).Should().Be(path);
    }

    // The save's folder check expands both paths once the walk has kept them local, and not before, so a folder and a file
    // spelled one with its short name and one without are still one place.
    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void A_folder_and_a_file_spelled_with_and_without_a_short_name_are_one_place()
    {
        var longName = Path.GetFullPath(ShortName);

        ConfinedPath.IsWithin(ShortName + @"\HexIDE-6115", longName + @"\HexIDE-6115\Form1.frm").Should().BeTrue();
        ConfinedPath.IsWithin(longName + @"\HexIDE-6115", ShortName + @"\HexIDE-6115\Form1.frm").Should().BeTrue();
        ConfinedPath.IsWithin(ShortName + @"\HexIDE-6115", longName + @"\Other\Form1.frm").Should().BeFalse();
    }

    // A path compared with another, such as a kept line against a member joining the project, is expanded only once the walk
    // keeps it local (#6120).
    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void A_short_name_is_expanded_once_the_walk_keeps_it_local()
    {
        var path = ShortName + @"\HexIDE-6120\Form1.frm";

        LocalPath.ExpandedIfLocal(path).Should().Be(Path.GetFullPath(path)).And.NotBe(path);
    }

    // An add-in's path, compared with a member's before anything judges it, matches it under either spelling (#6120).
    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void A_path_to_compare_matches_under_a_short_and_a_long_spelling()
    {
        var longName = Path.GetFullPath(ShortName);

        HostFilePath.Comparer.Equals(LocalPath.Comparable(ShortName + @"\HexIDE-6120\.\Form1.frm"),
            LocalPath.Comparable(longName + @"\HexIDE-6120\Form1.frm")).Should().BeTrue();
    }

    // With no "~" there is nothing to expand, so nothing is asked, as GetFullPath asks nothing then either.
    [WindowsOnlyFact]
    public void A_path_with_no_short_name_comes_back_with_nothing_asked()
    {
        var asked = new List<string>();
        var original = LocalPath.Attributes;
        LocalPath.Attributes = path => { asked.Add(path); return FileAttributes.Normal; };
        try
        {
            LocalPath.ExpandedIfLocal(@"C:\a\b\Form1.frm").Should().Be(@"C:\a\b\Form1.frm");
        }
        finally { LocalPath.Attributes = original; }

        asked.Should().BeEmpty();
    }

    // The shapes measured on #6115: a link to a network path holding a short name, a relative target through a folder
    // link, and a project folder with a "~" in its name holding a member through a folder link. Main gives these answers
    // too, after contacting the host, which only the watcher sees. So they pin what the walk and the gates return.
    [Fact(Skip = "Needs symbolic links on Windows", SkipUnless = nameof(LinksOnWindows))]
    public void Links_to_a_network_path_leave_however_a_short_name_is_placed()
    {
        var dir = Directory.CreateTempSubdirectory("hexide-6115-").FullName;
        try
        {
            File.CreateSymbolicLink(Path.Combine(dir, "a~1f"), @"\\192.0.2.115\s\a~1");
            Directory.CreateSymbolicLink(Path.Combine(dir, "lnk2"), @"\\192.0.2.116\s");
            File.CreateSymbolicLink(Path.Combine(dir, "relf"), @"lnk2\x~1");
            var project = Directory.CreateDirectory(Path.Combine(dir, "pre~1")).FullName;
            Directory.CreateSymbolicLink(Path.Combine(project, "lnk"), @"\\192.0.2.117\s");

            LocalPath.Follow(Path.Combine(dir, "a~1f"), null).Should().Be((@"\\192.0.2.115\s\a~1", false));
            LocalPath.Follow(Path.Combine(dir, "relf"), null).Should().Be((@"\\192.0.2.116\s\x~1", false));
            ConfinedPath.Landing(project, Path.Combine(project, @"lnk\Form1.frm")).Should().Be(@"\\192.0.2.117\s\Form1.frm");
            ProjectPathReach.MayOpen(@"lnk\Module1.bas", LocalPath.FullPath(Path.Combine(project, @"lnk\Module1.bas")), project)
                .Should().BeFalse();
            // A path the walk doesn't keep local comes back as given (#6120).
            LocalPath.ExpandedIfLocal(Path.Combine(project, @"lnk\x~1.bas")).Should().Be(Path.Combine(project, @"lnk\x~1.bas"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
