## An element of a Variant's array in a class method's ParamArray (2026-12-28, #8271, SP6)

**The question.** `x = k.Place(a(1), 2)`, where `a` is a Variant that holds an array and the method sets `p(0) = 0`: is `a(1)` 0 afterwards, as with every other ByRef argument?

**The answer.** No, and the method doesn't get the value either. **It gets a Long that isn't the element but looks like its address.** VB6 has a fault here, and nothing raises an error.

**The probe.** Class `H` with `Show(ParamArray p()) As String`, which lists `TypeName(p(i))` and `p(i)`. `Dim a As Variant, k As New H: a = Array(10, 20)`. One program for each row, native code and p-code: the same answers, except for the number itself.

| The call | `p` in the method |
|---|---|
| `k.Show(a(1))` | Integer 20 |
| **`k.Show(a(1), 2)`** | **Long 5135360**, Integer 2 |
| `k.Show(2, a(1))` | Integer 2, **Long 5136040** |
| `k.Show(a(0), a(1))` | **Long 4349096, Long 4349112**: 16 apart, the size of a Variant |
| `k.Lead(1, a(1))`, `Lead(ByVal x As Long, ParamArray p())` | **a Long** |
| `k.Show(b(1)(0), 2)`, an array in an array | **a Long** |
| `a` holds an array of Longs, or `Split`'s; `a` holds a Collection | **a Long** |
| `a` is the procedure's own ByRef Variant parameter | **a Long** |
| a `Friend` function, a `Property Get`, `Show(a(1), 2)` and `Me.Show(a(1), 2)` within the class | **a Long** |

**What it needs:** a function or a Property Get of a class, called early-bound, two arguments or more in the call, and an element of an array that stands in a Variant.

**These get the element, 20:**

- the same function in a standard module, and `k As Object`
- a Sub of the class, `k.Su a(1), 2`
- `Two(x As Variant, y As Variant)`, without a ParamArray
- `Dim a() As Variant` and `Dim a(1) As Variant`; `Split`'s array in a `String()`; an array of Longs
- a Collection's item, a Variant variable
- `k.Show((a(1)), 2)`, `CVar(a(1))`, `CLng(a(1))` and `a(1) + 0`

**What the method writes.** `Place` returns `p(0)` and sets it to 0:

| The call | it returns | `a(1)` afterwards |
|---|---|---|
| `k.Place(a(1))` | 20 | 0 |
| `k.Place(a(1), 2)` | 7561784 | **20** |
| `k As Object`, one more argument | 20 | 0 |
| in a standard module, `(a(1), 2)` | 20 | 0 |

**For HexIDE:** a fault of VB6's to leave alone. The rows beside it say what was meant: the element, by reference, so 20 and 0.

**Not measured:** a form's or a UserControl's own functions, and VB6's own IDE running the project.

**A name.** `Public Function Put(...)` isn't valid: `Put` is a keyword, and the class gives "Expected: identifier".
