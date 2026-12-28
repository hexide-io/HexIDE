using System.Text.Json;
using System.Text.Json.Serialization;
using Dock.Model.Core;

namespace HexIDE.IDE;

/// <summary>Pure (de)serialization for the dock <see cref="LayoutManifest"/>, including migration of the
/// legacy v1 (two-proportion) file. Kept free of file I/O so it can be unit-tested directly;
/// <see cref="WindowStateService"/> wraps it with the disk read/write.</summary>
public static class LayoutManifestJson
{
    // Internal so a test that round-trips a manifest can read with exactly these options and report the exception
    // Deserialize's corrupt-file fallback hides (#3985).
    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Serialize(LayoutManifest manifest) => JsonSerializer.Serialize(manifest, Options);

    /// <summary>Parse a manifest, migrating a legacy v1 file ({ leftProportion, rightProportion }) onto the
    /// default manifest. Returns <c>null</c> for empty or unparseable input (the caller falls back to
    /// <see cref="LayoutManifest.Default"/>).</summary>
    public static LayoutManifest? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            // Legacy v1 file has no "version" — migrate, preserving the two saved column proportions.
            if (!root.TryGetProperty("version", out _))
            {
                var left = root.TryGetProperty("leftProportion", out var l)
                    ? l.GetDouble() : LayoutManifest.DefaultLeftProportion;
                var right = root.TryGetProperty("rightProportion", out var r)
                    ? r.GetDouble() : LayoutManifest.DefaultRightProportion;
                return LayoutManifest.Default with { LeftProportion = left, RightProportion = right };
            }

            var manifest = JsonSerializer.Deserialize<LayoutManifest>(json, Options);
            return manifest is { Version: < 3, Topology: { } topology } ? manifest with { Topology = WithBottomRow(topology) } : manifest;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Up to version 2 the bottom tools were stacked under the documents, so four of them had a row or two each (#8495). That was the
    // default and nobody's choice, and a tool goes back to its saved slot, so the row would never show.
    private static DockLayoutNode WithBottomRow(DockLayoutNode node)
    {
        if (node.Children is null) return node;
        if (node.Context != nameof(MainViewViewModel.DockFactory.MiddleDock))
            return node with { Children = node.Children.Select(WithBottomRow).ToArray() };
        var above = node.Children.TakeWhile(child => child.Kind != "document").Count();
        var stack = node.Children.Skip(above + 1).ToArray();
        if (stack.Length == 0 || stack.Any(child => child.Kind != "tool")) return node;
        // One keeps its height. The heights of several, added up, would leave the code little room.
        var height = stack is [{ Proportion: > 0 and var own }] ? own : LayoutManifest.DefaultBottomHeight;
        var row = new DockLayoutNode("split", height, Orientation.Horizontal, Alignment.Unset, LayoutManifest.BottomRow, [], null,
            stack.OrderBy(tool => LayoutManifest.PlaceInBottomRow(tool.ActiveTool)).Select(tool => tool with { Proportion = null }).ToArray());
        var documents = node.Children[above];
        return node with
        {
            Children = [.. node.Children.Take(above), above == 0 ? documents with { Proportion = 1 - height } : documents, row]
        };
    }
}
