using HexIDE.IDE;

namespace HexIDE.Integration.Tests;

public class TemporaryProfileTests
{
    [Fact]
    public void UserDataPath_is_redirected_under_the_temp_directory()
    {
        UserDataPath.IsRedirected.Should().BeTrue();
        var relative = Path.GetRelativePath(Path.GetTempPath(), UserDataPath.Directory);
        Path.IsPathRooted(relative).Should().BeFalse();
        relative.Should().NotBe("..");
        relative.Should().NotStartWith(".." + Path.DirectorySeparatorChar);
        relative.Should().NotBe(".");
    }

    [Fact]
    public void UserDataPath_is_under_this_projects_test_run()
    {
        var parts = Path.GetRelativePath(Path.GetTempPath(), UserDataPath.Directory).Split(Path.DirectorySeparatorChar);
        parts.Should().HaveCount(2);
        parts[0].Should().StartWith($"hexide-test-run-{typeof(TemporaryProfileTests).Assembly.GetName().Name}-{Environment.ProcessId}-");
        parts[1].Should().Be("HexIDE");
    }
}
