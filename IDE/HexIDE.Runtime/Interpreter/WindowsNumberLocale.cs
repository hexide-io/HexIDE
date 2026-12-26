using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace HexIDE.Runtime.Interpreter;

// VB6 takes the program's number separators (#7648) and the way money and figures are written (#8680) from Windows NLS,
// independently of its date calendar.
internal static class WindowsNumberLocale
{
    private static readonly ConditionalWeakTable<CultureInfo, Separators?> Cached = new();

    internal sealed record Separators(string Decimal, string Group)
    {
        /// <summary>The rest of the settings for numbers, or null where Windows has no complete set.</summary>
        internal Figures? Figures { get; init; }
    }

    /// <summary>
    /// The settings the Format functions follow, each read from the one named, with .NET's numbers for the forms, which are
    /// Windows' own. (Measured one by one: docs/vb6-fidelity-oracle/money-numbers-and-dates-under-thirty-regional-settings.md.)
    /// </summary>
    internal sealed record Figures(string Symbol, string MoneyDecimal, string MoneyGroup, int[] MoneyGroups, int MoneyDigits,
        int PositiveMoney, int NegativeMoney, int[] Groups, int Digits, int NegativeNumber, bool LeadingZero)
    {
        internal void Apply(NumberFormatInfo format)
        {
            format.CurrencySymbol = Symbol;
            format.CurrencyDecimalSeparator = MoneyDecimal;
            format.CurrencyGroupSeparator = MoneyGroup;
            format.CurrencyGroupSizes = MoneyGroups;
            format.CurrencyDecimalDigits = MoneyDigits;
            format.CurrencyPositivePattern = PositiveMoney;
            format.CurrencyNegativePattern = NegativeMoney;
            format.NumberGroupSizes = Groups;
            format.NumberDecimalDigits = Digits;
            format.NumberNegativePattern = NegativeNumber;
        }
    }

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
        return !string.IsNullOrEmpty(point) && group is not null
            ? new Separators(point, group) { Figures = ReadFigures(type => read(culture.Name, type | flags)) }
            : null;
    }

    private static Figures? ReadFigures(Func<uint, string?> read)
    {
        int? Number(uint type, int most) =>
            int.TryParse(read(type), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number <= most ? number : null;

        return read(0x14) is { } symbol                                 // LOCALE_SCURRENCY
            && read(0x16) is { Length: > 0 } point                      // LOCALE_SMONDECIMALSEP
            && read(0x17) is { } group                                  // LOCALE_SMONTHOUSANDSEP
            && GroupSizes(read(0x18)) is { } groups                     // LOCALE_SMONGROUPING
            && Number(0x19, 99) is { } digits                           // LOCALE_ICURRDIGITS
            && Number(0x1b, 3) is { } positive                          // LOCALE_ICURRENCY
            && Number(0x1c, 15) is { } negative                         // LOCALE_INEGCURR
            && GroupSizes(read(0x10)) is { } numberGroups               // LOCALE_SGROUPING
            && Number(0x11, 99) is { } numberDigits                     // LOCALE_IDIGITS
            && Number(0x1010, 4) is { } negativeNumber                  // LOCALE_INEGNUMBER
            && Number(0x12, 1) is { } leadingZero                       // LOCALE_ILZERO
                ? new Figures(symbol, point, group, groups, digits, positive, negative, numberGroups, numberDigits, negativeNumber,
                    leadingZero == 1)
                : null;
    }

    /// <summary>"3;0" is groups of three, "3;2;0" a three and then twos, and "0;0" none. "3" alone is three in every group too.</summary>
    internal static int[]? GroupSizes(string? setting)
    {
        if (string.IsNullOrEmpty(setting))
            return null;
        var sizes = Array.ConvertAll(setting.Split(';'), part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture,
            out var size) && size <= 9 ? size : -1);
        if (Array.IndexOf(sizes, -1) >= 0)
            return null;
        if (sizes.Length > 1 && sizes[^1] == 0)
            sizes = sizes[..^1];
        return Array.IndexOf(sizes, 0) is var none && none >= 0 && none < sizes.Length - 1 ? null : sizes;
    }
}
