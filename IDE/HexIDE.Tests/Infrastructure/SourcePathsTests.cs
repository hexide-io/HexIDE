using HexIDE.Debugging;

namespace HexIDE.Tests.Infrastructure;

public class SourcePathsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Linked_parents_match_but_different_files_do_not(bool useUris)
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-paths-" + Guid.NewGuid());
        var real = Path.Combine(directory, "real");
        var link = Path.Combine(directory, "link");
        Directory.CreateDirectory(Path.Combine(real, "nested"));
        try
        {
            Directory.CreateSymbolicLink(link, real);
            var uri = new Uri(Path.Combine(real, "nested", "Module.bas"));
            var linked = Path.Combine(link, "nested", "Module.bas");
            var other = Path.Combine(link, "nested", "Other.bas");
            if (useUris)
            {
                SourcePaths.SameSourcePath(uri, new Uri(linked)).Should().BeTrue();
                SourcePaths.SameSourcePath(uri, new Uri(other)).Should().BeFalse();
            }
            else
            {
                SourcePaths.SameSourcePath(uri.AbsoluteUri, linked).Should().BeTrue();
                SourcePaths.SameSourcePath(uri.AbsoluteUri, other).Should().BeFalse();
            }
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link);
            Directory.Delete(directory, true);
        }
    }

    // A member's folder can become a link to another computer after its project loads. Matching a server's location against
    // the members resolved each member's path through its links, which reached the host: measured for #6908 with a SYN to
    // port 445 on Go to Definition into a header the project doesn't hold, and the thread in GetFullPath under
    // SameSourcePath's Resolve. The stand-in is #6906's: a link to C:\ whose C:\PROGRA~1 the walk can't read. Main
    // resolves the member through it and finds the location's file.
    public static bool CanStandInWithAFile => HexIDE.Tests.Projects.PostLoadLinkReachTests.CanStandIn
        && Directory.EnumerateFiles(@"C:\PROGRA~1").Any();

    [Fact(Skip = @"Needs symbolic links on Windows, C:\PROGRA~1 as a short name, and a file in it",
        SkipUnless = nameof(CanStandInWithAFile))]
    public void A_member_through_a_link_off_this_computer_is_not_resolved()
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        var directory = Path.Combine(Path.GetTempPath(), "hexide-paths-" + Guid.NewGuid());
        var link = Path.Combine(directory, "L");
        Directory.CreateDirectory(directory);
        try
        {
            Directory.CreateSymbolicLink(link, @"C:\");
            var file = Directory.EnumerateFiles(@"C:\PROGRA~1").First();
            var member = Path.Combine(link, "PROGRA~1", Path.GetFileName(file));
            var location = new Uri(Path.Combine(Path.GetFullPath(@"C:\PROGRA~1"), Path.GetFileName(file))).AbsoluteUri;
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(@"C:\PROGRA~1", StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributesOf(path);

            SourcePaths.SameSourcePath(location, member).Should().BeFalse(
                "the member leads off this computer, so it is compared by its spelling and not resolved");
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
            if (Directory.Exists(link)) Directory.Delete(link);
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Non_file_uris_match_only_exactly()
    {
        SourcePaths.SameSourcePath(new Uri("untitled:Module1"), new Uri("untitled:Module1")).Should().BeTrue();
        SourcePaths.SameSourcePath(new Uri("untitled:Module1"), new Uri("untitled:module1")).Should().Be(OperatingSystem.IsWindows());
        SourcePaths.SameSourcePath(new Uri("untitled:Module1"), new Uri("untitled:Module2")).Should().BeFalse();
        SourcePaths.SameSourcePath(new Uri("archive-entry:One"), new Uri("archive-entry:Two")).Should().BeFalse();
        SourcePaths.SameSourcePath(new Uri("untitled:Module%31"), new Uri("untitled:Module1")).Should().BeFalse();
    }

    [Fact]
    public void Missing_files_keep_the_exact_match()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "Module.bas");
        var uri = new Uri(path);
        SourcePaths.SameSourcePath(uri.AbsoluteUri, path).Should().BeTrue();
        SourcePaths.SameSourcePath(uri, new Uri(path)).Should().BeTrue();
        SourcePaths.SameSourcePath(uri.AbsoluteUri, path + ".other").Should().BeFalse();
        SourcePaths.SameSourcePath(uri, new Uri(path + ".other")).Should().BeFalse();
        SourcePaths.SameSourcePath(uri.AbsoluteUri, null).Should().BeFalse();
    }
}
