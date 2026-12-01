using HexIDE.IO;

namespace HexIDE.Tests.Projects;

/// <summary>
/// The paths a project or group file may not name, judged on their text before anything touches them (#5920). Each row is
/// a path as a project file writes it, so it is a literal with backslashes on every host.
/// </summary>
public class ProjectPathReachTests
{
    public static bool OnWindows => OperatingSystem.IsWindows();

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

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

    // A device or a stream is one only on Windows (#5959): elsewhere the same names are ordinary files.
    [Theory(Skip = "A device name is Windows'.", SkipUnless = nameof(OnWindows))]
    [InlineData(@"CON")]
    [InlineData(@"nul.vbp")]
    [InlineData(@"Sub\AUX\Inner.vbp")]
    [InlineData(@"lpt9.txt")]
    [InlineData(@"COM1.bas")]
    [InlineData("COM\u00B2.bas")]
    [InlineData(@"nul .vbp")]
    [InlineData(@"CONIN$")]
    [InlineData(@"..\prn.vbp")]
    [InlineData(@"AUX.bas")]
    public void A_device_name_in_any_component_is_refused(string path)
    {
        ProjectPathReach.Of(path).Should().Be(ProjectPathReach.Refusal.Device);
    }

    [Theory(Skip = "An alternate data stream is Windows'.", SkipUnless = nameof(OnWindows))]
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

    // A file beside a project's own, such as a form's companion, which no project file wrote, may be read where it lies on the
    // share the project was opened from (#5946). A path on that share is walked for links, which asks only that share; a
    // recorded stand-in answers here, so nothing reaches 192.0.2.x, and the record shows no other host or share was asked.
    [WindowsOnlyFact]
    public void A_file_on_the_share_its_project_was_opened_from_may_be_read_and_one_elsewhere_may_not()
    {
        const string project = @"\\192.0.2.1\hexide\P";
        var asked = new List<string>();
        var original = LocalPath.Attributes;
        LocalPath.Attributes = path => { asked.Add(path); return FileAttributes.Normal; };
        try
        {
            ProjectPathReach.MayRead(project + @"\Form1.frx", project).Should().BeTrue();
            ProjectPathReach.MayRead(@"\\192.0.2.1\hexide\Other\Form1.frx", project).Should().BeTrue("the same share");
            ProjectPathReach.MayRead(@"\\192.0.2.2\hexide\P\Form1.frx", project).Should().BeFalse("another host");
            ProjectPathReach.MayRead(@"\\192.0.2.1\other\Form1.frx", project).Should().BeFalse("another share on that host");
            ProjectPathReach.MayRead(project + @"\Form1.frx", @"C:\Projects\P").Should().BeFalse("a local project's file on a share");
            ProjectPathReach.MayRead(project + @"\Form1.frx", null).Should().BeFalse("a project with no folder yet");
        }
        finally { LocalPath.Attributes = original; }

        asked.Should().NotBeEmpty().And.OnlyContain(path => path.StartsWith(@"\\192.0.2.1\hexide\", StringComparison.OrdinalIgnoreCase));
    }

    // A link on the project's share whose target leaves it is refused (#5946). Read through \\localhost\C$, Windows followed
    // such a link to another host and spent 21 s on it; the share was judged by text alone until this walk.
    [Fact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.",
        SkipUnless = nameof(CompanionReachableTests.AdminShareAnswers))]
    public void A_link_on_the_projects_share_to_another_host_is_refused()
    {
        var dir = Directory.CreateTempSubdirectory("hexide-share-link-").FullName;
        try
        {
            File.CreateSymbolicLink(Path.Combine(dir, "Form1.frx"), @"\\192.0.2.79\hexide\Form1.frx");
            File.WriteAllBytes(Path.Combine(dir, "Form2.frx"), []);
            var folder = CompanionReachableTests.OnShare(dir);

            ProjectPathReach.MayRead(Path.Combine(folder, "Form1.frx"), folder).Should().BeFalse();
            ProjectPathReach.MayRead(Path.Combine(folder, "Form2.frx"), folder).Should().BeTrue("an ordinary file on the share");
        }
        finally { Directory.Delete(dir, true); }
    }

    public static bool AdminShareAnswers => CompanionReachableTests.AdminShareAnswers;

    // Elsewhere than Windows these are ordinary names, and a project holding them loads (#5959).
    [Theory(Skip = "Elsewhere than Windows only.", SkipUnless = nameof(NotOnWindows))]
    [InlineData(@"aux.c")]
    [InlineData(@"AUX.bas")]
    [InlineData(@"Sub\COM1.bas")]
    [InlineData(@"nul .vbp")]
    [InlineData(@"Hidden.bas:secret")]
    [InlineData(@"1:Project.vbp")]
    public void Elsewhere_a_device_name_or_a_colon_is_an_ordinary_name(string path)
    {
        ProjectPathReach.Of(path).Should().Be(ProjectPathReach.Refusal.None);
    }
}
