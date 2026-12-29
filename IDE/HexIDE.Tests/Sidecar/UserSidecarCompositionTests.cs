using HexIDE.IDE;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Sidecar;

public class UserSidecarCompositionTests : IdeCompositionTestBase
{
    [Fact]
    public void The_IDE_keeps_earlier_versions_in_its_own_folder() =>
        Composition.UserSidecarService.Should().BeOfType<UserSidecarService>()
            .Which.RecoveryRoot.Should().Be(UserDataPath.For("project-recovery"));

    // The files a project carries, such as a README (#9021).
    [Fact]
    public void Those_of_a_carried_file_too() =>
        Composition.EditorService.Should().BeOfType<EditorService>()
            .Which.CarriedFileRecoveryRoot.Should().Be(UserDataPath.For("project-recovery"));
}
