using System.IO;
using System.Reflection;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests;

internal static class LayoutSaveRedirect
{
    internal static MainViewViewModel ToDirectory(RealComposition owned, DirectoryInfo directory)
    {
        var vm = owned.Composition.Root;
        typeof(MainViewViewModel).GetField("windowStateService", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(vm, WindowStateService.ForDirectory(Substitute.For<ISettingsService>(), directory.FullName));
        return vm;
    }
}
