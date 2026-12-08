## Which pasted controls go to the back, and where a drawn one goes (2026-12-08, #6515, design-time, IDE, SP6)

**Asked because** oracle PR #6519 found that VB6 writes a pasted RichTextBox or ProgressBar last, at the back of the
form, while a pasted CommandButton goes first (#1481). It left open which controls go to the back. It also left open
where an OCX control drawn from the toolbox goes.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The forms:** a Standard EXE's `Form1` holding the blocks in the table's second column, in that order.
  - The control copied was at `Left = 360`, `Top = 240`, 2175 by 1335 twips.
  - The CommonDialog's and the Timer's fixed icons were placed under the same click instead: at 1155, 660 and
    1185, 690.
  - The CommandButtons were at `Left = 2760`. The Label of q15 and q16 was at `Left = 2760`, `Top = 1680`.
  - q9's project also held `UserControl1.ctl`, an empty UserControl, with its instance `UserControl11` on the form.
- **The paste cases:** Shift+F7 opened the designer and a click selected the control. In q9 the Project Explorer's
  `Form1` was selected first. Then Ctrl+C and Ctrl+V. Each paste asked "Do you want to create a control array?",
  answered No. A screenshot, then Ctrl+S, and the saved `.frm` was read.
- **The drawn cases (q10, q11):** a double-click on the toolbox icon. That places a control of the default size in
  the middle of the form. Then Ctrl+S.

| Case | `Form1`'s blocks, as read | The control | VB6 wrote |
|---|---|---|---|
| q7 | Command1, CommonDialog1, Command2 | CommonDialog1 (`MSComDlg`), copied | Command1, CommonDialog1, Command2, **CommonDialog2** |
| q8b | Command1, Animation1, Command2 | Animation1 (`MSComCtl2`), copied | Command1, Animation1, Command2, **Animation2** |
| q9 | Command1, UserControl11, Command2 | UserControl11 (`Project1.UserControl1`), copied | Command1, UserControl11, Command2, **UserControl12** |
| q12 | Command1, Timer1, Command2 | Timer1, copied | **Timer2**, Command1, Timer1, Command2 |
| q14 | Command1, Text1, Command2 | Text1, copied | **Text2**, Command1, Text1, Command2 |
| q13 | Command1, Label1, Command2 | Label1, copied | Command1, Command2, **Label2**, Label1 |
| q15 | Command1, Label1, RichTextBox1, Command2 | RichTextBox1, copied | Command1, RichTextBox1, Command2, **RichTextBox2**, Label1 |
| q16 | Command1, Label1, CommonDialog1, Command2 | CommonDialog1, copied | Command1, CommonDialog1, Command2, **CommonDialog2**, Label1 |
| q10 | Command1, Command2 | a RichTextBox, drawn | **RichTextBox1**, Command1, Command2 |
| q11 | Command1, Command2 | a CommandButton, drawn | **Command3**, Command1, Command2 |

Every pasted control landed at `Left = 0`, `Top = 0`. The drawn RichTextBox landed at 1590, 1215, 1500 by 750 twips,
and the drawn CommandButton at 1740, 1350.

**What the rows show:**
- **Every ActiveX control pasted went behind every windowed control, and in front of the Labels.** That covers four
  OCX classes from three libraries and a project UserControl:
  - RichTextBox and ProgressBar, in oracle PR #6519;
  - CommonDialog and Animation, here.
  - q15 and q16 put a Label on the form, and the copy went before it. So it goes to the back of the windowed
    controls, not to the end of the file.
- **Every intrinsic control pasted went in front of its own kind.**
  - The CommandButton (#1481), the TextBox (q14) and the Timer (q12) were written first.
  - The Label (q13) was written first among the Labels.
- **VB6 writes every windowed control before every Label.** q13's Label1 was read between the two CommandButtons,
  and saved after both. q15 and q16 show the same. HexIDE already relies on this (the remarks on
  `FormEditViewModel.CarriedBelowInPlane`).
- **The CommonDialog counts as windowed in that order,** though it has no window at run time. In q16 it stayed
  between the CommandButtons, and the Label moved after it. A pasted one went with the windowed controls too.
- **A drawn control goes in front, OCX or not** (q10, q11). Only a paste sends an ActiveX control to the back.

**The rule the rows fit:**
- A pasted intrinsic control goes on top of its plane, windowed or windowless.
- A pasted ActiveX control, from an OCX or the project, goes to the bottom of the windowed plane.

Every intrinsic control here was in the `VB` library and every ActiveX one wasn't, so the rows can't say what VB6
decides by.

**Also seen:**
- **q16's file had a gap in its TabIndexes:** Command1 0, Label1 3, Command2 2. VB6 saved Label1 at 1, closing the
  gap on load.
- **q9's pasted UserControl12 took `TabIndex` 3,** the next after the highest.
- **An MSFlexGrid case (q8) didn't run.** Loading its project gave "Error accessing the system registry" on this
  machine, so MSComCtl2's Animation took its place.

**Not measured:**
- a paste into a Frame or PictureBox, or of several controls at once, mixing ActiveX and intrinsic ones;
- an ImageList or another OCX control with no window, besides the CommonDialog;
- where a Timer goes beside a Label, which would say whether it counts as windowed as the CommonDialog does;
- an Image, Shape or Line pasted. Each is windowless, like the Label.

**In HexIDE,** run at main `064fb9426` (Debug, Windows), with the same files and steps for q7, q9, q13 and q16:
- **q7:** HexIDE wrote the pasted CommonDialog2 first, where VB6 wrote it last of the windowed controls (#6515).
- **q9:** HexIDE wrote UserControl12 first too. It also gave the copy its source's `TabIndex` 1, so two controls share
  `TabIndex` 1.
- **q13:** HexIDE wrote what VB6 wrote: Command1, Command2, Label2, Label1.
- **q16:** HexIDE wrote CommonDialog2 first. It also moved CommonDialog1 after Command2, where VB6 kept it between the
  CommandButtons.
- **Not run:**
  - **q8b, q12, q14, q15:** HexIDE's paste puts every pasted control on top of its plane (read in
    `FormEditViewModel.PasteControls`). That's VB6's place for q12 and q14, and not for q8b or q15.
  - **q10, q11:** a control added from the toolbox goes on top of its plane (read at `FormEditViewModel.cs:1117`),
    which is where VB6 put both.
