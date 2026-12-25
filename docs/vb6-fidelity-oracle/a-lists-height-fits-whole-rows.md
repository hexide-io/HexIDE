## A list's Height fits whole rows as soon as it's assigned (2026-12-25, #7864, `/make`, native and p-code, SP6)

**The questions.** #7864 has a ListBox keep `Height = 495` until its `Width` is assigned, and then read 450. Which assignments bring that on, and
do lists with `Columns`, `MultiSelect`, a checkbox or `IntegralHeight = False` do the same?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 DPI. The lists are in MS Sans Serif 8.25. Each reading is the
`Height` property, and the height of the control's window from `GetWindowRect`. Native and p-code logged the same lines.

**#7864's own sequence, on a form loaded afresh each time.** The form not shown and the form shown gave the same:

| The list, 1200 wide | Saved `Height` | As loaded | after `Height = 495` | after `Width = 1400` |
|---|---|---|---|---|
| ListBox | 645 | 645 | **450** | 450 |
| ListBox | 495 | **450** | 450 | 450 |
| `Columns = 2` | 645 | 645 | 450 | 450 |
| `Style = 1`, checkboxes | 645 | 510 | 285 | 285 |
| flat | 645 | 615 | 420 | 420 |
| `IntegralHeight = False` | 645 | 645 | 495 | 495 |
| FileListBox | 645 | 480 | 480 | 480 |
| DirListBox | 645 | **645, its window 540** | 315 | 315 |
| DirListBox | 495 | **495, its window 315** | 315 | 315 |

- **The fit happens on the assignment to `Height`,** and at load, and the change of `Width` has nothing left to do.
  (discriminating: ListBox, after `Height = 495`; rules out the fit waiting for the next change of size)
- **`IntegralHeight = False` keeps every height.**
- **A DirListBox reads its saved `Height` at first,** though its window is already fitted. The first assignment to `Left`, `Width` or
  `Height` brings the property into line: 645 read 540 after `Left = Left + 150`. (scope: the rows above)

**How much it takes off.** Each height was assigned to a taller list, and `Width = 1400` after it changed none of them:

| The list | 435 | 450 | 465 | 480 | 510 | 525 | 630 | 645 | 660 | 1000 |
|---|---|---|---|---|---|---|---|---|---|---|
| plain | 255 | 450 | 450 | 450 | 450 | 450 | 450 | 645 | 645 | 840 |
| IntegralHeight False | 435 | 450 | 465 | 480 | 510 | 525 | 630 | 645 | 660 | 1000 |
| Columns 2 | 255 | 450 | 450 | 450 | 450 | 450 | 450 | 645 | 645 | 840 |
| MultiSelect 2 | 255 | 450 | 450 | 450 | 450 | 450 | 450 | 645 | 645 | 840 |
| Style 1 | 285 | 285 | 285 | 285 | 510 | 510 | 510 | 510 | 510 | 960 |
| flat | 420 | 420 | 420 | 420 | 420 | 420 | 615 | 615 | 615 | 1000 |
| FileListBox | 285 | 285 | 285 | 480 | 480 | 480 | 480 | 480 | 480 | 870 |
| DirListBox | 315 | 315 | 315 | 315 | 540 | 540 | 540 | 540 | 540 | 990 |

- **It's always down, to the last whole row.** In pixels, a height is the border and so many rows: 4 and 13 for a plain list, 4 and 15 with
  checkboxes, 2 and 13 for a flat one, 6 and 13 for a FileListBox, 6 and 15 for a DirListBox. Those numbers are worked out from the heights, and
  fit all of them.
- **`Columns = 2` and `MultiSelect = 2` change nothing,** and neither did 60 items in a ListBox with `Columns = 2`.

**What else brings it on.** From 450, a plain ListBox stayed at 450 after each of these: `DoEvents`, `Height = 495` again, `Width` or `Left` to the
same value or another, `Top`, `Move` with one to four arguments, `FontSize` to the same value, `FontBold`, `AddItem`, `Visible` or `Enabled` off
and on, `BackColor`, `Refresh` and `ZOrder`. It's fitted already, so nothing shows. **A larger font fits it again at once:**

| The list | `Height = 645` | `FontSize = 12` | `FontSize = 8.25` |
|---|---|---|---|
| ListBox | 645 | 360 | **255** |
| `Style = 1` | 510 | 390 | 285 |
| flat | 615 | 330 | 225 |
| FileListBox | 480 | 390 | 285 |
| DirListBox | 540 | 420 | 315 |

- **The height asked for isn't remembered.** Each fit starts from the height the last one left, so going to 12 and back to 8.25 loses rows.
  (discriminating: ListBox, after `FontSize = 8.25`; rules out fitting the 645 again)
- **A list can end with no row at all.** A checkbox list 285 high read 60 after `FontSize = 12`: 4 pixels of border.

**What was overturned.** [A control's position at run time](a-controls-position-at-run-time.md) said "495 read back as 450 after a change of Width",
and #7864 took that to mean it read 495 before. It read 450 from the start.

**Not measured:** a font whose rows are fitted at another DPI; a list in a UserControl; a Simple Combo's list; assigning `Font` as an object.

**In HexIDE,** by #7864, run on main on 2026-12-22: a ListBox reads 495 after `Height = 495`, and after `Width = 1400`.
