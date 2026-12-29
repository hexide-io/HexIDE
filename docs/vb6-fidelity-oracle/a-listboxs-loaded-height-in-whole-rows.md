## A ListBox's loaded Height, in whole rows (2026-12-07, #6227, IDE, SP6)

**Asked because** a ListBox loaded from `Height = 765` held and saved 645 in VB6, three whole rows in MS Sans Serif
8.25 ([A control or a form with a size line left out](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-control-or-a-form-with-a-size-line-left-out-2026-12-03-6152-and-6147-ide-sp6),
"Found along the way"). HexIDE keeps the file's 765 (#6227). One height doesn't say how VB6 picks the rows: whether
it rounds or truncates, what a height under one row does, and whether a height already on a row is kept.

**The probe.** VB6 SP6 (VB6.EXE 6.00.9782) in a clone of the oracle guest, at 15 twips a pixel.
- **The forms:** two twips forms of ListBoxes, each box 1500 wide and given a `Height` line. The form's font is MS Sans
  Serif 8.25, and so is each box's unless the row says Arial 12, which the box's own Font block gave it.
- **The run:** each form was loaded from disk in a fresh vb6.exe in the guest's console session. F5 ran a
  `Form_Load` that wrote each box's `Height` and font to a file, then unloaded the form. Ctrl+S then saved the form in
  place, and the saved file was read.
- **Row heights,** from the earlier measurements: 13 pixels (195 twips) in MS Sans Serif 8.25 and 18 (270) in Arial 12
  for a plain list, and 15 (225) in MS Sans Serif 8.25 for a checkbox list
  ([A control or a form with a size line left out](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-control-or-a-form-with-a-size-line-left-out-2026-12-03-6152-and-6147-ide-sp6)).

| The ListBox | Font | `Height` in the file | In pixels | Read at run time, and saved |
|---|---|---|---|---|
| plain | MS Sans Serif 8.25 | 150 | 10 | **255** |
| plain | MS Sans Serif 8.25 | 248 | 16.53 | 248 |
| plain | MS Sans Serif 8.25 | 254 | 16.93 | 254 |
| plain | MS Sans Serif 8.25 | 260 | 17.33 | 260 |
| plain | MS Sans Serif 8.25 | 640 | 42.67 | 640 |
| plain | MS Sans Serif 8.25 | 645 | 43 | 645 |
| plain | MS Sans Serif 8.25 | 652 | 43.47 | 652 |
| plain | MS Sans Serif 8.25 | 658 | 43.87 | **645** |
| plain | MS Sans Serif 8.25 | 1000 | 66.67 | **840** |
| plain | Arial 12 | 200 | 13.33 | **330** |
| plain | Arial 12 | 335 | 22.33 | 335 |
| plain | Arial 12 | 765 | 51 | **600** |
| plain | Arial 12 | 1100 | 73.33 | **870** |
| `IntegralHeight = False` | MS Sans Serif 8.25 | 150 | 10 | 150 |
| `IntegralHeight = False` | MS Sans Serif 8.25 | 765 | 51 | 765 |
| `Style = 1` (Checkbox) | MS Sans Serif 8.25 | 740 | 49.33 | 740 |
| `Style = 1` (Checkbox) | MS Sans Serif 8.25 | 765 | 51 | **735** |

The run read the value the save wrote, in all 17 rows.

**The rule every row fits.** Reasoned from these 17 rows; nothing here reads how Windows or VB6 computes it.
1. **The height is rounded to whole pixels.** 248 twips is 16.53 pixels and counts as 17.
2. **Four of those pixels are the border,** 60 twips, as in the rows measured with no `Height` line. The rest is the
   list's inside.
3. **If the inside holds a whole number of rows, at least one, the file's height is kept,** even where it isn't whole
   pixels: 254 is 17 pixels, 13 inside, one row of 13, and stayed 254.
4. **Otherwise the list keeps the whole rows that fit, and at least one,** and its height becomes 4 pixels plus those
   rows: 765 is 51 pixels, 47 inside, three rows of 13, so 43 pixels, 645 twips. Under one row, it grows to one: 150
   became 255.

The checkbox list follows the same rule with its 15-pixel row: 740 is 49 pixels, 45 inside, three rows, and stayed. So
do the rows with no `Height` line, applied to 480: 32 pixels, 28 inside, two rows of 13 (450), or one of 18 in Arial 12
(330).

**What was overturned.**
- **The obvious guess was whole rows in twips:** 60 plus `(Height − 60) \ 195` rows of 195, at least one. It fits 765
  and 1000, but it gives 255 for 254 and 450 for 640, and 645 for 652. VB6 kept all three.
- **Truncating to pixels instead of rounding** would make 248 16 pixels and 640 42, which snap to 255 and 450. VB6 kept
  both, so it rounds.

**`IntegralHeight = False`** kept the file's height, under one row too.

**Not measured:**
- a height whose pixels end in exactly a half: no whole number of twips does at 15 twips a pixel (reasoned);
- another DPI, where a pixel isn't 15 twips;
- `Appearance = 0` or `BorderStyle = 0`, whose border may not be 4 pixels;
- a ListBox in a Frame or PictureBox, with `Columns`, or with `MultiSelect`;
- fonts other than MS Sans Serif 8.25 and Arial 12, and a checkbox list in Arial 12;
- `Height` set from code at run time, and resizing in VB6's designer.

**In HexIDE,** read at main `3d3eb79d1`, not run: `FormDeserializer` snaps only a Simple Combo's loaded `Height` to
whole rows (#1655). A ListBox keeps the file's height (#6227).

### A fractional size line, and a readable line followed by a refused one (2026-12-22, #6665, `/make` and IDE, SP6)

**The question.** #6665's first round snapped a ListBox's loaded `Height` and widened a narrow Simple Combo only when
the saved line held whole twips, and its review found that a refused duplicate line changed the answer. What does VB6 do
with a fractional line, and with a readable line followed by a refused one?

**The probe.** Form-level controls in MS Sans Serif 8.25 on a twips form, in VB6 SP6 on the guest's console at 96 dpi.
- **frac6665,** `/make`, native code and p-code: Simple Combos (`Style = 1`) saved at `Width = 114.5`, `382.4` and
  `382.6`, and ListBoxes with `MultiSelect` 0, 1 and 2 saved at `Height = 1000.5`. Each was read at load and once
  shown. Native and p-code logged the same lines, and both reads agreed.
- **dup6665,** the same controls with a readable line, then a refused one: `Width = 114.5` then `Width = False` on the
  Simple Combo, and `Height = 1000.5` then `Height = False` on each ListBox.
  - Built with `/make`, native and p-code.
  - Opened in VB6's IDE: a fresh vb6.exe, Form1's designer, OK on the load box, then Save Form1.frm As.

| Control | Saved line or lines | Read with `/make` | Saved by the IDE |
|---|---|---|---|
| Simple Combo | `Width = 114.5` | 390 | |
| Simple Combo | `Width = 382.4` (25.49 px) | 390 | |
| Simple Combo | `Width = 382.6` (25.51 px) | **383** | |
| ListBox, `MultiSelect` 0, 1 or 2 | `Height = 1000.5` | 840 | |
| Simple Combo | `Width = 114.5`, then `Width = False` | **the form isn't built** | `Width = 390` |
| ListBox, `MultiSelect` 0, 1 or 2 | `Height = 1000.5`, then `Height = False` | **the form isn't built** | `Height = 840` |

For dup6665, `/make` failed both ways with "Errors during load", and `Form1.log` held one line for each refused line, as
"Line 19: Property Width in Combo1 had an invalid value.". The IDE showed the load box when the designer opened, and
wrote the same four lines to `Form1.log`.

**What the rows show:**
- **A fractional line is snapped and widened like a whole one.** Each row fits VB6 first making the line whole twips,
  as [a fractional position](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-fractional-position-in-twips-and-in-a-container-that-isnt-twips-2026-11-21-4988-make-sp6)
  found (a Single, then half to even), then applying the rule:
  - 114.5 to 114, under 26 pixels, so 390;
  - 382.4 to 382 (25.47 px), so 390;
  - 382.6 to 383 (25.53 px), kept;
  - 1000.5 to 1000, which snaps to 840, as 1000 does above.
- **A refused line after a readable one leaves the readable value in force** in VB6's designer. The snap and the
  widening still apply to it, and it's what Save writes. `/make` refuses the whole form instead, so a program can't run
  from such a file.
- **`MultiSelect` 1 and 2 snap as 0 does here,** as #6665's earlier rows found for whole lines.

**Not measured:** a fractional line on a pixel or user scale, the refused line first then the readable one, other
classes, and any scaling but 96 dpi.

### A fractional `Height` on the other ListBox shapes (2026-12-22, #7707, `/make` and IDE, SP6)

**The question.** The section above has a fractional `Height` for a plain list in the default font on a twips form. Do a
checkbox list, `Columns = 2`, other fonts and forms on other scales treat one the same way?

**The probe.** VB6 SP6 (6.00.9782) on the Win10 guest's console at 96 dpi. Every list is on the form itself.
- **The twips form,** seven shapes, each as three lists:
  - `Height = 1000`, the control;
  - `Height = 1000.5`;
  - a fraction that rounds to a height already holding whole rows, so a list that's fitted keeps it.
- **Forms on all eight scales** (`ScaleMode` 0 to 7, with 2 twips to a unit down for 0): plain lists in MS Sans Serif 8.25
  as 652.9, 652.5, 651.5, 650.9 and 1000.5, and a CommandButton at `Left = 121.5`, `Top = 1801.5`, `Width = 1201.5` and
  `Height = 375.9`. 652.9 tells rounding from truncating: 653 twips is 44 pixels and is fitted to 645, where 652 is 43
  and stays.
- **`/make`,** native code and p-code: each value was read at load, and each `Height` again once shown.
- **The IDE:** in a fresh vb6.exe, open Form1's designer, then Save Form1.frm As.
- **With `Height = False` after each fractional line:** the twips form, and a pixel, a point and a user-scale form.

| The list | Row, px | 1000 | 1000.5 | The fraction that fits |
|---|---|---|---|---|
| plain, MS Sans Serif 8.25 | 13 | 840 | 840 | 650.5 → 650 |
| `Style = 1` (Checkbox) | 15 | 960 | 960 | 740.5 → 740 |
| `Columns = 2` | 13 | 840 | 840 | 650.5 → 650 |
| Small Fonts 6.75 | 11 | 885 | 885 | 395.5 → **396** |
| Small Fonts 5.25 | 8 | 900 | 900 | 425.5 → **426** |
| Small Fonts 3.75 | 6 | 960 | 960 | 335.5 → **336** |
| Times New Roman 18 | 27 | 870 | 870 | 470.5 → 470 |

| The form's scale | List 652.9 | 652.5 | 651.5 | 650.9 | 1000.5 | Button `Left` 121.5 | `Top` 1801.5 | `Width` 1201.5 | `Height` 375.9 |
|---|---|---|---|---|---|---|---|---|---|
| twips (1) | **645** | 652 | **652** | **651** | 840 | **122** | **1802** | **1202** | **376** |
| each of the other seven (0, 2 to 7) | 652 | 652 | 651 | 650 | 840 | 121 | 1801 | 1201 | 375 |

All values are twips. A program on a form that isn't twips reads them in the form's own unit, such as 56 pixels for 840
twips, and `ScaleX` and `ScaleY` gave the twips shown. Native code, p-code and the IDE's save agreed on every row, and
`Height` read the same once shown.

**With `Height = False` after it,** each fractional line gave the same saved height in the IDE. `/make` refused all four
forms, with a line for each refused line, as "Line 21: Property Height in PlainFrac had an invalid value.".

**What it shows:**
- **Every shape on the twips form follows the plain list's rule:** the line becomes whole twips first, a half going to the
  even number, and the whole-row rule then uses that. 395.5 became 396 and 470.5 became 470, so it neither truncates nor
  rounds halves up.
- **On any other scale, the line is truncated to whole twips, then fitted.** That is what
  [a fractional position](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-fractional-position-in-twips-and-in-a-container-that-isnt-twips-2026-11-21-4988-make-sp6)
  found for pixels and a user scale. These rows add points, characters, inches, millimetres and centimetres.
- **On those forms too, the file gives `Height` in twips.** A first run wrote the heights in each form's own unit, and VB6
  read them as twips: 66.7 on the pixel form came back as 17 pixels, one row, and 500.25 on the user-scale form as 450
  twips.

**Our own wrong step:** the first values tried on the other scales were 1000.5 and 650.5, which truncating and rounding
half to even both turn into 1000 and 650. They read as one rule for every scale until HexIDE's own answer for the point
form disagreed.

**Not measured:** these shapes combined, such as a checkbox list in Small Fonts, or on a form that isn't twips;
`MultiSelect` 1 or 2 on them; other values of `Columns`; a list in a Frame or PictureBox; negative values on the five
scales added here; and any scaling but 96 dpi.

**In HexIDE,** read at main `c94ade99c`: a fractional line is fitted only for the plain list on a twips form, and the other
shapes keep the rounded value unfitted. On a point, character, inch, millimetre or centimetre form, a fractional position
or size stays fractional (#7707).

## A ListBox's Height set in code (2026-12-25, #8897 and #7864, `/make`, native and p-code, SP6)

**The question.** A loaded height is fitted to whole rows. Is one that code sets, and when: at once, once the form is shown, or only after a new `Width`, as
[A control's position at run time](a-controls-position-at-run-time.md) has it for 495?

**The probe.** VB6 SP6, `/make`: eight ListBoxes on a twips form, 1500 wide, in MS Sans Serif 8.25 but for the last. The same 36 statements ran on each in `Form_Load`, and again in a
program that had shown the form first. After each, `Height` was read at once, and again after a `DoEvents`, with the window's own height from `GetWindowRect`. Native code and p-code, shown and
not shown, at once and later: all the same.

- **The rule is the loaded height's,** applied in the assignment itself: the height is kept where it holds whole rows, and otherwise becomes the rows that fit, at least one, and the border.
- **A list with check boxes may have no row at all:** `Height = 10` gives 60, its border.
- **A flat list's border is two pixels, not four,** so its heights are 30 twips less, and 1000 is five whole rows and stays.
- **A new font fits the height it has to the new rows,** and the old font again doesn't bring the old height back: 1230, 960, 840.
- **`Width`, `Left`, a `Move` without a height, `Visible`, `Enabled`, `AddItem` and `Refresh` change nothing.**
- **With `IntegralHeight = False`** every height is kept, down to 255.

**What was overturned:** "495 read back as 450 after a change of Width". It's 450 at once, and `Width` plays no part.

| Statement | plain | `Style = 1` | `MultiSelect = 2` | `Columns = 2` | `Appearance = 0` | `IntegralHeight = False` | hidden | Arial 12 |
|---|---|---|---|---|---|---|---|---|
| as loaded, from `Height = 1230` | 1230 | 1185 | 1230 | 1230 | 1200 | 1230 | 1230 | 1140 |
| `Height = 1000` | 840 | 960 | 840 | 840 | 1000 | 1000 | 840 | 870 |
| `Height = 1000` | 840 | 960 | 840 | 840 | 1000 | 1000 | 840 | 870 |
| `Height = 1005` | 840 | 960 | 840 | 840 | 1005 | 1005 | 840 | 870 |
| `Height = 495` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Height = 495` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Width = 1400` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Height = 495` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Width = 1400` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Left = Left` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Left = Left + 15` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Height = 1100` | 1035 | 960 | 1035 | 1035 | 1005 | 1100 | 1035 | 870 |
| `Height = 300` | 255 | 285 | 255 | 255 | 225 | 300 | 255 | 330 |
| `Height = 10` | 255 | 60 | 255 | 255 | 225 | 255 | 255 | 330 |
| `Height = 2000` | 1815 | 1860 | 1815 | 1815 | 1980 | 2000 | 1815 | 1950 |
| `Height = 652` | 652 | 510 | 652 | 652 | 615 | 652 | 652 | 600 |
| `Height = 658` | 645 | 510 | 645 | 645 | 615 | 658 | 645 | 600 |
| `Move Left, Top, 1500, 1000` | 840 | 960 | 840 | 840 | 1000 | 1000 | 840 | 870 |
| `Move Left, Top, 1500, 495` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Height = 495` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Move Left + 15` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 330 |
| `Height = 1230` | 1230 | 1185 | 1230 | 1230 | 1200 | 1230 | 1230 | 1140 |
| `FontSize = 12` | 960 | 1050 | 960 | 960 | 930 | 1230 | 960 | 1140 |
| `Height = 1000` | 960 | 720 | 960 | 960 | 930 | 1000 | 960 | 870 |
| `FontSize = 8.25` | 840 | 510 | 840 | 840 | 810 | 1000 | 840 | 690 |
| `FontBold = True` | 840 | 510 | 840 | 840 | 810 | 1000 | 840 | 690 |
| `FontBold = False` | 840 | 510 | 840 | 840 | 810 | 1000 | 840 | 690 |
| `Height = 1000` | 840 | 960 | 840 | 840 | 1000 | 1000 | 840 | 900 |
| `Visible = False` | 840 | 960 | 840 | 840 | 1000 | 1000 | 840 | 900 |
| `Height = 495` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 480 |
| `Visible = True` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 480 |
| `Enabled = False` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 480 |
| `Height = 1100` | 1035 | 960 | 1035 | 1035 | 1005 | 1100 | 1035 | 900 |
| `AddItem` | 1035 | 960 | 1035 | 1035 | 1005 | 1100 | 1035 | 900 |
| `Height = 495` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 480 |
| `AddItem` | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 480 |
| Refresh | 450 | 285 | 450 | 450 | 420 | 495 | 450 | 480 |

**Row heights this gives beside the known ones:** MS Sans Serif 12 has 20 pixels, 22 with check boxes, and Arial 8.25 has 14.

**Not measured:** a FileListBox, a list with items when `Columns` gives it a scroll bar, a flat list's height in a save, and other DPIs.

**In HexIDE** `ListBoxSetHeightTests` runs all of it. In a font whose rows nobody has measured, the height is kept as it's set.
