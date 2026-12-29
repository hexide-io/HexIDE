using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Antlr4.Runtime;

namespace HexIDE.Runtime.Interpreter;

// Phase 3 — Date/Time intrinsics. Parts (Year..Second, Weekday) -> Integer; DateAdd/DateSerial/TimeSerial ->
// Date; DateDiff -> Long; Timer -> Single. All pinned against vb6.exe: Weekday defaults to a vbSunday base;
// DateSerial/TimeSerial roll over out-of-range fields; DateAdd clamps month-ends (Jan31 +1m -> Feb29);
// DateDiff counts interval BOUNDARIES crossed (8:30->9:15 = 1 hour), not the floored difference.
public partial class VB6BuiltIns
{
    // VB6 date serial 0 = 1899-12-30; time-only values are built on this epoch.
    private static readonly DateTime Epoch = new DateTime(1899, 12, 30);

    private static void RegisterDateTime(Dictionary<string, BuiltinFn> d)
    {
        // Clock (non-deterministic). Now and Time are whole seconds; only Timer has a fraction (measured, #783).
        d["Now"]   = (_, _, _) => new Vb6Value(VbDate.FromDateTime(WholeSeconds(DateTime.Now)));
        d["Date"]  = (_, _, _) => new Vb6Value(VbDate.FromDateTime(DateTime.Now.Date));
        d["Time"]  = (_, _, _) => new Vb6Value(VbDate.FromDateTime(Epoch + WholeSeconds(DateTime.Now).TimeOfDay));
        d["Timer"] = (_, _, _) => new Vb6Value((float)DateTime.Now.TimeOfDay.TotalSeconds);

        // Parts -> Integer, or Null of Null (measured, #8138).
        d["Year"]    = (_, a, _) => OfDate(a[0], date => date.Year);
        d["Month"]   = (_, a, _) => OfDate(a[0], date => date.Month);
        d["Day"]     = (_, a, _) => OfDate(a[0], date => date.Day);
        d["Hour"]    = (_, a, _) => OfDate(a[0], date => date.Hour);
        d["Minute"]  = (_, a, _) => OfDate(a[0], date => date.Minute);
        d["Second"]  = (_, a, _) => OfDate(a[0], date => date.Second);
        // The first day is a typed argument, converted before the date is read but checked after it: Weekday("x", -1) is 13.
        d["Weekday"] = (_, a, _) => { var fdow = FdowArgument(a, 1); return OfDate(a[0], date => WeekdayNum(date, FirstDay(fdow))); };

        // Constructors -> Date.
        // Typed arguments convert last to first, so DateSerial(Null, 1, "") is 13 (measured, #8138).
        d["DateSerial"] = (_, a, _) => { int day = AsInteger(a[2]), month = AsInteger(a[1]), year = AsInteger(a[0]); return DateSerial(year, month, day); };
        d["TimeSerial"] = (_, a, _) => { int s = AsInteger(a[2]), m = AsInteger(a[1]), h = AsInteger(a[0]); return TimeSerial(h, m, s); };
        // Each takes its part of the instant, the date rounded to the second: DateValue of 1999-12-31 23:59:59.6 is
        // 1 January 2000, and TimeValue of 12:00:00.6 exactly 12:00:01 (measured, #783).
        d["DateValue"]  = (_, a, _) => new Vb6Value(VbDate.FromDateTime(AsDateText(a[0]).Date));
        d["TimeValue"]  = (_, a, _) => new Vb6Value(VbDate.FromDateTime(Epoch + AsDateText(a[0]).TimeOfDay));

        // Arithmetic.
        // A Null date gives Null, once the typed arguments have converted (measured, #8138).
        d["DateAdd"]  = (_, a, _) =>
        {
            var count = DateAddCount(a[1]);
            var interval = Interval(a[0]);
            return a[2].IsNull ? Vb6Value.Null : DateAdd(interval, count, AsSerialDate(a[2]));
        };
        d["DateDiff"] = (_, a, _) =>
        {
            if (Supplied(a, 4))
                _ = AsInt(a[4]);
            var fdow = FdowArgument(a, 3);
            var interval = Interval(a[0]);
            if (a[1].IsNull || a[2].IsNull) return Vb6Value.Null;
            var count = DateDiff(interval, AsDate(a[1]), AsDate(a[2]), fdow);
            return count is >= int.MinValue and <= int.MaxValue ? new Vb6Value(count) : new Vb6Value((double)count);   // measured, #8138
        };
        d["DatePart"] = (_, a, _) =>
        {
            int firstWeek = Supplied(a, 3) ? AsInt(a[3]) : 1, fdow = FdowArgument(a, 2);
            var interval = Interval(a[0]);
            return OfDate(a[1], date => DatePart(interval, date, fdow, firstWeek));
        };

        // Names -> String (current culture).
        d["MonthName"]   = (_, a, _) => { var brief = Abbreviated(a); return MonthName(AsInt(a[0]), brief); };
        d["WeekdayName"] = (_, a, _) =>
        {
            var fdow = FdowArgument(a, 2, omitted: 0);
            var brief = Abbreviated(a);
            return WeekdayName(AsInt(a[0]), brief, FirstDay(fdow));
        };
    }

    // MonthName's and WeekdayName's Abbreviate, a Boolean read as CBool reads it.
    private static bool Abbreviated(IReadOnlyList<Vb6Value> a) =>
        Supplied(a, 1) && (a[1].Type == Vb6Value.ValueType.Error ? throw new VBRunTimeException(VBStandardError.TypeMismatch) : CBool(a[1]).Value is true);

    private static Vb6Value OfDate(Vb6Value v, Func<DateTime, int> part) => v.IsNull ? Vb6Value.Null : new Vb6Value(part(AsDate(v)));

    private static string Interval(Vb6Value v) => StringArgument(v).Trim().ToLowerInvariant();

    private static DateTime WholeSeconds(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, t.Kind);

    // The FirstDayOfWeek argument at index i. Left out it is vbSunday, but for WeekdayName vbUseSystemDayOfWeek, 0, which is
    // the regional setting's first day (measured under en-GB, en-US and de-DE, #7846).
    private static int Fdow(IReadOnlyList<Vb6Value> a, int i) => FirstDay(FdowArgument(a, i));

    private static int FdowArgument(IReadOnlyList<Vb6Value> a, int i, int omitted = 1) => Supplied(a, i) ? AsInt(a[i]) : omitted;

    private static int FirstDay(int f)
    {
        if (f is < 0 or > 7) throw InvalidCall();   // measured, #7846
        return f == 0 ? (int)VbLocale.Current.DateTimeFormat.FirstDayOfWeek + 1 : f;
    }

    // DateSerial's and TimeSerial's arguments are Integers: 32768, or 32767.5, which rounds to it, is 6 (measured, #7846).
    private static int AsInteger(Vb6Value v)
    {
        var n = v.Value is long l ? l : AsInt(v);
        return n is >= short.MinValue and <= short.MaxValue ? (int)n : throw new VBRunTimeException(VBStandardError.Overflow);
    }

    /// <summary>
    /// A time written without a date is that time on the zero date, 30 December 1899, which is what lets
    /// <c>CStr(#10:30:00 AM#)</c> leave the date out and <c>CDbl</c> of it be 0.4375. Parsed with
    /// <see cref="DateTimeStyles.NoCurrentDateDefault"/>, .NET puts such a time on 1 January 0001, which no VB6 date
    /// can be (its range starts in the year 100); without it, on today's date, which is what the literal used to get.
    /// </summary>
    internal static DateTime OnZeroDateIfTimeOnly(DateTime parsed)
        => parsed.Date == DateTime.MinValue ? Epoch + parsed.TimeOfDay : parsed;

    private static readonly Regex ZerosInFront = new(@"(?<![0-9])0+(?=[0-9]{2})", RegexOptions.CultureInvariant);
    private static readonly Regex DotBetweenDigits = new(@"(?<=\d)\.(?=\d)", RegexOptions.CultureInvariant);
    private static readonly Regex CommaBetweenDigits = new(@"(?<=\d) *, *(?=\d)", RegexOptions.CultureInvariant);
    private static readonly Regex TwoNumbers = new(@"^\s*(\d{1,4})\s*[/\- ]\s*(\d{1,4})\s*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// A String read as a Date, by <c>CDate</c> and by a store into a Date alike, which VB6 gives one answer through
    /// (measured, #967): a date or a time in the program's locale first, and failing that the number <c>CDbl</c> reads,
    /// as a serial. So <c>"1/2/2003"</c> is a date, <c>"36526.5"</c> noon on 1 January 2000, and <c>"&amp;H10"</c>,
    /// <c>"(3)"</c> and <c>"1e3"</c> the days they count. Text that is neither, or a serial outside the Date range, is
    /// Type mismatch, not Overflow: <c>"2958466"</c> and <c>"1e400"</c> are 13, where <c>CDate(3000000#)</c> is 6.
    /// </summary>
    internal static Vb6Value StringToDate(string text, ParserRuleContext? ctx)
    {
        if (TryReadDate(text.Trim(), out var date))
            return new Vb6Value(VbDate.FromDateTime(OnZeroDateIfTimeOnly(date)));
        double serial;
        try { serial = ToNum(new Vb6Value(text)); }
        catch (VBRunTimeException) { throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch); }
        return VbDate.InRange(serial)
            ? new Vb6Value(new VbDate(serial))
            : throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
    }

    // The first two numbers of a date, when they could be a day and a month: one or two digits each, separated by
    // what VB6 reads between them. A dot is not among them: under en-GB, "1.2.2003" is not a date at all (measured).
    private static readonly Regex LeadingDayAndMonth = new(@"^(\s*)(\d{1,2})([/\- ]+)(\d{1,2})(?!\d)", RegexOptions.CultureInvariant);

    private static readonly Regex DayMonthWithTime = new(@"^\s*(\d{1,2}\s*[/\-]\s*\d{1,2})\s+(\d{1,2}:\d{1,2}(?::\d{1,2})?(?:\s*[AP]M)?)\s*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>
    /// Text a program reads as a date, in its locale (#777). When the locale's order makes an impossible date, VB6
    /// reads the first two numbers the other way round, and so does this (#793).
    /// </summary>
    /// <remarks>
    /// Measured under en-GB, which puts the day first: <c>CDate("1/13/2003")</c> is 13 January 2003, with or without
    /// a time after it, with dashes, spaces or mixed separators, and with a two-digit year (<c>"1/13/30"</c> is 2030)
    /// or none (<c>"1/13"</c> is 13 January this year). <c>"12/1/2003"</c> is still 12 January: the swap happens only
    /// when the locale's order fails. It does not rescue a date impossible both ways round (<c>"31/2/2003"</c>,
    /// <c>"13/13/2003"</c>), a year first (<c>"2003/13/1"</c>), or a month and a year (<c>"13/2003"</c>): each is Type
    /// mismatch. A locale that puts the month first is taken to swap the same way, which is not measured.
    /// </remarks>
    // .NET 11 can read "24.0" as a time rolling into year 1. VB6 reads serial 24,
    // but IsDate is False (SP6 String-to-Date measurements, #967; CDate repeated in #4017).
    internal static bool TryReadDate(string text, out DateTime result)
        => TryReadDateCore(text, out result) && (result.Year >= 100 || result.Date == DateTime.MinValue);

    private static bool TryReadDateCore(string text, out DateTime result)
    {
        text = UntilNul(text);
        // Date text between # signs is no date (measured, #8138). .NET's parser passes over them.
        if (text.Contains('#'))
        {
            result = default;
            return false;
        }
        // Only a number's value counts in a date or a time, however many zeros it begins with: "1:030" is 1:30, "0.00001" 00:01 and "01/02/0002" the
        // year 2002. Digits and nothing else are still no date, and neither is "0.001." (measured for 379 texts, #8749).
        if (text.Contains('0') && !text.EndsWith('.'))
            text = ZerosInFront.Replace(text, "");
        var culture = VbLocale.Current;
        // A dot between two digits separates a time's parts, never a date's (measured under en-GB, #967): "1.5" is 01:05,
        // "10.30.15" 10:30:15, "1.5 PM" 13:05 and "1/2/2003 1.5" 01:05 on that day, while "1.2.2003" and "13.1.2003" are
        // no date (#800), and "1.60" and "24.0" no time. .NET takes a dot as a date separator in any culture. A locale
        // whose own date separator is a dot is left to its own reading, which is not measured.
        if (culture.DateTimeFormat.DateSeparator != "." && text.Contains('.'))
            text = DotBetweenDigits.Replace(text, culture.DateTimeFormat.TimeSeparator);
        // A comma between two numbers separates a date's parts, as a slash does (measured under en-GB): "1,5" is 1 May,
        // "1,13" 13 January and "1,5 10:30" 10:30 on 1 May. Not where a comma is the decimal separator, which is not measured.
        if (culture.NumberFormat.NumberDecimalSeparator != "," && text.Contains(','))
            text = CommaBetweenDigits.Replace(text, culture.DateTimeFormat.DateSeparator);
        if (TryMonthNameAndNumber(text, culture, out result) is { } isDate)
            return isDate;
        if (DateTime.TryParse(text, culture, DateTimeStyles.NoCurrentDateDefault, out result))
            return true;
        // Text in exactly the shapes CStr writes always reads back. The lenient parse above does not guarantee it:
        // on macOS, whose ICU data differs, it could not read the date CStr had just written under ar-SA.
        var format = culture.DateTimeFormat;
        if (DateTime.TryParseExact(text.Trim(),
                [format.ShortDatePattern + " " + format.LongTimePattern, format.ShortDatePattern, format.LongTimePattern],
                format, DateTimeStyles.NoCurrentDateDefault, out result))
            return true;
        var leading = LeadingDayAndMonth.Match(text);
        if (leading.Success)
        {
            var swapped = leading.Groups[1].Value + leading.Groups[4].Value + leading.Groups[3].Value + leading.Groups[2].Value
                          + text[leading.Length..];
            if (DateTime.TryParse(swapped, culture, DateTimeStyles.NoCurrentDateDefault, out result))
                return true;
        }
        // .NET refuses a yearless numeric date followed by a time (#1445). Read the date alone through
        // this same reader so its locale order (and impossible-order fallback) stays the untimed one's.
        var timedPair = DayMonthWithTime.Match(text);
        if (timedPair.Success && TryReadDate(timedPair.Groups[1].Value, out var day)
            && day.Year == DateTime.Now.Year
            && DateTime.TryParse(timedPair.Groups[2].Value, culture, DateTimeStyles.NoCurrentDateDefault, out var time))
        {
            result = day.Date.Add(time.TimeOfDay);
            return true;
        }
        return TryMonthAndYear(text, culture, out result);
    }

    private static readonly Regex MonthNameAndNumber = new(
        @"^(?:(?<time>[0-9]+:[0-9:]+ *(?:[AP]M?)?|[0-9]+ *[AP]M?) +)?(?:(?<number>[0-9]{1,5})(?<dot>\.?)(?<gap>[ \-,/]*)(?<name>\p{L}+)\.?|(?<name>\p{L}+)(?<gap>\.?[ \-,/]*)(?<number>[0-9]{1,5}))"
        + @"(?: +(?<time>[0-9]+:[0-9:]+ *(?:[AP]M?)?|[0-9]+ *[AP]M?))?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // A month's name and one number is that day of the month this year, "Jan 2" and "2 Jan" alike, and with a number the month hasn't got, it's the first of
    // the month in that year: "31 February" is 1 February 2031 and "Jan 00" 1 January 2000. A time stands before it or after it (measured for 80 texts).
    // .NET takes any number for the year. Null for a text of another kind.
    private static bool? TryMonthNameAndNumber(string text, CultureInfo culture, out DateTime result)
    {
        result = default;
        if (MonthNameAndNumber.Match(text) is not { Success: true } match)
            return null;
        var month = MonthNamed(match.Groups["name"].Value, culture);
        if (month == 0)
            return null;
        // "Sep5" and "5. Sep" are no dates.
        if (match.Groups["gap"].Length == 0 || match.Groups["dot"].Length > 0 && culture.DateTimeFormat.DateSeparator != "." || match.Groups["time"].Captures.Count > 1)
            return false;
        var number = int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture);
        if (number >= 1 && number <= DateTime.DaysInMonth(DateTime.Now.Year, month))
            result = new DateTime(DateTime.Now.Year, month, number);
        else if (!TryFirstOfMonth(month, number, culture, out result))
            return false;
        if (match.Groups["time"] is not { Success: true, Value: var written })
            return true;
        // "10:30A" is 10:30 AM.
        if (written[^1] is 'A' or 'a' or 'P' or 'p')
            written += "M";
        if (!DateTime.TryParse(written, culture, DateTimeStyles.NoCurrentDateDefault, out var time) || time.Date != DateTime.MinValue)
            return false;
        result += time.TimeOfDay;
        return true;
    }

    // The name in full or cut short, to three letters at the least: "Sept", "Septem" (measured under en-GB). A language's own short names count too. One cut
    // short that fits two months, as "jui" does in French, or that is a day of the week's short name, as "mar" is, is left to .NET, as it was: what VB6 makes of it isn't measured.
    private static int MonthNamed(string name, CultureInfo culture)
    {
        var format = culture.DateTimeFormat;
        foreach (var names in (string[][])[format.MonthNames, format.AbbreviatedMonthNames, format.MonthGenitiveNames, format.AbbreviatedMonthGenitiveNames])
            for (var i = 0; i < 12; i++)
                if (names[i].Length > 0 && string.Compare(names[i].TrimEnd('.'), name, ignoreCase: true, culture) == 0)
                    return i + 1;
        if (name.Length < 3 || Array.Exists(format.AbbreviatedDayNames, day => string.Compare(day.TrimEnd('.'), name, ignoreCase: true, culture) == 0))
            return 0;
        var month = 0;
        for (var i = 0; i < 12; i++)
            if (culture.CompareInfo.IsPrefix(format.MonthNames[i], name, CompareOptions.IgnoreCase))
            {
                if (month > 0)
                    return 0;
                month = i + 1;
            }
        return month;
    }

    // Two numbers that are no day and month either way round are a month and a year, or failing that a year and a month,
    // on the first of the month, with a year below 100 in the regional window (measured under en-GB, #967): "1,000" and
    // "1 000" are 1 January 2000, "12,345" 1 December 345, and "0,5" 1 May 2000. "31,13" is neither, and is the number
    // 3113. .NET reads "1/2003" so but not "1/000", and never a year first.
    private static bool TryMonthAndYear(string text, CultureInfo culture, out DateTime result)
    {
        result = default;
        var pair = TwoNumbers.Match(text);
        if (!pair.Success || !int.TryParse(pair.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var first)
            || !int.TryParse(pair.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var second))
            return false;
        return TryFirstOfMonth(first, second, culture, out result) || TryFirstOfMonth(second, first, culture, out result);
    }

    private static bool TryFirstOfMonth(int month, int year, CultureInfo culture, out DateTime result)
    {
        result = default;
        if (month is < 1 or > 12 || year > 9999)
            return false;
        if (year < 100)
            year = culture.DateTimeFormat.Calendar.ToFourDigitYear(year);
        result = new DateTime(year, month, 1);
        return true;
    }

    // VB6 date serial (OLE Automation) — accepts a Date, a numeric serial, or a String as CDate reads it, a serial
    // included (measured, #967: DateAdd("d", 1, "36526") is 02/01/2000, Year("1,000") 2000, Format("36526", "dd/mm/yyyy")
    // 01/01/2000, and DateAdd("d", 1, "2958466") 13). The serial is kept exactly, a fraction of a second included (#783).
    // These arguments are Variants, so a number past the Date range is 13, but FormatDateTime's is 6 (measured, #8138).
    private static VbDate AsSerialDate(Vb6Value v, VBStandardError? outOfRange = null)
    {
        if (v.Value is VbDate date) return date;
        if (v.IsNull) throw InvalidUseOfNull();
        if (v.WithoutOddBytes("VB6BuiltIns.DateTime text use").Value is string s)
            return (VbDate)StringToDate(s, null).Value!;
        var serial = AsDouble(v);
        return VbDate.InRange(serial) ? new VbDate(serial) : throw new VBRunTimeException(outOfRange ?? VBStandardError.TypeMismatch);
    }

    // The instant a date function reads: the serial rounded to the second, as VB6 shows it (#783, VbDate.Instant).
    private static DateTime AsDate(Vb6Value v) => AsSerialDate(v).Instant;

    // DateValue and TimeValue take a String, and read it as date text only, with no serial (measured, #967: DateValue("36526")
    // and TimeValue("36526.5") are 13, where TimeValue("1.5") is 01:05). So a number is its text too: DateValue(36526) is 13
    // and TimeValue(1.5) 01:05 (measured, #8138).
    private static DateTime AsDateText(Vb6Value v)
    {
        if (v.Value is VbDate)
            return AsDate(v);
        return TryReadDate(StringArgument(v).Trim(), out var date)
            ? OnZeroDateIfTimeOnly(date) : throw new VBRunTimeException(VBStandardError.TypeMismatch);
    }

    // 1=Sunday..7=Saturday shifted so the firstDayOfWeek day is 1.
    private static int WeekdayNum(DateTime dt, int fdow) => ((int)dt.DayOfWeek - (fdow - 1) + 7) % 7 + 1;

    // Two-digit years follow the regional window, not a fixed rule (#777, measured): with Windows' default window
    // ending in 2049, DateSerial(30, 1, 1) is 2030, (49, ...) is 2049 and (50, ...) is 1950, against the documented
    // 0-29/30-99 split. The locale's calendar carries that window: its DateTimeFormat's, which is Gregorian for a
    // program, not CultureInfo.Calendar, which under th-TH would put 30 in the Buddhist year 2530. Four-digit years
    // pass through.
    // The months are carried into the year first, and the year they give is the one that is read (measured for 308 dates, #8744):
    // DateSerial(100, 0, 1) is December of the year 99, which is 1999, DateSerial(99, 13, 1) is the year 100, and a year below 0
    // counts back from 2000. A January reached from below is counted as the thirteenth month of the year before, which is what
    // makes DateSerial(101, -11, 1) 1 January 2000 and not the year 100.
    private static Vb6Value DateSerial(int year, int month, int day)
    {
        if (month > 12)
        {
            year += (month - 1) / 12;
            month = (month - 1) % 12 + 1;
        }
        else if (month < 1)
        {
            var back = 1 + (1 - month) / 12;
            year -= back;
            month += back * 12;
        }
        year = year < 0 ? year + 2000 : year <= 99 ? VbLocale.Current.DateTimeFormat.Calendar.ToFourDigitYear(year) : year;
        try { return DateInRange(new DateTime(year, 1, 1).AddMonths(month - 1).AddDays(day - 1)); }
        catch (ArgumentOutOfRangeException) { throw InvalidCall(); }
    }

    // A Date can't be before 1 January 100, where a DateTime can (measured, #8744).
    private static Vb6Value DateInRange(DateTime date) =>
        date.Year >= 100 ? new Vb6Value(VbDate.FromDateTime(date)) : throw InvalidCall();

    // DateAdd's count is cut toward zero, as Fix cuts it, and held as a Long: DateAdd("s", 0.6, d), ("d", -0.6, d) and
    // ("yyyy", -0.6, d) count 0, ("h", -1.6, d) counts -1, and 2147483648 is Overflow (measured, #783).
    private static int DateAddCount(Vb6Value v)
    {
        var count = Math.Truncate(AsDouble(v));
        if (count < int.MinValue || count > int.MaxValue)
            throw new VBRunTimeException(VBStandardError.Overflow);
        return (int)count;
    }

    /// <summary>
    /// DateAdd, as measured on vb6.exe (#783, oracle "A date's fraction of a second"). Years, quarters and months move the
    /// instant, the date rounded to the second, along the calendar, and land on a whole second: a month after 1999-12-31
    /// 23:59:59.6 is exactly 2000-02-01, and a month after 12:00:00.6 on the epoch exactly 30 January 1900 12:00:01, even
    /// with a count of 0. Days, weeks, hours, minutes and seconds are added to the date as it is, its fraction of a second
    /// kept bit for bit, along the continuous line a date before the epoch is counted on (VbDate.Continuous): a day back
    /// from 12:00:00.6 on the epoch is 29 December 12:00:00.6.
    /// </summary>
    private static Vb6Value DateAdd(string iv, int n, VbDate date)
    {
        double? add = iv switch
        {
            "y" or "d" or "w" => n,
            "ww" => n * 7.0,
            "h" => n / 24.0,
            "n" => n / 1440.0,
            "s" => n / 86400.0,
            _ => null,
        };
        if (add is { } days)
        {
            var serial = VbDate.SerialOfContinuous(date.Continuous + days);
            // Past the Date range (e.g. DateAdd("yyyy", 100000, Now)) is Err 5 (oracle-verified: DateAdd gives Invalid
            // procedure call, NOT Overflow).
            return VbDate.InRange(serial) ? new Vb6Value(new VbDate(serial)) : throw InvalidCall();
        }
        var months = iv switch
        {
            "yyyy" => 12L * n,
            "q" => 3L * n,
            "m" => n,
            _ => throw InvalidCall(),
        };
        if (Math.Abs(months) > 12L * 10000)
            throw InvalidCall();
        try { return DateInRange(date.Instant.AddMonths((int)months)); }
        catch (ArgumentOutOfRangeException) { throw InvalidCall(); }
    }

    // The seconds as a part of a day, sign included: TimeSerial(-2, 0, 0) is -0.0833, two hours to take away, and not the moment
    // two hours before the epoch, whose serial is -1.9167 (measured to the bit for 600 calls, #8720). Its three Integers can't
    // leave the Date range.
    private static Vb6Value TimeSerial(int h, int m, int s) =>
        new(new VbDate((h * 3600 + m * 60 + s) / 86400.0));

    // Boundary-counting: floor each operand to the interval, then subtract (verified vs vb6.exe).
    private static long DateDiff(string iv, DateTime d1, DateTime d2, int fdow) => iv switch
    {
        "yyyy" => d2.Year - d1.Year,
        "q" => (d2.Year * 4 + (d2.Month - 1) / 3) - (d1.Year * 4 + (d1.Month - 1) / 3),
        "m" => (d2.Year * 12 + d2.Month) - (d1.Year * 12 + d1.Month),
        "y" or "d" => (long)(d2.Date - d1.Date).TotalDays,
        "w" => (d2.Date - d1.Date).Days / 7,
        "ww" => (WeekStart(d2.Date, FirstDay(fdow)) - WeekStart(d1.Date, FirstDay(fdow))).Days / 7,
        "h" => (long)(Floor(d2, "h") - Floor(d1, "h")).TotalHours,
        "n" => (long)(Floor(d2, "n") - Floor(d1, "n")).TotalMinutes,
        "s" => (long)(Floor(d2, "s") - Floor(d1, "s")).TotalSeconds,
        _ => throw InvalidCall(),
    };

    private static int DatePart(string iv, DateTime dt, int fdow, int firstWeek) => iv switch
    {
        "yyyy" => dt.Year,
        "q" => (dt.Month - 1) / 3 + 1,
        "m" => dt.Month,
        "y" => dt.DayOfYear,
        "d" => dt.Day,
        "w" => WeekdayNum(dt, FirstDay(fdow)),
        "ww" => WeekOfYear(dt, FirstDay(fdow), firstWeek),
        "h" => dt.Hour,
        "n" => dt.Minute,
        "s" => dt.Second,
        _ => throw InvalidCall(),
    };

    private static DateTime Floor(DateTime d, string unit) => unit switch
    {
        "h" => new DateTime(d.Year, d.Month, d.Day, d.Hour, 0, 0),
        "n" => new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0),
        _ => new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, d.Second),
    };

    private static DateTime WeekStart(DateTime d, int fdow)
    {
        int target = (fdow - 1) % 7;                 // 0=Sunday..6=Saturday
        int back = ((int)d.DayOfWeek - target + 7) % 7;
        return d.AddDays(-back);
    }

    /// <summary>
    /// The week of the year, for DatePart and Format's "ww" (#7877, measured for every first day and first week over twelve
    /// year ends): week 1 holds 1 January (vbFirstJan1, 1), is the first with four days in the year (vbFirstFourDays, 2) or
    /// the first full one (vbFirstFullWeek, 3), and vbUseSystem, 0, takes the regional setting's. Anything else is 5.
    /// <para>
    /// With vbFirstFourDays the last days of December can be in week 1 of the next year. VB6 gives 53 for the first of
    /// them before a leap year, as for Monday 29 December 2003. Microsoft documented that as a bug, so HexIDE gives 1.
    /// </para>
    /// </summary>
    private static int WeekOfYear(DateTime d, int fdow, int firstWeek)
    {
        var rule = firstWeek switch
        {
            0 => VbLocale.Current.DateTimeFormat.CalendarWeekRule,
            1 => CalendarWeekRule.FirstDay,
            2 => CalendarWeekRule.FirstFourDayWeek,
            3 => CalendarWeekRule.FirstFullWeek,
            _ => throw InvalidCall(),
        };
        // A week that starts on 29 December or later has four days or more in January.
        if (rule == CalendarWeekRule.FirstFourDayWeek && WeekStart(d.Date, fdow) is { Month: 12, Day: > 28 })
            return 1;
        return CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(d, rule, (DayOfWeek)(fdow - 1));
    }

    private static Vb6Value MonthName(int m, bool abbreviate)
    {
        if (m is < 1 or > 12) throw InvalidCall();
        var dfi = VbLocale.Current.DateTimeFormat;
        return new Vb6Value(abbreviate ? ShortMonth(dfi, m) : dfi.GetMonthName(m));
    }

    private static Vb6Value WeekdayName(int weekday, bool abbreviate, int fdow)
    {
        if (weekday is < 1 or > 7) throw InvalidCall();
        var day = (DayOfWeek)(((fdow - 1) + (weekday - 1)) % 7);
        var dfi = VbLocale.Current.DateTimeFormat;
        return new Vb6Value(abbreviate ? dfi.GetAbbreviatedDayName(day) : dfi.GetDayName(day));
    }
}
