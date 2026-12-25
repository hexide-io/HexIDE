## `TypeOf` on Nothing is error 91 (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). 264 rows: eleven things to ask about, four types, six places. Native code and p-code agree.

**`TypeOf x Is T` raises 91 when `x` is Nothing,** whatever `x` is declared as and whatever `T` is.

| `x` | `TypeOf x Is T` |
|---|---|
| `As Object`, as a class or as a Collection, never set; a Variant with `Set v = Nothing`; a Function's result; a Collection's item; an object's field | **91** |
| a Variant that is Empty, or holds a number | False |
| an object | True for its own class and `Object`, else False |

- **It holds for** `r = (TypeOf x Is T)`, `If`, `If Not`, `ElseIf` and `Case TypeOf x Is T` under `Select Case True`.
- **Under `On Error Resume Next` all of these take the Then part,** with `Not` and without, and `Err.Number` is 91.

**HexIDE** at `6b3fbd8ec` answers False, without an error.
