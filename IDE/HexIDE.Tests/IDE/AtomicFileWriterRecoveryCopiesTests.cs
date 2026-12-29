using System.Text;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.IDE;

public sealed class AtomicFileWriterRecoveryCopiesTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "hexide-recovery-" + Guid.NewGuid().ToString("N"));

    public AtomicFileWriterRecoveryCopiesTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Saving_the_same_content_leaves_no_copy()
    {
        var path = Path.Combine(_directory, "settings.json");
        AtomicFileWriter.WriteRecoverableText(path, "same");
        AtomicFileWriter.WriteRecoverableText(path, "same");
        Directory.GetFiles(_directory, "*.recovery").Should().BeEmpty();
    }

    [Fact]
    public void Only_the_newest_copies_are_kept()
    {
        var path = Path.Combine(_directory, "settings.json");
        AtomicFileWriter.WriteRecoverableText(path, "version 0");
        for (var save = 1; save <= 8; save++)
        {
            foreach (var copy in Directory.GetFiles(_directory, "*.recovery"))
                File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(copy).AddMinutes(-1));
            AtomicFileWriter.WriteRecoverableText(path, "version " + save);
        }
        Directory.GetFiles(_directory, "*.recovery").Select(copy => File.ReadAllText(copy, Encoding.UTF8))
            .Should().BeEquivalentTo("version 3", "version 4", "version 5", "version 6", "version 7");
    }

    private string Existing(string text)
    {
        var path = Path.Combine(_directory, "notes.txt");
        File.WriteAllText(path, text);
        return path;
    }

    private IEnumerable<string> Copies() => Directory.GetFiles(_directory, "*.recovery").Select(File.ReadAllText);

    // Another program writes the file while its old version is being copied (#8413).
    [Fact]
    public void A_version_that_comes_while_the_last_one_is_copied_gets_a_copy_too()
    {
        var path = Existing("old");
        var looks = 0;

        AtomicFileWriter.WriteRecoverableBytes(path, "mine"u8.ToArray(), null, _ =>
        {
            if (looks++ == 0) File.WriteAllText(path, "theirs");
            return true;
        }).Should().BeTrue();

        File.ReadAllText(path).Should().Be("mine");
        Copies().Should().BeEquivalentTo("old", "theirs");
    }

    [Fact]
    public void A_version_that_may_not_be_replaced_stays_and_nothing_is_left_beside_it()
    {
        var path = Existing("theirs");

        AtomicFileWriter.WriteRecoverableBytes(path, "mine"u8.ToArray(), null, found => found.Length == 0).Should().BeFalse();

        File.ReadAllText(path).Should().Be("theirs");
        Directory.GetFiles(_directory).Should().Equal(path);
    }

    [Fact]
    public void A_file_that_is_written_all_the_time_can_still_be_saved()
    {
        var path = Existing("old");
        var looks = 0;

        AtomicFileWriter.WriteRecoverableBytes(path, "mine"u8.ToArray(), null, _ =>
        {
            File.WriteAllText(path, "theirs " + looks++);
            return true;
        }).Should().BeTrue();

        File.ReadAllText(path).Should().Be("mine");
        Copies().Should().BeEquivalentTo("old", "theirs 0", "theirs 1", "theirs 2", "theirs 3");
    }

    // Each try left one, so a disk that was full got fuller.
    [Fact]
    public void A_write_that_fails_leaves_no_copy()
    {
        var path = Existing("old");
        AtomicFileWriter.OpenStream.Value = _ => throw new IOException("Disk full");
        try
        {
            var write = () => AtomicFileWriter.WriteRecoverableText(path, "mine");
            write.Should().Throw<IOException>();
        }
        finally { AtomicFileWriter.OpenStream.Value = null; }

        File.ReadAllText(path).Should().Be("old");
        Directory.GetFiles(_directory).Should().Equal(path);
    }

    public static bool OffWindows => !OperatingSystem.IsWindows();

    // Nothing opens the new file for the look at the old one, so a read-only file's successor is read-only all along.
    [Fact(Skip = "Windows has no modes", SkipUnless = nameof(OffWindows))]
    public void The_new_file_has_its_final_rights_at_the_last_look()
    {
        if (OperatingSystem.IsWindows()) return;
        var path = Existing("old");
        File.SetUnixFileMode(path, UnixFileMode.UserRead);
        UnixFileMode? atTheLook = null;

        AtomicFileWriter.WriteRecoverableBytes(path, "mine"u8.ToArray(), null, _ =>
        {
            if (!OperatingSystem.IsWindows())
                atTheLook = File.GetUnixFileMode(Directory.GetFiles(_directory, "*.tmp").Should().ContainSingle().Subject);
            return true;
        }).Should().BeTrue();

        atTheLook.Should().Be(UnixFileMode.UserRead);
        File.GetUnixFileMode(path).Should().Be(UnixFileMode.UserRead);
    }

    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;

    public static bool LinksOffWindows => !OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    // A link named like a recovery copy isn't one the writer made (#7215). Five older copies, then two links, then the
    // save's own copy: counted as copies, the links would take two of the five places and three real copies would go.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public void A_link_named_like_a_copy_is_neither_counted_nor_removed()
    {
        var outside = Directory.CreateDirectory(_directory + "-outside").FullName;
        try
        {
            var path = Path.Combine(_directory, "settings.json");
            File.WriteAllText(path, "version 0");
            var links = LinksBeside(path, outside);

            AtomicFileWriter.WriteRecoverableText(path, "version 1");

            Directory.GetFiles(_directory, "*.recovery").Where(copy => new FileInfo(copy).LinkTarget is null)
                .Select(copy => File.ReadAllText(copy, Encoding.UTF8))
                .Should().BeEquivalentTo("version 0", "copy 1", "copy 2", "copy 3", "copy 4");
            links.Should().AllSatisfy(link => new FileInfo(link).LinkTarget.Should().NotBeNull());
            File.ReadAllText(Path.Combine(outside, "target.txt")).Should().Be("kept");
        }
        finally { Directory.Delete(outside, recursive: true); }
    }

    // Off Windows a link is asked where it leads by .NET's listing, and a link to an automounted network path had that
    // host contacted on each save (#7215, measured). With every entry's type unknown, each entry is read through the
    // attributes seam unless it is a link: the copies are, and the links never are.
    [Fact(Skip = "readdir is the listing off Windows only", SkipUnless = nameof(LinksOffWindows))]
    public void Copies_are_found_without_asking_about_a_link()
    {
        var outside = Directory.CreateDirectory(_directory + "-outside").FullName;
        var entryType = FolderEntries.EntryType;
        var attributesOf = LocalPath.Attributes;
        var asked = new List<string>();
        try
        {
            var path = Path.Combine(_directory, "settings.json");
            File.WriteAllText(path, "version 0");
            var links = LinksBeside(path, outside);
            var copies = Directory.GetFiles(_directory, "*.recovery").Where(copy => new FileInfo(copy).LinkTarget is null).ToList();
            FolderEntries.EntryType = _ => 0;
            LocalPath.Attributes = asking =>
            {
                asked.Add(asking);
                return attributesOf(asking);
            };

            AtomicFileWriter.WriteRecoverableText(path, "version 1");

            asked.Should().Contain(copies);
            asked.Should().NotContain(links);
        }
        finally
        {
            FolderEntries.EntryType = entryType;
            LocalPath.Attributes = attributesOf;
            Directory.Delete(outside, recursive: true);
        }
    }

    // Five copies an hour or more old, and beside them links named like copies: to a file, to a folder and to nothing.
    private static List<string> LinksBeside(string path, string outside)
    {
        for (var copy = 1; copy <= 5; copy++)
        {
            var name = path + "." + Guid.NewGuid().ToString("N") + ".recovery";
            File.WriteAllText(name, "copy " + copy);
            File.SetLastWriteTimeUtc(name, DateTime.UtcNow.AddHours(-copy));
        }
        File.WriteAllText(Path.Combine(outside, "target.txt"), "kept");
        List<string> links = [path + ".file.recovery", path + ".folder.recovery", path + ".dangling.recovery"];
        File.CreateSymbolicLink(links[0], Path.Combine(outside, "target.txt"));
        Directory.CreateSymbolicLink(links[1], outside);
        File.CreateSymbolicLink(links[2], Path.Combine(outside, "missing.txt"));
        return links;
    }
}
