using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HexIDE.Runtime.Interpreter;

// Phase 3.7 — Format / Format$. Numeric formatting (facets 3.7.1 + 3.7.2), verified against vb6.exe:
//  * Rounds HALF-AWAY-FROM-ZERO on the value's decimal digits (Format(2.5,"0")="3") — NOT CInt's banker's.
//  * '0' forces a digit; '#' shows one only when significant; ',' groups; '%' scales x100; other chars are text, and
//    stay where they are among the digits: "(000) 000-0000".
//  * The first code in a mask decides whether it is a number's, a date's or a String's (KindOf). After it, the others' codes
//    are text: "0 metres", "yyyy 0".
//  * Sections "pos;neg;zero;null" route by sign — the negative section receives the ABSOLUTE value (so it must
//    supply its own sign/parens). An empty one uses the first's mask, and the zero section goes by the rounded number.
//  * Scientific "0.00E+00": E+ always shows the exponent sign, E- only for a negative exponent. An 'e' with no sign after
//    it is a letter, dropped where it ends a number's section.
//  * A trailing ',' at the end of the integer part scales down by 1000 each ("#,##0," of 1234567 -> "1,235").
// Date, string and Boolean masks land in 3.7.3 / 3.7.4. (Format$ awaits the $-type-hint dispatch.)
public partial class VB6BuiltIns
{
    private static void RegisterFormat(Dictionary<string, BuiltinFn> d)
    {
        d["Format"] = (_, a, _) => FormatValue(a);
        d["FormatNumber"] = (_, a, _) => FormatFigure(a, "Number");
        d["FormatCurrency"] = (_, a, _) => FormatFigure(a, "Currency");
        d["FormatPercent"] = (_, a, _) => FormatFigure(a, "Percent");
        d["FormatDateTime"] = (_, a, _) => FormatDateTimeValue(a);
    }

    // FormatNumber, FormatPercent and FormatCurrency (#2515 and #8138, measured under en-GB, native and p-code). #8680: what the regional
    // settings decide, measured one setting at a time and under 258 languages.
    private static Vb6Value FormatFigure(IReadOnlyList<Vb6Value> a, string kind)
    {
        if (!Supplied(a, 0) || a.Count > 5)
            throw new NotImplementedException("Formatting with this argument list is not implemented yet");
        // Typed arguments, converted last to first and then checked (measured, #8138).
        int groupFlag = FigureArgument(a, 4), parensFlag = FigureArgument(a, 3), leadingFlag = FigureArgument(a, 2);
        int digits = Supplied(a, 1) ? Convert.ToInt32(NumericArgument(a[1], Vb6Value.ValueType.Long).Value) : -1;
        bool money = kind == "Currency";
        if (digits < -1 || money && digits > 255) throw InvalidCall();
        bool? leadingAsked = FigureFlag(leadingFlag), parens = FigureFlag(parensFlag), grouping = FigureFlag(groupFlag);
        var nf = VbLocale.Current.NumberFormat;
        var settings = VbLocale.CurrentFigures;
        bool leading = leadingAsked ?? settings?.LeadingZero ?? true;
        if (a[0].IsNull || a[0].Type == Vb6Value.ValueType.EmptyVariant) return new Vb6Value("");
        if (NonFinite(a[0]) is { } spelled) return new Vb6Value(spelled);
        var value = FigureOf(a[0]);
        int group = GroupSize(money ? nf.CurrencyGroupSizes : nf.NumberGroupSizes, grouping);
        string mask = (group > 0 ? "#,##" : "") + (leading ? "0" : "#");
        // Off Windows ICU has three places for a number, where every one of Windows' settings has two. From 256 up only the low byte
        // counts, and the point shows with no digits after it: 40000 is 64 digits (measured, #8138).
        int width = digits == -1 ? money ? nf.CurrencyDecimalDigits : settings?.Digits ?? 2 : digits & 0xFF;
        if (width > 0) mask += "." + new string('0', width);
        if (kind == "Percent") value = value with { Exponent = value.Exponent + 2 };
        bool negative = value.Negative && !new NumericMask(mask).Shown(value).IsZero;
        string number = FormatPlainNumeric(value with { Negative = false }, mask, money
            ? new Separation(nf.CurrencyDecimalSeparator, nf.CurrencyGroupSeparator, group)
            : new Separation(nf.NumberDecimalSeparator, nf.NumberGroupSeparator, group));
        if (digits > 0 && width == 0) number += nf.NumberDecimalSeparator;
        if (money) return new Vb6Value(WithSymbol(number, negative, parens));
        string percent = kind == "Percent" ? "%" : "";
        // Asked for parentheses or against them, a call has its way. A minus behind the number stands before the percent sign.
        return new Vb6Value(!negative ? number + percent
            : (parens == true ? 0 : parens == false && nf.NumberNegativePattern == 0 ? 1 : nf.NumberNegativePattern) switch
            {
                0 => "(" + number + percent + ")",
                2 => "- " + number + percent,
                3 => number + "-" + percent,
                4 => number + " -" + percent,
                _ => "-" + number + percent,
            });
    }

    /// <summary>
    /// The size of a number's groups, or 0 for none. VB6 groups by a setting with one size alone: India's three and then twos give
    /// it no groups, unless the call asks for them, and then they're the first size (measured).
    /// </summary>
    private static int GroupSize(int[] setting, bool? asked) =>
        asked == false || setting.Length == 0 || setting.Length > 1 && asked is null ? 0 : setting[0];

    /// <summary>
    /// An amount with the currency symbol where the regional settings have it, and its minus or parentheses. The forms' numbers are
    /// Windows' own, which .NET shares. Asked for parentheses, or against them, the symbol keeps its place and its space. (All
    /// sixteen measured, #8680.)
    /// </summary>
    private static string WithSymbol(string number, bool negative, bool? parens)
    {
        var nf = VbLocale.Current.NumberFormat;
        var symbol = nf.CurrencySymbol;
        if (!negative)
            return nf.CurrencyPositivePattern switch
            {
                0 => symbol + number, 1 => number + symbol, 2 => symbol + " " + number, _ => number + " " + symbol,
            };
        int form = nf.CurrencyNegativePattern;
        if (parens == true)
            form = form switch { <= 3 => 0, <= 7 => 4, 9 or 11 or 12 or 14 or 16 => 14, _ => 15 };
        else if (parens == false)
            form = form switch { 0 => nf.NumberNegativePattern >= 3 ? 3 : 1, 4 => 5, 14 => 9, 15 => 8, _ => form };
        return form switch
        {
            0 => $"({symbol}{number})", 1 => $"-{symbol}{number}", 2 => $"{symbol}-{number}", 3 => $"{symbol}{number}-",
            4 => $"({number}{symbol})", 5 => $"-{number}{symbol}", 6 => $"{number}-{symbol}", 7 => $"{number}{symbol}-",
            8 => $"-{number} {symbol}", 9 => $"-{symbol} {number}", 10 => $"{number} {symbol}-", 11 => $"{symbol} {number}-",
            12 => $"{symbol} -{number}", 13 => $"{number}- {symbol}", 14 => $"({symbol} {number})", 15 => $"({number} {symbol})",
            _ => $"{symbol}- {number}",
        };
    }

    // "Currency" has the settings' decimals and symbol, but a number's separators, and always groups of three (measured, #8680).
    private static string FormatNamedCurrency(Figure value)
    {
        int places = VbLocale.Current.NumberFormat.CurrencyDecimalDigits;
        string mask = "#,##0" + (places > 0 ? "." + new string('0', places) : "");
        return WithSymbol(FormatPlainNumeric(value with { Negative = false }, mask),
            value.Negative && !new NumericMask(mask).Shown(value).IsZero, parens: null);
    }

    private static int FigureArgument(IReadOnlyList<Vb6Value> a, int index) =>
        Supplied(a, index) ? Convert.ToInt32(NumericArgument(a[index], Vb6Value.ValueType.Integer).Value) : -2;

    private static bool? FigureFlag(int flag) => flag switch
    {
        -2 => null,
        -1 => true,
        0 => false,
        _ => throw InvalidCall(),
    };

    private static Vb6Value FormatDateTimeValue(IReadOnlyList<Vb6Value> a)
    {
        if (a.Count < 1) throw InvalidCall();
        // A Long, checked before the date is read: FormatDateTime("x", 40000) is 5 (measured, #8138).
        int format = Supplied(a, 1) ? Convert.ToInt32(NumericArgument(a[1], Vb6Value.ValueType.Long).Value) : 0;
        if (format is < 0 or > 4) throw InvalidCall();
        if (a[0].Type == Vb6Value.ValueType.Null) return new Vb6Value("");
        // Empty is the zero date; True is serial -1 (measured, #2516).
        var date = DateOf(a[0].Type == Vb6Value.ValueType.EmptyVariant ? new Vb6Value(0) : a[0]);
        var culture = VbLocale.Current;
        return new Vb6Value(format switch
        {
            0 => GeneralDate(date),
            1 => date.Instant.ToString("D", culture),
            2 => date.Instant.ToString("d", culture),
            3 => date.Instant.ToString("T", culture),
            _ => date.Instant.ToString("HH:mm", culture),
        });
    }

    private static Vb6Value FormatValue(IReadOnlyList<Vb6Value> a)
    {
        if (a.Count < 1) throw InvalidCall();
        var v = a[0];
        // They only matter to a date, and are read and checked for a number and a text as well (measured).
        var (firstDay, firstWeek) = (Fdow(a, 2), Supplied(a, 3) ? AsInt(a[3]) : 1);
        if (firstWeek is < 0 or > 3) throw InvalidCall();
        if (v.Type == Vb6Value.ValueType.Error || v.Value is VBArray)   // an array under "Yes/No" too (measured, #8138)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (Supplied(a, 1) && a[1].IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        string fmt = Supplied(a, 1) && a[1].Type != Vb6Value.ValueType.EmptyVariant ? AsStr(a[1]) : "";

        bool nothing = v.IsNull || v.Type == Vb6Value.ValueType.EmptyVariant;
        if (nothing || v.Value is "")
            return new Vb6Value(FormatOfNothing(fmt, nothing));
        // [Red] and the like disappear, and so does a '*' with the character after it. A mask of brackets alone is no mask.
        string named = fmt.ToLowerInvariant();
        fmt = WithoutBracketsAndFills(fmt, out bool fills);
        if (fmt.Length == 0)
            return new Vb6Value(!fills ? GeneralNumberOrString(v)   // "* " shows no number, and gives a String that isn't one back (measured, #8138)
                : v.Value is string words && !TryFigure(words, out _) ? words : "");

        var kind = KindOf(fmt);
        if (kind == MaskKind.Text)
            return new Vb6Value(FormatString(AsStr(v), SplitSections(fmt)[0]));   // the second is for a value with no text
        // A String that is no number, date, Boolean or percentage is given back as it is, under a named format too.
        if (v.WithoutOddBytes("VB6BuiltIns.Format text use").Value is string text && !TryFigure(text, out _))
            return new Vb6Value(text);

        var cc = VbLocale.Current;
        if (named is "fixed" or "standard" or "percent" or "scientific" or "currency" && NonFinite(v) is { } spelled)
            return new Vb6Value(spelled);
        switch (named)
        {
            // "General Number", "General Date" and the c token write exactly what CStr writes (measured, #772).
            case "general number": return new Vb6Value(v.Value is float or double ? VbDisplay.ToText(v) : GeneralNumber(v));
            case "fixed":          return new Vb6Value(FormatPlainNumeric(FigureOf(v), "0.00"));
            case "standard":       return new Vb6Value(FormatPlainNumeric(FigureOf(v), "#,##0.00"));
            case "percent":        return new Vb6Value(FormatPlainNumeric(FigureOf(v), "0.00%"));
            case "scientific":     return new Vb6Value(FormatScientific(FigureOf(v), "0.00E+00", exponentAt: 4));
            case "currency":       return new Vb6Value(FormatNamedCurrency(FigureOf(v)));
            // Named date/time formats resolve through the current culture's patterns (locale-dependent).
            case "general date":   return new Vb6Value(GeneralDate(DateOf(v)));
            case "long date":      return new Vb6Value(DateOf(v).Instant.ToString("D", cc));
            case "medium date":    return new Vb6Value(FormatDate(DateOf(v).Instant, MediumDateMask(cc), 1, 1, ownNames: true));
            case "short date":     return new Vb6Value(DateOf(v).Instant.ToString("d", cc));
            case "long time":      return new Vb6Value(DateOf(v).Instant.ToString("T", cc));
            // The setting's AM or PM comes first where its own time has it first, as in Korean.
            case "medium time":    return new Vb6Value(DateOf(v).Instant.ToString(
                cc.DateTimeFormat.LongTimePattern.StartsWith('t') ? "tt hh:mm" : "hh:mm tt", cc));
            case "short time":     return new Vb6Value(DateOf(v).Instant.ToString("HH:mm", cc));
            // Boolean named formats (nonzero / True -> the first word).
            case "yes/no":         return new Vb6Value(ToBoolNum(v) ? "Yes" : "No");
            case "true/false":     return new Vb6Value(ToBoolNum(v) ? "True" : "False");
            case "on/off":         return new Vb6Value(ToBoolNum(v) ? "On" : "Off");
        }

        // A number's mask formats a Date as its serial. One with no code in it is only text to a number, by the same sections.
        if (kind != MaskKind.Date)
            return new Vb6Value(FormatNumericSections(v, fmt, textOnly: kind == MaskKind.None));

        // Under a date's mask a number is read as its OLE serial. It has one section: "Day 0;0;0" prints as "Day 0" does.
        return new Vb6Value(FormatDate(DateOf(v).Instant, SplitSections(fmt)[0], firstDay, firstWeek));
    }

    // The date a String or a number is, as CDate reads it, or failing that the serial of a String only a mask reads as a
    // number: "True" and "5%". True itself is the day -1, where CDate refuses it (measured, #8001). A number past the Date
    // range is 6 here, where the date functions raise 13 (measured, #8138).
    private static VbDate DateOf(Vb6Value v)
    {
        if (v.Value is bool b) return new VbDate(b ? -1 : 0);
        if (v.Value is not string s) return AsSerialDate(v, VBStandardError.Overflow);
        try { return AsSerialDate(v); }
        catch (VBRunTimeException) when (TryFigure(s, out var figure)) { return AsSerialDate(new Vb6Value(figure.ToDouble())); }
    }

    private enum MaskKind { None, Number, Date, Text }

    /// <summary>
    /// What a mask is for, which its first code decides for all of it, later sections included. A digit placeholder or a
    /// point makes it a number's, and a date letter, a ':' or a '/' a date's. The others' codes are then text: 5 under
    /// "0 metres" is "5 metres", and under "Day 0" is "4a4 0". (Measured with each letter, #8001.)
    /// </summary>
    private static MaskKind KindOf(string mask)
    {
        for (int i = 0; i < mask.Length; i++)
        {
            char c = mask[i];
            if (c == '"') { i++; while (i < mask.Length && mask[i] != '"') i++; }
            else if (c == '\\') i++;
            else if (c is '0' or '#' or '.') return MaskKind.Number;
            else if (c is '@' or '&' or '<' or '>' or '!') return MaskKind.Text;
            else if (c is ':' or '/' || "cdhmnqswy".IndexOf(char.ToLowerInvariant(c)) >= 0 || Match(mask, i, "ttttt")) return MaskKind.Date;
            else if (MatchAmPm(mask, i) || Match(mask, i, "AM/PM") || Match(mask, i, "am/pm") || Match(mask, i, "A/P") || Match(mask, i, "a/p")) return MaskKind.Date;
        }
        return MaskKind.None;
    }

    /// <summary>
    /// A mask without its [...] parts, whatever is in them, and without each '*' and the character after it, except in
    /// quotes or after a backslash (measured, #8001). <paramref name="fills"/> is whether there was a '*', or a '[' that
    /// nothing closes, which takes the rest of the mask.
    /// </summary>
    private static string WithoutBracketsAndFills(string mask, out bool fills)
    {
        fills = false;
        if (mask.AsSpan().IndexOfAny('[', '*') < 0) return mask;
        var sb = new StringBuilder();
        for (int i = 0; i < mask.Length; i++)
        {
            char c = mask[i];
            if (c == '"') { sb.Append(c); i++; while (i < mask.Length) { sb.Append(mask[i]); if (mask[i] == '"') break; i++; } }
            else if (c == '\\') { sb.Append(c); i++; if (i < mask.Length) sb.Append(mask[i]); }
            else if (c == '*') { fills = true; i++; }
            else if (c == '[') { i = mask.IndexOf(']', i); if (i < 0) { fills = true; break; } }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Null, Empty or "" under a mask: an empty String and never an error, named formats and dates included. A text mask's
    /// second section is for all three, and a numeric mask's fourth for Null and Empty alone (all measured, #8001).
    /// </summary>
    private static string FormatOfNothing(string fmt, bool nullOrEmpty)
    {
        fmt = WithoutBracketsAndFills(fmt, out _);
        if (KindOf(fmt) == MaskKind.Text)
            return SplitSections(fmt) is { Count: >= 2 } texts ? RenderLiterals(texts[1]) : "";
        var sections = NumberSections(fmt);
        return nullOrEmpty && sections.Count >= 4 ? SectionText(new Figure(false, "", 0), sections, 3, textOnly: false) : "";
    }

    // ---- numeric ----

    // General Number: the value's shortest decimal, current-culture decimal point, no grouping.
    private static string GeneralNumber(Vb6Value v) =>
        v.Value is string ? FigureOf(v).ToText() :
        v.Value is decimal exact ? exact.ToString("0.#############################", VbLocale.Current) :   // all 29 digits of a Decimal (measured, #8138)
        OutOfDecimalRangeNumeric(v)
        ?? NumToDecimal(v).ToString("0.#############################", VbLocale.Current);

    private static string GeneralNumberOrString(Vb6Value v) => v.Value switch
    {
        // A String is written as what it reads as: "007" is "7", "5%" "0.05" and "6:00" "06:00:00" (measured, #8001).
        string s => TryNumber(s.Trim(), out var figure) ? figure.ToText()
            : TryReadDate(s.Trim(), out _) ? GeneralDate(DateOf(v)) : s,
        bool b => b ? "True" : "False",
        // With no mask, a Single, a Double and a Date come out exactly as CStr makes them (measured): 7 or 15
        // significant digits, E notation where CStr uses it, and a date without a midnight time (#772, #771).
        float or double => VbDisplay.ToText(v),
        VbDate date => GeneralDate(date),
        _ => GeneralNumber(v),
    };

    // ---- date/time ----

    // What CStr writes (measured, #772), but with a year in four digits: 01/01/0100, where CStr writes 01/01/100 (#8138).
    private static string GeneralDate(VbDate date)
    {
        var text = VbDisplay.ToText(new Vb6Value(date));
        var year = date.Instant.Year;
        return year > 999 ? text : text.Replace(year.ToString(CultureInfo.InvariantCulture), year.ToString("0000", CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>
    /// "Medium Date" as a mask. VB6 has a list by language, and it follows nothing in the settings: measured in all 258 that
    /// Windows has, 239 are the first form (#8685). Thai's Buddhist year is left out, as every date here is Gregorian (#779).
    /// </summary>
    private static string MediumDateMask(CultureInfo culture) => culture.Name switch
    {
        "pt-BR" => @"dd\/mmm\/yy",
        "zh-CN" => "yy-mm-dd",
        _ => culture.TwoLetterISOLanguageName switch
        {
            "de" => "dd. mmm. yy",
            "cs" => "dd.mmm yyyy",
            "nb" or "nn" or "no" => "dd.mm.yyyy",
            "sv" => @"dd\/mm yyyy",
            "ja" => "yy-mm-dd",
            "ko" => "yy년 m월 d일",
            _ => "dd-mmm-yy",
        },
    };

    /// <summary>
    /// A short month as VB6 writes it: Windows' own without the dot that ends it, "mar" for es-ES's "mar.". Thai keeps its dots.
    /// (Measured in 258 languages, #8685.)
    /// </summary>
    private static string ShortMonth(DateTimeFormatInfo dates, int month)
    {
        var name = dates.GetAbbreviatedMonthName(month);
        return name.EndsWith('.') && VbLocale.Current.TwoLetterISOLanguageName != "th" ? name[..^1] : name;
    }

    // Custom date mask. Tokens (case-insensitive): d to dddddd, m/mm/mmm/mmmm, y/yy/yyyy, h/hh, n/nn, s/ss,
    // w/ww, q, c, ttttt, plus AMPM · AM/PM · am/pm · A/P · a/p. Pinned against vb6.exe: 'h' is 24-hour unless an AM/PM
    // token is present; 'm'/'mm' right after an 'h'/'hh' token means MINUTE (else month); 'n' is always minute;
    // 'w' uses the vbSunday base; 'y' alone is the day of the year. '/' and ':' are the setting's own separators, ddddd its
    // short date and dddddd its long one (#8678, #8682).
    private static string FormatDate(DateTime dt, string mask, int fdow, int firstWeek, bool ownNames = false)
    {
        var dfi = VbLocale.Current.DateTimeFormat;
        // A mask's names are English in Japanese, Korean and Chinese, where "Long Date" and MonthName have their own. Polish and
        // Russian decline a month's name after its day, "5 marca", and no other language does (measured in 258).
        string language = VbLocale.Current.TwoLetterISOLanguageName;
        var names = !ownNames && language is "ja" or "ko" or "zh" ? DateTimeFormatInfo.InvariantInfo : dfi;
        bool declines = language is "pl" or "ru", afterDay = false;
        bool ampm = ContainsAmPm(mask);
        var sb = new StringBuilder();
        bool afterHour = false;   // set by h/hh, survives literals — drives the m-is-minute rule
        int i = 0;
        while (i < mask.Length)
        {
            char c = mask[i];
            if (c == '"') { i++; while (i < mask.Length && mask[i] != '"') { sb.Append(mask[i]); i++; } i++; continue; }
            if (c == '\\') { i++; if (i < mask.Length) { sb.Append(mask[i]); i++; } continue; }
            if (MatchAmPm(mask, i)) { sb.Append(dt.Hour < 12 ? dfi.AMDesignator : dfi.PMDesignator); i += 4; afterHour = false; continue; }
            if (Match(mask, i, "AM/PM")) { sb.Append(dt.Hour < 12 ? "AM" : "PM"); i += 5; afterHour = false; continue; }
            if (Match(mask, i, "am/pm")) { sb.Append(dt.Hour < 12 ? "am" : "pm"); i += 5; afterHour = false; continue; }
            if (Match(mask, i, "A/P")) { sb.Append(dt.Hour < 12 ? "A" : "P"); i += 3; afterHour = false; continue; }
            if (Match(mask, i, "a/p")) { sb.Append(dt.Hour < 12 ? "a" : "p"); i += 3; afterHour = false; continue; }
            if (Match(mask, i, "ttttt")) { sb.Append(dt.ToString(dfi.LongTimePattern, VbLocale.Current)); i += 5; continue; }

            char lc = char.ToLowerInvariant(c);
            // A longer run is another token: ddddddd is dddddd and d, and hhh is hh and h (measured, #8138).
            int run = Math.Min(RunLength(mask, i, lc), lc switch { 'd' => 6, 'm' or 'y' => 4, 'q' or 'c' => 1, _ => 2 });
            switch (lc)
            {
                case 'd':
                    // Six at most: a seventh starts again, so "ddddddd" is the long date and the day (measured).
                    run = Math.Min(run, 6);
                    sb.Append(run switch
                    {
                        6 => dt.ToString("D", VbLocale.Current),
                        5 => dt.ToString("d", VbLocale.Current),
                        4 => names.GetDayName(dt.DayOfWeek),
                        3 => names.GetAbbreviatedDayName(dt.DayOfWeek),
                        _ => dt.Day.ToString(run == 2 ? "00" : "0"),
                    });
                    afterHour = false; afterDay = run <= 2; i += run; continue;
                case 'm':
                    if (run >= 4) sb.Append(declines && afterDay ? names.MonthGenitiveNames[dt.Month - 1] : names.GetMonthName(dt.Month));
                    else if (run == 3) sb.Append(ShortMonth(names, dt.Month));
                    else sb.Append((afterHour ? dt.Minute : dt.Month).ToString(run == 2 ? "00" : "0"));
                    afterHour = false; break;
                case 'y':
                    sb.Append(run >= 3 ? dt.Year.ToString("0000")
                        : run == 2 ? (dt.Year % 100).ToString("00")
                        : dt.DayOfYear.ToString());
                    afterHour = false; break;
                case 'h':
                    int hr = ampm ? (dt.Hour % 12 == 0 ? 12 : dt.Hour % 12) : dt.Hour;
                    sb.Append(hr.ToString(run >= 2 ? "00" : "0"));
                    afterHour = true; break;
                case 'n':
                    sb.Append(dt.Minute.ToString(run >= 2 ? "00" : "0"));
                    afterHour = false; break;
                case 's':
                    sb.Append(dt.Second.ToString(run >= 2 ? "00" : "0"));
                    afterHour = false; break;
                case 'w':
                    sb.Append(run >= 2 ? WeekOfYear(dt, fdow, firstWeek).ToString() : WeekdayNum(dt, fdow).ToString());
                    afterHour = false; break;
                case 'q':
                    sb.Append(((dt.Month - 1) / 3 + 1).ToString());
                    afterHour = false; break;
                case 'c':
                    sb.Append(GeneralDate(VbDate.FromDateTime(dt)));   // as General Date (measured)
                    afterHour = false; break;
                case '/': sb.Append(dfi.DateSeparator); i++; continue;
                case ':': sb.Append(dfi.TimeSeparator); i++; continue;
                default:
                    sb.Append(c); i++; continue;   // literal char — preserves afterHour, as the separators do
            }
            afterDay = false;
            i += run;
        }
        return sb.ToString();
    }

    private static bool ContainsAmPm(string mask)
    {
        for (int i = 0; i < mask.Length; i++)
        {
            char c = mask[i];
            if (c == '"') { i++; while (i < mask.Length && mask[i] != '"') i++; continue; }
            if (c == '\\') { i++; continue; }
            if (MatchAmPm(mask, i) || Match(mask, i, "AM/PM") || Match(mask, i, "am/pm") || Match(mask, i, "A/P") || Match(mask, i, "a/p")) return true;
        }
        return false;
    }

    private static bool MatchAmPm(string s, int i) =>
        s.AsSpan(i).StartsWith("AMPM", StringComparison.OrdinalIgnoreCase);

    private static bool Match(string s, int i, string tok) =>
        i + tok.Length <= s.Length && s.Substring(i, tok.Length) == tok;

    // ---- string / Boolean ----

    private static bool ToBoolNum(Vb6Value v)
    {
        if (v.Value is bool b) return b;
        if (NonFinite(v) is not null) return true;
        try { return !FigureOf(v).IsZero; }
        catch (VBRunTimeException) { return false; }
    }

    /// <summary>
    /// A String under '@' and '&' places. One shorter than the places leaves the first of them empty, or with a '!' in the
    /// mask the last: an empty '@' is a space, and an empty '&' nothing. A longer one goes on after the whole mask, so
    /// "abcd" under "@x@y" is "axbycd", or with a '!' only its last characters are used. '<' and '>' change the case of the
    /// String and not of the mask's own text, and both together change nothing. (All measured, #8001.)
    /// </summary>
    private static string FormatString(string s, string mask)
    {
        int places = 0;
        bool left = false, lower = false, upper = false;
        for (int i = 0; i < mask.Length; i++)
        {
            char c = mask[i];
            if (c == '"') { i++; while (i < mask.Length && mask[i] != '"') i++; }
            else if (c == '\\') i++;
            else if (c is '@' or '&') places++;
            else if (c == '!') left = true;
            else if (c == '<') lower = true;
            else if (c == '>') upper = true;
        }
        // As UCase and LCase have it: µ stays µ (measured).
        if (lower != upper) s = upper ? VbCase.Upper(s) : VbCase.Lower(s);
        if (left && s.Length > places) s = s[^places..];
        int next = left ? 0 : Math.Min(0, s.Length - places);   // below 0 for each empty place in front

        var sb = new StringBuilder();
        for (int i = 0; i < mask.Length; i++)
        {
            char c = mask[i];
            if (c == '"') { i++; while (i < mask.Length && mask[i] != '"') { sb.Append(mask[i]); i++; } }
            else if (c == '\\') { i++; if (i < mask.Length) sb.Append(mask[i]); }
            else if (c is '@' or '&')
            {
                if (next >= 0 && next < s.Length) sb.Append(s[next]);
                else if (c == '@') sb.Append(' ');
                next++;
            }
            else if (c is not ('<' or '>' or '!')) sb.Append(c);
        }
        if (next < s.Length) sb.Append(s, next, s.Length - next);
        return sb.ToString();
    }

    private static int RunLength(string s, int i, char lc)
    {
        int n = 0;
        while (i + n < s.Length && char.ToLowerInvariant(s[i + n]) == lc) n++;
        return n;
    }

    /// <summary>
    /// The value under the section its sign chooses: positive, negative or zero. An empty second or third section uses the
    /// first one's mask, and a negative number then gets a minus before everything, "-$5". A number its section would show
    /// as zeros counts as zero, so 0.001 under "0.00;-0.00;zero" is "zero", and -0.001 under "0.00" has no minus. A
    /// scientific mask never rounds a number to zero. (All measured, #8001.)
    /// </summary>
    private static string FormatNumericSections(Vb6Value v, string fmt, bool textOnly)
    {
        if (NonFinite(v) is { } spelled) return spelled;
        var value = FigureOf(v);
        var sections = textOnly ? SplitSections(fmt) : NumberSections(fmt);
        bool Has(int i) => i < sections.Count && sections[i].Length > 0;

        int own = value.Negative && Has(1) ? 1 : 0;
        if (value.IsZero || !IsScientific(sections, own) && HasNumberCode(sections[own]) && new NumericMask(sections[own]).Shown(value).IsZero)
            return SectionText(new Figure(false, "", 0), sections, Has(2) ? 2 : 0, textOnly);
        return SectionText(own == 1 ? value with { Negative = false } : value, sections, own, textOnly);
    }

    private static string SectionText(Figure value, List<string> sections, int at, bool textOnly)
    {
        string section = sections[at];
        if (IsScientific(sections, at)) return FormatScientific(value, section, ExponentAt(section, IsNumberBefore(sections, at)));
        if (HasNumberCode(section)) return FormatPlainNumeric(value, section);
        // A section with no number in it still shows a minus, unless it is empty: -5 under "Total" is "-Total" (measured).
        return (value.Negative && section.Length > 0 ? VbLocale.Current.NumberFormat.NegativeSign : "") + RenderLiterals(section, commas: textOnly);
    }

    // The sections of a number's mask. One that is only an 'e' is empty, so a zero under "0;(0);e" is "0".
    private static List<string> NumberSections(string fmt)
    {
        var sections = SplitSections(fmt);
        for (int i = 0; i < sections.Count; i++)
            if (!IsScientific(sections, i)) sections[i] = WithoutEndingE(sections[i]);
        return sections;
    }

    /// <summary>
    /// A section without an unquoted 'e' that ends it, which VB6 takes for the start of an exponent and drops: "none" is
    /// "non", "ee" is "e", and "zero" and "non\e" are whole (measured in the first, third and fourth sections).
    /// </summary>
    private static string WithoutEndingE(string section)
    {
        if (section.Length == 0 || section[^1] is not ('e' or 'E')) return section;
        for (int i = 0; i < section.Length; i++)
        {
            if (section[i] == '\\') i++;
            else if (section[i] == '"') { i++; while (i < section.Length && section[i] != '"') i++; }
            else if (i == section.Length - 1) return section[..^1];
        }
        return section;
    }

    /// <summary>
    /// A number as the masks see it: its sign, its significant digits with no zeros at either end, and the power of ten of
    /// the first, so 123.45 is "12345" and 2, and 0 is no digits. A Double keeps 15 digits and a Single 7, as CStr writes
    /// them; a Currency, a Decimal and a numeric String keep all of theirs. Working in digits lets a mask write any number
    /// VB6 can hold, where a Decimal ends at 7.9E+28 and loses digits below 1E-13 (measured, #2118, #8001).
    /// </summary>
    private readonly record struct Figure(bool Negative, string Digits, int Exponent)
    {
        public bool IsZero => Digits.Length == 0;

        /// <summary>This rounded to <paramref name="places"/> after the point, a half away from zero.</summary>
        public Figure Rounded(int places)
        {
            int keep = Exponent + 1 + places;
            if (keep >= Digits.Length) return this;
            if (keep < 0 || Digits[keep] < '5')
                return keep <= 0 ? this with { Digits = "", Exponent = 0 } : this with { Digits = Digits[..keep].TrimEnd('0') };
            var kept = Digits[..keep].TrimEnd('9');   // the 9s carry
            return kept.Length == 0 ? this with { Digits = "1", Exponent = Exponent + 1 }
                : this with { Digits = kept[..^1] + (char)(kept[^1] + 1) };
        }

        // In the invariant culture: a Swedish minus in the exponent is not one a parser reads.
        private string Written => IsZero ? "0"
            : string.Create(CultureInfo.InvariantCulture, $"{(Negative ? "-" : "")}{Digits}E{Exponent + 1 - Digits.Length}");

        public double ToDouble() => double.Parse(Written, CultureInfo.InvariantCulture);

        public string ToText() => Exponent >= -28 && decimal.TryParse(Written, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact)
            ? exact.ToString("0.#############################", VbLocale.Current) : VbDisplay.ToText(new Vb6Value(ToDouble()));

        /// <summary>The digit in the place of 10 to the <paramref name="power"/>.</summary>
        public char At(int power) => Exponent - power is >= 0 and var i && i < Digits.Length ? Digits[i] : '0';
    }

    private static Figure FigureOf(Vb6Value v)
    {
        if (v.Value is bool b) return b ? new Figure(true, "1", 0) : default(Figure) with { Digits = "" };
        if (v.Value is decimal m) return FigureOf(m);
        if (v.WithoutOddBytes("VB6BuiltIns.Format text use").Value is string s)
            return TryFigure(s, out var figure) ? figure : throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (!Vb6Value.TryNumericToDouble(v, out var d)) throw new VBRunTimeException(VBStandardError.TypeMismatch);
        return FigureOf(d, v.Value is float ? 7 : 15);
    }

    private static Figure FigureOf(double value, int precision)
    {
        if (value == 0) return new Figure(false, "", 0);
        var (digits, exponent) = VbDisplay.SignificantDigits(Math.Abs(value), precision);
        return new Figure(value < 0, digits, exponent);
    }

    private static Figure FigureOf(decimal value)
    {
        var text = Math.Abs(value).ToString("F28", CultureInfo.InvariantCulture);   // every digit a Decimal can hold
        int point = text.IndexOf('.');
        var all = text.Remove(point, 1);
        var digits = all.TrimStart('0');
        return digits.Length == 0 ? new Figure(false, "", 0)
            : new Figure(value < 0m, digits.TrimEnd('0'), point - 1 - (all.Length - digits.Length));
    }

    /// <summary>
    /// The number a mask reads in a String: one <see cref="TryNumber"/> reads, "True" and "False", or the serial of a date
    /// or a time (measured, #8001).
    /// </summary>
    private static bool TryFigure(string s, out Figure figure)
    {
        s = UntilNul(s).Trim();
        if (TryNumber(s, out figure)) return true;
        if (bool.TryParse(s, out var b)) figure = FigureOf(new Vb6Value(b));
        else if (TryReadDate(s, out var date)) figure = FigureOf(VbDate.FromDateTime(OnZeroDateIfTimeOnly(date)).Serial, 15);
        else return false;
        return true;
    }

    // A number CDbl reads, "&H10" and "1D2" included, to a Decimal's digits, or a percentage, which CDbl refuses (measured).
    private static bool TryNumber(string s, out Figure figure)
    {
        figure = new Figure(false, "", 0);
        if (s.EndsWith('%'))
        {
            s = s[..^1].TrimEnd();
            if (s.EndsWith('%') || !TryNumber(s, out figure)) return false;
            if (!figure.IsZero) figure = figure with { Exponent = figure.Exponent - 2 };
            return true;
        }
        // A Decimal keeps more digits than a Double, but it parses "1E-30" as 0, so it is only for text it can hold exactly: up to
        // 28 places, and "0.4" with 27 nines after it is still 0 to Format's "0" (measured, #8231).
        if (NumberInText(s) is { } digits   // "1.5,2003" is 1.52003, as CDbl has it
            && decimal.TryParse(digits, NumberStyle & ~NumberStyles.AllowExponent, VbLocale.Current, out var m) && m != 0
            && (m.Scale < 28 || PlacesIn(digits) <= 28))
            figure = FigureOf(m);
        else
        {
            try { figure = FigureOf(ToNum(new Vb6Value(s)), 15); }
            catch (VBRunTimeException) { return false; }
        }
        return true;
    }

    private static int PlacesIn(string number)
    {
        var point = VbLocale.Current.NumberFormat.NumberDecimalSeparator;
        var at = number.IndexOf(point, StringComparison.Ordinal);
        var places = 0;
        for (var i = at < 0 ? number.Length : at + point.Length; i < number.Length; i++)
            if (char.IsAsciiDigit(number[i])) places++;
        return places;
    }

    private static string? NonFinite(Vb6Value v) =>
        !Vb6Value.TryNumericToDouble(v, out var d) || double.IsFinite(d) ? null
        // VB6 rounds the letters: 1.#R under "0.00" (measured, #8988).
        : double.IsNaN(d) && !double.IsNegative(d) ? throw new NotImplementedException("Format of a Double that's no number is not implemented (#8988)")
        : VbDisplay.WithoutDigits(d);

    /// <summary>
    /// A numeric section, read into its parts in order: a digit placeholder, the point, or text. Digits fill the integer's
    /// placeholders from the right and the fraction's from the left, and text among them stays where it is, so 5 under
    /// "0:00" is "0:05". Digits with no placeholder left go at the first one, or at the point where there is none. The first
    /// '0' pads every place after it. A comma or a '%' before the first placeholder is text, as is a second point.
    /// </summary>
    private sealed class NumericMask
    {
        private const char Text = 't';
        private readonly List<(char Kind, char Character)> parts = new();
        private readonly bool grouped;
        private readonly int padded;

        /// <summary>The digit places it has before the point, and after it.</summary>
        public int Integers { get; }
        public int Places { get; }

        /// <summary>The power of ten it changes the number by.</summary>
        public int Scale { get; }

        public NumericMask(string section)
        {
            bool point = false;
            int commas = 0, percents = 0;   // commas since the last integer placeholder
            for (int i = 0; i < section.Length; i++)
            {
                char c = section[i];
                if (c == '"')
                    for (i++; i < section.Length && section[i] != '"'; i++) parts.Add((Text, section[i]));
                else if (c == '\\')
                {
                    if (++i < section.Length) parts.Add((Text, section[i]));
                }
                else if (c is '0' or '#')
                {
                    parts.Add((c, c));
                    if (point) { Places++; continue; }
                    if (commas > 0 && Integers > 0) grouped = true;
                    Integers++;
                    if (c == '0' || padded > 0) padded++;
                    commas = 0;
                }
                else if (c == '.' && !point) { point = true; parts.Add(('.', c)); }
                else if (c == ',' && (point || Integers > 0)) { if (!point) commas++; }
                else
                {
                    if (c == '%' && (point || Integers > 0)) percents++;
                    parts.Add((Text, c));
                }
            }
            // Each comma after the integer's last placeholder scales by a thousand, and each '%' by a hundred.
            Scale = 2 * percents - 3 * commas;
        }

        /// <summary>The number as this mask shows it: scaled, and rounded to the places it has.</summary>
        public Figure Shown(Figure value) =>
            value.IsZero ? value : (value with { Exponent = value.Exponent + Scale }).Rounded(Places);

        /// <summary>
        /// The text for a number <see cref="Shown"/> gave. Before an exponent, <paramref name="written"/> is how many digits
        /// the number has to show: a '#' in front of the point is then a '0', and one after it shows a zero among those.
        /// <paramref name="separation"/> is a figure's own, else a number's separators and groups of three.
        /// </summary>
        public string Render(Figure shown, int? written = null, Separation? separation = null)
        {
            var nf = VbLocale.Current.NumberFormat;
            var (decimalPoint, groupSeparator, size) = separation ?? new Separation(nf.NumberDecimalSeparator, nf.NumberGroupSeparator, 3);
            // Past the digits the number has, a mask gets zeros, on either side of the point (measured, #2118).
            int total = Math.Max(shown.IsZero ? 0 : shown.Exponent + 1, written is null ? padded : Integers), left = Integers, place = 0;
            int places = Places;
            for (int i = parts.Count - 1; i >= 0 && places > 0 && parts[i].Kind != '.'; i--)
            {
                if (parts[i].Kind == '0' || parts[i].Kind == '#' && (shown.At(-places) != '0' || Integers + places <= written)) break;
                if (parts[i].Kind == '#') places--;
            }

            var sb = new StringBuilder();
            void Whole(int down)   // the digits still to write, to 10 to the power of this
            {
                for (; total > down; total--)
                {
                    sb.Append(shown.At(total - 1));
                    if (grouped && total > 1 && (total - 1) % size == 0) sb.Append(groupSeparator);
                }
            }

            if (shown.Negative && !shown.IsZero) sb.Append(nf.NegativeSign);
            bool point = false;
            foreach (var (kind, character) in parts)
            {
                if (kind == Text) sb.Append(character);
                else if (kind == '.')
                {
                    Whole(0);
                    sb.Append(decimalPoint);   // even with no digit after it: 5 under "0.##" is "5." (measured)
                    point = true;
                }
                else if (!point) Whole(--left);
                else if (++place <= places) sb.Append(shown.At(-place));
            }
            return sb.ToString();
        }
    }

    private readonly record struct Separation(string Decimal, string Group, int Size);

    private static string FormatPlainNumeric(Figure value, string section, Separation? separation = null)
    {
        var mask = new NumericMask(section);
        return mask.Render(mask.Shown(value), separation: separation);
    }

    /// <summary>
    /// A number under a mask with an exponent, which shows as many digits before the point as the mask has places there, so
    /// 12345 under "##0.0E+0" is "123.5E+2", and under ".00E+00" is ".12E+05". "E+" always shows the exponent's sign, and
    /// "E-" only a minus. A '%' changes the number even after the exponent. (All measured, #8001.)
    /// </summary>
    private static string FormatScientific(Figure value, string fmt, int exponentAt)
    {
        int e = exponentAt, end = e + 2;
        while (end < fmt.Length && (fmt[end] is '0' or '#')) end++;
        string after = fmt[end..];

        var mask = new NumericMask(fmt[..e]);
        // 500 is written with three digits, so "0.##E+00" shows its zeros, "5.00E+02". 5000 has more than there are places,
        // and a number that is rounded loses them: "5.E+03" (measured).
        int written = Math.Max(value.Digits.Length, value.Exponent + 1);
        if (written > mask.Integers + mask.Places) written = 0;
        int first = mask.Integers - 1;   // the power of ten of the first digit shown
        var mantissa = (value with { Negative = false, Exponent = first }).Rounded(mask.Places);
        int exponent = value.IsZero ? 0 : value.Exponent + mask.Scale + 2 * CountUnquoted(after, '%') - first
            + (mantissa.IsZero ? 0 : mantissa.Exponent - first);   // 9.999 rounds to 10, which is one power up
        mantissa = mantissa with { Exponent = first };

        return (value.Negative ? VbLocale.Current.NumberFormat.NegativeSign : "") + mask.Render(mantissa, written)
            + fmt[e] + (exponent < 0 ? "-" : fmt[e + 1] == '+' ? "+" : "")
            + Math.Abs(exponent).ToString(CultureInfo.InvariantCulture).PadLeft(CountUnquoted(fmt[(e + 2)..end], '0'), '0')
            + RenderLiterals(after, commas: false);
    }

    private static decimal NumToDecimal(Vb6Value v)
    {
        if (v.Value is decimal m) return m;
        if (v.Value is bool b) return b ? -1m : 0m;
        if (v.Value is float f) return VbNumeric.FloatingToDecimal(f, 7);
        if (Vb6Value.TryNumericToDouble(v, out var d)) return VbNumeric.FloatingToDecimal(d);
        if (v.WithoutOddBytes("VB6BuiltIns.Format text use").Value is string s
            && NumberInText(s) is { } digits && decimal.TryParse(digits, NumberStyle, VbLocale.Current, out var ds)) return ds;
        throw new VBRunTimeException(VBStandardError.TypeMismatch);
    }

    // General Number's text for a value a Decimal can't hold: scientific notation, as VB6 writes it, or the spelling of a
    // non-finite Double. Null for any other value.
    private static string? OutOfDecimalRangeNumeric(Vb6Value v)
    {
        if (!Vb6Value.TryNumericToDouble(v, out var d)) return null;
        if (VbDisplay.WithoutDigits(d) is { } text) return text;
        try { _ = (decimal)d; return null; }   // in decimal range → let the precise engine format it
        catch (OverflowException) { return d.ToString("G15", VbLocale.Current); }
    }

    // ---- mask helpers (quote/escape aware) ----

    private static bool IsScientific(List<string> sections, int at) => ExponentAt(sections[at], IsNumberBefore(sections, at)) >= 0;

    private static bool IsNumberBefore(List<string> sections, int at) => sections.Take(at).Any(HasNumberCode);

    /// <summary>
    /// Where a section's exponent starts: an unquoted 'E' or 'e' with a sign after it, once the mask is known to be a
    /// number's, or -1. A digit place or a point before it makes it one, in this section or an earlier one, so 5 under
    /// "E-00" is "E-05", and -5 under "0;e-" is "e2". Any other 'e' is a letter, as in "0 metres". (Measured, #8001.)
    /// </summary>
    private static int ExponentAt(string section, bool isNumber)
    {
        for (int i = 0; i < section.Length - 1; i++)
        {
            char c = section[i];
            if (c == '"') { i++; while (i < section.Length && section[i] != '"') i++; }
            else if (c == '\\') i++;
            else if (c is '0' or '#' or '.') isNumber = true;
            else if (isNumber && (c is 'E' or 'e') && (section[i + 1] is '+' or '-')) return i;
        }
        return -1;
    }

    private static bool HasNumberCode(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') { i++; while (i < s.Length && s[i] != '"') i++; }
            else if (c == '\\') i++;
            else if (c is '0' or '#' or '.') return true;
        }
        return false;
    }

    private static List<string> SplitSections(string s)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') { sb.Append(c); i++; while (i < s.Length) { sb.Append(s[i]); if (s[i] == '"') break; i++; } }
            else if (c == '\\') { sb.Append(c); i++; if (i < s.Length) sb.Append(s[i]); }
            else if (c == ';') { result.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        result.Add(sb.ToString());
        return result;
    }

    // Emits a literal run: "..." contents verbatim, \x -> x, everything else as itself.
    private static string RenderLiterals(string s, bool commas = true)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') { i++; while (i < s.Length && s[i] != '"') { sb.Append(s[i]); i++; } }
            else if (c == '\\') { i++; if (i < s.Length) sb.Append(s[i]); }
            else if (c != ',' || commas) sb.Append(c);
        }
        return sb.ToString();
    }

    private static int CountUnquoted(string s, char wanted)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') { i++; while (i < s.Length && s[i] != '"') i++; }
            else if (c == '\\') i++;
            else if (c == wanted) n++;
        }
        return n;
    }
}
