using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HexIDE.Addins;

/// <summary>
/// Which of two versions of an add-in is the newer (#8605). A signed <c>addin.json</c> may say anything there, so this reads what publishers
/// write: one to four numbers, and behind them what SemVer 2.0 allows, by its order. A number that isn't given is zero. A version that
/// can't be read is older than every one that can.
/// </summary>
internal sealed class AddinVersionComparer : IComparer<string?>
{
    public static readonly AddinVersionComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        var (a, b) = (Read(x), Read(y));
        if (a is null || b is null)
            return (a is not null).CompareTo(b is not null);
        for (var i = 0; i < a.Value.Numbers.Length; i++)
            if (a.Value.Numbers[i].CompareTo(b.Value.Numbers[i]) is not 0 and var byNumber)
                return byNumber;

        var (before, other) = (a.Value.PreRelease, b.Value.PreRelease);
        // 1.0 is newer than 1.0-beta.
        if (before.Length == 0 || other.Length == 0)
            return (before.Length == 0).CompareTo(other.Length == 0);
        for (var i = 0; i < Math.Min(before.Length, other.Length); i++)
            if (CompareIdentifiers(before[i], other[i]) is not 0 and var byIdentifier)
                return byIdentifier;
        return before.Length.CompareTo(other.Length);
    }

    // By number where both are numbers, and a number is older than a word.
    private static int CompareIdentifiers(string x, string y) => (Number(x), Number(y)) switch
    {
        ({ } a, { } b) => a.CompareTo(b),
        (null, null) => string.CompareOrdinal(x, y),
        var (a, _) => a is null ? 1 : -1,
    };

    private static (ulong[] Numbers, string[] PreRelease)? Read(string? version)
    {
        if (version is null)
            return null;
        // What follows a plus sign tells builds of one version apart, and says nothing about their order.
        if (version.IndexOf('+') is >= 0 and var plus)
            version = version[..plus];
        var dash = version.IndexOf('-');
        var parts = (dash < 0 ? version : version[..dash]).Split('.');
        if (parts.Length > 4)
            return null;
        var numbers = new ulong[4];
        for (var i = 0; i < parts.Length; i++)
        {
            if (Number(parts[i]) is not { } number)
                return null;
            numbers[i] = number;
        }
        var preRelease = dash < 0 ? [] : version[(dash + 1)..].Split('.');
        return preRelease.All(IsIdentifier) ? (numbers, preRelease) : null;
    }

    private static bool IsIdentifier(string text) => text.Length > 0
        && (text.All(char.IsAsciiDigit) ? Number(text) is not null : text.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));

    private static ulong? Number(string text) =>
        ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
}
