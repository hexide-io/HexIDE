namespace HexIDE.Tests.Infrastructure;

public sealed class TestRunDirectoryTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("hexide-sweep-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Theory]
    [InlineData("hexide-test-run-A.Tests-123-kq3x0f.2ab", 25, false)]
    [InlineData("hexide-test-run-A.Tests-123-Xy9Zq1", 25, false)]
    [InlineData("hexide-test-run-A.Tests-123-kq3x0f.2ab", 23, true)]
    // Another project's run, and folders that only look like one.
    [InlineData("hexide-test-run-B.A.Tests-123-kq3x0f.2ab", 25, true)]
    [InlineData("hexide-test-run-A.Tests-B-123-kq3x0f.2ab", 25, true)]
    [InlineData("hexide-test-run-A.Tests-notes", 25, true)]
    [InlineData("hexide-test-run-A.Tests-123-", 25, true)]
    [InlineData("unrelated", 25, true)]
    public void Sweeps_only_this_projects_runs_older_than_a_day(string name, int hoursOld, bool kept)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_temp, name));
        File.WriteAllText(Path.Combine(directory.FullName, "leftover.txt"), "from an earlier test run");
        directory.LastWriteTimeUtc = DateTime.UtcNow.AddHours(-hoursOld);

        TestRunDirectory.Sweep(_temp, "A.Tests");

        Directory.Exists(directory.FullName).Should().Be(kept);
    }

    [Fact]
    public void This_runs_folder_is_one_that_only_this_user_can_open()
    {
        if (!OperatingSystem.IsWindows())
            File.GetUnixFileMode(TestRunDirectory.Root)
                .Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        // The next run's sweep has to recognise it.
        var copy = Directory.CreateDirectory(Path.Combine(_temp, Path.GetFileName(TestRunDirectory.Root)));
        copy.LastWriteTimeUtc = DateTime.UtcNow.AddHours(-25);
        TestRunDirectory.Sweep(_temp, typeof(TestRunDirectory).Assembly.GetName().Name!);
        Directory.Exists(copy.FullName).Should().BeFalse();
    }
}
