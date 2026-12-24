## A control block with no lines in it (2026-12-24, #8275, `/make`, native and p-code, SP6)

**The question.** VB6 always writes a control's position. What does it make of a form, written by hand or by a tool, whose control has nothing between `Begin` and `End`?

**The probe.** Seven projects of one form each, built both ways. `Sub Main` loaded the form and listed `Form1.Controls`. The two builds agreed on every row.

| In the form | VB6 |
|---|---|
| `Begin VB.Timer Timer1`, then `End` | loads, and the Timer is there |
| the same for a Label, and for a TextBox | loads |
| a Frame with nothing of its own, around a Label with nothing | loads both |
| a Label with only a blank line, or only a comment | loads |
| a form with nothing between its own `Begin` and `End` | loads |

**HexIDE** said "Syntax error" for the whole form in each. Its grammar asked for at least one property line.

**Not measured:** which size and place such a control gets.
