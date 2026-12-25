## `TypeOf x Is T` with another operator after it (2026-12-25, #8831, `/make`, native and p-code, SP6)

**The question.** `If TypeOf c Is TextBox Or TypeOf c Is ComboBox Then` ends the program in HexIDE (#8831). Where does VB6 end the `TypeOf`, and what may follow it?

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code gave the same. 20 programs with a form and a PictureBox `Pic`, `o` holding `Pic`, `k` a Collection, `b` True and a class `C1`; and 38 rows with a class `Nd` in `h`.

| | VB6 |
|---|---|
| `If TypeOf Pic Is PictureBox Or TypeOf Pic Is TextBox Then` | taken |
| `If TypeOf o Is TextBox Or TypeOf o Is PictureBox Then` | taken |
| `If TypeOf o Is PictureBox And b Then`, `If TypeOf o Is PictureBox And o.Left = 100 Then` | taken |
| `If TypeOf o Is VB.PictureBox Or b Then` | taken |
| `If TypeOf k Is Collection Or TypeOf k Is Form Then`, `If TypeOf o Is Control And b Then` | taken |
| `If Not TypeOf o Is TextBox And Not TypeOf o Is Label Then` | taken |
| `If TypeOf k Is C1 And b Then` | not taken |
| `If TypeOf k Is C1 Or TypeOf k Is Collection Then` | taken |
| `Do While TypeOf k Is Collection And n < 2` | two rounds |
| `r = TypeOf h Is Nd Or TypeOf h Is Collection`, `r = TypeOf h Is Nd And True` | True |
| `r = TypeOf h Is Nd = True`, `<> False`, `< 9` | True |
| `r = TypeOf h Is Nd = 9` | False |
| `r = TypeOf h Is Nd Xor True`, `r = Not TypeOf h Is Nd` | False |
| `r = TypeOf h Is Nd & "a"`; `"x" & TypeOf o Is PictureBox` | "Truea"; "xTrue" |
| `r = 1 + TypeOf h Is Nd`, `r = -TypeOf h Is Nd` | 0, 1, both Integers |

- **`TypeOf x Is T` ends at the type's name and is one value, a Boolean.** Any operator may stand before it or after it, with no parentheses. It binds tighter than all of them. (discriminating: `TypeOf h Is Nd & "a"` is "Truea"; rules out `Is` at its usual place, below `&`)

**HexIDE,** 0.11.0 and `6b3fbd8ec`: right when the type's name ends the expression. With an operator after it, the program ends, and `& "a"` gives False (#8831).

**Not measured:** `TypeOf x Is T` followed by a dot or a bang.
