## A running program's locale is the user's regional settings (2026-10-12, #777)

Measured to decide which culture the interpreter should format and read text in, and whether a two-digit year is
a fixed rule or a regional one. Real `vb6.exe` 6.00.8176 (the original release), guest locale **en-GB**, one expression batch
through `scripts/vb6-oracle.ps1`.

| Expression | Value | Type | Err |
|---|---|---|---|
| `CStr(#1/2/2003#)` | `02/01/2003` | String | |
| `CStr(1.5)` | `1.5` | String | |
| `CDate(CStr(#1/2/2003#))` | `02/01/2003` | Date | |
| `CDate("13/1/2003")` / `CDate("1/13/2003")` | `13/01/2003` / `13/01/2003` | Date | |
| `IsDate("13/1/2003")` | `True` | Boolean | |
| `CDbl("1.5")` / `CDbl("1,5")` | `1.5` / `15` | Double | |
| `IsNumeric("1,5")` | `True` | Boolean | |
| `DateSerial(0, 1, 1)` / `(29, 1, 1)` / `(30, 1, 1)` / `(35, 1, 1)` / `(49, 1, 1)` | `2000`, `2029`, `2030`, `2035`, `2049` (1 January) | Date | |
| `DateSerial(50, 1, 1)` / `(99, 1, 1)` | `1950`, `1999` (1 January) | Date | |
| `DateSerial(100, 1, 1)` | `01/01/100` | Date | |
| `CDate("1/1/29")` / `"1/1/30"` / `"1/1/35"` / `"1/1/49"` / `"1/1/50"` | 2029, 2030, 2035, 2049, 1950 | Date | |
| `DateValue("1/1/35")` | `01/01/2035` | Date | |

**What this overturned.** The documented rule for a two-digit year in `DateSerial` is fixed: 0 to 29 is the 2000s,
30 to 99 the 1900s. That was the obvious guess, and the one made while designing this change. It is not what
vb6.exe does: `DateSerial(30,
1, 1)` is 2030, and the split falls between 49 and 50, exactly as `CDate` reads a two-digit year. Both follow the
default two-digit-year window in Windows' regional settings, which ends in 2049. **Only that default was measured.**
Windows lets a user move the window, and VB6 presumably follows a moved one, since it gets the window from the same
place; but no run here had it moved, so that half is unmeasured. HexIDE takes the window from the locale's calendar,
so it would follow a moved window too.

**Also found.** `CDate("1/13/2003")` is 13 January under en-GB: when the locale's order makes an impossible date,
VB6 tries the other order (#793, measured further below). And `CDbl("1,5")` is 15, the comma read as a thousands
separator, which HexIDE refuses with 13 (#770).

**Not measured: a comma-decimal locale** (since measured under de-DE and sv-SE [below](#numbers-under-five-more-regional-formats-2026-12-22-7648-make-native-and-p-code-sp6)). The guest is en-GB, whose decimal separator is the invariant one's, so
nothing here shows a comma. VB6's documentation says `CStr` writes the locale's separator and `Str` and `Val` always
use a period.

### HexIDE, after #777

`VbLocale` is the interpreter's locale. The IDE sets it from the user's culture on the line before it pins its
threads to the invariant culture, and Standalone sets it the same way. Everything a program writes as text
(`CStr`, `&`, a String variable, `Format`, `MonthName`, `WeekdayName`) and everything it reads back from text
(`CDbl` and a String stored into a number, `CBool`, `CDate`, `IsDate`, `IsNumeric`, the date functions given a
String) uses it, and so does `DateSerial`'s two-digit-year window. Source literals do not: they stay invariant
(#781), and so do `Str` and `Val`. So the IDE now shows `CStr(#1/2/2003#)` as the user's short date, and text a
program wrote reads back as the same value in any locale. `VbLocaleTests` pins the en-GB rows above and the
round trip under de-DE. A test sets the locale with `VbLocale.Use`, so it no longer depends on the machine's culture.

Two parts of the user's culture are not used, because #779 had already kept them out of writing, and reading must
agree with writing. `VbLocale.ForProgram` gives the program the user's culture with both replaced:

- **The calendar is always Gregorian.** th-TH counts in the Buddhist era, fa-IR in the Persian calendar, ar-SA in
  Umm al-Qura. Read with the culture's own calendar:
  - `CDate(CStr(#1/2/2003#))` under th-TH was the year 1460, with no error;
  - `DateSerial(30, 1, 1)` was 2530;
  - ar-SA raised a CLR exception no handler could trap on the zero date.

  ar-SA's Gregorian date pattern also ends in an era that ICU writes as U+0645, which is also its PM designator. So
  a written date read back as noon until the era was dropped from the patterns. This is ICU's data, not VB6's, and
  nothing here measured VB6 under a non-Gregorian locale.
  **Platform-data correction (#1045):** the issue records ar-SA's first month as January (`يناير`) on WSL,
  Ubuntu 26.04 with ICU 78, observed 2026-10-14 and reproduced 2026-10-24. Its default calendar there is
  Gregorian, so the locale test now compares the platform's own and Gregorian month names before asserting
  they differ. This corrects a test premise, not a VB6 measurement or runtime behaviour.
- **A sign is always ASCII.** ICU puts a bidi mark before the minus sign for 43 cultures, so `IsNumeric("-5")` was
  False there. Windows' locale data, which VB6 reads, has no such mark.

`Format`'s `>` and `<` case with invariant rules, as `UCase` and `LCase` do. Whether VB6 cases by the locale under
tr-TR is unmeasured for all four (#797).

### Spaces before AM and PM (2026-10-26, #2102)

Issue [#2102](https://github.com/hexide-io/HexIDE/issues/2102), from #1368's corpus dump, records
`Debug.Print` of a Date with a time as `10/26/2026 6:55:15\u202FAM` under WSL Ubuntu 26.04,
ICU 78, with `LANG=en_US.UTF-8`. Its en-US long-time pattern was `h:mm:ss\u202Ftt`;
Windows .NET 10's was `h:mm:ss tt`, with U+0020. The issue records vb6.exe using the ordinary
space from Windows' locale data. This is the issue's evidence, not a new VB6 probe in this change.

As requested there, `VbLocale.ForProgram` replaces U+202F and U+00A0 in date/time patterns and
AM/PM designators with U+0020. Tests inject those characters rather than depending on the host's
ICU version. Other cultures' Windows/VB6 patterns, and an actual ICU pattern containing U+00A0,
were not measured by the issue; no other pattern differences are corrected here.

### A date the locale's order cannot make (2026-10-12, #793)

`scripts/vb6-oracle.ps1`, two batches, guest locale **en-GB** (day first). Every Date shown is how vb6.exe printed
it. The guest's clock was in 2026.

| Expression | Value | Err |
|---|---|---|
| `CDate("13/1/2003")` | `13/01/2003` | |
| `CDate("1/13/2003")` | `13/01/2003`: month 13 is impossible, so read month first | |
| `CDate("12/1/2003")` | `12/01/2003`: possible as it stands, so not swapped | |
| `CDate("12/13/2003")` | `13/12/2003` | |
| `IsDate("1/13/2003")` | `True` | |
| `CDate("13/1")` / `CDate("1/13")` | `13/01/2026` / `13/01/2026` | |
| `CDate("1/12")` | `01/12/2026`: 1 December | |
| `CDate("1/13/2003 10:30")` | `13/01/2003 10:30:00` | |
| `CDate("1/13/03")` / `"1/13/30"` / `"1/13/12"` | `13/01/2003` / `13/01/2030` / `13/01/2012` | |
| `CDate("1/13/203")` | `13/01/203` | |
| `CDate("1-13-2003")` / `"13-1-2003"` | `13/01/2003` / `13/01/2003` | |
| `CDate("1 13 2003")` / `"1/13-2003"` | `13/01/2003` / `13/01/2003` | |
| `DateValue("1/13/2003")` / `CVDate("1/13/2003")` | `13/01/2003` / `13/01/2003` | |
| `Day("1/13/2003")` / `Month("1/13/2003")` | `13` / `1` (Integer) | |
| `CDate("Jan 13 2003")` | `13/01/2003` | |
| `CDate("2003/1/13")` | `13/01/2003` | |
| `CDate("13/13/2003")` | | 13 |
| `IsDate("13/13/2003")` | `False` | |
| `CDate("31/2/2003")` / `"2/31/2003"` / `"30/2/2003"` | | 13 / 13 / 13 |
| `IsDate("31/2/2003")` | `False` | |
| `CDate("2003/13/1")` | | 13 |
| `CDate("13/2003")` | | 13 |
| `CDate("0/13/2003")` / `"32/1/2003"` | | 13 / 13 |
| `CDate("1.13.2003")` / `"13.1.2003"` / `"1.2.2003"` | | 13 / 13 / 13 |

So the first two numbers are read the other way round when the locale's order fails and the other order succeeds.
The separator between them can be `/`, `-`, a space or a mix. A time or a two-digit year after them does not matter,
and neither does whether a year is there at all. It never rescues a date impossible both ways, a year written
first, or a month and a year.

**A dot is not a date separator under en-GB at all**, not even for a date possible as it stands: `CDate("1.2.2003")`
is Type mismatch. .NET reads it as 1 February, so HexIDE did too, from before #777 until #800 was fixed with #967
(*A String read as a Date*, which has the dot rule).

**Not measured:** a month-first locale. HexIDE swaps the same way under one, which is the obvious reading of the
rule but has not been run.

**HexIDE.** `VB6BuiltIns.TryReadDate` tries the locale's order, then the first two numbers swapped, for `CDate`,
`DateValue`, `IsDate` and the date functions given a String. `VbLocaleTests` pins the rows above.

### Numbers under five more regional formats (2026-12-22, #7648, `/make`, native and p-code, SP6)

**Asked because** HexIDE takes a running program's number separators from .NET's culture data, which is ICU, and for
several cultures ICU disagrees with Windows' own locale data (NLS). Measured on a Windows Server 2025 machine: Windows
PowerShell 5.1 reads NLS and `pwsh` reads ICU.

| Culture | NLS: decimal, group, minus | ICU: decimal, group, minus |
|---|---|---|
| ar-SA | `.` `,` `-` | U+066B, U+066C, U+061C then `-` |
| fa-IR | `/` `,` `-` | U+066B, U+066C, U+200E then U+2212 |
| sv-SE | `,` U+00A0 `-` | `,` U+00A0 U+2212 |
| he-IL | `.` `,` `-` | `.` `,` U+200E then `-` |
| de-DE | `,` `.` `-` | `,` `.` `-` |

The obvious guess was that VB6 reads NLS, since OLE Automation's conversions do. The question was what each row gives.

**The probe.** la, one `Sub Main` built with VB6 SP6 `/make` as native code and as p-code, and run on the Win10 guest's
console. Before each run the guest's culture was set with `Set-Culture`. Every value was logged as its characters' `AscW`
codes, so the ANSI code page couldn't hide a separator.
- **Proving the locale.** Each run logged `GetUserDefaultLCID` and NLS's decimal, group and minus characters
  (`GetLocaleInfoW` with `LOCALE_SDECIMAL`, `LOCALE_STHOUSAND` and `LOCALE_SNEGATIVESIGN`). It also logged
  `MonthName(1)`, which read in each locale's language. de-DE is the positive control.
- **Restoring the guest.** The guest's en-GB was restored afterwards. Its `HKCU\Control Panel\International` values
  matched the copy saved before the run, and a last run read LCID 2057 again.

**Native and p-code gave the same value in every row.** "13" is error 13, Type mismatch.

| Row | en-GB (2057) | de-DE (1031) | ar-SA (1025) | fa-IR (1065) | sv-SE (1053) | he-IL (1037) |
|---|---|---|---|---|---|---|
| NLS decimal, group, minus | `.` `,` `-` | `,` `.` `-` | `.` `,` `-` | `/` `,` `-` | `,` U+00A0 `-` | `.` `,` `-` |
| `CStr(1.5)` | `1.5` | `1,5` | **`1.5`** | **`1/5`** | `1,5` | `1.5` |
| `CStr(-1.5)` | `-1.5` | `-1,5` | `-1.5` | `-1/5` | **`-1,5`**, a plain hyphen | `-1.5` |
| `CStr(-1)` | `-1` | `-1` | `-1` | `-1` | `-1` | `-1` |
| `CLng(CDbl("1.5") * 10)` | 15 | 150 | **15** | **13** | **13** | 15 |
| `CLng(CDbl("1,5") * 10)` | 150 | 15 | 150 | 150 | 15 | 150 |
| `CLng(CDbl("-1"))`, `CInt("-1")` | −1 | −1 | −1 | −1 | −1 | −1 |
| `CLng(CDbl("1,234.5") * 10)` | 12345 | 12 | 12345 | 13 | 13 | 12345 |
| `CLng(CDbl("1.234,5") * 10)` | 12 | 12345 | 12 | 13 | 13 | 12 |
| `Format(1234.5, "0.00")` | `1234.50` | `1234,50` | `1234.50` | `1234/50` | `1234,50` | `1234.50` |
| `Format(1234.5, "#,##0.00")` | `1,234.50` | `1.234,50` | `1,234.50` | `1,234/50` | `1` U+00A0 `234,50` | `1,234.50` |
| `Format(-1234.5, "#,##0.00")` | `-1,234.50` | `-1.234,50` | `-1,234.50` | `-1,234/50` | `-1` U+00A0 `234,50` | `-1,234.50` |
| `"v" & 2.5` and `"v" & -2.5` | `v2.5`, `v-2.5` | `v2,5`, `v-2,5` | `v2.5`, `v-2.5` | `v2/5`, `v-2/5` | `v2,5`, `v-2,5` | `v2.5`, `v-2.5` |
| `CStr(CCur(1.5))` | `1.5` | `1,5` | `1.5` | `1/5` | `1,5` | `1.5` |
| `FormatNumber(-1234.5, 2)` | `-1,234.50` | `-1.234,50` | `-1,234.50` | **`1,234/50-`** | `-1` U+00A0 `234,50` | `-1,234.50` |
| `IsNumeric("1.5")` | True | True | True | **False** | **False** | True |
| `IsNumeric("1,5")` | True | True | True | True | True | True |
| `CLng(Val("1.5") * 10)`, `Str(1.5)`, `Str(-1.5)` | 15, ` 1.5`, `-1.5` in every locale | | | | | |

**What it shows:**
- **VB6 writes and reads numbers with NLS's separators.** Under ar-SA it writes `1.5` and reads `"1.5"`, not ICU's
  U+066B. Under fa-IR it writes `1/5`, because NLS's decimal separator for fa-IR is a slash, and it refuses `"1.5"`.
  Under sv-SE the minus is a plain hyphen, not ICU's U+2212.
- **A period is refused where it is neither separator** (fa-IR, sv-SE), with 13, and `IsNumeric` says False. Where the
  period is the group separator (de-DE), `"1.5"` reads as 15.
- **A comma that is the group separator is dropped**, so `"1,5"` reads as 15 in en-GB, ar-SA, fa-IR and he-IL.
- **`FormatNumber` places the minus by the locale.** fa-IR's put it last, while `Format` and `CStr` put it first
  everywhere. Only fa-IR did this here. It's likely NLS's negative-number order, but that is reasoned, not checked.
- **`Str` and `Val` don't follow the locale**, as the section above says the documentation states.
- **Measured, with no rule offered:** `CDbl("1,234.5")` under de-DE reads as a number from 1.2 to 1.3: ×10 truncates
  to 12, and it raised no error. The comma was taken as the decimal separator. This row can't show whether the digit
  after the period, de-DE's group separator, counted. `"1.234,5"` under en-GB is the mirror case.

**HexIDE, on main at `7be7c77f9`.** `HexIDE.Standalone --headless`, under WSL with ICU and `LC_ALL` set to each culture
(#7648):
- **ar-SA:** HexIDE wrote `CStr(1.5)`, `Format` and `&` with U+066B, and raised 13 for both `CDbl("1.5")` and
  `CDbl("1,5")`. VB6 gives `1.5`, 1.5 and 15.
- **sv-SE:** HexIDE raised 13 for `CDbl("1.5")`, as VB6 does.
- **he-IL:** every row run there matched VB6.
- **fa-IR:** not run in HexIDE.
