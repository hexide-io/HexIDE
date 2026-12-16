using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Recovery copies are found by their names, matched as written, in place of .NET's pattern match on a listing that
/// asked each link where it leads (#7215). For a name with no wildcard character the two must find the same files,
/// case included, on each platform; the save rows in <c>AtomicFileWriterRecoveryCopiesTests</c> and
/// <c>ProjectWriteSafetyTests</c> pin that links are left out.
/// </summary>
public class RecoveryCopiesTests
{
    [Theory]
    [InlineData(".", ".recovery")]
    [InlineData(".hexide-recovery-", "")]
    public void Copies_are_the_files_dotnet_matched(string marker, string suffix)
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7215-");
        try
        {
            var path = Path.Combine(dir, "Settings.json");
            string[] names =
            [
                "Settings.json.a1.recovery", "settings.JSON.b2.recovery", "Settings.json..recovery", "Settings.json.recovery",
                "Settings.json.c3.RECOVERY", "Settings.json.d4.recovery.bak", "xSettings.json.e5.recovery",
                "Settings.jsonx.f6.recovery", "Settings.json.hexide-recovery-g7", "Settings.json.hexide-recovery-",
                "settings.json.HEXIDE-RECOVERY-h8", "Settings.json.hexide-recoveryi9", "Settings.json.a1.recovery.hexide-recovery-j0",
            ];
            foreach (var name in names)
                File.WriteAllText(Path.Combine(dir, name), name);
            Directory.CreateDirectory(Path.Combine(dir, "Settings.json.folder.recovery"));
            Directory.CreateDirectory(Path.Combine(dir, "Settings.json.hexide-recovery-folder"));

            var found = RecoveryCopies.Stale(path, marker, suffix, kept: 0).Select(file => file.Name);

            found.Should().NotBeEmpty().And.BeEquivalentTo(
                Directory.GetFiles(dir, "Settings.json" + marker + "*" + suffix).Select(Path.GetFileName));
        }
        finally { Directory.Delete(dir, true); }
    }

    // The newest are kept, by their modification times.
    [Fact]
    public void The_newest_are_kept_and_the_rest_returned_newest_first()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7215-");
        try
        {
            var path = Path.Combine(dir, "Form1.frm");
            for (var age = 1; age <= 4; age++)
            {
                var copy = path + ".copy" + age + ".recovery";
                File.WriteAllText(copy, "");
                File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddHours(-age));
            }

            RecoveryCopies.Stale(path, ".", ".recovery", kept: 1).Select(file => file.Name)
                .Should().Equal("Form1.frm.copy2.recovery", "Form1.frm.copy3.recovery", "Form1.frm.copy4.recovery");
        }
        finally { Directory.Delete(dir, true); }
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    // Off Windows a file's name may hold a wildcard character, and .NET took it as part of the pattern: saving "a*b" pruned
    // "aXb"'s copies too. The name is matched as written.
    [Fact(Skip = "A Windows file name can't hold a wildcard character", SkipUnless = nameof(NotOnWindows))]
    public void A_name_holding_a_wildcard_matches_only_itself()
    {
        var dir = ResolvedTemp.CreateDirectory("hexide-7215-");
        try
        {
            foreach (var name in new[] { "a*b.1.recovery", "aXb.2.recovery", "a?b.3.recovery", "aXXb.4.recovery" })
                File.WriteAllText(Path.Combine(dir, name), "");

            RecoveryCopies.Stale(Path.Combine(dir, "a*b"), ".", ".recovery", kept: 0).Select(file => file.Name)
                .Should().Equal("a*b.1.recovery");
            RecoveryCopies.Stale(Path.Combine(dir, "a?b"), ".", ".recovery", kept: 0).Select(file => file.Name)
                .Should().Equal("a?b.3.recovery");
            Directory.GetFiles(dir, "a*b.*.recovery").Should().HaveCount(4, ".NET's pattern took the name's * as a wildcard");
        }
        finally { Directory.Delete(dir, true); }
    }
}
