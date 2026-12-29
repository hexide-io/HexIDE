## A String read as a Date (2026-10-22, #967, #800)

**The question.** HexIDE read a String into a Date by two rules. A store (`d = s`) read it as a number, so every date string was 13. `CDate` read it as a date with no numeric fallback, so a serial was 13, and it took a dot as a date separator (#800). What one rule does VB6 apply, and which other conversions share it?

**The probes.** For each string, a `Sub Main` logs `CDate(s)`, then a store into a Date, then `IsDate(s)`, each value as `TypeName`, `CStr` and `CDbl`. Four projects were built under en-GB, native and p-code, and every line both builds logged was identical. The table gives `CStr`, with `CDbl` in brackets. A string with no year in it gives a date in the current year: these rows were measured in 2026.

**What it shows:**
- **`CDate` and a store into a Date give one answer for every string.**
- **A date or a time comes first, in the user's locale.** Failing that, VB6 takes the number `CDbl` would read as a serial. That covers `&H` and `&O`, an `e` or `d` exponent, parentheses or a trailing minus as a negative, a leading plus, a trailing point and thousands commas.
- **A serial outside the Date range is 13, not 6.** `"2958466"`, `"-657435"` and `"1e400"` are all 13, where `CDate(3000000#)` is 6.
- **Under en-GB a dot between digits separates a time's parts, never a date's.**
  - `"1.5"` is 01:05, `"1.5.3"` 01:05:03, and `"1.5 PM"` 13:05.
  - `"1.60"`, `"24.0"` and `"25.5"` are no time, so they read as the numbers they are.
  - `"1.2.2003"` is neither, so it is 13.
- **A comma between numbers separates a date's parts,** with or without spaces around it. `"1,5"` is 1 May, `"13,1"` and `"1,13"` are 13 January, and `"1,5,2003"` is 1 May 2003.
- **Two numbers that are no day and month either way round are a month and a year, or failing that a year and a month.** A year below 100 is in the regional window.
  - `"1,000"`, `"1,00"` and `"1 000"` are January 2000, `"12,345"` is December 345, and `"0,5"` is May 2000.
  - `"31,13"` is neither, so it is the number 3113.
  - The order holds across 24 more pairs (below): `"31,2"` and `"2,31"` are both February 2031, `"29,2"` is February
    2029 because 29 February this year does not exist, `"1,50"` is 1950 and `"5,100"` May 100. `"0,13"`, `"13,13"` and
    `"0,0"` are neither, so they are the numbers 13, 1313 and 0.
- **`IsDate` is True exactly when the date reading succeeds.** A number is never a date to it, but a dotted time is: `IsDate("0.5")` is True, and `CDate("0.5")` is 00:05, not noon.

| String | `CDate(s)`, and `d = s` with `d` a Date | `IsDate(s)` |
|---|---|---|
| `"1/2/2003"` | `01/02/2003 (37653)`, a Date | True |
| `"abc"` | Err 13 | False |
| `"36526"` | `01/01/2000 (36526)`, a Date | False |
| `"36526.5"` | `01/01/2000 12:00:00 (36526.5)`, a Date | False |
| `" 2 "` (padded) | `01/01/1900 (2)`, a Date | False |
| `"-1"` | `29/12/1899 (-1)`, a Date | False |
| `"1.2.2003"` | Err 13 | False |
| `"13.1.2003"` | Err 13 | False |
| `"1-2-2003"` | `01/02/2003 (37653)`, a Date | True |
| `"2003-01-02"` | `02/01/2003 (37623)`, a Date | True |
| `"1 Feb 2003"` | `01/02/2003 (37653)`, a Date | True |
| `"Feb 1, 2003"` | `01/02/2003 (37653)`, a Date | True |
| `"10:30"` | `10:30:00 (0.4375)`, a Date | True |
| `"1/2/2003 10:30"` | `01/02/2003 10:30:00 (37653.4375)`, a Date | True |
| `""` (empty) | Err 13 | False |
| `"  "` (two spaces) | Err 13 | False |
| `"&H10"` | `15/01/1900 (16)`, a Date | False |
| `"1e3"` | `26/09/1902 (1000)`, a Date | False |
| `"3000000"` | Err 13 | False |
| `"1,5"` | `01/05/2026 (46143)`, a Date | True |
| `"True"` | Err 13 | False |
| `"12/31/2003"` | `31/12/2003 (37986)`, a Date | True |
| `"0"` | `00:00:00 (0)`, a Date | False |
| `"0.5"` | `00:05:00 (3.47222222222222E-03)`, a Date | True |
| `"31/12/2003"` | `31/12/2003 (37986)`, a Date | True |
| `"2003/1/2"` | `02/01/2003 (37623)`, a Date | True |
| `"1/2"` | `01/02/2026 (46054)`, a Date | True |
| `"1.5"` | `01:05:00 (4.51388888888889E-02)`, a Date | True |
| `"$5"` | Err 13 | False |
| `"(3)"` | `27/12/1899 (-3)`, a Date | False |
| `"2."` | `01/01/1900 (2)`, a Date | False |
| `"  36526  "` (padded) | `01/01/2000 (36526)`, a Date | False |
| `"1.30"` | `01:30:00 (0.0625)`, a Date | True |
| `"23.59"` | `23:59:00 (0.999305555555556)`, a Date | True |
| `"24.0"` | `23/01/1900 (24)`, a Date | False |
| `"25.5"` | `24/01/1900 12:00:00 (25.5)`, a Date | False |
| `"1.60"` | `31/12/1899 14:24:00 (1.6)`, a Date | False |
| `"1.5.3"` | `01:05:03 (4.51736111111111E-02)`, a Date | True |
| `"1.5 PM"` | `13:05:00 (0.545138888888889)`, a Date | True |
| `"10.30.15"` | `10:30:15 (0.437673611111111)`, a Date | True |
| `"0.25"` | `00:25:00 (1.73611111111111E-02)`, a Date | True |
| `"1.2.3"` | `01:02:03 (4.30902777777778E-02)`, a Date | True |
| `"100.5"` | `09/04/1900 12:00:00 (100.5)`, a Date | False |
| `"-1.5"` | `29/12/1899 12:00:00 (-1.5)`, a Date | False |
| `"1.5e1"` | `14/01/1900 (15)`, a Date | False |
| `"1.05"` | `01:05:00 (4.51388888888889E-02)`, a Date | True |
| `"12.5.30"` | `12:05:30 (0.503819444444444)`, a Date | True |
| `"1,2003"` | `01/01/2003 (37622)`, a Date | True |
| `"1,5,2003"` | `01/05/2003 (37742)`, a Date | True |
| `"1,5 10:30"` | `01/05/2026 10:30:00 (46143.4375)`, a Date (HexIDE raised 13 until #1445) | True |
| `"13,1"` | `13/01/2026 (46035)`, a Date | True |
| `"1,13"` | `13/01/2026 (46035)`, a Date | True |
| `"1,5,3"` | `01/05/2003 (37742)`, a Date | True |
| `"2958465"` | `31/12/9999 (2958465)`, a Date | False |
| `"2958466"` | Err 13 | False |
| `"-657434"` | `01/01/100 (-657434)`, a Date | False |
| `"-657435"` | Err 13 | False |
| `"2958465.5"` | `31/12/9999 12:00:00 (2958465.5)`, a Date | False |
| `"1.5.2003 10:30"` | Err 13 | False |
| `"10:30.5"` | `10:30:05 (0.43755787037037)`, a Date | True |
| `"1:2:3"` | `01:02:03 (4.30902777777778E-02)`, a Date | True |
| `"1 2 2003"` | `01/02/2003 (37653)`, a Date | True |
| `"1/2/3"` | `01/02/2003 (37653)`, a Date | True |
| `"12:00 PM"` | `12:00:00 (0.5)`, a Date | True |
| `"13:00 PM"` | `13:00:00 (0.541666666666667)`, a Date | True |
| `"1e400"` | Err 13 | False |
| `"1."` | `31/12/1899 (1)`, a Date | False |
| `".5"` | `12:00:00 (0.5)`, a Date | False |
| `"1d2"` | `09/04/1900 (100)`, a Date | False |
| `"&O17"` | `14/01/1900 (15)`, a Date | False |
| `"1/2/2003 1.5"` | `01/02/2003 01:05:00 (37653.0451388889)`, a Date | True |
| `"Jan 2003"` | `01/01/2003 (37622)`, a Date | True |
| `"2003"` | `25/06/1905 (2003)`, a Date | False |
| `"30/2/2003"` | Err 13 | False |
| `"13.1.2003"` | Err 13 | False |
| `"1/2/2003"` | `01/02/2003 (37653)`, a Date | True |
| `"1,5"` | `01/05/2026 (46143)`, a Date | True |
| `"1.5"` | `01:05:00 (4.51388888888889E-02)`, a Date | True |
| `"1,000"` | `01/01/2000 (36526)`, a Date | True |
| `"1,000.5"` | `26/09/1902 12:00:00 (1000.5)`, a Date | False |
| `"12,345"` | `01/12/345 (-567616)`, a Date | True |
| `"123,456"` | `03/01/2238 (123456)`, a Date | False |
| `"1,5.5"` | `14/01/1900 12:00:00 (15.5)`, a Date | False |
| `"£5"` | Err 13 (see below: 5 days, when it's really a £) | False |
| `"5%"` | Err 13 | False |
| `"+5"` | `04/01/1900 (5)`, a Date | False |
| `"5-"` | `25/12/1899 (-5)`, a Date | False |
| `"1 000"` | `01/01/2000 (36526)`, a Date | True |
| `"1,00"` | `01/01/2000 (36526)`, a Date | True |
| `"31,12"` | `31/12/2026 (46387)`, a Date | True |
| `"31,13"` | `09/07/1908 (3113)`, a Date | False |
| `"0,5"` | `01/05/2000 (36647)`, a Date | True |
| `"1,5,2003 10:30"` | `01/05/2003 10:30:00 (37742.4375)`, a Date | True |
| `"Feb 1,2003"` | `01/02/2003 (37653)`, a Date | True |
| `"1, 5"` | `01/05/2026 (46143)`, a Date | True |
| `"1 ,5"` | `01/05/2026 (46143)`, a Date | True |
| `"2003,1,2"` | `02/01/2003 (37623)`, a Date | True |
| `"1,2,3,4"` | `18/05/1903 (1234)`, a Date | False |
| `"10:30,5"` | Err 13 | False |
| `"1.5,2003"` | `31/12/1899 12:28:51 (1.52003)`, a Date (HexIDE: Err 13, #1446) | False |
| `"5,1.5"` | `19/02/1900 12:00:00 (51.5)`, a Date | False |
| `"1,5 PM"` | Err 13 | False |

**Two numbers,** measured afterwards for the review, native and p-code identical:

| String | `CDate(s)`, and `d = s` with `d` a Date | `IsDate(s)` |
|---|---|---|
| `"31,2"` | `01/02/2031 (47880)`, a Date | True |
| `"31/2"` | `01/02/2031 (47880)`, a Date | True |
| `"32,12"` | `01/12/2032 (48549)`, a Date | True |
| `"5,0"` | `01/05/2000 (36647)`, a Date | True |
| `"0,13"` | `12/01/1900 (13)`, a Date | False |
| `"13/2003"` | Err 13 | False |
| `"2,31"` | `01/02/2031 (47880)`, a Date | True |
| `"2/31"` | `01/02/2031 (47880)`, a Date | True |
| `"12,99"` | `01/12/1999 (36495)`, a Date | True |
| `"1,50"` | `01/01/1950 (18264)`, a Date | True |
| `"6 99"` | `01/06/1999 (36312)`, a Date | True |
| `"13,5"` | `13/05/2026 (46155)`, a Date | True |
| `"31,1"` | `31/01/2026 (46053)`, a Date | True |
| `"45,6"` | `01/06/2045 (53114)`, a Date | True |
| `"99,12"` | `01/12/1999 (36495)`, a Date | True |
| `"100,5"` | `01/05/100 (-657314)`, a Date | True |
| `"5,100"` | `01/05/100 (-657314)`, a Date | True |
| `"0,0"` | `00:00:00 (0)`, a Date | False |
| `"0/1"` | `01/01/2000 (36526)`, a Date | True |
| `"1/0"` | `01/01/2000 (36526)`, a Date | True |
| `"13,13"` | `05/08/1903 (1313)`, a Date | False |
| `"29,2"` | `01/02/2029 (47150)`, a Date | True |
| `"2,29"` | `01/02/2029 (47150)`, a Date | True |
| `"30 2"` | `01/02/2030 (47515)`, a Date | True |

`"£5"` was sent as cp1252 byte 0xA3, and the guest's log shows it as `?`. Both VB6 and HexIDE give 13.

**Corrected on 2026-12-23 (#8231).** That log's `?` was what VB6 had read. With the sign made by `Chr$(163)`, `CDate("£5")` is
04/01/1900, as `CDate("5")` is, a store the same, and `IsDate` False. `"?5"` is the 13.

**The other doors,** from the same probes, native and p-code identical:

| Statement | VB6 |
|---|---|
| `Const C As Date = "36526"` / `"1.5"` / `"1,13"` | 01/01/2000 / 01:05:00 / 13 January this year, each a Date |
| `Const C As Date = "2958466"` / `""` / `"1.2.2003"` | compile error "Type mismatch", each |
| `Sub P(ByVal d As Date)`, given `"1/2/2003"` / `"36526"` / `"abc"` | 01/02/2003 / 01/01/2000, each a Date / 13 |
| `a(0) = "1/2/2003": a(1) = "36526"`, `a` a Date array | 01/02/2003 / 01/01/2000 |
| `u.d = "1,5"`, `d` a Date field | 1 May this year, a Date |
| `F = s` in a Function `As Date`, given `"0.5"` | 00:05:00, a Date |
| `CVDate("36526")` / `CVDate("1.5")` | 01/01/2000 / 01:05:00 |
| `DateAdd("d", 1, "36526")` / `"1.5"` / `"1,000"` / `"2958466"` | 02/01/2000 / 31/12/1899 01:05:00 / 02/01/2000 / 13 |
| `Year("36526")`, `Year("1,000")`, `Month("0,5")`, `Hour("1.5")`, `Weekday("36526")` | 2000, 2000, 5, 1, 7 |
| `DateDiff("d", "36526", "36527")`, `DatePart("yyyy", "1,000")` | 1, 2000 |
| `DateValue("36526")` / `DateValue("1/2/2003 10:30")` | 13 / 01/02/2003 |
| `TimeValue("36526.5")` / `TimeValue("1.5")` | 13 / 01:05:00 |
| `Format("36526", "dd/mm/yyyy")` / `Format("1.5", "hh:nn")` | 01/01/2000 / 01:05 |
| `CDate(36526.5)` / `CDate(3000000#)` / `CDate(2958465.99999)` | noon on 01/01/2000 / 6 / 31/12/9999 23:59:59 |

So every door that converts a String into a Date reads it as `CDate` does. The exceptions are `DateValue` and `TimeValue`, which take date text only and no serial.

**A second locale can't be probed from inside the program.** `SetThreadLocale 1031`, for de-DE, moved `GetThreadLocale` from 2057 to 1031. Afterwards, `"13.1.2003"` was still 13, `"1,5"` still 1 May and `"1.5"` still 01:05. VB6's conversion follows the user locale, not the thread's. So measuring de-DE means changing the guest's regional settings, which affects everyone sharing it, and that was not done.

### Yearless day and month followed by a time (#1445, 2026-10-24)

The issue's follow-up measured VB6 SP6 (VB6.EXE 6.00.9782, MSVBVM60 6.00.9848), built with `/make`
on an en-GB guest. Native and p-code agreed. Under `On Error Resume Next`, the probe logged
`Format$(CDate(s), "yyyy-mm-dd hh:nn:ss")` and `IsDate(s)`. The year was 2026; yearless inputs
mean the year of execution, rather than a fixed 2026. The issue also measured a store into a Date
with the same answer as `CDate`.

| String | Formatted `CDate` | `IsDate` |
|---|---|---|
| `"1,5 10:30"` | `2026-05-01 10:30:00` | True |
| `"1/5 10:30"` | `2026-05-01 10:30:00` | True |
| `"1-5 10:30"` | `2026-05-01 10:30:00` | True |
| `"1,5 10:30:15"` | `2026-05-01 10:30:15` | True |
| `"1/5 10:30 PM"` | `2026-05-01 22:30:00` | True |
| `"31/12 23:59"` | `2026-12-31 23:59:00` | True |
| `"1,5"` | `2026-05-01 00:00:00` | True |
| `"1/5"` | `2026-05-01 00:00:00` | True |
| `"1.5 10:30"` | Err 13 | False |

Thus comma, slash and hyphen accept the time after a yearless date, including seconds and PM;
a full stop does not. The issue's full-year control, `"1,5,2003 10:30"`, is 1 May 2003 at 10:30.
Month-first locales, including en-US, remain unmeasured.

### Zeros in front of a number, and a month's name with one number (2026-12-26, `/make`, p-code, SP6, en-GB)

**The probe.** `IsDate`, `CDate`, `DateValue` and `TimeValue` of 431 texts, 260 of them made at random. The 65 that hexide-vb6 chose were run as native
code too, with the same answers.

- **Only a number's value counts, however many zeros it begins with.** `"1:030"` is 1:30, `"0000:01"` 0:01, `"10.010"` 10:10 and `"0.000000000000000000001"` 0:01.
  `"001/02/2000"`, `"01/0002/2000"` and `"0001 Jan 2000"` are dates. So `DateValue(0.00001)` is 0:00 and `TimeValue(0.00001)` 0:01, since both read the number's text.
- **`"01/02/0002"` is the year 2002,** as `"01/02/002"` is, and `"1/2/0099"` 1999. `"1/2/0100"` is the year 100.
- **`"001/002"` is 1 February of this year,** as `"1/2"` is, and `"1,0005"` 1 May.
- **Digits and nothing else are still no date:** `"000"`, `"0001"`. Neither are `"0.060"`, with 60 minutes, `"24.001"`, `"-0.001"`, `"+0.01"`, `"1,000.05"` and `"0.001."`.
- **A month's name and one number is that day this year:** `"Jan 2"`, `"0002 Jan"`, `"Dec 0030"`, and with a time `"13 Dec 01.5"`. A number that the month hasn't
  got is the year, on the first of the month: `"31 February"` is 1 February 2031, `"Dec 49"` 1 December 2049 and `"Jan 00"` 1 January 2000. The name may be cut short to three letters or more,
  `"Sept 5"`, `"Janu 5"`, and the time may come first, `"10:30 Jan 5"`, or be an hour, `"Jan 5 5 PM"`. `"Sep5"`, `"5. Jan"` and `"Mon 5 Jan"` are no dates.
- **Three numbers with a first one that's no day are year, month, day:** `"99/00005/02"` is 2 May 1999.
- **AM counts for nothing after an hour past 12:** `"23:05 AM"` is 23:05.

### Weekdays, time zones and other shapes (2026-12-26, `/make`, p-code, SP6)

**The question.** Which texts are a date to a lenient reader and none to VB6?

**The probe.** `CDate` and `IsDate` under en-GB, for 394 texts of chosen shapes, 330 more with ISO 8601's and the web's, and 2,000 put together at random from numbers, months' names, times and separators.

**None of these is a date,** in any of the texts that have one, and `IsDate` says False:

| What the text has | For instance |
|---|---|
| a day of the week, right or wrong, wherever it stands | `Monday, January 5, 2026`, `Mon 5 Jan`, `5 Jan 2026 Mon`, `Mon 10:30` |
| a time zone, and the `T` and `Z` of ISO 8601 | `2026-01-05T10:30:00`, `5/1/2026 10:30 -07:00`, `10:30 GMT` |
| a sign or a slash right before a time | `5/1/2026-10:30` |
| a month's name against a number | `5Jan 2026`, `31 Jan13` |
| a dot against a number in a date, or after AM | `5. Jan 2026`, `Dec.26`, `10:30 AM.` |
| a comma at either end | `5/1/2026,` |
| hour 24 | `24:00`, `5/1/2026 24:00` |
| a year between a day and a month, all as numbers | `9 1999 28` |
| four numbers | `1-2-3-4` |

**And these are:**

| The text | The date |
|---|---|
| `99/5/2`, `99 5 2`, `32-01-02` | 2 May 1999, 2 May 1999, 2 January 2032: a year first, where neither the first number nor the second can be the day |
| `99/13/5`, `45/6/31` | none: only the order year, month, day is tried |
| `23:05 AM`, `13:05 PM`, `13 AM`, `AM 23:05` | 23:05, 13:05, 13:00, 23:05: after 12, AM and PM say nothing |
| `10:30 A`, `0:05 P`, `9P` | 10:30, 12:05, 21:00: A and P are short for them |
| `5 Sept 2026`, `Septem-5-2026` | 5 September 2026: a month's name cut short to three letters or more, in any place |
| `5 Jan. 2026`, `Jan. 5, 2026` | 5 January 2026: after a month's name a dot is fine |
| `01. 45. 45`, `13. 31` | 01:45:45, 13:31: between two numbers a dot separates a time's parts, also with a blank behind it |
| `10 : 30` | 10:30 |
| `45 5 10.30pm`, `10:30 9 60` | a time stands behind two numbers or in front of them, whatever they come to |

- **The weekday is the one to know:** the long date has one in the United States, Germany, France and Spain, so `CDate(Format$(d, "Long Date"))` is 13 there.
- **.NET reads a time zone and moves the hour** to the computer's own, so `5/1/2026 10:30 -07:00` came out as 17:30 in HexIDE, with no error.
- Three texts of the 2,724 still differ, all with a year past 65535: VB6 lets it wrap, `JULY / 261999` is July 1855, and HexIDE raises 13.
- **Every pair and every three of the numbers 0 to 32** (2026-12-27, native and p-code, en-GB): `a/b/c`, a third of them again with `-`, `,` and a space, and two numbers with a time before or behind them,
  77,337 texts. HexIDE gives VB6's answer for all of them. With commas, a text that is no date either way is the number without its commas, and `IsDate` says False.
- **29 February goes by the clock's year.** With the guest's clock on three days of 2028, `29,2`, `2,29`, `29/2`, `2/29`, `29-2`, `29 2`, `29 Feb` and `Feb 29` are 29 February 2028. On days in 2026, 2027, 2029
  and 2100 they are 1 February 2029, the month and the year, and 2100 is no leap year to VB6 either. `30,2` is 1 February 2030 on all seven days.
- **Every blank counts as a space** (2026-12-27, `/make`, p-code, en-GB, 138 texts): a tab, CR, LF, CR LF, VT, FF, U+00A0, U+2009, U+202F and U+3000, in each of ten places of a text,
  `"5" & vbTab & "Jan" & vbCrLf & "2026"` among them. So a line read from a file with its CR still on it is a date.
  - **A NUL ends the text:** `"5/1/2026" & vbNullChar & "x"` is 5 January, and `"5" & vbNullChar & "/1/2026"` is the number 5, 4 January 1900, for which `IsDate` says False.
  - **Not a date, 13:** full-width digits, slash or colon, Arabic digits, an en dash or a minus sign (U+2212) between the parts, and a U+200E or U+FEFF in front.

### The same texts in 37 regions (2026-12-26 and 27, `/make`, p-code, SP6)

**The question.** What of all this belongs to en-GB, and what to VB6?

**The probe.** The user's region was changed on the guest, and every program wrote down `GetUserDefaultLCID` first. The system locale stayed en-GB, which
makes no difference: with system locale, code page and keyboard switched as well, in Japan, China, Taiwan, Korea, Germany and Russia, 6,454 of the answers were asked again and none changed. 24 regions read the 2,724 texts above and up to 285 of their own: their formats, months and
weekdays. 16, of which 12 were new, read 1,100 random texts of another seed, with their own months. Then 75 forms in five regions of East Asia, and 22 with AM and PM in five others.
93,794 answers are in `TestData/StringToDate/regions.txt`.

**No region reads** a weekday, a time zone, hour 24, four numbers or a month's name against a number. The rest follows from how the region writes its own short date:

| What decides | How |
|---|---|
| The order | Day first, `1/5/2026`: day, month, year; then month, day, year; then year, month, day. Month first: month, day, year; then year, month, day; then day, month, year. Year first: year, month, day; then month, day, year; then day, month, year. The first that's a date counts |
| A month's name with two numbers | the first number is the day, `5 Jan 31`; year first, it's the year. If that's no date, the other way round |
| A dot in the short date, `05.01.2026` in German, Polish or Russian | a dot separates a date's parts, not a time's: `5.1` is a date, and in German `5. Jan 2026` too. Behind a month's name it needs a number after it: `32 - August.` is none |
| A dot and a blank in it, `5. 1. 2026` in Slovak, Slovenian or Hungarian | `5. 1. 2026` is a date, and a dot alone is still a time's: `5.1` is 05:01 |
| A separator at its end, `2026. 01. 05.` in Hungarian or Croatian | a date may end with one: `5/1/2026/`, `2026-01-05, 10:30` |
| A dot in the time as well, `13.05.06` in Finnish | what makes no date is a time: `17 32` is 17:32. And `13.05.06` alone is 13 May 2006, so VB6 doesn't read back a time it wrote |

- **A month's name is the region's own,** and the English one is none in Germany or France. It may be cut short to three letters, and the first month of the year that fits counts: `5 jui 2026` is June in French.
- **The region's words for AM and PM** count behind a time, `01:05 du.` in Hungarian, and in front of one where they aren't cut short with a dot, `μμ 1:05`.
- **AM or PM in front of a date** goes with its time where the date has three parts, `PM 5/1/2026 10:30` is 22:30, and says nothing otherwise: `PM 5/4 9:00` is 09:00.
- **Words around it make it no date:** `5 de enero de 2026` in Spain, `den 5 januari 2026` in Sweden, `05 януари 2026 г.` in Bulgaria. `5.1.2026 г.` is one.
- **Japan, Korea and China** read English month names, not their own:
  - `2026年1月5日`, `1月5日` and `2026年1月` are dates in all five, `10時30分` a time in all but mainland China, which has `10时30分`, and Korea reads `2026년 1월 5일` and `오후 1시 30분` as well.
  - A weekday behind it makes it no date there too, `2026年1月5日月曜日`.
  - Japan reads eras: `令和8年1月5日`, `R8/1/5`, `令和元年5月1日`, `S64/1/7`.
  - In Chinese a number may be written out: `一月五日`, `5 十一 2026`.
  - AM and PM may touch the time, `AM10:30`, and an hour alone loses them before a date: `9pm 8-11` is 11 August 2009.

**What's left:** 53 of the 93,794. 38 have a year of five digits or more. In Japan, Korea and China a time with AM or PM before `Augus, 1999` makes it no date (9) and so does `5/4 10時30分` (4). The other two:
`5 Ιανουαρίου 2026` in Greece and `10-100  00 10.30` in Finland. (A third was `5.1.2026 г. 01:05 ` in Bulgaria. This page blamed the blank behind it, and that was wrong: HexIDE didn't take a time
without seconds behind a date with `г.` in it.)

### With another short date in Windows' settings (2026-12-28, `/make`, p-code, SP6)

**The question.** Many people have the day of the week beside the clock, by way of `ddd M/d/yyyy` in Windows' region settings. What does VB6 read then?

**The probe.** 16 settings in seven regions, 13 of them changed with `SetLocaleInfo`, as the settings page does it. In each, 27 texts and the date that the region writes itself, alone and with a time
beside it in several ways.
The answers are in `TestData/StringToDate/settings.txt`.

| Short date | `1/5/2026` is | `5.1.2026` is | Its own `CStr(Date)` |
|---|---|---|---|
| `M/d/yyyy`, `MMM d, yyyy` | 5 January | none | read |
| `ddd M/d/yyyy`, `ddd, M/d/yyyy` | 5 January | none | 13 |
| `ddd yyyy-MM-dd` | 5 January, and `01-05-26` is 26 May 2001 | none | 13 |
| `d ddd M/yyyy`, `dddd, d MMMM yyyy`, `dd 'de' MMMM 'de' yyyy` | 1 May | none | 13 |
| `ddd dd/MM/yyyy` (en-GB), `ddd, dd/MM/yyyy` (es-ES) | 1 May | none | 13 |
| `yyyy/MM/dd (ddd)` (ja-JP) | 5 January | none | 13 |
| `ddd dd.MM.yyyy` (de-DE) | 1 May | none for `IsDate`, and `CDate` gives **16 November 3301** | 13 |
| `d.M.yyyy 'г.'` (bg-BG, as it comes) | 1 May | 5 January | read, with any time beside it |
| `ddd d.M.yyyy 'г.'` (bg-BG) | 1 May | none | 13 |
| `dd.MM.yy 'ý.'` (tk-TM, as it comes) | 1 May | 5 January | 13 |

- **The order is that of the day, the month and the year in the pattern.** The day of the week and words in quotation marks don't count. That a `d` in front means day first, so that `ddd M/d/yyyy`
  would too, is the obvious guess and wrong.
- **No other text changes with a comma, a bracket or a word** in the short date or the long time.
- **Once a day of the week is in it, VB6 can't read back a date it wrote.** The Bulgarian `г.` is the one word it knows.
- **A dot counts as a date's only while Windows' date separator is one,** and with a day of the week in front that's the blank behind it. So in Germany `5.1.2026` is no date any more, and `CDate` takes
  it for the number 512026, with dots for thousands: the year 3301, with no error.
- **Blanks don't count, however many:** 3,000 between date and time, in front or behind are read. 40 zeros in front of a number are 13.
- **HexIDE differs on purpose in two ways.** A date that the region writes itself reads back, with a time beside it too. And dates with dots stay dates when a day of the week goes in front: a date
  in the year 3301 helps nobody.

### Does a region read the names of months that it writes? (2026-12-27, `/make`, p-code, SP6)

**The question.** The 37 regions above write their months in letters alone. Others have signs for the vowels, blanks, dots or numbers in them. Does VB6 read back what its own `Format$` wrote there?

**The probe.** In 38 regions, `CDate(Format$(DateSerial(2026, m, 27), f))` for the twelve months with eight formats, 3,648 texts, looked at as code points. How many of the twelve are read, with
`mmmm` and with `mmm`:

| | Region | Such as |
|---|---|---|
| 12 and 12 | Amharic, Arabic (Egypt), Armenian, Georgian, Hebrew, Kazakh, Thai, Tigrinya, Urdu | `27 ธันวาคม 2569`, `27-ธ.ค.-2569` |
| 0 and 12 | Vietnamese | `27-Thg12-2026` is read, `27 Tháng Mười Hai 2026` is 13 |
| 12 and 0 | Uyghur | its `mmm` is `2-` and a word |
| 8 and 8 | Arabic (Iraq, Jordan, Syria) | the four names of two words are 13 |
| 11 and 11 | Persian | the one with a sign for a vowel is 13 |
| 2 and 2, 1 and 1, 1 and 0 | Punjabi, Hindi, Lao | Hindi's is `मई`, May, the only one without such a sign |
| 0 and 2 | Burmese, Nepali, Telugu | |
| 0 and 1 | Bengali (India), Gujarati, Konkani, Malayalam, Marathi, Sinhala | |
| none | Assamese, Bengali (Bangladesh), Dhivehi, Dzongkha, Kannada, Khmer, Mongolian, Odia, Sanskrit, Tamil, Tibetan | |

- **A name counts if it's letters alone,** in Thai with its vowel signs and dots too, or letters with a number behind them. One with a blank, a hyphen or another script's vowel signs is no name. The
  obvious guess was that a region reads its own names, as each of the 37 does.
- **So in 29 of the 38 a VB6 program can't read some of the dates it writes itself,** and `IsDate` says False to them.
- **HexIDE reads them all, on purpose.** No program can rely on not reading its own dates, HexIDE 0.11.0 read them, and refusing would cost a program its own file. The names here are .NET's, and on
  Linux and macOS they aren't spelled as Windows spells them.
- **Germany with Windows' short date set to `yyyy-MM-dd`** has no dot in it any more, and then `27. Dez. 26`, which is what `Format$(d, "Medium Date")` writes there, is 13 in VB6. In HexIDE too.
  `27 Dez 26` is 26 December 2027 there, since the year comes first.

### In HexIDE (#967, #800)

- **One reading for every door,** `VB6BuiltIns.StringToDate`.
  - It tries `TryReadDate` in the program's locale first. Failing that, it takes `ToNum`'s number as a serial. If neither works, or the serial is outside the range, the result is 13.
  - `CDate` uses it, and so does `CVDate`, which is new. So do a store into a declared Date variable or array element, a Date Const, and every date function through `AsDate`, `Format` included.
  - `DateValue` and `TimeValue` read date text only.
- **`TryReadDate` is `DateText`,** which reads a text by the rules of the two sections above, from the region's own patterns and names. .NET's reader is asked only where a region writes its dates in signs
  the rules don't know, and never about a weekday or a time zone. A date that `CStr` writes reads back in every region .NET knows, but for a time alone where a dot separates
  both. That was measured in Finland, and holds here for the others with two dots.
- **Every row above matches,** pinned in `StringToDateTests` and `ConstAsTypeTests`, except these:
  - `"1.5,2003"` is 13 (#1446).
  - A `ByVal` Date parameter, a UDT's Date field and a Date Function's return read it so too, since #874, #221 and #1444.
- **Not measured:** a region with another calendar than the Gregorian one, and one that's written from right to left.
