using HexIDE.Language;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.Tests;

public class CoreHelperVisibilityTests
{
    // The Basic provider uses both helpers through Core's public surface (#5810).
    [Fact]
    public void SourceLinesIsPublic()
    {
        typeof(SourceLines).IsPublic.Should().BeTrue();
    }

    [Fact]
    public void ControlLibraryReferencesIsPublic()
    {
        typeof(ControlLibraryReferences).IsPublic.Should().BeTrue();
    }

    [Theory]
    [InlineData(nameof(ControlLibraryReferences.NamedByObjectLines))]
    [InlineData(nameof(ControlLibraryReferences.ReferencedBy))]
    public void ControlLibraryReferenceMethodIsPublic(string methodName)
    {
        typeof(ControlLibraryReferences).GetMethod(methodName).Should().NotBeNull();
    }
}
