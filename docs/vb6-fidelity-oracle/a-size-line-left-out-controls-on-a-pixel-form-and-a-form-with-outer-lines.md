## A size line left out: controls on a pixel form and on a form with outer lines (2026-12-09, #6229, IDE, SP6)

**Asked because** HexIDE gives VB6's defaults for a missing size line only on a twips form with no outer `Left`, `Top`,
`Width` or `Height` line. The page before measured two other form shapes,
[a pixel form and one with outer lines](a-size-line-left-out-more-controls-list-fonts-and-forms.md#a-size-line-left-out-more-controls-list-fonts-and-forms-2026-12-09-6229-ide-sp6),
but not the controls on them. Before those forms can take their own rows, the controls on them need theirs.

**The probe.** The same rig as the page before:
- VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The steps:** Shift+F7, then a click at `Left = 360`, `Top = 240`, then Ctrl+C and Ctrl+V, with No to the
  control-array question where it was asked. Then Ctrl+S, and the saved `.frm` was read back.
- **No run.** These are the values VB6 saved.

**The forms.** Each had `ClientLeft = 60`, `ClientTop = 345`, `Caption`, `LinkTopic` and `StartUpPosition = 3`, and no
Font block, so MS Sans Serif 8.25.
- **z4 and z6:** `ScaleMode = 3` (Pixel), with `ClientWidth = 7200`, `ClientHeight = 4500`, `ScaleWidth = 480` and
  `ScaleHeight = 300`.
- **z5 and z7:** a twips form with `Left = 1200`, `Top = 1200`, `Width = 8000` and `Height = 5000`, and no
  `ClientWidth` or `ClientHeight` line, as the page before's z3.

**The controls.** No `Width` or `Height` line, except that the ListBox and the ComboBoxes had a `Width`.
- **z4's lines were written as if in pixels:** `Command1` at 24, 16 and 145 by 89, the other controls at positions
  such as 184, 16, and `Width = 114` on the ListBox and the ComboBox.
- **z5, z6 and z7 were written in twips,** with `Width = 1710` where there was one.

**What was pasted:**
- **z4:** nothing. The click missed, and no dialog appeared, but Ctrl+S still rewrote the file.
- **z5:** `Command1` was copied, and `Command3` was pasted at 0, 0.
- **z6 and z7:** the click selected `Picture1`, and `Picture2` was pasted at 0, 0.

**z4 and z5:**

| Control | Lines left out | z4 saved (pixel form) | z5 saved (outer lines) |
|---|---|---|---|
| CommandButton | `Width`, `Height` | 1200 × 480 | 1200 × 480 |
| CheckBox | `Width`, `Height` | 1200 × 480 | 1200 × 480 |
| ListBox | `Height` | 450, and its `Width = 114` saved as 135 | 450 |
| ComboBox, Dropdown Combo | `Height` | 315 | 315 |
| HScrollBar | `Width`, `Height` | 1275 × 255 | 1275 × 255 |

**z6 and z7,** the same in both:

| Control | Lines left out | Saved |
|---|---|---|
| TextBox, Frame, Label, OptionButton, PictureBox, Image, Shape | `Width`, `Height` | 1200 × 480 each |
| VScrollBar | `Width`, `Height` | 255 × 1275 |
| ComboBox, Simple Combo | `Height` | 315 |
| ComboBox, Dropdown List | `Height` | 315 |
| DriveListBox, DirListBox, FileListBox | `Width`, `Height` | 1200 × 480 each |

- **Every value is the twips form's.** #6152's rows and the page before's z1 gave the same: 1200 × 480 for most
  classes, 450 for a ListBox in this font, 315 for each combo style, 1275 × 255 and 255 × 1275 for the scroll bars, and
  1200 × 480 for the file-system controls.
- **A `.frm` holds a control's lines in twips, whatever the form's `ScaleMode`.**
  - **z4's screenshot:** the controls written as if in pixels sat in the form's top left corner.
  - `Command2`, at 184, 16, showed as a button about 80 by 32 pixels, about 12 pixels in from the left.
  - `Command1`, at 24, 16 and 145 by 89, wasn't visible, which is why the click at 360, 240 missed it.
  - So z4's saved `Width = 1200` is 80 pixels, as on a twips form.
- **The ListBox's width:** z4's ListBox, read with `Width = 114`, under 8 pixels, was saved at 135, 9 pixels. z4's
  ComboBox, read with the same width, kept 114.
- **The forms:**
  - z4 and z6 kept their four `Client` lines and their `Scale` lines as read.
  - z5 and z7 both saved `ClientLeft = 1320`, `ClientTop = 1665`, `ClientWidth = 7755` and `ClientHeight = 4410`,
    the window less its frame as in z3. `Width = 8000` is 533 whole pixels, 7995, and 7995 − 240 = 7755.
  - z5 and z7 saved no outer `Left`, `Top`, `Width` or `Height` line, as z3 didn't.

**Not measured:**
- other fonts on these forms;
- a ListBox's minimum width beyond z4's one row, or what a run sees;
- controls inside a container on these forms;
- a `ScaleMode` other than 1 or 3;
- outer lines on a form with a menu, or with another border style.

**In HexIDE,** read at main `7f6fff745`, not run:
- **The reader takes a control's lines as twips on any form** (`FormDeserializer.cs:715-730`). The container's scale
  decides only how a fraction rounds to a whole twip.
- **No control on z4 to z7 gets these values.** `UsesMeasuredMissingSizes` (`FormDeserializer.cs:1195-1214`) is false
  for a `ScaleMode` other than twips and for a form with an outer `Left`, `Top`, `Width` or `Height` line. The same
  check keeps the page before's z2 and z3 forms from their client areas.
- **The ListBox's 135** wasn't checked in HexIDE.
