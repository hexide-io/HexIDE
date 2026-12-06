using HexIDE.Addins;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Addins;

/// <summary>
/// What an add-in is told of a project's <c>[HexIDE]</c> section (#6223): its keys and values as the project file had
/// them, read by the reader the runtime reads its own keys with, and nothing an add-in can change for the next one.
/// </summary>
public class AddinProjectSectionTests
{
    [Fact]
    public void The_section_s_keys_and_values_are_given_as_the_file_has_them_and_nothing_from_other_sections()
    {
        var project = TestHelpers.CreateProject("Invoices");
        project.ExtensionTail = "[Other]\r\nTargets=Elsewhere\r\n[hexide]\r\n  Targets = RDCore \r\nVbaBitness=64\r\n" +
                                "Module1.bas=utf-8\r\nno separator here\r\n=orphan\r\nEmpty=\r\n[After]\r\nKey=not ours\r\n";

        var section = AddinProjectService.Describe(project).HexIdeSection;

        section.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["Targets"] = "RDCore",
            ["VbaBitness"] = "64",
            ["Module1.bas"] = "utf-8",
            ["Empty"] = "",
        });
        section["targets"].Should().Be("RDCore", "keys compare case-insensitively, as the runtime's own readers do");
    }

    [Fact]
    public void A_key_written_twice_keeps_its_first_value()
    {
        var project = TestHelpers.CreateProject("Invoices");
        project.ExtensionTail = "[HexIDE]\r\nTargets=RDCore\r\nTARGETS=Other\r\n";

        AddinProjectService.Describe(project).HexIdeSection.Should().ContainSingle()
            .Which.Should().Be(new KeyValuePair<string, string>("Targets", "RDCore"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("[Other]\r\nTargets=RDCore\r\n")]
    [InlineData("[HexIDE]\r\n")]
    public void A_project_whose_file_has_no_settings_in_the_section_has_none(string? tail)
    {
        var project = TestHelpers.CreateProject("Invoices");
        project.ExtensionTail = tail;

        AddinProjectService.Describe(project).HexIdeSection.Should().BeEmpty();
    }

    [Fact]
    public void A_contributed_project_such_as_an_rdproj_has_none_and_a_described_project_built_elsewhere_has_none()
    {
        var project = TestHelpers.CreateProject("Invoices");
        project.AbsolutePath = Path.Join(Path.GetTempPath(), "Invoices.rdproj");
        project.ContributedBy = "com.rdcore.hexide";

        AddinProjectService.Describe(project).HexIdeSection.Should().BeEmpty("only the .vbp loader reads the section");
        new AddinProjectInfo("Invoices", "", []).HexIdeSection.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void An_add_in_cannot_change_what_the_next_add_in_is_told()
    {
        var project = TestHelpers.CreateProject("Invoices");
        project.ExtensionTail = "[HexIDE]\r\nTargets=RDCore\r\n";
        var section = AddinProjectService.Describe(project).HexIdeSection;

        var changed = () => ((IDictionary<string, string>)section)["Targets"] = "Other";
        var added = () => ((IDictionary<string, string>)section).Add("Runner", "Other");

        changed.Should().Throw<NotSupportedException>();
        added.Should().Throw<NotSupportedException>();
        section.Should().NotBeAssignableTo<Dictionary<string, string>>();
        section["Targets"].Should().Be("RDCore");
    }
}
