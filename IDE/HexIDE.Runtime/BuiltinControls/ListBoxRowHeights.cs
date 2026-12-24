using System;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

internal static class ListBoxRowHeights
{
    private readonly record struct Metrics(string Font, double Size, int Row, bool HasMeasuredMissingHeight, bool HasMeasuredAddedHeight);

    // Inferred from measured Controls.Add heights: docs/vb6-fidelity-oracle/controls-add-and-controls-remove.md.
    private static readonly Metrics[] Rows =
    [
        new("MS Sans Serif", 8.25, 13, true, true), new("MS Sans Serif", 9.75, 16, true, true),
        new("MS Sans Serif", 12, 20, true, true), new("MS Sans Serif", 13.5, 24, true, true),
        new("Microsoft Sans Serif", 8.25, 13, true, true), new("Tahoma", 8.25, 13, true, true),
        new("Tahoma", 9.75, 16, true, true), new("Verdana", 8.25, 13, true, true),
        new("Arial", 8.25, 14, true, true), new("Arial", 9.75, 16, true, true),
        new("Arial", 12, 18, true, true), new("Times New Roman", 12, 19, true, true),
        new("Courier New", 9.75, 16, true, true), new("Segoe UI", 9, 15, true, true),
        // #6540 (oracle PR #6518) measured a supplied Height. Oracle PR #6628 measured an omitted Height. Controls.Add is unmeasured.
        new("Small Fonts", 6.75, 11, true, false), new("Small Fonts", 5.25, 8, true, false), new("Small Fonts", 3.75, 6, true, false),
        new("Times New Roman", 18, 27, true, false),
    ];

    internal static int? Find(VBFont? font) => FindMetrics(font)?.Row;

    private static Metrics? FindMetrics(VBFont? font)
    {
        foreach (var metrics in Rows)
            if (font is { } f && string.Equals(f.FontFamilyName, metrics.Font, StringComparison.OrdinalIgnoreCase)
                && Math.Abs(f.Size - metrics.Size) < 0.01)
                return metrics;
        return null;
    }

    internal static double? DefaultHeightTwips(VBFont? font, bool forControlsAdd)
    {
        if (FindMetrics(font) is not { } metrics
            || !(forControlsAdd ? metrics.HasMeasuredAddedHeight : metrics.HasMeasuredMissingHeight))
            return null;
        double rowTwips = metrics.Row * VBScaleModeExtensions.PixelToTwips;
        return 60 + Math.Max(1, Math.Floor(420 / rowTwips)) * rowTwips;
    }

    /// <summary>
    /// Where a row's text starts: at <paramref name="top"/>, or as much higher as its line needs to end inside the row. The font drawn can
    /// have a taller line than the row VB6 gives the font asked for: MS Sans Serif 8.25 has rows of 13 pixels, and Segoe UI draws a line of
    /// 15 for it, which cut the bottoms off g, p and y (#8332). A line's spare room is at its top, so that's what goes above the row.
    /// </summary>
    internal static double LineTop(TemplatedControl list, double row, double top)
    {
        if (!FontManager.Current.TryGetGlyphTypeface(new Typeface(list.FontFamily, list.FontStyle, list.FontWeight), out var typeface))
            return top;
        var metrics = typeface.Metrics;
        return Math.Min(top, row - metrics.LineSpacing * list.FontSize / metrics.DesignEmHeight);
    }

    // VB6 adds two pixels with a minimum of 13 (oracle PR #6518). The floor applies to Small Fonts 5.25 and 3.75.
    internal static int CheckboxRowHeight(int row) => Math.Max(13, row + 2);

    // VB6 SP6 IDE load and save measurements in #6227 (oracle PR #6484).
    internal static double SnapLoadedHeight(double pixels, int row, bool checkbox)
    {
        const int border = 4;
        if (checkbox)
            row = CheckboxRowHeight(row);
        var inside = Math.Round(pixels) - border;
        var rows = Math.Floor(inside / row);
        return rows >= 1 && inside == rows * row ? pixels : border + Math.Max(checkbox ? 0 : 1, rows) * row;
    }

    // VB6 SP6 IDE load and save measurements in #6700 (oracle PR #6698), in MS Sans Serif 8.25.
    internal static double SnapLoadedFileListBoxHeight(double pixels)
    {
        const int border = 6;
        const int row = 13;
        var inside = Math.Round(pixels) - border;
        var rows = Math.Floor(inside / row);
        return rows >= 2 && inside != rows * row ? border + rows * row : pixels;
    }

    // VB6 SP6 IDE load and save and /make measurements in #6649 (oracle PR #6664), in pixels.
    private static readonly (string Font, double Size, int ThreeD, int? Flat)[] NarrowestWidths =
    [
        ("MS Sans Serif", 8.25, 9, 7),
        ("Arial", 12, 11, null),
        ("MS Sans Serif", 12, 12, null),
        ("Small Fonts", 6.75, 9, null),
        ("Times New Roman", 18, 14, null),
    ];

    internal static int? FindNarrowestWidth(VBFont font, VBAppearance appearance)
    {
        foreach (var (name, size, threeD, flat) in NarrowestWidths)
            if (font.Size == size && string.Equals(font.FontFamilyName, name, StringComparison.OrdinalIgnoreCase))
                return appearance switch
                {
                    VBAppearance._3D => threeD,
                    VBAppearance.Flat => flat,
                    _ => null,
                };
        return null;
    }
}
