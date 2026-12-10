using System.IO;
using System.Linq;
using System.Xml.Linq;
using AwesomeAssertions.Execution;
using Avalonia.Media;
using Avalonia.Platform;
using HexIDE.Integration.Tests;

namespace HexIDE.Runtime.Integration.Tests;

public class TestAppTests
{
    private const string BuiltinControls = "avares://HexIDE.Runtime/BuiltinControls/";

    // The test application stands in for the runner, so it loads what the runner loads: a dictionary the runner
    // stopped loading, or started to, would otherwise leave these tests testing a program nobody runs.
    [Fact]
    public void The_test_application_loads_the_dictionaries_the_Standalone_runner_loads()
    {
        var app = XDocument.Load(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Standalone", "App.axaml"));
        var runner = app.Descendants()
            .Where(element => element.Name.LocalName == "ResourceInclude")
            .Select(element => (string)element.Attribute("Source")!)
            .ToList();

        runner.Should().OnlyContain(source => source.StartsWith(BuiltinControls),
            "the runner loads the runtime's own dictionaries and no other project's");
        runner.Select(source => source[BuiltinControls.Length..]).Should().Equal(TestApp.RunnerDictionaries);
    }

    [AvaloniaFact]
    public void Font_manager_uses_the_configured_name_without_asking_the_platform()
    {
        const string defaultFamilyGetter = "GetDefaultFontFamilyName";
        var platform = Substitute.For<IFontManagerImpl>();
        ((string)typeof(IFontManagerImpl).GetMethod(defaultFamilyGetter)!.Invoke(platform, null)!)
            .Returns(new string('\0', 8));

        var fontManager = new FontManager(platform);

        using var scope = new AssertionScope();
        fontManager.DefaultFontFamily.Name.Should().Be(HeadlessFontWarmUp.DefaultFamilyName);
        platform.ReceivedCalls().Count(call => call.GetMethodInfo().Name == defaultFamilyGetter).Should().Be(0);
    }

    [AvaloniaFact]
    public void Headless_default_family_matches_the_platform()
    {
        FontManager.Current.DefaultFontFamily.Name.Should().Be(HeadlessFontWarmUp.DefaultFamilyName)
            .And.NotBeEmpty().And.NotContain("\0").And.NotContain("\uFFFD");
    }
}
