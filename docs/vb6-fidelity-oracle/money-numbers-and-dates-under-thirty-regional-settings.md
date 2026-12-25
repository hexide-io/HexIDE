## Money, numbers and dates under thirty regional settings (2026-12-25, `/make`, native, SP6, on Windows 11)

**The question.** VB6 writes money, numbers and dates the way the person's regional settings say. Which parts of the settings
does each function use, and what comes out?

**The probe.** One program, `Loc.exe`, built native by SP6. It formats 1254.25, -1254.25 and 5 March 2026 14:07:09 in 54 ways and
writes each character's number to a file. It ran on a Windows 11 guest once under each of 30 settings, chosen with `Set-Culture`.
The machine's ANSI code page stayed 1252.

**How to read the tables:** `·` is a no-break space (U+00A0), `‧` a narrow one (U+202F), and `␣` an ordinary space at the
end.

### Money

| Setting | `FormatCurrency(1254.25)` | `FormatCurrency(-1254.25)` | with parentheses asked for | `Format$(1254.25, "Currency")` | `Format$(-1254.25, "Currency")` |
|---|---|---|---|---|---|
| ar-SA | `⃁ 1,254.25` | `⃁ -1,254.25` | `(⃁ 1,254.25)` | `⃁ 1,254.25` | `⃁ -1,254.25` |
| cs-CZ | `1·254,25 Kč` | `-1·254,25 Kč` | `(1·254,25 Kč)` | `1·254,25 Kč` | `-1·254,25 Kč` |
| da-DK | `1.254,25 kr.` | `-1.254,25 kr.` | `(1.254,25 kr.)` | `1.254,25 kr.` | `-1.254,25 kr.` |
| de-AT | `€ 1.254,25` | `-€ 1.254,25` | `(€ 1.254,25)` | `€ 1·254,25` | `-€ 1·254,25` |
| de-CH | `CHF 1’254.25` | `CHF-1’254.25` | `(CHF1’254.25)` | `CHF 1’254.25` | `CHF-1’254.25` |
| de-DE | `1.254,25 €` | `-1.254,25 €` | `(1.254,25 €)` | `1.254,25 €` | `-1.254,25 €` |
| el-GR | `1.254,25 €` | `-1.254,25 €` | `(1.254,25 €)` | `1.254,25 €` | `-1.254,25 €` |
| en-GB | `£1,254.25` | `-£1,254.25` | `(£1,254.25)` | `£1,254.25` | `-£1,254.25` |
| en-IN | `₹ 1254.25` | `₹ -1254.25` | `(₹ 1254.25)` | `₹ 1,254.25` | `₹ -1,254.25` |
| en-US | `$1,254.25` | `($1,254.25)` | `($1,254.25)` | `$1,254.25` | `($1,254.25)` |
| es-ES | `1.254,25 €` | `-1.254,25 €` | `(1.254,25 €)` | `1.254,25 €` | `-1.254,25 €` |
| es-MX | `$1,254.25` | `-$1,254.25` | `($1,254.25)` | `$1,254.25` | `-$1,254.25` |
| fi-FI | `1·254,25 €` | `-1·254,25 €` | `(1·254,25 €)` | `1·254,25 €` | `-1·254,25 €` |
| fr-CA | `1·254,25 $` | `(1·254,25 $)` | `(1·254,25 $)` | `1·254,25 $` | `(1·254,25 $)` |
| fr-CH | `1‧254.25 CHF` | `-1‧254.25 CHF` | `(1‧254.25 CHF)` | `1‧254,25 CHF` | `-1‧254,25 CHF` |
| fr-FR | `1‧254,25 €` | `-1‧254,25 €` | `(1‧254,25 €)` | `1‧254,25 €` | `-1‧254,25 €` |
| he-IL | `₪ 1,254.25` | `₪-1,254.25` | `(₪1,254.25)` | `₪ 1,254.25` | `₪-1,254.25` |
| hu-HU | `1·254,25 Ft` | `-1·254,25 Ft` | `(1·254,25 Ft)` | `1·254,25 Ft` | `-1·254,25 Ft` |
| it-IT | `1.254,25 €` | `-1.254,25 €` | `(1.254,25 €)` | `1.254,25 €` | `-1.254,25 €` |
| ja-JP | `¥1,254` | `-¥1,254` | `(¥1,254.25)` | `¥1,254` | `-¥1,254` |
| ko-KR | `₩1,254` | `-₩1,254` | `(₩1,254.25)` | `₩1,254` | `-₩1,254` |
| nb-NO | `kr 1·254,25` | `kr -1·254,25` | `(kr 1·254,25)` | `kr 1·254,25` | `kr -1·254,25` |
| nl-NL | `€ 1.254,25` | `€ -1.254,25` | `(€ 1.254,25)` | `€ 1.254,25` | `€ -1.254,25` |
| pl-PL | `1·254,25 zł` | `-1·254,25 zł` | `(1·254,25 zł)` | `1·254,25 zł` | `-1·254,25 zł` |
| pt-BR | `R$ 1.254,25` | `-R$ 1.254,25` | `(R$ 1.254,25)` | `R$ 1.254,25` | `-R$ 1.254,25` |
| pt-PT | `1·254,25 €` | `-1·254,25 €` | `(1·254,25 €)` | `1·254,25 €` | `-1·254,25 €` |
| ru-RU | `1·254,25 ₽` | `-1·254,25 ₽` | `(1·254,25 ₽)` | `1·254,25 ₽` | `-1·254,25 ₽` |
| sv-SE | `1·254,25 kr` | `-1·254,25 kr` | `(1·254,25 kr)` | `1·254,25 kr` | `-1·254,25 kr` |
| tr-TR | `₺1.254,25` | `-₺1.254,25` | `(₺1.254,25)` | `₺1.254,25` | `-₺1.254,25` |
| zh-CN | `¥1,254.25` | `¥-1,254.25` | `(¥1,254.25)` | `¥1,254.25` | `¥-1,254.25` |

- **The symbol's place, the space beside it and the negative form are the setting's own,** Windows' `LOCALE_ICURRENCY` and
  `LOCALE_INEGCURR`. Only a few settings put the symbol first with no space. Under en-US a negative amount is in parentheses.
- **The number of decimals is the setting's too:** none for ja-JP and ko-KR, unless the call names a number.
- **The two functions differ in their separators.** de-AT shows it: `FormatCurrency` uses the point the setting has for money, and
  `Format$` the no-break space it has for numbers. fr-CH does the same with the decimal separator.

### Numbers

| Setting | `Format$(-1254.25, "Standard")` | `FormatNumber(-1254.25)` | `FormatPercent(-0.256)` | `CStr(1254.25)` |
|---|---|---|---|---|
| ar-SA | `-1,254.25` | `-1,254.25` | `-25.60%` | `1254.25` |
| cs-CZ | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| da-DK | `-1.254,25` | `-1.254,25` | `-25,60%` | `1254,25` |
| de-AT | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| de-CH | `-1’254.25` | `-1’254.25` | `-25.60%` | `1254.25` |
| de-DE | `-1.254,25` | `-1.254,25` | `-25,60%` | `1254,25` |
| el-GR | `-1.254,25` | `-1.254,25` | `-25,60%` | `1254,25` |
| en-GB | `-1,254.25` | `-1,254.25` | `-25.60%` | `1254.25` |
| en-IN | `-1,254.25` | `-1254.25` | `-25.60%` | `1254.25` |
| en-US | `-1,254.25` | `-1,254.25` | `-25.60%` | `1254.25` |
| es-ES | `-1.254,25` | `-1.254,25` | `-25,60%` | `1254,25` |
| es-MX | `-1,254.25` | `-1,254.25` | `-25.60%` | `1254.25` |
| fi-FI | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| fr-CA | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| fr-CH | `-1‧254,25` | `-1‧254,25` | `-25,60%` | `1254,25` |
| fr-FR | `-1‧254,25` | `-1‧254,25` | `-25,60%` | `1254,25` |
| he-IL | `-1,254.25` | `-1,254.25` | `-25.60%` | `1254.25` |
| hu-HU | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| it-IT | `-1.254,25` | `-1.254,25` | `-25,60%` | `1254,25` |
| ja-JP | `-1,254.25` | `-1,254.25` | `-25.60%` | `1254.25` |
| ko-KR | `-1,254.25` | `-1,254.25` | `-25.60%` | `1254.25` |
| nb-NO | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| nl-NL | `-1.254,25` | `-1.254,25` | `-25,60%` | `1254,25` |
| pl-PL | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| pt-BR | `-1.254,25` | `-1.254,25` | `-25,60%` | `1254,25` |
| pt-PT | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| ru-RU | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| sv-SE | `-1·254,25` | `-1·254,25` | `-25,60%` | `1254,25` |
| tr-TR | `-1.254,25` | `-1.254,25` | `-25,60%` | `1254,25` |
| zh-CN | `-1,254.25` | `-1,254.25` | `-25.60%` | `1254.25` |

- **en-IN's `FormatNumber` and `FormatCurrency` have no thousands separator,** where `Format$` has one. Its grouping is 3, then 2.
  See Grouping below.

### Dates and times

| Setting | `"Long Date"` | `"Medium Date"` | `"Short Date"` | `"Medium Time"` | `"dd/mm/yyyy hh:nn:ss"` | `"ddd dd mmm yy"` |
|---|---|---|---|---|---|---|
| ar-SA | `05/مارس/2026` | `05-مارس-26` | `05/03/26` | `02:07 م` | `05/03/2026 14:07:09` | `الخميس 05 مارس 26` |
| cs-CZ | `čtvrtek 5. březen 2026` | `05.bře 2026` | `05.03.2026` | `02:07 odp.` | `05.03.2026 14:07:09` | `čt 05 bře 26` |
| da-DK | `5. marts 2026` | `05-mar-26` | `05-03-2026` | `02:07␣` | `05-03-2026 14:07:09` | `to 05 mar 26` |
| de-AT | `Donnerstag, 5. März 2026` | `05. Mär. 26` | `05.03.2026` | `02:07 PM` | `05.03.2026 14:07:09` | `Do 05 Mär 26` |
| de-CH | `Donnerstag, 5. März 2026` | `05. Mär. 26` | `05.03.2026` | `02:07 PM` | `05.03.2026 14:07:09` | `Do 05 Mär 26` |
| de-DE | `Donnerstag, 5. März 2026` | `05. Mrz. 26` | `05.03.2026` | `02:07␣` | `05.03.2026 14:07:09` | `Do 05 Mrz 26` |
| el-GR | `Πέμπτη, 5 Μάρτιος 2026` | `05-Μαρ-26` | `5/3/2026` | `02:07 μμ` | `05/03/2026 14:07:09` | `Πεμ 05 Μαρ 26` |
| en-GB | `05 March 2026` | `05-Mar-26` | `05/03/2026` | `02:07 PM` | `05/03/2026 14:07:09` | `Thu 05 Mar 26` |
| en-IN | `05 March 2026` | `05-Mar-26` | `05-03-2026` | `02:07 PM` | `05-03-2026 14:07:09` | `Thu 05 Mar 26` |
| en-US | `Thursday, March 5, 2026` | `05-Mar-26` | `3/5/2026` | `02:07 PM` | `05/03/2026 14:07:09` | `Thu 05 Mar 26` |
| es-ES | `jueves, 5 de marzo de 2026` | `05-mar-26` | `05/03/2026` | `02:07␣` | `05/03/2026 14:07:09` | `ju. 05 mar 26` |
| es-MX | `jueves, 5 de marzo de 2026` | `05-mar-26` | `05/03/2026` | `02:07 p. m.` | `05/03/2026 14:07:09` | `jue. 05 mar 26` |
| fi-FI | `torstai 5. maaliskuu 2026` | `05-maalis-26` | `5.3.2026` | `02.07 ip.` | `05.03.2026 14.07.09` | `to 05 maalis 26` |
| fr-CA | `5 mars 2026` | `05-mars-26` | `2026-03-05` | `02:07␣` | `05-03-2026 14:07:09` | `jeu. 05 mars 26` |
| fr-CH | `jeudi, 5 mars 2026` | `05-mars-26` | `05.03.2026` | `02:07 PM` | `05.03.2026 14:07:09` | `jeu. 05 mars 26` |
| fr-FR | `jeudi 5 mars 2026` | `05-mars-26` | `05/03/2026` | `02:07␣` | `05/03/2026 14:07:09` | `jeu. 05 mars 26` |
| he-IL | `יום·חמישי 05 מרץ 2026` | `05-מרץ-26` | `05/03/2026` | `02:07 PM` | `05/03/2026 14:07:09` | `יום·ה 05 מרץ 26` |
| hu-HU | `2026. március 5., csütörtök` | `05-márc-26` | `2026. 03. 05.` | `02:07 du.` | `05. 03. 2026 14:07:09` | `Cs 05 márc 26` |
| it-IT | `giovedì 5 marzo 2026` | `05-mar-26` | `05/03/2026` | `02:07␣` | `05/03/2026 14:07:09` | `gio 05 mar 26` |
| ja-JP | `2026年3月5日` | `26-03-05` | `2026/03/05` | `02:07 午後` | `05/03/2026 14:07:09` | `Thu 05 Mar 26` |
| ko-KR | `2026년 3월 5일 목요일` | `26년 3월 5일` | `2026-03-05` | `오후 02:07` | `05-03-2026 14:07:09` | `Thu 05 Mar 26` |
| nb-NO | `torsdag 5. mars 2026` | `05.03.2026` | `05.03.2026` | `02:07 p.m.` | `05.03.2026 14:07:09` | `tor. 05 mar 26` |
| nl-NL | `donderdag 5 maart 2026` | `05-mrt-26` | `5-3-2026` | `02:07␣` | `05-03-2026 14:07:09` | `do 05 mrt 26` |
| pl-PL | `czwartek, 5 marzec 2026` | `05-mar-26` | `5.03.2026` | `02:07 PM` | `05.03.2026 14:07:09` | `czw. 05 mar 26` |
| pt-BR | `quinta-feira, 5 de março de 2026` | `05/mar/26` | `05/03/2026` | `02:07␣` | `05/03/2026 14:07:09` | `qui 05 mar 26` |
| pt-PT | `5 de março de 2026` | `05-mar-26` | `05/03/2026` | `02:07␣` | `05/03/2026 14:07:09` | `qui 05 mar 26` |
| ru-RU | `5 Март 2026 г.` | `05-мар-26` | `05.03.2026` | `02:07␣` | `05.03.2026 14:07:09` | `Чт 05 мар 26` |
| sv-SE | `den 5 mars 2026` | `05/03 2026` | `2026-03-05` | `02:07␣` | `05-03-2026 14:07:09` | `tor 05 mar 26` |
| tr-TR | `5 Mart 2026 Perşembe` | `05-Mar-26` | `5.03.2026` | `02:07 ÖS` | `05.03.2026 14:07:09` | `Per 05 Mar 26` |
| zh-CN | `2026年3月5日` | `26-03-05` | `2026/3/5` | `02:07 下午` | `05/03/2026 14:07:09` | `Thu 05 Mar 26` |

- **`/` and `:` in a mask are the setting's own separators.** `"dd/mm/yyyy"` under de-DE gives dots.
- **`"ddddd"` is the short date, `"dddddd"` the long one and `"ttttt"` the long time,** the same as by name, in all 30.
- **`"Medium Date"` isn't `dd-mmm-yy` everywhere.** The list is below.
- **A long date's month is in its basic form** in cs-CZ, el-GR, fi-FI, ru-RU and pl-PL (`marzec`), where Windows writes the other
  (`marca`). A mask with `d mmmm` has the other in pl-PL and ru-RU.
- **ja-JP, ko-KR and zh-CN have English names in a mask,** and their own in `"Long Date"` and `MonthName`.

### Windows' settings, one at a time

A second program ran under en-US with one value changed at a time in `HKEY_CURRENT_USER\Control Panel\International`, the values
behind the Region dialog's Customize.

**`iCurrency`, a positive amount:** 0 is `$1,254.25`, 1 is `1,254.25$`, 2 is `$ 1,254.25` and 3 is `1,254.25 $`.

**`iNegCurr`, a negative one:**

| `iNegCurr` | `FormatCurrency(-1254.25)` | parentheses asked for, `-0.5` | asked against, `-0.5` |
|---|---|---|---|
| 0 | `($1,254.25)` | `($.50)` | `-$.50` |
| 1 | `-$1,254.25` | `($.50)` | `-$.50` |
| 2 | `$-1,254.25` | `($.50)` | `$-.50` |
| 3 | `$1,254.25-` | `($.50)` | `$.50-` |
| 4 | `(1,254.25$)` | `(.50$)` | `-.50$` |
| 5 | `-1,254.25$` | `(.50$)` | `-.50$` |
| 6 | `1,254.25-$` | `(.50$)` | `.50-$` |
| 7 | `1,254.25$-` | `(.50$)` | `.50$-` |
| 8 | `-1,254.25 $` | `(.50 $)` | `-.50 $` |
| 9 | `-$ 1,254.25` | `($ .50)` | `-$ .50` |
| 10 | `1,254.25 $-` | `(.50 $)` | `.50 $-` |
| 11 | `$ 1,254.25-` | `($ .50)` | `$ .50-` |
| 12 | `$ -1,254.25` | `($ .50)` | `$ -.50` |
| 13 | `1,254.25- $` | `(.50 $)` | `.50- $` |
| 14 | `($ 1,254.25)` | `($ .50)` | `-$ .50` |
| 15 | `(1,254.25 $)` | `(.50 $)` | `-.50 $` |

- **`Format$(x, "Currency")` follows both** in the same way, and has no way to ask for parentheses.
- **With parentheses asked for, or against, the symbol keeps its place** and its space. Asked against under 0, the minus goes behind
  the number where `iNegNumber` is 3 or 4 (`$.50-`). The other three with parentheses weren't tried that way.

**`iNegNumber`, a negative number:**

| `iNegNumber` | `FormatNumber(-1254.25)` | `FormatPercent(-0.256, 1)` |
|---|---|---|
| 0 | `(1,254.25)` | `(25.6%)` |
| 1 | `-1,254.25` | `-25.6%` |
| 2 | `- 1,254.25` | `- 25.6%` |
| 3 | `1,254.25-` | `25.6-%` |
| 4 | `1,254.25 -` | `25.6 -%` |

- **`Format$` with `"Standard"`, `"Fixed"` or a mask, and `CStr`, put the minus first** whatever it is.

**Grouping:**

| Grouping | `FormatNumber(1234567.891)`, `sGrouping` | `FormatCurrency(1234567.891)`, `sMonGrouping` |
|---|---|---|
| `3` | `1,234,567.89` | `$1,234,567.89` |
| `2;0` | `1,23,45,67.89` | `$1,23,45,67.89` |
| `4;0` | `123,4567.89` | `$123,4567.89` |
| `3;2;0` | `1234567.89` | `$1234567.89` |
| `0;0` | `1234567.89` | `$1234567.89` |

- **Only a single size works.** Anything with a second size, such as India's `3;2;0`, gives no groups at all. That's en-IN above.
  With `vbTrue` for the last argument it gives `1,254.25`.
- **`Format$` groups by three whatever it is,** `"Currency"` included.

**The rest:**
- **`iCurrDigits` is how many decimals `FormatCurrency` and `Format$ "Currency"` have, `iDigits` how many `FormatNumber` and
  `FormatPercent` have,** unless the call names a number. `"Standard"`, `"Fixed"` and `"Percent"` always have two.
- **`iLZero` 0 leaves out the zero before the point** in the four functions, `$.50`, and not in `Format$`.
- **An amount that rounds to zero has no sign:** `FormatCurrency(-0.001)` is `$0.00`, with parentheses asked for too.
- **`:` is the separator in `sTimeFormat`,** and `"Medium Time"` and the `hh:nn` of any mask follow it.

**All of this holds in every language Windows has a setting for.** The program ran under all 258, and what Windows' own values say
for each (`GetLocaleInfoEx`) is what came out, in 6,176 of 6,192 amounts and numbers and for `/` and `:` in a mask. The other 16 are
ar-SA's, whose new riyal sign the Windows that read the values didn't have yet.

### Longer runs of d

| Mask | 5 March 2026 14:07:09, en-US |
|---|---|
| `"ddddd"` | `3/5/2026` |
| `"dddddd"` | `Thursday, March 5, 2026` |
| `"ddddddd"` | `Thursday, March 5, 20265` |
| `"dddddddd"` | `Thursday, March 5, 202605` |
| `"ddddddddd"` | `Thursday, March 5, 2026Thu` |
| `"DDDDD"` | `3/5/2026` |
| `"ddddd ttttt"` | `3/5/2026 2:07:09 PM` |
| `"dddddd hh:nn"` | `Thursday, March 5, 2026 14:07` |

- **A run is read from the left, six at most,** and what's left over starts again: seven are the long date and the day.

### `"Medium Date"` in all 258 languages Windows has a setting for

| Languages | 5 March 2026 | 23 November 2029 |
|---|---|---|
| 239 of them | `05-Mar-26` | `23-Nov-29` |
| de-AT, de-CH, de-DE, de-LI, de-LU | `05. Mrz. 26` | `23. Nov. 29` |
| cs-CZ | `05.bře 2026` | `23.lis 2029` |
| nb-NO, nn-NO | `05.03.2026` | `23.11.2029` |
| sv-SE, sv-FI | `05/03 2026` | `23/11 2029` |
| pt-BR | `05/mar/26` | `23/nov/29` |
| ja-JP, zh-CN | `26-03-05` | `29-11-23` |
| zh-HK, zh-MO, zh-SG, zh-TW | `05-三月-26` | `23-十一月-29` |
| ko-KR | `26년 3월 5일` | `29년 11월 23일` |
| th-TH | `05-มี.ค.-69` | `23-พ.ย.-72` |

- **It's a list and no rule.** The 239 have their own short month, and th-TH its own year too.

### Names in a mask, in the same 258

- **`"mmm"` is Windows' short name without the dot at its end,** `mar` for es-ES's `mar.`. Only th-TH keeps its dots.
- **`"mmmm"` after a day is declined in pl-PL, ru-RU and ru-MD alone:** `"d mmmm"` gives `5 marca`, and `"mmmm d"` `marzec 5`.
- **ja-JP, ko-KR and the five Chinese settings have English names** in `dddd`, `ddd`, `mmmm` and `mmm`. Everybody else has their own.
- **`"Medium Time"` puts the AM or PM first** in the seven settings whose `sTimeFormat` starts with it: as-IN, ii-CN, ko-KR,
  ks-Deva-IN, pa-IN, zh-SG and zh-TW. `"hh:nn ampm"` never does.

### A trap in the measuring

Six runs had started before Windows' change of setting was through, and gave en-US answers or a mixture. They showed because they
broke a rule all the others kept. Each was run again twice with four seconds' pause, with the same answers both times, and
those stand here.

**Not measured:** p-code, another ANSI code page, and a setting with a name for its era.
