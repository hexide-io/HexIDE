## A control's minimum size (2026-11-16, #4071)

**Asked because** #589's measurement found that `Command1.Width = 0` and `= 30` both read back 75, and `Height = 0` and
`= 100` both read back 195. That fits a constant floor, but it fits other rules too. These rows were chosen to tell the
candidates apart: values either side of the floor, a larger font, a TextBox, and pixel `ScaleMode`.

**How.** The same harness as #589's measurement, "A negative or zero control size" (PR #4069): `Load Form1` from
`Sub Main`, then each assignment followed by a read, under `On Error Resume Next`, written to a file. The form held
`Command1` (MS Sans Serif 8), `Command4` (MS Sans Serif 24, set in the `.frm`), `Label1` and `Text1`. Built with
`VB6.EXE /make` native and p-code, SP6 (6.00.9782, MSVBVM60 6.00.9848), the guest at 96 dpi:
`Screen.TwipsPerPixelX` and `Y` read 15. **Native and p-code agreed on all 81 rows of the two runs.**

### What came back (twips unless stated)

| Control | Assigned | Read back |
|---|---|---|
| `Command1`, 8 pt, `Width` | 0, 1, 7, 8, 15, 30, 45, 60, 66, **67** | **75** |
| | **68**, 69, 74, 75, 76, 80, 89, 90, 91, 100 | as assigned |
| `Command1`, 8 pt, `Height` | 0, 1, 15, 150, 180, **187** | **195** |
| | **188**, 189, 194, 195, 196, 200, 209, 210, 211 | as assigned |
| `Command4`, 24 pt, `Width` | 0, 1, 210, 225, **232** | **240** |
| | **233**, 239 | as assigned |
| `Command4`, 24 pt, `Height` | 0, 1, 540, **547** | **555** |
| | **548**, 554 | as assigned |
| `Label1`, `Width` | 0, 1, **7** | **15** |
| | **8**, 14, 15, 16, 20 | as assigned |
| `Text1`, 8 pt | `Width = 0`, `Height = 0` | 150, 285 |
| `Command1` after `FontSize = 24`, then `Width = 0` | | 240 × **555**: its `Height`, 495 before, rose too |
| the same, with `Caption = ""`, then `Width = 0` | | 240 |
| `Form1.ScaleMode = 3` (pixels), 8 pt `Command1` | `Width = 0`, `Height = 0` | 5, 13 (pixels) |
| | `Width = 5.5` | 5.466667, which is 82 twips |
| | `Label1.Width = 0` | 1 |
| | `Command1.Width = -1` | Err 380 |
| `Form1.ScaleMode = 3`, `Command1` at 24 pt | `Width = 0`, `Height = 0`, `Width = 5.5` | 16, 37, 16 |

### The rule these rows support

**The size is rounded to whole pixels, half up. If the rounded size is below the control's minimum, the minimum is
stored. Otherwise the value assigned is kept exactly, without snapping.**

Every row above fits it:
- 67 twips is 4.47 px, which rounds to 4, below 5, so 75 is stored. 68 is 4.53 px, rounds to 5, and stays 68.
- Height 187 is 12.47 px against a minimum of 13; 188 is 12.53.
- At 24 pt, 232 and 233 straddle 15.5 px against 16; 547 and 548 straddle 36.5 against 37.
- The Label's 7 and 8 straddle half a pixel against 1.

**The minimum follows the control's font, not its caption.** A CommandButton's is 5 × 13 px at 8 pt and 16 × 37 px at
24 pt, and the empty caption gave the same 240. A TextBox's is 10 × 19 px at 8 pt, and a Label's is 1 px.

**Changing either dimension enforces both.** After `FontSize = 24`, assigning `Width` also raised a `Height` of 495
(33 px) to 555 (37 px).

**This overturns a reading of #589's rows.** "Raised to a floor of 75 × 195" was true of the values asked, but a
constant floor would have turned 74 into 75, and VB6 keeps 74. The values to implement are the minimum in pixels for
the control's font, not 75 and 195.

**Not measured:**
- how the minimum is computed from the font, beyond the two sizes of MS Sans Serif;
- other controls' minimums;
- other dpi settings;
- whether a `.frm` value below the minimum is enforced when the form loads. #589's `Height = 0` read 0 after loading,
  and only an assignment raised it. (Measured on 2026-12-23, below.)

The probe script is the harness above with these statements; the tables are its whole output.

### Fifteen controls, and a size under 0 (2026-12-22, #7967, `/make`, native and p-code, SP6)

**The question.** The rule above was measured on three controls. Do the others follow it, and what do they do with a negative size?
(hexide-docs, sitting 9. Each control's Width and Height, 72 sizes or more from 1 twip up, and 12 round 0, in the default font.)

**The same rule holds: the size is rounded to whole pixels, half up, and one that reaches the minimum keeps its twips.** The minimums, in
twips:

| Control | Width | Height |
|---|---|---|
| PictureBox, Frame, Shape, Image | 15 | 15 |
| TextBox | 150 | 285 |
| CheckBox, OptionButton | 75 | 195 |
| HScrollBar, VScrollBar | 30 | 30 |
| ComboBox | 390 | read-only |
| DriveListBox | 270 | read-only |
| ListBox | 135 | 255 |
| DirListBox | 135 | 315 |
| FileListBox | 105 | 90 |

So a TextBox takes 143, which rounds to 10 pixels, and turns 142 into 150.

**A size under 0 is 380, and changes nothing. It's judged after rounding to whole twips, half to even:** 0, 0.4, -0.4 and **-0.5** are
taken, as 0, and -0.6, -1, -7, -8, -15 and -100 are 380. All 30 dimensions, the CommandButton's and Label's among them, gave the same.
`Move` with a negative size is 5, and -0.4 counts as negative there: a PictureBox and a CommandButton each refused it.

**The three lists' heights fit whole rows when they're assigned,** as they do at load:

| Asked for | ListBox | DirListBox | FileListBox |
|---|---|---|---|
| 465 | 450 | 315 | 285 |
| 600 | 450 | 540 | 480 |
| 1000 | 840 | 990 | 870 |
| 1500 | 1425 | 1440 | 1455 |
| 2000 | 1815 | 1890 | 1845 |
| 3000 | 2985 | 3015 | 2820 |
| 4000 | 3960 | 3915 | 3990 |

- A size within a pixel of the smallest keeps its twips here too: 248 and 262 on a ListBox, 308 on a DirListBox.
- **With `IntegralHeight = False`** a ListBox kept every height it was given from 307 up.

### Moving a control applies its minimum too, and loading one doesn't (2026-12-23, #7911, `/make`, native and p-code, SP6)

**The question.** #4071 left open whether a `.frm` value below the minimum is enforced. [A control's position at run
time](a-controls-position-at-run-time.md) had a TextBox on a Pixel form go from 81 twips to 150 with no size assigned. Which statement did it?

**The probe.** Each control is saved smaller than its minimum, then read, moved and read again. Both builds logged the same.

| Control | Loaded | After `Left = Left`, and after `Left = 100` |
|---|---|---|
| TextBox | 81 x 60 | 150 x 285 |
| CommandButton, CheckBox | 30 x 60 | 75 x 195 |
| HScrollBar | 15 x 15 | 30 x 30 |
| ComboBox | 60 x 315 | 390 x 315 |
| ListBox, saved 60 x 60 | **135 x 255** | 135 x 255 |
| Label, PictureBox, Frame | 8 x 8 | 8 x 8 |

| One statement on a TextBox loaded 81 x 60 | Its size afterwards |
|---|---|
| `Left = 100`, `Top = 200`, `Move 100` | 150 x 285 |
| `Height = 400` | 150 x 400 |
| `Visible = False`, `Enabled = False`, `Text = "x"`, `FontSize = 8.25` | 81 x 60 |

**On the Pixel form,** `Text1.Width` reads 5.4 as loaded and 10 straight after `Text1.Left = 10.5`. With only `ScaleMode = 1`
assigned it reads 81, and 150 once `Top` is.

- **Loading enforces nothing,** except on a ListBox, which is fitted as it loads.
- **Any move or resize enforces both dimensions,** even one to where the control already is.

HexIDE enforced it only when a size was assigned ([#7911](https://github.com/hexide-io/HexIDE/issues/7911)).
