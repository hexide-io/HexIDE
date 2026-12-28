using System.Diagnostics;
using HexIDE.Runtime.Making;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>App.PrevInstance</c> in a made program (#8695). The rows are vb6.exe's own answers, SP6, native code
/// (docs/vb6-fidelity-oracle/the-app-object--and-the-difference-between-f5-and-a-compiled-exe.md).
/// </summary>
public class PreviousInstanceTests
{
    private static readonly DateTime Noon = new(2026, 12, 25, 12, 0, 0);

    private static PreviousInstance.Instance Copy(string path, int seconds, int id, int session = 1) =>
        new(path, session, Noon.AddSeconds(seconds), id);

    [Theory]
    [InlineData("/apps/Prev", 1, true)]      // the same file, started again
    [InlineData("/apps/x/Prev", 1, false)]   // its copy in another folder
    [InlineData("/apps/Renamed", 1, false)]  // its copy under another name
    [InlineData("/apps/Prev", 0, false)]     // the same file in another Windows session
    public void The_same_file_in_the_same_session_is_a_previous_instance(string second, int session, bool expected) =>
        Copy("/apps/Prev", 0, id: 40).Precedes(Copy(second, 1, id: 7, session)).Should().Be(expected);

    [Fact]
    public void The_first_has_none_though_the_second_is_running() =>
        Copy("/apps/Prev", 1, id: 7).Precedes(Copy("/apps/Prev", 0, id: 40)).Should().BeFalse();

    // Two that start in the same tick would otherwise both end, or both go on.
    [Fact]
    public void Only_one_of_two_that_start_together_has_one()
    {
        var (one, two) = (Copy("/apps/Prev", 0, id: 7), Copy("/apps/Prev", 0, id: 8));

        one.Precedes(two).Should().BeTrue();
        two.Precedes(one).Should().BeFalse();
        one.Precedes(one).Should().BeFalse();
    }

    [Fact]
    public void A_path_that_cant_be_read_is_no_match() =>
        new PreviousInstance.Instance(null, 1, Noon, 1).Precedes(new(null, 1, Noon.AddSeconds(1), 2)).Should().BeFalse();

    [WindowsOnlyFact]
    public void Letter_case_makes_no_difference_on_Windows() =>
        Copy(@"C:\Apps\PREV.exe", 0, id: 1).Precedes(Copy(@"c:\apps\Prev.exe", 1, id: 2)).Should().BeTrue();

    // This test's own process is the one that's running, and the program asked about is a later start of the same file.
    [Fact]
    public void A_running_process_is_found_by_its_file()
    {
        using var self = Process.GetCurrentProcess();
        var here = PreviousInstance.Of(self)!.Value;
        here.Path.Should().NotBeNullOrEmpty();
        var later = here with { Started = here.Started.AddDays(1), Id = 0 };

        PreviousInstance.Exists(later, self.ProcessName).Should().BeTrue();
        PreviousInstance.Exists(later with { Path = here.Path + "x" }, self.ProcessName).Should().BeFalse();
        PreviousInstance.Exists(here with { Started = here.Started.AddDays(-9999) }, self.ProcessName).Should().BeFalse();
    }
}
