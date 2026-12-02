using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Projects;

namespace HexIDE.Tests.Projects;

/// <summary>
/// An add-in's paths are compared with the project's own by text, expanded only where the walk keeps them on this computer
/// or on the share the project was opened from (#6120). These guards stop an add-in's member or companion overwriting the
/// project's own files, so on a project opened from a share, two spellings of one file there must still compare as one.
/// This computer's admin share stands in for the share, with the system drive's real <c>PROGRA~1</c> as the short name.
/// </summary>
public class ShareShortNameGuardTests
{
    private const string Share = @"\\localhost\C$";

    public static bool HasShareShortName => OperatingSystem.IsWindows() && Directory.Exists(Share + @"\PROGRA~1")
        && Path.GetFullPath(Share + @"\PROGRA~1\p").Equals(Share + @"\Program Files\p", StringComparison.OrdinalIgnoreCase);

    private static ProjectDefinition ProjectOnTheShare()
    {
        var project = TestHelpers.CreateProject("P");
        project.AbsolutePath = Share + @"\Program Files\p\Project Long.vbp";
        return project;
    }

    [Fact(Skip = @"Needs the admin share and its short name, \\localhost\C$\PROGRA~1", SkipUnless = nameof(HasShareShortName))]
    public void The_project_s_file_on_its_share_is_known_by_a_short_spelling()
    {
        ContributedProjects.IsTheProjectFile(ProjectOnTheShare(), Share + @"\PROGRA~1\p\Project Long.vbp")
            .Should().BeTrue("a member there would be written over the project's file");
    }

    [Fact(Skip = @"Needs the admin share and its short name, \\localhost\C$\PROGRA~1", SkipUnless = nameof(HasShareShortName))]
    public void A_member_on_the_share_is_found_by_a_short_spelling()
    {
        var project = ProjectOnTheShare();
        var module = new ModuleDefinition(project, "M", ModuleKind.StandardModule) { AbsolutePath = Share + @"\Program Files\p\M.bas" };
        project.AddModule(module);

        ContributedProjects.MemberAt(project, Share + @"\PROGRA~1\p\M.bas").Should().BeSameAs(module, "one file is one member");
    }

    [Fact(Skip = @"Needs the admin share and its short name, \\localhost\C$\PROGRA~1", SkipUnless = nameof(HasShareShortName))]
    public void A_companion_naming_the_project_s_file_by_a_short_spelling_is_refused()
    {
        var reader = Substitute.For<IFormFileReader>();
        reader.CompanionPath(Arg.Any<string>()).Returns(Share + @"\PROGRA~1\p\Project Long.vbp");
        var type = new ContributedProjectType(new AddinProjectType("Probe") { FileNames = ["*.probe"], Forms = reader }, "probe", "Probe add-in");
        var format = new ContributedFormFormat(type, Substitute.For<HexIDE.Localization.ILocalizationService>())
        {
            Project = ProjectOnTheShare(),
        };

        format.CompanionPath(Share + @"\PROGRA~1\p\F.frm").Should().BeNull("a companion written there would overwrite the project's file");
    }
}
