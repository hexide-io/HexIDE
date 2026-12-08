## What a Delete, a cut and an Undo do to the TabIndexes, and where an undone control goes (2026-12-08, #6520, design-time, IDE, SP6)

**Asked because** a cut and paste in [Where VB6 puts a pasted OCX control](where-vb6-puts-a-pasted-ocx-control.md)
(case q5) closed the gap in the TabIndexes, and HexIDE left it (#6520). #1480's section
[Where a paste lands](the-tabindex-a-new-or-pasted-control-takes.md) saw the same in passing. It also saw an undone
Delete come back with a new TabIndex. Neither a Delete nor an Undo had a row of its own.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **Selecting:** Shift+F7 opened the designer and a click selected the control at `Left = 360`, `Top = 240`, 2175 by 1335 twips.
  In t4 the click landed on a Line across that point.
- **The action:** Delete, Ctrl+X, or Delete then Ctrl+Z, as the table says.
- **Saving:** a screenshot, then Ctrl+S, and the saved `.frm` was read.

| Case | `Form1`'s blocks, as read (TabIndex) | Done to the selected control | VB6 wrote (TabIndex) |
|---|---|---|---|
| t1 | Command1 (0), RichTextBox1 (1), Command2 (2) | RichTextBox1 deleted | Command1 (0), Command2 (**1**) |
| t3 | the same | RichTextBox1 cut, not pasted | Command1 (0), Command2 (**1**) |
| t4 | Command1 (0), Line1, Command2 (1) | Line1 deleted | Command1 (0), Command2 (1) |
| t5 | Command1 (0), Frame1 (1) holding Check1 (2), Command2 (3) | Frame1 cut, then pasted | **Frame1 (2) holding Check1 (3)**, Command1 (0), Command2 (**1**) |
| t2 | Command1 (0), RichTextBox1 (1), Command2 (2) | RichTextBox1 deleted, then undone | Command1 (0), Command2 (**1**), **RichTextBox1 (2)** |
| t6 | Command1 (0), Command2 (1), Command3 (2) | Command1 deleted, then undone | **Command1 (2)**, Command2 (**0**), Command3 (**1**) |
| t7 | Command1 (0), Command2 (1), Command3 (2) | Command2 deleted, then undone | **Command2 (2)**, Command1 (0), Command3 (**1**) |

**What the rows show:**
- **A Delete or a cut closes the gap at once.** Every TabIndex above the removed control's drops by one (t1, t3).
  - A cut does this with no paste after it (t3).
  - A Frame's contents count too: cutting Frame1 removed two numbers, and Command2 went from 3 to 1 (t5).
- **A control with no TabIndex changes nothing** (t4).
- **A paste after a cut takes the next numbers after the highest that remain,** a container's own first (t5). The
  pasted Frame was written first, as [#1481](where-vb6s-designer-puts-a-controls-block.md) found for a pasted Frame.
- **An undone Delete doesn't put things back as they were:**
  - **The TabIndex:** the control returns with the next number after the highest, and the others keep their closed-up
    numbers (t2, t6, t7).
  - **The z-order:** it returns where a paste of it would go. The CommandButton came back first (t7: it had been
    second), and the RichTextBox came back last (t2: it had been second).
    Oracle PR #6534 has that rule.

**Overturned:** HexIDE's designer, which leaves the gap after a Delete or a cut (#6520). The gap isn't harmless:
VB6 renumbers TabIndexes 0 to N−1 when it loads a form (#4843), so the file reads back differently from how it was
written.

**Not measured:**
- an Undo after a cut;
- a Delete or cut of several controls at once;
- a control inside a Frame deleted while the Frame stays;
- a Redo after an Undo.

**In HexIDE,** read at main `a9dceb3f3`, not run, except where a row says so:
- **Delete:** `FormEditViewModel.DeleteSelected` removes the controls and changes no TabIndex.
- **Cut:** q5 was run at main `9acc53258`. Command2 kept 2 and the paste took 3.
- **Undo:** `DeleteSelected` records each control's place in the lists for `RemoveControlsCommand`, and changes no TabIndex. So an undone Delete puts each control back where it was, with its old TabIndex. That's reasoned from the code, not run.
