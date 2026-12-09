## An Optional index before a Property Let's or Set's value (2026-12-09, #6616, `/make`, native and p-code, SP6)

**The question.** Does VB6 build a `Property Let` or `Property Set` whose index is `Optional` and comes before the value
parameter? When an assignment leaves the index out, which values reach the index and the value? HexIDE stops such an
assignment with "Argument not optional" (#6616), as if the assigned value went to the index.
[Indexed Property Get, Let and Set on a class](indexed-property-get-let-and-set-on-a-class.md) measured required
indexes only.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code. Each EXE ran on the guest's console.
  **Native and p-code logged the same lines, and all four projects built.**
- **Each project has one accessor** whose body logs what it got. `Sub Main` runs each assignment under
  `On Error Resume Next` and logs `Err.Number` after it.
  - **C1**, in a class `CItem`: `Public Property Let Item(Optional ByVal i As Long = 7, ByVal v As Long)`. It's assigned
    early-bound through `Dim o As New CItem`, late-bound through an `Object`, and through `CallByName`.
  - **C2**, in a class: `Public Property Let Item2(Optional i As Variant, ByVal v As Long)`, which logs `IsMissing(i)`.
  - **C3**, in a class: `Public Property Set Obj(Optional ByVal i As Long = 7, ByVal v As Object)`.
  - **M1**, in the standard module: `Public Property Let MItem(Optional ByVal i As Long = 7, ByVal v As Long)`,
    assigned by its bare name.
- None of the four has a `Property Get` of the same name.

### What happened

**Every assignment ran with no error. The assigned value went to the value parameter. A left-out index took its
default, or was missing.**

| Assignment | The accessor got |
|---|---|
| `o.Item = 5` (C1) | `i` 7, `v` 5 |
| `o.Item(2) = 5` (C1) | `i` 2, `v` 5 |
| `x.Item = 5`, `x` an `Object` holding `o` (C1) | `i` 7, `v` 5 |
| `x.Item(2) = 5` (C1) | `i` 2, `v` 5 |
| `CallByName x, "Item", VbLet, 5` (C1) | `i` 7, `v` 5 |
| `o.Item2 = 5` (C2) | `IsMissing(i)` True, `v` 5 |
| `o.Item2(2) = 5` (C2) | `IsMissing(i)` False, `v` 5 |
| `Set o.Obj = Nothing` (C3) | `i` 7, `v Is Nothing` True |
| `Set o.Obj(2) = Nothing` (C3) | `i` 2, `v Is Nothing` True |
| `MItem = 5` (M1) | `i` 7, `v` 5 |
| `MItem(2) = 5` (M1) | `i` 2, `v` 5 |

**The obvious guess, and what it met.** With the index left out, the assigned value might be expected to fill the
first parameter it can, the index, leaving the value parameter without an argument. HexIDE did that (#6616). VB6 always
gives the assigned value to the last parameter, and treats the index as left out.

### Not measured

- An Optional index with a `Property Get` of the same name, and whether VB6 requires the two to agree on it.
- Two or more Optional indexes, or one left out between two given.
- A `ParamArray` index.
- A form's or UserControl's own accessor.
