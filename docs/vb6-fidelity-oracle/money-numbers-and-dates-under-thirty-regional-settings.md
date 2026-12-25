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
| ar-SA | `$1,254.25` | `($1,254.25)` | `($1,254.25)` | `$1,254.25` | `($1,254.25)` |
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

- **en-IN's `FormatNumber` and `FormatCurrency` have no thousands separator,** where `Format$` has one. Measured, with no rule I'd defend. Its grouping is
  3, then 2, which no other setting here has.

### Dates and times

| Setting | `"Long Date"` | `"Medium Date"` | `"Short Date"` | `"Medium Time"` | `"dd/mm/yyyy hh:nn:ss"` | `"ddd dd mmm yy"` |
|---|---|---|---|---|---|---|
| ar-SA | `Thursday, March 5, 2026` | `05-Mar-26` | `3/5/2026` | `02:07 PM` | `05/03/2026 14:07:09` | `Thu 05 Mar 26` |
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
- **`"Medium Date"` isn't `dd-mmm-yy` everywhere.** Its order and separators follow the setting's short date in a way I couldn't
  reduce to a rule: nb-NO and sv-SE have the month as a number.
- **A long date's month is in its basic form** in cs-CZ, el-GR, fi-FI, ru-RU and pl-PL (`marzec`), where Windows writes the other
  (`marca`). A mask with `d mmmm` has the other in pl-PL and ru-RU.
- **ar-SA answers in English, with dollars.** ja-JP, ko-KR and zh-CN have English names in a mask. Neither is
  explained.

**Not measured:** p-code, another ANSI code page, and settings a person has changed by hand.
