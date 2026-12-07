using System;
using System.Globalization;

namespace HexIDE.Runtime.Components;

/// <summary>
/// Spells a whole-twip position from 100000 to 999999 in exponent form, as VB6 saves one, and answers null for any
/// other value. The provider's <c>.frm</c> writer saves with it, and its positions service answers the Properties window's
/// spelling with it, so the IDE asks for the spelling rather than applying VB6's rule (#6414).
/// </summary>
internal static class ControlPositionText
{
    // The threshold fits the saves of 99990 and 100005 (#6141, oracle PR #6133).
    // Six significant digits hold every whole twip in this range exactly.
    public static string? FormatExponent(double twips) =>
        Math.Abs(twips) is >= 100000 and <= 999999 && twips == Math.Truncate(twips)
            ? twips.ToString("0.00000e0", CultureInfo.InvariantCulture)
            : null;
}
