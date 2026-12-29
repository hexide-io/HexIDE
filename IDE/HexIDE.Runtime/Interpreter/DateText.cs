using System.Buffers;
using System.Globalization;
using System.Text.RegularExpressions;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// A date or a time as VB6 reads it from a text, in any region: two or three numbers, or a month's name with one or two, a single separator or blanks between them, and a time in
/// front or behind. Measured in 37 regions, some 94,000 answers (docs/vb6-fidelity-oracle/a-string-read-as-a-date.md). Nothing else is a date: no weekday, no time zone, no other word.
/// </summary>
internal sealed partial class DateText
{
    private enum Order { DayMonthYear, MonthDayYear, YearMonthDay }

    // What a dot separates: the parts of a time, "10.30", unless the region's own dates have it, "5.1.2026" in German. Where theirs is a dot and a blank, "2026. 1. 5." in Hungarian,
    // a dot alone is still a time's.
    private enum DotIs { InTimes, InDates, InDatesBeforeABlank }

    // One region is asked for again and again.
    private static DateText? last;

    private readonly CultureInfo culture;
    private readonly Order order;
    private readonly DotIs dot;
    private readonly bool endsInSeparator;
    private readonly string timeSeparator;
    private readonly bool eastAsian;
    private readonly Dictionary<string, int> months;
    private readonly string[][] monthsInFull;
    // The region's names of months that aren't letters alone, the longest first: with signs for the vowels, "ธันวาคม", with a blank, a dot or a number in them, "Tháng Giêng", "ม.ค.", "Thg1".
    // VB6 reads the Thai ones and "Thg1" and refuses most others, its own Format$'s text among them (measured in 38 regions). Here a program reads back what it has written.
    private readonly (string Name, string Stands)[] otherNames = [];
    private static DateTimeFormatInfo English => CultureInfo.InvariantCulture.DateTimeFormat;
    private static readonly SearchValues<char> OtherBlanks = SearchValues.Create([.. Enumerable.Range(1, char.MaxValue).Select(c => (char)c).Where(c => c != ' ' && char.IsWhiteSpace(c))]);

    // Whether its short date has more in it than numbers and what separates them.
    private readonly bool hasWords;

    // Whether the region writes its dates and times in signs this knows, so that a text it can't read is no date.
    private readonly bool knowsRegion;

    private DateText(CultureInfo culture)
    {
        this.culture = culture;
        var format = culture.DateTimeFormat;
        // Bulgarian has a word in it, d.MM.yyyy 'г.', and somebody else the day of the week, ddd, M/d/yyyy. Neither says anything of the order (measured in 16 settings).
        var pattern = DayOfTheWeek.Replace(Quoted.Replace(format.ShortDatePattern, ""), "").TrimStart([' ', ',', '.', '/', '-', '(', ')']).TrimEnd([' ', ',', '(', ')']);
        order = pattern switch { ['M', ..] => Order.MonthDayYear, ['y', ..] => Order.YearMonthDay, _ => Order.DayMonthYear };
        hasWords = pattern != format.ShortDatePattern.Trim();
        dot = !pattern.TrimEnd('.').Contains('.') ? DotIs.InTimes : pattern.Contains(". ") ? DotIs.InDatesBeforeABlank : DotIs.InDates;
        endsInSeparator = pattern.EndsWith('.');
        timeSeparator = format.TimeSeparator;
        eastAsian = culture.TwoLetterISOLanguageName is "ja" or "ko" or "zh";
        months = new(StringComparer.Create(culture, ignoreCase: true));
        // Those three have numbers for their months, and take the English names.
        monthsInFull = eastAsian ? [English.MonthNames] : [format.MonthNames, format.MonthGenitiveNames];
        foreach (var names in (string[][])[.. monthsInFull, .. eastAsian ? [English.AbbreviatedMonthNames] : (string[][])[format.AbbreviatedMonthNames, format.AbbreviatedMonthGenitiveNames]])
            for (var i = 0; i < 12; i++)
                if (names[i].TrimEnd('.') is { Length: > 0 } name)
                    months.TryAdd(name, i + 1);
        knowsRegion = format.Calendar is GregorianCalendar && !OtherSigns.IsMatch(pattern) && !OtherSigns.IsMatch(Quoted.Replace(format.LongTimePattern, ""));
        if (eastAsian || format.Calendar is not GregorianCalendar)
            return;
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var names in (string[][])[format.MonthNames, format.MonthGenitiveNames, format.AbbreviatedMonthNames, format.AbbreviatedMonthGenitiveNames])
            for (var i = 0; i < 12; i++)
                if (WithPlainBlanks(names[i]).Trim() is { Length: > 0 } name && !OnlyLetters.IsMatch(name) && name.Any(c => char.IsAsciiLetter(c) || !char.IsAscii(c)))
                    // A letter that no region's names have, and one for the month.
                    foreach (var spelled in (string[])[name, name.TrimEnd('.')])
                        found.TryAdd(spelled, $"\u01C3{(char)('a' + i)}");
        otherNames = [.. Enumerable.OrderByDescending(Enumerable.Select(found, pair => (pair.Key, pair.Value)), pair => pair.Key.Length)];
        foreach (var (_, stands) in otherNames)
            months[stands] = stands[^1] - 'a' + 1;
    }

    internal static DateText For(CultureInfo culture) => last is { } kept && ReferenceEquals(kept.culture, culture) ? kept : last = new DateText(culture);

    /// <summary>The date, the time on 1 January of the year 1 where the text has no date, or null.</summary>
    internal DateTime? Read(string text)
    {
        // A tab, a line's end, a hard space and a wide one are all a blank to VB6.
        text = WithOtherNames(WithPlainBlanks(text));
        text = WithEnglishHalves(eastAsian && text.Any(char.IsLetter) ? WithoutUnits(text) : text);
        if (text.Contains(':'))
            text = BlanksBesideColon.Replace(text, ":");
        if (text.Contains('.') && dot != DotIs.InDates)
            text = (dot == DotIs.InTimes ? DotBetweenNumbers : DotAgainstNumbers).Replace(text, ":");
        if (DateAndTime(text) is { } read)
            return read;
        // The same sign for both, as in Finnish: numbers that make no date are a time, and so are those behind one, "5.1.2026 10.30" and "17 32".
        if (timeSeparator != "." || dot == DotIs.InTimes)
            return null;
        if (AsTime(text) is { } alone && DateAndTime(alone) is { } time)
            return time;
        for (var at = text.IndexOf(' '); at >= 0; at = text.IndexOf(' ', at + 1))
            if (AsTime(text[(at + 1)..]) is { } behind && DateAndTime(text[..at] + " " + behind) is { } both)
                return both;
        return null;
    }

    private static string WithPlainBlanks(string text) => !text.AsSpan().ContainsAny(OtherBlanks) ? text : string.Create(text.Length, text, static (blank, written) =>
    {
        for (var i = 0; i < written.Length; i++)
            blank[i] = char.IsWhiteSpace(written[i]) ? ' ' : written[i];
    });

    // Found before the text's shape is looked at, so no script and no way to cut a name short has to be thought of there. In a longer word, or with another number behind its own, it stands
    // beside what's left of that, and no shape of a date has that.
    private string WithOtherNames(string text)
    {
        foreach (var (name, stands) in otherNames)
            if (text.IndexOf(name, StringComparison.OrdinalIgnoreCase) is >= 0 and var at)
                return text[..at] + stands + text[(at + name.Length)..];
        return text;
    }

    /// <summary>A date as the region itself writes it always reads back, <c>5.1.2026 г.</c> in Bulgarian, with a time beside it too: VB6 reads that one, and no other's with a word or the
    /// day of the week in it. Where a region writes them in signs or a calendar that aren't known here, .NET says
    /// what else is one, but for a day of the week and a time zone, which make no date anywhere.</summary>
    internal DateTime? ReadAsDotNet(string text)
    {
        var format = culture.DateTimeFormat;
        foreach (var shape in (string[])[format.ShortDatePattern + " " + format.LongTimePattern, format.ShortDatePattern, format.LongTimePattern])
            if (DateTime.TryParseExact(text, shape, format, DateTimeStyles.NoCurrentDateDefault, out var written) && written.ToString(shape, format) == text)
                return written;
        for (var at = hasWords ? text.IndexOf(' ') : -1; at >= 0; at = text.IndexOf(' ', at + 1))
            foreach (var (date, clock) in ((string, string)[])[(text[..at], text[(at + 1)..]), (text[(at + 1)..], text[..at])])
                if (DateTime.TryParseExact(date, format.ShortDatePattern, format, DateTimeStyles.None, out var day) && day.ToString(format.ShortDatePattern, format) == date
                    && Read(clock) is { } time && time.Date == DateTime.MinValue)
                    return day + time.TimeOfDay;
        if (knowsRegion || TimeZone.IsMatch(text) || format.DayNames.Concat(format.AbbreviatedDayNames).Any(day => day.Length > 1 && text.Contains(day, StringComparison.OrdinalIgnoreCase)))
            return null;
        return DateTime.TryParse(text, culture, DateTimeStyles.NoCurrentDateDefault, out var read) ? read : null;
    }

    private static string? AsTime(string text) => TimeInNumbers.Match(text) is { Success: true } match
        ? string.Join(':', match.Groups["number"].Captures.Select(number => number.Value)) : null;

    private DateTime? DateAndTime(string text)
    {
        var match = Shape.Match(text);
        if (!match.Success || match.Groups["time"].Captures.Count > 1 || match.Groups["last"].Success && !endsInSeparator)
            return null;
        var (date, clock) = (match.Groups["date"], match.Groups["time"]);
        // Where a dot separates a date's parts, the one behind a month's name does too, and something has to follow it.
        if (dot != DotIs.InTimes && match.Groups["own"] is { Success: true } mark && mark.Index + 1 == date.Index + date.Length
            // "2026. 1. 5." is a date in Hungarian, and "9 2 1." isn't.
            || match.Groups["last"].Success && !match.Groups["month"].Success && match.Groups["gap"].Value.AsSpan().Trim().IsEmpty
            // AM and PM stand in front of a time alone or before the date, and in East Asia behind it too.
            || !eastAsian && date.Success && clock.Index > date.Index && char.IsAsciiLetter(clock.Value.AsSpan().TrimStart() is [var letter, ..] ? letter : ' '))
            return null;
        foreach (Capture written in match.Groups["dot"].Captures)
            if (dot == DotIs.InTimes || dot == DotIs.InDatesBeforeABlank && text[written.Index + 1] != ' ')
                return null;
        var time = TimeSpan.Zero;
        if (clock.Success && !TryTime(clock.Value, out time))
            return null;
        // "PM 5/1/2026 10:30" is 22:30, and in "PM 5/4 9:00" and "PM 5/4" it says nothing.
        if (match.Groups["early"] is { Success: true, Value: ['P' or 'p', ..] } && match.Groups["number"].Captures.Count + (match.Groups["month"].Success ? 1 : 0) == 3 && time.Hours is > 0 and < 12)
            time += TimeSpan.FromHours(12);
        if (!date.Success)
            return clock.Success ? DateTime.MinValue + time : null;
        return DateOf(match) is { } read ? read + time : null;
    }

    // Where numbers have their unit behind them: 2026年1月5日, 10時30分, which is 10时30分 in mainland China, and in Korean 2026년 1월 5일 오후 1시 too. In Chinese a number may be written out,
    // 一月五日, and in Japanese a year may be one of an era, 令和8年 or R8/1/5. AM and PM may touch the time behind them, and an hour alone loses them before a date: "9pm 8-11" is 2009-08-11.
    private string WithoutUnits(string text)
    {
        var language = culture.TwoLetterISOLanguageName;
        if (language == "ja")
            text = Era.Replace(text, era => ((era.Groups["year"].Value == "元" ? 1 : Number(era.Groups["year"])) + (era.Groups["era"].Value.ToUpperInvariant() switch
            {
                "令和" or "R" => 2018, "平成" or "H" => 1988, "昭和" or "S" => 1925, "大正" or "T" => 1911, _ => 1867,
            })).ToString(CultureInfo.InvariantCulture));
        if (language == "zh")
            text = WrittenOut.Replace(text, number => (number.Value.Split('十') is [var tens, var ones] ? 10 * (tens.Length > 0 ? Digits.IndexOf(tens[0]) : 1) + (ones.Length > 0 ? Digits.IndexOf(ones[0]) : 0)
                : Digits.IndexOf(number.Value[0])).ToString(CultureInfo.InvariantCulture));
        text = ChineseDate.Replace(text, YearFirst);
        if (language == "ko")
            text = KoreanTime.Replace(KoreanDate.Replace(text, YearFirst), InNumbers);
        text = (culture.Name is "zh-CN" or "zh-SG" || culture.Name.Contains("Hans") ? SimplifiedTime : ChineseTime).Replace(text, InNumbers);
        return HourAndHalfBeforeMore.Replace(HalfAgainstTime.Replace(text, "$0 "), "$1");

        // With four digits for the year it's read as one in any region's order, and the units say which number is which.
        string YearFirst(Match written)
        {
            var parts = written.Groups["part"].Captures;
            var hasYear = parts.Count == 3 || written.Value.Contains('年') || written.Value.Contains('년');
            return (hasYear ? YearOf(Number(parts[0])) : DateTime.Now.Year).ToString("0000", CultureInfo.InvariantCulture) + "/" + string.Join('/', parts.Skip(hasYear ? 1 : 0).Select(part => part.Value));
        }

        static string InNumbers(Match written) => written.Groups["part"].Captures is [var hour] ? hour.Value + ":0" : string.Join(':', written.Groups["part"].Captures.Select(part => part.Value));
    }

    private const string Digits = "〇一二三四五六七八九";

    // The region's own words for AM and PM are read behind a time, and before it where they aren't cut short. The English ones are read everywhere.
    private string WithEnglishHalves(string text)
    {
        foreach (var (own, english) in ((string, string)[])[(culture.DateTimeFormat.AMDesignator, "AM"), (culture.DateTimeFormat.PMDesignator, "PM")])
        {
            if (own.Length == 0 || own.Equals(english, StringComparison.OrdinalIgnoreCase))
                continue;
            // Every place it stands in: Swedish "em" is in "december" too.
            for (var at = text.IndexOf(own, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(own, at + 1, StringComparison.OrdinalIgnoreCase))
            {
                var (front, behind) = (text[..at].TrimEnd(), text[(at + own.Length)..].TrimStart());
                if (front.Length > 0 && char.IsAsciiDigit(front[^1]) && (behind.Length == 0 || text[at + own.Length] == ' ')
                    || behind.Length > 0 && char.IsAsciiDigit(behind[0]) && (eastAsian || !own.EndsWith('.') && text[at + own.Length] == ' ' && (at == 0 || text[at - 1] == ' ')))
                    return $"{front} {english} {behind}";
            }
        }
        return text;
    }

    private bool TryTime(string written, out TimeSpan time)
    {
        time = default;
        var match = TimeParts.Match(written);
        var (hour, minute, second) = (Number(match.Groups["hour"]), match.Groups["minute"].Success ? Number(match.Groups["minute"]) : 0, match.Groups["second"].Success ? Number(match.Groups["second"]) : 0);
        if (hour > 23 || minute > 59 || second > 59)
            return false;
        // After 12, AM and PM say nothing: "23:05 AM".
        if (match.Groups["half"] is { Success: true, Value: ['P' or 'p', ..] })
            hour = hour < 12 ? hour + 12 : hour;
        else if (match.Groups["half"].Success && hour == 12)
            hour = 0;
        time = new TimeSpan(hour, minute, second);
        return true;
    }

    private DateTime? DateOf(Match match)
    {
        var numbers = match.Groups["number"].Captures;
        var (a, b) = (Number(numbers[0]), numbers.Count > 1 ? Number(numbers[1]) : -1);
        if (match.Groups["month"] is { Success: true, Value: var name })
        {
            var month = MonthOf(name);
            if (month == 0)
                return null;
            // A number that's no day of the month is the year, on the first.
            if (b < 0)
                return Day(DateTime.Now.Year, month, a) ?? Day(YearOf(a), month, 1);
            return order == Order.YearMonthDay ? Day(YearOf(a), month, b) ?? Day(YearOf(b), month, a) : Day(YearOf(b), month, a) ?? Day(YearOf(a), month, b);
        }
        if (b < 0)
            return null;
        if (numbers.Count == 2)
        {
            var year = DateTime.Now.Year;
            return (order == Order.DayMonthYear ? Day(year, b, a) ?? Day(year, a, b) : Day(year, a, b) ?? Day(year, b, a)) ?? Day(YearOf(b), a, 1) ?? Day(YearOf(a), b, 1);
        }
        var c = Number(numbers[2]);
        var (dayFirst, monthFirst, yearFirst) = (Day(YearOf(c), b, a), Day(YearOf(c), a, b), Day(YearOf(a), b, c));
        return order switch
        {
            Order.DayMonthYear => dayFirst ?? monthFirst ?? yearFirst,
            Order.MonthDayYear => monthFirst ?? yearFirst ?? dayFirst,
            _ => yearFirst ?? monthFirst ?? dayFirst,
        };
    }

    // The name in full or cut short, to three letters at the least, and the first of the year that it fits: "jui" is June in French.
    private int MonthOf(string name)
    {
        if (months.TryGetValue(name, out var known))
            return known;
        if (name.Length >= 3)
            foreach (var names in monthsInFull)
                for (var i = 0; i < 12; i++)
                    // Letter by letter too: "sz" is one letter in Hungarian, and "augus" is still August.
                    if (culture.CompareInfo.IsPrefix(names[i], name, CompareOptions.IgnoreCase) || names[i].StartsWith(name, StringComparison.OrdinalIgnoreCase))
                        return i + 1;
        return 0;
    }

    private static DateTime? Day(int year, int month, int day) =>
        year is >= 100 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) ? new DateTime(year, month, day) : null;

    private int YearOf(int number) => number < 100 ? culture.DateTimeFormat.Calendar.ToFourDigitYear(number) : number;

    // However many zeros it begins with. One that's too big is no date in any place.
    private static int Number(Capture digits) => int.TryParse(digits.Value.AsSpan().TrimStart('0') is { Length: > 0 } counted ? counted : "0", NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        ? number : int.MaxValue;

    private const string Time = "(?<time>[0-9]+(?::[0-9]+){1,2}(?: *(?:AM?|PM?))?|[0-9]+ *(?:AM?|PM?)|[AP]M? +[0-9]+(?::[0-9]+){1,2})";
    private const string Between = "(?: *(?:[/,-]|(?<dot>\\.)) *| +)";
    private const string Name = "(?<month>(?!(?:AM?|PM?)(?!\\p{L}))\\p{L}+)(?<own>\\.)?";
    private const string Number1 = "(?<number>[0-9]+)";

    private const string Numbers = $"{Number1}{Between}{Number1}(?:(?<gap>{Between}){Number1}(?<last> *[/,.-])?)?";
    private const string Named = $"(?:{Number1}{Between}{Name}(?:{Between}{Number1}(?<last> *[/,.-])?)?|{Name}{Between}{Number1}(?:{Between}{Number1}(?<last> *[/,.-])?)?|{Number1}{Between}{Number1}{Between}{Name})";

    [GeneratedRegex($"^ *(?:(?:{Time} +|(?<early>[AP]M? +)(?=[0-9]))?(?<date>{Numbers}|{Named})(?:(?: +|(?<=[/,.-]) *){Time})?|{Time}) *$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Shape { get; }

    [GeneratedRegex("(?:(?<half>[AP])M? +)?(?<hour>[0-9]+)(?::(?<minute>[0-9]+))?(?::(?<second>[0-9]+))?(?: *(?<half>[AP])M?)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimeParts { get; }

    [GeneratedRegex("(?<![^ ])(?<era>令和|平成|昭和|大正|明治|[RHSTM]) *(?<year>[0-9]+|元)(?=年|[/-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Era { get; }

    [GeneratedRegex("[一二三四五六七八九]?十[一二三四五六七八九]?|[一二三四五六七八九]")]
    private static partial Regex WrittenOut { get; }

    // "AM10:30", but not the end of a word.
    [GeneratedRegex("(?<!\\p{L})[AP]M?(?=[0-9]+:)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HalfAgainstTime { get; }

    [GeneratedRegex("(?<![0-9:.])([0-9]+) *[AP]M?(?= +(?![0-9]+:)[^ ])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HourAndHalfBeforeMore { get; }

    [GeneratedRegex("(?<![^ ])(?:(?:(?<part>[0-9]+) *年 *)?(?<part>[0-9]+) *月 *(?<part>[0-9]+) *日|(?<part>[0-9]+) *年 *(?<part>[0-9]+) *月)(?![^ ])")]
    private static partial Regex ChineseDate { get; }

    [GeneratedRegex("(?<![^ ])(?:(?:(?<part>[0-9]+) *년 *)?(?<part>[0-9]+) *월 *(?<part>[0-9]+) *일|(?<part>[0-9]+) *년 *(?<part>[0-9]+) *월)(?![^ ])")]
    private static partial Regex KoreanDate { get; }

    [GeneratedRegex("(?<part>[0-9]+) *時(?: *(?<part>[0-9]+) *分(?: *(?<part>[0-9]+) *秒)?)?(?= *(?:[AP]M?)? *$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChineseTime { get; }

    [GeneratedRegex("(?<part>[0-9]+) *时(?: *(?<part>[0-9]+) *分(?: *(?<part>[0-9]+) *秒)?)?(?= *(?:[AP]M?)? *$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SimplifiedTime { get; }

    [GeneratedRegex("(?<part>[0-9]+) *시(?: *(?<part>[0-9]+) *분(?: *(?<part>[0-9]+) *초)?)?(?= *(?:[AP]M?)? *$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KoreanTime { get; }

    [GeneratedRegex("(?<!\\p{L})(?:T|Z|GMT|UTC)(?!\\p{L})|:[0-9]+ *[+-]|[+/-] *[0-9]{1,2}:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimeZone { get; }

    [GeneratedRegex("(?<=[0-9]) *: *(?=[0-9])")]
    private static partial Regex BlanksBesideColon { get; }

    [GeneratedRegex("(?<=[0-9])\\. *(?=[0-9])")]
    private static partial Regex DotBetweenNumbers { get; }

    [GeneratedRegex("(?<=[0-9])\\.(?=[0-9])")]
    private static partial Regex DotAgainstNumbers { get; }

    [GeneratedRegex($"^ *{Number1}(?: *[/,.-] *| +){Number1}(?:(?: *[/,.-] *| +){Number1})? *$")]
    private static partial Regex TimeInNumbers { get; }

    [GeneratedRegex("^\\p{L}+\\.?$")]
    private static partial Regex OnlyLetters { get; }

    [GeneratedRegex("'[^']*'")]
    private static partial Regex Quoted { get; }

    [GeneratedRegex("d{3,}")]
    private static partial Regex DayOfTheWeek { get; }

    [GeneratedRegex("[^dMyHhmst/:., ()-]")]
    private static partial Regex OtherSigns { get; }
}
