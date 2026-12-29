using System.Collections.Generic;
using System.Text.Json.Serialization;
using Avalonia.Controls;
using Dock.Model.Core;

namespace HexIDE.IDE;

/// <summary>The four home dock regions a built-in tool window can occupy. See
/// openspec/specs/ide-state-persistence/spec.md — the tool-window arrangement requirement.</summary>
public enum DockRegion
{
    Left,
    Right,
    Bottom,
    Document,
}

/// <summary>One tool window's persisted placement. <see cref="Proportion"/> is the tool's share within
/// its containing dock; <c>null</c> lets Dock distribute evenly. Document tools ignore it.</summary>
public sealed record ToolLayoutState(string Key, bool Open, DockRegion Region, int Order, double? Proportion)
{
    /// <summary>Whether the window has had its place since its add-in asked for one among the documents (#8918). A place at the right that was saved
    /// before that was the only one there was, so nobody chose it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AskedForDocuments { get; init; }

    /// <summary>The place among the documents of a window whose add-in asks for it: the last one.</summary>
    internal static ToolLayoutState AmongDocuments(string key, bool open) =>
        new(key, open, DockRegion.Document, int.MaxValue, null) { AskedForDocuments = true };
}

/// <summary>A split, tool tab group or document placeholder in the saved dock tree.</summary>
public sealed record DockLayoutNode(
    string Kind, double? Proportion, Orientation Orientation, Alignment Alignment, string? Context,
    IReadOnlyList<string> Tools, string? ActiveTool, IReadOnlyList<DockLayoutNode> Children);

/// <summary>A floating tool tab group, with its normal bounds in DIP and its window state.</summary>
public sealed record FloatingLayoutState(IReadOnlyList<string> Tools, string? ActiveTool,
    double X, double Y, double Width, double Height, WindowState State);

/// <summary>The IDE dock layout, with per-tool fallback placements and an optional split tree.
/// A present <c>dock-layout.json</c> overrides <see cref="Default"/>; Reset Window Layout restores it.</summary>
public sealed record LayoutManifest(
    int Version,
    double LeftProportion,
    double RightProportion,
    IReadOnlyList<ToolLayoutState> Tools)
{
    public static LayoutManifest FullEditor => Default with
    {
        Tools = Default.Tools.Select(t => t with { Open = false }).ToArray(),
    };
    public DockLayoutNode? Topology { get; init; }
    public IReadOnlyList<FloatingLayoutState> Floating { get; init; } = [];

    /// <summary>3 since the bottom tools stand side by side in a row of their own (#8495).</summary>
    public const int CurrentVersion = 3;
    /// <summary>The context of the row under the documents, in the live dock tree and in the saved one.</summary>
    public const string BottomRow = "BottomDock";
    public const double DefaultBottomHeight = 0.3;

    /// <summary>Where a window stands in the row at the bottom, by its home order; the last place for one whose home is elsewhere.</summary>
    internal static int PlaceInBottomRow(string? key) =>
        Default.Tools.FirstOrDefault(tool => tool.Key == key) is { Region: DockRegion.Bottom } home ? home.Order : int.MaxValue;
    public const double DefaultLeftProportion = 0.06;
    public const double DefaultRightProportion = 0.2155;

    /// <summary>The factory default layout, expressed as data — the single source of every tool's "home"
    /// region/order and the default open-state. Used for first run, corrupt-file fallback, Reset, and as the
    /// home lookup for restoring a closed-then-reopened tool to its slot.</summary>
    public static LayoutManifest Default { get; } = new(
        CurrentVersion, DefaultLeftProportion, DefaultRightProportion, new ToolLayoutState[]
        {
            new("toolbox",           true,  DockRegion.Left,     0, null),
            new("project",           true,  DockRegion.Right,    0, null),
            new("properties",        true,  DockRegion.Right,    1, null),
            new("outline",           false, DockRegion.Right,    3, null),
            new("formLayout",        false, DockRegion.Right,    2, null),
            new("immediate",         false, DockRegion.Bottom,   0, 0.3),
            new("locals",            false, DockRegion.Bottom,   1, 0.3),
            new("watches",           false, DockRegion.Bottom,   2, 0.3),
            new("callStack",         false, DockRegion.Bottom,   3, 0.3),
            new("colorPalette",      false, DockRegion.Bottom,   4, 0.3),
            new("objectBrowser",     false, DockRegion.Document, 0, null),
            new("translationEditor", false, DockRegion.Document, 1, null),
            new("protocolInspector", false, DockRegion.Document, 3, null),
            new("languageServers",   false, DockRegion.Document, 2, null),
        });
}

public interface IWindowStateService
{
    IReadOnlyDictionary<string, LayoutManifest> LoadNamedLayouts();
    void SaveNamedLayouts(IReadOnlyDictionary<string, LayoutManifest> layouts);

    void TrackWindowState(Window mainWindow);
    void SaveWindowState(Window mainWindow);

    /// <summary>Gives the window its saved place, size and state. Done once all of them are applied.</summary>
    Task RestoreWindowState(Window mainWindow);

    /// <summary>Persist the dock layout manifest to <c>dock-layout.json</c> (atomically).</summary>
    void SaveLayoutManifest(LayoutManifest manifest);

    /// <summary>Persist a pre-serialized manifest atomically — lets the eager save dedupe on the JSON it
    /// already computed and hand the write to a background thread.</summary>
    void SaveLayoutManifestJson(string json);

    /// <summary>Load the persisted manifest, migrating the legacy v1 (two-proportion) file. Returns
    /// <c>null</c> when no file exists or it is unreadable — the caller falls back to
    /// <see cref="LayoutManifest.Default"/>.</summary>
    LayoutManifest? LoadLayoutManifest();

    /// <summary>Delete the persisted manifest so the next layout build uses defaults (backs the
    /// Reset Window Layout command).</summary>
    void ResetLayoutManifest();
}
