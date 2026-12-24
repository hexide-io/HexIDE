## Which property the Properties window marks, and what F7 opens from the Project window (2026-12-22, #7844, #7855, design-time, IDE, SP6)

**The question.** In HexIDE, nothing in the Properties window's list showed which property was selected, and selecting another
control lost the selection. Does VB6 mark it, and how? Does the mark stay when the window loses the focus? Does VB6 keep the
property when another control is selected? Where does a key typed on the designer go? And what does F7 do in the Project window?

**The probe.** SP6's IDE (`VB6.EXE` 6.00.9782) on the oracle guest's console, driven with SendKeys. A Standard EXE with
`Form1`, holding `Command1` (TabIndex 0) and `Command2` (TabIndex 1), and `Module1`. Each row was read from a screenshot taken
after its keys. Whether a window had the focus was read from its title bar's colour.

| # | Keys | What the IDE showed |
|---|---|---|
| 1 | Ctrl+R, Home, End, then F7 | Module1's code window opened, with the focus in it. The Properties window, without the focus, showed Module1's `(Name)`, **its name in the highlight** |
| 2 | Ctrl+R, Up, then Shift+F7, Tab | Form1's designer, with Command1 selected. `(Name)` marked, though the designer had the focus |
| 3 | F4, Ctrl+Shift+T | the Properties window had the focus, on `TabIndex`, its name in the highlight and its value not |
| 4 | Shift+F7 | the designer had the focus. **`TabIndex` still marked,** in the same colours |
| 5 | Tab | Command2 selected. **`TabIndex` still marked,** now with Command2's value, 1, and the list scrolled as it was |
| 6 | F4, Ctrl+Shift+C, Shift+F7, Tab | Command1 selected, and the designer had the focus. `Cancel` marked, as it had been for Command2 |
| 7 | g | **the Properties window took the focus,** on `Cancel`, with its value selected. The value was still `False` |

**What it shows:**
- **The selected property's name is drawn in the highlight,** white on the highlight's blue here. Its value isn't.
- **The mark doesn't depend on the focus.** It's the same with the focus in the list, the designer or a code window.
- **The property is kept when another control is selected,** and the list keeps its place.
- **A letter typed on the designer goes to the selected property's value.** `Cancel` is a Boolean and takes no `g`, so row 7
  shows only where the key went.
- **F7 in the Project window opens the selected item's code,** and Shift+F7 opens the selected form's designer.

**Not measured:**
- the Categorized tab;
- selecting a control that doesn't have the property;
- a property that takes text, where the typed letter would show;
- F7 on a form, on the project's own row, and on a related document.
