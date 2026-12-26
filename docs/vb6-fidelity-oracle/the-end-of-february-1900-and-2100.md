## The end of February 1900 and 2100 (2026-12-26, `/make`, native and p-code, SP6)

**The question.** Excel counts a 29 February 1900 that never was: its day 60. Does VB6, which counts days the same way, have it too? And what about 2100, the next year that divides by four and has no 29 February?

**VB6 doesn't have it.** Day 60 is 28 February 1900, a Wednesday, and day 61 is 1 March, a Thursday. The same goes for 2100, 1800 and 1700. 2000, 1996 and 1600 have their 29 February.

**The probe.** 391 rows. Run on the Win10 guest on 2026-12-26 (hexide-vb6). Native code and p-code agree on every row.

| | 1900 | 2100 | 2000 |
|---|---|---|---|
| `CDbl` of 28 February, and of 1 March | 60, 61 | 73109, 73110 | 36584, **36586** |
| `DateSerial(y, 2, 29)` | **1 March** | 1 March | 29 February |
| `CDate("29/02/y")`, `"y-02-29"`, `"29 Feb y"`, `"Feb 29 y"`, `"2/29/y"`; `DateValue` | **error 13** | error 13 | 29 February |
| `IsDate` of the same | False | False | True |
| the literal `#2/29/y#` | **Syntax error** | Syntax error | 29 February |
| `DateDiff("d", …)`, 28 February to 1 March; the difference by `-` | 1 | 1 | 2 |
| `DateAdd("d", 1, …)` from 28 February; `+ 1` | 1 March | 1 March | 29 February |
| `DateAdd("m", 1, …)` from 31 January; `DateAdd("m", -1, …)` from 31 March | 28 February | 28 February | 29 February |
| `DateAdd("yyyy", 4, …)` from 29 February four years before | 28 February | 28 February | 29 February |
| `DatePart("y", …)` of 31 December | 365 | 365 | 366 |
| `Day(DateSerial(y, 3, 0))` | 28 | 28 | 29 |

(discriminating: `CDbl` of 1 March 1900 is 61 and of 28 February 60; rules out a day between them)

**Day 0 is 30 December 1899,** a Saturday, and shows as `00:00:00`. Day 1 is 31 December 1899, day 2 is 1 January 1900, and day -1 is 29 December 1899. So from 1 March 1900 on VB6's numbers are Excel's, and before that day they are one higher, since Excel starts with 1 January 1900 as day 1. (Excel's side is from its documentation, not measured here.)

**HexIDE** at `bcfab6669` has all 387 rows that run right.

This answers what `verified-findings.md` lists as not measured, 1900 and 2100, for the calendar. The week numbers of those years are in `what-random-small-programs-turned-up.md`, in the pull request that brings it.
