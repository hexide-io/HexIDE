## Which dates VB6 writes and reads back in Chinese regions (2026-12-27, `/make`, native and p-code, SP6)

**The question.** `Format$(d, "Medium Date")` writes the month's name in the region's language. Does `CDate` read it back in Taiwan, Hong Kong, Macao and Singapore?

**The probe.** Windows 10 with the system and the user set to each region, code page 950 for Taiwan, Hong Kong and Macao, 936 for Singapore and mainland China. 16 formats with 14 dates each (all months of 2026, 1954-12-24, 2005-03-04), and 96 texts built from `MonthName`. The texts were logged as Unicode numbers. Both builds gave the same 320 lines in each region.

**VB6 can't read back its own `Medium Date` in those four regions.** All 14 dates are error 13, and `IsDate` is False.

| Region | `Medium Date` | Read back | `dd-mmm-yy` | Read back | `Long Date` | Read back |
|---|---|---|---|---|---|---|
| zh-TW | `24-十二月-26` | **error 13** | `24-Dec-26` | **as 2024-12-26** | `2026年12月24日` | yes |
| zh-HK, zh-MO, zh-SG | `24-十二月-26` | **error 13** | `24-Dec-26` | yes | `2026年12月24日` | yes |
| zh-CN | `26-12-24` | yes | `24-Dec-26` | **as 2024-12-26** | `2026年12月24日` | yes |
| en-HK, en-SG | `24-Dec-26` | yes | the same | yes | `Thursday, 24 December 2026` | error 13 |

- **HexIDE reads `Medium Date` in the four regions all the same,** on purpose: a program reads back the dates it writes itself, as in the other regions whose names VB6 refuses. An error would cost somebody their file.
- **In zh-TW and zh-CN a two-digit year comes first,** so `24-Jan-26` is 26 January 2024, without an error. In the other regions it's 24 January 2026.
- **`mmm` and `mmmm` in `Format$` are English in all of these regions.** `Medium Date` and `MonthName` have the region's names: `十二月`, and in zh-CN `12月` for the short one.
- **The Chinese names aren't read in any shape that was tried:** `24-十二月-54`, `24 十二月 1954`, `十二月 24, 1954`, `24-十二月-1954`, `24-12月-54`. `1954年12月24日` is, in the Chinese regions, and is error 13 in en-HK and en-SG.
- **These come back in every region:** `Short Date`, `General Date`, `dd-mmm-yyyy`, `d mmm yyyy`, `yyyy-mmm-dd`, `mmm d, yyyy`, `d mmmm yyyy`, `yyyy/m/d`.
- **A text with the weekday in it is error 13 everywhere:** `Thu 24 Dec 2026`.
- **`mmm yy` isn't what it looks like:** `Dec 26` is 26 December of this year, and `Dec 54` is 1 December 1954.

**Not measured:** Japanese and Korean regions, a short date the user has changed, and another calendar (Taiwan's own years).
