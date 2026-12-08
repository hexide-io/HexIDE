## An InvisibleAtRuntime UserControl keeps its own properties on re-save (2026-12-08, #6564, IDE, SP6)

**Asked because** HexIDE's save keeps only `Left`, `Top`, `_ExtentX` and `_ExtentY` for a project UserControl whose
`.ctl` is InvisibleAtRuntime (#6564).
- **The earlier measurement:** UCInvis1, on
  [A UserControl's own properties in the designer and the files](a-usercontrols-own-properties-in-the-designer-and-the-files.md),
  showed VB6 dropping the extender's `Height`, `Width` and `TabIndex` for such a control.
- **What it didn't show:** UCInvis1 wrote no properties of its own. So it said nothing about the lines a control writes
  through `WriteProperties`.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The control:** `UserControl1.ctl` held a Long `m_Shade` behind a `Shade` property. `ReadProperties` read it with
  `PropBag.ReadProperty("Shade", 0)`, and `WriteProperties` wrote it with `PropBag.WriteProperty "Shade", m_Shade, 0`.
- **The form:** `Form1` held Command1 and UserControl11, whose block ended `Shade = 4` after `_ExtentY`.
- **The steps:** VB6 opened UserControl1's code and designer, since it was the only module with code. Both were closed,
  and Form1's designer opened from the Project Explorer. Then Tab to Command1, a copy and paste to give the form
  something to save, Ctrl+S, and the saved file was read.

| Case | `.ctl` | UserControl11's block, as read | VB6 saved |
|---|---|---|---|
| u1 | `InvisibleAtRuntime = -1 'True` | `Left`, `Top`, `_ExtentX`, `_ExtentY`, `Shade = 4` | the same five lines |
| u2 | not set | `Height`, `Left`, `TabIndex`, `Top`, `Width`, the extents, `Shade = 4` | the same nine lines |
| u3 | `InvisibleAtRuntime = -1 'True` | `Index = 0`, `Left`, `Tag = "t"`, `Top`, the extents, `Shade = 4` | the same seven lines |

**What the rows show:**
- **An InvisibleAtRuntime control keeps its own lines.** VB6 drops only the extender's lines such a control has no use
  for; what `WriteProperties` writes stays.
- **It keeps `Index` and `Tag` too** (u3): the extender properties its Properties window lists, beside `Left` and `Top`.
- **The control's line still follows `_ExtentY`,** as for a visible control.

**Not measured:**
- whether VB6 re-ran `WriteProperties` or kept the line it read, since the value written equals the value read;
- a property at its default, which `WriteProperty` with a default argument leaves out.

**In HexIDE,** run live at main `2c3e21a7f` (Debug, Windows), on u1's project with the same copy, paste and save:
UserControl11 saved `Left`, `Top`, `_ExtentX` and `_ExtentY`, and no `Shade`.
