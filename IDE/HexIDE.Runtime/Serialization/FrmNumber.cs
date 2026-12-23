using System;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;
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

    /// <summary>
    /// The shapes of the texts that aren't numbers and that VB6 was measured to accept, with 9 for a run of digits. Any other shape is
    /// refused, though VB6's rule would give it a value too.
    /// </summary>
    internal static readonly FrozenSet<string> MeasuredStarts = new[]
    {
        "--9", "---9", "--9.9", "--9.9e9", "+-9", "-+9", "++9", "-", "+", ".", "-.", ".e9", "e9",
        "9-", "9+", "9-9", "-9-", "9e", "9E", "9e+", "9e-", "9.9e", "9e9e9",
        "9..", "9..9", ".9.9", "9.9.9", "9.9.9.", "9.9.9.9", "9.9.9e9",
    }.ToFrozenSet(StringComparer.Ordinal);

    internal static string Shape(ReadOnlySpan<char> text)
    {
        var shape = new StringBuilder();
        foreach (var character in text)
        {
            var kind = char.IsAsciiDigit(character) ? '9' : character;
            if (kind != '9' || shape.Length == 0 || shape[^1] != '9')
                shape.Append(kind);
        }
        return shape.ToString();
    }

    /// <summary>
    /// Reads a text that isn't a number as VB6 reads it for a Single: the longest number it starts with, or 0 where it starts with none,
    /// so <c>1.5.2</c> is 1.5 and <c>--5</c> is 0. False for a shape VB6 wasn't asked about, and for a number too big for a Single,
    /// which VB6 refuses.
    /// </summary>
    /// <remarks>
    /// Measured on a CommandButton's <c>Left</c> alone (#4988, docs/vb6-fidelity-oracle/more-texts-a-frm-line-can-hold.md and the page
    /// it follows). A number's own exponent counts only with a digit, so <c>1e+</c> is 1.
    /// </remarks>
    internal static bool TryReadStart(ReadOnlySpan<char> text, out double number)
    {
        number = 0;
        if (!MeasuredStarts.Contains(Shape(text)))
            return false;

        var end = text[0] is '+' or '-' ? 1 : 0;
        var digits = SkipDigits(text, ref end);
        if (end < text.Length && text[end] == '.')
        {
            end++;
            digits += SkipDigits(text, ref end);
        }
        if (digits == 0)
            return true;

        if (end < text.Length && text[end] is 'e' or 'E')
        {
            var exponent = end + 1;
            if (exponent < text.Length && text[exponent] is '+' or '-')
                exponent++;
            if (SkipDigits(text, ref exponent) > 0)
                end = exponent;
        }

        return double.TryParse(text[..end], Fraction | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out number)
            && float.IsFinite((float)number);
    }

    private static int SkipDigits(ReadOnlySpan<char> text, ref int at)
    {
        var start = at;
        while (at < text.Length && char.IsAsciiDigit(text[at]))
            at++;
        return at - start;
    }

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
