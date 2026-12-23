## ReDim and Erase of what isn't an array (2026-12-23, #7913)

**The question.** `a-name-declared-twice.md` measured one row: `Dim n As Long` then `ReDim n(3)` is "Expected array". HexIDE ran
it, and left 0 in `n`. Does every declared type answer the same? What about a Variant, a parameter, a function's own name, and `Erase`?

**The probe.** VB6 SP6, `/make`, each row a project of its own, built as native code and as p-code. The two gave the same answer
on every row. Where a row ran, it wrote `TypeName`, `UBound` and `Err.Number` to a file.

**`ReDim n(3)` of a name declared as something else** is the compile error "Expected array", at the `ReDim`:

| How `n` is declared | |
|---|---|
| `Dim n As` `Byte`, `Integer`, `Long`, `Single`, `Double`, `Currency`, `Date`, `Boolean`, `String`, `String * 5` | Expected array |
| `Dim n As` `Object`, `Collection`, `New Collection`, a project's class, an Enum, a Type | Expected array |
| `Static n As Long`; `Dim n As Long` at the top of the module | Expected array |
| a parameter `ByVal n As Long`, `ByRef n As Long`, `n As Object`, or `ByVal n` under `DefLng N` | Expected array |
| `Function F() As Long`, then `ReDim F(3)` in it | Expected array |
| a Type's field `l As Long`, then `ReDim u.l(3)` | Expected array |

- **However it's written:** `ReDim n(3) As Long`, `ReDim n&(3)`, `ReDim Preserve n(3)`, and `If False Then ReDim n(3)`, all with
  `Dim n As Long`, are the same error.

**What works:**

| Code | vb6.exe |
|---|---|
| `Dim n`, or `n As Variant` holding 5, a Date or a Collection, then `ReDim n(3)` | `Variant()`, `UBound` 3 |
| `n As Variant` holding 5, then `ReDim n(3) As Long` | `Long()`, 3 |
| a name nothing declares, with or without `Option Explicit` | `Variant()`, 3 |
| `Function F() As Long()`, then `ReDim F(3)` in it | `Long()` |
| a Type's field `l As Variant`, then `ReDim u.l(3)` | `Variant()` |
| `Sub P(ByVal a)`, `P(ByVal a As Variant)` or `P(Optional a)`: `ReDim a(3)`, given a Collection | `Variant()` inside, and after a `ByVal` one the caller still has its Collection |
| `Sub P(a)`: `ReDim a(3)`, given a Variant that holds a Collection, or an element of an array of them, a Type's `v As Variant`, or `v(0)` where `v` is an `Array(…)` | `Variant()`, for the caller too |
| the same given `New Collection`, `Nothing`, a Collection's item, or the result of a function or a Property Get, `As Object`, `As Collection` or untyped | `Variant()` inside |

**Errors as the statement runs:**

| Code | vb6.exe |
|---|---|
| `n As Variant` holding 5, then `ReDim Preserve n(3)` | 13, and `n` is still an Integer |
| `Sub P(a)`: `ReDim a(3)`, called as `P n` with `n As Long` holding 5 | 13 inside, `TypeName(a)` `Long`, and the caller's `n` is still 5 |
| the same with a String, and with an Object that is Nothing | 13, and the caller's variable is unchanged |
| the same with a Type's `c As Collection`, or an element of an array `As Collection` or `As Object`, holding one or `Nothing` | 13, and the field or element is unchanged |
| the same called as `P (n)`, or with `n` a Variant | works: `Variant()` inside |

**A function's own name, when it returns a Variant:** `Function F()`, then `ReDim F(3)` in it, is the compile error "Invalid ReDim".

**`Erase n`:**

| How `n` is declared | vb6.exe |
|---|---|
| `Long`, `String`, `Object`, or a parameter `n As Long` | the compile error "Expected array" |
| a Variant that holds nothing | 13 as it runs |
| an untyped parameter given a `Long` | 13, and the caller's `Long` is still 5 |

**Readings:**
- **The declaration decides, not the value.** Only a Variant or an array can be redimensioned, and VB6 knows which before it runs.
- **An untyped parameter is a Variant that stands for the caller's variable.** A `Long` can't become an array, so `ReDim` fails as it runs.

**Not measured:** `ReDim` of a control's own name, `Erase` of a class, an Enum, a Type or an `As Object` parameter, and a Variant holding an array of another kind.

**HexIDE** raises "Expected array" as the statement runs, before anything is stored, and 13 where VB6 does. It does so only for a name
it knows to be a scalar or an object, since refusing a `ReDim` that VB6 runs would be the worse mistake. These still differ:
- `ReDim` still runs, and overwrites the value, for: a name under `DefObj`, a `StdFont` or a `StdPicture`, the own name of a function that
  returns an object or an Enum, and an element of a typed array that a Variant holds, given to an untyped parameter (#7987).
- `ReDim a(3)` in a procedure given a control itself, `P Text1`, takes the control off the form. VB6 sizes `a` and leaves the control
  alone (#8106).
- `ReDim F(3)` in a function that returns a Variant runs, where VB6 says "Invalid ReDim".
- `ReDim u.l(3)` on a Type's Variant field is refused as not implemented (#7926).
- A `ReDim` that's never reached isn't refused, as with every error VB6 finds before running.
