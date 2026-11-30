using HexIDE.Projects;

namespace HexIDE.Tests.Projects;

/// <summary>
/// The IDE reads a designer file's companion when it reloads a form, adds a file and hashes a shared file, and each asks
/// <see cref="ProjectService.CompanionReachable"/> first (#5946). The companion can be a link, and reading one to a share
/// has Windows connect to the host, offering the signed-in account's credentials.
/// </summary>
public sealed class CompanionReachableTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("hexide-companion-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
    }

    [WindowsOnlyFact]
    public void A_companion_linked_to_a_share_is_not_reachable()
    {
        var link = Path.Combine(dir, "Form1.frx");
        File.CreateSymbolicLink(link, @"\\192.0.2.1\hexide\Form1.frx");

        ProjectService.CompanionReachable(link).Should().BeFalse();
    }

    [Fact]
    public void A_local_companion_is_reachable_and_so_is_one_not_there_yet()
    {
        var local = Path.Combine(dir, "Form1.frx");
        File.WriteAllBytes(local, []);

        ProjectService.CompanionReachable(local).Should().BeTrue();
        ProjectService.CompanionReachable(Path.Combine(dir, "Form2.frx")).Should().BeTrue();
    }
}
