using System;
using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Serialization;

internal static class FrmNumber
{
    private const NumberStyles Fraction = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

    // Only these fields were measured with a locale decimal separator (oracle PR #7662), the Font on a Label, on an
    // ordinary form. That an MDI form's controls follow the same rule is inferred, not measured (#7768).
    // A carried control that reads its own Font block, such as a ListView, still gets the text (#7768).
    internal static bool IsFontSize(string componentType, string block, string member) =>
        componentType.StartsWith("VB.", StringComparison.OrdinalIgnoreCase) && block.Equals("Font", StringComparison.OrdinalIgnoreCase) && member.Equals("Size", StringComparison.OrdinalIgnoreCase);

    internal static bool IsLineCoordinate(string componentType, string property) =>
        componentType.Equals("VB.Line", StringComparison.OrdinalIgnoreCase) &&
        (property.Equals("X1", StringComparison.OrdinalIgnoreCase) || property.Equals("X2", StringComparison.OrdinalIgnoreCase)
            || property.Equals("Y1", StringComparison.OrdinalIgnoreCase) || property.Equals("Y2", StringComparison.OrdinalIgnoreCase));

    internal static bool TryRead(ReadOnlySpan<char> text, out double number, bool allowInvariantExponent = false) =>
        TryParse(text, allowInvariantExponent, out number, out _) && double.IsFinite(number);

    // The writer reuses some loaded measurement lines verbatim. Normalize only the numeric token,
    // at load time while the locale that read it is still available (#7644, oracle PR #7682).
    internal static string InvariantMeasurementLine(string line)
    {
        var offset = line.IndexOf('=') + 1;
        var value = line.AsSpan(offset);
        var comment = value.IndexOf('\'');
        var token = (comment < 0 ? value : value[..comment]).TrimEnd().TrimEnd('&');
        if (!TryParse(token, allowInvariantExponent: true, out var number, out var separator) || !double.IsFinite(number)
            || separator is null)
            return line;

        var point = offset + token.IndexOf(separator, StringComparison.Ordinal);
        return string.Concat(line.AsSpan(0, point), ".", line.AsSpan(point + separator.Length));
    }

    private static bool TryParse(ReadOnlySpan<char> text, bool allowInvariantExponent, out double number, out string? separator)
    {
        text = text.Trim();
        number = 0;
        separator = null;
        if (text.Contains('\0'))
            return false;

        // Oracle PR #7662: a period always means a fraction, even where it is the locale's group separator.
        // Keep the existing invariant exponent path for Line coordinates.
        var invariantStyles = allowInvariantExponent ? Fraction | NumberStyles.AllowExponent : Fraction;
        if (double.TryParse(text, invariantStyles, CultureInfo.InvariantCulture, out number))
            return true;

        var format = VbLocale.Current.NumberFormat;
        if (format.NumberDecimalSeparator == "." || !text.Contains(format.NumberDecimalSeparator, StringComparison.Ordinal)
            || !double.TryParse(text, Fraction, format, out number))
            return false;

        separator = format.NumberDecimalSeparator;
        return true;
    }
}
