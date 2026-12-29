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
  leaves the array as it was. The lower bound of a one-dimensional array may not move either way. That's a declared array:
  [one that a Variant holds](#an-array-that-a-variant-holds-may-move-its-lower-bound-2026-12-26-8796-make-native-and-p-code-sp6) may move the
  last dimension's lower bound as well.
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

### An array that a Variant holds may move its lower bound (2026-12-26, #8796, `/make`, native and p-code, SP6)

**The question.** With `v` holding a `(1 To 5)` array, `ReDim Preserve v(3)` ran in VB6 and raised 9 here. Which bounds may move, where do the
elements go, and what counts as a Variant?

**The probe.** 596 statements under `On Error Resume Next`, each on an array of its own: 14 ways to fill it (Long, Double, Byte, String, Variant and object arrays, from
0, 1, 2 and -1, with one, two and three dimensions, `Array`, `Split` and nested ones), up to 29 sets of bounds, and 17 places it can be in. After each, the
error, the bounds, every element with its type, and the objects that ended meanwhile. Native code and p-code gave the same 596 answers.

`v` holds a `Long()` `(1 To 3)` of 11, 12 and 13, unless the row says otherwise:

| Statement | VB6 |
|---|---|
| `ReDim Preserve v(5)` | `(0 To 5)`: 11, 12, 13, 0, 0, 0 |
| `v(2 To 6)`; `v(-2 To 1)` | `(2 To 6)`: 11, 12, 13, 0, 0; `(-2 To 1)`: 11, 12, 13, 0 |
| `v(10 To 12)`, where no bound overlaps | `(10 To 12)`: 11, 12, 13 |
| `v(0 To 1)`; `v(3 To 3)` | 11 and 12; 11 |
| `v(5 To 4)`, `v(-1)`, `v(5 To 2)` | 9, and `v` is as it was |
| `v(1 To 2147483647)`, `v(-2147483647 To 5)` | 7, and `v` is as it was |
| `v(0, 5)`; `v("x")` | 9; 13 |
| `v(1 To 4) As Long`; `As Variant`, `As String` | as without it; 13 |
| `v` an object array `(1 To 3)`, `v(2 To 3)` | the first two objects. The third ends in the statement |
| `v` a `(0 To 1, 1 To 3)` array, `v(1, 5)`; `v(0 To 1, 3 To 3)` | `(0 To 1, 0 To 5)`, each row's three and then zeros; each row's first |
| the same, `v(2, 3)`, `v(1 To 2, 1 To 3)`, `v(4)`, `v(1, 1, 1)` | 9, each: the first dimension or their number changes |
| `v` of three dimensions, each `(1 To 2)`, `v(1 To 2, 1 To 2, 0 To 0)` | the first of each pair |

- **The elements keep their order, and the first one stays first.** They aren't kept by their index: `v(2 To 6)` has the old `v(1)` at 2.
- **It's the name in the statement that has to be a Variant.** A local, a module's, a `Static`, a Type's field and a parameter, ByRef, ByVal, Optional or without an
  `As`. It holds when that parameter was given an array declared `Dim d() As Long`: `ReDim Preserve x(2 To 6)` moves the caller's `d`.
- **A declared array is 9 for the same,** `Dim d() As Long`, `d() As Variant`, `d() As K1` and a parameter `x() As Long`.
- **`Option Base 1`** makes `v(5)` a `(1 To 5)`, so there an `Array(...)` goes on from 1.
- **While `For Each` runs over it, or a call holds an element ByRef,** it's 10, as for any other change.
- **Two that don't compile:** `ReDim Preserve vs(1)(5)`, an array in an array's element, is "Syntax error". `ReDim Preserve F(5)` in `Function F() As Variant` is "Invalid ReDim".

**In HexIDE** (#8796): every row, in `RedimPreserveInAVariantTests`. It raised 9 wherever the lower bound moved, and it refused the module's statement as not implemented where
an object array's `As` clause named another type, which is 13.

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

**Not measured here:** a fixed array's `Erase`; an array of a Type with an object field; two dimensions, which are [below](#a-types-variant-and-the-order-in-two-dimensions-2026-12-28-make-p-code-sp6); a module-level array;
a `Class_Terminate` that reads or changes the array; and whether the array has its new bounds yet while a `ReDim` is
releasing the old objects.

### A Type's Variant, and the order in two dimensions (2026-12-28, `/make`, p-code, SP6)

**A Type's Variant is redimensioned as a variable is.** `u.V` and a Variant `v` with the same value in it were given the same statement, for `Empty`, 5, a text and a `Long()` `(1 To 3)`, and answered alike in all 24:

| Statement | `Empty` | 5, `"text"` | `Long()` |
|---|---|---|---|
| `ReDim u.V(1 To 4)` | `Variant()` | `Variant()` | `Long()` |
| `ReDim u.V(1 To 4) As String`, `As Long` | `String()`, `Long()` | the same | the same |
| `ReDim Preserve u.V(1 To 4)` | 13 | 13 | kept |
| `ReDim Preserve u.V(1 To 4) As String` | 13 | 13 | **13**, and the array is as it was |
| `ReDim u.V(5 To 4)` | 9, and as it was | the same | the same |
| `ReDim u.V(5 To 2)` | 7, and `Empty` | the same | the same |

**Objects that fall out end in the order the array holds them in,** the first subscript turning fastest:

| Array | Statement | Ends |
|---|---|---|
| `a(1 To 2, 1 To 3)`, each named by its subscripts | `ReDim Preserve a(1 To 2, 1 To 1)` | 12, 22, 13, 23 |
| `a(1 To 2, 1 To 2, 1 To 3)` | `ReDim Preserve a(1 To 2, 1 To 2, 1 To 1)` | 112, 212, 122, 222, 113, 213, 123, 223 |
| the first one in a Variant | the same | 12, 22, 13, 23 |

A `Class_Terminate` that asks for `UBound(a, 2)` gets the new bound, 1, each time. A plain `ReDim` shows the old one there.

**In HexIDE:** every row, in `RedimPreserveTests`. It refused the statement as a compile error or as not implemented where `u.V` held another type or no array, and ended the objects row by row.

### The lower bound of an array in a Variant (2026-12-25, `/make`, native and p-code, SP6)

*(Measured a day before [an array that a Variant holds may move its lower bound](#an-array-that-a-variant-holds-may-move-its-lower-bound-2026-12-26-8796-make-native-and-p-code-sp6), further up, and the same. Here a declared array stands beside each.)*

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

**Not measured:** a Variant given to a ByRef parameter; an array of objects or of a Type.
