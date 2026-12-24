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
