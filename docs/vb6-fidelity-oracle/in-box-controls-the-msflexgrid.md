## In-box controls: the MSFlexGrid (2026-10-27, #1099)

**The probes.**
- **The software:** VB6 SP6 (6.00.9782), with MSFLXGRD.OCX 6.01.9782.
  - The form line is `Object = "{5E9E78A0-531B-11CF-91F6-C2863C385E30}#1.0#0"; "MSFLXGRD.OCX"`.
  - The block is `Begin MSFlexGridLib.MSFlexGrid`.
- **The form:** written by hand, holding MSFlexGrid1 5000 × 3000 with only its position, extents and `_Version`, so
  every property starts at its default.
- **The programs:** each ran in a Sub Main and logged each value with its `TypeName`, or the error.
- **The builds:** `/make` as native code and as p-code, both run on the guest's console. They logged the same lines.

### The object model

- **Its members,** from the type library:
  - **The shape:** Rows, Cols, FixedRows, FixedCols.
  - **The cursor and the selection:** Row, Col, RowSel, ColSel, TopRow, LeftCol.
  - **Text:** Text, TextMatrix(Row, Col), TextArray(index), Clip, FormatString.
  - **Per row and column:** ColWidth, RowHeight, ColAlignment, FixedAlignment, MergeRow, MergeCol, RowData, ColData,
    RowIsVisible, ColIsVisible, RowPos, ColPos. RowPosition and ColPosition are write-only.
  - **The Cell properties,** over the selection: CellBackColor, CellForeColor, CellAlignment, CellTextStyle,
    CellPicture, CellPictureAlignment, CellFontName, CellFontSize, CellFontBold, CellFontItalic, CellFontUnderline,
    CellFontStrikeThrough, CellFontWidth, CellLeft, CellTop, CellWidth, CellHeight.
  - **Appearance:**
    - BackColor, ForeColor, BackColorFixed, ForeColorFixed, BackColorSel, ForeColorSel, BackColorBkg, GridColor,
      GridColorFixed;
    - GridLines, GridLinesFixed, GridLineWidth, TextStyle, TextStyleFixed;
    - FocusRect, HighLight, FillStyle, SelectionMode, MergeCells, AllowBigSelection, AllowUserResizing;
    - ScrollBars, ScrollTrack, WordWrap, RowHeightMin, Redraw;
    - BorderStyle, Appearance, Font, FontWidth, Picture, PictureType, RightToLeft;
    - MousePointer, MouseIcon, MouseRow, MouseCol, OLEDropMode.
  - **Write-only:** Sort.
  - **Methods:** AddItem, RemoveItem, Clear, Refresh, OLEDrag.
- **Its events:** Click, DblClick, KeyDown, KeyPress, KeyUp, MouseDown, MouseMove, MouseUp, SelChange, RowColChange,
  EnterCell, LeaveCell, Scroll, Compare(Row1, Row2, Cmp), and the OLE drag events.
- **`TypeName`** is `MSFlexGrid`.
- **Text is the default member.** `v = MSFlexGrid1` read the current cell's text, and `MSFlexGrid1 = "via default"` set
  it.
- **Version** reads 600.
- **The extender:** Index is 343 when the grid isn't in an array.
- **Errors carry the control's own numbers and messages:**
  - **30009** "Invalid Row Value";
  - **30010** "Invalid Column Value";
  - **30013** "Invalid Row Height Value";
  - **30014** "Invalid Column Width Value";
  - **30005** "Invalid Alignment value";
  - **30016** "FixedRows must be at least one less than Rows value", and **30017** for FixedCols;
  - **30000** "Cannot do a RemoveItem on a fixed row";
  - **30001** "Cannot use AddItem on a fixed row";
  - **30002** "Grid does not contain that row";
  - **30015** "Can not remove last non-fixed row";
  - **381** "Subscript out of range" for TextMatrix and TextArray.
  
  Read through `CallByName`, the numbers are the same but the message is "Application-defined or object-defined error".
  ColAlignment, FixedAlignment and MergeRow(index) past the end read 30004, 30004 and 30009.

### Defaults

| Read | Logged |
|---|---|
| Rows, Cols | 2, 2 |
| FixedRows, FixedCols | 1, 1 |
| Row, Col, RowSel, ColSel, TopRow, LeftCol | 1 |
| Text, FormatString, Clip | empty |
| ColWidth(n) | **960** |
| RowHeight(n) | **240** |
| ColAlignment(n), FixedAlignment(n) | **9**, flexAlignGeneral |
| BackColor, ForeColor | `&H80000005`, `&H80000008` |
| BackColorFixed, ForeColorFixed | `&H8000000F`, `&H80000012` |
| BackColorSel, ForeColorSel | `&H8000000D`, `&H8000000E` |
| BackColorBkg | `&H808080` |
| GridColor, GridColorFixed | `&HC0C0C0`, `&H0` |
| GridLines, GridLinesFixed | 1 (flat), 2 (inset) |
| GridLineWidth | 1 |
| FocusRect, HighLight | 1 (light), 1 (always) |
| FillStyle, SelectionMode, MergeCells | 0 |
| AllowBigSelection | True |
| AllowUserResizing | 0 |
| ScrollBars | 3, both |
| ScrollTrack, WordWrap, RightToLeft | False |
| Redraw, Enabled | True |
| TextStyle, TextStyleFixed | 0 |
| BorderStyle, Appearance | 1, 1 |
| RowHeightMin | 0 |
| CellBackColor, CellForeColor | **0** |
| CellFontName, CellFontSize | MS Sans Serif, 8.25 |
| Font | MS Sans Serif 8.25 |
| CellLeft, CellTop, CellWidth, CellHeight at 1,1 | 1005, 285, 945, 225 |
| MergeRow(n), MergeCol(n) | False |
| RowData(n), ColData(n) | 0 |

**Colours read late-bound come back as unsigned Longs,** VarType 19, as the ListView's do. **CellBackColor reads 0 for a
cell never given one,** not the grid's BackColor.

### The shape, the cursor and the selection

| Assignment, on a 5 × 4 grid with one fixed row and column | Logged |
|---|---|
| `Rows = 0` | **taken.** FixedRows becomes 0, and Row and RowSel -1 |
| `Rows = -1` | **30009** |
| `Rows = 100000` | taken, with 2 columns. **A grid takes 350,000 cells:** 175,000 rows of 2, 87,500 of 4, 50,000 of 7, and 5 rows of 70,000 columns. One row or column more is **30006**, "Unable to Allocate Memory For FlexGrid", and the number stays as it was (2026-12-26, hexide-docs) |
| `Cols = 0` | **taken.** FixedCols becomes 0, and Col and ColSel -1 |
| `Cols = -1` | **30010** |
| `FixedRows = Rows`, `FixedCols = Cols` | **30016**, **30017** |
| `FixedRows = -1` | 30009 |
| `FixedRows = n` | **Row, RowSel and TopRow move to n,** the first row below the fixed ones |
| `Row = 0`, a fixed row | **taken** |
| `Row = Rows`, `Row = -1` | 30009 |
| `Col = 0`, a fixed column | taken |
| `Col = Cols` | 30010 |
| `Row = n` | **RowSel becomes n too,** and ColSel becomes Col. `Col = n` sets both as well ([more](#fixedcols-and-the-first-row-shown-when-others-go-2026-12-26-9023-make-native-and-p-code-sp6)) |
| `RowSel = 3`, `ColSel = 3` | taken, and Row and Col unchanged |
| `RowSel = 0` | taken: a selection running up into the fixed row |
| `RowSel = 9` | 30009 |
| `Rows = 3` with Row 4 | **Row and RowSel become 2, the new last row.** No event |
| `Cols = 2` with Col 3 | Col becomes 1 |
| `TopRow = 49` on 50 rows | **TopRow becomes 40,** the last row that leaves the window full. Scroll fires |
| `TopRow = 0`, a fixed row | 30009 |
| `LeftCol = 19` on 20 columns | LeftCol becomes 17 |
| `Row = 40` after TopRow 40 | taken. RowIsVisible(40) True |

**Events raised by code:**
- `Row = n` and `Col = n` raise **LeaveCell** (the old Row and Col), then **EnterCell** (the new ones), then
  **RowColChange**. Setting the cell already current raised nothing.
- **SelChange was not raised by code.** Setting Row, Col, RowSel or ColSel from code never raised it.
- Setting TopRow or LeftCol raised **Scroll**.

### Widths, heights and alignment

| Assignment | Logged |
|---|---|
| `ColWidth(1) = 500` | 495, rounded to whole pixels |
| `ColWidth(1) = 0` | 0 |
| `ColWidth(1) = -1` | **960, the default again** |
| `ColWidth(1) = -2` | **30014** |
| `ColWidth(1) = 100000` | 100005 |
| `ColWidth(-1) = 777` | **every column 780** |
| `ColWidth(Cols) =` | 30010 |
| `RowHeight(1) = 500, 0, -1, -2` | 495, 0, 240 (the default), **30013** |
| `RowHeightMin = 400` | every row reads 405 |
| `RowHeightMin = -1` | 30013 |
| `ColAlignment(1) = 0` to 9 | taken. 10 and -1 are **30005** |
| `CellAlignment = 10` | 30005 |
| `GridLineWidth = 1, 10, 11` | taken. **0 and -1 are 380** |

**The enumerated properties keep their value when they're given one out of range, and raise 380** (asked again on 2026-12-26, hexide-docs: this said they raise nothing. All of them and GridLinesFixed, -1 and 5,
as a literal, a Long, an Integer and a Variant, early and late bound and through CallByName, native code and p-code: 380 in every one of 208 rows):
- FillStyle, SelectionMode, MergeCells, HighLight, FocusRect, GridLines, TextStyle, AllowUserResizing, ScrollBars,
  BorderStyle, Appearance and PictureType were each set to -1 and 5. Each kept its value.
- 2 was taken by those whose range reaches it, and ignored by FillStyle, BorderStyle, Appearance and PictureType.

### Text

- **TextArray(index) is row-major:** index = Row × Cols + Col. On 4 × 3, TextArray(7) is cell 2,1.
- **TextMatrix and TextArray out of range are 381,** read or written.
- **Text sets the current cell when FillStyle is 0, and every cell of the selection when it is 1.**
  - With the selection 1,1 to 2,2 and FillStyle 0, `Text = "one"` changed 1,1 only.
  - With FillStyle 1, it changed all four.
  - **A selection running backwards counts the same:** Row 3, Col 2 with RowSel 1, ColSel 0 covered rows 1 to 3 and
    columns 0 to 2, the fixed column too.
- **Clip reads the selection** as tab-separated cells and CR-separated rows: `B0<TAB>B1<CR>C0<TAB>C1`. A backwards
  selection reads top to bottom, left to right.
- **Setting Clip fills the selection from its top left, cell by cell:**
  - Cells beyond the selection are dropped.
  - A cell the clip has no value for is left as it was. `1<TAB>2<TAB>3<CR>4<CR>5<CR>6` into a 2 × 2 selection set
    `1`, `2`, `4`, and kept the fourth.

### AddItem, RemoveItem and Clear

- **`AddItem "x<TAB>y<TAB>z<TAB>extra"`** appends a row with one tab-separated field per column. A field past the last
  column is dropped.
- **`AddItem "only"`** fills the first column and leaves the rest empty.
- **`AddItem item, n`** inserts the row at n:
  - 0, a fixed row, is **30001**;
  - n past Rows is **30002**;
  - n equal to Rows appends.
- **A CR in an item stays in the one cell.** `"a<CR>b"` made one row, with `a`, CR, `b` in its first cell.
- **RemoveItem n:**
  - 0 is **30000**;
  - 99 is **30002**;
  - removing the last non-fixed row is **30015**.
  - Removing row 1 with Row 2 current left Row at 2, now the next row down.
- **Clear empties every cell's text and formatting,** the fixed cells too: CellBackColor back to 0 and CellFontBold
  False. It keeps Rows, Cols, ColWidth and ColAlignment.
- **Rows reduced and then increased again** brings back empty rows. The text in the removed rows is gone.

### FormatString

**FormatString sets the fixed row's and the fixed column's text, alignment and widths.**
- Its columns are separated by `|`. An optional `;` starts a section of row headings, also `|`-separated.
- The widths it gives, in twips, for MS Sans Serif 8.25:

| FormatString | Fixed text | ColWidth | ColAlignment, FixedAlignment |
|---|---|---|---|
| `<Name\|^Age\|>Amount` | `Name`, `Age`, `Amount` | 510, 375, 630 | **1, 4, 7** |
| `Plain\|Two` | `Plain`, `Two` | 435, 405 | 9, 9 |
| `\|Col1\|Col2;\|Row1\|Row2` | row 0: ``, `Col1`, `Col2`; column 0: ``, `Row1`, `Row2` | **510**, 405, 405 | 9 |
| `;Only rows\|R2\|R3` | column 0: `Only rows`, `R2`, `R3`, from row 0 | 780, and 960 untouched | 9 |
| `A\|\|C` | `A`, ``, `C` | 195, **90**, 195 | 9 |
| `Name     \|Wide` | `Name`, `Wide` | **735**, 465 | 9 |
| `<a\|<b;>x\|>y` | `>x`, `b` in row 0; `>y` in row 1 | 255, 180 | 1, 1 |

- **Each width is the segment's TextWidth plus 90, rounded to pixels.**
  - `Name` measures 420 and gets 510.
  - **Trailing spaces count toward the width but are trimmed from the text:** `Name     ` measures 645, gets 735, and
    shows `Name`.
  - An empty segment gets 90.
  - **Column 0 takes the wider of its column segment and its row headings:** `Row1`'s 420 + 90 = 510.
- **`<`, `^` and `>` set left, centre and right,** 1, 4 and 7, both ColAlignment and FixedAlignment. Without one, the
  column stays 9.
- **The row section is taken literally.** `>x` stayed `>x`, and its first entry overwrote row 0's column-0 text, `a`.
- **Cols grows to fit the column segments, but never shrinks.** `X|Y` on a 5 × 4 grid set columns 0 and 1 and left 2
  and 3 as they were. Five segments on two columns made Cols 5.
- **With no fixed rows or columns, FormatString sets no text,** and raises nothing.
- **FormatString reads back as last assigned.** Changing a fixed cell's text afterwards doesn't change it.

### The Cell properties

- **With FillStyle 0, a Cell property sets the current cell only,** whatever the selection.
- **With FillStyle 1, it sets every cell of the selection.**
- A fixed cell takes them too: cell 0,0 took CellBackColor blue.
- **Read, a Cell property reports the current cell,** Row and Col, whatever FillStyle and the selection.
- **CellFontSize 12 doesn't grow the row.** RowHeight(3) stayed 240.

### Sort

**Sort sorts the rows from Row to RowSel, keyed on the columns from Col to ColSel, left to right.** With `Row` equal to `RowSel` it sorts every row but the fixed ones, and a `Compare` that answers more than 1 ends it: [measured
later](a-flexgrids-sort.md).
- The whole row moves, the fixed column's text too.
- The fixed rows don't move.
- The keys were the non-fixed column 1, holding `10`, `9`, `b`, `B` and `a` in rows r1 to r5:

| Sort | Order of column 1 |
|---|---|
| 1, generic ascending | `9`, `10`, `a`, `B`, `b`: **numbers first, by value**, then text ignoring case |
| 2, generic descending | `b`, `B`, `a`, `10`, `9` |
| 3, numeric ascending | `b`, `a`, `B`, `9`, `10`: text counts as 0 |
| 4, numeric descending | `10`, `9`, `B`, `a`, `b` |
| 5, string ignoring case, ascending | `10`, `9`, `a`, `B`, `b` |
| 6, string ignoring case, descending | `b`, `B`, `a`, `9`, `10` |
| 7, string, ascending | `10`, `9`, `a`, **`b`, `B`**: the locale's order, a lower-case letter before its capital |
| 8, string, descending | `B`, `b`, `a`, `9`, `10` |
| 9, custom | by the **Compare** event's Cmp. By length, it raised Compare 4 times for 5 rows |
| 10 | **380** |

- **Rows whose keys tie aren't kept in their order.** Each run started from the previous one's order, and tied keys
  came out swapped as often as not: in run 1, `B` (r4) came before `b` (r3).
- **Col 2 with ColSel 1** keyed on columns 1 then 2, left to right, as Col 1 with ColSel 2 would.

#### How ties resolve: the algorithm (2026-10-27)

**The question.** The rows above whose keys tied came out in an order no simple rule gave. Is that order random, or a
rule?

**The probe:**
- **Each row carried its identity.** Every row held its original number in a second column, in RowData and in its fixed
  column's `h` number, so a row could be followed through a sort. All three always moved together.
- **Every sort started from a freshly filled grid,** keyed on column 1 over all the non-fixed rows, and ran twice.
- **The first run:** grids of 2, 3, 5, 8 and 17 rows, under Sorts 1 to 8, with five key patterns:
  - all `k`;
  - `a` and `b` alternating;
  - `1, 2, 0` repeating;
  - `a` and `A` alternating;
  - `1`, `0` and `x` mixed.

  Then Sort 9 on 2, 3, 5 and 8 rows, with four Compare handlers:
  - `-1, 1, 0` in turn, whatever the rows;
  - by row number, descending;
  - always 0;
  - by row number, ascending.

  Every Compare's Row1, Row2, the rows at those positions, and the Cmp returned were logged.
- **A held-out second run,** predicted before it was looked at:
  - pseudo-random keys over four or five values;
  - grids of 17, 33 and 100 rows under Sorts 1 to 8;
  - a sub-range, rows 3 to 8 of 10;
  - Sort 9 on 17 and 33 rows with a handler returning `1, -1, 1, 0, -1` in turn.
- Native and p-code logged the same lines. **Every sort repeated exactly:** the order is a rule, not noise.

**The rule fits every row of both runs exactly.** That is 200 orders in the first run and 72 in the second, the two
sub-range sorts, and all 18 custom sorts Compare by Compare, 155 calls in the longest. Sort is a deterministic
median-of-three quicksort, run after a check for a range already in order, with rows swapped in place as it goes:

```
sort(range):
    for each adjacent pair (k, k+1) in the range:      ' the check: stop at the first pair out of order
        if compare(k, k+1) > 0 then goto unsorted
    return                                              ' already in order: nothing moves
unsorted:
    quicksort(first, last)

quicksort(lo, hi):
    if hi <= lo then return
    mid = (lo + hi) \ 2
    if compare(lo, mid) > 0 then swap lo, mid
    if compare(lo, hi)  > 0 then swap lo, hi
    if compare(mid, hi) > 0 then swap mid, hi
    if hi - lo < 2 then return                          ' two rows: done
    swap mid, hi - 1                                    ' the pivot waits at hi - 1
    p = hi - 1:  i = lo:  j = p
    do
        do: i = i + 1: loop while compare(i, p) < 0
        do: j = j - 1: loop while compare(j, p) > 0
        if i >= j then exit do
        swap i, j
    loop
    swap i, p
    quicksort the smaller of (lo, i - 1) and (i + 1, hi) first, the left one when they are the same size
    then the other
```

- **`compare(a, b)` of a row with itself is 0 and never reaches the Compare event.** That is why a two-row range logs
  two Compares from quicksort, and a three-row range four.
- **For Sorts 1 to 8, `compare` is that sort's ordering of the key columns.** Its descending sorts are the ascending
  comparison negated, not the ascending result reversed: their tie orders differ.
- **Rows whose keys are all equal never move**, at any size, because the first check finds no pair out of order. Nor
  does a range already in order under the sort, Sort 9's included: a handler returning 0, or always the right sign,
  is asked n - 1 times and nothing moves.
- **With some keys different, ties are scrambled the way the partition leaves them.** For example, Sort 1 on `a1 b2 a3
  b4 a5 b6 a7 b8` gives `a1 a7 a3 a5 b6 b4 b2 b8`, and Sort 2 gives `b4 b6 b8 b2 a3 a7 a5 a1`. Up to 5 rows the tie
  orders happened to look stable; from 8 rows on they don't.
- **Row and RowSel in either order give the same range.** Rows 3 to 8 sorted alone, and with Row 8 and RowSel 3, came out
  the same, the rows outside untouched, as the rule predicts for that range.
- **Row1 and Row2 in Compare are positions at the moment of the call, not original rows.** Rows have already moved by
  the time later Compares arrive. A handler reading `TextMatrix(Row1, c)` sees the row now at Row1.

**What the earlier probe saw is consistent with this.** Each of its runs started from the previous run's order, and
tied keys "came out swapped as often as not". From a different starting order, the same partition leaves ties in a
different order.

### Events, with real input

**The probe:**
- A 30 × 6 grid holding `r,c` in every cell, one fixed row and column, run on the guest's console.
- A driver clicked and typed for real and marked each action in the log, which recorded every event.
- Native and p-code logged the same lines, mouse coordinates apart.

| Action | Events, in order |
|---|---|
| Click cell 2,2, with 1,1 current | **LeaveCell (1,1), EnterCell (2,2), RowColChange, then MouseDown**, SelChange, MouseUp, Click |
| Click the current cell again | MouseDown, MouseUp, Click |
| Shift+click 4,3 | MouseDown, with RowSel and ColSel already 4 and 3, SelChange, MouseUp, Click. Row and Col stay |
| Ctrl+click 3,1 | as a plain click. There is no multiple selection |
| Drag from 1,1 to 3,2 | the cell change at the press, MouseDown, SelChange, MouseUp, Click: RowSel 3, ColSel 2 |
| Click column heading 0,2 | Row 1, Col 2, RowColChange, MouseDown, then **RowSel 29: the whole column**. SelChange, MouseUp, Click |
| Click row heading 3,0 | Row 3, **Col 1**, then ColSel 5: the whole row |
| Click the corner, 0,0 | Row 1, Col 1, RowSel 29, ColSel 5: everything |
| Double-click 2,3 | the cell change, MouseDown, SelChange, MouseUp, Click, **DblClick, SelChange, MouseUp** |
| Right-click 5,2 | MouseDown and MouseUp with Button 2, then **Click**. The current cell doesn't move |
| Drag a column border in the fixed row, AllowUserResizing 3 | **no event at all.** ColWidth(1) went from 960 to 1545 |

- **The cell changes before MouseDown.** In MouseDown, Row and Col are already the clicked cell's, and MouseRow and
  MouseCol are the cell under the pointer: 0 for a heading.
- **Mouse X and Y are in twips.**
- **Clicking a heading never makes the fixed cell current.** It moves to the first non-fixed cell of that column or row
  and selects the whole column or row.
- **With AllowBigSelection False, a heading click selects only that first cell:** RowSel 1, ColSel 3.
- **SelectionMode 1 (by row)** keeps Col at 1, the first non-fixed column, and ColSel at the last.
  - A click on 3,3 gave Row 3, Col 1, ColSel 5.
  - Down raised SelChange twice, once for the new cell and once for the row.
  - Right changed nothing but raised SelChange twice.
- **SelectionMode 2 (by column)** keeps Row at 1 and RowSel at the last: a click on 2,2 gave Row 1, Col 2, RowSel 29.

**The keyboard:**

| Key | Effect |
|---|---|
| Down, Up, Left, Right | one cell. LeaveCell, **SelChange, EnterCell**, RowColChange: SelChange comes before EnterCell, unlike a click |
| Right into a column not wholly shown | Scroll first, LeftCol 1 to 2 |
| Home, End | the first and last non-fixed column of the row |
| Ctrl+Home, Ctrl+End | cell 1,1 and the last cell, 29,5. Two Scroll events, rows then columns |
| PageDown, from 1,1 | **Row 11, TopRow 2** |
| PageUp | back to Row 1, TopRow 1 |
| Shift+Down, Shift+Right | extend the selection. SelChange only |
| Enter, a letter | KeyDown, KeyPress, KeyUp. Nothing moves, and nothing is edited |
| Tab, Shift+Tab | move the focus out of the grid and back. The grid doesn't keep Tab |

- **KeyDown isn't raised for the keys the grid moves on:** the arrows, Home, End and the Page keys.
- **KeyUp was raised for some of them and not others.** Home, End, Ctrl+Home, Ctrl+End, PageUp, PageDown and the
  Shift+arrows raised it; the plain arrows didn't. Native and p-code agreed on this, and no rule explains it.

### Keyboard selection under each SelectionMode (2026-10-27)

**The probe:**
- **The grid:** the same 30 × 6 grid, rows 1 to 29 and columns 1 to 5 not fixed, 5000 × 3000 twips.
- **The modes:** SelectionMode 0, 1 and 2, each with AllowBigSelection True and then False.
- **The start:** before each group of keys, the program set the mode, TopRow and LeftCol 1, then **Row 3, Col 2, RowSel
  3 and ColSel 2**, and gave the grid the focus.
- **The input:** real keys from SendKeys on the guest's console. A Timer logged Row, Col, RowSel, ColSel, TopRow, LeftCol
  and the count of SelChange events whenever they changed.
- **The builds:** native and p-code logged the same lines. A first native run lost the Shift of one Shift+End to
  SendKeys, and a second run matched p-code exactly.

**AllowBigSelection made no difference to any key,** in any mode. It governs only a click on a heading, above.

**Setting the selection from code isn't forced to the mode.** In modes 1 and 2 the start read RowSel 3 and ColSel 2, a
single cell. The first key then widened it to the row or the column.

**SelectionMode 0, free:**

| Keys, from 3,2 | Row, Col | RowSel, ColSel | Scrolled |
|---|---|---|---|
| Shift+Down, twice | 3, 2 | 4, 2; then 5, 2 | |
| Shift+Right | 3, 2 | 5, 3 | |
| Shift+Up, three times | 3, 2 | 4, 3; 3, 3; **2, 3: past the anchor** | |
| Shift+Left, twice | 3, 2 | 2, 2; **2, 1, the first non-fixed column** | |
| Shift+Home; Shift+End; Shift+Home | 3, 2 | 3, 1; 3, 5; 3, 1 | LeftCol 3 at Shift+End, 1 again after |
| Shift+PageDown; Shift+PageUp | 3, 2 | **13, 2: 10 rows on**; 3, 2 | TopRow 4; TopRow 3 |
| Ctrl+Home | **1, 1** | 1, 1 | |
| Ctrl+End | **29, 5** | 29, 5 | TopRow 20, LeftCol 3 |
| Ctrl+Shift+End; Ctrl+Shift+Home | 3, 2 | **29, 5**; **1, 1** | TopRow 20, LeftCol 3; then 1, 1 |
| Down; Right; Home; End | 4, 2; 4, 3; 4, 1; 4, 5 | the same: **a plain key collapses the selection** | LeftCol 3 at End |

- **The anchor is Row and Col.** The Shift keys move only RowSel and ColSel, and Row and Col never moved.
- **Each key that changed the selection raised one SelChange.**

**SelectionMode 1, by row:**

| Keys, from 3,2 | Row, Col | RowSel, ColSel | SelChange |
|---|---|---|---|
| Shift+Down, twice | 3, 2 | **4, 5**; 5, 5: the whole rows | one each |
| Shift+Right | | nothing | none |
| Shift+Up, three times | 3, 2 | 4, 5; 3, 5; 2, 5 | one each |
| Shift+Left, twice | | nothing | none |
| Shift+Home; Shift+End; Shift+Home | 3, 2 | 3, 5; then nothing; nothing | one, then none |
| Shift+PageDown; Shift+PageUp | 3, 2 | 13, 5; 3, 5. TopRow 4; 3 | one each |
| Ctrl+Home | **1, 2: Col stayed 2** | 1, 5 | **two** |
| Ctrl+End | **29, 2** | 29, 5. TopRow 20, **LeftCol still 1** | two |
| Ctrl+Shift+End; Ctrl+Shift+Home | 3, 2 | 29, 5, TopRow 20; 1, 5 | one each |
| Down | 4, 2 | 4, 5 | two |
| Right; Home; End | **4, 2: nothing moved** | 4, 5 | **two each** |

- **Col never moved.** It stayed at 2, where the code put it, through Ctrl+Home and Ctrl+End. A click sets Col to 1, the
  first non-fixed column, as measured above. A key doesn't.
- **ColSel is always the last column,** and the grid never scrolled sideways.
- **Left, Right, Home and End move nothing, with or without Shift.** Plain, they still raised SelChange twice.

**SelectionMode 2, by column:**

| Keys, from 3,2 | Row, Col | RowSel, ColSel | SelChange |
|---|---|---|---|
| Shift+Down | 3, 2 | **29, 2: the whole column** | one |
| Shift+Down again; Shift+Up, three times | | nothing | none |
| Shift+Right | 3, 2 | 29, 3 | one |
| Shift+Left, twice | 3, 2 | 29, 2; 29, 1 | one each |
| Shift+Home; Shift+End; Shift+Home | 3, 2 | 29, 1; 29, 5, LeftCol 3; 29, 1 | one each |
| Shift+PageDown; Shift+PageUp | 3, 2 | 29, 2, **no scroll**; then nothing | one, then none |
| Ctrl+Home | **3, 1: Row stayed 3** | 29, 1 | two |
| Ctrl+End | **3, 5** | 29, 5. **TopRow still 1**, LeftCol 3 | two |
| Ctrl+Shift+End; Ctrl+Shift+Home | 3, 2 | 29, 5, LeftCol 3; 29, 1 | one each |
| Down | **3, 2: nothing moved** | 29, 2 | one |
| Right; Home; End | 3, 3; 3, 1; 3, 5 | 29, 3; 29, 1; 29, 5 | two each |

- **Row never moved.** It stayed at 3 through Ctrl+Home and Ctrl+End, and the grid never scrolled down.
- **RowSel is always the last row.** Up, Down and the Page keys, with or without Shift, select nothing new.
- **For the selection, mode 2 is mode 1 turned through a right angle.** The SelChange counts are as the tables give
  them. This probe pressed no plain Up or Down in mode 2 after the selection had widened, so it doesn't show whether a
  key that moves nothing raises two SelChanges here, as it does in mode 1.

### Keys at the edges, and clicks in every SelectionMode (2026-12-26, #9035, `/make`, native and p-code, SP6)

**The question.** What does an arrow do in the last row, Page Down with less than a page left, or a key pressed while a fixed cell is current? And what does a click select with whole rows or columns?

**The probe:**
- **The grids:** 4 by 4 cells with one fixed row and column, 5000 by 3000 twips; 30 by 4 and 30 by 10, which don't fit; and some without fixed cells or with nothing but them.
- **The input:** real keys, plain, with Shift, Ctrl and both, from up to nine starting cells in each SelectionMode, and real clicks and drags, plain, with Shift and double, inside the cells and beside them.
- **The rows:** 780 for the keys and 273 for the mouse, all in `IDE/HexIDE.Runtime.Integration.Tests/TestData/FlexGrid`, as the tests read them.
- **The builds:** native and p-code agreed in every row. In five rows of the mouse only p-code counts, since another window had the foreground in the native run.

**The keys:**
- **At an edge a key does nothing,** and raises no event. If the current cell is out of sight it's scrolled to, with a `Scroll`, even so. With Shift it isn't.
- **`Scroll` comes after `LeaveCell` and before `SelChange`,** the rows' before the columns'. The table above says "Scroll first", and HexIDE took that as before `LeaveCell`; these rows have the same step, Right from 1,3 to 1,4, and every one has `LeaveCell` first.
- **With whole rows or columns `Scroll` comes later,** after `RowColChange` and before the second `SelChange`.
- **With Ctrl every key goes as far as there are cells:** Up, Page Up and Home to the first row, Down, Page Down and End to the last, Left and Right to the first and last column. Home and End change both. Alt+Home does nothing.
- **Page Up and Page Down go as far as there are rows,** and not a page or nothing.
- **From a fixed cell Down, Right, Home, End and Page Down go into the data.** Up and Left leave it where it is. Page Up from the header goes to the first row that isn't fixed.
- **With whole rows or columns a key sets the one cell first and widens it after that.** Each of the two raises `SelChange` where it changes something: two for a whole row that moves, one for a key that only widens, none at an edge with
  the row already whole. (discriminating: `Up` from 1,1 with nothing else selected raises one, and from 2,2 to 3,3 `Left` raises two)

**Code that moves the current cell doesn't scroll:** after `Row = 40` and `Col = 9` in a grid on the screen, TopRow and LeftCol are still 1, and no `Scroll` comes, after `Refresh` neither. The next key goes to that cell. HexIDE scrolled at once.

**A `LeaveCell` handler can't change where the cell goes.** With `Col = 3` in it, `Row = 4` from 2,2 raises the events for 2,3 in between and ends at 4,2. So do a key and a click. If the handler takes the rows away, `Rows = 2`, VB6 goes to row 3 of two all the
same. HexIDE stays on the last row there is.

**A click:**
- **Under the last row, or right of the last column, it counts for the nearest cell,** in `MouseRow` and `MouseCol` too.
- **In MouseDown a heading's column or row is selected whole already.** The table above has RowSel 29 after MouseDown; these rows read it in the event itself.
- **`SelChange` comes when the button goes up, before `MouseUp`.** A drag raises one, however many cells it crosses.
- **SelectionMode 1:** the current cell is in the row's first column that isn't fixed, and ColSel is the last. A column's heading selects the first row, the corner everything.
- **SelectionMode 2** is the same turned: Row is the first that isn't fixed, and RowSel the last.
- **Shift+click on a heading** takes the whole column, or the row, and moves the current cell to its start: from 2,2 a Shift+click on the heading of column 1 gives Row 1, Col 2, RowSel 3 and ColSel 1.
- **With AllowBigSelection False** a heading counts as the first cell beside it, and so does the corner.
- **A second press of a double click selects nothing.** It raises `SelChange` once more where the first click had changed the selection.

### Drawing

Screenshots on Windows 10 at 96 dpi, one fresh form per state, native code:
- **The default grid:**
  - Every cell is 64 × 16 pixels, 960 × 240 twips.
  - The fixed cells are grey and raised.
  - The rest of the control, past the last cell, is BackColorBkg's dark grey.
  - A scroll bar shows only when its cells don't fit.
- **Alignment:**
  - 0 to 8 put the text left, centre or right, and top, middle or bottom, in threes: 0 left top, 4 centred, 8 right
    bottom.
  - **With FixedAlignment left at 9, a fixed row's cell follows its column's ColAlignment:** `a0` sat top left over
    column 1, whose ColAlignment was 0.
- **9, general:**
  - Text is left and numbers right, middle.
  - **The test is the first character:**
    - right: `123`, `-4.5`, `1,5`, `1e3`, and **`12abc`**;
    - left: `abc`, `$3`, ` 7` with a leading space, and `#1/1/2000#`.
- **Text too wide is clipped at the cell's edge,** with no ellipsis, and doesn't run into the next cell.
- **WordWrap True wraps a cell's text within it,** clipped at the cell's bottom.
- **Changing the grid's Font.Size makes every row taller.** At 12 point the rows grew to fit, though CellFontSize 12 on
  one cell didn't grow its row (group 1).
- **Merging:**
  - With MergeCells 1 (free), MergeCol(1) True, and column 1 holding `a`, `a`, `a`, `b`, `b`, rows 1 to 3 drew as one
    cell with `a` centred in its height.
  - Rows 4 and 5, with MergeRow True, merged across: `b`, `b`, `b` in row 4 drew as one cell over columns 1 to 3, and
    `b`, `b`, `c` in row 5 merged columns 1 and 2.
  - **With MergeCells 2 (restrict rows) and only MergeCol set, nothing merged.**
- **GridLines:**
  - 0 drew no lines between the non-fixed cells, the fixed cells keeping theirs.
  - 2 (inset) and 3 (raised) draw 3D lines.
  - GridLineWidth 3 thickens the lines.
- **TextStyle** 1 and 2 draw the text raised or inset.
- **A CellPicture is drawn in the cell with the text over it,** at CellPictureAlignment's place: top left by default,
  centred at 4.
- **The colours:**
  - BackColor and ForeColor are the non-fixed cells';
  - BackColorFixed and ForeColorFixed the fixed cells';
  - BackColorBkg the empty area;
  - GridColor and GridColorFixed the lines.
- **The selection:**
  - The current cell is never highlighted. It is drawn normally, with the focus rectangle, and the rest of the
    selection in BackColorSel and ForeColorSel.
  - FocusRect 2 draws a heavier rectangle.
  - HighLight 0 draws no highlight.
  - **HighLight 2, with the focus elsewhere, drew neither the highlight nor the focus rectangle.**
- **The Cell properties draw per cell,** a fixed cell included: CellBackColor, CellForeColor, bold, italic, underline
  and size.
- **FixedRows and FixedCols 0** draw every cell white.
- **Appearance 0, BorderStyle 0 and ScrollBars 0** drew a flat grid with no border and no scroll bars, the cells running
  off the edge.

### The saved files

**The programs:**
- **The save:** a form written by hand, opened in VB6's IDE, dirtied with a comment and saved. VB6's save is in
  `corpus/inbox-controls/pending/msflexgrid/`.
  - MSFlexGrid1 had every property off its default, its lines in reverse order.
  - MSFlexGrid2 had only its position, extents and `_Version`.
  - A third grid was double-clicked from the toolbox first.
- **The read:** both forms were read back at run time, natively and as p-code. All four runs logged the same lines.

**The double-clicked grid** is the bare block, 1500 × 750, centred on the 9600 × 7200 form:

```
   Begin MSFlexGridLib.MSFlexGrid MSFlexGrid3 
      Height          =   750
      Left            =   4050
      TabIndex        =   2
      Top             =   3225
      Width           =   1500
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
   End
```

**The order VB6 writes the lines in,** whatever order they were read in: the extender's, the extents and `_Version`, then

```
Rows, Cols, FixedRows, FixedCols, RowHeightMin, BackColor, ForeColor, BackColorFixed,
ForeColorFixed, BackColorSel, ForeColorSel, BackColorBkg, GridColor, GridColorFixed,
WordWrap, Redraw, AllowBigSelection, ScrollTrack, RightToLeft, TextStyle, TextStyleFixed,
FocusRect, HighLight, FillStyle, GridLines, GridLinesFixed, ScrollBars, SelectionMode,
MergeCells, AllowUserResizing, PictureType, BorderStyle, Appearance, MousePointer,
GridLineWidth, FormatString, the Font block, OLEDropMode
```

- **Every property is saved under its own name, and only when off its default.** `FixedCols = 0` was written because the
  default is 1.
- **The font is a `BeginProperty Font` block.**
- **Cell text is not saved.** The only text the file carries is FormatString, and there is no `.frx`.
- **Loading applies FormatString to the loaded grid.**
  - `<A|^B|>C|D` on 5 rows and 4 columns, FixedRows 2 and FixedCols 0, put `A` to `D` in row 0.
  - It set ColAlignment and FixedAlignment to 1, 4, 7 and 9.
  - The widths, 225 each, are measured in the grid's own font, Arial 9.75 bold.
- **Row and Col start at the first non-fixed cell:** Row 2, Col 0.
- **RowHeightMin 300 made every row 300.**
- **`RightToLeft = -1` was written, but read False at run time.**
- **The minimal block loads with the defaults** of group 1.

### Values that aren't text, in a cell and as an index (2026-12-23, #8079, `/make`, native and p-code, SP6)

**The question.** `TextMatrix` and `Text` take a String. What becomes of a number, a date, True or an object? (hexide-docs, on the Win10 guest, whose short date is `dd/mm/yyyy`.)

**Put in a cell.** `TextMatrix` and `Text` answer alike but for one row. A row that raises keeps the old text:

| Value | By name | Through an `Object` |
|---|---|---|
| `5 As Integer` | `5` | `5` |
| `-5` | `-5` | `-5` |
| `100000 As Long` | `100000` | `100000` |
| `CByte(7)` | `7` | `7` |
| `1.5` | `1.5` | `1.5` |
| `0.1` | `0.1` | `0.1` |
| `1E+20` | `1E+20` | `1E+20` |
| `1 / 3` | `0.333333333333333` | `0.333333333333333` |
| `CSng(0.1)` | `0.1` | `0.1` |
| `CCur(2.5)` | `2.5` | `2.5` |
| `CDec(1.25)` | `1.25` | `1.25` |
| `True` | `True` | `True` |
| `False` | `False` | `False` |
| `#1/2/2026#` | `02/01/2026` | `02/01/2026` |
| `#1/2/2026 3:04:05 PM#` | `02/01/2026 15:04:05` | `02/01/2026 15:04:05` |
| `Null` | 94 | 13 |
| `Empty` | empty | empty |
| `CVErr(5)` | 13 | 13 |
| `Nothing` | 91 | 451 in `TextMatrix`, 438 in `Text` |
| `Array(1)` | 13 | 13 |
| `"abc"` | `abc` | `abc` |
| `a Label` | `lab` | `lab` |
| `a Collection` | 450 | 13 |

**As `TextMatrix`'s index,** the same for a read and a write. A fraction is rounded, and a half goes to the even number:

| Row, column | By name | Through an `Object` |
|---|---|---|
| `"1", 1.5` | row 1, column 2 | row 1, column 2 |
| `1, 0.5` | row 1, column 0 | row 1, column 0 |
| `1, 2.5` | row 1, column 2 | row 1, column 2 |
| `CByte(1), CCur(2)` | row 1, column 2 | row 1, column 2 |
| `True, 1` | 381 | 381 |
| `"a", 1` | 13 | 13 |
| `Null, 1` | 94 | 13 |
| `Empty, 1` | row 0, column 1 | row 0, column 1 |
| `1, 9` | 381 | 381 |
| `-1, 1` | 381 | 381 |
| `"1", "2"` | row 1, column 2 | row 1, column 2 |
| `0.5, 1` | row 0, column 1 | row 0, column 1 |
| `1.5, 1` | row 2, column 1 | row 2, column 1 |
| `-0.4, 1` | row 0, column 1 | row 0, column 1 |

**`AddItem`, `TextArray`, `Clip` and `FormatString`** convert the same way: True is `True`, a date is `02/01/2026`, 1.5 is `1.5`, and Empty is an empty text. Null is 94 by name and 13 through an
`Object`.

**`Row`** takes a Long and refuses one it doesn't have with 30009, "Invalid Row Value": 5, 5.5, `"5"`, True and 99 on a grid of five rows. 4.5 is 4, and `"a"` is 13. `TextArray(99)` and
`TextArray(True)` are 381.

### FixedCols, and the first row shown when others go (2026-12-26, #9023, `/make`, native and p-code, SP6)

A grid 3000 by 1500 twips, with one fixed row and column. Shown and not shown, the answers are the same.

| The steps | Row RowSel | Col ColSel | FixedRows FixedCols | TopRow LeftCol | |
|---|---|---|---|---|---|
| 5 rows, `Row = 3`, `RowSel = 4`, `FixedRows = 1` | 3 4 | 1 1 | 1 1 | 1 1 | **it's 1 already, so nothing moves** |
| the same, `FixedRows = 2` | 2 2 | 1 1 | 2 1 | 2 1 | |
| 5 columns, `Col = 3`, `ColSel = 4`, `FixedCols = 1` | 1 1 | 3 4 | 1 1 | 1 1 | nothing moves |
| the same, `FixedCols = 2` | 1 1 | 2 2 | 1 2 | 1 2 | |
| the same, `FixedCols = 0` | 1 1 | 0 0 | 1 0 | 1 0 | |
| the same, `FixedCols = -1` | 1 1 | 3 4 | 1 1 | 1 1 | 30010 |
| 5 columns, `FixedCols = 5` or 6 | 1 1 | 1 1 | 1 1 | 1 1 | 30017 |
| 50 rows, `TopRow = 20` | 1 1 | 1 1 | 1 1 | 20 1 | one `Scroll` |
| the same, `Rows = 51` or 40, `AddItem`, `RemoveItem 3`, `Clear`, `Cols = 6`, `FixedRows = 1` | 1 1 | 1 1 | 1 1 | 20 1 | no event |
| the same, `Rows = 21`, 20 or 10 | 1 1 | 1 1 | 1 1 | **17, 16, 6** | **the last page, and no `Scroll`** |
| the same, `FixedRows = 2` | 2 2 | 1 1 | 2 1 | 2 1 | |
| 50 columns, `LeftCol = 20`, `Cols = 10` | 1 1 | 1 1 | 1 1 | 1 8 | |
| 50 rows, `Row = 40` | 40 40 | 1 1 | 1 1 | **1** 1 | the grid doesn't scroll to it |

**`Row = n` and `Col = n` take the whole selection away,** its rows and its columns, without a `SelChange`. On a grid of 6 by 6 with 2,2 to 4,4 selected:

| Then | Row RowSel | Col ColSel | |
|---|---|---|---|
| `Row = 2`, which it is, or `Col = 2` | 2 2 | 2 2 | **no event, and nothing is selected any more** |
| `Row = 3` | 3 3 | **2 2** | LeaveCell, EnterCell, RowColChange |
| `Col = 3` | **2 2** | 3 3 | the same three |
| `RowSel = 3`; `ColSel = 3` | 2 3; 2 4 | 2 4; 2 3 | the other end stays |
| `FixedRows = 2` | 2 2 | 2 4 | the columns stay selected |
| `FixedCols = 2` | 2 4 | 2 2 | the rows stay selected |
| `Rows = 4`; `Cols = 4` | 2 3; 2 4 | 2 4; 2 3 | cut to what's there |
| `Rows = 2`; `Cols = 2` | 1 1; 2 4 | 2 4; 1 1 | |
| `Rows = 7`, `AddItem`, `RemoveItem 4`, `Clear`, `Sort = 1`, `SelectionMode = 1`, `TopRow = 2`, `Row = 9` (30009) | 2 4 | 2 4 | stays |

**`Clear` keeps `RowHeight` and `RowData`** as well as the widths and the alignment of the columns, and takes every cell's text, colours, `CellFontBold` and `CellAlignment`. **`AddItem x, n` and `RemoveItem n` move the heights, the
`RowData` and the cells' looks with their rows;** a new row has the usual height and no colours.

What happens to the fixed rows when `Rows` becomes less than they are, and a grid with only its header, is on a page of its own, `an-msflexgrid-with-only-its-header.md`.

### Rows and columns that come, go and change places, and what is theirs (2026-12-26, #9041, `/make`, native and p-code, SP6)

A grid was painted in one cell of row 3 and column 2 (`CellBackColor`, `CellFontBold`, `CellAlignment`), with a `RowHeight`, a `ColWidth`, a `ColAlignment`, `RowData` and `ColData`. Then the program changed the
grid and read all of it back.

- **What a row has goes with it:** its texts, its cells' looks, its `RowHeight` and its `RowData`. `AddItem x, n` and `RemoveItem n` move them, a new row has none of them, and what the removed row had is gone.
- **`Rows` and `Cols` made smaller lose what was in the rows and columns that go,** for good: made larger again, the row is 240 high, the column 960 wide, `ColAlignment` 9, `RowData` and `ColData` 0, and no cell has a
  look. A painted row that stays keeps everything, also as the last one. (discriminating: `Rows = 4` with row 3 painted keeps it, `Rows = 3` doesn't)
- **`RowPosition(3) = 1` and `ColPosition(3) = 1` put a row or a column at another place,** with everything that is its own, and those between move by one. The current cell and the selection stay where they are. The same
  place does nothing. A place that isn't there, on either side, is **381**.
- **`RowData` and `ColData` hold a Long,** 0 at first: `"12"` is 12, 1.5 is 2 and 2.5 is 2, `True` is -1, `Empty` is 0, `"x"` is 13, `Null` is 94 and 3000000000 is 6. The index is converted the same way. A row that isn't
  there is 30009 and a column 30010, as for `RowHeight` and `ColWidth`.
- **`CellAlignment` of a cell that was given none reads 0,** also where its column has a `ColAlignment`.

**Heights.** `RowHeightMin` counts for the rows that were given no height: they are at least that high, and go back when it's taken down again. A row with a `RowHeight` keeps it, also one that is lower. (discriminating:
heights 300, 900 and 100 stayed through a `RowHeightMin` of 400, 200, 1000 and 0, while the other rows were 405, 240, 1005 and 240) `RowHeight(n) = -1` takes a row's own height back. `RowHeight(-1) = 500`,
`ColWidth(-1) = 700` and `ColAlignment(-1) = 1` set every row or column there is, and not those that come later. Reading `RowHeight(-1)` is 30009.

**`TopRow` and `LeftCol`.** A row that isn't there or is fixed is 30009, a column 30010.

- **Where the grid has room for all its rows, `TopRow` stays on the first one under the headings,** with 0 to 3 fixed rows, and `LeftCol` where all columns fit. Where they don't, it stops at the last full page. (discriminating: 12 rows of 240 fit into 2940, and
  with 13 `TopRow` stops at 2)
- **A grid that once had more rows than it has room for goes on scrolling, also when they all fit again.** The same log, `AddItem` and `TopRow = Rows - 1`, twice in one grid of 5000 by 3000, with `Rows = 1` before each:

  | line | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 | 13 | 14 |
  |---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
  | the first time | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 2 | 3 | 4 |
  | the second time | **1** | **2** | **3** | **4** | **5** | **6** | **7** | **8** | **9** | **10** | **11** | 2 | 3 | 4 |

  The second time only the newest line is in sight until the grid is full, with no scroll bar to reach the others. `TopRow` goes back to 1 with another number of rows or another `Height`, and the next `TopRow = 4` scrolls again.
- **Only with `ScrollBars` 3 and no bar at the bottom.** With `ScrollBars` 2, or with 12 columns, the second time is like the first. (`Rows = 50` and then 5 does it. 23 other things don't, such as `Rows = 6` and then 5,
  another width or height, texts, `AddItem` or `Redraw`. 90 rows, shown and only loaded, native and p-code, 2026-12-28)
- **Overturned:** this page first gave the second row for the rule. The grid it was measured on had held 50 rows before.
- **HexIDE stays on the first row, always:** it's what VB6 does in a new grid, and the leftover hides rows that nothing brings back.

**Keys in grids with more headings.** Two and three fixed rows and columns, and a grid where every row is fixed, 273 presses:

- **A step goes into the data from a heading, whichever way:** Up from row 1 of two fixed ones goes to row 2, Left from column 1 to column 2, Down from row 0 to row 2. Page Up from row 0 goes to row 2 as well.
- **Only row 0 has nothing above it** and column 0 nothing to its left, so Up and Left do nothing there.
- Where all rows are fixed, Down, Page Up and Page Down go to the last one, and Up from row 1 of three goes to row 2.

**A handler that takes away the cell gone to.** VB6 goes there all the same, and `Row` then names no row. HexIDE stays on the last one there is.

**Overturned: a Shift key doesn't always raise `SelChange`.** In two sittings Shift+Down in the same grid raised none, where three earlier ones had it each time. What decides it is a click: until somebody has pressed the
mouse button in the grid, a Shift key, and the wider half of a key under `SelectionMode` 1 and 2, change `RowSel` and `ColSel` without a word. After the first click each raises `SelChange`. (discriminating: the same key was
pressed after each of 22 statements and mouse moves, and only the click made the difference) The documentation has it raised whenever the selection changes, so HexIDE does that from the start.

### Settings, headings, places, and sizing with the mouse (2026-12-26, #9046, `/make`, native and p-code, SP6)

**`Redraw = False` stops the drawing and nothing else.** `TopRow`, `RowPos`, `RowIsVisible`, keys and their events answer as with it on.

- A cell coloured meanwhile stays as it was on the screen, also after the grid's and the form's `Refresh`. Hidden and shown again, the grid is empty.
- `Redraw = True` draws with the next message, not at once. `Refresh` draws at once.
- It takes a Boolean: 2 is `True`, `Empty` is `False`, `"x"` is 13 and `Null` is 94.

**The settings and their limits.** Each reads back as a Long, but for the two Booleans. A value past the last is **380** and leaves the one before.

| Member | At first | Takes |
|---|---|---|
| `AllowUserResizing` | 0 | 0 to 3 |
| `MergeCells` | 0 | 0 to 4 |
| `TextStyle`, `TextStyleFixed`, `CellTextStyle` | 0 | 0 to 4 |
| `BorderStyle`, `Appearance` | 1 | 0 and 1 |
| `ScrollTrack` | `False` | a Boolean |
| `OLEDropMode`, `PictureType` | 0 | 0 and 1 |
| `RightToLeft` | `False` | `True` is 380, on an English Windows |
| `MergeRow(n)`, `MergeCol(n)` | `False` | a Boolean. A row that isn't there is 30009, a column 30010, to read as well |

**A form's file isn't checked:** `AllowUserResizing = 7`, `MergeCells = 9`, `BorderStyle = 3`, `Appearance = 2` and `TextStyle = 9` load, and read 7, 9, 3, 2 and 9.

**The border.** With `Appearance` 1 it's a sunken edge two pixels wide, with 0 a line of one, and with `BorderStyle` 0 there's none. The scroll bars are 17 pixels wide and inside it. The mouse events count from inside it.

**Where the cells are.**

- `RowPos(n)` and `ColPos(n)` count from the first cell of all, without the border. A row scrolled away at the top has a negative one: with `TopRow = 10`, `RowPos(1)` is -1920 and `RowPos(10)` 240.
- `RowIsVisible(n)` is True for a fixed row and for one that's partly in sight, also when it starts right at the lower edge and nothing of it shows. (discriminating: a row at 176 pixels in a room of 176 is True, one at 192 in 191 False)
- **`CellLeft` and `CellTop` are `ColPos` and `RowPos` plus 45,** plus 15 with `Appearance` 0 and plus 0 with `BorderStyle` 0. So with the sunken edge they're one pixel more than the border has.
- **`CellWidth` and `CellHeight` are 15 less than `ColWidth` and `RowHeight`,** -15 for a hidden column or row.
- **Reading any of the four scrolls the grid to the current cell,** with a Scroll for the row and one for the column, also with `Redraw` off. `RowPos`, `RowIsVisible` and `CellAlignment` don't.
- With `Rows = 0` they're 45, 45, 945 and 225.
- **With a bar at the bottom there are two last pages.** `TopRow = Rows - 1` scrolls as far as the rows fit above the bar. Where `Rows` is made smaller than the row shown first, the grid goes to the last page that fits without the bar,
  so its last row is behind it. (discriminating: 3000 by 1500 with 3 columns and `TopRow = 20` of 50 rows: after `Rows = 20`, `TopRow` is 16, and `TopRow = 19` makes it 17. With 2 columns, and no bar, both are 16)
- **Overturned:** read as methods with an index, `CellLeft(1)` or `RowPos()`, they don't compile.

**The font.** `Font` changes the size of whatever has none of its own:

- **A row is as high as the font and three pixels, a column four times that:** 240 and 960 in MS Sans Serif 8.25, 405 and 1620 in 13.5, 255 and 1020 in Courier New 8.25. Bold makes neither higher in MS Sans Serif.
- A `RowHeight` and a `ColWidth` that were set stay. -1 gives them back to the font.
- **`CellFontSize` of a cell without a size is the one that was asked for, in whole pixels:** after `Font.Size = 14`, `Font.Size` reads 13.5, the size MS Sans Serif has, and `CellFontSize` 14.25. `Font.Bold` or
  `Font.Name` after it makes that 13.5 as well. The other `CellFont` members follow the grid's font too, but for a cell with a value of its own: `CellFontBold = False` stays through `Font.Bold = True`.

**`FormatString`, with 20 texts beside every number of fixed rows and columns.** This adds to the section above, and corrects two lines of it.

- **Without a fixed row nothing happens,** not even with a fixed column and texts for it alone. The text reads back all the same.
- **Texts for the fixed column need one:** without it, nothing comes of the whole text but more columns.
- **`Rows` grows as `Cols` does:** `x;|b|c|d|e|f` on 4 rows makes 6.
- **Overturned: a width is never made smaller.** A column gets the text's width where it has none, and otherwise the wider of the two. So an empty part gets 90 only in a column without a width, and a `ColWidth` of 705 becomes 750 for a longer
  heading of the fixed column.
- **Overturned: the texts of the fixed column are trimmed** like the others, `| z ` is `z`. Their `<`, `^` and `>` do stay.
- The sign can be anywhere in a part, and then the part's first letter goes: `a^b` is centred and reads `^b`.
- **A tab parts the texts as `|` does, and a new line as `;` does.** `&` is a letter like any other.
- `ColAlignment` becomes 9 for each part without a sign. `FixedAlignment` stays if a program set it.
- **`FormatString = ""` does nothing.**
- **Every change of the font puts the headings in again,** texts, `ColAlignment` and all, over whatever a program put there since, and also after `Clear`. (discriminating: `TextMatrix(0, 0)` set to something else after `FormatString` is
  `Name` again after `Font.Size = 12`)

**`FixedAlignment`** reads the column's `ColAlignment` until it's set. It takes 0 to 9; another value is 30005, and a column that isn't there 30004, to read as well. The same for `ColAlignment`, which takes -1 for every column. Reading
`ColWidth(-1)` is 30010, and `ColAlignment(-1)` 30004.

**`MergeRow` and `MergeCol` go with their row and column,** through `AddItem`, `RemoveItem`, `RowPosition`, `ColPosition` and `Sort`, and stay through `Clear`.

**The text styles** draw the text over copies of itself, one pixel up and to the left and one down and to the right: 1 has white there and grey here, 2 the other way round. 3 is the white one of 1 alone, 4 that of 2.

**Sizing with the mouse, under `AllowUserResizing` 1 (columns), 2 (rows) and 3,** about 100 drags with the real button:

- **A column is taken by its right edge in any fixed row, a row by its lower edge in any fixed column.** That's the last two pixels of the heading and the first one of the next, but not the first pixel of the first cell that isn't fixed. The
  pointer changes there, whatever `MousePointer` says. In the corner, where both edges meet, the column goes first.
- **The size changes when the button comes up,** to where the pointer is: pressed on the last pixel but one and brought back there, a column of 64 pixels becomes 63. Until then a black line shows the place. A click without a move changes nothing.
- One pixel is the least, for a row also under `RowHeightMin`. The pointer counts up to four pixels before the grid's own edge.
- **The program is told nothing:** no MouseDown, MouseUp or Click.
- With Shift held nothing happens at all, and the right button is an ordinary click. The second click of a double click raises DblClick and MouseUp.
- A hidden column can't be drawn out again: the edge there is that of the column before it. Without a fixed row no column can be sized, and without a fixed column no row.

**Resisted.** A press on a row, dragged to the first pixel of another one, selected up to the row before. It was seen once with one distance, and there's no rule to it yet.

### In HexIDE

The program's side is modelled, and `docs/MISSING_LANGUAGE.md` lists what isn't yet (#1099). The designer draws the grid as an empty box (#157).

### `KeyPress` for letters outside plain English (2026-12-25, #7866, #8074, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, real keys on the Win10 guest on 2026-12-25 (hexide-vb6): code page 1252, seven keyboard layouts, an MSFlexGrid beside a TextBox and a RichTextBox. 25 presses, native code and p-code alike.

**The grid gets the same `KeyDown`, `KeyPress` and `KeyUp` as a TextBox, in the same order and with the same numbers.**

| Key | Layout | `KeyAscii` in all three |
|---|---|---|
| `é` | UK and US-International with AltGr+E, US-International with `'` and then E, French | 233 |
| `ä`, `ß` | US-International with AltGr+Q, German | 228, 223 |
| `ñ` | US-International with AltGr+N, Spanish | 241 |
| `£`, `€`, `á` | UK | 163, 128, 225 |
| **`а`, `ж`** | **Russian** | **224, 230:** the letter's byte in code page 1251, not `?` |
| `é`, `ä`, `ñ`, `£`, `€`, `œ` | sent as Unicode, UK layout | their bytes in code page 1252 |
| `а`, `ж`, `あ` | sent as Unicode, UK layout | 63, `?` |

- A letter sent as Unicode has `KeyCode` 231 in `KeyDown` and `KeyUp`.
- **The TextBox then shows `à` and `æ` for the Russian letters,** and the RichTextBox `?`.

**Not measured:** what an editing program writes into the cell, since the grid shows no text of its own accord.

### A grid of one column with many rows, in a form file (2026-12-26, #8913, `/make`, native, SP6)

A form with `Rows = 200000` and `Cols = 1` loads, and the grid has both. So the 350,000 cells are counted for the two together, not for the rows beside the two columns a new grid has. The program ended at the next form, which had
`Rows = 200000` and `Cols = 2`. VB6 itself ended making the p-code program, so that isn't measured.
