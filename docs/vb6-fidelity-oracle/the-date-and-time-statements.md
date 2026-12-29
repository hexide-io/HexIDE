## The `Date` and `Time` statements (2026-11-18, #4681, SP6)

**The rig:**
- **Build:** vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, `/make` native and p-code in session 0 of the oracle guest. Native code and p-code gave identical answers in every row.
- **Two runs of each build:**
  - **Elevated:** started directly, as the session-0 process is, holding the right to set the clock.
  - **A basic-user token:** started with `runas /trustlevel:0x20000`, which removes administrator rights and, with them, the right to set the clock. That's the token an IDE run by an ordinary user has.
- **The guest was a shared machine,** so the program only ever assigned today's date or the time just read. A value that succeeded moved the clock by under a second at most.

| Statement | Elevated | Basic-user token |
|---|---|---|
| `Date = d`, `d` a Date holding today | ok | **70** Permission denied |
| `Date = CStr(d)` | ok | **70** |
| `Date = Now`, today with a time part | ok | **70** |
| `Date = v`, a Variant holding today | ok | **70** |
| `Date = CDbl(d)`, today's serial number | **13** Type mismatch | **13** |
| `Date = "garbage"` | **13** | **13** |
| `Date = ""` | **13** | **13** |
| `Date = Null` | **13** | **13** |
| `Date = o`, an Object holding Nothing | **91** | **91** |
| `Date = v`, a Variant holding `Array(1)` | **13** | **13** |
| `Time = t`, a Date read from `Time` | ok | **70** |
| `Time = CStr(Time)` | ok | **70** |
| `Time = Now`, today's date part | ok | **70** |
| `Time = CDbl(Time)` | **13** | **13** |
| `Time = "garbage"`, `Time = ""`, `Time = Null` | **13** each | **13** each |
| `Time = o`, Nothing | **91** | **91** |
| `Date$ = Format$(Date, "mm-dd-yyyy")` | compiles; ok | **70**, p-code (the native build wasn't run under this token) |
| `Time$ = Format$(Time, "hh:nn:ss")` | compiles; ok | **70**, p-code (the native build wasn't run under this token) |

- **The value is converted first, and the privilege checked after.** A value that won't convert raises 13 or 91 under
  either token. One that converts raises 70 when the process can't set the clock.
- **A number is not accepted,** not even today's serial number as a Double. Neither is Null: 13, not 94.
- **`Date$ =` and `Time$ =` are statements too,** and behave as `Date =` and `Time =` do.
- **Not measured, by design:**
  - an assignment that would change the clock, such as yesterday, a date out of the clock's range, or a time with a non-zero date part to a different day;
  - whether `Date = Now` ignores `Now`'s time part. The elevated run left the date unchanged, as it must have whichever way it works.

### The other value types, an object, and the date range (2026-11-18, #4733)

**The rig:**
- **Build and run:** vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, `/make` native and p-code in session 0 of the oracle guest.
- **No clock privilege:** the exe ran as Basic User through `runas /trustlevel:0x20000`, so it held no right to set the clock.
- **The guard:** the program first ran `Date = Date`, and stopped unless that raised 70. It raised 70, and the guest's date was the same after the run.
- **The rows:** each statement ran under `On Error Resume Next`, logging the error. Native code and p-code agreed in every row.
- **`c`:** a `New Class1`, whose default member (`VB_UserMemId = 0`) is a Function returning `Date`.

| Statement | VB6 |
|---|---|
| `Date = CInt(5)`, `CLng(5)`, `CByte(5)`, `CSng(5)` | **13** |
| `Date = n`, `n` a Long holding today's serial; `CCur(n)`; `CDec(n)` | **13** |
| `Date = -1`, an Integer | **13** |
| `Date = True`, `Date = Empty`, `Date = CVErr(5)` | **13** each |
| `Date = c` | **70**: the default member is read, and gives a Date |
| `Date = o`, `o As Object` holding `c` | **70** |
| `Date = "12/31/9999"`, `"1/1/100"`, `"1/1/99"` | 70: these convert |
| `Date = CDate(-1)`, 1899-12-29 | 70 |
| `Date = "1/1/10000"`, out of range | **13** |
| `Time = CInt(0)`, `CSng(0.5)`, `CCur(0.5)`, `True`, `Empty`, `CVErr(5)` | **13** each |
| `Time = c` | 70 |
| `Time = "25:00"` | **13** |

- **Only a Date or a String converts,** and an object only through a default member that gives one. Every numeric type raises 13, as the Double above does, and so do Boolean, Empty and an Error value. They raise it before the privilege is checked.
- **A String must name a date in VB6's range,** 1/1/100 to 12/31/9999. Outside it, 13.
- **The obvious guess was that `Date = 5` converts as `CDate(5)` does,** to 1900-01-04. It doesn't: the statement takes no number.

**Not measured:** an object with no default member, and one whose default member gives something other than a Date or a String.

### An object's default member, a control, and the value types left (2026-12-22, #7557, SP6)

**The question.** The section above measured the scalar types and an object whose default returns a Date or a String.
What do `Date = x` and `Time = x` do with the rest: no default member, a default returning any other type, a control,
and the value types not yet tried?

**The probe.**
- **Each row** ran `Date = x`, and in a second pass `Time = x`, alone under `On Error Resume Next`, logging
  `Err.Number`.
- **The classes:** a default member `Value` (`VB_UserMemId = 0`) returning the value named.
- **The run:** hexide-docs wrote the project. hexide-frm built it with `/make` as native code and as p-code, and ran it
  **unelevated** on the Win10 guest's console. So a value VB6 accepts ends in 70, "Permission denied", and the guest's
  clock didn't change. The two builds wrote the same lines.

`Date = x` and `Time = x` gave the same number in every row:

| `x` | Error |
|---|---|
| an object whose default returns a Date, or the String `"2026-12-22"` | 70, accepted |
| `Form1.Text1`, holding `2026-12-22`, early-bound or through `As Object` | 70, accepted |
| an object with no default member | 438 |
| an object whose default returns Integer 5, Double 45000.5, Boolean True, Empty or Null | 13 |
| an object whose default returns another object, whose own default returns a Date | 13 |
| Nothing, in an `Object` variable | 91 |
| a Byte 200, a Currency 45000, `CDec(45000)` | 13 |
| `CVErr(5)`, `Array(1)` or an Integer array, in a Variant | 13 |

**What it shows.**
- **Only a Date or a String reaches the clock,** read through one default member. Every numeric type is 13, a Byte
  included, as the scalar types were above.
- **A default is followed one level only.** A default that returns an object is 13, even when that object's own default
  is a Date.
- **A control is read through its default,** a TextBox's `Text`.

### More controls, a form, Missing, odd-byte Strings, a Type, and VT codes VB6 never makes (2026-12-22, #7696, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. As above, the EXE can't set the clock, so **70 means VB6 accepted the value** and reached
the clock. Each captioned control's caption, or its text, was a date. `Date = x` and `Time = x` gave the same result
in every row.

| The right-hand side | Result |
|---|---|
| a Label, a ComboBox, a Frame, a DTPicker, a MonthView | 70, accepted |
| a ListBox, CheckBox, OptionButton, CommandButton, HScrollBar, PictureBox, Timer, Image, UpDown | 13 |
| `Form1`, a Collection | 450 |
| an omitted Optional Variant (Missing) | 13 |
| a String of 3 bytes | 13 |
| a date String with one odd byte after it, 21 bytes | 70, accepted |
| a Variant whose type code was patched to VT_I1, VT_UI2, VT_UI4, VT_I8, VT_UI8, VT_INT or VT_UINT, holding 5 | 13 |
| a user-defined Type | compile error: "Only user-defined types defined in public object modules can be coerced to or from a variant or passed to late-bound functions" |

The controls were read through an `Object` variable. A Label, DTPicker, Timer, PictureBox and CheckBox were also
written early-bound, as `Date = Form1.Label1`, with the same results.

**A CheckBox, an OptionButton and a CommandButton held a date in their Caption,** and were refused: their default is
`Value`, not the Caption.

### The file lists, a VScrollBar, and default members that are a Sub or take an argument (2026-12-22, #7696, SP6)

**The probe.** Run on the Win10 guest's console on 2026-12-22 (hexide-docs), as native code, as p-code and in the VB6
IDE. The EXEs ran unelevated, so **70 means VB6 accepted the value** and Windows refused to set the clock. `Date = x`
and `Time = x` gave the same, early-bound and through an `Object`.

| The right-hand side | Result |
|---|---|
| a DriveListBox, a DirListBox, a FileListBox, a VScrollBar | 13 |
| an object whose default member is a **Sub** | the Sub **runs**, then 13 |
| one whose default `Property Get` needs an argument | **449** |
| one whose default takes an Optional argument, and returns a Date | 70, accepted |

The Sub compiled early-bound too: VB6 didn't refuse a default member that returns nothing.

### Every intrinsic control, and a default member's kind (2026-12-23, #7696, `/make`, native and p-code, SP6)

**`Date =` and `Time =` a control, by name and through an `Object`:** 13 for all sixteen tried, each as a form makes it: `HScroll1`, `VScroll1`, `List1`, `Option1`, `Command1`, `Frame1`, `Combo1`, `Image1`, `Drive1`, `Dir1`, `File1`, `Picture1`, `Check1`, `Timer1`, `Shape1`, `Line1`
(hexide-docs, on the Win10 guest).

**A class's default member,** the same for both statements and both bindings:

| The default member | Result |
|---|---|
| a Sub with no arguments, or with one Optional | the Sub runs once, then 13 |
| a Sub or a Function with a required argument | 449, and it doesn't run |
| a Function returning a Date, with one Optional argument | it runs with the default, then 70, unelevated |

### `Date$ =` and `Time$ =` read text by a rule of their own (2026-12-25, #8790, `/make`, native and p-code, SP6)

**The question,** from hexide-int: the sections above give the `$` forms only a good date. What do they raise for other values, and which text do they take?

**The probe.** VB6 SP6 `/make`, each EXE run unelevated on the Win10 guest's console on 2026-12-25 (hexide-vb6), under en-GB, each row alone under `On Error Resume Next`. 712 rows: 65 values and 113 texts, given to `Date$`,
`Time$`, `Date` and `Time`. The two builds logged the same. **70, "Permission denied", means the value was taken:** the program had no right to set the clock, and the clock didn't move.

| Value | `Date$ =` | `Time$ =` | `Date =` and `Time =` |
|---|---|---|---|
| Null, and an object whose default is Null | **94** | **94** | 13 |
| Empty, `""`, `True`, `False`, `-1`, `CSng(0.5)`, `CDbl(Date)`, `"garbage"` | **5** | **5** | 13 |
| `Now` | 5 | 5 | 70 |
| 5 as an Integer, Long, Byte, Currency, Decimal or text; `0` | 5 | **70: an hour** | 13 |
| `Date`, a Variant holding it, `CStr(Date)`, an object whose default is a Date | 70 | 5 | 70 |
| `CVErr(5)`, `Array(1)` in a Variant | 13 | 13 | 13 |
| an Integer array | compile error "Type mismatch" | the same | 13 |
| `Nothing` written out | compile error "Invalid use of object" | the same | 91 |
| an Object or a Variant that is Nothing | 91 | 91 | 91 |
| an object with no default member | 438 | 438 | 438 |
| an object whose default is Nothing | 91 | 91 | 13 |

**The `$` forms make a String of the value first, and then read the text.** (discriminating: Null, 94, which is what a String raises for it; rules out reading the value as a date, 13)

**The text `Date$ =` takes** (scope: 58 texts): three numbers with the same separator twice, `-` or `/`. One or two digits, one or two, and one to four. Spaces only around the whole.

- **Taken:** `12-22-2026`, `12/22/2026`, ` 12-22-2026`, `1/1/0`, `1/1/99`, `1/1/1752`, `1/1/9999`, `13/1/2026`, `99-99-9999`, `0/0/0`, `2/30/2026`. The numbers themselves aren't looked at before the right to set the clock is.
- **Error 5:** `12/22-2026`, `12.22.2026`, `12 22 2026`, `2026-12-22`, `1/1`, `1/1/02026`, `1/1/10000`, `100/1/2026`, `12- 22-2026`, `22-Dec-2026`, `1/1/2026 1:00`, `12222026`.

**The text `Time$ =` takes** (scope: 55 texts): `h`, `h:m` or `h:m:s`, each of one or two digits, 0 to 23 and 0 to 59. Spaces only around the whole.

- **Taken:** `0`, `5`, `05`, `23`, `5:5`, `5:05`, `5:5:5`, `23:59:59`, ` 5:05`.
- **Error 5:** `24`, `005`, `24:00`, `23:60`, `23:59:60`, `5:`, `:30`, `1:001`, `1:2:3:4`, `12:30:15.5`, `12.30`, `12-30`, `5: 05`, `12:30 PM`, `10:00:00 PM`, `1a`. The range is checked at once, where `Date$` leaves it.
- `Date` and `Time` take `12:30 PM`, `22-Dec-2026` and `2026-12-22`, which the `$` forms refuse.

**Not measured:** what a program that may set the clock gets for `99-99-9999`; other regional settings.
