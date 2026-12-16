using System.Text.RegularExpressions;
using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Off Windows, .NET's folder listing asks each link entry's target whether it is a folder, and a link to an automounted
/// network path had its host contacted by listing the folder that holds it (#7188, measured on Linux and macOS). The
/// listing here reads entry types from <c>readdir</c> instead. Nothing on disk records a followed stat, so these rows pin
/// what only a listing that never asks can answer: a link to a folder is a link and not a folder, since knowing it leads
/// to a folder would take asking its target. The traced runs on #7188 are the proof that nothing is contacted.
/// </summary>
public class FolderEntriesTests
{
    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    [Fact(Skip = "Windows lists without following a link, and reports a link to a folder as a folder", SkipUnless = nameof(NotOnWindows))]
    public void A_link_is_listed_as_a_link_whatever_it_leads_to()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7188-");
        try
        {
            var kinds = Fixture(dir);

            FolderEntries.List(dir).ToDictionary(e => Path.GetFileName(e.Path), e => (e.IsDirectory, e.IsLink))
                .Should().BeEquivalentTo(kinds);
        }
        finally { Directory.Delete(dir, true); }
    }

    // Some filesystems report no type, and then each entry's own attributes are read, a link as a link first: the seam is
    // never asked about a link, which would stat its target.
    [Fact(Skip = "readdir is the listing off Windows only", SkipUnless = nameof(NotOnWindows))]
    public void Entries_of_unknown_type_are_read_without_asking_about_a_link()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7188-");
        var entryType = FolderEntries.EntryType;
        var attributesOf = LocalPath.Attributes;
        var asked = new List<string>();
        try
        {
            var kinds = Fixture(dir);
            FolderEntries.EntryType = _ => 0;
            LocalPath.Attributes = path =>
            {
                asked.Add(path);
                return attributesOf(path);
            };

            FolderEntries.List(dir).ToDictionary(e => Path.GetFileName(e.Path), e => (e.IsDirectory, e.IsLink))
                .Should().BeEquivalentTo(kinds);
            asked.Select(p => Path.GetFileName(p)).Should().BeEquivalentTo(["folder", "file"]);
        }
        finally
        {
            FolderEntries.EntryType = entryType;
            LocalPath.Attributes = attributesOf;
            Directory.Delete(dir, true);
        }
    }

    // On a folder with no links, the listing is .NET's: the same paths, kinds and names, non-ASCII ones included.
    [Fact]
    public void A_folder_without_links_lists_as_dotnet_lists_it()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7188-");
        try
        {
            foreach (var name in new[] { "Ünïcödé", "日本語", "emoji-😀", "space name", "a.b.c" })
                File.WriteAllText(Path.Combine(dir, name), name);
            for (var i = 0; i < 2000; i++)
                File.WriteAllText(Path.Combine(dir, "file" + i + ".bas"), "");
            for (var i = 0; i < 20; i++)
                Directory.CreateDirectory(Path.Combine(dir, "folder" + i));

            var listed = FolderEntries.List(dir);

            listed.Should().HaveCount(2025);
            listed.Should().BeEquivalentTo(FolderEntries.ListManaged(dir));
            listed.Where(e => e.IsDirectory).Should().HaveCount(20);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_missing_folder_or_a_file_throws_as_dotnet_does()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7188-");
        try
        {
            var file = Path.Combine(dir, "file");
            File.WriteAllText(file, "");
            foreach (var path in new[] { Path.Combine(dir, "missing"), file })
            {
                var expected = FluentActions.Invoking(() => FolderEntries.ListManaged(path)).Should().Throw<Exception>().Which.GetType();
                FluentActions.Invoking(() => FolderEntries.List(path)).Should().Throw<Exception>().Which.Should().BeOfType(expected);
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    // The offsets were measured in 64-bit processes. A 32-bit glibc readdir puts the type and name at 10 and 11, where a read
    // at 18 and 19 would take a link for something else, so a 32-bit process lists with .NET, as Windows does.
    [Theory]
    [InlineData(true, false, true, 18, 19)]
    [InlineData(false, true, true, 20, 21)]
    [InlineData(true, false, false, null, null)]
    [InlineData(false, true, false, null, null)]
    [InlineData(false, false, true, null, null)]
    public void Native_offsets_are_read_only_where_they_were_measured(bool linux, bool macOS, bool is64BitProcess, int? typeAt, int? nameAt)
    {
        (int, int)? expected = typeAt is { } type ? (type, nameAt!.Value) : null;

        FolderEntries.Layout(linux, macOS, is64BitProcess).Should().Be(expected);
    }

    // The listings a project's folders meet go through FolderEntries; .NET's listing put back fails this row.
    [Theory]
    [InlineData("IDE/ProjectLocalState.cs")]
    [InlineData("IDE/CompoundSourceFolder.cs")]
    public void Project_state_folders_are_listed_without_dotnets_listing(string file)
    {
        var source = File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Core", file));
        Regex.Matches(source, @"\b(Directory\s*\.\s*(Enumerate\w*|Get(Files|Directories|FileSystemEntries))|Enumerate(Files|Directories|FileSystemInfos)|Get(Files|Directories|FileSystemInfos))\s*\(")
            .Select(m => m.Value).Should().BeEmpty();
        source.Should().Contain("FolderEntries.List(");
    }

    // A folder, a file, and three links: to the folder, to the file, and to nothing.
    private static Dictionary<string, (bool IsDirectory, bool IsLink)> Fixture(string dir)
    {
        var folder = Directory.CreateDirectory(Path.Combine(dir, "folder")).FullName;
        var file = Path.Combine(dir, "file");
        File.WriteAllText(file, "");
        Directory.CreateSymbolicLink(Path.Combine(dir, "to-folder"), folder);
        File.CreateSymbolicLink(Path.Combine(dir, "to-file"), file);
        File.CreateSymbolicLink(Path.Combine(dir, "dangling"), Path.Combine(dir, "nothing"));
        return new()
        {
            ["folder"] = (true, false),
            ["file"] = (false, false),
            ["to-folder"] = (false, true),
            ["to-file"] = (false, true),
            ["dangling"] = (false, true),
        };
    }
}
