## The library's `$` forms (2026-10-15, #742, #1071)

**The question.** "A type character on a name the program also declares" settled how `Left$` is looked up, and
which library names refuse or ignore a `$`. Two questions remained: which library functions *have* a `$` form, and
what the `$` changes on them. A `Variant` that receives the result reads `String` either way, so the type can't tell
the two forms apart. A Null can.

**The probe.** [The scripted harness](README.md#the-scripted-harness--scriptsvb6-oracleps1), VB6.EXE 6.00.8176 (the original release) in the
oracle guest, one `/make` of 69 expressions under `Option Explicit`. Each function was called three times:
- **the `$` form** with an ordinary argument;
- **the plain form** with a Null;
- **the `$` form** with a Null.

It built first time, so every one of the 23 has a `$` form.

| Function | `F$(ordinary)` | `F(Null)` | `F$(Null)` |
|---|---|---|---|
| `Chr`, `ChrB`, `ChrW` | `Chr$(65)`: `A` | ERR 94 | ERR 94 |
| `Format` | `Format$(1.5)`: `1.5` | `""`, String | `""`, String |
| `Hex`, `Oct` | `Hex$(255)`: `FF`, `Oct$(8)`: `10` | Null | ERR 94 |
| `LCase`, `UCase` | `LCase$("A")`: `a` | Null | ERR 94 |
| `Left`, `LeftB`, `Right`, `RightB` | `Left$("abc", 1)`: `a`, `LeftB$("abc", 2)`: `a` | Null | ERR 94 |
| `Mid`, `MidB` | `Mid$("abc", 2)`: `bc`, `MidB$("abc", 3)`: `bc` | Null | ERR 94 |
| `LTrim`, `RTrim`, `Trim` | `Trim$(" a ")`: `a` | Null | ERR 94 |
| `Str` | `Str$(5)`: ` 5` | Null | ERR 94 |
| `String` | `String$(3, "x")`: `xxx` | `String(3, Null)`: Null | ERR 94 |
| `Space` | `Space$(2)`: two spaces | ERR 94 | ERR 94 |
| `Environ` | `Environ$("OS")`: `Windows_NT` | ERR 94 | ERR 94 |
| `Error` | `Error$(11)`: `Division by zero` | ERR 94 | ERR 94 |
| `CurDir` | `CurDir$("C")`: the current folder | ERR 13 | ERR 13 |

`ChrB$(65)` came back as one byte the harness's text file couldn't render, which is what a single-byte string
there should do.

**The rule, with no exception in these rows.** `F$(...)` answers as `F(...)` does, with the result made a String:
- **Where the plain form passes a Null through,** the `$` form raises 94. That is CStr's error on a Null, and it is
  the only difference the rows show.
- **Where the plain form already raises on a Null** (`Chr`, `Space`, `Environ`, `Error`, `CurDir`), the `$` form
  raises the same error.
- **Where the plain form turns a Null into a String** (`Format`), the `$` form does the same.

Not probed: `Command$`, `Date$`, `Time$`, `Dir$`, `Input$` and `InputB$`. HexIDE refuses those, along with any other
`$` on a library name these rows don't cover, naming #742.

**In HexIDE (#1071).** A call written with a `$` is looked up without it, as the earlier entry measured:
- **a user Function** answers it if it is declared `As String`, and any other type is the compile error (TU_01,
  TV_01);
- **on the library,** the 23 here answer as the rule says, the six of the earlier entry are its compile error, and the
  nine it ignores answer as their plain form;
- **any other `$`** stops the run naming #742: on an unmeasured library name, an array, a control array or a member of
  the form.

## `Date$`, `Time$` and other names with a type character and no brackets (2026-12-23, #8138, `/make`, native and p-code, SP6)

**The question.** What do `Date$` and `Time$` give, do the regional settings change it, and which other functions take a type character bare?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-23 (hexide-int). The two builds logged the same lines. The user's short date and time formats were changed with `SetLocaleInfo` between passes, and put back.

**`Date$` is always a String, mm-dd-yyyy, and `Time$` always a String, 24-hour hh:mm:ss.** That held for all four settings:

| Short date and time format | `#1/2/2026 1:02:03 PM# & ""` | `Date$` | `Time$` |
|---|---|---|---|
| dd/MM/yyyy, HH:mm:ss | 02/01/2026 13:02:03 | mm-dd-yyyy | hh:mm:ss |
| M/d/yyyy, h:mm:ss tt | 1/2/2026 1:02:03 PM | the same | the same |
| dd.MM.yyyy, HH.mm.ss | 02.01.2026 13.02.03 | the same | the same |
| yy-M-d, H:mm | 26-1-2 13:02:03 | the same | the same |

- **`VBA.Date$`, `VBA.DateTime.Date$` and `Date$()`** are the same String, and so with `Time$`.
- **They work inside a call:** `Len(Date$)` is 10, `Len(Time$)` 8, and `Left$(Time$, 5)` the hours and minutes.

**Others, each in a project of its own,** as the whole right-hand side of an assignment to a Variant:

| Written | Result |
|---|---|
| `Timer!` | a Single |
| `Rnd!`, `Rnd!(1)` | a Single |
| `FreeFile%` | an Integer |
| `Error$`, with no error | a String, "" |
| `Error$(5)` | "Invalid procedure call or argument" |
| `Now$`, `VBA.Now$`, `Now#`, `Timer$`, `Timer#`, `Rnd#` | compile error "Type-declaration character does not match declared data type" |
| `Date#` | compile error "Variable not defined" |

**Not settled:** one line that joined several of these with `&` after `Lg "..."` was refused with "Variable required - can't assign to this expression". Split into single statements it compiled, and which part was refused wasn't isolated.
