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

## The outer-line form's rounding and bounds, a pixel form's ListBox in other fonts, and the file lists with one size line (2026-12-10, #6229, IDE, SP6)

**Asked because** the section above left four things open before HexIDE can give the outer-line form its client area:
- whether its window is rounded to whole pixels by edge or by dimension;
- what a small or a very large window does;
- which rectangle wins when the `Client` lines are there too;
- whether `ClientLeft` and `ClientTop` matter.

Two rows from other pages were needed beside them:
- **a ListBox in another font on a pixel form,** which HexIDE's #6696 gives the twips form's value, reasoned and not
  measured;
- **the drive, folder and file lists with only one size line,** which #6660 left out.

**The probe.** The rig above:
- **VB6:** VB6.EXE 6.00.9782 (SP6), a fresh vb6.exe for each case, the project loaded from disk.
- **The guest's screen:** 1920 by 1200 at 96 DPI.
- **Round 4, cases o1 to o6, p1 and f1:** Shift+F7, a click at screen 237, 256, Ctrl+C, Ctrl+V, then Ctrl+S. A code
  window from the guest's last session lay over the designer, so the click missed and nothing was pasted. No dialog
  appeared, and Ctrl+S still rewrote each file, as z4's did above.
- **Round 5, cases r1 and r2:** only Shift+F7 and Ctrl+S, which also rewrote each file.
- **What was read:** each saved `.frm`. Nothing was run.

**The outer-line forms.** Each was twips, sizable with no `BorderStyle` line, titled `Form1`, with no menu and
`StartUpPosition = 3`. `Command1` was at 360, 240, 600 by 360.

| Case | Lines read | `ClientLeft`, `ClientTop`, `ClientWidth`, `ClientHeight` saved |
|---|---|---|
| o1 | `ClientLeft = 60`, `ClientTop = 345`, `Left = 1204`, `Top = 1209`, `Width = 8008`, `Height = 5003` | 1320, **1680**, **7770**, **4410** |
| r1 | `Left = 1207`, `Top = 1207`, `Width = 8001`, `Height = 5011`, no `Client` line | 1320, 1665, **7770**, **4440** |
| o2 | `Left = 1200`, `Top = 1200`, `Width = 8000`, `Height = 5000`, no `Client` line | 1320, 1665, 7755, 4410 |
| o5 | `ClientLeft = 60`, `ClientTop = 345`, `Left = 1200`, `Top = 1200`, `Width = 1800`, `Height = 1200` | 1320, 1665, 1560, 615 |
| o6 | `ClientLeft = 60`, `ClientTop = 345`, `Left = 1200`, `Top = 1200`, `Width = 30000`, `Height = 20000` | 1320, 1665, **28560**, **17415** |
| o3 | `Height = 5000`, `Left = 1200`, `Top = 1200`, `Width = 8000`, then `ClientHeight = 2010`, `ClientLeft = 60`, `ClientTop = 345`, `ClientWidth = 4800`, `ScaleHeight = 2010`, `ScaleWidth = 4800` | **60, 345, 4800, 2010** |
| o4 | the same ten lines in alphabetical order, as VB4 and VB5 wrote them | **60, 345, 4800, 2010** |

- **Every save wrote `ScaleWidth` and `ScaleHeight` equal to its client size,** and none kept an outer `Left`, `Top`,
  `Width` or `Height` line.
- **o3 and o4 each held a CheckBox with no size line.** Both saved it at 1200 × 480.

**VB6 rounds each edge of the window to a whole pixel, then takes the frame off.** At 15 twips a pixel:
- **left** = `Left` ÷ 15, rounded;
- **top** = `Top` ÷ 15, rounded;
- **right** = (`Left` + `Width`) ÷ 15, rounded;
- **bottom** = (`Top` + `Height`) ÷ 15, rounded.

Then `ClientLeft` = left × 15 + 120, `ClientTop` = top × 15 + 465, `ClientWidth` = (right − left) × 15 − 240 and
`ClientHeight` = (bottom − top) × 15 − 585. The 120, 465, 240 and 585 are this frame's, as in the section above.

| Case | left, top, right, bottom in pixels | Rule | Saved |
|---|---|---|---|
| o1 | 80.27 → 80, 80.6 → **81**, 614.13 → 614, 414.13 → 414 | 1320, 1680, 7770, 4410 | 1320, 1680, 7770, 4410 |
| r1 | 80.47 → 80, 80.47 → 80, 613.87 → **614**, 414.53 → **415** | 1320, 1665, 7770, 4440 | 1320, 1665, 7770, 4440 |

- **Rounding each dimension alone fails three of the four sizes:**
  - o1's `Height = 5003`, 333.53 pixels, would give 334 and 4425, not 4410;
  - r1's `Width = 8001`, 533.4, would give 533 and 7755, not 7770;
  - r1's `Height = 5011`, 334.07, would give 334 and 4425, not 4440.
- **Truncating each dimension** fails o1's width: 533 and 7755, not 7770.
- **The obvious guess,** from z5's `Width = 8000` saved as 533 pixels, was a dimension rounded or truncated. Only the
  edges fit all four.
- **Not separated:** whether an edge exactly half-way rounds up. With whole twips at 15 a pixel, no edge falls there.

**`ClientLeft` and `ClientTop` lines don't matter on an outer-line form:** o2, with neither, saved what z5 and z7 did
with both.

**The `Client` lines win whenever all four are there, in either order.** o3 put them after the outer lines and o4
before, and both kept them as read, `ClientLeft` and `ClientTop` included. That's what
[the page on both rectangles](a-form-that-declares-both-rectangles.md#a-form-that-declares-both-rectangles-2026-11-21-21-ide-sp6)
found on a Fixed Dialog. These two are sizable.

**Small and large windows:**
- **o5's 120 by 80 pixel window kept its size:** a client area of 104 by 41 pixels.
- **o6's window stopped at the guest's screen.** 28560 + 240 is 28800, 1920 pixels, and 17415 + 585 is 18000, 1200
  pixels. A typed size stops the same way, in
  [a form's Width and Height on a second screen size](a-forms-width-and-height-on-a-second-screen-size.md#a-forms-width-and-height-typed-out-of-range-on-a-second-screen-size-2026-12-07-6140-design-time-ide-sp6).
  Its `ClientLeft` and `ClientTop` stayed 1320 and 1665, so the window wasn't moved back onto the screen.

**p1, a pixel form's ListBox in other fonts.** z6's form lines, with `ScaleMode = 3`, and two ListBoxes at
`Width = 1200` with no `Height` line:

| ListBox font | `Height` saved | On a twips form, the page before |
|---|---|---|
| Times New Roman 18 | 465 | 465 |
| Small Fonts 6.75 | 390 | 390 |

**f1, the drive, folder and file lists with one size line.** A twips form with all four `Client` lines and no Font
block:

| Control | Line read | Saved `Width`, `Height` |
|---|---|---|
| DirListBox | `Width = 2000` | 2000, **480** |
| FileListBox | `Width = 2000` | 2000, **480** |
| DriveListBox | `Width = 2000` | 2000, **480**, as [#6649's page](a-listboxs-narrowest-width.md#a-listboxs-narrowest-width-2026-12-09-6649-ide-and-make-sp6) found at `Width = 114` |
| DriveListBox | `Height = 1000` | **1200**, 1000 |
| DirListBox | `Height = 1000` | **1200**, 1000 |
| FileListBox | `Height = 1000` | **1200**, **870** |

So a missing line takes the value it takes when both are missing, 1200 or 480. The FileListBox's 870 is the next
table's.

**r2, a FileListBox's `Height`.** Eight FileListBoxes at `Width = 1200` on a twips form, in MS Sans Serif 8.25:

| `Height` read, pixels | Saved | Pixels |
|---|---|---|
| 495, 33 | 480 | 32 |
| 600, 40 | 480 | 32 |
| 700, 46.67 | 675 | 45 |
| 800, 53.33 | 675 | 45 |
| 900, 60 | 870 | 58 |
| 1000, 66.67 (f1, and #6649's page) | 870 | 58 |
| 1100, 73.33 | 1065 | 71 |
| 1200, 80 | 1065 | 71 |
| 1500, 100 | 1455 | 97 |

- **Each saved height is the tallest 6 + 13 × n pixels not above the height read,** n whole rows of this font's 13
  pixels. All nine rows fit it, from n = 2 to n = 7.
- **A ListBox's rows in this font** snap to 4 + 13 × n
  ([#6227's page](a-listboxs-loaded-height-in-whole-rows.md#a-listboxs-loaded-height-in-whole-rows-2026-12-07-6227-ide-sp6)), so the file list carries two pixels more.
- **A DirListBox and a DriveListBox at `Height = 1000` kept 1000** (f1).

**Not measured:**
- the outer-line form with another border style, no title bar, or a menu;
- an outer-line form with only some of the four outer lines;
- a screen or DPI other than this guest's, and a window larger than the screen in one dimension only;
- a pixel or user `ScaleMode` beside outer lines;
- the file lists with one size line in another font, in a container, or on a pixel form;
- a FileListBox's `Height` under 33 pixels, in another font, in a container, on a pixel form, or in a run.

**In HexIDE,** read at main `b7bdfcc91`, not run:
- **The outer lines are kept beside the model,** as offsets from the client rectangle (`FormDeserializer.cs:509-531`
  and `:884-898`), so a save writes them back. VB6 writes none.
- **The client rectangle comes only from the `Client` lines,** and `UsesMeasuredMissingSizes` (`:1225-1245`) is false
  for a form with an outer line. So o2's form gets no client size, and o3's and o4's CheckBox holds 0 on each axis.
- **The file lists take 1200 and 480 only when both lines are missing** (`:1275-1276`). With one line, the other holds
  0.
- **No FileListBox `Height` is snapped at load.** `Height = 1000` loads and saves as 1000.
- **p1's two heights** are what #6696, not merged, would give: `ListBoxRowHeights.DefaultHeightTwips` makes 60 + 405
  and 60 + 2 × 165.
