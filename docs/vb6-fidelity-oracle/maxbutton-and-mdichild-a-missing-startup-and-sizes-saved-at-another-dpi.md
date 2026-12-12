## MaxButton and MDIChild, a project file with no Type or Startup, and sizes saved at another DPI (2026-12-12, #6859, #6863, IDE, SP6)

**Asked because** HexIDE's re-saves of real projects changed these lines, and each one could have been VB6's own
change or HexIDE's:
- `MDIChild` written before `MaxButton` (#6859);
- a `.vbp` with no `Startup` line gaining one (#6863);
- a pixel form's `ScaleWidth` and `ScaleHeight` multiplied by 0.8;
- a FileListBox's or a Label's `Height` changed.

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, a fresh vb6.exe for each case, each project loaded from
disk.
- **The files** were written by a script, with CRLF line ends and no `.frx`.
- **The forms** were saved with their own save: Ctrl+S with the form's designer active. The project files were saved with
  File > Save Project.
- **Each file was read before and after the save:** size, timestamp and SHA-256. The guest's display ran at 96 DPI; r4
  agrees.

### MaxButton and MDIChild

The child form of #6859's repro: a Standard EXE whose startup object is an MDIForm, and an MDI child form with
`MaxButton = 0` and `MDIChild = -1`.

| Case | Lines in the file | VB6 wrote |
|---|---|---|
| r1 | `MaxButton`, then `MDIChild` | `MaxButton`, then `MDIChild` |
| r2 | `MDIChild`, then `MaxButton` | `MaxButton`, then `MDIChild`: the same 585 bytes as r1 |

**So VB6 writes these two in its own order, whatever order it read them in.** Its only other change was the space it
writes after the name on the `Begin` line.

**In the probe:** VB6 opened the MDIForm's code window and made it the active one, though the `.vbw` asked for only the
child's designer. Ctrl+S then saved the MDIForm, so the code window was closed first with Ctrl+F4.

### A project file with no Type or Startup line

Save Project with nothing edited. Each `.vbp` held only the lines below, and VB6 rewrote it as its full project file.

| Case | Lines in the `.vbp` | VB6 wrote |
|---|---|---|
| t1 | two `Form=` lines and `Name` | `Type=Exe`, `IconForm="Form1"`, `Startup="Form1"` |
| t2 | one `Module=` line and `Name` | `Type=Exe`, `Startup="Sub Main"`, no `IconForm` |
| t3 | `Type=Exe`, a form, a module and `Name` | `IconForm="Form1"`, `Startup="Form1"` |
| r3 | `Type=Exe`, two forms, `IconForm="Form2"` and `Name` | `IconForm="Form2"` kept, `Startup="Form1"` |

**So a project with no `Startup` line gets its first form,** or `Sub Main` when it has no form, and `IconForm` names the
first form unless the file already names one.

### Sizes saved at another DPI

| Case | In the file | VB6 wrote |
|---|---|---|
| r4 | a `ScaleMode = 3` (pixel) form as a 120-DPI machine saves it: `ClientWidth` 4800 and `ClientHeight` 3600 twips, `ScaleWidth` 400 and `ScaleHeight` 300 | `ScaleWidth` 320 and `ScaleHeight` 240. The client size stayed as it was |
| r5 | a FileListBox with `Height` 1000 | 870 |
| r5 | a FileListBox with `Height` 1500 | 1455 |
| r5 | a Label with `AutoSize = -1` and `Height` 1000 | 1000, unchanged |

**So** a pixel form's scale is the client size in pixels at the DPI of the machine that saves it, and 0.8 is 96/120. A
FileListBox's height is cut to whole rows of its font, here the default font at 96 DPI. An AutoSize Label kept the
height its file gave, as loaded and saved.

**Also seen:** r4 and r5 gained an empty `Form_Load` procedure, because the form's code window was open in the probe.

**Not measured:**
- a FileListBox with a font of its own, and the row height at another DPI;
- an AutoSize Label whose caption or font changes;
- a pixel form saved at 96 DPI and loaded at 120;
- `Startup` in a project type other than Standard EXE.

**In HexIDE,** read at main `25cd7dc60`, not run:
- **The form writer writes properties in its component class's order** (`FormSerializer.cs:399`). #6859 found it writes
  `MDIChild` before `MaxButton`.
- **#6863 found** a one-form `.vbp` with no `Startup` saved with `Startup` and no `IconForm`. The rows above give the
  form both.
