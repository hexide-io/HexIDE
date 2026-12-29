## An MSFlexGrid's Sort: the whole grid, a Compare's answers, and what moves with a row (2026-12-26, #9001, `/make`, native and p-code, SP6)

**The question.** [`Sort` sorts the rows from `Row` to `RowSel`](in-box-controls-the-msflexgrid.md#sort). What does it sort with one cell selected, as people call it? What may a `Compare` handler answer, and what moves with a row besides its texts?

**The probe.** Five programs, each made as native code and as p-code and run on the Win10 guest. A form with a grid, its events logged, a module that fills it, sorts and reads everything back. Every `Compare` logged its rows, `Cmp` as it came in and
the answer. The two builds gave the same lines in all five.

### What is sorted

| `Row`, `RowSel` | Fixed rows | Sorted |
|---|---|---|
| **the same row,** any one: 1, 3 or 20 | 1 | every row but the fixed ones |
| the same | 2 | every row but the two |
| the same | 0 | every row |
| 2 and 3 | 1 | rows 2 and 3 |
| 0 and 2 | 1 | rows 1 and 2 |
| 0 and 1 | 1 | row 1, so nothing |

- (discriminating: `Row` 0 and `RowSel` 1 moves nothing, `Row` 0 and `RowSel` 0 sorts the grid; rules out "a range of one row means the whole grid")
- The keys are the columns from `Col` to `ColSel`, left to right, here too: `Col = 2: ColSel = 1` gave the order of columns 1, then 2.
- `Row`, `RowSel`, `Col`, `ColSel` and `TopRow` stay as they were. No EnterCell, LeaveCell, RowColChange, SelChange or Scroll comes. `SelectionMode = 1` and `Redraw = False` change nothing.
- `Sort = 0` does nothing. `Sort = -1`, `10` and `11` are 380.

### What moves with a row

The row's texts, the fixed column's too, its `RowData`, its `RowHeight`, a hidden row's 0 included, and each cell's `CellBackColor`, `CellForeColor`, `CellFontBold` and `CellAlignment`.

### What a Compare may answer

| The handler | What comes of it |
|---|---|
| sets nothing | `Cmp` is **0 as it comes in**, at every call. Each pair is asked once, and nothing moves |
| there's none, `Sort = 9` | nothing moves, no error |
| in a control array | `Compare(Index, Row1, Row2, Cmp)` comes as usual |
| -2, -3 or -32768 for less | as -1 |
| **2, 3, 256, 257 or 32767 for greater** | **the sort ends there,** and the rows stay as they are at that moment |

**When a `Cmp` above 1 ends it.** Seven rows were sorted 20 times, with 2 as the answer to the 1st, 2nd, ... question:
- **In the first pass,** which looks for a pair out of order ([the algorithm](in-box-controls-the-msflexgrid.md#how-ties-resolve-the-algorithm-2026-10-27)), a 2 is a pair out of order like any other, and the sort begins.
- **After that, a 2 stops everything.** The swaps already made stay, and the pivot stays in the last place but one. No further question comes.
- So a handler that gives a difference, `Cmp = Val(a) - Val(b)`, sorts only while no difference is above 1.

**A handler that answers 1 for equal rows,** `If a < b Then Cmp = -1 Else Cmp = 1`. With such a handler the search from the end doesn't stop at the range's first row:
- It asks about the rows above it, **the fixed row 0 included**, until the handler answers something else.
- **Where it would ask about row -1, the sort ends,** as with a 2. The pivot stays where it waits.
- So with four rows the same, the outcome depends on the text in the heading. `always 1` over seven rows: `b1 a2 b3 a4 c5 a6 b7` became `b7 a2 b3 a6 c5 a4 b1` after 11 questions, the last one `0:6`.
- `Else Cmp = -1` for equal rows has no such effect.

The orders and every question are in the test: `FlexGridSortTests.Recorded_answers_of_a_Compare_handler`.

**Overturned:** "a `Cmp` above 1 counts as 1", which HexIDE did.

**Not measured:** a handler that changes the grid; `Sort` on a grid without rows or columns; the values between -1 and 0 can't occur, `Cmp` is an Integer.
