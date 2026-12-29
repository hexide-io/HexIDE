## An MSFlexGrid with only its header, `Rows = 1`, keeps the header fixed (2026-12-26, native and p-code, SP6)

**The question.** Many programs empty a grid with `Grid1.Rows = 1` and fill it with `AddItem`. `FixedRows = 1` on a grid of one row is refused with 30016, so what becomes of the fixed row?

**The probe.** One MSFlexGrid (6.0, `MSFLXGRD.OCX`) on a form that is loaded and never shown: 142 cases, each on a new form, then 15 grids saved with other numbers, and 18 steps on one grid with a handler for each event. After the steps it logs Row, RowSel, Rows, FixedRows and TopRow, and the same for the columns. The grid starts with 2 rows, 1 of them fixed.

| The steps | Rows | FixedRows | Row | RowSel | TopRow |
|---|---|---|---|---|---|
| `Rows = 1` | 1 | 1 | 0 | 0 | 1 |
| `Rows = 1`, `AddItem "a"` | 2 | 1 | 1 | 1 | 1 |
| `Rows = 1`, `Rows = 4` | 4 | 1 | 1 | 1 | 1 |
| `Rows = 5`, `Row = 3`, `Rows = 1`, `Rows = 5` | 5 | 1 | 1 | 1 | 1 |
| `Rows = 5`, `FixedRows = 3`, `Rows = 3` | 3 | 3 | 2 | 2 | 3 |
| `Rows = 5`, `FixedRows = 3`, `Rows = 2`, `AddItem "a"` | 3 | 2 | 2 | 2 | 2 |
| `Rows = 1`, `Rows = 0`, `Rows = 1` | 1 | 0 | 0 | 0 | 0 |
| `Rows = 5`, `Row = 0` | 5 | 1 | 0 | 0 | 1 |
| the same, `Rows = 6` | 6 | 1 | 1 | 1 | 1 |
| the same, `Rows = 4` | 4 | 1 | 1 | 1 | 1 |
| the same, `Rows = 5`, which it is already | 5 | 1 | 0 | 0 | 1 |
| the same, `AddItem "a"` | 6 | 1 | 1 | 1 | 1 |
| the same, `RemoveItem 4` | 4 | 1 | 1 | 1 | 1 |
| the same, `Cols = 4` | 5 | 1 | 0 | 0 | 1 |
| the same, `Clear` | 5 | 1 | 0 | 0 | 1 |
| `Rows = 5`, `Row = 3`, `RowSel = 0`, `Rows = 6` | 6 | 1 | 3 | 0 | 1 |

**What it shows:**
- **`Rows = n` lowers FixedRows to n, not to n - 1.** So all of a grid's rows can be fixed, a state `FixedRows = n` refuses. `Rows = 0` takes the last fixed row away, and `Rows = 1` after it doesn't bring it back.
- **Row doesn't stay among the fixed rows when the number of rows changes.** Row and RowSel both go to the first row that isn't fixed, also where the program had just set `Row = 0`. If every row is fixed, Row is the last one. (discriminating: `Rows = 5` on a grid of 5 rows leaves Row at 0, `Rows = 4` and `Rows = 6` move it to 1.)
- **`Cols`, `Clear`, `TextMatrix` and `FormatString` don't move Row.** Nor does `Rows` when only RowSel is among the fixed rows.
- **Moving Row this way raises no event,** neither LeaveCell, EnterCell, RowColChange, SelChange nor Scroll. `Row = 0` in between raised the usual three.
- **TopRow is FixedRows, even where that row doesn't exist.** On a grid with only its header it reads 1, and `TopRow = 1` is 30009, as `Row = 1` is.
- **`AddItem "a", 0`** on such a grid is 30001, and **`RemoveItem 0`** is 30000: the row counts as fixed.
- **The columns do the same.** `Cols = 1` leaves FixedCols at 1 with Col 0, and `Cols = 4` after it puts Col at 1.

**What it means for `Sort`.** After `Rows = 1` and three times `AddItem`, `Col = 1` and `Sort = 1` give head, Apple, fig, pear: the header stays on top. With `FixedRows = 0` before `Rows = 1` it's Apple, fig, head, pear.

**Saved in the form's file** the numbers go through the same limit, but Row doesn't:

| In the `.frm` | Rows | FixedRows | Row after loading |
|---|---|---|---|
| `Rows = 1` | 1 | 1 | 1 |
| `Rows = 1`, `FixedRows = 1` | 1 | 1 | 1 |
| `Rows = 1`, `FixedRows = 2` | 1 | 1 | 1 |
| `Rows = 1`, `FixedRows = 0` | 1 | 0 | 0 |
| `Rows = 2`, `FixedRows = 2` | 2 | 2 | 2 |
| `Rows = 0` | 0 | 0 | 0 |

**Row then names a row that doesn't exist,** until `Row = 0`, `AddItem` or a press of Down, which goes to row 0. Meanwhile `Text` reads as an empty text and writing it is 381. `Col = 2`, `Row = 1` and CellBackColor are 30009, and reading `Clip` is 7.

**Otherwise a grid whose rows are all fixed works like any other** (`Rows = 1` in code, and 3 rows with `FixedRows = 3`; 51 members and assignments each, then four clicks and eight keys on the screen):
- `Text`, `Clip`, `CellTop`, `CellBackColor` and the rest apply to the fixed row Row names. `Sort`, `Clear` and `FormatString` raise nothing, and `Sort` moves no row.
- **`RemoveItem 1` on a grid with only its header empties it:** no error, Rows 0, FixedRows 0, Row -1. On the grid of 3 fixed rows it's 30000.
- Down, Up, PageDown, PageUp and Home do nothing and raise nothing. Left, Right and End move between the columns, with LeaveCell, SelChange, EnterCell and RowColChange.
- A click leaves Row alone and raises no EnterCell. On 4 rows with one fixed, three of the same four clicks raise LeaveCell, EnterCell and RowColChange. Below the last row MouseRow is Rows, here 1.
- No scroll bar shows.
