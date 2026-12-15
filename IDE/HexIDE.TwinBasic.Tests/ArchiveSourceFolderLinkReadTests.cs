using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.TwinBasic.Tests;

/// <summary>Classes that swap the process-wide <see cref="LocalPath"/> seams run alone, after the parallel ones.</summary>
[CollectionDefinition(DisableParallelization = true)]
public sealed class LocalPathSeamCollection;

/// <summary>
/// Off Windows, reading a link's attributes, or asking whether it exists, stats its target as well. A target on an
/// automounted network path was contacted before the sync refused the link: measured on Linux and macOS for each managed
/// path below (#7175). Here each one is made a link to a folder of the test's own, and every attribute read is recorded.
/// The sync refuses the link having asked about the folder that holds it and nothing about the link, whose target a read
/// of its attributes would have stat'ed.
/// </summary>
[Collection<LocalPathSeamCollection>]
public sealed class ArchiveSourceFolderLinkReadTests : IDisposable
{
    private readonly string directory = Path.Combine(ResolvedTemp.Root, "hexide-7175-" + Guid.NewGuid().ToString("N"));
    private readonly Func<string, FileAttributes> attributesOf = LocalPath.Attributes;
    private readonly ConcurrentQueue<string> asked = new();
    private string Source => Path.Combine(directory, "project.twinproj");
    private string Root => Path.Combine(directory, ".hexide");

    public ArchiveSourceFolderLinkReadTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        LocalPath.Attributes = attributesOf;
        Directory.Delete(directory, recursive: true);
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    // The migration record's name, as the sync makes it.
    private const string Record = "record";

    [Theory(Skip = "Windows reads a link's own attributes without following it", SkipUnless = nameof(NotOnWindows))]
    [InlineData(".sync", true, false)]
    [InlineData(".manifests", true, false)]
    [InlineData("project.twinproj", true, false)]
    [InlineData(".sync/project.twinproj", true, false)]
    [InlineData(".sync/project.twinproj/baseline.json", false, false)]
    [InlineData(".sync/project.twinproj/pending.json", false, false)]
    [InlineData(".sync/project.twinproj/owner", false, false)]
    [InlineData(".sync/project.twinproj/.gitignore", false, false)]
    [InlineData(Record, false, false)]
    [InlineData(".twinproj-sync", true, true)]
    [InlineData(".twinproj", true, true)]
    public void A_managed_path_made_a_link_is_refused_without_its_attributes_being_read(string managed, bool folder, bool legacy)
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "impexp.twinproj"), Source);
        // A legacy folder is met before any state of the current layout exists.
        if (legacy) Directory.CreateDirectory(Root);
        else Sync();
        var link = managed == Record
            ? Path.Combine(Root, ".sync-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("PROJECT.TWINPROJ"))) + ".migration.json")
            : Path.Combine([Root, .. managed.Split('/')]);
        var away = Directory.CreateDirectory(Path.Combine(directory, "away")).FullName;
        File.WriteAllText(Path.Combine(away, "file"), "away");
        if (Directory.Exists(link)) Directory.Move(link, link + ".real");
        else if (File.Exists(link)) File.Move(link, link + ".real");
        if (folder) Directory.CreateSymbolicLink(link, away);
        else File.CreateSymbolicLink(link, Path.Combine(away, "file"));
        LocalPath.Attributes = path =>
        {
            asked.Enqueue(path);
            return attributesOf(path);
        };

        FluentActions.Invoking(Sync).Should().ThrowExactly<IOException>()
            .WithMessage($"Symbolic links and reparse points are not supported in managed paths: {link}. Existing data is retained.");
        asked.Should().Contain(Path.GetDirectoryName(link)!, "each part above the link is read through the seam");
        asked.Should().NotContain(path => path == link || path.StartsWith(link + Path.DirectorySeparatorChar, StringComparison.Ordinal),
            "reading the link's attributes would stat its target");
    }

    private void Sync() => new ArchiveSourceFolder().Synchronize(Source, TestContext.Current.CancellationToken);
}
