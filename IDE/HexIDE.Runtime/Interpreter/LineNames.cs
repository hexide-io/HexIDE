using System.Globalization;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// Tells whether what a <c>GoTo</c>, <c>GoSub</c>, <c>Resume</c> or <c>On Error</c> names is a line's own label or number. A number
/// counts by its value, however it's written: <c>10&amp;</c>, <c>010</c> and <c>&amp;HA</c> are all line 10 (measured, native code and
/// p-code alike, #8785). A name counts whatever its case, and with or without brackets: <c>GoTo Foo</c> finds <c>[Foo]:</c> (#9121).
/// </summary>
internal sealed class LineNames : IEqualityComparer<string>
{
    internal static readonly LineNames Comparer = new();

    /// <summary>The number <paramref name="target"/> gives, or null for a name, and for a spelling that wasn't measured.</summary>
    internal static long? NumberOf(string target)
    {
        var text = target.AsSpan().Trim();
        var negative = text is ['-', ..];
        if (negative)
            text = text[1..].TrimStart();
        if (text.IsEmpty || !(char.IsAsciiDigit(text[0]) || text[0] == '&'))
            return null;
        var isLong = text[^1] == '&';
        if (isLong || text[^1] == '%')
            text = text[..^1];
        long value = 0;
        if (text is ['&', 'H' or 'h', .. var hex])
        {
            // &H8000 to &HFFFF are negative Integers, unless a & makes them Long.
            if (!long.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value) || value > short.MaxValue && !isLong)
                return null;
        }
        else if (text is ['&', 'O' or 'o', .. var octal])
        {
            foreach (var digit in octal)
            {
                if (digit is < '0' or > '7' || (value = value * 8 + digit - '0') > short.MaxValue)
                    return null;
            }
        }
        else if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value))
            return null;
        return negative ? -value : value;
    }

    public bool Equals(string? x, string? y) =>
        x is null || y is null ? x is null && y is null
        : NumberOf(x) is { } first && NumberOf(y) is { } second ? first == second
        : Bare(x).Equals(Bare(y), StringComparison.OrdinalIgnoreCase);

    public int GetHashCode(string name) =>
        NumberOf(name) is { } number ? number.GetHashCode() : string.GetHashCode(Bare(name), StringComparison.OrdinalIgnoreCase);

    private static ReadOnlySpan<char> Bare(string name) => name is ['[', .., ']'] ? name.AsSpan(1..^1) : name;
}
