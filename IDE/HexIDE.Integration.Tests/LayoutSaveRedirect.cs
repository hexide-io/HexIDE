using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Avalonia.Controls;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests;

/// <summary>
/// A layout folder of a test class's own, which each composition's layout saves are pointed at (#6546).
/// The view model hands its debounced save to the thread pool and keeps no handle on it, so when the class is
/// disposed a save can still be writing its temporary file, waiting to start, or waiting on its timer, and the
/// atomic writer recreates a missing folder. So every write goes through one gate, and <see cref="Dispose"/> shuts
/// it, waiting for a write in progress, before deleting the folder (#6619).
/// </summary>
internal sealed class LayoutSaveRedirect : IDisposable
{
    private readonly object gate = new();
    private bool closed;

    public DirectoryInfo Folder { get; } = Directory.CreateTempSubdirectory("hexide-floating-layout-");

    public MainViewViewModel Root(RealComposition owned)
    {
        var vm = owned.Composition.Root;
        typeof(MainViewViewModel).GetField("windowStateService", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(vm, Service());
        return vm;
    }

    internal IWindowStateService Service() =>
        new Gated(this, WindowStateService.ForDirectory(Substitute.For<ISettingsService>(), Folder.FullName));

    public void Dispose()
    {
        lock (gate)
            closed = true;
        Folder.Delete(recursive: true);
    }

    private void Write(Action save)
    {
        lock (gate)
            if (!closed)
                save();
    }

    private sealed class Gated(LayoutSaveRedirect owner, IWindowStateService inner) : IWindowStateService
    {
        public IReadOnlyDictionary<string, LayoutManifest> LoadNamedLayouts() => inner.LoadNamedLayouts();
        public void SaveNamedLayouts(IReadOnlyDictionary<string, LayoutManifest> layouts) =>
            owner.Write(() => inner.SaveNamedLayouts(layouts));
        public void TrackWindowState(Window mainWindow) => inner.TrackWindowState(mainWindow);
        public void SaveWindowState(Window mainWindow) => inner.SaveWindowState(mainWindow);
        public void RestoreWindowState(Window mainWindow) => inner.RestoreWindowState(mainWindow);
        public void SaveLayoutManifest(LayoutManifest manifest) => owner.Write(() => inner.SaveLayoutManifest(manifest));
        public void SaveLayoutManifestJson(string json) => owner.Write(() => inner.SaveLayoutManifestJson(json));
        public LayoutManifest? LoadLayoutManifest() => inner.LoadLayoutManifest();
        public void ResetLayoutManifest() => owner.Write(inner.ResetLayoutManifest);
    }
}
