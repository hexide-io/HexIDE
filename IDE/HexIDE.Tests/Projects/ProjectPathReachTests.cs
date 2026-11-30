using HexIDE.IO;

namespace HexIDE.Tests.Projects;

/// <summary>
/// The paths a project or group file may not name, judged on their text before anything touches them (#5920). Each row is
/// a path as a project file writes it, so it is a literal with backslashes on every host.
/// </summary>
public class ProjectPathReachTests
{
    [Theory]
    [InlineData(@"\\server\share\Remote.vbp")]
    [InlineData(@"//server/share/Remote.vbp")]
    [InlineData(@"\/server\share\Remote.vbp")]
    [InlineData(@"\\?\C:\Projects\Local.vbp")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"\\192.0.2.1\hexide\Remote.vbp")]
    public void Another_computer_or_the_device_namespace_is_refused(string path)
    {
        ProjectPathReach.Of(path).Should().Be(ProjectPathReach.Refusal.Network);
    }

    [Theory]
    [InlineData(@"CON")]
    [InlineData(@"nul.vbp")]
    [InlineData(@"Sub\AUX\Inner.vbp")]
    [InlineData(@"lpt9.txt")]
    [InlineData(@"COM1.bas")]
    [InlineData("COM\u00B2.bas")]
    [InlineData(@"nul .vbp")]
    [InlineData(@"CONIN$")]
    [InlineData(@"..\prn.vbp")]
    public void A_device_name_in_any_component_is_refused(string path)
    {
        ProjectPathReach.Of(path).Should().Be(ProjectPathReach.Refusal.Device);
    }

    [Theory]
    [InlineData(@"Project.vbp:hidden")]
    [InlineData(@"Sub\Util.bas:$DATA")]
    [InlineData(@"1:Project.vbp")]
    [InlineData(@"C:\Projects\Project.vbp:hidden")]
    public void An_alternate_data_stream_is_refused(string path)
    {
        ProjectPathReach.Of(path).Should().Be(ProjectPathReach.Refusal.Stream);
    }

    [Theory]
    [InlineData(@"Project.vbp")]
    [InlineData(@"..\Shared\Project.vbp")]
    [InlineData(@"C:\Projects\Project.vbp")]
    [InlineData(@"\Projects\Project.vbp")]
    [InlineData(@"/home/dev/Project.vbp")]
    [InlineData(@"C:Project.vbp")]
    [InlineData(@"Console.bas")]
    [InlineData(@"nullable.bas")]
    [InlineData(@"COM10.bas")]
    [InlineData(@"LPT0.bas")]
    [InlineData(@"")]
    public void A_local_path_passes(string path)
    {
        ProjectPathReach.Of(path).Should().Be(ProjectPathReach.Refusal.None);
    }
}
