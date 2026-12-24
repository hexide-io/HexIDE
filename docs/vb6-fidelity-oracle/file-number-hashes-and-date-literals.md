## File-number hashes and date literals (2026-10-17, #1146)

**Method.** Independent statement snippets compiled with `scripts/vb6-legality.ps1` in the oracle guest, first
native (the harness default), then with `CompilationType=-1` added to its generated project. Both agreed on every
result below. These are compile results, not a claim that every accepted date spelling already executes in HexIDE.

**File statements accepted:**

```vb
Dim s As String: Line Input #1, s: Print #2, s
Print #1, "a";: Close #1
Close #1, #2, #3
Print #1, #1/2/2003#: Close #1
Print #1, 2, #1/2/2003#
Dim f As Integer: f = 1: Print #f, 2#: Close #f
Open "x" For Output As #1: Print #1, "a": Close #1
Debug.Print Input$(1, #1): Close #1
Print #1, _
2#: Close #1
```

Each is a separate probe (the final two physical lines are one probe). No file need exist to ask the compiler.

**The ambiguity that must remain.** `Debug.Print #1, 2#` compiles. `Print #1, 2#` in a standard module is refused
with "Method not valid without suitable object": VB6 sees the date, so this is the form's Print method, not file
1 followed by a Double. `Dim May As Integer: Print #May, 2#` is refused the same way; `Dim f As Integer: Print #f, 2#`
compiles. A lexer fix that always treats a hash after Print as a file number would therefore change VB6's meaning.

**Date spellings accepted after `Debug.Print`:** (the ones that start with a weekday aren't dates. *What each date literal
means*, below, corrects them.)

- `#1/2/2003#`, `#1-2-2003#`, `# 1/2/2003 #`, `#2/29#`, `#10.30#`, `#1, 2#`.
- `#January 2, 2003#`, `#2 Sept 2003#`, `#Jan. 2, 2003#`, `#2 Jan. 2003#`, `#2 Jan.#`.
- `#Tue, Jan 2, 2001#`, `#Tues, Jan 2, 2001#`, `#Thurs, Jan 4, 2001#`.
- `#10:30:00 AM#`, `#10:30AM#`, `#10 PM#`, `#10:30 A#`, `#10:30 P#`, `#1/2/2003 10:30 PM#`.

A follow-up, again native and p-code, accepted `#Thur, Jan 4, 2001#`, `#Weds, Jan 3, 2001#`, and
`#2 Janu 2003#` / `#2 Februar 2003#`. Month-name probes in the form `Debug.Print #2 <name> 2003#` accepted
`Jan`, `Janu`, `Janua`, `Januar`, `Febr`, `Febru`, `Februa`, `Februar`, `Mar`, `Marc`, `Apri`, `Augu`, `Augus`,
`Septem`, `Octob`, `Novem`, `Decem`, `January` and `September`. They refused the shorter `J`, `Ja`, `F`, `Fe`,
`M`, `Ma`, `Ap`, `Au`, `S`, `Se`, `O`, `Oc`, `N`, `No`, `D`, `De`. The token rule therefore retains name
prefixes from three letters onward, not just the usual three-letter abbreviations and full spellings.

**Refused with "Syntax error":** `#1#`, `#1, #`, `#1, 2, #`, `#January#`, `#1Jan2000#`, `#10:30 a.m.#`,
and `#10:30 p.m.#`, each following `Debug.Print`. In particular a comma before the closing hash is not a date:
`Print #1, 2, #1/2/2003#` must retain its file number and its real date, not start with a spurious `#1, 2, #` token.

**Execution, native and p-code.** A `CopyFiles() As String` helper supplied to `scripts/vb6-oracle.ps1` used file
numbers 10 and 11, leaving the harness's output file alone. Its body, inside `On Error GoTo Failed`, was:

```vb
Dim s As String, result As String
Open App.Path & "\source.txt" For Output As #10
Print #10, "alpha": Print #10, "beta": Close #10
Open App.Path & "\source.txt" For Input As #10: Open App.Path & "\copy.txt" For Output As #11
Do While Not EOF(10)
    Line Input #10, s: Print #11, s
Loop
Print #11, "tail";: Close #10, #11
Open App.Path & "\copy.txt" For Input As #10
result = Input$(LOF(10), #10): Close #10
CopyFiles = Replace(Replace(result, vbCr, "<CR>"), vbLf, "<LF>")
```

The error label returned `"ERR" & Err.Number`; neither build reached it. Both returned
`alpha<CR><LF>beta<CR><LF>tail`, TypeName `String`. `SequentialFileTests` checks those bytes after the same copy loop.

**In HexIDE:** both grammars now delimit a date using date/time components, separators and an optional meridiem.
This fixes the file-number collision without adding statement-context rules or claiming complete calendar validation.
`FileNumberGrammarTests` in each test project guards the file tokens and preserved date tokens.

## Which number of a date literal is the month, an invalid day, and a year below 100 (2026-11-30, #5877, SP6)

**The obvious guesses, and what they miss:**
- **That a date literal follows the machine's short-date order.** On a guest whose short date is `dd/MM/yyyy`, an
  ambiguous literal still reads month first.
- **That a literal whose first number can't be a month is refused.** It reads day first.
- **That an explicit year below 100 is year 99.** `#1/1/0099#` is 1 January 1999.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-30. The guest's user locale was `en-GB`, with short
date `dd/MM/yyyy` and `iDate` 1. Each row is a module of its own in a Standard EXE with `Startup="Sub Main"`. It was written
to the VM with CRLF line endings, and built with `/make` twice: as native code (`CompilationType=0`) and as p-code
(`CompilationType=-1`). Every row gave the same answer both ways.

**How the value rows were read.** Each sets `#Const S = <literal>` and tests `#If S = <serial>`, comparing against the
date's serial number, not another literal, which could be ambiguous itself. Its `#Else` holds `This Is Not Code ((`, so a
build that succeeds shows the literal is that date. One that fails there ("Line 8 : Syntax error") shows it isn't.

| Literal | Compared with | vb6.exe | So it is |
|---|---|---|---|
| `#31-12-1999#` | 36525, 31 Dec 1999 | builds | 31 December 1999 |
| `#13-01-1999#` | 36173, 13 Jan 1999 | builds | 13 January: day first, since 13 can't be a month |
| `#13/01/1999#` | 36173 | builds | the same with `/` |
| `#05-06-1999#` | 36286, 6 May 1999 | builds | **6 May: month first**, on a `dd/MM/yyyy` machine |
| `#05-06-1999#` | 36316, 5 Jun 1999 | "Syntax error" at the `#Else` line | not 5 June |
| `#05/06/1999#` | 36286 | builds | 6 May |
| `#05/06/1999#` | 36316 | "Syntax error" at the `#Else` line | not 5 June |
| `#1/1/0099#` | 36161, 1 Jan 1999 | builds | **1 January 1999** |

**And where a literal holds no date:**

| Probe | vb6.exe |
|---|---|
| `#Const S = #31/2/1999#` | **"Expected: expression"**, at the `#Const` line |
| `#Const S = #2/31/1999#` | "Expected: expression", at the `#Const` line |
| `d = #31/2/1999#` in a `Sub` | **"Syntax error"**, at that line |
| `d = #1/1/0099#` in a `Sub` | builds |

So the same invalid literal gets a different message in a directive and in code.

**What resisted explanation, or wasn't asked:**
- Why `0099` becomes 1999 is reasoned, not measured: the same two-digit-year window that `CDate` and `DateSerial` follow
  ([A running program's locale](a-running-programs-locale-is-the-users-regional-settings.md)) would give 1999 for 99. No
  other year below 100 was tried.
- No other locale was tried, so "month first whatever the locale" rests on this one `en-GB` guest.

### What each date literal means (2026-12-23, #7986, `/make`, native and p-code, SP6)

**The question.** The page above asked which spellings compile after `Debug.Print`. What date is each, and are they all dates?

**The probe.** One program for each, `x = #…#` with `x As Date`, under `Option Explicit`, in 2026. Both builds logged the same.

| Literal | Value |
|---|---|
| `#2 Sept 2003#`, `#Sept 2, 2003#`, `#2 Sep 2003#` | 2 September 2003 |
| `#2 Janu 2003#`, `#2 Jan. 2003#` | 2 January 2003 |
| `#2 Februar 2003#` | 2 February 2003 |
| `#2 Jan.#`, `#1, 2#` | 2 January of this year |
| `#1-2-2003#` | 2 January 2003 |
| `#2/29#` | **1 February 2029** |
| `#10:30 A#`, `#10:30 P#`, `#10 PM#` | 10:30, 22:30 and 22:00 |
| `#10.30#` | **10:30**, a time |
| `#Tues, Jan 2, 2001#`, `#Thurs, Jan 4, 2001#`, `#Weds, Jan 3, 2001#`, `#Mon, Jan 2, 2001#` | **"Syntax error"** |

- **No date literal starts with a weekday.** The page above listed three as accepted. After `Debug.Print`, VB6 reads `#Tues` as a file
  number, then a list: with `Option Explicit` on, the error there is "Variable not defined", not a bad date.
- **`#2/29#` is a month and a year** when this year has no 29 February.
- **A dot between two numbers makes a time,** as it does for `CDate`.

HexIDE read `#10.30#` as 30 October and `#2 Jan.#` as 1 January 2002. It stopped with "Syntax error" for `Sept`, `Janu`, `Februar`,
`#10:30 A#`, `#10:30 P#` and `#2/29#` ([#7986](https://github.com/hexide-io/HexIDE/issues/7986)).

### Every shortened month, and two numbers that are a month and a year (2026-12-23, #7986, `/make`, native and p-code, SP6)

**The question.** Which shortened month names does a literal take? And when are two numbers a day of this year, and when a year?

**The probe.** One program for each literal, run in 2026. Both builds logged the same.

- **Every shortening of a month's name from three letters up is that month,** in `#2 <month> 2003#`: `Janu`, `Janua`, `Januar`, `Febr`
  to `Februar`, `Marc`, `Apri`, `Augu`, `Augus`, `Sept` to `Septembe`, `Octo` to `Octobe`, `Nove` to `Novembe`, `Dece` to `Decembe`.
  `#2 Octob#` is 2 October of this year, and `#2 Janu 2003 10:30#` keeps its time.
- **`#10.30.15#` is 10:30:15.**

| Two numbers | Value |
|---|---|
| `#1/2#`, `#2/28#`, `#13/1#` | 2 January, 28 February and 13 January of this year |
| `#2/29#`, `#29/2#` | **1 February 2029,** either way round |
| `#2/30#`, `#2/32#` | 1 February 2030, 2032 |
| `#13/29#`, `#2/29/2003#` | "Syntax error" |

**So two numbers are a month and a day of this year when they can be, in either order.** Otherwise one is a month and the other a year.

**Not measured:** `#2/29#` in a leap year.

### No literal takes a weekday (2026-12-23, #7986, `/make`, native and p-code, SP6)

**The question.** The section above refuses a shortened weekday and a wrong one. Is a right one accepted?

**The probe.** `d = <literal>`, with `d As Date`, one program for each. Both builds logged the same.

`#Tue, Jan 2, 2001#`, `#Tuesday, Jan 2, 2001#`, `#Tuesday, January 2, 2001#`, `#Tue Jan 2 2001#`, `#Jan 2, 2001 Tue#` and `#Mon, Jan 1, 2001#`
are all "Syntax error", though each names its day rightly. HexIDE reads them as dates ([#7986](https://github.com/hexide-io/HexIDE/issues/7986)).

### The whole rule, from 615 literals (2026-12-23, #7986, `/make`, native and p-code, SP6)

**The question.** The sections above have a literal here and there. What is the rule behind them?

**The probe.** 615 literals: every month in several lengths and places, times, mixed forms, and 220 made at random. One project held them
all, and the lines VB6 refused were taken out one at a time. The current year was 2026. Both builds logged the same.

A literal is a date, a time, or both with a blank between them, in either order.

**A time** is an hour from 0 to 23, minutes, and seconds if there are any, with `:` or `.` between them. `A`, `P`, `AM` or `PM` may follow, with or
without a blank. An hour alone needs one of those.

| Time | Reads as | Time | Reads as |
|---|---|---|---|
| `#1.5#`, `#10.5.7#` | 01:05, 10:05:07 | `#10:30.15#`, `#10.30:15#` | 10:30:15 |
| `#10P#`, `#10 a#` | 22:00, 10:00 | `#12 A#`, `#12 P#` | 00:00, 12:00 |
| `#13 P#`, `#13:30 PM#` | 13:00, 13:30 | `#24:00#`, `#10.60#`, `#31.12#` | "Syntax error" |

**A date** is two or three fields, with blanks, `/`, `,` or `-` between them. One may be a month: any three letters or more that start its
name, in any case, with or without a dot. VB6 takes the first reading that gives a real date:

| Fields | Tried in this order |
|---|---|
| a month's name and a number | that day this year; the number as a year, on the 1st |
| a month's name and two numbers | day then year; year then day |
| two numbers | month and day this year; day and month this year; month and year, on the 1st; year and month, on the 1st |
| three numbers | month, day, year; year, month, day; day, month, year |

| Date | Reads as | Date | Reads as |
|---|---|---|---|
| `#2 Jan#`, `#2-Feb#` | 2 January 2026, 2 February 2026 | `#Jan 45#`, `#Feb 30#` | 1 January 2045, 1 February 2030 |
| `#2/29#`, `#31 Apr#` | 1 February 2029, 1 April 2031 | `#0/1#`, `#1/0#` | 1 January 2000 |
| `#13/2/3#`, `#32/1/2#` | 3 February 2013, 2 January 2032 | `#13/1/2003#`, `#29/2/2004#` | 13 January 2003, 29 February 2004 |
| `#1/100#`, `#2 Jan 100#` | 1 and 2 January of the year 100 | `#1.2.2003#`, `#2Jan2003#`, `#2 Jan.2003#` | "Syntax error" |

- **A year below 100** is put in the century as `DateSerial` does: 45 is 2045 here, and 99 is 1999.
- **The rule was written from the first 332.** The other 283 agreed with it, the random ones among them.
- **`#2/29#` was run in 2026 only.** In a leap year it should be 29 February, which is reasoned.
