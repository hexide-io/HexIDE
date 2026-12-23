## Which property VB6's Properties window selects for a control of another type (2026-12-22, #7855, design-time, IDE, SP6)

**The question.** VB6 keeps the selected property when another control of the same type is selected. What if the other control is of
another type: is `BorderStyle` on a form the same property as `BorderStyle` on a Label? What does it select when the other control
has no such property, and does it go back to the first one afterwards? The guess was that it remembers the property chosen last.

**The probe.** SP6's IDE (`VB6.EXE` 6.00.9782) on the oracle guest's console, driven with SendKeys. A Standard EXE whose `Form1` holds
`Label1`, `Command1` and `Command2` (TabIndex 0, 1 and 2) and `Timer1`. `BorderStyle` was selected for the form with F4 and
Ctrl+Shift+B twice, then Shift+F7 gave the designer the focus. Each step was one Tab or Shift+Tab, and a screenshot.

| Step | Control | Selected property | Its value |
|---|---|---|---|
| start | Form1 | BorderStyle | 2 - Sizable |
| Tab | Label1 | **BorderStyle** | 0 - None |
| Tab | Command1 | **Caption** | Command1 |
| Tab | Command2 | Caption | Command2 |
| Tab | Timer1 | **Interval** | 0 |
| Tab | Label1 | **Caption** | Label1 |
| Shift+Tab | Timer1 | Interval | 0 |
| Shift+Tab | Command2 | Caption | Command2 |
| Shift+Tab | Command1 | Caption | Command1 |
| Shift+Tab | Label1 | Caption | Label1 |
| Shift+Tab | Timer1 | Interval | 0 |

Then, with `Timer1` selected and the focus on the designer:

| Keys | What the IDE showed |
|---|---|
| g | the Properties window took the focus, and `Interval` read `g` |
| h, Enter | `Interval` read `gh`, and a message box: "Invalid property value", with OK and Help |

And in the Project window, on the same project with no window open:

| Selected | F7 |
|---|---|
| the project's own row | nothing, and the focus stayed there |
| Form1 | Form1's code window opened, with the focus in it |

**What it shows:**
- **The property is kept by name.** A CommandButton has no `BorderStyle`; a Label has one of its own, with other values.
- **Where there's no property of that name, VB6 selects one of its own choosing:** `Caption` for a CommandButton and a Label, `Interval`
  for a Timer.
- **What it chose replaces what was chosen before.** Back on `Label1`, `BorderStyle` isn't selected again. The guess was wrong.
- **A letter typed on the designer replaces the property's value** in the window, and it's judged on Enter, not as it's typed.

**Not measured:** which property VB6 chooses for any other control, the Categorized tab, and a control selected with the mouse.
