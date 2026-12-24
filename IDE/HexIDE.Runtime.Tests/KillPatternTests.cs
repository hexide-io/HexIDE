using System.IO;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What <c>Kill</c> deletes for each pattern, against what vb6.exe deletes from the same folder (SP6, native and p-code,
/// 2026-12-23, docs/vb6-fidelity-oracle/filesystem.md, "Every pattern, through Kill and Dir"). Deleting a file VB6 keeps is data
/// loss, so that is what these hold (#7971). HexIDE still deletes fewer than VB6 for some patterns.
/// </summary>
public class KillPatternTests : BaseVBTestFixture, IDisposable
{
    private static readonly string[] Files =
    [
        "a", "ab", "abc", "a.txt", "ab.txt", "a.b.txt", "abc.d", "a.tar.gz", "log1.txt", "log12.txt", "log123.txt", "README",
        "page.html", "page.htm", "long file name.text", ".dot", "x y",
    ];

    // [pattern] the files vb6.exe deleted. The patterns that name an 8.3 short name are here too: *.htm took page.html.
    private const string DeletedByVb6 = """
        [*] (all)
        [*.*] (all)
        [*.] (all)
        [a*.] a|ab|abc|a.txt|ab.txt|a.b.txt|abc.d|a.tar.gz
        [?.] a
        [??.] a|ab
        [*..] (all)
        [a*..] a|ab|abc|a.txt|ab.txt|a.b.txt|abc.d|a.tar.gz
        [*. ] (all)
        [a*. ] a|ab|abc|a.txt|ab.txt|a.b.txt|abc.d|a.tar.gz
        [*.* ] (all)
        [* ] (all)
        [*.*.] (all)
        [*.*.*] (all)
        [a.*] a|a.txt|a.b.txt|a.tar.gz
        [a.*.] a|a.txt|a.b.txt|a.tar.gz
        [a?.] a|ab
        [ab.] ab
        [a.txt.] a.txt
        [a.txt ] a.txt
        [a. ] a
        [?] a
        [??] a|ab
        [???] a|ab|abc|x y
        [????????] a|ab|abc|README|.dot|x y
        [????????.???] (all)
        [?.*] a|a.txt|a.b.txt|a.tar.gz|.dot
        [??.*] a|ab|a.txt|ab.txt|a.b.txt|a.tar.gz|.dot
        [?.txt] a.txt
        [??.txt] a.txt|ab.txt
        [???.txt] a.txt|ab.txt
        [log?.txt] log1.txt
        [log??.txt] log1.txt|log12.txt
        [log???.txt] log1.txt|log12.txt|log123.txt
        [log?.*] log1.txt
        [log*.t?t] log1.txt|log12.txt|log123.txt
        [README.*] README
        [readme.*] README
        [README.] README
        [README?] README
        [README.?] README
        [abc.?] abc|abc.d
        [abc.??] abc|abc.d
        [abc.*] abc|abc.d
        [a*b] ab
        [a*b*] ab|abc|ab.txt|a.b.txt|abc.d
        [*b] ab
        [*a*] a|ab|abc|a.txt|ab.txt|a.b.txt|abc.d|a.tar.gz|README|page.html|page.htm|long file name.text|x y
        [*.t*] a.txt|ab.txt|a.b.txt|a.tar.gz|log1.txt|log12.txt|log123.txt|long file name.text
        [*.txt] a.txt|ab.txt|a.b.txt|log1.txt|log12.txt|log123.txt
        [*.TXT] a.txt|ab.txt|a.b.txt|log1.txt|log12.txt|log123.txt
        [*.htm] page.html|page.htm
        [*.html] page.html
        [*.htm?] page.html|page.htm
        [*.ht*] page.html|page.htm
        [page.htm?] page.html|page.htm
        [*.text] long file name.text
        [*.tex] long file name.text
        [long*] long file name.text
        [longfi*] long file name.text
        [LONGFI~1.TEX] long file name.text
        [*~*] a.b.txt|a.tar.gz|page.html|long file name.text|.dot|x y
        [*.gz] a.tar.gz
        [*.tar] (none)
        [*.tar.*] a.tar.gz
        [a.tar*] a.tar.gz
        [*.d*] abc.d|.dot
        [.*] .dot
        [.dot] .dot
        [*.dot] .dot
        [.d?t] .dot
        [x y] x y
        [x?y] x y
        [x *] x y
        [*.*?] (all)
        [*?] (all)
        [?*] (all)
        [*?.] (all)
        [**] (all)
        [*.**] (all)
        [<] a|ab|abc|README|.dot|x y
        [<.txt] a.txt|ab.txt|a.b.txt|log1.txt|log12.txt|log123.txt
        [>] a
        [>>>] a|ab|abc|x y
        [a"txt] a.txt
        [a|b] (none)
        [nothing*] (none)
        [*.zzz] (none)
        """;

    // Where HexIDE still deletes fewer files than VB6 (#8019), and a short name, which a drive need not keep.
    private static readonly HashSet<string> DeletesFewer =
    [
        "??.", "*.*.*", "a.*", "a.*.", "a?.", "??", "???", "????????", "????????.???", "?.*", "??.*", "??.txt", "???.txt",
        "log??.txt", "log???.txt", "README.*", "readme.*", "README?", "README.?", "abc.?", "abc.??", "abc.*", "*a*",
        "*.htm", "*.htm?", "page.htm?", "*.tex", "longfi*", "*~*", "*.*?", "*.**", "<", "<.txt", ">", ">>>", "a\"txt",
        "LONGFI~1.TEX",
    ];

    private readonly string dir = Directory.CreateTempSubdirectory("hexide-kill-").FullName;

    public KillPatternTests()
    {
        foreach (var name in Files)
            File.WriteAllText(Path.Combine(dir, name), name);
    }

    public void Dispose() => Directory.Delete(dir, true);

    public static TheoryData<string, string> Rows()
    {
        var rows = new TheoryData<string, string>();
        foreach (var line in DeletedByVb6.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var close = line.LastIndexOf("] ", StringComparison.Ordinal);
            rows.Add(line[1..close], line[(close + 2)..]);
        }
        return rows;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task Kill_deletes_nothing_that_vb6_keeps(string pattern, string deletedByVb6)
    {
        string[] expected = deletedByVb6 switch { "(all)" => Files, "(none)" => [], _ => deletedByVb6.Split('|') };
        await Kill(pattern);
        var deleted = Files.Except(Left()).ToArray();
        deleted.Should().BeSubsetOf(expected);
        // Windows drops the dots and spaces at the end of a name, so the patterns that end in one differ elsewhere.
        if (OperatingSystem.IsWindows() && !DeletesFewer.Contains(pattern))
            deleted.Should().BeEquivalentTo(expected);
    }

    [Theory]
    [InlineData("???.txt", "a.b.txt")]
    [InlineData("????????", "a.tar.gz")]
    [InlineData("????????", "log1.txt")]
    [InlineData("????????", "page.htm")]
    public async Task A_question_mark_does_not_match_a_dot(string pattern, string kept)
    {
        await Run($"""
            Dim n As String, s As String
            n = Dir("{dir}\{pattern}")
            Do While n <> ""
                s = s & "|" & n & "|"
                n = Dir
            Loop
            Debug.Print InStr(s, "|{kept}|") = 0
            """);
        AssertDebugLog([true]);
        await Kill(pattern);
        Left().Should().Contain(kept);
    }

    [Theory]
    [InlineData("???.txt", "axb.txt")]
    [InlineData("????????", "abcdefgh")]
    [InlineData("?*", ".dot")]
    [InlineData("??*", "a.txt")]
    public async Task A_question_mark_matches_any_other_character_and_anything_before_a_star(string pattern, string listed)
    {
        foreach (var name in new[] { "axb.txt", "abcdefgh" })
            File.WriteAllText(Path.Combine(dir, name), name);
        (await Listed(pattern)).Should().Contain(listed);
    }

    public static bool TellsCaseApart => OperatingSystem.IsLinux();

    [Fact(Skip = "Needs a file system that tells case apart", SkipUnless = nameof(TellsCaseApart))]
    public async Task A_name_a_folder_spells_deletes_no_other_spelling()
    {
        Directory.CreateDirectory(Path.Combine(dir, "readme"));
        await Kill("readme");
        Left().Should().Contain("README");
        (await Listed("readme")).Should().BeEmpty();
    }

    // A pattern takes both spellings, since it ignores case as VB6's does. A name takes the one it spells, or neither.
    [Theory(Skip = "Needs a file system that tells case apart", SkipUnless = nameof(TellsCaseApart))]
    [InlineData("read*", "")]
    [InlineData("READM?", "")]
    [InlineData("readme", "README")]
    [InlineData("README", "readme")]
    [InlineData("ReadMe", "README|readme")]
    public async Task Two_files_that_differ_only_in_case_go_together_for_a_pattern_and_never_for_a_name(string pattern, string left)
    {
        File.WriteAllText(Path.Combine(dir, "readme"), "lower");
        await Kill(pattern);
        string.Join("|", Left().Where(name => name.Equals("readme", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)).Should().Be(left);
    }

    [Fact(Skip = "Needs a file system that tells case apart", SkipUnless = nameof(TellsCaseApart))]
    public async Task Dir_lists_the_file_a_name_spells_and_not_another_spelling()
    {
        File.WriteAllText(Path.Combine(dir, "readme"), "lower");
        (await Listed("readme")).Should().Equal("readme");
        (await Listed("ReadMe")).Should().BeEquivalentTo("readme", "README");
    }

    // Windows allows no line feed in a name.
    [Fact(Skip = "Needs a file system that allows a line feed in a name", SkipUnless = nameof(TellsCaseApart))]
    public async Task A_question_mark_does_not_match_a_line_feed()
    {
        File.WriteAllText(Path.Combine(dir, "a\nb.txt"), "");
        await Kill("???.txt");
        Left().Should().Contain("a\nb.txt");
    }

    [Fact]
    public async Task A_name_deletes_the_file_it_spells_and_not_another_spelling()
    {
        File.WriteAllText(Path.Combine(dir, "readme"), "lower");
        var both = Left().Length == Files.Length + 1; // One file where the file system ignores case, as Windows' does.
        await Kill("readme");
        Left().Should().NotContain("readme");
        Left().Contains("README").Should().Be(both);
    }

    // What Dir lists, hidden files too, as .dot is one off Windows.
    private async Task<string[]> Listed(string pattern)
    {
        await Run($"""
            Dim n As String, s As String
            n = Dir("{dir}\{pattern}", vbHidden)
            Do While n <> ""
                s = s & n & "|"
                n = Dir
            Loop
            Debug.Print s
            """);
        return ((string)debug[^1].Value!).Split('|', StringSplitOptions.RemoveEmptyEntries);
    }

    private Task Kill(string pattern) =>
        Run($"On Error Resume Next\nKill \"{dir}\\{pattern.Replace("\"", "\"\"")}\"");

    private string[] Left() => Directory.EnumerateFiles(dir, "*", new EnumerationOptions { AttributesToSkip = 0 })
        .Select(path => Path.GetFileName(path)).ToArray();
}
