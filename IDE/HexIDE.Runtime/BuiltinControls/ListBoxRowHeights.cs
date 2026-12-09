using System;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

internal static class ListBoxRowHeights
{
    // Inferred from measured Controls.Add heights: docs/vb6-fidelity-oracle/controls-add-and-controls-remove.md.
    private static readonly (string Font, double Size, int Row, bool HasMeasuredDefaultHeight)[] Rows =
    [
        ("MS Sans Serif", 8.25, 13, true), ("MS Sans Serif", 9.75, 16, true), ("MS Sans Serif", 12, 20, true), ("MS Sans Serif", 13.5, 24, true),
        ("Microsoft Sans Serif", 8.25, 13, true), ("Tahoma", 8.25, 13, true), ("Tahoma", 9.75, 16, true), ("Verdana", 8.25, 13, true),
        ("Arial", 8.25, 14, true), ("Arial", 9.75, 16, true), ("Arial", 12, 18, true), ("Times New Roman", 12, 19, true),
        ("Courier New", 9.75, 16, true), ("Segoe UI", 9, 15, true),
        // #6540 (oracle PR #6518) measured a supplied Height. Defaults for an omitted Height or Controls.Add are unmeasured.
        ("Small Fonts", 6.75, 11, false), ("Small Fonts", 5.25, 8, false), ("Small Fonts", 3.75, 6, false),
        ("Times New Roman", 18, 27, false),
    ];

    internal static int? Find(VBFont? font, bool requireMeasuredDefaultHeight = false)
    {
        foreach (var (name, size, row, hasMeasuredDefaultHeight) in Rows)
            if ((!requireMeasuredDefaultHeight || hasMeasuredDefaultHeight) && font is { } f
                && string.Equals(f.FontFamilyName, name, StringComparison.OrdinalIgnoreCase) && Math.Abs(f.Size - size) < 0.01)
                return row;
        return null;
    }

    internal static double? DefaultHeightTwips(VBFont? font)
    {
        if (Find(font, requireMeasuredDefaultHeight: true) is not { } row)
            return null;
        double rowTwips = row * VBScaleModeExtensions.PixelToTwips;
        return 60 + Math.Max(1, Math.Floor(420 / rowTwips)) * rowTwips;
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
