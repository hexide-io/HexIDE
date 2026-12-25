## More texts read as a date, and the date functions at their edges (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** 2429 rows: 124 texts, each through `CDate`, `IsDate`, a store into a Date, `DateValue`, `TimeValue`, `DateAdd`, `Month`, `Format` and a comparison; 66 date literals; `DateAdd`, `DateDiff` and `DatePart` with 15 interval names; 17 functions of 11 dates. The guest's regional settings are English (United Kingdom), so `1/2/2000` in a text is 1 February. Run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code agree on every row. It goes on from [a String read as a Date](a-string-read-as-a-date.md).

**`IsDate` says True exactly where `CDate` gives a date, except for a number in a text:** `5` 1900-01-04, `2000` 1905-06-22, `36526` 2000-01-01, `-1` 1899-12-29, `1e3` 1902-09-26 go through `CDate`, and `IsDate` says False.

**A day and a month without a year mean this year, in either order.** `Jan 2`, `January 1`, `1 January` and `2/29` were 2026 when this was measured. A number that can't be the day is the year: `32 January` and `January 32` are 1 January 2032, and `Jan 2000` is 1 January 2000. (discriminating: `January 1` is 1 January 2026 and `January 32` is 1 January 2032; rules out "a number behind the month is the year")

**These are dates** (78):

`1/2/2000` 2000-02-01, `12/31/1999` 1999-12-31, `2/29/2000` 2000-02-29, `13/1/2000` 2000-01-13, `1/13/2000` 2000-01-13, `1/2/99` 1999-02-01, `1/2/29` 2029-02-01, `1/2/30` 2030-02-01, `1/2/0` 2000-02-01, `1/2/100` 0100-02-01, `1/2/9999` 9999-02-01, `2000-01-02` 2000-01-02, `2000/1/2` 2000-01-02, `1-2-2000` 2000-02-01, `1 2 2000` 2000-02-01, `Jan 2 2000` 2000-01-02, `2 Jan 2000` 2000-01-02, `Jan 2, 2000` 2000-01-02, `January 2, 2000` 2000-01-02, `2 January 2000` 2000-01-02, `Jan 2000` 2000-01-01, `Jan 2` 2026-01-02, `2 Jan` 2026-01-02, `1/2` 2026-02-01, `13/2` 2026-02-13, `1:02` 01:02:00, `1:02:03` 01:02:03, `13:02:03` 13:02:03, `1:02 PM` 13:02:00, `1:02:03 AM` 01:02:03, `12:00 AM` 1899-12-30, `12:00 PM` 12:00:00, `1 PM` 13:00:00, `1PM` 13:00:00, `1/2/2000 1:02` 2000-02-01 01:02:00, `1/2/2000 1:02:03 PM` 2000-02-01 13:02:03, `1:02 1/2/2000` 2000-02-01 01:02:00, `2000-01-02 13:14:15` 2000-01-02 13:14:15, `" 1/2/2000 "` 2000-02-01, `1/ 2/2000` 2000-02-01, `1 / 2 / 2000` 2000-02-01, `Jan-2-2000` 2000-01-02, `2-Jan-2000` 2000-01-02, `2-Jan-00` 2000-01-02, `Sept 2 2000` 2000-09-02, `Sep 2 2000` 2000-09-02, `0:0:0` 1899-12-30, `1:2:3` 01:02:03, `1.02 PM` 13:02:00, `12/30/1899` 1899-12-30, `1/1/100` 0100-01-01, `12/31/9999 11:59:59 PM` 9999-12-31 23:59:59, `01/02/2000` 2000-02-01, `1/2/00` 2000-02-01, `02/01/2000` 2000-01-02, `31/12/1999` 1999-12-31, `12/31/1999 23:59` 1999-12-31 23:59:00, `1,5` 2026-05-01, `1.5` 01:05:00, `1:02 p` 13:02:00, `1:02 a` 01:02:00, `13:02 PM` 13:02:00, `0:02 AM` 00:02:00, `1/2/2000 01:02:03 am` 2000-02-01 01:02:03, `29/2/2000` 2000-02-29, `2/29` 2029-02-01, `99/1/2` 1999-01-02, `30/1/2` 2002-01-30, `1/30/2` 2002-01-30, `1/2/3` 2003-02-01, `100/1/2` 0100-01-02, `1 January` 2026-01-01, `January 1` 2026-01-01, `1 January 05` 2005-01-01, `05 January 1` 2001-01-05, `32 January` 2032-01-01, `January 32` 2032-01-01, `1:2` 01:02:00

**These aren't, error 13** (41):

`2/30/2000`, `2000-13-02`, `1.2.2000`, `24:00`, `Feb 30 2000`, `Mai 2 2000`, `Mon Jan 3 2000`, `1:60`, `1:02:03.5`, `1/2/2000 PM`, `2000-1-2T03:04`, `20000102`, `Monday`, `Jan`, `""`, `" "`, `1/2/2000x`, `x1/2/2000`, `1//2`, `1/2/`, `/1/2`, `2nd Jan 2000`, `Jan 2nd 2000`, `1/2/2000 25:00`, `1/2/2000,1:02`, `1:02,1/2/2000`, `1:02 p.m.`, `#1/2/2000#`, `2.1.2000 5:06`, `29/2/2001`, `31/4/2000`, `0/1/2000`, `1/0/2000`, `1/99/2`, `10000/1/2`, `12 noon`, `noon`, `1:2:3:4`, `1::2`, `:02`, `1:`

**Literals VB6 refuses,** "Syntax error": `#2/30/2000#`, `#2000-13-02#`, `#1.2.2000#`, `#24:00#`, `#Feb 30 2000#`, `#Mai 2 2000#`, `#Mon Jan 3 2000#`, `#1:60#`, `#5#`, `#2000#`, `#1:02:03.5#`, `#1/2/2000 PM#`.

**The functions at their edges:**

| | VB6 |
|---|---|
| `TimeSerial(-1, 0, 0)` | 01:00:00, on day 0: a negative time counts from midnight |
| `TimeSerial(0, -1, 0)` | 00:01:00 |
| `DateSerial(-1, 1, 1)` | 1 January 1999 |
| `DateDiff("s", 0, #12/31/1999#)` | 3155760000, as a **Double**: past a Long it changes type |
| `DateDiff` with Null on either side | Null, whatever the interval, an unknown one included |
| `DatePart` of Null | Null |
| `DateAdd` to Null; `Year`, `Hour`, `Weekday` and the rest of Null | error 94 |
| the same of Empty | the date 0: `Year(Empty)` is 1899 |
| `Year(2958466)`, a number past the last date | error 13 |

**HexIDE** at `9cdd2e51d` reads 112 of the 124 texts as VB6 does, in all nine forms.
