using HexIDE.Projects;

namespace HexIDE.Tests.Projects;

/// <summary>
/// The IDE reads a designer file's companion when it reloads a form, adds a file and hashes a shared file, and each asks
/// <see cref="ProjectService.CompanionReachable"/> first (#5946). The companion can be a link, and reading one to a share
/// has Windows connect to the host, offering the signed-in account's credentials. A companion on the share its project was
/// opened from is read as before: hexide-sign found the first version refused those too.
/// </summary>
public sealed class CompanionReachableTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("hexide-companion-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
    }

    /// <summary>A local path as the machine's own administrative share shows it, as hexide-sign measured through it.</summary>
    internal static string OnShare(string path) => @"\\localhost\" + path[0] + "$" + path[2..];

    public static bool AdminShareAnswers => OperatingSystem.IsWindows() && Directory.Exists(OnShare(Path.GetTempPath()));

    [WindowsOnlyFact]
    public void A_companion_linked_to_a_share_is_not_reachable()
    {
        var link = Path.Combine(dir, "Form1.frx");
        File.CreateSymbolicLink(link, @"\\192.0.2.1\hexide\Form1.frx");

        ProjectService.CompanionReachable(link, dir).Should().BeFalse();
    }

    // The watcher reads every changed file in a project's folder, a companion's included. A record of what it read shows a
    // link to a share is left unread; timing can't, since Windows remembers a host that didn't answer and fails fast after.
    [WindowsOnlyFact]
    public void The_watcher_leaves_a_changed_file_linked_to_a_share_unread()
    {
        var link = Path.Combine(dir, "Form1.frx");
        File.CreateSymbolicLink(link, @"\\192.0.2.1\hexide\Form1.frx");
        var local = Path.Combine(dir, "Module1.bas");
        File.WriteAllText(local, "x");
        var read = new List<string>();
        var original = HexIDE.IDE.FileWatcherService.ReadBytes;
        HexIDE.IDE.FileWatcherService.ReadBytes = path => { read.Add(path); return original(path); };
        try
        {
            HexIDE.IDE.FileWatcherService.TryReadAllBytes(link, out var linked).Should().BeFalse();
            linked.Should().BeEmpty();
            HexIDE.IDE.FileWatcherService.TryReadAllBytes(local, out var bytes).Should().BeTrue();
            bytes.Should().Equal((byte)'x');
        }
        finally { HexIDE.IDE.FileWatcherService.ReadBytes = original; }

        read.Should().Equal(local);
    }

    [Fact]
    public void A_local_companion_is_reachable_and_so_is_one_not_there_yet()
    {
        var local = Path.Combine(dir, "Form1.frx");
        File.WriteAllBytes(local, []);

        ProjectService.CompanionReachable(local, dir).Should().BeTrue();
        ProjectService.CompanionReachable(Path.Combine(dir, "Form2.frx"), dir).Should().BeTrue();
        ProjectService.CompanionReachable(local, null).Should().BeTrue("a project not saved yet still reads a local file");
    }

    // A project opened from a share has reached that host already, so its own companions, and a changed file the watcher sees
    // in its folder there, are read as before.
    [Fact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public void A_companion_on_the_share_its_project_was_opened_from_is_read()
    {
        File.WriteAllBytes(Path.Combine(dir, "Form1.frx"), [1, 2, 3]);
        var folder = OnShare(dir);
        var companion = Path.Combine(folder, "Form1.frx");

        ProjectService.CompanionReachable(companion, folder).Should().BeTrue();
        HexIDE.IDE.FileWatcherService.TryReadAllBytes(companion, out var bytes).Should().BeTrue();
        bytes.Should().Equal(1, 2, 3);
    }
}
