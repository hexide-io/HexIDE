## `Not` on an array: the test for an array without elements (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code agree in every row. 83 programs, one line each, on eleven kinds of array.

**`If Not Not a Then` tells whether a dynamic array has elements,** without an error handler round `UBound`. Many programs use it.

| Line | Before `ReDim`, or after `Erase` | After `ReDim` |
|---|---|---|
| `If Not Not a Then` | not taken | **taken** |
| `(Not Not a) = 0` | True | False |
| `(Not a) = -1`, `(Not a) = True` | True | False |
| `CLng(Not Not a) = 0` | True | False |
| `If Not a Then` | taken | **taken too** |
| `TypeName(Not a)` | Long | Long |

- **So `Not` takes the array as a Long that is 0 while it has no elements.** With elements it's some other number, which changes from run to run.
- **It holds for** arrays of Byte, Boolean, Long, Double, String, Variant, Object and a Type, and for one of two dimensions.
- **A fixed array,** `Dim a(3) As Long`, always counts as filled, after `Erase` too.
- **No other operator takes an array:** `a And 1`, `-a` and `a = 0` won't compile, "Type mismatch". Nor will `Not Not a = 0` without parentheses, where the comparison goes first.
- **An array in a Variant** raises 13 for all of these. Before anything is stored, the Variant is Empty and counts as 0.
- `d = d * 2` with a Double right after the test is right in an EXE.

**Not measured:** the same lines run inside VB6's IDE.

**HexIDE** at `6b3fbd8ec` raises 13, "Type mismatch", for `Not a`.
