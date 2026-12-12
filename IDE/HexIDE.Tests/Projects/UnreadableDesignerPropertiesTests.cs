using HexIDE.Localization;
using HexIDE.Runtime.Components;

namespace HexIDE.Tests.Projects;

public class UnreadableDesignerPropertiesTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_contributed_format_forwards_the_optional_capability(bool supported)
    {
        var instance = new ComponentInstance(Substitute.For<IComponentClass>(), "Label1");
        var addinFormat = supported
            ? Substitute.For<IFormFileFormat, IUnreadableDesignerProperties>()
            : Substitute.For<IFormFileFormat>();
        if (addinFormat is IUnreadableDesignerProperties provider)
            provider.UnreadableProperties(instance).Returns(["Caption"]);
        var type = new ContributedProjectType(new AddinProjectType("Probe") { FileNames = ["*.probe"], Forms = addinFormat }, "probe", "Probe");
        var format = new ContributedFormFormat(type, Substitute.For<ILocalizationService>());

        var names = format.Should().BeAssignableTo<IUnreadableDesignerProperties>().Which.UnreadableProperties(instance);

        names.Should().Equal(supported ? ["Caption"] : Array.Empty<string>());
    }
}
