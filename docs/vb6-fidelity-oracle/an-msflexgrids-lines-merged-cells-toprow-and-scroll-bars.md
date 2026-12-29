## An MSFlexGrid's lines, merged cells, wrapped text, `TopRow` in a short list and its scroll bars (2026-12-28, #9035, #9041, #9062, `/make`, native and p-code, SP6)

**The question.** How thick a line between two cells is and in which colour, when cells merge and what `CellLeft` says of them, whether a wrapped text is centred line by line, what `TopRow` reads after the grid's size changed, and how far a click beside a scroll bar's thumb goes.

**The probe.** Seven programs on a signed-in desktop at 100%, Windows 10. Lines and merged cells were read from the screen's pixels, clicks and the pulled thumb were real ones of the mouse. Native and p-code gave the same.

### The lines

A grid of 4 by 4 with one fixed row and column, cells of 960 by 240 (64 by 16 pixels), `GridColor` red, `GridColorFixed` blue.

- **There is one line between two cells, one pixel thick. It's the last pixel of the left cell, and of the upper one.** Cell 1's line is at x = 63 of 0 to 63. The first cell has none on its left or at its top.
- **The lines of the fixed cells go around them alone:** the one between the headings and the first row belongs to the headings.
- **Inset (2) and raised (3) are two pixels:** the last of a cell and the first of the next. Inset is black and then white, raised is white and then black. **They take neither `GridColor` nor `GridColorFixed`.**
- With `GridLines` 0 there's none between the cells.
- **At the right of the last column and under the last row there's always a line in `GridColorFixed`,** black by default, also with both settings 0.

| `GridLineWidth` | flat lines (1) between cells | the line around the whole | inset and raised |
|---|---|---|---|
| 1 | 1 | 1 | 2 pixels |
| 2 | 2 | not read | the same 2 |
| 3 | **2** | not read | the same 2 |
| 4 | **3** | 4 | the same 2 |
| 10 | **6** | 10 | not read |

So a flat line is drawn around the cell's last pixel, half to each side, and the next cell covers what reaches into it: n \ 2 + 1 are left. `CellLeft`, `CellWidth`, `ColPos` and `RowPos` are the same at any width: 945 by 225.

The current cell's focus rectangle lies inside the lines.

### Merged cells

**Two cells merge when their texts are equal, letter for letter, and not empty.** `a`, `A` and `a ` don't merge, and empty cells never do.

| `MergeCells` | side by side, needs `MergeRow` of the row | one below the other, needs `MergeCol` of the column |
|---|---|---|
| 0 | no | no |
| 1, free | yes | yes |
| 2 | yes | **only where the cells to their left are merged over the same rows** |
| 3 | **only where the cells above them are merged over the same columns** | yes |
| 4 | only there | only there |

- **The fixed row and column count as the cells above and to the left.** Where they're empty, 4 merges nothing at all, 2 nothing downwards, and 3 nothing sideways.
- With the column to the left merged over rows 1 and 2 only, three equal cells beside it merge over 1 and 2 only. (discriminating: `s`, `s`, `s` in column 0, `x`, `x`, `y` in column 1 and `a`, `a`, `a` in column 2: with 2 it's rows 1 and 2, with 3 all three)
- The fixed cells merge among themselves in every mode but 0.

**What `CellLeft`, `CellTop`, `CellWidth` and `CellHeight` say:**

- **On a grid that has been drawn: the whole merged area, for each of its cells.** Two below each other are 1005, 285, 945 by 465, for the upper and the lower one. Two side by side are 1905 wide, three 2865.
- **On a form that was loaded and not shown: the single cell,** 945 by 225, in all 220 combinations.
- Three equal headings of which the first is the corner cell: the corner reads 1905 wide, the other two 1905 from 1005. Measured, not explained.

**A block of equal cells with both directions on is VB6's own mess:** cells are drawn over each other, with half letters left (seen with 1, and with 2 to 4 where the fixed cells allow it). `CellLeft` and the others take the vertical area with 1 and 3, the horizontal one with 2.

### Wrapped text

`WordWrap` True, columns of 960.

- **Each line is centred or put to the right by itself.** `one two three four five six` with `ColAlignment` 4 is three lines from x = 78 to 115, 74 to 118 and 81 to 112 in a cell from 64 to 127. With 7 all of them end at 124.
- The block of lines is in the middle of the cell with 1, 4 and 7. A block too high is cut above and below, the third line's upper edge is still seen.
- A line break in the text makes a new line. A word too long for the cell is centred too and cut on both sides.
- A heading goes by `ColAlignment` as well, as long as `FixedAlignment` isn't set.

### `TopRow` in a short list, and after another size

The page on the MSFlexGrid says that `TopRow = Rows - 1` shows the last row alone where all rows have room. **That holds only with `ScrollBars` 3 and no scroll bar at the bottom.** 64 combinations, the same on a form that isn't shown:

| | 5 rows in 3000 | 12 rows in 3000, just room for all | 13 rows |
|---|---|---|---|
| `ScrollBars` 3, all columns fit | `TopRow = 4` is **4**, one `Scroll` | 11, one `Scroll` | 2 |
| `ScrollBars` 3, a bar at the bottom | **1, no `Scroll`** | 2: the bar takes a row | 3 |
| `ScrollBars` 2, vertical | 1 | 1 | 2 |
| `ScrollBars` 1 or 0 | 1 | 1 | **1: no vertical bar, no scrolling by code either** |

- In the same way `LeftCol = 2` does nothing with `ScrollBars` 2 or 0.
- **Any new size of the grid puts a short list back to row 1.**
- So 5 rows and 12 columns, `TopRow = 4: LeftCol = 2`: `TopRow` is 1 all the time, and one `Scroll` comes, from `LeftCol`.

**After a new `Height`, `TopRow` goes by it at once,** in the same handler. 50 rows of 240 and two columns:

| | `TopRow` | `Scroll` |
|---|---|---|
| Height 3000, `TopRow = 49` | 39 | one |
| `Height = 1500: TopRow = 49` | **46** | one |
| then `Height = 3000` | 39 | **none** |
| `TopRow = 20`, then `Height = 1500`, or 6000 | 20 | none |
| Height 6000, `TopRow = 49` | 27 | one |
| then `Height = 1500` | **27, it doesn't follow** | none |
| hidden, or on a form not shown: `Height = 1500: TopRow = 49` | 46 | one |

### The scroll bars

**A click beside the thumb goes on by as many rows, or columns, as are wholly in sight.** So the one that was seen in part comes to the front, and none is missed:

| | wholly in sight | after each click |
|---|---|---|
| 30 columns, to the right of the thumb | 4, and a part of the next | `LeftCol` 5, 9, 13 |
| 200 rows, Height 2895 | 10, and a part of the next | `TopRow` 11, 21, 31 |
| 200 rows, Height 8900 | 35, and a part of the next | 36, 71, 106, 141, then 165, the last page. Another click does nothing, without a `Scroll` |
| 200 rows, 5 to 12 are 900 high | 5 at first, then 2 | 6, 8, 10, 12 |

- Above or to the left of the thumb it goes back by as many.
- `RowIsVisible` and `ColIsVisible` are True for the one seen in part as well.
- One `Scroll` for each click.
- **The thumb is always 17 pixels long,** whatever part of the rows is in sight.

**`ScrollTrack`,** the thumb of 1,000 rows pulled down in five steps of 12 pixels with the button held:

| | while it's pulled | when the button goes up |
|---|---|---|
| False, the default | **nothing: `TopRow` stays 1, no `Scroll`** | one `Scroll`, `TopRow` 416 |
| True | one `Scroll` and a new `TopRow` at every step: 498, 581, 664, 747, 830 | nothing more |

### `LeaveCell` that goes back

A grid at 2,2 that is sent to another cell in five ways: `Row = 3`, `Col = 3`, a real click on 3,3, and the keys Down and Right. The handler does one thing.

| In the handler | Ends at | Events |
|---|---|---|
| `LeaveCell`: `Row = 2`, or `Row = 2: Col = 2` | **the cell it was sent to,** all five ways | the same as with an empty handler |
| `LeaveCell`: `Row = 4` | the same | first `LeaveCell`, `EnterCell` and `RowColChange` for 4,2, then the last two for the cell it was sent to |
| `LeaveCell`: `Text = "kept"` | the same | the text goes into 2,2 |
| `LeaveCell`: `Enabled = False` | the same | a click has no `SelChange` and no `Click` |
| `EnterCell`: `Row = 2: Col = 2`, once | **2,2,** all five ways | after a click `MouseDown` and `Click` still come |
| `RowColChange`: the same | 2,2 | the same |
