## What VB6's IDE saves for UserControls with size lines left out (2026-12-22, #6229, IDE and `/make`, SP6)

**The question.** Earlier rows on #6229 measured what a program reads when a `.ctl` leaves out its controls' size
lines, and when a form leaves out a UserControl's: the twips form's defaults inside, and 3000 × 1125 for the
placement (oracle PR #7663). They left two things open:
- what VB6's own IDE writes back for such files;
- whether the controls' defaults depend on the `.ctl` having Client lines. Four controls were read only on a `.ctl`
  with them, and the Label only on one without.

**The probes.** VB6 SP6 6.00.9782 in the Win10 oracle guest, at 96 dpi.
- **zg6229,** `/make`, native code and p-code, run on the console: zf6229's two UserControls with their roles swapped.
  - UserControl3 has **no** Client or Scale lines, and holds the ListBox (`Width = 1215` only), TextBox, Dropdown List
    and CommandButton with their size lines left out.
  - UserControl4 has Client and Scale lines at 3600 × 2400, and holds a Label with none.
  - Form1 places each at 3600 × 2400, and the program reads every control's size at load and once shown.
- **zf6229 in the IDE:** the project from oracle PR #7663, opened in a fresh vb6.exe. Each of Form1, UserControl2 and
  UserControl1 was opened in its designer and saved with Save As, as a new file.

**zg6229.** Native and p-code logged the same lines, the same at load and once shown:

| Control | On | Width × Height |
|---|---|---|
| ListBox, `Width = 1215` | UserControl3, no Client lines | 1215 × 450 |
| TextBox | UserControl3 | 1200 × 480 |
| ComboBox, `Style = 2` | UserControl3 | 1200 × 315 |
| CommandButton | UserControl3 | 1200 × 480 |
| Label | UserControl4, Client lines at 3600 × 2400 | 1200 × 480 |

**The `.ctl` saves.** Each control's missing lines were written with the values a program reads:
- **UserControl1** saved the ListBox's `Height = 450`, the TextBox's and CommandButton's 1200 × 480, and the Dropdown
  List's 1200 × 315.
- **UserControl2** saved the Label's 1200 × 480.
- **UserControl2's own Client and Scale lines,** absent from its source, were written as `ClientHeight = 3600`,
  `ClientWidth = 4800`, `ClientLeft = 0`, `ClientTop = 0`, `ScaleHeight = 3600` and `ScaleWidth = 4800`.
  UserControl1's 3600 × 2400 came back unchanged.

**Form1's save.** The placements, beside what the source had:

| Placement | Its `.ctl` | Source size lines | Saved `Width` × `Height` | Source extents | Saved `_ExtentX` × `_ExtentY` |
|---|---|---|---|---|---|
| UA | UserControl1 | none | **3000 × 1125** | none | **0 × 0** |
| UB | UserControl2 | 2000 × 1000 | 2000 × 1000 | 3528 × 1764 | **3519 × 1773** |
| UC | UserControl2 | none | **3000 × 1125** | 3528 × 1764 | **3519 × 1773** |
| UD | UserControl1 | 2000 × 1000 | 2000 × 1000 | none | **0 × 0** |

**What the rows show:**
- **The controls' defaults don't depend on the `.ctl`'s Client lines** (zg6229 against oracle PR #7663's rows). All
  five read the same with and without them.
- **VB6's IDE writes a left-out size as the value a program reads:** 3000 × 1125 for a placement, and the twips form's
  defaults for the controls inside.
- **A `.ctl` with no Client lines is saved at 4800 × 3600.** That isn't the 3000 × 1125 a placement of it reads.
- **The saved extents are rewritten, and resisted explanation.** Both UserControl2 placements got 3519 × 1773, which is
  1995 × 1005 twips (133 × 67 pixels), whether the placement was 2000 × 1000 or 3000 × 1125. That's the scale UB read
  inside itself in oracle PR #7663. Both UserControl1 placements got 0 × 0, and gained the lines where the source had
  none. (no rule fitted these four rows alone; [the section below](#what-a-usercontrol-placements-saved-extents-follow-2026-12-22-7684-ide-and-make-sp6) found it)

**Not measured:**
- the Properties window's values before the save;
- a Save Project instead of Save As;
- a UserControl drawn new in the designer;
- extents for a UserControl whose own code sets its size;
- any scaling but 96 dpi.

**HexIDE, #7679's branch at `86cfdade3`, read, not run:**
- it loads and saves UA's and UC's sizes, and all five controls' missing sizes, as VB6's IDE writes them;
- it keeps a placement's `_ExtentX` and `_ExtentY` lines as they were, as main does, so neither the 0 × 0 nor the
  3519 × 1773 above is written;
- what it writes for a `.ctl` with no Client lines wasn't read.

## What a UserControl placement's saved extents follow (2026-12-22, #7684, IDE and `/make`, SP6)

**The question.** The section above found VB6's IDE rewriting `_ExtentX` and `_ExtentY` on a save, and no rule fitted:
3519 × 1773 for one UserControl's placements and 0 × 0 for the other's. What do they follow?

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, at 96 dpi, culture en-GB. One form holds nine placements of two project UserControls, with sizes and extents that don't match
each other:
- **UCA's** `.ctl` has Client lines at 3600 × 2400 and no code that sets a size.
- **UCB's** sets its own size: `UserControl.Size 1500, 900` in `UserControl_Resize`, guarded against running twice.

The form was saved three ways, each in a fresh vb6.exe: Save As with its designer open, Save As with only its code
window open, and Ctrl+S with its designer open. **All three wrote the same values.**

| Placement | `.ctl` | `Width` × `Height` in the file | Extents in the file | Saved `Width` × `Height` | Saved extents |
|---|---|---|---|---|---|
| P1 | UCA | 4000 × 2000 | 3000 × 3000 | 4000 × 2000 | **2990 × 2990** |
| P2 | UCA | none | 2646 × 1588 | 3000 × 1125 | **2646 × 1588** |
| P3 | UCA | 2000 × 1000 | `_ExtentX = 3000`, no `_ExtentY` | 2000 × 1000 | **0 × 0** |
| P4 | UCA | 2000 × 1000 | 0 × 0 | 2000 × 1000 | **0 × 0** |
| P5 | UCA | 2010 × 1005 | 3545 × 1773 | 2010 × 1005 | **3545 × 1773** |
| P6 | UCB | 2000 × 1000 | 3528 × 1764 | 2000 × 1000 | **2646 × 1588** |
| P7 | UCB | none | none | 3000 × 1125 | **2646 × 1588** |
| P8 | UCA | 2000 × 1000 | 100 × 100 | 2000 × 1000 | **106 × 106** |
| P9 | UCA | 2000 × 1000 | 3528 × 1764 | 2000 × 1000 | **3519 × 1773** |

**The rule, which fits every row here and the four above:**
- **The saved extents are the file's own extents, rounded to whole pixels.** At 96 dpi a pixel is 2540 / 96 HIMETRIC.
  3000 is 113.4 pixels, and 113 pixels is 2990. 100 is 3.8 pixels, and 4 is 106.
- **They don't follow `Width` and `Height`.** P1 is 4000 × 2000 twips and kept 2990 × 2990. (discriminating: P1 and P8 rule
  out the size; P9 and the section above's UC rule out the 3000 × 1125 default)
- **One missing extent counts as both missing,** and both are then written as 0. The obvious guess was 2990 × 0 for P3.
- **A UserControl that sets its own size is saved at that size,** whatever the file said: 1500 × 900 twips is 100 × 60
  pixels, which is 2646 × 1588.

**Sized or drawn in the designer, the extents are the real size:**
- P1, selected with Tab, was made two pixels wider with Shift+Right and one pixel taller with Shift+Down. It was saved at
  4035 × 2010 with extents of 7117 × 3545, which is 269 × 134 pixels, the same as its size.
- UCA double-clicked in the toolbox was drawn in the middle of the form at its `.ctl`'s own 3600 × 2400, and saved with
  6350 × 4233.

**A running program never reads the file's extents.** The same form, built native and as p-code, read the same at load and
once shown. Inside, each UCA placement read its `Width` and `Height` in whole pixels, whatever its extents:

| Placement | `Width` × `Height` outside | `UserControl.Width` × `Height`, and the scale, inside |
|---|---|---|
| P1 | 4000 × 2000 | 4005 × 1995 |
| P2 | 3000 × 1125 | 3000 × 1125 |
| P3, P4, P8, P9 | 2000 × 1000 | 1995 × 1005 |
| P5 | 2010 × 1005 | 2010 × 1005 |
| P6, UCB | 2000 × 1000 | **1995 × 990** |
| P7, UCB | 3000 × 1125 | 3000 × 1125 |

**What resisted explanation:** P6's 990. Its `Size 1500, 900` didn't last at run time, and the inside ended one pixel
shorter than the 1005 the same size gave UCA. (no rule fits)

**A `.ctl` with some of its Client lines missing,** opened in its designer and saved with Save As:

| The `.ctl`'s own size lines | Saved |
|---|---|
| `ScaleMode = 3 'Pixel` only | `ClientHeight = 3600`, `ClientWidth = 4800`, `ScaleHeight = 240`, `ScaleWidth = 320` |
| `ClientWidth = 3000` only | `ClientHeight = 3600`, **`ClientWidth = 4800`**, `ScaleHeight = 3600`, `ScaleWidth = 4800` |

So one Client size line alone is dropped, and the default is 4800 × 3600 in either scale.

**Not measured:** a `.ctl` with `ClientHeight` alone; extents that are negative or not numbers; another DPI.

### The same by Save Project (2026-12-25, #7684, IDE, SP6)

**The question.** The rows above came from Save As and from Ctrl+S, which saves the one form. Does *Save Project* write the same extents?

**The probe.** VB6's IDE, SP6 (6.00.9782), a fresh vb6.exe for each case, in a Windows 10 guest's console session through the agent on 2026-12-25 (hexide-vb6), en-GB, 96 dpi. A form with the section's seven UCA placements, P1 to P5, P8 and P9, had a
comment line added in its code. In one run Ctrl+S saved it, and in the other *File, Save Project*.

**The two saved the same `.frm`, byte for byte,** with the extents of the table above in all seven placements. So how the form is saved doesn't matter: Save As, Ctrl+S and *Save Project* agree.
