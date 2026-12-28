using HexIDE.IDE;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Sidecar;

public class UserSidecarCompositionTests : IdeCompositionTestBase
{
    [Fact]
    public void The_IDE_keeps_earlier_versions_in_its_own_folder() =>
        Composition.UserSidecarService.Should().BeOfType<UserSidecarService>()
            .Which.RecoveryRoot.Should().Be(UserDataPath.For("project-recovery"));
}
