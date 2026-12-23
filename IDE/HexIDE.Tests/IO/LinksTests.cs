using System.IO;
using HexIDE.IDE.Profiles;
using HexIDE.IO;
using HexIDE.Printing;

namespace HexIDE.Tests.IO;

/// <summary>
/// Whether a path is a link, for every check that refuses to follow one. "Not a link" is what lets a caller go on, so it must never be
/// said of a link that couldn't be looked at.
/// </summary>
public sealed class LinksTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("hexide-links-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;

    // A path of exactly this many characters, whose folders are there.
    private string PathOf(int length)
    {
        var folder = root;
        while (length - folder.Length > 60)
            folder = Path.Join(folder, new string('d', 40));
        Directory.CreateDirectory(folder);
        var path = Path.Join(folder, new string('f', length - folder.Length - 1));
        path.Should().HaveLength(length);
        return path;
    }

    // Windows finds a path of up to 259 characters as it's written, and says a longer one isn't there.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    [InlineData(200, false)]
    [InlineData(259, false)]
    [InlineData(260, false)]
    [InlineData(261, false)]
    [InlineData(400, false)]
    [InlineData(200, true)]
    [InlineData(259, true)]
    [InlineData(260, true)]
    [InlineData(261, true)]
    [InlineData(400, true)]
    public void A_link_is_one_however_long_its_path_is(int length, bool toFolder)
    {
        var path = PathOf(length);
        var target = Path.Join(root, "target");
        if (toFolder)
        {
            Directory.CreateDirectory(target);
            Directory.CreateSymbolicLink(path, target);
        }
        else
        {
            File.WriteAllText(target, "x");
            File.CreateSymbolicLink(path, target);
        }

        Links.IsLink(path).Should().BeTrue();
        // One that leads nowhere is a link too, and one named with a separator at its end is the link itself (#7189).
        Links.IsLink(path + Path.DirectorySeparatorChar).Should().BeTrue();
        if (toFolder) Directory.Delete(target); else File.Delete(target);
        Links.IsLink(path).Should().BeTrue();
    }

    [Theory]
    [InlineData(200)]
    [InlineData(259)]
    [InlineData(260)]
    [InlineData(400)]
    public void What_isnt_a_link_isnt_one_however_long_its_path_is(int length)
    {
        var path = PathOf(length);
        Links.IsLink(path).Should().BeFalse("nothing is there");
        Links.IsLink(Path.Join(path, "within")).Should().BeFalse("nor is the folder it would be in");
        File.WriteAllText(path, "x");
        Links.IsLink(path).Should().BeFalse();
        Links.IsLink(Path.GetDirectoryName(path)!).Should().BeFalse();
        File.Delete(path);
        Directory.CreateDirectory(path);
        Links.IsLink(path).Should().BeFalse();
    }

    // Spelled for a long path already, as a caller may have it.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateLinksOnWindows))]
    [InlineData(200)]
    [InlineData(400)]
    public void A_path_with_the_long_path_prefix_is_the_same_path(int length)
    {
        var path = PathOf(length);
        File.WriteAllText(Path.Join(root, "target"), "x");
        File.CreateSymbolicLink(path, Path.Join(root, "target"));

        Links.IsLink(@"\\?\" + path).Should().BeTrue();
        Links.IsLink(@"\\?\" + Path.GetDirectoryName(path)).Should().BeFalse();
    }

    public static bool CanCreateLinksOnWindows => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    // The same folder reached as a share, through this machine's own name for its drives.
    [Fact(Skip = "Needs symbolic links, and this machine's drives shared with itself, as an administrator's are", SkipUnless = nameof(SharesItsDrives))]
    public void A_link_on_a_share_is_one_at_a_long_path()
    {
        var path = PathOf(400);
        File.WriteAllText(Path.Join(root, "target"), "x");
        File.CreateSymbolicLink(path, Path.Join(root, "target"));
        var shared = $@"\\localhost\{path[0]}$\{path[3..]}";

        Links.IsLink(shared).Should().BeTrue();
    }

    public static bool SharesItsDrives => CanCreateLinksOnWindows && Directory.Exists($@"\\localhost\{Path.GetTempPath()[0]}$\");

    // These open a path with calls of their own, which don't spell a long one for Windows. So they refuse it, and use nothing there.
    [Theory(Skip = "Windows only", SkipUnless = nameof(OnWindows))]
    [InlineData(260)]
    [InlineData(400)]
    public void The_printed_documents_folder_and_a_profile_bundle_are_refused_at_a_long_path(int length)
    {
        var folder = PathOf(length);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Join(folder, "theme.json"), "{}");

        FluentActions.Invoking(() => PinnedFolder.Pin(folder, refuseLink: true)).Should().Throw<PrintedDocumentsFolderException>();
        FluentActions.Invoking(() => ProfileFileReader.Read(folder, "theme.json")).Should().Throw<InvalidDataException>()
            .WithMessage("UnreadablePath");
    }

    // A bundle's own folder is short here, and the way to the link in it is long.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public void A_link_at_a_long_path_in_a_profile_bundle_is_refused()
    {
        var link = PathOf(400);
        var reference = Path.GetRelativePath(root, link).Replace(Path.DirectorySeparatorChar, '/');
        File.WriteAllText(link, "{}");
        ProfileFileReader.Read(root, reference).Should().HaveCount(2, "a file there is read");
        File.Move(link, Path.Join(root, "target"));
        File.CreateSymbolicLink(link, Path.Join(root, "target"));

        FluentActions.Invoking(() => ProfileFileReader.Read(root, reference)).Should().Throw<InvalidDataException>().WithMessage("UnsafePath");
    }

    // Something is there, and it can't be looked at: that's an error, never "not a link".
    [Fact(Skip = "Windows only", SkipUnless = nameof(OnWindows))]
    public void What_cant_be_looked_at_is_an_error() =>
        FluentActions.Invoking(() => Links.IsLink(Path.Join(root, "a<b"))).Should().Throw<IOException>();

    public static bool OnWindows => OperatingSystem.IsWindows();
}
