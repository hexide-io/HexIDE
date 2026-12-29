## Control library types by their short names: variables, parameters, results, Type fields and arrays (2026-12-26, #9008, `/make`, native and p-code, SP6)

**The question.** A bare `As ListView` names the first library in the `.vbp` that has one ([measured before](in-box-classes-a-bare-name-binds-to-the-first-library.md)). Does every control have its short name, and does it work wherever a type can be named?

**The probe.** Three projects, native and p-code, which gave the same lines:
- **One with all nineteen controls** of MSCOMCTL, MSFLXGRD, RICHTX32, COMDLG32, TABCTL32, MSCOMCT2 and MSMASK32. For each: a variable, a module's variable, an empty result, a result, a `ByRef` and a `ByVal` parameter, a `Type`'s field, a fixed and a
  dynamic array, and `TypeOf`. Each was given its control, a CommandButton and `Nothing`.
- **One with what programs write:** 36 rows with a grid handed to a `Sub`, a `ListItem` or a `Node` as a result or in a `Type`, a class's property and public variable, `WithEvents`, `For Each`, a `Static`, an `Optional` parameter.
- **One with COMCTL32 before MSCOMCTL,** a ProgressBar of each and a class of the project's own named `Slider`.

**The answer: yes to both, for all nineteen alike.** ListView, TreeView, ImageList, ProgressBar, Slider, StatusBar, Toolbar, TabStrip, ImageCombo, MSFlexGrid, RichTextBox, CommonDialog, SSTab, DTPicker, MonthView, UpDown, Animation, FlatScrollBar and MaskEdBox.

| `As MSFlexGrid`, say | Starts as | Takes its control | Takes a CommandButton |
|---|---|---|---|
| a variable, local or a module's | Nothing | yes | **13**, and keeps what it held |
| a Function's result | Nothing, `Set o = F()` is no error | yes | **13** at the `Set F = o` inside |
| a parameter | | yes; `Nothing` too | **13**, from an `As Object` variable |
| ... from a Variant with 5 or Empty in it | | | **424** |
| a `Type`'s field, bare or `MSFlexGridLib.MSFlexGrid` | Nothing | yes | **13** |
| an array's element, fixed or dynamic, a `Type`'s too | Nothing, `TypeName` of the array is `Object()` | yes | **13** |

- **A library's items work the same:** `ListItem`, `Node`, `Button`, `Panel`, `ColumnHeader`, and `MSComctlLib.Tab` with its library. A `Node` in a `ListItem` field is 13.
- **A copied record shares the object.** `Set u.g = Nothing` in the copy leaves the first one's.
- **`t.nd.Text` with the field empty is 91.**
- **An `Optional` parameter left out is Nothing.**
- **A `Variant` variable for a `ByRef` parameter doesn't compile,** "ByRef argument type mismatch". `(v)` does, and an `As Object` variable does.

### Two libraries, and a class of the project's own

- **The first `Object=` line decides for a field, a result and a parameter, as for a variable.** With COMCTL32 first, MSCOMCTL's ProgressBar is 13 in all of them.
- **The project's own class comes before both.** With a class `Slider`, `As Slider` is the class, and `MSComctlLib.Slider` is still the control: the class's object is 13 there.

**HexIDE** gives the same but for an array of a control's class, whose elements start Empty and take any object, and `WithEvents` on a control in a class, which is refused ([#1556](https://github.com/hexide-io/HexIDE/issues/1556)).
