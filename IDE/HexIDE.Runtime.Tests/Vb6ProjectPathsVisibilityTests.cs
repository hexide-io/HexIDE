using System.Reflection;
using HexIDE.Projects;

namespace HexIDE.Runtime.Tests;

public class Vb6ProjectPathsVisibilityTests
{
    // The Basic provider uses these path helpers through Core's public surface (#6060).
    [Fact]
    public void Vb6ProjectPathsIsPublic()
    {
        typeof(Vb6ProjectPaths).IsPublic.Should().BeTrue();
    }

    [Theory]
    [InlineData(nameof(Vb6ProjectPaths.IsRootedWritten))]
    [InlineData(nameof(Vb6ProjectPaths.ResolveMemberPath))]
    [InlineData(nameof(Vb6ProjectPaths.IsOtherNetworkDrive))]
    [InlineData(nameof(Vb6ProjectPaths.QualifyRootRelativePath))]
    public void ProjectPathMethodIsPublic(string methodName)
    {
        typeof(Vb6ProjectPaths).GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)
            .Should().NotBeNull();
    }
}
