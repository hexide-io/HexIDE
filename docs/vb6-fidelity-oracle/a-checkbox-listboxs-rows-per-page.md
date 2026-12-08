## A checkbox ListBox's rows per page at run time (2026-12-08, #6493, IDE, SP6)

**Asked because** of a gap in oracle PR #6518, which measured the heights VB6 saves for a checkbox ListBox (`Style = 1`)
in 18 fonts:
- **What #6518 found:** every saved height fits a checkbox row of the plain row plus 2 pixels.
- **What it couldn't say:** whether the rows a running checkbox list draws are that height too. That was reasoned.
- **What HexIDE assumed:** HexIDE drew a default-font checkbox row 16 pixels high (#4209). That height came from
  [#3986's 9 rows](a-listboxs-page-up-checkboxes-and-columns.md) in a 2205-twip box, which HexIDE didn't snap.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English). The project was loaded from disk and run with F5.
- **The form:** five ListBoxes, each 2400 twips wide, with the font, `Style` and `Height` in the tables. Each list
  had a Font block of its own at weight 400, not italic. Every list was 3D, form-level and `IntegralHeight`, with no
  `Columns` or `MultiSelect`.
- **What ran:** `Form_Activate` added 60 items to each list and set `TopIndex = 59`. That scrolls to the last page,
  so 60 less the `TopIndex` read back is the rows one page shows. It printed each list's `Height` and `TopIndex` to a
  file, then unloaded the form. Ctrl+S then saved the form, and the saved `.frm` was read.

**The first form.**

| Font | Style | Loaded | Saved, and read at run time | `TopIndex` | Rows shown |
|---|---|---|---|---|---|
| MS Sans Serif 8.25 | 1 | 2205 | **2085** | 51 | **9** |
| MS Sans Serif 8.25 | 0 | 2205 | 2205 | 49 | 11 |
| Arial 12 | 1 | 1000 | 960 | 57 | 3 |
| Arial 12 | 0 | 1000 | 870 | 57 | 3 |
| Times New Roman 12 | 1 | 1000 | 1000 | 57 | 3 |

**The second form,** checkbox lists already a whole number of checkbox rows high. In each font, rows of the plain
height would fit one more row than rows two pixels taller.

| Font | Loaded | Saved | `TopIndex` | Rows shown | Rows of plain + 2 would give | Rows of plain would give |
|---|---|---|---|---|---|---|
| Arial 12 | 2760 | 2760 | 51 | **9** | 9 (20 px) | 10 (18 px) |
| Times New Roman 12 | 3210 | 3210 | 50 | **10** | 10 (21 px) | 11 (19 px) |
| MS Sans Serif 12 | 3360 | 3360 | 50 | **10** | 10 (22 px) | 11 (20 px) |
| Tahoma 8.25 | 1635 | 1635 | 53 | **7** | 7 (15 px) | 8 (13 px) |
| Segoe UI 9 | 2100 | 2100 | 52 | **8** | 8 (17 px) | 9 (15 px) |

The two right-hand columns take the height in pixels, less 4 for the border, and count whole rows of each size.

**What the rows show:**
- **A running checkbox list draws rows of the plain row plus 2 pixels,** the row the saved heights fit. Every row of
  the second form tells the two heights apart, in five fonts, and each chose plus 2.
- **The 2205-twip box of #3986's probe loads as 2085,** as #6518's rule gives: 139 pixels, 9 rows of 15 and the border.
  It shows the 9 rows #3986 counted.
- **A height already a whole number of checkbox rows is kept,** in five more fonts. This adds to #6518's Times New
  Roman 12 at 1000.
- **The plain list at 2205 kept its height and showed 11 rows,** as #3986 counted.

**What this overturned:** HexIDE's 16-pixel default-font checkbox row. Its 9 rows came from a box HexIDE never snapped.
In VB6 the box is 139 pixels, and rows of 16 would show 8 there.

**Not measured:**
- fonts outside the tables;
- Small Fonts, where #6518 found the 13-pixel floor;
- a checkbox list with `Columns` or `MultiSelect`, or one inside a container.

**In HexIDE,** read at main `064fb9426`, not run:
- **The row:** a running default-font checkbox list draws 16-pixel rows (`VBListBox.cs:439-440`). Other fonts use
  the plain row.
- **The height:** a checkbox list keeps its file's height when it loads (`FormDeserializer.cs:1028`).
- #6493's second run changes both.
