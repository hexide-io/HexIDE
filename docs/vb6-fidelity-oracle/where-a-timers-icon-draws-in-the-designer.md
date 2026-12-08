## Where a Timer's icon draws in the designer, over or under a CommandButton (2026-12-08, #6536, design-time, IDE, SP6)

**Asked because** oracle PR #6538 found that VB6 saves a Timer, an ImageList and a CommonDialog among the windowed
controls. Making HexIDE's designer order them that way also changes which control draws on top where an icon
overlaps a button. The first run of #6536 stopped to ask whether that matched VB6.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The forms:** `Form1` held Command1 at `Left = 360`, `Top = 240`, 2175 by 1335 twips. Timer1's icon was at 1185, 690,
  over the middle of the button. In i3, Label1 sat clear of both at 2760, 1680.
- **The steps:** Shift+F7 opened the designer, and a screenshot was taken. Then a click on the middle of the icon, and a
  second screenshot. Its Properties window named what the click selected. Nothing was saved.

| Case | `Form1`'s blocks, as read | Drawn on top | Selected by the click |
|---|---|---|---|
| i1 | Timer1, Command1 | Timer1's icon, over the button | Timer1 |
| i2 | Command1, Timer1 | Command1, with the icon hidden under it | Command1 |
| i3 | Label1, Timer1, Command1 | Timer1's icon, over the button | Timer1 |

**What the rows show:**
- **A Timer's icon stacks as a windowed control in file order:** the block written first is on top, and takes the
  click.
- **A Label read before it changes nothing** (i3). The Label sits in the windowless plane, under every windowed
  control, so the Timer keeps its place over Command1.
- **This agrees with the save order** of oracle PR #6538. VB6's designer draws these controls in the order it writes
  them.

**Not measured:**
- the ImageList's and the CommonDialog's icons over a button. The save order measured them with the Timer, but their
  drawing wasn't looked at.
- an icon inside a Frame or PictureBox.

**In HexIDE,** read at main `a9dceb3f3`, not run:
- **i1 and i2:** HexIDE draws as VB6 does.
- **i3:** HexIDE keeps the undrawn Timer at its index among all the controls (`FormEditViewModel.DrawOrder`). It
  draws the windowed Command1 first in its place, which puts Command1 on top. #6536 changes this.
