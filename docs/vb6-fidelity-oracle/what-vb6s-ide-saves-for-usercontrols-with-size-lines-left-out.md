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
  none. (no rule fits)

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
