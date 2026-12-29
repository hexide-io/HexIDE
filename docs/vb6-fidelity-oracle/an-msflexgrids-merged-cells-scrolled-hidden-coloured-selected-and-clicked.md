## An MSFlexGrid's merged cells, scrolled, hidden, coloured, selected and clicked (2026-12-28, #9062, `/make`, native and p-code, SP6)

**The question.** Cells that belong together are drawn as one. What happens when half of them are scrolled away, when one between them has no height, when their colours differ, and when somebody clicks on the lower half?

**The probe.** 334 settings of a shown grid on a signed-in desktop at 96 DPI, each photographed before anything was read, and 156 real clicks, pulls and keys. Rows of 240 and columns of 960 twips, one fixed row and one fixed column. Native and p-code gave the same numbers. The photos are of the p-code build.

### Partly out of sight

Ten equal cells below each other, rows 3 to 12, in a grid that shows five rows:

- **One area is drawn, over the part in sight, and the text stands in the middle of that part.** With `TopRow` 6 all five rows are one area with the text beside the third. With `TopRow` 10 three rows are left, and the text is beside the second. The lower edge of the window cuts the area in the same way, also in the middle of a row or column.
- Columns do the same with `MergeRow` and `LeftCol`: a centred text is in the middle of what can be seen of the area.
- It holds in a fixed column too.

**`CellLeft`, `CellTop`, `CellWidth` and `CellHeight` give an area that begins at the first row in sight and ends with the last merged row, in sight or not.** With `TopRow` 6 the current cell 6, 8 or 10 has a height of 1665, seven rows less 15 twips.

**Reading one of them scrolls the grid** when the current cell is out of sight: as far as it takes, so a row above comes to the top, a row below to the bottom. `TopRow` before and after:

| `TopRow` before | current row | `TopRow` after | `CellTop`, `CellHeight` |
|---|---|---|---|
| 1 | 3, 5 | 1 | 765, 2385 |
| 1 | 6 | 2 | 525, 2385 |
| 1 | 8 | 4 | 285, 2145 |
| 6 | 3 | 3 | 285, 2385 |
| 6 | 5 | 5 | 285, 1905 |
| 6 | 6, 8, 10 | 6 | 285, 1665 |
| 13 | 12 | 12 | 285, 225 |

### What decides when it's scrolled away

With `MergeCells` 2 and 4 cells below each other merge only where the columns to the left are merged too, and with 3 and 4 cells beside each other only where the rows above are. **Those columns and rows count whether they're in sight or not.** 144 settings: columns 0 and 1 equal, equal by twos or all different, `LeftCol` 1, 2 and 3, and the same with rows. `LeftCol` and `TopRow` made no difference in any.

### A hidden row or column in between

| Rows 1 to 3 | drawn |
|---|---|
| `a`, `x`, `a`, and `x` has height 0 | **two cells with `a`,** one below the other. The hidden `x` still separates them |
| `a`, `a`, `a`, one of them with height 0 | one area over the other two, also when the first or the last is the hidden one |

The same with columns. `CellHeight` of a hidden cell that isn't merged is -15.

### Whose colours, alignment, font and picture

**The first cell's, and the first one in sight at that.** `CellBackColor`, `CellForeColor`, `CellAlignment`, `CellFontBold`, `CellTextStyle` and `CellPicture` of the second or third cell don't show anywhere. With the first row scrolled away the area has the second row's back colour.

### The selection

- **With any `MergeCells` but 0 no cell is ever drawn as selected,** in the whole grid, also where nothing is merged and `MergeCol` and `MergeRow` are all False. `HighLight` 1 and 2, `BackColorSel` and `SelectionMode` change nothing. Set back to 0, the same selection shows at once.
- `RowSel` and `ColSel` still work, and `FillStyle` 1 colours the whole selection.
- **The focus rectangle goes around the whole area,** whichever of its cells is the current one.

### Clicks and keys

**The mouse and the keys know nothing of the merging.** All 39 actions gave the same rows, columns and events with `MergeCells` 0, 1 and 4:

- A click on the lower half of an area gives the row under the mouse: `MouseRow` and `Row` are 3 or 4, not 2.
- Down from the area's first cell goes to its second, and it takes as many keys to leave it as it has rows. The same with Left and Right.
- Shift and an arrow, and a pull with the mouse, select single rows of an area.

### A heading and an equal cell below it

122 more settings: equal texts in fixed cells and in the cells that follow, with one or two fixed rows or columns, `MergeCells` 1 to 4, scrolled and not.

**They're never drawn as one, but the heading changes all the same:** it stays grey and the cells below white, each with its own text. The line between them is gone, and the heading's text moves.

The heading's area goes from its first row to `TopRow`, or to the last merged row if that comes first. That's what `CellHeight` says, and the text stands in the middle of it. The rows below are then drawn over it. With one fixed row and rows of 16 pixels:

| `a` in rows | `TopRow` | the heading's `CellHeight`, in rows | seen in the heading |
|---|---|---|---|
| 0 to 2 | 1 | 2 | the upper edge of the `a` |
| 0 to 4 | 2 | 3 | nothing |
| 0 to 4 | 3 | 4 | nothing |
| 0 to 2 | 3 | 3 | nothing, and no line, though the row below has another text |
| 0 to 9 | 5 | 6 | nothing |
| 0 and 3 | 3 | 1 | the `a`, and the line. An equal cell that isn't the next one doesn't count |

- Two fixed rows with `a` in both and in row 2: with `TopRow` 2 three rows high, and the text stands in row 1.
- Columns do the same with `LeftCol`: a centred text moves to the right, one at the left edge stays in sight.
- Whether a heading merges with the cell below goes by the same rules as for two other cells. With `MergeCells` 2 and 4 the columns to the left have to be merged too.
