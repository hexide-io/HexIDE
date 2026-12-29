## A Date outside the Date range, and Date arithmetic across its edges (2026-11-30, #5951, SP6)

**The question.** A Date runs from 1 January 100, serial -657434, to 31 December 9999, serial 2958465. `CDate` of a
number outside that is Overflow, error 6 (see verified-findings.md). But a PropertyBag's `Contents` is a Byte array a
program can write, and a Date entry in it is eight bytes of serial, so a bag can carry a Date with any serial at all.
What does VB6 do with one? Does `Contents` refuse it, or `ReadProperty`, or the first thing that reads the Date? And
what does Date arithmetic do when its result leaves the range?

**The obvious guess,** and #5951's: VB6 checks the serial somewhere on the way in, so the safest thing for HexIDE is a
refusal at `Contents` or at `ReadProperty`. **It doesn't.** The bag hands the Date back as a Date, whatever its serial,
and the check comes later: every function that needs the calendar date raises error 5, while everything that needs
only the number uses the serial.

**The probe.** Three Sub Main projects on vb6.exe 6.00.9782 (SP6), under en-GB, each built native and p-code.
- **Runs 1 and 2:** write `#1/1/2000#` into a PropertyBag, find the eight bytes of serial 36526 in `Contents`, overwrite
  them, assign the array to a second bag's `Contents`, and read `"d"` back. The bytes are copied out of a Double with
  `LSet` between two UDTs. The serials are 2958465 and -657434, the range's two ends, as controls; 2958466 and -657435,
  one past each end; 1E+10, -1E+10 and 1E+300; and the bit patterns of a quiet NaN (`7FF8000000000000`) and of +Infinity
  (`7FF0000000000000`). Each read value then goes through one function at a time, under `On Error Resume Next`, logging
  the error number or the result's `VarType` and `CStr`.
- **Run 3:** Date arithmetic across the range's edges, with a Date literal, a Date variable and a Variant holding a
  Date, logging `Err.Number` straight after the statement.

### What the bag does

| Step | Serial outside the range (all six) | NaN | Infinity |
|---|---|---|---|
| `p2.Contents = b` | accepted, error 0 | accepted | accepted |
| `p2.ReadProperty("d")`, with or without a default | accepted, `VarType` 7 (Date) | accepted, 7 | accepted, 7 |
| `CDbl(v)` | the serial: `2958466`, `-657435`, `10000000000`, `1E+300` | `1.#QNAN` | `1.#INF` |

So a bag stores and returns the Date unchecked, both ways. HexIDE's decode already did exactly this.

### What reads the Date

Rows for 2958466 and -657435 (run 2), checked against 2958465 as the in-range control. Run 1 gave the same for
`CStr` and `Year` at all six serials.

| Function on the Date `v` | 2958465 (control) | 2958466, -657435 | Infinity |
|---|---|---|---|
| `CStr(v)`, `"x" & v`, `Format(v)`, `Format(v, "yyyy-mm-dd")`, `FormatDateTime(v)` | text | **error 5** | error 5 |
| `Year`, `Month`, `Day`, `Weekday`, `Hour`, `DatePart("yyyy", v)` | the part | **error 5** | error 5 |
| `DateAdd("d", 0, v)` | the Date | **error 5** | error 5 |
| `IsDate(v)` | True | **True** | True |
| `v = v`; `v < #1/1/2000#` | True; False | True; compares as the serial (False, True) | True; False |
| `CLng(v)` | 2958465 | the serial, `VarType` 3 | error 6 |
| `v * 1` | Double 2958465 | Double, the serial | error 6 |
| `v + 0` | **Date** 2958465 | **Double**, the serial | error 6 |
| `v - 1` | Date 30/12/9999 | 2958466: **Date** 31/12/9999; -657435: **Double** -657436 | error 6 |
| `CDate(v)` | the Date | **native: error 6. p-code: no error** | native: 6. p-code: no error |
| `Int(v)` | Date | no error (see below) | no error |

**Native and p-code differ on `CDate(v)` only.** Natively it is Overflow, as `CDate` of a number is. As p-code it raises
nothing. **HexIDE follows p-code,** per the project's rule.

**Two rows logged nothing, and the reason is reasoned, not checked:** `Int(v)` in both builds, and `CDate(v)` as p-code,
for 2958466, -657435 and Infinity. The logging routine writes an error line if the function raised, and otherwise logs
`CStr(CVar(r))` of its result. With no line at all, the function raised nothing, and the `CStr` of its result raised.
So each returned a Date that is itself out of the range, presumably the same serial; that serial wasn't logged.

### NaN reads as garbage

A NaN serial raises nothing from most of these, and gives values no rule produces:
- **Strings:** `CStr` is `01/01/0 0-6699:0-14:0-8`, and `Format(v)` is `01/01/0000 ?7:?2:?8`.
- **Parts:** `Year` and `DatePart` are 0, `Month` and `Day` 1, `Weekday` 7, and `Hour` -6699.
- **Errors:** `DateAdd` is error 5, and arithmetic and `CLng` are error 6. `CDate` is error 6 native, and returns the
  NaN Date as p-code.

**This is a defect,** VB6 formatting bits it was never meant to see. It isn't a rule to reproduce, under the project's
fidelity principle.

### Date arithmetic across the edges (run 3)

| Expression | VB6, native and p-code |
|---|---|
| `#12/31/9999# + 1`, `#12/31/9999# + 1#`, `#1/1/100# - 1` | error 6 |
| `d + 1` and `d + n`, a Date variable `d` = 31/12/9999 and an Integer variable `n` = 1; `d - 1` with `d` = 1/1/100 | error 6 |
| `#12/31/9999# + #12/31/9999#` | error 6 |
| **`1 + #12/31/9999#`; `1 + d`** | **no error: `VarType` 7, serial 2958466, a Date out of the range** |
| `v + 1`, `1 + v`, `v = v + 1`, a Variant `v` holding 31/12/9999 | **no error: Double 2958466** |
| `v - 1`, `v` holding 1/1/100 | Double -657435 |
| `v + v` | Double 5916930 |
| `v + 0.5` | Date, serial 2958465.5 (still in the range) |
| `d = v + 1`, the Double above assigned to a Date variable | **error 13**, not 6; `d` keeps its value |

So **a Variant's addition becomes a Double once its Date result leaves the range,** where the same sum on a typed Date
is Overflow. And the bag's out-of-range Date follows the Variant rule: `v + 0` above is a Double.

**What resisted explanation:**
- **`1 + d` is a Date out of the range, where `d + 1` is error 6,** in both builds, with a literal and with a variable.
  Addition is commutative, so this looks like a missing range check on one operand order, and no rule here would
  predict it. It's recorded as measured. Reproducing an unrepresentable Date from an ordinary sum isn't VB6's intent,
  so it isn't something to copy.
- **The Double 2958466 assigned to a Date is 13,** where `CDate(2958466#)` is 6 (verified-findings.md). Not explained.
  **Explained on 2026-12-23:** a number out of a Variant is 13 there, and one out of a typed variable or a literal is 6, stored or
  given to `CDate` alike ([the rows](true-in-a-byte-and-a-number-past-the-date-range.md)).

### What HexIDE did on main 8c60ea1ac, before any fix

Measured with the same values through the interpreter's tests:
- **The bag's decode matched VB6,** and so did `CDbl`.
- **Above the range, and at Infinity,** `CStr`, `Year`, `Month` and `Format` threw .NET's `ArgumentOutOfRangeException`,
  which escapes `On Error Resume Next`, where VB6 raises 5.
- **Below the range, -657435,** they returned **wrong values**: `CStr` 31/12/99 and `Year` 99, where VB6 raises 5.
- **NaN:** `CStr` gave 00:00:00 and `Year` 1899.
- **Arithmetic:** the typed rows matched VB6's 6, except `1 + d`, which HexIDE also makes 6. Every Variant row past
  the edge raised 6, where VB6 gives a Double, and `d = v + 1` raised 6, not 13.

#5951 takes the functions; the Variant arithmetic is #5969.

## What the Locals and Watches windows show for one (2026-12-22, #7555, IDE, SP6)

**The question.** A PropertyBag can hand a program a Date with any serial. What do the Locals window and a watch show for
one that is outside the range?

**The probe:**
- **The IDE:** VB6.EXE 6.00.9782 (SP6), in a logged-on console session under en-GB.
- **The program:** a Standard EXE that starts from `Sub Main`. It makes eight Dates with the bag of runs 1 and 2 above.
  Each is held in a Variant (`v…`) and then assigned to a Date variable (`d…`), and the program reaches `Stop`.
- **What was read:** each window's rows, copied with Ctrl+C and checked against a screenshot. The program also logged
  each value's `CStr` and `CDbl` before the `Stop`.

| Serial | `CStr` | Locals | Watches |
|---|---|---|---|
| 36527 | `02/01/2000` | `#02/01/2000#` | `02/01/2000` |
| 2958465 | `31/12/9999` | `#31/12/9999#` | `31/12/9999` |
| -657434 | `01/01/100` | `#01/01/100#` | `01/01/100` |
| **2958466** | error 5 | **`##`** | **nothing** |
| **-657435** | error 5 | **`##`** | **nothing** |
| **1E+300** | error 5 | **`##`** | **nothing** |
| **+Infinity** | error 5 | **`##`** | **nothing,** but see below |
| a quiet NaN | `01/01/0 0-6699:0-14:0-8` | `#01/01/0 0-6699:0-14:0-8#` | `01/01/0 0-6699:0-14:0-8` |

- **The Type column** read `Variant/Date` for the Variants and `Date` for the Date variables, in both windows.
- **A Variant and a Date variable read alike** in every row except +Infinity's in Watches.
- **Assigning any of the eight to a Date variable raised nothing.** The errors 5 above are `CStr`'s.

**Readings:**
- **Both windows show `CStr`'s text.** Locals puts `#` round it and Watches doesn't. That fits all eight rows, NaN's
  garbage and the unpadded year 100 included. Where `CStr` raises 5 there is no text, so Locals shows the two `#` alone
  and Watches shows an empty cell. Neither shows an error, a serial or the range's nearest date.
- **It isn't the form a date is written in in source.** 2 January 2000 is `#1/2/2000#` there, and Locals reads
  `#02/01/2000#`.

**Only en-GB was run,** so what the windows show under another regional format is not measured. That they follow it is
reasoned, from the text being `CStr`'s and `CStr`
[following the user's settings](a-running-programs-locale-is-the-users-regional-settings.md).

**What was overturned:** every guess written down before the run for an out-of-range Date. They were the bare serial,
`<Invalid procedure call or argument>` and `<Overflow>`.

**What resisted explanation:** the Date variable holding +Infinity, in Watches.
- With 16 watches added, and that one added last, it read **`<Overflow>` with the Type `Integer`.** That came back in a
  second run.
- With four watches, and that one added first, it read as its neighbours do: nothing, with the Type `Date`.
- The Variant holding the same value read as nothing in all three runs.
- Whether the count, the order or something else decides it wasn't tested. It isn't a rule to copy.

**In HexIDE** (read from the code, not run): Locals and Watches show the serial, as `#2958466#`, and Locals shows a Date
in the range as `#2000-01-02 00:00:00#` (#7555, D9 in `docs/debugger-vb6-divergences.md`). NaN's text is a defect, as
above, and not something to copy.

**Not measured:** a Date with a time of day, or the zero date, in either window; a Date inside a Type or an array.

## DatePart with a name that doesn't exist (2026-12-27, `/make`, p-code, SP6)

`DatePart(n, v)` with both in a Variant. The error, or what comes back:

| `v` | `"dd"`, `"x"`, `""`, `" yyyy "` | `"yyyy"`, `"Yyyy"`, `"YYYY"` |
|---|---|---|
| `2958466`, `-700000`, `1E+20` | 5 | 13 |
| `"abc"`, `""`, `CVErr(5)` | 5 | 13 |
| `Nothing` | 5 | 91 |
| `Empty` | 5 | 1899 |
| 2 January 2000 | 5 | 2000 |
| `Null` | Null | Null |

`-700000` was asked with `"dd"`, `"x"`, `""` and `"Yyyy"` only. `DatePart(Null, 2958466)` is 94, and a first day of the week that's a text, `"x"`, is 13 whatever the name.

- **The name comes first, but for a Null date.** `DateAdd` and `DateDiff` do it the other way round: `DateAdd("dd", 1, 2958466)` and `DateDiff("dd", "abc", 1)` are 13.
- **Blanks around the name make it another one.** HexIDE reads `" yyyy "` as `"yyyy"`. It also raises 91 for `Nothing` with any name, since it asks an object for its value first.
