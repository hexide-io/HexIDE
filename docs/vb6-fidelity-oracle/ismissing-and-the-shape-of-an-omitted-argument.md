## `IsMissing`, and the shape of an omitted argument (2026-09-01)

`IsMissing` only means anything inside a procedure that has an `Optional` parameter, so this needed a probe
with its own procedures rather than the expression harness. No modal is involved, so it still ran headless
through `/make`.

| call | `IsMissing` | value |
|---|---|---|
| `Probe(1)` where `Optional v` | **True** | |
| `Probe(1, 2)` where `Optional v` | False | 2 |
| `Probe(1)` where `Optional v = 5` | **False** | 5 |
| `Probe(1)` where `Optional n As Integer` | **False** | 0 |
| `Probe(1, , 3)` where `Optional b, Optional c` | b **True**, c False | |
| `Probe(1)` where `a` is required | False | |

**An omitted argument is a Variant of subtype `vbError`** — `TypeName` = **`"Error"`**, `VarType` = **10**,
`IsEmpty` = False, `IsNull` = False, `IsError` = **True**. It is emphatically *not* `Empty`, and treating
it as Empty is what makes `IsMissing` impossible to express — the two are separate subtypes and VB6 tests
them separately.

**Two guesses the measurements overturned**, both of which would have shipped wrong:

- An `Optional n As Integer` is never missing. There is nowhere in an `Integer` to put a
  `vbError` Variant, so an omitted `Optional n As Integer` simply gets `0`.
- An `Optional` with a **default** is never missing either — the default supplies it, so `IsMissing` is
  False and the value is the default.

So `IsMissing` is True for an `Optional` Variant, untyped or explicitly `As Variant`, without a default,
left out by the caller (or left blank in the middle of the list — the blank-argument row ties this to #135,
where a blank argument keeps its position).

**Correction from [#866](https://github.com/hexide-io/HexIDE/issues/866):** the original account generalised
from `As Integer` to every declared type. The issue records these probes on vb6.exe, native and in the IDE;
`F` returns `IsMissing(o) & "|" & TypeName(o) & "|" & VarType(o)`:

| Declaration | Call | Result |
|---|---|---|
| `Optional o As Variant` | `F()` | `True\|Error\|10` |
| `Optional o As Variant` | `F(Empty)` | `False\|Empty\|0` |
| `Optional o` | `F()` | `True\|Error\|10` |
| `Optional o As Variant = 5` | `F()` | `False\|Integer\|2` |
| `Optional o As Integer` | `F()` | `False\|Integer\|2` |

An explicit Variant can hold Missing; its `As Variant` clause does not supply Empty. A default still supplies
its value instead.

### A missing value in an expression is 13 (2026-12-23, SP6, native and p-code)

This page first recorded one row, a string concatenation. Each row here was a project of its own: `Function F(Optional v)`, called as
`F()`, with `r = …` under `On Error Resume Next`.

| Expression | |
|---|---|
| `v & "x"`, `"x" & v`, `v & 1`, `v + 1`, `v + "x"`, `-v`, `Not v`, `v And 1` | 13 |
| `v = 1`, `v = ""`, `v Like "*"`, and `Select Case v` with `Case 1` | 13 |
| `Len(v)`, `Trim(v)`, `UCase(v)`, `Left(v, 1)`, `InStr(v, "a")`, `Str(v)`, `Val(v)`, `Format(v)`, `Hex(v)`, `Int(v)`, `Abs(v)`, `CDate(v)` | 13 |
| `CStr(v)` | `Error 448` |
| `CInt(v)`, `CLng(v)`, `CSng(v)`, `CDbl(v)`, `CCur(v)` | 448 |
| `CByte(v)` | 6, since 448 doesn't fit |
| `CBool(v)` | True |
| `r = v`, `IIf(True, v, 1)`, `CVar(v)` | an Error, no error raised |
| `IsEmpty(v)`, `IsNull(v)` | a Boolean, no error raised; which one wasn't logged |

A missing argument is an Error value whose number is 448, "Named argument not found", and it behaves as one.

## An omitted argument declared as an object type (2026-12-23, #8198, `/make`, native and p-code, SP6)

**The question.** The table above has an omitted `As Variant` and an omitted scalar. What is an omitted `Optional p As Object`, or `As` a class?

**The probe.** One `Sub` for each type and use, called with nothing, under `On Error Resume Next`. 103 rows, and native code and p-code agreed on all
of them.

**`Object`, `Collection`, a class of the project's, `Form`, `Control`, `TextBox` and `StdFont` all gave this:**

| Use | VB6 |
|---|---|
| `p Is Nothing` | True |
| `IsMissing(p)` | **False** |
| `TypeName(p)`, `VarType(p)` | "Nothing", 9 |
| `IsObject(p)`, `IsEmpty(p)` | True, False |
| `Set q = p`, into `q As Object`, and `Set v = p`, into a Variant | no error, and each is Nothing |
| `v = p` | **91** |
| `r = p.Name` | **91** (a Collection has no `Name`, so it wasn't asked) |
| `Take(p)`, with `ByVal a As Object` | `a` is Nothing |
| `TakeV(p)`, with `a As Variant` | `a` is Nothing, and `IsMissing(a)` is False |

**An omitted `As Variant` in the same uses:**

| Use | VB6 |
|---|---|
| `p Is Nothing` | **424** |
| `IsMissing(p)`, `TypeName(p)`, `VarType(p)` | True, "Error", 10 |
| `Set q = p`, into `q As Object` | 424 |
| `Set v = p`, into a Variant | **13** |
| `v = p` | no error, and `v` is the same Error value |
| `r = p.Name` | 424 |
| `Take(p)`, with `ByVal a As Object` | 424 |
| `TakeV(p)`, with `a As Variant` | `IsMissing(a)` is True |

**What the rows show:** only a Variant can be missing. An object parameter that's left out is an ordinary object variable holding Nothing, as
a scalar one is its type's zero. `(discriminating: `IsMissing(p)`; rules out every omitted argument being missing)`

**Every way of leaving it out gives the same.** `Sub Show(Optional a As Long, Optional p As Object, Optional c As Long)`, and the like in a class called
`Thing`, logged `TypeName(p)`. All of these are "Nothing": `Show`, `Call Show`, `Show 1`, `Show 1, , 3`, `Show c:=3`, the same through a class's
method, early and late bound, a Property Get with a second, optional index, and `CallByName` of either. `Show` after `Show 1, t` is Nothing too.
`As MainForm`, a form of the project's, and `As Proj5.Thing` and `As Proj5.MainForm`, with the project's name in front, are also Nothing,
and `IsMissing` of each is False. So are `As VB.Form`, `As VB.Control` and `As VBA.Collection`, with the library's name in front.

## An omitted Variant passed on to a typed parameter (2026-12-25, #8186, `/make`, native and p-code, SP6)

**The question.** `Sub A(Optional v)` is called without `v`, and passes it on: `B v`. What does a typed parameter of `B` get? A Single was the type nobody had asked about.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row. Each type was tried as a required `ByVal x As T`, and as an `Optional ByVal x As T` with a
default, 7 for a number. Native and p-code logged the same lines.

| The parameter's type | Required | Optional, with a default |
|---|---|---|
| Byte, Integer, Long, **Single**, Double, Currency | error 13 | error 13 |
| Boolean, Date, String | error 13 | error 13 |
| Object | error 424 | error 424 |
| Variant | runs; `TypeName(x)` is Error | the same |

- **A Single is no different.** A missing value is an Error Variant, and it converts to no number, whether or not the parameter is Optional.
- **The default isn't used,** since the argument was passed. (discriminating: `Optional ByVal x As Single = 7`; rules out 7)

**Not measured:** a `ByRef` typed parameter, which takes only a variable of its own type; a class's own type.
