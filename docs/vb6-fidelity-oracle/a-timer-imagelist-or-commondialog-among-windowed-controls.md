## A Timer, ImageList or CommonDialog stays among the windowed controls when a Label moves after them (2026-12-08, #6536, design-time, IDE, SP6)

**Asked because** of how VB6 writes a form's controls on save: every windowed control before every windowless one, as
[#1517's section](where-vb6s-designer-puts-a-controls-block.md) found.
- **What HexIDE did:** it moved a CommonDialog after the CommandButtons that followed it. HexIDE treats a control it
  doesn't draw (a Timer, an ImageList, a CommonDialog) as keeping its place in the list. The comment there says #1517
  didn't measure them.
- **What VB6 did:** in a paste case of oracle PR #6534 (q16), it kept the CommonDialog between the CommandButtons. The
  Timer and the ImageList hadn't been measured.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The forms:** each `Form1` listed Command1 (`TabIndex` 0, `Left = 360`, `Top = 240`), Label1 (1), the control in the
  table, and Command2 (2), in that order.
- **Why a paste:** Command1 was copied and pasted, answering No to the control-array question, only to give the form
  something to save. A pasted CommandButton goes first and moves nothing else (#1481).
- **Saving:** Ctrl+S, and the saved `.frm` was read.

| Case | The control between Label1 and Command2 | VB6 wrote |
|---|---|---|
| o1 | Timer1 (`VB.Timer`) | Command3, Command1, **Timer1**, Command2, Label1 |
| o2 | ImageList1 (`MSComctlLib.ImageList`) | Command3, Command1, **ImageList1**, Command2, Label1 |
| o3 | CommonDialog1 (`MSComDlg.CommonDialog`) | Command3, Command1, **CommonDialog1**, Command2, Label1 |

**What the rows show:**
- **Each of the three counts as windowed in the order VB6 writes,** though none has a window at run time. Each stayed
  between the CommandButtons, in its order among them, and the Label moved after all of them.
- **The CommonDialog row agrees with q16** of oracle PR #6534, where a CommonDialog had also been pasted.
- **Two libraries and the intrinsic Timer behaved alike.**

**Overturned:** HexIDE keeping such a control at its index among all the controls. Here that put it after Command2
(#6536).

**Not measured:**
- the order these controls are drawn in, in the designer;
- other controls HexIDE doesn't draw, beyond these three;
- the same order inside a Frame or PictureBox.

**In HexIDE,** at main `a9dceb3f3`:
- **Read, not run:** `FormEditViewModel` orders a container's drawn controls windowed first and keeps every undrawn
  one at its index (the comment "Nonvisual designer icons keep their slots").
- **Run:** q16 at main `064fb9426` wrote CommonDialog1 after Command2.
