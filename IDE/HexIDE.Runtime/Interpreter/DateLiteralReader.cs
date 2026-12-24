using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// Reads the text between a date literal's <c>#</c> marks. The rules are those that fit 615 literals measured on VB6 SP6, native
/// and p-code alike (#7986): a time before or after the date, or either alone, and a date of two or three fields, one of
/// which may be a month's name. The machine's own date order plays no part.
/// </summary>
internal static partial class DateLiteralReader
{
    // `10:30`, `10.30.15`, `10 P` and `10:30PM`: a colon or a dot between the numbers, and A, P, AM or PM. An hour alone needs
    // one of those.
    [GeneratedRegex(@"^(?<h>[0-9]{1,2})(?:[:.](?<m>[0-9]{1,2})(?:[:.](?<s>[0-9]{1,2}))?[ \t]*(?:(?<half>[AP])M?)?|[ \t]*(?<half>[AP])M?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Time();

    [GeneratedRegex(@"[ \t]*[/,-][ \t]*|[ \t]+", RegexOptions.CultureInvariant)]
    private static partial Regex FieldSeparator();

    [GeneratedRegex(@"[ \t]+", RegexOptions.CultureInvariant)]
    private static partial Regex Blank();

    /// <param name="today">Gives a date with no year its year.</param>
    public static DateTime Read(string inner, DateTime today)
    {
        inner = inner.Trim(' ', '\t');
        if (TryTime(inner, out var time))
            return new DateTime(1899, 12, 30) + time;
        if (TryDate(inner, today.Year, out var date))
            return date;
        foreach (Match gap in Blank().Matches(inner))
        {
            var before = inner[..gap.Index];
            var after = inner[(gap.Index + gap.Length)..];
            if (TryTime(after, out time) && TryDate(before, today.Year, out date)
                || TryTime(before, out time) && TryDate(after, today.Year, out date))
                return date + time;
        }
        throw new VBInvalidDateLiteralException();
    }

    private static bool TryTime(string text, out TimeSpan time)
    {
        time = default;
        if (Time().Match(text) is not { Success: true } match)
            return false;
        int Part(string name) => match.Groups[name] is { Success: true } part ? int.Parse(part.ValueSpan, CultureInfo.InvariantCulture) : 0;
        var (hour, minute, second) = (Part("h"), Part("m"), Part("s"));
        if (hour > 23 || minute > 59 || second > 59)
            return false;
        // `#13 P#` is 13:00.
        if (match.Groups["half"] is { Success: true } half)
            hour = half.Value is "P" or "p" ? hour < 12 ? hour + 12 : hour : hour == 12 ? 0 : hour;
        time = new TimeSpan(hour, minute, second);
        return true;
    }

    private static bool TryDate(string text, int currentYear, out DateTime date)
    {
        date = default;
        int? month = null;
        var numbers = new List<int>(3);
        foreach (var field in FieldSeparator().Split(text))
        {
            if (field.Length is > 0 and <= 4 && int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                numbers.Add(number);
            else if (month is null && MonthNamed(field) is { } named)
                month = named;
            else
                return false;
        }

        switch (month, numbers)
        {
            case ({ } m, [var a]):
                return TryDay(currentYear, m, a, out date) || TryDay(FullYear(a), m, 1, out date);
            case ({ } m, [var a, var b]):
                return TryDay(FullYear(b), m, a, out date) || TryDay(FullYear(a), m, b, out date);
            // Month and day, or day and month, this year. When it's neither, one of the two is a year: `#2/30#` is February 2030.
            case (null, [var a, var b]):
                return TryDay(currentYear, a, b, out date) || TryDay(currentYear, b, a, out date)
                    || TryDay(FullYear(b), a, 1, out date) || TryDay(FullYear(a), b, 1, out date);
            // `#13/2/3#` is 3 February 2013, and `#31/12/1999#`, which can't start with its year, is the 31st.
            case (null, [var a, var b, var c]):
                return TryDay(FullYear(c), a, b, out date) || TryDay(FullYear(a), b, c, out date) || TryDay(FullYear(c), b, a, out date);
            default:
                return false;
        }
    }

    // Any three letters or more that start a month's name, with or without a dot after them.
    private static int? MonthNamed(string text)
    {
        var name = text.EndsWith('.') ? text[..^1] : text;
        if (name.Length < 3)
            return null;
        var at = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.MonthNames,
            month => month.StartsWith(name, StringComparison.OrdinalIgnoreCase));
        return at < 0 ? null : at + 1;
    }

    // `#1/1/0099#` is 1999 too (#5877). The window is DateSerial's (#777).
    private static int FullYear(int year) => year < 100 ? VbLocale.Current.DateTimeFormat.Calendar.ToFourDigitYear(year) : year;

    private static bool TryDay(int year, int month, int day, out DateTime date)
    {
        date = default;
        if (year is < 100 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
            return false;
        date = new DateTime(year, month, day);
        return true;
    }
}
