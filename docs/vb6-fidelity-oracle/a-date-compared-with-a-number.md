### A Date compared with a number, a Boolean or Empty, and Null beside anything (2026-12-23, #7912, `/make`, native and p-code, SP6)

**Asked because** HexIDE raised 13 for `If d = 0 Then`, with `d` a Date. One pair had been measured, a Date beside a Double.

**The probe.** Three standard modules, VB6 SP6 `/make`, as native code and as p-code, built and run on a Win10 guest under
en-GB on 2026-12-23 (hexide-int). Each row runs in a Sub of its own under `On Error Resume Next`, sets its variables, and logs
the result or the error's number. The two builds logged the same for every row below. `dt` is a `Date` and `vt` a Variant
holding one. The others go the same way: `i` Integer, `g` Long, `b` Byte, `f` Single, `d` Double, `c` Currency, `o` Boolean and
`s` String, and `vi`, `vf`, `vd`, `vc`, `vo` and `vs` are Variants holding the same. `vm` holds a Decimal, `ve` Empty and `vn` Null.

**The answer: a Date compares by its serial.** So `d = 0` is True for a Date never set, and `d > 36526` for one after 1 January
2000. What the serial is compared **as** depends on both sides:

| Beside | Both typed | Either in a Variant |
|---|---|---|
| Byte, Integer, Long, Double | Double | Double |
| **Single** | **Double** | **Single** |
| **Currency** | **Double** | **Currency** |
| Decimal | (only a Variant holds one) | Decimal |
| Boolean | True is -1 | True is -1 |
| Empty | (only a Variant holds one) | 0 |

**The obvious guess was that a Date compares as a Double does, and it's wrong for two typed variables.** A Double beside a Single
is compared as a Single, typed or not, so `d = f` is True with both given 46378.3. A typed Date beside a typed Single isn't: `dt = f` is False.
Put either in a Variant and it's True.

### Every operator beside every kind

`i` is 7, `c` 2.5, `vm` 1.5, `o` True, `s` and `vs` "True", and `dt` 22 December 2026, serial 46378. Each cell is `=`, `<` and `>=`,
T or F; Null and 13 stand for all three.

| left \ right | `dt` | `vt` | `o` | `vo` | `i` | `vi` | `vm` | `vn` | `ve` | `"7"` | `s` | `vs` | `#1/1/2000#` | `True` |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `dt` | T F T | T F T | F F T | F F T | F F T | F F T | F F T | Null | F F T | F F T | 13 | F T F | F F T | F F T |
| `vt` | T F T | T F T | F F T | F F T | F F T | F F T | F F T | Null | F F T | F T F | F T F | F T F | F F T | F F T |
| `o` | F T F | F T F | T F T | T F T | F T F | F T F | F T F | Null | F T F | T F T | T F T | T F T | F T F | T F T |
| `vo` | F T F | F T F | T F T | T F T | F T F | F T F | F T F | Null | F T F | F F T | T F T | F T F | F T F | T F T |
| `i` | F T F | F T F | F F T | F F T | T F T | T F T | F F T | Null | F F T | T F T | 13 | F T F | F T F | F F T |
| `vi` | F T F | F T F | F F T | F F T | T F T | T F T | F F T | Null | F F T | T F T | F T F | F T F | F T F | F F T |
| `vm` | F T F | F T F | F F T | F F T | F T F | F T F | T F T | Null | F F T | F T F | F T F | F T F | F T F | F F T |
| `vn` | Null | Null | Null | Null | Null | Null | Null | Null | Null | Null | Null | Null | Null | Null |
| `ve` | F T F | F T F | F F T | F F T | F T F | F T F | F T F | Null | T F T | F T F | F T F | F T F | F T F | F F T |
| `c` | F T F | F T F | F F T | F F T | F T F | F T F | F F T | Null | F F T | F T F | 13 | F T F | F T F | F F T |

- **Null beside anything is Null,** for every operator, a String and Empty included.
- **Two Empty values are equal.**
- **Beside a String** the older page's rules hold ([a String compared with a number](a-string-compared-with-a-number.md)): a typed
  String that doesn't read as a Date is 13 beside a typed Date, and a Variant one is above it.
- From the same night's grid: a Date beside an Error value or an array is 13.

### Pairs that are equal in one type and not in another

46378.3 and 0.1 have no exact Single. 2.12345678 is 2.1235 as a Currency. All six operators were tried, both ways round, and
agree with the verdict given. The rows with a Double instead of the Date show how that differs.

| Set first | Compared | The left is |
|---|---|---|
| `dt = 46378.3: f = 46378.3` | `dt` with `f` | less |
| `vt = CDate(46378.3): vf = CSng(46378.3)` | `vt` with `vf` | **equal** |
| `dt = 46378.3: vf = CSng(46378.3)` | `dt` with `vf` | **equal** |
| `vt = CDate(46378.3): f = 46378.3` | `vt` with `f` | **equal** |
| `d = 46378.3: f = 46378.3` | `d` with `f` | **equal** |
| `vd = CDbl(46378.3): vf = CSng(46378.3)` | `vd` with `vf` | **equal** |
| `dt = 0.1: f = 0.1` | `dt` with `f` | less |
| `vt = CDate(0.1): vf = CSng(0.1)` | `vt` with `vf` | **equal** |
| `dt = 0.1: vf = CSng(0.1)` | `dt` with `vf` | **equal** |
| `vt = CDate(0.1): f = 0.1` | `vt` with `f` | **equal** |
| `d = 0.1: f = 0.1` | `d` with `f` | **equal** |
| `vd = CDbl(0.1): vf = CSng(0.1)` | `vd` with `vf` | **equal** |
| `dt = 16777217: f = 16777217` | `dt` with `f` | 6, on the assignment |
| `vt = CDate(16777217): vf = CSng(16777217)` | `vt` with `vf` | 6, on the assignment |
| `dt = 16777217: vf = CSng(16777217)` | `dt` with `vf` | 6, on the assignment |
| `vt = CDate(16777217): f = 16777217` | `vt` with `f` | 6, on the assignment |
| `d = 16777217: f = 16777217` | `d` with `f` | **equal** |
| `vd = CDbl(16777217): vf = CSng(16777217)` | `vd` with `vf` | **equal** |
| `dt = 1.0000001: f = 1` | `dt` with `f` | greater |
| `vt = CDate(1.0000001): vf = CSng(1)` | `vt` with `vf` | greater |
| `dt = 1.0000001: vf = CSng(1)` | `dt` with `vf` | greater |
| `vt = CDate(1.0000001): f = 1` | `vt` with `f` | greater |
| `d = 1.0000001: f = 1` | `d` with `f` | greater |
| `vd = CDbl(1.0000001): vf = CSng(1)` | `vd` with `vf` | greater |
| `dt = -1.3: f = -1.3` | `dt` with `f` | less |
| `vt = CDate(-1.3): vf = CSng(-1.3)` | `vt` with `vf` | **equal** |
| `dt = -1.3: vf = CSng(-1.3)` | `dt` with `vf` | **equal** |
| `vt = CDate(-1.3): f = -1.3` | `vt` with `f` | **equal** |
| `d = -1.3: f = -1.3` | `d` with `f` | **equal** |
| `vd = CDbl(-1.3): vf = CSng(-1.3)` | `vd` with `vf` | **equal** |
| `dt = 2.12345678: c = 2.1235` | `dt` with `c` | less |
| `vt = CDate(2.12345678): vc = CCur(2.1235)` | `vt` with `vc` | **equal** |
| `dt = 2.12345678: vc = CCur(2.1235)` | `dt` with `vc` | **equal** |
| `vt = CDate(2.12345678): c = 2.1235` | `vt` with `c` | **equal** |
| `d = 2.12345678: c = 2.1235` | `d` with `c` | **equal** |
| `dt = 2.12349: c = 2.1234` | `dt` with `c` | greater |
| `vt = CDate(2.12349): vc = CCur(2.1234)` | `vt` with `vc` | greater |
| `dt = 2.12349: vc = CCur(2.1234)` | `dt` with `vc` | greater |
| `vt = CDate(2.12349): c = 2.1234` | `vt` with `c` | greater |
| `d = 2.12349: c = 2.1234` | `d` with `c` | greater |
| `dt = 0.00001: c = 0` | `dt` with `c` | greater |
| `vt = CDate(0.00001): vc = CCur(0)` | `vt` with `vc` | **equal** |
| `dt = 0.00001: vc = CCur(0)` | `dt` with `vc` | **equal** |
| `vt = CDate(0.00001): c = 0` | `vt` with `c` | **equal** |
| `d = 0.00001: c = 0` | `d` with `c` | **equal** |
| `dt = 46378.33333: c = 46378.3333` | `dt` with `c` | greater |
| `vt = CDate(46378.33333): vc = CCur(46378.3333)` | `vt` with `vc` | **equal** |
| `dt = 46378.33333: vc = CCur(46378.3333)` | `dt` with `vc` | **equal** |
| `vt = CDate(46378.33333): c = 46378.3333` | `vt` with `c` | **equal** |
| `d = 46378.33333: c = 46378.3333` | `d` with `c` | **equal** |
| `dt = 1 / 3: vm = CDec("0.333333333333333")` | `dt` with `vm` | **equal** |
| `vt = CDate(1 / 3): vm = CDec("0.333333333333333")` | `vt` with `vm` | **equal** |
| `d = 1 / 3: vm = CDec("0.333333333333333")` | `d` with `vm` | **equal** |
| `dt = 1 / 3: vm = CDec("0.3333333333333333333")` | `dt` with `vm` | less |
| `vt = CDate(1 / 3): vm = CDec("0.3333333333333333333")` | `vt` with `vm` | less |
| `d = 1 / 3: vm = CDec("0.3333333333333333333")` | `d` with `vm` | less |
| `dt = 0.1: vm = CDec("0.1")` | `dt` with `vm` | **equal** |
| `vt = CDate(0.1): vm = CDec("0.1")` | `vt` with `vm` | **equal** |
| `d = 0.1: vm = CDec("0.1")` | `d` with `vm` | **equal** |
| `dt = 0.1: vm = CDec("0.1000000000000000055")` | `dt` with `vm` | less |
| `vt = CDate(0.1): vm = CDec("0.1000000000000000055")` | `vt` with `vm` | less |
| `d = 0.1: vm = CDec("0.1000000000000000055")` | `d` with `vm` | less |
| `dt = 46378.3: vm = CDec("46378.3")` | `dt` with `vm` | **equal** |
| `vt = CDate(46378.3): vm = CDec("46378.3")` | `vt` with `vm` | **equal** |
| `d = 46378.3: vm = CDec("46378.3")` | `d` with `vm` | **equal** |
| `dt = 1 / 3: d = 1 / 3` | `dt` with `d` | **equal** |
| `vt = CDate(1 / 3): vd = 1 / 3` | `vt` with `vd` | **equal** |
| `dt = 1 / 3: vt = CDate(1 / 3)` | `dt` with `vt` | **equal** |
| `dt = 37623.25: d = 37623.25` | `dt` with `d` | **equal** |
| `vt = CDate(37623.25): vd = 37623.25` | `vt` with `vd` | **equal** |
| `dt = 37623.25: vt = CDate(37623.25)` | `dt` with `vt` | **equal** |
| `dt = 1.0000001: d = 1` | `dt` with `d` | greater |
| `vt = CDate(1.0000001): vd = 1` | `vt` with `vd` | greater |
| `dt = 1.0000001: vt = CDate(1)` | `dt` with `vt` | greater |
| `dt = 46378.3: d = 46378.30000001` | `dt` with `d` | less |
| `vt = CDate(46378.3): vd = 46378.30000001` | `vt` with `vd` | less |
| `dt = 46378.3: vt = CDate(46378.30000001)` | `dt` with `vt` | less |
| `dt = 0.00000001: d = 0` | `dt` with `d` | greater |
| `vt = CDate(0.00000001): vd = 0` | `vt` with `vd` | greater |
| `dt = 0.00000001: vt = CDate(0)` | `dt` with `vt` | greater |

### Beside whole numbers, Booleans and Empty

504 more rows gave `dt` or a Variant Date the serials 0.5, -0.5, 0.00001, 7, -1, -1.25, 200, 46378.5 and 0, and compared each by
`=` and `<` with `i`, `vi`, `g`, `b`, `o`, `vo`, `ve`, `0`, `0&`, `-1`, `7`, `True`, `False` and `Empty`. **Every one is the plain comparison of
the two numbers** (checked by script), and nothing rounds: 0.5 is above 0 and 0.00001 isn't 0. Also True: `#1/2/2003 6:00:00 AM# = 37623.25`,
`#1/2/2003# = 37623`, `#1/2/2003# > 36526`, `Now > 1`, `dt = CDbl(dt)` and `DateSerial(1899, 12, 30) = 0`. `(dt - 0) = 0` is False with `dt` 46378.

### What counts as typed

Each was compared with a Single given the same number, so True means compared as a Single and False as a Double.

- **Typed (False):** `dt = f`, `f = dt`, `(dt) = f`, `f = (dt)`, `(dt + 0) = f`, `f = (dt + 0)`, `(0 + dt) = f`, `f = (0 + dt)`, `-(-dt) = f`, `f = -(-dt)`, `Abs(dt) = f`, `f = Abs(dt)`, `CDate(dt) = f`, `f = CDate(dt)`, `FnD(dt) = f`, `f = FnD(dt)`, `ud.D = f`, `f = ud.D`, `ad(1) = f`, `f = ad(1)`, `CDate(vt) = f`, `f = CDate(vt)`, `CDate(46378.3) = f`, `f = CDate(46378.3)`, `dt = (f)`, `dt = (f + 0)`, `dt = (f * 1)`, `dt = Abs(f)`, `dt = CSng(f)`, `dt = CSng(46378.3)`, `dt = FnS(f)`, `dt = us.F`, `dt = af(1)`, `dt = -(-f)`, `dt = 46378.3!`.
- **A Variant's (True):** `CVDate(dt) = f`, `f = CVDate(dt)`, `CVar(dt) = f`, `f = CVar(dt)`, `DateAdd("d", 0, dt) = f`, `f = DateAdd("d", 0, dt)`, `FnV(dt) = f`, `f = FnV(dt)`, `IIf(True, dt, 0) = f`, `f = IIf(True, dt, 0)`, `(vt + 0) = f`, `f = (vt + 0)`, `vt = f`, `f = vt`, `Choose(1, dt) = f`, `f = Choose(1, dt)`, `(dt + ve) = f`, `f = (dt + ve)`, `(dt + vi - vi) = f`, `f = (dt + vi - vi)`, `dt = CVar(f)`, `dt = FnV(f)`, `dt = IIf(True, f, 0)`, `dt = (vf + 0)`, `dt = Round(f, 5)`.
- **With 0.3 and 07:12:** False: `#7:12:00 AM# = f`, `#7:12:00 AM# = 0.3!`, `CDate(0.3) = f`, `CDate(0.3) = 0.3!`, `CDate("07:12:00") = f`, `CDate("07:12:00") = 0.3!`, `KD = f`, `KD = 0.3!`. True: `TimeValue("07:12:00") = f`, `TimeValue("07:12:00") = vf`, `TimeValue("07:12:00") = 0.3!`, `TimeSerial(7, 12, 0) = f`, `TimeSerial(7, 12, 0) = vf`, `TimeSerial(7, 12, 0) = 0.3!`, `#7:12:00 AM# = vf`, `CDate(0.3) = vf`, `CDate("07:12:00") = vf`, `KD = vf`.
- **Beside a Currency,** 2.12345678 and 2.1235: False: `dt = c`, `dt = (c + 0)`, `dt = CCur(c)`, `dt = 2.1235@`, `(dt + 0) = c`, `(dt + 0) = (c + 0)`, `(dt + 0) = CCur(c)`, `(dt + 0) = 2.1235@`, `CDate(dt) = c`, `CDate(dt) = (c + 0)`, `CDate(dt) = CCur(c)`, `CDate(dt) = 2.1235@`, `FnD(dt) = c`, `FnD(dt) = (c + 0)`, `FnD(dt) = CCur(c)`, `FnD(dt) = 2.1235@`. True: `dt = vc`, `(dt + 0) = vc`, `CDate(dt) = vc`, `FnD(dt) = vc`, `vt = c`, `vt = vc`, `vt = (c + 0)`, `vt = CCur(c)`, `vt = 2.1235@`, `(vt + 0) = c`, `(vt + 0) = vc`, `(vt + 0) = (c + 0)`, `(vt + 0) = CCur(c)`, `(vt + 0) = 2.1235@`, `DateAdd("d", 0, dt) = c`, `DateAdd("d", 0, dt) = vc`, `DateAdd("d", 0, dt) = (c + 0)`, `DateAdd("d", 0, dt) = CCur(c)`, `DateAdd("d", 0, dt) = 2.1235@`.

So a declared variable, field, element or Function result is typed, and so are a literal, a `Const`, `CDate`, and arithmetic on typed values.
`CVDate`, `CVar`, `DateAdd`, `TimeSerial`, `TimeValue`, `IIf`, `Choose`, `Round` and arithmetic with a Variant give a Variant.

### A Date's negative, its `Abs`, and a Date as a Currency or a Decimal

Measured the same night, the same way, with the Date typed and in a Variant. The type decides the comparisons above: `-(-dt) = f` is a
Date beside a Single.

| | 22 December 2026 | `CDate(-1.25)` | 1 January 100 | 31 December 9999 |
|---|---|---|---|---|
| `-v` | Date -46378 | Date 1.25 | Date 657434 | **Double** -2958465 |
| `Abs(v)` | Date 46378 | Date 1.25 | Date 657434 | Date 2958465 |
| `CCur(v)` | Currency 46378 | Currency -1.25 | Currency -657434 | Currency 2958465 |
| `CDec(v)` | Decimal 46378 | Decimal -1.25 | Decimal -657434 | Decimal 2958465 |

- **The negative of a Variant's Date past the Date range is a Double,** as a sum past it is.
- **With `dt` typed,** 22 December 2026 gave the same four answers, and `c = dt` gave the Currency 46378.
- **HexIDE** gave a Double for the first two rows, and 0 for the last two and for `c = dt`, with no error, until #7912.

### `Select Case`

**A typed Date selector turns each `Case` value into a Date,** so Null is 94, "x" 13 and "0" matches a zero Date. **A Variant one compares**, so
those three match nothing. `yes` means the Case matched, `no` that it went to `Case Else`, and a number is the error raised. After an error
`On Error Resume Next` went on inside the `Case`. `dt2` and `vt2` are a Date 46378.3, `d` and `vd` 1E10.

| `Case` | `dt = 0` | `dt = 46378` | `dt = 46378.3` | `dt = -1` | `dt = 1.0000001` | `vt = CDate(0)` | `vt = CDate(46378)` | `vt = CDate(46378.3)` | `vt = CDate(-1)` | `vt = CDate(1.0000001)` |
|---|---|---|---|---|---|---|---|---|---|---|
| `0` | yes | no | no | no | no | yes | no | no | no | no |
| `0&` | yes | no | no | no | no | yes | no | no | no | no |
| `0#` | yes | no | no | no | no | yes | no | no | no | no |
| `46378` | no | yes | no | no | no | no | yes | no | no | no |
| `46378#` | no | yes | no | no | no | no | yes | no | no | no |
| `Is > 36526` | no | yes | yes | no | no | no | yes | yes | no | no |
| `Is < 1` | yes | no | no | yes | no | yes | no | no | yes | no |
| `Is = 0` | yes | no | no | no | no | yes | no | no | no | no |
| `1 To 50000` | no | yes | yes | no | yes | no | yes | yes | no | yes |
| `f` | no | no | no | no | no | no | no | no | no | no |
| `vf` | no | no | no | no | no | no | no | no | no | no |
| `c` | no | no | no | no | no | no | no | no | no | no |
| `vc` | no | no | no | no | no | no | no | no | no | no |
| `vm` | no | no | no | no | no | no | no | no | no | no |
| `d` | 6 | 6 | 6 | 6 | 6 | no | no | no | no | no |
| `vd` | 13 | 13 | 13 | 13 | 13 | no | no | no | no | no |
| `True` | no | no | no | yes | no | no | no | no | yes | no |
| `o` | no | no | no | yes | no | no | no | no | yes | no |
| `vo` | no | no | no | yes | no | no | no | no | yes | no |
| `Empty` | yes | no | no | no | no | yes | no | no | no | no |
| `ve` | yes | no | no | no | no | yes | no | no | no | no |
| `vn` | 94 | 94 | 94 | 94 | 94 | no | no | no | no | no |
| `"0"` | yes | no | no | no | no | no | no | no | no | no |
| `"x"` | 13 | 13 | 13 | 13 | 13 | no | no | no | no | no |
| `vs` | 13 | 13 | 13 | 13 | 13 | no | no | no | no | no |
| `dt2` | no | no | yes | no | no | no | no | yes | no | no |
| `vt2` | no | no | yes | no | no | no | no | yes | no | no |
| `#1/1/2000#` | no | no | no | no | no | no | no | no | no | no |
| `Is > #1/1/2000#` | no | yes | yes | no | no | no | yes | yes | no | no |
| `i` | no | no | no | no | no | no | no | no | no | no |
| `vi` | no | no | no | no | no | no | no | no | no | no |

With a Date as the `Case` value, `dt` and `vt` as set in the first column (where it doesn't set `vt`, it's 46378):

| Set first | Selector | `dt` | `vt` | `Is > dt` | `Is < vt` | `Is <= dt` |
|---|---|---|---|---|---|---|
| `i = 0: dt = 0` | `i` | yes | 6 | no | 6 | yes |
| `i = 1: dt = 1.0000001` | `i` | yes | 6 | no | 6 | yes |
| `vi = 0: vt = CDate(0)` | `vi` | no | yes | no | no | yes |
| `d = 46378.3: dt = 46378.3` | `d` | yes | no | no | no | yes |
| `f = 46378.3: dt = 46378.3` | `f` | yes | no | no | no | yes |
| `vf = CSng(46378.3): vt = CDate(46378.3)` | `vf` | no | yes | yes | no | no |
| `c = 2.1235: dt = 2.12345678` | `c` | yes | no | no | yes | yes |
| `vc = CCur(2.1235): vt = CDate(2.12345678)` | `vc` | no | yes | no | no | yes |
| `vm = CDec(1): dt = 1` | `vm` | yes | no | no | yes | yes |
| `o = True: dt = -1` | `o` | yes | yes | no | no | yes |
| `vo = True: vt = CDate(-1)` | `vo` | no | yes | no | no | yes |
| `ve = Empty: dt = 0` | `ve` | yes | no | no | yes | yes |

**HexIDE** raised 13 for every Date beside a number, a Boolean or Empty, and for Null and for two Empty values with `<`, `>`, `<=` and `>=`.
Since #7912, run on 2026-12-23, all 2,046 comparisons logged for the sections above match, and so do all 370 of `Select Case`.
