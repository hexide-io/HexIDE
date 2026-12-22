using System.Globalization;
using Avalonia.Data.Converters;

namespace HexIDE.Basic.Look;

/// <summary>
/// How strongly a button shows what it holds: in full, or faded while it's disabled and holds more than text. An icon keeps the
/// colours its view gives it, so nothing else would show that its button is disabled. Text has the grey for that, and would be
/// too faint to read with both.
/// </summary>
internal sealed class DisabledContent : IMultiValueConverter
{
    /// <summary>What the core look fades a whole disabled button to.</summary>
    internal const double Faded = 0.5;

    public static DisabledContent Opacity { get; } = new();

    /// <param name="values">Whether the button is enabled, then its content.</param>
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values is [false, { } content] and not [_, string] ? Faded : 1.0;
}
