using System;
using System.Globalization;

namespace HexIDE.Runtime.Components;

internal static class ControlPositionText
{
    // The threshold fits the saves of 99990 and 100005 (#6141, oracle PR #6133).
    // Six significant digits hold every whole twip in this range exactly.
    internal static string? FormatExponent(double twips) =>
        Math.Abs(twips) is >= 100000 and <= 999999 && twips == Math.Truncate(twips)
            ? twips.ToString("0.00000e0", CultureInfo.InvariantCulture)
            : null;
}
