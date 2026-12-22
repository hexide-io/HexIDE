using System.Runtime.CompilerServices;
using HexIDE.IDE;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Integration.Tests;

internal static class TemporaryProfile
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        var directory = Path.Combine(TestRunDirectory.Root, "HexIDE");
        UserDataPath.RedirectTo(directory);
        Directory.CreateDirectory(directory);
    }
}
