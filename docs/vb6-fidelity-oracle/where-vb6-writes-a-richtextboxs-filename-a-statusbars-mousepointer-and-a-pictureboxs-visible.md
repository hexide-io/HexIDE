## Where VB6 writes a RichTextBox's FileName, a StatusBar's MousePointer, Font and OLEDropMode, and a PictureBox's Visible (2026-12-12, #6860, #6861, #6862, IDE, SP6)

**Asked because** HexIDE's re-saves of real projects moved these lines within their blocks. VB6 writes a control's lines
in an order of its own, whatever order it read them in, so a save by VB6 settles where each belongs.

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, a fresh vb6.exe for each case, each project loaded from
disk.
- **The files** were written by a script, with each line of interest placed somewhere VB6 wouldn't put it.
- **Each form or `.ctl` was saved with its own save:** Ctrl+S with its designer active. Where VB6 made another window the
  active one at load, Ctrl+F4 closed it first.
- **Each file was read before and after the save.**

### A RichTextBox's FileName

`a.rtf` sat beside the form, so loading the form loaded the file.

| Case | In the file | VB6 wrote, after the extender lines and extents |
|---|---|---|
| o1 | `_Version`, `Enabled = -1`, `MousePointer = 2`, `FileName = "a.rtf"` | `_Version`, `MousePointer`, `FileName`, `TextRTF = $"Form1.frx":0000` |
| o5 | `_Version`, then `FileName`, then every own property off its default, as in the saved corpus's RichTextBox1, and its Font block | `_Version`, `BackColor` … `OLEDragMode`, `OLEDropMode`, **`FileName`**, `TextRTF`, the Font block |

**So `FileName` comes just before `TextRTF`** in the box's own run, after `OLEDropMode`. That extends the order
[the RichTextBox page](in-box-controls-the-richtextbox.md) measured.
- **The other lines stayed as that page records.** o1's `Enabled` line was dropped, as that page's #6582 rule says for a
  box read with it.
- **VB6 made a new `.frx` record for `TextRTF`,** from the file it loaded.

### A StatusBar's MousePointer, Font and OLEDropMode

| Case | In the file, all before `_Version` | VB6 wrote |
|---|---|---|
| o2 | `MousePointer = 2` | `_Version`, the Panels block, `MousePointer` |
| o6 | `MousePointer = 2`, `OLEDropMode = 1`, a bold Arial Font block | `_Version`, the Panels block, `MousePointer`, the Font block, `OLEDropMode` |

**So all three follow the Panels block,** in the order `MousePointer`, Font, `OLEDropMode`. A Font after Panels was
already measured (#6554). This adds where the other two go around it.

### A PictureBox's Visible and Width

A PictureBox with `Visible = 0 'False` and `Width = 1455`, written with `Width` before `Visible`.

| Case | Where | VB6 wrote |
|---|---|---|
| o3 | inside a UserControl, the `.ctl` saved | `… Top, Visible, Width` |
| o4 | on a form, the `.frm` saved | `… Top, Visible, Width` |

**So `Visible` comes before `Width` in both,** the alphabetical order the in-box controls' lines follow.

**Not measured:**
- a StatusBar's `MouseIcon`, which needs a picture record;
- a StatusBar's `Enabled = 0` against these three;
- a RichTextBox's `FileName` naming a file that isn't there.

**In HexIDE,** read at main `25cd7dc60`, not run:
- **The RichTextBox's own run** (`RichTextBoxPersistence.cs:24-29`) has no `FileName`, so the line is written in the
  sorted extender run, ahead of `Height` (#6860).
- **The StatusBar writes `MousePointer` and `OLEDropMode` among its own properties,** before Panels, and an explicit Font
  after it (`FormSerializer.cs:827-852`, #6861).
- **Every block's sorted run puts `Visible` before `Width`** (`FormSerializer.cs:157-159`), as VB6 does. #6862 was
  closed on that.
