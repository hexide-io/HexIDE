using System;
using System.IO;
using Avalonia.Controls;
using HexIDE.IDE;
using Xunit.v3;

namespace HexIDE.Integration.Tests;

public class FloatingLayoutGuardTests : IDisposable
{
    private readonly string path = UserDataPath.For("dock-layout.json");
    private readonly byte[]? previous;

    public FloatingLayoutGuardTests() => previous = File.Exists(path) ? File.ReadAllBytes(path) : null;

    [Fact]
    public void After_names_the_test_and_deletes_a_layout_with_a_floating_tool()
    {
        var layout = LayoutManifest.Default with
        {
            Floating = [new FloatingLayoutState(["immediate"], "immediate", 100, 120, 700, 220, WindowState.Normal)],
        };
        File.WriteAllText(path, LayoutManifestJson.Serialize(layout));
        Action after = () => RunAfter(nameof(After_names_the_test_and_deletes_a_layout_with_a_floating_tool));

        after.Should().Throw<InvalidOperationException>()
            .WithMessage("*floating layout leaker*a layout with a floating tool*shared profile*debounced save*ToolHostWindow*#6335*");
        File.Exists(path).Should().BeFalse();
    }

    [Fact]
    public void After_preserves_a_layout_without_floating_tools()
    {
        var json = LayoutManifestJson.Serialize(LayoutManifest.Default);
        File.WriteAllText(path, json);
        Action after = () => RunAfter(nameof(After_preserves_a_layout_without_floating_tools));

        after.Should().NotThrow();
        File.ReadAllText(path).Should().Be(json);
    }

    private static void RunAfter(string methodName)
    {
        var test = Substitute.For<IXunitTest>();
        test.TestDisplayName.Returns("floating layout leaker");
        new FloatingLayoutGuardAttribute().After(typeof(FloatingLayoutGuardTests).GetMethod(methodName)!, test);
    }

    public void Dispose()
    {
        if (previous is null) File.Delete(path);
        else File.WriteAllBytes(path, previous);
    }
}
