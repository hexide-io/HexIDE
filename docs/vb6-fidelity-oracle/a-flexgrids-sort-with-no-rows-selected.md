## An MSFlexGrid's `Sort` with no rows selected (2026-12-26, #1099, `/make`, native and p-code, SP6)

**The question.** [`Sort` sorts the rows from `Row` to `RowSel`](in-box-controls-the-msflexgrid.md#sort). People set `Col` and then `Sort`, with a single cell selected, so both are the same row. What's sorted then?

**The probe.** A grid with a fixed row and the texts `pear`, `Apple`, `fig` and `banana` in column 1, sorted by 1, 2, 3, 5, 6 and 7 after 13 ways to set the cell. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same.

**With `Row` equal to `RowSel`, the whole grid is sorted, the fixed rows left out,** wherever the cell is:

| Before `Sort = 5` | `Row`, `RowSel` | Rows afterwards |
|---|---|---|
| `Col = 1`, or nothing at all | 1, 1 | Apple, banana, fig, pear |
| `Row = 2`, `Row = 4` | the same as `Row` | Apple, banana, fig, pear |
| `Row = 0`, in the fixed row | 0, 0 | Apple, banana, fig, pear |
| rows added with `AddItem` | 1, 1 | Apple, banana, fig, pear |
| `Row = 1: RowSel = 4` | 1, 4 | Apple, banana, fig, pear |
| **`Row = 2: RowSel = 3`** | 2, 3 | pear, **Apple, fig,** banana |
| **`Row = 4: RowSel = 2`** | 4, 2 | pear, **Apple, banana, fig** |
| `FixedRows = 0` | 0, 0 | Apple, banana, fig, head, pear |

- (discriminating: `Row = 2, RowSel = 2` sorts rows 1 to 4, and `Row = 2, RowSel = 3` only those two)
- `Row`, `RowSel`, `Col` and `ColSel` are the same afterwards as before.
- With a fixed row and `ColSel` other than `Col` the result was the same here, since no key tied.

**Not measured:** a custom sort's Compare events over the whole grid; hidden rows.
