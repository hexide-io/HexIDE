## A ListView's rows and places with pictures of any size, and after its ImageList is swapped (2026-12-28, #1085, `/make`, native and p-code, SP6)

**The question.** Where a ListView of MSCOMCTL.OCX puts its pictures and texts when the ImageList isn't 16 by 16, and what moves when a program gives it another ImageList while items are in it. The page on the ListView has the case of 16 by 16.

**The probe.** 58 cases on a signed-in desktop at 100%, Windows 10, MS Sans Serif 8.25. The list is 500 by 300 pixels, with three columns of 120 and eight items: `Alpha`, `beta`, `a longer text of six short words`, `no picture` (its number is 0), `gamma`, `delta`, `epsilon`, `zeta`. The pictures are bitmaps of one plain colour, 8, 16, 24, 32 and 48 square, 32 by 16 and 16 by 32. Each case was read twice: the rectangles the control itself gives (`LVM_GETITEMRECT`, `LVM_GETITEMPOSITION`, `LVM_GETITEMSPACING`, `HDM_GETITEMRECT`), and a photo of the screen, whose colours and letters were measured. Native and p-code gave the same 983 lines.

A second program put 36 lists of 12 random texts into icon and small-icon view, at three widths, to find the rule for the places.

All numbers are pixels. **W and H are the ImageList's `ImageWidth` and `ImageHeight`,** 0 without one.

### Report

| | |
|---|---|
| A row's height | **the greater of 14 and H + 1.** 14 without a list, 17 with 16, 25 with 24, 33 with 32, 49 with 48 |
| The picture | at the row's top, from x = 2. Its size isn't changed |
| The label | from x = 2 + W, the first letter 3 further on. **In the middle of the row** |
| An item with picture 0 | leaves the same room, its label stands under the others |
| A text too long | is cut with `...` at the column's end, so earlier by W |
| `ReportIcon` in the second column | at the row's top, from the column's left edge. The text begins W further to the right than one without |
| With `Checkboxes` | 16 more for picture and label, also with 32. The box is in the middle of the row |
| The header | 17 high whatever `SmallIcons` is |

**Only `SmallIcons` counts here.** With `Icons` alone, of 32, the rows are 14 high and no picture is seen.

**`ColumnHeaderIcons`** make the header **H + 4** high: 20, 28 and 36 for 16, 24 and 32. The picture starts at x = 6 and y = 2 in its column and loses its last column of pixels. The column's text begins W + 27 or 28 from the edge, where it's 7 without a picture, and stands in the middle. In a column without a picture the text is in its usual place. The rows aren't changed by it.

### List

| | |
|---|---|
| A row's height | as in Report |
| The picture | from x = 0, at the row's top |
| The label | from W, in the middle of the row |
| The width of a column | **W + 154** here: the longest text, 150, and 4 |

**Without a list, or with `Icons` alone, a column is 96 wide** and the long text is cut with `...`. It was the same with items put in first and 32 given afterwards: 186 wide at once. But after going back from 32 to 16 it was 112, W + 96, and the text was cut. Measured, with no rule I'd defend.

### Small icon

| | |
|---|---|
| A cell | **W + 96** wide, as high as a row in Report |
| The picture | from the cell's left edge, at its top |
| The label | from W, and **at the top,** not in the middle: its first letter is 2 below the cell's top at any height |

### Icon

| | |
|---|---|
| A cell | **W + 43** wide and **H + 43** high |
| The picture | at 21 + n × (W + 43) and 2 + m × (H + 43) |
| The label | in the middle under the picture, its box from 2 + H + 4. Two lines at most, as wide as the cell allows, so it depends on W how much of a text is seen |

**Only `Icons` counts here.** Without it a cell is 43 by 43, the label's box starts 6 below the top, and a text is wrapped to that width.

### Which cell an item takes

**The first free one, along the rows. A cell isn't free when the label of an earlier item reaches into it, and the label counts with its whole text on one line,** although it's drawn wrapped in icon view. So a long name leaves empty cells behind it, and in icon view also makes the cell before it count as taken, which it is anyway.

- The label's box is the text's width and 4. In icon view it lies around the middle of the picture, in small-icon view it starts at the picture's right edge.
- The cells of a row: the client width divided by the cell's width, rounded down.
- Cells are counted from x = 0, so one covers n × (W + 43) to (n + 1) × (W + 43) in icon view, although its picture starts at 21.
- What reaches past the end of the row takes nothing in the next one.

This gives the right place for all 216 items in icon view and all 216 in small-icon view. With a box of the bare text it's 185 and 199.

With `Arrange = 2` (`lvwAutoTop`) no cell is left out: the eight items stood side by side, also after the long text. With `Arrange = 1` they went down the left side, three to a column.

### Another ImageList while items are in the list

| `Set LV.SmallIcons =`, or `Icons` in icon view | Report | List | Small icon | Icon |
|---|---|---|---|---|
| a list of 32, items put in without one | rows 33 | rows 33 | arranged anew | **the items stay where they were,** 43 apart, and the pictures overlap |
| from 16 to 32 | rows 33 | rows 33 | arranged anew, 128 apart | stay 59 apart |
| from 32 back to 16 | rows 17 | rows 17 | **stay** 128 apart and 33 down | stay |
| to `Nothing` | **rows stay 17, and the room for the picture stays** | the same | stay | stay |

- **All items' pictures go back to 0, but a `ReportIcon` keeps its number:** after 16 to 32 the second column shows the new list's picture 2 by itself, while the first column is empty until the program gives the numbers again.
- After `Nothing` no picture is drawn, the `ReportIcon` neither.
- **So a list that had pictures once doesn't look as one that never had any:** 17 and not 14 high, and indented by 16.

**After a change of `View`,** Report with 24 and List with 24 looked as always. Icon view with 48, coming from small-icon view, had its items 182 apart and the fourth outside the window, with a scroll bar. Measured, not explained.

### Selected

The first item is drawn with a highlighted label, the others not. With `FullRowSelect` the highlight goes over the whole row of 33, and the picture is mixed with it. In small-icon and list view the picture of the item with the focus is mixed with the highlight colour as well, without `FullRowSelect`. The highlight behind the label is as high as the row in Report and List, and 28 at most in small-icon view.
