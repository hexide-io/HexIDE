## Where VB6 puts a pasted OCX control: at the back (2026-12-08, #6515, design-time, IDE, SP6)

**Asked because** VB6 wrote every pasted copy first, in front of the controls the form already held, when #1481
measured a pasted CommandButton and a pasted Frame ([The TabIndex a new or pasted control takes](the-tabindex-a-new-or-pasted-control-takes.md)).
Then [the pasted RichTextBox's probe](a-pasted-richtextboxs-enabled-line.md) saved its copy after the box it came from.
HexIDE writes every pasted control first (#1481), so one of the two rules was missing a condition.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The forms:** a Standard EXE's `Form1` holding the blocks in the table's second column, in that order. The control
  copied or cut was at `Left = 360`, `Top = 240`, 2175 by 1335 twips. The two CommandButtons beside the RichTextBox
  were at `Left = 2760`, clear of it and of the paste.
- **The steps:** Shift+F7 opened the designer and a click selected the control. Ctrl+C or Ctrl+X, then Ctrl+V. Each copy
  asked "Do you want to create a control array?", answered No. A screenshot, then Ctrl+S, and the saved `.frm` was read.

| Case | `Form1`'s blocks, as read | The control | VB6 wrote |
|---|---|---|---|
| q1 | Command1 | Command1, copied | **Command2**, Command1 |
| q2 | Command1, RichTextBox1, Command2 | RichTextBox1, copied | Command1, RichTextBox1, Command2, **RichTextBox2** |
| q5 | Command1, RichTextBox1, Command2 | RichTextBox1, cut | Command1, Command2, **RichTextBox1** |
| q6 | ProgressBar1 (`MSComctlLib`) | ProgressBar1, copied | ProgressBar1, **ProgressBar2** |
| [#6384's case 1](a-pasted-richtextboxs-enabled-line.md) | RichTextBox1 | RichTextBox1, copied | RichTextBox1, **RichTextBox2** |

Every pasted control landed at `Left = 0`, `Top = 0`, over part of the control it came from.

**What the rows show:**
- **A pasted CommandButton goes in front,** written first, as #1481 measured. The screenshot showed the copy drawn over
  the button it came from.
- **A pasted RichTextBox or ProgressBar goes to the back,** written last: after the control it came from, and after
  every other control on the form (q2). Each screenshot showed the copy drawn under the control it came from.
- **A cut and paste goes to the back as well** (q5), so it isn't the copy that decides.
- **Two OCX libraries behaved alike.** The rows separate these two OCX controls from the CommandButton. Which other
  controls go to the back isn't settled: no other OCX class, and no project UserControl, was pasted.

**Also seen:**
- q1's copy kept its source's `Caption`, `Command1`.
- In q5 the cut renumbered Command2's `TabIndex` from 2 to 1, and the pasted box took 2, the next after the highest.
  [#1480's section](the-tabindex-a-new-or-pasted-control-takes.md) saw the same in passing.

**Not measured:**
- an OCX control drawn from the toolbox, rather than pasted;
- other OCX classes, a project UserControl, or a windowless OCX control;
- a paste into a Frame or PictureBox, or of several controls at once, mixing OCX and intrinsic ones.

**In HexIDE,** run at main `9acc53258` (Debug, Windows), with the same files and steps for q2, q5 and q6:
- **q2, q5 and q6:** HexIDE wrote the pasted control first, where VB6 wrote it last (#6515).
- **q1 wasn't run.** HexIDE's paste puts every pasted control in front (read in `FormEditViewModel.PasteControls`),
  which is where VB6 put Command2.
- **q5:** HexIDE left Command2's `TabIndex` at 2 and gave the pasted box 3, where VB6 closed the gap.
