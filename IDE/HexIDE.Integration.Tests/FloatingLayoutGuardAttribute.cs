using System;
using System.IO;
using System.Reflection;
using HexIDE.IDE;
using Xunit.v3;

[assembly: HexIDE.Integration.Tests.FloatingLayoutGuard]

namespace HexIDE.Integration.Tests;

/// <summary>Catch floating tool layouts saved into the shared test profile (#6335).</summary>
public sealed class FloatingLayoutGuardAttribute : BeforeAfterTestAttribute
{
    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        var path = UserDataPath.For("dock-layout.json");
        if (!File.Exists(path) || LayoutManifestJson.Deserialize(File.ReadAllText(path))?.Floating is not { Count: > 0 })
            return;

        File.Delete(path);
        throw new InvalidOperationException($"{test.TestDisplayName}: a layout with a floating tool was saved into the run's " +
            "shared profile, during this test or by the debounced save of the test before it. " +
            "A later test's main window would restore it as a ToolHostWindow (#6335).");
    }
}
