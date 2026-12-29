## An event's parameter keeps its declared type (2026-12-26, #8990, `/make`, native and p-code, SP6)

**The question.** `KeyAscii`, `KeyCode` and `Cancel` are handed to the event procedure ByRef, and the program writes into them. What do they hold after `Cancel = True`, `KeyAscii = 65.5` or `KeyAscii = "66"`?

**The probe.** 24 values, each assigned in `KeyPress` and `KeyDown` of a TextBox (real keys), in `Validate`, in a form's `QueryUnload` and `Unload`, and in a TabStrip's `BeforeClick`. The handler logs `TypeName` and value before and after, and the program looks at what came of it: the character in the box, the caret, the focus, the tab, whether the form is still loaded. 168 rows, the same in both builds.

**The parameter is an ordinary variable of its declared type.** `TypeName(Cancel)` is `Integer` in `Unload`, `QueryUnload` and `BeforeClick`, and `Boolean` in `Validate`. It never becomes the type of what was assigned.

| Assigned | An Integer parameter then reads | A Boolean one |
|---|---|---|
| `True` | -1 | True |
| `65.5` | 66 | True |
| `66.5` | 66 | True |
| `"66"` | 66 | True |
| `-0.4` | 0 | True |
| `0.25` | 0 | True |
| `#1/5/1900#` | 6 | True |
| `&H142` | 322 | True |
| `40000` | error 6, unchanged | True |
| `"abc"` | error 13, unchanged | error 13, unchanged |
| `"True"` | error 13, unchanged | True |
| `""` | error 13, unchanged | error 13, unchanged |
| `Empty` | 0 | False |
| `Null` | error 94, unchanged | error 94, unchanged |

**What follows from it:**
- **`Cancel = 0.25` stops a `Validate` and doesn't stop an `Unload`.** To a Boolean it's True, and to an Integer it's 0. (discriminating: the same value, two declared types.)
- **Any number but 0 cancels,** not only True: 5, 66, -32446.
- **An assignment that fails leaves the parameter as it was,** and the event goes on with that. With `On Error Resume Next`, `Cancel = "abc"` lets the form close.

**In `KeyPress` only the low byte counts.** `KeyAscii = &H142` types `B`, whose code is 66, though `KeyAscii` reads 322. `&H8142` types `B` as well, 256 types nothing, and `True`, which is -1, types character 255.

**In `KeyDown` a changed `KeyCode` only takes the key's own effect away.** With 0, 5 or 322 the left arrow doesn't move the caret, and no value makes another key of it. The letter that a key types comes whatever `KeyCode` says, since it's `KeyPress` that types it. (scope: the `A` key and the left arrow, in a single-line TextBox.)

**A MonthView's `SelChange` has `Cancel As Boolean`.** `Private Sub mv_SelChange(ByVal StartDate As Date, ByVal EndDate As Date, Cancel As Boolean)` is the line the compiler takes. With `Cancel As Integer`, or without a type, it says "Procedure declaration does not match description of event or procedure having the same name". On a click, `Cancel = True` and `Cancel = 5` keep the old date. `mv.Value = …` from code raises no `SelChange`.
