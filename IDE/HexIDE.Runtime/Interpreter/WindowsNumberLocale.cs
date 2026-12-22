using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace HexIDE.Runtime.Interpreter;

// VB6 takes the program's number separators from Windows NLS (#7648), independently of its date calendar.
internal static class WindowsNumberLocale
{
    private static readonly ConditionalWeakTable<CultureInfo, Separators?> Cached = new();

    internal sealed record Separators(string Decimal, string Group);

    internal static Separators? ForCulture(CultureInfo culture) =>
        OperatingSystem.IsWindows() && culture.Name.Length != 0
            ? Cached.GetValue(culture, static culture =>
                Read(culture, WindowsDateLocale.UserLocaleName(), WindowsDateLocale.TryRead))
            : null;

    internal static Separators? Read(CultureInfo culture, string userName, Func<string, uint, string?> read)
    {
        var flags = WindowsDateLocale.OverrideFlags(culture, userName);
        var point = read(culture.Name, 0x0e | flags); // LOCALE_SDECIMAL
        var group = read(culture.Name, 0x0f | flags); // LOCALE_STHOUSAND
        // A culture that Windows cannot supply keeps its managed separators. An empty group separator is valid.
        return !string.IsNullOrEmpty(point) && group is not null ? new Separators(point, group) : null;
    }
}
