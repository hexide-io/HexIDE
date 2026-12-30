## An add-on control whose form has no `_ExtentX` and `_ExtentY` lines (2026-12-29, #9238, #9241, IDE and `/make`, SP6)

**The question.** VB6 writes `_ExtentX` and `_ExtentY` for every add-on control. A form written by hand, by a script or
by an assistant often leaves them out. HexIDE couldn't write such a form back with a StatusBar, a TabStrip or an SSTab
on it (#9238). So: does VB6 take the form, what does it write for the two lines, and what are they for?

**The answer.**
- VB6 takes the form without a message and without a `.log` file.
- **The two lines are the size the control is shown at.** `Width` and `Height` are only what the program reads. Without
  the lines, most controls show at 100 × 50 pixels, however large their `Width` and `Height` are.
- On saving, VB6 writes that small size out, so the form stays that way.

**The probes.** VB6 SP6 6.00.9782 at 96 dpi.
- **In the IDE:** forms of 6000 × 9000 twips with eight or nine add-on controls each. Each was opened in a fresh
  vb6.exe, its designer shown, then Ctrl+S, and the saved file read. One pair was saved from the code window with a
  line typed there and no designer shown: the same extents.
- **At run time:** the same controls on one form, `/make`, native code and p-code, which agree on every row. The program
  read `Width` and `Height`, and the size of the control's window through `GetWindowRect`.

### What VB6's IDE writes

The file had `Width` and `Height`, and neither of the two lines. All sizes are in twips, all extents in hundredths of a
millimetre.

| Control | In the file | Saved size | Saved `_ExtentX`, `_ExtentY` | Its own size would be |
|---|---|---|---|---|
| StatusBar, no `Align` | 4680 × 375 | 4680 × 375 | **2646, 1323** | 8255, 661 |
| TabStrip | 4680 × 1500 | 4680 × 1500 | **2646, 1323** | 8255, 2646 |
| Slider | 4680 × 675 | 4680 × 675 | **2646, 1323** | 8255, 1191 |
| ProgressBar | 4680 × 375 | 4680 × 375 | **2646, 1323** | 8255, 661 |
| ListView, TreeView | 4680 × 1500 | 4680 × 1500 | **2646, 1323** | 8255, 2646 |
| RichTextBox, MSFlexGrid, Animation | 4680 × 1500 | 4680 × 1500 | **2646, 1323** | 8255, 2646 |
| DTPicker | 4680 × 375 | 4680 × 375 | **2646, 1323** | 8255, 661 |
| UpDown | 255 × 1500 | 255 × 1500 | **2646, 1323** | 450, 2646 |
| SSTab | 4680 × 1500 | 4680 × 1500 | **2646, 873** | 8255, 2646 |
| FlatScrollBar | 4680 × 255 | **1500 × 750** | 2646, 1323 | |
| ImageCombo | 4680 × 330 | **1500 × 330** | 2646, 582 | |
| MaskEdBox | 4680 × 375 | 4680 × 375 | 8255, 661 | the same |
| MonthView | 2700 × 2370 | 2700 × 2370 | 4763, 4180 | the same |
| Toolbar, `Align = 1` | 6000 × 660 | 6000 × 630 | 10583, 1111 | the same |

**What the rows show:**
- **Most controls get a fixed pair, 100 × 50 pixels.** The SSTab's is 100 × 33.
- **A FlatScrollBar and an ImageCombo take their own size from it too,** and lose the `Width` they were given.
- **A MaskEdBox, a MonthView and a Toolbar set their size themselves.**

**Variations,** all with the same controls:

| The file | What changed |
|---|---|
| `Width` and `Height` 7 twips larger, no whole pixel | nothing: the odd size is kept, the pair is the same |
| no `Width` and `Height` either | saved as 3000 × 1125, with the same fixed pair. MaskEdBox: 5292, 1984, which is 3000 × 1125 |
| no `_Version` | nothing in the sizes. VB6 writes the line, 393216 or 393217, for each of the 17 controls |
| only `_ExtentX = 5000` | nothing: it counts as if both were missing |
| only `_ExtentY = 700` | the same, but for the SSTab: 2646, **1323** |
| both, and wrong for the size: 5000 and 700 | kept, **rounded to whole pixels: 5001 and 688**. MaskEdBox, MonthView and Toolbar wrote their own again |

[The ProgressBar's page](in-box-controls-the-progressbar.md) says that a block whose extents disagree with its size keeps
them through a save. That holds, with this rounding.

**Controls that don't show get the same lines.** A Winsock with neither extents nor `_Version` was saved with 741, 741 and
`_Version = 393216`, and one that lacked only `_Version` got that. So did a CommonDialog and an ImageList.
**An older number is replaced:** 327680, 327681, 327682, 393215, 393217, 65536 and 0 in a Winsock, 327680 and 327681 in a
CommonDialog and 327682 in an ImageList were all saved as 393216. HexIDE adds a missing line, and keeps an older number as it was.

### An aligned control

| On the form | Saved extents |
|---|---|
| One StatusBar, `Align = 2` or 1, 4680 × 375 on a form 4680 wide | **its own size,** 8255, 661 |
| The same with 5001 and 688 in the file | its own size, 8255, 661 |
| The same on a form 6000 wide, or 9000 high | its own size |
| One ProgressBar, `Align = 1` | its own size |
| A StatusBar 6000 wide on a form 7500 wide | made 7500 wide, and its extents follow: 13229, 661 |
| A StatusBar and a Toolbar, in either order | the Toolbar its own; the StatusBar **2646, 1323** |
| A ProgressBar aligned to the top, then a StatusBar | the ProgressBar its own; the StatusBar **2646, 1323** |
| Two StatusBars | the first 2646, 1323; the second its own |
| A StatusBar and an aligned PictureBox, in either order | the StatusBar its own |
| A StatusBar, an aligned PictureBox, a Toolbar | the Toolbar its own; the StatusBar 2646, 1323 |

So one aligned add-on control on a form is given its size, and with two of them only one is. **Which one resisted a
rule:** it's neither the first nor the last in the file.

### What the two lines do at run time

The size of the control's window, for the same `Width` and `Height`:

| Control | `Width` × `Height` read | Without the lines | With its own size | With 5000 and 700 |
|---|---|---|---|---|
| StatusBar, no `Align` | 4680 × 375 | **1500 × 750** | 4680 × 375 | 2835 × 390 |
| StatusBar or ProgressBar, aligned and alone | 4680 × 375 | 4680 × 375 | not run | not run |
| StatusBar, `Align = 2`, a Toolbar on the form too | 6000 × 375 | **1500 × 750** | 6000 × 375 | not run |
| TabStrip, ListView, TreeView | 4680 × 1500 | **1500 × 750** | 4680 × 1500 | 2835 × 390 |
| Slider | 4680 × 675 | **1500 × 750** | 4680 × 675 | 2835 × 390 |
| ProgressBar, DTPicker | 4680 × 375 | **1500 × 750** | 4680 × 375 | 2835 × 390 |
| RichTextBox | 4680 × 1500 | **1500 × 750** | 4680 × 1500 | not run |
| SSTab | 4680 × 1500 | **1500 × 495** | 4680 × 1500 | 2835 × 390 |
| UpDown | 255 × 1500 | **240 × 750** | 240 × 1500 | 240 × 390 |
| FlatScrollBar | without the lines 1500 × 750 | 1500 × 750 | 4680 × 255 | 2835 × 390 |
| ImageCombo | without the lines 1500 × 330 | 1500 × 330 | 4680 × 330 | 2835 × 330 |
| MaskEdBox | 4680 × 375 | 4680 × 375 | 4680 × 375 | 4680 × 375 |
| MonthView | 2700 × 2370 | 2700 × 2370 | 2700 × 2370 | 2700 × 2370 |

- **`Width` and the picture on the screen part company.** A ListView of 4680 × 1500 reads 4680 and is shown 1500 wide.
  The same goes for a file whose `Width` was changed by hand and whose `_ExtentX` wasn't.
- **It's the same before and after `Show`.** An aligned StatusBar alone followed the form when that was made wider, 8880 × 375.
- **Setting `Width` in code puts it right:** `ListView1.Width = 3000` gave a window of 3000 × 1500, whatever the file
  had.
- **0 and 0 show nothing.** With neither size nor `Width` and `Height` lines, and `_ExtentX = 0`, `_ExtentY = 0`, an
  SSTab, a RichTextBox and a TabStrip read 3000 × 1125 and had a window of 0 × 0. A MaskEdBox was 3000 × 1125.

**What was wrong before it was measured:**
- "The extents are only bookkeeping, and VB6 goes by `Width` and `Height`." It's the other way round for what is shown.
- "VB6 works the missing pair out from the size." Only for an aligned control, a MaskEdBox, a MonthView and a Toolbar.
- The double-click sizes on these controls' own pages, such as 450 and 1323 for an UpDown and 2646 and 450 for a
  FlatScrollBar, aren't what a file without the lines gets.

**HexIDE.** Decided on 2026-12-29: where a file has no extents, HexIDE writes the control's own size, on purpose, and so
not what VB6 writes. HexIDE shows such a control at its `Width` and `Height`, which is what the form's author meant, and
with its own size in the file VB6 shows it that way too. #9238 is for the StatusBar, the TabStrip and the SSTab, #9241
for the others. A form that has the two lines keeps them.

**Not measured:**
- a display at more than 96 dpi;
- the MSFlexGrid and the Animation at run time;
- two aligned controls at run time, other than a StatusBar and a Toolbar.
