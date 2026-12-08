## A checkbox ListBox's row height, and a list loaded under one row (2026-12-08, #6493, IDE, SP6)

**Asked because** [A ListBox's loaded Height, in whole rows](a-listboxs-loaded-height-in-whole-rows.md) measured a
checkbox list (`Style = 1`) in one font only: MS Sans Serif 8.25, whose row is 15 pixels. HexIDE's table of plain list
rows holds 14 fonts. What a checkbox row is in the others, and whether a checkbox list under one row grows to one as a
plain list does, weren't measured.

**The probe.** VB6 SP6 (VB6.EXE 6.00.9782, English) in the oracle guest, at 15 twips a pixel, by that page's method.
- **The forms:** two twips forms of ListBoxes, each box with its own Font block (Charset 0, weight 400, not italic) and
  a `Height` line, at the form's level. The first form's boxes are 1200 wide, the second's 800.
- **Per font:** a plain list at `Height = 120`, 8 pixels, under one row in every font. A checkbox list at
  `Height = 1000`, 66.67 pixels, so 67 with 63 inside. In the first form's seven fonts, also a checkbox list at 120.
- **The run:** each form was loaded from disk in a fresh vb6.exe in the guest's console session. F5 ran a `Form_Load`
  that wrote each box's `Height`, font name, font size and `Style` to a file, then `Unload Me`. Ctrl+S then saved the
  form in place, and the saved file was read. **The run read the value the save wrote, in all 43 boxes.**

The plain row is the saved height of the list at 120, which grew to one row: its pixels less the 4 of the border.

| Font | Plain at 120: saved | Plain row | Checkbox at 1000: saved | Inside | Rows × row |
|---|---|---|---|---|---|
| MS Sans Serif 8.25 | 255 | 13 | 960 | 60 | 4 × 15 |
| MS Sans Serif 9.75 | 300 | 16 | 870 | 54 | 3 × 18 |
| MS Sans Serif 12 | 360 | 20 | 720 | 44 | 2 × 22 |
| MS Sans Serif 13.5 | 420 | 24 | 840 | 52 | 2 × 26 |
| Microsoft Sans Serif 8.25 | 255 | 13 | 960 | 60 | 4 × 15 |
| Tahoma 8.25 | 255 | 13 | 960 | 60 | 4 × 15 |
| Tahoma 9.75 | 300 | 16 | 870 | 54 | 3 × 18 |
| Verdana 8.25 | 255 | 13 | 960 | 60 | 4 × 15 |
| Arial 8.25 | 270 | 14 | 780 | 48 | 3 × 16 |
| Arial 9.75 | 300 | 16 | 870 | 54 | 3 × 18 |
| Arial 12 | 330 | 18 | 960 | 60 | 3 × 20 |
| Times New Roman 12 | 345 | 19 | **1000, kept** | 63 | 3 × 21 |
| Times New Roman 18 | 465 | 27 | 930 | 58 | 2 × 29 |
| Courier New 9.75 | 300 | 16 | 870 | 54 | 3 × 18 |
| Segoe UI 9 | 285 | 15 | 825 | 51 | 3 × 17 |
| Small Fonts 6.75 | 225 | 11 | 840 | 52 | 4 × 13 |
| Small Fonts 5.25 | 180 | 8 | 840 | 52 | 4 × 13 |
| Small Fonts 3.75 | 150 | 6 | 840 | 52 | 4 × 13 |

The checkbox list at 120 saved **60** in all seven of the first form's fonts: MS Sans Serif 8.25, Small Fonts 6.75,
Arial 8.25, Tahoma 8.25, Arial 12, Courier New 9.75 and Times New Roman 18.

**The rule every row fits.** Reasoned from these rows; nothing here reads how Windows or VB6 computes it.
1. **A checkbox row is the plain row plus 2 pixels, and at least 13.** The rows-by-row column is that rule applied.
   One saved height alone doesn't fix the row (52 is also 2 × 26), but this rule reproduces all 18 rows, and the
   simpler guess below misses two.
2. **The whole rows that fit, as for a plain list, with no minimum.** A checkbox list under one row keeps none: 120 is
   8 pixels, 4 inside, and became 60, the border alone. A plain list in the same place grows to one row.
3. **A height already on whole rows is kept,** as for a plain list: Times New Roman 12's 1000 is 66.67 pixels, rounded
   to 67, and 63 inside is three rows of 21.

**What was overturned.**
- **The obvious guess was the plain row plus 2 alone.** It fits 16 of the 18 fonts. In Small Fonts 5.25 it gives a
  10-pixel row, six rows in 63 and 960 twips, and in Small Fonts 3.75 an 8-pixel row and 900. VB6 saved 840 for both,
  which a 13-pixel row gives.
- **The ListBox page said the checkbox list follows the plain list's rule.** It does above one row, which is all its
  rows tested. Under one row it doesn't: no row, where the plain list keeps one.

**Also seen:** the plain rows agree with HexIDE's table of list rows (`ListBoxRowHeights`) in all 14 of its fonts. The
table doesn't hold Small Fonts or Times New Roman 18, whose rows here are 11, 8 and 6, and 27.

**Not measured:**
- a checkbox list between 60 and 120 twips, or under 60;
- bold or italic fonts, and `Charset` other than 0;
- a checkbox list with no `Height` line in a font other than MS Sans Serif 8.25 and Arial 12 (#6229);
- `Appearance = 0`, `Columns`, `MultiSelect`, or a list in a Frame or PictureBox.

**In HexIDE,** run at main `9acc53258` (Debug, Windows): the first form, loaded and saved, kept every `Height` as
written. HexIDE snaps a plain list's loaded height to whole rows only from 10 pixels up, and never a checkbox list's
(#6227, #6493).
