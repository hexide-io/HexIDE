## A UDT field passed ByRef (2026-10-22, #1451)

**The question.** HexIDE copied a UDT field given to a ByRef parameter and never wrote the copy back, so `PL u.l`, with
`PL(x As Long)` storing `x = "9"`, left `u.l` at 7. Does VB6 pass the field itself, or copy it in and out? The two differ
while the procedure runs, and when it fails after storing.

**The probe.** A Sub Main, under `On Error Resume Next`, passes fields of `Private Type T` (`l As Long`, `s As String`,
`v As Variant`, and a nested Type with `y As Long`) to Subs that store into their parameter, and logs each field after the
call. One Sub stores into its parameter and then reads the module-level variable the field belongs to. Made native and
p-code under en-GB; every line was identical.

| Call | The procedure | The field after |
|---|---|---|
| `PL u.l`, `u.l` 7 | `PL(x As Long)`: `x = "9"` | Long 9 |
| `PS u.s`, `u.s` "a" | `PS(x As String)`: `x = x & "!"` | String "a!" |
| `PV u.l` | `PV(x As Variant)`: `x = 12` | Long 12 |
| `PVS u.l` | `PVS(x As Variant)`: `x = "hello"` | 13, and `u.l` keeps 7 |
| `PVS u.v` | the same, given a Variant field | String "hello" |
| `PU u.l` | `PU(x)`, untyped: reads `x`, then `x = 2.5` | it reads Long 7; then Long 2 |
| `PL u.inner.y` | `PL`, given a nested Type's field | Long 9 |
| `PE u.l` | `PE(x As Long)`: `x = 5`, then `Err.Raise 5` | Long 5, and 5 |
| `PA g.l`, `g` a module's `T` | `PA(x As Long)`: `x = 3`, then reads `g.l` | it reads 3 inside; Long 3 |
| `PBV u.l` | `PBV(ByVal x As Long)`: `x = 99` | Long 7 |
| `PL (u.l)` | `PL`, the argument in parentheses | Long 7 |
| `PL2 u.l` | `PL2(y As Long)`: `PL y` | Long 9 |
| `PI u.l` | `PI(x As Integer)` | compile error, "ByRef argument type mismatch" |

**What it shows:**
- **VB6 passes the field itself.** A store through the parameter is in the field at once: the procedure reads it back
  through the module's variable while it is still running. The store survives an error raised after it.
- **A store through the parameter converts into the field's type,** whatever the parameter's: a Variant parameter given a
  Long field stores 12 as a Long and 2.5 as 2, and refuses "hello" with 13.
- **ByVal, or the argument in parentheses, passes a copy.** A parameter of another type is refused at compile time, as it
  is for a variable.
- **The parameter reads as the field does.** A second probe, under the same conditions, passed fields holding 5 to Subs
  that evaluate `x * 7000` under `On Error Resume Next`:

  | Argument | `PI(x As Integer)` | `PV(x As Variant)` | `PU(x)` |
  |---|---|---|---|
  | `u.i`, `i As Integer` | 6 | 35000 | 35000 |
  | `u.v`, `v As Variant` | refused | 35000 | 35000 |
  | `n`, `Dim n As Integer` | 6 | 35000 | not probed |

  So a typed parameter given a typed field is typed, as it is given a variable, and a Variant parameter reads a Variant's
  either way (#1001).

The same probe, for an array element, native and p-code:

| Call | The element after |
|---|---|
| `PL a(1)`, `a` a Long array, `a(1)` 7 | Long 9 |
| `PV w(1)`, `w` a Variant array | String "v" |
| `PV a(1)`, the Long array | 13, and `a(1)` keeps 7 |
| `PV v(1)`, `v` a Variant holding `Array(1, 2, 3)` | String "v" |

So an array element is passed by reference too, and converts into the array's element type the same way.

### In HexIDE (#1451)

A field argument carries the Type instance holding it and its name. A ByRef parameter of the field's type, or an untyped
or Variant one, gets a slot that reads and writes the field itself, linked for as long as the call runs, so every store
converts through the field's own `TrySet`. The slot is declared as the field is, typed or a Variant, which is what makes
`x * 7000` overflow in `PI u.i`. Every field row above is pinned in `ByRefFieldTests`. `PI u.l` is copied rather
than refused, as a variable of another type is. Done since: a field reached through `With`, an index or an array of a
Type, which the 2026-12-14 section below measures (#7037), and the array-element rows, which #1455 passes by reference (*An array element passed ByRef*). `PL2 u.l` is 9, the field passed on through a second ByRef
parameter.

## An array field's element, an array of Types' field, and the With forms, passed ByRef (2026-12-14, #7037, `/make`, native and p-code, SP6)

**The question.** The section above measured a scalar field and an array element passed ByRef, and found that VB6
passes each by reference. It left these out:
- an element of a Type's array field;
- a field of an element of an array of Types;
- those reached through `With`.

HexIDE passed several of them as copies, losing the write (#7037).

**The probe.** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, in the oracle guest: one project, whose
`Sub Main` makes each call in turn and logs the target after it.
- `Module1` declares three `Private Type`s:
  - `T1`, with `i As Integer`;
  - `U2`, with `i As Integer`, `a() As Integer` and `f(1) As Integer`;
  - `U3`, with `a() As Integer`.
- The module-level variables are `u As U2`, `g(1) As T1` and `h(1) As U3`, and `Sub Main` declares `w As U2` locally.
- `Bump(ByRef x As Integer)` stores `x = 7`.

**Both builds logged the same.**

| Call | The target after |
|---|---|
| `Bump u.i`, a scalar field, as in the section above | 7 |
| `Bump u.a(0)`, after `ReDim u.a(1)`, a module-level Type's dynamic array field | 7 |
| `Bump w.a(1)`, after `ReDim w.a(1)`, a local Type's | 7 |
| `Bump u.f(0)`, a fixed-size array field | 7 |
| `Bump g(0).i`, a field of an element of an array of Types | 7 |
| `Bump .a(1)` inside `With u` | 7 |
| `Bump h(0).a(0)`, after `ReDim h(0).a(1)`, an element of an array field of an element of an array of Types | 7 |
| `Bump .i` inside `With g(1)` | 7 |

**So every one of these is passed by reference.** That holds however deep the path is and whether `With` starts it, as
it does for a plain field and a plain array element.

### A field of an array's element, passed ByRef, locks the array (2026-12-23, #7944, `/make`, native and p-code, SP6)

**The question.** An element passed ByRef locks its array until the call returns ([an array element passed
ByRef](an-array-element-passed-byref.md)). Does one of the element's fields?

**The probe.** `ua()` is a dynamic array of a Type. Each procedure resizes or erases an array under `On Error Resume Next`, logs
`Err.Number`, then stores 77 in its ByRef parameter. Both builds logged the same.

| Passed ByRef | In the procedure | Err | Afterwards |
|---|---|---|---|
| `ua(1).L` | `ReDim ua(5)` | 10 | `ua(1).L` is 77, and `UBound(ua)` still 1 |
| `ua(1).Inner.Y`, a nested Type's field | `ReDim ua(5)` | 10 | 77 |
| `ua(1).A(1)`, a dynamic array field's element | `ReDim ua(5)` | 10 | 77 |
| `ua(1).F(1)`, a fixed array field's element | `ReDim ua(5)` | 10 | 77 |
| `.L`, inside `With ua(1)` | `ReDim ua(5)` | 10 | 77 |
| `ua(1).L` | `Erase ua` | 10 | 77 |
| `ua(1).A(1)` | `ReDim ua(1).A(5)` | 10 | 77 |
| `ua(1).L` | `ReDim ua(1).A(5)` | 0 | 77, and the field's array is resized |
| `ua(1)`, the whole element | `ReDim ua(5)` | 10 | 77 |
| `(ua(1).L)` | `ReDim ua(5)` | 0 | `UBound(ua)` is 5 |

- **Every array the path passes through is locked,** and no other. Passing `ua(1).L` leaves the array field `A` free.
- **Error 10** is "This array is fixed or temporarily locked". The lock goes when the call returns: a `ReDim ua(3)` afterwards works.

HexIDE locked the array only for a whole element, and for an array field when its own element was passed. In the first six rows the
`ReDim` or `Erase` went ahead and the 77 was lost ([#7944](https://github.com/hexide-io/HexIDE/issues/7944)).
