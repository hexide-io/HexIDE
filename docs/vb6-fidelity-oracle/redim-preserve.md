## ReDim Preserve (2026-10-22, #1459)

**The question.** HexIDE refused every `ReDim Preserve` as not implemented, so a program that grows an array as it goes,
reading lines or collecting matches, stopped at the first one. The mechanism is well known; the edges were not, and #1459
listed them: which bounds may change, shrinking, a fixed array, an `As` clause, Variants and parameters, the lock #1455 added,
and Type and object elements.

**The probe.** Three Sub Main programs under `On Error Resume Next`, each statement's `Err.Number` taken before anything else
is read, and each array's bounds printed by a helper that walks `UBound(x, n)` until it raises. Four further projects, one per
expected compile error. Made native and p-code under en-GB; every line was identical. The three programs `RedimPreserveTests`
runs were then made the same way, and logged exactly what the tests pin.

| Statement, on what | VB6 |
|---|---|
| `ReDim Preserve a(4)`, `a` a Long array `(0 To 2)` with `a(2)` 7 | `(0 To 4)`, `a(2)` 7, `a(4)` a Long 0 |
| `ReDim Preserve a(2)`, the same bounds | no error, nothing lost |
| `ReDim Preserve c(2)`, `c` `(0 To 4)` | `(0 To 2)`, `c(1)` kept; `c(4)` is then 9 |
| `ReDim Preserve c(0)` | `(0 To 0)`, `c(0)` kept |
| `ReDim Preserve c(-1)`, and `c(5 To 2)` | 9, and `c` is still `(0 To 4)` |
| `ReDim Preserve m(1, 4)`, `m` `(0 To 1, 0 To 2)` | `(0 To 1, 0 To 4)`, every element kept |
| `ReDim Preserve m(1, 1)` | `(0 To 1, 0 To 1)`, `m(1, 1)` kept |
| `ReDim Preserve m(0 To 1, 0 To 3)`, the first dimension written out unchanged | `(0 To 1, 0 To 3)` |
| `ReDim Preserve m(2, 2)`: the first dimension changes | 9, `m` unchanged |
| `ReDim Preserve m(1, 1 To 2)`: the last dimension's lower bound changes | 9, `m` unchanged |
| `ReDim Preserve m(4)`, two dimensions to one; `ReDim Preserve a(2, 3)`, one to two | 9 each, unchanged |
| `ReDim Preserve bb(2 To 5)` and `bb(0 To 5)`, `bb` `(1 To 3)` | 9 each, `bb` unchanged |
| `ReDim Preserve bb(1 To 1)`, and `bb(1 To 6)` | `(1 To 1)`, and `(1 To 6)` with every element kept |
| `ReDim Preserve u(3)`, `u` a `Dim u() As Long` never dimensioned | `(0 To 3)` |
| `ReDim Preserve s(3)`, a String array; `w(3)`, a Variant array | the new elements are `""` and `Empty`; `w(1)` stays an Integer |
| `ReDim Preserve a(2147483647)` | 7, and `a` is still `(0 To 2)` with its values |
| `ReDim Preserve a(1 To 2147483647)` | 9: the bounds are checked before the size |
| `ReDim Preserve a("x")`, and `a(4.5)` | 13 and unchanged; `(0 To 4)` |
| `ReDim Preserve v(4)`, `v = Array(1, 2, 3)` | `Variant()` `(0 To 4)`, `v(2)` 3, `v(4)` Empty |
| `ReDim Preserve tv(5)`, `tv` a Variant holding a copy of a Long array | `Long()` `(0 To 5)`, `tv(5)` a Long |
| `ReDim Preserve ev(2)`, `ev` an Empty Variant; `tv(2)`, `tv` holding 5 | 13 each, and each is left as it was |
| `ReDim Preserve v(2, 2)`, `v` holding a copy of `m` | 9, unchanged |
| `ReDim Preserve a(4) As Long`, the array's own type | no error |
| `ReDim Preserve a(4) As Integer`, and `As Variant`, on a declared Long array | compile error: "Can't change data types of array elements" |
| `ReDim Preserve v(4) As Long`, `v` holding `Array(...)`; `tv(4) As Integer`, `tv` holding a `Long()` | 13 each, unchanged |
| `ReDim Preserve v(4) As Variant`, `v` holding `Array(...)` | no error |
| `ReDim Preserve f(5)`, `f` a `Dim f(3) As Long` | compile error: "Array already dimensioned" |
| `ReDim Preserve x(6)` in `GF(x() As Long)`, given that `f`; and `x("x")`, `x(5 To 2)` there | 10, `f` unchanged; 13; 10 |
| `ReDim Preserve x(6)` in `GP(x() As Long)`, `GV(x)` and `GVV(x As Variant)`, given a dynamic Long array | the caller's array is `(0 To 6)`, its values kept |
| `ReDim Preserve ta(3)`, `ta` an array of a Type | every field of the kept elements kept, the new ones empty |
| `ReDim Preserve ov(3)`, then `ov(0)`, `ov` a Variant array holding two `Class1` objects | grows with both kept; the shrink terminates the object held only in `ov(1)` during the statement |
| inside `For Each x In a`: `ReDim Preserve a(5)` | 10 (#1460) |

**What it shows:**
- **Only the last dimension's upper bound may change.** Any other bound changing, the number of dimensions included, is 9 and
  leaves the array as it was. The lower bound of a one-dimensional array may not move either way.
- **A shrink drops the elements past the new bound**, and an object held only there is released by the statement itself. One
  element is the least; fewer is 9.
- **Too big is 7 and leaves the array as it was**, unlike a plain ReDim, which erases it (*ReDim*, #849).
- **A Variant is preserved in place and keeps its type**, but a Variant holding no array is 13, where a plain ReDim gives it
  one.
- **An `As` clause may only repeat the type.** On a declared array anything else does not compile; on a Variant it is 13.
- **The error order** is a plain ReDim's: the bounds are converted (13), then a fixed or locked array is refused (10), then
  the shape is checked (9), then the size (7).

### In HexIDE (#1459)

ReDim Preserve takes ReDim's own path, so the bounds conversion and the fixed-array and lock checks come first, in that
order. Then `StatementExecutor.TryPreserve` refuses what VB6 refuses and calls `VBArray.Preserve`, which builds the resized
storage before it lets go of the old (so a 7 leaves the array as it was) and resizes in place, so a parameter sharing the
caller's slot sees it. The elements dropped by a shrink are released after the resize. An undimensioned dynamic array goes
on to a plain ReDim.

Run through HexIDE, the probes gave VB6's answer on every row above except the array of a Type, whose elements HexIDE
does not reach yet (#178). **It gives VB6's answer there too since #178.** The `For Each` row is now pinned by #1460 (see its entry beside #1455). `RedimPreserveTests`
pins the rows its three programs cover, and the compile errors. One row is worth noting: `GVV(x As Variant)` gives VB6's answer although a plain ReDim through
a `v As Variant` parameter resizes only the parameter (#970), because Preserve resizes the shared array in place.

### A plain ReDim's `As` clause (2026-11-03, #2938)

**The question.** The table above has an `As` clause naming another type refused only for `ReDim Preserve`. HexIDE
checks it only there, so `Dim Arr()` followed by `ReDim Arr(10) As String` runs (`ArrayTests.StringArray_ReDim`). RDCore
refuses it before it runs, with "Can't change data types of array elements". The RDCore parity rerun (#1368) needed to
know which of the two VB6 agrees with.

**The probe.** One project per declaration, each a `Sub Main` under `On Error Resume Next` that does the `ReDim`, stores
`"Hello"` in element 0 and writes `Arr(0)`, `TypeName(Arr)` and `Err.Number` to a file. VB6 SP6, `/make`, built as native
code and as p-code.

| Declaration, then `ReDim Arr(10) As String` | Native | P-code |
|---|---|---|
| `Dim Arr()` at module level | Compile error on the `ReDim`: Can't change data types of array elements | the same |
| `Dim Arr()` in the procedure | Can't change data types of array elements | the same |
| `Dim Arr`, a scalar Variant, at module level | builds; `Hello String()`, `Err` 0 | the same |

**What it shows.** A plain `ReDim` is held to the same rule as `ReDim Preserve`: an array declared with `()` keeps its
element type, which for `Dim Arr()` is Variant. Only a variable declared as a scalar Variant may take a new element type.
RDCore's refusal is VB6's. HexIDE running it was #2938, and **HexIDE refuses it since.**

### When `ReDim`, `ReDim Preserve` and `Erase` let go of an array's objects (2026-12-22, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. Each row is a Sub of its own, with a dynamic local array `a` holding the only references to
its objects. The class logs its name in `Class_Terminate`, and the Sub logs before and after the statement.

| The array | Statement | Terminate during the statement | Terminate at `End Sub` |
|---|---|---|---|
| `(0 To 1)`: a0, a1 | `ReDim a(1)`, the same bounds | **a0, a1** | |
| `(0 To 1)`: a0, a1 | `ReDim a(3)` | **a0, a1** | |
| `(0 To 3)`: a0 to a3 | `ReDim Preserve a(1)` | **a2, a3** | a0, a1 |
| `(0 To 1)`: a0, a1 | `Erase a` | **a0, a1** | |

`Dim a() As Noisy`, `Dim a() As Object` and `Dim a() As Variant` each gave those four rows.

**So each statement releases what it drops before the next statement runs, from the lowest index up.** A `ReDim` to the
bounds the array already has releases everything too. The kept elements of a `ReDim Preserve` terminate at `End Sub`, in
index order.

**Not measured:** a fixed array's `Erase`; an array of a Type with an object field; two dimensions; a module-level array;
a `Class_Terminate` that reads or changes the array; and whether the array has its new bounds yet while a `ReDim` is
releasing the old objects.

### The lower bound of an array in a Variant (2026-12-25, `/make`, native and p-code, SP6)

**The question.** `ReDim Preserve` raises 9 when it would move a declared array's lower bound. Is that so for an array in a Variant?

**The probe.** VB6 SP6 `/make`, each EXE run unelevated on the Win10 guest's console on 2026-12-25 (hexide-vb6). The two builds logged the same 124 lines. Random programs had found one row.
The declared arrays were `As Long`, `As Variant` and `As String`, with the same bounds after in all three. The Variants held a copy of a Long array, a copy of a Variant array, or an array made
by `ReDim v(...)`, again with the same bounds in all three. Elements were numbered from 101 for a lower bound of 1 and from 100 for 0. The last column shows the copy of the Long array; for two dimensions it shows the first row.

| From | `ReDim Preserve` to | A declared array | An array in a Variant |
|---|---|---|---|
| (1 To 5) | (3) | 9, and nothing changes | 0 To 3: 101, 102, 103, 104 |
| (1 To 5) | (5) | 9, and nothing changes | 0 To 5: 101, 102, 103, 104, 105, 0 |
| (1 To 5) | (7) | 9, and nothing changes | 0 To 7: 101, 102, 103, 104, 105, 0, 0, 0 |
| (1 To 5) | (0) | 9, and nothing changes | 0 To 0: 101 |
| (1 To 5) | (0 To 5) | 9, and nothing changes | 0 To 5: 101, 102, 103, 104, 105, 0 |
| (1 To 5) | (2 To 6) | 9, and nothing changes | 2 To 6: 101, 102, 103, 104, 105 |
| (1 To 5) | (2 To 5) | 9, and nothing changes | 2 To 5: 101, 102, 103, 104 |
| (1 To 5) | (1 To 3) | 1 To 3 | 1 To 3: 101, 102, 103 |
| (1 To 5) | (1 To 9) | 1 To 9 | 1 To 9: 101, 102, 103, 104, 105, 0, 0, 0, 0 |
| (5) | (1 To 5) | 9, and nothing changes | 1 To 5: 100, 101, 102, 103, 104 |
| (5) | (1 To 6) | 9, and nothing changes | 1 To 6: 100, 101, 102, 103, 104, 105 |
| (5) | (3) | 0 To 3 | 0 To 3: 100, 101, 102, 103 |
| (5) | (2, 2) | 9, and nothing changes | 9, and nothing changes |
| (1 To 5) | (-3 To 1) | 9, and nothing changes | -3 To 1: 101, 102, 103, 104, 105 |
| (2, 1 To 3) | (2, 3) | 9, and nothing changes | 0 To 2, 0 To 3: 101, 102, 103, 0 |
| (2, 1 To 3) | (2, 1 To 5) | 0 To 2, 1 To 5 | 0 To 2, 1 To 5: 101, 102, 103, 0, 0 |
| (1 To 2, 1 To 3) | (2, 1 To 3) | 9, and nothing changes | 9, and nothing changes |
| (2, 2) | (3, 2) | 9, and nothing changes | 9, and nothing changes |
| (2, 2) | (8) | 9, and nothing changes | 9, and nothing changes |
| (2, 2) | (2, 2, 1) | 9, and nothing changes | 9, and nothing changes |

- **An array in a Variant may move its last dimension's lower bound,** up or down, and grow or shrink with it. A declared one raises 9. (discriminating: `(1 To 5)` to `(3)`; rules out one rule for both)
- **The elements keep their order and not their index.** The first stays first: after `(1 To 5)` to `(2 To 6)`, `v(2)` is what `v(1)` was. Those past the new size are dropped, and new ones are 0, Empty or an empty String.
- **The other limits are the same:** the number of dimensions, and every dimension but the last, are 9 in both.
- `v = Array(100, 101, ...)`, then `ReDim Preserve v(1 To 5)`, does it too.

**What this narrows:** *"The lower bound of a one-dimensional array may not move either way"*, further up, holds for a declared array.

**Not measured:** a Variant given to a ByRef parameter; an array of objects or of a Type.
