using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Covers the VB6 reader side of the <c>WorkspaceArtifactProjectTests</c> group-reference test (#3663).
/// The group reference line shape was measured in <see href="https://github.com/hexide-io/HexIDE/issues/4899">#4899</see>.
/// </summary>
public sealed class ProjectReferenceReadTests
{
    [Fact]
    public void A_group_projects_reference_lines_are_kept_as_slotted_lines_beside_its_libraries()
    {
        var read = new ProjectDeserializer().Deserialize(
            "Type=Exe\r\nReference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0##First\r\n"
            + "Reference=*\\A..\\Lib\\Lib.vbp\r\nReference=*\\A..\\Outside\\Outside.vbp\r\n"
            + "Reference=*\\AClient.vbp\r\n"
            + "Reference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0##Last\r\nName=\"Client\"\r\n",
            Substitute.For<IDeserializeErrorSink>());

        read.References.Should().Equal(
            new VbReference("{00020430-0000-0000-C000-000000000046}", "2.0", 0, null, "First"),
            new VbReference("{00020430-0000-0000-C000-000000000046}", "2.0", 0, null, "Last"));
        read.KnownLineKeys.Should().Equal("Type", "Reference", "Reference", "Name");
        read.UnknownPreSectionLines.Should().Equal(
            (2, @"Reference=*\A..\Lib\Lib.vbp"),
            (2, @"Reference=*\A..\Outside\Outside.vbp"),
            (2, @"Reference=*\AClient.vbp"));
    }
}
