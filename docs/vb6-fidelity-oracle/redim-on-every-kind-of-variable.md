## `ReDim` on every kind of variable (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** 310 rows: 13 ways of using `ReDim` and `Erase` on 20 kinds of variable, and 50 programs that hand the array to a procedure. Run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code agree on every row. [What isn't an array](redim-and-erase-of-what-isnt-an-array.md) and [`Preserve`](redim-preserve.md) have pages of their own.

**`ReDim` takes any array that was declared with empty brackets, and any Variant, wherever it is.** These all behave alike, in every row:

| | |
|---|---|
| **an array** | a local, a `Static`, a module's, **`Module1.a`**, a Type's field `t.A`, the field of a module's Type, `t(1).A` in an array of Types |
| **a Variant** | a local, a module's, an undeclared name that `ReDim` itself declares, **a Type's Variant field `t.V`** |

- `ReDim v(3)` makes a Variant array out of whatever the Variant held: Empty, a number, another array. `ReDim v(3) As Long` makes a Long array.
- **`ReDim Preserve v(2)` on a Variant that's Empty is error 13.** On an array that was never dimensioned it's a plain `ReDim`.
- After `ReDim a(3)`, `ReDim a(1, 2)` may change the number of dimensions.
- `ReDim a(3) As Long` on `a() As String` or `a()` doesn't compile: "Can't change data types of array elements".
- A copy stays as it was: `b = a: ReDim a(1)` leaves `b` with its elements.

**What it doesn't take, all refused by the compiler:**

| | |
|---|---|
| `ReDim p.V(3)`, a class's Public Variant, or a property | Method or data member not found |
| the same with `p As Object` | Invalid ReDim |
| `ReDim a(1)(3)`, an element of a Variant array | Syntax error |
| `Dim a As Object`, `ReDim a(3)` | Expected array |

**In a procedure,** with the caller's variable read afterwards:

| Parameter | Given | Afterwards |
|---|---|---|
| `x`, `ReDim x(2)` | a Variant: Empty, a number, an array | a Variant array |
| | a Long array, dimensioned or not | a Long array: the element type stays |
| | an element of a Variant array | that element is an array |
| | a Long variable | error 13 |
| | a class's Public Variant, `p.V` | unchanged: it was a copy |
| `ByVal x`, `Optional x`, left out too | anything | works, and the caller's variable stays as it was |
| `x() As Long` | an array, `t.A`, a module's | changed |
| `x`, `Erase x` | a fixed array | its elements are 0 again, the array stays |
| | a dynamic one, or a Variant's | no longer dimensioned |

`ReDim v(5)` inside `For Each x In v` is error 10 each time round, and the loop goes on over the old elements.

**HexIDE** at `9cdd2e51d` has all of these right but three: `ReDim Module1.a(3)` and `ReDim t.V(3)` stop the program as not implemented, and `ReDim Preserve v(2)` on an Empty Variant can stop it as a compile error.
