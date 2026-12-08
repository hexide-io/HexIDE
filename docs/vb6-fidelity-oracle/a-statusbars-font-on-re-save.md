## A StatusBar's Font on re-save: absent stays absent, and a block keeps its GUID (2026-12-08, #6554, IDE, SP6)

**Asked because** HexIDE's save changes a StatusBar's `Font` in three ways (#6554):
- it adds a block the file didn't have;
- it drops a block equal to MS Sans Serif 8.25, so a reload takes the form's font;
- it writes a block without its GUID.

The issue measured the font each bar got at run time, but not what VB6 writes when it saves the form again.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The form:** `Form1` held Command1 and an `MSComctlLib.StatusBar` with `Align = 2`, its size and `_Version = 393216`, and no `Panels` block. Both the form and the `.vbp` referenced `MSCOMCTL.OCX` 2.0.
- **The fonts:** the form's `Font` and the bar's varied by case, as the table gives. Each bar block was `BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}` with all seven fields.
- **The steps:** Command1 was copied and pasted, only to give the form something to save. Then Ctrl+S, and the saved file was read.

| Case | The form's Font | The bar's Font block, as read | VB6 saved the bar's Font as |
|---|---|---|---|
| s0 | none (MS Sans Serif 8.25) | none | **none** |
| s1 | Tahoma 8.25 | none | **none** |
| s2 | Courier New 9.75 | MS Sans Serif 8.25 | **the same block, GUID and all** |
| s3 | none (MS Sans Serif 8.25) | Arial 9.75 | **the same block, GUID and all** |
| s4 | Tahoma 8.25 | Tahoma 8.25 | **the same block, GUID and all** |

**What the rows show:**
- **A StatusBar's Font round-trips as it was read.** A bar with no block gets none, whatever the form's font (s1).
- **A block stays even when it matches a default:** MS Sans Serif 8.25 under a Courier form (s2), or the form's own font (s4).
- **The block keeps the StdFont GUID** in its `BeginProperty` line.
- **VB6 writes the bar's `Panels` block before its `Font` block** (s2 to s4).

**Also seen:**
- **VB6 added a `Panels` block** with `NumPanels = 1` and one empty `Panel1` to every bar, since none was read. Files VB6 writes always hold one, so this only shows on a hand-written file.
- **In the `.frm` and `.ctl` files under this repository's `corpus/` and `demo/` folders:** every ActiveX control's Font block carries the GUID, and every intrinsic VB control's is written without one. That's 11 ActiveX blocks over 10 classes, and 4 intrinsic blocks. Not every one of those files was saved by VB6.

**In HexIDE,** run at main `2c3e21a7f` (Debug, Windows), with the reader and writer on each input and on VB6's own saved file:
- **s1:** HexIDE writes a Tahoma block.
- **s2:** HexIDE drops the block.
- **s3 and s4:** HexIDE writes the block without its GUID, and before `Panels`.
- **s0:** unchanged.
- **The StatusBar is the only in-box class** HexIDE models a Font for. Every other ActiveX control's block is carried as text, so it keeps its GUID.
