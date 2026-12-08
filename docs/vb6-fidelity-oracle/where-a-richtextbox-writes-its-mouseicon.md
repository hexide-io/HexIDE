## Where a RichTextBox writes its MouseIcon: after TextRTF, before Font (2026-12-08, #6571, IDE, SP6)

**Asked because** HexIDE moves a RichTextBox's `MouseIcon` line up among `Height`, `Left`, `TabIndex`, `Top` and
`Width`, and its `.frx` record ahead of `TextRTF`'s (#6571). The VB6-written original had `TextRTF` first.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The form:** `Form1` held Command1 and a `RichTextLib.RichTextBox` (RICHTX32.OCX 1.2, `_Version = 393217`) with
  `Enabled = -1 'True`, `MousePointer = 99`, `TextRTF` and `MouseIcon` in the order the table gives.
- **The `.frx`:** `TextRTF`'s record at 0, then at `005F` a 32 by 32, 4-bit icon as a PropertyBag object record: a
  DWORD length, StdPicture's CLSID, then `lt\0\0`, a DWORD length and the `.ico` file.
- **The steps:** Command1 was copied and pasted, only to give the form something to save. Then Ctrl+S, and the saved
  file was read.

| Case | The box's lines, as read | VB6 wrote |
|---|---|---|
| m1 | `MousePointer`, `TextRTF`, `MouseIcon` | `MousePointer`, `TextRTF` at `0000`, `MouseIcon` at `007F` |
| m2 | `MouseIcon`, `MousePointer`, `TextRTF` | the same as m1 |
| m3 | `MouseIcon`, `MousePointer`, a GUID'd `Font` block (Arial 9.75), `TextRTF` | the same, then the `Font` block |

**What the rows show:**
- **The control fixes the order, not the file:** `MousePointer`, `TextRTF`, `MouseIcon`, then `Font`, however the
  lines were read.
- **The records follow the lines:** `TextRTF`'s first, then `MouseIcon`'s.
- **VB6 rewrote `TextRTF`'s record:** it grew from 95 bytes to 127, so `MouseIcon`'s offset moved from `005F` to
  `007F`.

**Also seen:**
- **Two icons that didn't load.** Before these runs, VB6 loaded two other icons as no picture, and then wrote no
  `MouseIcon` line at all:
  - a 32-bit BMP icon with alpha, in the same PropertyBag record;
  - a PNG-compressed icon, in an intrinsic control's bare `lt` record.
- **No `Enabled` line.** VB6 wrote none for the box in m1 to m3, or in #6570's RightMargin cases on the same rig,
  though every input had `Enabled = -1 'True`.
  - That disagrees with
    [A pasted RichTextBox's Enabled line on save](a-pasted-richtextboxs-enabled-line.md#a-pasted-richtextboxs-enabled-line-on-save-2026-12-08-6384-design-time-ide-sp6),
    which saw VB6 write `Enabled` on every save. There the box itself was copied; here Command1 was.
  - Measured, but no rule I'd defend yet. It needs its own probe.

**In HexIDE,** read at main `2c3e21a7f`, not run: `RichTextBoxPersistence`'s own order has no `MouseIcon`, so the line
is written in the sorted run among the extender's properties. That's #6571's report.
