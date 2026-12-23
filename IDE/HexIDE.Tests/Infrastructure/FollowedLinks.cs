using System.Diagnostics;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// Records whether anything followed a symbolic link, on Linux, with no hook in the code under test (#7804). Following one,
/// even to ask whether what it names is there, updates the link's own access time. Listing its folder, or reading the link's own
/// attributes, doesn't (measured 2026-12-22). Checking the outcome alone isn't enough: a file opened and then refused
/// looks the same as one never opened.
/// </summary>
internal sealed class FollowedLinks
{
    public static bool OnLinux => OperatingSystem.IsLinux();

    private readonly List<(string Link, string Accessed)> _links = [];

    /// <summary>Starts recording for a link that was just made.</summary>
    public void Watch(string link)
    {
        // The clock behind file times ticks every few milliseconds, so a follow in the same tick would leave no mark.
        Thread.Sleep(30);
        _links.Add((link, Accessed(link)));
    }

    /// <summary>The watched links something has followed since. Fails when this disk wouldn't have recorded one.</summary>
    public IReadOnlyList<string> Followed()
    {
        var followed = _links.Where(watched => Accessed(watched.Link) != watched.Accessed).Select(watched => watched.Link).ToList();
        foreach (var (link, accessed) in _links.Where(watched => !followed.Contains(watched.Link)))
        {
            _ = File.Exists(link);
            Accessed(link).Should().NotBe(accessed, "following {0} must leave a mark, or this test proves nothing here", link);
        }
        return followed;
    }

    private static string Accessed(string link)
    {
        using var stat = Process.Start(new ProcessStartInfo("stat", ["-c", "%x", link]) { RedirectStandardOutput = true })!;
        var time = stat.StandardOutput.ReadToEnd();
        stat.WaitForExit();
        stat.ExitCode.Should().Be(0);
        return time;
    }
}
