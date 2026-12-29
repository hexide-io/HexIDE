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

## A Type's array handed to a parameter, with and without empty parentheses (2026-12-26, #9014, `/make`, native and p-code, SP6)

**The question.** `Sort t.A()`, with `t.A` a Type's array and `Sub Sort(x As Variant)`, left the array unsorted in HexIDE, and `Sort t.A` sorted it. Does VB6 make any difference between a Type's array and a plain one here?

**The probe.** Each statement hands on an array that holds 3, 1, 2, and logs `Err.Number` and the array afterwards. The arrays: a local `a()` and `f(2)`, a Type's `t.A()` and `t.F(2)`, one of an element of an
array of records, `u(1).A`, one of a module's record, of another module's record, of a record in a record, and a String array. Each is written with empty parentheses and without. 322 statements.

**There's no difference,** between the plain ones and a Type's, or with the parentheses and without. In the table `{}` is the array.

| Statement | An array without fixed bounds | One declared with bounds |
|---|---|---|
| `Take {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `Call Take({})` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `Grow {}` | `(0 To 4)` 3, 1, 2, 0, 8 | error 10, `(0 To 2)` 3, 1, 2 |
| `Again {}` | `(0 To 4)` 0, 0, 0, 0, 8 | error 10, `(0 To 2)` 3, 1, 2 |
| `Wipe {}` | without bounds | `(0 To 2)` 0, 0, 0 |
| `Whole {}` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 |
| `Plain {}` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 |
| `TakeU {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `TakeP {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `TakeP 1, {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `TakeOpt {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `TakeVal {}` | `(0 To 2)` 3, 1, 2 | `(0 To 2)` 3, 1, 2 |
| `x = Total({})` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `k.Take {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `k.TakeP {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `o.Take {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `o.Grow {}` | `(0 To 4)` 3, 1, 2, 0, 8 | error 10, `(0 To 2)` 3, 1, 2 |
| `CallByName k, "Take", 1, {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `Take ({})` | `(0 To 2)` 3, 1, 2 | `(0 To 2)` 3, 1, 2 |
| `Take x:={}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `Nest {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `TakeL {}` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `GrowL {}` | `(0 To 4)` 3, 1, 2, 0, 8 | error 10, `(0 To 2)` 3, 1, 2 |

- **`Take`** and those like it store 9 in the first element, `Grow` does `ReDim Preserve x(4)` and stores 8 in the last, `Again` the same without `Preserve`, `Wipe` erases it, `Whole` does `x = Array(7, 8)` and `Plain` `x = 5`.
- **Their parameters:** `Take`, `Grow`, `Again`, `Wipe`, `Whole`, `Plain`, `Total` and `Nest` have `x As Variant`, `TakeU` `x`, `TakeP` `ParamArray p()`, `TakeOpt` `Optional x As Variant`, `TakeVal` `ByVal x As Variant`, and `TakeL` and `GrowL` `x() As Long`.
- **`k`** is declared as its class and `o` `As Object`.
- **A String array** goes the same way, and to `x() As Long` it's the compile error "Type mismatch: array or user-defined type expected".

### The whole array replaced through such a parameter

**The question.** What `x = …` and `Set x = …` do where `x` is a parameter that shares the caller's array.

**The probe.** The same arrays, and `v`, a Variant that holds one. `nums` is a `Long` array `(0 To 1)` with 0 and 4, `txts` a `String` array, `oK` an object without a value, and `GiveL()` a Function `As Long()` whose array has bounds 0 To 3.

| In the procedure | `x As Variant`, given an array without fixed bounds | the same, given one with bounds | the same, given `v` | `x() As Long`, without fixed bounds | the same, with bounds |
|---|---|---|---|---|---|
| `x = Array(7, 8)` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | `(0 To 1)` 7, 8 | error 13, `(0 To 2)` 3, 1, 2 | error 13, `(0 To 2)` 3, 1, 2 |
| `x = nums` | `(0 To 1)` 0, 4 | `(0 To 2)` 0, 0, 0 | `(0 To 1)` 0, 4 | `(0 To 1)` 0, 4 | error 13, `(0 To 2)` 3, 1, 2 |
| `x = GiveL()` | `(0 To 3)` 0, 6, 0, 0 | `(0 To 2)` 3, 1, 2 | `(0 To 3)` 0, 6, 0, 0 | `(0 To 3)` 0, 6, 0, 0 | error 13, `(0 To 2)` 3, 1, 2 |
| `x = txts` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | `(0 To 1)` ,  |  |  |
| `x = 5` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | Integer | **Compile error: "Can't assign to array"** | **Compile error: "Can't assign to array"** |
| `x = "s"` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | String |  |  |
| `x = Empty` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | Empty |  |  |
| `x = Null` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | Null |  |  |
| `x = oK` | error 438, `(0 To 2)` 3, 1, 2 | error 438, `(0 To 2)` 3, 1, 2 | error 438, `(0 To 2)` 3, 1, 2 | error 438, `(0 To 2)` 3, 1, 2 | error 438, `(0 To 2)` 3, 1, 2 |
| `Set x = oK` | error 13, `(0 To 2)` 3, 1, 2 | error 13, `(0 To 2)` 3, 1, 2 | k |  |  |
| `Set x = Nothing` | error 13, `(0 To 2)` 3, 1, 2 | error 13, `(0 To 2)` 3, 1, 2 | Nothing |  |  |

`x` and `Optional x As Variant` do what `x As Variant` does. Through `ByVal x As Variant` nothing reaches the caller.

**So a Variant parameter that shares an array takes another array of that type, and nothing else:** 458, "Variable uses an Automation type not supported in Visual Basic", 438 for an object without a value, and 13 for `Set`.

**An array with fixed bounds is emptied instead,** without an error, whatever the size of the one it's given, its own size included: `(0 To 2)`, `(1 To 3)` and `(0 To 5)` alike leave three zeros. A Function's array changes nothing, without an error either. That's VB6's own fault.
**HexIDE raises 13 there and keeps the values,** as VB6 does with `x() As Long`. It's the same in a ParamArray, below. Through `x = x` the array was lost and the program ended with it, so that one isn't in the table.

### Through a ParamArray, and arrays of the other types

**The question.** The same where the array is an element of a ParamArray, and which arrays take which. 374 statements.

**The probe.** `Sub S(ParamArray p() As Variant)`, given one array, runs the statement. `Take`, `Grow`, `Again`, `Wipe`, `Whole` and `Plain` are the ones above, and `Hold` does `Set x = oK`.

| In the procedure | A `Long` array without fixed bounds | One declared with bounds | A Variant that holds one |
|---|---|---|---|
| `p(0) = 5` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | 5 |
| `p(0) = "ab"` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | the text |
| `p(0) = Empty` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | Empty |
| `p(0) = Array(7, 8)` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | `(0 To 1)` 7, 8 |
| `p(0) = nums` | `(0 To 1)` 0, 4 | `(0 To 2)` 0, 0, 0 | `(0 To 1)` 0, 4 |
| `p(0) = oK` | error 438, `(0 To 2)` 3, 1, 2 | error 438, `(0 To 2)` 3, 1, 2 | error 438, `(0 To 2)` 3, 1, 2 |
| `Set p(0) = oK` | error 13, `(0 To 2)` 3, 1, 2 | error 13, `(0 To 2)` 3, 1, 2 | the object |
| `Set p(0) = Nothing` | error 13, `(0 To 2)` 3, 1, 2 | error 13, `(0 To 2)` 3, 1, 2 | Nothing |
| `Erase p(0)` | VB6 itself ends | | without bounds |
| `Take p(0)` | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 | `(0 To 2)` 9, 1, 2 |
| `Grow p(0)` | `(0 To 4)` 3, 1, 2, 0, 8 | error 10, `(0 To 2)` 3, 1, 2 | `(0 To 4)` 3, 1, 2, , 8 |
| `Again p(0)` | `(0 To 4)` 0, 0, 0, 0, 8 | error 10, `(0 To 2)` 3, 1, 2 | `(0 To 4)` , , , , 8 |
| `Wipe p(0)` | without bounds | `(0 To 2)` 0, 0, 0 | without bounds |
| `Whole p(0)` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | `(0 To 1)` 7, 8 |
| `Plain p(0)` | error 458, `(0 To 2)` 3, 1, 2 | error 458, `(0 To 2)` 3, 1, 2 | 5 |
| `Hold p(0)` | error 13, `(0 To 2)` 3, 1, 2 | error 13, `(0 To 2)` 3, 1, 2 | the object |
| `p(0)(1) = 6` | `(0 To 2)` 3, 6, 2 | `(0 To 2)` 3, 6, 2 | `(0 To 2)` 3, 6, 2 |
| `Dim q As Variant`, `q = p(0)`, `q(0) = 9` | `(0 To 2)` 3, 1, 2 | `(0 To 2)` 3, 1, 2 | `(0 To 2)` 3, 1, 2 |

**So an element of a ParamArray that shares an array is as strict as `x As Variant`.** Handed on to another ParamArray, it's the same again. What was put in belongs to the caller's array: it can be resized and erased afterwards, and `nums` is a copy. In HexIDE `Erase p(0)` isn't there yet: it's 424, and leaves the array.

**Which arrays take which,** through `x As Variant`: each row is a caller's array, given `x = ...` with each of the values in the next line. All others are 458 and leave the array as it was, and `Set` is 13.
`"ab"`, `5`, `Empty`, `Null`, `StrConv("ab", vbFromUnicode)`, `Array(7, 8)`, and arrays `As Long`, `As Byte`, `As String`, `As Variant`, `As Object` and `As K`, a class.

| The caller's array | Takes |
|---|---|
| `Byte`, `e0() As Byte` that has no bounds yet, and a Type's | `As Byte` |
| `String` | `As String` |
| `Integer` | none of these |
| `Variant`, and a Type's | `Array(7, 8)`, `As Variant` |
| `Object` | `As Object`, `As K` |
| `K` | `As Object`, `As K` |
| `Date` | none of these |
| an Enum | `As Long` |

**So a `Byte` array takes no String here,** not even what `StrConv(s, vbFromUnicode)` gives, though `b = "ab"` works with the array itself. An array `As Object` and one `As K` take each other.
